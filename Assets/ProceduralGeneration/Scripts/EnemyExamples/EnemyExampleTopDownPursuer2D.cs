using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// 2D top-down enemy: steers its zero-gravity Rigidbody2D straight toward the target (XY plane),
    /// stops at <see cref="stopDistance"/> and deals damage per second while in <see cref="attackRange"/>.
    /// With no target it brakes and waits. Walls are handled by the physics engine (it slides along them).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class EnemyExampleTopDownPursuer2D : MonoBehaviour, IEnemyExampleTargetReceiver
    {
        public EnemyExampleTargeting targeting = new EnemyExampleTargeting();

        [Header("Movement")]
        [Min(0f)] public float moveSpeed = 3f;
        [Min(0f)] public float acceleration = 25f;

        [Tooltip("Only chase targets closer than this (0 = unlimited).")]
        [Min(0f)] public float detectionRange = 15f;

        [Tooltip("Stop moving when this close to the target.")]
        [Min(0f)] public float stopDistance = 0.75f;

        [Header("Attack")]
        [Min(0f)] public float attackRange = 1f;

        [Tooltip("Damage applied to an IEnemyExampleDamageable target while in attack range.")]
        [Min(0f)] public float damagePerSecond = 10f;

        [Header("Visuals")]
        [Tooltip("Optional child rotated so its local up points along the movement direction.")]
        public Transform facingVisual;

        private Rigidbody2D body;
        private Transform currentTarget;
        private Transform damageableOwner;
        private IEnemyExampleDamageable damageable;

        /// <summary>The target chosen on the last update (null when idle).</summary>
        public Transform CurrentTarget => currentTarget;

        public void SetTarget(Transform target)
        {
            targeting.Assign(target);
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            body.freezeRotation = true;

            foreach (Collider2D col in GetComponents<Collider2D>())
            {
                if (col.sharedMaterial == null) col.sharedMaterial = EnemyExamplePhysicsCompat.Frictionless2D;
            }
            foreach (SpriteRenderer sprite in GetComponentsInChildren<SpriteRenderer>(true))
            {
                EnemyExampleSprites.EnsureSprite(sprite, true);
            }
        }

        private void Update()
        {
            currentTarget = targeting.Resolve(transform.position);
            if (currentTarget == null || damagePerSecond <= 0f) return;

            Vector2 delta = currentTarget.position - transform.position;
            if (delta.sqrMagnitude > attackRange * attackRange) return;

            IEnemyExampleDamageable victim = GetDamageable(currentTarget);
            if (victim != null) victim.ApplyDamage(damagePerSecond * Time.deltaTime, gameObject);
        }

        private void FixedUpdate()
        {
            Vector2 desired = Vector2.zero;
            if (currentTarget != null)
            {
                Vector2 delta = (Vector2)currentTarget.position - body.position;
                float distance = delta.magnitude;
                bool inRange = detectionRange <= 0f || distance <= detectionRange;
                if (inRange && distance > stopDistance && distance > 0.0001f)
                {
                    desired = delta / distance * moveSpeed;
                }
            }

            float dt = Time.fixedDeltaTime;
            if (body.bodyType == RigidbodyType2D.Dynamic)
            {
                Vector2 velocity = Vector2.MoveTowards(EnemyExamplePhysicsCompat.GetVelocity(body), desired, acceleration * dt);
                EnemyExamplePhysicsCompat.SetVelocity(body, velocity);
                Face(velocity);
            }
            else if (body.bodyType == RigidbodyType2D.Kinematic)
            {
                body.MovePosition(body.position + desired * dt);
                Face(desired);
            }
        }

        private void Face(Vector2 direction)
        {
            if (facingVisual == null || direction.sqrMagnitude < 0.01f) return;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f;
            facingVisual.rotation = Quaternion.Euler(0f, 0f, angle);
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
            Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.6f);
            if (detectionRange > 0f) Gizmos.DrawWireSphere(transform.position, detectionRange);
            Gizmos.color = new Color(1f, 0.1f, 0.1f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, attackRange);
        }
    }
}
