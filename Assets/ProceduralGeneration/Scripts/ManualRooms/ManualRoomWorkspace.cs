using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms
{
    /// <summary>
    /// Root of a manually edited layout. Defines the cell grid and the shared <see cref="LevelPrefabs"/> palette.
    /// Rooms and corridors are children of this object; their pieces are placed in workspace-local space.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Procedural Generation/Manual Room Workspace")]
    public class ManualRoomWorkspace : MonoBehaviour
    {
        [Tooltip("Floor, wall, corner, door and corridor prefabs used by every room unless a room overrides them.")]
        public LevelPrefabs palette;

        [Tooltip("Size of one cell on X and Z (legacy grids use the floor prefab bounds).")]
        public Vector2 cellSize = Vector2.one;

        [Tooltip("Seed for picking variants when a palette slot has several prefabs.")]
        public int variantSeed;

        public Vector2 SafeCellSize => new Vector2(Mathf.Max(0.0001f, cellSize.x), Mathf.Max(0.0001f, cellSize.y));

        public Vector3 CellToLocal(Vector2Int cell) => CellToLocal((Vector2)cell);

        public Vector3 CellToLocal(Vector2 cell)
        {
            Vector2 cs = SafeCellSize;
            return new Vector3(cell.x * cs.x, 0f, cell.y * cs.y);
        }

        public Vector2Int LocalToCell(Vector3 local)
        {
            Vector2 cs = SafeCellSize;
            return new Vector2Int(Mathf.RoundToInt(local.x / cs.x), Mathf.RoundToInt(local.z / cs.y));
        }

        public Vector2Int WorldToCell(Vector3 world) => LocalToCell(transform.InverseTransformPoint(world));

        public List<ManualRoom> GetRooms()
        {
            var result = new List<ManualRoom>();
            GetComponentsInChildren(true, result);
            return result;
        }

        public List<ManualCorridor> GetCorridors()
        {
            var result = new List<ManualCorridor>();
            GetComponentsInChildren(true, result);
            return result;
        }

        /// <summary>All door cells (workspace cells) of every active room, used by corridors to orient their ends.</summary>
        public HashSet<Vector2Int> CollectDoorCells()
        {
            var cells = new HashSet<Vector2Int>();
            foreach (var room in GetRooms())
            {
                if (room == null || !room.isActiveAndEnabled) continue;
                foreach (var door in room.ValidDoors())
                    cells.Add(room.DoorWorkspaceCell(door));
            }
            return cells;
        }

        private void OnValidate()
        {
            cellSize = new Vector2(Mathf.Max(0.0001f, cellSize.x), Mathf.Max(0.0001f, cellSize.y));
        }
    }
}
