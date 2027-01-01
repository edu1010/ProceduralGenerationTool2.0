using System;
using UnityEngine;
using UnityEngine.AI;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// 3D enemy that approaches its target up to <see cref="preferredDistance"/> and fires
    /// <see cref="EnemyExampleProjectile3D"/> shots when the target is in range, in front and visible.
    ///
    /// Movement has two modes:
    /// <list type="bullet">
    /// <item>NavMesh: used only when a (disabled) NavMeshAgent is attached, <see cref="useNavMeshIfAvailable"/>
    /// is on and a NavMesh exists near the enemy. The Rigidbody is made kinematic while the agent drives.</item>
    /// <item>Direct (fallback): a dynamic Rigidbody walks straight toward the target and refuses to walk
    /// off edges. Used when there is no agent, no baked NavMesh, or the agent leaves the mesh. The enemy
    /// keeps retrying the NavMesh every <see cref="navRetryInterval"/> seconds.</item>
    /// </list>
    /// The root pivot is expected at the feet.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class EnemyExampleShooter3D : MonoBehaviour, IEnemyExampleTargetReceiver
    {
        public EnemyExampleTargeting targeting = new EnemyExampleTargeting();

        [Header("Movement")]
        [Min(0f)] public float moveSpeed = 3.5f;
        [Min(0f)] public float acceleration = 20f;

        [Tooltip("Yaw speed in degrees per second.")]
        [Min(0f)] public float turnSpeed = 360f;

        [Tooltip("Only react to targets closer than this (0 = unlimited).")]
        [Min(0f)] public float detectionRange = 20f;

        [Tooltip("Stop approaching when this close (keeps shooting).")]
        [Min(0f)] public float preferredDistance = 6f;

        [Tooltip("Direct mode only: do not walk forward when there is no ground ahead.")]
        public bool stopAtEdges = true;

        public LayerMask groundMask = ~0;
        [Min(0.1f)] public float edgeProbeDistance = 0.8f;
        [Min(0.1f)] public float edgeProbeDepth = 1.5f;

        [Header("Navigation (optional)")]
        [Tooltip("Use an attached NavMeshAgent when a NavMesh is found near the enemy.")]
        public bool useNavMeshIfAvailable = true;

        [Min(0.1f)] public float navMeshSampleDistance = 2f;
        [Min(0.05f)] public float repathInterval = 0.25f;

        [Tooltip("Seconds between attempts to (re)join a NavMesh while in direct mode.")]
        [Min(0.1f)] public float navRetryInterval = 1f;

        [Header("Shooting")]
        [Tooltip("Prefab with EnemyExampleProjectile3D (added automatically if missing). Empty = runtime sphere.")]
        public GameObject projectilePrefab;

        [Tooltip("Spawn point and forward for projectiles. Empty = 1.2 m up, 0.8 m forward.")]
        public Transform muzzle;

        [Min(0f)] public float fireRange = 12f;
        [Min(0.05f)] public float fireInterval = 1.2f;
        [Min(0f)] public float projectileSpeed = 14f;
        [Min(0f)] public float projectileDamage = 10f;

        [Tooltip("Only fire when the target is within this many degrees of the facing direction.")]
        [Range(1f, 180f)] public float aimConeDegrees = 15f;

        public bool requireLineOfSight = true;
        public LayerMask lineOfSightMask = ~0;

        /// <summary>Raised after each shot.</summary>
        public event Action<EnemyExampleShooter3D, EnemyExampleProjectile3D> Fired;

        private static readonly RaycastHit[] losBuffer = new RaycastHit[16];

        private Rigidbody body;
        private NavMeshAgent agent;
        private Transform currentTarget;
        private Transform aimOwner;
        private Collider aimCollider;
        private bool navActive;
        private RigidbodyInterpolation directInterpolation = RigidbodyInterpolation.Interpolate;
        private float nextRepathTime;
        private float nextNavRetryTime;
        private float nextFireTime;
        private int shotsFired;

        public Transform CurrentTarget => currentTarget;
        /// <summary>True while the NavMeshAgent drives movement.</summary>
        public bool UsingNavMesh => navActive;
        public int ShotsFired => shotsFired;

        public void SetTarget(Transform target)
        {
            targeting.Assign(target);
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.freezeRotation = true;
            agent = GetComponent<NavMeshAgent>();
            if (agent != null) agent.enabled = false;
            nextFireTime = Time.time + UnityEngine.Random.Range(0.3f, 0.3f + fireInterval);
        }

        private void Start()
        {
            TryEnableNavMesh();
        }

        private void OnDisable()
        {
            if (navActive) DisableNavMesh();
        }

        private void Update()
        {
            currentTarget = targeting.Resolve(transform.position);

            if (navActive)
            {
                if (!agent.enabled || !agent.isOnNavMesh) DisableNavMesh();
                else UpdateNavMesh();
            }
            else if (useNavMeshIfAvailable && agent != null && Time.time >= nextNavRetryTime)
            {
                nextNavRetryTime = Time.time + navRetryInterval;
                TryEnableNavMesh();
            }

            if (currentTarget == null) return;
            Vector3 flat = Flat(currentTarget.position - transform.position);
            if (!InDetectionRange(flat.magnitude)) return;

            if (navActive) transform.rotation = RotateYaw(transform.rotation, flat, turnSpeed * Time.deltaTime);
            TryFire(currentTarget);
        }

        private void FixedUpdate()
        {
            if (navActive || body.isKinematic) return;

            Vector3 velocity = EnemyExamplePhysicsCompat.GetVelocity(body);
            Vector3 desired = Vector3.zero;
            if (currentTarget != null)
            {
                Vector3 flat = Flat(currentTarget.position - body.position);
                float distance = flat.magnitude;
                if (InDetectionRange(distance))
                {
                    if (distance > preferredDistance && distance > 0.001f)
                    {
                        Vector3 direction = flat / distance;
                        if (!stopAtEdges || HasGroundAhead(direction)) desired = direction * moveSpeed;
                    }
                    body.MoveRotation(RotateYaw(body.rotation, flat, turnSpeed * Time.fixedDeltaTime));
                }
            }

            Vector3 horizontal = Vector3.MoveTowards(new Vector3(velocity.x, 0f, velocity.z), desired,
                acceleration * Time.fixedDeltaTime);
            EnemyExamplePhysicsCompat.SetVelocity(body, new Vector3(horizontal.x, velocity.y, horizontal.z));
        }

        // ---------------------------------------------------------------- NavMesh

        /// <summary>Switches to NavMesh movement if an agent is attached and a NavMesh is close. Safe to call any time.</summary>
        public bool TryEnableNavMesh()
        {
            if (navActive) return true;
            if (!useNavMeshIfAvailable || agent == null || !isActiveAndEnabled) return false;
            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit hit, navMeshSampleDistance, agent.areaMask))
                return false;

            if (!body.isKinematic) EnemyExamplePhysicsCompat.SetVelocity(body, Vector3.zero);
            directInterpolation = body.interpolation;
            body.interpolation = RigidbodyInterpolation.None; // the agent writes the transform directly
            body.isKinematic = true;

            agent.speed = moveSpeed;
            agent.acceleration = acceleration;
            agent.angularSpeed = turnSpeed;
            agent.stoppingDistance = preferredDistance;
            agent.updateRotation = false;
            agent.updatePosition = true;
            agent.autoBraking = true;

            transform.position = hit.position + Vector3.up * agent.baseOffset;
            agent.enabled = true;
            if (!agent.isOnNavMesh)
            {
                agent.enabled = false;
                body.isKinematic = false;
                body.interpolation = directInterpolation;
                return false;
            }

            agent.Warp(hit.position);
            navActive = true;
            nextRepathTime = 0f;
            return true;
        }

        /// <summary>Returns to direct Rigidbody movement.</summary>
        public void DisableNavMesh()
        {
            if (agent != null && agent.enabled)
            {
                if (agent.isOnNavMesh) agent.ResetPath();
                agent.enabled = false;
            }
            if (body != null && navActive)
            {
                body.isKinematic = false;
                body.interpolation = directInterpolation;
            }
            navActive = false;
            nextNavRetryTime = Time.time + navRetryInterval;
        }

        private void UpdateNavMesh()
        {
            if (currentTarget == null || !InDetectionRange(Flat(currentTarget.position - transform.position).magnitude))
            {
                if (agent.hasPath) agent.ResetPath();
                return;
            }

            if (Time.time >= nextRepathTime)
            {
                nextRepathTime = Time.time + repathInterval;
                if (NavMesh.SamplePosition(currentTarget.position, out NavMeshHit hit, navMeshSampleDistance, agent.areaMask))
                    agent.SetDestination(hit.position);
                else if (agent.hasPath)
                    agent.ResetPath(); // target is off the mesh: hold position and keep shooting
            }

            if (agent.pathStatus == NavMeshPathStatus.PathInvalid && agent.hasPath) agent.ResetPath();
        }

        // ---------------------------------------------------------------- Shooting

        private void TryFire(Transform target)
        {
            if (Time.time < nextFireTime) return;

            Vector3 aimPoint = GetAimPoint(target);
            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.2f + transform.forward * 0.8f;
            Vector3 toAim = aimPoint - origin;
            float distance = toAim.magnitude;
            if (distance < 0.01f || distance > fireRange) return;

            Vector3 flatAim = Flat(toAim);
            if (flatAim.sqrMagnitude > 1e-4f && Vector3.Angle(Flat(transform.forward), flatAim) > aimConeDegrees) return;

            Vector3 direction = toAim / distance;
            if (requireLineOfSight && !HasLineOfSight(origin, direction, distance, target)) return;

            nextFireTime = Time.time + fireInterval;
            Fire(origin, direction);
        }

        /// <summary>Fires one projectile immediately (ignores range and cooldown).</summary>
        public EnemyExampleProjectile3D Fire(Vector3 origin, Vector3 direction)
        {
            EnemyExampleProjectile3D projectile;
            if (projectilePrefab != null)
            {
                GameObject instance = Instantiate(projectilePrefab, origin, Quaternion.LookRotation(direction));
                projectile = instance.GetComponent<EnemyExampleProjectile3D>();
                if (projectile == null) projectile = instance.AddComponent<EnemyExampleProjectile3D>();
            }
            else
            {
                projectile = EnemyExampleProjectile3D.CreateDefault(origin);
            }

            projectile.Launch(direction, projectileSpeed, projectileDamage, transform);
            shotsFired++;
            Fired?.Invoke(this, projectile);
            return projectile;
        }

        private bool HasLineOfSight(Vector3 origin, Vector3 direction, float distance, Transform target)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, losBuffer, distance, lineOfSightMask,
                QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            Transform blocker = null;
            for (int i = 0; i < count; i++)
            {
                Transform hitTransform = losBuffer[i].transform;
                if (hitTransform == null || hitTransform.IsChildOf(transform)) continue;
                if (losBuffer[i].distance < nearest)
                {
                    nearest = losBuffer[i].distance;
                    blocker = hitTransform;
                }
            }
            return blocker == null || blocker.IsChildOf(target) || target.IsChildOf(blocker);
        }

        private Vector3 GetAimPoint(Transform target)
        {
            if (target != aimOwner)
            {
                aimOwner = target;
                aimCollider = target.GetComponentInChildren<Collider>();
            }
            return aimCollider != null && aimCollider.enabled ? aimCollider.bounds.center : target.position;
        }

        // ---------------------------------------------------------------- Helpers

        private bool HasGroundAhead(Vector3 direction)
        {
            Vector3 origin = body.position + direction * edgeProbeDistance + Vector3.up * 0.5f;
            return Physics.Raycast(origin, Vector3.down, edgeProbeDepth + 0.5f, groundMask, QueryTriggerInteraction.Ignore);
        }

        private bool InDetectionRange(float distance)
        {
            return detectionRange <= 0f || distance <= detectionRange;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        private static Quaternion RotateYaw(Quaternion current, Vector3 flatDirection, float maxDegrees)
        {
            if (flatDirection.sqrMagnitude < 1e-4f) return current;
            return Quaternion.RotateTowards(current, Quaternion.LookRotation(flatDirection, Vector3.up), maxDegrees);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 p = transform.position;
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.5f);
            if (detectionRange > 0f) Gizmos.DrawWireSphere(p, detectionRange);
            Gizmos.color = new Color(1f, 0.1f, 0.1f, 0.7f);
            Gizmos.DrawWireSphere(p, fireRange);
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.7f);
            Gizmos.DrawWireSphere(p, preferredDistance);
        }
    }
}
