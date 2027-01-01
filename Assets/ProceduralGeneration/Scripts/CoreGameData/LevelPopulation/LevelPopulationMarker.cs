using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Added to every object placed by the level population system (and to objects spawned by the legacy
/// NumberOfEnemies / NumberOfSpwner / EventsInTheRoom path, with <see cref="legacy"/> = true).
/// Lets gameplay code find spawn points, spawners and enemies and their generated coordinates.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Procedural Generation/Level Population Marker")]
public class LevelPopulationMarker : MonoBehaviour
{
    public LevelPopulationCategory category;
    public string entryLabel;
    /// <summary>0-based room/region index of the anchor, -1 if unknown.</summary>
    public int regionIndex = -1;
    /// <summary>Floor surface point the object was placed on (world space).</summary>
    public Vector3 anchorSurface;
    /// <summary>Axis used as "up" for this level.</summary>
    public Vector3 upAxis = Vector3.up;
    /// <summary>Index of the placement within its entry (0..count-1).</summary>
    public int indexInEntry;
    /// <summary>True when the anchor had to be shared with another placement.</summary>
    public bool sharedAnchor;
    /// <summary>True for content spawned by the legacy per-room enemy/event fields.</summary>
    public bool legacy;

    static readonly List<LevelPopulationMarker> s_all = new List<LevelPopulationMarker>();

    /// <summary>Every enabled marker (any scene).</summary>
    public static IReadOnlyList<LevelPopulationMarker> All => s_all;

    void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
    void OnDisable() { s_all.Remove(this); }

    /// <summary>Enabled markers of one category, optionally restricted to a region (-1 = any). Legacy markers excluded unless asked.</summary>
    public static List<LevelPopulationMarker> Find(LevelPopulationCategory category, int regionIndex = -1, bool includeLegacy = false, List<LevelPopulationMarker> results = null)
    {
        results ??= new List<LevelPopulationMarker>();
        foreach (LevelPopulationMarker m in s_all)
        {
            if (m == null || m.category != category) continue;
            if (!includeLegacy && m.legacy) continue;
            if (regionIndex >= 0 && m.regionIndex != regionIndex) continue;
            results.Add(m);
        }
        return results;
    }

    public static LevelPopulationMarker Tag(GameObject go, LevelPopulationCategory category, string label, int regionIndex,
        Vector3 anchorSurface, Vector3 up, bool legacy)
    {
        if (go == null) return null;
        LevelPopulationMarker m = go.GetComponent<LevelPopulationMarker>();
        if (m == null) m = go.AddComponent<LevelPopulationMarker>();
        m.category = category;
        m.entryLabel = label;
        m.regionIndex = regionIndex;
        m.anchorSurface = anchorSurface;
        m.upAxis = up;
        m.legacy = legacy;
        return m;
    }
}
