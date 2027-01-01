using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>Stored value kinds. Numbers are serialized: never renumber, only append.</summary>
    public enum GeneratorPresetValueType
    {
        Integer = 0,
        Boolean = 1,
        Float = 2,
        String = 3,
        Color = 4,
        ObjectReference = 5,
        Enum = 6,
        Vector2 = 7,
        Vector3 = 8,
        Vector4 = 9,
        Rect = 10,
        ArraySize = 11,
        AnimationCurve = 12,
        Bounds = 13,
        Gradient = 14,
        Quaternion = 15,
        Vector2Int = 16,
        Vector3Int = 17,
        RectInt = 18,
        BoundsInt = 19,
        LayerMask = 20,
        Character = 21,
        Hash128 = 22,
    }

    /// <summary>One captured serialized property (leaf value or array size), keyed by its path relative to the schema root.</summary>
    [Serializable]
    public sealed class GeneratorPresetValue
    {
        public string path;
        public GeneratorPresetValueType type;
        public long intValue;
        public double floatValue;
        public string stringValue;
        public Vector4 vectorA;
        public Vector4 vectorB;
        public UnityEngine.Object objectValue;
        [Tooltip("True when the reference was set at capture time. A null objectValue then means the asset was deleted.")]
        public bool hadObject;
        [Tooltip("Index into the preset's curve or gradient list.")]
        public int blobIndex = -1;
    }

    [Serializable]
    public sealed class GeneratorPresetCurve
    {
        public AnimationCurve curve = new AnimationCurve();
    }

    [Serializable]
    public sealed class GeneratorPresetGradient
    {
        public Gradient gradient = new Gradient();
    }

    /// <summary>
    /// Editor-only snapshot of a generator's allowlisted settings (see <see cref="GeneratorPresetSchema"/>).
    /// Asset references (prefabs, materials, ScriptableObjects) are kept; scene objects and generated output never are.
    /// Lives in an editor assembly: do not save presets inside a Resources folder.
    /// Create presets with the Save New… button drawn by <see cref="GeneratorPresetGUI"/>.
    /// </summary>
    public sealed class GeneratorPreset : ScriptableObject
    {
        /// <summary>Format written by this code. 0 = asset created before versioning (treated as 1).</summary>
        public const int CurrentFormatVersion = 1;

        [SerializeField] private int formatVersion = CurrentFormatVersion;
        [SerializeField] private string kind;
        [SerializeField, TextArea(2, 6)] private string description;
        [SerializeField] private string capturedFromType;
        [SerializeField] private string capturedUnityVersion;
        [SerializeField] private List<GeneratorPresetValue> values = new List<GeneratorPresetValue>();
        [SerializeField] private List<GeneratorPresetCurve> curves = new List<GeneratorPresetCurve>();
        [SerializeField] private List<GeneratorPresetGradient> gradients = new List<GeneratorPresetGradient>();

        /// <summary>Schema kind id (<see cref="GeneratorPresetSchema.Kind"/>). Empty for an empty/new asset.</summary>
        public string Kind => kind ?? string.Empty;
        public int FormatVersion => formatVersion <= 0 ? 1 : formatVersion;
        public string Description { get => description ?? string.Empty; set => description = value; }
        public string CapturedFromType => capturedFromType ?? string.Empty;
        public string CapturedUnityVersion => capturedUnityVersion ?? string.Empty;
        public IReadOnlyList<GeneratorPresetValue> Values => values ?? (values = new List<GeneratorPresetValue>());
        public bool IsEmpty => values == null || values.Count == 0;

        internal AnimationCurve GetCurve(int index)
        {
            return curves != null && index >= 0 && index < curves.Count ? curves[index]?.curve : null;
        }

        internal Gradient GetGradient(int index)
        {
            return gradients != null && index >= 0 && index < gradients.Count ? gradients[index]?.gradient : null;
        }

        internal void BeginWrite(string newKind, string sourceType)
        {
            formatVersion = CurrentFormatVersion;
            kind = newKind;
            capturedFromType = sourceType;
            capturedUnityVersion = Application.unityVersion;
            values = new List<GeneratorPresetValue>();
            curves = new List<GeneratorPresetCurve>();
            gradients = new List<GeneratorPresetGradient>();
        }

        internal void Add(GeneratorPresetValue value) => values.Add(value);

        internal int AddCurve(AnimationCurve curve)
        {
            curves.Add(new GeneratorPresetCurve { curve = curve ?? new AnimationCurve() });
            return curves.Count - 1;
        }

        internal int AddGradient(Gradient gradient)
        {
            gradients.Add(new GeneratorPresetGradient { gradient = gradient ?? new Gradient() });
            return gradients.Count - 1;
        }

        /// <summary>Copies the captured data of <paramref name="source"/> (not the name or description) into this preset.</summary>
        internal void CopyDataFrom(GeneratorPreset source)
        {
            BeginWrite(source.kind, source.capturedFromType);
            capturedUnityVersion = source.capturedUnityVersion;
            foreach (var v in source.Values)
            {
                Add(new GeneratorPresetValue
                {
                    path = v.path, type = v.type, intValue = v.intValue, floatValue = v.floatValue,
                    stringValue = v.stringValue, vectorA = v.vectorA, vectorB = v.vectorB,
                    objectValue = v.objectValue, hadObject = v.hadObject,
                    blobIndex = v.type == GeneratorPresetValueType.AnimationCurve ? AddCurve(CopyCurve(source.GetCurve(v.blobIndex)))
                              : v.type == GeneratorPresetValueType.Gradient ? AddGradient(CopyGradient(source.GetGradient(v.blobIndex)))
                              : -1
                });
            }
        }

        internal static AnimationCurve CopyCurve(AnimationCurve c)
        {
            if (c == null) return new AnimationCurve();
            return new AnimationCurve(c.keys) { preWrapMode = c.preWrapMode, postWrapMode = c.postWrapMode };
        }

        internal static Gradient CopyGradient(Gradient g)
        {
            var copy = new Gradient();
            if (g == null) return copy;
            copy.mode = g.mode;
            copy.SetKeys(g.colorKeys, g.alphaKeys);
            return copy;
        }
    }
}
