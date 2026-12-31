using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace ProceduralGenerationTool.Planets
{
    /// <summary>
    /// Scene component that shows a procedural planet in its MeshFilter.
    /// The generated mesh is transient (HideFlags.DontSave): it is never written into the scene and is
    /// rebuilt deterministically from the serialized settings whenever the component is enabled
    /// (scene load, domain reload, play mode, builds). Use a baked mesh asset to keep a fixed result.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [AddComponentMenu("Procedural Generation/Procedural Planet")]
    public sealed class ProceduralPlanet : MonoBehaviour
    {
        /// <summary>Resources path of the default material (Assets/ProceduralGeneration/Resources/ProceduralPlanet).</summary>
        public const string DefaultMaterialResource = "ProceduralPlanet/PlanetSurface";
        public const string SurfaceShaderName = "Procedural Generation/Planet Surface";

        [SerializeField] private PlanetSettings settings = new PlanetSettings();
        [SerializeField, Tooltip("Optional saved mesh asset. When assigned it is displayed instead of generating.")]
        private Mesh bakedMesh;
        [SerializeField, Tooltip("Editor only: rebuild automatically when settings change.")]
        private bool autoRegenerate = true;
        [SerializeField, Tooltip("Also assign the mesh to a MeshCollider on this GameObject, if there is one.")]
        private bool updateCollider = true;
        [SerializeField, HideInInspector] private bool hasOutput = true;

        [NonSerialized] private Mesh generatedMesh;
        [NonSerialized] private Material fallbackMaterial;
        [NonSerialized] private int builtHash;
#if UNITY_EDITOR
        [NonSerialized] private bool refreshQueued;
#endif

        /// <summary>Raised after the displayed mesh changes (generate, bake swap or clear).</summary>
        public event Action<ProceduralPlanet> MeshChanged;

        /// <summary>Live settings. Call <see cref="Generate"/> after changing them at runtime.</summary>
        public PlanetSettings Settings
        {
            get => settings ?? (settings = new PlanetSettings());
            set => settings = value ?? new PlanetSettings();
        }

        /// <summary>Saved mesh asset shown instead of the generated one. Assigning it refreshes the planet.</summary>
        public Mesh BakedMesh
        {
            get => bakedMesh;
            set
            {
                bakedMesh = value;
                if (value != null) hasOutput = true;
                Refresh();
            }
        }

        public bool AutoRegenerate { get => autoRegenerate; set => autoRegenerate = value; }
        public bool HasOutput => hasOutput;
        public bool IsUsingBakedMesh => hasOutput && bakedMesh != null;

        /// <summary>The transient generated mesh, or null. Owned by this component; do not destroy or save it directly.</summary>
        public Mesh GeneratedMesh => generatedMesh;

        /// <summary>The mesh currently shown (baked or generated), or null.</summary>
        public Mesh CurrentMesh => IsUsingBakedMesh ? bakedMesh : generatedMesh;

        /// <summary>Creates a planet GameObject at runtime or in the editor (not Undo-registered).</summary>
        public static ProceduralPlanet Create(PlanetSettings settings, Transform parent = null, string name = "Procedural Planet")
        {
            var go = new GameObject(name);
            go.SetActive(false); // configure before OnEnable so the planet is only built once
            if (parent != null) go.transform.SetParent(parent, false);
            var planet = go.AddComponent<ProceduralPlanet>();
            planet.settings = settings != null ? settings.Clone() : new PlanetSettings();
            go.SetActive(true);
            return planet;
        }

        /// <summary>Rebuilds the procedural mesh from the settings and stops using any baked mesh.</summary>
        public void Generate()
        {
            hasOutput = true;
            bakedMesh = null;
            Refresh();
        }

        /// <summary>Removes the displayed mesh. The planet stays empty (also after reload) until Generate.</summary>
        public void Clear()
        {
            hasOutput = false;
            Refresh();
        }

        /// <summary>Re-applies the serialized state (generated, baked or cleared) to the MeshFilter.</summary>
        public void Refresh()
        {
            if (!CanShowMesh()) return;
            EnsureMaterial();

            Mesh shown = null;
            if (hasOutput && bakedMesh != null)
            {
                ReleaseGeneratedMesh();
                shown = bakedMesh;
            }
            else if (hasOutput)
            {
                if (generatedMesh == null)
                    generatedMesh = new Mesh { name = PlanetMeshBuilder.DefaultMeshName, hideFlags = HideFlags.DontSave };
                PlanetMeshBuilder.Build(generatedMesh, Settings);
                builtHash = Settings.ComputeHash();
                shown = generatedMesh;
            }
            else
            {
                ReleaseGeneratedMesh();
            }

            Assign(shown);
            MeshChanged?.Invoke(this);
        }

        private bool CanShowMesh()
        {
            // Never write meshes into prefab assets; only enabled scene/prefab-stage instances own a mesh
            // (disabled ones apply their state in OnEnable, so OnDisable always gets to release it).
            return this != null && isActiveAndEnabled && gameObject.scene.IsValid();
        }

        private void OnEnable()
        {
            Refresh();
        }

        private void OnDisable()
        {
            // Destroying here (rather than OnDestroy) also covers domain reloads, so meshes never leak.
            var filter = GetComponent<MeshFilter>();
            if (filter != null && generatedMesh != null && filter.sharedMesh == generatedMesh) filter.sharedMesh = null;
            var meshCollider = GetComponent<MeshCollider>();
            if (meshCollider != null && generatedMesh != null && meshCollider.sharedMesh == generatedMesh) meshCollider.sharedMesh = null;
            ReleaseGeneratedMesh();

            if (fallbackMaterial != null)
            {
                var meshRenderer = GetComponent<MeshRenderer>();
                if (meshRenderer != null && meshRenderer.sharedMaterial == fallbackMaterial) meshRenderer.sharedMaterial = null;
                DestroyObject(fallbackMaterial);
                fallbackMaterial = null;
            }
        }

        private void Assign(Mesh mesh)
        {
            var filter = GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != mesh) filter.sharedMesh = mesh;

            if (!updateCollider) return;
            var meshCollider = GetComponent<MeshCollider>();
            if (meshCollider == null) return;
            meshCollider.sharedMesh = null; // forces re-cooking when the same mesh object was rebuilt in place
            meshCollider.sharedMesh = mesh;
        }

        private void EnsureMaterial()
        {
            var meshRenderer = GetComponent<MeshRenderer>();
            if (meshRenderer == null || meshRenderer.sharedMaterial != null) return;

            var material = Resources.Load<Material>(DefaultMaterialResource);
            if (material == null)
            {
                if (fallbackMaterial == null)
                {
                    var shader = Shader.Find(SurfaceShaderName);
                    if (shader == null) shader = Shader.Find("Standard");
                    if (shader == null) return;
                    fallbackMaterial = new Material(shader) { name = "Planet Surface (Runtime)", hideFlags = HideFlags.DontSave };
                }
                material = fallbackMaterial;
            }
            meshRenderer.sharedMaterial = material;
        }

        private void ReleaseGeneratedMesh()
        {
            if (generatedMesh == null) return;
            DestroyObject(generatedMesh);
            generatedMesh = null;
            builtHash = 0;
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            Settings.Sanitize();
            if (refreshQueued) return;
            refreshQueued = true;
            // Mesh work is not allowed inside OnValidate; defer it. Also handles Undo/Redo of settings and state.
            EditorApplication.delayCall += DelayedRefresh;
        }

        private void DelayedRefresh()
        {
            refreshQueued = false;
            if (this != null) RefreshIfOutOfDate();
        }
#endif

        /// <summary>
        /// Refreshes only if the displayed mesh no longer matches the serialized state (e.g. after Undo),
        /// or, with Auto Regenerate on, if the settings changed since the last build. Returns true if it rebuilt.
        /// </summary>
        public bool RefreshIfOutOfDate()
        {
            if (!isActiveAndEnabled || !CanShowMesh()) return false;
            var filter = GetComponent<MeshFilter>();
            bool stateOutOfDate = (filter != null && CurrentMesh != filter.sharedMesh)
                                  || (hasOutput && bakedMesh == null && generatedMesh == null)
                                  || (!hasOutput && generatedMesh != null);
            bool settingsChanged = hasOutput && bakedMesh == null && builtHash != Settings.ComputeHash();
            if (!stateOutOfDate && !(autoRegenerate && settingsChanged)) return false;
            Refresh();
            return true;
        }
    }
}
