using System;
using System.Collections.Generic;

namespace ProceduralGenerationTool.EditorTools.Presets
{
    /// <summary>A built-in (code-defined) preset, e.g. "Default". The factory returns a transient preset owned by the caller.</summary>
    public sealed class GeneratorPresetBuiltIn
    {
        public GeneratorPresetBuiltIn(string name, string tooltip, Func<GeneratorPreset> build)
        {
            Name = name;
            Tooltip = tooltip ?? string.Empty;
            Build = build ?? throw new ArgumentNullException(nameof(build));
        }

        public string Name { get; }
        public string Tooltip { get; }
        /// <summary>Returns a new HideAndDontSave preset (or null on failure). Destroy it with Object.DestroyImmediate when done.</summary>
        public Func<GeneratorPreset> Build { get; }
    }

    /// <summary>
    /// Declares which serialized properties of a target belong to a preset kind. Only allowlisted paths
    /// (and their children) are captured or applied; everything else (scene objects, output, caches) is ignored.
    /// </summary>
    public sealed class GeneratorPresetSchema
    {
        private readonly string[] paths;
        private readonly Dictionary<string, string> renamedPaths = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<GeneratorPresetBuiltIn> builtIns = new List<GeneratorPresetBuiltIn>();

        /// <param name="kind">Stable id saved in preset assets. Never change it once presets exist.</param>
        /// <param name="displayName">Shown in dialogs and default file names.</param>
        /// <param name="targetType">Expected target type (informational; null = any object with matching paths).</param>
        /// <param name="rootPath">Optional property path prefix on the target (e.g. a nested settings field). Keys are stored relative to it.</param>
        /// <param name="allowlist">Serialized property paths, relative to <paramref name="rootPath"/>. Children are included.</param>
        public GeneratorPresetSchema(string kind, string displayName, Type targetType, string rootPath, params string[] allowlist)
        {
            if (string.IsNullOrEmpty(kind)) throw new ArgumentException("Kind is required.", nameof(kind));
            Kind = kind;
            DisplayName = string.IsNullOrEmpty(displayName) ? kind : displayName;
            TargetType = targetType;
            RootPath = rootPath ?? string.Empty;
            paths = allowlist ?? Array.Empty<string>();
        }

        public string Kind { get; }
        public string DisplayName { get; }
        public Type TargetType { get; }
        public string RootPath { get; }
        public IReadOnlyList<string> Paths => paths;
        public IReadOnlyList<GeneratorPresetBuiltIn> BuiltIns => builtIns;

        /// <summary>Optional callback after a preset was applied (inside the same undo group), e.g. to refresh output.</summary>
        public Action<UnityEngine.Object[]> AfterApply { get; set; }

        /// <summary>Optional folder suggested by Save New… when the user has not saved a preset of this kind yet.</summary>
        public string SuggestedFolder { get; set; }
        /// <summary>First built-in, used by Reset to Default. Null if none is registered.</summary>
        public GeneratorPresetBuiltIn Default => builtIns.Count > 0 ? builtIns[0] : null;

        /// <summary>Full property path on the target for a stored key.</summary>
        public string ToPropertyPath(string key) => RootPath.Length == 0 ? key : RootPath + "." + key;

        /// <summary>Key stored in the preset for a full property path, or null if it is outside the root.</summary>
        public string ToKey(string propertyPath)
        {
            if (RootPath.Length == 0) return propertyPath;
            return propertyPath.StartsWith(RootPath + ".", StringComparison.Ordinal) ? propertyPath.Substring(RootPath.Length + 1) : null;
        }

        /// <summary>True when <paramref name="key"/> is an allowlisted path or lies inside one.</summary>
        public bool IsAllowed(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            foreach (var p in paths)
            {
                if (key.Length == p.Length ? string.Equals(key, p, StringComparison.Ordinal)
                    : key.Length > p.Length && key[p.Length] == '.' && key.StartsWith(p, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>Maps keys written by older presets to current ones (applied by prefix, so children follow).</summary>
        public GeneratorPresetSchema RenamePath(string oldPath, string newPath)
        {
            renamedPaths[oldPath] = newPath;
            return this;
        }

        public string Migrate(string key)
        {
            if (string.IsNullOrEmpty(key) || renamedPaths.Count == 0) return key;
            foreach (var pair in renamedPaths)
            {
                if (key == pair.Key) return pair.Value;
                if (key.StartsWith(pair.Key + ".", StringComparison.Ordinal)) return pair.Value + key.Substring(pair.Key.Length);
            }
            return key;
        }

        /// <summary>Registers a built-in preset. The first one registered is the Default (Reset) preset.</summary>
        public GeneratorPresetSchema AddBuiltIn(string name, string tooltip, Func<GeneratorPreset> build)
        {
            builtIns.RemoveAll(b => b.Name == name);
            builtIns.Add(new GeneratorPresetBuiltIn(name, tooltip, build));
            return this;
        }

        /// <summary>Registers a built-in preset as the Default (placed first).</summary>
        public GeneratorPresetSchema SetDefault(string name, string tooltip, Func<GeneratorPreset> build)
        {
            builtIns.RemoveAll(b => b.Name == name);
            builtIns.Insert(0, new GeneratorPresetBuiltIn(name, tooltip, build));
            return this;
        }

        public bool RemoveBuiltIn(string name) => builtIns.RemoveAll(b => b.Name == name) > 0;
    }
}
