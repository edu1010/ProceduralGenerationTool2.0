using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Optional demo helper: builds a temporary NavMesh at runtime from the enabled, non-trigger
    /// BoxColliders under <see cref="sourceRoot"/> using the built-in UnityEngine.AI API (no package,
    /// nothing baked to disk). Disable this component (or never add it) to see the enemies' off-mesh
    /// fallback. Real projects should bake with their own NavMesh tooling instead.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyExampleRuntimeNavMesh : MonoBehaviour
    {
        [Tooltip("Root whose child BoxColliders become walkable/obstacle geometry. Empty = this transform.")]
        public Transform sourceRoot;

        public bool buildOnEnable = true;

        [Tooltip("Agent type (0 = Humanoid).")]
        public int agentTypeID = 0;

        [Min(0f)] public float boundsPadding = 1f;

        private NavMeshDataInstance instance;
        private NavMeshData data;

        public bool HasNavMesh => instance.valid;

        private void OnEnable()
        {
            if (buildOnEnable) Build();
        }

        private void OnDisable()
        {
            Clear();
        }

        /// <summary>(Re)builds the NavMesh. Returns false when there is no usable geometry.</summary>
        public bool Build()
        {
            Clear();

            Transform root = sourceRoot != null ? sourceRoot : transform;
            var sources = new List<NavMeshBuildSource>();
            var bounds = new Bounds();
            bool hasBounds = false;

            foreach (BoxCollider box in root.GetComponentsInChildren<BoxCollider>())
            {
                if (!box.enabled || box.isTrigger) continue;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    size = box.size,
                    transform = box.transform.localToWorldMatrix * Matrix4x4.Translate(box.center),
                    area = 0
                });
                if (hasBounds) bounds.Encapsulate(box.bounds);
                else
                {
                    bounds = box.bounds;
                    hasBounds = true;
                }
            }

            if (sources.Count == 0)
            {
                Debug.LogWarning($"{name}: no BoxColliders found under '{root.name}', NavMesh not built.", this);
                return false;
            }

            bounds.Expand(boundsPadding * 2f + 1f);
            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(agentTypeID);
            data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null) return false;

            instance = NavMesh.AddNavMeshData(data);
            return instance.valid;
        }

        public void Clear()
        {
            if (instance.valid) instance.Remove();
            instance = default;
            if (data != null)
            {
                if (Application.isPlaying) Destroy(data);
                else DestroyImmediate(data);
                data = null;
            }
        }
    }
}
