using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools
{
    /// <summary>Entry point for ProceduralGenerationTool2.0: pick a method, then follow its workflow.</summary>
    public sealed class ProceduralGenerationWindow : EditorWindow
    {
        private const string MenuRoot = "Tools/Procedural Generation/";
        private const string LegacyEditorMenu = "Tool/Procedural level creator";
        private const string ManualRoomEditorMenu = MenuRoot + "Manual Room Editor";
        private const string MethodPrefKey = "ProceduralGenerationTool.Window.Method";

        private enum Method
        {
            WaveFunctionCollapse,
            CellularAutomata,
            ConnectedRooms,
            RogueliteDungeon,
            Planet
        }

        private struct Example
        {
            public string title;
            public string description;
            public string scenePath;
            public string[] steps;
        }

        private static readonly GUIContent[] methodTabs =
        {
            new GUIContent("Wave Function Collapse", "Standalone tile layout generator driven by a rule set."),
            new GUIContent("Cellular Automata", "Cave-like maps grown from random noise."),
            new GUIContent("Connected Rooms", "Rooms placed on a grid and joined by corridors."),
            new GUIContent("Roguelite Dungeon", "Room-by-room dungeon built from room prefabs."),
            new GUIContent("Planet", "Noise-displaced icosphere planet with oceans, ridges and craters.")
        };

        private static readonly Example[] examples =
        {
            new Example
            {
                title = "Cellular Automata",
                description = "Fills a grid with random floor and wall cells, then smooths it over several steps into organic caves.",
                scenePath = "Assets/ProceduralGeneration/Scenes/ExempleAutomata.unity",
                steps = new[]
                {
                    "In the legacy level editor, set the creation type to <b>Automata</b>.",
                    "Set the grid size, number of steps and fill rate.",
                    "Click <b>Generate level</b>."
                }
            },
            new Example
            {
                title = "Connected Rooms",
                description = "Places rooms of random size on a grid and connects them with A* corridors.",
                scenePath = "Assets/ProceduralGeneration/Scenes/ExempleRandoomRoomsWaveFunction.unity",
                steps = new[]
                {
                    "In the legacy level editor, set the creation type to <b>Rooms Conneted With A Star</b>.",
                    "Set the grid size and the min/max room size, then use <b>Add Room</b> to set the room count.",
                    "Click <b>Generate level</b>. In the manual editor mode, use the Scene view <b>Generate Room</b> and <b>Connect Room</b> buttons."
                }
            },
            new Example
            {
                title = "Roguelite Dungeon",
                description = "Builds a dungeon one room at a time from a library of room prefabs with matching doors.",
                scenePath = "Assets/ProceduralGeneration/Scenes/ExempleDungeonRogueLite.unity",
                steps = new[]
                {
                    "In the legacy level editor, set the creation type to <b>Rogue Lite</b>.",
                    "Use <b>Add Room</b> to set the number of rooms.",
                    "Click <b>Generate level</b>."
                }
            }
        };

        [SerializeField] private Method method;
        [SerializeField] private WaveFunctionGenerator generator;
        [SerializeField] private bool showRules = true;
        [SerializeField] private Vector2 scroll;
        [SerializeField] private ProceduralGenerationTool.Planets.ProceduralPlanet planet;

        private SerializedObject serializedGenerator;
        private SerializedObject serializedPlanet;
        private UnityEditor.Editor ruleSetEditor;
        private GUIStyle headerStyle;
        private GUIStyle stepStyle;

        [MenuItem(MenuRoot + "Open Tool Window", priority = 0)]
        public static void Open()
        {
            var window = GetWindow<ProceduralGenerationWindow>();
            window.titleContent = new GUIContent("Procedural Generation");
            window.minSize = new Vector2(380, 420);
            window.Show();
        }

        public static void Open(WaveFunctionGenerator target)
        {
            Open();
            var window = GetWindow<ProceduralGenerationWindow>();
            window.SetMethod(Method.WaveFunctionCollapse);
            window.SetGenerator(target);
        }

        [MenuItem(MenuRoot + "Planet Generator", priority = 1)]
        public static void OpenPlanetMenu() => OpenPlanet(null);

        public static void OpenPlanet(ProceduralGenerationTool.Planets.ProceduralPlanet target)
        {
            Open();
            var window = GetWindow<ProceduralGenerationWindow>();
            window.SetMethod(Method.Planet);
            if (target != null) window.SetPlanet(target);
            else if (window.planet == null) window.SetPlanet(PlanetEditorUtility.FromSelection());
        }

        [MenuItem(MenuRoot + "Create Procedural Planet", priority = 21)]
        private static void CreatePlanetMenu()
        {
            var created = PlanetEditorUtility.CreatePlanet();
            if (HasOpenInstances<ProceduralGenerationWindow>()) GetWindow<ProceduralGenerationWindow>().SetPlanet(created);
        }

        [MenuItem(MenuRoot + "Create Wave Function Generator", priority = 20)]
        private static void CreateGeneratorMenu()
        {
            var created = WaveFunctionEditorUtility.CreateGenerator();
            if (HasOpenInstances<ProceduralGenerationWindow>()) GetWindow<ProceduralGenerationWindow>().SetGenerator(created);
        }

        [MenuItem(MenuRoot + "Open Legacy Level Editor", priority = 40)]
        private static void OpenLegacyEditorMenu() => OpenLegacyEditor();

        private void OnEnable()
        {
            method = (Method)Mathf.Clamp(EditorPrefs.GetInt(MethodPrefKey, 0), 0, methodTabs.Length - 1);
            Undo.undoRedoPerformed += Repaint;
            EditorSceneManager.activeSceneChangedInEditMode += OnSceneChanged;
            if (generator == null) generator = WaveFunctionEditorUtility.FromSelection();
            if (planet == null) planet = PlanetEditorUtility.FromSelection();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;
            EditorSceneManager.activeSceneChangedInEditMode -= OnSceneChanged;
            if (ruleSetEditor != null) DestroyImmediate(ruleSetEditor);
            ruleSetEditor = null;
        }

        private void OnSceneChanged(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to)
        {
            serializedGenerator = null;
            serializedPlanet = null;
            Repaint();
        }

        private void OnSelectionChange()
        {
            var selected = WaveFunctionEditorUtility.FromSelection();
            if (selected != null && selected != generator)
            {
                SetGenerator(selected);
                Repaint();
            }

            var selectedPlanet = PlanetEditorUtility.FromSelection();
            if (selectedPlanet != null && selectedPlanet != planet)
            {
                SetPlanet(selectedPlanet);
                Repaint();
            }
        }

        private void OnHierarchyChange() => Repaint();

        private void SetMethod(Method value)
        {
            method = value;
            EditorPrefs.SetInt(MethodPrefKey, (int)value);
        }

        private void SetGenerator(WaveFunctionGenerator value)
        {
            if (value != null && EditorUtility.IsPersistent(value))
            {
                ShowNotification(new GUIContent("Use a generator in the scene, not a prefab asset."));
                return;
            }
            generator = value;
            serializedGenerator = null;
        }

        private void SetPlanet(ProceduralGenerationTool.Planets.ProceduralPlanet value)
        {
            if (value != null && !PlanetEditorUtility.IsSceneObject(value))
            {
                ShowNotification(new GUIContent("Use a planet in the scene, not a prefab asset."));
                return;
            }
            planet = value;
            serializedPlanet = null;
        }

        private void InitStyles()
        {
            if (headerStyle != null) return;
            headerStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 15 };
            stepStyle = new GUIStyle(EditorStyles.wordWrappedLabel) { richText = true };
        }

        private void OnGUI()
        {
            InitStyles();

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Procedural Generation Tool", headerStyle);
            EditorGUILayout.Space(4);

            int picked = GUILayout.SelectionGrid((int)method, methodTabs, 2, GUILayout.Height(22 * ((methodTabs.Length + 1) / 2)));
            if (picked != (int)method) SetMethod((Method)picked);

            EditorGUILayout.Space(6);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (method == Method.WaveFunctionCollapse) DrawWaveFunction();
            else if (method == Method.Planet) DrawPlanet();
            else DrawExample(examples[(int)method - 1]);
            EditorGUILayout.EndScrollView();
        }

        // ---------------------------------------------------------------- Wave Function Collapse

        private void DrawWaveFunction()
        {
            EditorGUILayout.HelpBox(
                "Fills a width x height grid with tile prefabs whose edge labels match their neighbours. " +
                "Opposite edges must use identical labels; the outer border is open.",
                MessageType.None);

            if (EditorApplication.isPlaying)
                EditorGUILayout.HelpBox("Play Mode: generated output and settings changes are lost when you exit.", MessageType.Warning);

            DrawGeneratorSection();
            if (generator == null) return;

            if (serializedGenerator == null || serializedGenerator.targetObject != generator)
                serializedGenerator = new SerializedObject(generator);
            serializedGenerator.Update();

            DrawRuleSetSection();
            DrawSettingsSection();
            DrawActionsSection();

            serializedGenerator.ApplyModifiedProperties();
        }

        private void DrawGeneratorSection()
        {
            Section("Scene Generator");

            EditorGUI.BeginChangeCheck();
            var picked = (WaveFunctionGenerator)EditorGUILayout.ObjectField(
                new GUIContent("Generator", "WaveFunctionGenerator component in the open scene."),
                generator, typeof(WaveFunctionGenerator), true);
            // Changing the generator alters the layout below, so end this GUI pass after each change.
            if (EditorGUI.EndChangeCheck())
            {
                SetGenerator(picked);
                GUIUtility.ExitGUI();
            }

            var selected = WaveFunctionEditorUtility.FromSelection();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Create New", "Add a GameObject with a WaveFunctionGenerator to the scene (undoable).")))
                {
                    SetGenerator(WaveFunctionEditorUtility.CreateGenerator());
                    GUIUtility.ExitGUI();
                }

                using (new EditorGUI.DisabledScope(selected == null || selected == generator))
                {
                    if (GUILayout.Button(new GUIContent("Use Selected", "Use the generator on the selected GameObject.")))
                    {
                        SetGenerator(selected);
                        GUIUtility.ExitGUI();
                    }
                }

                if (GUILayout.Button(new GUIContent("Find in Scene", "Pick the first generator found in the open scenes.")))
                {
                    var found = WaveFunctionEditorUtility.FindFirstInScene();
                    if (found != null) SetGenerator(found);
                    else ShowNotification(new GUIContent("No Wave Function Generator in the open scenes."));
                    GUIUtility.ExitGUI();
                }

                using (new EditorGUI.DisabledScope(generator == null))
                {
                    if (GUILayout.Button(new GUIContent("Select", "Select the generator in the Hierarchy.")))
                    {
                        Selection.activeGameObject = generator.gameObject;
                        EditorGUIUtility.PingObject(generator.gameObject);
                    }
                }
            }

            if (generator == null)
                EditorGUILayout.HelpBox("Create a generator, or select one in the Hierarchy, to continue.", MessageType.Info);
        }

        private void DrawRuleSetSection()
        {
            Section("Rule Set");

            var ruleSetProp = serializedGenerator.FindProperty(nameof(WaveFunctionGenerator.ruleSet));
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(ruleSetProp, new GUIContent("Rule Set", "Tiles, weights and edge labels."));
            if (EditorGUI.EndChangeCheck())
            {
                serializedGenerator.ApplyModifiedProperties();
                GUIUtility.ExitGUI();
            }
            var ruleSet = ruleSetProp.objectReferenceValue as WaveFunctionRuleSet;
            var sample = WaveFunctionEditorUtility.LoadSample();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Create New…", "Save a new rule set asset and assign it.")))
                {
                    var created = WaveFunctionEditorUtility.CreateRuleSetAsset();
                    if (created != null) ruleSetProp.objectReferenceValue = created;
                    serializedGenerator.ApplyModifiedProperties(); // ExitGUI skips the apply at the end of OnGUI.
                    GUIUtility.ExitGUI();
                }

                using (new EditorGUI.DisabledScope(sample == null || sample == ruleSet))
                {
                    if (GUILayout.Button(new GUIContent("Apply Sample", sample == null
                            ? "Sample asset not found at " + WaveFunctionEditorUtility.SampleAssetPath
                            : "Assign the starter floor/wall rule set.")))
                    {
                        ruleSetProp.objectReferenceValue = sample;
                        serializedGenerator.ApplyModifiedProperties();
                        GUIUtility.ExitGUI();
                    }
                }

                using (new EditorGUI.DisabledScope(ruleSet == null))
                {
                    if (GUILayout.Button(new GUIContent("Inspect", "Show the rule set in the Inspector.")))
                    {
                        Selection.activeObject = ruleSet;
                        EditorGUIUtility.PingObject(ruleSet);
                    }
                }
            }

            WaveFunctionEditorUtility.DrawIssues(WaveFunctionEditorUtility.Validate(ruleSet));

            if (ruleSet == null) return;

            if (ruleSet == sample)
                EditorGUILayout.HelpBox("This is the shared starter asset. Use Create New… > Copy of Sample to customise your own.", MessageType.None);

            showRules = EditorGUILayout.Foldout(showRules, $"Edit Tiles ({(ruleSet.tiles != null ? ruleSet.tiles.Length : 0)})", true);
            if (showRules)
            {
                UnityEditor.Editor.CreateCachedEditor(ruleSet, null, ref ruleSetEditor);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    ruleSetEditor.OnInspectorGUI();
            }
        }

        private void DrawSettingsSection()
        {
            Section("Settings");
            var so = serializedGenerator;
            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.width)));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.height)));

            var seedProp = so.FindProperty(nameof(WaveFunctionGenerator.seed));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(seedProp);
                if (GUILayout.Button(new GUIContent("Randomize", "Pick a new random seed."), GUILayout.Width(80)))
                    seedProp.intValue = Random.Range(int.MinValue, int.MaxValue);
            }

            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.maxAttempts)));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.spacing)));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.useXZPlane)), new GUIContent("Use XZ Plane", "Lay tiles on the ground plane (3D) instead of XY (2D)."));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.generateOnStart)));
        }

        private void DrawActionsSection()
        {
            Section("Generate");

            // Apply pending edits first so Generate uses what the user sees.
            serializedGenerator.ApplyModifiedProperties();

            bool canGenerate = WaveFunctionEditorUtility.CanGenerate(generator) && generator.ruleSet != null;
            bool hasOutput = WaveFunctionEditorUtility.HasOutput(generator);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!canGenerate))
                {
                    if (GUILayout.Button(new GUIContent("Generate", "Solve the layout and replace previous output (undoable)."), GUILayout.Height(28)))
                    {
                        WaveFunctionEditorUtility.Generate(generator);
                        GUIUtility.ExitGUI();
                    }
                }
                using (new EditorGUI.DisabledScope(!hasOutput))
                {
                    if (GUILayout.Button(new GUIContent("Clear", "Delete the generated output (undoable)."), GUILayout.Height(28)))
                    {
                        WaveFunctionEditorUtility.Clear(generator);
                        GUIUtility.ExitGUI();
                    }
                    if (GUILayout.Button(new GUIContent("Frame Output", "Select the output and frame it in the Scene view."), GUILayout.Height(28)))
                        WaveFunctionEditorUtility.FrameOutput(generator);
                }
            }

            WaveFunctionEditorUtility.DrawStatus(generator);
            if (hasOutput)
                EditorGUILayout.LabelField($"Current output: {generator.Output.childCount} tiles under \"{generator.Output.name}\".", EditorStyles.miniLabel);
        }

        // ---------------------------------------------------------------- Planet

        private void DrawPlanet()
        {
            EditorGUILayout.HelpBox(
                "Builds a sphere from a subdivided icosahedron and pushes each vertex out by layered seeded noise. " +
                "The mesh is rebuilt from the settings on load, so scenes stay small; use Save Mesh… to keep a fixed asset.",
                MessageType.None);

            if (EditorApplication.isPlaying)
                EditorGUILayout.HelpBox("Play Mode: settings changes are lost when you exit.", MessageType.Warning);

            Section("Scene Planet");
            EditorGUI.BeginChangeCheck();
            var picked = (ProceduralGenerationTool.Planets.ProceduralPlanet)EditorGUILayout.ObjectField(
                new GUIContent("Planet", "ProceduralPlanet component in the open scene."),
                planet, typeof(ProceduralGenerationTool.Planets.ProceduralPlanet), true);
            if (EditorGUI.EndChangeCheck())
            {
                SetPlanet(picked);
                GUIUtility.ExitGUI();
            }

            var selected = PlanetEditorUtility.FromSelection();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Create", "Add a planet with default settings to the scene (undoable).")))
                {
                    SetPlanet(PlanetEditorUtility.CreatePlanet());
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(selected == null || selected == planet))
                {
                    if (GUILayout.Button("Use Selected"))
                    {
                        SetPlanet(selected);
                        GUIUtility.ExitGUI();
                    }
                }
                if (GUILayout.Button("Find in Scene"))
                {
                    var found = PlanetEditorUtility.FindFirstInScene();
                    if (found != null) SetPlanet(found);
                    else ShowNotification(new GUIContent("No Procedural Planet in the open scenes."));
                    GUIUtility.ExitGUI();
                }
            }

            if (planet == null)
            {
                EditorGUILayout.HelpBox("Create a planet, or select one in the Hierarchy, to continue.", MessageType.Info);
                return;
            }

            if (serializedPlanet == null || serializedPlanet.targetObject != planet)
                serializedPlanet = new SerializedObject(planet);
            serializedPlanet.Update();

            Section("Settings");
            PlanetEditorUtility.DrawSettings(serializedPlanet);
            serializedPlanet.ApplyModifiedProperties();

            Section("Generate");
            PlanetEditorUtility.DrawActions(planet);
        }

        // ---------------------------------------------------------------- Legacy examples

        private void DrawExample(Example example)
        {
            EditorGUILayout.LabelField(example.description, EditorStyles.wordWrappedLabel);

            if (method == Method.ConnectedRooms && GUILayout.Button("Open Manual Room Editor", GUILayout.Height(26)))
            {
                if (!EditorApplication.ExecuteMenuItem(ManualRoomEditorMenu))
                    ShowNotification(new GUIContent("The Manual Room Editor is unavailable."));
                GUIUtility.ExitGUI();
            }

            Section("How to use");
            for (int i = 0; i < example.steps.Length; i++)
                EditorGUILayout.LabelField($"<b>{i + 1}.</b> {example.steps[i]}", stepStyle);

            Section("Example Scene");
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(example.scenePath);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("Scene", sceneAsset, typeof(SceneAsset), false);

            if (sceneAsset == null)
                EditorGUILayout.HelpBox("Example scene not found at " + example.scenePath, MessageType.Warning);
            else if (EditorApplication.isPlayingOrWillChangePlaymode)
                EditorGUILayout.HelpBox("Exit Play Mode to open the example scene.", MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(sceneAsset == null || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button(new GUIContent("Open Example Scene", "Prompts to save modified scenes first."), GUILayout.Height(26)))
                    {
                        OpenScene(example.scenePath);
                        GUIUtility.ExitGUI();
                    }
                }
                using (new EditorGUI.DisabledScope(sceneAsset == null))
                {
                    if (GUILayout.Button("Show in Project", GUILayout.Height(26)))
                        EditorGUIUtility.PingObject(sceneAsset);
                }
            }

            Section("Legacy Level Editor");
            if (GUILayout.Button("Open Legacy Level Editor", GUILayout.Height(26)))
                OpenLegacyEditor();
        }

        private static void OpenScene(string path)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(path)) return;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }

        private static void OpenLegacyEditor()
        {
            if (!EditorApplication.ExecuteMenuItem(LegacyEditorMenu))
                EditorUtility.DisplayDialog("Legacy Level Editor", $"Could not find the menu item \"{LegacyEditorMenu}\".", "OK");
        }

        private static void Section(string title)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            var rect = EditorGUILayout.GetControlRect(false, 1);
            EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.35f));
        }
    }
}
