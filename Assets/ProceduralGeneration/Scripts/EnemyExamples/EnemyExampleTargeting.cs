using System;
using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Target selection shared by the example enemies.
    /// Priority: assigned <see cref="target"/> -> nearest active object with <see cref="fallbackTag"/>
    /// -> nearest <see cref="EnemyExampleDemoTarget"/>. Lookups are throttled and never throw, so an
    /// enemy with nothing to chase simply idles.
    /// </summary>
    [Serializable]
    public sealed class EnemyExampleTargeting
    {
        [Tooltip("Optional explicit target. Leave empty to use the fallbacks below.")]
        public Transform target;

        [Tooltip("Look for the nearest active GameObject with Fallback Tag when no target is assigned.")]
        public bool useTagFallback = true;

        [Tooltip("Tag searched when no target is assigned. Undefined tags are ignored safely.")]
        public string fallbackTag = "Player";

        [Tooltip("Use the nearest EnemyExampleDemoTarget when neither the assigned target nor the tag is found.")]
        public bool useDemoTargetFallback = true;

        [Tooltip("Seconds between fallback searches while no target is known.")]
        [Min(0.05f)] public float reacquireInterval = 0.5f;

        [NonSerialized] private Transform resolved;
        [NonSerialized] private float nextLookupTime;

        /// <summary>Returns the current target or null. Cheap to call every frame.</summary>
        public Transform Resolve(Vector3 from)
        {
            if (IsUsable(target)) return target;
            if (IsUsable(resolved)) return resolved;

            resolved = null;
            if (Time.time < nextLookupTime) return null;
            nextLookupTime = Time.time + Mathf.Max(0.05f, reacquireInterval);
            resolved = EnemyExampleTargetFinder.Find(useTagFallback ? fallbackTag : null, useDemoTargetFallback, from);
            return resolved;
        }

        /// <summary>Sets (or clears, with null) the explicit target and forces a fresh lookup.</summary>
        public void Assign(Transform newTarget)
        {
            target = newTarget;
            resolved = null;
            nextLookupTime = 0f;
        }

        private static bool IsUsable(Transform candidate)
        {
            return candidate != null && candidate.gameObject.activeInHierarchy;
        }
    }

    /// <summary>Stateless fallback search used by <see cref="EnemyExampleTargeting"/>.</summary>
    public static class EnemyExampleTargetFinder
    {
        /// <param name="tag">Tag to search, or null/empty to skip the tag search.</param>
        public static Transform Find(string tag, bool useDemoTargets, Vector3 from)
        {
            if (!string.IsNullOrEmpty(tag))
            {
                GameObject[] tagged = null;
                try
                {
                    tagged = GameObject.FindGameObjectsWithTag(tag);
                }
                catch (UnityException)
                {
                    // Tag is not defined in the Tag Manager: treat as "nothing found".
                }

                Transform best = null;
                float bestSqr = float.PositiveInfinity;
                if (tagged != null)
                {
                    for (int i = 0; i < tagged.Length; i++)
                    {
                        GameObject candidate = tagged[i];
                        if (candidate == null || !candidate.activeInHierarchy) continue;
                        float sqr = (candidate.transform.position - from).sqrMagnitude;
                        if (sqr < bestSqr)
                        {
                            bestSqr = sqr;
                            best = candidate.transform;
                        }
                    }
                }
                if (best != null) return best;
            }

            if (useDemoTargets)
            {
                EnemyExampleDemoTarget demo = EnemyExampleDemoTarget.FindNearest(from);
                if (demo != null) return demo.transform;
            }
            return null;
        }
    }
}
