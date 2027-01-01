using System;
using System.Collections.Generic;
using System.Text;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Bakes a NavMesh for ONE generated level root (this GameObject and its children only).
/// Each root owns its own <see cref="NavMeshSurface"/> and NavMesh data, so several maps / scenes stay independent:
/// baking replaces only this root's data, <see cref="Clear"/> removes it, destroying or disabling the root removes it too.
/// Works with AI Navigation 1.x (Unity 2022.3) and 2.x (Unity 6).
///
/// Typical use by a generator, after all floors / walls / corridors exist and before enemies are spawned:
/// <code>
/// var nav = GeneratedLevelNavigation.GetOrAdd(levelRoot, optionalSettings);
/// if (!nav.TryBake(out string error) &amp;&amp; nav.LastStatus != GeneratedNavigationStatus.Skipped2D)
///     Debug.LogWarning(error);
/// </code>
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
[RequireComponent(typeof(NavMeshSurface))]
[AddComponentMenu("Procedural Generation/Generated Level Navigation")]
public class GeneratedLevelNavigation : MonoBehaviour
{
    private const string LogPrefix = "[GeneratedLevelNavigation]";
    private const int MaxProbes = 64;

    [SerializeField] private GeneratedLevelNavigationSettings settings = new GeneratedLevelNavigationSettings();
    [SerializeField, HideInInspector] private NavMeshSurface surface;
    [SerializeField, HideInInspector] private bool bakedInEditMode;
    [SerializeField, HideInInspector] private GeneratedNavigationStatus lastStatus = GeneratedNavigationStatus.NotBaked;
    [SerializeField, HideInInspector] private string lastMessage = string.Empty;

    /// <summary>NavMesh data created by this component in this session (safe to destroy when replaced).</summary>
    [NonSerialized] private NavMeshData ownedData;

    private static readonly List<Component> s_Components = new List<Component>();
    private static readonly List<Collider> s_Colliders = new List<Collider>();

    /// <summary>Raised after a successful bake (NavMesh queries on this root work from here on).</summary>
    public static event Action<GeneratedLevelNavigation> NavMeshBaked;
    /// <summary>Raised after <see cref="Clear"/>.</summary>
    public static event Action<GeneratedLevelNavigation> NavMeshCleared;

    /// <summary>Live bake rules of this root. Assigning copies the given settings.</summary>
    public GeneratedLevelNavigationSettings Settings
    {
        get
        {
            if (settings == null) settings = new GeneratedLevelNavigationSettings();
            return settings;
        }
        set => settings = value != null ? value.Clone() : new GeneratedLevelNavigationSettings();
    }

    public NavMeshSurface Surface => EnsureSurface();
    public GeneratedNavigationStatus LastStatus => lastStatus;
    /// <summary>Summary of the last bake / clear, or the reason it failed.</summary>
    public string LastMessage => lastMessage;
    public bool HasNavMesh => surface != null && surface.navMeshData != null;
    /// <summary>True when the last bake succeeded and its data is still present.</summary>
    public bool IsReady => lastStatus == GeneratedNavigationStatus.Baked && HasNavMesh;

    // ------------------------------------------------------------------ static helpers

    /// <summary>Returns the component on <paramref name="root"/>, adding it (and its NavMeshSurface) if needed.
    /// A non-null <paramref name="template"/> replaces the root's settings with a copy.</summary>
    public static GeneratedLevelNavigation GetOrAdd(GameObject root, GeneratedLevelNavigationSettings template = null)
    {
        if (root == null) return null;
        GeneratedLevelNavigation nav = root.GetComponent<GeneratedLevelNavigation>();
        if (nav == null) nav = root.AddComponent<GeneratedLevelNavigation>();
        if (template != null) nav.Settings = template;
        nav.EnsureSurface();
        return nav;
    }

    /// <summary><see cref="GetOrAdd"/> + <see cref="TryBake"/>.</summary>
    public static bool TryBakeRoot(GameObject root, out string error, GeneratedLevelNavigationSettings template = null)
    {
        if (root == null)
        {
            error = $"{LogPrefix} No level root to bake.";
            return false;
        }
        return GetOrAdd(root, template).TryBake(out error);
    }

    /// <summary>The old generator created an unnamed root object with a NavMeshSurface baking the whole scene on every run.</summary>
    public static bool IsLegacyGlobalSurface(NavMeshSurface s)
    {
        if (s == null || s.collectObjects != CollectObjects.All) return false;
        GameObject go = s.gameObject;
        if (go.name != "New Game Object" || go.transform.parent != null || go.transform.childCount != 0) return false;
        go.GetComponents(s_Components);
        bool onlySurface = s_Components.Count == 2; // Transform + NavMeshSurface
        s_Components.Clear();
        return onlySurface;
    }

    /// <summary>Legacy global surfaces (see <see cref="IsLegacyGlobalSurface"/>) in <paramref name="scene"/>.</summary>
    public static List<NavMeshSurface> FindLegacyGlobalSurfaces(Scene scene)
    {
        var result = new List<NavMeshSurface>();
        if (!scene.IsValid() || !scene.isLoaded) return result;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            NavMeshSurface s = root.GetComponent<NavMeshSurface>();
            if (IsLegacyGlobalSurface(s)) result.Add(s);
        }
        return result;
    }

    // ------------------------------------------------------------------ lifecycle

    private void Reset()
    {
        EnsureSurface();
    }

    private void Awake()
    {
        EnsureSurface();
        // Edit-mode bakes are kept in memory only (not saved as assets); rebuild before enemies run.
        if (Application.isPlaying && bakedInEditMode && Settings.rebakeOnPlayIfMissing && !HasNavMesh)
            TryBake(out _);
    }

    private void OnDestroy()
    {
        if (ownedData == null) return;
        if (surface != null && surface.navMeshData == ownedData)
            surface.RemoveData();
        DestroyDataIfOwned(ownedData, surface);
    }

    // ------------------------------------------------------------------ contract

    /// <summary>
    /// Builds (or replaces) the NavMesh of this root from its own children. Returns false with a reason when nothing
    /// usable was built: 2D level (<see cref="GeneratedNavigationStatus.Skipped2D"/>, not an error for 2D workflows),
    /// no geometry, invalid agent, nothing walkable, or a builder failure. See <see cref="LastStatus"/>.
    /// </summary>
    public bool TryBake(out string error)
    {
        GeneratedLevelNavigationSettings s = Settings;
        s.Sanitize();

        if (!gameObject.activeInHierarchy)
            return Fail(GeneratedNavigationStatus.Failed, "The level root is inactive; activate it before baking.", out error);

        if (s.dimension == GeneratedNavigationDimension.Skip)
        {
            ClearData();
            return Fail(GeneratedNavigationStatus.Skipped2D, "NavMesh baking skipped (dimension mode: Skip).", out error, false);
        }

        NavMeshBuildSettings agent = NavMesh.GetSettingsByID(s.agentTypeID);
        if (agent.agentTypeID == -1)
            return Fail(GeneratedNavigationStatus.InvalidAgent,
                $"Agent type id {s.agentTypeID} does not exist. Pick one from Window > AI > Navigation > Agents.", out error);

        var scan = new ScanResult();
        Scan(transform, s, scan);

        if (s.dimension == GeneratedNavigationDimension.Auto && scan.Is2D(out string reason2D))
        {
            ClearData();
            return Fail(GeneratedNavigationStatus.Skipped2D,
                $"NavMesh baking skipped: the level looks 2D ({reason2D}). Set Dimension to Force3D to bake anyway.", out error, false);
        }

        NavMeshCollectGeometry geometry = ResolveGeometry(s.geometry, scan);
        bool useColliders = geometry == NavMeshCollectGeometry.PhysicsColliders;
        List<Bounds> sourceBounds = useColliders ? scan.colliderBounds : scan.meshBounds;
        int sourceCount = sourceBounds.Count + scan.terrains;
        if (sourceCount == 0)
        {
            ClearData();
            return Fail(GeneratedNavigationStatus.NoGeometry, DescribeNoGeometry(s, scan, useColliders), out error);
        }

        NavMeshSurface nav = EnsureSurface();
        Configure(nav, s, geometry);
        NavMeshData previous = nav.navMeshData;

        var temporary = new List<NavMeshModifier>();
        try
        {
            foreach (Transform excluded in scan.excludedRoots)
                AddTemporaryIgnore(excluded, s.includedLayers.value, temporary);
            nav.BuildNavMesh();
        }
        catch (Exception e)
        {
            ClearData();
            return Fail(GeneratedNavigationStatus.Failed, $"NavMesh build failed: {e.Message}", out error);
        }
        finally
        {
            foreach (NavMeshModifier m in temporary)
                if (m != null) DestroyImmediate(m);
        }

        NavMeshData built = nav.navMeshData;
        if (built == null || built == previous)
        {
            ClearData();
            return Fail(GeneratedNavigationStatus.Failed, "The NavMesh builder returned no data.", out error);
        }
        built.name = gameObject.name + " NavMesh";
        if (previous != null)
            DestroyDataIfOwned(previous, nav);
        ownedData = built;

        var summary = new StringBuilder();
        summary.Append($"Baked '{gameObject.name}': {sourceCount} {(useColliders ? "collider" : "mesh")} source(s)");
        if (scan.terrains > 0) summary.Append($" (incl. {scan.terrains} terrain)");
        summary.Append($", {scan.excludedRoots.Count} excluded object(s), agent '{NavMesh.GetSettingsNameFromID(s.agentTypeID)}'");

        if (scan.hasBounds)
        {
            foreach (string issue in nav.GetBuildSettings().ValidationReport(scan.bounds))
                summary.Append(". Build settings: ").Append(issue);
        }

        if (s.verifyWalkableArea && CanQuery(nav))
        {
            int probes = Probe(built, s, agent, sourceBounds, out int hits);
            if (probes > 0 && hits == 0)
            {
                return Fail(GeneratedNavigationStatus.NoWalkableArea,
                    $"NavMesh built for '{gameObject.name}' but none of {probes} probe points on the generated geometry is walkable " +
                    $"for agent '{NavMesh.GetSettingsNameFromID(s.agentTypeID)}' (radius {agent.agentRadius:0.##}, height {agent.agentHeight:0.##}, " +
                    $"max slope {agent.agentSlope:0}°). Floors may be narrower than the agent, use a different geometry source " +
                    $"(current: {geometry}), or sit on excluded layers. The data is kept for inspection.", out error);
            }
            if (probes > 0)
                summary.Append($", {hits}/{probes} probes walkable");
        }

        foreach (NavMeshSurface other in NavMeshSurface.activeSurfaces)
        {
            if (other == null || other == nav || other.navMeshData == null) continue;
            if (other.collectObjects == CollectObjects.All && other.agentTypeID == s.agentTypeID)
                summary.Append($". Warning: surface '{other.gameObject.name}' bakes the whole scene and overlaps this level" +
                               (IsLegacyGlobalSurface(other) ? " (legacy generator object; remove it)" : ""));
        }
        summary.Append('.');

        lastStatus = GeneratedNavigationStatus.Baked;
        lastMessage = summary.ToString();
        error = null;
        if (!Application.isPlaying)
            bakedInEditMode = true;
        MarkDirty();
        if (s.logResult)
            Debug.Log($"{LogPrefix} {lastMessage}", this);
        NavMeshBaked?.Invoke(this);
        return true;
    }

    /// <summary>Removes this root's NavMesh (other roots are untouched). Safe to call repeatedly.</summary>
    public void Clear()
    {
        ClearData();
        bakedInEditMode = false;
        lastStatus = GeneratedNavigationStatus.Cleared;
        lastMessage = "NavMesh cleared.";
        MarkDirty();
        NavMeshCleared?.Invoke(this);
    }

    /// <summary>Records a status without baking (used by generators that have baking disabled).</summary>
    public void SetStatus(GeneratedNavigationStatus status, string message)
    {
        lastStatus = status;
        lastMessage = message ?? string.Empty;
    }

    // ------------------------------------------------------------------ internals

    private NavMeshSurface EnsureSurface()
    {
        if (surface == null || surface.gameObject != gameObject)
            surface = GetComponent<NavMeshSurface>();
        if (surface == null)
            surface = gameObject.AddComponent<NavMeshSurface>();
        return surface;
    }

    private static void Configure(NavMeshSurface nav, GeneratedLevelNavigationSettings s, NavMeshCollectGeometry geometry)
    {
        nav.collectObjects = CollectObjects.Children;
        nav.agentTypeID = s.agentTypeID;
        nav.layerMask = s.includedLayers;
        nav.useGeometry = geometry;
        nav.defaultArea = s.defaultArea;
        nav.ignoreNavMeshAgent = s.ignoreNavMeshAgents;
        nav.ignoreNavMeshObstacle = s.ignoreNavMeshObstacles;
        nav.overrideVoxelSize = s.overrideVoxelSize;
        nav.voxelSize = s.voxelSize;
        nav.overrideTileSize = s.overrideTileSize;
        nav.tileSize = s.tileSize;
        nav.minRegionArea = s.minRegionArea;
        nav.buildHeightMesh = s.buildHeightMesh;
        if (!nav.enabled) nav.enabled = true;
    }

    private void ClearData()
    {
        NavMeshSurface nav = surface != null ? surface : GetComponent<NavMeshSurface>();
        if (nav == null) return;
        NavMeshData data = nav.navMeshData;
        nav.RemoveData();
        nav.navMeshData = null;
        if (data != null)
            DestroyDataIfOwned(data, nav);
    }

    /// <summary>Destroys generated (non-asset) NavMesh data no other active surface uses.</summary>
    private void DestroyDataIfOwned(NavMeshData data, NavMeshSurface owner)
    {
        if (data == null) return;
        bool owned = data == ownedData;
#if UNITY_EDITOR
        owned |= !UnityEditor.EditorUtility.IsPersistent(data);
#endif
        if (data == ownedData) ownedData = null;
        if (!owned) return;
        foreach (NavMeshSurface other in NavMeshSurface.activeSurfaces)
            if (other != null && other != owner && other.navMeshData == data)
                return; // shared with a duplicated root
        if (Application.isPlaying) Destroy(data);
        else DestroyImmediate(data);
    }

    private bool CanQuery(NavMeshSurface nav)
    {
        if (!nav.isActiveAndEnabled) return false;
#if UNITY_EDITOR
        // NavMeshSurface does not register its data while the root is edited in Prefab Mode.
        if (UnityEditor.SceneManagement.PrefabStageUtility.GetPrefabStage(gameObject) != null) return false;
#endif
        return true;
    }

    /// <summary>Samples the top of the baked geometry; only hits inside this root's data bounds count.</summary>
    private int Probe(NavMeshData data, GeneratedLevelNavigationSettings s, NavMeshBuildSettings agent,
                      List<Bounds> sources, out int hits)
    {
        hits = 0;
        if (sources.Count == 0) return 0;
        var filter = new NavMeshQueryFilter { agentTypeID = s.agentTypeID, areaMask = NavMesh.AllAreas };
        float radius = Mathf.Max(1f, agent.agentHeight);
        Matrix4x4 toLocal = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one).inverse;
        Bounds local = data.sourceBounds;
        local.Expand(radius * 2f);

        int probes = Mathf.Min(MaxProbes, sources.Count);
        float step = sources.Count / (float)probes;
        for (int i = 0; i < probes; i++)
        {
            Bounds b = sources[Mathf.Min(sources.Count - 1, Mathf.FloorToInt(i * step))];
            Vector3 top = new Vector3(b.center.x, b.max.y, b.center.z);
            if (NavMesh.SamplePosition(top, out NavMeshHit hit, radius, filter) &&
                local.Contains(toLocal.MultiplyPoint3x4(hit.position)))
                hits++;
        }
        return probes;
    }

    private static NavMeshCollectGeometry ResolveGeometry(GeneratedNavigationGeometry mode, ScanResult scan)
    {
        switch (mode)
        {
            case GeneratedNavigationGeometry.PhysicsColliders: return NavMeshCollectGeometry.PhysicsColliders;
            case GeneratedNavigationGeometry.RenderMeshes: return NavMeshCollectGeometry.RenderMeshes;
            default:
                return scan.colliderBounds.Count > 0 && scan.colliderBounds.Count >= scan.meshBounds.Count
                    ? NavMeshCollectGeometry.PhysicsColliders
                    : NavMeshCollectGeometry.RenderMeshes;
        }
    }

    private static string DescribeNoGeometry(GeneratedLevelNavigationSettings s, ScanResult scan, bool useColliders)
    {
        var sb = new StringBuilder("No bakeable geometry under the level root");
        sb.Append(useColliders ? " (geometry source: physics colliders" : " (geometry source: render meshes");
        sb.Append($", {scan.meshBounds.Count} mesh(es), {scan.colliderBounds.Count} collider(s) on included layers");
        if (scan.outsideLayers > 0) sb.Append($", {scan.outsideLayers} object(s) with geometry on excluded layers");
        if (scan.excludedRoots.Count > 0) sb.Append($", {scan.excludedRoots.Count} object(s) excluded by rules");
        sb.Append("). ");
        if (scan.outsideLayers > 0) sb.Append("Add their layers to Included Layers. ");
        if (useColliders && scan.meshBounds.Count > 0) sb.Append("Switch Geometry to RenderMeshes or add colliders to the tiles. ");
        if (!useColliders && scan.colliderBounds.Count > 0) sb.Append("Switch Geometry to PhysicsColliders. ");
        sb.Append("Geometry must be a child of the root and active when TryBake runs.");
        return sb.ToString();
    }

    private static bool IsExcluded(GameObject go, GeneratedLevelNavigationSettings s)
    {
        if (go.GetComponent<ExcludeFromGeneratedNavMesh>() != null) return true;
        if (s.excludeDynamicRigidbodies && go.TryGetComponent(out Rigidbody rb) && !rb.isKinematic) return true;

        if (s.excludedTags.Count > 0)
        {
            string tag = go.tag;
            foreach (string t in s.excludedTags)
                if (!string.IsNullOrEmpty(t) && tag == t) return true;
        }

        if (s.excludedNameFragments.Count > 0)
        {
            string n = go.name;
            foreach (string f in s.excludedNameFragments)
                if (!string.IsNullOrEmpty(f) && n.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }

        if (s.excludedComponentTypes.Count > 0)
        {
            go.GetComponents(s_Components);
            try
            {
                foreach (Component c in s_Components)
                {
                    if (c == null) continue; // missing script
                    Type type = c.GetType();
                    foreach (string typeName in s.excludedComponentTypes)
                        if (!string.IsNullOrEmpty(typeName) && (type.Name == typeName || type.FullName == typeName))
                            return true;
                }
            }
            finally { s_Components.Clear(); }
        }
        return false;
    }

    /// <summary>Adds an ignore-from-build modifier to <paramref name="t"/>, or to its children when its own layer is not
    /// baked (NavMeshSurface skips modifiers on excluded layers). User-placed modifiers are respected.</summary>
    private static void AddTemporaryIgnore(Transform t, int layerMask, List<NavMeshModifier> added)
    {
        if (t == null || !t.gameObject.activeInHierarchy) return;
        if (t.GetComponent<NavMeshModifier>() != null) return;
        if ((layerMask & (1 << t.gameObject.layer)) != 0)
        {
            NavMeshModifier m = t.gameObject.AddComponent<NavMeshModifier>();
            m.hideFlags = HideFlags.DontSave | HideFlags.HideInInspector;
            m.ignoreFromBuild = true;
            added.Add(m);
            return;
        }
        for (int i = 0; i < t.childCount; i++)
            AddTemporaryIgnore(t.GetChild(i), layerMask, added);
    }

    private void Scan(Transform t, GeneratedLevelNavigationSettings s, ScanResult r)
    {
        GameObject go = t.gameObject;
        if (!go.activeSelf) return;
        if (t != transform && IsExcluded(go, s))
        {
            r.excludedRoots.Add(t);
            return;
        }

        if (go.GetComponent<Collider2D>() != null || go.GetComponent<SpriteRenderer>() != null ||
            go.GetComponent("TilemapRenderer") != null)
            r.twoD++;

        bool skipSelf = (s.ignoreNavMeshAgents && go.GetComponent<NavMeshAgent>() != null) ||
                        (s.ignoreNavMeshObstacles && go.GetComponent<NavMeshObstacle>() != null);
        if (!skipSelf)
        {
            bool inLayer = (s.includedLayers.value & (1 << go.layer)) != 0;
            bool hasGeometry = false;

            if (go.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null &&
                go.TryGetComponent(out MeshRenderer mr) && mr.enabled)
            {
                hasGeometry = true;
                if (inLayer) r.AddMesh(mr.bounds);
            }

            go.GetComponents(s_Colliders);
            foreach (Collider c in s_Colliders)
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                hasGeometry = true;
                if (inLayer) r.AddCollider(c.bounds);
            }
            s_Colliders.Clear();

            if (go.GetComponent("Terrain") is Behaviour terrain && terrain.enabled)
            {
                hasGeometry = true;
                if (inLayer) r.terrains++;
            }

            if (hasGeometry && !inLayer)
                r.outsideLayers++;
        }

        for (int i = 0; i < t.childCount; i++)
            Scan(t.GetChild(i), s, r);
    }

    private void MarkDirty()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying && gameObject.scene.IsValid())
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
    }

    private bool Fail(GeneratedNavigationStatus status, string message, out string error, bool warn = true)
    {
        lastStatus = status;
        lastMessage = message;
        error = $"{LogPrefix} {gameObject.name}: {message}";
        if (warn)
            Debug.LogWarning(error, this);
        else if (Settings.logResult)
            Debug.Log(error, this);
        return false;
    }

    private sealed class ScanResult
    {
        public readonly List<Bounds> meshBounds = new List<Bounds>();
        public readonly List<Bounds> colliderBounds = new List<Bounds>();
        public readonly List<Transform> excludedRoots = new List<Transform>();
        public int terrains;
        public int twoD;
        public int outsideLayers;
        public Bounds bounds;
        public bool hasBounds;

        public void AddMesh(Bounds b) { meshBounds.Add(b); Encapsulate(b); }
        public void AddCollider(Bounds b) { colliderBounds.Add(b); Encapsulate(b); }

        private void Encapsulate(Bounds b)
        {
            if (hasBounds) bounds.Encapsulate(b);
            else { bounds = b; hasBounds = true; }
        }

        public bool Is2D(out string reason)
        {
            int threeD = meshBounds.Count + colliderBounds.Count + terrains;
            if (threeD == 0 && twoD > 0)
            {
                reason = $"{twoD} 2D object(s) and no 3D geometry";
                return true;
            }
            if (twoD > threeD)
            {
                reason = $"{twoD} 2D object(s) vs {threeD} 3D source(s)";
                return true;
            }
            if (hasBounds && bounds.size.z < 0.05f && bounds.size.y > 1f)
            {
                reason = "the 3D geometry lies in the XY plane";
                return true;
            }
            reason = null;
            return false;
        }
    }
}
