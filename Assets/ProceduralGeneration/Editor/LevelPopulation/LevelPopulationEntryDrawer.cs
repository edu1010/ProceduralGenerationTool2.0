#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Compact drawer for <see cref="LevelPopulationEntry"/>: one header row (foldout, prefab, count, enabled) and the
/// placement details when expanded. Used automatically by every inspector / PropertyField showing entries.
/// </summary>
[CustomPropertyDrawer(typeof(LevelPopulationEntry))]
public class LevelPopulationEntryDrawer : PropertyDrawer
{
    static readonly string[] DetailFields =
    {
        nameof(LevelPopulationEntry.label),
        nameof(LevelPopulationEntry.category),
        nameof(LevelPopulationEntry.heightOffset),
        nameof(LevelPopulationEntry.pivot),
        nameof(LevelPopulationEntry.roomNumber),
        nameof(LevelPopulationEntry.distribution),
        nameof(LevelPopulationEntry.scatterRadius),
        nameof(LevelPopulationEntry.randomRotation),
        nameof(LevelPopulationEntry.scaleWithDifficulty),
    };

    static float Line => EditorGUIUtility.singleLineHeight;
    static float Space => EditorGUIUtility.standardVerticalSpacing;

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        float h = Line + Space;
        if (!property.isExpanded) return h;
        foreach (string f in DetailFields)
        {
            SerializedProperty p = property.FindPropertyRelative(f);
            if (p != null) h += EditorGUI.GetPropertyHeight(p, true) + Space;
        }
        if (NeedsPrefabWarning(property)) h += Line * 2f + Space;
        return h;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);
        SerializedProperty disabled = property.FindPropertyRelative(nameof(LevelPopulationEntry.disabled));
        SerializedProperty prefab = property.FindPropertyRelative(nameof(LevelPopulationEntry.prefab));
        SerializedProperty count = property.FindPropertyRelative(nameof(LevelPopulationEntry.count));

        Rect row = new Rect(position.x, position.y, position.width, Line);
        int indent = EditorGUI.indentLevel;

        float toggleW = 18f, countW = 64f, gap = 4f;
        float rest = row.width - toggleW - countW - gap * 3f;
        Rect foldRect = new Rect(row.x, row.y, rest * 0.45f, Line);
        Rect prefabRect = new Rect(foldRect.xMax + gap, row.y, rest * 0.55f, Line);
        Rect countRect = new Rect(prefabRect.xMax + gap, row.y, countW, Line);
        Rect toggleRect = new Rect(countRect.xMax + gap, row.y, toggleW, Line);

        property.isExpanded = EditorGUI.Foldout(foldRect, property.isExpanded, new GUIContent(Title(property), "Click to edit placement details"), true);
        EditorGUI.indentLevel = 0;
        EditorGUI.PropertyField(prefabRect, prefab, GUIContent.none);
        float lw = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = 14f;
        int c = EditorGUI.IntField(countRect, new GUIContent("x", "Exact number of instances in the level"), count.intValue);
        EditorGUIUtility.labelWidth = lw;
        if (c != count.intValue) count.intValue = Mathf.Max(0, c);
        bool enabled = EditorGUI.Toggle(toggleRect, new GUIContent("", "Enabled"), !disabled.boolValue);
        if (enabled == disabled.boolValue) disabled.boolValue = !enabled;
        EditorGUI.indentLevel = indent;

        if (property.isExpanded)
        {
            EditorGUI.indentLevel = indent + 1;
            float y = row.yMax + Space;
            foreach (string f in DetailFields)
            {
                SerializedProperty p = property.FindPropertyRelative(f);
                if (p == null) continue;
                float h = EditorGUI.GetPropertyHeight(p, true);
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, h), p, Label(f, p), true);
                y += h + Space;
            }
            if (NeedsPrefabWarning(property))
                EditorGUI.HelpBox(new Rect(position.x, y, position.width, Line * 2f), "No prefab: this entry is skipped (only SpawnPoint entries may be empty).", MessageType.Warning);
            EditorGUI.indentLevel = indent;
        }
        EditorGUI.EndProperty();
    }

    static bool NeedsPrefabWarning(SerializedProperty property)
    {
        SerializedProperty prefab = property.FindPropertyRelative(nameof(LevelPopulationEntry.prefab));
        SerializedProperty category = property.FindPropertyRelative(nameof(LevelPopulationEntry.category));
        return prefab.objectReferenceValue == null && category.enumValueIndex != (int)LevelPopulationCategory.SpawnPoint;
    }

    static string Title(SerializedProperty property)
    {
        string label = property.FindPropertyRelative(nameof(LevelPopulationEntry.label)).stringValue;
        Object prefab = property.FindPropertyRelative(nameof(LevelPopulationEntry.prefab)).objectReferenceValue;
        SerializedProperty category = property.FindPropertyRelative(nameof(LevelPopulationEntry.category));
        string cat = category.enumValueIndex >= 0 && category.enumValueIndex < category.enumDisplayNames.Length
            ? category.enumDisplayNames[category.enumValueIndex] : "?";
        string name = !string.IsNullOrEmpty(label) ? label : prefab != null ? prefab.name : cat;
        bool off = property.FindPropertyRelative(nameof(LevelPopulationEntry.disabled)).boolValue;
        return (off ? "(off) " : "") + name + (name == cat ? "" : $" [{cat}]");
    }

    static GUIContent Label(string field, SerializedProperty p)
    {
        switch (field)
        {
            case nameof(LevelPopulationEntry.heightOffset):
                return new GUIContent("Height above floor", "Along the level up axis (+Y for 3D XZ levels, toward the camera for 2D XY levels), measured from the floor surface.");
            case nameof(LevelPopulationEntry.roomNumber):
                return new GUIContent("Room (0 = any)", "1..N restricts the entry to that room of the generated level.");
            case nameof(LevelPopulationEntry.pivot):
                return new GUIContent("Align", "BoundsBottom: the lowest point of the prefab rests on the floor (+height). Pivot: the prefab pivot does.");
            default:
                return new GUIContent(p.displayName, p.tooltip);
        }
    }
}
#endif
