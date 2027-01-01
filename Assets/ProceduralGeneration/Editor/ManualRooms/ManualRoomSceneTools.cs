using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms.EditorTools
{
    internal enum ManualSceneTool
    {
        None = 0,
        /// <summary>Click rooms / corridors to select them; the selected room shows its move, resize and door handles.</summary>
        Select = 1,
        /// <summary>Click a grid cell to create a room there (ghost footprint preview, overlap check).</summary>
        PlaceRoom = 2,
        /// <summary>Click a door / wall cell on one room, then on another, to create a routed corridor.</summary>
        ConnectDoors = 3,
        PlaceTrigger = 4,
        LinkTrigger = 5,
    }

    /// <summary>
    /// Scene view tools of the Manual Room Editor. Only left clicks without Alt and without dragging are used; every other
    /// input (Alt orbit, right / middle mouse navigation, handles of the selected room) goes to Unity as usual.
    /// Esc cancels the current step, then leaves the tool. Picking one of Unity's own tools also leaves it.
    /// </summary>
    [InitializeOnLoad]
    internal static partial class ManualRoomSceneTools
    {
        private const string ToolKey = "ProceduralGeneration.ManualRooms.SceneTool";
        private const string SizeXKey = "ProceduralGeneration.ManualRooms.PlaceSizeX";
        private const string SizeYKey = "ProceduralGeneration.ManualRooms.PlaceSizeY";
        private const string DoorKey = "ProceduralGeneration.ManualRooms.PlaceDefaultDoor";
        private const string CenterKey = "ProceduralGeneration.ManualRooms.PlaceCentered";
        private const float ClickSlop = 6f;
        private const float PanelWidth = 380f;

        private static readonly int ToolHash = "ManualRoomSceneTool".GetHashCode();
        private static readonly int PanelHash = "ManualRoomScenePanel".GetHashCode();

        private static readonly Color GhostFill = new Color(0.3f, 1f, 0.45f, 0.12f);
        private static readonly Color GhostOutline = new Color(0.3f, 1f, 0.45f, 0.95f);
        private static readonly Color BlockedFill = new Color(1f, 0.25f, 0.2f, 0.15f);
        private static readonly Color BlockedOutline = new Color(1f, 0.3f, 0.25f, 1f);
        private static readonly Color HoverFill = new Color(1f, 1f, 1f, 0.08f);
        private static readonly Color HoverOutline = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color ClaimedColor = new Color(1f, 0.55f, 0.15f, 0.9f);
        private static readonly Color PendingColor = new Color(1f, 0.85f, 0.1f, 1f);
        private static readonly Color RouteColor = new Color(0.2f, 0.9f, 1f, 0.95f);

        private static ManualSceneTool active;
        private static Tool baselineTool = Tool.None;
        private static bool hidingTools, hiddenBefore;

        private static ManualRoomWorkspace workspace;
        private static double nextWorkspaceSearch;
        private static bool selectionInWorkspace;

        private static int pressControl;
        private static Vector2 pressPosition;
        private static Vector2Int pressCell;

        private static bool hasPendingDoor;
        private static ManualDoorRef pendingDoor;

        private static bool previewCached;
        private static ManualDoorRef previewFrom, previewTo;
        private static ManualRouteResult previewResult;

        private static string feedback;
        private static MessageType feedbackType;
        private static Rect panelRect;

        private static GUIStyle panelLabel, panelBold, feedbackStyle;

        /// <summary>Raised when the active tool, its options or its feedback change (used to repaint the editor window).</summary>
        public static event Action Changed;

        static ManualRoomSceneTools()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            Selection.selectionChanged += OnSelectionChanged;
            Undo.undoRedoPerformed += OnLayoutChanged;
            EditorApplication.hierarchyChanged += OnLayoutChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += RestoreUnityTools;

            var restored = (ManualSceneTool)SessionState.GetInt(ToolKey, 0);
            EditorApplication.delayCall += () =>
            {
                OnSelectionChanged();
                if (restored != ManualSceneTool.None && active == ManualSceneTool.None) Activate(restored, false);
            };
        }

        // ------------------------------------------------------------------ public API

        public static ManualSceneTool Active => active;

        /// <summary>While placing or connecting, room / corridor inspectors hide their own handles so clicks reach the tool.</summary>
        public static bool SuppressElementHandles => active != ManualSceneTool.None && active != ManualSceneTool.Select;

        public static string Feedback => feedback;
        public static MessageType FeedbackType => feedbackType;

        public static Vector2Int PlaceSize
        {
            get => new Vector2Int(Mathf.Max(ManualRoom.MinimumSize, EditorPrefs.GetInt(SizeXKey, 6)),
                                  Mathf.Max(ManualRoom.MinimumSize, EditorPrefs.GetInt(SizeYKey, 5)));
            set
            {
                var v = new Vector2Int(Mathf.Clamp(value.x, ManualRoom.MinimumSize, 512), Mathf.Clamp(value.y, ManualRoom.MinimumSize, 512));
                if (v == PlaceSize) return;
                EditorPrefs.SetInt(SizeXKey, v.x);
                EditorPrefs.SetInt(SizeYKey, v.y);
                NotifyChanged();
            }
        }

        /// <summary>Placed rooms get the same default east door as rooms added from the window.</summary>
        public static bool PlaceDefaultDoor
        {
            get => EditorPrefs.GetBool(DoorKey, true);
            set { if (value != PlaceDefaultDoor) { EditorPrefs.SetBool(DoorKey, value); NotifyChanged(); } }
        }

        /// <summary>True: the clicked cell is the room centre. False: it is the south-west corner (the room origin).</summary>
        public static bool PlaceCentered
        {
            get => EditorPrefs.GetBool(CenterKey, true);
            set { if (value != PlaceCentered) { EditorPrefs.SetBool(CenterKey, value); NotifyChanged(); } }
        }

        public static ManualRoomWorkspace Workspace
        {
            get
            {
                if ((workspace == null || EditorUtility.IsPersistent(workspace)) && EditorApplication.timeSinceStartup >= nextWorkspaceSearch)
                {
                    workspace = ManualRoomBuilder.FindWorkspace();
                    if (workspace == null) nextWorkspaceSearch = EditorApplication.timeSinceStartup + 0.5;
                }
                return workspace != null && !EditorUtility.IsPersistent(workspace) ? workspace : null;
            }
            set
            {
                if (value != null && EditorUtility.IsPersistent(value)) value = null;
                if (workspace == value) return;
                workspace = value;
                ResetInteraction();
                NotifyChanged();
            }
        }

        public static void Activate(ManualSceneTool tool) => Activate(tool, true);

        public static void Toggle(ManualSceneTool tool)
        {
            if (active == tool) Deactivate();
            else Activate(tool);
        }

        public static void Deactivate() => Deactivate(null);

        public static void Deactivate(string message)
        {
            if (active == ManualSceneTool.None) return;
            ResetInteraction();
            active = ManualSceneTool.None;
            SessionState.SetInt(ToolKey, 0);
            ApplyToolHiding();
            SetFeedback(message ?? "Manual room tools off.", MessageType.None);
        }

        /// <summary>Hint for a tool, shown in the Scene panel and the editor window.</summary>
        public static string Hint(ManualSceneTool tool)
        {
            switch (tool)
            {
                case ManualSceneTool.Select:
                    return "Click a room or corridor to select it; the selected room shows move / resize handles and door buttons. Shift+click selects the exact piece (swap it in the Palette tab). Esc exits.";
                case ManualSceneTool.PlaceRoom:
                    var s = PlaceSize;
                    return $"Click a grid cell to place a {s.x}x{s.y} room. Red ghost = overlap (Shift+click places anyway). Alt / right / middle mouse still navigate. Ctrl+Z undoes. Esc exits.";
                case ManualSceneTool.ConnectDoors:
                    return "Click a door or wall cell of one room, then of another. Wall cells become doors only when the corridor is created. Esc clears the first door, then exits.";
                case ManualSceneTool.PlaceTrigger:
                    return "Choose an action and click a cell to place a trigger. Esc exits.";
                case ManualSceneTool.LinkTrigger:
                    return TriggerLinkHint();
                default:
                    return "Pick a Scene tool to edit rooms, corridors or triggers.";
            }
        }

        /// <summary>Select / Place Room / Connect Doors toggle row (editor window and inspectors).</summary>
        public static void DrawToolButtons(float height = 24f)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                ToolToggle(ManualSceneTool.Select, "Select", "Select and edit rooms and corridors by clicking them in the Scene view.", EditorStyles.miniButtonLeft, height);
                ToolToggle(ManualSceneTool.PlaceRoom, "Place Room", "Click in the Scene view to place rooms on the grid.", EditorStyles.miniButtonMid, height);
                ToolToggle(ManualSceneTool.ConnectDoors, "Connect Doors", "Click two doors / wall cells in the Scene view to connect them with a corridor.", EditorStyles.miniButtonMid, height);
                ToolToggle(ManualSceneTool.PlaceTrigger, "Trigger", "Place a room trigger by clicking in the Scene view.", EditorStyles.miniButtonRight, height);
                using (new EditorGUI.DisabledScope(active == ManualSceneTool.None))
                    if (GUILayout.Button(new GUIContent("Off", "Leave the manual room Scene tools (Esc in the Scene view)."), EditorStyles.miniButton, GUILayout.Width(36), GUILayout.Height(height)))
                    {
                        Deactivate();
                        GUIUtility.ExitGUI();
                    }
            }
        }

        [Shortcut("Procedural Generation/Manual Rooms/Select Tool")]
        private static void SelectShortcut() => Toggle(ManualSceneTool.Select);

        [Shortcut("Procedural Generation/Manual Rooms/Place Room Tool")]
        private static void PlaceShortcut() => Toggle(ManualSceneTool.PlaceRoom);

        [Shortcut("Procedural Generation/Manual Rooms/Connect Doors Tool")]
        private static void ConnectShortcut() => Toggle(ManualSceneTool.ConnectDoors);

        // ------------------------------------------------------------------ state

        private static void Activate(ManualSceneTool tool, bool announce)
        {
            if (tool == ManualSceneTool.None)
            {
                Deactivate();
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                SetFeedback("The manual room Scene tools only work in Edit mode.", MessageType.Warning);
                return;
            }
            bool changed = tool != active;
            ResetInteraction();
            active = tool;
            SessionState.SetInt(ToolKey, tool == ManualSceneTool.LinkTrigger ? 0 : (int)tool);
            if (!Tools.viewToolActive) baselineTool = Tools.current;
            ApplyToolHiding();
            if (announce || changed) SetFeedback(Hint(tool), MessageType.Info);
            else NotifyChanged();
        }

        private static void ApplyToolHiding()
        {
            bool want = SuppressElementHandles;
            if (want && !hidingTools)
            {
                hiddenBefore = Tools.hidden;
                Tools.hidden = true; // no transform gizmo on top of the ghost / door picks
                hidingTools = true;
            }
            else if (!want && hidingTools)
            {
                Tools.hidden = hiddenBefore;
                hidingTools = false;
            }
        }

        private static void RestoreUnityTools()
        {
            if (!hidingTools) return;
            Tools.hidden = hiddenBefore;
            hidingTools = false;
        }

        private static void ResetInteraction()
        {
            if (pressControl != 0 && GUIUtility.hotControl == pressControl) GUIUtility.hotControl = 0;
            pressControl = 0;
            hasPendingDoor = false;
            previewCached = false;
            linkingTrigger = null;
        }

        private static void SetFeedback(string message, MessageType type)
        {
            feedback = message;
            feedbackType = type;
            NotifyChanged();
        }

        private static void NotifyChanged()
        {
            Changed?.Invoke();
            SceneView.RepaintAll();
        }

        private static void OnSelectionChanged()
        {
            var go = Selection.activeGameObject;
            ManualRoomWorkspace ws = null;
            if (go != null && !EditorUtility.IsPersistent(go)) ws = go.GetComponentInParent<ManualRoomWorkspace>(true);
            bool was = selectionInWorkspace;
            selectionInWorkspace = ws != null;
            if (ws != null && ws != workspace)
            {
                workspace = ws;
                ResetInteraction();
            }
            if (was != selectionInWorkspace) SceneView.RepaintAll();
        }

        private static void OnLayoutChanged()
        {
            cachedTriggerWorkspace = null;
            previewCached = false;
            if (hasPendingDoor && (pendingDoor.room == null || !pendingDoor.IsValid)) hasPendingDoor = false;
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) Deactivate("Manual room tools off (entering Play mode).");
        }

        // ------------------------------------------------------------------ scene GUI

        private static void OnSceneGUI(SceneView view)
        {
            if (active == ManualSceneTool.None && !selectionInWorkspace) return;
            var e = Event.current;
            int toolId = GUIUtility.GetControlID(ToolHash, FocusType.Passive);
            int panelId = GUIUtility.GetControlID(PanelHash, FocusType.Passive);

            if (active != ManualSceneTool.None)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode)
                    Deactivate("Manual room tools off (Play mode).");
                else if (!Tools.viewToolActive && Tools.current != baselineTool)
                    Deactivate($"Manual room tools off: Unity's {Tools.current} tool was selected.");
            }

            var ws = Workspace;
            if (active == ManualSceneTool.LinkTrigger && (linkingTrigger == null || linkingTrigger.Settings.action == RoomTriggerAction.CustomUnityEvent))
                Deactivate("Select a room trigger to link its targets.");
            if (ws != null && !EditorApplication.isPlayingOrWillChangePlaymode && !panelRect.Contains(e.mousePosition))
                DrawTriggerControls(ws, e);
            if (active != ManualSceneTool.None)
            {
                if (ws != null) HandleTool(view, ws, toolId, e);
                else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && !EditorGUIUtility.editingTextField)
                {
                    Deactivate("Manual room tools off (Esc).");
                    e.Use();
                }
            }
            DrawPanel(view, ws, panelId, e);
        }

        private static void HandleTool(SceneView view, ManualRoomWorkspace ws, int id, Event e)
        {
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && !EditorGUIUtility.editingTextField)
            {
                OnEscape();
                e.Use();
                return;
            }
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);

            bool hasCell = ManualRoomGUI.TryGetCursorCell(ws, e.mousePosition, out var cell);
            switch (e.type)
            {
                case EventType.MouseMove:
                    view.Repaint();
                    break;

                case EventType.MouseDown:
                    // Only plain left clicks that no handle / panel wants. Alt = orbit, right / middle = navigation.
                    if (e.button != 0 || e.alt || Tools.viewToolActive) break;
                    if (panelRect.Contains(e.mousePosition) || HandleUtility.nearestControl != id || (!hasCell && active != ManualSceneTool.LinkTrigger)) break;
                    GUIUtility.hotControl = id;
                    pressControl = id;
                    pressPosition = e.mousePosition;
                    pressCell = cell;
                    e.Use();
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != id) break;
                    e.Use();
                    view.Repaint();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != id) break;
                    GUIUtility.hotControl = 0;
                    bool wasPressed = pressControl == id;
                    pressControl = 0;
                    e.Use();
                    if (!wasPressed) break;
                    if (e.button == 0 && !e.alt && (e.mousePosition - pressPosition).sqrMagnitude <= ClickSlop * ClickSlop)
                        Commit(ws, pressCell, e);
                    else
                        SetFeedback("Ignored: the mouse moved while pressed. Click without dragging.", MessageType.None);
                    break;

                case EventType.Repaint:
                    DrawPreview(ws, hasCell, pressControl != 0 ? pressCell : cell, e);
                    break;
            }
        }

        private static void OnEscape()
        {
            if (pressControl != 0)
            {
                ResetPress();
                SetFeedback("Click cancelled.", MessageType.None);
            }
            else if (active == ManualSceneTool.ConnectDoors && hasPendingDoor)
            {
                hasPendingDoor = false;
                previewCached = false;
                SetFeedback("First door cleared. " + Hint(ManualSceneTool.ConnectDoors), MessageType.Info);
            }
            else
            {
                Deactivate("Manual room tools off (Esc).");
            }
        }

        private static void ResetPress()
        {
            if (pressControl != 0 && GUIUtility.hotControl == pressControl) GUIUtility.hotControl = 0;
            pressControl = 0;
        }

        // ------------------------------------------------------------------ commits

        private static void Commit(ManualRoomWorkspace ws, Vector2Int cell, Event e)
        {
            if (ws == null || EditorUtility.IsPersistent(ws)) return;
            switch (active)
            {
                case ManualSceneTool.Select: CommitSelect(ws, cell, e); break;
                case ManualSceneTool.PlaceRoom: CommitPlace(ws, cell, e.shift); break;
                case ManualSceneTool.ConnectDoors: CommitConnect(ws, cell); break;
                case ManualSceneTool.PlaceTrigger: CommitPlaceTrigger(ws, cell); break;
                case ManualSceneTool.LinkTrigger: CommitLinkTrigger(ws, e.mousePosition); break;
            }
        }

        private static void CommitSelect(ManualRoomWorkspace ws, Vector2Int cell, Event e)
        {
            var picked = HandleUtility.PickGameObject(e.mousePosition, false);
            if (e.shift && picked != null)
            {
                Selection.activeGameObject = picked;
                SetFeedback(ManualRoomBuilder.TryFindPieceOwner(picked, out var owner, out var rec)
                    ? $"Selected piece {rec.kind} {rec.cell.x},{rec.cell.y} of '{owner.name}'. Swap it in the Palette tab."
                    : $"Selected '{picked.name}'.", MessageType.None);
                return;
            }

            ManualLayoutElement element = ws.FindCorridorAt(cell);
            if (element == null) element = ws.FindRoomAt(cell);

            if (element != null && picked != null && picked != element.gameObject && picked.transform.IsChildOf(element.transform) &&
                !ManualRoomBuilder.TryFindPieceOwner(picked, out _, out _) &&
                (element.GeneratedRoot == null || picked.transform != element.GeneratedRoot))
            {
                // Authored content inside a room (props, lights...) stays directly selectable.
                Selection.activeGameObject = picked;
                SetFeedback($"Selected '{picked.name}' (authored object in '{element.name}').", MessageType.None);
                return;
            }
            if (element != null)
            {
                Selection.activeGameObject = element.gameObject;
                SetFeedback(element is ManualRoom r
                    ? $"Selected '{r.name}' ({r.Width}x{r.Depth} @ {r.origin.x},{r.origin.y}). Drag its handles to move / resize, click wall spheres to toggle doors."
                    : $"Selected corridor '{element.name}'.", MessageType.None);
                return;
            }
            if (picked != null && picked.GetComponentInParent<ManualRoomWorkspace>(true) == null)
            {
                Selection.activeGameObject = picked;
                SetFeedback($"Selected '{picked.name}'.", MessageType.None);
                return;
            }
            Selection.activeGameObject = ws.gameObject;
            SetFeedback($"No room or corridor at cell {cell.x},{cell.y}; selected the workspace.", MessageType.None);
        }

        private static RectInt GhostRect(Vector2Int cell)
        {
            var size = PlaceSize;
            var origin = PlaceCentered ? cell - new Vector2Int((size.x - 1) / 2, (size.y - 1) / 2) : cell;
            return new RectInt(origin, size);
        }

        /// <summary>First room or corridor cell that the rect would cover, if any.</summary>
        private static bool FindPlacementConflict(ManualRoomWorkspace ws, RectInt rect, out string conflict)
        {
            foreach (var room in ws.GetRooms())
            {
                if (room == null || !room.isActiveAndEnabled || !room.WorkspaceRect.Overlaps(rect)) continue;
                conflict = $"Overlaps room '{room.name}'.";
                return true;
            }
            foreach (var c in ws.GetCorridors())
            {
                if (c == null || !c.isActiveAndEnabled || c.cells == null) continue;
                foreach (var cell in c.cells)
                {
                    if (!rect.Contains(cell)) continue;
                    conflict = $"Covers corridor '{c.name}' at {cell.x},{cell.y}.";
                    return true;
                }
            }
            conflict = null;
            return false;
        }

        private static void CommitPlace(ManualRoomWorkspace ws, Vector2Int cell, bool force)
        {
            var rect = GhostRect(cell);
            if (FindPlacementConflict(ws, rect, out string conflict) && !force)
            {
                SetFeedback($"Not placed: {conflict} Pick a free spot, or Shift+click to place anyway.", MessageType.Warning);
                return;
            }
            var room = ManualRoomBuilder.CreateRoom(ws, rect.position, rect.size, PlaceDefaultDoor);
            if (room == null)
            {
                SetFeedback("The room could not be created.", MessageType.Error);
                return;
            }
            SetFeedback($"Placed '{room.name}' ({room.Width}x{room.Depth} @ {room.origin.x},{room.origin.y}). Ctrl+Z undoes. Click again to place another.",
                        conflict != null ? MessageType.Warning : MessageType.Info);
        }

        private static bool TryGetSlotAt(ManualRoomWorkspace ws, Vector2Int cell, out ManualDoorRef slot)
        {
            slot = default;
            var room = ws.FindRoomAt(cell);
            if (room == null || !room.TryGetWallSlotAt(cell, out var door) || !room.IsDoorValid(door)) return false;
            slot = new ManualDoorRef(room, door);
            return true;
        }

        private static void CommitConnect(ManualRoomWorkspace ws, Vector2Int cell)
        {
            if (!TryGetSlotAt(ws, cell, out var slot))
            {
                SetFeedback(ws.FindRoomAt(cell) != null
                    ? "Click a wall cell of the room: corners and floor cells cannot hold doors."
                    : "Click a door or wall cell of a room.", MessageType.Warning);
                return;
            }

            if (!hasPendingDoor || slot.room == pendingDoor.room)
            {
                if (hasPendingDoor && slot.Equals(pendingDoor))
                {
                    hasPendingDoor = false;
                    previewCached = false;
                    SetFeedback("First door cleared.", MessageType.None);
                    return;
                }
                var claim = ws.FindCorridorUsingDoor(slot.room, slot.door);
                if (claim != null)
                {
                    SetFeedback($"Door {slot} is already used by corridor '{claim.name}'. Pick another door.", MessageType.Warning);
                    return;
                }
                pendingDoor = slot;
                hasPendingDoor = true;
                previewCached = false;
                SetFeedback($"First door: {slot}{(slot.Exists ? "" : " (new)")}. Now click a door or wall cell of another room. Esc clears.", MessageType.Info);
                return;
            }

            var corridor = ManualRoomBuilder.ConnectDoors(ws, pendingDoor, slot, out var result);
            if (corridor == null)
            {
                SetFeedback("Not connected: " + result.message, MessageType.Warning);
                return;
            }
            hasPendingDoor = false;
            previewCached = false;
            SetFeedback($"Created '{corridor.name}' ({result.CellCount} cells, {result.Turns} turns). Ctrl+Z undoes. Pick the next first door.", MessageType.Info);
        }

        // ------------------------------------------------------------------ preview drawing

        private static void DrawPreview(ManualRoomWorkspace ws, bool hasCell, Vector2Int cell, Event e)
        {
            using (new Handles.DrawingScope(ws.transform.localToWorldMatrix))
            {
                switch (active)
                {
                    case ManualSceneTool.Select: DrawSelectPreview(ws, hasCell, cell); break;
                    case ManualSceneTool.PlaceRoom: DrawPlacePreview(ws, hasCell, cell, e.shift); break;
                    case ManualSceneTool.ConnectDoors: DrawConnectPreview(ws, hasCell, cell); break;
                    case ManualSceneTool.PlaceTrigger: DrawTriggerPlacement(ws, hasCell, cell); break;
                    case ManualSceneTool.LinkTrigger: DrawDoorLinkPreview(ws, hasCell, cell); break;
                }
            }
        }

        private static float RoomY(ManualRoomWorkspace ws, ManualRoom room) =>
            ws.transform.InverseTransformPoint(room.transform.position).y;

        private static void DrawSelectPreview(ManualRoomWorkspace ws, bool hasCell, Vector2Int cell)
        {
            if (!hasCell) return;
            var corridor = ws.FindCorridorAt(cell);
            if (corridor != null)
            {
                foreach (var c in corridor.cells) ManualRoomGUI.DrawCell(ws, c, 0.05f, HoverFill, HoverOutline);
                Label(ws.CellToLocal(cell) + Vector3.up * 0.3f, corridor.name);
                return;
            }
            var room = ws.FindRoomAt(cell);
            if (room != null)
            {
                float y = RoomY(ws, room) + 0.05f;
                var c = ManualRoomGUI.CellRect(ws, room.WorkspaceRect, y);
                Handles.DrawSolidRectangleWithOutline(c, HoverFill, HoverOutline);
                Label((c[0] + c[2]) * 0.5f + Vector3.up * 0.3f, $"{room.name}  {room.Width}x{room.Depth}");
                return;
            }
            ManualRoomGUI.DrawCell(ws, cell, 0.05f, Color.clear, new Color(1f, 1f, 1f, 0.4f));
        }

        private static void DrawPlacePreview(ManualRoomWorkspace ws, bool hasCell, Vector2Int cell, bool force)
        {
            if (!hasCell) return;
            var rect = GhostRect(cell);
            bool blocked = FindPlacementConflict(ws, rect, out string conflict);
            Color fill = blocked ? BlockedFill : GhostFill;
            Color outline = blocked ? BlockedOutline : GhostOutline;
            const float y = 0.05f;

            Handles.DrawSolidRectangleWithOutline(ManualRoomGUI.CellRect(ws, rect, y), fill, outline);
            if (rect.width > 2 && rect.height > 2)
            {
                // Inner edge of the wall ring, so the ghost reads as walls + floor.
                var inner = new RectInt(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2);
                Handles.DrawSolidRectangleWithOutline(ManualRoomGUI.CellRect(ws, inner, y + 0.005f), Color.clear,
                                                      new Color(outline.r, outline.g, outline.b, 0.45f));
            }
            if (PlaceDefaultDoor)
            {
                var door = rect.position + new Vector2Int(rect.width - 1, rect.height / 2);
                ManualRoomGUI.DrawCell(ws, door, y + 0.01f, new Color(ManualRoomGUI.DoorColor.r, ManualRoomGUI.DoorColor.g, ManualRoomGUI.DoorColor.b, 0.35f), ManualRoomGUI.DoorColor);
            }
            ManualRoomGUI.DrawCell(ws, cell, y + 0.015f, Color.clear, Color.white);

            var corners = ManualRoomGUI.CellRect(ws, rect, y);
            string text = $"{rect.width}x{rect.height} @ {rect.x},{rect.y}";
            text += blocked ? (force ? $"\n{conflict} Release Shift to cancel." : $"\n{conflict}") : "\nClick to place";
            Label((corners[0] + corners[2]) * 0.5f + Vector3.up * 0.3f, text);
        }

        private static void DrawConnectPreview(ManualRoomWorkspace ws, bool hasCell, Vector2Int cell)
        {
            // Door markers: free doors green, doors already used by a corridor orange.
            var usedDoors = new HashSet<(ManualRoom, ManualRoomDoor)>();
            var corridorCells = new HashSet<Vector2Int>();
            foreach (var c in ws.GetCorridors())
            {
                if (c == null || !c.isActiveAndEnabled) continue;
                if (c.cells != null) corridorCells.UnionWith(c.cells);
                if (ManualCorridor.TryGetDoor(c.roomA, c.doorA, out var da)) usedDoors.Add((c.roomA, da));
                if (ManualCorridor.TryGetDoor(c.roomB, c.doorB, out var db)) usedDoors.Add((c.roomB, db));
            }
            var doorColor = ManualRoomGUI.DoorColor;
            foreach (var room in ws.GetRooms())
            {
                if (room == null || !room.isActiveAndEnabled) continue;
                float y = RoomY(ws, room) + 0.06f;
                foreach (var d in room.ValidDoors())
                {
                    bool used = usedDoors.Contains((room, d)) || corridorCells.Contains(room.DoorOutsideCell(d));
                    var col = used ? ClaimedColor : doorColor;
                    ManualRoomGUI.DrawCell(ws, room.DoorWorkspaceCell(d), y, new Color(col.r, col.g, col.b, 0.25f), col);
                }
            }

            if (hasPendingDoor && pendingDoor.IsValid)
            {
                float y = RoomY(ws, pendingDoor.room) + 0.08f;
                ManualRoomGUI.DrawCell(ws, pendingDoor.room.DoorWorkspaceCell(pendingDoor.door), y, new Color(1f, 0.85f, 0.1f, 0.4f), PendingColor);
                ManualRoomGUI.DrawCell(ws, pendingDoor.room.DoorOutsideCell(pendingDoor.door), y, Color.clear, PendingColor);
            }

            if (!hasCell) return;
            var pos = ws.CellToLocal(cell) + Vector3.up * 0.35f;
            if (!TryGetSlotAt(ws, cell, out var slot))
            {
                ManualRoomGUI.DrawCell(ws, cell, 0.05f, Color.clear, new Color(1f, 1f, 1f, 0.35f));
                Label(pos, hasPendingDoor ? "Click a door or wall cell of another room" : "Click a door or wall cell of a room");
                return;
            }

            float sy = RoomY(ws, slot.room) + 0.1f;
            if (!hasPendingDoor || slot.room == pendingDoor.room)
            {
                var claim = ws.FindCorridorUsingDoor(slot.room, slot.door);
                ManualRoomGUI.DrawCell(ws, cell, sy, HoverFill, claim != null ? BlockedOutline : HoverOutline);
                Label(pos, claim != null ? $"Used by '{claim.name}'"
                                         : (slot.Exists ? $"Door {slot.door}: start here" : $"Wall {slot.door}: new door, start here"));
                return;
            }

            var result = GetPreview(ws, pendingDoor, slot);
            if (result.Success)
            {
                var fill = new Color(RouteColor.r, RouteColor.g, RouteColor.b, 0.2f);
                foreach (var c in result.cells) ManualRoomGUI.DrawCell(ws, c, 0.07f, fill, RouteColor);
                ManualRoomGUI.DrawCell(ws, cell, sy, HoverFill, RouteColor);
                Label(pos, $"{result.CellCount} cells, {result.Turns} turns" + (slot.Exists ? "" : " (new door)") + "\nClick to connect");
            }
            else
            {
                ManualRoomGUI.DrawCell(ws, cell, sy, BlockedFill, BlockedOutline);
                Label(pos, "Cannot connect:\n" + result.message);
            }
        }

        private static ManualRouteResult GetPreview(ManualRoomWorkspace ws, ManualDoorRef from, ManualDoorRef to)
        {
            if (!previewCached || !previewFrom.Equals(from) || !previewTo.Equals(to))
            {
                previewFrom = from;
                previewTo = to;
                previewResult = ManualCorridorRouter.PlanConnection(ws, from, to);
                previewCached = true;
            }
            return previewResult;
        }

        private static void Label(Vector3 localPosition, string text)
        {
            EnsureStyles();
            Handles.Label(localPosition, text, panelBold);
        }

        // ------------------------------------------------------------------ panel

        private static void EnsureStyles()
        {
            if (panelLabel != null) return;
            var text = new Color(0.92f, 0.92f, 0.92f);
            panelLabel = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = text } };
            panelBold = new GUIStyle(EditorStyles.boldLabel) { normal = { textColor = text } };
            feedbackStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { normal = { textColor = text } };
        }

        private static void DrawPanel(SceneView view, ManualRoomWorkspace ws, int panelId, Event e)
        {
            EnsureStyles();
            string text = !string.IsNullOrEmpty(feedback) ? feedback : Hint(active);
            float innerWidth = PanelWidth - 12f;
            float textHeight = feedbackStyle.CalcHeight(new GUIContent(text), innerWidth) + 2f;
            bool optionsRow = ws == null || active != ManualSceneTool.None;
            float height = 6f + 22f + (optionsRow ? 22f : 0f) + textHeight + 6f;
            float viewHeight = view.camera != null ? view.camera.pixelRect.height / EditorGUIUtility.pixelsPerPoint : view.position.height;
            var rect = new Rect(8f, Mathf.Max(8f, viewHeight - height - 8f), PanelWidth, height);
            panelRect = rect;

            // The panel swallows clicks so they never select or place anything behind it.
            if (e.type == EventType.Layout && rect.Contains(e.mousePosition)) HandleUtility.AddControl(panelId, 0f);

            Handles.BeginGUI();
            if (e.type == EventType.Repaint) EditorGUI.DrawRect(rect, new Color(0.13f, 0.13f, 0.13f, 0.9f));
            GUILayout.BeginArea(new Rect(rect.x + 6f, rect.y + 6f, innerWidth, rect.height - 12f));

            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("Manual Rooms", panelBold, GUILayout.Width(86));
                ToolToggle(ManualSceneTool.Select, "Select", "Select and edit rooms and corridors.", EditorStyles.miniButtonLeft, 18f);
                ToolToggle(ManualSceneTool.PlaceRoom, "Place Room", "Click grid cells to place rooms.", EditorStyles.miniButtonMid, 18f);
                ToolToggle(ManualSceneTool.ConnectDoors, "Connect", "Click two doors / wall cells to connect them.", EditorStyles.miniButtonMid, 18f);
                ToolToggle(ManualSceneTool.PlaceTrigger, "Trigger", "Place a trigger by clicking a workspace cell.", EditorStyles.miniButtonRight, 18f);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(active == ManualSceneTool.None))
                    if (GUILayout.Button(new GUIContent("Off", "Leave the tool (Esc)."), EditorStyles.miniButton, GUILayout.Width(34)))
                    {
                        Deactivate();
                        GUIUtility.ExitGUI();
                    }
            }

            if (ws == null) DrawNoWorkspaceRow();
            else if (active == ManualSceneTool.PlaceRoom) DrawPlaceOptions();
            else if (active == ManualSceneTool.ConnectDoors) DrawConnectOptions();
            else if (active == ManualSceneTool.Select) DrawSelectOptions(ws);
            else if (active == ManualSceneTool.PlaceTrigger) DrawTriggerAction();
            else if (active == ManualSceneTool.LinkTrigger) DrawTriggerLinkOptions();

            var previous = feedbackStyle.normal.textColor;
            if (!string.IsNullOrEmpty(feedback))
                feedbackStyle.normal.textColor = feedbackType == MessageType.Error ? new Color(1f, 0.45f, 0.4f)
                    : feedbackType == MessageType.Warning ? new Color(1f, 0.8f, 0.35f) : previous;
            GUILayout.Label(text, feedbackStyle);
            feedbackStyle.normal.textColor = previous;

            GUILayout.EndArea();
            Handles.EndGUI();

            if ((e.type == EventType.MouseDown || e.type == EventType.MouseUp) && rect.Contains(e.mousePosition) && e.button == 0)
                e.Use();
        }

        private static void ToolToggle(ManualSceneTool tool, string label, string tooltip, GUIStyle style, float height)
        {
            bool on = active == tool;
            bool now = GUILayout.Toggle(on, new GUIContent(label, tooltip), style, GUILayout.Height(height));
            if (now == on) return;
            if (now) Activate(tool);
            else Deactivate();
            GUIUtility.ExitGUI();
        }

        private static void DrawNoWorkspaceRow()
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label("No Manual Room Workspace in the open scenes.", panelLabel);
                if (GUILayout.Button("Create Workspace", EditorStyles.miniButton, GUILayout.Width(110)))
                {
                    var ws = ManualRoomBuilder.CreateWorkspace();
                    Selection.activeGameObject = ws.gameObject;
                    Workspace = ws;
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static void DrawPlaceOptions()
        {
            using (new GUILayout.HorizontalScope())
            {
                var size = PlaceSize;
                GUILayout.Label("Size", panelLabel, GUILayout.Width(28));
                int w = EditorGUILayout.DelayedIntField(size.x, GUILayout.Width(36));
                GUILayout.Label("x", panelLabel, GUILayout.Width(10));
                int d = EditorGUILayout.DelayedIntField(size.y, GUILayout.Width(36));
                if (GUILayout.Button(new GUIContent("Swap", "Swap width and depth."), EditorStyles.miniButton, GUILayout.Width(42)))
                {
                    int t = w; w = d; d = t;
                }
                PlaceSize = new Vector2Int(w, d);
                GUILayout.Space(6);
                PlaceDefaultDoor = GUILayout.Toggle(PlaceDefaultDoor, new GUIContent("East door", "Add the default door on the east wall."), EditorStyles.miniButtonLeft);
                PlaceCentered = GUILayout.Toggle(PlaceCentered, new GUIContent("Centered", "On: the clicked cell is the room centre. Off: it is the south-west corner."), EditorStyles.miniButtonRight);
            }
        }

        private static void DrawConnectOptions()
        {
            using (new GUILayout.HorizontalScope())
            {
                if (hasPendingDoor && pendingDoor.IsValid)
                {
                    GUILayout.Label($"From {pendingDoor}{(pendingDoor.Exists ? "" : " (new door)")}", panelLabel);
                    if (GUILayout.Button(new GUIContent("Clear", "Forget the first door (Esc)."), EditorStyles.miniButton, GUILayout.Width(44)))
                    {
                        hasPendingDoor = false;
                        previewCached = false;
                        SetFeedback("First door cleared.", MessageType.None);
                    }
                }
                else
                {
                    GUILayout.Label("Step 1: pick the first door or wall cell.", panelLabel);
                }
            }
        }

        private static void DrawSelectOptions(ManualRoomWorkspace ws)
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label($"Workspace '{ws.name}': {ws.GetRooms().Count} room(s), {ws.GetCorridors().Count} corridor(s)", panelLabel);
                if (GUILayout.Button("Editor", EditorStyles.miniButton, GUILayout.Width(48)))
                {
                    ManualRoomEditorWindow.Open();
                    GUIUtility.ExitGUI();
                }
            }
        }
    }
}
