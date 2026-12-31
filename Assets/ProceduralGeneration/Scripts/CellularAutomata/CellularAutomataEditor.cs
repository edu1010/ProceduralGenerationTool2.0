#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;

[UnityEditor.CustomEditor(typeof(CellularAutomata))]
[CanEditMultipleObjects]
public class CellularAutomataEditor : Editor
{
    Editor _rulesEditor;
    bool _showRules = true;

    public override void OnInspectorGUI()
    {
        CellularAutomata cellular = (CellularAutomata)target;
        DrawDefaultInspector();

        if (!serializedObject.isEditingMultipleObjects)
            DrawRulesSection(cellular);

        EditorGUILayout.Space();
        if (GUILayout.Button("Create automataGrid"))
        {
            foreach (Object t in targets)
                ((CellularAutomata)t).InitAutomata();
        }
        if (GUILayout.Button("Destroy Grid"))
        {
            foreach (Object t in targets)
                ((CellularAutomata)t).DestroyTilemap();
        }
    }

    void DrawRulesSection(CellularAutomata cellular)
    {
        EditorGUILayout.Space();
        CellularAutomataRules effective = cellular.rules;
        string source = "component";
        if (effective == null && cellular.useDataAssetRules)
        {
            CellularAutomataData data = Resources.Load<CellularAutomataData>(CellularAutomata.DefaultDataResourcePath);
            if (data != null && data.rules != null)
            {
                effective = data.rules;
                source = "CellularAutomataData (Resources)";
            }
        }

        if (effective == null)
        {
            EditorGUILayout.HelpBox(
                "No rules asset: original behaviour (birth 5 / survival 4, outside counts as wall, all caves connected).",
                MessageType.Info);
            if (GUILayout.Button("Create Rules Asset..."))
                CreateRulesAsset(cellular);
            return;
        }

        EditorGUILayout.HelpBox($"Rules from {source}: {effective.Describe()}", MessageType.None);
        if (effective.outOfBoundsMode != CellularBorderMode.Wall && !effective.forceBorderWalls)
        {
            EditorGUILayout.HelpBox(
                "The border is not forced to walls: caves may touch the map edge and the level will not be closed.",
                MessageType.Warning);
        }

        _showRules = EditorGUILayout.Foldout(_showRules, "Edit rules (shared asset)", true);
        if (_showRules)
        {
            CreateCachedEditor(effective, null, ref _rulesEditor);
            EditorGUI.indentLevel++;
            _rulesEditor.OnInspectorGUI();
            EditorGUI.indentLevel--;
        }
    }

    static void CreateRulesAsset(CellularAutomata cellular)
    {
        string path = EditorUtility.SaveFilePanelInProject(
            "Create Cellular Automata Rules", "CellularAutomataRules", "asset",
            "Choose where to save the rules asset.");
        if (string.IsNullOrEmpty(path))
            return;

        CellularAutomataRules asset = CreateInstance<CellularAutomataRules>();
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssets();

        Undo.RecordObject(cellular, "Assign Cellular Automata Rules");
        cellular.rules = asset;
        EditorUtility.SetDirty(cellular);
        EditorGUIUtility.PingObject(asset);
    }

    void OnDisable()
    {
        if (_rulesEditor != null)
            DestroyImmediate(_rulesEditor);
    }
}

#endif
