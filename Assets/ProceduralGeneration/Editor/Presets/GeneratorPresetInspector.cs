using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>Read-only summary of a preset asset; only the description is editable.</summary>
    [UnityEditor.CustomEditor(typeof(GeneratorPreset))]
    internal sealed class GeneratorPresetInspector : UnityEditor.Editor
    {
        private bool showValues;
        private Vector2 scroll;

        public override void OnInspectorGUI()
        {
            var preset = (GeneratorPreset)target;
            serializedObject.Update();

            var schema = GeneratorPresetSchemas.Find(preset.Kind);
            EditorGUILayout.LabelField("Generator", schema != null ? schema.DisplayName : (string.IsNullOrEmpty(preset.Kind) ? "(none)" : preset.Kind + " (unknown)"));
            EditorGUILayout.LabelField("Saved from", string.IsNullOrEmpty(preset.CapturedFromType) ? "-" : preset.CapturedFromType);
            EditorGUILayout.LabelField("Format", $"v{preset.FormatVersion}" + (string.IsNullOrEmpty(preset.CapturedUnityVersion) ? "" : $" · Unity {preset.CapturedUnityVersion}"));

            if (string.IsNullOrEmpty(preset.Kind) || preset.IsEmpty)
                EditorGUILayout.HelpBox("This preset is empty. Use Save New… or Overwrite in a generator's Presets box to fill it.", MessageType.Warning);
            else if (schema == null)
                EditorGUILayout.HelpBox($"No generator registered for kind '{preset.Kind}'. It cannot be applied until that schema is registered.", MessageType.Warning);
            if (preset.FormatVersion > GeneratorPreset.CurrentFormatVersion)
                EditorGUILayout.HelpBox("Saved by a newer version of the tool; unknown data is ignored when applying.", MessageType.Info);

            EditorGUILayout.Space(4);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("description"));
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space(4);
            var values = preset.Values;
            showValues = EditorGUILayout.Foldout(showValues, $"Saved values ({values.Count})", true);
            if (!showValues) return;

            using (var view = new EditorGUILayout.ScrollViewScope(scroll, GUILayout.MaxHeight(360)))
            {
                scroll = view.scrollPosition;
                foreach (var v in values)
                {
                    if (v == null) continue;
                    bool allowed = schema == null || schema.IsAllowed(schema.Migrate(v.path));
                    using (new EditorGUI.DisabledScope(!allowed))
                        EditorGUILayout.LabelField(new GUIContent(v.path, allowed ? v.path : v.path + " (ignored: not part of this generator's settings)"),
                            new GUIContent(GeneratorPresetGUI.Describe(preset, v)), EditorStyles.miniLabel);
                }
            }
        }
    }
}
