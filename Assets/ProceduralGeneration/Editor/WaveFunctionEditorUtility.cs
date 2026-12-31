using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools
{
    /// <summary>Shared Wave Function Collapse actions used by the tool window and the custom inspector.</summary>
    internal static class WaveFunctionEditorUtility
    {
        public const string SampleAssetPath = "Assets/ProceduralGeneration/Resources/Wave Function Sample.asset";
        private const string SampleResourceName = "Wave Function Sample";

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

        public static WaveFunctionRuleSet LoadSample()
        {
            var sample = AssetDatabase.LoadAssetAtPath<WaveFunctionRuleSet>(SampleAssetPath);
            if (sample == null) sample = Resources.Load<WaveFunctionRuleSet>(SampleResourceName);
            return sample;
        }

        /// <summary>True when the generator lives in a scene (or prefab stage) and can safely spawn output.</summary>
        public static bool CanGenerate(WaveFunctionGenerator generator)
        {
            return generator != null && !EditorUtility.IsPersistent(generator);
        }

        public static WaveFunctionGenerator CreateGenerator()
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Wave Function Generator");

            // ObjectFactory registers the created object with Undo and places it in the active scene/stage.
            var go = ObjectFactory.CreateGameObject("Wave Function Generator", typeof(WaveFunctionGenerator));
            var generator = go.GetComponent<WaveFunctionGenerator>();

            var sample = LoadSample();
            if (sample != null) AssignRuleSet(generator, sample);

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
            return generator;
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
            var sample = LoadSample();
            bool copySample = false;
            if (sample != null)
            {
                int choice = EditorUtility.DisplayDialogComplex(
                    "New Wave Function Rule Set",
                    "Start from a copy of the sample rule set (floor/wall tiles) or from an empty rule set?",
                    "Copy of Sample", "Cancel", "Empty");
                if (choice == 1) return null;
                copySample = choice == 0;
            }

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
                SetStatus(generator, true, $"Generated {count} tiles ({generator.width} x {generator.height}, seed {generator.seed}).");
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
