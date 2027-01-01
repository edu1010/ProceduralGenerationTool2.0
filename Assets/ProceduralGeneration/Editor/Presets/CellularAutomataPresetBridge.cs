using UnityEditor;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>Adds the preset box and built-in rules buttons to the CellularAutomata inspector (which lives in a runtime asmdef).</summary>
    [InitializeOnLoad]
    internal static class CellularAutomataPresetBridge
    {
        static CellularAutomataPresetBridge()
        {
            CellularAutomataEditor.ExtraInspectorGUI = Draw;
        }

        private static void Draw(UnityEditor.Editor editor)
        {
            var so = editor.serializedObject;
            GeneratorPresetGUI.DrawToolbar(so, GeneratorPresetSchemas.CellularAutomata);
            GeneratorPresetGUI.DrawBuiltInRulesPicker(so.FindProperty(nameof(global::CellularAutomata.rules)),
                GenerationDefaults.CaveRules, typeof(global::CellularAutomataRules), "Built-in Rules");
        }
    }
}
