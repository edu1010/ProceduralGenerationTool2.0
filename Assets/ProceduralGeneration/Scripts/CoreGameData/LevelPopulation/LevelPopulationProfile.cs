using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reusable list of population entries (e.g. "Forest enemies", "Boss floor loot"). Reference it from any number of
/// LevelData assets (LevelData.populationProfiles); entries are added after the level's inline entries.
/// </summary>
[CreateAssetMenu(fileName = "LevelPopulationProfile", menuName = "Procedural Generation/Level Population Profile")]
public class LevelPopulationProfile : ScriptableObject, ILevelPopulationSource
{
    [TextArea] public string notes;
    public List<LevelPopulationEntry> entries = new List<LevelPopulationEntry>();

    public IReadOnlyList<LevelPopulationEntry> PopulationEntries => entries;

    /// <summary>Total instances requested by the usable entries.</summary>
    public int TotalRequested
    {
        get
        {
            int total = 0;
            if (entries == null) return 0;
            foreach (var e in entries) if (e != null && e.IsUsable) total += e.count;
            return total;
        }
    }
}
