using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace ProceduralGenerationTool.ManualRooms.EditorTools
{
    internal static class ManualRoomTriggerBuilder
    {
        public static RoomTrigger Place(ManualRoomWorkspace workspace, Vector2Int cell, RoomTriggerAction action)
        {
            var room = workspace.FindRoomAt(cell);
            Transform parent = room != null ? room.transform : workspace.transform;
            var corridor = room == null ? workspace.FindCorridorAt(cell) : null;
            if (corridor != null) parent = corridor.transform;

            Vector3 local = workspace.CellToLocal(cell);
            local.y = workspace.transform.InverseTransformPoint(parent.position).y;
            var trigger = RoomTrigger.Create(parent, workspace.transform.TransformPoint(local), true);
            trigger.transform.localRotation = Quaternion.identity;
            trigger.transform.localScale = Vector3.one;
            var volume = trigger.GetComponent<BoxCollider>();
            var cellSize = workspace.SafeCellSize;
            volume.size = new Vector3(cellSize.x, 2f, cellSize.y);
            trigger.name = $"Trigger - {ObjectNames.NicifyVariableName(action.ToString())}";
            trigger.Configure(new RoomTriggerSettings { action = action }, null);
            Undo.RegisterCreatedObjectUndo(trigger.gameObject, "Place room trigger");
            return trigger;
        }

        public static RoomEventDoor FindDoorComponent(GameObject picked)
        {
            if (picked == null) return null;
            var door = picked.GetComponentInParent<RoomEventDoor>(true);
            return door != null && door.closedPanel != null ? door : null;
        }

        private static RoomEventDoor FindAuthoredDoor(ManualRoom room, ManualRoomDoor slot)
        {
            Vector2Int cell = room.DoorLocalCell(slot);
            foreach (var piece in room.Pieces)
            {
                if (piece.kind != ManualPieceKind.Door || piece.cell != cell || piece.instance == null) continue;
                var authored = piece.instance.GetComponentInChildren<RoomEventDoor>(true);
                if (authored != null && authored.closedPanel != null && !authored.transform.IsChildOf(authored.closedPanel.transform))
                    return authored;
            }
            return null;
        }

        private static RoomEventDoor FindGateAt(ManualRoom room, ManualRoomDoor slot)
        {
            foreach (Transform child in room.transform)
            {
                if (child.TryGetComponent(out ManualTriggerGate gate) && gate.Slot.Equals(slot))
                    return child.GetComponent<RoomEventDoor>();
            }
            return null;
        }

        public static bool LinkDoor(RoomTrigger trigger, ManualRoom room, ManualRoomDoor slot)
        {
            if (room == null || !room.IsDoorValid(slot) || room.IndexOfDoor(slot) < 0 || !IsSceneTarget(trigger, room.gameObject))
                return false;

            var door = FindGateAt(room, slot);
            if (door != null) return LinkDoor(trigger, door);

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Link room door");
            door = CreateGate(room, slot);
            bool linked = LinkDoor(trigger, door);
            if (!linked) Undo.DestroyObjectImmediate(door.gameObject);
            Undo.CollapseUndoOperations(group);
            return linked;
        }

        public static bool LinkDoor(RoomTrigger trigger, RoomEventDoor target) =>
            target != null && target.closedPanel != null && IsSceneTarget(trigger, target.gameObject) &&
            CanLink(trigger, target.closedPanel) &&
            Append(trigger, $"settings.{nameof(RoomTriggerSettings.doors)}", target);

        public static bool LinkObject(RoomTrigger trigger, GameObject target) =>
            CanLink(trigger, target) && !ManualRoomBuilder.TryFindPieceOwner(target, out _, out _) &&
            Append(trigger, $"settings.{nameof(RoomTriggerSettings.objectsToActivate)}", target);

        private static bool IsSceneTarget(RoomTrigger trigger, GameObject target) =>
            trigger != null && target != null && !EditorUtility.IsPersistent(target) &&
            target.scene == trigger.gameObject.scene;

        private static bool CanLink(RoomTrigger trigger, GameObject target) =>
            IsSceneTarget(trigger, target) && target != trigger.gameObject &&
            !trigger.transform.IsChildOf(target.transform);

        private static bool Append(RoomTrigger trigger, string path, UnityEngine.Object target)
        {
            using var state = new SerializedObject(trigger);
            SerializedProperty list = state.FindProperty(path);
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == target) return false;
            int index = list.arraySize;
            list.arraySize++;
            list.GetArrayElementAtIndex(index).objectReferenceValue = target;
            return state.ApplyModifiedProperties();
        }

        private static RoomEventDoor CreateGate(ManualRoom room, ManualRoomDoor slot)
        {
            var root = new GameObject($"Door Gate - {slot}");
            root.transform.SetParent(room.transform, false);
            var gate = root.AddComponent<ManualTriggerGate>();
            gate.Slot = slot;
            root.AddComponent<ExcludeFromGeneratedNavMesh>();
            var door = root.GetComponent<RoomEventDoor>();
            gate.FallbackPanel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            gate.FallbackPanel.name = "Blocking Panel";
            gate.FallbackPanel.transform.SetParent(root.transform, false);
            door.closedPanel = gate.FallbackPanel;
            var obstacle = gate.FallbackPanel.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.size = Vector3.one;
            obstacle.carving = true;
            SyncGate(room, gate, false);
            Undo.RegisterCreatedObjectUndo(root, "Create door gate");
            return door;
        }

        public static void RefreshGates(ManualRoom room)
        {
            foreach (Transform child in room.transform)
                if (child.TryGetComponent(out ManualTriggerGate gate)) SyncGate(room, gate, true);
        }

        private static void SyncGate(ManualRoom room, ManualTriggerGate gate, bool undo)
        {
            var slot = gate.Slot;
            bool valid = room.IsDoorValid(slot) && room.IndexOfDoor(slot) >= 0;
            if (gate.gameObject.activeSelf != valid)
            {
                if (undo) Undo.RecordObject(gate.gameObject, "Update door gate visibility");
                gate.gameObject.SetActive(valid);
            }
            if (!valid) return;

            Vector3 position = room.CellToElementLocal(room.DoorLocalCell(slot));
            var normal = ManualRoomGrid.Normal(slot.side);
            var rotation = Quaternion.LookRotation(new Vector3(normal.x, 0f, normal.y));
            if (gate.transform.localPosition != position || gate.transform.localRotation != rotation)
            {
                if (undo) Undo.RecordObject(gate.transform, "Move door gate");
                gate.transform.SetLocalPositionAndRotation(position, rotation);
            }

            var endpoint = gate.GetComponent<RoomEventDoor>();
            var authored = FindAuthoredDoor(room, slot);
            var panel = gate.FallbackPanel;
            GameObject target = authored != null ? authored.closedPanel : panel;
            if (endpoint.closedPanel != target)
            {
                if (undo) Undo.RecordObject(endpoint, "Update door gate target");
                endpoint.closedPanel = target;
                if (panel != null)
                {
                    if (undo) Undo.RecordObject(panel, "Update generated door panel");
                    panel.SetActive(target == panel);
                }
            }
            if (panel == null || panel.transform.parent != gate.transform) return;
            Vector2 cell = room.Workspace.SafeCellSize;
            float span = normal.x == 0 ? cell.x : cell.y;
            Vector3 size = new Vector3(span, 2f, 0.15f);
            if (panel.transform.localScale == size) return;
            if (undo) Undo.RecordObject(panel.transform, "Resize door gate");
            panel.transform.localPosition = Vector3.up;
            panel.transform.localScale = size;
        }
    }
}
