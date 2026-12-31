#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Deprecated planet window. Kept (same class name and GUID) so saved layouts and the old
/// "Tool/Deprecreted/PlanetGenerator" menu still work; both now route to the new Planet tool in
/// Tools > Procedural Generation > Planet Generator (ProceduralGenerationTool.Planets.ProceduralPlanet).
/// </summary>
public class PlanetGeneratorEditorWindow : EditorWindow
{
    public const string PlanetToolMenu = "Tools/Procedural Generation/Planet Generator";

    [MenuItem("Tool/Deprecreted/PlanetGenerator")]
    public static void ShowWindow()
    {
        if (!EditorApplication.ExecuteMenuItem(PlanetToolMenu))
            Debug.LogWarning($"Planet Generator: menu item \"{PlanetToolMenu}\" was not found.");
    }

    private void OnGUI()
    {
        EditorGUILayout.HelpBox("This planet generator was replaced. Use the Planet tab of the Procedural Generation window.", MessageType.Info);
        if (GUILayout.Button("Open Planet Generator", GUILayout.Height(26)))
        {
            ShowWindow();
            Close();
            GUIUtility.ExitGUI();
        }
    }
}
#endif
