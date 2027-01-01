using UnityEngine;

/// <summary>
/// Hand-authored anchor. Put it inside a room prefab (roguelite rooms, manual rooms, WFC tiles) to say exactly
/// where content may stand. When a room contains anchor points, the adapters use them instead of the automatic
/// floor detection for that room. The transform position is the floor surface point.
/// </summary>
[AddComponentMenu("Procedural Generation/Level Population Anchor Point")]
public class LevelPopulationAnchorPoint : MonoBehaviour
{
    [Tooltip("When ticked, only the allowed categories may use this point (all unticked = unrestricted).")]
    public bool restrictCategories;
    public bool allowItem = true, allowEnemy = true, allowSpawner = true, allowSpawnPoint = true, allowPickup = true, allowCustom = true;
    [Tooltip("Random spread allowed around this point (and jitter when shared).")]
    [Min(0f)] public float footprintRadius = 0.25f;
    [Tooltip("Marks a player start: enemies/spawners keep playerStartClearance away. Nothing is placed here.")]
    public bool isPlayerStart;

    public int CategoryMask
    {
        get
        {
            if (!restrictCategories) return 0;
            int m = 0;
            if (allowItem) m |= LevelPopulationAnchor.CategoryBit(LevelPopulationCategory.Item);
            if (allowEnemy) m |= LevelPopulationAnchor.CategoryBit(LevelPopulationCategory.Enemy);
            if (allowSpawner) m |= LevelPopulationAnchor.CategoryBit(LevelPopulationCategory.Spawner);
            if (allowSpawnPoint) m |= LevelPopulationAnchor.CategoryBit(LevelPopulationCategory.SpawnPoint);
            if (allowPickup) m |= LevelPopulationAnchor.CategoryBit(LevelPopulationCategory.Pickup);
            if (allowCustom) m |= LevelPopulationAnchor.CategoryBit(LevelPopulationCategory.Custom);
            // All unticked would silently disable the point; treat it as unrestricted instead.
            return m == 0 ? 0 : m;
        }
    }

    public LevelPopulationAnchor ToAnchor(int regionIndex)
    {
        return new LevelPopulationAnchor(transform.position, regionIndex, footprintRadius, transform, this, CategoryMask);
    }

    void OnDrawGizmos()
    {
        Gizmos.color = isPlayerStart ? new Color(0.2f, 0.6f, 1f, 0.8f) : new Color(1f, 0.75f, 0.1f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, Mathf.Max(0.1f, footprintRadius));
    }
}
