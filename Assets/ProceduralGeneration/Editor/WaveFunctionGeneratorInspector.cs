using ProceduralGenerationTool.EditorTools.Presets;
using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools
{
    // Fully qualified: the project's Assembly-CSharp defines a global EditorWindow named "CustomEditor".
    [UnityEditor.CustomEditor(typeof(WaveFunctionGenerator)), CanEditMultipleObjects]
    internal sealed class WaveFunctionGeneratorInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            GeneratorPresetGUI.DrawToolbar(serializedObject, GeneratorPresetSchemas.WaveFunctionCollapse);
            var ruleSetProp = serializedObject.FindProperty(nameof(WaveFunctionGenerator.ruleSet));

            var ruleSetBefore = ruleSetProp.objectReferenceValue;
            DrawPropertiesExcluding(serializedObject, "m_Script");
            // Only a rule-set change alters the layout below (validation messages); end the pass then.
            bool changed = ruleSetProp.objectReferenceValue != ruleSetBefore;
            serializedObject.ApplyModifiedProperties();
            if (changed) GUIUtility.ExitGUI();

            // Both helpers apply this SerializedObject with their own undo group and exit the GUI pass on click.
            EditorGUILayout.Space(2);
            WaveFunctionEditorUtility.DrawSampleOptions(serializedObject);
            WaveFunctionEditorUtility.DrawLayoutHint(serializedObject);

            var generator = (WaveFunctionGenerator)target;
            bool single = targets.Length == 1;

            if (single)
            {
                EditorGUILayout.Space(4);
                WaveFunctionEditorUtility.DrawIssues(WaveFunctionEditorUtility.Validate(generator.ruleSet), 3);
            }

            if (EditorUtility.IsPersistent(generator))
            {
                EditorGUILayout.HelpBox("Open this prefab or place it in a scene to generate output.", MessageType.Info);
                return;
            }

            bool anyCanGenerate = false, anyOutput = false;
            foreach (var t in targets)
            {
                var g = (WaveFunctionGenerator)t;
                anyCanGenerate |= WaveFunctionEditorUtility.CanGenerate(g) && g.ruleSet != null;
                anyOutput |= WaveFunctionEditorUtility.HasOutput(g);
            }

            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!anyCanGenerate))
                {
                    if (GUILayout.Button("Generate", GUILayout.Height(24)))
                    {
                        foreach (var t in targets)
                        {
                            var g = (WaveFunctionGenerator)t;
                            if (g.ruleSet != null) WaveFunctionEditorUtility.Generate(g);
                        }
                        GUIUtility.ExitGUI();
                    }
                }
                using (new EditorGUI.DisabledScope(!anyOutput))
                {
                    if (GUILayout.Button("Clear", GUILayout.Height(24)))
                    {
                        foreach (var t in targets) WaveFunctionEditorUtility.Clear((WaveFunctionGenerator)t);
                        GUIUtility.ExitGUI();
                    }
                }
                using (new EditorGUI.DisabledScope(!single || !WaveFunctionEditorUtility.HasOutput(generator)))
                {
                    if (GUILayout.Button("Frame Output", GUILayout.Height(24)))
                        WaveFunctionEditorUtility.FrameOutput(generator);
                }
            }

            if (single)
            {
                WaveFunctionEditorUtility.DrawStatus(generator);
                GeneratedPopulationGUI.Draw(generator.gameObject);
            }

            if (GUILayout.Button("Open Procedural Generation Window", EditorStyles.miniButton))
                ProceduralGenerationWindow.Open(generator);
        }
    }
}
