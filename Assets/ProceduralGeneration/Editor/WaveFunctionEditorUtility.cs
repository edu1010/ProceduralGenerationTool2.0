using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools
{
    /// <summary>Shared Wave Function Collapse actions used by the tool window and the custom inspector.</summary>
    internal static class WaveFunctionEditorUtility
    {
        /// <summary>Built-in starter rule sets. The 2D one is the original sprite sample.</summary>
        public enum SampleKind
        {
            Sprites2D,
            Modular3D,
        }

        /// <summary>Path of the original 2D sprite sample (kept for existing callers).</summary>
        public const string SampleAssetPath = "Assets/ProceduralGeneration/Resources/Wave Function Sample.asset";
        private const string SampleResourceName = "Wave Function Sample";

        /// <summary>Modular 3D floor/corridor kit laid out on XZ with 2 x 2 unit cells.</summary>
        public const string Sample3DAssetPath = "Assets/ProceduralGeneration/Resources/Wfc3D/Wave Function 3D Sample.asset";
        private const string Sample3DResourceName = "Wfc3D/Wave Function 3D Sample";

        // Fallback layouts when a sample asset carries no layout hint.
        private static readonly Vector2 Sample2DSpacing = Vector2.one;
        private static readonly Vector2 Sample3DSpacing = new Vector2(2f, 2f);

        public struct Status
        {
            public bool success;
            public string message;
        }

        public struct Issue
        {
            public MessageType type;
            public string message;
        }

        private static readonly Dictionary<int, Status> statuses = new Dictionary<int, Status>();
        private static readonly string[] directionNames = { "north", "east", "south", "west" };

        /// <summary>The original 2D sprite sample.</summary>
        public static WaveFunctionRuleSet LoadSample()
        {
            return LoadSample(SampleKind.Sprites2D);
        }

        /// <summary>Loads a starter rule set by path, falling back to Resources if the asset was moved.</summary>
        public static WaveFunctionRuleSet LoadSample(SampleKind kind)
        {
            string path = SamplePath(kind);
            var sample = AssetDatabase.LoadAssetAtPath<WaveFunctionRuleSet>(path);
            if (sample == null)
                sample = Resources.Load<WaveFunctionRuleSet>(kind == SampleKind.Modular3D ? Sample3DResourceName : SampleResourceName);
            return sample;
        }

        public static string SamplePath(SampleKind kind)
        {
            return kind == SampleKind.Modular3D ? Sample3DAssetPath : SampleAssetPath;
        }

        public static string SampleLabel(SampleKind kind)
        {
            return kind == SampleKind.Modular3D ? "3D Sample" : "2D Sample";
        }

        /// <summary>True for either shared starter asset (edits to it affect every user of the sample).</summary>
        public static bool IsSample(WaveFunctionRuleSet ruleSet)
        {
            return ruleSet != null && (ruleSet == LoadSample(SampleKind.Sprites2D) || ruleSet == LoadSample(SampleKind.Modular3D));
        }

        /// <summary>Spacing and plane a sample should be generated with. The asset's layout hint wins when present.</summary>
        public static void GetSampleLayout(SampleKind kind, WaveFunctionRuleSet sample, out Vector2 spacing, out bool useXZPlane)
        {
            if (sample != null && sample.TryGetLayoutHint(out spacing, out useXZPlane)) return;
            spacing = kind == SampleKind.Modular3D ? Sample3DSpacing : Sample2DSpacing;
            useXZPlane = kind == SampleKind.Modular3D;
        }

        /// <summary>
        /// Assigns a sample rule set together with its spacing and plane as one undo step.
        /// Works on multi-object SerializedObjects. Returns false when the sample asset is missing.
        /// </summary>
        public static bool ApplySample(SerializedObject generatorObject, SampleKind kind)
        {
            if (generatorObject == null) return false;
            var sample = LoadSample(kind);
            if (sample == null)
            {
                Debug.LogWarning($"Wave Function Collapse: {SampleLabel(kind)} asset not found at {SamplePath(kind)}.");
                return false;
            }
            GetSampleLayout(kind, sample, out var spacing, out bool xz);

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            // No Update(): the caller may hold pending edits in this SerializedObject; they are applied together.
            generatorObject.FindProperty(nameof(WaveFunctionGenerator.ruleSet)).objectReferenceValue = sample;
            generatorObject.FindProperty(nameof(WaveFunctionGenerator.spacing)).vector2Value = spacing;
            generatorObject.FindProperty(nameof(WaveFunctionGenerator.useXZPlane)).boolValue = xz;
            generatorObject.FindProperty(nameof(WaveFunctionGenerator.buildNavigation)).boolValue = xz;
            generatorObject.ApplyModifiedProperties();
            Undo.SetCurrentGroupName($"Apply Wave Function {SampleLabel(kind)}");
            Undo.CollapseUndoOperations(group);
            return true;
        }

        public static bool ApplySample(WaveFunctionGenerator generator, SampleKind kind)
        {
            return generator != null && ApplySample(new SerializedObject(generator), kind);
        }

        /// <summary>True when every target already uses the sample with its recommended layout.</summary>
        public static bool IsSampleApplied(SerializedObject generatorObject, SampleKind kind)
        {
            var sample = LoadSample(kind);
            if (generatorObject == null || sample == null) return false;
            GetSampleLayout(kind, sample, out var spacing, out bool xz);
            var ruleSetProp = generatorObject.FindProperty(nameof(WaveFunctionGenerator.ruleSet));
            return !ruleSetProp.hasMultipleDifferentValues && ruleSetProp.objectReferenceValue == sample &&
                   LayoutMatches(generatorObject, spacing, xz);
        }

        private static bool LayoutMatches(SerializedObject generatorObject, Vector2 spacing, bool xz)
        {
            var spacingProp = generatorObject.FindProperty(nameof(WaveFunctionGenerator.spacing));
            var planeProp = generatorObject.FindProperty(nameof(WaveFunctionGenerator.useXZPlane));
            if (spacingProp.hasMultipleDifferentValues || planeProp.hasMultipleDifferentValues) return false;
            Vector2 current = spacingProp.vector2Value;
            return planeProp.boolValue == xz &&
                   Mathf.Approximately(current.x, spacing.x) && Mathf.Approximately(current.y, spacing.y);
        }

        /// <summary>
        /// Draws "Apply 2D Sample" / "Apply 3D Sample" buttons for a generator SerializedObject (single or multi-target).
        /// Clicking applies rule set, spacing and plane in one undo step, then exits the GUI pass.
        /// Shared by the custom inspector and the Procedural Generation window.
        /// </summary>
        public static void DrawSampleOptions(SerializedObject generatorObject)
        {
            if (generatorObject == null) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent("Samples", "Starter rule sets with matching spacing and plane."));
                DrawSampleButton(generatorObject, SampleKind.Sprites2D,
                    "Sprite floor/wall tiles on the XY plane, 1 x 1 spacing.");
                DrawSampleButton(generatorObject, SampleKind.Modular3D,
                    "Walkable stone floors, corridors, junctions and rock on the XZ plane, 2 x 2 spacing.");
            }
        }

        private static void DrawSampleButton(SerializedObject generatorObject, SampleKind kind, string description)
        {
            var sample = LoadSample(kind);
            bool applied = sample != null && IsSampleApplied(generatorObject, kind);
            string tooltip = sample == null ? $"Sample asset not found at {SamplePath(kind)}."
                : applied ? $"Already using the {SampleLabel(kind)}. {description}"
                : $"Assign the {SampleLabel(kind)} and its layout (undoable). {description}";
            using (new EditorGUI.DisabledScope(sample == null || applied))
            {
                if (GUILayout.Button(new GUIContent("Apply " + SampleLabel(kind), tooltip)))
                {
                    ApplySample(generatorObject, kind);
                    GUIUtility.ExitGUI();
                }
            }
        }

        /// <summary>
        /// When the assigned rule set carries a layout hint that the generator does not match, shows a warning with a
        /// one-click undoable fix. Clicking the fix applies the SerializedObject and exits the GUI pass.
        /// </summary>
        public static void DrawLayoutHint(SerializedObject generatorObject)
        {
            if (generatorObject == null) return;
            var ruleSetProp = generatorObject.FindProperty(nameof(WaveFunctionGenerator.ruleSet));
            if (ruleSetProp.hasMultipleDifferentValues) return;
            var ruleSet = ruleSetProp.objectReferenceValue as WaveFunctionRuleSet;
            if (ruleSet == null || !ruleSet.TryGetLayoutHint(out var spacing, out bool xz)) return;
            if (LayoutMatches(generatorObject, spacing, xz)) return;

            EditorGUILayout.HelpBox(
                $"'{ruleSet.name}' was authored for {(xz ? "the XZ plane (3D)" : "the XY plane (2D)")} with " +
                $"{spacing.x:0.###} x {spacing.y:0.###} spacing. Tiles may overlap, leave gaps or stand on end otherwise.",
                MessageType.Warning);
            if (GUILayout.Button(new GUIContent("Use Rule Set Layout", "Set spacing and plane from the rule set's layout hint (undoable).")))
            {
                Undo.IncrementCurrentGroup();
                int group = Undo.GetCurrentGroup();
                generatorObject.FindProperty(nameof(WaveFunctionGenerator.spacing)).vector2Value = spacing;
                generatorObject.FindProperty(nameof(WaveFunctionGenerator.useXZPlane)).boolValue = xz;
                generatorObject.ApplyModifiedProperties();
                Undo.SetCurrentGroupName("Use Wave Function Rule Set Layout");
                Undo.CollapseUndoOperations(group);
                GUIUtility.ExitGUI();
            }
        }

        /// <summary>True when the generator lives in a scene (or prefab stage) and can safely spawn output.</summary>
        public static bool CanGenerate(WaveFunctionGenerator generator)
        {
            return generator != null && !EditorUtility.IsPersistent(generator);
        }

        /// <summary>Creates a generator preconfigured with the 2D sample (original behaviour).</summary>
        public static WaveFunctionGenerator CreateGenerator()
        {
            return CreateGenerator(SampleKind.Sprites2D);
        }

        /// <summary>Creates a generator in the active scene/stage with the given sample and its layout, as one undo step.</summary>
        public static WaveFunctionGenerator CreateGenerator(SampleKind kind)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();

            // ObjectFactory registers the created object with Undo and places it in the active scene/stage.
            string name = kind == SampleKind.Modular3D ? "Wave Function Generator 3D" : "Wave Function Generator";
            var go = ObjectFactory.CreateGameObject(name, typeof(WaveFunctionGenerator));
            var generator = go.GetComponent<WaveFunctionGenerator>();

            if (LoadSample(kind) != null) ApplySample(generator, kind);

            Undo.SetCurrentGroupName(kind == SampleKind.Modular3D ? "Create 3D Wave Function Generator" : "Create Wave Function Generator");
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            return generator;
        }

        [MenuItem("GameObject/Procedural Generation/Wave Function Generator (2D Sample)", false, 12)]
        private static void CreateGenerator2DMenu()
        {
            CreateGenerator(SampleKind.Sprites2D);
        }

        [MenuItem("GameObject/Procedural Generation/Wave Function Generator (3D Sample)", false, 13)]
        private static void CreateGenerator3DMenu()
        {
            CreateGenerator(SampleKind.Modular3D);
        }

        public static WaveFunctionGenerator FindFirstInScene()
        {
            var all = Object.FindObjectsByType<WaveFunctionGenerator>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID);
            return all.Length > 0 ? all[0] : null;
        }

        public static WaveFunctionGenerator FromSelection()
        {
            var go = Selection.activeGameObject;
            if (go == null || EditorUtility.IsPersistent(go)) return null;
            return go.GetComponentInParent<WaveFunctionGenerator>(true);
        }

        /// <summary>Assigns through SerializedObject so the change is undoable and prefab overrides are recorded.</summary>
        public static void AssignRuleSet(WaveFunctionGenerator generator, WaveFunctionRuleSet ruleSet)
        {
            if (generator == null) return;
            var so = new SerializedObject(generator);
            so.FindProperty(nameof(WaveFunctionGenerator.ruleSet)).objectReferenceValue = ruleSet;
            so.ApplyModifiedProperties();
        }

        /// <summary>Prompts for a location and creates either an empty rule set or a copy of the sample.</summary>
        public static WaveFunctionRuleSet CreateRuleSetAsset()
        {
            var sample2D = LoadSample(SampleKind.Sprites2D);
            var sample3D = LoadSample(SampleKind.Modular3D);
            WaveFunctionRuleSet sample = null;
            if (sample2D != null || sample3D != null)
            {
                int choice = EditorUtility.DisplayDialogComplex(
                    "New Wave Function Rule Set",
                    "Start from a copy of a sample rule set or from an empty rule set?",
                    "Copy of Sample", "Cancel", "Empty");
                if (choice == 1) return null;
                if (choice == 0)
                {
                    sample = sample2D != null ? sample2D : sample3D;
                    if (sample2D != null && sample3D != null)
                    {
                        int kind = EditorUtility.DisplayDialogComplex(
                            "New Wave Function Rule Set",
                            "Which sample should be copied?\n\n2D: sprite floor/wall tiles (XY plane).\n" +
                            "3D: modular floors, corridors and rock (XZ plane, 2 x 2 cells). The copy references the sample prefabs.",
                            "3D Sample", "Cancel", "2D Sample");
                        if (kind == 1) return null;
                        sample = kind == 0 ? sample3D : sample2D;
                    }
                }
            }
            bool copySample = sample != null;

            string path = EditorUtility.SaveFilePanelInProject(
                "Create Wave Function Rule Set", "New Wave Function Rule Set", "asset",
                "Choose where to save the new rule set.");
            if (string.IsNullOrEmpty(path)) return null;

            if (copySample)
            {
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(sample), path))
                {
                    EditorUtility.DisplayDialog("New Wave Function Rule Set", "Could not copy the sample rule set to:\n" + path, "OK");
                    return null;
                }
            }
            else
            {
                var asset = ScriptableObject.CreateInstance<WaveFunctionRuleSet>();
                AssetDatabase.CreateAsset(asset, path);
                AssetDatabase.SaveAssets();
            }

            var created = AssetDatabase.LoadAssetAtPath<WaveFunctionRuleSet>(path);
            if (created != null) EditorGUIUtility.PingObject(created);
            return created;
        }

        public static bool Generate(WaveFunctionGenerator generator)
        {
            if (!CanGenerate(generator)) return false;

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Generate Wave Function Layout");

            bool ok = generator.TryGenerate(out string error);
            Undo.CollapseUndoOperations(group);

            if (ok)
            {
                var output = generator.Output;
                int count = output != null ? output.childCount : 0;
                SetStatus(generator, true, $"Generated {count} tiles ({generator.width} x {generator.height}, seed {generator.seed}, " +
                                           $"{(generator.useXZPlane ? "XZ" : "XY")} plane).");
            }
            else
            {
                SetStatus(generator, false, string.IsNullOrEmpty(error) ? "Generation failed." : error);
                Debug.LogWarning($"Wave Function Collapse: {error}", generator);
            }
            return ok;
        }

        public static void Clear(WaveFunctionGenerator generator)
        {
            if (!CanGenerate(generator) || generator.Output == null) return;
            generator.Clear();
            SetStatus(generator, true, "Output cleared.");
        }

        public static bool HasOutput(WaveFunctionGenerator generator)
        {
            return generator != null && generator.Output != null;
        }

        public static void FrameOutput(WaveFunctionGenerator generator)
        {
            if (!HasOutput(generator)) return;
            Selection.activeTransform = generator.Output;
            var view = SceneView.lastActiveSceneView;
            if (view != null)
            {
                view.FrameSelected();
                view.Focus();
            }
        }

        public static bool TryGetStatus(WaveFunctionGenerator generator, out Status status)
        {
            status = default;
            return generator != null && statuses.TryGetValue(generator.GetInstanceID(), out status);
        }

        private static void SetStatus(WaveFunctionGenerator generator, bool success, string message)
        {
            statuses[generator.GetInstanceID()] = new Status { success = success, message = message };
        }

        /// <summary>Static checks that explain common rule-set mistakes before the user presses Generate.</summary>
        public static List<Issue> Validate(WaveFunctionRuleSet ruleSet)
        {
            var issues = new List<Issue>();
            if (ruleSet == null)
            {
                issues.Add(new Issue { type = MessageType.Error, message = "No rule set assigned. Assign one, create one, or apply the sample." });
                return issues;
            }

            var tiles = ruleSet.tiles;
            if (tiles == null || tiles.Length == 0)
            {
                issues.Add(new Issue { type = MessageType.Error, message = "The rule set has no tiles. Add at least one tile with a prefab." });
                return issues;
            }

            for (int i = 0; i < tiles.Length; i++)
            {
                var tile = tiles[i];
                if (tile == null || tile.prefab == null)
                    issues.Add(new Issue { type = MessageType.Error, message = $"Tile {i} has no prefab assigned." });
                else if (!EditorUtility.IsPersistent(tile.prefab))
                    issues.Add(new Issue { type = MessageType.Error, message = $"Tile {i} references a scene object. Use a prefab asset." });
            }

            // Warn about edge labels that no other tile can face. Such tiles can only touch the open boundary.
            for (int i = 0; i < tiles.Length; i++)
            {
                if (tiles[i] == null) continue;
                for (int d = 0; d < 4; d++)
                {
                    string label = Socket(tiles[i], d);
                    int opposite = (d + 2) % 4;
                    bool matched = false;
                    for (int j = 0; j < tiles.Length && !matched; j++)
                        matched = tiles[j] != null && Socket(tiles[j], opposite) == label;
                    if (!matched)
                    {
                        issues.Add(new Issue
                        {
                            type = MessageType.Warning,
                            message = $"Tile {i} {directionNames[d]} label \"{label}\" has no tile with a matching {directionNames[opposite]} label, so it can only sit on the {directionNames[d]} border."
                        });
                    }
                }
            }
            return issues;
        }

        private static string Socket(WaveFunctionRule rule, int direction)
        {
            switch (direction)
            {
                case 0: return rule.north ?? "";
                case 1: return rule.east ?? "";
                case 2: return rule.south ?? "";
                default: return rule.west ?? "";
            }
        }

        public static bool HasErrors(List<Issue> issues)
        {
            foreach (var issue in issues)
                if (issue.type == MessageType.Error) return true;
            return false;
        }

        public static void DrawIssues(List<Issue> issues, int maxShown = 6)
        {
            for (int i = 0; i < issues.Count && i < maxShown; i++)
                EditorGUILayout.HelpBox(issues[i].message, issues[i].type);
            if (issues.Count > maxShown)
                EditorGUILayout.HelpBox($"…and {issues.Count - maxShown} more issue(s).", MessageType.None);
        }

        public static void DrawStatus(WaveFunctionGenerator generator)
        {
            if (TryGetStatus(generator, out var status))
                EditorGUILayout.HelpBox(status.message, status.success ? MessageType.Info : MessageType.Error);
        }
    }
}
