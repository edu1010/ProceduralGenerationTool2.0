
#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using TilesConPathFinding;
[CustomEditor(typeof(RandomRoomPlacementManager))]
public class RandomCreationOfRoomsEditor : Editor
    {
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        RandomRoomPlacementManager randomCreation = (RandomRoomPlacementManager)target;

        DrawValidation(randomCreation);

        if (GUILayout.Button("Reset placement rules to original defaults"))
        {
            Undo.RecordObject(randomCreation, "Reset Room Placement Rules");
            randomCreation.PlacementSettings = new RoomPlacementSettings();
            EditorUtility.SetDirty(randomCreation);
        }

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(!randomCreation.HasGridGenerator))
        {
            if (GUILayout.Button(new GUIContent("Create rooms and conections", "Place the rooms, then connect them with corridors.")))
            {
                randomCreation.CreateNecesaryRooms();
            }
            if (GUILayout.Button(new GUIContent("Connect rooms", "Link rooms that cannot reach each other yet. Existing corridors and portals are kept and never duplicated.")))
            {
                randomCreation.ConnectRoom();
            }
        }

        DrawNavigation(randomCreation);
        DrawReport(randomCreation.LastReport, randomCreation.PlacementSettings);
    }

    static void DrawNavigation(RandomRoomPlacementManager m)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("NavMesh", EditorStyles.boldLabel);
        GameObject root = m.LevelRoot;
        if (!m.PlacementSettings.buildNavMesh)
            EditorGUILayout.HelpBox("Build Nav Mesh is off: connecting rooms does not bake. 'Bake NavMesh' below still works.", MessageType.None);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(root == null))
            {
                if (GUILayout.Button(new GUIContent("Bake NavMesh", "Bake only the generated Level root (rooms and corridors).")))
                {
                    m.TryBakeLevelNavigation(out _);
                    EditorUtility.SetDirty(m);
                }
            }
            GeneratedLevelNavigation nav = m.LevelNavigation;
            using (new EditorGUI.DisabledScope(nav == null || !nav.HasNavMesh))
            {
                if (GUILayout.Button("Clear NavMesh"))
                {
                    m.ClearLevelNavigation();
                    EditorUtility.SetDirty(m);
                }
            }
        }
        if (root == null)
            EditorGUILayout.HelpBox("No generated Level root yet.", MessageType.None);

        var legacy = GeneratedLevelNavigation.FindLegacyGlobalSurfaces(m.gameObject.scene);
        if (legacy.Count > 0)
        {
            EditorGUILayout.HelpBox($"{legacy.Count} legacy 'New Game Object' NavMeshSurface(s) from the old generator bake the whole scene " +
                                    "and overlap the per-level NavMesh.", MessageType.Warning);
            if (GUILayout.Button("Remove legacy global NavMesh objects"))
            {
                foreach (var surface in legacy)
                {
                    if (surface == null) continue;
                    surface.RemoveData();
                    Undo.DestroyObjectImmediate(surface.gameObject);
                }
            }
        }
    }

    static void DrawValidation(RandomRoomPlacementManager m)
    {
        RoomPlacementSettings s = m.PlacementSettings;
        if (!m.HasGridGenerator)
            EditorGUILayout.HelpBox("No GridGenerator assigned yet. Generate the level from the tool window (it calls Init) before using the buttons below.", MessageType.Info);
        if (m.minWidth > m.maxWidth || m.minHeight > m.maxHeight)
            EditorGUILayout.HelpBox("Minimum room size is larger than the maximum; the values are swapped during generation.", MessageType.Warning);
        if (!s.clampMinimumRoomSize && (m.minWidth < RandomRoomPlacementManager.MinimumRoomSize || m.minHeight < RandomRoomPlacementManager.MinimumRoomSize))
            EditorGUILayout.HelpBox("Rooms smaller than 3x3 have no floor tiles, so portals and room events cannot be placed in them.", MessageType.Warning);
        if (!s.inclusiveMaxSize && (m.minWidth == m.maxWidth || m.minHeight == m.maxHeight))
            EditorGUILayout.HelpBox("Min equals max with exclusive max size: that size is always used.", MessageType.None);
        if (m.numberOfRooms < 2)
            EditorGUILayout.HelpBox("At least 2 rooms are needed to create connections.", MessageType.None);
        if (m.corridorGameobject == null)
            EditorGUILayout.HelpBox("No corridor prefab (Corridor Gameobject): rooms cannot be connected by corridors.", MessageType.Warning);
        if (s.allowPortalFallback && m.portal == null)
            EditorGUILayout.HelpBox("Portal fallback is enabled but no Portal prefab is assigned.", MessageType.Warning);
        if (s.roomPadding == 0)
            EditorGUILayout.HelpBox("Room padding 0 lets rooms touch; touching walls cannot get doors. Padding 1+ leaves room for corridors.", MessageType.None);
    }

    static void DrawReport(RoomPlacementReport r, RoomPlacementSettings s)
    {
        if (r.roomsRequested == 0 && r.connectionStatus == RoomConnectionStatus.NotRun)
            return;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Last generation", EditorStyles.boldLabel);
        if (r.roomsRequested > 0)
        {
            EditorGUILayout.LabelField("Rooms placed", $"{r.roomsPlaced} / {r.roomsRequested}");
            EditorGUILayout.LabelField("Rooms failed", r.roomsFailed.ToString());
        }
        if (r.connectionStatus == RoomConnectionStatus.NotRun)
            return;

        EditorGUILayout.LabelField("Connected Rooms", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Status", StatusLabel(r.connectionStatus));
        EditorGUILayout.LabelField("Rooms considered", r.roomsConsidered.ToString());
        EditorGUILayout.LabelField("Corridors (this run / kept)", $"{r.corridorsCreated} / {r.existingCorridors}");
        EditorGUILayout.LabelField("Walkable groups", r.disconnectedComponents.ToString());
        if (r.disconnectedComponents > 1)
            EditorGUILayout.LabelField("Largest group", $"{r.largestComponentRooms} rooms");
        if (r.portalPairsCreated > 0 || r.componentsWithPortals != r.disconnectedComponents)
        {
            EditorGUILayout.LabelField("Portal pairs (fallback, this run)", r.portalPairsCreated.ToString());
            EditorGUILayout.LabelField("Groups incl. portals", r.componentsWithPortals.ToString());
        }
        EditorGUILayout.LabelField("Searches (skipped pairs)", $"{r.pathSearches} ({r.roomPairsSkipped})");
        EditorGUILayout.LabelField("States expanded", r.searchExpansions.ToString());

        switch (r.connectionStatus)
        {
            case RoomConnectionStatus.MissingGrid:
                EditorGUILayout.HelpBox("No grid: generate the level again from the tool window.", MessageType.Error);
                break;
            case RoomConnectionStatus.Connected:
                EditorGUILayout.HelpBox("Every room can be reached by walking through corridors.", MessageType.Info);
                break;
            case RoomConnectionStatus.ConnectedWithPortals:
                EditorGUILayout.HelpBox($"No corridor could reach some rooms; they are linked by portals only: {r.disconnectedRooms}", MessageType.Warning);
                break;
            case RoomConnectionStatus.Disconnected:
                string hint = s.allowPortalFallback ? "" : " Increase Room Padding or the grid size, or enable Allow Portal Fallback.";
                EditorGUILayout.HelpBox($"{r.disconnectedComponents - 1} group(s) cannot be reached from the largest one: {r.disconnectedRooms}.{hint}", MessageType.Warning);
                break;
        }
        if (r.roomsWithoutDoorCandidates > 0)
            EditorGUILayout.HelpBox($"{r.roomsWithoutDoorCandidates} unreachable room(s) have no free wall left for a door.", MessageType.None);
        if (r.searchBudgetReached)
            EditorGUILayout.HelpBox("At least one search stopped at Max Search Expansions; raise it (0 = automatic).", MessageType.Warning);
        if (r.corridorPrefabMissing)
            EditorGUILayout.HelpBox("Corridor prefab missing: no corridor was built.", MessageType.Error);
        if (r.portalPrefabMissing)
            EditorGUILayout.HelpBox("Portal prefab missing (or without TeleportPlayer): no portal was created.", MessageType.Error);
        GeneratedLevelNavigationEditor.DrawStatus(r.navigationStatus, r.navigationMessage);
    }

    public static string StatusLabel(RoomConnectionStatus status)
    {
        switch (status)
        {
            case RoomConnectionStatus.MissingGrid: return "No grid";
            case RoomConnectionStatus.NotEnoughRooms: return "Fewer than 2 rooms";
            case RoomConnectionStatus.Connected: return "Connected (corridors)";
            case RoomConnectionStatus.ConnectedWithPortals: return "Connected with portals";
            case RoomConnectionStatus.Disconnected: return "Disconnected";
            default: return "Not run";
        }
    }
}
#endif
