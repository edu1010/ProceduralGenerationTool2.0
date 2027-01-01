# Enemy Examples

Three small, original sample enemies built from Unity primitives and built-in sprites, plus a reusable spawner.
They don't depend on any other part of the tool, and the legacy `Prefabs/Examples` assets are not touched.

## Try them

`Tools > Procedural Generation > Enemy Examples >`

| Menu item | What you get (in a new, unsaved scene) |
|---|---|
| Create 2D Top-Down Sandbox | Walled arena, obstacles, circling green target, 2 spawners, 1 placed pursuer |
| Create 2D Platformer Sandbox | Ground, 2 ledge platforms, step wall, ping-pong target, 2 spawners, 1 placed patroller |
| Create 3D Shooter Sandbox | Floor, walls, pillars, circling capsule target, optional runtime NavMesh, 2 spawners, 1 placed shooter |
| Show Example Prefabs | Pings `Resources/EnemyExamples` |
| Validate Example Assets | Checks the prefabs, components and references |

Press Play. The target flashes white when it takes damage. It refills its health, so it never dies.
With the legacy Input Manager, arrow keys / WASD take manual control of the target.
In the 3D sandbox, disable **Runtime NavMesh (optional)** before pressing Play to see the fallback that works without a NavMesh.

## Prefabs (`Assets/ProceduralGeneration/Resources/EnemyExamples`)

| Prefab | Components |
|---|---|
| `EnemyExample_TopDownPursuer2D` | SpriteRenderer, Rigidbody2D (gravity 0, rotation frozen), CircleCollider2D, `EnemyExampleTopDownPursuer2D` |
| `EnemyExample_PlatformPatrol2D` | SpriteRenderer, Rigidbody2D (dynamic, gravity 3), BoxCollider2D, `EnemyExamplePlatformPatrol2D` |
| `EnemyExample_Shooter3D` | Rigidbody, CapsuleCollider, NavMeshAgent (disabled), `EnemyExampleShooter3D`, capsule body + Muzzle |
| `EnemyExample_Projectile3D` | Sphere mesh, `EnemyExampleProjectile3D` (no collider, sphere-casts) |
| `EnemyExample_Spawner_TopDown2D / _Platform2D / _Shooter3D` | `EnemyExampleSpawner` pointing at the matching enemy |

They can be loaded at runtime with `Resources.Load<GameObject>("EnemyExamples/EnemyExample_Shooter3D")`.

## Targets

Each enemy has a `targeting` block. It picks a target in this order:

1. the assigned **Target**
2. the nearest active object tagged **Fallback Tag** (default `Player`; an undefined tag is ignored)
3. the nearest `EnemyExampleDemoTarget`

With none of these, the enemy idles. It searches again every `reacquireInterval` seconds.
Code can call `IEnemyExampleTargetReceiver.SetTarget(transform)`. The spawner does this for you when **Target For Spawned** is set.

## NavMesh (3D shooter)

The agent stays disabled until the shooter finds a NavMesh within `navMeshSampleDistance`.
While the agent drives, the Rigidbody is kinematic.
If the agent leaves the mesh, if there is no mesh, or if the target can't be reached, the shooter switches to direct Rigidbody movement. In direct mode it won't walk off edges. It retries the NavMesh every `navRetryInterval` seconds.

## Spawner API

`EnemyExampleSpawner`: `enemyPrefab`, `spawnPoint` (empty = own transform), `plane`, `spawnRadius`, `spawnOnStart`,
`initialDelay`, `spawnInterval`, `maxAlive`, `maxTotal` (0 = unlimited), `targetForSpawned`, `parentToSpawner`.

- Methods: `StartSpawning()`, `StopSpawning()`, `SpawnOne()`, `ResetSpawner(bool destroyAlive)`
- Properties: `AliveCount`, `TotalSpawned`, `IsExhausted`, `CanSpawn`
- Event: `Spawned`

An instance that is destroyed or deactivated frees its slot.

Materials use the Built-in Standard shader. On URP/HDRP, convert them or assign your own.
