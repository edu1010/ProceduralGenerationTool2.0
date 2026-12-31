using System.Collections.Generic;
using UnityEngine;

namespace TilesConPathFinding.Astar
{
    /// <summary>Result of one <see cref="RoomCorridorRouter.TryRoute"/> call.</summary>
    public enum CorridorSearchOutcome
    {
        /// <summary>A corridor was found.</summary>
        Found = 0,
        /// <summary>One of the rooms has no wall that can become a door (all outward cells blocked).</summary>
        NoDoorCandidates = 1,
        /// <summary>An earlier exhaustive search already proved the rooms cannot reach each other (no search run).</summary>
        KnownUnreachable = 2,
        /// <summary>The search explored every reachable cell without reaching the other room.</summary>
        Unreachable = 3,
        /// <summary>The search hit the expansion budget before finding a route.</summary>
        BudgetReached = 4,
    }

    /// <summary>A non-corner room wall whose single outward neighbour is a free cell.</summary>
    public struct CorridorDoorCandidate
    {
        public Nodo door;
        public Nodo outside;
        /// <summary>Direction from the door to <see cref="outside"/> (RoomCorridorRouter.Up/Down/Left/Right).</summary>
        public int direction;
        internal int sortKey;
    }

    /// <summary>A routed corridor: two doors plus the ordered corridor cells between them (doors excluded).</summary>
    public sealed class RoutedCorridor
    {
        public Nodo startDoor;
        public Nodo targetDoor;
        public readonly List<Nodo> cells = new List<Nodo>();
        public int turns;
    }

    /// <summary>
    /// Corridor router for the Connected Rooms generator.
    /// Works on a snapshot of the grid (one byte per cell) and runs a multi-source / multi-target A* with a binary
    /// heap over (cell, direction) states, so one search considers every suitable door of both rooms at once.
    /// Corridor cells may only touch their own previous/next cell or door: a corridor never runs next to another
    /// corridor, so every corridor cell renders as a straight or corner piece with the existing prefabs
    /// (no junctions are ever created).
    /// Obstacles only ever grow while routing, so a failed exhaustive search is cached and reused to skip later
    /// searches that cannot succeed.
    /// </summary>
    public sealed class RoomCorridorRouter
    {
        public const int Up = 0, Down = 1, Left = 2, Right = 3;
        /// <summary>Cost of one corridor cell.</summary>
        public const int StepCost = 10;
        /// <summary>Extra cost of a corner piece (kept below StepCost so routes never touch themselves).</summary>
        public const int TurnCost = 3;

        private static readonly int[] DirX = { 0, 0, -1, 1 };
        private static readonly int[] DirZ = { 1, -1, 0, 0 };
        private static readonly int[] Opposite = { Down, Up, Right, Left };

        private const byte Outside = 0;      // no node
        private const byte Free = 1;         // empty, walkable
        private const byte Reserved = 2;     // empty but touching a corridor: not walkable
        private const byte RoomCell = 3;     // room floor / wall / corner / door
        private const byte CorridorCell = 4; // existing corridor (or unknown occupied cell)

        private readonly Nodo[,] _grid;
        private readonly int _width;  // first grid index (x)
        private readonly int _height; // second grid index (z)
        private readonly byte[] _cells;

        private readonly int[] _g;
        private readonly int[] _parent;
        private readonly int[] _steps;
        private readonly int[] _stateStamp;
        private readonly int[] _closedStamp;
        private readonly int[] _targetStamp;
        private readonly int[] _targetIndex;
        private readonly int[] _reachedStamp;
        private int _searchId;

        private readonly StateHeap _open = new StateHeap();
        private readonly List<CorridorDoorCandidate> _sources = new List<CorridorDoorCandidate>();
        private readonly List<CorridorDoorCandidate> _targets = new List<CorridorDoorCandidate>();
        private readonly Dictionary<IndependentRoom, bool[]> _unreachableRegions = new Dictionary<IndependentRoom, bool[]>();

        /// <summary>Total A* states expanded by this router.</summary>
        public int TotalExpansions { get; private set; }
        /// <summary>Number of (cell, direction) states, the automatic search budget.</summary>
        public int StateCount => _g.Length;

        public RoomCorridorRouter(Nodo[,] grid, IEnumerable<IndependentRoom> rooms)
        {
            _grid = grid;
            _width = grid.GetLength(0);
            _height = grid.GetLength(1);
            int cellCount = _width * _height;
            _cells = new byte[cellCount];

            bool[] member = new bool[cellCount];
            if (rooms != null)
            {
                foreach (IndependentRoom room in rooms)
                {
                    if (room == null) continue;
                    MarkMembers(room.GetWalls(), member);
                    MarkMembers(room.GetCorner(), member);
                    MarkMembers(room.GetFloor(), member);
                }
            }

            for (int x = 0; x < _width; x++)
            {
                for (int z = 0; z < _height; z++)
                {
                    int i = Index(x, z);
                    Nodo n = grid[x, z];
                    if (n == null) _cells[i] = Outside;
                    else if (member[i]) _cells[i] = RoomCell;
                    else if (n.isEmpty) _cells[i] = Free;
                    else _cells[i] = IsRoomTile(n) ? RoomCell : CorridorCell;
                }
            }
            for (int i = 0; i < cellCount; i++)
            {
                if (_cells[i] == CorridorCell)
                    ReserveNeighbours(i);
            }

            int stateCount = cellCount * 4;
            _g = new int[stateCount];
            _parent = new int[stateCount];
            _steps = new int[stateCount];
            _stateStamp = new int[stateCount];
            _closedStamp = new int[stateCount];
            _targetStamp = new int[cellCount];
            _targetIndex = new int[cellCount];
            _reachedStamp = new int[cellCount];
        }

        /// <summary>True for an occupied node that is (or renders as) a corridor piece.</summary>
        public static bool IsCorridorNode(Nodo n)
        {
            if (n == null || n.isEmpty || n.nodeData == null) return false;
            TypeOfNodes t = n.nodeData.GetNodoType();
            return t == TypeOfNodes.Corridor || t == TypeOfNodes.CorridorCorner;
        }

        public static bool IsDoorNode(Nodo n)
        {
            return n != null && n.nodeData != null && n.nodeData.GetNodoType() == TypeOfNodes.Door;
        }

        private static bool IsRoomTile(Nodo n)
        {
            if (n.nodeData == null) return false;
            TypeOfNodes t = n.nodeData.GetNodoType();
            return t == TypeOfNodes.Floor || t == TypeOfNodes.Wall || t == TypeOfNodes.Corner || t == TypeOfNodes.Door;
        }

        /// <summary>Door candidates of <paramref name="room"/>, nearest to <paramref name="towards"/> first.</summary>
        public int CollectDoorCandidates(IndependentRoom room, RectInt bounds, RectInt towards,
                                         ICollection<Nodo> excludedDoors, List<CorridorDoorCandidate> into)
        {
            into.Clear();
            if (room == null) return 0;
            List<Nodo> walls = room.GetWalls();
            for (int w = 0; w < walls.Count; w++)
            {
                Nodo wall = walls[w];
                if (wall == null || !InGrid(wall.x, wall.z) || IsDoorNode(wall)) continue;
                if (excludedDoors != null && excludedDoors.Contains(wall)) continue;
                int dir = OutwardDirection(wall, bounds);
                if (dir < 0) continue;
                int ox = wall.x + DirX[dir], oz = wall.z + DirZ[dir];
                if (!InGrid(ox, oz) || _cells[Index(ox, oz)] != Free) continue;
                into.Add(new CorridorDoorCandidate
                {
                    door = wall,
                    outside = _grid[ox, oz],
                    direction = dir,
                    sortKey = DistanceToRect(ox, oz, towards),
                });
            }
            into.Sort(CompareCandidates);
            return into.Count;
        }

        private int CompareCandidates(CorridorDoorCandidate a, CorridorDoorCandidate b)
        {
            if (a.sortKey != b.sortKey) return a.sortKey.CompareTo(b.sortKey);
            return Index(a.door.x, a.door.z).CompareTo(Index(b.door.x, b.door.z));
        }

        /// <summary>
        /// Finds the cheapest corridor between any suitable door of <paramref name="from"/> and any suitable door of
        /// <paramref name="to"/>. Corridor cells avoid every room cell and every cell next to an existing corridor.
        /// </summary>
        /// <param name="maxCandidatesPerRoom">Door candidates used per room (nearest first). 0 = all.</param>
        /// <param name="maxExpansions">State expansions allowed. 0 = automatic (every state once).</param>
        /// <param name="maxCorridorLength">Maximum corridor cells. 0 = unlimited.</param>
        /// <param name="excludedDoors">Walls that must not be used as doors (e.g. from a rejected route).</param>
        public CorridorSearchOutcome TryRoute(IndependentRoom from, RectInt fromBounds, IndependentRoom to, RectInt toBounds,
                                              int maxCandidatesPerRoom, int maxExpansions, int maxCorridorLength,
                                              ICollection<Nodo> excludedDoors, out RoutedCorridor corridor)
        {
            corridor = null;
            CollectDoorCandidates(from, fromBounds, toBounds, excludedDoors, _sources);
            CollectDoorCandidates(to, toBounds, fromBounds, excludedDoors, _targets);
            if (_sources.Count == 0 || _targets.Count == 0)
                return CorridorSearchOutcome.NoDoorCandidates;
            if (IsKnownUnreachable(from, _targets) || IsKnownUnreachable(to, _sources))
                return CorridorSearchOutcome.KnownUnreachable;

            bool sourcesTruncated = Truncate(_sources, maxCandidatesPerRoom);
            Truncate(_targets, maxCandidatesPerRoom);
            bool cacheable = !sourcesTruncated && maxCorridorLength <= 0 && (excludedDoors == null || excludedDoors.Count == 0);
            int budget = maxExpansions > 0 ? maxExpansions : StateCount;

            NextSearch();
            int tMinX = toBounds.xMin - 1, tMinZ = toBounds.yMin - 1, tMaxX = toBounds.xMax, tMaxZ = toBounds.yMax;

            for (int t = 0; t < _targets.Count; t++)
            {
                int c = Index(_targets[t].outside.x, _targets[t].outside.z);
                if (_targetStamp[c] == _searchId) continue; // keep the nearest door for a shared cell
                _targetStamp[c] = _searchId;
                _targetIndex[c] = t;
            }
            for (int s = 0; s < _sources.Count; s++)
            {
                CorridorDoorCandidate src = _sources[s];
                int c = Index(src.outside.x, src.outside.z);
                int state = c * 4 + src.direction;
                if (_stateStamp[state] == _searchId) continue;
                _stateStamp[state] = _searchId;
                _g[state] = 0;
                _parent[state] = -1 - s;
                _steps[state] = 1;
                _reachedStamp[c] = _searchId;
                int h = DistanceToRect(src.outside.x, src.outside.z, tMinX, tMinZ, tMaxX, tMaxZ) * StepCost;
                _open.Push(h + GoalTurnPenalty(c, src.direction), h, state);
            }

            int expansions = 0;
            bool budgetReached = false;
            int goal = -1;
            while (_open.Count > 0)
            {
                int state = _open.Pop();
                if (_closedStamp[state] == _searchId) continue;
                _closedStamp[state] = _searchId;
                if (++expansions > budget)
                {
                    budgetReached = true;
                    break;
                }

                int cell = state >> 2;
                int dir = state & 3;
                if (_targetStamp[cell] == _searchId)
                {
                    goal = state;
                    break;
                }

                int x = cell / _height, z = cell - x * _height;
                for (int nd = 0; nd < 4; nd++)
                {
                    if (nd == Opposite[dir]) continue;
                    int nx = x + DirX[nd], nz = z + DirZ[nd];
                    if (!InGrid(nx, nz)) continue;
                    int nc = Index(nx, nz);
                    if (_cells[nc] != Free) continue;
                    int ns = nc * 4 + nd;
                    if (_closedStamp[ns] == _searchId) continue;
                    int nsteps = _steps[state] + 1;
                    if (maxCorridorLength > 0 && nsteps > maxCorridorLength) continue;
                    int ng = _g[state] + StepCost + (nd != dir ? TurnCost : 0);
                    if (_stateStamp[ns] == _searchId && ng >= _g[ns]) continue;
                    _stateStamp[ns] = _searchId;
                    _g[ns] = ng;
                    _parent[ns] = state;
                    _steps[ns] = nsteps;
                    _reachedStamp[nc] = _searchId;
                    int h = DistanceToRect(nx, nz, tMinX, tMinZ, tMaxX, tMaxZ) * StepCost;
                    _open.Push(ng + h + GoalTurnPenalty(nc, nd), h, ns);
                }
            }
            TotalExpansions += Mathf.Min(expansions, budget);
            _open.Clear();

            if (goal < 0)
            {
                if (budgetReached)
                    return CorridorSearchOutcome.BudgetReached;
                if (cacheable)
                    _unreachableRegions[from] = CopyReachedRegion();
                return CorridorSearchOutcome.Unreachable;
            }

            corridor = Reconstruct(goal);
            return CorridorSearchOutcome.Found;
        }

        /// <summary>Extra priority for reaching a target cell from a side (the last piece becomes a corner).</summary>
        private int GoalTurnPenalty(int cell, int travelDir)
        {
            if (_targetStamp[cell] != _searchId) return 0;
            int intoDoor = Opposite[_targets[_targetIndex[cell]].direction];
            return travelDir != intoDoor ? TurnCost : 0;
        }

        private RoutedCorridor Reconstruct(int goal)
        {
            RoutedCorridor result = new RoutedCorridor();
            int goalCell = goal >> 2;
            CorridorDoorCandidate target = _targets[_targetIndex[goalCell]];
            int s = goal;
            int turns = (goal & 3) != Opposite[target.direction] ? 1 : 0;
            while (true)
            {
                result.cells.Add(NodeAt(s >> 2));
                int p = _parent[s];
                if (p < 0)
                {
                    result.startDoor = _sources[-1 - p].door;
                    break;
                }
                if ((p & 3) != (s & 3)) turns++;
                s = p;
            }
            result.cells.Reverse();
            result.targetDoor = target.door;
            result.turns = turns;
            return result;
        }

        /// <summary>
        /// Checks that a route is buildable and renders with straight/corner pieces only: every cell is free, cells are
        /// 4-connected from the start door to the target door, and no cell touches anything else that renders as a
        /// corridor link (another cell of the same route, another corridor or another door).
        /// </summary>
        public bool Validate(RoutedCorridor route)
        {
            if (route == null || route.startDoor == null || route.targetDoor == null || route.cells.Count == 0)
                return false;
            if (!InGrid(route.startDoor.x, route.startDoor.z) || !InGrid(route.targetDoor.x, route.targetDoor.z))
                return false;
            int startIdx = Index(route.startDoor.x, route.startDoor.z);
            int targetIdx = Index(route.targetDoor.x, route.targetDoor.z);
            if (startIdx == targetIdx) return false;

            var order = new Dictionary<int, int>(route.cells.Count);
            for (int i = 0; i < route.cells.Count; i++)
            {
                Nodo n = route.cells[i];
                if (n == null || !InGrid(n.x, n.z)) return false;
                int idx = Index(n.x, n.z);
                if (_cells[idx] != Free || order.ContainsKey(idx)) return false;
                order[idx] = i;
            }

            int last = route.cells.Count - 1;
            for (int i = 0; i <= last; i++)
            {
                Nodo n = route.cells[i];
                int idx = Index(n.x, n.z);
                int prev = i == 0 ? startIdx : Index(route.cells[i - 1].x, route.cells[i - 1].z);
                int next = i == last ? targetIdx : Index(route.cells[i + 1].x, route.cells[i + 1].z);
                if (!Adjacent(idx, prev) || !Adjacent(idx, next)) return false;
                for (int d = 0; d < 4; d++)
                {
                    int nx = n.x + DirX[d], nz = n.z + DirZ[d];
                    if (!InGrid(nx, nz)) continue;
                    int ni = Index(nx, nz);
                    if (ni == prev || ni == next) continue;
                    if (order.ContainsKey(ni) || ni == startIdx || ni == targetIdx) return false;
                    if (_cells[ni] == CorridorCell || IsDoorNode(_grid[nx, nz])) return false;
                }
            }
            return true;
        }

        /// <summary>Records a built corridor in the snapshot so later routes keep their distance from it.</summary>
        public void MarkCorridor(RoutedCorridor route)
        {
            if (route == null) return;
            foreach (Nodo n in route.cells)
            {
                if (n != null && InGrid(n.x, n.z))
                    _cells[Index(n.x, n.z)] = CorridorCell;
            }
            foreach (Nodo n in route.cells)
            {
                if (n != null && InGrid(n.x, n.z))
                    ReserveNeighbours(Index(n.x, n.z));
            }
        }

        /// <summary>Number of walls of <paramref name="room"/> that can currently become a door.</summary>
        public int CountDoorCandidates(IndependentRoom room, RectInt bounds)
        {
            return CollectDoorCandidates(room, bounds, bounds, null, _sources);
        }

        /// <summary>Direction from a wall to the outside of its room, or -1 for corners / ambiguous walls.</summary>
        public static int OutwardDirection(Nodo wall, RectInt bounds)
        {
            int maxX = bounds.xMax - 1, maxZ = bounds.yMax - 1;
            bool left = wall.x == bounds.xMin, right = wall.x == maxX;
            bool down = wall.z == bounds.yMin, up = wall.z == maxZ;
            int sides = (left ? 1 : 0) + (right ? 1 : 0) + (down ? 1 : 0) + (up ? 1 : 0);
            if (sides != 1) return -1;
            if (up) return Up;
            if (down) return Down;
            return left ? Left : Right;
        }

        /// <summary>Manhattan gap (in empty cells) between two room rectangles. 0 = touching or overlapping.</summary>
        public static int GapBetween(RectInt a, RectInt b)
        {
            int dx = Mathf.Max(0, Mathf.Max(a.xMin - b.xMax, b.xMin - a.xMax));
            int dz = Mathf.Max(0, Mathf.Max(a.yMin - b.yMax, b.yMin - a.yMax));
            return dx + dz;
        }

        private bool IsKnownUnreachable(IndependentRoom room, List<CorridorDoorCandidate> otherCandidates)
        {
            if (!_unreachableRegions.TryGetValue(room, out bool[] region)) return false;
            for (int i = 0; i < otherCandidates.Count; i++)
            {
                if (region[Index(otherCandidates[i].outside.x, otherCandidates[i].outside.z)])
                    return false;
            }
            return true;
        }

        private bool[] CopyReachedRegion()
        {
            bool[] region = new bool[_reachedStamp.Length];
            for (int i = 0; i < region.Length; i++)
                region[i] = _reachedStamp[i] == _searchId;
            return region;
        }

        private static bool Truncate(List<CorridorDoorCandidate> list, int max)
        {
            if (max <= 0 || list.Count <= max) return false;
            list.RemoveRange(max, list.Count - max);
            return true;
        }

        private void NextSearch()
        {
            if (_searchId == int.MaxValue)
            {
                System.Array.Clear(_stateStamp, 0, _stateStamp.Length);
                System.Array.Clear(_closedStamp, 0, _closedStamp.Length);
                System.Array.Clear(_targetStamp, 0, _targetStamp.Length);
                System.Array.Clear(_reachedStamp, 0, _reachedStamp.Length);
                _searchId = 0;
            }
            _searchId++;
            _open.Clear();
        }

        private void ReserveNeighbours(int cell)
        {
            int x = cell / _height, z = cell - x * _height;
            for (int d = 0; d < 4; d++)
            {
                int nx = x + DirX[d], nz = z + DirZ[d];
                if (!InGrid(nx, nz)) continue;
                int ni = Index(nx, nz);
                if (_cells[ni] == Free) _cells[ni] = Reserved;
            }
        }

        private void MarkMembers(List<Nodo> nodes, bool[] member)
        {
            if (nodes == null) return;
            foreach (Nodo n in nodes)
            {
                if (n != null && InGrid(n.x, n.z))
                    member[Index(n.x, n.z)] = true;
            }
        }

        private static int DistanceToRect(int x, int z, RectInt r)
        {
            return DistanceToRect(x, z, r.xMin, r.yMin, r.xMax - 1, r.yMax - 1);
        }

        private static int DistanceToRect(int x, int z, int minX, int minZ, int maxX, int maxZ)
        {
            int dx = x < minX ? minX - x : (x > maxX ? x - maxX : 0);
            int dz = z < minZ ? minZ - z : (z > maxZ ? z - maxZ : 0);
            return dx + dz;
        }

        private bool Adjacent(int a, int b)
        {
            int ax = a / _height, az = a - ax * _height;
            int bx = b / _height, bz = b - bx * _height;
            return Mathf.Abs(ax - bx) + Mathf.Abs(az - bz) == 1;
        }

        private Nodo NodeAt(int cell)
        {
            int x = cell / _height;
            return _grid[x, cell - x * _height];
        }

        private bool InGrid(int x, int z) => x >= 0 && z >= 0 && x < _width && z < _height;
        private int Index(int x, int z) => x * _height + z;

        /// <summary>Binary min-heap ordered by (priority, heuristic, insertion order): deterministic tie-breaking.</summary>
        private sealed class StateHeap
        {
            private struct Entry
            {
                public int key, tie, seq, state;
            }

            private Entry[] _items = new Entry[256];
            private int _count;
            private int _nextSeq;

            public int Count => _count;

            public void Clear()
            {
                _count = 0;
                _nextSeq = 0;
            }

            public void Push(int key, int tie, int state)
            {
                if (_count == _items.Length)
                    System.Array.Resize(ref _items, _items.Length * 2);
                Entry e = new Entry { key = key, tie = tie, seq = _nextSeq++, state = state };
                int i = _count++;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (!Less(e, _items[p])) break;
                    _items[i] = _items[p];
                    i = p;
                }
                _items[i] = e;
            }

            public int Pop()
            {
                int result = _items[0].state;
                Entry last = _items[--_count];
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1;
                    if (l >= _count) break;
                    int r = l + 1;
                    int c = r < _count && Less(_items[r], _items[l]) ? r : l;
                    if (!Less(_items[c], last)) break;
                    _items[i] = _items[c];
                    i = c;
                }
                if (_count > 0) _items[i] = last;
                return result;
            }

            private static bool Less(Entry a, Entry b)
            {
                if (a.key != b.key) return a.key < b.key;
                if (a.tie != b.tie) return a.tie < b.tie;
                return a.seq < b.seq;
            }
        }
    }

    /// <summary>Union-find over room indices (path halving + union by size).</summary>
    public sealed class RoomUnionFind
    {
        private readonly int[] _parent;
        private readonly int[] _size;

        public RoomUnionFind(int count)
        {
            _parent = new int[count];
            _size = new int[count];
            for (int i = 0; i < count; i++)
            {
                _parent[i] = i;
                _size[i] = 1;
            }
            Components = count;
        }

        public int Components { get; private set; }

        public int Find(int i)
        {
            while (_parent[i] != i)
            {
                _parent[i] = _parent[_parent[i]];
                i = _parent[i];
            }
            return i;
        }

        public int SizeOf(int i) => _size[Find(i)];

        public bool Union(int a, int b)
        {
            a = Find(a);
            b = Find(b);
            if (a == b) return false;
            if (_size[a] < _size[b]) { int t = a; a = b; b = t; }
            _parent[b] = a;
            _size[a] += _size[b];
            Components--;
            return true;
        }

        public RoomUnionFind Clone()
        {
            RoomUnionFind copy = new RoomUnionFind(_parent.Length);
            System.Array.Copy(_parent, copy._parent, _parent.Length);
            System.Array.Copy(_size, copy._size, _size.Length);
            copy.Components = Components;
            return copy;
        }
    }
}
