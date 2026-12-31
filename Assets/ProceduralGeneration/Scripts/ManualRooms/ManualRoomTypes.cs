using System;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms
{
    /// <summary>Kind of a generated piece. Mirrors the categories of <see cref="LevelPrefabs"/>.</summary>
    public enum ManualPieceKind
    {
        Floor = 0,
        Wall = 1,
        Corner = 2,
        Door = 3,
        Corridor = 4,
        CorridorCorner = 5,
    }

    /// <summary>Side of a rectangular room. South = -Z, North = +Z, West = -X, East = +X (workspace space).</summary>
    public enum ManualRoomSide
    {
        South = 0,
        East = 1,
        North = 2,
        West = 3,
    }

    /// <summary>A door on a room wall. <see cref="offset"/> is the cell index along the side (corners excluded).</summary>
    [Serializable]
    public struct ManualRoomDoor : IEquatable<ManualRoomDoor>
    {
        public ManualRoomSide side;
        [Min(1)] public int offset;

        public ManualRoomDoor(ManualRoomSide side, int offset)
        {
            this.side = side;
            this.offset = offset;
        }

        public bool Equals(ManualRoomDoor other) => side == other.side && offset == other.offset;
        public override bool Equals(object obj) => obj is ManualRoomDoor other && Equals(other);
        public override int GetHashCode() => ((int)side * 397) ^ offset;
        public override string ToString() => side + " " + offset;
    }

    /// <summary>Optional per-element prefab choices. Empty slots fall back to the workspace <see cref="LevelPrefabs"/>.</summary>
    [Serializable]
    public class ManualPrefabOverrides
    {
        public GameObject floor;
        public GameObject wall;
        public GameObject corner;
        public GameObject door;
        public GameObject corridor;
        public GameObject corridorCorner;

        public GameObject Get(ManualPieceKind kind)
        {
            switch (kind)
            {
                case ManualPieceKind.Floor: return floor;
                case ManualPieceKind.Wall: return wall;
                case ManualPieceKind.Corner: return corner;
                case ManualPieceKind.Door: return door;
                case ManualPieceKind.Corridor: return corridor;
                default: return corridorCorner;
            }
        }

        public static string FieldName(ManualPieceKind kind)
        {
            switch (kind)
            {
                case ManualPieceKind.Floor: return nameof(floor);
                case ManualPieceKind.Wall: return nameof(wall);
                case ManualPieceKind.Corner: return nameof(corner);
                case ManualPieceKind.Door: return nameof(door);
                case ManualPieceKind.Corridor: return nameof(corridor);
                default: return nameof(corridorCorner);
            }
        }
    }

    /// <summary>Prefab swap for one cell of an element (takes precedence over overrides and palette).</summary>
    [Serializable]
    public struct ManualCellOverride
    {
        public Vector2Int cell;
        public ManualPieceKind kind;
        public GameObject prefab;
    }

    /// <summary>A desired piece, produced by an element layout.</summary>
    public struct ManualPieceSpec
    {
        public ManualPieceKind kind;
        /// <summary>Cell in the element's local cell space.</summary>
        public Vector2Int cell;
        /// <summary>Yaw in degrees, using the legacy NodeInfoToCollapse rotation conventions.</summary>
        public float yaw;

        public ManualPieceSpec(ManualPieceKind kind, Vector2Int cell, float yaw)
        {
            this.kind = kind;
            this.cell = cell;
            this.yaw = yaw;
        }
    }

    /// <summary>Ownership record of a generated piece. Only objects listed here are ever modified or destroyed.</summary>
    [Serializable]
    public struct ManualPieceRecord
    {
        public GameObject instance;
        public GameObject sourcePrefab;
        public ManualPieceKind kind;
        public Vector2Int cell;
        public float yaw;
        /// <summary>Local position the piece was placed at. Pieces are only moved again when this changes (e.g. new cell size).</summary>
        public Vector3 localPosition;
    }

    public static class ManualRoomGrid
    {
        public static readonly Vector2Int[] SideNormals =
        {
            new Vector2Int(0, -1), // South
            new Vector2Int(1, 0),  // East
            new Vector2Int(0, 1),  // North
            new Vector2Int(-1, 0), // West
        };

        public static Vector2Int Normal(ManualRoomSide side) => SideNormals[(int)side];

        /// <summary>Deterministic, platform independent variant index.</summary>
        public static int VariantIndex(Vector2Int cell, ManualPieceKind kind, int seed, int count)
        {
            if (count <= 1) return 0;
            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ (uint)cell.x) * 16777619u;
                h = (h ^ (uint)cell.y) * 16777619u;
                h = (h ^ (uint)kind) * 16777619u;
                h = (h ^ (uint)seed) * 16777619u;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (int)(h % (uint)count);
            }
        }
    }
}
