using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[AddComponentMenu("Procedural Generation/Wave Function Generator")]
public sealed class WaveFunctionGenerator : MonoBehaviour
{
    public WaveFunctionRuleSet ruleSet;
    [Min(1)] public int width = 16;
    [Min(1)] public int height = 16;
    public int seed = 1;
    [Range(1, 100)] public int maxAttempts = 8;
    public Vector2 spacing = Vector2.one;
    [Tooltip("North points along local Z instead of Y (3D ground plane). Prefabs retain their authored rotation; " +
             "a rule's quarter turns are applied on top of it.")]
    public bool useXZPlane;
    public bool generateOnStart;
    [Tooltip("Bake navigation for the generated XZ layout before spawning content.")]
    public bool buildNavigation;
    public GeneratedLevelNavigationSettings navigationSettings = new GeneratedLevelNavigationSettings();

    [SerializeField, HideInInspector] private Transform output;
    public Transform Output => output;
    public event System.Action<WaveFunctionGenerator> LayoutGenerated;
    public event System.Action<WaveFunctionGenerator> LayoutCleared;

    private void Start()
    {
        if (generateOnStart) Generate();
        else if (useXZPlane && buildNavigation && output != null && !output.TryGetComponent<GeneratedLevelNavigation>(out _))
            GeneratedLevelNavigation.TryBakeRoot(output.gameObject, out _, navigationSettings);
    }

    [ContextMenu("Generate")]
    private void Generate()
    {
        if (!TryGenerate(out string error)) Debug.LogWarning(error, this);
    }

    public bool TryGenerate(out string error)
    {
        if (!ruleSet)
        {
            error = "Assign a wave function rule set.";
            return false;
        }
        if (!(spacing.x > 0 && spacing.y > 0) || float.IsInfinity(spacing.x) || float.IsInfinity(spacing.y))
        {
            error = "Use finite, positive tile spacing.";
            return false;
        }
        if ((width - 1d) * spacing.x > float.MaxValue || (height - 1d) * spacing.y > float.MaxValue)
        {
            error = "Tile positions would overflow. Reduce the grid size or tile spacing.";
            return false;
        }
        var tiles = ruleSet.tiles;
        for (int i = 0; tiles != null && i < tiles.Length; i++)
        {
            if (tiles[i] == null || !tiles[i].prefab || tiles[i].prefab.scene.IsValid())
            {
                error = $"Assign a prefab asset to tile {i}.";
                return false;
            }
        }
        if (!WaveFunctionSolver.TrySolve(tiles, width, height, seed, maxAttempts, out var layout, out error))
            return false;

        // Stage the hierarchy while inactive so prefab callbacks see the finished layout.
        GameObject container = null;
        int iCell = -1;
        try
        {
            container = new GameObject("Wave Function Output");
            container.SetActive(false);
            container.transform.SetParent(transform, false);
            if (container.transform.parent != transform)
                throw new System.InvalidOperationException("Unity refused to parent the layout to this generator.");

            for (iCell = 0; iCell < layout.Length; iCell++)
            {
                WaveFunctionRule rule = tiles[layout[iCell]];
                GameObject prefab = rule.prefab;
                GameObject instance;
#if UNITY_EDITOR
                if (!Application.isPlaying)
                    instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, container.transform);
                else
#endif
                    instance = Instantiate(prefab, container.transform, false);
                if (!instance)
                    throw new System.InvalidOperationException($"Unity could not instantiate '{prefab.name}'.");
                if (instance.transform.parent != container.transform)
                {
                    if (Application.isPlaying) Destroy(instance);
                    else DestroyImmediate(instance);
                    throw new System.InvalidOperationException($"Unity could not parent '{prefab.name}' to the layout.");
                }

                float x = iCell % width * spacing.x;
                float y = iCell / width * spacing.y;
                instance.transform.localPosition = useXZPlane ? new Vector3(x, 0, y) : new Vector3(x, y, 0);
                // Untouched for unturned tiles, so their authored rotation is not even recorded as an override.
                if (rule.NormalizedQuarterTurns != 0)
                    instance.transform.localRotation = rule.PlaneRotation(useXZPlane) * prefab.transform.localRotation;
#if UNITY_EDITOR
                if (!Application.isPlaying)
                    PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
#endif
            }
        }
        catch (System.Exception exception)
        {
            if (container)
            {
                if (Application.isPlaying) Destroy(container);
                else DestroyImmediate(container);
            }
            string item = iCell < 0 ? "output" : $"tile {layout[iCell]} at ({iCell % width}, {iCell / width})";
            error = $"Failed to create {item}. {exception.Message}";
            return false;
        }
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            container.SetActive(true);
            Undo.RegisterCreatedObjectUndo(container, "Generate wave function layout");
            Undo.RegisterCompleteObjectUndo(this, "Set wave function output");
            if (output && output.parent == transform) Undo.DestroyObjectImmediate(output.gameObject);
            output = container.transform;
            PrefabUtility.RecordPrefabInstancePropertyModifications(this);
            FinishGeneration();
            return true;
        }
#endif
        Clear();
        output = container.transform;
        container.SetActive(true);
        FinishGeneration();
        return true;
    }

    private void FinishGeneration()
    {
        if (useXZPlane && buildNavigation && output.gameObject.activeInHierarchy)
            GeneratedLevelNavigation.TryBakeRoot(output.gameObject, out _, navigationSettings);
        LayoutGenerated?.Invoke(this);
    }

    [ContextMenu("Clear")]
    public void Clear()
    {
        if (!output || output.parent != transform) return;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Undo.RegisterCompleteObjectUndo(this, "Clear wave function output");
            Undo.DestroyObjectImmediate(output.gameObject);
            output = null;
            PrefabUtility.RecordPrefabInstancePropertyModifications(this);
            LayoutCleared?.Invoke(this);
            return;
        }
#endif
        output.gameObject.SetActive(false);
        Destroy(output.gameObject);
        output = null;
        LayoutCleared?.Invoke(this);
    }
}
