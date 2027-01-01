using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>
    /// Preset toolbar and actions. Typical use, between <c>so.Update()</c> and <c>so.ApplyModifiedProperties()</c>:
    /// <code>GeneratorPresetGUI.DrawToolbar(so, GeneratorPresetSchemas.Planet);</code>
    /// Every action is a single undo step and ends the GUI pass (GUIUtility.ExitGUI) after applying its own changes.
    /// </summary>
    public static class GeneratorPresetGUI
    {
        private const string PrefPrefix = "ProceduralGenerationTool.Presets.";
        private const string BuiltInPrefix = "builtin:";
        private const string AssetPrefix = "asset:";

        private struct Status
        {
            public MessageType type;
            public string message;
        }

        private static readonly Dictionary<string, Status> statuses = new Dictionary<string, Status>();
        private static readonly Dictionary<string, string> selections = new Dictionary<string, string>();
        private static List<GeneratorPreset> cache;

        [InitializeOnLoadMethod]
        private static void Init()
        {
            EditorApplication.projectChanged -= Invalidate;
            EditorApplication.projectChanged += Invalidate;
        }

        /// <summary>Forces the saved-preset list to be rebuilt on the next draw.</summary>
        public static void Invalidate() => cache = null;

        // ------------------------------------------------------------------ Drawing

        /// <summary>
        /// Draws the preset box: preset picker, Apply, Save New…, Overwrite, Reset to Default.
        /// Every button ends the GUI pass with GUIUtility.ExitGUI (after its changes are applied), so code after this call
        /// does not run on that frame; use the <see cref="Applied"/> event for post-apply work (e.g. regenerate).
        /// </summary>
        public static void DrawToolbar(SerializedObject target, GeneratorPresetSchema schema, string label = null)
        {
            if (target == null || schema == null || target.targetObject == null) return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var options = BuildOptions(schema, out var keys);
                string selected = GetSelection(schema, keys);
                int index = Mathf.Max(0, keys.IndexOf(selected));

                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(label ?? "Presets", EditorStyles.boldLabel, GUILayout.Width(EditorGUIUtility.labelWidth - 4));
                    using (new EditorGUI.DisabledScope(keys.Count == 0))
                    {
                        int picked = EditorGUILayout.Popup(index, options);
                        if (picked != index && picked >= 0 && picked < keys.Count)
                        {
                            index = picked;
                            SetSelection(schema, keys[picked]);
                        }
                    }
                    selected = keys.Count > 0 ? keys[index] : null;

                    var presetAsset = ResolveAsset(selected);
                    using (new EditorGUI.DisabledScope(selected == null))
                    {
                        if (GUILayout.Button(new GUIContent("Apply", "Apply the selected preset to the current settings (one undo step)."), GUILayout.Width(60)))
                        {
                            ApplySelection(schema, target, selected);
                            GUIUtility.ExitGUI();
                        }
                    }
                    using (new EditorGUI.DisabledScope(presetAsset == null))
                    {
                        if (GUILayout.Button(new GUIContent("Select", "Select the preset asset in the Project window."), GUILayout.Width(52)))
                        {
                            Selection.activeObject = presetAsset;
                            EditorGUIUtility.PingObject(presetAsset);
                        }
                    }
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    bool multi = target.isEditingMultipleObjects;
                    var presetAsset = ResolveAsset(selected);
                    using (new EditorGUI.DisabledScope(multi))
                    {
                        if (GUILayout.Button(new GUIContent("Save New…", multi ? "Select a single object to save a preset." : "Save the current settings as a new preset asset.")))
                        {
                            SaveNew(schema, target);
                            GUIUtility.ExitGUI();
                        }
                    }
                    using (new EditorGUI.DisabledScope(multi || presetAsset == null))
                    {
                        if (GUILayout.Button(new GUIContent("Overwrite", presetAsset == null ? "Select a saved preset to overwrite." : $"Replace '{presetAsset.name}' with the current settings (asks first).")))
                        {
                            Overwrite(presetAsset, schema, target);
                            GUIUtility.ExitGUI();
                        }
                    }
                    var def = schema.Default;
                    using (new EditorGUI.DisabledScope(def == null))
                    {
                        if (GUILayout.Button(new GUIContent("Reset to Default", def == null ? "No built-in default." : $"Apply the built-in '{def.Name}' preset (one undo step). {def.Tooltip}")))
                        {
                            ResetToDefault(schema, target);
                            GUIUtility.ExitGUI();
                        }
                    }
                }

                var missing = GeneratorPresetSerializer.FindMissingPaths(schema, target);
                if (missing.Count > 0)
                    EditorGUILayout.HelpBox($"Not serialized on {target.targetObject.GetType().Name}, so presets skip: {string.Join(", ", missing)}.", MessageType.Warning);

                if (statuses.TryGetValue(schema.Kind, out var status) && !string.IsNullOrEmpty(status.message))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.HelpBox(status.message, status.type);
                        if (GUILayout.Button(new GUIContent("×", "Dismiss"), EditorStyles.miniButton, GUILayout.Width(20)))
                        {
                            statuses.Remove(schema.Kind);
                            GUIUtility.ExitGUI();
                        }
                    }
                }
            }
        }

        /// <summary>Raised after any preset was applied through this class (kind, targets).</summary>
        public static event Action<GeneratorPresetSchema, Object[]> Applied;

        /// <summary>
        /// Row of buttons that assigns one of the built-in rule assets to an object-reference property
        /// (e.g. GenerationDefaults.CaveRules / DungeonRules). Applies and ends the GUI pass when clicked (one undo step).
        /// </summary>
        public static void DrawBuiltInRulesPicker(SerializedProperty rulesProperty, (string name, string resource, string tooltip)[] entries, Type assetType, string label)
        {
            if (rulesProperty == null || rulesProperty.propertyType != SerializedPropertyType.ObjectReference) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(new GUIContent(label, "Assign one of the built-in rule assets from Resources/" + GenerationDefaults.ResourceFolder + "."));
                foreach (var e in entries)
                {
                    var asset = Resources.Load(e.resource, assetType);
                    bool current = asset != null && rulesProperty.objectReferenceValue == asset && !rulesProperty.hasMultipleDifferentValues;
                    using (new EditorGUI.DisabledScope(asset == null || current))
                    {
                        if (GUILayout.Button(new GUIContent(e.name, asset == null ? "Missing: Resources/" + e.resource : e.tooltip), EditorStyles.miniButton))
                        {
                            rulesProperty.objectReferenceValue = asset;
                            rulesProperty.serializedObject.ApplyModifiedProperties(); // ExitGUI skips the caller's apply
                            GUIUtility.ExitGUI();
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ Actions

        /// <summary>Applies the built-in default (Reset). One undo step.</summary>
        public static GeneratorPresetReport ResetToDefault(GeneratorPresetSchema schema, SerializedObject target)
        {
            var def = schema?.Default;
            if (def == null)
            {
                var r = new GeneratorPresetReport();
                r.Fail("No built-in default for this generator.");
                if (schema != null) SetStatus(schema, MessageType.Error, r.Error);
                return r;
            }
            return ApplyBuiltIn(schema, def, target, $"Reset {schema.DisplayName} to Default");
        }

        public static GeneratorPresetReport ApplyBuiltIn(GeneratorPresetSchema schema, GeneratorPresetBuiltIn builtIn, SerializedObject target, string undoName = null)
        {
            GeneratorPreset temp = null;
            try
            {
                temp = builtIn?.Build();
                if (temp == null)
                {
                    var r = new GeneratorPresetReport();
                    r.Fail($"Built-in preset '{builtIn?.Name}' could not be created (see Console).");
                    SetStatus(schema, MessageType.Error, r.Error);
                    return r;
                }
                temp.name = builtIn.Name;
                return ApplyAndReport(temp, schema, target, undoName ?? $"Apply {schema.DisplayName} Preset '{builtIn.Name}'", "built-in '" + builtIn.Name + "'");
            }
            finally
            {
                if (temp != null) Object.DestroyImmediate(temp);
            }
        }

        /// <summary>Applies a saved preset asset. One undo step.</summary>
        public static GeneratorPresetReport ApplyAsset(GeneratorPreset preset, GeneratorPresetSchema schema, SerializedObject target)
        {
            return ApplyAndReport(preset, schema, target, null, preset != null ? "'" + preset.name + "'" : "preset");
        }

        private static GeneratorPresetReport ApplySelection(GeneratorPresetSchema schema, SerializedObject target, string key)
        {
            if (key != null && key.StartsWith(BuiltInPrefix, StringComparison.Ordinal))
            {
                string name = key.Substring(BuiltInPrefix.Length);
                foreach (var b in schema.BuiltIns)
                    if (b.Name == name) return ApplyBuiltIn(schema, b, target);
            }
            var asset = ResolveAsset(key);
            if (asset != null) return ApplyAsset(asset, schema, target);

            var r = new GeneratorPresetReport();
            r.Fail("The selected preset no longer exists.");
            SetStatus(schema, MessageType.Error, r.Error);
            Invalidate();
            return r;
        }

        private static GeneratorPresetReport ApplyAndReport(GeneratorPreset preset, GeneratorPresetSchema schema, SerializedObject target, string undoName, string label)
        {
            var report = GeneratorPresetSerializer.Apply(preset, schema, target, undoName);
            if (!report.Success)
            {
                SetStatus(schema, MessageType.Error, report.Error);
                return report;
            }
            string note = EditorApplication.isPlaying ? "\nPlay Mode: scene changes are lost when you exit." : string.Empty;
            SetStatus(schema, report.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info,
                $"Applied {label}: " + report.Summary("restored").Substring("restored ".Length) + note);
            try { Applied?.Invoke(schema, target.targetObjects); }
            catch (Exception e) { Debug.LogException(e); }
            return report;
        }

        /// <summary>Asks for a path and saves the current values as a new preset (or overwrites a preset there after confirming). Returns the asset or null.</summary>
        public static GeneratorPreset SaveNew(GeneratorPresetSchema schema, SerializedObject source)
        {
            if (schema == null || source == null || source.targetObject == null) return null;
            string path = EditorUtility.SaveFilePanelInProject($"Save {schema.DisplayName} Preset", $"{schema.DisplayName} Preset", "asset",
                "Save the current settings as a reusable preset asset (keep it outside Resources folders).", GetLastFolder(schema));
            if (string.IsNullOrEmpty(path)) return null;
            path = path.Replace('\\', '/');
            if (IsInResources(path))
            {
                EditorUtility.DisplayDialog("Save Preset", "Presets are editor-only assets. Save them outside Resources folders so they are not included in builds.", "OK");
                return null;
            }

            var report = new GeneratorPresetReport();
            var temp = GeneratorPresetSerializer.Capture(schema, source, report);
            try
            {
                if (!report.Success || temp == null)
                {
                    SetStatus(schema, MessageType.Error, report.Error ?? "Capture failed.");
                    return null;
                }

                GeneratorPreset result;
                var existing = AssetDatabase.LoadMainAssetAtPath(path);
                if (existing != null)
                {
                    if (!(existing is GeneratorPreset existingPreset))
                    {
                        EditorUtility.DisplayDialog("Save Preset", $"A {existing.GetType().Name} asset already exists at:\n{path}\nChoose another name.", "OK");
                        return null;
                    }
                    string question = existingPreset.Kind == schema.Kind
                        ? $"Overwrite the preset '{existingPreset.name}' with the current settings?\n{path}"
                        : $"'{existingPreset.name}' is a {KindName(existingPreset.Kind)} preset.\nReplace it with {schema.DisplayName} settings?\n{path}";
                    if (!EditorUtility.DisplayDialog("Overwrite Preset", question, "Overwrite", "Cancel")) return null;
                    WriteInto(existingPreset, temp);
                    result = existingPreset;
                }
                else
                {
                    result = ScriptableObject.CreateInstance<GeneratorPreset>();
                    result.CopyDataFrom(temp);
                    result.name = Path.GetFileNameWithoutExtension(path);
                    AssetDatabase.CreateAsset(result, path);
                    AssetDatabase.SaveAssets();
                }

                RememberFolder(path);
                Invalidate();
                SetSelection(schema, AssetPrefix + AssetDatabase.AssetPathToGUID(path));
                EditorGUIUtility.PingObject(result);
                SetStatus(schema, report.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info,
                    $"Saved '{result.name}': " + report.Summary("captured").Substring("captured ".Length));
                return result;
            }
            finally
            {
                if (temp != null) Object.DestroyImmediate(temp);
            }
        }

        /// <summary>Replaces a saved preset with the current values after confirmation. Undoable.</summary>
        public static bool Overwrite(GeneratorPreset preset, GeneratorPresetSchema schema, SerializedObject source)
        {
            if (preset == null || schema == null || source == null || source.targetObject == null) return false;
            string question = preset.Kind == schema.Kind || string.IsNullOrEmpty(preset.Kind)
                ? $"Replace the saved values of '{preset.name}' with the current settings?\n{AssetDatabase.GetAssetPath(preset)}"
                : $"'{preset.name}' is a {KindName(preset.Kind)} preset. Replace it with {schema.DisplayName} settings?";
            if (!EditorUtility.DisplayDialog("Overwrite Preset", question, "Overwrite", "Cancel")) return false;

            var report = new GeneratorPresetReport();
            var temp = GeneratorPresetSerializer.Capture(schema, source, report);
            try
            {
                if (!report.Success || temp == null)
                {
                    SetStatus(schema, MessageType.Error, report.Error ?? "Capture failed.");
                    return false;
                }
                WriteInto(preset, temp);
                Invalidate();
                SetStatus(schema, report.Warnings.Count > 0 ? MessageType.Warning : MessageType.Info,
                    $"Overwrote '{preset.name}': " + report.Summary("captured").Substring("captured ".Length));
                return true;
            }
            finally
            {
                if (temp != null) Object.DestroyImmediate(temp);
            }
        }

        private static void WriteInto(GeneratorPreset asset, GeneratorPreset data)
        {
            Undo.RecordObject(asset, "Overwrite Preset");
            asset.CopyDataFrom(data);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }

        // ------------------------------------------------------------------ Lists & selection

        /// <summary>Saved presets of this kind in the project, sorted by name.</summary>
        public static List<GeneratorPreset> FindPresets(GeneratorPresetSchema schema)
        {
            if (cache == null || cache.Exists(p => p == null))
            {
                cache = new List<GeneratorPreset>();
                foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(GeneratorPreset)))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                        if (obj is GeneratorPreset p) cache.Add(p);
                }
                cache.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            }
            var result = new List<GeneratorPreset>();
            if (schema != null)
                foreach (var p in cache) if (p != null && p.Kind == schema.Kind) result.Add(p);
            return result;
        }

        private static GUIContent[] BuildOptions(GeneratorPresetSchema schema, out List<string> keys)
        {
            keys = new List<string>();
            var options = new List<GUIContent>();
            foreach (var b in schema.BuiltIns)
            {
                keys.Add(BuiltInPrefix + b.Name);
                options.Add(new GUIContent("Built-in/" + b.Name.Replace('/', '-'), b.Tooltip));
            }
            var used = new HashSet<string>();
            foreach (var p in FindPresets(schema))
            {
                string path = AssetDatabase.GetAssetPath(p);
                string guid = AssetDatabase.AssetPathToGUID(path);
                if (string.IsNullOrEmpty(guid)) continue;
                string display = p.name.Replace('/', '-');
                if (!used.Add(display)) display = $"{display} ({Path.GetDirectoryName(path)?.Replace('\\', '/').Replace('/', '\u2215')})";
                keys.Add(AssetPrefix + guid);
                options.Add(new GUIContent(display, string.IsNullOrEmpty(p.Description) ? path : p.Description + "\n" + path));
            }
            return options.ToArray();
        }

        private static string GetSelection(GeneratorPresetSchema schema, List<string> keys)
        {
            if (!selections.TryGetValue(schema.Kind, out string key))
                key = EditorPrefs.GetString(PrefPrefix + "Selection." + schema.Kind, null);
            if (key == null || !keys.Contains(key)) key = keys.Count > 0 ? keys[0] : null;
            selections[schema.Kind] = key;
            return key;
        }

        private static void SetSelection(GeneratorPresetSchema schema, string key)
        {
            selections[schema.Kind] = key;
            EditorPrefs.SetString(PrefPrefix + "Selection." + schema.Kind, key ?? string.Empty);
        }

        private static GeneratorPreset ResolveAsset(string key)
        {
            if (key == null || !key.StartsWith(AssetPrefix, StringComparison.Ordinal)) return null;
            string path = AssetDatabase.GUIDToAssetPath(key.Substring(AssetPrefix.Length));
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GeneratorPreset>(path);
        }

        // ------------------------------------------------------------------ Helpers

        private static void SetStatus(GeneratorPresetSchema schema, MessageType type, string message)
        {
            if (schema != null) statuses[schema.Kind] = new Status { type = type, message = message };
        }

        private static string KindName(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return "an empty";
            return GeneratorPresetSchemas.Find(kind)?.DisplayName ?? kind;
        }

        private static bool IsInResources(string path) =>
            ("/" + path + "/").IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Folder shown by save dialogs: last used folder, the schema's suggestion, or Assets.</summary>
        public static string GetLastFolder(GeneratorPresetSchema schema = null)
        {
            string folder = EditorPrefs.GetString(PrefPrefix + "LastFolder", null);
            if (!string.IsNullOrEmpty(folder) && AssetDatabase.IsValidFolder(folder)) return folder;
            if (schema != null && !string.IsNullOrEmpty(schema.SuggestedFolder) && AssetDatabase.IsValidFolder(schema.SuggestedFolder)) return schema.SuggestedFolder;
            return "Assets";
        }

        public static void RememberFolder(string assetPath)
        {
            string folder = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(folder) && AssetDatabase.IsValidFolder(folder))
                EditorPrefs.SetString(PrefPrefix + "LastFolder", folder);
        }

        /// <summary>One-line description of a stored value (used by the preset inspector).</summary>
        public static string Describe(GeneratorPreset preset, GeneratorPresetValue v)
        {
            switch (v.type)
            {
                case GeneratorPresetValueType.Boolean: return v.intValue != 0 ? "true" : "false";
                case GeneratorPresetValueType.Float: return v.floatValue.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture);
                case GeneratorPresetValueType.String: return "\"" + v.stringValue + "\"";
                case GeneratorPresetValueType.Enum: return string.IsNullOrEmpty(v.stringValue) ? v.intValue.ToString() : v.stringValue;
                case GeneratorPresetValueType.ObjectReference:
                    if (v.objectValue != null) return $"{v.objectValue.name} ({v.objectValue.GetType().Name})";
                    return v.hadObject ? "Missing asset" : "None";
                case GeneratorPresetValueType.Color: return $"RGBA({v.vectorA.x:0.##}, {v.vectorA.y:0.##}, {v.vectorA.z:0.##}, {v.vectorA.w:0.##})";
                case GeneratorPresetValueType.Vector2:
                case GeneratorPresetValueType.Vector2Int: return $"({v.vectorA.x:0.###}, {v.vectorA.y:0.###})";
                case GeneratorPresetValueType.Vector3:
                case GeneratorPresetValueType.Vector3Int: return $"({v.vectorA.x:0.###}, {v.vectorA.y:0.###}, {v.vectorA.z:0.###})";
                case GeneratorPresetValueType.AnimationCurve: return $"Curve ({preset.GetCurve(v.blobIndex)?.length ?? 0} keys)";
                case GeneratorPresetValueType.Gradient: return $"Gradient ({preset.GetGradient(v.blobIndex)?.colorKeys.Length ?? 0} colours)";
                case GeneratorPresetValueType.ArraySize: return $"{v.intValue} elements";
                case GeneratorPresetValueType.Integer:
                case GeneratorPresetValueType.Character:
                case GeneratorPresetValueType.LayerMask: return v.intValue.ToString();
                default: return $"({v.vectorA.x:0.###}, {v.vectorA.y:0.###}, {v.vectorA.z:0.###}, {v.vectorA.w:0.###})";
            }
        }
    }
}
