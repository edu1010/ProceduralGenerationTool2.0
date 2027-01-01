using System;
using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;
using Scene = UnityEngine.SceneManagement.Scene;

[ExecuteAlways]
[System.Serializable]
public class GameData : MonoBehaviour
{
    public AnimationCurve GameDifficult;//length and keys act as multiplayer
    EnemiesData enemiesData;
    public int NumberOfLevels = 1;
    public int MaxNumberOfLevels => levels != null ? levels.Count : 0;//Levels predefine by the player
    public List<Level> levels;
    public int indexCurrentLevel = 0;
    [SerializeField] public TypeOfEditor typeOfEditor;
    [SerializeField] public TypeOfCreation typeOfCreation;
    [SerializeField] public GridSize gridSize;
    public RoomPlacementSettings roomPlacementSettings = new RoomPlacementSettings();
    public GameObject floor;
    public DataNeededByMenu infoMenu;
    public RoomGenerator roomGenerator;
    public DungeonGenerator dungeonGenerator;
    public CellularAutomata cellularAutomata;
    public CellularAutomataData cellularAutomataData;
    public CellularAutomataRules cellularAutomataRules;
    public static GameData Instance;
    public float radiusOFSpawn2d = 2f;
    int indexOfScene = 0;

    public int   automataWidth = 40;
    public int   automataHeight = 40;
    public int   automatanSteps = 1;
    public float fillRate = 0.545f;
    Dictionary<String, Scene> ScenesToGo=new();
    float dificultMultiplayer = 1;
    public List<GameObject> ObjectToMaintainActive=new();

    // ------------------------------------------------------------------ Level content (population)

    [Tooltip("Place each level's population entries (LevelData.populationEntries / populationProfiles) at the end of GenerateEvents.")]
    public bool populateLevelContent = true;
    [SerializeField, HideInInspector] LevelPopulationRoot _populationRoot;
    LevelPopulationResult _lastPopulation;
    LevelPopulationAnchorSet _pendingAnchors;
    List<IndependentRoom> _generatedRooms;
    [SerializeField, HideInInspector] private List<RoomTrigger> _generatedTriggers = new List<RoomTrigger>();

    /// <summary>Raised after a level was populated (also when nothing was requested).</summary>
    public static event Action<GameData, LevelPopulationResult> LevelPopulated;

    /// <summary>Result of the last PopulateLevel call (null before the first one / after a domain reload).</summary>
    public LevelPopulationResult LastPopulation => _lastPopulation;
    /// <summary>Owner of the current populated content (survives domain reloads).</summary>
    public LevelPopulationRoot PopulationRoot => _populationRoot;

    private void Awake()
    {
        if(Instance == null)
        {
            Instance= this;
#if UNITY_EDITOR
            EditorApplication.playModeStateChanged += MakeDontDestroy;

#else
            DontDestroyOnLoad(gameObject);
#endif
        }
        else if (Instance != this)
        {
            // Original behaviour: the newest GameData replaces the old one. It used to leave Instance pointing at the
            // destroyed component, so GameData.Instance (NextLevelInvocator) failed afterwards.
            DestroyImmediate(Instance);
            Instance = this;
#if UNITY_EDITOR
            EditorApplication.playModeStateChanged -= MakeDontDestroy;
            EditorApplication.playModeStateChanged += MakeDontDestroy;
#endif
        }
    }
#if UNITY_EDITOR

    private void MakeDontDestroy(PlayModeStateChange editorState)
    {
        if (this == null) { EditorApplication.playModeStateChanged -= MakeDontDestroy; return; }
        if(editorState == PlayModeStateChange.EnteredPlayMode || editorState == PlayModeStateChange.ExitingEditMode)
        {
            DontDestroyOnLoad(gameObject);
        }
    }
#endif
    private void OnDestroy()
    {
#if UNITY_EDITOR
        EditorApplication.playModeStateChanged -= MakeDontDestroy;
#endif
        if (Instance == this) Instance = null;
    }
    private void OnEnable()
    {
        enemiesData = Resources.Load<EnemiesData>("EnemiesData");
    }
    private void Start()
    {
        if(infoMenu== null)
            infoMenu = Resources.Load<DataNeededByMenu>("infoMenu");
    }
    //This only apply when the player has not define the level to crate
    public void ApplyDifficult()
    {
        if (GameDifficult == null || GameDifficult.keys.Length < 1)
        {
            dificultMultiplayer = 1;
            return;
        }
        Keyframe[] keys = GameDifficult.keys;
        int keyToWatch = (MaxNumberOfLevels * indexCurrentLevel) / keys.Length;
        if(keyToWatch > keys.Length-1)
        {
            keyToWatch = keys.Length-1;
        }
        if (keyToWatch < 0) keyToWatch = 0;
        dificultMultiplayer = keys[keyToWatch].value - keys[0].value;
    }

    public void GenerateNextLevel(int index)
    {
        indexCurrentLevel=index;
        GenerateNextLevel();
    }

    public void GenerateNextLevel()
    {
        if (MaxNumberOfLevels == 0)
        {
            Debug.LogError("[GameData] No levels defined; nothing to generate.", this);
            return;
        }
        if (infoMenu == null)
            infoMenu = Resources.Load<DataNeededByMenu>("infoMenu");

        if (typeOfCreation == TypeOfCreation.RoomsConnetedWithAStar)
        {
            if (infoMenu == null)
            {
                Debug.LogError("[GameData] Resources/infoMenu (DataNeededByMenu) not found; cannot build connected rooms.", this);
                return;
            }
            if (roomGenerator == null || roomGenerator.gameObject == null)
            {
                GameObject roomGenerator = new("RoomGenerator");
                DontDestroyOnLoad(roomGenerator);
                ObjectToMaintainActive.Add(roomGenerator);
                this.roomGenerator = roomGenerator.AddComponent<RoomGenerator>();
                this.roomGenerator.CreatePrefab = infoMenu.NodeInfoToCollapse;
            }
            if(indexCurrentLevel>=MaxNumberOfLevels || indexCurrentLevel < 0)
            {
                indexCurrentLevel = 0;
            }
            LevelData levelData = levels[indexCurrentLevel]?.levelData;
            if (levelData == null || levelData.gridGenerator == null)
            {
                Debug.LogError($"[GameData] Level {indexCurrentLevel + 1} has no LevelData/GridGenerator.", this);
                return;
            }
            levelData.gridGenerator.GenerateGrid3D(floor);
            GameObject gb = new GameObject("RandomPlaceRoomManager");
            RandomRoomPlacementManager randomRoomPlacementManager = gb.AddComponent<RandomRoomPlacementManager>();
            // roomFoldouts is editor UI state (null when the level was not built by the window); the room list is the data.
            int roomCount = levelData.numberOfRooms != null ? levelData.numberOfRooms.Count : 0;
            randomRoomPlacementManager.Init
                (gridSize.maxHeight, gridSize.maxWidth,
                levelData.gridGenerator,
                gridSize.minHeight, gridSize.minWidth,
                roomCount,
                infoMenu.NodeInfoToCollapse, infoMenu.Portal, roomPlacementSettings);
            randomRoomPlacementManager.CreateNecesaryRooms();
            _generatedRooms = randomRoomPlacementManager.IndependentRooms;
            int i = 0;
            if (levelData.numberOfRooms != null)
            {
                foreach (var room in levelData.numberOfRooms)
                {
                    if (room == null) { i++; continue; }
                    room.EventsInTheRoom ??= new List<EventData>();
                    foreach(var  eventRoom in room.EventsInTheRoom)
                    {
                        if(eventRoom == null || i>= _generatedRooms.Count || _generatedRooms[i] == null)
                        {
                            continue;
                        }
                        eventRoom.roomEventController = _generatedRooms[i].roomEventController;
                    }
                    i++;
                }
            }

        }
        if (typeOfCreation == TypeOfCreation.RogueLite)
        {
            _generatedRooms = null;
            if (dungeonGenerator == null)
                dungeonGenerator = ScriptableObject.CreateInstance<DungeonGenerator>();
            if (indexCurrentLevel >= MaxNumberOfLevels)
            {
                ApplyDifficult();
                dungeonGenerator.CreateDungeon(RoomCount(0));
            }
            else
            {
                dungeonGenerator.CreateDungeon(RoomCount(indexCurrentLevel));

            }
        }
        if (typeOfCreation == TypeOfCreation.Automata)
        {
            _generatedRooms = null;
            if (cellularAutomata == null)
            {
                cellularAutomataData = Resources.Load<CellularAutomataData>("New Cellular Automata Data");
                if (cellularAutomataData == null)
                {
                    Debug.LogError("[GameData] Resources/New Cellular Automata Data not found; cannot build the cave.", this);
                    return;
                }
                cellularAutomata = new GameObject("CellularAutomataCreator").AddComponent<CellularAutomata>();
                cellularAutomata.floor = cellularAutomataData.floorAutoomata;
                cellularAutomata.portal = cellularAutomataData.Portal;
                cellularAutomata.wall = cellularAutomataData.wall;
                cellularAutomata.Width = automataWidth;
                cellularAutomata.Height = automataHeight;
                cellularAutomata.nSteps = automatanSteps;
                cellularAutomata.FillRate = fillRate;

            }
            cellularAutomata.InitAutomata(cellularAutomataRules);
        }

    }

    int RoomCount(int levelIndex)
    {
        if (levelIndex < 0 || levelIndex >= MaxNumberOfLevels) return 0;
        LevelData data = levels[levelIndex]?.levelData;
        return data != null && data.numberOfRooms != null ? data.numberOfRooms.Count : 0;
    }

    public void NextScene()
    {
        string level = "proceduralLevel" + indexOfScene;
        if(ScenesToGo.ContainsKey(level))
        {
            SceneManager.LoadSceneAsync(level);

        }
        else
        {
            indexOfScene++;
            DeactivateAll();
            Scene newScene = SceneManager.CreateScene(level);
            ScenesToGo.Add(level, newScene);
            SceneManager.SetActiveScene(newScene);
            GenerateNextLevel();
            GenerateEvents();
            if(typeOfCreation==TypeOfCreation.Automata)
            {
                cellularAutomata = null;
            }
        }
    }
    void DeactivateAll()
    {
        Transform[] objects = GameObject.FindObjectsOfType<Transform>();

        foreach (Transform obj in objects)
        {
            if(obj == gameObject.transform) { continue; }

            if (ObjectToMaintainActive.Contains(obj.gameObject)) { continue; }

            if (obj.parent == null)
            {
                obj.gameObject.SetActive(false);
            }else
            if( obj.transform.parent.name != "DontDestroyOnLoad")
                {
                    obj.gameObject.SetActive(false);
                }
        }
    }

    // ------------------------------------------------------------------ legacy events (NumberOfEnemies / NumberOfSpwner / EventsInTheRoom)

    readonly HashSet<string> _legacyWarnings = new HashSet<string>();

    void WarnLegacyOnce(string message)
    {
        if (_legacyWarnings.Add(message))
            Debug.LogWarning("[GameData] " + message, this);
    }

    /// <summary>Instantiates a legacy spawn and tags it so population anchors treat its tile as occupied.</summary>
    GameObject SpawnLegacy(GameObject prefab, Transform parent, LevelPopulationCategory category, int roomIndex, string what)
    {
        if (prefab == null)
        {
            WarnLegacyOnce($"{what} prefab is not assigned (EnemiesData / event); skipped.");
            return null;
        }
        if (parent == null) return null;
        GameObject go = Instantiate(prefab, parent);
        Vector3 up = typeOfCreation == TypeOfCreation.RoomsConnetedWithAStar ? Vector3.up : Vector3.back;
        LevelPopulationMarker.Tag(go, category, prefab.name, roomIndex, parent.position, up, true);
        return go;
    }

    /// <summary>Room of a legacy RoomData: the first event's controller (original lookup), else the generated room at that index.</summary>
    IndependentRoom LegacyRoomFor(RoomData room, int roomIndex)
    {
        if (room.EventsInTheRoom != null && room.EventsInTheRoom.Count > 0 && room.EventsInTheRoom[0] != null)
        {
            var controller = room.EventsInTheRoom[0].roomEventController;
            if (controller != null && controller.independentRoom != null)
                return controller.independentRoom;
        }
        if (_generatedRooms != null && roomIndex >= 0 && roomIndex < _generatedRooms.Count)
            return _generatedRooms[roomIndex];
        return null;
    }

    static Transform RandomFloorTile(IndependentRoom room)
    {
        if (room == null) return null;
        Nodo n = room.GetRandomFloor();
        return n != null && n.asociateGameObjectWithNode != null ? n.asociateGameObjectWithNode.transform : null;
    }

    Transform RogueLiteRoom(int roomIndex)
    {
        if (dungeonGenerator == null || dungeonGenerator.roomEvents == null) return null;
        if (roomIndex < 0 || roomIndex >= dungeonGenerator.roomEvents.Count) return null;
        var controller = dungeonGenerator.roomEvents[roomIndex];
        return controller != null ? controller.transform : null;
    }

    Transform RandomAutomataCell()
    {
        if (cellularAutomata == null || cellularAutomata.posibleEvent == null || cellularAutomata.posibleEvent.Count == 0)
            return null;
        // Original index range (excludes the last cell) kept for the same random sequence.
        GameObject cell = cellularAutomata.posibleEvent[Random.Range(0, cellularAutomata.posibleEvent.Count - 1)];
        return cell != null ? cell.transform : null;
    }

    Vector3 LegacyScatter()
    {
        return new Vector3(Random.Range(-radiusOFSpawn2d, radiusOFSpawn2d), 0, Random.Range(-radiusOFSpawn2d, radiusOFSpawn2d));
    }

    void SpawnLegacyRoom(RoomData room, int roomIndex, int enemies, int spawners, bool endless)
    {
        if (enemiesData == null && (enemies > 0 || spawners > 0))
        {
            enemiesData = Resources.Load<EnemiesData>("EnemiesData");
            if (enemiesData == null)
            {
                WarnLegacyOnce("Resources/EnemiesData not found; legacy enemies/spawners skipped.");
                enemies = 0;
                spawners = 0;
            }
        }

        //spawn enemies
        for (int i = 0; i < enemies; i++)
        {
            switch (typeOfCreation)
            {
                case TypeOfCreation.RoomsConnetedWithAStar:
                {
                    IndependentRoom target = LegacyRoomFor(room, roomIndex);
                    if (target == null) { WarnLegacyOnce($"Room {roomIndex + 1}: no generated room for its legacy enemies."); break; }
                    GameObject enemy = SpawnLegacy(enemiesData.enemy3D, RandomFloorTile(target), LevelPopulationCategory.Enemy, roomIndex, "enemy3D");
                    if (enemy != null) enemy.transform.localPosition = Vector3.zero;
                    break;
                }
                case TypeOfCreation.RogueLite:
                {
                    Transform parent = RogueLiteRoom(roomIndex);
                    if (parent == null) break;
                    // Original: endless levels use the 3D enemy here.
                    GameObject enemy2 = SpawnLegacy(endless ? enemiesData.enemy3D : enemiesData.enemy2D, parent, LevelPopulationCategory.Enemy, roomIndex, "enemy");
                    Vector3 offset = LegacyScatter();
                    if (enemy2 != null) enemy2.transform.localPosition = offset;
                    break;
                }
                case TypeOfCreation.Automata:
                {
                    if (endless) break; // original: no endless automata enemies
                    Transform cell = RandomAutomataCell();
                    if (cell == null) break;
                    GameObject enemy3 = SpawnLegacy(enemiesData.enemy2D, cell, LevelPopulationCategory.Enemy, 0, "enemy2D");
                    Vector3 offset = LegacyScatter();
                    if (enemy3 != null) enemy3.transform.localPosition = offset;
                    break;
                }
            }
        }
        // Spawners used to be nested in "if (NumberOfEnemies > 0)", so a room with spawners and no enemies got none.
        for (int i = 0; i < spawners; i++)
        {
            switch (typeOfCreation)
            {
                case TypeOfCreation.RoomsConnetedWithAStar:
                {
                    IndependentRoom target = LegacyRoomFor(room, roomIndex);
                    if (target == null) { WarnLegacyOnce($"Room {roomIndex + 1}: no generated room for its legacy spawners."); break; }
                    SpawnLegacy(enemiesData.spwner3d, RandomFloorTile(target), LevelPopulationCategory.Spawner, roomIndex, "spwner3d");
                    break;
                }
                case TypeOfCreation.RogueLite:
                {
                    Transform parent = RogueLiteRoom(roomIndex);
                    if (parent == null) break;
                    GameObject spwner = SpawnLegacy(enemiesData.spwner3d, parent, LevelPopulationCategory.Spawner, roomIndex, "spwner3d");
                    Vector3 offset = LegacyScatter();
                    if (spwner != null) spwner.transform.localPosition = offset;
                    break;
                }
            }
        }
        if (room.EventsInTheRoom == null) return;
        foreach (var gameEvent in room.EventsInTheRoom)
        {
            if (gameEvent == null) continue;
            if (gameEvent.kind == RoomEntryKind.Trigger)
            {
                if (!endless || typeOfCreation != TypeOfCreation.Automata)
                    CreateRoomTrigger(room, roomIndex, gameEvent.trigger);
                continue;
            }
            if (Random.Range(0f, 1f) <= gameEvent.ProbabilityOfConversionFloorInEvent)
            {
                if (gameEvent.FloorEvent == null) continue;
                switch (typeOfCreation)
                {
                    case TypeOfCreation.RoomsConnetedWithAStar:
                    {
                        if (gameEvent.roomEventController == null || gameEvent.roomEventController.independentRoom == null) { continue; }
                        GameObject gb = SpawnLegacy(gameEvent.FloorEvent, RandomFloorTile(gameEvent.roomEventController.independentRoom), LevelPopulationCategory.Custom, roomIndex, "Room prefab");
                        if (gb != null) gb.transform.localPosition = Vector3.zero;
                        break;
                    }
                    case TypeOfCreation.RogueLite:
                    {
                        Transform parent = RogueLiteRoom(roomIndex);
                        if (parent == null) break;
                        GameObject gb2 = SpawnLegacy(gameEvent.FloorEvent, parent, LevelPopulationCategory.Custom, roomIndex, "Room prefab");
                        Vector3 offset = LegacyScatter();
                        if (gb2 != null) gb2.transform.localPosition = offset;
                        break;
                    }
                    case TypeOfCreation.Automata:
                    {
                        if (endless) break; // original: no endless automata events
                        Transform cell = RandomAutomataCell();
                        if (cell != null) SpawnLegacy(gameEvent.FloorEvent, cell, LevelPopulationCategory.Custom, 0, "Map prefab");
                        break;
                    }
                }
            }
        }
    }

    private void CreateRoomTrigger(RoomData roomData, int roomIndex, RoomTriggerSettings configuration)
    {
        Transform room = null;
        Transform anchor;
        bool use3D = typeOfCreation == TypeOfCreation.RoomsConnetedWithAStar;
        switch (typeOfCreation)
        {
            case TypeOfCreation.RoomsConnetedWithAStar:
                IndependentRoom connected = LegacyRoomFor(roomData, roomIndex);
                room = connected != null ? connected.transform : null;
                anchor = RandomFloorTile(connected);
                break;
            case TypeOfCreation.RogueLite:
                room = RogueLiteRoom(roomIndex);
                anchor = room;
                break;
            default:
                anchor = RandomAutomataCell();
                break;
        }

        if (anchor == null)
        {
            WarnLegacyOnce($"Room {roomIndex + 1} has no generated floor for its triggers.");
            return;
        }

        var trigger = RoomTrigger.Create(room != null ? room : anchor, anchor.position, use3D);
        trigger.Configure(configuration, room);
        trigger.name = GetTriggerName(configuration);
        _generatedTriggers.Add(trigger);
    }

    private static string GetTriggerName(RoomTriggerSettings configuration)
    {
        switch (configuration?.action)
        {
            case RoomTriggerAction.OpenDoors: return "Room Trigger - Open Doors";
            case RoomTriggerAction.ActivateObjects: return "Room Trigger - Activate Objects";
            default: return "Room Trigger - Unity Event";
        }
    }

    private void ClearSceneTriggers()
    {
        var scene = SceneManager.GetActiveScene();
        for (int i = _generatedTriggers.Count - 1; i >= 0; i--)
        {
            var trigger = _generatedTriggers[i];
            if (trigger != null && trigger.gameObject.scene != scene) continue;
            if (trigger != null) LevelPopulationRoot.DestroySafe(trigger.gameObject);
            _generatedTriggers.RemoveAt(i);
        }
    }

    public void GenerateEvents()
    {
        _legacyWarnings.Clear();
        ClearSceneTriggers();
        if (indexCurrentLevel < 0) indexCurrentLevel = 0;
        int levelToPopulate = indexCurrentLevel;
        int roomIndex = 0;
        if (indexCurrentLevel < MaxNumberOfLevels)
        {
            LevelData data = levels[indexCurrentLevel]?.levelData;
            if (data != null && data.numberOfRooms != null)
            {
                foreach (var room in data.numberOfRooms)
                {
                    if (room != null)
                        SpawnLegacyRoom(room, roomIndex, Mathf.Max(0, room.NumberOfEnemies), Mathf.Max(0, room.NumberOfSpwner), false);
                    roomIndex++;
                }
            }
        }
        else if (MaxNumberOfLevels > 0)
        {
            ApplyDifficult();
            LevelData data = levels[0]?.levelData;
            if (data != null && data.numberOfRooms != null)
            {
                foreach (var room in data.numberOfRooms)
                {
                    if (room != null)
                    {
                        // Scaled locally: the serialized counts used to be overwritten and compounded every level.
                        int enemies = room.NumberOfEnemies + (int)(room.NumberOfEnemies * dificultMultiplayer);
                        int spawners = room.NumberOfSpwner + (int)(room.NumberOfSpwner * dificultMultiplayer);
                        SpawnLegacyRoom(room, roomIndex, Mathf.Max(0, enemies), Mathf.Max(0, spawners), true);
                    }
                    roomIndex++;
                }
            }
        }

        // New content placement: independent of NumberOfEnemies and of the legacy events.
        if (populateLevelContent)
            PopulateLevel(levelToPopulate);

        indexCurrentLevel++;
    }

    // ------------------------------------------------------------------ level population API

    /// <summary>
    /// Anchors that the next <see cref="PopulateLevel"/> (or GenerateEvents) uses instead of the automatic ones
    /// (e.g. WFC / manual rooms). One-shot: consumed by the next population.
    /// </summary>
    public void SetPopulationAnchors(LevelPopulationAnchorSet anchors)
    {
        _pendingAnchors = anchors;
    }

    /// <summary>LevelData used for <paramref name="levelIndex"/> (index past the authored levels = level 1, endless mode).</summary>
    public LevelData GetLevelDataForPopulation(int levelIndex, out bool endless)
    {
        endless = false;
        if (MaxNumberOfLevels == 0) return null;
        if (levelIndex < 0) levelIndex = 0;
        if (levelIndex < MaxNumberOfLevels) return levels[levelIndex]?.levelData;
        endless = true;
        return levels[0]?.levelData;
    }

    /// <summary>Walkable anchors of the level currently generated by <see cref="typeOfCreation"/>.</summary>
    public LevelPopulationAnchorSet BuildPopulationAnchors(LevelPopulationSurface surface = LevelPopulationSurface.BoundsTop)
    {
        switch (typeOfCreation)
        {
            case TypeOfCreation.RoomsConnetedWithAStar:
            {
                List<IndependentRoom> rooms = _generatedRooms;
                bool anyAlive = false;
                if (rooms != null) foreach (var r in rooms) if (r != null) { anyAlive = true; break; }
                // Manual editor / domain reload: no manager reference, use the rooms in the scene.
                if (!anyAlive) rooms = LevelPopulationAnchors.FindRoomsInScene();
                return LevelPopulationAnchors.FromIndependentRooms(rooms, surface);
            }
            case TypeOfCreation.RogueLite:
                return LevelPopulationAnchors.FromRogueLiteRooms(dungeonGenerator != null ? dungeonGenerator.roomEvents : null,
                    radiusOFSpawn2d, surface: surface);
            case TypeOfCreation.Automata:
                return LevelPopulationAnchors.FromCellularAutomata(cellularAutomata, surface);
            default:
                return new LevelPopulationAnchorSet();
        }
    }

    /// <summary>
    /// Places the population entries of <paramref name="levelIndex"/> on the generated level. Clears this GameData's
    /// previous population first when it lives in the active scene (unless keepPreviousContent). Anchors:
    /// <paramref name="anchors"/> ?? the pending ones from <see cref="SetPopulationAnchors"/> ?? <see cref="BuildPopulationAnchors"/>.
    /// Not gated by the legacy NumberOfEnemies.
    /// </summary>
    public LevelPopulationResult PopulateLevel(int levelIndex, LevelPopulationAnchorSet anchors = null, int? seedOverride = null)
    {
        LevelData data = GetLevelDataForPopulation(levelIndex, out bool endless);
        LevelPopulationAnchorSet pending = _pendingAnchors;
        _pendingAnchors = null;
        if (data == null)
        {
            _lastPopulation = new LevelPopulationResult();
            return _lastPopulation;
        }
        LevelPopulationSettings settings = data.PopulationSettings;

        if (!settings.keepPreviousContent && _populationRoot != null &&
            _populationRoot.gameObject.scene == SceneManager.GetActiveScene())
        {
            ClearPopulation();
        }

        var request = new LevelPopulationRequest(data, null, levelIndex) { seedOverride = seedOverride, logContext = this };
        if (request.entries.Count == 0)
        {
            _lastPopulation = new LevelPopulationResult();
            LevelPopulated?.Invoke(this, _lastPopulation);
            return _lastPopulation;
        }

        // Anchors are collected after clearing so the old content does not mark tiles as occupied.
        request.anchors = anchors ?? pending ?? BuildPopulationAnchors(settings.surface);
        if (endless)
        {
            ApplyDifficult();
            request.difficultyMultiplier = dificultMultiplayer;
        }
        if (request.anchors.Count == 0)
        {
            Debug.LogWarning($"[GameData] Level {levelIndex + 1} has population entries but no walkable anchors ({request.anchors.sourceDescription}). " +
                             "Generate the level first, or pass anchors to PopulateLevel / SetPopulationAnchors.", this);
        }

        _lastPopulation = LevelPopulator.Populate(request);
        if (_lastPopulation.root != null) _populationRoot = _lastPopulation.root;
        LevelPopulated?.Invoke(this, _lastPopulation);
        return _lastPopulation;
    }

    /// <summary>Destroys the content created by the last population (generated geometry and legacy spawns untouched).</summary>
    public void ClearPopulation()
    {
        if (_populationRoot != null) _populationRoot.Clear();
        _populationRoot = null;
        if (_lastPopulation != null) _lastPopulation.root = null;
    }

}
