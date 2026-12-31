using ProceduralGenerationTool.Planets;
using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools
{
    [UnityEditor.CustomEditor(typeof(ProceduralPlanet))]
    internal sealed class ProceduralPlanetInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            PlanetEditorUtility.DrawSettings(serializedObject);
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space(8);
            PlanetEditorUtility.DrawActions((ProceduralPlanet)target);

            EditorGUILayout.Space(4);
            if (GUILayout.Button("Open Procedural Generation Window"))
                ProceduralGenerationWindow.OpenPlanet((ProceduralPlanet)target);
        }
    }
}
