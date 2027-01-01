#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Legacy planet window. It no longer has a menu entry; the class name and GUID are kept only so saved
/// editor layouts that still contain it restore cleanly and redirect to the current Planet tool at
/// Tools > Procedural Generation > Planet Generator (ProceduralGenerationTool.Planets.ProceduralPlanet).
/// </summary>
public class PlanetGeneratorEditorWindow : EditorWindow
{
    public const string PlanetToolMenu = "Tools/Procedural Generation/Planet Generator";

    /// <summary>Opens the current Planet tool. Kept public for existing callers.</summary>
    public static void ShowWindow()
    {
        if (!EditorApplication.ExecuteMenuItem(PlanetToolMenu))
            Debug.LogWarning($"Planet Generator: menu item \"{PlanetToolMenu}\" was not found.");
    }

    private void OnEnable()
    {
        titleContent = new GUIContent("Planet (Legacy)", EditorGUIUtility.FindTexture("console.infoicon.sml"));
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.HelpBox("This window was replaced by the Planet Generator.", MessageType.Info);
        if (GUILayout.Button("Open Planet Generator", GUILayout.Height(26)))
        {
            ShowWindow();
            Close();
            GUIUtility.ExitGUI();
        }
    }
}
#endif
