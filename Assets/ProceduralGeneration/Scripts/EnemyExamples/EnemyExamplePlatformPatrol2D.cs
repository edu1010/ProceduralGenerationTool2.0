using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// 2D side-view platform enemy on a dynamic Rigidbody2D (gravity on, rotation frozen).
    /// Walks only while grounded, patrols left/right around its spawn X, turns at walls, ledges and
    /// the patrol bound, and chases a target that is within range on roughly the same height
    /// (it stops at walls/ledges instead of running off them while chasing).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class EnemyExamplePlatformPatrol2D : MonoBehaviour, IEnemyExampleTargetReceiver
    {
        public EnemyExampleTargeting targeting = new EnemyExampleTargeting();

        [Header("Patrol")]
        [Min(0f)] public float patrolSpeed = 2f;

        [Tooltip("Max distance from the spawn X before turning around (0 = only walls/ledges turn it).")]
        [Min(0f)] public float patrolDistance = 3f;

        public bool startFacingRight = true;
        public bool turnAtLedges = true;

        [Tooltip("Layers treated as ground and walls.")]
        public LayerMask groundMask = ~0;

        [Min(0.01f)] public float groundProbeDistance = 0.08f;
        [Min(0.01f)] public float wallProbeDistance = 0.08f;

        [Tooltip("How deep below the front foot ground must exist to keep walking.")]
        [Min(0.05f)] public float ledgeProbeDepth = 0.6f;

        [Min(0f)] public float turnCooldown = 0.25f;

        [Header("Chase")]
        [Min(0f)] public float chaseSpeed = 3.5f;

        [Tooltip("Horizontal distance at which the target is noticed (0 disables chasing).")]
        [Min(0f)] public float detectionRange = 6f;

        [Tooltip("Ignore targets on other floors (vertical distance larger than this).")]
        [Min(0f)] public float maxHeightDifference = 1.5f;

        [Header("Attack")]
        [Min(0f)] public float attackRange = 0.9f;
        [Min(0f)] public float damagePerSecond = 10f;

        [Header("Visuals")]
        [Tooltip("Optional child whose local X scale is mirrored to show the facing direction.")]
        public Transform facingVisual;

        private const int BufferSize = 8;
        private readonly RaycastHit2D[] hits = new RaycastHit2D[BufferSize];

        private Rigidbody2D body;
        private Collider2D bodyCollider;
        private ContactFilter2D filter;
        private Transform currentTarget;
        private Transform damageableOwner;
        private IEnemyExampleDamageable damageable;
        private float originX;
        private int facing = 1;
        private float nextTurnTime;

        public bool IsGrounded { get; private set; }
        public bool IsChasing { get; private set; }
        /// <summary>+1 when facing right, -1 when facing left.</summary>
        public int Facing => facing;
        public Transform CurrentTarget => currentTarget;

        public void SetTarget(Transform target)
        {
            targeting.Assign(target);
        }

        /// <summary>Re-centres the patrol segment on the current position.</summary>
        public void ResetPatrolOrigin()
        {
            originX = transform.position.x;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.freezeRotation = true;
            bodyCollider = GetComponent<Collider2D>();
            if (bodyCollider == null)
            {
                Debug.LogWarning($"{name}: EnemyExamplePlatformPatrol2D needs a Collider2D to detect ground; it will stay idle.", this);
            }

            foreach (Collider2D col in GetComponents<Collider2D>())
            {
                if (col.sharedMaterial == null) col.sharedMaterial = EnemyExamplePhysicsCompat.Frictionless2D;
            }
            foreach (SpriteRenderer sprite in GetComponentsInChildren<SpriteRenderer>(true))
            {
                EnemyExampleSprites.EnsureSprite(sprite, false);
            }

            facing = startFacingRight ? 1 : -1;
            originX = transform.position.x;
            ApplyFacingVisual();
        }

        private void Update()
        {
            currentTarget = targeting.Resolve(transform.position);
            if (currentTarget == null || damagePerSecond <= 0f) return;

            Vector2 delta = currentTarget.position - transform.position;
            if (Mathf.Abs(delta.x) > attackRange || Mathf.Abs(delta.y) > Mathf.Max(attackRange, maxHeightDifference)) return;

            IEnemyExampleDamageable victim = GetDamageable(currentTarget);
            if (victim != null) victim.ApplyDamage(damagePerSecond * Time.deltaTime, gameObject);
        }

        private void FixedUpdate()
        {
            if (body.bodyType != RigidbodyType2D.Dynamic || bodyCollider == null)
            {
                IsGrounded = false;
                return;
            }

            filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(groundMask);

            IsGrounded = ProbeGround();
            Vector2 velocity = EnemyExamplePhysicsCompat.GetVelocity(body);
            if (!IsGrounded)
            {
                // No air control: keep momentum and let gravity do its job.
                IsChasing = false;
                return;
            }

            float speed = patrolSpeed;
            IsChasing = false;
            if (currentTarget != null && detectionRange > 0f)
            {
                Vector2 delta = currentTarget.position - transform.position;
                if (Mathf.Abs(delta.x) <= detectionRange && Mathf.Abs(delta.y) <= maxHeightDifference)
                {
                    IsChasing = true;
                    if (Mathf.Abs(delta.x) > 0.05f) facing = delta.x > 0f ? 1 : -1;
                    speed = Mathf.Abs(delta.x) <= attackRange * 0.8f ? 0f : chaseSpeed;
                }
            }

            bool blocked = IsBlocked(facing);
            if (IsChasing)
            {
                if (blocked) speed = 0f;
            }
            else
            {
                bool pastBound = patrolDistance > 0f && (body.position.x - originX) * facing >= patrolDistance;
                if ((blocked || pastBound) && Time.time >= nextTurnTime)
                {
                    facing = -facing;
                    nextTurnTime = Time.time + turnCooldown;
                    blocked = IsBlocked(facing);
                }
                if (blocked) speed = 0f;
            }

            EnemyExamplePhysicsCompat.SetVelocity(body, new Vector2(facing * speed, velocity.y));
            ApplyFacingVisual();
        }

        private bool IsBlocked(int direction)
        {
            return WallAhead(direction) || (turnAtLedges && !GroundAhead(direction));
        }

        private bool ProbeGround()
        {
            int count = body.Cast(Vector2.down, filter, hits, groundProbeDistance);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].normal.y > 0.6f) return true;
            }
            return false;
        }

        private bool WallAhead(int direction)
        {
            int count = body.Cast(new Vector2(direction, 0f), filter, hits, wallProbeDistance);
            for (int i = 0; i < count; i++)
            {
                Vector2 normal = hits[i].normal;
                if (Mathf.Abs(normal.x) > 0.6f && normal.x * direction < 0f) return true;
            }
            return false;
        }

        private bool GroundAhead(int direction)
        {
            Bounds bounds = bodyCollider.bounds;
            float x = direction > 0 ? bounds.max.x + 0.05f : bounds.min.x - 0.05f;
            var origin = new Vector2(x, bounds.min.y + 0.05f);
            int count = Physics2D.Raycast(origin, Vector2.down, filter, hits, ledgeProbeDepth + 0.05f);
            for (int i = 0; i < count; i++)
            {
                if (hits[i].rigidbody != body) return true;
            }
            return false;
        }

        private void ApplyFacingVisual()
        {
            if (facingVisual == null) return;
            Vector3 scale = facingVisual.localScale;
            scale.x = Mathf.Abs(scale.x) * facing;
            facingVisual.localScale = scale;
        }

        private IEnemyExampleDamageable GetDamageable(Transform target)
        {
            if (target != damageableOwner || (damageable is Object destroyed && destroyed == null))
            {
                damageableOwner = target;
                damageable = target.GetComponentInParent<IEnemyExampleDamageable>();
            }
            return damageable;
        }

        private void OnDrawGizmosSelected()
        {
            float centre = Application.isPlaying ? originX : transform.position.x;
            float y = transform.position.y;
            if (patrolDistance > 0f)
            {
                Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.8f);
                Gizmos.DrawLine(new Vector3(centre - patrolDistance, y, 0f), new Vector3(centre + patrolDistance, y, 0f));
            }
            if (detectionRange > 0f)
            {
                Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.6f);
                Vector3 size = new Vector3(detectionRange * 2f, maxHeightDifference * 2f, 0.01f);
                Gizmos.DrawWireCube(transform.position, size);
            }
        }
    }
}
