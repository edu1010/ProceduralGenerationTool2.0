using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Which scene geometry the NavMesh is built from.</summary>
public enum GeneratedNavigationGeometry
{
    /// <summary>Physics colliders when most generated geometry has them, otherwise render meshes.</summary>
    Auto = 0,
    PhysicsColliders = 1,
    RenderMeshes = 2,
}

/// <summary>How the 2D / 3D nature of the generated level is handled.</summary>
public enum GeneratedNavigationDimension
{
    /// <summary>Skip the bake when the level is 2D (only 2D colliders / sprites, or 3D geometry lying in the XY plane).</summary>
    Auto = 0,
    /// <summary>Always bake a 3D NavMesh.</summary>
    Force3D = 1,
    /// <summary>Never bake (2D workflows that use their own pathfinding).</summary>
    Skip = 2,
}

/// <summary>Result of the last <see cref="GeneratedLevelNavigation"/> operation.</summary>
public enum GeneratedNavigationStatus
{
    NotBaked = 0,
    /// <summary>A NavMesh was built for the root and walkable area was found.</summary>
    Baked = 1,
    /// <summary>The NavMesh was removed by Clear().</summary>
    Cleared = 2,
    /// <summary>Not baked: the level is 2D (or the dimension mode is Skip).</summary>
    Skipped2D = 3,
    /// <summary>Baking is disabled by the generator settings.</summary>
    Disabled = 4,
    /// <summary>No geometry in scope (layers, exclusions, inactive objects, geometry source).</summary>
    NoGeometry = 5,
    /// <summary>A NavMesh was built but nothing is walkable for the agent.</summary>
    NoWalkableArea = 6,
    /// <summary>The agent type id does not exist in the Navigation settings.</summary>
    InvalidAgent = 7,
    /// <summary>The root is missing / inactive or the builder failed.</summary>
    Failed = 8,
}

/// <summary>Bake rules for one generated level root. Copied per root, so several maps can use different rules.</summary>
[Serializable]
public class GeneratedLevelNavigationSettings
{
    public const int DefaultLayerMask = ~((1 << 2) | (1 << 5)); // Everything except Ignore Raycast and UI.

    [Header("Agent")]
    [Tooltip("NavMesh agent type (Window > AI > Navigation > Agents). 0 = Humanoid.")]
    [NavMeshAgentTypeId] public int agentTypeID = 0;

    [Tooltip("Area assigned to collected geometry (0 = Walkable).")]
    [Min(0)] public int defaultArea = 0;

    [Header("Geometry")]
    [Tooltip("Only objects on these layers (below the level root) are baked.")]
    public LayerMask includedLayers = DefaultLayerMask;

    [Tooltip("Build from physics colliders or render meshes. Auto picks colliders when most generated geometry has them.")]
    public GeneratedNavigationGeometry geometry = GeneratedNavigationGeometry.Auto;

    [Tooltip("Auto skips 2D levels (2D colliders / sprites only, or geometry lying in the XY plane).")]
    public GeneratedNavigationDimension dimension = GeneratedNavigationDimension.Auto;

    [Header("Exclusions (furniture, spawners, events)")]
    [Tooltip("Do not bake objects that carry a NavMeshAgent.")]
    public bool ignoreNavMeshAgents = true;

    [Tooltip("Do not bake objects that carry a NavMeshObstacle.")]
    public bool ignoreNavMeshObstacles = true;

    [Tooltip("Do not bake objects with a non-kinematic Rigidbody (they move).")]
    public bool excludeDynamicRigidbodies = true;

    [Tooltip("Objects (and their children) with a component of one of these type names are not baked. " +
             "ExcludeFromGeneratedNavMesh always excludes.")]
    public List<string> excludedComponentTypes = new List<string> { "Spawner", "TeleportPlayer" };

    [Tooltip("Objects (and their children) whose name contains one of these fragments (case-insensitive) are not baked.")]
    public List<string> excludedNameFragments = new List<string> { "Spawner", "Enemy", "Furniture" };

    [Tooltip("Objects (and their children) with one of these tags are not baked.")]
    public List<string> excludedTags = new List<string>();

    [Header("Advanced build settings")]
    public bool overrideVoxelSize = false;
    [Min(0.01f)] public float voxelSize = 0.1666667f;
    public bool overrideTileSize = false;
    [Min(16)] public int tileSize = 256;
    [Tooltip("Islands smaller than this area (m²) are dropped, e.g. the tops of thin walls.")]
    [Min(0f)] public float minRegionArea = 2f;
    public bool buildHeightMesh = false;

    [Header("Diagnostics / lifecycle")]
    [Tooltip("After baking, sample the NavMesh on the generated geometry and fail if nothing is walkable.")]
    public bool verifyWalkableArea = true;

    [Tooltip("A NavMesh baked in edit mode is not saved as an asset. Rebuild it when play mode starts if it is missing.")]
    public bool rebakeOnPlayIfMissing = true;

    [Tooltip("Log a summary after each bake (failures are always logged).")]
    public bool logResult = true;

    public void Sanitize()
    {
        defaultArea = Mathf.Clamp(defaultArea, 0, 31);
        voxelSize = Mathf.Max(0.01f, voxelSize);
        tileSize = Mathf.Max(16, tileSize);
        minRegionArea = Mathf.Max(0f, minRegionArea);
        if (excludedComponentTypes == null) excludedComponentTypes = new List<string>();
        if (excludedNameFragments == null) excludedNameFragments = new List<string>();
        if (excludedTags == null) excludedTags = new List<string>();
    }

    public GeneratedLevelNavigationSettings Clone()
    {
        var c = (GeneratedLevelNavigationSettings)MemberwiseClone();
        c.excludedComponentTypes = new List<string>(excludedComponentTypes ?? new List<string>());
        c.excludedNameFragments = new List<string>(excludedNameFragments ?? new List<string>());
        c.excludedTags = new List<string>(excludedTags ?? new List<string>());
        return c;
    }
}

/// <summary>Draws an int field as a NavMesh agent type popup.</summary>
public class NavMeshAgentTypeIdAttribute : PropertyAttribute { }
