using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools
{
    internal static class GeneratedPopulationGUI
    {
        public static void Draw(GameObject root)
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Level Content", EditorStyles.boldLabel);
            if (!root.TryGetComponent<GeneratedLayoutPopulation>(out var content))
            {
                if (GUILayout.Button("Add Content Profile"))
                {
                    Undo.AddComponent<GeneratedLayoutPopulation>(root);
                    GUIUtility.ExitGUI();
                }
                return;
            }

            using var state = new SerializedObject(content);
            var profile = state.FindProperty(nameof(content.profile));
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(profile);
                if (GUILayout.Button("New…", GUILayout.Width(54)))
                {
                    var created = LevelPopulationEditorGUI.CreateProfileAsset();
                    if (created != null) profile.objectReferenceValue = created;
                }
            }
            if (profile.objectReferenceValue != null)
            {
                EditorGUILayout.PropertyField(state.FindProperty(nameof(content.settings)), true);
                EditorGUILayout.PropertyField(state.FindProperty(nameof(content.populateOnPlay)));
            }
            state.ApplyModifiedProperties();

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(content.profile == null))
                    if (GUILayout.Button("Populate")) content.Populate();
                if (GUILayout.Button("Clear Content")) content.Clear();
            }
        }
    }
}
