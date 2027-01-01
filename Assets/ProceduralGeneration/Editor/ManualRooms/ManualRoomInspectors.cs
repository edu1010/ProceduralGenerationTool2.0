using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms.EditorTools
{
    /// <summary>Shared GUI helpers for manual room inspectors and the editor window.</summary>
    internal static class ManualRoomGUI
    {
        public static readonly Color RoomFill = new Color(0.2f, 0.6f, 1f, 0.08f);
        public static readonly Color RoomOutline = new Color(0.2f, 0.6f, 1f, 0.9f);
        public static readonly Color SelectedFill = new Color(1f, 0.75f, 0.2f, 0.12f);
        public static readonly Color SelectedOutline = new Color(1f, 0.75f, 0.2f, 1f);
        public static readonly Color DoorColor = new Color(0.3f, 1f, 0.4f, 1f);
        public static readonly Color WallSlotColor = new Color(1f, 1f, 1f, 0.6f);
        public static readonly Color CorridorColor = new Color(0.9f, 0.4f, 1f, 0.9f);

        private static int dragGroup = -1;

        /// <summary>Merges every change made during one handle drag into a single undo step.</summary>
        public static void BeginOrContinueDragUndo(string name)
        {
            if (dragGroup < 0)
            {
                Undo.IncrementCurrentGroup();
                dragGroup = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName(name);
            }
        }

        public static void EndDragUndoIfReleased()
        {
            if (dragGroup < 0) return;
            Undo.CollapseUndoOperations(dragGroup);
            if (Event.current.rawType == EventType.MouseUp || GUIUtility.hotControl == 0) dragGroup = -1;
        }

        public static Vector3[] CellRect(ManualRoomWorkspace ws, RectInt rect, float y)
        {
            Vector2 cs = ws.SafeCellSize;
            Vector3 min = ws.CellToLocal(rect.min) - new Vector3(cs.x, 0f, cs.y) * 0.5f;
            Vector3 max = ws.CellToLocal(rect.max - Vector2Int.one) + new Vector3(cs.x, 0f, cs.y) * 0.5f;
            min.y = max.y = y;
            return new[]
            {
                new Vector3(min.x, y, min.z), new Vector3(min.x, y, max.z),
                new Vector3(max.x, y, max.z), new Vector3(max.x, y, min.z),
            };
        }

        public static void DrawCell(ManualRoomWorkspace ws, Vector2Int cell, float y, Color fill, Color outline)
        {
            Handles.DrawSolidRectangleWithOutline(CellRect(ws, new RectInt(cell, Vector2Int.one), y), fill, outline);
        }

        /// <summary>Workspace cell under a Scene view GUI point, on the workspace plane at local height <paramref name="planeY"/>.</summary>
        public static bool TryGetCursorCell(ManualRoomWorkspace ws, Vector2 guiPoint, out Vector2Int cell, float planeY = 0f)
        {
            cell = default;
            if (ws == null) return false;
            var ray = HandleUtility.GUIPointToWorldRay(guiPoint);
            // Point and vector both include the workspace scale, so the intersection stays consistent.
            var o = ws.transform.InverseTransformPoint(ray.origin);
            var d = ws.transform.InverseTransformVector(ray.direction);
            if (Mathf.Abs(d.y) < 1e-6f) return false;
            float t = (planeY - o.y) / d.y;
            if (t < 0f) return false;
            cell = ws.LocalToCell(o + d * t);
            return true;
        }

        public static void DrawStatus(Object target)
        {
            var status = ManualRoomBuilder.GetStatus(target);
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.None);
        }

        public static bool MiniButton(string label, string tooltip = null, float width = 0f)
        {
            var content = new GUIContent(label, tooltip);
            return width > 0f ? GUILayout.Button(content, EditorStyles.miniButton, GUILayout.Width(width)) : GUILayout.Button(content, EditorStyles.miniButton);
        }

        /// <summary>Common action row for rooms and corridors.</summary>
        public static void DrawElementActions(ManualLayoutElement element)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Refresh", "Rebuild only pieces whose layout or prefab changed.")))
                    ManualRoomBuilder.Rebuild(element);
                if (GUILayout.Button(new GUIContent("Clear Generated", "Delete the generated pieces of this element. Authored children are kept.")))
                    ManualRoomBuilder.ClearGenerated(element);
                if (GUILayout.Button("Frame"))
                    ManualRoomBuilder.Frame(element.gameObject);
            }
            int count = element.Pieces.Count;
            EditorGUILayout.LabelField("Generated pieces", count.ToString(), EditorStyles.miniLabel);
        }
    }

    [UnityEditor.CustomEditor(typeof(ManualRoom))]
    [CanEditMultipleObjects]
    internal class ManualRoomInspector : Editor
    {
        private static bool sceneEditing = true;
        private static bool doorEditing = true;

        private SerializedProperty origin, size, doors, overrides, cellOverrides, variantSeed;

        private void OnEnable()
        {
            origin = serializedObject.FindProperty(nameof(ManualRoom.origin));
            size = serializedObject.FindProperty(nameof(ManualRoom.size));
            doors = serializedObject.FindProperty(nameof(ManualRoom.doors));
            overrides = serializedObject.FindProperty(nameof(ManualLayoutElement.overrides));
            cellOverrides = serializedObject.FindProperty(nameof(ManualLayoutElement.cellOverrides));
            variantSeed = serializedObject.FindProperty(nameof(ManualLayoutElement.variantSeed));
        }

        public override void OnInspectorGUI()
        {
            var room = (ManualRoom)target;
            if (room.Workspace == null)
            {
                EditorGUILayout.HelpBox("This room must be a child of a Manual Room Workspace to be built.", MessageType.Warning);
            }

            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.LabelField("Footprint", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(origin, new GUIContent("Origin (cell)", "Workspace cell of the south-west corner."));
            EditorGUILayout.PropertyField(size, new GUIContent("Size (cells)", "Width (X) and depth (Z), walls included. Minimum 3."));
            EditorGUILayout.PropertyField(doors, true);
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Prefabs", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(variantSeed);
            EditorGUILayout.PropertyField(overrides, new GUIContent("Room Overrides", "Empty slots use the workspace palette."), true);
            EditorGUILayout.PropertyField(cellOverrides, new GUIContent("Piece Swaps"), true);
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) ManualRoomBuilder.Rebuild((ManualRoom)t, false);
            }

            if (!serializedObject.isEditingMultipleObjects)
            {
                if (room.convertedFrom != null)
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.ObjectField("Converted From", room.convertedFrom, typeof(GameObject), true);
                foreach (var d in room.doors)
                    if (!room.IsDoorValid(d))
                    {
                        EditorGUILayout.HelpBox($"Door '{d}' does not fit the current size and is not built (offset must be 1..{room.SideLength(d.side) - 2}).", MessageType.Warning);
                        break;
                    }

                if (room.Workspace != null && !room.IsPlacementApplied())
                {
                    EditorGUILayout.HelpBox("The transform was moved off the room's grid cell.", MessageType.Info);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button("Use Transform Position"))
                        {
                            Undo.IncrementCurrentGroup();
                            Undo.RecordObject(room, "Snap Room Origin");
                            room.origin = room.Workspace.WorldToCell(room.transform.position);
                            ManualRoomBuilder.Rebuild(room, false);
                        }
                        if (GUILayout.Button("Snap Back To Origin"))
                            ManualRoomBuilder.Rebuild(room);
                    }
                }
            }

            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                sceneEditing = GUILayout.Toggle(sceneEditing, new GUIContent("Scene Handles", "Move / resize the room in the Scene view."), EditorStyles.miniButtonLeft);
                doorEditing = GUILayout.Toggle(doorEditing, new GUIContent("Door Buttons", "Click wall cells in the Scene view to add or remove doors."), EditorStyles.miniButtonRight);
            }
            ManualRoomSceneTools.DrawToolButtons(18f);
            if (ManualRoomSceneTools.SuppressElementHandles)
                EditorGUILayout.HelpBox("Room handles are hidden while the Place Room / Connect Doors tool is active. Switch to Select to edit this room in the Scene view.", MessageType.None);
            foreach (var t in targets) ManualRoomGUI.DrawElementActions((ManualRoom)t);
            if (GUILayout.Button("Open Manual Room Editor")) ManualRoomEditorWindow.Open();
            ManualRoomGUI.DrawStatus(room);
        }

        private void OnSceneGUI()
        {
            var room = (ManualRoom)target;
            var ws = room.Workspace;
            if (ws == null || !sceneEditing) return;

            using (new Handles.DrawingScope(ws.transform.localToWorldMatrix))
            {
                float y = ws.transform.InverseTransformPoint(room.transform.position).y + 0.02f;
                var rect = room.WorkspaceRect;
                Vector2 cs = ws.SafeCellSize;
                var corners = ManualRoomGUI.CellRect(ws, rect, y);
                Handles.DrawSolidRectangleWithOutline(corners, ManualRoomGUI.SelectedFill, ManualRoomGUI.SelectedOutline);

                Vector3 center = (corners[0] + corners[2]) * 0.5f;
                Handles.Label(center + Vector3.up * 0.2f, $"{room.name}  {room.Width}x{room.Depth}  @ {room.origin.x},{room.origin.y}", EditorStyles.whiteBoldLabel);
                // Placing / connecting owns the clicks: no move, resize or door handles competing with it.
                if (ManualRoomSceneTools.SuppressElementHandles) return;

                float handle = Mathf.Min(cs.x, cs.y) * 0.4f;

                // Move.
                EditorGUI.BeginChangeCheck();
                Handles.color = ManualRoomGUI.SelectedOutline;
                Vector3 moved = Handles.Slider2D(center, Vector3.up, Vector3.right, Vector3.forward, handle, Handles.RectangleHandleCap, Vector2.zero);
                if (EditorGUI.EndChangeCheck())
                {
                    var step = new Vector2Int(Mathf.RoundToInt((moved.x - center.x) / cs.x), Mathf.RoundToInt((moved.z - center.z) / cs.y));
                    if (step != Vector2Int.zero)
                    {
                        ManualRoomGUI.BeginOrContinueDragUndo("Move Manual Room");
                        Undo.RecordObject(room, "Move Manual Room");
                        room.origin += step;
                        ManualRoomBuilder.Rebuild(room, false);
                    }
                }

                // Resize from each side.
                ResizeHandle(room, ws, ManualRoomSide.East, (corners[2] + corners[3]) * 0.5f, Vector3.right, cs.x, handle);
                ResizeHandle(room, ws, ManualRoomSide.West, (corners[0] + corners[1]) * 0.5f, Vector3.left, cs.x, handle);
                ResizeHandle(room, ws, ManualRoomSide.North, (corners[1] + corners[2]) * 0.5f, Vector3.forward, cs.y, handle);
                ResizeHandle(room, ws, ManualRoomSide.South, (corners[0] + corners[3]) * 0.5f, Vector3.back, cs.y, handle);

                if (doorEditing) DoorButtons(room, ws, y, handle * 0.6f);
            }
            ManualRoomGUI.EndDragUndoIfReleased();
        }

        private static void ResizeHandle(ManualRoom room, ManualRoomWorkspace ws, ManualRoomSide side, Vector3 pos, Vector3 dir, float cell, float size)
        {
            EditorGUI.BeginChangeCheck();
            Handles.color = ManualRoomGUI.SelectedOutline;
            Vector3 result = Handles.Slider(pos, dir, size * 0.5f, Handles.CubeHandleCap, 0f);
            if (!EditorGUI.EndChangeCheck()) return;

            int step = Mathf.RoundToInt(Vector3.Dot(result - pos, dir) / cell);
            if (step == 0) return;

            bool alongX = side == ManualRoomSide.East || side == ManualRoomSide.West;
            int current = alongX ? room.Width : room.Depth;
            int target = Mathf.Max(ManualRoom.MinimumSize, current + step);
            int delta = target - current;
            if (delta == 0) return;

            ManualRoomGUI.BeginOrContinueDragUndo("Resize Manual Room");
            Undo.RecordObject(room, "Resize Manual Room");
            var s = new Vector2Int(room.Width, room.Depth);
            if (alongX) s.x = target; else s.y = target;
            if (side == ManualRoomSide.West) room.origin.x -= delta;
            if (side == ManualRoomSide.South) room.origin.y -= delta;
            // Keep doors on the moved west / south walls at the same world cell.
            if (side == ManualRoomSide.West || side == ManualRoomSide.South)
            {
                var perpendicular = side == ManualRoomSide.West
                    ? new[] { ManualRoomSide.South, ManualRoomSide.North }
                    : new[] { ManualRoomSide.West, ManualRoomSide.East };
                for (int i = 0; i < room.doors.Count; i++)
                {
                    var d = room.doors[i];
                    if (d.side == perpendicular[0] || d.side == perpendicular[1]) { d.offset += delta; room.doors[i] = d; }
                }
            }
            room.size = s;
            ManualRoomBuilder.Rebuild(room, false);
        }

        private static void DoorButtons(ManualRoom room, ManualRoomWorkspace ws, float y, float size)
        {
            for (int x = 0; x < room.Width; x++)
            {
                for (int z = 0; z < room.Depth; z++)
                {
                    var local = new Vector2Int(x, z);
                    if (!room.TryGetWallSlot(local, out var slot)) continue;
                    bool isDoor = room.doors.Contains(slot);
                    Vector3 p = ws.CellToLocal(room.origin + local);
                    p.y = y + 0.05f;
                    Handles.color = isDoor ? ManualRoomGUI.DoorColor : ManualRoomGUI.WallSlotColor;
                    var cap = isDoor ? (Handles.CapFunction)Handles.CubeHandleCap : Handles.SphereHandleCap;
                    if (Handles.Button(p, Quaternion.identity, size, size, cap))
                    {
                        // Single undo step; corridors referencing later door indices are kept pointing at the same doors.
                        ManualRoomBuilder.ToggleDoor(room, slot);
                        return;
                    }
                }
            }
        }

        [DrawGizmo(GizmoType.NonSelected | GizmoType.InSelectionHierarchy, typeof(ManualRoom))]
        private static void DrawRoomGizmo(ManualRoom room, GizmoType type)
        {
            var ws = room.Workspace;
            if (ws == null) return;
            Gizmos.matrix = ws.transform.localToWorldMatrix;
            float y = ws.transform.InverseTransformPoint(room.transform.position).y + 0.01f;
            var c = ManualRoomGUI.CellRect(ws, room.WorkspaceRect, y);
            Gizmos.color = ManualRoomGUI.RoomOutline;
            for (int i = 0; i < 4; i++) Gizmos.DrawLine(c[i], c[(i + 1) % 4]);
            Gizmos.color = ManualRoomGUI.DoorColor;
            Vector2 cs = ws.SafeCellSize;
            foreach (var d in room.ValidDoors())
            {
                var p = ws.CellToLocal(room.DoorWorkspaceCell(d));
                p.y = y;
                Gizmos.DrawWireCube(p, new Vector3(cs.x * 0.8f, 0.05f, cs.y * 0.8f));
            }
        }
    }

    [UnityEditor.CustomEditor(typeof(ManualCorridor))]
    internal class ManualCorridorInspector : Editor
    {
        private static bool paintCells;

        public override void OnInspectorGUI()
        {
            var corridor = (ManualCorridor)target;
            if (corridor.Workspace == null)
                EditorGUILayout.HelpBox("This corridor must be a child of a Manual Room Workspace to be built.", MessageType.Warning);

            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            DrawPropertiesExcluding(serializedObject, "m_Script");
            if (EditorGUI.EndChangeCheck())
            {
                serializedObject.ApplyModifiedProperties();
                ManualRoomBuilder.Rebuild(corridor, false);
            }

            if (corridor.HasRoute)
            {
                bool valid = corridor.IsCurrentRouteValid(out string reason);
                if (valid)
                    EditorGUILayout.HelpBox($"Auto routed ({corridor.cells.Count} cells, {ManualCorridorRouter.CountTurns(corridor.cells)} turns). The route is kept while it stays valid and searched again, around rooms, corridors and other doors, when the rooms change.", MessageType.None);
                else
                    EditorGUILayout.HelpBox($"The current cells are not a valid route: {reason}." +
                        (corridor.HasLastRoute && !corridor.LastRoute.Success ? "\nLast reroute failed: " + corridor.LastRoute.message : ""), MessageType.Warning);
                if (GUILayout.Button(new GUIContent("Reroute", "Search a new route now, even if the current one is valid. If no route is found the current cells are kept.")))
                {
                    var result = ManualRoomBuilder.RerouteCorridor(corridor);
                    if (!result.Success) EditorUtility.DisplayDialog("Reroute Corridor", result.message, "OK");
                    GUIUtility.ExitGUI();
                }
            }
            else if (corridor.roomA != null || corridor.roomB != null)
                EditorGUILayout.HelpBox("Route incomplete: assign both rooms and valid door indices, or clear them to edit cells by hand.", MessageType.Warning);

            EditorGUI.BeginChangeCheck();
            paintCells = GUILayout.Toggle(paintCells, new GUIContent("Paint Cells In Scene", "Click cells in the Scene view to add / remove corridor cells. Painting detaches auto routing."), "Button");
            if (EditorGUI.EndChangeCheck())
            {
                if (paintCells) ManualRoomSceneTools.Deactivate("Manual room tools off: painting corridor cells.");
                SceneView.RepaintAll();
            }

            ManualRoomGUI.DrawElementActions(corridor);
            if (GUILayout.Button("Open Manual Room Editor")) ManualRoomEditorWindow.Open();
            ManualRoomGUI.DrawStatus(corridor);
        }

        private void OnSceneGUI()
        {
            var corridor = (ManualCorridor)target;
            var ws = corridor.Workspace;
            if (ws == null) return;

            using (new Handles.DrawingScope(ws.transform.localToWorldMatrix))
            {
                var fill = new Color(ManualRoomGUI.CorridorColor.r, ManualRoomGUI.CorridorColor.g, ManualRoomGUI.CorridorColor.b, 0.15f);
                foreach (var cell in corridor.cells) ManualRoomGUI.DrawCell(ws, cell, 0.03f, fill, ManualRoomGUI.CorridorColor);

                // The manual room Scene tools own the clicks while active.
                if (!paintCells || ManualRoomSceneTools.Active != ManualSceneTool.None) return;
                int id = GUIUtility.GetControlID(FocusType.Passive);
                var e = Event.current;
                if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

                if (!ManualRoomGUI.TryGetCursorCell(ws, e.mousePosition, out var cellHit)) return;
                ManualRoomGUI.DrawCell(ws, cellHit, 0.04f, new Color(1f, 1f, 1f, 0.1f), Color.white);
                if (e.type == EventType.MouseMove) SceneView.RepaintAll();

                if (e.type == EventType.MouseDown && e.button == 0 && !e.alt && !Tools.viewToolActive && HandleUtility.nearestControl == id)
                {
                    Undo.IncrementCurrentGroup();
                    int group = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName("Paint Corridor Cell");
                    Undo.RecordObject(corridor, "Paint Corridor Cell");
                    corridor.roomA = null;
                    corridor.roomB = null;
                    if (!corridor.cells.Remove(cellHit)) corridor.cells.Add(cellHit);
                    ManualRoomBuilder.Rebuild(corridor, false);
                    Undo.CollapseUndoOperations(group);
                    e.Use();
                }
            }
        }

        [DrawGizmo(GizmoType.NonSelected | GizmoType.InSelectionHierarchy, typeof(ManualCorridor))]
        private static void DrawCorridorGizmo(ManualCorridor corridor, GizmoType type)
        {
            var ws = corridor.Workspace;
            if (ws == null || corridor.cells == null) return;
            Gizmos.matrix = ws.transform.localToWorldMatrix;
            Gizmos.color = ManualRoomGUI.CorridorColor;
            Vector2 cs = ws.SafeCellSize;
            foreach (var c in corridor.cells)
            {
                var p = ws.CellToLocal(c);
                p.y = 0.01f;
                Gizmos.DrawWireCube(p, new Vector3(cs.x * 0.6f, 0.02f, cs.y * 0.6f));
            }
        }
    }

    [UnityEditor.CustomEditor(typeof(ManualRoomWorkspace))]
    internal class ManualRoomWorkspaceInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var ws = (ManualRoomWorkspace)target;
            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            DrawPropertiesExcluding(serializedObject, "m_Script");
            if (EditorGUI.EndChangeCheck())
            {
                // Palette, cell size and seed changes are applied to the managed rooms right away (same undo step).
                serializedObject.ApplyModifiedProperties();
                ManualRoomBuilder.RebuildAll(ws, false);
            }

            var rooms = ws.GetRooms();
            var corridors = ws.GetCorridors();
            EditorGUILayout.LabelField("Contents", $"{rooms.Count} room(s), {corridors.Count} corridor(s)", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Open Manual Room Editor")) ManualRoomEditorWindow.Open();
                if (GUILayout.Button("Refresh All")) ManualRoomBuilder.RebuildAll(ws);
            }
            ManualRoomGUI.DrawStatus(ws);
        }
    }
}
