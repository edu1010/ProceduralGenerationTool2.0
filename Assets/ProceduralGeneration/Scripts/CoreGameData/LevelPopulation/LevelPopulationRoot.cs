using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Owner of one level's populated content. Tracks every instance it created (also the ones parented to floor
/// tiles), so <see cref="Clear"/> removes exactly that content and never touches generated geometry.
/// Serialized, so clearing still works after a domain reload or scene save.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[AddComponentMenu("Procedural Generation/Level Population Root")]
public class LevelPopulationRoot : MonoBehaviour
{
    [SerializeField] int levelIndex = -1;
    [SerializeField] int seedUsed;
    [SerializeField] List<GameObject> instances = new List<GameObject>();

    public int LevelIndex { get => levelIndex; internal set => levelIndex = value; }
    /// <summary>Seed the placement used; set it as the fixed seed to reproduce this result.</summary>
    public int SeedUsed { get => seedUsed; internal set => seedUsed = value; }
    public IReadOnlyList<GameObject> Instances => instances;

    internal void Track(GameObject instance)
    {
        if (instance != null) instances.Add(instance);
    }

    /// <summary>Destroys every tracked instance that still exists, then this root.</summary>
    public void Clear()
    {
        for (int i = instances.Count - 1; i >= 0; i--)
        {
            GameObject go = instances[i];
            // Instances parented to the root die with it; the rest are destroyed individually.
            if (go != null && !go.transform.IsChildOf(transform))
                DestroySafe(go);
        }
        instances.Clear();
        DestroySafe(gameObject);
    }

    /// <summary>Clears every population root of <paramref name="scene"/> (all loaded scenes when invalid).</summary>
    public static int ClearAll(Scene scene = default)
    {
        int cleared = 0;
#if UNITY_2023_1_OR_NEWER
        LevelPopulationRoot[] roots = FindObjectsByType<LevelPopulationRoot>(FindObjectsInactive.Include, FindObjectsSortMode.None);
#else
        LevelPopulationRoot[] roots = FindObjectsOfType<LevelPopulationRoot>(true);
#endif
        foreach (LevelPopulationRoot r in roots)
        {
            if (r == null) continue;
            if (scene.IsValid() && r.gameObject.scene != scene) continue;
            r.Clear();
            cleared++;
        }
        return cleared;
    }

    internal static void DestroySafe(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying)
        {
            // Destroy is deferred to the end of the frame: hide it now so a repopulation in the same frame
            // never overlaps the old content (and markers leave LevelPopulationMarker.All immediately).
            if (o is GameObject go) go.SetActive(false);
            Destroy(o);
        }
        else DestroyImmediate(o);
    }
}
