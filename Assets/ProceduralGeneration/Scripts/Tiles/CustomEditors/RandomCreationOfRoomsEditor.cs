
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
            if (GUILayout.Button("Create rooms and conections"))
            {
                randomCreation.CreateNecesaryRooms();
            }
            if (GUILayout.Button("Connect rooms"))
            {
                randomCreation.ConnectRoom();
            }
        }

        DrawReport(randomCreation.LastReport);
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
    }

    static void DrawReport(RoomPlacementReport r)
    {
        if (r.roomsRequested == 0 && r.corridorsCreated == 0 && r.portalPairsCreated == 0)
            return;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Last generation", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Rooms placed", $"{r.roomsPlaced} / {r.roomsRequested}");
        EditorGUILayout.LabelField("Rooms failed", r.roomsFailed.ToString());
        EditorGUILayout.LabelField("Corridors", r.corridorsCreated.ToString());
        EditorGUILayout.LabelField("Portal pairs (fallback)", r.portalPairsCreated.ToString());
    }
}
#endif
