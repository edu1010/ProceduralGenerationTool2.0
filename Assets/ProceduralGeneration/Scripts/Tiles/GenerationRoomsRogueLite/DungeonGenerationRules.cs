using UnityEngine;

/// <summary>How many new rooms each room tries to spawn around it.</summary>
public enum DungeonBranchingMode
{
    /// <summary>Original: Random.Range(1, freeNeighbours) (max exclusive, so a room never fills all 4 sides).</summary>
    Legacy = 0,
    /// <summary>Random amount between minBranches and maxBranches (inclusive), limited by free cells.</summary>
    Range = 1,
}

/// <summary>Which doors are opened between rooms.</summary>
public enum DungeonConnectionMode
{
    /// <summary>Original: every pair of adjacent rooms is connected (many loops).</summary>
    AllAdjacent = 0,
    /// <summary>Only the room that spawned another one is connected to it (a tree: branches and dead ends).</summary>
    TreeOnly = 1,
    /// <summary>Tree connections plus extra adjacent connections with a probability.</summary>
    TreePlusLoops = 2,
}

/// <summary>Where the teleport ("T") room variant is placed.</summary>
public enum DungeonTeleportPlacement
{
    /// <summary>Original: no teleport variant is instantiated.</summary>
    None = 0,
    /// <summary>The reachable room farthest (in doors) from the start room.</summary>
    FarthestFromStart = 1,
    /// <summary>A random reachable room other than the start room.</summary>
    RandomRoom = 2,
}

/// <summary>
/// Optional rules for <see cref="DungeonGenerator"/>. Without a rules asset (assigned, or found at
/// Resources/<see cref="DungeonGenerator.DefaultRulesResourcePath"/>) the original algorithm is used.
/// </summary>
[CreateAssetMenu(menuName = "Procedural Generation/Dungeon Generation Rules", fileName = "DungeonGenerationRules")]
public class DungeonGenerationRules : ScriptableObject
{
    [Header("Seed")]
    [Tooltip("Use a fixed seed so the same layout is generated every time. The global random state is restored afterwards.")]
    public bool useFixedSeed = false;
    public int seed = 12345;

    [Header("Layout")]
    [Tooltip("Grid side = multiplier x number of rooms (original: 3). Smaller values give more compact dungeons.")]
    [Min(1)] public int gridSizeMultiplier = 3;

    [Tooltip("Distance in world units between room centres (original: 10).")]
    [Min(0.01f)] public float roomSpacing = 10f;

    [Header("Branching")]
    public DungeonBranchingMode branchingMode = DungeonBranchingMode.Legacy;
    [Tooltip("Range mode only: minimum new rooms spawned around each room.")]
    [Range(0, 4)] public int minBranches = 1;
    [Tooltip("Range mode only: maximum new rooms spawned around each room.")]
    [Range(0, 4)] public int maxBranches = 3;

    [Tooltip("If growth stops early, keep adding rooms next to existing ones until the requested amount is reached.")]
    public bool guaranteeRoomCount = true;

    [Header("Connections")]
    public DungeonConnectionMode connectionMode = DungeonConnectionMode.AllAdjacent;
    [Tooltip("TreePlusLoops only: chance to also open a door between two adjacent rooms that are not directly linked.")]
    [Range(0f, 1f)] public float loopChance = 0.25f;

    [Header("Special rooms")]
    public DungeonTeleportPlacement teleportPlacement = DungeonTeleportPlacement.None;

    private void OnValidate()
    {
        gridSizeMultiplier = Mathf.Max(1, gridSizeMultiplier);
        roomSpacing = Mathf.Max(0.01f, roomSpacing);
        minBranches = Mathf.Clamp(minBranches, 0, 4);
        maxBranches = Mathf.Clamp(maxBranches, minBranches, 4);
    }
}
