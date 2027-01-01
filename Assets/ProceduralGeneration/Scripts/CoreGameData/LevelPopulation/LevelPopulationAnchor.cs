using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A walkable spot content can stand on. <see cref="position"/> is the floor SURFACE point (top of the tile along the
/// up axis), not the tile pivot; the placer adds the entry's height offset on top of it.
/// </summary>
public struct LevelPopulationAnchor
{
    /// <summary>World-space floor surface point.</summary>
    public Vector3 position;
    /// <summary>Room / region index (0-based, generator order). Entries use roomNumber = regionIndex + 1.</summary>
    public int regionIndex;
    /// <summary>Half size of the walkable cell in the floor plane. Used when an anchor has to be shared and as a cap for scatter. 0 = point.</summary>
    public float footprintRadius;
    /// <summary>Optional parent used by <see cref="LevelPopulationParentMode.Anchor"/> (falls back to the population root when null/destroyed).</summary>
    public Transform parent;
    /// <summary>Optional object that produced the anchor. If it was set and has since been destroyed, the anchor is skipped.</summary>
    public Object source;
    public bool hasSource;
    /// <summary>Categories accepted here. 0 = every category. Bit = 1 &lt;&lt; (int)LevelPopulationCategory.</summary>
    public int categoryMask;

    public LevelPopulationAnchor(Vector3 position, int regionIndex, float footprintRadius = 0f, Transform parent = null, Object source = null, int categoryMask = 0)
    {
        this.position = position;
        this.regionIndex = regionIndex;
        this.footprintRadius = Mathf.Max(0f, footprintRadius);
        this.parent = parent;
        this.source = source;
        hasSource = !ReferenceEquals(source, null);
        this.categoryMask = categoryMask;
    }

    /// <summary>False if the source object was destroyed after the anchor was collected.</summary>
    public bool IsAlive => !hasSource || source != null;

    public bool Accepts(LevelPopulationCategory category)
    {
        return categoryMask == 0 || (categoryMask & CategoryBit(category)) != 0;
    }

    public static int CategoryBit(LevelPopulationCategory category) => 1 << (int)category;
}

/// <summary>
/// Ordered collection of anchors for one level, plus the axis hint of the generator that produced them.
/// Order matters for determinism: adapters add anchors in generator order.
/// </summary>
public sealed class LevelPopulationAnchorSet
{
    readonly List<LevelPopulationAnchor> _anchors = new List<LevelPopulationAnchor>();
    readonly List<Vector3> _playerStarts = new List<Vector3>();

    /// <summary>Axis used when the level settings say Auto. Adapters set it (XZ generators: PositiveY, XY: NegativeZ).</summary>
    public LevelPopulationUpAxis upAxisHint = LevelPopulationUpAxis.PositiveY;

    /// <summary>Free text describing where the anchors came from (shown in reports).</summary>
    public string sourceDescription = "explicit";

    public IReadOnlyList<LevelPopulationAnchor> Anchors => _anchors;
    public int Count => _anchors.Count;
    /// <summary>Player start points; enemies/spawners keep LevelPopulationSettings.playerStartClearance away from them.</summary>
    public IReadOnlyList<Vector3> PlayerStarts => _playerStarts;

    public LevelPopulationAnchorSet() { }

    public LevelPopulationAnchorSet(LevelPopulationUpAxis upAxisHint, string sourceDescription = "explicit")
    {
        this.upAxisHint = upAxisHint == LevelPopulationUpAxis.Auto ? LevelPopulationUpAxis.PositiveY : upAxisHint;
        this.sourceDescription = sourceDescription;
    }

    public void Add(LevelPopulationAnchor anchor) => _anchors.Add(anchor);

    /// <summary>Adds an explicit floor surface point (e.g. a WFC floor cell centre at floor height).</summary>
    public void AddPoint(Vector3 surfacePoint, int regionIndex = 0, float footprintRadius = 0f, Transform parent = null, int categoryMask = 0)
    {
        _anchors.Add(new LevelPopulationAnchor(surfacePoint, regionIndex, footprintRadius, parent, null, categoryMask));
    }

    /// <summary>
    /// Adds a floor tile. The surface is computed from the tile's active renderers (top along the up axis of
    /// <see cref="upAxisHint"/>) unless <paramref name="surface"/> is TransformPosition. Null tiles are ignored.
    /// </summary>
    public bool AddTile(GameObject tile, int regionIndex = 0, LevelPopulationSurface surface = LevelPopulationSurface.BoundsTop,
        float fallbackFootprint = 0.5f, int categoryMask = 0)
    {
        if (tile == null) return false;
        Vector3 up = new LevelPopulationSettings { upAxis = upAxisHint }.ResolveUp(LevelPopulationUpAxis.PositiveY);
        LevelPopulationGeometry.GetSurface(tile.transform, up, surface, fallbackFootprint, out Vector3 point, out float footprint);
        _anchors.Add(new LevelPopulationAnchor(point, regionIndex, footprint, tile.transform, tile, categoryMask));
        return true;
    }

    /// <summary>Adds several tiles in enumeration order (nulls skipped). Returns how many were added.</summary>
    public int AddTiles(IEnumerable<GameObject> tiles, int regionIndex = 0, LevelPopulationSurface surface = LevelPopulationSurface.BoundsTop,
        float fallbackFootprint = 0.5f)
    {
        if (tiles == null) return 0;
        int added = 0;
        foreach (GameObject t in tiles)
        {
            if (AddTile(t, regionIndex, surface, fallbackFootprint)) added++;
        }
        return added;
    }

    public void AddPlayerStart(Vector3 position) => _playerStarts.Add(position);

    /// <summary>Adds every anchor and player start of <paramref name="other"/> (keeps this set's axis hint).</summary>
    public void AddRange(LevelPopulationAnchorSet other)
    {
        if (other == null) return;
        _anchors.AddRange(other._anchors);
        _playerStarts.AddRange(other._playerStarts);
    }

    public void Clear()
    {
        _anchors.Clear();
        _playerStarts.Clear();
    }

    /// <summary>Number of distinct region indices.</summary>
    public int RegionCount
    {
        get
        {
            var seen = new HashSet<int>();
            foreach (var a in _anchors) seen.Add(a.regionIndex);
            return seen.Count;
        }
    }
}
