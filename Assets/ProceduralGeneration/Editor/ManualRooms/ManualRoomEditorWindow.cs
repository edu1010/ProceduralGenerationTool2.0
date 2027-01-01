using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using ProceduralGenerationTool.EditorTools;

namespace ProceduralGenerationTool.ManualRooms.EditorTools
{
    /// <summary>
    /// Manual Room Editor: create / select / edit managed rooms and corridors, inspect and swap the floor,
    /// wall, corner, door and corridor prefabs, refresh existing layouts and convert legacy generator output.
    /// </summary>
    internal class ManualRoomEditorWindow : EditorWindow
    {
        public const string MenuPath = "Tools/Procedural Generation/Manual Room Editor";

        private static readonly string[] Tabs = { "Rooms", "Palette", "Legacy", "Gameplay" };
        private static readonly ManualPieceKind[] Kinds =
        {
            ManualPieceKind.Floor, ManualPieceKind.Wall, ManualPieceKind.Corner,
            ManualPieceKind.Door, ManualPieceKind.Corridor, ManualPieceKind.CorridorCorner,
        };

        [SerializeField] private ManualRoomWorkspace workspace;
        [SerializeField] private int tab;
        [SerializeField] private Vector2 scroll;
        [SerializeField] private bool autoOrigin = true;
        [SerializeField] private Vector2Int newRoomOrigin;
        [SerializeField] private int connectA, connectB, connectDoorA, connectDoorB = 0;
        [SerializeField] private bool deactivateLegacy = true;
        [SerializeField] private bool showPaletteArrays;

        private Editor elementEditor;
        private SerializedObject paletteObject;

        [MenuItem(MenuPath, priority = 2)]
        public static void Open()
        {
            var w = GetWindow<ManualRoomEditorWindow>();
            w.titleContent = new GUIContent("Manual Rooms");
            w.minSize = new Vector2(340, 300);
            w.Show();
        }

        [MenuItem("GameObject/Procedural Generation/Manual Room Workspace", false, 11)]
        private static void CreateWorkspaceMenu()
        {
            var ws = ManualRoomBuilder.CreateWorkspace();
            Selection.activeGameObject = ws.gameObject;
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += Repaint;
            ManualRoomSceneTools.Changed += Repaint;
            if (workspace == null) workspace = ManualRoomBuilder.FindWorkspace();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Repaint;
            ManualRoomSceneTools.Changed -= Repaint;
            if (elementEditor != null) DestroyImmediate(elementEditor);
        }

        private void OnSelectionChange()
        {
            var sel = Selection.activeGameObject;
            if (sel != null && !EditorUtility.IsPersistent(sel))
            {
                var ws = sel.GetComponentInParent<ManualRoomWorkspace>(true);
                if (ws != null) workspace = ws;
            }
            Repaint();
        }

        private void OnHierarchyChange() => Repaint();

        private static ManualLayoutElement SelectedElement()
        {
            var sel = Selection.activeGameObject;
            if (sel == null || EditorUtility.IsPersistent(sel)) return null;
            return sel.GetComponentInParent<ManualLayoutElement>(true);
        }

        private void OnGUI()
        {
            DrawWorkspaceHeader();
            if (workspace == null) return;
            ManualRoomSceneTools.Workspace = workspace; // the Scene tools act on the workspace shown here

            tab = GUILayout.Toolbar(tab, Tabs);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            switch (tab)
            {
                case 0: DrawRoomsTab(); break;
                case 1: DrawPaletteTab(); break;
                case 2: DrawLegacyTab(); break;
                case 3:
                    ManualRoomSceneTools.DrawGameplayTriggers(workspace);
                    EditorGUILayout.Space(8);
                    GeneratedNavigationGUI.Draw(workspace.gameObject);
                    GeneratedPopulationGUI.Draw(workspace.gameObject);
                    break;
            }
            EditorGUILayout.EndScrollView();
        }

        // ------------------------------------------------------------------ header

        private void DrawWorkspaceHeader()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                workspace = (ManualRoomWorkspace)EditorGUILayout.ObjectField(workspace, typeof(ManualRoomWorkspace), true, GUILayout.MinWidth(120));
                if (GUILayout.Button(new GUIContent("New", "Create a new workspace in the active scene."), EditorStyles.toolbarButton, GUILayout.Width(40)))
                    workspace = ManualRoomBuilder.CreateWorkspace();
                using (new EditorGUI.DisabledScope(workspace == null))
                {
                    if (GUILayout.Button(new GUIContent("Refresh All", "Apply the current palette and data to every managed room and corridor."), EditorStyles.toolbarButton, GUILayout.Width(72)))
                        ManualRoomBuilder.RebuildAll(workspace);
                    if (GUILayout.Button(new GUIContent("Save Scene", "Save the scene that contains the workspace."), EditorStyles.toolbarButton, GUILayout.Width(72)))
                        ManualRoomBuilder.SaveScene(workspace);
                }
            }

            if (workspace == null)
            {
                EditorGUILayout.HelpBox("No Manual Room Workspace in the open scenes. Create one to start placing rooms, or convert the rooms made by the legacy generator.", MessageType.Info);
                if (GUILayout.Button("Create Workspace", GUILayout.Height(28)))
                    workspace = ManualRoomBuilder.CreateWorkspace();
                var legacyRooms = ManualRoomBuilder.FindLegacyRooms();
                var legacyCorridors = ManualRoomBuilder.FindLegacyCorridors();
                if (legacyRooms.Count + legacyCorridors.Count > 0 &&
                    GUILayout.Button($"Convert Legacy Output ({legacyRooms.Count} rooms, {legacyCorridors.Count} corridors)", GUILayout.Height(24)))
                {
                    ManualRoomBuilder.ConvertLegacy(null, legacyRooms, legacyCorridors, deactivateLegacy);
                    workspace = ManualRoomBuilder.FindWorkspace();
                    GUIUtility.ExitGUI();
                }
                return;
            }
            if (EditorUtility.IsPersistent(workspace))
            {
                EditorGUILayout.HelpBox("Open the workspace in a scene (or prefab stage) to edit it.", MessageType.Warning);
                workspace = null;
                return;
            }
            ManualRoomGUI.DrawStatus(workspace);
        }

        // ------------------------------------------------------------------ rooms

        private void DrawRoomsTab()
        {
            var rooms = workspace.GetRooms();
            var corridors = workspace.GetCorridors();

            DrawSceneTools();

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Grid", EditorStyles.boldLabel);
            var wso = new SerializedObject(workspace);
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(wso.FindProperty(nameof(ManualRoomWorkspace.cellSize)));
                if (GUILayout.Button(new GUIContent("Detect", "Use the bounds of the first floor prefab of the palette."), GUILayout.Width(56)))
                {
                    var detected = ManualRoomBuilder.DetectCellSize(workspace.palette);
                    if (detected.HasValue) wso.FindProperty(nameof(ManualRoomWorkspace.cellSize)).vector2Value = detected.Value;
                    else ShowNotification(new GUIContent("No floor mesh found in the palette"));
                }
            }
            if (EditorGUI.EndChangeCheck())
            {
                wso.ApplyModifiedProperties();
                ManualRoomBuilder.RebuildAll(workspace, false);
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("New Room", EditorStyles.boldLabel);
            ManualRoomSceneTools.PlaceSize = EditorGUILayout.Vector2IntField(
                new GUIContent("Size (cells)", "Walls included, minimum 3x3. Shared with the Place Room Scene tool."), ManualRoomSceneTools.PlaceSize);
            autoOrigin = EditorGUILayout.Toggle(new GUIContent("Place Next To Others", "Put the room east of the existing rooms."), autoOrigin);
            using (new EditorGUI.DisabledScope(autoOrigin))
                newRoomOrigin = EditorGUILayout.Vector2IntField("Origin (cell)", autoOrigin ? ManualRoomBuilder.SuggestOrigin(workspace) : newRoomOrigin);
            if (workspace.palette == null)
                EditorGUILayout.HelpBox("The workspace has no palette, so new rooms have no pieces. Assign one in the Palette tab.", MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Add Room", "Create the room at the origin above."), GUILayout.Height(24)))
                {
                    var origin = autoOrigin ? ManualRoomBuilder.SuggestOrigin(workspace) : newRoomOrigin;
                    ManualRoomBuilder.CreateRoom(workspace, origin, ManualRoomSceneTools.PlaceSize, ManualRoomSceneTools.PlaceDefaultDoor);
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(new GUIContent("Place In Scene...", "Activate the Place Room tool and click grid cells in the Scene view."), GUILayout.Height(24)))
                {
                    ManualRoomSceneTools.Activate(ManualSceneTool.PlaceRoom);
                    FocusSceneView();
                    GUIUtility.ExitGUI();
                }
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField($"Rooms ({rooms.Count})", EditorStyles.boldLabel);
            var selected = SelectedElement();
            foreach (var room in rooms)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    bool isSel = selected == room;
                    var style = isSel ? EditorStyles.boldLabel : EditorStyles.label;
                    if (GUILayout.Button(room.name, style, GUILayout.MinWidth(80))) Selection.activeGameObject = room.gameObject;
                    GUILayout.Label($"{room.Width}x{room.Depth} @{room.origin.x},{room.origin.y}  doors {room.ValidDoors().Count}", EditorStyles.miniLabel);
                    if (ManualRoomGUI.MiniButton("Frame", null, 46)) ManualRoomBuilder.Frame(room.gameObject);
                }
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField($"Corridors ({corridors.Count})", EditorStyles.boldLabel);
            foreach (var c in corridors)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var style = selected == c ? EditorStyles.boldLabel : EditorStyles.label;
                    if (GUILayout.Button(c.name, style, GUILayout.MinWidth(80))) Selection.activeGameObject = c.gameObject;
                    GUILayout.Label($"{c.cells.Count} cells" + (c.HasRoute ? "  auto" : ""), EditorStyles.miniLabel);
                    if (ManualRoomGUI.MiniButton("Frame", null, 46)) ManualRoomBuilder.Frame(c.gameObject);
                }
            }
            DrawConnect(rooms);

            var issues = ManualRoomBuilder.Validate(workspace);
            if (issues.Count > 0)
            {
                EditorGUILayout.Space(6);
                for (int i = 0; i < issues.Count && i < 6; i++) EditorGUILayout.HelpBox(issues[i], MessageType.Warning);
            }

            DrawSelectedElement(selected);
        }

        private void DrawConnect(List<ManualRoom> rooms)
        {
            if (rooms.Count < 2) return;
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Connect Doors", EditorStyles.miniBoldLabel);
            var names = new string[rooms.Count];
            for (int i = 0; i < rooms.Count; i++) names[i] = rooms[i].name;
            connectA = Mathf.Clamp(connectA, 0, rooms.Count - 1);
            connectB = Mathf.Clamp(connectB, 0, rooms.Count - 1);
            if (connectA == connectB) connectB = (connectA + 1) % rooms.Count;

            DoorRow("From", names, rooms, ref connectA, ref connectDoorA);
            DoorRow("To", names, rooms, ref connectB, ref connectDoorB);

            bool ok = connectA != connectB &&
                      ManualCorridor.TryGetDoor(rooms[connectA], connectDoorA, out _) &&
                      ManualCorridor.TryGetDoor(rooms[connectB], connectDoorB, out _);
            if (!ok) EditorGUILayout.HelpBox("Both rooms need a valid door (add one with the door buttons in the Scene view, or use the Connect Doors Scene tool, which turns wall cells into doors).", MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!ok))
                {
                    if (GUILayout.Button(new GUIContent("Create Corridor", "Route a corridor around rooms, corridors and other doors. Nothing is created if no route exists.")))
                    {
                        var a = new ManualDoorRef(rooms[connectA], rooms[connectA].doors[connectDoorA]);
                        var b = new ManualDoorRef(rooms[connectB], rooms[connectB].doors[connectDoorB]);
                        if (ManualRoomBuilder.ConnectDoors(workspace, a, b, out var result) == null)
                            ShowNotification(new GUIContent("Not connected:\n" + result.message));
                        GUIUtility.ExitGUI();
                    }
                }
                if (GUILayout.Button(new GUIContent("Connect In Scene...", "Activate the Connect Doors tool and click two doors / wall cells in the Scene view.")))
                {
                    ManualRoomSceneTools.Activate(ManualSceneTool.ConnectDoors);
                    FocusSceneView();
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void DrawSceneTools()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Scene Tools", EditorStyles.boldLabel);
                ManualRoomSceneTools.DrawToolButtons(24f);
                var active = ManualRoomSceneTools.Active;
                string text = ManualRoomSceneTools.Hint(active);
                var type = MessageType.None;
                if (active != ManualSceneTool.None && !string.IsNullOrEmpty(ManualRoomSceneTools.Feedback))
                {
                    text = ManualRoomSceneTools.Feedback;
                    type = ManualRoomSceneTools.FeedbackType;
                }
                EditorGUILayout.HelpBox(text, type);
            }
        }

        private static void FocusSceneView()
        {
            var view = SceneView.lastActiveSceneView;
            if (view != null) view.Focus(); // Esc and clicks go straight to the Scene view
        }

        private static void DoorRow(string label, string[] names, List<ManualRoom> rooms, ref int roomIndex, ref int doorIndex)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                roomIndex = EditorGUILayout.Popup(label, roomIndex, names);
                var doors = rooms[roomIndex].doors;
                var doorNames = new string[doors.Count];
                for (int i = 0; i < doors.Count; i++) doorNames[i] = $"{i}: {doors[i]}";
                doorIndex = doors.Count == 0 ? 0 : Mathf.Clamp(doorIndex, 0, doors.Count - 1);
                using (new EditorGUI.DisabledScope(doors.Count == 0))
                    doorIndex = EditorGUILayout.Popup(doorIndex, doors.Count == 0 ? new[] { "no doors" } : doorNames, GUILayout.Width(110));
            }
        }

        private void DrawSelectedElement(ManualLayoutElement element)
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Selected", EditorStyles.boldLabel);
            if (element == null || element.Workspace != workspace)
            {
                EditorGUILayout.HelpBox("Select a room or corridor (or one of its pieces) to edit its footprint, doors and prefabs here. Selected rooms show move / resize handles and door buttons in the Scene view.", MessageType.None);
                return;
            }
            Editor.CreateCachedEditor(element, null, ref elementEditor);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(element.name, EditorStyles.miniBoldLabel);
                elementEditor.OnInspectorGUI();
            }
        }

        // ------------------------------------------------------------------ palette

        private void DrawPaletteTab()
        {
            var element = SelectedElement();
            if (element != null && element.Workspace != workspace) element = null;

            EditorGUILayout.LabelField("Workspace Palette", EditorStyles.boldLabel);
            var wso = new SerializedObject(workspace);
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(wso.FindProperty(nameof(ManualRoomWorkspace.palette)), new GUIContent("Level Prefabs"));
            EditorGUILayout.PropertyField(wso.FindProperty(nameof(ManualRoomWorkspace.variantSeed)));
            if (EditorGUI.EndChangeCheck())
            {
                wso.ApplyModifiedProperties();
                ManualRoomBuilder.RebuildAll(workspace, false);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Use Default", "Assign Resources/New Level Prefabs.")))
                {
                    Undo.RecordObject(workspace, "Assign Palette");
                    workspace.palette = ManualRoomBuilder.DefaultPalette();
                    ManualRoomBuilder.RebuildAll(workspace, false);
                }
                if (GUILayout.Button(new GUIContent("Save Copy As...", "Duplicate the palette asset so it can be edited without affecting other generators.")))
                {
                    CopyPalette();
                    GUIUtility.ExitGUI();
                }
            }

            DrawPaletteArrays();

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(element != null ? $"Slots for '{element.name}'" : "Slots", EditorStyles.boldLabel);
            if (element == null)
                EditorGUILayout.HelpBox("Select a room or corridor to assign per-room prefab overrides.", MessageType.None);
            DrawSlotTable(element);

            DrawSelectedPiece();

            EditorGUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(element == null))
                    if (GUILayout.Button("Refresh Selected")) ManualRoomBuilder.Rebuild(element);
                if (GUILayout.Button("Refresh All Managed")) ManualRoomBuilder.RebuildAll(workspace);
            }
            EditorGUILayout.HelpBox("Refreshing only replaces pieces whose prefab, rotation or cell changed. Authored children of rooms and objects you placed under 'Generated Pieces' yourself are never deleted.", MessageType.None);
        }

        private void DrawPaletteArrays()
        {
            var palette = workspace.palette;
            if (palette == null)
            {
                EditorGUILayout.HelpBox("No palette assigned.", MessageType.Warning);
                return;
            }
            if (paletteObject == null || paletteObject.targetObject != palette) paletteObject = new SerializedObject(palette);
            showPaletteArrays = EditorGUILayout.Foldout(showPaletteArrays, "Edit palette asset prefab lists", true);
            if (!showPaletteArrays) return;

            EditorGUILayout.HelpBox($"'{palette.name}' is a shared asset: other generators that use it will see these changes. Use 'Save Copy As...' for a separate palette.", MessageType.Info);
            paletteObject.Update();
            EditorGUI.BeginChangeCheck();
            foreach (var kind in Kinds)
                EditorGUILayout.PropertyField(paletteObject.FindProperty(ManualLayoutElement.PaletteFieldName(kind)), true);
            if (EditorGUI.EndChangeCheck())
            {
                paletteObject.ApplyModifiedProperties();
                ManualRoomBuilder.RebuildAll(workspace, false);
            }
        }

        private void CopyPalette()
        {
            var source = workspace.palette;
            string path = EditorUtility.SaveFilePanelInProject("Save Palette Copy", source != null ? source.name + " Manual" : "Manual Level Prefabs", "asset", "Choose where to save the palette.");
            if (string.IsNullOrEmpty(path)) return;
            LevelPrefabs copy;
            if (source != null && AssetDatabase.Contains(source))
            {
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), path))
                {
                    EditorUtility.DisplayDialog("Save Palette Copy", "Could not copy the palette to:\n" + path, "OK");
                    return;
                }
                copy = AssetDatabase.LoadAssetAtPath<LevelPrefabs>(path);
            }
            else
            {
                copy = CreateInstance<LevelPrefabs>();
                AssetDatabase.CreateAsset(copy, path);
                AssetDatabase.SaveAssets();
            }
            Undo.RecordObject(workspace, "Assign Palette");
            workspace.palette = copy;
            ManualRoomBuilder.RebuildAll(workspace, false);
            EditorGUIUtility.PingObject(copy);
        }

        private void DrawSlotTable(ManualLayoutElement element)
        {
            SerializedObject eso = element != null ? new SerializedObject(element) : null;
            SerializedProperty overrides = eso?.FindProperty(nameof(ManualLayoutElement.overrides));
            bool changed = false;

            foreach (var kind in Kinds)
            {
                bool relevant = element == null ||
                                (element is ManualCorridor) == (kind == ManualPieceKind.Corridor || kind == ManualPieceKind.CorridorCorner);
                var options = ManualLayoutElement.PaletteSlot(workspace.palette, kind);
                int count = 0;
                if (options != null) foreach (var o in options) if (o != null) count++;

                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    var preview = element != null ? element.ResolveSlotPreview(kind) : FirstValid(options);
                    Texture tex = null;
                    if (preview != null)
                    {
                        tex = AssetPreview.GetAssetPreview(preview);
                        if (tex == null) tex = AssetPreview.GetMiniThumbnail(preview);
                    }
                    GUILayout.Label(tex, GUILayout.Width(40), GUILayout.Height(40));
                    using (new EditorGUILayout.VerticalScope())
                    {
                        EditorGUILayout.LabelField(kind.ToString(), relevant ? EditorStyles.boldLabel : EditorStyles.miniLabel);
                        EditorGUILayout.LabelField(count == 0 ? "palette: empty" : $"palette: {count} variant(s)" + (preview != null ? $"  ·  using {preview.name}" : ""), EditorStyles.miniLabel);
                        if (overrides != null)
                        {
                            var prop = overrides.FindPropertyRelative(ManualPrefabOverrides.FieldName(kind));
                            EditorGUI.BeginChangeCheck();
                            EditorGUILayout.PropertyField(prop, new GUIContent("Override"));
                            if (EditorGUI.EndChangeCheck()) changed = true;
                        }
                    }
                }
            }
            if (AssetPreview.IsLoadingAssetPreviews()) Repaint();

            if (changed)
            {
                eso.ApplyModifiedProperties();
                ManualRoomBuilder.Rebuild(element, false);
            }
        }

        private static GameObject FirstValid(GameObject[] options)
        {
            if (options == null) return null;
            foreach (var o in options) if (o != null) return o;
            return null;
        }

        private void DrawSelectedPiece()
        {
            if (!ManualRoomBuilder.TryFindPieceOwner(Selection.activeGameObject, out var owner, out var record)) return;
            if (owner.Workspace != workspace) return;

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Selected Piece", EditorStyles.boldLabel);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Owner", owner.name);
                EditorGUILayout.LabelField("Kind / Cell", $"{record.kind}  ({record.cell.x}, {record.cell.y})");
                using (new EditorGUI.DisabledScope(true))
                    EditorGUILayout.ObjectField("Current Prefab", record.sourcePrefab, typeof(GameObject), false);

                owner.TryGetCellOverride(record.cell, record.kind, out var swap);
                EditorGUI.BeginChangeCheck();
                var newSwap = (GameObject)EditorGUILayout.ObjectField(new GUIContent("Swap To", "Replace only this piece. Stored on the room and kept across refreshes."), swap, typeof(GameObject), false);
                if (EditorGUI.EndChangeCheck())
                {
                    ManualRoomBuilder.SetCellOverride(owner, record.cell, record.kind, newSwap);
                    GUIUtility.ExitGUI();
                }

                var variants = ManualLayoutElement.PaletteSlot(workspace.palette, record.kind);
                if (variants != null && variants.Length > 0)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("Palette:", EditorStyles.miniLabel, GUILayout.Width(48));
                        foreach (var v in variants)
                        {
                            if (v == null) continue;
                            bool current = v == record.sourcePrefab;
                            using (new EditorGUI.DisabledScope(current))
                                if (GUILayout.Button(new GUIContent(v.name, "Swap this piece to " + v.name), EditorStyles.miniButton))
                                {
                                    ManualRoomBuilder.SetCellOverride(owner, record.cell, record.kind, v);
                                    GUIUtility.ExitGUI();
                                }
                        }
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(swap == null))
                        if (GUILayout.Button("Clear Swap"))
                        {
                            ManualRoomBuilder.SetCellOverride(owner, record.cell, record.kind, null);
                            GUIUtility.ExitGUI();
                        }
                    if (GUILayout.Button("Select Owner")) Selection.activeGameObject = owner.gameObject;
                    using (new EditorGUI.DisabledScope(record.sourcePrefab == null))
                        if (GUILayout.Button("Ping Prefab")) EditorGUIUtility.PingObject(record.sourcePrefab);
                }
            }
        }

        // ------------------------------------------------------------------ legacy

        private void DrawLegacyTab()
        {
            EditorGUILayout.HelpBox(
                "Converts rooms and corridors made by the legacy generator (IndependentRoom / CorridorData objects) into managed rooms with the same footprint, doors and corridor cells. " +
                "The originals are not modified or deleted; they can be deactivated (undoable) so the new rooms replace them visually.",
                MessageType.Info);
            deactivateLegacy = EditorGUILayout.ToggleLeft("Deactivate originals after converting", deactivateLegacy);

            var rooms = ManualRoomBuilder.FindLegacyRooms();
            var corridors = ManualRoomBuilder.FindLegacyCorridors();
            if (rooms.Count == 0 && corridors.Count == 0)
            {
                EditorGUILayout.HelpBox("No legacy rooms or corridors found in the open scenes.", MessageType.None);
                return;
            }

            var inferred = ManualRoomBuilder.InferLegacyCellSize(rooms);
            if (inferred.HasValue && (Mathf.Abs(inferred.Value.x - workspace.cellSize.x) > 0.01f || Mathf.Abs(inferred.Value.y - workspace.cellSize.y) > 0.01f))
            {
                EditorGUILayout.HelpBox($"Legacy tiles are spaced {inferred.Value.x:0.###} x {inferred.Value.y:0.###}, the workspace cell size is {workspace.cellSize.x:0.###} x {workspace.cellSize.y:0.###}.", MessageType.Warning);
                if (GUILayout.Button("Use Legacy Cell Size"))
                {
                    Undo.RecordObject(workspace, "Set Cell Size");
                    workspace.cellSize = inferred.Value;
                    ManualRoomBuilder.RebuildAll(workspace, false);
                }
            }

            if (GUILayout.Button($"Convert All ({rooms.Count} rooms, {corridors.Count} corridors)", GUILayout.Height(24)))
            {
                ManualRoomBuilder.ConvertLegacy(workspace, rooms, corridors, deactivateLegacy);
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.Space(4);
            foreach (var go in rooms) LegacyRow(go, true);
            foreach (var go in corridors) LegacyRow(go, false);
        }

        private void LegacyRow(GameObject go, bool isRoom)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(go.name + (go.activeInHierarchy ? "" : " (inactive)"), EditorStyles.label, GUILayout.MinWidth(80)))
                    ManualRoomBuilder.Frame(go);
                GUILayout.Label($"{ManualRoomBuilder.ReadLegacyCells(go).Count} tiles", EditorStyles.miniLabel, GUILayout.Width(60));
                if (ManualRoomGUI.MiniButton("Convert", null, 60))
                {
                    var list = new List<GameObject> { go };
                    ManualRoomBuilder.ConvertLegacy(workspace, isRoom ? list : null, isRoom ? null : list, deactivateLegacy);
                    GUIUtility.ExitGUI();
                }
            }
        }
    }
}
