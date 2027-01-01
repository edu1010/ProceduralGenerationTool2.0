using System.Collections.Generic;
using ProceduralGenerationTool.ManualRooms;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways, DisallowMultipleComponent, DefaultExecutionOrder(10)]
[AddComponentMenu("Procedural Generation/Generated Layout Population")]
public sealed class GeneratedLayoutPopulation : MonoBehaviour
{
    public LevelPopulationProfile profile;
    public LevelPopulationSettings settings = new LevelPopulationSettings();
    public bool populateOnPlay;

    [SerializeField, HideInInspector] private List<LevelPopulationRoot> outputs = new List<LevelPopulationRoot>();
    private WaveFunctionGenerator generator;

    private void OnEnable()
    {
        if (!TryGetComponent(out generator)) return;
        generator.LayoutGenerated += OnLayoutGenerated;
        generator.LayoutCleared += OnLayoutCleared;
    }

    private void OnDisable()
    {
        if (generator == null) return;
        generator.LayoutGenerated -= OnLayoutGenerated;
        generator.LayoutCleared -= OnLayoutCleared;
    }

    private void Start()
    {
        if (Application.IsPlaying(gameObject) && populateOnPlay && (generator == null || !generator.generateOnStart))
            Populate();
    }

    private void OnLayoutGenerated(WaveFunctionGenerator source)
    {
        if (profile != null) Populate();
    }

    private void OnLayoutCleared(WaveFunctionGenerator source) => Clear();

    public LevelPopulationResult Populate()
    {
        if (profile == null) return null;
        if (settings == null) settings = new LevelPopulationSettings();

        var anchors = CollectAnchors();
        if (anchors.Count == 0)
        {
            Debug.LogWarning("No walkable population anchors. Build the layout and bake 3D navigation, or add Level Population Anchor Points to floor prefabs.", this);
            return null;
        }

        if (!settings.keepPreviousContent || generator != null) Clear();
        var result = LevelPopulator.Populate(new LevelPopulationRequest
        {
            entries = profile.entries,
            settings = settings,
            anchors = anchors,
            rootName = "Generated Content",
            logContext = this
        });
        if (result.root == null) return result;

        var root = result.root.gameObject;
        if (root.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        root.transform.SetParent(transform, true);
        root.AddComponent<ExcludeFromGeneratedNavMesh>();
        foreach (var instance in result.root.Instances)
        {
            if (instance == null || instance.transform.IsChildOf(root.transform)) continue;
#if UNITY_EDITOR
            if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(instance, "Populate layout");
#endif
        }
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Undo.RegisterCreatedObjectUndo(root, "Populate layout");
            Undo.RegisterCompleteObjectUndo(this, "Populate layout");
        }
#endif
        outputs.Add(result.root);
        return result;
    }

    public void Clear()
    {
        if (outputs.Count == 0) return;
#if UNITY_EDITOR
        if (!Application.isPlaying) Undo.RegisterCompleteObjectUndo(this, "Clear layout content");
#endif
        foreach (var output in outputs)
        {
            if (output == null) continue;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                foreach (var instance in output.Instances)
                {
                    if (instance != null && !instance.transform.IsChildOf(output.transform))
                        Undo.DestroyObjectImmediate(instance);
                }
                Undo.DestroyObjectImmediate(output.gameObject);
                continue;
            }
#endif
            output.Clear();
        }
        outputs.Clear();
    }

    private LevelPopulationAnchorSet CollectAnchors()
    {
        bool xz = generator == null || generator.useXZPlane;
        var axis = settings.upAxis == LevelPopulationUpAxis.Auto
            ? (xz ? LevelPopulationUpAxis.PositiveY : LevelPopulationUpAxis.NegativeZ)
            : settings.upAxis;
        var anchors = new LevelPopulationAnchorSet(axis, name);
        var points = new List<LevelPopulationAnchorPoint>();
        if (generator != null && generator.Output != null)
        {
            var navigation = generator.Output.GetComponent<GeneratedLevelNavigation>();
            var filter = new NavMeshQueryFilter { areaMask = NavMesh.AllAreas };
            if (navigation != null) filter.agentTypeID = navigation.Settings.agentTypeID;
            float radius = Mathf.Min(generator.spacing.x, generator.spacing.y) * 0.45f;
            foreach (Transform tile in generator.Output)
            {
                if (AddExplicitAnchors(tile, 0, anchors, points)) continue;
                if (navigation != null && navigation.IsReady && NavMesh.SamplePosition(tile.position, out var hit, radius, filter))
                    anchors.AddPoint(hit.position, parent: tile);
            }
        }
        else if (TryGetComponent(out ManualRoomWorkspace workspace))
        {
            var rooms = workspace.GetRooms();
            for (int i = 0; i < rooms.Count; i++)
            {
                if (!rooms[i].isActiveAndEnabled || AddExplicitAnchors(rooms[i].transform, i, anchors, points)) continue;
                foreach (var piece in rooms[i].Pieces)
                {
                    if (piece.kind == ManualPieceKind.Floor && piece.instance != null && piece.instance.activeInHierarchy)
                        anchors.AddTile(piece.instance, i, settings.surface, Mathf.Min(workspace.cellSize.x, workspace.cellSize.y) * 0.5f);
                }
            }
        }
        return anchors;
    }

    private static bool AddExplicitAnchors(Transform root, int region, LevelPopulationAnchorSet anchors, List<LevelPopulationAnchorPoint> points)
    {
        root.GetComponentsInChildren(false, points);
        foreach (var point in points)
        {
            if (point.isPlayerStart) anchors.AddPlayerStart(point.transform.position);
            else anchors.Add(point.ToAnchor(region));
        }
        return points.Count != 0;
    }
}
