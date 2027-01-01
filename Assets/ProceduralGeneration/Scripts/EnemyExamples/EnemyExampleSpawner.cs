using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Reusable, bounded enemy spawner. Works with any prefab (2D or 3D): spawns at its own position
    /// (or <see cref="spawnPoint"/>) every <see cref="spawnInterval"/> seconds while fewer than
    /// <see cref="maxAlive"/> spawned instances exist, and stops for good after <see cref="maxTotal"/>
    /// spawns (0 = no total limit). Optionally hands <see cref="targetForSpawned"/> to every
    /// <see cref="IEnemyExampleTargetReceiver"/> on the spawned instance.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyExampleSpawner : MonoBehaviour
    {
        public enum SpawnPlane { XZ3D, XY2D }

        [Tooltip("Any prefab. Example enemies live in Resources/EnemyExamples.")]
        public GameObject enemyPrefab;

        [Tooltip("Optional spawn position/rotation. Empty = this spawner's transform.")]
        public Transform spawnPoint;

        [Tooltip("Plane used for the random spawn offset and rotation (XY2D spawns with identity rotation).")]
        public SpawnPlane plane = SpawnPlane.XZ3D;

        [Tooltip("Random offset radius around the spawn position (0 = exact position).")]
        [Min(0f)] public float spawnRadius = 0f;

        [Header("Timing and limits")]
        public bool spawnOnStart = true;
        [Min(0f)] public float initialDelay = 0.5f;
        [Min(0.05f)] public float spawnInterval = 2f;
        [Min(1)] public int maxAlive = 3;

        [Tooltip("Total spawns allowed over the spawner's life (0 = unlimited, still capped by Max Alive).")]
        [Min(0)] public int maxTotal = 0;

        [Header("Spawned instances")]
        [Tooltip("Optional target passed to IEnemyExampleTargetReceiver components. Empty = enemies use their own fallback.")]
        public Transform targetForSpawned;

        [Tooltip("Parent spawned instances under this spawner (keeps the hierarchy tidy).")]
        public bool parentToSpawner = true;

        /// <summary>Raised after every successful spawn.</summary>
        public event Action<EnemyExampleSpawner, GameObject> Spawned;

        private readonly List<GameObject> alive = new List<GameObject>();
        private int totalSpawned;
        private float nextSpawnTime;
        private bool running;
        private bool warnedMissingPrefab;

        public bool IsRunning => running;
        public int TotalSpawned => totalSpawned;
        public bool IsExhausted => maxTotal > 0 && totalSpawned >= maxTotal;

        public int AliveCount
        {
            get
            {
                PruneDead();
                return alive.Count;
            }
        }

        /// <summary>Spawned instances that still exist.</summary>
        public IReadOnlyList<GameObject> Alive
        {
            get
            {
                PruneDead();
                return alive;
            }
        }

        public bool CanSpawn => enemyPrefab != null && !IsExhausted && AliveCount < maxAlive;

        private void Start()
        {
            if (spawnOnStart) StartSpawning();
        }

        /// <summary>Begins timed spawning (first spawn after <see cref="initialDelay"/>).</summary>
        public void StartSpawning()
        {
            running = true;
            nextSpawnTime = Time.time + initialDelay;
        }

        public void StopSpawning()
        {
            running = false;
        }

        /// <summary>Clears counters (and optionally destroys everything this spawner created).</summary>
        public void ResetSpawner(bool destroyAlive)
        {
            if (destroyAlive)
            {
                for (int i = 0; i < alive.Count; i++)
                {
                    if (alive[i] != null) Destroy(alive[i]);
                }
            }
            alive.Clear();
            totalSpawned = 0;
            nextSpawnTime = Time.time + initialDelay;
        }

        private void Update()
        {
            if (!running || Time.time < nextSpawnTime) return;
            if (IsExhausted)
            {
                running = false;
                return;
            }
            if (!CanSpawn) return; // wait for a free slot; the interval restarts on the next spawn

            SpawnOne();
            nextSpawnTime = Time.time + spawnInterval;
        }

        /// <summary>Spawns one instance right now if the limits allow it. Returns null otherwise.</summary>
        public GameObject SpawnOne()
        {
            if (enemyPrefab == null)
            {
                if (!warnedMissingPrefab)
                {
                    warnedMissingPrefab = true;
                    Debug.LogWarning($"{name}: EnemyExampleSpawner has no Enemy Prefab assigned.", this);
                }
                return null;
            }
            if (!CanSpawn) return null;

            Transform origin = spawnPoint != null ? spawnPoint : transform;
            Vector3 position = origin.position;
            if (spawnRadius > 0f)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * spawnRadius;
                position += plane == SpawnPlane.XY2D ? new Vector3(offset.x, offset.y, 0f) : new Vector3(offset.x, 0f, offset.y);
            }
            Quaternion rotation = plane == SpawnPlane.XY2D
                ? Quaternion.identity
                : Quaternion.Euler(0f, origin.eulerAngles.y, 0f);

            GameObject instance = Instantiate(enemyPrefab, position, rotation, parentToSpawner ? transform : null);
            totalSpawned++;
            instance.name = $"{enemyPrefab.name} #{totalSpawned}";

            if (targetForSpawned != null)
            {
                IEnemyExampleTargetReceiver[] receivers = instance.GetComponentsInChildren<IEnemyExampleTargetReceiver>(true);
                for (int i = 0; i < receivers.Length; i++) receivers[i].SetTarget(targetForSpawned);
            }

            alive.Add(instance);
            Spawned?.Invoke(this, instance);
            return instance;
        }

        private void PruneDead()
        {
            for (int i = alive.Count - 1; i >= 0; i--)
            {
                // Destroyed or deactivated (e.g. returned to a pool) instances free their slot.
                if (alive[i] == null || !alive[i].activeSelf) alive.RemoveAt(i);
            }
        }

        private void OnDrawGizmos()
        {
            Transform origin = spawnPoint != null ? spawnPoint : transform;
            Gizmos.color = new Color(0.75f, 0.3f, 1f, 0.9f);
            Gizmos.DrawWireSphere(origin.position, Mathf.Max(0.25f, spawnRadius));
        }
    }
}
