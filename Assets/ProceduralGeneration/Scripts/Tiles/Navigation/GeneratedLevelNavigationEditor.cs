#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

[UnityEditor.CustomPropertyDrawer(typeof(NavMeshAgentTypeIdAttribute))]
public class NavMeshAgentTypeIdDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        if (property.propertyType != SerializedPropertyType.Integer)
        {
            EditorGUI.PropertyField(position, property, label);
            return;
        }

        int count = NavMesh.GetSettingsCount();
        var names = new string[count + 1];
        var ids = new int[count + 1];
        int selected = -1;
        for (int i = 0; i < count; i++)
        {
            int id = NavMesh.GetSettingsByIndex(i).agentTypeID;
            ids[i] = id;
            names[i] = NavMesh.GetSettingsNameFromID(id);
            if (id == property.intValue) selected = i;
        }
        ids[count] = property.intValue;
        names[count] = $"Unknown ({property.intValue})";
        int shown = selected >= 0 ? count : count + 1;
        if (selected < 0) selected = count;

        var options = new GUIContent[shown];
        for (int i = 0; i < shown; i++) options[i] = new GUIContent(names[i]);

        EditorGUI.BeginProperty(position, label, property);
        EditorGUI.BeginChangeCheck();
        int picked = EditorGUI.Popup(position, label, selected, options);
        if (EditorGUI.EndChangeCheck() && picked >= 0 && picked < shown)
            property.intValue = ids[picked];
        EditorGUI.EndProperty();
    }
}

[UnityEditor.CustomEditor(typeof(GeneratedLevelNavigation))]
public class GeneratedLevelNavigationEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var nav = (GeneratedLevelNavigation)target;

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("Bakes only this object and its children. The NavMeshSurface next to it is configured on every bake; " +
                                "edit the settings here instead.", MessageType.None);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Bake NavMesh"))
                nav.TryBake(out _);
            using (new EditorGUI.DisabledScope(!nav.HasNavMesh))
            {
                if (GUILayout.Button("Clear NavMesh"))
                    nav.Clear();
            }
        }
        DrawStatus(nav.LastStatus, nav.LastMessage);
    }

    public static void DrawStatus(GeneratedNavigationStatus status, string message)
    {
        if (status == GeneratedNavigationStatus.NotBaked && string.IsNullOrEmpty(message))
            return;
        MessageType type;
        switch (status)
        {
            case GeneratedNavigationStatus.Baked: type = MessageType.Info; break;
            case GeneratedNavigationStatus.Cleared:
            case GeneratedNavigationStatus.Skipped2D:
            case GeneratedNavigationStatus.Disabled:
            case GeneratedNavigationStatus.NotBaked: type = MessageType.None; break;
            case GeneratedNavigationStatus.NoWalkableArea: type = MessageType.Warning; break;
            default: type = MessageType.Error; break;
        }
        EditorGUILayout.HelpBox($"NavMesh: {status}. {message}", type);
    }
}
#endif
