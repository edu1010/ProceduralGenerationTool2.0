using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
//using static LevelData;
[System.Serializable]
public struct GridSize
{
    public int maxHeight;
    public int maxWidth;
    public int minHeight;
    public int minWidth;

    public GridSize(int maxHeight, int maxWidth, int minHeight, int minWidth)
    {
        this.maxHeight = maxHeight;
        this.maxWidth = maxWidth;
        this.minHeight = minHeight;
        this.minWidth = minWidth;
    }
}
[System.Serializable]
public class Level
{
    public LevelData levelData;

#if UNITY_EDITOR
    public SerializedObject serializedLevelData;
    public SerializedProperty roomListProperty;
#endif
    [HideInInspector] public Vector2 scrollPosition;
    [HideInInspector] public bool[] roomFoldouts;
    [HideInInspector] public bool[][] eventFoldouts;
    /// <summary>Editor-only UI state for the "Level content" section (no effect on generation).</summary>
    [HideInInspector] public bool populationFoldout;

}


[System.Serializable]
public class LevelData :ScriptableObject
{
    [HideInInspector] public GridGenerator gridGenerator;
    [SerializeField]public List<RoomData> numberOfRooms = new List<RoomData>();
    [HideInInspector][SerializeField]public TypeOfCreation typeOfLevel;

    // ---------------------------------------------------------------------------------------------
    // Level content (enemies, spawners, spawn points, items). Independent of the legacy per-room
    // NumberOfEnemies / NumberOfSpwner / EventsInTheRoom fields, which keep working unchanged.
    // ---------------------------------------------------------------------------------------------

    [Tooltip("Prefabs placed on walkable floor after this level is generated. Exact counts, independent of the legacy enemy fields.")]
    [SerializeField] public List<LevelPopulationEntry> populationEntries = new List<LevelPopulationEntry>();

    [Tooltip("Optional reusable profiles (LevelPopulationProfile assets). Their entries are added after the inline entries.")]
    [SerializeField] public List<ScriptableObject> populationProfiles = new List<ScriptableObject>();

    [SerializeField] public LevelPopulationSettings populationSettings = new LevelPopulationSettings();

    /// <summary>Settings used for this level (never null).</summary>
    public LevelPopulationSettings PopulationSettings
    {
        get
        {
            if (populationSettings == null) populationSettings = new LevelPopulationSettings();
            return populationSettings;
        }
    }

    /// <summary>
    /// Appends every usable entry (inline entries first, then each profile in list order) to <paramref name="results"/>.
    /// Null entries, disabled entries, entries with count &lt;= 0 and profiles that are null or do not implement
    /// <see cref="ILevelPopulationSource"/> are skipped. Returns the number of entries appended.
    /// </summary>
    public int CollectPopulationEntries(List<LevelPopulationEntry> results)
    {
        if (results == null) return 0;
        int before = results.Count;
        AppendUsable(populationEntries, results);
        if (populationProfiles != null)
        {
            foreach (ScriptableObject profile in populationProfiles)
            {
                // Unity-null check first: a deleted asset is a non-null C# reference.
                if (profile == null || !(profile is ILevelPopulationSource source)) continue;
                IReadOnlyList<LevelPopulationEntry> entries = source.PopulationEntries;
                if (entries == null) continue;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i] != null && entries[i].IsUsable) results.Add(entries[i]);
                }
            }
        }
        return results.Count - before;
    }

    /// <summary>True if at least one entry would place something.</summary>
    public bool HasPopulationContent()
    {
        var scratch = new List<LevelPopulationEntry>();
        return CollectPopulationEntries(scratch) > 0;
    }

    static void AppendUsable(List<LevelPopulationEntry> source, List<LevelPopulationEntry> results)
    {
        if (source == null) return;
        foreach (LevelPopulationEntry e in source)
        {
            if (e != null && e.IsUsable) results.Add(e);
        }
    }
}
public enum TypeOfCreation
{
    RoomsConnetedWithAStar,
    RogueLite,
    Automata
}
public enum TypeOfEditor
{
    MANUAL_EDITOR,
    AUTOLEVEL
}
[System.Serializable]
public class RoomData
{
    public int NumberOfEnemies;
    public int NumberOfSpwner;
    public List<EventData> EventsInTheRoom = new List<EventData>();

}
[System.Serializable]
public class EventData
{
    public RoomEntryKind kind;
    public float ProbabilityOfConversionFloorInEvent;
    public GameObject FloorEvent;
    public RoomTriggerSettings trigger = new RoomTriggerSettings();
    [HideInInspector] public RoomEventController roomEventController;
}

public enum RoomEntryKind
{
    PlacePrefab = 0,
    Trigger = 1,
}

// =================================================================================================
// Level population data. Every field's zero/false value is a sensible default, because list elements
// added through SerializedProperty.arraySize++ may not run the field initializers.
// =================================================================================================

/// <summary>What a population entry represents. Only used for filtering, anchor rules and reporting;
/// the prefab itself can be anything.</summary>
public enum LevelPopulationCategory
{
    Item = 0,
    Enemy = 1,
    Spawner = 2,
    /// <summary>A coordinate marker. A null prefab creates an empty GameObject at the spot.</summary>
    SpawnPoint = 3,
    Pickup = 4,
    Custom = 5
}

/// <summary>
/// Direction that counts as "up, away from the floor". Height offsets are applied along it and scatter happens in
/// the plane perpendicular to it.
/// </summary>
public enum LevelPopulationUpAxis
{
    /// <summary>Connected rooms (XZ floor) use +Y; roguelite and automata (XY floor) use -Z.</summary>
    Auto = 0,
    /// <summary>3D: floor on the XZ plane, height goes up along +Y.</summary>
    PositiveY = 1,
    /// <summary>2D top-down: floor on the XY plane, "up" is toward a default camera looking down +Z (so -Z). Content
    /// drawn in front of the floor tiles.</summary>
    NegativeZ = 2,
    /// <summary>2D with the camera looking down -Z: "up" is +Z.</summary>
    PositiveZ = 3
}

/// <summary>How an anchor is reused once every matching floor anchor is occupied.</summary>
public enum LevelPopulationAnchorPolicy
{
    /// <summary>Use free anchors first; once they run out, keep placing on used anchors with a footprint jitter
    /// (the exact count is always honoured).</summary>
    PreferDistinct = 0,
    /// <summary>Never share an anchor; places fewer instances than requested (reported as a warning).</summary>
    DistinctOnly = 1,
    /// <summary>Pick anchors at random with replacement.</summary>
    AllowShared = 2
}

public enum LevelPopulationParentMode
{
    /// <summary>All content goes under one "LevelPopulation" root in the active scene (safe to clear).</summary>
    PopulationRoot = 0,
    /// <summary>Content is parented to the floor tile / room it stands on (moves and dies with it). Still tracked
    /// by the root, so clearing works.</summary>
    Anchor = 1
}

/// <summary>How an instance is positioned on the anchor surface.</summary>
public enum LevelPopulationPivot
{
    /// <summary>The lowest point of the instance's renderers (or colliders) sits exactly heightOffset above the
    /// floor surface, whatever the prefab pivot. Prevents sinking into the floor.</summary>
    BoundsBottom = 0,
    /// <summary>The prefab pivot sits heightOffset above the floor surface.</summary>
    Pivot = 1
}

public enum LevelPopulationDistribution
{
    /// <summary>Round-robin over rooms (shuffled order) so content spreads across the level.</summary>
    EvenAcrossRooms = 0,
    /// <summary>Uniformly random over every matching anchor (big rooms get more).</summary>
    RandomAnchors = 1
}

public enum LevelPopulationSurface
{
    /// <summary>Surface is the top of the anchor's active renderers along the up axis (transform position when it has none).</summary>
    BoundsTop = 0,
    /// <summary>Surface is the anchor transform position.</summary>
    TransformPosition = 1
}

/// <summary>One kind of content to place in a level.</summary>
[System.Serializable]
public class LevelPopulationEntry
{
    [Tooltip("Skip this entry without deleting it.")]
    public bool disabled;
    [Tooltip("Name used for the instances and in reports. Defaults to the prefab name.")]
    public string label;
    public LevelPopulationCategory category;
    [Tooltip("Any prefab. May be null only for SpawnPoint (an empty marker is created).")]
    public GameObject prefab;
    [Tooltip("Exact number of instances in the level.")]
    [Min(0)] public int count;
    [Tooltip("Distance above the floor surface along the level up axis (+Y in 3D, toward the camera in 2D). Negative values sink into the floor.")]
    public float heightOffset;
    public LevelPopulationPivot pivot;
    [Tooltip("0 = any room. 1..N = only that room (room order of the generator).")]
    [Min(0)] public int roomNumber;
    public LevelPopulationDistribution distribution;
    [Tooltip("Random offset around the anchor in the floor plane, clamped to the anchor's cell footprint (so it stays on that floor cell). 0 = cell centre.")]
    [Min(0f)] public float scatterRadius;
    [Tooltip("Random rotation around the up axis (otherwise prefab rotation).")]
    public bool randomRotation;
    [Tooltip("Endless levels only (index past the authored levels): scale the count with GameData's difficulty curve, like the legacy enemy counts.")]
    public bool scaleWithDifficulty;

    public bool IsUsable => !disabled && count > 0 && (prefab != null || category == LevelPopulationCategory.SpawnPoint);

    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrEmpty(label)) return label;
            if (prefab != null) return prefab.name;
            return category.ToString();
        }
    }

    public LevelPopulationEntry() { }

    public LevelPopulationEntry(GameObject prefab, int count, float heightOffset = 0f,
        LevelPopulationCategory category = LevelPopulationCategory.Item)
    {
        this.prefab = prefab;
        this.count = count;
        this.heightOffset = heightOffset;
        this.category = category;
    }
}

/// <summary>Per-level placement rules.</summary>
[System.Serializable]
public class LevelPopulationSettings
{
    [Tooltip("Same seed + same generated level = same placement.")]
    public bool useFixedSeed;
    public int seed;
    public LevelPopulationUpAxis upAxis;
    public LevelPopulationAnchorPolicy anchorPolicy;
    public LevelPopulationParentMode parentMode;
    public LevelPopulationSurface surface;
    [Tooltip("Keep the previous population of this scene instead of clearing it before populating again.")]
    public bool keepPreviousContent;
    [Tooltip("Minimum distance between placed instances, in the floor plane (0 = off). Relaxed with a warning when it cannot be met, unless DistinctOnly.")]
    [Min(0f)] public float minSpacing;
    [Tooltip("Enemies and spawners are kept at least this far from player start points (0 = off).")]
    [Min(0f)] public float playerStartClearance;
    [Tooltip("Optional physics check: anchors overlapping these layers are skipped (Nothing = off).")]
    public LayerMask blockingLayers;
    [Tooltip("Radius of the physics check above the surface.")]
    [Min(0f)] public float clearanceRadius;

    /// <summary>Resolves <see cref="upAxis"/> to a unit vector; <paramref name="autoFallback"/> is used for Auto.</summary>
    public Vector3 ResolveUp(LevelPopulationUpAxis autoFallback)
    {
        LevelPopulationUpAxis axis = upAxis == LevelPopulationUpAxis.Auto ? autoFallback : upAxis;
        switch (axis)
        {
            case LevelPopulationUpAxis.NegativeZ: return Vector3.back;
            case LevelPopulationUpAxis.PositiveZ: return Vector3.forward;
            default: return Vector3.up;
        }
    }

    public LevelPopulationSettings Clone()
    {
        return (LevelPopulationSettings)MemberwiseClone();
    }
}

/// <summary>Anything that provides population entries (implemented by the LevelPopulationProfile asset in Core).</summary>
public interface ILevelPopulationSource
{
    IReadOnlyList<LevelPopulationEntry> PopulationEntries { get; }
}
