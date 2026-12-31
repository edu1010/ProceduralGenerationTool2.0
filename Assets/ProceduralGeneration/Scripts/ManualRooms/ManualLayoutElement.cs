using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.ManualRooms
{
    /// <summary>
    /// Shared data of a manually edited room or corridor: prefab choices and the ownership records of the
    /// pieces it generated. Pieces are only created / swapped / destroyed by the editor tooling, and only
    /// when they are listed in <see cref="pieces"/> and still parented under <see cref="generatedRoot"/>.
    /// Any other child (authored props, lights, events...) is never touched.
    /// </summary>
    public abstract class ManualLayoutElement : MonoBehaviour
    {
        public const string GeneratedRootName = "Generated Pieces";

        [Tooltip("Optional prefabs that replace the workspace palette for this element.")]
        public ManualPrefabOverrides overrides = new ManualPrefabOverrides();

        [Tooltip("Single-cell prefab swaps (set from the Manual Room Editor palette panel).")]
        public List<ManualCellOverride> cellOverrides = new List<ManualCellOverride>();

        [Tooltip("Added to the workspace seed when choosing between palette variants.")]
        public int variantSeed;

        [Tooltip("Legacy generator object this element was converted from (kept for reference, never modified).")]
        public GameObject convertedFrom;

        [SerializeField, HideInInspector] private Transform generatedRoot;
        [SerializeField, HideInInspector] private List<ManualPieceRecord> pieces = new List<ManualPieceRecord>();

        public Transform GeneratedRoot
        {
            get => generatedRoot;
            set => generatedRoot = value;
        }

        public List<ManualPieceRecord> Pieces
        {
            get
            {
                if (pieces == null) pieces = new List<ManualPieceRecord>();
                return pieces;
            }
        }

        public ManualRoomWorkspace Workspace => transform.parent != null ? transform.parent.GetComponentInParent<ManualRoomWorkspace>(true) : null;

        /// <summary>Desired pieces in element-local cell space.</summary>
        public abstract void BuildLayout(List<ManualPieceSpec> output);

        /// <summary>Local position (relative to this element's transform) of an element-local cell.</summary>
        public virtual Vector3 CellToElementLocal(Vector2Int cell)
        {
            var ws = Workspace;
            Vector2 cs = ws != null ? ws.SafeCellSize : Vector2.one;
            return new Vector3(cell.x * cs.x, 0f, cell.y * cs.y);
        }

        public bool TryGetRecord(GameObject instance, out ManualPieceRecord record)
        {
            foreach (var r in Pieces)
            {
                if (r.instance != null && r.instance == instance)
                {
                    record = r;
                    return true;
                }
            }
            record = default;
            return false;
        }

        public bool TryGetCellOverride(Vector2Int cell, ManualPieceKind kind, out GameObject prefab)
        {
            if (cellOverrides != null)
            {
                foreach (var o in cellOverrides)
                {
                    if (o.cell == cell && o.kind == kind && o.prefab != null)
                    {
                        prefab = o.prefab;
                        return true;
                    }
                }
            }
            prefab = null;
            return false;
        }

        /// <summary>Prefab used for a piece: cell swap, then element override, then workspace palette variant.</summary>
        public GameObject ResolvePrefab(ManualPieceKind kind, Vector2Int cell)
        {
            if (TryGetCellOverride(cell, kind, out var swapped)) return swapped;
            if (overrides != null)
            {
                var o = overrides.Get(kind);
                if (o != null) return o;
            }
            var ws = Workspace;
            var options = PaletteSlot(ws != null ? ws.palette : null, kind);
            if (options == null) return null;

            int valid = 0;
            foreach (var go in options) if (go != null) valid++;
            if (valid == 0) return null;
            int pick = ManualRoomGrid.VariantIndex(cell, kind, (ws != null ? ws.variantSeed : 0) + variantSeed, valid);
            foreach (var go in options)
            {
                if (go == null) continue;
                if (pick-- == 0) return go;
            }
            return null;
        }

        /// <summary>Prefab used for a slot when no per-cell information is available (first valid palette entry).</summary>
        public GameObject ResolveSlotPreview(ManualPieceKind kind)
        {
            if (overrides != null && overrides.Get(kind) != null) return overrides.Get(kind);
            var ws = Workspace;
            var options = PaletteSlot(ws != null ? ws.palette : null, kind);
            if (options == null) return null;
            foreach (var go in options) if (go != null) return go;
            return null;
        }

        public static GameObject[] PaletteSlot(LevelPrefabs palette, ManualPieceKind kind)
        {
            if (palette == null) return null;
            switch (kind)
            {
                case ManualPieceKind.Floor: return palette.Floor;
                case ManualPieceKind.Wall: return palette.Wall;
                case ManualPieceKind.Corner: return palette.Corner;
                case ManualPieceKind.Door: return palette.Door;
                case ManualPieceKind.Corridor: return palette.Corridor;
                default: return palette.CorridorCorner;
            }
        }

        public static string PaletteFieldName(ManualPieceKind kind)
        {
            switch (kind)
            {
                case ManualPieceKind.Floor: return nameof(LevelPrefabs.Floor);
                case ManualPieceKind.Wall: return nameof(LevelPrefabs.Wall);
                case ManualPieceKind.Corner: return nameof(LevelPrefabs.Corner);
                case ManualPieceKind.Door: return nameof(LevelPrefabs.Door);
                case ManualPieceKind.Corridor: return nameof(LevelPrefabs.Corridor);
                default: return nameof(LevelPrefabs.CorridorCorner);
            }
        }
    }
}
