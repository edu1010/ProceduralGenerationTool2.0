using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms
{
    /// <summary>Outcome of a corridor route request.</summary>
    public enum ManualRouteStatus
    {
        Success = 0,
        /// <summary>Rooms / doors are missing, invalid, on the same room or outside the workspace.</summary>
        InvalidEndpoints = 1,
        /// <summary>The cell in front of the first door is blocked (room, corridor or another door) or the door is already in use.</summary>
        StartBlocked = 2,
        /// <summary>Same as <see cref="StartBlocked"/> for the second door.</summary>
        EndBlocked = 3,
        /// <summary>The bounded search area was exhausted without reaching the second door.</summary>
        NoPath = 4,
        /// <summary>The search hit its expansion budget before finding a route.</summary>
        SearchLimit = 5,
    }

    /// <summary>How a successful route was obtained.</summary>
    public enum ManualRouteShape
    {
        None = 0,
        /// <summary>The corridor's current cells were still valid and were left untouched.</summary>
        Kept = 1,
        /// <summary>A straight or single-turn L path (the legacy shape) was free.</summary>
        LShape = 2,
        /// <summary>A bounded A* search found a detour.</summary>
        Searched = 3,
    }

    /// <summary>A door (existing or a wall slot that will become a door) on a room.</summary>
    public struct ManualDoorRef : IEquatable<ManualDoorRef>
    {
        public ManualRoom room;
        public ManualRoomDoor door;

        public ManualDoorRef(ManualRoom room, ManualRoomDoor door)
        {
            this.room = room;
            this.door = door;
        }

        public bool IsValid => room != null && room.IsDoorValid(door);
        public bool Exists => room != null && room.IndexOfDoor(door) >= 0;
        public ManualRouteEndpoint Endpoint => ManualRouteEndpoint.FromDoor(room, door);

        public bool Equals(ManualDoorRef other) => room == other.room && door.Equals(other.door);
        public override bool Equals(object obj) => obj is ManualDoorRef other && Equals(other);
        public override int GetHashCode() => ((room != null ? room.GetInstanceID() : 0) * 397) ^ door.GetHashCode();
        public override string ToString() => room != null ? $"'{room.name}' {door}" : "(no room)";
    }

    /// <summary>One end of a corridor: the first cell outside a door and the wall side the door is on.</summary>
    public struct ManualRouteEndpoint
    {
        /// <summary>Workspace cell in front of the door (first / last corridor cell).</summary>
        public Vector2Int outside;
        /// <summary>Wall side of the door. The corridor leaves the room along this side's normal.</summary>
        public ManualRoomSide side;

        public ManualRouteEndpoint(Vector2Int outside, ManualRoomSide side)
        {
            this.outside = outside;
            this.side = side;
        }

        public static ManualRouteEndpoint FromDoor(ManualRoom room, ManualRoomDoor door) =>
            new ManualRouteEndpoint(room.DoorOutsideCell(door), door.side);

        public override string ToString() => $"{side} door (cell {outside.x},{outside.y})";
    }

    /// <summary>Search limits and costs. Use <see cref="Default"/>; zero / negative fields fall back to defaults.</summary>
    public struct ManualRouteSettings
    {
        /// <summary>Cells added around the bounding box of both doors; the search never leaves that area.</summary>
        public int margin;
        /// <summary>Maximum number of search states expanded before giving up.</summary>
        public int maxExpansions;
        /// <summary>Cost of one corridor cell.</summary>
        public int stepCost;
        /// <summary>Extra cost of a turn (clamped below <see cref="stepCost"/> so routes never touch themselves).</summary>
        public int turnCost;

        public const int DefaultMargin = 12;
        public const int DefaultMaxExpansions = 60000;

        public static ManualRouteSettings Default => new ManualRouteSettings
        {
            margin = DefaultMargin, maxExpansions = DefaultMaxExpansions, stepCost = 10, turnCost = 6,
        };

        internal ManualRouteSettings Sanitized()
        {
            var s = this;
            if (s.stepCost <= 0) s.stepCost = 10;
            if (s.maxExpansions <= 0) s.maxExpansions = DefaultMaxExpansions;
            s.margin = Mathf.Clamp(s.margin, 0, 512);
            s.turnCost = Mathf.Clamp(s.turnCost, 0, s.stepCost - 1);
            return s;
        }
    }

    public struct ManualRouteResult
    {
        public ManualRouteStatus status;
        public ManualRouteShape shape;
        /// <summary>Route cells from the first door to the second (null on failure).</summary>
        public List<Vector2Int> cells;
        /// <summary>Human readable summary, suitable for status lines and notifications.</summary>
        public string message;
        /// <summary>Search states expanded (0 for kept / L-shaped routes).</summary>
        public int expanded;

        public bool Success => status == ManualRouteStatus.Success;
        public int CellCount => cells != null ? cells.Count : 0;
        public int Turns => ManualCorridorRouter.CountTurns(cells);

        public static ManualRouteResult Failure(ManualRouteStatus status, string message, int expanded = 0) =>
            new ManualRouteResult { status = status, shape = ManualRouteShape.None, cells = null, message = message, expanded = expanded };

        public static ManualRouteResult Succeeded(List<Vector2Int> cells, ManualRouteShape shape, string message, int expanded = 0) =>
            new ManualRouteResult { status = ManualRouteStatus.Success, shape = shape, cells = cells, message = message, expanded = expanded };
    }

    /// <summary>
    /// Cells a corridor may not use: room footprints (walls included), cells of other corridors and the cells in
    /// front of every door that is not one of the route's two ends (so a corridor never links into a foreign door).
    /// </summary>
    public sealed class ManualRouteObstacles
    {
        private readonly List<RectInt> rooms = new List<RectInt>();
        private readonly List<string> roomNames = new List<string>();
        private readonly Dictionary<Vector2Int, string> cells = new Dictionary<Vector2Int, string>();

        public int RoomCount => rooms.Count;
        public int CellCount => cells.Count;

        public void AddRoom(RectInt rect, string name = null)
        {
            rooms.Add(rect);
            roomNames.Add(string.IsNullOrEmpty(name) ? "a room" : $"room '{name}'");
        }

        /// <summary>Blocks a single cell. The first reason registered for a cell is kept.</summary>
        public void AddCell(Vector2Int cell, string reason = null)
        {
            if (!cells.ContainsKey(cell)) cells.Add(cell, string.IsNullOrEmpty(reason) ? "a blocked cell" : reason);
        }

        public bool IsBlocked(Vector2Int cell)
        {
            if (cells.ContainsKey(cell)) return true;
            for (int i = 0; i < rooms.Count; i++)
                if (rooms[i].Contains(cell)) return true;
            return false;
        }

        public bool IsBlocked(Vector2Int cell, out string reason)
        {
            if (cells.TryGetValue(cell, out reason)) return true;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (!rooms[i].Contains(cell)) continue;
                reason = roomNames[i];
                return true;
            }
            reason = null;
            return false;
        }

        /// <summary>
        /// Obstacles for routing between two doors of <paramref name="ws"/>. <paramref name="ignore"/> (the corridor being
        /// rerouted) does not block itself. Inactive rooms and corridors are ignored, like in <see cref="ManualRoomWorkspace.CollectDoorCells"/>.
        /// </summary>
        public static ManualRouteObstacles FromWorkspace(ManualRoomWorkspace ws, ManualCorridor ignore,
                                                         ManualRoom roomA, ManualRoomDoor doorA, ManualRoom roomB, ManualRoomDoor doorB)
        {
            var o = new ManualRouteObstacles();
            if (ws == null) return o;

            var rooms = ws.GetRooms();
            foreach (var room in rooms)
                if (room != null && room.isActiveAndEnabled) o.AddRoom(room.WorkspaceRect, room.name);

            // Corridors first, so a door already in use reports the corridor that uses it.
            foreach (var c in ws.GetCorridors())
            {
                if (c == null || c == ignore || !c.isActiveAndEnabled || c.cells == null) continue;
                foreach (var cell in c.cells) o.AddCell(cell, $"corridor '{c.name}'");
            }

            foreach (var room in rooms)
            {
                if (room == null || !room.isActiveAndEnabled) continue;
                foreach (var door in room.ValidDoors())
                {
                    if ((room == roomA && door.Equals(doorA)) || (room == roomB && door.Equals(doorB))) continue;
                    o.AddCell(room.DoorOutsideCell(door), $"the front of door {door} of '{room.name}'");
                }
            }
            return o;
        }
    }

    /// <summary>
    /// Deterministic corridor routing on the workspace grid. The legacy L path is used whenever it is free; otherwise a
    /// bounded A* over (cell, heading) states finds the cheapest route (length first, then few turns), preferring to leave
    /// and enter doors straight. Results only depend on the inputs (fixed neighbour order, insertion-order tie breaks).
    /// </summary>
    public static class ManualCorridorRouter
    {
        // Indexed like ManualRoomSide: South, East, North, West.
        private static readonly Vector2Int[] Dirs = ManualRoomGrid.SideNormals;

        public static ManualRouteResult Route(ManualRouteEndpoint from, ManualRouteEndpoint to, ManualRouteObstacles obstacles) =>
            Route(from, to, obstacles, ManualRouteSettings.Default);

        public static ManualRouteResult Route(ManualRouteEndpoint from, ManualRouteEndpoint to, ManualRouteObstacles obstacles, ManualRouteSettings settings)
        {
            settings = settings.Sanitized();
            if (obstacles == null) obstacles = new ManualRouteObstacles();

            if (obstacles.IsBlocked(from.outside, out string why))
                return ManualRouteResult.Failure(ManualRouteStatus.StartBlocked,
                    $"The cell in front of the first door ({from.outside.x},{from.outside.y}) is blocked by {why}.");
            if (obstacles.IsBlocked(to.outside, out why))
                return ManualRouteResult.Failure(ManualRouteStatus.EndBlocked,
                    $"The cell in front of the second door ({to.outside.x},{to.outside.y}) is blocked by {why}.");

            if (from.outside == to.outside)
                return ManualRouteResult.Succeeded(new List<Vector2Int> { from.outside }, ManualRouteShape.LShape,
                    "The doors share their corridor cell.");

            // 1. Legacy L (door axis first), 2. the other L, 3. bounded search.
            bool doorAxisX = from.side == ManualRoomSide.East || from.side == ManualRoomSide.West;
            var l = BuildLPath(from.outside, doorAxisX, to.outside);
            if (IsClear(l, obstacles)) return ManualRouteResult.Succeeded(l, ManualRouteShape.LShape, Describe(l, "L-shaped"));
            l = BuildLPath(from.outside, !doorAxisX, to.outside);
            if (IsClear(l, obstacles)) return ManualRouteResult.Succeeded(l, ManualRouteShape.LShape, Describe(l, "L-shaped"));

            return Search(from, to, obstacles, settings);
        }

        /// <summary>Straight + one turn path between two cells. <paramref name="xFirst"/> chooses the first leg.</summary>
        public static List<Vector2Int> BuildLPath(Vector2Int from, bool xFirst, Vector2Int to)
        {
            var path = new List<Vector2Int>();
            var c = from;
            path.Add(c);
            for (int pass = 0; pass < 2; pass++)
            {
                bool alongX = (pass == 0) == xFirst;
                while (alongX ? c.x != to.x : c.y != to.y)
                {
                    if (alongX) c.x += c.x < to.x ? 1 : -1;
                    else c.y += c.y < to.y ? 1 : -1;
                    path.Add(c);
                }
            }
            return path;
        }

        /// <summary>
        /// True when <paramref name="cells"/> is a usable route: starts / ends in front of the two doors, is 4-connected,
        /// has no repeated cells, never touches itself (which would merge into junction pieces) and avoids the obstacles.
        /// </summary>
        public static bool IsRouteValid(IList<Vector2Int> cells, ManualRouteEndpoint from, ManualRouteEndpoint to,
                                        ManualRouteObstacles obstacles, out string reason)
        {
            if (cells == null || cells.Count == 0) { reason = "the corridor has no cells"; return false; }
            if (cells[0] != from.outside) { reason = "it does not start in front of the first door"; return false; }
            if (cells[cells.Count - 1] != to.outside) { reason = "it does not end in front of the second door"; return false; }

            var index = new Dictionary<Vector2Int, int>(cells.Count);
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                if (index.ContainsKey(c)) { reason = $"cell {c.x},{c.y} is used twice"; return false; }
                index.Add(c, i);
                if (i > 0 && Manhattan(cells[i - 1], c) != 1) { reason = $"cells {i - 1} and {i} are not adjacent"; return false; }
                if (obstacles != null && obstacles.IsBlocked(c, out string why)) { reason = $"cell {c.x},{c.y} is blocked by {why}"; return false; }
            }
            for (int i = 0; i < cells.Count; i++)
            {
                for (int d = 0; d < 4; d++)
                {
                    if (index.TryGetValue(cells[i] + Dirs[d], out int j) && Math.Abs(i - j) > 1)
                    {
                        reason = $"the route touches itself at {cells[i].x},{cells[i].y}";
                        return false;
                    }
                }
            }
            reason = null;
            return true;
        }

        public static int CountTurns(IList<Vector2Int> cells)
        {
            if (cells == null || cells.Count < 3) return 0;
            int turns = 0;
            for (int i = 2; i < cells.Count; i++)
                if (cells[i] - cells[i - 1] != cells[i - 1] - cells[i - 2]) turns++;
            return turns;
        }

        /// <summary>
        /// Checks a connection between two doors of a workspace (doors may be wall slots that are not doors yet) and
        /// returns the route a new corridor would get. Nothing is modified.
        /// </summary>
        public static ManualRouteResult PlanConnection(ManualRoomWorkspace ws, ManualDoorRef a, ManualDoorRef b,
                                                       ManualCorridor ignore = null, ManualRouteSettings? settings = null)
        {
            if (ws == null) return ManualRouteResult.Failure(ManualRouteStatus.InvalidEndpoints, "No workspace.");
            if (!a.IsValid || !b.IsValid)
                return ManualRouteResult.Failure(ManualRouteStatus.InvalidEndpoints, "Both ends must be wall cells (not corners) of a room.");
            if (a.room == b.room)
                return ManualRouteResult.Failure(ManualRouteStatus.InvalidEndpoints, "Pick doors on two different rooms.");
            if (a.room.Workspace != ws || b.room.Workspace != ws)
                return ManualRouteResult.Failure(ManualRouteStatus.InvalidEndpoints, "Both rooms must belong to the same workspace.");

            var claim = ws.FindCorridorUsingDoor(a.room, a.door, ignore);
            if (claim != null)
                return ManualRouteResult.Failure(ManualRouteStatus.StartBlocked, $"Door {a} is already used by corridor '{claim.name}'.");
            claim = ws.FindCorridorUsingDoor(b.room, b.door, ignore);
            if (claim != null)
                return ManualRouteResult.Failure(ManualRouteStatus.EndBlocked, $"Door {b} is already used by corridor '{claim.name}'.");

            var obstacles = ManualRouteObstacles.FromWorkspace(ws, ignore, a.room, a.door, b.room, b.door);
            return Route(a.Endpoint, b.Endpoint, obstacles, settings ?? ManualRouteSettings.Default);
        }

        // ------------------------------------------------------------------ search

        private struct HeapItem
        {
            public int f, h, g, seq;
            public long key;
        }

        private static ManualRouteResult Search(ManualRouteEndpoint from, ManualRouteEndpoint to, ManualRouteObstacles obstacles, ManualRouteSettings s)
        {
            int minX = Math.Min(from.outside.x, to.outside.x) - s.margin;
            int maxX = Math.Max(from.outside.x, to.outside.x) + s.margin;
            int minY = Math.Min(from.outside.y, to.outside.y) - s.margin;
            int maxY = Math.Max(from.outside.y, to.outside.y) + s.margin;
            long height = (long)maxY - minY + 1;

            long Key(Vector2Int c, int dir) => (((long)c.x - minX) * height + ((long)c.y - minY)) * 4 + dir;
            Vector2Int CellOf(long key)
            {
                long cellIndex = key / 4;
                return new Vector2Int(minX + (int)(cellIndex / height), minY + (int)(cellIndex % height));
            }

            var best = new Dictionary<long, int>();
            var parent = new Dictionary<long, long>();
            var heap = new List<HeapItem>();
            int seq = 0;

            int startDir = (int)from.side;             // leave the first room straight out
            int entryDir = ((int)to.side + 2) % 4;     // heading that enters the second door straight
            long startKey = Key(from.outside, startDir);
            int h0 = s.stepCost * Manhattan(from.outside, to.outside);
            best[startKey] = 0;
            Push(heap, new HeapItem { f = h0, h = h0, g = 0, seq = seq++, key = startKey });

            int bestTotal = int.MaxValue;
            long bestKey = -1;
            int expanded = 0;
            bool limited = false;

            while (heap.Count > 0)
            {
                var item = Pop(heap);
                if (item.f >= bestTotal) break;                                   // consistent heuristic: nothing cheaper remains
                if (best.TryGetValue(item.key, out int known) && item.g > known) continue; // stale entry
                if (++expanded > s.maxExpansions) { limited = true; break; }

                var cell = CellOf(item.key);
                int dir = (int)(item.key % 4);
                if (cell == to.outside)
                {
                    int total = item.g + (dir == entryDir ? 0 : s.turnCost);
                    if (total < bestTotal) { bestTotal = total; bestKey = item.key; }
                    continue; // a route never passes through its own end cell
                }

                for (int k = 0; k < 3; k++) // straight, left, right (no reversing)
                {
                    int nd = k == 0 ? dir : k == 1 ? (dir + 1) % 4 : (dir + 3) % 4;
                    var nc = cell + Dirs[nd];
                    if (nc.x < minX || nc.x > maxX || nc.y < minY || nc.y > maxY) continue;
                    if (obstacles.IsBlocked(nc)) continue;
                    int ng = item.g + s.stepCost + (nd == dir ? 0 : s.turnCost);
                    long nk = Key(nc, nd);
                    if (best.TryGetValue(nk, out int old) && old <= ng) continue;
                    best[nk] = ng;
                    parent[nk] = item.key;
                    int h = s.stepCost * Manhattan(nc, to.outside);
                    Push(heap, new HeapItem { f = ng + h, h = h, g = ng, seq = seq++, key = nk });
                }
            }

            if (bestKey < 0)
            {
                return limited
                    ? ManualRouteResult.Failure(ManualRouteStatus.SearchLimit,
                        $"Route search stopped after {s.maxExpansions} steps. Move the rooms closer or clear the way between the doors.", expanded)
                    : ManualRouteResult.Failure(ManualRouteStatus.NoPath,
                        $"No route within {s.margin} cells of the doors avoids the rooms, other corridors and other doors.", expanded);
            }

            var path = new List<Vector2Int>();
            long key = bestKey;
            for (int guard = 0; guard <= best.Count; guard++)
            {
                path.Add(CellOf(key));
                if (key == startKey) break;
                if (!parent.TryGetValue(key, out key)) { path.Clear(); break; }
            }
            path.Reverse();

            if (!IsRouteValid(path, from, to, obstacles, out string invalid))
                return ManualRouteResult.Failure(ManualRouteStatus.NoPath, "No valid route found (" + invalid + ").", expanded);
            return ManualRouteResult.Succeeded(path, ManualRouteShape.Searched, Describe(path, "Detour"), expanded);
        }

        private static bool IsClear(List<Vector2Int> path, ManualRouteObstacles obstacles)
        {
            foreach (var c in path)
                if (obstacles.IsBlocked(c)) return false;
            return true;
        }

        private static string Describe(List<Vector2Int> path, string kind)
        {
            int turns = CountTurns(path);
            return $"{kind} route: {path.Count} cell(s), {turns} turn(s).";
        }

        private static int Manhattan(Vector2Int a, Vector2Int b) => Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y);

        private static bool Less(HeapItem a, HeapItem b)
        {
            if (a.f != b.f) return a.f < b.f;
            if (a.h != b.h) return a.h < b.h;
            return a.seq < b.seq;
        }

        private static void Push(List<HeapItem> heap, HeapItem item)
        {
            heap.Add(item);
            int i = heap.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) / 2;
                if (!Less(heap[i], heap[p])) break;
                var t = heap[i]; heap[i] = heap[p]; heap[p] = t;
                i = p;
            }
        }

        private static HeapItem Pop(List<HeapItem> heap)
        {
            var top = heap[0];
            int last = heap.Count - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, m = i;
                if (l < heap.Count && Less(heap[l], heap[m])) m = l;
                if (r < heap.Count && Less(heap[r], heap[m])) m = r;
                if (m == i) break;
                var t = heap[i]; heap[i] = heap[m]; heap[m] = t;
                i = m;
            }
            return top;
        }
    }
}
