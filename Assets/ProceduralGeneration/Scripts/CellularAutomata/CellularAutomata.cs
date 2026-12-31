using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

using Random = UnityEngine.Random;
[ExecuteAlways]
public class CellularAutomata : MonoBehaviour
{
    /// <summary>Resources path of the CellularAutomataData asset that GameData also loads.</summary>
    public const string DefaultDataResourcePath = "New Cellular Automata Data";

    // Original rule: a floor cell becomes wall with > 4 walls (>= 5), a wall stays wall with >= 4.
    const int LegacyBirthThreshold = 5;
    const int LegacySurvivalThreshold = 4;

    int[,] _map;
    public int Width=40, Height=40;
    public int nSteps=1;
    public GameObject floor;
    public GameObject wall;
    public GameObject portal;
    bool portalCreated = false;

    [Range(0f, 1f)]
    public float FillRate= 0.545f;
    public int numberOfClusters => GetClusters(_clusterScratch).Count;
    private Color[] _randomColors ;
   public bool first = true;

    [SerializeField, HideInInspector] private GameObject parent;
    GameObject tempGB;
    public bool doUpdate=false;
    public List<GameObject> posibleEvent=new List<GameObject>();
    public List<GameObject> portalEvent=new List<GameObject>();

    [Header("Optional rules")]
    [Tooltip("Optional rules asset. Leave empty to keep the original generation behaviour.")]
    public CellularAutomataRules rules;

    [Tooltip("When no rules asset is assigned, use the rules referenced by the CellularAutomataData asset in Resources (if any).")]
    public bool useDataAssetRules = true;

    // Settings resolved for the current generation (legacy values when no rules are used).
    CellularAutomataRules _activeRules;
    int _birthThreshold = LegacyBirthThreshold;
    int _survivalThreshold = LegacySurvivalThreshold;
    bool _countCenterCell = true;
    CellularBorderMode _borderMode = CellularBorderMode.Wall;
    bool _forceBorderWalls = false;
    bool _warnedMissingPrefab = false;

    // Reused scratch collections (generation is synchronous, so sharing them is safe).
    readonly Queue<Vector2Int> _floodQueue = new Queue<Vector2Int>();
    readonly List<int> _clusterScratch = new List<int>();
    readonly HashSet<int> _clusterSeen = new HashSet<int>();

    /// <summary>Rules used by the last generation, or null when the original behaviour was used.</summary>
    public CellularAutomataRules ActiveRules => _activeRules;

    void instanciarMapa()
    {
        if (_map == null) return;
        int w = _map.GetLength(0);
        int h = _map.GetLength(1);
        for (int i = 0; i < w; i++)
        {
            for (int j = 0; j < h; j++)
            {
                Vector3 pos = new Vector3(i - w / 2 + 0.5f, j - h / 2 + 0.5f, 0);
                if (_map[i, j] == 1)
                {
                    tempGB = InstantiateCell(wall, pos);
                }
                else
                {
                    tempGB = InstantiateCell(floor, pos);
                    if (tempGB != null)
                        posibleEvent.Add(tempGB);
                    // Random.Range is evaluated first (as originally) to keep the same random sequence.
                    if (Random.Range(1, 10) > 5 && portalCreated == false && portal != null)
                    {
                        GameObject p = Instantiate(portal, pos, Quaternion.identity);
                        portalCreated = true;
                        portalEvent.Add(p);
                        p.transform.parent = parent.transform;
                    }
                    else
                    {
                        if (j > h - 2 && portalCreated == false && portal != null)
                        {
                            GameObject p = Instantiate(portal, pos, Quaternion.identity);
                            portalCreated = true;
                            portalEvent.Add(p);
                            p.transform.parent = parent.transform;
                        }
                    }
                }
                if (tempGB != null)
                    tempGB.transform.parent = parent.transform;

            }
        }
    }

    GameObject InstantiateCell(GameObject prefab, Vector3 pos)
    {
        if (prefab == null)
        {
            if (!_warnedMissingPrefab)
            {
                Debug.LogWarning($"[CellularAutomata] Floor or wall prefab is not assigned on '{name}'; those cells are skipped.", this);
                _warnedMissingPrefab = true;
            }
            return null;
        }
        return Instantiate(prefab, pos, Quaternion.identity);
    }

    public void InitAutomata()
    {
        InitAutomata(null);
    }

    public void InitAutomata(CellularAutomataRules generationRules)
    {
        ResolveRules(generationRules);

        bool useSeed = _activeRules != null && _activeRules.useFixedSeed;
        Random.State previousState = Random.state;
        if (useSeed)
            Random.InitState(_activeRules.seed);

        try
        {
            // Results of a previous generation are no longer valid.
            portalCreated = false;
            _warnedMissingPrefab = false;
            posibleEvent.Clear();
            portalEvent.Clear();

            SetRandomColors();
            FillMap();
            SmoothMap();
            FindClusters();
            ApplyCaveRules();

            first = true;
            doUpdate = true;
            UpdateMap();
        }
        finally
        {
            if (useSeed)
                Random.state = previousState;
        }
    }

    /// <summary>Resolves the rules for the next generation and caches their values.</summary>
    void ResolveRules(CellularAutomataRules generationRules)
    {
        _activeRules = generationRules != null ? generationRules : rules;
        if (_activeRules == null && useDataAssetRules)
        {
            CellularAutomataData data = Resources.Load<CellularAutomataData>(DefaultDataResourcePath);
            if (data != null)
                _activeRules = data.rules;
        }

        if (_activeRules != null)
        {
            _birthThreshold = _activeRules.birthThreshold;
            _survivalThreshold = _activeRules.survivalThreshold;
            _countCenterCell = _activeRules.countCenterCell;
            _borderMode = _activeRules.outOfBoundsMode;
            _forceBorderWalls = _activeRules.forceBorderWalls;
        }
        else
        {
            _birthThreshold = LegacyBirthThreshold;
            _survivalThreshold = LegacySurvivalThreshold;
            _countCenterCell = true;
            _borderMode = CellularBorderMode.Wall;
            _forceBorderWalls = false;
        }
    }

    int EffectiveSteps => _activeRules != null && _activeRules.overrideSteps ? _activeRules.smoothingSteps : nSteps;
    float EffectiveFillRate => _activeRules != null && _activeRules.overrideFillRate ? _activeRules.fillRate : FillRate;

    private void SetRandomColors()
    {
        _randomColors = new Color[128];
        for (int i = 0; i < _randomColors.Length; i++)
        {
            _randomColors[i] = new Color(Random.Range(0.0f, 1.0f), Random.Range(0.0f, 1.0f), Random.Range(0.0f, 1.0f), 1);
        }
    }

    private void SmoothMap()
    {
        int steps = EffectiveSteps;
        for (int i = 0; i < steps; i++)
        {
            DoSmoothstep();
        }
    }

    private void DoSmoothstep()
    {
        int[,] tempMap = new int[Width, Height];
        for (int i = 0; i < Width; i++)
        {
            for (int j = 0; j < Height; j++)
            {
                tempMap[i, j] = GetsFilledAutomata(i, j) ? 1 : 0;
            }
        }
        _map = tempMap;
        if (_forceBorderWalls)
            ForceBorderWalls();
    }

    private void ForceBorderWalls()
    {
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                if (x == 0 || x == Width - 1 || y == 0 || y == Height - 1)
                    _map[x, y] = 1;
            }
        }
    }

    private bool GetsFilledAutomata(int i, int j)
    {
        int nNeighbours = GetNumberNeighbours(i, j);
        if (_map[i, j] == 1)
            return nNeighbours >= _survivalThreshold;
        return nNeighbours >= _birthThreshold;
    }

    private int GetNumberNeighbours(int i, int j)
    {
        int nNeighbours = 0;
        for (int x = i - 1; x <= i + 1; x++)
        {
            for (int y = j - 1; y <= j + 1; y++)
            {
                if (!_countCenterCell && x == i && y == j)
                    continue;
                if (CountsAsWall(x, y))
                    nNeighbours++;
            }
        }
        return nNeighbours;
    }

    private bool CountsAsWall(int x, int y)
    {
        if (!OutsideMap(x, y))
            return _map[x, y] == 1;

        switch (_borderMode)
        {
            case CellularBorderMode.Floor:
                return false;
            case CellularBorderMode.Wrap:
                return _map[Mod(x, Width), Mod(y, Height)] == 1;
            case CellularBorderMode.Clamp:
                return _map[Mathf.Clamp(x, 0, Width - 1), Mathf.Clamp(y, 0, Height - 1)] == 1;
            case CellularBorderMode.Wall:
            default:
                return true;
        }
    }

    private static int Mod(int value, int size)
    {
        int r = value % size;
        return r < 0 ? r + size : r;
    }

    private bool OutsideMap(int x, int y)
    {
        return (x < 0 || x >= Width || y < 0 || y >= Height);
    }

    private bool OutsideCurrentMap(int x, int y)
    {
        return _map == null || x < 0 || y < 0 || x >= _map.GetLength(0) || y >= _map.GetLength(1);
    }

    void FillMap()
    {
        Width = Mathf.Max(1, Width);
        Height = Mathf.Max(1, Height);
        float fillRate = EffectiveFillRate;
        _map = new int[Width, Height];
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                _map[x, y] = GetsFilled(x, y, fillRate) ? 1 : 0;
            }
        }
    }

    private bool GetsFilled(int x, int y, float fillRate)
    {
        if (x == 0 || x == Width - 1 || y == 0 || y == Height - 1)
            return true;

        return Random.value < fillRate;
    }

    void FindClusters()
    {
        int currentClusterID = 2;
        for (int i = 0; i < Width; i++)
        {
            for (int j = 0; j < Height; j++)
            {
                if (_map[i, j] == 0)
                {
                    FillCluster(i, j, currentClusterID++);
                }

            }
        }

    }

    /// <summary>
    /// Bounded flood fill. Cells are tagged when enqueued, so each cell is visited once and
    /// floor cells on an open border (possible with non-Wall border modes) never index outside the map.
    /// </summary>
    private void FillCluster(int i, int j, int currentClusterID)
    {
        Queue<Vector2Int> found = _floodQueue;
        found.Clear();
        _map[i, j] = currentClusterID;
        found.Enqueue(new Vector2Int(i, j));
        while (found.Count > 0)
        {
            var center = found.Dequeue();
            TryEnqueueFloor(center.x, center.y + 1, currentClusterID, found); //Top
            TryEnqueueFloor(center.x, center.y - 1, currentClusterID, found); //Bottom
            TryEnqueueFloor(center.x - 1, center.y, currentClusterID, found); //Left
            TryEnqueueFloor(center.x + 1, center.y, currentClusterID, found); //Right
        }
    }

    private void TryEnqueueFloor(int x, int y, int clusterID, Queue<Vector2Int> found)
    {
        if (OutsideCurrentMap(x, y) || _map[x, y] != 0)
            return;
        _map[x, y] = clusterID;
        found.Enqueue(new Vector2Int(x, y));
    }

    /// <summary>Applies the optional cave rules (minimum cave size, keep largest). No-op without rules.</summary>
    private void ApplyCaveRules()
    {
        if (_activeRules == null)
            return;

        bool keepLargestOnly = _activeRules.clusterHandling == CellularClusterHandling.KeepLargestOnly;
        int minCaveSize = _activeRules.minCaveSize;
        if (!keepLargestOnly && minCaveSize <= 0)
            return;

        Dictionary<int, int> sizes = GetClusterSizes();
        if (sizes.Count == 0)
            return;

        int largest = sizes.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
        int maxId = 0;
        foreach (int id in sizes.Keys)
            maxId = Mathf.Max(maxId, id);

        bool[] remove = new bool[maxId + 1];
        bool any = false;
        foreach (var kv in sizes)
        {
            if (kv.Key == largest)
                continue; // never remove every cave
            if (keepLargestOnly || kv.Value < minCaveSize)
                any = remove[kv.Key] = true;
        }
        if (!any)
            return;

        // One pass over the map instead of one full scan per removed cave.
        int w = _map.GetLength(0), h = _map.GetLength(1);
        for (int i = 0; i < w; i++)
        {
            for (int j = 0; j < h; j++)
            {
                int id = _map[i, j];
                if (id > 1 && id <= maxId && remove[id])
                    _map[i, j] = 1;
            }
        }
    }

    private Dictionary<int, int> GetClusterSizes()
    {
        Dictionary<int, int> sizes = new Dictionary<int, int>();
        if (_map == null) return sizes;
        for (int i = 0; i < _map.GetLength(0); i++)
        {
            for (int j = 0; j < _map.GetLength(1); j++)
            {
                int id = _map[i, j];
                if (id > 1)
                    sizes[id] = sizes.TryGetValue(id, out int c) ? c + 1 : 1;
            }
        }
        return sizes;
    }

    /// <summary>Merges two random caves from <paramref name="clusters"/> (scan order list; it is modified).</summary>
    void MergeClusters(List<int> clusters)
    {
        if (clusters.Count > 1)
        {
            int c1 = clusters[Random.Range(0, clusters.Count)];
            clusters.Remove(c1);
            int c2 = clusters[Random.Range(0, clusters.Count)];
            ConnectClusters(c1, c2);
        }

    }

    /// <summary>Fills <paramref name="clusters"/> with cave ids in first-seen scan order (x outer, y inner).</summary>
    private List<int> GetClusters(List<int> clusters)
    {
        clusters.Clear();
        if (_map == null) return clusters;
        HashSet<int> seen = _clusterSeen;
        seen.Clear();
        int w = _map.GetLength(0), h = _map.GetLength(1);
        for (int i = 0; i < w; i++)
        {
            for (int j = 0; j < h; j++)
            {
                int id = _map[i, j];
                if (id > 1 && seen.Add(id))
                    clusters.Add(id);

            }
        }
        return clusters;
    }

    void ConnectClusters(int cluster1, int cluster2)
    {
        // Pick the two endpoints in scan order without allocating a list of cells for each cave.
        int w = _map.GetLength(0), h = _map.GetLength(1);
        int count1 = 0, count2 = 0;
        for (int i = 0; i < w; i++)
        {
            for (int j = 0; j < h; j++)
            {
                int id = _map[i, j];
                if (id == cluster1) count1++;
                else if (id == cluster2) count2++;
            }
        }
        int pick1 = count1 > 0 ? Random.Range(0, count1) : -1;
        int pick2 = count2 > 0 ? Random.Range(0, count2) : -1;
        if (pick1 < 0 || pick2 < 0)
            return;

        Tuple<int, int> current = null, end = null;
        for (int i = 0; i < w && (current == null || end == null); i++)
        {
            for (int j = 0; j < h; j++)
            {
                int id = _map[i, j];
                if (id == cluster1 && pick1-- == 0) current = Tuple.Create(i, j);
                else if (id == cluster2 && pick2-- == 0) end = Tuple.Create(i, j);
            }
        }
        if (current == null || end == null)
            return;

        int clusterFound = cluster1;
        // Each step moves one cell closer to the goal, so the walk is bounded by the Manhattan distance.
        int maxSteps = Mathf.Abs(end.Item1 - current.Item1) + Mathf.Abs(end.Item2 - current.Item2) + 1;
        int steps = 0;
        while (clusterFound == cluster1 || clusterFound == 1)
        {
            if (steps++ > maxSteps || (current.Item1 == end.Item1 && current.Item2 == end.Item2))
            {
                Debug.LogWarning("[CellularAutomata] Tunnel did not reach the target cave; merge skipped.", this);
                return;
            }

            current = ConnectStep(current, end);
            if (OutsideCurrentMap(current.Item1, current.Item2))
            {
                Debug.LogWarning("[CellularAutomata] Tunnel left the map; merge skipped.", this);
                return;
            }
            clusterFound = _map[current.Item1, current.Item2];
            _map[current.Item1, current.Item2] = cluster1;
        }
        SetToCluster(clusterFound, cluster1);

    }


    private Tuple<int, int> ConnectStep(Tuple<int, int> current, Tuple<int, int> goal)
    {
        float[] probs = new float[4];

        //up
        probs[0] = Mathf.Max(0, goal.Item2 - current.Item2);
        //down
        probs[1] = Mathf.Max(0, current.Item2 - goal.Item2);
        //left
        probs[2] = Mathf.Max(0, current.Item1 - goal.Item1);
        //right
        probs[3] = Mathf.Max(0, goal.Item1 - current.Item1);

        float sum = probs.Sum();
        float rdm = Random.value;
        int i;
        float acumulativeBreakCondition = 0;
        for (i = 0; i < probs.Length; i++)
        {
            acumulativeBreakCondition += probs[i] / sum;
            if (rdm < acumulativeBreakCondition)
                break;
        }
        switch (i)
        {
            //up
            case 0:
                return Tuple.Create(current.Item1, current.Item2 + 1);
            //down
            case 1:
                return Tuple.Create(current.Item1, current.Item2 - 1);
            //left
            case 2:
                return Tuple.Create(current.Item1 - 1, current.Item2);
            //right
            case 3:
                return Tuple.Create(current.Item1 + 1, current.Item2);

            default:
                // Floating point rounding can leave rdm just above the cumulative sum: take the last valid direction.
                for (int d = probs.Length - 1; d >= 0; d--)
                {
                    if (probs[d] > 0)
                    {
                        switch (d)
                        {
                            case 0: return Tuple.Create(current.Item1, current.Item2 + 1);
                            case 1: return Tuple.Create(current.Item1, current.Item2 - 1);
                            case 2: return Tuple.Create(current.Item1 - 1, current.Item2);
                            default: return Tuple.Create(current.Item1 + 1, current.Item2);
                        }
                    }
                }
                Debug.LogError("No step found");
                return current;
        }
    }

    private void SetToCluster(int oldID, int newID)
    {
        for (int i = 0; i < _map.GetLength(0); i++)
        {
            for (int j = 0; j < _map.GetLength(1); j++)
            {
                if (_map[i, j] == oldID)
                    _map[i, j] = newID;

            }
        }
    }
    public void CreateTilemap()
    {
        InitAutomata();
    }

    private bool ShouldMergeClusters()
    {
        return _activeRules == null || _activeRules.clusterHandling == CellularClusterHandling.ConnectAll;
    }

    private int GetMergeLimit()
    {
        if (_activeRules != null && _activeRules.maxMergeIterations > 0)
            return _activeRules.maxMergeIterations;
        // Every successful merge removes at least one cave, so the cave count bounds the work.
        return Mathf.Max(1, numberOfClusters) + 1;
    }

    public void UpdateMap()
    {
        int mergeLimit = GetMergeLimit();
        int merges = 0;
        bool warned = false;
        while(doUpdate)
        {
            // One cluster scan feeds both the "more than one cave" check and the merge itself.
            if (ShouldMergeClusters() && merges < mergeLimit && GetClusters(_clusterScratch).Count > 1)
            {
                MergeClusters(_clusterScratch);
                merges++;
            }
            else
            {
                if (!warned && merges >= mergeLimit && ShouldMergeClusters() && numberOfClusters > 1)
                {
                    Debug.LogWarning($"[CellularAutomata] Merge limit ({mergeLimit}) reached with {numberOfClusters} caves left.", this);
                    warned = true;
                }
                //Vector2 dondeDeboIr = GetComponent<DungeonGenerator>().ObtenerCuevaAbajo();
                if (first)
                {
                    RemoveOutput();
                    parent = new GameObject("Cellular Automata Output");
                    instanciarMapa();
                    first = false;
                }
                else
                {
                    doUpdate=false;
                }

            }

        }
    }

    internal void DestroyTilemap()
    {
        RemoveOutput();
        posibleEvent.Clear();
        portalEvent.Clear();
        first = true;
    }

    private void RemoveOutput()
    {
        if (parent == null) return;
        if (Application.isPlaying)
        {
            parent.SetActive(false);
            Destroy(parent);
        }
        else
        {
            DestroyImmediate(parent);
        }
        parent = null;
    }
}
