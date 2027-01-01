#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using ProceduralGenerationTool.EditorTools.Presets;
using TilesConPathFinding.CustomEditors;

public class CustomEditor : EditorWindow
{
    GameData gd;
    private List<Level> levels = new List<Level>();
    private int currentLevelIndex = 0;
    public GameObject floor;
    [SerializeField] private int horizontalSizeOfTheGrid = 100;
    [SerializeField] private int verticalSizeeOfTheGrid = 50;
    DataNeededByMenu infoMenu;
    public TypeOfCreation typeOfCreation;
    public TypeOfEditor   typeOfEditor = TypeOfEditor.AUTOLEVEL;
    private RoomGenerator _roomGenerator;
    [SerializeField] private AnimationCurve GameDifficult = new AnimationCurve(new Keyframe(0, 0), new Keyframe(1, 1));



    [SerializeField] private int automataWidth = 40;
    [SerializeField] private int automataHeight = 40;
    [SerializeField] private int automatanSteps = 1;
    [SerializeField] private float fillRate = 0.545f;


    DungeonGenerator _dungeonGenerator;

    [SerializeField] private int maxHeight = 10;
    [SerializeField] private int maxWidth = 10;
    [SerializeField] private int minHeight = 4;
    [SerializeField] private int minWidth = 4;
    [SerializeField] private RoomPlacementSettings roomPlacementSettings = new RoomPlacementSettings();
    [SerializeField] private CellularAutomataRules cellularAutomataRules;
    [SerializeField] private DungeonGenerationRules dungeonRules;
    private SerializedObject windowSettings;
    private Vector2 scroll;

    /// <summary>Level Editor menu path (formerly "Tool/Procedural level creator").</summary>
    public const string MenuPath = "Tools/Procedural Generation/Level Editor";
    public const string WindowTitle = "Level Editor";

    private static readonly GUIContent CreationTypeLabel = new GUIContent("Generation Type", "Automata, rooms connected with A*, or roguelite room prefabs.");
    private static readonly GUIContent EditorModeLabel = new GUIContent("Editor Mode", "Auto level generates everything; manual editor places rooms with Scene view buttons.");

    [MenuItem(MenuPath, priority = 3)]
    public static void Open()
    {
        CustomEditor window = GetWindow<CustomEditor>();
        window.minSize = new Vector2(360, 320);
        window.Show();
    }

    /// <summary>Opens the Level Editor with a generation type preselected (used by the Procedural Generation window).</summary>
    public static void Open(TypeOfCreation creation)
    {
        Open();
        CustomEditor window = GetWindow<CustomEditor>();
        window.typeOfCreation = creation;
        window.Repaint();
    }

    private void OnEnable()
    {
        // Also retitles windows restored from layouts saved under the old "Procedural level creator" name.
        titleContent = new GUIContent(WindowTitle, EditorGUIUtility.FindTexture("UnityEditor.SceneHierarchyWindow"));
        infoMenu = Resources.Load<DataNeededByMenu>("infoMenu");
        windowSettings = new SerializedObject(this);
        if(floor== null && infoMenu != null)
        {
            floor = infoMenu.FloorOfTheGrid;
        }
        if (levels.Count == 0)
        {
            if (cellularAutomataRules == null) cellularAutomataRules = GenerationDefaults.LoadCaveRules();
            if (dungeonRules == null) dungeonRules = GenerationDefaults.LoadDungeonRules();
            CreateNewLevel();
        }

    }

    private void CreateNewLevel()
    {
        Level newLevel = new Level();
        newLevel.levelData = ScriptableObject.CreateInstance<LevelData>();
        newLevel.serializedLevelData = new SerializedObject(newLevel.levelData);
        newLevel.roomListProperty = newLevel.serializedLevelData.FindProperty("numberOfRooms");
        
        newLevel.levelData.gridGenerator = ScriptableObject.CreateInstance<GridGenerator>();
        newLevel.levelData.gridGenerator.floor= floor;
        newLevel.levelData.gridGenerator.horizontalSize= horizontalSizeOfTheGrid;
        newLevel.levelData.gridGenerator.verticalSize= verticalSizeeOfTheGrid;
        

        newLevel.roomFoldouts = new bool[newLevel.roomListProperty.arraySize];
        newLevel.eventFoldouts = new bool[newLevel.roomListProperty.arraySize][];
        for (int i = 0; i < newLevel.roomListProperty.arraySize; i++)
        {
            newLevel.eventFoldouts[i] = new bool[newLevel.levelData.numberOfRooms[i].EventsInTheRoom.Count];
        }
        

        levels.Add(newLevel);
    }

    private void OnGUI()
    {
        using (var view = new EditorGUILayout.ScrollViewScope(scroll))
        {
            scroll = view.scrollPosition;
            DrawLevelSettings();
        }
    }

    private void DrawLevelSettings()
    {
        if (infoMenu == null)
            EditorGUILayout.HelpBox("Resources/infoMenu (DataNeededByMenu) was not found. Generation needs it.", MessageType.Warning);

        windowSettings.Update();
        GeneratorPresetGUI.DrawToolbar(windowSettings, GeneratorPresetSchemas.ForLevel(typeOfCreation));

        GUILayout.BeginHorizontal();

        GUILayout.Label("Level: ", GUILayout.Width(60));
        currentLevelIndex = EditorGUILayout.Popup(currentLevelIndex, GetLevelNames(), GUILayout.Width(120));
        GUILayout.EndHorizontal();


        floor = (GameObject)EditorGUILayout.ObjectField("Floor of the grid", floor, typeof(GameObject), true);
        GUILayout.Space(10);

        typeOfCreation = (TypeOfCreation)EditorGUILayout.EnumPopup(CreationTypeLabel, typeOfCreation);
        typeOfEditor = (TypeOfEditor)EditorGUILayout.EnumPopup(EditorModeLabel, typeOfEditor);
        if (typeOfCreation==TypeOfCreation.RoomsConnetedWithAStar)
        {
            if (typeOfEditor == TypeOfEditor.MANUAL_EDITOR && GUILayout.Button("Open Manual Room Editor"))
                EditorApplication.ExecuteMenuItem("Tools/Procedural Generation/Manual Room Editor");
            
            horizontalSizeOfTheGrid = (int)EditorGUILayout.IntField("Horizontal size of the grid:", horizontalSizeOfTheGrid);
            verticalSizeeOfTheGrid = (int)EditorGUILayout.IntField("Vertical size of the grid:", verticalSizeeOfTheGrid);
            if(typeOfEditor != TypeOfEditor.MANUAL_EDITOR)
            {
                GUILayout.Label("Room info: ", GUILayout.Width(100));
                GUILayout.BeginHorizontal();
                maxHeight = (int)EditorGUILayout.IntField("Max height:", maxHeight);
                maxWidth = (int)EditorGUILayout.IntField("Max width:", maxWidth);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                minHeight = (int)EditorGUILayout.IntField("Min height:", minHeight);
                minWidth = (int)EditorGUILayout.IntField("Min width:", minWidth);
                GUILayout.EndHorizontal();
                windowSettings.Update();
                EditorGUILayout.PropertyField(windowSettings.FindProperty(nameof(roomPlacementSettings)), true);
                windowSettings.ApplyModifiedProperties();
            }
            
        }
        if (typeOfCreation == TypeOfCreation.RogueLite)
            DrawRules(nameof(dungeonRules), GenerationDefaults.DungeonRules, typeof(DungeonGenerationRules));

        if (typeOfEditor != TypeOfEditor.MANUAL_EDITOR)
        {
            GameDifficult = (AnimationCurve)EditorGUILayout.CurveField("Game Difficult curve:", GameDifficult);
            if (GUILayout.Button("Add Level"))
            {
                CreateNewLevel();
            }
        }
        GUILayout.Space(10);

        if (typeOfCreation == TypeOfCreation.Automata) 
        {
            automataWidth = (int)EditorGUILayout.IntField("Horizontal size of the grid:", automataWidth);
            automataHeight = (int)EditorGUILayout.IntField("Vertical size of the grid:", automataHeight);
            automatanSteps = (int)EditorGUILayout.IntField("Number of steps:", automatanSteps);
            fillRate = EditorGUILayout.Slider("Fill rate", fillRate, 0f, 1f);
            DrawRules(nameof(cellularAutomataRules), GenerationDefaults.CaveRules, typeof(CellularAutomataRules));
            
            //GenerateLevel();
            //return; 
        }

        if (currentLevelIndex >= 0 && currentLevelIndex < levels.Count)
        {
            Level currentLevel = levels[currentLevelIndex];
            EditorGUI.BeginChangeCheck();
            currentLevel.serializedLevelData.Update();
            DrawLevelInterface(currentLevel);
            currentLevel.serializedLevelData.ApplyModifiedProperties();
            if (EditorGUI.EndChangeCheck())
            {
                EditorUtility.SetDirty(currentLevel.levelData);
            }
        }
        GUILayout.Space(10);
        if (GUILayout.Button("Create GameData Only"))
        {
            CreateGameData();
            /*
            GameObject GameData = new GameObject("GameData");
            GameData gd = GameData.AddComponent<GameData>();
            gd.levels = levels;*/
            
        }
    }

    private void DrawRules(string propertyName, (string name, string resource, string tooltip)[] builtIns, System.Type assetType)
    {
        windowSettings.Update();
        var rules = windowSettings.FindProperty(propertyName);
        EditorGUILayout.PropertyField(rules);
        GeneratorPresetGUI.DrawBuiltInRulesPicker(rules, builtIns, assetType, "Built-in Rules");
        windowSettings.ApplyModifiedProperties();
    }

    private void DrawLevelInterface(Level level)
    {
        if (typeOfEditor == TypeOfEditor.MANUAL_EDITOR && typeOfCreation == TypeOfCreation.RoomsConnetedWithAStar)
        {
            GenerateLevel();
            return;
        }

        EditorGUILayout.Space(8);
        LevelPopulationEditorGUI.DrawLevelContent(level, typeOfCreation);

        EditorGUILayout.Space(6);
        SerializedProperty roomListProperty = level.roomListProperty;

        EditorGUILayout.BeginHorizontal();
        if(typeOfCreation== TypeOfCreation.Automata)
        {
            GUILayout.Label("Map Settings", EditorStyles.boldLabel);
            if (roomListProperty.arraySize < 1)
            {
                roomListProperty.arraySize++;
                level.serializedLevelData.ApplyModifiedProperties();
                level.roomFoldouts = new bool[roomListProperty.arraySize];
                level.eventFoldouts = new bool[roomListProperty.arraySize][];
            }
        }
        else
        {
            GUILayout.Label("Number of Rooms: " + roomListProperty.arraySize, EditorStyles.boldLabel);

            if (GUILayout.Button("Add Room"))
            {
                roomListProperty.arraySize++;
                level.serializedLevelData.ApplyModifiedProperties();
                level.roomFoldouts = new bool[roomListProperty.arraySize];
                level.eventFoldouts = new bool[roomListProperty.arraySize][];
            }

        }
        EditorGUILayout.EndHorizontal();
        if (level.roomFoldouts.Length != roomListProperty.arraySize)
            System.Array.Resize(ref level.roomFoldouts, roomListProperty.arraySize);
        if (level.eventFoldouts.Length != roomListProperty.arraySize)
            System.Array.Resize(ref level.eventFoldouts, roomListProperty.arraySize);

        GUILayout.Space(10);

        int roomToRemoveIndex = -1;
        int eventToRemoveIndex = -1;
        int roomOfEventToRemoveIndex = -1;

        for (int i = 0; i < roomListProperty.arraySize; i++)
        {
            SerializedProperty roomProperty = roomListProperty.GetArrayElementAtIndex(i);

            EditorGUILayout.BeginVertical(GUI.skin.box);

            if (typeOfCreation == TypeOfCreation.Automata)
            {
                level.roomFoldouts[i] = EditorGUILayout.Foldout(level.roomFoldouts[i], "Map " + (i + 1), true);
            }
            else
            {
                level.roomFoldouts[i] = EditorGUILayout.Foldout(level.roomFoldouts[i], "Room " + (i + 1), true);
            }

            if (level.roomFoldouts[i])
            {
                EditorGUILayout.PropertyField(roomProperty.FindPropertyRelative("NumberOfEnemies"));
                EditorGUILayout.PropertyField(roomProperty.FindPropertyRelative("NumberOfSpwner"));

                GUILayout.Space(5);

                SerializedProperty eventsListProperty = roomProperty.FindPropertyRelative(nameof(RoomData.EventsInTheRoom));
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(typeOfCreation == TypeOfCreation.Automata ? "Map Prefabs and Triggers" : "Room Prefabs and Triggers", EditorStyles.boldLabel);
                    if (EditorGUILayout.DropdownButton(new GUIContent("Add…"), FocusType.Keyboard, GUILayout.Width(72)))
                    {
                        int roomIndex = i;
                        RoomEventEditorGUI.ShowAddMenu(GUILayoutUtility.GetLastRect(), entry => AddRoomEntry(level, roomIndex, entry));
                    }
                }
                if (level.eventFoldouts[i] == null || level.eventFoldouts[i].Length != eventsListProperty.arraySize)
                    System.Array.Resize(ref level.eventFoldouts[i], eventsListProperty.arraySize);

                for (int j = 0; j < eventsListProperty.arraySize; j++)
                {
                    SerializedProperty eventProperty = eventsListProperty.GetArrayElementAtIndex(j);

                    EditorGUILayout.BeginVertical(GUI.skin.box);

                    level.eventFoldouts[i][j] = EditorGUILayout.Foldout(level.eventFoldouts[i][j], RoomEventEditorGUI.EntryLabel(eventProperty), true);

                    if (level.eventFoldouts[i][j])
                    {
                        RoomEventEditorGUI.DrawEntry(eventProperty);

                        if (GUILayout.Button("Remove Entry"))
                        {
                            eventToRemoveIndex = j;
                            roomOfEventToRemoveIndex = i;
                        }
                    }

                    EditorGUILayout.EndVertical();
                }

                if (GUILayout.Button("Remove Room"))
                {
                    roomToRemoveIndex = i;
                }
            }

            EditorGUILayout.EndVertical();
        }
        
        if (roomToRemoveIndex != -1)
        {
            roomListProperty.DeleteArrayElementAtIndex(roomToRemoveIndex);
            level.serializedLevelData.ApplyModifiedProperties();
            level.roomFoldouts = new bool[roomListProperty.arraySize];
            level.eventFoldouts = new bool[roomListProperty.arraySize][];
        }

        else if (eventToRemoveIndex != -1)
        {
            SerializedProperty roomProperty = roomListProperty.GetArrayElementAtIndex(roomOfEventToRemoveIndex);
            SerializedProperty eventsListProperty = roomProperty.FindPropertyRelative(nameof(RoomData.EventsInTheRoom));
            eventsListProperty.DeleteArrayElementAtIndex(eventToRemoveIndex);
            level.serializedLevelData.ApplyModifiedProperties();
            level.eventFoldouts[roomOfEventToRemoveIndex] = new bool[eventsListProperty.arraySize];
        }

        level.serializedLevelData.ApplyModifiedProperties();
        if (level.populationFoldout) LevelPopulationEditorGUI.DrawSceneActions(gd, currentLevelIndex);
        EditorGUILayout.Space(8);
        GenerateLevel();
    }

    private void AddRoomEntry(Level level, int roomIndex, EventData entry)
    {
        if (level.levelData == null || roomIndex >= level.levelData.numberOfRooms.Count) return;
        var room = level.levelData.numberOfRooms[roomIndex];
        if (room == null) return;

        Undo.RecordObject(level.levelData, "Add room entry");
        room.EventsInTheRoom ??= new List<EventData>();
        room.EventsInTheRoom.Add(entry);
        EditorUtility.SetDirty(level.levelData);
        level.serializedLevelData.Update();
        if (level.eventFoldouts.Length <= roomIndex)
            System.Array.Resize(ref level.eventFoldouts, level.levelData.numberOfRooms.Count);
        System.Array.Resize(ref level.eventFoldouts[roomIndex], room.EventsInTheRoom.Count);
        level.eventFoldouts[roomIndex][room.EventsInTheRoom.Count - 1] = true;
        Repaint();
    }

    private string[] GetLevelNames()
    {
        string[] levelNames = new string[levels.Count];
        for (int i = 0; i < levels.Count; i++)
        {
            levelNames[i] = "Level " + (i + 1);
        }
        return levelNames;
    }
    public void GenerateLevel()
    {
        if (GUILayout.Button("Generate Level", GUILayout.Height(28)))
        {
            CreateGameData();

            if (typeOfCreation == TypeOfCreation.RoomsConnetedWithAStar)
            {
                if (_roomGenerator == null || _roomGenerator.gameObject == null)
                {
                    GameObject roomGenerator = new("RoomGenerator");
                    _roomGenerator = roomGenerator.AddComponent<RoomGenerator>();
                    _roomGenerator.CreatePrefab = infoMenu.NodeInfoToCollapse;
                    gd.roomGenerator = _roomGenerator;

                }
                if (typeOfEditor == TypeOfEditor.MANUAL_EDITOR)
                {

                    levels[currentLevelIndex].levelData.gridGenerator.manualEditor = true;

                    levels[currentLevelIndex].levelData.gridGenerator.horizontalSize = horizontalSizeOfTheGrid;
                    levels[currentLevelIndex].levelData.gridGenerator.verticalSize = verticalSizeeOfTheGrid;

                    levels[currentLevelIndex].levelData.gridGenerator.GenerateGrid3D(floor);

                    SceneButton.gridGenerator = levels[currentLevelIndex].levelData.gridGenerator;

                    GameObject gb = new GameObject("RandomPlaceRoomManager");
                    RandomRoomPlacementManager randomRoomPlacementManager = gb.AddComponent<RandomRoomPlacementManager>();
                    randomRoomPlacementManager.Init(maxHeight, maxWidth, levels[currentLevelIndex].levelData.gridGenerator, minHeight, minWidth, levels[currentLevelIndex].roomListProperty.arraySize, infoMenu.NodeInfoToCollapse, infoMenu.Portal, roomPlacementSettings);
                    SceneButton.randomRoomPlacementManager = randomRoomPlacementManager;
                }
                else
                {
                    gd.roomGenerator = _roomGenerator;
                    gd.GenerateNextLevel(currentLevelIndex);
                    /*level.levelData.gridGenerator.GenerateGrid3D(floor);
                    GameObject gb = new GameObject("RandomPlaceRoomManager");
                    RandomRoomPlacementManager randomRoomPlacementManager = gb.AddComponent<RandomRoomPlacementManager>();
                    randomRoomPlacementManager.Init(maxHeight, maxWidth, level.levelData.gridGenerator, minHeight, minWidth, level.roomListProperty.arraySize, infoMenu.NodeInfoToCollapse, infoMenu.Portal, roomPlacementSettings);
                    randomRoomPlacementManager.CreateNecesaryRooms();*/

                }

            }
            if (typeOfCreation == TypeOfCreation.RogueLite)
            {

                gd.GenerateNextLevel(currentLevelIndex);
                // _dungeonGenerator.CreateDungeon(level.levelData.numberOfRooms.Count);
            }
            if (typeOfCreation == TypeOfCreation.Automata)
            {

                gd.GenerateNextLevel(currentLevelIndex);
                // _dungeonGenerator.CreateDungeon(level.levelData.numberOfRooms.Count);
            }
            gd.GenerateEvents();

        }
    }
    public void CreateGameData()
    {
        if(gd==null)
        {
            GameObject GameData = new GameObject("GameData");
            gd = GameData.AddComponent<GameData>();
        }
        
        gd.roomGenerator = _roomGenerator;
        if (typeOfCreation == TypeOfCreation.RogueLite && _dungeonGenerator == null)
            _dungeonGenerator = ScriptableObject.CreateInstance<DungeonGenerator>();
        if (_dungeonGenerator != null)
            _dungeonGenerator.Rules = dungeonRules;
        gd.dungeonGenerator = _dungeonGenerator;
        gd.cellularAutomataRules = cellularAutomataRules;
        gd.levels = levels;
        foreach (var level in levels)
        {
            var grid = level.levelData.gridGenerator;
            grid.floor = floor;
            grid.horizontalSize = Mathf.Max(1, horizontalSizeOfTheGrid);
            grid.verticalSize = Mathf.Max(1, verticalSizeeOfTheGrid);
        }
        gd.typeOfCreation = typeOfCreation;
        gd.typeOfEditor = typeOfEditor;
        gd.floor = floor;
        gd.gridSize = new GridSize(maxHeight, maxWidth, minHeight, minWidth);
        gd.roomPlacementSettings = roomPlacementSettings;
        gd.infoMenu = infoMenu;
        gd.GameDifficult = GameDifficult;
        gd.NumberOfLevels= levels.Count;

        gd.automataWidth = automataWidth;
        gd.automataHeight = automataHeight;
        gd.automatanSteps = automatanSteps;
        gd.fillRate = fillRate;


    }


}
#endif
