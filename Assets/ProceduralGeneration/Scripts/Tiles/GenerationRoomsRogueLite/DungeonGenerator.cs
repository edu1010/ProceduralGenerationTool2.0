using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

public class DungeonGenerator :ScriptableObject
{
    /// <summary>Resources path checked for rules when none is assigned. No asset there = original behaviour.</summary>
    public const string DefaultRulesResourcePath = "Rooms/DungeonGenerationRules";
    const int LegacyGridMultiplier = 3;
    const float LegacyRoomSpacing = 10f;

    private Room[,] Grid;
    [SerializeField]
    private int _numberOfRooms;
    GameObject _parent;
    AvalibleRooms avalibleRooms;
    bool portalCreated = false;
    public List<RoomEventController> roomEvents=new();

    [Tooltip("Optional rules. When empty, Resources/" + DefaultRulesResourcePath + " is used if it exists; otherwise the original algorithm runs.")]
    [SerializeField] private DungeonGenerationRules rules;

    DungeonGenerationRules _activeRules;
    readonly Dictionary<Room, Room> _parentOf = new Dictionary<Room, Room>();
    List<Room> _createdRooms = new List<Room>();
    Room _startRoom;
    Room _teleportRoom;

    /// <summary>Assigned rules (may be null). Assign before calling CreateDungeon.</summary>
    public DungeonGenerationRules Rules { get => rules; set => rules = value; }
    /// <summary>Rules used by the last generation, or null when the original algorithm was used.</summary>
    public DungeonGenerationRules ActiveRules => _activeRules;
    /// <summary>Rooms of the last generation, in creation order (first = start room).</summary>
    public IReadOnlyList<Room> CreatedRooms => _createdRooms;
    public Room StartRoom => _startRoom;
    /// <summary>Room that received the teleport variant, or null.</summary>
    public Room TeleportRoom => _teleportRoom;

    void InitGrid()
    {
        avalibleRooms = Resources.Load<AvalibleRooms>("Rooms/New Avalible Rooms");
        int multiplier = _activeRules != null ? Mathf.Max(1, _activeRules.gridSizeMultiplier) : LegacyGridMultiplier;
        int gridSize = Mathf.Max(1, multiplier * _numberOfRooms);
        Grid = new Room[gridSize, gridSize];
    }

    bool InGrid(Vector2Int c)
    {
        return Grid != null && c.x >= 0 && c.y >= 0 && c.x < Grid.GetLength(0) && c.y < Grid.GetLength(1);
    }

    void ShowDungeon()
    {
        for (int i = 0; i < Grid.GetLength(0); i++)
        {
            for (int j = 0; j < Grid.GetLength(1); j++)
            {
                if (Grid[i, j] != null)
                {
                    //Debug.Log("deberia de hacerse un objeto");
                    //Instantiate(RoomPrefab, new Vector2(i, j),Quaternion.identity);
                    //Debug.Log("Instanciar " + fileName);
                    if (_activeRules != null)
                    {
                        CreateRoomInternal(Grid[i, j], Grid[i, j] == _teleportRoom);
                    }
                    else if(( Random.Range(1,10) < 5) && portalCreated == false  || ( j < Grid.GetLength(1) -2 && portalCreated == false))
                    {
                        CreateRoom(Grid[i, j], true);
                    }
                    else
                    {
                        CreateRoom(Grid[i, j], false);
                    }


                }
            }
        }
    }

    public void CreateRoom(Room actualRoom,bool teleport)
    {
        GetDoors(actualRoom, out bool n, out bool s, out bool e, out bool w);
        // Original behaviour: the teleport lookup result is discarded and the normal variant is used.
        if (avalibleRooms != null)
            avalibleRooms.GetRoom(n, s, e, w, teleport);
        InstantiateRoom(actualRoom, n, s, e, w, false);
    }

    void CreateRoomInternal(Room actualRoom, bool teleport)
    {
        GetDoors(actualRoom, out bool n, out bool s, out bool e, out bool w);
        InstantiateRoom(actualRoom, n, s, e, w, teleport);
    }

    static void GetDoors(Room actualRoom, out bool n, out bool s, out bool e, out bool w)
    {
        n = false; s = false; e = false; w = false;
        if (actualRoom.Neighbours == null)
            return;
        foreach (directions dir in actualRoom.Neighbours.Keys)
        {
            switch (dir)
            {
                case directions.N:
                    n = true;
                    break;
                case directions.S:
                    s = true;
                    break;
                case directions.E:
                    e = true;
                    break;
                case directions.W:
                    w = true;
                    break;
                default:
                    break;
            }
        }
    }

    void InstantiateRoom(Room actualRoom, bool n, bool s, bool e, bool w, bool teleport)
    {
        if (avalibleRooms == null)
        {
            Debug.LogError("[DungeonGenerator] AvalibleRooms asset not found at Resources/Rooms/New Avalible Rooms.");
            return;
        }
        GameObject prefab = avalibleRooms.GetRoom(n, s, e, w, teleport);
        if (prefab == null && teleport)
        {
            Debug.LogWarning("[DungeonGenerator] No teleport variant for this door layout; using the normal room.");
            prefab = avalibleRooms.GetRoom(n, s, e, w, false);
        }
        if (prefab == null && !(n || s || e || w))
        {
            // A dungeon with a single room has no doors and there is no door-less prefab: use a dead end.
            prefab = avalibleRooms.GetRoom(true, false, false, false, teleport);
            if (prefab == null)
                prefab = avalibleRooms.GetRoom(true, false, false, false, false);
        }
        if (prefab == null)
        {
            Debug.LogError($"[DungeonGenerator] No room prefab for doors N:{n} S:{s} E:{e} W:{w}. Check the AvalibleRooms asset.");
            return;
        }

        float spacing = _activeRules != null ? _activeRules.roomSpacing : LegacyRoomSpacing;
        GameObject room = Instantiate(prefab, new Vector2(actualRoom.x * spacing, actualRoom.y * spacing), Quaternion.identity);
        room.transform.parent = _parent.transform;
        RoomEventController roomEvent = room.gameObject.AddComponent<RoomEventController>();
        roomEvent.room = actualRoom;
        roomEvents.Add(roomEvent);
    }

    public Vector2 ObtenerCuevaAbajo()
    {
        if (Grid == null) return Vector2.zero;
        for (int i = Grid.GetLength(0); i < 0; i++)
        {
            for (int j = Grid.GetLength(1); j < 0 ; j++)
            {
                if (Grid[i, j] != null)
                {
                   return new Vector2(i, j);
                }
            }
        }
        return new Vector2(0, 0);

    }

    void GenerateDungeon()
    {
        InitGrid();
        _parentOf.Clear();
        _teleportRoom = null;
        Vector2Int coord = new Vector2Int(Mathf.Max(0, Grid.GetLength(0) / 2 - 1), Mathf.Max(0, Grid.GetLength(1) / 2 - 1));// Da el  centro del mapa, grid length 0 devuelve el lenghh del primer conjunto de variables de y el 1 del segundo de la matriz
        Queue<Room> roomsToCreate = new Queue<Room>();

        Room firstRoom = new Room(coord);
        _startRoom = firstRoom;
        roomsToCreate.Enqueue(firstRoom);

        List<Room> createdRooms = new List<Room>();//Lista para saber si esta creado o no
        //createdRooms.Add(firstRoom);

        AddRooms(roomsToCreate, createdRooms);
        _createdRooms = createdRooms;
        if (createdRooms.Count < _numberOfRooms)
            Debug.LogWarning($"[DungeonGenerator] Only {createdRooms.Count} of {_numberOfRooms} rooms could be placed.");

        DungeonConnectionMode mode = _activeRules != null ? _activeRules.connectionMode : DungeonConnectionMode.AllAdjacent;
        if (mode == DungeonConnectionMode.AllAdjacent)
            ConnectNeighbours(createdRooms);
        else
            ConnectTree(createdRooms, mode == DungeonConnectionMode.TreePlusLoops ? _activeRules.loopChance : 0f);

        if (_activeRules != null)
            _teleportRoom = ChooseTeleportRoom(createdRooms, _activeRules.teleportPlacement);
    }

    private void ConnectNeighbours(List<Room> createdRooms)
    {
        foreach(var room in createdRooms)
        {
            List<Vector2Int> neighborCoordinates = room.getNeighbourCoordinates();
            foreach(Vector2Int coordinate in neighborCoordinates)
            {
                if (!InGrid(coordinate))
                    continue;
                Room neighbor = this.Grid[coordinate.x, coordinate.y];
                if(neighbor != null)
                {
                    room.Connect(neighbor);//Puede entrar entre 1 y 4 veces, depende de los vecinos que tenga
                }
            }
        }
    }

    /// <summary>Connects each room to the room that spawned it, plus optional loops between adjacent rooms.</summary>
    private void ConnectTree(List<Room> createdRooms, float loopChance)
    {
        foreach (var room in createdRooms)
        {
            if (_parentOf.TryGetValue(room, out Room parent) && parent != null)
            {
                room.Connect(parent);
                parent.Connect(room);
            }
        }

        if (loopChance <= 0f)
            return;
        foreach (var room in createdRooms)
        {
            foreach (Vector2Int coordinate in room.getNeighbourCoordinates())
            {
                // Consider each shared edge from only one room.
                if (coordinate.x < room.x || coordinate.y < room.y || !InGrid(coordinate))
                    continue;
                Room neighbor = Grid[coordinate.x, coordinate.y];
                if (neighbor == null || room.IsConnectedTo(neighbor))
                    continue;
                if (Random.value < loopChance)
                {
                    room.Connect(neighbor);
                    neighbor.Connect(room);
                }
            }
        }
    }

    /// <summary>Door distance from the start room (BFS over opened doors). Unreachable rooms are absent.</summary>
    private Dictionary<Room, int> GetDistancesFromStart()
    {
        Dictionary<Room, int> distance = new Dictionary<Room, int>();
        if (_startRoom == null)
            return distance;
        Queue<Room> open = new Queue<Room>();
        distance[_startRoom] = 0;
        open.Enqueue(_startRoom);
        while (open.Count > 0)
        {
            Room current = open.Dequeue();
            if (current.Neighbours == null)
                continue;
            foreach (Room next in current.Neighbours.Values)
            {
                if (next == null || distance.ContainsKey(next))
                    continue;
                distance[next] = distance[current] + 1;
                open.Enqueue(next);
            }
        }
        return distance;
    }

    private Room ChooseTeleportRoom(List<Room> createdRooms, DungeonTeleportPlacement placement)
    {
        if (placement == DungeonTeleportPlacement.None || createdRooms.Count == 0)
            return null;

        Dictionary<Room, int> distance = GetDistancesFromStart();
        List<Room> reachable = createdRooms.Where(r => r != _startRoom && distance.ContainsKey(r)).ToList();
        if (reachable.Count == 0)
            return createdRooms.Count == 1 ? createdRooms[0] : null;

        if (placement == DungeonTeleportPlacement.RandomRoom)
            return reachable[Random.Range(0, reachable.Count)];

        // Farthest from start; dead ends first on ties.
        return reachable
            .OrderByDescending(r => distance[r])
            .ThenBy(r => r.NeighbourCount)
            .First();
    }

    private void AddRooms(Queue<Room> roomsToCreate, List<Room> createdRooms)
    {
        bool guarantee = _activeRules == null || _activeRules.guaranteeRoomCount;
        //List<Room>
        while(createdRooms.Count < _numberOfRooms)
        {
            if (roomsToCreate.Count == 0)
            {
                // Growth stopped early: continue from any existing room that still has free space.
                if (!guarantee || !EnqueueFromExistingRoom(createdRooms, roomsToCreate))
                    break;
            }

            Room currentRoom = roomsToCreate.Dequeue();//Cogemos el primero de la lista y esa es la habitación con la que trabajamos, dequeque tambien lo saca de esta lista
            // The same cell can be queued by two rooms; keep the first one so the room count is real.
            if (!InGrid(currentRoom.Coordinates) || Grid[currentRoom.x, currentRoom.y] != null)
                continue;
            Grid[currentRoom.x, currentRoom.y] = currentRoom;//Asi podemos saber en el grid si hay una habitacion o no, podriamos guardar 0 o 1  pero guardando la habitación podemos mirar si tiene vecinos luego etc
            createdRooms.Add(currentRoom);
            AddNeighbours(currentRoom, roomsToCreate);
        }
    }

    private bool EnqueueFromExistingRoom(List<Room> createdRooms, Queue<Room> roomsToCreate)
    {
        List<Room> candidates = createdRooms.Where(r => GetAvalibleNeighbors(r).Count > 0).ToList();
        if (candidates.Count == 0)
            return false;
        Room parent = candidates[Random.Range(0, candidates.Count)];
        List<Vector2Int> free = GetAvalibleNeighbors(parent);
        Room room = new Room(free[Random.Range(0, free.Count)]);
        _parentOf[room] = parent;
        roomsToCreate.Enqueue(room);
        return true;
    }

    private void AddNeighbours(Room currentRoom, Queue<Room> roomsToCreate)
    {
        List<Vector2Int> availableNeighbors = GetAvalibleNeighbors(currentRoom);
        if (availableNeighbors.Count == 0)
            return;

        int numberOfNeighbors;
        if (_activeRules != null && _activeRules.branchingMode == DungeonBranchingMode.Range)
        {
            int min = Mathf.Clamp(_activeRules.minBranches, 0, 4);
            int max = Mathf.Clamp(_activeRules.maxBranches, min, 4);
            numberOfNeighbors = Random.Range(min, max + 1);
        }
        else
        {
            numberOfNeighbors = (int)UnityEngine.Random.Range(1, availableNeighbors.Count);
        }
        numberOfNeighbors = Mathf.Clamp(numberOfNeighbors, 0, availableNeighbors.Count);

        CreateNeighbors(currentRoom, availableNeighbors, numberOfNeighbors, roomsToCreate);
    }


    private List<Vector2Int> GetAvalibleNeighbors(Room currentRoom)//Miraremos los alrededores y si no esta creado añadimos esa coord para luego decidir si creearla
    {
        List<Vector2Int> possibleNeighboursCoords = currentRoom.getNeighbourCoordinates();//Miramos cuales son las cordenadas de los vecinos de arriba abajo etc
        List<Vector2Int> availableNeighboursCoords = new List<Vector2Int>();// lista con de la lista anterior cueles no existen aun
        foreach(Vector2Int coordinate in possibleNeighboursCoords)
        {
            //Bordes
            if(InGrid(coordinate) && this.Grid[coordinate.x,coordinate.y] == null)
            {
                availableNeighboursCoords.Add(coordinate);
            }
        }
        return availableNeighboursCoords;
    }

    private void CreateNeighbors(Room parent, List<Vector2Int> availableNeighbors, int numberOfNeighbors, Queue<Room> roomsToCreate)
    {//en un bucle
        //Cogemos uno de la lista,
        //Add to queque
        //remove from possible list
        for(int i = 0; i < numberOfNeighbors && availableNeighbors.Count > 0; i++)
        {
            int chosen = Random.Range(0, availableNeighbors.Count);
            Vector2Int choosenNeighbour = availableNeighbors[chosen];
            Room room = new Room(choosenNeighbour);
            _parentOf[room] = parent;
            roomsToCreate.Enqueue(room);
            availableNeighbors.Remove(choosenNeighbour);

        }
    }


    /*private void Start()
    {
        GenerateDungeon();
        ShowDungeon();
        //PlayerManager.GeneratePlayer();
    }*/
    public void CreateDungeon(int numberOfRooms)
    {
        CreateDungeonCore(numberOfRooms, rules != null ? rules : Resources.Load<DungeonGenerationRules>(DefaultRulesResourcePath));
    }

    /// <summary>Generates a dungeon with the given rules (null = original algorithm, ignoring Resources).</summary>
    public void CreateDungeon(int numberOfRooms, DungeonGenerationRules generationRules)
    {
        CreateDungeonCore(numberOfRooms, generationRules);
    }

    void CreateDungeonCore(int numberOfRooms, DungeonGenerationRules generationRules)
    {
        _numberOfRooms = numberOfRooms;
        // Events of the previous level must not be reused (GameData indexes this list per room).
        roomEvents.Clear();
        portalCreated = false;
        _activeRules = generationRules;

        if (_numberOfRooms <= 0)
        {
            _createdRooms = new List<Room>();
            _parentOf.Clear();
            _startRoom = null;
            _teleportRoom = null;
            Grid = null;
            Debug.LogWarning("[DungeonGenerator] CreateDungeon called with no rooms.");
            return;
        }

        _parent = new GameObject("levelDungeon");
        bool useSeed = _activeRules != null && _activeRules.useFixedSeed;
        Random.State previousState = Random.state;
        if (useSeed)
            Random.InitState(_activeRules.seed);
        try
        {
            GenerateDungeon();
            ShowDungeon();
        }
        finally
        {
            if (useSeed)
                Random.state = previousState;
        }
    }


}
