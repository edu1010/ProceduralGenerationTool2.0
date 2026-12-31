using UnityEngine;

/// <summary>
/// How cells outside the map are treated when counting neighbours.
/// </summary>
public enum CellularBorderMode
{
    /// <summary>Outside cells count as walls (original behaviour).</summary>
    Wall = 0,
    /// <summary>Outside cells count as floor (lets caves open towards the edges).</summary>
    Floor = 1,
    /// <summary>The map wraps around (toroidal).</summary>
    Wrap = 2,
    /// <summary>Outside cells copy the nearest in-map cell.</summary>
    Clamp = 3,
}

/// <summary>
/// What to do with disconnected floor regions (caves) after smoothing.
/// </summary>
public enum CellularClusterHandling
{
    /// <summary>Dig tunnels until every cave is connected (original behaviour).</summary>
    ConnectAll = 0,
    /// <summary>Keep only the largest cave and fill the rest with walls.</summary>
    KeepLargestOnly = 1,
    /// <summary>Leave caves disconnected.</summary>
    LeaveDisconnected = 2,
}

/// <summary>
/// Optional, reusable rule set for <see cref="CellularAutomata"/>.
/// When no rules asset is used, the automata keeps its original behaviour
/// (birth 5 / survival 4, outside counts as wall, ConnectAll).
/// The default values of a new asset reproduce that behaviour, except for
/// <see cref="forceBorderWalls"/>, which keeps the outer ring closed.
/// </summary>
[CreateAssetMenu(menuName = "Procedural Generation/Cellular Automata Rules", fileName = "CellularAutomataRules")]
public class CellularAutomataRules : ScriptableObject
{
    public const int MaxNeighbourCount = 9;

    [Header("Seed")]
    [Tooltip("Use a fixed seed so the same map is generated every time. The global random state is restored afterwards.")]
    public bool useFixedSeed = false;
    public int seed = 12345;

    [Header("Initial noise")]
    [Tooltip("Use the fill rate below instead of the one on the CellularAutomata component.")]
    public bool overrideFillRate = false;
    [Range(0f, 1f)] public float fillRate = 0.545f;

    [Header("Smoothing")]
    [Tooltip("Use the step count below instead of nSteps on the CellularAutomata component.")]
    public bool overrideSteps = false;
    [Min(0)] public int smoothingSteps = 1;

    [Tooltip("A floor cell becomes a wall when it has at least this many wall neighbours. Original value: 5.")]
    [Range(0, MaxNeighbourCount)] public int birthThreshold = 5;

    [Tooltip("A wall cell stays a wall when it has at least this many wall neighbours. Original value: 4.")]
    [Range(0, MaxNeighbourCount)] public int survivalThreshold = 4;

    [Tooltip("Count the cell itself as part of its 3x3 neighbourhood (original behaviour: on). When off, the maximum count is 8.")]
    public bool countCenterCell = true;

    [Header("Borders")]
    [Tooltip("How cells outside the map are treated when counting neighbours.")]
    public CellularBorderMode outOfBoundsMode = CellularBorderMode.Wall;

    [Tooltip("Keep the outer ring of the map as walls after every smoothing step so the level stays closed.")]
    public bool forceBorderWalls = true;

    [Header("Caves")]
    [Tooltip("Floor regions smaller than this many cells are filled with walls before handling caves. 0 disables it.")]
    [Min(0)] public int minCaveSize = 0;

    [Tooltip("What to do with disconnected caves.")]
    public CellularClusterHandling clusterHandling = CellularClusterHandling.ConnectAll;

    [Tooltip("Upper bound for tunnel merges (safety limit). 0 = automatic (number of caves found).")]
    [Min(0)] public int maxMergeIterations = 0;

    private void OnValidate()
    {
        birthThreshold = Mathf.Clamp(birthThreshold, 0, MaxNeighbourCount);
        survivalThreshold = Mathf.Clamp(survivalThreshold, 0, MaxNeighbourCount);
        smoothingSteps = Mathf.Max(0, smoothingSteps);
        minCaveSize = Mathf.Max(0, minCaveSize);
        maxMergeIterations = Mathf.Max(0, maxMergeIterations);
    }

    /// <summary>Short human-readable description, used by the inspector.</summary>
    public string Describe()
    {
        return $"B{birthThreshold}/S{survivalThreshold}{(countCenterCell ? " (incl. centre)" : "")}, " +
               $"outside = {outOfBoundsMode}, border walls = {(forceBorderWalls ? "forced" : "free")}, " +
               $"caves = {clusterHandling}{(minCaveSize > 0 ? $", min cave {minCaveSize}" : "")}";
    }
}
