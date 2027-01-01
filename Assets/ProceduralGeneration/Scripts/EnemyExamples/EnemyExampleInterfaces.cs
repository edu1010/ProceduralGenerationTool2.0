using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Implemented by example enemies so a spawner (or any other code) can hand them a target
    /// without knowing the concrete enemy type. Passing null clears the assignment and the enemy
    /// falls back to its tag / demo-target lookup.
    /// </summary>
    public interface IEnemyExampleTargetReceiver
    {
        void SetTarget(Transform target);
    }

    /// <summary>Anything that can be hurt by the example enemies and projectiles.</summary>
    public interface IEnemyExampleDamageable
    {
        void ApplyDamage(float amount, GameObject source);
    }
}
