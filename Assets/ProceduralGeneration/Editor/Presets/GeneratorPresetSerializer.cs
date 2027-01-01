using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>Outcome of a capture or apply. Warnings list skipped values (missing fields, scene references, deleted assets...).</summary>
    public sealed class GeneratorPresetReport
    {
        public bool Success { get; internal set; } = true;
        /// <summary>Values captured or applied.</summary>
        public int Count { get; internal set; }
        public List<string> Warnings { get; } = new List<string>();
        public string Error { get; internal set; }

        internal void Fail(string error)
        {
            Success = false;
            Error = error;
        }

        internal void Warn(string message)
        {
            if (Warnings.Count < 200) Warnings.Add(message);
        }

        public string Summary(string verb)
        {
            if (!Success) return Error;
            var sb = new StringBuilder();
            sb.Append(verb).Append(' ').Append(Count).Append(Count == 1 ? " value" : " values");
            if (Warnings.Count == 0) return sb.Append('.').ToString();
            sb.Append(", ").Append(Warnings.Count).Append(Warnings.Count == 1 ? " skipped:" : " skipped:");
            int shown = Mathf.Min(Warnings.Count, 6);
            for (int i = 0; i < shown; i++) sb.Append("\n• ").Append(Warnings[i]);
            if (Warnings.Count > shown) sb.Append("\n• …and ").Append(Warnings.Count - shown).Append(" more (see Console).");
            return sb.ToString();
        }
    }

    /// <summary>Captures / applies allowlisted serialized properties between targets and <see cref="GeneratorPreset"/> assets.</summary>
    public static class GeneratorPresetSerializer
    {
        private const int MaxDepth = 12;
        private const int MaxValues = 20000;

        // ------------------------------------------------------------------ Capture

        /// <summary>Captures the target's allowlisted values into a new transient (HideAndDontSave) preset. Caller owns it.</summary>
        public static GeneratorPreset Capture(GeneratorPresetSchema schema, SerializedObject source, GeneratorPresetReport report = null)
        {
            var preset = ScriptableObject.CreateInstance<GeneratorPreset>();
            preset.hideFlags = HideFlags.HideAndDontSave;
            preset.name = schema != null ? schema.DisplayName : "Preset";
            CaptureInto(preset, schema, source, report);
            return preset;
        }

        public static GeneratorPreset Capture(GeneratorPresetSchema schema, Object source, GeneratorPresetReport report = null)
        {
            if (source == null)
            {
                report?.Fail("No source object.");
                return null;
            }
            return Capture(schema, new SerializedObject(source), report);
        }

        /// <summary>Replaces the data of <paramref name="preset"/> with the source's current values (including unapplied edits in <paramref name="source"/>).</summary>
        public static void CaptureInto(GeneratorPreset preset, GeneratorPresetSchema schema, SerializedObject source, GeneratorPresetReport report = null)
        {
            report = report ?? new GeneratorPresetReport();
            if (preset == null) { report.Fail("No preset."); return; }
            if (schema == null) { report.Fail("No preset schema."); return; }
            if (source == null || source.targetObject == null) { report.Fail("No source object."); return; }

            preset.BeginWrite(schema.Kind, source.targetObject.GetType().FullName);
            foreach (string root in schema.Paths)
            {
                var prop = source.FindProperty(schema.ToPropertyPath(root));
                if (prop == null)
                {
                    report.Warn($"'{root}' is not a serialized field on {source.targetObject.GetType().Name}.");
                    continue;
                }
                Walk(preset, schema, prop.Copy(), 0, report);
            }
        }

        private static void Walk(GeneratorPreset preset, GeneratorPresetSchema schema, SerializedProperty prop, int depth, GeneratorPresetReport report)
        {
            if (report.Count >= MaxValues) return;
            string key = schema.ToKey(prop.propertyPath);
            if (key == null) return;
            if (depth > MaxDepth)
            {
                report.Warn($"'{key}' is nested too deeply; not saved.");
                return;
            }

            if (prop.propertyType == SerializedPropertyType.Generic)
            {
                if (prop.isArray)
                {
                    int size = prop.arraySize;
                    preset.Add(new GeneratorPresetValue { path = key + ".Array.size", type = GeneratorPresetValueType.ArraySize, intValue = size });
                    report.Count++;
                    for (int i = 0; i < size; i++)
                        Walk(preset, schema, prop.GetArrayElementAtIndex(i), depth + 1, report);
                    return;
                }

                var it = prop.Copy();
                var end = prop.GetEndProperty(true);
                if (!it.Next(true)) return;
                while (!SerializedProperty.EqualContents(it, end))
                {
                    Walk(preset, schema, it.Copy(), depth + 1, report);
                    if (!it.Next(false)) break;
                }
                return;
            }

            var value = new GeneratorPresetValue { path = key };
            if (!Read(preset, prop, value, report, key)) return;
            preset.Add(value);
            report.Count++;
        }

        private static bool Read(GeneratorPreset preset, SerializedProperty p, GeneratorPresetValue v, GeneratorPresetReport report, string key)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer: v.type = GeneratorPresetValueType.Integer; v.intValue = p.longValue; return true;
                case SerializedPropertyType.Boolean: v.type = GeneratorPresetValueType.Boolean; v.intValue = p.boolValue ? 1 : 0; return true;
                case SerializedPropertyType.Float: v.type = GeneratorPresetValueType.Float; v.floatValue = p.doubleValue; return true;
                case SerializedPropertyType.String: v.type = GeneratorPresetValueType.String; v.stringValue = p.stringValue; return true;
                case SerializedPropertyType.Character: v.type = GeneratorPresetValueType.Character; v.intValue = p.intValue; return true;
                case SerializedPropertyType.LayerMask: v.type = GeneratorPresetValueType.LayerMask; v.intValue = p.intValue; return true;
                case SerializedPropertyType.Enum:
                    v.type = GeneratorPresetValueType.Enum;
                    v.intValue = p.intValue;
                    int index = p.enumValueIndex;
                    var names = p.enumNames;
                    v.stringValue = index >= 0 && index < names.Length ? names[index] : null;
                    return true;
                case SerializedPropertyType.Color:
                    v.type = GeneratorPresetValueType.Color;
                    var c = p.colorValue;
                    v.vectorA = new Vector4(c.r, c.g, c.b, c.a);
                    return true;
                case SerializedPropertyType.Vector2: v.type = GeneratorPresetValueType.Vector2; v.vectorA = p.vector2Value; return true;
                case SerializedPropertyType.Vector3: v.type = GeneratorPresetValueType.Vector3; v.vectorA = p.vector3Value; return true;
                case SerializedPropertyType.Vector4: v.type = GeneratorPresetValueType.Vector4; v.vectorA = p.vector4Value; return true;
                case SerializedPropertyType.Quaternion:
                    v.type = GeneratorPresetValueType.Quaternion;
                    var q = p.quaternionValue;
                    v.vectorA = new Vector4(q.x, q.y, q.z, q.w);
                    return true;
                case SerializedPropertyType.Rect:
                    v.type = GeneratorPresetValueType.Rect;
                    var r = p.rectValue;
                    v.vectorA = new Vector4(r.x, r.y, r.width, r.height);
                    return true;
                case SerializedPropertyType.Bounds:
                    v.type = GeneratorPresetValueType.Bounds;
                    var b = p.boundsValue;
                    v.vectorA = b.center;
                    v.vectorB = b.size;
                    return true;
                case SerializedPropertyType.Vector2Int: v.type = GeneratorPresetValueType.Vector2Int; v.vectorA = (Vector2)p.vector2IntValue; return true;
                case SerializedPropertyType.Vector3Int: v.type = GeneratorPresetValueType.Vector3Int; v.vectorA = (Vector3)p.vector3IntValue; return true;
                case SerializedPropertyType.RectInt:
                    v.type = GeneratorPresetValueType.RectInt;
                    var ri = p.rectIntValue;
                    v.vectorA = new Vector4(ri.x, ri.y, ri.width, ri.height);
                    return true;
                case SerializedPropertyType.BoundsInt:
                    v.type = GeneratorPresetValueType.BoundsInt;
                    var bi = p.boundsIntValue;
                    v.vectorA = (Vector3)bi.position;
                    v.vectorB = (Vector3)bi.size;
                    return true;
                case SerializedPropertyType.AnimationCurve:
                    v.type = GeneratorPresetValueType.AnimationCurve;
                    v.blobIndex = preset.AddCurve(p.animationCurveValue);
                    return true;
                case SerializedPropertyType.Gradient:
                    v.type = GeneratorPresetValueType.Gradient;
                    v.blobIndex = preset.AddGradient(p.gradientValue);
                    return true;
                case SerializedPropertyType.ObjectReference:
                    v.type = GeneratorPresetValueType.ObjectReference;
                    var obj = p.objectReferenceValue;
                    if (obj == null)
                    {
                        v.hadObject = false;
                        return true;
                    }
                    if (!EditorUtility.IsPersistent(obj))
                    {
                        // Scene objects and transient generated output cannot be restored from an asset.
                        report.Warn($"'{key}' references scene object '{obj.name}'; not saved (only project assets are).");
                        return false;
                    }
                    v.objectValue = obj;
                    v.hadObject = true;
                    return true;
                default:
                    report.Warn($"'{key}' has unsupported type {p.propertyType}; not saved.");
                    return false;
            }
        }

        // ------------------------------------------------------------------ Apply

        /// <summary>
        /// Applies <paramref name="preset"/> to the targets of <paramref name="target"/> as one undo step.
        /// Values outside the schema allowlist, for other field types, or for deleted assets are skipped and reported.
        /// Call between target.Update() and the caller's ApplyModifiedProperties (this applies itself).
        /// </summary>
        public static GeneratorPresetReport Apply(GeneratorPreset preset, GeneratorPresetSchema schema, SerializedObject target, string undoName = null)
        {
            var report = new GeneratorPresetReport();
            if (preset == null) { report.Fail("No preset selected."); return report; }
            if (schema == null) { report.Fail("No preset schema."); return report; }
            if (target == null || target.targetObject == null) { report.Fail("Nothing to apply the preset to."); return report; }
            if (!string.IsNullOrEmpty(preset.Kind) && preset.Kind != schema.Kind)
            {
                report.Fail($"Preset '{preset.name}' is a '{preset.Kind}' preset, not '{schema.Kind}'.");
                return report;
            }
            if (preset.IsEmpty) { report.Fail($"Preset '{preset.name}' has no saved values."); return report; }
            if (preset.FormatVersion > GeneratorPreset.CurrentFormatVersion)
                report.Warn($"Preset was saved by a newer tool version (format {preset.FormatVersion}); unknown data is ignored.");

            foreach (var t in target.targetObjects)
            {
                if (t != null && (t.hideFlags & HideFlags.NotEditable) != 0)
                {
                    report.Fail($"'{t.name}' is not editable.");
                    return report;
                }
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(undoName ?? $"Apply {schema.DisplayName} Preset '{preset.name}'");

            foreach (var v in preset.Values)
            {
                if (v == null || string.IsNullOrEmpty(v.path)) continue;
                string key = schema.Migrate(v.path);
                if (!schema.IsAllowed(key))
                {
                    report.Warn($"'{v.path}' is not part of the {schema.DisplayName} settings.");
                    continue;
                }
                var prop = target.FindProperty(schema.ToPropertyPath(key));
                if (prop == null)
                {
                    report.Warn($"'{key}' no longer exists on {target.targetObject.GetType().Name}.");
                    continue;
                }
                if (Write(preset, prop, v, report, key))
                    report.Count++;
            }

            target.ApplyModifiedProperties();
            try
            {
                schema.AfterApply?.Invoke(target.targetObjects);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                report.Warn("After-apply step failed: " + e.Message);
            }
            Undo.CollapseUndoOperations(group);

            if (report.Warnings.Count > 0)
                Debug.LogWarning($"[Presets] Applied '{preset.name}' with {report.Warnings.Count} skipped value(s):\n" + string.Join("\n", report.Warnings));
            return report;
        }

        public static GeneratorPresetReport Apply(GeneratorPreset preset, GeneratorPresetSchema schema, Object target, string undoName = null)
        {
            if (target == null)
            {
                var r = new GeneratorPresetReport();
                r.Fail("Nothing to apply the preset to.");
                return r;
            }
            var so = new SerializedObject(target);
            so.Update();
            return Apply(preset, schema, so, undoName);
        }

        private static bool IsIntegral(GeneratorPresetValueType t) =>
            t == GeneratorPresetValueType.Integer || t == GeneratorPresetValueType.Enum ||
            t == GeneratorPresetValueType.Character || t == GeneratorPresetValueType.LayerMask ||
            t == GeneratorPresetValueType.Boolean || t == GeneratorPresetValueType.ArraySize;

        private static bool Write(GeneratorPreset preset, SerializedProperty p, GeneratorPresetValue v, GeneratorPresetReport report, string key)
        {
            string mismatch = $"'{key}' changed type ({v.type} saved, field is {p.propertyType}).";

            if (v.type == GeneratorPresetValueType.ArraySize)
            {
                if (p.propertyType != SerializedPropertyType.ArraySize && p.propertyType != SerializedPropertyType.Integer) { report.Warn(mismatch); return false; }
                p.intValue = (int)Math.Max(0, Math.Min(v.intValue, 100000));
                return true;
            }

            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.Character:
                case SerializedPropertyType.LayerMask:
                    if (v.type == GeneratorPresetValueType.Float) { p.longValue = (long)Math.Round(v.floatValue); return true; }
                    if (!IsIntegral(v.type)) { report.Warn(mismatch); return false; }
                    if (p.propertyType == SerializedPropertyType.Integer) p.longValue = v.intValue;
                    else p.intValue = (int)v.intValue;
                    return true;
                case SerializedPropertyType.Enum:
                    if (!IsIntegral(v.type)) { report.Warn(mismatch); return false; }
                    int byName = string.IsNullOrEmpty(v.stringValue) ? -1 : Array.IndexOf(p.enumNames, v.stringValue);
                    if (byName >= 0) p.enumValueIndex = byName;
                    else p.intValue = (int)v.intValue;
                    return true;
                case SerializedPropertyType.Boolean:
                    if (!IsIntegral(v.type)) { report.Warn(mismatch); return false; }
                    p.boolValue = v.intValue != 0;
                    return true;
                case SerializedPropertyType.Float:
                    if (v.type == GeneratorPresetValueType.Float) p.doubleValue = v.floatValue;
                    else if (v.type == GeneratorPresetValueType.Integer) p.doubleValue = v.intValue;
                    else { report.Warn(mismatch); return false; }
                    return true;
                case SerializedPropertyType.String:
                    if (v.type != GeneratorPresetValueType.String) { report.Warn(mismatch); return false; }
                    p.stringValue = v.stringValue ?? string.Empty;
                    return true;
                case SerializedPropertyType.Color:
                    if (v.type != GeneratorPresetValueType.Color) { report.Warn(mismatch); return false; }
                    p.colorValue = new Color(v.vectorA.x, v.vectorA.y, v.vectorA.z, v.vectorA.w);
                    return true;
                case SerializedPropertyType.Vector2:
                    if (!IsVector(v.type)) { report.Warn(mismatch); return false; }
                    p.vector2Value = v.vectorA;
                    return true;
                case SerializedPropertyType.Vector3:
                    if (!IsVector(v.type)) { report.Warn(mismatch); return false; }
                    p.vector3Value = v.vectorA;
                    return true;
                case SerializedPropertyType.Vector4:
                    if (!IsVector(v.type)) { report.Warn(mismatch); return false; }
                    p.vector4Value = v.vectorA;
                    return true;
                case SerializedPropertyType.Vector2Int:
                    if (!IsVector(v.type)) { report.Warn(mismatch); return false; }
                    p.vector2IntValue = new Vector2Int(Mathf.RoundToInt(v.vectorA.x), Mathf.RoundToInt(v.vectorA.y));
                    return true;
                case SerializedPropertyType.Vector3Int:
                    if (!IsVector(v.type)) { report.Warn(mismatch); return false; }
                    p.vector3IntValue = new Vector3Int(Mathf.RoundToInt(v.vectorA.x), Mathf.RoundToInt(v.vectorA.y), Mathf.RoundToInt(v.vectorA.z));
                    return true;
                case SerializedPropertyType.Quaternion:
                    if (v.type != GeneratorPresetValueType.Quaternion) { report.Warn(mismatch); return false; }
                    p.quaternionValue = new Quaternion(v.vectorA.x, v.vectorA.y, v.vectorA.z, v.vectorA.w);
                    return true;
                case SerializedPropertyType.Rect:
                    if (v.type != GeneratorPresetValueType.Rect && v.type != GeneratorPresetValueType.RectInt) { report.Warn(mismatch); return false; }
                    p.rectValue = new Rect(v.vectorA.x, v.vectorA.y, v.vectorA.z, v.vectorA.w);
                    return true;
                case SerializedPropertyType.RectInt:
                    if (v.type != GeneratorPresetValueType.Rect && v.type != GeneratorPresetValueType.RectInt) { report.Warn(mismatch); return false; }
                    p.rectIntValue = new RectInt(Mathf.RoundToInt(v.vectorA.x), Mathf.RoundToInt(v.vectorA.y), Mathf.RoundToInt(v.vectorA.z), Mathf.RoundToInt(v.vectorA.w));
                    return true;
                case SerializedPropertyType.Bounds:
                    if (v.type != GeneratorPresetValueType.Bounds) { report.Warn(mismatch); return false; }
                    p.boundsValue = new Bounds(v.vectorA, v.vectorB);
                    return true;
                case SerializedPropertyType.BoundsInt:
                    if (v.type != GeneratorPresetValueType.BoundsInt) { report.Warn(mismatch); return false; }
                    p.boundsIntValue = new BoundsInt(
                        new Vector3Int(Mathf.RoundToInt(v.vectorA.x), Mathf.RoundToInt(v.vectorA.y), Mathf.RoundToInt(v.vectorA.z)),
                        new Vector3Int(Mathf.RoundToInt(v.vectorB.x), Mathf.RoundToInt(v.vectorB.y), Mathf.RoundToInt(v.vectorB.z)));
                    return true;
                case SerializedPropertyType.AnimationCurve:
                    if (v.type != GeneratorPresetValueType.AnimationCurve) { report.Warn(mismatch); return false; }
                    p.animationCurveValue = GeneratorPreset.CopyCurve(preset.GetCurve(v.blobIndex));
                    return true;
                case SerializedPropertyType.Gradient:
                    if (v.type != GeneratorPresetValueType.Gradient) { report.Warn(mismatch); return false; }
                    var gradient = preset.GetGradient(v.blobIndex);
                    if (gradient == null) { report.Warn($"'{key}' gradient data is missing."); return false; }
                    p.gradientValue = GeneratorPreset.CopyGradient(gradient);
                    return true;
                case SerializedPropertyType.ObjectReference:
                    if (v.type != GeneratorPresetValueType.ObjectReference) { report.Warn(mismatch); return false; }
                    if (v.hadObject && v.objectValue == null)
                    {
                        report.Warn($"'{key}': the saved asset was deleted; current value kept.");
                        return false;
                    }
                    p.objectReferenceValue = v.objectValue;
                    if (v.objectValue != null && p.objectReferenceValue != v.objectValue)
                    {
                        report.Warn($"'{key}': '{v.objectValue.name}' ({v.objectValue.GetType().Name}) does not fit this field.");
                        return false;
                    }
                    return true;
                default:
                    report.Warn($"'{key}' has unsupported type {p.propertyType}.");
                    return false;
            }
        }

        private static bool IsVector(GeneratorPresetValueType t) =>
            t == GeneratorPresetValueType.Vector2 || t == GeneratorPresetValueType.Vector3 || t == GeneratorPresetValueType.Vector4 ||
            t == GeneratorPresetValueType.Vector2Int || t == GeneratorPresetValueType.Vector3Int;

        // ------------------------------------------------------------------ Helpers

        /// <summary>Allowlisted paths that the target does not serialize (e.g. a private field without [SerializeField]).</summary>
        public static List<string> FindMissingPaths(GeneratorPresetSchema schema, SerializedObject target)
        {
            var missing = new List<string>();
            if (schema == null || target == null || target.targetObject == null) return missing;
            foreach (string p in schema.Paths)
                if (target.FindProperty(schema.ToPropertyPath(p)) == null) missing.Add(p);
            return missing;
        }

        /// <summary>
        /// Captures the values of a fresh, never-enabled <typeparamref name="T"/> (field initializers), optionally configured first.
        /// Components are added to a hidden, inactive GameObject, so Awake/OnEnable never run. Returns a transient preset.
        /// </summary>
        public static GeneratorPreset CaptureFromTemporary<T>(GeneratorPresetSchema schema, string presetName, Action<T> configure = null) where T : Object
        {
            Object temp = null;
            GameObject host = null;
            try
            {
                if (typeof(Component).IsAssignableFrom(typeof(T)))
                {
                    host = EditorUtility.CreateGameObjectWithHideFlags("Preset Defaults (temporary)", HideFlags.HideAndDontSave);
                    host.SetActive(false);
                    temp = host.AddComponent(typeof(T));
                }
                else if (typeof(ScriptableObject).IsAssignableFrom(typeof(T)))
                {
                    temp = ScriptableObject.CreateInstance(typeof(T));
                    temp.hideFlags = HideFlags.HideAndDontSave;
                }
                if (temp == null) return null;

                configure?.Invoke((T)temp);
                var report = new GeneratorPresetReport();
                var preset = Capture(schema, new SerializedObject(temp), report);
                if (preset != null) preset.name = presetName;
                return preset;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return null;
            }
            finally
            {
                if (host != null) Object.DestroyImmediate(host);
                else if (temp != null) Object.DestroyImmediate(temp);
            }
        }

        /// <summary>Captures an existing object (e.g. a default rules asset) into a transient preset.</summary>
        public static GeneratorPreset CaptureFromObject(GeneratorPresetSchema schema, Object source, string presetName)
        {
            if (source == null) return null;
            var preset = Capture(schema, new SerializedObject(source));
            if (preset != null) preset.name = presetName;
            return preset;
        }
    }
}
