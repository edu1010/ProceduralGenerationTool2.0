using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Builds <see cref="LevelPopulationAnchorSet"/>s from the generators. Anchor order follows generator order, so a
/// seeded generation gives seeded anchors. Every adapter ignores null/destroyed inputs.
/// Rooms that contain <see cref="LevelPopulationAnchorPoint"/> components use those points instead of the automatic
/// floor detection.
/// </summary>
public static class LevelPopulationAnchors
{
    public const float DefaultCellFootprint = 0.5f;

    static readonly List<LevelPopulationAnchorPoint> s_points = new List<LevelPopulationAnchorPoint>();
    static readonly List<Transform> s_transforms = new List<Transform>();

    // ------------------------------------------------------------------ Connected rooms (XZ, +Y up)

    /// <summary>
    /// Floor tiles of connected-rooms / manual rooms (<see cref="IndependentRoom.GetFloor"/>). Region = position in
    /// <paramref name="rooms"/> (null rooms keep their slot). Skips tiles that are not collapsed as Floor (doors), that
    /// hold a portal, that are inactive, or (when <paramref name="skipOccupiedTiles"/>) that already hold placed content.
    /// </summary>
    public static LevelPopulationAnchorSet FromIndependentRooms(IEnumerable<IndependentRoom> rooms,
        LevelPopulationSurface surface = LevelPopulationSurface.BoundsTop, bool skipOccupiedTiles = true)
    {
        var set = new LevelPopulationAnchorSet(LevelPopulationUpAxis.PositiveY, "connected rooms");
        if (rooms == null) return set;
        Vector3 up = Vector3.up;
        var seen = new HashSet<GameObject>();
        var candidates = new List<GameObject>();
        int region = 0;
        foreach (IndependentRoom room in rooms)
        {
            int r = region++;
            if (room == null) continue;
            if (AddAnchorPoints(set, room.transform, r) > 0) continue;

            List<Nodo> floor = room.GetFloor();
            if (floor == null) continue;
            candidates.Clear();
            int typedFloors = 0;
            foreach (Nodo n in floor)
            {
                GameObject tile = n?.asociateGameObjectWithNode;
                if (tile == null || !tile.activeInHierarchy || !seen.Add(tile)) continue;
                if (tile.GetComponentInChildren<TeleportPlayer>(true) != null) continue;
                if (skipOccupiedTiles && HasPlacedContent(tile.transform)) continue;
                candidates.Add(tile);
                if (n.nodeData != null && n.nodeData.GetNodoType() == TypeOfNodes.Floor) typedFloors++;
            }
            // Prefer tiles collapsed as Floor; if the room has no typed info at all, accept every floor node.
            foreach (GameObject tile in candidates)
            {
                if (typedFloors > 0)
                {
                    NodeInfoToCollapse info = tile.GetComponent<NodeInfoToCollapse>();
                    if (info != null && info.GetNodoType() != TypeOfNodes.Floor) continue;
                }
                LevelPopulationGeometry.GetSurface(tile.transform, up, surface, DefaultCellFootprint, out Vector3 p, out float fp);
                set.Add(new LevelPopulationAnchor(p, r, fp, tile.transform, tile));
            }
        }
        return set;
    }

    /// <summary>
    /// Every <see cref="IndependentRoom"/> in the loaded scenes, in a deterministic order (grid bounds x, then z).
    /// Use when no RandomRoomPlacementManager reference is available (manual editor).
    /// </summary>
    public static List<IndependentRoom> FindRoomsInScene()
    {
#if UNITY_2023_1_OR_NEWER
        IndependentRoom[] found = Object.FindObjectsByType<IndependentRoom>(FindObjectsSortMode.None);
#else
        IndependentRoom[] found = Object.FindObjectsOfType<IndependentRoom>();
#endif
        var list = new List<IndependentRoom>();
        foreach (var r in found) if (r != null && r.GetFloor().Count > 0) list.Add(r);
        list.Sort((a, b) =>
        {
            a.TryGetGridBounds(out RectInt ra);
            b.TryGetGridBounds(out RectInt rb);
            int c = ra.x.CompareTo(rb.x);
            if (c != 0) return c;
            c = ra.y.CompareTo(rb.y);
            return c != 0 ? c : string.CompareOrdinal(a.name, b.name);
        });
        return list;
    }

    // ------------------------------------------------------------------ Roguelite rooms (XY, -Z up)

    /// <summary>
    /// Roguelite room instances (<c>DungeonGenerator.roomEvents</c>, or any room root components). Per room, in order:
    /// anchor points if present; otherwise descendants named <paramref name="floorName"/> (inactive layout cells included,
    /// cells disabled themselves or overlapping a <paramref name="wallName"/> object excluded); otherwise the room
    /// centre with <paramref name="fallbackFootprint"/> as spread. Objects named <paramref name="playerStartName"/>
    /// are registered as player starts.
    /// </summary>
    public static LevelPopulationAnchorSet FromRogueLiteRooms(IEnumerable<Component> rooms, float fallbackFootprint = 2f,
        string floorName = "Floor", string wallName = "Wall", string playerStartName = "StartPlayer",
        LevelPopulationSurface surface = LevelPopulationSurface.BoundsTop)
    {
        var set = new LevelPopulationAnchorSet(LevelPopulationUpAxis.NegativeZ, "roguelite rooms");
        if (rooms == null) return set;
        Vector3 up = Vector3.back;
        var floors = new List<Transform>();
        var walls = new List<Vector3>();
        int region = 0;
        foreach (Component room in rooms)
        {
            int r = region++;
            if (room == null) continue;
            Transform root = room.transform;
            AddPlayerStarts(set, root, playerStartName);
            if (AddAnchorPoints(set, root, r) > 0) continue;

            floors.Clear();
            walls.Clear();
            s_transforms.Clear();
            root.GetComponentsInChildren(true, s_transforms);
            foreach (Transform t in s_transforms)
            {
                if (t == root) continue;
                if (NameMatches(t.name, floorName)) { if (t.gameObject.activeSelf) floors.Add(t); }
                else if (NameMatches(t.name, wallName)) walls.Add(t.position);
            }
            s_transforms.Clear();

            int added = 0;
            foreach (Transform f in floors)
            {
                if (HasPlacedContent(f)) continue;
                if (OverlapsAny(f.position, walls, up, 0.3f)) continue;
                LevelPopulationGeometry.GetSurface(f, up, surface, DefaultCellFootprint, out Vector3 p, out float fp);
                set.Add(new LevelPopulationAnchor(p, r, fp, root, f.gameObject));
                added++;
            }
            if (added == 0)
                set.Add(new LevelPopulationAnchor(root.position, r, Mathf.Max(0f, fallbackFootprint), root, root.gameObject));
        }
        return set;
    }

    // ------------------------------------------------------------------ Cellular automata (XY, -Z up)

    /// <summary>Floor cells of a cellular automata cave (single region 0). Portal cells are skipped.</summary>
    public static LevelPopulationAnchorSet FromCellularAutomata(CellularAutomata automata,
        LevelPopulationSurface surface = LevelPopulationSurface.BoundsTop)
    {
        var set = new LevelPopulationAnchorSet(LevelPopulationUpAxis.NegativeZ, "cellular automata");
        if (automata == null || automata.posibleEvent == null) return set;
        Vector3 up = Vector3.back;
        var portals = new List<Vector3>();
        if (automata.portalEvent != null)
            foreach (GameObject p in automata.portalEvent) if (p != null) portals.Add(p.transform.position);

        foreach (GameObject cell in automata.posibleEvent)
        {
            if (cell == null || !cell.activeInHierarchy) continue;
            if (OverlapsAny(cell.transform.position, portals, up, 0.3f)) continue;
            if (HasPlacedContent(cell.transform)) continue;
            LevelPopulationGeometry.GetSurface(cell.transform, up, surface, DefaultCellFootprint, out Vector3 pt, out float fp);
            set.Add(new LevelPopulationAnchor(pt, 0, fp, cell.transform, cell));
        }
        return set;
    }

    // ------------------------------------------------------------------ Generic (WFC, manual, custom)

    /// <summary>
    /// Grid nodes (e.g. WFC output). Nodes with a GameObject become tile anchors; nodes without one use
    /// <c>node.position</c> scaled by <paramref name="cellSize"/> + <paramref name="origin"/> as the surface point.
    /// <paramref name="isWalkable"/> filters nodes (null = all). <paramref name="regionOf"/> assigns regions (null = 0).
    /// </summary>
    public static LevelPopulationAnchorSet FromNodes(IEnumerable<Nodo> nodes, LevelPopulationUpAxis upAxis,
        Func<Nodo, bool> isWalkable = null, Func<Nodo, int> regionOf = null, Vector3 cellSize = default, Vector3 origin = default,
        LevelPopulationSurface surface = LevelPopulationSurface.BoundsTop)
    {
        var set = new LevelPopulationAnchorSet(upAxis, "nodes");
        if (nodes == null) return set;
        if (cellSize == default) cellSize = Vector3.one;
        foreach (Nodo n in nodes)
        {
            if (n == null) continue;
            if (isWalkable != null && !isWalkable(n)) continue;
            int region = regionOf != null ? regionOf(n) : 0;
            if (n.asociateGameObjectWithNode != null)
            {
                if (n.asociateGameObjectWithNode.activeInHierarchy && !HasPlacedContent(n.asociateGameObjectWithNode.transform))
                    set.AddTile(n.asociateGameObjectWithNode, region, surface);
            }
            else
            {
                Vector3 p = origin + Vector3.Scale(n.position, cellSize);
                set.AddPoint(p, region, 0.5f * Mathf.Min(Mathf.Abs(cellSize.x), Mathf.Abs(cellSize.z == 0 ? cellSize.y : cellSize.z)));
            }
        }
        return set;
    }

    /// <summary>Floor tile GameObjects grouped by region (index in the outer list). Nulls are skipped.</summary>
    public static LevelPopulationAnchorSet FromTiles(IReadOnlyList<IEnumerable<GameObject>> tilesPerRegion, LevelPopulationUpAxis upAxis,
        LevelPopulationSurface surface = LevelPopulationSurface.BoundsTop)
    {
        var set = new LevelPopulationAnchorSet(upAxis, "tiles");
        if (tilesPerRegion == null) return set;
        for (int r = 0; r < tilesPerRegion.Count; r++) set.AddTiles(tilesPerRegion[r], r, surface);
        return set;
    }

    /// <summary>
    /// Adds every active <see cref="LevelPopulationAnchorPoint"/> below <paramref name="root"/> to <paramref name="set"/>
    /// (player-start points become player starts). Returns the number of placement anchors added.
    /// </summary>
    public static int AddAnchorPoints(LevelPopulationAnchorSet set, Transform root, int regionIndex)
    {
        if (set == null || root == null) return 0;
        int added = 0;
        s_points.Clear();
        root.GetComponentsInChildren(false, s_points);
        foreach (LevelPopulationAnchorPoint p in s_points)
        {
            if (p == null || !p.enabled) continue;
            if (p.isPlayerStart) { set.AddPlayerStart(p.transform.position); continue; }
            set.Add(p.ToAnchor(regionIndex));
            added++;
        }
        s_points.Clear();
        return added;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>True if <paramref name="t"/> already holds content placed by the population system or the legacy events.</summary>
    public static bool HasPlacedContent(Transform t)
    {
        if (t == null) return false;
        for (int i = 0; i < t.childCount; i++)
        {
            if (t.GetChild(i).GetComponent<LevelPopulationMarker>() != null) return true;
        }
        return false;
    }

    static void AddPlayerStarts(LevelPopulationAnchorSet set, Transform root, string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        s_transforms.Clear();
        root.GetComponentsInChildren(true, s_transforms);
        foreach (Transform t in s_transforms)
            if (t != root && NameMatches(t.name, name)) set.AddPlayerStart(t.position);
        s_transforms.Clear();
    }

    /// <summary>"Floor", "Floor (3)" match "Floor"; "FloorParent" does not.</summary>
    static bool NameMatches(string name, string expected)
    {
        if (string.IsNullOrEmpty(expected) || name == null) return false;
        if (!name.StartsWith(expected, StringComparison.OrdinalIgnoreCase)) return false;
        if (name.Length == expected.Length) return true;
        return name[expected.Length] == ' ';
    }

    static bool OverlapsAny(Vector3 p, List<Vector3> others, Vector3 up, float radius)
    {
        float r2 = radius * radius;
        foreach (Vector3 o in others)
        {
            Vector3 d = p - o;
            d -= up * Vector3.Dot(d, up);
            if (d.sqrMagnitude < r2) return true;
        }
        return false;
    }
}
