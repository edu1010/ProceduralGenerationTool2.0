using System;
using UnityEngine;

[Serializable]
public sealed class WaveFunctionRule
{
    public GameObject prefab;
    [Min(1)] public int weight = 1;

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
}

[CreateAssetMenu(menuName = "Procedural Generation/Wave Function Rule Set")]
public sealed class WaveFunctionRuleSet : ScriptableObject
{
    public WaveFunctionRule[] tiles = Array.Empty<WaveFunctionRule>();
}
