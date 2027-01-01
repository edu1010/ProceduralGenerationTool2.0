#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Editor GUI for the per-level content ("population") authoring, meant to be embedded in the Procedural level
/// creator window (OtherUtilities/CustomEditor.cs) or any inspector.
/// <para>Typical hookup inside CustomEditor.DrawLevelInterface (already between serializedLevelData.Update() and
/// ApplyModifiedProperties()):</para>
/// <code>
/// LevelPopulationEditorGUI.DrawLevelContent(level, typeOfCreation);
/// LevelPopulationEditorGUI.DrawSceneActions(gd, currentLevelIndex);
/// </code>
/// </summary>
public static class LevelPopulationEditorGUI
{
    const string EntriesProp = nameof(LevelData.populationEntries);
    const string ProfilesProp = nameof(LevelData.populationProfiles);
    const string SettingsProp = nameof(LevelData.populationSettings);

    static readonly Dictionary<int, bool> s_settingsFoldouts = new Dictionary<int, bool>();
    static readonly Dictionary<LevelData, SerializedObject> s_standalone = new Dictionary<LevelData, SerializedObject>();

    /// <summary>
    /// Draws the "Level content" section of a window <see cref="Level"/> using its serializedLevelData.
    /// Must be called between serializedLevelData.Update() and ApplyModifiedProperties() (the window already does).
    /// Returns true when something changed.
    /// </summary>
    public static bool DrawLevelContent(Level level, TypeOfCreation typeOfCreation)
    {
        if (level == null || level.levelData == null) return false;
        if (level.serializedLevelData == null || level.serializedLevelData.targetObject != level.levelData)
            level.serializedLevelData = new SerializedObject(level.levelData);
        bool foldout = level.populationFoldout;
        bool changed = DrawLevelContent(level.serializedLevelData, ref foldout, typeOfCreation);
        level.populationFoldout = foldout;
        return changed;
    }

    /// <summary>
    /// Draws the section for any LevelData SerializedObject. Does not call Update/ApplyModifiedProperties.
    /// <paramref name="typeOfCreation"/> is only used to explain what "Auto" up axis resolves to.
    /// </summary>
    public static bool DrawLevelContent(SerializedObject levelData, ref bool foldout, TypeOfCreation typeOfCreation)
    {
        if (levelData == null || levelData.targetObject == null) return false;
        LevelData data = (LevelData)levelData.targetObject;
        EditorGUI.BeginChangeCheck();

        EditorGUILayout.BeginVertical(GUI.skin.box);
        foldout = EditorGUILayout.Foldout(foldout, new GUIContent($"Level content  ({SummaryLine(data)})",
            "Enemies, spawners, spawn points and items placed on walkable floor after generation. Independent of the legacy per-room enemy fields."), true, EditorStyles.foldoutHeader);
        if (foldout)
        {
            SerializedProperty entries = levelData.FindProperty(EntriesProp);
            SerializedProperty profiles = levelData.FindProperty(ProfilesProp);
            SerializedProperty settings = levelData.FindProperty(SettingsProp);

            EditorGUILayout.PropertyField(entries, new GUIContent("Entries", "Prefab, exact count and height above the floor per entry."), true);
            DrawQuickAdd(entries);

            GUILayout.Space(4);
            DrawProfiles(profiles);

            GUILayout.Space(4);
            int key = levelData.targetObject.GetInstanceID();
            s_settingsFoldouts.TryGetValue(key, out bool sf);
            sf = EditorGUILayout.Foldout(sf, "Placement settings", true);
            s_settingsFoldouts[key] = sf;
            if (sf && settings != null)
            {
                EditorGUI.indentLevel++;
                foreach (SerializedProperty child in Children(settings))
                    EditorGUILayout.PropertyField(child, true);
                EditorGUILayout.HelpBox(AxisHelp(data.PopulationSettings.upAxis, typeOfCreation), MessageType.None);
                EditorGUI.indentLevel--;
            }
            DrawValidation(data);
        }
        EditorGUILayout.EndVertical();
        return EditorGUI.EndChangeCheck();
    }

    /// <summary>Standalone version for custom inspectors: handles Update/ApplyModifiedProperties itself.</summary>
    public static bool DrawLevelContent(LevelData data, ref bool foldout, TypeOfCreation typeOfCreation)
    {
        if (data == null) return false;
        if (!s_standalone.TryGetValue(data, out SerializedObject so) || so == null || so.targetObject == null)
        {
            so = new SerializedObject(data);
            s_standalone[data] = so;
        }
        so.Update();
        bool changed = DrawLevelContent(so, ref foldout, typeOfCreation);
        if (so.ApplyModifiedProperties() || changed) EditorUtility.SetDirty(data);
        return changed;
    }

    /// <summary>
    /// Buttons acting on the generated scene: populate the level now (clears the previous population), reroll with a
    /// new seed, clear. Shows the last result. Safe with a null GameData (shows a hint).
    /// </summary>
    public static void DrawSceneActions(GameData gameData, int levelIndex)
    {
        EditorGUILayout.BeginVertical(GUI.skin.box);
        if (gameData == null)
        {
            EditorGUILayout.HelpBox("Generate the level (or create the GameData) to place its content in the scene.", MessageType.Info);
            EditorGUILayout.EndVertical();
            return;
        }
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button(new GUIContent("Place content", "Clear this GameData's previous content and place the level entries on the generated level.")))
            Run(gameData, () => gameData.PopulateLevel(levelIndex));
        if (GUILayout.Button(new GUIContent("Reroll", "Place again with a new random seed (ignores the fixed seed once).")))
            Run(gameData, () => gameData.PopulateLevel(levelIndex, null, Random.Range(int.MinValue, int.MaxValue)));
        using (new EditorGUI.DisabledScope(gameData.PopulationRoot == null))
        {
            if (GUILayout.Button(new GUIContent("Clear content", "Remove only the placed content (generated geometry and legacy spawns stay).")))
                Run(gameData, gameData.ClearPopulation);
        }
        EditorGUILayout.EndHorizontal();

        LevelPopulationResult last = gameData.LastPopulation;
        if (last != null && (last.requested > 0 || last.warnings.Count > 0))
            EditorGUILayout.HelpBox(last.Summary(), last.IsComplete && last.warnings.Count == 0 ? MessageType.Info : MessageType.Warning);
        else if (gameData.PopulationRoot != null)
            EditorGUILayout.LabelField($"Current content: {gameData.PopulationRoot.Instances.Count} objects, seed {gameData.PopulationRoot.SeedUsed}", EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();
    }

    /// <summary>Opens a save dialog and creates a LevelPopulationProfile asset (null when cancelled).</summary>
    public static LevelPopulationProfile CreateProfileAsset(string defaultName = "LevelPopulationProfile")
    {
        string path = EditorUtility.SaveFilePanelInProject("New level population profile", defaultName, "asset",
            "Choose where to save the profile.");
        if (string.IsNullOrEmpty(path)) return null;
        var profile = ScriptableObject.CreateInstance<LevelPopulationProfile>();
        AssetDatabase.CreateAsset(profile, path);
        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(profile);
        return profile;
    }

    /// <summary>"3 enemies, 1 spawner, ..." for the usable entries (inline + profiles).</summary>
    public static string SummaryLine(LevelData data)
    {
        var entries = new List<LevelPopulationEntry>();
        data.CollectPopulationEntries(entries);
        if (entries.Count == 0) return "empty";
        var perCategory = new SortedDictionary<LevelPopulationCategory, int>();
        foreach (var e in entries)
        {
            perCategory.TryGetValue(e.category, out int n);
            perCategory[e.category] = n + e.count;
        }
        var parts = new List<string>();
        foreach (var kv in perCategory) parts.Add($"{kv.Value} {kv.Key}");
        return string.Join(", ", parts);
    }

    // ------------------------------------------------------------------ internals

    static void DrawQuickAdd(SerializedProperty entries)
    {
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("Add", GUILayout.Width(30));
        if (GUILayout.Button("Enemy", EditorStyles.miniButtonLeft)) AddEntry(entries, LevelPopulationCategory.Enemy);
        if (GUILayout.Button("Spawner", EditorStyles.miniButtonMid)) AddEntry(entries, LevelPopulationCategory.Spawner);
        if (GUILayout.Button("Spawn point", EditorStyles.miniButtonMid)) AddEntry(entries, LevelPopulationCategory.SpawnPoint);
        if (GUILayout.Button("Item", EditorStyles.miniButtonRight)) AddEntry(entries, LevelPopulationCategory.Item);
        EditorGUILayout.EndHorizontal();
    }

    /// <summary>Appends a clean entry (arraySize++ would copy the previous element).</summary>
    static void AddEntry(SerializedProperty entries, LevelPopulationCategory category)
    {
        int i = entries.arraySize;
        entries.InsertArrayElementAtIndex(i);
        SerializedProperty e = entries.GetArrayElementAtIndex(i);
        e.FindPropertyRelative(nameof(LevelPopulationEntry.disabled)).boolValue = false;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.label)).stringValue = "";
        e.FindPropertyRelative(nameof(LevelPopulationEntry.category)).enumValueIndex = (int)category;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.prefab)).objectReferenceValue = null;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.count)).intValue = 1;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.heightOffset)).floatValue = 0f;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.pivot)).enumValueIndex = 0;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.roomNumber)).intValue = 0;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.distribution)).enumValueIndex = 0;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.scatterRadius)).floatValue = 0f;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.randomRotation)).boolValue = false;
        e.FindPropertyRelative(nameof(LevelPopulationEntry.scaleWithDifficulty)).boolValue = false;
        e.isExpanded = true;
    }

    static void DrawProfiles(SerializedProperty profiles)
    {
        if (profiles == null) return;
        EditorGUILayout.LabelField(new GUIContent("Profiles", "Reusable LevelPopulationProfile assets; their entries are added after the inline entries."), EditorStyles.boldLabel);
        int remove = -1;
        for (int i = 0; i < profiles.arraySize; i++)
        {
            SerializedProperty p = profiles.GetArrayElementAtIndex(i);
            EditorGUILayout.BeginHorizontal();
            Object current = p.objectReferenceValue;
            Object picked = EditorGUILayout.ObjectField(current as LevelPopulationProfile, typeof(LevelPopulationProfile), false);
            if (picked != current && (picked == null || picked is LevelPopulationProfile)) p.objectReferenceValue = picked;
            if (picked is LevelPopulationProfile lp)
                GUILayout.Label($"{lp.TotalRequested} obj", EditorStyles.miniLabel, GUILayout.Width(48));
            if (GUILayout.Button("-", EditorStyles.miniButton, GUILayout.Width(20))) remove = i;
            EditorGUILayout.EndHorizontal();
            if (current != null && !(current is ILevelPopulationSource))
                EditorGUILayout.HelpBox($"'{current.name}' is not a LevelPopulationProfile and is ignored.", MessageType.Warning);
        }
        if (remove >= 0)
        {
            profiles.GetArrayElementAtIndex(remove).objectReferenceValue = null;
            profiles.DeleteArrayElementAtIndex(remove);
        }
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Add profile slot", EditorStyles.miniButtonLeft))
        {
            profiles.InsertArrayElementAtIndex(profiles.arraySize);
            profiles.GetArrayElementAtIndex(profiles.arraySize - 1).objectReferenceValue = null;
        }
        if (GUILayout.Button("New profile asset...", EditorStyles.miniButtonRight))
        {
            LevelPopulationProfile created = CreateProfileAsset();
            if (created != null)
            {
                profiles.InsertArrayElementAtIndex(profiles.arraySize);
                profiles.GetArrayElementAtIndex(profiles.arraySize - 1).objectReferenceValue = created;
            }
            // ExitGUI throws, so the caller's ApplyModifiedProperties would be skipped: apply here.
            profiles.serializedObject.ApplyModifiedProperties();
            EditorUtility.SetDirty(profiles.serializedObject.targetObject);
            GUIUtility.ExitGUI();
        }
        EditorGUILayout.EndHorizontal();
    }

    static void DrawValidation(LevelData data)
    {
        int missing = 0, zero = 0;
        if (data.populationEntries != null)
        {
            foreach (var e in data.populationEntries)
            {
                if (e == null || e.disabled) continue;
                if (e.prefab == null && e.category != LevelPopulationCategory.SpawnPoint) missing++;
                else if (e.count <= 0) zero++;
            }
        }
        if (missing > 0) EditorGUILayout.HelpBox($"{missing} entr{(missing == 1 ? "y has" : "ies have")} no prefab and will be skipped.", MessageType.Warning);
        if (zero > 0) EditorGUILayout.HelpBox($"{zero} entr{(zero == 1 ? "y has" : "ies have")} count 0.", MessageType.Info);
    }

    static string AxisHelp(LevelPopulationUpAxis axis, TypeOfCreation type)
    {
        LevelPopulationUpAxis resolved = axis;
        if (axis == LevelPopulationUpAxis.Auto)
            resolved = type == TypeOfCreation.RoomsConnetedWithAStar ? LevelPopulationUpAxis.PositiveY : LevelPopulationUpAxis.NegativeZ;
        string meaning = resolved switch
        {
            LevelPopulationUpAxis.PositiveY => "+Y (3D, floor on XZ): height offset lifts along +Y.",
            LevelPopulationUpAxis.NegativeZ => "-Z (2D, floor on XY, camera looking down +Z): height offset moves toward the camera, so content draws in front of the floor.",
            _ => "+Z (2D, floor on XY, camera looking down -Z): height offset moves toward the camera.",
        };
        return (axis == LevelPopulationUpAxis.Auto ? "Auto -> " : "") + meaning +
               "\nHeight is measured from the floor surface (top of the tile). With Align = BoundsBottom, 0 = resting on the floor.";
    }

    static IEnumerable<SerializedProperty> Children(SerializedProperty parent)
    {
        SerializedProperty it = parent.Copy();
        SerializedProperty end = parent.GetEndProperty();
        if (!it.NextVisible(true)) yield break;
        while (!SerializedProperty.EqualContents(it, end))
        {
            yield return it.Copy();
            if (!it.NextVisible(false)) yield break;
        }
    }

    static void Run(GameData gameData, System.Action action)
    {
        action();
        if (!Application.isPlaying && gameData != null)
            EditorSceneManager.MarkSceneDirty(gameData.gameObject.scene);
    }
}
#endif
