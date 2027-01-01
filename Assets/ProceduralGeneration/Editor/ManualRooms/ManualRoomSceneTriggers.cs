using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms.EditorTools
{
    internal static partial class ManualRoomSceneTools
    {
        private static readonly Color TriggerColor = new Color(0.25f, 0.9f, 0.65f);
        private static RoomTriggerAction placementAction;
        private static RoomTrigger linkingTrigger;
        private static ManualRoomWorkspace cachedTriggerWorkspace;
        private static readonly List<RoomTrigger> workspaceTriggers = new List<RoomTrigger>();

        public static void BeginTriggerLink(RoomTrigger trigger)
        {
            if (trigger == null || EditorApplication.isPlayingOrWillChangePlaymode ||
                trigger.Settings.action == RoomTriggerAction.CustomUnityEvent) return;
            var owner = trigger.GetComponentInParent<ManualRoomWorkspace>(true);
            if (owner == null || EditorUtility.IsPersistent(owner)) return;

            Workspace = owner;
            Selection.activeGameObject = trigger.gameObject;
            Activate(ManualSceneTool.LinkTrigger, false);
            linkingTrigger = trigger;
            SetFeedback(TriggerLinkHint(), MessageType.Info);
        }

        public static void DrawGameplayTriggers(ManualRoomWorkspace owner)
        {
            EditorGUILayout.LabelField("Room Triggers", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawTriggerAction();
                if (GUILayout.Button("Place in Scene")) Activate(ManualSceneTool.PlaceTrigger);
            }

            RoomTrigger selected = null;
            foreach (var trigger in GetWorkspaceTriggers(owner))
            {
                if (trigger == null) continue;
                if (Selection.activeGameObject == trigger.gameObject)
                {
                    selected = trigger;
                    continue;
                }
                if (GUILayout.Button(trigger.name, EditorStyles.miniButton)) Selection.activeGameObject = trigger.gameObject;
            }

            if (selected == null) return;
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(selected.name, EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(selected.Settings.action == RoomTriggerAction.CustomUnityEvent || EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("Pick Targets in Scene")) BeginTriggerLink(selected);
            using (var state = new SerializedObject(selected))
            {
                RoomEventEditorGUI.DrawTrigger(state.FindProperty("settings"));
                if (state.ApplyModifiedProperties()) SceneView.RepaintAll();
            }
            if (active == ManualSceneTool.LinkTrigger || active == ManualSceneTool.PlaceTrigger)
                EditorGUILayout.HelpBox(Feedback, FeedbackType);
        }

        private static void DrawTriggerAction()
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Trigger Action", GUILayout.Width(90));
                placementAction = (RoomTriggerAction)EditorGUILayout.EnumPopup(placementAction);
            }
        }

        private static void DrawTriggerLinkOptions()
        {
            if (linkingTrigger == null) return;
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(linkingTrigger.name, panelLabel);
                if (GUILayout.Button("Done", EditorStyles.miniButton, GUILayout.Width(48)))
                {
                    Activate(ManualSceneTool.Select);
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static string TriggerLinkHint() => linkingTrigger != null && linkingTrigger.Settings.action == RoomTriggerAction.OpenDoors
            ? "Click doors to link them. A doorway without an interactive panel gets a gate. Esc finishes."
            : "Click objects to link them. Yellow markers pick inactive objects in this workspace. Esc finishes.";

        private static void CommitPlaceTrigger(ManualRoomWorkspace ws, Vector2Int cell)
        {
            Undo.IncrementCurrentGroup();
            var trigger = ManualRoomTriggerBuilder.Place(ws, cell, placementAction);
            if (placementAction != RoomTriggerAction.CustomUnityEvent)
            {
                BeginTriggerLink(trigger);
                return;
            }
            Selection.activeGameObject = trigger.gameObject;
            Activate(ManualSceneTool.Select);
            SetFeedback("Trigger placed. Add callbacks in On Triggered in the Inspector or Gameplay tab.", MessageType.Info);
        }

        private static void CommitLinkTrigger(ManualRoomWorkspace ws, Vector2 cursor)
        {
            if (linkingTrigger == null) return;
            var picked = HandleUtility.PickGameObject(cursor, false);
            if (linkingTrigger.Settings.action == RoomTriggerAction.ActivateObjects)
            {
                LinkPickedObject(picked);
                return;
            }
            if (linkingTrigger.Settings.action != RoomTriggerAction.OpenDoors) return;

            if (TryPickDoor(ws, cursor, picked, out var slot))
            {
                Undo.IncrementCurrentGroup();
                bool linked = ManualRoomTriggerBuilder.LinkDoor(linkingTrigger, slot.room, slot.door);
                SetLinkFeedback(linked, slot.ToString());
                return;
            }

            var authoredDoor = ManualRoomTriggerBuilder.FindDoorComponent(picked);
            if (authoredDoor == null)
            {
                SetFeedback("Click an existing manual doorway or an object with a Room Event Door component.", MessageType.Info);
                return;
            }
            Undo.IncrementCurrentGroup();
            SetLinkFeedback(ManualRoomTriggerBuilder.LinkDoor(linkingTrigger, authoredDoor), authoredDoor.name);
        }

        private static bool TryPickDoor(ManualRoomWorkspace ws, Vector2 cursor, GameObject picked, out ManualDoorRef slot)
        {
            if (ManualRoomBuilder.TryFindPieceOwner(picked, out var owner, out var piece) && owner is ManualRoom room &&
                room.Workspace == ws && piece.kind == ManualPieceKind.Door && room.TryGetWallSlot(piece.cell, out var door))
            {
                slot = new ManualDoorRef(room, door);
                return slot.Exists;
            }
            slot = default;
            return ManualRoomGUI.TryGetCursorCell(ws, cursor, out var cell) && TryGetSlotAt(ws, cell, out slot) && slot.Exists;
        }

        private static void LinkPickedObject(GameObject picked)
        {
            if (picked == null || picked.GetComponent<ManualLayoutElement>() != null || picked.GetComponent<ManualRoomWorkspace>() != null)
            {
                SetFeedback("Click the scene object you want to activate.", MessageType.Info);
                return;
            }
            Undo.IncrementCurrentGroup();
            SetLinkFeedback(ManualRoomTriggerBuilder.LinkObject(linkingTrigger, picked), picked.name);
        }

        private static void SetLinkFeedback(bool linked, string label) => SetFeedback(linked
            ? $"Linked {label}. Pick another target or click Done."
            : $"{label} is already linked or cannot be a target for this trigger.", linked ? MessageType.Info : MessageType.Warning);

        private static void DrawTriggerPlacement(ManualRoomWorkspace ws, bool hasCell, Vector2Int cell)
        {
            if (!hasCell) return;
            var room = ws.FindRoomAt(cell);
            float y = room != null ? RoomY(ws, room) : 0f;
            ManualRoomGUI.DrawCell(ws, cell, y + 0.05f, GhostFill, TriggerColor);
            Label(ws.CellToLocal(cell) + Vector3.up * (y + 0.3f), "Place " + ObjectNames.NicifyVariableName(placementAction.ToString()));
        }

        private static void DrawDoorLinkPreview(ManualRoomWorkspace ws, bool hasCell, Vector2Int cell)
        {
            if (linkingTrigger == null || linkingTrigger.Settings.action != RoomTriggerAction.OpenDoors ||
                !hasCell || !TryGetSlotAt(ws, cell, out var slot) || !slot.Exists) return;
            float y = RoomY(ws, slot.room);
            ManualRoomGUI.DrawCell(ws, cell, y + 0.05f, GhostFill, TriggerColor);
            Label(ws.CellToLocal(cell) + Vector3.up * (y + 0.3f), "Link Door");
        }

        private static void DrawTriggerControls(ManualRoomWorkspace ws, Event e)
        {
            if (e.alt || Tools.viewToolActive) return;
            if (active == ManualSceneTool.LinkTrigger && linkingTrigger != null)
            {
                if (linkingTrigger.Settings.action == RoomTriggerAction.ActivateObjects)
                    DrawInactiveTargets(ws.transform, e.type);
                if (e.type == EventType.Repaint) DrawTriggerLinks(linkingTrigger);
            }
            else if (active == ManualSceneTool.Select &&
                     (e.type == EventType.Layout || e.type == EventType.Repaint || e.type == EventType.MouseDown || e.type == EventType.MouseUp))
            {
                foreach (var trigger in GetWorkspaceTriggers(ws))
                {
                    if (trigger == null || !trigger.isActiveAndEnabled) continue;
                    Vector3 point = trigger.transform.position + trigger.transform.up * 0.3f;
                    float size = HandleUtility.GetHandleSize(point) * 0.1f;
                    using (new Handles.DrawingScope(TriggerColor))
                    {
                        if (Handles.Button(point, Quaternion.identity, size, size, Handles.SphereHandleCap))
                        {
                            Selection.activeGameObject = trigger.gameObject;
                            SetFeedback("Trigger selected. Pick targets from Gameplay or its Inspector.", MessageType.Info);
                        }
                    }
                    if (e.type == EventType.Repaint && Selection.activeGameObject == trigger.gameObject) DrawTriggerLinks(trigger);
                }
            }
        }

        private static List<RoomTrigger> GetWorkspaceTriggers(ManualRoomWorkspace ws)
        {
            if (cachedTriggerWorkspace == ws) return workspaceTriggers;
            ws.GetComponentsInChildren(true, workspaceTriggers);
            cachedTriggerWorkspace = ws;
            return workspaceTriggers;
        }

        private static void DrawInactiveTargets(Transform parent, EventType type)
        {
            if (type != EventType.Layout && type != EventType.Repaint && type != EventType.MouseDown && type != EventType.MouseUp) return;
            foreach (Transform child in parent)
            {
                if (child.name == ManualLayoutElement.GeneratedRootName || child.GetComponent<ManualTriggerGate>() != null ||
                    child.GetComponent<RoomTrigger>() != null) continue;
                if (child.gameObject.activeSelf || child.GetComponent<ManualLayoutElement>() != null)
                {
                    DrawInactiveTargets(child, type);
                    continue;
                }
                var point = child.position;
                float size = HandleUtility.GetHandleSize(point) * 0.1f;
                using (new Handles.DrawingScope(PendingColor))
                {
                    if (Handles.Button(point, Quaternion.identity, size, size, Handles.SphereHandleCap)) LinkPickedObject(child.gameObject);
                    if (type == EventType.Repaint) Handles.Label(point + Vector3.up * size, child.name);
                }
            }
        }

        private static void DrawTriggerLinks(RoomTrigger trigger)
        {
            Vector3 from = trigger.transform.position + trigger.transform.up * 0.25f;
            using (new Handles.DrawingScope(TriggerColor))
            {
                if (trigger.Settings.action == RoomTriggerAction.OpenDoors)
                {
                    foreach (var door in trigger.Settings.doors ?? Array.Empty<RoomEventDoor>())
                        if (door != null) Handles.DrawDottedLine(from, door.transform.position, 4f);
                }
                else if (trigger.Settings.action == RoomTriggerAction.ActivateObjects)
                {
                    foreach (var target in trigger.Settings.objectsToActivate ?? Array.Empty<GameObject>())
                        if (target != null) Handles.DrawDottedLine(from, target.transform.position, 4f);
                }
            }
        }
    }
}
