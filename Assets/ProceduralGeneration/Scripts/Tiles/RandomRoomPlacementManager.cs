using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TilesConPathFinding.Astar;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

/// <summary>What to do when a room cannot be placed after all its attempts.</summary>
public enum RoomPlacementFailureMode
{
    /// <summary>Stop placing more rooms (original behaviour), then connect what was placed.</summary>
    StopPlacing = 0,
    /// <summary>Skip that room and keep trying the remaining ones.</summary>
    SkipRoom = 1,
}

/// <summary>
/// Optional placement / connection rules for <see cref="RandomRoomPlacementManager"/>.
/// The default values reproduce the original behaviour.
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

    [Tooltip("Number of empty cells required around a room, besides the room itself. 0 = rooms may touch (original).")]
    [Min(0)] public int roomPadding = 0;

    [Header("Connections")]
    [Tooltip("Path attempts with different random walls for the same pair of rooms before it counts as a failure.")]
    [Min(1)] public int pathAttemptsPerConnection = 1;

    [Tooltip("After this many failed connections, a failing room tries every other unconnected room before falling back to portals (original: 10). 0 = always.")]
    [Min(0)] public int failuresBeforeAlternativeSearch = 10;

    [Tooltip("Safety limit for picking a non-door wall in a room.")]
    [Min(1)] public int maxWallPickAttempts = 64;

    [Tooltip("Build a NavMesh after generating and connecting rooms.")]
    public bool buildNavMesh = true;

    public void Sanitize()
    {
        placementRetriesPerRoom = Mathf.Max(0, placementRetriesPerRoom);
        roomPadding = Mathf.Max(0, roomPadding);
        pathAttemptsPerConnection = Mathf.Max(1, pathAttemptsPerConnection);
        failuresBeforeAlternativeSearch = Mathf.Max(0, failuresBeforeAlternativeSearch);
        maxWallPickAttempts = Mathf.Max(1, maxWallPickAttempts);
    }
}

/// <summary>Summary of the last generation, shown in the inspector.</summary>
[Serializable]
public struct RoomPlacementReport
{
    public int roomsRequested;
    public int roomsPlaced;
    public int roomsFailed;
    public int corridorsCreated;
    public int portalPairsCreated;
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

    private AStarCreatePath createPath;
    public GameObject corridorGameobject;
    GridGenerator gridGenerator;
    private List<IndependentRoom> _independentRooms = new List<IndependentRoom>();
    public List<IndependentRoom> IndependentRooms => _independentRooms.Where(x => x != null && x.GetWalls().Count > 1).ToList();
    public static Action<IndependentRoom> OnAddRoom;
    public static Action<IndependentRoom> OnDeleteRoom;
    public GameObject portal;
    [SerializeField] private TeleportPlayer _portal;

    [SerializeField] private RoomPlacementSettings placementSettings = new RoomPlacementSettings();
    [SerializeField, HideInInspector] private RoomPlacementReport lastReport;

    /// <summary>Placement / connection rules. Defaults reproduce the original behaviour.</summary>
    public RoomPlacementSettings PlacementSettings
    {
        get
        {
            if (placementSettings == null) placementSettings = new RoomPlacementSettings();
            return placementSettings;
        }
        set => placementSettings = value ?? new RoomPlacementSettings();
    }

    public RoomPlacementReport LastReport => lastReport;
    public bool HasGridGenerator => gridGenerator != null && gridGenerator.Grid != null;

    List<IndependentRoom> roomsToConnect;
    GameObject LevelPrefab;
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
        //GridGenerator.OnComplete += CreateNecesaryRooms;
        //GridGenerator.Instance.GenerateGrid3D();
        createPath= GetComponent<AStarCreatePath>();

    }

    private void OnDisable()
    {
        OnAddRoom -= AddRoom;
        OnDeleteRoom -= DeleteRoom;
        //GridGenerator.OnComplete -= CreateNecesaryRooms;


    }

    private void OnValidate()
    {
        PlacementSettings.Sanitize();
    }

    private void Start(){}
    private void DeleteRoom(IndependentRoom room)
    {
        _independentRooms.Remove(room);
        roomsToConnect?.Remove(room);
    }

    private void AddRoom(IndependentRoom room)
    {
        _independentRooms.Add(room);

        if (roomsToConnect != null)
        {
            if(room.GetWalls().Count > 1)
                roomsToConnect.Add(room);

        }
    }

    public void CreateNecesaryRooms()
    {
        if (!CanPlaceRooms()) return;
        PlaceRooms(numberOfRooms, true);

       ConnectRoom(true);
       if (PlacementSettings.buildNavMesh)
           GenerateNavmeshForRooms();
    }


    private void CreateNecesaryRooms(int numberofRooms)
    {
        PlaceRooms(numberofRooms, false);
        if (PlacementSettings.buildNavMesh)
            GenerateNavmeshForRooms();
       //ConnectRooms();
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
        return RoomGenerator.Instance.GenerateRoom(startPos, width, height);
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

    public void GenerateNavmeshForRooms()
    {
        var gb = new GameObject();
        var nav = gb.AddComponent<NavMeshSurface>();
        nav.BuildNavMesh();
    }

    public void ConnectRoom(bool internalCall=false)
    {
        if (!HasGridGenerator)
        {
            Debug.LogError("[RandomRoomPlacementManager] No GridGenerator assigned. Call Init(...) first.", this);
            return;
        }
        if (internalCall || LevelPrefab == null)
            LevelPrefab = new GameObject("Level");
        if (createPath == null)
            createPath = GetComponent<AStarCreatePath>();

        RoomPlacementSettings settings = PlacementSettings;
        settings.Sanitize();

        roomsToConnect = _independentRooms.Where(x => x != null && x.GetWalls().Count > 1).ToList();

        int failedConnections = 0;
        while (roomsToConnect.Count > 1 )
        {
            PickRoomPair(out IndependentRoom startRoom, out IndependentRoom roomToConect);

            bool connected = TryConnectPair(startRoom, roomToConect, settings, out Nodo start, out Nodo finish, out List<Nodo> nodoPath);

            if (!connected)
            {
                failedConnections++;
                if (failedConnections > settings.failuresBeforeAlternativeSearch)
                {
                    // Try to connect the room to any other still-unconnected room. Only rooms still in the list are
                    // valid targets, otherwise removing startRoom could leave a disconnected group.
                    foreach (IndependentRoom candidate in roomsToConnect.ToList())
                    {
                        if (candidate == startRoom || candidate == roomToConect || candidate == null)
                            continue;
                        if (TryConnectPair(startRoom, candidate, settings, out start, out finish, out nodoPath))
                        {
                            roomToConect = candidate;
                            connected = true;
                            break;
                        }
                    }
                }

                if (!connected)
                {
                    Debug.Log("delete room");
                    CreateTeleportInRooms(startRoom, roomToConect);
                    roomsToConnect.Remove(startRoom);

                    startRoom.transform.parent = LevelPrefab.transform;
                    roomToConect.transform.parent = LevelPrefab.transform;
                    //DeleteRoomAndRecreate(roomToConect);
                    continue;
                }
            }

            BuildCorridor(startRoom, roomToConect, start, finish, nodoPath);

            roomsToConnect.Remove(startRoom);
            _independentRooms.Remove(startRoom);
            nodoPath.Clear();

        }


    }

    private void PickRoomPair(out IndependentRoom startRoom, out IndependentRoom roomToConect)
    {
        startRoom = roomsToConnect[Random.Range(0, roomsToConnect.Count)];
        roomToConect = roomsToConnect[Random.Range(0, roomsToConnect.Count)];
        int guard = 0;
        while (startRoom == roomToConect)
        {
            if (++guard > 64)
            {
                int index = roomsToConnect.IndexOf(startRoom);
                roomToConect = roomsToConnect[(index + 1) % roomsToConnect.Count];
                break;
            }
            startRoom = roomsToConnect[Random.Range(0, roomsToConnect.Count)];
            roomToConect = roomsToConnect[Random.Range(0, roomsToConnect.Count)];
        }
    }

    private bool TryConnectPair(IndependentRoom from, IndependentRoom to, RoomPlacementSettings settings,
                                out Nodo start, out Nodo finish, out List<Nodo> nodoPath)
    {
        start = null;
        finish = null;
        nodoPath = null;
        for (int attempt = 0; attempt < settings.pathAttemptsPerConnection; attempt++)
        {
            if (!TryPickWalls(from, to, settings.maxWallPickAttempts, out start, out finish))
                return false;

            nodoPath = FindPath(start, finish);
            if (CheckPath(nodoPath, start, finish))
                return true;
        }
        return false;
    }

    private static bool TryPickWalls(IndependentRoom from, IndependentRoom to, int maxAttempts, out Nodo start, out Nodo finish)
    {
        start = null;
        finish = null;
        if (from == null || to == null)
            return false;
        for (int i = 0; i < maxAttempts; i++)
        {
            start = from.GetRandomWall();
            finish = to.GetRandomWall();
            if (start == null || finish == null)
                return false;
            if (!IsDoor(start) && !IsDoor(finish))
                return true;
        }
        return false;
    }

    private static bool IsDoor(Nodo n)
    {
        return n.nodeData != null && n.nodeData.GetType() == TypeOfNodes.Door;
    }

    /// <summary>
    /// AStarCreatePath reuses (and never clears) its result list, so it is cleared before every search;
    /// otherwise a failed path leaks its nodes into the next one.
    /// </summary>
    private List<Nodo> FindPath(Nodo start, Nodo finish)
    {
        if (createPath == null || start == null || finish == null)
            return null;
        createPath.m_path.Clear();
        return createPath.Inizialize(start, finish);
    }

    private void BuildCorridor(IndependentRoom startRoom, IndependentRoom roomToConect, Nodo start, Nodo finish, List<Nodo> nodoPath)
    {
        GameObject corridorParent = new GameObject("Corridor_");
        CorridorData corridorData = corridorParent.AddComponent<CorridorData>();
        corridorData.SetStarRoom(startRoom);
        corridorData.SetRoomToConect(roomToConect);


        start.nodeData?.ForceCollapse(TypeOfNodes.Door);
        finish.nodeData?.ForceCollapse(TypeOfNodes.Door);

        corridorParent.transform.parent = LevelPrefab.transform;
        startRoom.transform.parent = LevelPrefab.transform;
        roomToConect.transform.parent = LevelPrefab.transform;

        foreach (var n in nodoPath)
        {
            if(n.nodeData==null || n.nodeData.GetType()!=TypeOfNodes.Door)
            {
                GameObject gb= gridGenerator.InstantiatePrefab(corridorGameobject, n);
                gb.transform.parent = corridorParent.transform;
                n.isEmpty= false;
                n.cost = 200;
            }
        }
        foreach (var n in nodoPath)
        {
            if(n.nodeData==null || n.nodeData.GetType()!=TypeOfNodes.Door)
            {
                foreach (var nodoToModifyCost in n.conections)
                {
                    nodoToModifyCost.cost = 200;
                }
                n.nodeData?.ForceCollapse(TypeOfNodes.Corridor);
                if (n.asociateGameObjectWithNode != null)
                    n.asociateGameObjectWithNode.name = n.x + " " + n.z;
            }
        }
        lastReport.corridorsCreated++;
    }

    private void CreateTeleportInRooms(IndependentRoom startRoom, IndependentRoom roomToConect)
    {
        if (_portal == null && portal != null)
            _portal = portal.GetComponent<TeleportPlayer>();
        Nodo floorA = startRoom.GetRandomFloor();
        Nodo floorB = roomToConect.GetRandomFloor();
        if (_portal == null || floorA?.asociateGameObjectWithNode == null || floorB?.asociateGameObjectWithNode == null)
        {
            Debug.LogWarning("[RandomRoomPlacementManager] Could not create portals between rooms (missing portal prefab or room without floor). The room stays unconnected.", this);
            return;
        }

        TeleportPlayer p1= Instantiate(_portal, floorA.asociateGameObjectWithNode.transform,false);
        TeleportPlayer p2 = Instantiate(_portal, floorB.asociateGameObjectWithNode.transform,false);
        p1.transform.localPosition = Vector3.zero;
        p2.transform.localPosition = Vector3.zero;
        startRoom.portalsData.Add(new TeleportStruct(startRoom, roomToConect));
        roomToConect.portalsData.Add(new TeleportStruct(roomToConect, startRoom));

        p1.nextLocation = p2.pointOfAparition;
        p2.nextLocation = p1.pointOfAparition;
        lastReport.portalPairsCreated++;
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
