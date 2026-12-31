using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms
{
    /// <summary>
    /// Corridor made of workspace cells. Straight / corner pieces and their rotations are derived from the
    /// neighbouring corridor cells and from adjacent room doors (legacy NodeInfoToCollapse conventions).
    /// When both rooms are assigned, <see cref="Reroute"/> rebuilds an L-shaped path between their doors.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Procedural Generation/Manual Corridor")]
    public class ManualCorridor : ManualLayoutElement
    {
        [Tooltip("Workspace cells of the corridor.")]
        public List<Vector2Int> cells = new List<Vector2Int>();

        [Header("Auto routing (optional)")]
        public ManualRoom roomA;
        public int doorA;
        public ManualRoom roomB;
        public int doorB;

        public bool HasRoute => roomA != null && roomB != null && roomA != roomB &&
                                TryGetDoor(roomA, doorA, out _) && TryGetDoor(roomB, doorB, out _);

        public bool IsConnectedTo(ManualRoom room) => room != null && (roomA == room || roomB == room);

        public static bool TryGetDoor(ManualRoom room, int index, out ManualRoomDoor door)
        {
            door = default;
            if (room == null || room.doors == null || index < 0 || index >= room.doors.Count) return false;
            door = room.doors[index];
            return room.IsDoorValid(door);
        }

        /// <summary>Recomputes <see cref="cells"/> from the assigned doors. Returns false when the route is incomplete.</summary>
        public bool Reroute()
        {
            if (!HasRoute) return false;
            TryGetDoor(roomA, doorA, out var a);
            TryGetDoor(roomB, doorB, out var b);
            cells = BuildLPath(roomA.DoorOutsideCell(a), a.side, roomB.DoorOutsideCell(b));
            return true;
        }

        /// <summary>L-shaped path, leaving along the door axis first.</summary>
        public static List<Vector2Int> BuildLPath(Vector2Int from, ManualRoomSide fromSide, Vector2Int to)
        {
            var path = new List<Vector2Int>();
            var c = from;
            path.Add(c);
            bool xFirst = fromSide == ManualRoomSide.East || fromSide == ManualRoomSide.West;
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

        public void ApplyPlacement()
        {
            var ws = Workspace;
            if (ws == null) return;
            transform.position = ws.transform.position;
            transform.rotation = ws.transform.rotation;
        }

        public override void BuildLayout(List<ManualPieceSpec> output)
        {
            if (cells == null) return;
            var set = new HashSet<Vector2Int>(cells);
            var ws = Workspace;
            var doorCells = ws != null ? ws.CollectDoorCells() : new HashSet<Vector2Int>();
            var done = new HashSet<Vector2Int>();

            foreach (var cell in cells)
            {
                if (!done.Add(cell) || doorCells.Contains(cell)) continue;
                bool Linked(Vector2Int n) => set.Contains(n) || doorCells.Contains(n);
                bool right = Linked(cell + Vector2Int.right);
                bool left = Linked(cell + Vector2Int.left);
                bool up = Linked(cell + Vector2Int.up);   // +Z
                bool down = Linked(cell + Vector2Int.down); // -Z

                int count = (right ? 1 : 0) + (left ? 1 : 0) + (up ? 1 : 0) + (down ? 1 : 0);
                bool vertical = up || down;
                bool horizontal = left || right;

                if (count >= 3 || !(vertical && horizontal))
                {
                    // Straight (also used for dead ends and junctions). Legacy: along Z = -90, along X = 0.
                    bool alongZ = count >= 3 ? (up && down) && !(left && right) : vertical;
                    output.Add(new ManualPieceSpec(ManualPieceKind.Corridor, cell, alongZ ? -90f : 0f));
                }
                else
                {
                    // Legacy corridor corner yaws: left+up 0, left+down -90, right+up 90, right+down 180.
                    float yaw = left ? (up ? 0f : -90f) : (up ? 90f : 180f);
                    output.Add(new ManualPieceSpec(ManualPieceKind.CorridorCorner, cell, yaw));
                }
            }
        }
    }
}
