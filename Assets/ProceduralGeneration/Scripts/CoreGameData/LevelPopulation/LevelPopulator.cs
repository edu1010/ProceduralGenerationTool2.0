using System.Collections.Generic;
using System.Text;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>Input of <see cref="LevelPopulator.Plan"/> / <see cref="LevelPopulator.Populate(LevelPopulationRequest)"/>.</summary>
public sealed class LevelPopulationRequest
{
    /// <summary>Entries to place, in order. Null/unusable entries are skipped.</summary>
    public IList<LevelPopulationEntry> entries;
    /// <summary>Null = defaults.</summary>
    public LevelPopulationSettings settings;
    /// <summary>Walkable anchors. Collect them AFTER clearing the previous population (occupied tiles are skipped).</summary>
    public LevelPopulationAnchorSet anchors;
    /// <summary>Level index, used for naming and stored on the root. -1 = unknown.</summary>
    public int levelIndex = -1;
    /// <summary>Seed that wins over the settings (e.g. editor "reroll"). Null = settings.useFixedSeed ? settings.seed : random.</summary>
    public int? seedOverride;
    /// <summary>Multiplier for entries with scaleWithDifficulty: count += (int)(count * difficultyMultiplier).</summary>
    public float difficultyMultiplier;
    /// <summary>Name of the created root. Null = "LevelPopulation (Level N)".</summary>
    public string rootName;
    /// <summary>Log a single warning summary when something could not be placed exactly.</summary>
    public bool logWarnings = true;
    /// <summary>Optional context object for the log messages.</summary>
    public Object logContext;

    public LevelPopulationRequest() { }

    /// <summary>Request for every usable entry of <paramref name="level"/> (inline + profiles) with its settings.</summary>
    public LevelPopulationRequest(LevelData level, LevelPopulationAnchorSet anchors, int levelIndex = -1)
    {
        var list = new List<LevelPopulationEntry>();
        if (level != null) level.CollectPopulationEntries(list);
        entries = list;
        settings = level != null ? level.PopulationSettings : new LevelPopulationSettings();
        this.anchors = anchors;
        this.levelIndex = levelIndex;
    }
}

/// <summary>One planned (and, after Populate, instantiated) object.</summary>
public struct LevelPopulationPlacement
{
    public LevelPopulationEntry entry;
    /// <summary>Index of the entry in the request's entry list.</summary>
    public int entryIndex;
    /// <summary>0..count-1 within the entry.</summary>
    public int indexInEntry;
    /// <summary>Index into the anchor set.</summary>
    public int anchorIndex;
    public int regionIndex;
    /// <summary>Floor surface point below the object (anchor point + planar scatter).</summary>
    public Vector3 surfacePoint;
    /// <summary>Planned pivot position (surface + heightOffset along up). With BoundsBottom the final pivot is
    /// adjusted so the bounds bottom lands at surface + heightOffset.</summary>
    public Vector3 position;
    public Quaternion rotation;
    /// <summary>True when the anchor was already used by an earlier placement.</summary>
    public bool sharedAnchor;
    /// <summary>Created object (null for plans or when instantiation failed).</summary>
    public GameObject instance;
}

/// <summary>Outcome of a plan / population run.</summary>
public sealed class LevelPopulationResult
{
    public readonly List<LevelPopulationPlacement> placements = new List<LevelPopulationPlacement>();
    public readonly List<string> warnings = new List<string>();
    /// <summary>Owner of the created content (null for plans or when nothing was requested).</summary>
    public LevelPopulationRoot root;
    public int seed;
    public Vector3 up = Vector3.up;
    public int requested;
    public int anchorCount;
    public string anchorSource;

    public int Planned => placements.Count;
    public int Instantiated
    {
        get { int n = 0; foreach (var p in placements) if (p.instance != null) n++; return n; }
    }
    /// <summary>Every requested instance got a spot.</summary>
    public bool IsComplete => placements.Count == requested;

    public string Summary()
    {
        var sb = new StringBuilder();
        sb.Append($"[LevelPopulation] {placements.Count}/{requested} placed on {anchorCount} anchors ({anchorSource}), seed {seed}, up {up}.");
        foreach (string w in warnings) sb.Append("\n - ").Append(w);
        return sb.ToString();
    }
}

/// <summary>
/// Deterministic placement of <see cref="LevelPopulationEntry"/> prefabs on walkable anchors.
/// <para>Semantics: <c>heightOffset</c> is measured along the level up axis (+Y for XZ floors, toward the camera for XY
/// floors) from the floor SURFACE (top of the floor tile), not from the tile pivot. With pivot = BoundsBottom the
/// lowest point of the instance sits exactly at surface + heightOffset, so 0 means "standing on the floor".</para>
/// <para>Determinism: the same entries, settings, seed and anchor set (same generated level) always give the same plan.
/// Only a System.Random seeded per run is used; UnityEngine.Random is read once, only when no seed is fixed.</para>
/// </summary>
public static class LevelPopulator
{
    const float SharedJitterFactor = 0.8f;

    /// <summary>Computes placements without creating anything.</summary>
    public static LevelPopulationResult Plan(LevelPopulationRequest request)
    {
        var result = new LevelPopulationResult();
        if (request == null) { result.warnings.Add("Null request."); return result; }
        LevelPopulationSettings settings = request.settings ?? new LevelPopulationSettings();
        LevelPopulationAnchorSet anchorSet = request.anchors ?? new LevelPopulationAnchorSet();
        IReadOnlyList<LevelPopulationAnchor> anchors = anchorSet.Anchors;

        result.seed = request.seedOverride ?? (settings.useFixedSeed ? settings.seed : Random.Range(int.MinValue, int.MaxValue));
        result.up = settings.ResolveUp(anchorSet.upAxisHint);
        result.anchorSource = anchorSet.sourceDescription;
        var rng = new System.Random(result.seed);
        Vector3 up = result.up;
        LevelPopulationGeometry.PlaneAxes(up, out Vector3 right, out Vector3 forward);

        // Anchors usable at all (alive, not blocked by physics).
        bool[] valid = new bool[anchors.Count];
        bool physics = settings.blockingLayers.value != 0;
        if (physics)
        {
            Physics.SyncTransforms();
            Physics2D.SyncTransforms();
        }
        int validCount = 0;
        for (int i = 0; i < anchors.Count; i++)
        {
            LevelPopulationAnchor a = anchors[i];
            bool ok = a.IsAlive && (!physics || !IsBlocked(a, up, settings));
            valid[i] = ok;
            if (ok) validCount++;
        }
        result.anchorCount = validCount;
        if (physics && validCount < anchors.Count)
            result.warnings.Add($"{anchors.Count - validCount} anchors skipped (destroyed or blocked by the blocking layers).");

        bool[] used = new bool[anchors.Count];
        var placedPoints = new List<Vector3>();
        float spacing2 = settings.minSpacing * settings.minSpacing;
        float startClear2 = settings.playerStartClearance * settings.playerStartClearance;

        IList<LevelPopulationEntry> entries = request.entries;
        if (entries == null) return result;

        var candidates = new List<int>();
        var regionOrder = new List<int>();
        var buckets = new Dictionary<int, List<int>>();
        var bucketAll = new Dictionary<int, List<int>>();

        for (int ei = 0; ei < entries.Count; ei++)
        {
            LevelPopulationEntry entry = entries[ei];
            if (entry == null || !entry.IsUsable) continue;
            int count = entry.count;
            if (entry.scaleWithDifficulty && request.difficultyMultiplier != 0f)
                count = Mathf.Max(0, count + (int)(count * request.difficultyMultiplier));
            if (count <= 0) continue;
            result.requested += count;

            // ---- candidates for this entry
            candidates.Clear();
            bool protectStart = startClear2 > 0f && anchorSet.PlayerStarts.Count > 0 &&
                                (entry.category == LevelPopulationCategory.Enemy || entry.category == LevelPopulationCategory.Spawner);
            int region = entry.roomNumber > 0 ? entry.roomNumber - 1 : -1;
            for (int i = 0; i < anchors.Count; i++)
            {
                if (!valid[i]) continue;
                LevelPopulationAnchor a = anchors[i];
                if (region >= 0 && a.regionIndex != region) continue;
                if (!a.Accepts(entry.category)) continue;
                if (protectStart && NearAny(a.position, anchorSet.PlayerStarts, up, startClear2)) continue;
                candidates.Add(i);
            }
            if (candidates.Count == 0)
            {
                result.warnings.Add($"'{entry.DisplayName}': no walkable anchor{(region >= 0 ? $" in room {entry.roomNumber}" : "")} accepts it; 0/{count} placed.");
                continue;
            }

            // ---- shuffled buckets (per region for EvenAcrossRooms, one bucket otherwise)
            buckets.Clear();
            bucketAll.Clear();
            regionOrder.Clear();
            bool perRegion = entry.distribution == LevelPopulationDistribution.EvenAcrossRooms && region < 0;
            foreach (int i in candidates)
            {
                int key = perRegion ? anchors[i].regionIndex : 0;
                if (!buckets.TryGetValue(key, out List<int> b))
                {
                    b = new List<int>();
                    buckets.Add(key, b);
                    bucketAll.Add(key, new List<int>());
                    regionOrder.Add(key);
                }
                b.Add(i);
                bucketAll[key].Add(i);
            }
            regionOrder.Sort();
            Shuffle(regionOrder, rng);
            foreach (int key in regionOrder) Shuffle(buckets[key], rng);

            int cursor = 0;
            bool warnedSpacing = false, warnedShared = false;
            var relaxed = new List<int>();
            for (int k = 0; k < count; k++)
            {
                int pick = -1;
                bool shared = false;
                if (settings.anchorPolicy != LevelPopulationAnchorPolicy.AllowShared)
                {
                    pick = TakeDistinct(regionOrder, buckets, ref cursor, used, anchors, placedPoints, up, spacing2, relaxed);
                    if (pick < 0 && relaxed.Count > 0 && settings.anchorPolicy != LevelPopulationAnchorPolicy.DistinctOnly)
                    {
                        // Spacing cannot be met any more: take a free anchor anyway.
                        pick = TakeRelaxed(relaxed, used);
                        if (pick >= 0 && !warnedSpacing)
                        {
                            result.warnings.Add($"'{entry.DisplayName}': minSpacing {settings.minSpacing} could not be kept for every instance.");
                            warnedSpacing = true;
                        }
                    }
                }
                if (pick < 0)
                {
                    if (settings.anchorPolicy == LevelPopulationAnchorPolicy.DistinctOnly)
                    {
                        result.warnings.Add($"'{entry.DisplayName}': only {k}/{count} placed; not enough free anchors (DistinctOnly).");
                        break;
                    }
                    // Shared: round-robin the region, random anchor inside it.
                    int key = regionOrder[cursor % regionOrder.Count];
                    cursor++;
                    List<int> all = bucketAll[key];
                    pick = all[rng.Next(all.Count)];
                    shared = used[pick];
                    if (shared && !warnedShared && settings.anchorPolicy == LevelPopulationAnchorPolicy.PreferDistinct)
                    {
                        result.warnings.Add($"'{entry.DisplayName}': more instances than free anchors; some share a floor cell (jittered).");
                        warnedShared = true;
                    }
                }

                LevelPopulationAnchor anchor = anchors[pick];
                used[pick] = true;

                // ---- position
                float radius = entry.scatterRadius > 0f ? entry.scatterRadius : 0f;
                if (anchor.footprintRadius > 0f && radius > anchor.footprintRadius) radius = anchor.footprintRadius;
                if (shared && radius <= 0f) radius = anchor.footprintRadius * SharedJitterFactor;
                Vector3 surface = anchor.position;
                if (radius > 0f)
                {
                    double ang = rng.NextDouble() * 2.0 * System.Math.PI;
                    float r = radius * Mathf.Sqrt((float)rng.NextDouble());
                    surface += (right * Mathf.Cos((float)ang) + forward * Mathf.Sin((float)ang)) * r;
                }
                Quaternion baseRot = entry.prefab != null ? entry.prefab.transform.rotation : Quaternion.identity;
                Quaternion rot = entry.randomRotation ? Quaternion.AngleAxis((float)(rng.NextDouble() * 360.0), up) * baseRot : baseRot;

                placedPoints.Add(surface);
                result.placements.Add(new LevelPopulationPlacement
                {
                    entry = entry,
                    entryIndex = ei,
                    indexInEntry = k,
                    anchorIndex = pick,
                    regionIndex = anchor.regionIndex,
                    surfacePoint = surface,
                    position = surface + up * entry.heightOffset,
                    rotation = rot,
                    sharedAnchor = shared,
                });
            }
        }
        return result;
    }

    /// <summary>Plans and instantiates. The previous population is NOT cleared here (see GameData.PopulateLevel / <see cref="Clear"/>).</summary>
    public static LevelPopulationResult Populate(LevelPopulationRequest request)
    {
        LevelPopulationResult result = Plan(request);
        if (request == null) return result;
        LevelPopulationSettings settings = request.settings ?? new LevelPopulationSettings();
        IReadOnlyList<LevelPopulationAnchor> anchors = request.anchors != null ? request.anchors.Anchors : null;

        if (result.placements.Count > 0)
        {
            string rootName = request.rootName ?? (request.levelIndex >= 0 ? $"LevelPopulation (Level {request.levelIndex + 1})" : "LevelPopulation");
            var rootGo = new GameObject(rootName);
            result.root = rootGo.AddComponent<LevelPopulationRoot>();
            result.root.LevelIndex = request.levelIndex;
            result.root.SeedUsed = result.seed;

            // Instances are created under an inactive staging object so Awake/OnEnable (NavMeshAgent, AI...) run
            // only once they are at their final, floor-aligned position.
            var staging = new GameObject("_staging");
            staging.SetActive(false);
            staging.transform.SetParent(rootGo.transform, false);
            try
            {
                for (int i = 0; i < result.placements.Count; i++)
                {
                    LevelPopulationPlacement p = result.placements[i];
                    Transform parent = rootGo.transform;
                    if (settings.parentMode == LevelPopulationParentMode.Anchor && anchors != null && p.anchorIndex < anchors.Count)
                    {
                        Transform ap = anchors[p.anchorIndex].parent;
                        if (ap != null) parent = ap;
                    }
                    p.instance = CreateInstance(p, staging.transform, parent, result.up, result.root);
                    result.placements[i] = p;
                    if (p.instance == null)
                        result.warnings.Add($"'{p.entry.DisplayName}' #{p.indexInEntry + 1}: instantiation failed.");
                }
            }
            finally
            {
                LevelPopulationRoot.DestroySafe(staging);
            }
        }

        if (request.logWarnings && result.warnings.Count > 0)
            Debug.LogWarning(result.Summary(), request.logContext);
        return result;
    }

    /// <summary>Convenience: populate every entry of <paramref name="level"/> on <paramref name="anchors"/>.</summary>
    public static LevelPopulationResult Populate(LevelData level, LevelPopulationAnchorSet anchors, int levelIndex = -1, int? seedOverride = null)
    {
        var request = new LevelPopulationRequest(level, anchors, levelIndex) { seedOverride = seedOverride, logContext = level };
        return Populate(request);
    }

    /// <summary>Removes the content created by <paramref name="result"/> (safe to call twice / with null).</summary>
    public static void Clear(LevelPopulationResult result)
    {
        if (result?.root != null) result.root.Clear();
        if (result != null) result.root = null;
    }

    // ------------------------------------------------------------------ internals

    static GameObject CreateInstance(LevelPopulationPlacement p, Transform staging, Transform parent, Vector3 up, LevelPopulationRoot root)
    {
        LevelPopulationEntry e = p.entry;
        GameObject go;
        if (e.prefab == null)
        {
            go = new GameObject();
            go.transform.SetParent(staging, false);
        }
        else
        {
            go = null;
#if UNITY_EDITOR
            // Keep the prefab link in edit mode (only works for prefab assets; scene objects fall through).
            if (!Application.isPlaying && PrefabUtility.IsPartOfPrefabAsset(e.prefab))
                go = PrefabUtility.InstantiatePrefab(e.prefab, staging) as GameObject;
#endif
            if (go == null) go = Object.Instantiate(e.prefab, staging, false);
        }
        if (go == null) return null;
        go.name = $"{e.DisplayName} {p.indexInEntry + 1}";

        Transform t = go.transform;
        t.SetPositionAndRotation(p.position, p.rotation);
        if (e.prefab != null && e.pivot == LevelPopulationPivot.BoundsBottom &&
            LevelPopulationGeometry.TryGetAuthoredBounds(t, out Bounds b))
        {
            float target = Vector3.Dot(p.surfacePoint, up) + e.heightOffset;
            float bottom = LevelPopulationGeometry.MinAlong(b, up);
            t.position += up * (target - bottom);
        }

        LevelPopulationMarker m = LevelPopulationMarker.Tag(go, e.category, e.DisplayName, p.regionIndex, p.surfacePoint, up, false);
        m.indexInEntry = p.indexInEntry;
        m.sharedAnchor = p.sharedAnchor;
        if (!go.TryGetComponent<ExcludeFromGeneratedNavMesh>(out _))
            go.AddComponent<ExcludeFromGeneratedNavMesh>();

        // Re-parenting out of the inactive staging object activates it at the final pose.
        t.SetParent(parent, true);
        root.Track(go);
        return go;
    }

    static int TakeDistinct(List<int> regionOrder, Dictionary<int, List<int>> buckets, ref int cursor, bool[] used,
        IReadOnlyList<LevelPopulationAnchor> anchors, List<Vector3> placed, Vector3 up, float spacing2, List<int> relaxed)
    {
        int n = regionOrder.Count;
        for (int step = 0; step < n; step++)
        {
            int key = regionOrder[(cursor + step) % n];
            List<int> b = buckets[key];
            while (b.Count > 0)
            {
                int last = b.Count - 1;
                int idx = b[last];
                b.RemoveAt(last);
                if (used[idx]) continue;
                if (spacing2 > 0f && NearAny(anchors[idx].position, placed, up, spacing2))
                {
                    relaxed.Add(idx); // still free, just too close right now
                    continue;
                }
                cursor = cursor + step + 1;
                return idx;
            }
        }
        return -1;
    }

    static int TakeRelaxed(List<int> relaxed, bool[] used)
    {
        // Oldest first keeps the (already shuffled) order deterministic.
        while (relaxed.Count > 0)
        {
            int idx = relaxed[0];
            relaxed.RemoveAt(0);
            if (!used[idx]) return idx;
        }
        return -1;
    }

    static bool NearAny(Vector3 p, IReadOnlyList<Vector3> points, Vector3 up, float dist2)
    {
        for (int i = 0; i < points.Count; i++)
        {
            Vector3 d = p - points[i];
            d -= up * Vector3.Dot(d, up);
            if (d.sqrMagnitude < dist2) return true;
        }
        return false;
    }

    static bool IsBlocked(LevelPopulationAnchor a, Vector3 up, LevelPopulationSettings s)
    {
        float r = s.clearanceRadius > 0f ? s.clearanceRadius : Mathf.Max(0.05f, a.footprintRadius * 0.5f);
        int mask = s.blockingLayers.value;
        // Lift the probe slightly so the floor the anchor stands on is not hit.
        Vector3 probe = a.position + up * (r + 0.02f);
        if (Physics.CheckSphere(probe, r, mask, QueryTriggerInteraction.Ignore)) return true;
        if (Mathf.Abs(up.z) > 0.5f && Physics2D.OverlapCircle(new Vector2(a.position.x, a.position.y), r, mask) != null) return true;
        return false;
    }

    static void Shuffle(List<int> list, System.Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
