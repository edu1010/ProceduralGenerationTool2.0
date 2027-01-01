#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace TilesConPathFinding.CustomEditors
{
    [ExecuteInEditMode]
    public class SceneButton : MonoBehaviour
    {
        public static int width=4;
        public static int height=4;
        public static GridGenerator gridGenerator;
        public static RandomRoomPlacementManager randomRoomPlacementManager;
        static SceneButton()
        {
            SceneView.duringSceneGui += OnSceneGUI;
        }

        private static void OnSceneGUI(SceneView sceneView)
        {
            Handles.BeginGUI();
            GUILayout.BeginVertical();
            using (new EditorGUI.DisabledScope(RoomGenerator.Instance == null || gridGenerator == null))
            {
                if (GUILayout.Button("Generate Room"))
                {
                    Debug.Log("Room generator called");
                    if (SelectableNode.nodesSelected == null || SelectableNode.nodesSelected.Count == 0)
                        Debug.LogWarning("[SceneButton] Select a grid node first.");
                    else
                        RoomGenerator.Instance.GenerateSelectedRoom(gridGenerator, width, height, randomRoomPlacementManager);
                }
            }
            using (new EditorGUI.DisabledScope(randomRoomPlacementManager == null))
            {
                if (GUILayout.Button(new GUIContent("Connect Room", "Connect rooms that cannot reach each other yet with corridors. Existing links are kept.")))
                {
                    randomRoomPlacementManager.ConnectRoom();
                }
            }
            if (randomRoomPlacementManager != null &&
                randomRoomPlacementManager.LastReport.connectionStatus != RoomConnectionStatus.NotRun)
            {
                RoomPlacementReport r = randomRoomPlacementManager.LastReport;
                GUILayout.Label($"Rooms: {RandomCreationOfRoomsEditor.StatusLabel(r.connectionStatus)} - " +
                                $"{r.roomsConsidered} rooms, {r.corridorsCreated} new corridors, {r.disconnectedComponents} walkable group(s)",
                                EditorStyles.helpBox);
            }

            GUILayout.BeginHorizontal();
            width = (int)EditorGUILayout.IntField("Width:", width);
            height = (int)EditorGUILayout.IntField("Height:", height);
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            Handles.EndGUI();
        }
    }
}
#endif
