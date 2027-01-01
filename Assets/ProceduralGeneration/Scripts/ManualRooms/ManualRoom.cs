using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms
{
    /// <summary>
    /// Rectangular room edited by the Manual Room Editor. Footprint = <see cref="size"/> cells starting at
    /// workspace cell <see cref="origin"/>. Perimeter cells are walls / corners / doors, inner cells are floor,
    /// matching the layout and rotations produced by the legacy RoomGenerator + NodeInfoToCollapse.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Procedural Generation/Manual Room")]
    public class ManualRoom : ManualLayoutElement
    {
        public const int MinimumSize = 3;

        [Tooltip("Workspace cell of the room's south-west corner.")]
        public Vector2Int origin;

        [Tooltip("Room footprint in cells (X = width, Y = depth along Z). Includes the walls.")]
        public Vector2Int size = new Vector2Int(6, 5);

        [Tooltip("Doors placed on the walls. Offset counts cells along the side (corners excluded).")]
        public List<ManualRoomDoor> doors = new List<ManualRoomDoor>();

        public int Width => Mathf.Max(MinimumSize, size.x);
        public int Depth => Mathf.Max(MinimumSize, size.y);

        public RectInt WorkspaceRect => new RectInt(origin.x, origin.y, Width, Depth);

        public int SideLength(ManualRoomSide side) =>
            side == ManualRoomSide.South || side == ManualRoomSide.North ? Width : Depth;

        public bool IsDoorValid(ManualRoomDoor door) => door.offset >= 1 && door.offset <= SideLength(door.side) - 2;

        /// <summary>Doors that fit the current footprint (duplicates removed). Invalid doors are kept in data but not built.</summary>
        public List<ManualRoomDoor> ValidDoors()
        {
            var result = new List<ManualRoomDoor>();
            if (doors == null) return result;
            foreach (var d in doors)
                if (IsDoorValid(d) && !result.Contains(d)) result.Add(d);
            return result;
        }

        /// <summary>Index of <paramref name="door"/> in <see cref="doors"/> (-1 when absent). Corridors reference doors by this index.</summary>
        public int IndexOfDoor(ManualRoomDoor door) => doors != null ? doors.IndexOf(door) : -1;

        public bool ContainsCell(Vector2Int workspaceCell) => WorkspaceRect.Contains(workspaceCell);

        /// <summary>Wall slot (door candidate, corners excluded) at a workspace cell of this room.</summary>
        public bool TryGetWallSlotAt(Vector2Int workspaceCell, out ManualRoomDoor slot)
        {
            slot = default;
            return ContainsCell(workspaceCell) && TryGetWallSlot(workspaceCell - origin, out slot);
        }

        public Vector2Int DoorLocalCell(ManualRoomDoor door)
        {
            switch (door.side)
            {
                case ManualRoomSide.South: return new Vector2Int(door.offset, 0);
                case ManualRoomSide.North: return new Vector2Int(door.offset, Depth - 1);
                case ManualRoomSide.West: return new Vector2Int(0, door.offset);
                default: return new Vector2Int(Width - 1, door.offset);
            }
        }

        public Vector2Int DoorWorkspaceCell(ManualRoomDoor door) => origin + DoorLocalCell(door);

        /// <summary>First cell outside the room in front of the door.</summary>
        public Vector2Int DoorOutsideCell(ManualRoomDoor door) => DoorWorkspaceCell(door) + ManualRoomGrid.Normal(door.side);

        /// <summary>Wall cell (not a corner) for a local cell, if any.</summary>
        public bool TryGetWallSlot(Vector2Int local, out ManualRoomDoor slot)
        {
            int w = Width, d = Depth;
            slot = default;
            bool onX = local.x == 0 || local.x == w - 1;
            bool onZ = local.y == 0 || local.y == d - 1;
            if (onX == onZ) return false; // interior or corner
            if (local.y == 0) slot = new ManualRoomDoor(ManualRoomSide.South, local.x);
            else if (local.y == d - 1) slot = new ManualRoomDoor(ManualRoomSide.North, local.x);
            else if (local.x == 0) slot = new ManualRoomDoor(ManualRoomSide.West, local.y);
            else slot = new ManualRoomDoor(ManualRoomSide.East, local.y);
            return true;
        }

        public override void BuildLayout(List<ManualPieceSpec> output)
        {
            int w = Width, d = Depth;
            var doorCells = new HashSet<Vector2Int>();
            foreach (var door in ValidDoors()) doorCells.Add(DoorLocalCell(door));

            for (int x = 0; x < w; x++)
            {
                for (int z = 0; z < d; z++)
                {
                    var cell = new Vector2Int(x, z);
                    bool west = x == 0, east = x == w - 1, south = z == 0, north = z == d - 1;

                    if ((west || east) && (south || north))
                    {
                        // Legacy corner yaws: SW 90, SE 0, NW 180, NE -90.
                        float yaw = south ? (west ? 90f : 0f) : (west ? 180f : -90f);
                        output.Add(new ManualPieceSpec(ManualPieceKind.Corner, cell, yaw));
                    }
                    else if (west || east || south || north)
                    {
                        // Legacy wall / door yaws: S 0, N 180, W 90, E -90.
                        float yaw = south ? 0f : north ? 180f : west ? 90f : -90f;
                        var kind = doorCells.Contains(cell) ? ManualPieceKind.Door : ManualPieceKind.Wall;
                        output.Add(new ManualPieceSpec(kind, cell, yaw));
                    }
                    else
                    {
                        output.Add(new ManualPieceSpec(ManualPieceKind.Floor, cell, 0f));
                    }
                }
            }
        }

        /// <summary>Snaps the transform to <see cref="origin"/> (height is kept). Rooms stay axis aligned to the workspace.</summary>
        public void ApplyPlacement()
        {
            var ws = Workspace;
            if (ws == null) return;
            // Computed in workspace space so rooms may also live in sub-folders of the workspace.
            Vector3 local = ws.CellToLocal(origin);
            local.y = ws.transform.InverseTransformPoint(transform.position).y;
            transform.position = ws.transform.TransformPoint(local);
            transform.rotation = ws.transform.rotation;
        }

        public bool IsPlacementApplied()
        {
            var ws = Workspace;
            if (ws == null) return true;
            Vector3 currentWs = ws.transform.InverseTransformPoint(transform.position);
            Vector3 expected = ws.CellToLocal(origin);
            return Mathf.Abs(currentWs.x - expected.x) < 0.001f && Mathf.Abs(currentWs.z - expected.z) < 0.001f &&
                   Quaternion.Angle(transform.rotation, ws.transform.rotation) < 0.01f;
        }

        private void OnValidate()
        {
            size = new Vector2Int(Mathf.Max(MinimumSize, size.x), Mathf.Max(MinimumSize, size.y));
            if (doors == null) doors = new List<ManualRoomDoor>();
        }
    }
}
