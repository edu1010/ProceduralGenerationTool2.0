using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TilesConPathFinding.Astar;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

/// <summary>What to do when a room cannot be placed after all its attempts.</summary>
public enum RoomPlacementFailureMode
{
    /// <summary>Stop placing more rooms (original behaviour), then connect what was placed.</summary>
    StopPlacing = 0,
    /// <summary>Skip that room and keep trying the remaining ones.</summary>
    SkipRoom = 1,
}

/// <summary>Outcome of the last <see cref="RandomRoomPlacementManager.ConnectRoom"/> call.</summary>
public enum RoomConnectionStatus
{
    /// <summary>ConnectRoom has not run since the last reset.</summary>
    NotRun = 0,
    /// <summary>No grid (Init was not called, or the grid was lost on a domain reload).</summary>
    MissingGrid = 1,
    /// <summary>Fewer than two rooms: nothing to connect.</summary>
    NotEnoughRooms = 2,
    /// <summary>Every room is reachable by walking through corridors.</summary>
    Connected = 3,
    /// <summary>Corridors could not reach every group; the remaining groups are linked by legacy portals (opt-in).</summary>
    ConnectedWithPortals = 4,
    /// <summary>Some rooms are not reachable from the others. See disconnectedComponents / disconnectedRooms.</summary>
    Disconnected = 5,
}

/// <summary>
/// Optional placement / connection rules for <see cref="RandomRoomPlacementManager"/>.
/// Placement defaults reproduce the original behaviour; connections are physical corridors by default.
/// </summary>
[Serializable]
public class RoomPlacementSettings
{
    [Header("Placement")]
    [Tooltip("Extra attempts per room after the first one fails (original: 4, i.e. 5 attempts in total).")]
    [Min(0)] public int placementRetriesPerRoom = 4;

    [Tooltip("Pick a new random size on every retry instead of reusing the first one.")]
    public bool rerollSizeOnRetry = false;

    [Tooltip("What to do when a room cannot be placed after all its attempts.")]
    public RoomPlacementFailureMode onPlacementFailure = RoomPlacementFailureMode.StopPlacing;

    [Tooltip("Treat maxWidth / maxHeight as inclusive (original: exclusive).")]
    public bool inclusiveMaxSize = false;

    [Tooltip("Clamp the minimum room size to 3x3 so every room has at least one floor tile (needed for portals and events).")]
    public bool clampMinimumRoomSize = true;

    [Tooltip("Number of empty cells required around a room, besides the room itself. 0 = rooms may touch (original). " +
             "1 or more leaves space for corridors between neighbouring rooms.")]
    [Min(0)] public int roomPadding = 0;

    [Header("Connections")]
    [Tooltip("Corridor searches per room pair. Every search already considers all suitable doors of both rooms; " +
             "a retry only happens when a found route is rejected, and excludes that route's doors.")]
    [Min(1)] public int pathAttemptsPerConnection = 1;

    [Tooltip("Legacy random-wall routing setting, kept for serialized data. The corridor router always tries every " +
             "other room pair (nearest first) before giving up.")]
    [HideInInspector]
    [Min(0)] public int failuresBeforeAlternativeSearch = 10;

    [Tooltip("Maximum door candidates per room in one corridor search (walls nearest to the other room first).")]
    [Min(1)] public int maxWallPickAttempts = 64;

    [Tooltip("Maximum A* states expanded by one corridor search. 0 = automatic (enough to explore the whole grid).")]
    [Min(0)] public int maxSearchExpansions = 0;

    [Tooltip("Maximum corridor length in cells. 0 = unlimited.")]
    [Min(0)] public int maxCorridorLength = 0;

    [Tooltip("Opt-in: after every viable corridor was tried, link the groups that are still unreachable with legacy " +
             "portal pairs (needs the Portal prefab). Off = leave them disconnected and report it.")]
    public bool allowPortalFallback = false;

    [Tooltip("Bake a NavMesh for the generated Level root (only its rooms and corridors) after every room connection, " +
             "including the manual 'Connect rooms' button. Off = no NavMesh (an existing one on the root is cleared).")]
    public bool buildNavMesh = true;

    [Header("Seed")]
    [Tooltip("Use a fixed seed so 'Create rooms and conections' places the same rooms every time. The global random state is restored afterwards.")]
    public bool useFixedSeed = false;
    public int seed = 12345;

    public void Sanitize()
    {
        placementRetriesPerRoom = Mathf.Max(0, placementRetriesPerRoom);
        roomPadding = Mathf.Max(0, roomPadding);
        pathAttemptsPerConnection = Mathf.Max(1, pathAttemptsPerConnection);
        failuresBeforeAlternativeSearch = Mathf.Max(0, failuresBeforeAlternativeSearch);
        maxWallPickAttempts = Mathf.Max(1, maxWallPickAttempts);
        maxSearchExpansions = Mathf.Max(0, maxSearchExpansions);
        maxCorridorLength = Mathf.Max(0, maxCorridorLength);
    }
}

/// <summary>Summary of the last generation / connection, shown in the inspector.</summary>
[Serializable]
public struct RoomPlacementReport
{
    // Placement (reset by CreateNecesaryRooms).
    public int roomsRequested;
    public int roomsPlaced;
    public int roomsFailed;

    // Connection (reset by every ConnectRoom call).
    /// <summary>Corridors built by the last ConnectRoom call.</summary>
    public int corridorsCreated;
    /// <summary>Portal pairs created by the last ConnectRoom call (only with allowPortalFallback).</summary>
    public int portalPairsCreated;
    public RoomConnectionStatus connectionStatus;
    /// <summary>Rooms with walls that took part in the last ConnectRoom call (same order as IndependentRooms).</summary>
    public int roomsConsidered;
    /// <summary>Corridors that already existed before the call; their rooms are not linked again.</summary>
    public int existingCorridors;
    /// <summary>Groups of rooms that can reach each other by walking. 1 = everything is physically connected.</summary>
    public int disconnectedComponents;
    /// <summary>Groups when portals also count as links. Equals disconnectedComponents without portals.</summary>
    public int componentsWithPortals;
    /// <summary>Rooms in the largest walkable group.</summary>
    public int largestComponentRooms;
    /// <summary>Corridor searches that were run.</summary>
    public int pathSearches;
    /// <summary>Room pairs skipped without a search (no free door, or already proven unreachable).</summary>
    public int roomPairsSkipped;
    /// <summary>Total A* states expanded by the last call.</summary>
    public int searchExpansions;
    /// <summary>At least one search stopped at maxSearchExpansions.</summary>
    public bool searchBudgetReached;
    /// <summary>Rooms outside the largest group that have no wall left that could become a door.</summary>
    public int roomsWithoutDoorCandidates;
    /// <summary>corridorGameobject was missing, so no corridor could be built.</summary>
    public bool corridorPrefabMissing;
    /// <summary>Portal fallback was enabled but the portal prefab is missing (or has no TeleportPlayer).</summary>
    public bool portalPrefabMissing;
    /// <summary>Rooms outside the largest group: "#index (x,z)" per room, groups separated by " | ".</summary>
    public string disconnectedRooms;

    // Navigation (reset by every ConnectRoom call).
    public GeneratedNavigationStatus navigationStatus;
    /// <summary>Bake summary or failure reason.</summary>
    public string navigationMessage;
}

[RequireComponent(typeof(AStarCreatePath))]
[ExecuteAlways]
public class RandomRoomPlacementManager : MonoBehaviour
{
    public const int MinimumRoomSize = 3;

    public int maxHeight = 10;
    public int maxWidth = 10;
    public int minHeight = 3;
    public int minWidth = 3;

    public int numberOfRooms = 5;

    public GameObject corridorGameobject;
    GridGenerator gridGenerator;
    private List<IndependentRoom> _independentRooms = new List<IndependentRoom>();
    /// <summary>Every placed room with walls, in placement order. ConnectRoom never removes rooms from it.</summary>
    public List<IndependentRoom> IndependentRooms => _independentRooms.Where(x => x != null && x.GetWalls().Count > 1).ToList();
    public static Action<IndependentRoom> OnAddRoom;
    public static Action<IndependentRoom> OnDeleteRoom;
    public GameObject portal;
    [SerializeField] private TeleportPlayer _portal;

    [SerializeField] private RoomPlacementSettings placementSettings = new RoomPlacementSettings();
    [Tooltip("NavMesh rules copied to the generated Level root before every bake (used when Build Nav Mesh is on).")]
    [SerializeField] private GeneratedLevelNavigationSettings navigationSettings = new GeneratedLevelNavigationSettings();
    [SerializeField, HideInInspector] private RoomPlacementReport lastReport;

    /// <summary>Placement / connection rules.</summary>
    public RoomPlacementSettings PlacementSettings
    {
        get
        {
            if (placementSettings == null) placementSettings = new RoomPlacementSettings();
            return placementSettings;
        }
        set => placementSettings = value ?? new RoomPlacementSettings();
    }

    /// <summary>NavMesh rules applied to the generated Level root.</summary>
    public GeneratedLevelNavigationSettings NavigationSettings
    {
        get
        {
            if (navigationSettings == null) navigationSettings = new GeneratedLevelNavigationSettings();
            return navigationSettings;
        }
        set => navigationSettings = value ?? new GeneratedLevelNavigationSettings();
    }

    public RoomPlacementReport LastReport => lastReport;
    public bool HasGridGenerator => gridGenerator != null && gridGenerator.Grid != null;

    /// <summary>Root that holds the generated rooms and corridors (null before the first connection).</summary>
    public GameObject LevelRoot => LevelPrefab;
    /// <summary>NavMesh component of <see cref="LevelRoot"/>, if it was baked at least once.</summary>
    public GeneratedLevelNavigation LevelNavigation => LevelPrefab != null ? LevelPrefab.GetComponent<GeneratedLevelNavigation>() : null;

    List<IndependentRoom> roomsToConnect;
    // Serialized so a manual 'Connect rooms' after a domain reload keeps using (and re-baking) the same root.
    [SerializeField, HideInInspector] GameObject LevelPrefab;
    public void Init(int MaxHeight,
                     int maxWidth ,
                     GridGenerator gridGenerator,
                     int minHeight,
                     int minWidth,
                     int numberOfRooms
                     ,GameObject corridorGameobject
                     , GameObject portal
        )
    {
        this.maxHeight     = MaxHeight    ;
        this.maxWidth      = maxWidth     ;
        this.minHeight     = minHeight    ;
        this.minWidth      = minWidth     ;
        this.numberOfRooms = numberOfRooms;
        this.corridorGameobject = corridorGameobject;
        this.portal = portal;
        _portal = portal != null ? portal.GetComponent<TeleportPlayer>() : null;
        this.gridGenerator = gridGenerator;
    }

    /// <summary>Same as <see cref="Init"/>, also applying placement rules.</summary>
    public void Init(int MaxHeight, int maxWidth, GridGenerator gridGenerator, int minHeight, int minWidth,
                     int numberOfRooms, GameObject corridorGameobject, GameObject portal, RoomPlacementSettings settings)
    {
        Init(MaxHeight, maxWidth, gridGenerator, minHeight, minWidth, numberOfRooms, corridorGameobject, portal);
        PlacementSettings = settings;
    }

    void OnEnable()
    {
        OnAddRoom += AddRoom;
        OnDeleteRoom += DeleteRoom;
    }

    private void OnDisable()
    {
        OnAddRoom -= AddRoom;
        OnDeleteRoom -= DeleteRoom;
    }

    private void OnValidate()
    {
        PlacementSettings.Sanitize();
        NavigationSettings.Sanitize();
    }

    private void Start(){}
    private void DeleteRoom(IndependentRoom room)
    {
        _independentRooms.Remove(room);
        roomsToConnect?.Remove(room);
    }

    private void AddRoom(IndependentRoom room)
    {
        if (room != null && (room.Owner != null ? room.Owner == this : room.SourceGrid == gridGenerator) &&
            !_independentRooms.Contains(room))
            _independentRooms.Add(room);
    }

    public void CreateNecesaryRooms()
    {
        if (!CanPlaceRooms()) return;
        RoomPlacementSettings settings = PlacementSettings;
        Random.State previousState = Random.state;
        if (settings.useFixedSeed)
            Random.InitState(settings.seed);
        try
        {
            PlaceRooms(numberOfRooms, true);
            ConnectRoom(true); // also bakes the NavMesh of the new Level root
        }
        finally
        {
            if (settings.useFixedSeed)
                Random.state = previousState;
        }
    }


    private void CreateNecesaryRooms(int numberofRooms)
    {
        int before = _independentRooms.Count;
        PlaceRooms(numberofRooms, false);
        if (LevelPrefab == null)
            return; // nothing connected yet: the NavMesh is baked by the next ConnectRoom
        for (int i = before; i < _independentRooms.Count; i++)
            if (_independentRooms[i] != null)
                _independentRooms[i].transform.SetParent(LevelPrefab.transform, true);
        BakeNavigationIfEnabled();
    }

    /// <summary>
    /// Places up to <paramref name="count"/> rooms. A failed room no longer aborts the whole
    /// generation (connections and NavMesh are still built by the caller).
    /// </summary>
    private int PlaceRooms(int count, bool resetReport)
    {
        RoomPlacementSettings settings = PlacementSettings;
        settings.Sanitize();
        if (resetReport)
            lastReport = new RoomPlacementReport();
        lastReport.roomsRequested += Mathf.Max(0, count);

        if (!CanPlaceRooms())
            return 0;

        int placed = 0;
        for (int i = 0; i < count; i++)
        {
            GetRandomRoomSize(out int width, out int height);
            bool roomPlaced = false;
            for (int attempt = 0; attempt <= settings.placementRetriesPerRoom; attempt++)
            {
                if (attempt > 0 && settings.rerollSizeOnRetry)
                    GetRandomRoomSize(out width, out height);

                if (TryPlaceRoom(width, height, settings.roomPadding))
                {
                    roomPlaced = true;
                    break;
                }
            }

            if (roomPlaced)
            {
                placed++;
                continue;
            }

            lastReport.roomsFailed++;
            if (settings.onPlacementFailure == RoomPlacementFailureMode.StopPlacing)
            {
                Debug.LogWarning($"[RandomRoomPlacementManager] Could not place room {i + 1}/{count} after {settings.placementRetriesPerRoom + 1} attempts; stopping placement.", this);
                break;
            }
        }
        lastReport.roomsPlaced += placed;
        return placed;
    }

    private bool CanPlaceRooms()
    {
        if (!HasGridGenerator)
        {
            Debug.LogError("[RandomRoomPlacementManager] No GridGenerator assigned. Call Init(...) first.", this);
            return false;
        }
        if (RoomGenerator.Instance == null)
        {
            Debug.LogError("[RandomRoomPlacementManager] No RoomGenerator instance in the scene.", this);
            return false;
        }
        return true;
    }

    /// <summary>Random room size respecting the configured rules (min/max are swapped if inverted).</summary>
    public void GetRandomRoomSize(out int width, out int height)
    {
        width = RandomSize(minWidth, maxWidth);
        height = RandomSize(minHeight, maxHeight);
    }

    private int RandomSize(int min, int max)
    {
        RoomPlacementSettings settings = PlacementSettings;
        if (max < min)
        {
            int t = min; min = max; max = t;
        }
        int minimum = settings.clampMinimumRoomSize ? MinimumRoomSize : 1;
        min = Mathf.Max(minimum, min);
        max = Mathf.Max(min, max);
        return settings.inclusiveMaxSize ? Random.Range(min - 1, max) + 1 : Random.Range(min, max);
    }

    /// <summary>
    /// Picks a random start node (same random usage as RoomGenerator.GenerateRandomRoom), validates the
    /// whole area (plus padding) and generates the room. Validating the full area prevents rooms from
    /// enclosing other rooms and avoids the partially-created room objects of a failed GenerateRoom.
    /// </summary>
    private bool TryPlaceRoom(int width, int height, int padding)
    {
        if (width + 2L * padding >= gridGenerator.Grid.GetLength(0) ||
            height + 2L * padding >= gridGenerator.Grid.GetLength(1))
            return false;
        Nodo startPos = gridGenerator.GetRandomNode();
        if (startPos == null)
            return false;
        if (!IsAreaFree(startPos.x - padding, startPos.z - padding, width + padding * 2, height + padding * 2))
            return false;

        RoomGenerator.Instance._gridGenerator = gridGenerator;
        return RoomGenerator.Instance.GenerateRoom(startPos, width, height, this);
    }

    private bool IsAreaFree(int startX, int startZ, int width, int height)
    {
        for (int x = startX; x < startX + width; x++)
        {
            for (int z = startZ; z < startZ + height; z++)
            {
                if (x < 0 || z < 0)
                    return false;
                Nodo n = gridGenerator.GetNode(new Vector2Int(x, z));
                if (n == null || !n.isEmpty)
                    return false;
            }
        }
        return true;
    }

    /// <summary>Bakes (replaces) the NavMesh of <see cref="LevelRoot"/> only. Kept for existing callers.</summary>
    public void GenerateNavmeshForRooms()
    {
        TryBakeLevelNavigation(out _);
    }

    /// <summary>
    /// Bakes the NavMesh of the generated Level root (its rooms and corridors only) with <see cref="NavigationSettings"/>,
    /// regardless of <see cref="RoomPlacementSettings.buildNavMesh"/>. The result is in <see cref="LastReport"/>.
    /// </summary>
    public bool TryBakeLevelNavigation(out string error)
    {
        if (LevelPrefab == null)
        {
            error = "[RandomRoomPlacementManager] No generated Level root yet: create or connect rooms first.";
            lastReport.navigationStatus = GeneratedNavigationStatus.Failed;
            lastReport.navigationMessage = error;
            Debug.LogWarning(error, this);
            return false;
        }

        GeneratedLevelNavigation nav = GeneratedLevelNavigation.GetOrAdd(LevelPrefab, NavigationSettings);
        bool ok = nav.TryBake(out error);
        string message = nav.LastMessage;
        if (ok && lastReport.connectionStatus == RoomConnectionStatus.ConnectedWithPortals)
            message += " Some rooms are linked by portals only: agents cannot walk between those groups.";
        else if (ok && lastReport.connectionStatus == RoomConnectionStatus.Disconnected)
            message += " Some rooms are disconnected: their NavMesh islands are not reachable from the largest group.";
        lastReport.navigationStatus = nav.LastStatus;
        lastReport.navigationMessage = message;
        return ok;
    }

    /// <summary>Removes the NavMesh of <see cref="LevelRoot"/> (other levels are untouched).</summary>
    public void ClearLevelNavigation()
    {
        GeneratedLevelNavigation nav = LevelNavigation;
        if (nav != null)
            nav.Clear();
        lastReport.navigationStatus = GeneratedNavigationStatus.Cleared;
        lastReport.navigationMessage = "NavMesh cleared.";
    }

    private void BakeNavigationIfEnabled()
    {
        if (PlacementSettings.buildNavMesh)
        {
            TryBakeLevelNavigation(out _);
            return;
        }
        // The geometry changed, so an older NavMesh on this root would be stale.
        GeneratedLevelNavigation nav = LevelNavigation;
        if (nav != null && nav.HasNavMesh)
            nav.Clear();
        const string disabled = "NavMesh baking is disabled (Build Nav Mesh).";
        if (nav != null) nav.SetStatus(GeneratedNavigationStatus.Disabled, disabled);
        lastReport.navigationStatus = GeneratedNavigationStatus.Disabled;
        lastReport.navigationMessage = disabled;
    }

    /// <summary>Creates a new Level root (in this manager's scene) and retires the previous one.</summary>
    private void CreateLevelRoot()
    {
        GameObject previous = LevelPrefab;
        LevelPrefab = new GameObject("Level");
        Scene ownScene = gameObject.scene;
        if (ownScene.IsValid() && ownScene.isLoaded && ownScene != LevelPrefab.scene && ownScene.name != "DontDestroyOnLoad")
            SceneManager.MoveGameObjectToScene(LevelPrefab, ownScene);
        retiredLevelRoot = previous;
    }

    [NonSerialized] private GameObject retiredLevelRoot;

    /// <summary>
    /// Rooms and corridors have all been moved to the new Level root; drop the previous root's NavMesh and the root
    /// itself when it is left empty, so repeated generations never stack NavMeshes.
    /// </summary>
    private void RetirePreviousLevelRoot()
    {
        GameObject previous = retiredLevelRoot;
        retiredLevelRoot = null;
        if (previous == null || previous == LevelPrefab)
            return;
        GeneratedLevelNavigation nav = previous.GetComponent<GeneratedLevelNavigation>();
        if (nav != null)
            nav.Clear();
        if (previous.transform.childCount != 0)
            return;
        foreach (Component c in previous.GetComponents<Component>())
        {
            if (c == null || c is Transform || c is GeneratedLevelNavigation || c is NavMeshSurface)
                continue;
            return; // something else lives on it: keep it
        }
        if (Application.isPlaying) Destroy(previous);
        else DestroyImmediate(previous);
    }

    private struct RoomPair
    {
        public int a, b, gap, centreDistance;
    }

    /// <summary>
    /// Connects the placed rooms with physical corridors.
    /// Room pairs are tried nearest-first (Kruskal order) and only between rooms that cannot already reach each
    /// other, so repeated calls never duplicate corridors or portal pairs. Each search considers every suitable door
    /// of both rooms; failed pairs fall through to the next nearest pair. Only when every viable corridor was tried,
    /// and only with <see cref="RoomPlacementSettings.allowPortalFallback"/>, are the remaining groups linked by
    /// portals. The result is in <see cref="LastReport"/>.
    /// Afterwards, with <see cref="RoomPlacementSettings.buildNavMesh"/>, the NavMesh of the Level root is (re)baked.
    /// </summary>
    public void ConnectRoom(bool internalCall=false)
    {
        bool connected = ConnectRoomsCore(internalCall);
        RetirePreviousLevelRoot();
        if (connected)
            BakeNavigationIfEnabled();
    }

    /// <summary>Returns false when nothing could be processed (no grid).</summary>
    private bool ConnectRoomsCore(bool internalCall)
    {
        ResetConnectionReport();
        if (!HasGridGenerator)
        {
            lastReport.connectionStatus = RoomConnectionStatus.MissingGrid;
            Debug.LogError("[RandomRoomPlacementManager] No GridGenerator assigned. Call Init(...) first.", this);
            return false;
        }
        if (internalCall || LevelPrefab == null)
            CreateLevelRoot();

        RoomPlacementSettings settings = PlacementSettings;
        settings.Sanitize();

        roomsToConnect = IndependentRooms;
        int count = roomsToConnect.Count;
        lastReport.roomsConsidered = count;

        var index = new Dictionary<IndependentRoom, int>(count);
        var bounds = new RectInt[count];
        for (int i = 0; i < count; i++)
        {
            IndependentRoom room = roomsToConnect[i];
            index[room] = i;
            room.TryGetGridBounds(out bounds[i]);
            room.corridorConectedToThisRoom.RemoveAll(c => c == null);
            room.transform.parent = LevelPrefab.transform;
            // Corridors built by an earlier run belong to the same level geometry (and its NavMesh).
            foreach (CorridorData corridor in room.corridorConectedToThisRoom)
                if (corridor.transform.parent != LevelPrefab.transform)
                    corridor.transform.SetParent(LevelPrefab.transform, true);
        }

        if (count < 2)
        {
            lastReport.connectionStatus = RoomConnectionStatus.NotEnoughRooms;
            lastReport.disconnectedComponents = count;
            lastReport.componentsWithPortals = count;
            lastReport.largestComponentRooms = count;
            return true;
        }

        RoomUnionFind physical = new RoomUnionFind(count);
        lastReport.existingCorridors = AddExistingCorridors(physical, index);
        List<RoomPair> pairs = BuildRoomPairs(bounds);

        var router = new RoomCorridorRouter(gridGenerator.Grid, _independentRooms);
        if (corridorGameobject == null || !corridorGameobject.TryGetComponent<NodeInfoToCollapse>(out _))
        {
            lastReport.corridorPrefabMissing = true;
            Debug.LogError("[RandomRoomPlacementManager] Assign a corridor prefab with NodeInfoToCollapse before building corridors.", this);
        }
        else
        {
            RouteCorridors(router, physical, pairs, bounds, settings);
        }

        RoomUnionFind withPortals = physical.Clone();
        AddExistingPortals(withPortals, index);
        if (settings.allowPortalFallback && withPortals.Components > 1)
            CreatePortalFallback(withPortals, pairs);

        FinishReport(router, physical, withPortals, bounds);
        return true;
    }

    private void ResetConnectionReport()
    {
        lastReport.corridorsCreated = 0;
        lastReport.portalPairsCreated = 0;
        lastReport.connectionStatus = RoomConnectionStatus.NotRun;
        lastReport.roomsConsidered = 0;
        lastReport.existingCorridors = 0;
        lastReport.disconnectedComponents = 0;
        lastReport.componentsWithPortals = 0;
        lastReport.largestComponentRooms = 0;
        lastReport.pathSearches = 0;
        lastReport.roomPairsSkipped = 0;
        lastReport.searchExpansions = 0;
        lastReport.searchBudgetReached = false;
        lastReport.roomsWithoutDoorCandidates = 0;
        lastReport.corridorPrefabMissing = false;
        lastReport.portalPrefabMissing = false;
        lastReport.disconnectedRooms = string.Empty;
        lastReport.navigationStatus = GeneratedNavigationStatus.NotBaked;
        lastReport.navigationMessage = string.Empty;
    }

    private int AddExistingCorridors(RoomUnionFind physical, Dictionary<IndependentRoom, int> index)
    {
        var seen = new HashSet<CorridorData>();
        foreach (KeyValuePair<IndependentRoom, int> entry in index)
        {
            foreach (CorridorData c in entry.Key.corridorConectedToThisRoom)
            {
                if (c == null || !seen.Add(c)) continue;
                IndependentRoom a = c.GetStartRoom(), b = c.GetRoomToConect();
                if (a != null && b != null && index.TryGetValue(a, out int ia) && index.TryGetValue(b, out int ib))
                    physical.Union(ia, ib);
            }
        }
        return seen.Count;
    }

    private static void AddExistingPortals(RoomUnionFind links, Dictionary<IndependentRoom, int> index)
    {
        foreach (KeyValuePair<IndependentRoom, int> entry in index)
        {
            foreach (TeleportStruct p in entry.Key.portalsData)
            {
                if (p.startRoom != null && p.roomToConect != null &&
                    index.TryGetValue(p.startRoom, out int a) && index.TryGetValue(p.roomToConect, out int b))
                    links.Union(a, b);
            }
        }
    }

    /// <summary>All room pairs, nearest first (gap between rectangles, then centre distance, then index).</summary>
    private static List<RoomPair> BuildRoomPairs(RectInt[] bounds)
    {
        int count = bounds.Length;
        var pairs = new List<RoomPair>(count * (count - 1) / 2);
        for (int a = 0; a < count; a++)
        {
            for (int b = a + 1; b < count; b++)
            {
                RectInt ra = bounds[a], rb = bounds[b];
                int centre = Mathf.Abs((ra.xMin + ra.xMax) - (rb.xMin + rb.xMax)) +
                             Mathf.Abs((ra.yMin + ra.yMax) - (rb.yMin + rb.yMax));
                pairs.Add(new RoomPair { a = a, b = b, gap = RoomCorridorRouter.GapBetween(ra, rb), centreDistance = centre });
            }
        }
        pairs.Sort((p, q) =>
        {
            if (p.gap != q.gap) return p.gap.CompareTo(q.gap);
            if (p.centreDistance != q.centreDistance) return p.centreDistance.CompareTo(q.centreDistance);
            if (p.a != q.a) return p.a.CompareTo(q.a);
            return p.b.CompareTo(q.b);
        });
        return pairs;
    }

    private void RouteCorridors(RoomCorridorRouter router, RoomUnionFind physical, List<RoomPair> pairs,
                                RectInt[] bounds, RoomPlacementSettings settings)
    {
        var excludedDoors = new HashSet<Nodo>();
        foreach (RoomPair pair in pairs)
        {
            if (physical.Components <= 1) break;
            if (physical.Find(pair.a) == physical.Find(pair.b)) continue;

            IndependentRoom a = roomsToConnect[pair.a], b = roomsToConnect[pair.b];
            excludedDoors.Clear();
            for (int attempt = 0; attempt < settings.pathAttemptsPerConnection; attempt++)
            {
                CorridorSearchOutcome outcome = router.TryRoute(a, bounds[pair.a], b, bounds[pair.b],
                    settings.maxWallPickAttempts, settings.maxSearchExpansions, settings.maxCorridorLength,
                    excludedDoors, out RoutedCorridor route);

                if (outcome == CorridorSearchOutcome.NoDoorCandidates || outcome == CorridorSearchOutcome.KnownUnreachable)
                {
                    lastReport.roomPairsSkipped++;
                    break;
                }
                lastReport.pathSearches++;
                if (outcome == CorridorSearchOutcome.BudgetReached)
                {
                    lastReport.searchBudgetReached = true;
                    break;
                }
                if (outcome != CorridorSearchOutcome.Found)
                    break;

                if (!router.Validate(route))
                {
                    excludedDoors.Add(route.startDoor);
                    excludedDoors.Add(route.targetDoor);
                    continue;
                }

                BuildCorridor(a, b, route);
                router.MarkCorridor(route);
                physical.Union(pair.a, pair.b);
                break;
            }
        }
        lastReport.searchExpansions = router.TotalExpansions;
    }

    private CorridorData BuildCorridor(IndependentRoom startRoom, IndependentRoom roomToConect, RoutedCorridor route)
    {
        Nodo start = route.startDoor;
        Nodo finish = route.targetDoor;
        List<Nodo> nodoPath = route.cells;

        GameObject corridorParent = new GameObject("Corridor_");
        CorridorData corridorData = corridorParent.AddComponent<CorridorData>();
        corridorData.SetStarRoom(startRoom);
        corridorData.SetRoomToConect(roomToConect);
        corridorData.SetRoute(start, finish, nodoPath);

        // Doors are collapsed before the corridor cells exist: their orientation comes from the room side.
        if (start.nodeData != null) start.nodeData.ForceCollapse(TypeOfNodes.Door);
        if (finish.nodeData != null) finish.nodeData.ForceCollapse(TypeOfNodes.Door);

        corridorParent.transform.parent = LevelPrefab.transform;
        startRoom.transform.parent = LevelPrefab.transform;
        roomToConect.transform.parent = LevelPrefab.transform;

        foreach (var n in nodoPath)
        {
            GameObject gb = gridGenerator.InstantiatePrefab(corridorGameobject, n);
            gb.transform.parent = corridorParent.transform;
            n.isEmpty = false;
            n.cost = 200;
        }
        foreach (var n in nodoPath)
        {
            foreach (var nodoToModifyCost in n.conections)
            {
                nodoToModifyCost.cost = 200;
            }
            if (n.nodeData != null) n.nodeData.ForceCollapse(TypeOfNodes.Corridor);
            if (n.asociateGameObjectWithNode != null)
                n.asociateGameObjectWithNode.name = n.x + " " + n.z;
        }
        corridorParent.name = $"Corridor_{start.x}_{start.z}_to_{finish.x}_{finish.z}";
        lastReport.corridorsCreated++;
        return corridorData;
    }

    /// <summary>Links the remaining groups with portal pairs, nearest pairs first (one pair per merge).</summary>
    private void CreatePortalFallback(RoomUnionFind links, List<RoomPair> pairs)
    {
        if (_portal == null && portal != null)
            _portal = portal.GetComponent<TeleportPlayer>();
        if (_portal == null)
        {
            lastReport.portalPrefabMissing = true;
            Debug.LogWarning("[RandomRoomPlacementManager] Portal fallback is enabled but no portal prefab with a TeleportPlayer is assigned; the rooms stay disconnected.", this);
            return;
        }

        foreach (RoomPair pair in pairs)
        {
            if (links.Components <= 1) break;
            if (links.Find(pair.a) == links.Find(pair.b)) continue;
            IndependentRoom a = roomsToConnect[pair.a], b = roomsToConnect[pair.b];
            if (a.HasPortalTo(b)) continue;
            if (CreateTeleportInRooms(a, b))
                links.Union(pair.a, pair.b);
        }
    }

    private bool CreateTeleportInRooms(IndependentRoom startRoom, IndependentRoom roomToConect)
    {
        Nodo floorA = startRoom.GetRandomFloor();
        Nodo floorB = roomToConect.GetRandomFloor();
        if (_portal == null || floorA?.asociateGameObjectWithNode == null || floorB?.asociateGameObjectWithNode == null)
            return false;

        TeleportPlayer p1 = Instantiate(_portal, floorA.asociateGameObjectWithNode.transform, false);
        TeleportPlayer p2 = Instantiate(_portal, floorB.asociateGameObjectWithNode.transform, false);
        p1.transform.localPosition = Vector3.zero;
        p2.transform.localPosition = Vector3.zero;
        startRoom.portalsData.Add(new TeleportStruct(startRoom, roomToConect));
        roomToConect.portalsData.Add(new TeleportStruct(roomToConect, startRoom));

        p1.nextLocation = p2.pointOfAparition != null ? p2.pointOfAparition : p2.transform;
        p2.nextLocation = p1.pointOfAparition != null ? p1.pointOfAparition : p1.transform;
        lastReport.portalPairsCreated++;
        return true;
    }

    private void FinishReport(RoomCorridorRouter router, RoomUnionFind physical, RoomUnionFind withPortals, RectInt[] bounds)
    {
        int count = roomsToConnect.Count;
        lastReport.disconnectedComponents = physical.Components;
        lastReport.componentsWithPortals = withPortals.Components;

        int largestRoot = 0, largestSize = 0;
        for (int i = 0; i < count; i++)
        {
            int size = physical.SizeOf(i);
            if (size > largestSize)
            {
                largestSize = size;
                largestRoot = physical.Find(i);
            }
        }
        lastReport.largestComponentRooms = largestSize;

        if (physical.Components <= 1)
            lastReport.connectionStatus = RoomConnectionStatus.Connected;
        else if (withPortals.Components <= 1)
            lastReport.connectionStatus = RoomConnectionStatus.ConnectedWithPortals;
        else
            lastReport.connectionStatus = RoomConnectionStatus.Disconnected;

        if (physical.Components > 1)
        {
            var groups = new SortedDictionary<int, List<int>>();
            for (int i = 0; i < count; i++)
            {
                int root = physical.Find(i);
                if (root == largestRoot) continue;
                if (router.CountDoorCandidates(roomsToConnect[i], bounds[i]) == 0)
                    lastReport.roomsWithoutDoorCandidates++;
                if (!groups.TryGetValue(root, out List<int> members))
                    groups[root] = members = new List<int>();
                members.Add(i);
            }
            lastReport.disconnectedRooms = DescribeGroups(groups.Values, bounds);
        }

        string summary = $"[RandomRoomPlacementManager] Connect rooms: {lastReport.connectionStatus}. " +
                         $"{count} rooms, {lastReport.corridorsCreated} corridors created ({lastReport.existingCorridors} existing), " +
                         $"{lastReport.disconnectedComponents} walkable group(s)";
        if (lastReport.portalPairsCreated > 0)
            summary += $", {lastReport.portalPairsCreated} portal pair(s)";
        if (lastReport.connectionStatus == RoomConnectionStatus.Connected)
        {
            Debug.Log(summary + ".", this);
        }
        else
        {
            summary += $". Not walkable from the largest group: {lastReport.disconnectedRooms}";
            if (lastReport.connectionStatus == RoomConnectionStatus.Disconnected && !PlacementSettings.allowPortalFallback)
                summary += ". Increase room padding / grid size, or enable 'Allow Portal Fallback'.";
            Debug.LogWarning(summary, this);
        }
    }

    private static string DescribeGroups(IEnumerable<List<int>> groups, RectInt[] bounds)
    {
        const int maxGroups = 8, maxRoomsPerGroup = 8;
        var sb = new StringBuilder();
        int groupCount = 0, hiddenGroups = 0;
        foreach (List<int> members in groups)
        {
            if (groupCount >= maxGroups) { hiddenGroups++; continue; }
            if (groupCount > 0) sb.Append(" | ");
            for (int k = 0; k < members.Count && k < maxRoomsPerGroup; k++)
            {
                if (k > 0) sb.Append(", ");
                RectInt r = bounds[members[k]];
                sb.Append('#').Append(members[k]).Append(" (").Append(r.xMin).Append(',').Append(r.yMin).Append(')');
            }
            if (members.Count > maxRoomsPerGroup)
                sb.Append(", +").Append(members.Count - maxRoomsPerGroup).Append(" more");
            groupCount++;
        }
        if (hiddenGroups > 0)
            sb.Append(" | +").Append(hiddenGroups).Append(" more group(s)");
        return sb.ToString();
    }

    public bool CheckPath(List<Nodo> nodoPath,Nodo start,Nodo finish)
    {
        if (nodoPath == null || nodoPath.Count == 0)
            return false;
        bool validPath = true;
        foreach (var n in nodoPath)
        {
            if (n != start && n != finish)
            {
                if (!(n.isEmpty && n.cost == 1))
                {
                    validPath = false;
                    break;
                }
            }
        }
        return validPath;

    }

    public void DeleteRoomAndRecreate(IndependentRoom roomToDestroy)
    {
        CreateNecesaryRooms(1);
        return;

        roomsToConnect.Remove(roomToDestroy);

        int roomsDestroyed = 1;//empiezo en uno pq sumo el resto conectadas a el luego
        foreach (var corridor in roomToDestroy.corridorConectedToThisRoom)
        {
            if(roomToDestroy.Id!= corridor.GetStartRoom().Id)
            {
                roomsToConnect.Remove(corridor.GetStartRoom());
                corridor.GetStartRoom().DestroyRoom();

            }

            if(roomToDestroy.Id != corridor.GetRoomToConect().Id)
            {
                roomsToConnect.Remove(corridor.GetRoomToConect());
                corridor.GetRoomToConect().DestroyRoom();
            }

            roomsDestroyed++;
            //StartCoroutine(DebugDestroy(corridor));
            if(corridor!=null)
                DestroyImmediate(corridor.gameObject);
        }

        CreateNecesaryRooms(roomsDestroyed);
        roomToDestroy.DestroyRoom();
    }
    IEnumerator DebugDestroy(CorridorData corridor)
    {
        if (corridor != null)
            DestroyImmediate(corridor.gameObject);
        yield return null;
    }
}
