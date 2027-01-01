using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>
    /// Built-in rule assets shipped in Assets/ProceduralGeneration/Resources/GenerationDefaults.
    /// They are opt-in: nothing loads them automatically (DungeonGenerator only falls back to Resources/Rooms/DungeonGenerationRules,
    /// CellularAutomata only to CellularAutomataData.rules). Treat them as read-only; duplicate before editing.
    /// Runtime code may load them with Resources.Load using the *Resource constants.
    /// </summary>
    public static class GenerationDefaults
    {
        public const string AssetFolder = "Assets/ProceduralGeneration/Resources/GenerationDefaults";
        public const string ResourceFolder = "GenerationDefaults";

        public const string CaveRulesDefaultResource = ResourceFolder + "/CaveRules_Default";
        public const string CaveRulesOpenCavernsResource = ResourceFolder + "/CaveRules_OpenCaverns";
        public const string CaveRulesSingleCaveResource = ResourceFolder + "/CaveRules_SingleCave";

        public const string DungeonRulesDefaultResource = ResourceFolder + "/DungeonRules_Default";
        public const string DungeonRulesBranchingResource = ResourceFolder + "/DungeonRules_Branching";
        public const string DungeonRulesLoopsResource = ResourceFolder + "/DungeonRules_Loops";

        /// <summary>Existing shared assets used by the runnable defaults (not owned by the preset system).</summary>
        public const string CellularAutomataDataResource = CellularAutomata.DefaultDataResourcePath;
        public const string LevelMenuDataResource = "infoMenu";
        public const string WaveFunctionSampleResource = "Wave Function Sample";

        public static readonly (string name, string resource, string tooltip)[] CaveRules =
        {
            ("Classic Caves", CaveRulesDefaultResource, "Original B5/S4 rule, one smoothing step, every cave connected, closed border."),
            ("Open Caverns", CaveRulesOpenCavernsResource, "Lower fill (0.47), 4 smoothing steps, tiny pockets removed, caves connected."),
            ("Single Cave", CaveRulesSingleCaveResource, "Fill 0.5, 5 smoothing steps, only the largest cave is kept."),
        };

        public static readonly (string name, string resource, string tooltip)[] DungeonRules =
        {
            ("Classic Dungeon", DungeonRulesDefaultResource, "Original growth and all-adjacent doors, plus an exit teleport in the farthest room."),
            ("Branching", DungeonRulesBranchingResource, "1-2 branches per room, tree doors only (dead ends), exit teleport in the farthest room."),
            ("Loops", DungeonRulesLoopsResource, "Compact grid, 1-3 branches, tree doors plus 30% loops, exit teleport in the farthest room."),
        };

        public static CellularAutomataRules LoadCaveRules(string resource = CaveRulesDefaultResource) => Resources.Load<CellularAutomataRules>(resource);
        public static DungeonGenerationRules LoadDungeonRules(string resource = DungeonRulesDefaultResource) => Resources.Load<DungeonGenerationRules>(resource);
        public static CellularAutomataData LoadCellularAutomataData() => Resources.Load<CellularAutomataData>(CellularAutomataDataResource);
        public static DataNeededByMenu LoadLevelMenuData() => Resources.Load<DataNeededByMenu>(LevelMenuDataResource);
        public static WaveFunctionRuleSet LoadWaveFunctionSample() => Resources.Load<WaveFunctionRuleSet>(WaveFunctionSampleResource);

        /// <summary>True for the assets in <see cref="AssetFolder"/> (shared, should not be edited in place).</summary>
        public static bool IsBuiltInAsset(Object asset)
        {
            if (asset == null) return false;
            string path = AssetDatabase.GetAssetPath(asset);
            return !string.IsNullOrEmpty(path) && path.Replace('\\', '/').StartsWith(AssetFolder + "/", System.StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Asks for a path and copies a built-in (or any) asset there. Returns the copy, or null if cancelled/failed.</summary>
        public static T DuplicateForEditing<T>(T asset) where T : Object
        {
            if (asset == null) return null;
            string source = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(source)) return null;

            string name = asset.name.Replace("_Default", "").Replace("_", " ") + " (Custom)";
            string path = EditorUtility.SaveFilePanelInProject("Make Editable Copy", name, "asset",
                "Choose where to save an editable copy of the built-in asset.", GeneratorPresetGUI.GetLastFolder());
            if (string.IsNullOrEmpty(path)) return null;
            if (path.Replace('\\', '/').StartsWith(AssetFolder + "/", System.StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("Make Editable Copy", "Save the copy outside the built-in GenerationDefaults folder.", "OK");
                return null;
            }
            if (AssetDatabase.LoadMainAssetAtPath(path) != null &&
                !EditorUtility.DisplayDialog("Make Editable Copy", "An asset already exists at:\n" + path + "\nReplace it? Objects using it will lose the reference.", "Replace", "Cancel"))
                return null;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path);
            if (!AssetDatabase.CopyAsset(source, path))
            {
                EditorUtility.DisplayDialog("Make Editable Copy", "Could not copy the asset to:\n" + path, "OK");
                return null;
            }
            GeneratorPresetGUI.RememberFolder(path);
            var copy = AssetDatabase.LoadAssetAtPath<T>(path);
            if (copy != null) EditorGUIUtility.PingObject(copy);
            return copy;
        }
    }
}
