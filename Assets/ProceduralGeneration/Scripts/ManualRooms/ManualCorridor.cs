using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms
{
    /// <summary>
    /// Corridor made of workspace cells. Straight / corner pieces and their rotations are derived from the
    /// neighbouring corridor cells and from adjacent room doors (legacy NodeInfoToCollapse conventions).
    /// When both rooms are assigned, <see cref="TryReroute(bool)"/> keeps / finds a path between their doors that avoids
    /// rooms, other corridors and other doors (<see cref="ManualCorridorRouter"/>).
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

        [NonSerialized] private ManualRouteResult lastRoute;
        [NonSerialized] private bool hasLastRoute;

        /// <summary>True once <see cref="TryReroute"/> ran since the last domain reload.</summary>
        public bool HasLastRoute => hasLastRoute;
        /// <summary>Result of the last <see cref="TryReroute"/> (not serialized).</summary>
        public ManualRouteResult LastRoute => lastRoute;

        /// <summary>True when this corridor references <paramref name="door"/> of <paramref name="room"/> as one of its ends.</summary>
        public bool UsesDoor(ManualRoom room, ManualRoomDoor door)
        {
            if (room == null) return false;
            if (roomA == room && TryGetDoor(roomA, doorA, out var a) && a.Equals(door)) return true;
            return roomB == room && TryGetDoor(roomB, doorB, out var b) && b.Equals(door);
        }

        public bool TryGetRouteEndpoints(out ManualRouteEndpoint from, out ManualRouteEndpoint to)
        {
            from = to = default;
            if (!HasRoute) return false;
            TryGetDoor(roomA, doorA, out var a);
            TryGetDoor(roomB, doorB, out var b);
            from = ManualRouteEndpoint.FromDoor(roomA, a);
            to = ManualRouteEndpoint.FromDoor(roomB, b);
            return true;
        }

        /// <summary>Rooms, other corridors and foreign door fronts of the workspace (this corridor excluded).</summary>
        public ManualRouteObstacles BuildRouteObstacles()
        {
            TryGetDoor(roomA, doorA, out var a);
            TryGetDoor(roomB, doorB, out var b);
            return ManualRouteObstacles.FromWorkspace(Workspace, this, roomA, a, roomB, b);
        }

        /// <summary>True when the current <see cref="cells"/> still connect both doors without crossing anything (either direction).</summary>
        public bool IsCurrentRouteValid(out string reason)
        {
            if (!TryGetRouteEndpoints(out var from, out var to))
            {
                reason = "the route is incomplete";
                return false;
            }
            var obstacles = BuildRouteObstacles();
            if (ManualCorridorRouter.IsRouteValid(cells, from, to, obstacles, out reason)) return true;
            if (cells != null && cells.Count > 0)
            {
                var reversed = new List<Vector2Int>(cells);
                reversed.Reverse();
                if (ManualCorridorRouter.IsRouteValid(reversed, to, from, obstacles, out _))
                {
                    reason = null;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Updates <see cref="cells"/> from the assigned doors. Current cells that are still a valid route are kept
        /// (stable, no piece churn) unless <paramref name="force"/> is set. On failure the previous cells are left
        /// untouched and the failure is returned (and stored in <see cref="LastRoute"/>).
        /// </summary>
        public ManualRouteResult TryReroute(bool force = false) => TryReroute(force, ManualRouteSettings.Default);

        public ManualRouteResult TryReroute(bool force, ManualRouteSettings settings)
        {
            ManualRouteResult result;
            if (!TryGetRouteEndpoints(out var from, out var to))
            {
                result = ManualRouteResult.Failure(ManualRouteStatus.InvalidEndpoints,
                    "Route incomplete: assign two different rooms and valid door indices.");
            }
            else if (!force && IsCurrentRouteValid(out _))
            {
                result = ManualRouteResult.Succeeded(new List<Vector2Int>(cells), ManualRouteShape.Kept, "Current route is still valid.");
            }
            else
            {
                result = ManualCorridorRouter.Route(from, to, BuildRouteObstacles(), settings);
                if (result.Success)
                {
                    cells = new List<Vector2Int>(result.cells);
                }
                else if (cells != null && cells.Count > 0)
                {
                    result.message += " The previous cells were kept.";
                }
            }
            lastRoute = result;
            hasLastRoute = true;
            return result;
        }

        /// <summary>
        /// Same as <c>TryReroute(false).Success</c>. Before the routing update this always replaced the cells with an
        /// L path; now valid cells are kept, detours are searched and failures leave the cells unchanged.
        /// </summary>
        public bool Reroute() => TryReroute(false).Success;

        /// <summary>L-shaped path, leaving along the door axis first (legacy shape, not checked against obstacles).</summary>
        public static List<Vector2Int> BuildLPath(Vector2Int from, ManualRoomSide fromSide, Vector2Int to) =>
            ManualCorridorRouter.BuildLPath(from, fromSide == ManualRoomSide.East || fromSide == ManualRoomSide.West, to);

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
