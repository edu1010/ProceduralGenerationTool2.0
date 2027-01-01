using UnityEngine;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>
    /// Temporary host for the built-in level-generation presets. Field names and types mirror the legacy
    /// "Procedural level creator" window (global class CustomEditor) so the same preset keys apply to it.
    /// Defaults equal that window's initializers, plus the runnable assets it would pick up (floor, rules).
    /// Never saved as an asset.
    /// </summary>
    public sealed class LegacyLevelEditorPresetDefaults : ScriptableObject
    {
        public GameObject floor;
        public TypeOfCreation typeOfCreation = TypeOfCreation.RoomsConnetedWithAStar;
        public AnimationCurve GameDifficult = new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, 1));

        // Connected rooms
        public int horizontalSizeOfTheGrid = 100;
        public int verticalSizeeOfTheGrid = 50;
        public int maxHeight = 10;
        public int maxWidth = 10;
        public int minHeight = 4;
        public int minWidth = 4;
        public RoomPlacementSettings roomPlacementSettings = new RoomPlacementSettings();

        // Roguelite
        public DungeonGenerationRules dungeonRules;

        // Cellular automata
        public int automataWidth = 40;
        public int automataHeight = 40;
        public int automatanSteps = 1;
        public float fillRate = 0.545f;
        public CellularAutomataRules cellularAutomataRules;
    }
}
