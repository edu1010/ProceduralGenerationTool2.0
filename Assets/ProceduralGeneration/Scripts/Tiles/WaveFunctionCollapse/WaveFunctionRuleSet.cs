using System;
using UnityEngine;

[Serializable]
public sealed class WaveFunctionRule
{
    public GameObject prefab;
    [Min(1)] public int weight = 1;

    [Tooltip("Clockwise quarter turns applied on top of the prefab's authored rotation " +
             "(around Y on the XZ plane, around Z on the XY plane). Edge labels below describe the tile AFTER turning. " +
             "The prefab root pivot should sit at the cell centre.")]
    [Range(0, 3)] public int quarterTurns;

    [Header("Opposite edges must have identical labels. Blank matches blank.")]
    public string north;
    public string east;
    public string south;
    public string west;

    internal string Socket(int direction)
    {
        switch (direction)
        {
            case 0: return north ?? "";
            case 1: return east ?? "";
            case 2: return south ?? "";
            default: return west ?? "";
        }
    }

    /// <summary>Quarter turns normalised to 0..3, tolerating hand-edited or legacy values.</summary>
    public int NormalizedQuarterTurns => ((quarterTurns % 4) + 4) % 4;

    /// <summary>
    /// Rotation to prepend to the prefab's own local rotation. Clockwise when looking down at the layout plane
    /// (down -Y for XZ, along +Z for XY), so a turn of 1 maps north onto east.
    /// </summary>
    public Quaternion PlaneRotation(bool useXZPlane)
    {
        float degrees = 90f * NormalizedQuarterTurns;
        return useXZPlane ? Quaternion.Euler(0f, degrees, 0f) : Quaternion.Euler(0f, 0f, -degrees);
    }
}

[CreateAssetMenu(menuName = "Procedural Generation/Wave Function Rule Set")]
public sealed class WaveFunctionRuleSet : ScriptableObject
{
    public WaveFunctionRule[] tiles = Array.Empty<WaveFunctionRule>();

    [Header("Layout Hint (optional)")]
    [Tooltip("When enabled, editor tools offer to apply this cell spacing and plane to generators using the rule set.")]
    public bool hasLayoutHint;
    [Tooltip("Distance between neighbouring cell centres (x = east, y = north). Match your prefab footprint.")]
    public Vector2 cellSpacing = Vector2.one;
    [Tooltip("The tiles were authored for the XZ ground plane (3D) rather than XY (2D).")]
    public bool useXZPlane;

    /// <summary>Returns the authored spacing/plane when the hint is enabled and the spacing is usable.</summary>
    public bool TryGetLayoutHint(out Vector2 spacing, out bool xzPlane)
    {
        spacing = cellSpacing;
        xzPlane = useXZPlane;
        return hasLayoutHint && spacing.x > 0 && spacing.y > 0 &&
               !float.IsInfinity(spacing.x) && !float.IsInfinity(spacing.y);
    }
}
