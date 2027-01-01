using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools
{
    internal static class GeneratedNavigationGUI
    {
        public static void Draw(GameObject root)
        {
            var navigation = root.GetComponent<GeneratedLevelNavigation>();
            EditorGUILayout.LabelField("Navigation", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Bake Navigation"))
                {
                    if (navigation == null)
                        navigation = Undo.AddComponent<GeneratedLevelNavigation>(root);
                    navigation.TryBake(out _);
                    MarkScene(navigation);
                }

                using (new EditorGUI.DisabledScope(navigation == null || !navigation.HasNavMesh))
                {
                    if (GUILayout.Button("Clear Navigation"))
                    {
                        navigation.Clear();
                        MarkScene(navigation);
                    }
                }
            }

            if (navigation == null)
            {
                EditorGUILayout.LabelField("Bake the workspace floor for 3D NavMesh Agents.", EditorStyles.wordWrappedMiniLabel);
                return;
            }

            if (!string.IsNullOrEmpty(navigation.LastMessage))
                EditorGUILayout.LabelField(navigation.LastMessage, EditorStyles.wordWrappedMiniLabel);

            var settings = new SerializedObject(navigation);
            settings.Update();
            EditorGUILayout.PropertyField(settings.FindProperty("settings"), new GUIContent("Bake Settings"), true);
            settings.ApplyModifiedProperties();
        }

        private static void MarkScene(GeneratedLevelNavigation navigation)
        {
            if (Application.isPlaying) return;
            EditorUtility.SetDirty(navigation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(navigation);
            EditorSceneManager.MarkSceneDirty(navigation.gameObject.scene);
        }
    }
}
