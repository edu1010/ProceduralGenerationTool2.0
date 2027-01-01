using System;
using ProceduralGenerationTool.EnemyExamples;
using ProceduralGenerationTool.ManualRooms;
using ProceduralGenerationTool.ManualRooms.EditorTools;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;

internal static class RoomEventEditorGUI
{
    public static void ShowAddMenu(Rect button, Action<EventData> add)
    {
        var menu = new GenericMenu();
        menu.AddItem(new GUIContent("Place Prefab"), false, () => add(new EventData
        {
            ProbabilityOfConversionFloorInEvent = 1f,
        }));
        foreach (RoomTriggerAction action in Enum.GetValues(typeof(RoomTriggerAction)))
        {
            string label = ObjectNames.NicifyVariableName(action.ToString());
            menu.AddItem(new GUIContent($"Trigger - {label}"), false, () => add(new EventData
            {
                kind = RoomEntryKind.Trigger,
                trigger = new RoomTriggerSettings { action = action },
            }));
        }
        menu.DropDown(button);
    }

    public static string EntryLabel(SerializedProperty entry)
    {
        if (Kind(entry) == RoomEntryKind.PlacePrefab)
        {
            var prefab = entry.FindPropertyRelative(nameof(EventData.FloorEvent)).objectReferenceValue;
            return prefab != null ? $"Place {prefab.name}" : "Place Prefab";
        }
        var settings = entry.FindPropertyRelative(nameof(EventData.trigger));
        var action = settings.FindPropertyRelative(nameof(RoomTriggerSettings.action));
        return $"Trigger - {ObjectNames.NicifyVariableName(((RoomTriggerAction)action.intValue).ToString())}";
    }

    public static void DrawEntry(SerializedProperty entry)
    {
        EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(EventData.kind)), new GUIContent("Entry Type"));
        if (Kind(entry) == RoomEntryKind.PlacePrefab)
        {
            EditorGUILayout.PropertyField(entry.FindPropertyRelative(nameof(EventData.FloorEvent)), new GUIContent("Prefab to Place"));
            EditorGUILayout.Slider(entry.FindPropertyRelative(nameof(EventData.ProbabilityOfConversionFloorInEvent)), 0f, 1f,
                new GUIContent("Placement Chance"));
            return;
        }

        DrawTrigger(entry.FindPropertyRelative(nameof(EventData.trigger)));
    }

    public static void DrawTrigger(SerializedProperty settings)
    {
        var action = settings.FindPropertyRelative(nameof(RoomTriggerSettings.action));
        EditorGUILayout.PropertyField(action);
        EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(RoomTriggerSettings.requiredTag)));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(RoomTriggerSettings.repeatOnEnter)));

        switch ((RoomTriggerAction)action.intValue)
        {
            case RoomTriggerAction.OpenDoors:
                EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(RoomTriggerSettings.doors)), true);
                EditorGUILayout.HelpBox("Assign Room Event Door components or add them to the generated room prefab for automatic discovery.", MessageType.None);
                break;
            case RoomTriggerAction.ActivateObjects:
                EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(RoomTriggerSettings.objectsToActivate)), true);
                break;
        }
        EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(RoomTriggerSettings.onTriggered)), true);
    }

    private static RoomEntryKind Kind(SerializedProperty entry) =>
        (RoomEntryKind)entry.FindPropertyRelative(nameof(EventData.kind)).intValue;
}

[UnityEditor.CustomEditor(typeof(RoomTrigger))]
internal sealed class RoomTriggerInspector : UnityEditor.Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        RoomEventEditorGUI.DrawTrigger(serializedObject.FindProperty("settings"));
        serializedObject.ApplyModifiedProperties();

        var trigger = (RoomTrigger)target;
        var workspace = trigger.GetComponentInParent<ManualRoomWorkspace>(true);
        if (workspace != null && !EditorUtility.IsPersistent(workspace) && trigger.Settings.action != RoomTriggerAction.CustomUnityEvent)
        {
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("Pick Targets in Scene")) ManualRoomSceneTools.BeginTriggerLink(trigger);
        }
        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Activate")) trigger.Activate();
            if (GUILayout.Button("Reset")) trigger.ResetActivation();
        }
    }
}

internal static class RoomEventMenus
{
    [MenuItem("GameObject/Procedural Generation/Room Trigger (2D)", false, 25)]
    private static void Create2D(MenuCommand command) => CreateTrigger(command, false);

    [MenuItem("GameObject/Procedural Generation/Room Trigger (3D)", false, 26)]
    private static void Create3D(MenuCommand command) => CreateTrigger(command, true);

    private static void CreateTrigger(MenuCommand command, bool use3D)
    {
        var parent = (command.context as GameObject)?.transform;
        var trigger = RoomTrigger.Create(parent, parent != null ? parent.position : Vector3.zero, use3D);
        Undo.RegisterCreatedObjectUndo(trigger.gameObject, "Create room trigger");
        Selection.activeGameObject = trigger.gameObject;
    }

    [MenuItem("Tools/Procedural Generation/Room Events/Create Demo", false, 70)]
    private static void CreateDemo()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = BuildDemo();
        Selection.activeGameObject = root;
        SceneView.lastActiveSceneView?.FrameSelected();
        EditorSceneManager.MarkSceneDirty(scene);
    }

    internal static GameObject BuildDemo()
    {
        var root = new GameObject("Room Event Demo");
        Transform parent = root.transform;

        Box(parent, "Floor", new Vector3(0, -0.25f, 0), new Vector3(18, 0.5f, 8));
        var doorRoot = new GameObject("Door");
        doorRoot.transform.SetParent(parent, false);
        var door = doorRoot.AddComponent<RoomEventDoor>();
        door.closedPanel = Box(doorRoot.transform, "Blocking Panel", new Vector3(5, 1, 0), new Vector3(0.35f, 2, 2));
        var prop = Box(parent, "Activated Prop", new Vector3(-1, 0.75f, 2), new Vector3(1, 1.5f, 1));
        prop.SetActive(false);
        var signal = Box(parent, "UnityEvent Signal", new Vector3(3, 0.75f, 2), new Vector3(1, 1.5f, 1));
        signal.SetActive(false);

        var openDoor = RoomTrigger.Create(parent, new Vector3(-5, 0, 0), true);
        openDoor.name = "Trigger - Open Doors";
        openDoor.Configure(new RoomTriggerSettings { action = RoomTriggerAction.OpenDoors, doors = new[] { door } }, null);
        var activate = RoomTrigger.Create(parent, new Vector3(-1, 0, 0), true);
        activate.name = "Trigger - Activate Objects";
        activate.Configure(new RoomTriggerSettings { action = RoomTriggerAction.ActivateObjects, objectsToActivate = new[] { prop } }, null);
        var custom = new RoomTriggerSettings { action = RoomTriggerAction.CustomUnityEvent };
        UnityEventTools.AddBoolPersistentListener(custom.onTriggered, signal.SetActive, true);
        var unityEvent = RoomTrigger.Create(parent, new Vector3(3, 0, 0), true);
        unityEvent.name = "Trigger - Unity Event";
        unityEvent.Configure(custom, null);

        var player = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        player.name = "Demo Player";
        player.tag = "Player";
        player.transform.SetParent(parent, false);
        player.transform.localPosition = new Vector3(0, 0.5f, 0);
        var motion = player.AddComponent<EnemyExampleDemoTarget>();
        motion.motion = EnemyExampleDemoTarget.MotionMode.PingPong;
        motion.radius = 8f;
        motion.speed = 3f;

        var camera = new GameObject("Main Camera", typeof(Camera));
        camera.tag = "MainCamera";
        camera.transform.SetParent(parent, false);
        camera.transform.SetPositionAndRotation(new Vector3(0, 18, -9), Quaternion.Euler(63, 0, 0));
        camera.GetComponent<Camera>().orthographic = true;
        camera.GetComponent<Camera>().orthographicSize = 6f;

        var light = new GameObject("Directional Light", typeof(Light));
        light.transform.SetParent(parent, false);
        light.transform.rotation = Quaternion.Euler(45, 25, 0);
        light.GetComponent<Light>().type = LightType.Directional;
        return root;
    }

    private static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = position;
        box.transform.localScale = size;
        return box;
    }
}
