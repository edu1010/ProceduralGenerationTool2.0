using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProceduralPlanet = ProceduralGenerationTool.Planets.ProceduralPlanet;
using ManualRoomWorkspace = ProceduralGenerationTool.ManualRooms.ManualRoomWorkspace;

namespace ProceduralGenerationTool.EditorTools
{
    /// <summary>Entry point for ProceduralGenerationTool2.0: pick a method, then follow its workflow.</summary>
    public sealed class ProceduralGenerationWindow : EditorWindow
    {
        private const string MenuRoot = "Tools/Procedural Generation/";
        private const string ManualRoomEditorMenu = MenuRoot + "Manual Room Editor";
        // Preferred paths for the dedicated 2D / 3D Wave Function Collapse editors. If they are not
        // registered, any "Wave Function"/"WFC" + "2D"/"3D" item under MenuRoot is used instead.
        private const string Wfc2DMenu = MenuRoot + "Wave Function Collapse 2D";
        private const string Wfc3DMenu = MenuRoot + "Wave Function Collapse 3D";
        private const string MethodPrefKey = "ProceduralGenerationTool.Window.Method";

        // Order is persisted in EditorPrefs; append new methods at the end.
        private enum Method
        {
            WaveFunctionCollapse,
            CellularAutomata,
            ConnectedRooms,
            RogueliteDungeon,
            Planet
        }

        private enum StatusKind { Ready, Idle, Warning, Error }

        private struct Status
        {
            public StatusKind kind;
            public string text;
            public Status(StatusKind kind, string text) { this.kind = kind; this.text = text; }
        }

        private struct MethodCard
        {
            public string label;
            public string shortLabel;
            public string[] icons;
            public string summary;
        }

        private struct Example
        {
            public TypeOfCreation creation;
            public string scenePath;
            public string[] steps;
        }

        private static readonly MethodCard[] cards =
        {
            new MethodCard
            {
                label = "Wave Function Collapse", shortLabel = "WFC",
                icons = new[] { "Grid Icon", "GridLayoutGroup Icon" },
                summary = "Tile layouts solved from edge-matching rules."
            },
            new MethodCard
            {
                label = "Cellular Automata", shortLabel = "Caves",
                icons = new[] { "Terrain Icon" },
                summary = "Organic caves smoothed from random noise."
            },
            new MethodCard
            {
                label = "Connected Rooms", shortLabel = "Rooms",
                icons = new[] { "Linked", "GridLayoutGroup Icon" },
                summary = "Rooms placed on a grid and joined by A* corridors."
            },
            new MethodCard
            {
                label = "Roguelite Dungeon", shortLabel = "Dungeon",
                icons = new[] { "Prefab Icon" },
                summary = "Dungeon built room by room from door-matched prefabs."
            },
            new MethodCard
            {
                label = "Planet", shortLabel = "Planet",
                icons = new[] { "ToolHandleGlobal", "SphereCollider Icon" },
                summary = "Noise-displaced icosphere with oceans, ridges and craters."
            }
        };

        // Indexed by (Method - 1) for the Level Editor based methods.
        private static readonly Example[] examples =
        {
            new Example
            {
                creation = TypeOfCreation.Automata,
                scenePath = "Assets/ProceduralGeneration/Scenes/ExempleAutomata.unity",
                steps = new[] { "Set grid size, steps and fill rate.", "Click <b>Generate level</b>." }
            },
            new Example
            {
                creation = TypeOfCreation.RoomsConnetedWithAStar,
                scenePath = "Assets/ProceduralGeneration/Scenes/ExempleRandoomRoomsWaveFunction.unity",
                steps = new[]
                {
                    "Set grid size and room size limits, then <b>Add Room</b> per room.",
                    "Click <b>Generate level</b>. For hand-built layouts use the <b>Manual Room Editor</b>."
                }
            },
            new Example
            {
                creation = TypeOfCreation.RogueLite,
                scenePath = "Assets/ProceduralGeneration/Scenes/ExempleDungeonRogueLite.unity",
                steps = new[] { "Assign <b>Dungeon Rules</b> and <b>Add Room</b> per room.", "Click <b>Generate level</b>." }
            }
        };

        private static readonly GUIContent[] dimensionTabs =
        {
            new GUIContent("2D (XY)", "Lay tiles on the XY plane."),
            new GUIContent("3D (XZ)", "Lay tiles on the XZ ground plane.")
        };

        [SerializeField] private Method method;
        [SerializeField] private WaveFunctionGenerator generator;
        [SerializeField] private bool showRules = true;
        [SerializeField] private bool showSteps = true;
        [SerializeField] private Vector2 scroll;
        [SerializeField] private ProceduralPlanet planet;

        private SerializedObject serializedGenerator;
        private SerializedObject serializedPlanet;
        private UnityEditor.Editor ruleSetEditor;

        private GUIStyle headerStyle;
        private GUIStyle stepStyle;
        private GUIStyle cardStyle;
        private GUIStyle cardSelectedStyle;
        private GUIStyle statusStyle;
        private GUIStyle footerStyle;

        private bool statsDirty = true;
        private int wfcCount, planetCount, workspaceCount, gameDataCount;

        private static HashSet<string> menuPaths;

        // ---------------------------------------------------------------- Menu

        [MenuItem(MenuRoot + "Open Tool Window", priority = 0)]
        public static void Open()
        {
            var window = GetWindow<ProceduralGenerationWindow>();
            window.minSize = new Vector2(320, 360);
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

        public static void OpenPlanet(ProceduralPlanet target)
        {
            Open();
            var window = GetWindow<ProceduralGenerationWindow>();
            window.SetMethod(Method.Planet);
            if (target != null) window.SetPlanet(target);
            else if (window.planet == null) window.SetPlanet(PlanetEditorUtility.FromSelection());
        }

        // Manual Room Editor (priority 2) and Level Editor (priority 3) register their own items.

        [MenuItem(MenuRoot + "Create Wave Function Generator", priority = 20)]
        private static void CreateGeneratorMenu()
        {
            var created = WaveFunctionEditorUtility.CreateGenerator();
            if (HasOpenInstances<ProceduralGenerationWindow>()) GetWindow<ProceduralGenerationWindow>().SetGenerator(created);
        }

        [MenuItem(MenuRoot + "Create Procedural Planet", priority = 21)]
        private static void CreatePlanetMenu()
        {
            var created = PlanetEditorUtility.CreatePlanet();
            if (HasOpenInstances<ProceduralGenerationWindow>()) GetWindow<ProceduralGenerationWindow>().SetPlanet(created);
        }

        // ---------------------------------------------------------------- Lifecycle

        private void OnEnable()
        {
            titleContent = new GUIContent("Procedural Generation", Icon("Grid Icon"));
            method = (Method)Mathf.Clamp(EditorPrefs.GetInt(MethodPrefKey, 0), 0, cards.Length - 1);
            Undo.undoRedoPerformed += Repaint;
            EditorSceneManager.activeSceneChangedInEditMode += OnSceneChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            if (generator == null) generator = WaveFunctionEditorUtility.FromSelection();
            if (planet == null) planet = PlanetEditorUtility.FromSelection();
            statsDirty = true;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;
            EditorSceneManager.activeSceneChangedInEditMode -= OnSceneChanged;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            if (ruleSetEditor != null) DestroyImmediate(ruleSetEditor);
            ruleSetEditor = null;
        }

        private void OnSceneChanged(UnityEngine.SceneManagement.Scene from, UnityEngine.SceneManagement.Scene to)
        {
            serializedGenerator = null;
            serializedPlanet = null;
            statsDirty = true;
            Repaint();
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            statsDirty = true;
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

        private void OnHierarchyChange()
        {
            statsDirty = true;
            Repaint();
        }

        private void OnFocus() => statsDirty = true;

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

        private void SetPlanet(ProceduralPlanet value)
        {
            if (value != null && !PlanetEditorUtility.IsSceneObject(value))
            {
                ShowNotification(new GUIContent("Use a planet in the scene, not a prefab asset."));
                return;
            }
            planet = value;
            serializedPlanet = null;
        }

        // ---------------------------------------------------------------- GUI

        private void InitStyles()
        {
            if (headerStyle != null) return;
            headerStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 14, alignment = TextAnchor.MiddleLeft };
            stepStyle = new GUIStyle(EditorStyles.wordWrappedLabel) { richText = true };
            cardStyle = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleLeft,
                imagePosition = ImagePosition.ImageLeft,
                padding = new RectOffset(8, 6, 4, 4),
                margin = new RectOffset(0, 0, 0, 0),
                clipping = TextClipping.Clip
            };
            cardSelectedStyle = new GUIStyle(cardStyle) { fontStyle = FontStyle.Bold };
            statusStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { alignment = TextAnchor.MiddleLeft, imagePosition = ImagePosition.ImageLeft };
            footerStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
        }

        private void OnGUI()
        {
            InitStyles();
            if (Event.current.type == EventType.Layout) RefreshSceneStats();

            DrawToolbar();
            DrawMethodPicker();
            DrawMethodHeader();

            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.Space(2);
            switch (method)
            {
                case Method.WaveFunctionCollapse: DrawWaveFunction(); break;
                case Method.Planet: DrawPlanet(); break;
                default: DrawExample(examples[(int)method - 1]); break;
            }
            EditorGUILayout.Space(8);
            EditorGUILayout.EndScrollView();

            DrawFooter();
        }

        private void DrawToolbar()
        {
            bool compact = position.width < 440;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(!MenuExists(ManualRoomEditorMenu)))
                {
                    if (ToolbarButton("Manual Rooms", "editicon.sml", "Open the Manual Room Editor.", compact))
                        RunMenu(ManualRoomEditorMenu);
                }

                if (ToolbarButton("Level Editor", "UnityEditor.SceneHierarchyWindow", "Open the Level Editor (automata, connected rooms, roguelite).", compact))
                {
                    global::CustomEditor.Open();
                    GUIUtility.ExitGUI();
                }

                string wfc2D = FindWfcMenu(Wfc2DMenu, "2D");
                string wfc3D = FindWfcMenu(Wfc3DMenu, "3D");
                if (wfc2D != null && ToolbarButton("WFC 2D", "Grid Icon", "Open the 2D Wave Function Collapse editor.", compact))
                    RunMenu(wfc2D);
                if (wfc3D != null && ToolbarButton("WFC 3D", "GridLayoutGroup Icon", "Open the 3D Wave Function Collapse editor.", compact))
                    RunMenu(wfc3D);

                GUILayout.FlexibleSpace();

                if (ToolbarButton(null, "Refresh", "Refresh scene status and editor shortcuts.", true))
                {
                    menuPaths = null;
                    statsDirty = true;
                }
            }
        }

        private void DrawMethodPicker()
        {
            EditorGUILayout.Space(6);

            int count = cards.Length;
            float available = position.width - 12f;
            int columns = Mathf.Clamp(Mathf.FloorToInt(available / 150f), 1, count);
            int rows = Mathf.CeilToInt(count / (float)columns);
            columns = Mathf.CeilToInt(count / (float)rows); // balance rows, e.g. 3 + 2 instead of 4 + 1

            const float cellHeight = 28f, gap = 3f;
            Rect area = GUILayoutUtility.GetRect(available, rows * cellHeight + (rows - 1) * gap, GUILayout.ExpandWidth(true));
            area.xMin += 6f;
            area.xMax -= 6f;
            float cellWidth = (area.width - (columns - 1) * gap) / columns;
            bool shortLabels = cellWidth < 128f;

            EditorGUIUtility.SetIconSize(new Vector2(16, 16));
            for (int i = 0; i < count; i++)
            {
                int row = i / columns, col = i % columns;
                var cell = new Rect(area.x + col * (cellWidth + gap), area.y + row * (cellHeight + gap), cellWidth, cellHeight);
                bool selected = i == (int)method;
                var card = cards[i];
                var content = new GUIContent(" " + (shortLabels ? card.shortLabel : card.label), Icon(card.icons), card.label + ": " + card.summary);
                if (GUI.Toggle(cell, selected, content, selected ? cardSelectedStyle : cardStyle) && !selected)
                {
                    SetMethod((Method)i);
                    GUI.FocusControl(null);
                }
            }
            EditorGUIUtility.SetIconSize(Vector2.zero);
        }

        private void DrawMethodHeader()
        {
            var card = cards[(int)method];
            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(6);
                var icon = Icon(card.icons);
                if (icon != null) GUILayout.Label(icon, GUILayout.Width(20), GUILayout.Height(20));
                GUILayout.Label(card.label, headerStyle, GUILayout.Height(20));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(6);
                GUILayout.Label(card.summary, EditorStyles.wordWrappedMiniLabel);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(4);
                DrawStatus(GetStatus());
                GUILayout.Space(4);
            }
        }

        private void DrawStatus(Status status)
        {
            string icon;
            switch (status.kind)
            {
                case StatusKind.Ready: icon = "TestPassed"; break;
                case StatusKind.Warning: icon = "console.warnicon.sml"; break;
                case StatusKind.Error: icon = "console.erroricon.sml"; break;
                default: icon = "console.infoicon.sml"; break;
            }
            EditorGUIUtility.SetIconSize(new Vector2(16, 16));
            using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                GUILayout.Label(new GUIContent(" " + status.text, Icon(icon, "console.infoicon.sml")), statusStyle);
            EditorGUIUtility.SetIconSize(Vector2.zero);
        }

        private void DrawFooter()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            string sceneName = string.IsNullOrEmpty(scene.name) ? "Untitled" : scene.name;
            if (scene.isDirty) sceneName += "*";

            string stats = position.width < 400
                ? $"WFC {wfcCount} · Planets {planetCount} · Rooms {workspaceCount}"
                : $"WFC {wfcCount} · Planets {planetCount} · Room workspaces {workspaceCount} · GameData {gameDataCount}";

            EditorGUIUtility.SetIconSize(new Vector2(14, 14));
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                string mode = EditorApplication.isPlaying ? "  (Play Mode)" : "";
                GUILayout.Label(new GUIContent(" " + sceneName + mode, Icon("SceneAsset Icon"), scene.path), footerStyle, GUILayout.MinWidth(60));
                GUILayout.FlexibleSpace();
                GUILayout.Label(new GUIContent(stats, "Components in the open scenes."), footerStyle);
            }
            EditorGUIUtility.SetIconSize(Vector2.zero);
        }

        private Status GetStatus()
        {
            switch (method)
            {
                case Method.WaveFunctionCollapse: return GetWaveFunctionStatus();
                case Method.Planet: return GetPlanetStatus();
                default: return GetLevelEditorStatus();
            }
        }

        private Status GetWaveFunctionStatus()
        {
            if (generator == null)
                return new Status(StatusKind.Warning, wfcCount > 0 ? $"No generator selected ({wfcCount} in scene)." : "No generator in the scene.");
            if (generator.ruleSet == null)
                return new Status(StatusKind.Warning, $"\"{generator.name}\" has no rule set.");
            if (WaveFunctionEditorUtility.TryGetStatus(generator, out var last) && !last.success)
                return new Status(StatusKind.Error, last.message);

            string dims = $"{generator.width}×{generator.height} {(generator.useXZPlane ? "3D" : "2D")}";
            if (WaveFunctionEditorUtility.HasOutput(generator))
                return new Status(StatusKind.Ready, $"{generator.Output.childCount} tiles · {dims} · seed {generator.seed}");
            return new Status(StatusKind.Idle, $"Ready to generate · {dims}");
        }

        private Status GetPlanetStatus()
        {
            if (planet == null)
                return new Status(StatusKind.Warning, planetCount > 0 ? $"No planet selected ({planetCount} in scene)." : "No planet in the scene.");
            if (!planet.HasOutput)
                return new Status(StatusKind.Idle, $"\"{planet.name}\" is not generated yet.");
            var mesh = planet.CurrentMesh;
            string verts = mesh != null ? $"{mesh.vertexCount:N0} vertices" : "Generated";
            return new Status(StatusKind.Ready, verts + (planet.IsUsingBakedMesh ? " · baked mesh" : ""));
        }

        private Status GetLevelEditorStatus()
        {
            bool editorOpen = HasOpenInstances<global::CustomEditor>();
            string suffix = method == Method.ConnectedRooms && workspaceCount > 0 ? $" · {workspaceCount} manual workspace(s)" : "";
            if (gameDataCount > 0)
                return new Status(StatusKind.Ready, "Level generated (GameData in scene)" + suffix);
            return new Status(StatusKind.Idle, (editorOpen ? "Level Editor is open" : "Generate from the Level Editor") + suffix);
        }

        private void RefreshSceneStats()
        {
            if (!statsDirty) return;
            statsDirty = false;
            wfcCount = Object.FindObjectsByType<WaveFunctionGenerator>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            planetCount = Object.FindObjectsByType<ProceduralPlanet>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            workspaceCount = Object.FindObjectsByType<ManualRoomWorkspace>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
            gameDataCount = Object.FindObjectsByType<GameData>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        }

        // ---------------------------------------------------------------- Wave Function Collapse

        private void DrawWaveFunction()
        {
            if (EditorApplication.isPlaying)
                EditorGUILayout.HelpBox("Play Mode: output and setting changes are lost on exit.", MessageType.Warning);

            DrawDedicatedWfcEditors();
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

        private void DrawDedicatedWfcEditors()
        {
            string wfc2D = FindWfcMenu(Wfc2DMenu, "2D");
            string wfc3D = FindWfcMenu(Wfc3DMenu, "3D");
            if (wfc2D == null && wfc3D == null) return;

            Section("Dedicated Editors");
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(wfc2D == null))
                {
                    if (IconButton("2D Editor", "Grid Icon", "Open the 2D Wave Function Collapse editor.", GUILayout.Height(24)))
                        RunMenu(wfc2D);
                }
                using (new EditorGUI.DisabledScope(wfc3D == null))
                {
                    if (IconButton("3D Editor", "GridLayoutGroup Icon", "Open the 3D Wave Function Collapse editor.", GUILayout.Height(24)))
                        RunMenu(wfc3D);
                }
            }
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
                if (IconButton("Create", "Toolbar Plus", "Add a GameObject with a WaveFunctionGenerator to the scene (undoable)."))
                {
                    SetGenerator(WaveFunctionEditorUtility.CreateGenerator());
                    statsDirty = true;
                    GUIUtility.ExitGUI();
                }

                using (new EditorGUI.DisabledScope(selected == null || selected == generator))
                {
                    if (IconButton("Use Selected", null, "Use the generator on the selected GameObject."))
                    {
                        SetGenerator(selected);
                        GUIUtility.ExitGUI();
                    }
                }

                if (IconButton("Find", "Search Icon", "Pick the first generator found in the open scenes."))
                {
                    var found = WaveFunctionEditorUtility.FindFirstInScene();
                    if (found != null) SetGenerator(found);
                    else ShowNotification(new GUIContent("No Wave Function Generator in the open scenes."));
                    GUIUtility.ExitGUI();
                }

                using (new EditorGUI.DisabledScope(generator == null))
                {
                    if (IconButton("Select", null, "Select the generator in the Hierarchy."))
                    {
                        Selection.activeGameObject = generator.gameObject;
                        EditorGUIUtility.PingObject(generator.gameObject);
                    }
                }
            }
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
                if (IconButton("New…", "Toolbar Plus", "Save a new rule set asset and assign it."))
                {
                    var created = WaveFunctionEditorUtility.CreateRuleSetAsset();
                    if (created != null) ruleSetProp.objectReferenceValue = created;
                    serializedGenerator.ApplyModifiedProperties(); // ExitGUI skips the apply at the end of OnGUI.
                    GUIUtility.ExitGUI();
                }

                using (new EditorGUI.DisabledScope(sample == null || sample == ruleSet))
                {
                    if (IconButton("Use Sample", null, sample == null
                            ? "Sample asset not found at " + WaveFunctionEditorUtility.SampleAssetPath
                            : "Assign the starter floor/wall rule set."))
                    {
                        ruleSetProp.objectReferenceValue = sample;
                        serializedGenerator.ApplyModifiedProperties();
                        GUIUtility.ExitGUI();
                    }
                }

                using (new EditorGUI.DisabledScope(ruleSet == null))
                {
                    if (IconButton("Inspect", "UnityEditor.InspectorWindow", "Show the rule set in the Inspector."))
                    {
                        Selection.activeObject = ruleSet;
                        EditorGUIUtility.PingObject(ruleSet);
                    }
                }
            }

            WaveFunctionEditorUtility.DrawIssues(WaveFunctionEditorUtility.Validate(ruleSet));

            if (ruleSet == null) return;

            if (ruleSet == sample)
                EditorGUILayout.HelpBox("Shared starter asset. Use New… > Copy of Sample to customise.", MessageType.None);

            showRules = EditorGUILayout.Foldout(showRules, $"Tiles ({(ruleSet.tiles != null ? ruleSet.tiles.Length : 0)})", true);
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

            var planeProp = so.FindProperty(nameof(WaveFunctionGenerator.useXZPlane));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Dimension", "2D lays tiles on XY; 3D lays them on the XZ ground plane."));
                int current = planeProp.boolValue ? 1 : 0;
                int picked = GUILayout.Toolbar(current, dimensionTabs);
                if (picked != current) planeProp.boolValue = picked == 1;
            }

            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.width)));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.height)));

            var seedProp = so.FindProperty(nameof(WaveFunctionGenerator.seed));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(seedProp);
                if (IconButton(null, "Refresh", "Pick a new random seed.", GUILayout.Width(28)))
                    seedProp.intValue = Random.Range(int.MinValue, int.MaxValue);
            }

            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.maxAttempts)));
            EditorGUILayout.PropertyField(so.FindProperty(nameof(WaveFunctionGenerator.spacing)));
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
                    if (IconButton("Generate", "PlayButton", "Solve the layout and replace previous output (undoable).", GUILayout.Height(28)))
                    {
                        WaveFunctionEditorUtility.Generate(generator);
                        statsDirty = true;
                        GUIUtility.ExitGUI();
                    }
                }
                using (new EditorGUI.DisabledScope(!hasOutput))
                {
                    if (IconButton("Clear", "TreeEditor.Trash", "Delete the generated output (undoable).", GUILayout.Height(28)))
                    {
                        WaveFunctionEditorUtility.Clear(generator);
                        GUIUtility.ExitGUI();
                    }
                    if (IconButton("Frame", "ViewToolZoom", "Select the output and frame it in the Scene view.", GUILayout.Height(28)))
                        WaveFunctionEditorUtility.FrameOutput(generator);
                }
            }

            WaveFunctionEditorUtility.DrawStatus(generator);
        }

        // ---------------------------------------------------------------- Planet

        private void DrawPlanet()
        {
            if (EditorApplication.isPlaying)
                EditorGUILayout.HelpBox("Play Mode: setting changes are lost on exit.", MessageType.Warning);

            Section("Scene Planet");
            EditorGUI.BeginChangeCheck();
            var picked = (ProceduralPlanet)EditorGUILayout.ObjectField(
                new GUIContent("Planet", "ProceduralPlanet component in the open scene."),
                planet, typeof(ProceduralPlanet), true);
            if (EditorGUI.EndChangeCheck())
            {
                SetPlanet(picked);
                GUIUtility.ExitGUI();
            }

            var selected = PlanetEditorUtility.FromSelection();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (IconButton("Create", "Toolbar Plus", "Add a planet with default settings to the scene (undoable)."))
                {
                    SetPlanet(PlanetEditorUtility.CreatePlanet());
                    statsDirty = true;
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(selected == null || selected == planet))
                {
                    if (IconButton("Use Selected", null, "Use the planet on the selected GameObject."))
                    {
                        SetPlanet(selected);
                        GUIUtility.ExitGUI();
                    }
                }
                if (IconButton("Find", "Search Icon", "Pick the first planet found in the open scenes."))
                {
                    var found = PlanetEditorUtility.FindFirstInScene();
                    if (found != null) SetPlanet(found);
                    else ShowNotification(new GUIContent("No Procedural Planet in the open scenes."));
                    GUIUtility.ExitGUI();
                }
            }

            if (planet == null) return;

            if (serializedPlanet == null || serializedPlanet.targetObject != planet)
                serializedPlanet = new SerializedObject(planet);
            serializedPlanet.Update();

            Section("Settings");
            PlanetEditorUtility.DrawSettings(serializedPlanet);
            serializedPlanet.ApplyModifiedProperties();

            Section("Generate");
            PlanetEditorUtility.DrawActions(planet);
        }

        // ---------------------------------------------------------------- Level Editor methods

        private void DrawExample(Example example)
        {
            Section("Level Editor");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (IconButton("Open in Level Editor", "UnityEditor.SceneHierarchyWindow",
                        $"Open the Level Editor with {cards[(int)method].label} preselected.", GUILayout.Height(28)))
                {
                    global::CustomEditor.Open(example.creation);
                    GUIUtility.ExitGUI();
                }

                if (method == Method.ConnectedRooms)
                {
                    using (new EditorGUI.DisabledScope(!MenuExists(ManualRoomEditorMenu)))
                    {
                        if (IconButton("Manual Room Editor", "editicon.sml", "Create and edit rooms and corridors by hand.", GUILayout.Height(28)))
                            RunMenu(ManualRoomEditorMenu);
                    }
                }
            }

            showSteps = EditorGUILayout.Foldout(showSteps, "Steps", true);
            if (showSteps)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    for (int i = 0; i < example.steps.Length; i++)
                        EditorGUILayout.LabelField($"<b>{i + 1}.</b> {example.steps[i]}", stepStyle);
                }
            }

            Section("Example Scene");
            var sceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(example.scenePath);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("Scene", sceneAsset, typeof(SceneAsset), false);

            if (sceneAsset == null)
            {
                EditorGUILayout.HelpBox("Example scene not found at " + example.scenePath, MessageType.Warning);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (IconButton("Open Scene", "SceneAsset Icon", EditorApplication.isPlayingOrWillChangePlaymode
                            ? "Exit Play Mode to open the example scene."
                            : "Open the example scene. Prompts to save modified scenes first."))
                    {
                        OpenScene(example.scenePath);
                        GUIUtility.ExitGUI();
                    }
                }
                if (IconButton("Show in Project", "Project", "Ping the scene asset in the Project window."))
                    EditorGUIUtility.PingObject(sceneAsset);
            }
        }

        private static void OpenScene(string path)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (!File.Exists(path)) return;
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        }

        // ---------------------------------------------------------------- Helpers

        private static void Section(string title)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            var rect = EditorGUILayout.GetControlRect(false, 1);
            EditorGUI.DrawRect(rect, new Color(0.5f, 0.5f, 0.5f, 0.35f));
        }

        /// <summary>Loads the first built-in editor icon that exists (skin-aware); null if none do.</summary>
        private static Texture Icon(params string[] names)
        {
            if (names == null) return null;
            foreach (var name in names)
            {
                if (string.IsNullOrEmpty(name)) continue;
                if (EditorGUIUtility.isProSkin && !name.StartsWith("d_"))
                {
                    var dark = EditorGUIUtility.FindTexture("d_" + name);
                    if (dark != null) return dark;
                }
                var tex = EditorGUIUtility.FindTexture(name);
                if (tex != null) return tex;
            }
            return null;
        }

        private static GUIContent IconContent(string text, string icon, string tooltip)
        {
            var tex = Icon(icon);
            if (string.IsNullOrEmpty(text)) return tex != null ? new GUIContent(tex, tooltip) : new GUIContent("•", tooltip);
            return new GUIContent(tex != null ? " " + text : text, tex, tooltip);
        }

        private static bool IconButton(string text, string icon, string tooltip, params GUILayoutOption[] options)
        {
            EditorGUIUtility.SetIconSize(new Vector2(16, 16));
            bool clicked = GUILayout.Button(IconContent(text, icon, tooltip), options);
            EditorGUIUtility.SetIconSize(Vector2.zero);
            return clicked;
        }

        private static bool ToolbarButton(string text, string icon, string tooltip, bool iconOnly)
        {
            var content = IconContent(iconOnly && Icon(icon) != null ? null : text, icon, tooltip);
            EditorGUIUtility.SetIconSize(new Vector2(14, 14));
            bool clicked = GUILayout.Button(content, EditorStyles.toolbarButton);
            EditorGUIUtility.SetIconSize(Vector2.zero);
            return clicked;
        }

        private void RunMenu(string path)
        {
            if (string.IsNullOrEmpty(path) || !EditorApplication.ExecuteMenuItem(path))
                ShowNotification(new GUIContent("Editor unavailable."));
            GUIUtility.ExitGUI();
        }

        /// <summary>Menu item paths registered with [MenuItem], shortcut suffixes removed. Rebuilt after each domain reload.</summary>
        private static HashSet<string> MenuPaths
        {
            get
            {
                if (menuPaths != null) return menuPaths;
                menuPaths = new HashSet<string>();
                foreach (var m in TypeCache.GetMethodsWithAttribute<MenuItem>())
                {
                    foreach (var attribute in m.GetCustomAttributes(typeof(MenuItem), false))
                    {
                        var item = (MenuItem)attribute;
                        if (item.validate || string.IsNullOrEmpty(item.menuItem)) continue;
                        menuPaths.Add(StripShortcut(item.menuItem));
                    }
                }
                return menuPaths;
            }
        }

        private static string StripShortcut(string path)
        {
            int space = path.LastIndexOf(' ');
            if (space > 0 && space + 1 < path.Length && "%#&_".IndexOf(path[space + 1]) >= 0)
                return path.Substring(0, space);
            return path;
        }

        private static bool MenuExists(string path) => MenuPaths.Contains(path);

        private static string FindWfcMenu(string preferred, string dimension)
        {
            if (MenuExists(preferred)) return preferred;
            foreach (var path in MenuPaths)
            {
                if (!path.StartsWith(MenuRoot) || path.StartsWith(MenuRoot + "Create")) continue;
                bool isWfc = path.Contains("Wave Function") || path.Contains("WFC");
                if (isWfc && path.Contains(dimension)) return path;
            }
            return null;
        }
    }
}
