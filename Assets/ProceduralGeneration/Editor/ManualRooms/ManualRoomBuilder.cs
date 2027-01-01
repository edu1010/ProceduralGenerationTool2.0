using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms.EditorTools
{
    /// <summary>
    /// Editor-side operations for manual rooms. Every operation is undoable. Rebuilds are incremental:
    /// pieces whose kind, cell, rotation and prefab are unchanged are kept as they are, so refreshing a
    /// layout only replaces what actually changed. Only recorded pieces under the element's generated
    /// root are destroyed; any other scene content is left alone.
    /// </summary>
    internal static class ManualRoomBuilder
    {
        public struct BuildResult
        {
            public int kept, created, removed, missingPrefab;
            public override string ToString() =>
                $"kept {kept}, created {created}, removed {removed}" + (missingPrefab > 0 ? $", {missingPrefab} without prefab" : "");
        }

        private static readonly Dictionary<Object, string> statuses = new Dictionary<Object, string>();

        public static string GetStatus(Object o) => o != null && statuses.TryGetValue(o, out var s) ? s : null;
        private static void SetStatus(Object o, string s) { if (o != null) statuses[o] = s; }

        // ------------------------------------------------------------------ creation

        public static ManualRoomWorkspace FindWorkspace()
        {
            var sel = Selection.activeGameObject;
            if (sel != null && !EditorUtility.IsPersistent(sel))
            {
                var ws = sel.GetComponentInParent<ManualRoomWorkspace>(true);
                if (ws != null) return ws;
            }
            var all = Object.FindObjectsByType<ManualRoomWorkspace>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            return all.Length > 0 ? all[0] : null;
        }

        public static LevelPrefabs DefaultPalette() => Resources.Load<LevelPrefabs>("New Level Prefabs");

        public static ManualRoomWorkspace CreateWorkspace(Vector2? cellSize = null, string undoName = "Create Manual Room Workspace")
        {
            var go = ObjectFactory.CreateGameObject("Manual Room Workspace", typeof(ManualRoomWorkspace));
            Undo.SetCurrentGroupName(undoName);
            var ws = go.GetComponent<ManualRoomWorkspace>();
            ws.palette = DefaultPalette();
            ws.cellSize = cellSize ?? DetectCellSize(ws.palette) ?? Vector2.one;
            return ws;
        }

        /// <summary>Cell size from the first floor prefab's mesh bounds (the legacy grid uses the floor renderer bounds).</summary>
        public static Vector2? DetectCellSize(LevelPrefabs palette)
        {
            var floors = ManualLayoutElement.PaletteSlot(palette, ManualPieceKind.Floor);
            if (floors == null) return null;
            foreach (var prefab in floors)
            {
                if (prefab == null) continue;
                var filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                bool any = false;
                Bounds b = default;
                foreach (var f in filters)
                {
                    if (f.sharedMesh == null) continue;
                    var mb = f.sharedMesh.bounds;
                    // Transform the mesh bounds into the prefab root space.
                    var m = prefab.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                    var c = m.MultiplyPoint3x4(mb.center);
                    var e = mb.extents;
                    var ax = m.MultiplyVector(new Vector3(e.x, 0, 0));
                    var ay = m.MultiplyVector(new Vector3(0, e.y, 0));
                    var az = m.MultiplyVector(new Vector3(0, 0, e.z));
                    var ext = new Vector3(Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
                                          Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                                          Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
                    var fb = new Bounds(c, ext * 2f);
                    if (!any) { b = fb; any = true; } else b.Encapsulate(fb);
                }
                if (any)
                {
                    var s = Vector3.Scale(b.size, prefab.transform.localScale);
                    if (s.x > 0.0001f && s.z > 0.0001f) return new Vector2(s.x, s.z);
                }
            }
            return null;
        }

        public static ManualRoom CreateRoom(ManualRoomWorkspace ws, Vector2Int origin, Vector2Int size, bool addDefaultDoor = true)
        {
            if (ws == null) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Manual Room");

            var go = new GameObject(UniqueName(ws.transform, "Room"));
            Undo.RegisterCreatedObjectUndo(go, "Create Manual Room");
            Undo.SetTransformParent(go.transform, ws.transform, "Create Manual Room");
            go.transform.localScale = Vector3.one;
            var room = Undo.AddComponent<ManualRoom>(go);
            room.origin = origin;
            room.size = new Vector2Int(Mathf.Max(ManualRoom.MinimumSize, size.x), Mathf.Max(ManualRoom.MinimumSize, size.y));
            if (addDefaultDoor) room.doors.Add(new ManualRoomDoor(ManualRoomSide.East, room.Depth / 2));
            room.ApplyPlacement();
            Rebuild(room, false);

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
            return room;
        }

        /// <summary>Origin just east of every existing room, so new rooms never overlap.</summary>
        public static Vector2Int SuggestOrigin(ManualRoomWorkspace ws)
        {
            int maxX = int.MinValue, minZ = int.MaxValue;
            foreach (var r in ws.GetRooms())
            {
                var rect = r.WorkspaceRect;
                maxX = Mathf.Max(maxX, rect.xMax);
                minZ = Mathf.Min(minZ, rect.yMin);
            }
            return maxX == int.MinValue ? Vector2Int.zero : new Vector2Int(maxX + 3, minZ);
        }

        /// <summary>
        /// Creates an auto-routed corridor between two existing door indices (always creates it; when no route is
        /// found the corridor has no cells and its status explains why). Prefer <see cref="ConnectDoors"/>, which
        /// checks the route first and creates nothing on failure.
        /// </summary>
        public static ManualCorridor CreateCorridor(ManualRoomWorkspace ws, ManualRoom a, int doorA, ManualRoom b, int doorB)
        {
            if (ws == null || a == null || b == null || a == b) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Manual Corridor");
            var corridor = CreateCorridorObject(ws, a, doorA, b, doorB);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = corridor.gameObject;
            return corridor;
        }

        private static ManualCorridor CreateCorridorObject(ManualRoomWorkspace ws, ManualRoom a, int doorA, ManualRoom b, int doorB)
        {
            var go = new GameObject(UniqueName(ws.transform, $"Corridor {a.name} - {b.name}"));
            Undo.RegisterCreatedObjectUndo(go, "Create Manual Corridor");
            Undo.SetTransformParent(go.transform, ws.transform, "Create Manual Corridor");
            go.transform.localScale = Vector3.one;
            var corridor = Undo.AddComponent<ManualCorridor>(go);
            corridor.roomA = a; corridor.doorA = doorA;
            corridor.roomB = b; corridor.doorB = doorB;
            corridor.ApplyPlacement();
            Rebuild(corridor, false); // routes (TryReroute) and builds the pieces
            return corridor;
        }

        /// <summary>
        /// Connects two doors with a new corridor as one undo step. Either end may be a wall slot that is not a door
        /// yet; it becomes a door only when the route succeeds. The route is checked first (<see cref="ManualCorridorRouter.PlanConnection"/>):
        /// on failure nothing is changed and the reason is returned.
        /// </summary>
        public static ManualCorridor ConnectDoors(ManualRoomWorkspace ws, ManualDoorRef a, ManualDoorRef b, out ManualRouteResult result)
        {
            result = ManualCorridorRouter.PlanConnection(ws, a, b);
            if (!result.Success)
            {
                if (ws != null) SetStatus(ws, "Connect failed: " + result.message);
                return null;
            }
            if (!CanEdit(a.room) || !CanEdit(b.room))
            {
                result = ManualRouteResult.Failure(ManualRouteStatus.InvalidEndpoints, "Both rooms must be editable scene objects.");
                return null;
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Connect Doors");

            int ia = AddDoor(a.room, a.door, false);
            int ib = AddDoor(b.room, b.door, false);
            var corridor = ia >= 0 && ib >= 0 ? CreateCorridorObject(ws, a.room, ia, b.room, ib) : null;

            string invalid = null;
            if (corridor == null || !corridor.IsCurrentRouteValid(out invalid))
            {
                // Should not happen (the plan was checked), but never leave half a connection behind.
                Undo.CollapseUndoOperations(group);
                Undo.RevertAllDownToGroup(group);
                result = ManualRouteResult.Failure(ManualRouteStatus.NoPath,
                    "The corridor could not be built (" + (invalid ?? "door could not be added") + "). Nothing was changed.");
                SetStatus(ws, "Connect failed: " + result.message);
                return null;
            }

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = corridor.gameObject;
            result.message = $"Connected {a} to {b}. {result.message}";
            SetStatus(ws, result.message);
            SetStatus(corridor, result.message);
            return corridor;
        }

        /// <summary>Forces a new route for an auto-routed corridor (single undo step). Failures keep the old cells.</summary>
        public static ManualRouteResult RerouteCorridor(ManualCorridor corridor)
        {
            if (!CanEdit(corridor))
                return ManualRouteResult.Failure(ManualRouteStatus.InvalidEndpoints, "The corridor is not in an editable workspace.");
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Reroute " + corridor.name);
            Undo.RegisterCompleteObjectUndo(corridor, "Reroute " + corridor.name);
            var result = corridor.TryReroute(true);
            Rebuild(corridor, false, recordElement: false); // keeps the (valid) new cells
            Undo.CollapseUndoOperations(group);
            SetStatus(corridor, (result.Success ? "Rerouted: " : "Reroute failed: ") + result.message);
            return result;
        }

        // ------------------------------------------------------------------ doors

        /// <summary>Adds a door (no-op when it exists). Returns its index, or -1 when the slot does not fit the room.</summary>
        public static int AddDoor(ManualRoom room, ManualRoomDoor slot, bool ownGroup = true)
        {
            if (!CanEdit(room) || !room.IsDoorValid(slot)) return -1;
            int existing = room.IndexOfDoor(slot);
            if (existing >= 0) return existing;
            int group = -1;
            if (ownGroup)
            {
                Undo.IncrementCurrentGroup();
                group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Add Door");
            }
            Undo.RecordObject(room, "Add Door");
            room.doors.Add(slot);
            int index = room.doors.Count - 1;
            Rebuild(room, false);
            if (ownGroup) Undo.CollapseUndoOperations(group);
            return index;
        }

        /// <summary>
        /// Removes a door. Corridors that referenced a later door index are shifted so they keep pointing at the same
        /// door; corridors that used the removed door get index -1 (route incomplete, their cells are kept).
        /// </summary>
        public static void RemoveDoor(ManualRoom room, ManualRoomDoor slot, bool ownGroup = true)
        {
            if (!CanEdit(room) || room.IndexOfDoor(slot) < 0) return;
            int group = -1;
            if (ownGroup)
            {
                Undo.IncrementCurrentGroup();
                group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Remove Door");
            }
            var corridors = room.Workspace.GetCorridors();
            Undo.RecordObject(room, "Remove Door");
            int index;
            while ((index = room.IndexOfDoor(slot)) >= 0)
            {
                foreach (var c in corridors)
                {
                    int a = ShiftDoorIndex(c.roomA == room, c.doorA, index);
                    int b = ShiftDoorIndex(c.roomB == room, c.doorB, index);
                    if (a == c.doorA && b == c.doorB) continue;
                    Undo.RecordObject(c, "Remove Door");
                    c.doorA = a;
                    c.doorB = b;
                    EditorUtility.SetDirty(c);
                }
                room.doors.RemoveAt(index);
            }
            Rebuild(room, false);
            if (ownGroup) Undo.CollapseUndoOperations(group);
        }

        public static void ToggleDoor(ManualRoom room, ManualRoomDoor slot)
        {
            if (room == null) return;
            if (room.IndexOfDoor(slot) >= 0) RemoveDoor(room, slot);
            else AddDoor(room, slot);
        }

        private static int ShiftDoorIndex(bool sameRoom, int current, int removed)
        {
            if (!sameRoom || current < removed) return current;
            return current == removed ? -1 : current - 1;
        }

        private static string UniqueName(Transform parent, string baseName)
        {
            var names = new HashSet<string>();
            foreach (Transform t in parent) names.Add(t.name);
            if (!names.Contains(baseName)) return baseName;
            for (int i = 1; ; i++)
            {
                string n = $"{baseName} {i}";
                if (!names.Contains(n)) return n;
            }
        }

        // ------------------------------------------------------------------ rebuild

        public static bool CanEdit(ManualLayoutElement e) => e != null && !EditorUtility.IsPersistent(e) && e.Workspace != null;

        /// <summary>
        /// Brings an element's generated pieces in line with its data. When <paramref name="ownGroup"/> is true the
        /// operation becomes a single undo step. Rooms also refresh the workspace corridors (door ends may change).
        /// </summary>
        public static BuildResult Rebuild(ManualLayoutElement element, bool ownGroup = true, bool refreshCorridors = true,
                                          bool recordElement = true)
        {
            var result = new BuildResult();
            if (!CanEdit(element)) return result;
            // Apply pending inspector or handle edits before taking the snapshot of generated pieces.
            Undo.FlushUndoRecordObjects();
            int group = -1;
            if (ownGroup)
            {
                Undo.IncrementCurrentGroup();
                group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Refresh " + element.name);
            }

            var selected = Selection.activeGameObject;
            bool selectionWasPiece = selected != null && element.TryGetRecord(selected, out _);

            // Register a full snapshot before creating or destroying pieces, which flushes deferred Undo records.
            if (recordElement)
                Undo.RegisterCompleteObjectUndo(element, "Refresh " + element.name);
            string routeNote = null;
            if (element is ManualRoom room)
            {
                if (!room.IsPlacementApplied())
                {
                    Undo.RecordObject(room.transform, "Place " + room.name);
                    room.ApplyPlacement();
                }
            }
            else if (element is ManualCorridor corridor)
            {
                Undo.RecordObject(corridor.transform, "Place " + corridor.name);
                corridor.ApplyPlacement();
                if (corridor.HasRoute)
                {
                    // Keeps valid cells, searches a detour otherwise; a failure leaves the previous cells in place.
                    var route = corridor.TryReroute();
                    if (!route.Success) routeNote = "Route failed: " + route.message;
                    else if (route.shape != ManualRouteShape.Kept) routeNote = route.message;
                }
                else if (corridor.roomA != null || corridor.roomB != null)
                {
                    routeNote = "Route incomplete (missing room or door index): cells are kept as they are.";
                }
            }

            var root = EnsureGeneratedRoot(element);
            var specs = new List<ManualPieceSpec>();
            element.BuildLayout(specs);

            // Index current records by cell + kind. Records whose instance vanished or left the generated root
            // are dropped (the object, if any, is no longer ours).
            var existing = new Dictionary<(Vector2Int, ManualPieceKind), ManualPieceRecord>();
            var leftovers = new List<ManualPieceRecord>();
            foreach (var r in element.Pieces)
            {
                if (r.instance == null || r.instance.transform.parent != root) continue;
                var key = (r.cell, r.kind);
                if (existing.ContainsKey(key)) leftovers.Add(r); else existing.Add(key, r);
            }

            var next = new List<ManualPieceRecord>(specs.Count);
            foreach (var spec in specs)
            {
                var key = (spec.cell, spec.kind);
                var prefab = element.ResolvePrefab(spec.kind, spec.cell);
                if (existing.TryGetValue(key, out var rec))
                {
                    existing.Remove(key);
                    if (prefab != null && rec.sourcePrefab == prefab && Mathf.Approximately(rec.yaw, spec.yaw))
                    {
                        // Unchanged: keep the instance (and any tweaks made to it) untouched, unless the grid moved it.
                        Vector3 expected = element.CellToElementLocal(spec.cell);
                        if ((rec.localPosition - expected).sqrMagnitude > 1e-8f)
                        {
                            Undo.RecordObject(rec.instance.transform, "Move piece");
                            rec.instance.transform.localPosition += expected - rec.localPosition;
                            PrefabUtility.RecordPrefabInstancePropertyModifications(rec.instance.transform);
                            rec.localPosition = expected;
                        }
                        next.Add(rec);
                        result.kept++;
                        continue;
                    }
                    leftovers.Add(rec);
                }

                if (prefab == null)
                {
                    result.missingPrefab++;
                    continue;
                }
                var inst = InstantiatePiece(prefab, root);
                inst.name = $"{spec.kind} {spec.cell.x},{spec.cell.y}";
                Vector3 localPos = element.CellToElementLocal(spec.cell);
                inst.transform.localPosition = localPos;
                inst.transform.localRotation = Quaternion.Euler(0f, spec.yaw, 0f);
                PrefabUtility.RecordPrefabInstancePropertyModifications(inst);
                PrefabUtility.RecordPrefabInstancePropertyModifications(inst.transform);
                Undo.RegisterCreatedObjectUndo(inst, "Create piece");
                next.Add(new ManualPieceRecord
                {
                    instance = inst, sourcePrefab = prefab, kind = spec.kind, cell = spec.cell, yaw = spec.yaw, localPosition = localPos,
                });
                result.created++;
            }

            foreach (var r in existing.Values) leftovers.Add(r);
            foreach (var r in leftovers)
            {
                if (r.instance == null || r.instance.transform.parent != root) continue;
                Undo.DestroyObjectImmediate(r.instance);
                result.removed++;
            }

            // Creation/destruction flushes pending undo records. Record the new references after those operations.
            Undo.RecordObject(element, "Update generated pieces");
            element.Pieces.Clear();
            element.Pieces.AddRange(next);
            Undo.FlushUndoRecordObjects();
            EditorUtility.SetDirty(element);
            PrefabUtility.RecordPrefabInstancePropertyModifications(element);
            if (element is ManualRoom updatedRoom) ManualRoomTriggerBuilder.RefreshGates(updatedRoom);

            if (selectionWasPiece && selected == null) Selection.activeGameObject = element.gameObject;

            SetStatus(element, (routeNote != null ? routeNote + "\n" : "") + "Refreshed: " + result);
            if (routeNote != null && routeNote.StartsWith("Route failed") && element.Workspace != null)
                SetStatus(element.Workspace, $"'{element.name}': {routeNote}");

            if (refreshCorridors && element is ManualRoom)
            {
                var ws = element.Workspace;
                foreach (var c in ws.GetCorridors()) Rebuild(c, false, false);
            }

            if (ownGroup) Undo.CollapseUndoOperations(group);
            return result;
        }

        public static void RebuildAll(ManualRoomWorkspace ws, bool ownGroup = true)
        {
            if (ws == null || EditorUtility.IsPersistent(ws)) return;
            int group = -1;
            if (ownGroup)
            {
                Undo.IncrementCurrentGroup();
                group = Undo.GetCurrentGroup();
                Undo.SetCurrentGroupName("Refresh Manual Rooms");
            }
            var total = new BuildResult();
            foreach (var r in ws.GetRooms()) Add(ref total, Rebuild(r, false, false));
            foreach (var c in ws.GetCorridors()) Add(ref total, Rebuild(c, false, false));
            if (ownGroup) Undo.CollapseUndoOperations(group);
            SetStatus(ws, "Refreshed all: " + total);
        }

        private static void Add(ref BuildResult a, BuildResult b)
        {
            a.kept += b.kept; a.created += b.created; a.removed += b.removed; a.missingPrefab += b.missingPrefab;
        }

        /// <summary>Destroys only the recorded pieces. The generated root is removed when it ends up empty.</summary>
        public static void ClearGenerated(ManualLayoutElement element)
        {
            if (!CanEdit(element)) return;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Clear " + element.name);
            Undo.RegisterCompleteObjectUndo(element, "Clear " + element.name);
            var root = element.GeneratedRoot;
            int removed = 0;
            foreach (var r in element.Pieces)
            {
                if (r.instance == null || root == null || r.instance.transform.parent != root) continue;
                Undo.DestroyObjectImmediate(r.instance);
                removed++;
            }
            if (root != null && root.childCount == 0)
                Undo.DestroyObjectImmediate(root.gameObject);

            Undo.RecordObject(element, "Clear generated pieces");
            element.Pieces.Clear();
            if (root == null)
                element.GeneratedRoot = null;
            Undo.FlushUndoRecordObjects();
            EditorUtility.SetDirty(element);
            Undo.CollapseUndoOperations(group);
            SetStatus(element, $"Cleared {removed} generated piece(s).");
        }

        private static Transform EnsureGeneratedRoot(ManualLayoutElement element)
        {
            var root = element.GeneratedRoot;
            if (root != null && root.parent == element.transform) return root;

            var go = new GameObject(ManualLayoutElement.GeneratedRootName);
            go.transform.SetParent(element.transform, false);
            Undo.RegisterCreatedObjectUndo(go, "Create generated root");
            element.GeneratedRoot = go.transform;
            return go.transform;
        }

        private static GameObject InstantiatePiece(GameObject prefab, Transform parent)
        {
            GameObject inst = null;
            if (PrefabUtility.IsPartOfPrefabAsset(prefab))
                inst = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (inst == null)
                inst = Object.Instantiate(prefab, parent);
            return inst;
        }

        // ------------------------------------------------------------------ piece swaps

        public static bool TryFindPieceOwner(GameObject go, out ManualLayoutElement owner, out ManualPieceRecord record)
        {
            owner = null;
            record = default;
            if (go == null) return false;
            for (var t = go.transform; t != null; t = t.parent)
            {
                var e = t.GetComponent<ManualLayoutElement>();
                if (e == null) continue;
                // Walk up from the selection to the direct child of the generated root.
                for (var p = go.transform; p != null && p != e.transform; p = p.parent)
                {
                    if (e.TryGetRecord(p.gameObject, out record))
                    {
                        owner = e;
                        return true;
                    }
                }
                return false;
            }
            return false;
        }

        /// <summary>Sets (or clears, with null) the per-cell prefab swap of a piece and refreshes the element.</summary>
        public static void SetCellOverride(ManualLayoutElement element, Vector2Int cell, ManualPieceKind kind, GameObject prefab)
        {
            if (!CanEdit(element)) return;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(prefab != null ? "Swap Piece Prefab" : "Clear Piece Swap");
            Undo.RegisterCompleteObjectUndo(element, "Swap Piece Prefab");
            element.cellOverrides.RemoveAll(o => o.cell == cell && o.kind == kind);
            if (prefab != null) element.cellOverrides.Add(new ManualCellOverride { cell = cell, kind = kind, prefab = prefab });
            Rebuild(element, false, recordElement: false);
            Undo.CollapseUndoOperations(group);

            // Keep the swapped piece selected.
            foreach (var r in element.Pieces)
                if (r.cell == cell && r.kind == kind && r.instance != null) { Selection.activeGameObject = r.instance; break; }
        }

        // ------------------------------------------------------------------ legacy conversion

        public struct LegacyCell
        {
            public Vector3 position;
            public TypeOfNodes type;
        }

        /// <summary>Reads the collapsed tiles of a legacy room / corridor (direct children carrying NodeInfoToCollapse).</summary>
        public static List<LegacyCell> ReadLegacyCells(GameObject legacyRoot)
        {
            var list = new List<LegacyCell>();
            if (legacyRoot == null) return list;
            foreach (Transform child in legacyRoot.transform)
            {
                var info = child.GetComponent<NodeInfoToCollapse>();
                if (info == null) continue;
                var type = info.GetNodoType();
                if (type == TypeOfNodes.Empty) continue;
                list.Add(new LegacyCell { position = child.position, type = type });
            }
            return list;
        }

        /// <summary>Spacing between legacy tiles (smallest non-zero delta on X and Z).</summary>
        public static Vector2? InferLegacyCellSize(IEnumerable<GameObject> roots)
        {
            float sx = float.MaxValue, sz = float.MaxValue;
            var xs = new List<float>();
            var zs = new List<float>();
            foreach (var root in roots)
                foreach (var c in ReadLegacyCells(root)) { xs.Add(c.position.x); zs.Add(c.position.z); }
            MinDelta(xs, ref sx);
            MinDelta(zs, ref sz);
            if (sx == float.MaxValue && sz == float.MaxValue) return null;
            if (sx == float.MaxValue) sx = sz;
            if (sz == float.MaxValue) sz = sx;
            return new Vector2(sx, sz);
        }

        private static void MinDelta(List<float> values, ref float min)
        {
            values.Sort();
            for (int i = 1; i < values.Count; i++)
            {
                float d = values[i] - values[i - 1];
                if (d > 0.01f && d < min) min = d;
            }
        }

        /// <summary>Legacy objects already converted by any workspace in the open scenes.</summary>
        public static HashSet<GameObject> ConvertedLegacyObjects()
        {
            var set = new HashSet<GameObject>();
            foreach (var e in Object.FindObjectsByType<ManualLayoutElement>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (e.convertedFrom != null) set.Add(e.convertedFrom);
            return set;
        }

        public static List<GameObject> FindLegacyRooms(bool includeConverted = false)
        {
            var converted = includeConverted ? null : ConvertedLegacyObjects();
            var list = new List<GameObject>();
            foreach (var r in Object.FindObjectsByType<IndependentRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (r != null && !EditorUtility.IsPersistent(r) && r.GetComponentInParent<ManualRoomWorkspace>(true) == null &&
                    (converted == null || !converted.Contains(r.gameObject)))
                    list.Add(r.gameObject);
            return list;
        }

        public static List<GameObject> FindLegacyCorridors(bool includeConverted = false)
        {
            var converted = includeConverted ? null : ConvertedLegacyObjects();
            var list = new List<GameObject>();
            foreach (var c in Object.FindObjectsByType<CorridorData>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (c != null && !EditorUtility.IsPersistent(c) && c.GetComponentInParent<ManualRoomWorkspace>(true) == null &&
                    (converted == null || !converted.Contains(c.gameObject)))
                    list.Add(c.gameObject);
            return list;
        }

        /// <summary>
        /// Converts legacy rooms / corridors into managed elements with the same footprint, doors and cells.
        /// The legacy objects are never modified other than being deactivated (undoable), so their content is kept.
        /// </summary>
        public static int ConvertLegacy(ManualRoomWorkspace ws, IList<GameObject> legacyRooms, IList<GameObject> legacyCorridors, bool deactivateOriginals)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Convert Legacy Rooms");

            var all = new List<GameObject>();
            if (legacyRooms != null) all.AddRange(legacyRooms);
            if (legacyCorridors != null) all.AddRange(legacyCorridors);

            if (ws == null)
            {
                ws = CreateWorkspace(InferLegacyCellSize(all), "Convert Legacy Rooms");
                ws.transform.position = Vector3.zero;
            }
            else
            {
                var inferred = InferLegacyCellSize(all);
                if (inferred.HasValue && (Mathf.Abs(inferred.Value.x - ws.cellSize.x) > 0.01f || Mathf.Abs(inferred.Value.y - ws.cellSize.y) > 0.01f))
                    Debug.LogWarning($"[Manual Room Editor] Legacy tiles are spaced {inferred.Value}, but the workspace cell size is {ws.cellSize}. Cells were snapped to the workspace grid.", ws);
            }

            int converted = 0;
            var createdRooms = new List<ManualRoom>();
            if (legacyRooms != null)
            {
                foreach (var legacy in legacyRooms)
                {
                    var room = ConvertLegacyRoom(ws, legacy);
                    if (room == null) continue;
                    createdRooms.Add(room);
                    converted++;
                    if (deactivateOriginals) Deactivate(legacy);
                }
            }
            if (legacyCorridors != null)
            {
                foreach (var legacy in legacyCorridors)
                {
                    if (ConvertLegacyCorridor(ws, legacy) == null) continue;
                    converted++;
                    if (deactivateOriginals) Deactivate(legacy);
                }
            }

            foreach (var room in createdRooms) Rebuild(room, false, false);
            foreach (var c in ws.GetCorridors()) Rebuild(c, false, false);

            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = ws.gameObject;
            SetStatus(ws, $"Converted {converted} legacy object(s).");
            return converted;
        }

        private static void Deactivate(GameObject go)
        {
            if (go == null || !go.activeSelf) return;
            Undo.RecordObject(go, "Deactivate legacy object");
            go.SetActive(false);
        }

        private static ManualRoom ConvertLegacyRoom(ManualRoomWorkspace ws, GameObject legacy)
        {
            var cells = ReadLegacyCells(legacy);
            if (cells.Count == 0)
            {
                Debug.LogWarning($"[Manual Room Editor] '{legacy.name}' has no collapsed tiles to convert.", legacy);
                return null;
            }

            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            var doorCells = new List<Vector2Int>();
            float height = 0f;
            foreach (var c in cells)
            {
                var cell = ws.WorldToCell(c.position);
                minX = Mathf.Min(minX, cell.x); maxX = Mathf.Max(maxX, cell.x);
                minZ = Mathf.Min(minZ, cell.y); maxZ = Mathf.Max(maxZ, cell.y);
                if (c.type == TypeOfNodes.Door) doorCells.Add(cell);
                height = ws.transform.InverseTransformPoint(c.position).y;
            }

            var go = new GameObject(UniqueName(ws.transform, legacy.name.TrimEnd('_') + " (Manual)"));
            Undo.RegisterCreatedObjectUndo(go, "Convert Legacy Room");
            Undo.SetTransformParent(go.transform, ws.transform, "Convert Legacy Room");
            go.transform.localScale = Vector3.one;
            go.transform.position = ws.transform.TransformPoint(new Vector3(0f, height, 0f));
            var room = Undo.AddComponent<ManualRoom>(go);
            room.convertedFrom = legacy;
            room.origin = new Vector2Int(minX, minZ);
            room.size = new Vector2Int(Mathf.Max(ManualRoom.MinimumSize, maxX - minX + 1), Mathf.Max(ManualRoom.MinimumSize, maxZ - minZ + 1));
            room.doors.Clear();
            foreach (var cell in doorCells)
                if (room.TryGetWallSlot(cell - room.origin, out var slot) && !room.doors.Contains(slot))
                    room.doors.Add(slot);
            room.ApplyPlacement();
            return room;
        }

        private static ManualCorridor ConvertLegacyCorridor(ManualRoomWorkspace ws, GameObject legacy)
        {
            var cells = ReadLegacyCells(legacy);
            if (cells.Count == 0)
            {
                // Corridor tiles without NodeInfoToCollapse: fall back to the child positions.
                foreach (Transform child in legacy.transform)
                    cells.Add(new LegacyCell { position = child.position, type = TypeOfNodes.Corridor });
            }
            if (cells.Count == 0) return null;
            var go = new GameObject(UniqueName(ws.transform, legacy.name.TrimEnd('_') + " (Manual)"));
            Undo.RegisterCreatedObjectUndo(go, "Convert Legacy Corridor");
            Undo.SetTransformParent(go.transform, ws.transform, "Convert Legacy Corridor");
            go.transform.localScale = Vector3.one;
            var corridor = Undo.AddComponent<ManualCorridor>(go);
            corridor.convertedFrom = legacy;
            corridor.cells.Clear();
            foreach (var c in cells)
            {
                if (c.type == TypeOfNodes.Door) continue;
                var cell = ws.WorldToCell(c.position);
                if (!corridor.cells.Contains(cell)) corridor.cells.Add(cell);
            }
            corridor.ApplyPlacement();
            return corridor;
        }

        // ------------------------------------------------------------------ misc

        public static List<string> Validate(ManualRoomWorkspace ws)
        {
            var issues = new List<string>();
            if (ws == null) return issues;
            if (ws.palette == null) issues.Add("No palette assigned: rooms only use their own overrides.");
            var rooms = ws.GetRooms();
            for (int i = 0; i < rooms.Count; i++)
                for (int j = i + 1; j < rooms.Count; j++)
                    if (rooms[i].WorkspaceRect.Overlaps(rooms[j].WorkspaceRect))
                        issues.Add($"'{rooms[i].name}' overlaps '{rooms[j].name}'.");
            var corridors = ws.GetCorridors();
            var cellOwner = new Dictionary<Vector2Int, ManualCorridor>();
            var reportedPairs = new HashSet<(ManualCorridor, ManualCorridor)>();
            var doorUsers = new Dictionary<(ManualRoom, ManualRoomDoor), ManualCorridor>();
            foreach (var c in corridors)
            {
                if (c.cells == null) continue;
                foreach (var r in rooms)
                {
                    bool hit = false;
                    foreach (var cell in c.cells)
                        if (r.WorkspaceRect.Contains(cell)) { hit = true; break; }
                    if (hit) issues.Add($"'{c.name}' passes through '{r.name}'.");
                }
                foreach (var cell in c.cells)
                {
                    if (cellOwner.TryGetValue(cell, out var other) && other != c)
                    {
                        if (reportedPairs.Add((other, c))) issues.Add($"'{c.name}' crosses '{other.name}' at {cell.x},{cell.y}.");
                    }
                    else cellOwner[cell] = c;
                }
                if ((c.roomA != null || c.roomB != null) && !c.HasRoute)
                    issues.Add($"'{c.name}' route is incomplete (missing room or door index).");
                else if (c.HasRoute)
                {
                    if (!c.IsCurrentRouteValid(out var reason))
                        issues.Add($"'{c.name}' auto route is not valid: {reason}. Use Reroute on the corridor or move the rooms.");
                    foreach (var end in new[] { (c.roomA, c.doorA), (c.roomB, c.doorB) })
                    {
                        if (!ManualCorridor.TryGetDoor(end.Item1, end.Item2, out var door)) continue;
                        var key = (end.Item1, door);
                        if (doorUsers.TryGetValue(key, out var first) && first != c)
                            issues.Add($"Door {door} of '{end.Item1.name}' is used by both '{first.name}' and '{c.name}'.");
                        else doorUsers[key] = c;
                    }
                }
            }
            return issues;
        }

        public static void SaveScene(Component context)
        {
            var scene = context != null ? context.gameObject.scene : EditorSceneManager.GetActiveScene();
            if (!scene.IsValid()) return;
            EditorSceneManager.SaveScene(scene);
        }

        public static void Frame(GameObject go)
        {
            if (go == null) return;
            Selection.activeGameObject = go;
            var view = SceneView.lastActiveSceneView;
            if (view != null) view.FrameSelected();
        }
    }
}
