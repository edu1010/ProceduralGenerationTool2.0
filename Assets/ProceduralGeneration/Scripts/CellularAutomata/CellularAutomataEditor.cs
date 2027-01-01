#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;

[UnityEditor.CustomEditor(typeof(CellularAutomata))]
[CanEditMultipleObjects]
public class CellularAutomataEditor : Editor
{
    /// <summary>Folder of the built-in rule assets (see ProceduralGenerationTool.EditorTools.Presets.GenerationDefaults).</summary>
    const string BuiltInRulesFolder = "Assets/ProceduralGeneration/Resources/GenerationDefaults/";

    /// <summary>
    /// Extension point drawn at the top of the inspector, between serializedObject.Update and ApplyModifiedProperties.
    /// This file compiles into the CellularAutomata runtime assembly, which cannot reference editor-assembly code,
    /// so the preset toolbar registers itself here (Editor/Presets/CellularAutomataPresetBridge.cs).
    /// </summary>
    public static System.Action<Editor> ExtraInspectorGUI;

    Editor _rulesEditor;
    bool _showRules = true;

    public override void OnInspectorGUI()
    {
        CellularAutomata cellular = (CellularAutomata)target;
        if (ExtraInspectorGUI != null)
        {
            serializedObject.Update();
            ExtraInspectorGUI(this);
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.Space();
        }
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

        if (IsBuiltInRules(effective))
        {
            EditorGUILayout.HelpBox(
                "These are built-in default rules shared by every generator that uses them. Make a copy before editing.",
                MessageType.Info);
            if (source == "component" && GUILayout.Button("Make Editable Copy..."))
            {
                CopyRulesAsset(cellular, effective);
                GUIUtility.ExitGUI();
            }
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

    static bool IsBuiltInRules(CellularAutomataRules rules)
    {
        string path = rules != null ? AssetDatabase.GetAssetPath(rules) : null;
        return !string.IsNullOrEmpty(path) && path.Replace('\\', '/').StartsWith(BuiltInRulesFolder, System.StringComparison.OrdinalIgnoreCase);
    }

    static void CopyRulesAsset(CellularAutomata cellular, CellularAutomataRules source)
    {
        string sourcePath = AssetDatabase.GetAssetPath(source);
        string path = EditorUtility.SaveFilePanelInProject(
            "Copy Cellular Automata Rules", source.name.Replace("CaveRules_", "") + " Cave Rules", "asset",
            "Choose where to save an editable copy of the built-in rules.");
        if (string.IsNullOrEmpty(path))
            return;
        path = path.Replace('\\', '/');
        if (path.StartsWith(BuiltInRulesFolder, System.StringComparison.OrdinalIgnoreCase) || AssetDatabase.LoadMainAssetAtPath(path) != null)
        {
            EditorUtility.DisplayDialog("Copy Cellular Automata Rules",
                "Choose a new file name outside the built-in GenerationDefaults folder.", "OK");
            return;
        }
        if (!AssetDatabase.CopyAsset(sourcePath, path))
        {
            EditorUtility.DisplayDialog("Copy Cellular Automata Rules", "Could not copy the rules to:\n" + path, "OK");
            return;
        }

        CellularAutomataRules copy = AssetDatabase.LoadAssetAtPath<CellularAutomataRules>(path);
        Undo.RecordObject(cellular, "Assign Cellular Automata Rules");
        cellular.rules = copy;
        PrefabUtility.RecordPrefabInstancePropertyModifications(cellular);
        EditorUtility.SetDirty(cellular);
        EditorGUIUtility.PingObject(copy);
    }

    void OnDisable()
    {
        if (_rulesEditor != null)
            DestroyImmediate(_rulesEditor);
    }
}

#endif
