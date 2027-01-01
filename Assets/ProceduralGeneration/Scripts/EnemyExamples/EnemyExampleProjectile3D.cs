using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Simple straight-flying projectile. Needs no Rigidbody or collider: each frame it sphere-casts
    /// along its step, damages the first IEnemyExampleDamageable it hits (ignoring its owner and
    /// triggers) and is destroyed on any solid hit or when its lifetime ends.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyExampleProjectile3D : MonoBehaviour
    {
        [Min(0f)] public float speed = 14f;
        [Min(0f)] public float damage = 10f;
        [Min(0.05f)] public float lifetime = 4f;
        [Min(0f)] public float radius = 0.15f;
        public LayerMask hitMask = ~0;

        private static readonly RaycastHit[] castBuffer = new RaycastHit[16];

        private Vector3 velocity;
        private Transform owner;
        private float expireTime;
        private bool launched;

        public Transform Owner => owner;

        /// <summary>
        /// Starts the projectile. Non-positive <paramref name="speedOverride"/> / negative
        /// <paramref name="damageOverride"/> keep the serialized values.
        /// </summary>
        public void Launch(Vector3 direction, float speedOverride, float damageOverride, Transform ownerRoot)
        {
            if (speedOverride > 0f) speed = speedOverride;
            if (damageOverride >= 0f) damage = damageOverride;
            if (direction.sqrMagnitude < 1e-6f) direction = transform.forward;
            direction.Normalize();

            owner = ownerRoot;
            velocity = direction * speed;
            transform.rotation = Quaternion.LookRotation(direction);
            expireTime = Time.time + lifetime;
            launched = true;
        }

        private void Start()
        {
            // Dropped into a scene by hand: fly forward with the serialized settings.
            if (!launched) Launch(transform.forward, 0f, -1f, null);
        }

        private void Update()
        {
            if (Time.time >= expireTime)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 step = velocity * Time.deltaTime;
            float distance = step.magnitude;
            if (distance <= 0f) return;

            Vector3 origin = transform.position;
            Vector3 direction = step / distance;
            int count = Physics.SphereCastNonAlloc(origin, radius, direction, castBuffer, distance, hitMask,
                QueryTriggerInteraction.Ignore);

            int best = -1;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider col = castBuffer[i].collider;
                if (col == null) continue;
                if (owner != null && col.transform.IsChildOf(owner)) continue;
                if (col.transform.IsChildOf(transform)) continue;
                if (castBuffer[i].distance < bestDistance)
                {
                    bestDistance = castBuffer[i].distance;
                    best = i;
                }
            }

            if (best < 0)
            {
                transform.position = origin + step;
                return;
            }

            IEnemyExampleDamageable victim = castBuffer[best].collider.GetComponentInParent<IEnemyExampleDamageable>();
            if (victim != null) victim.ApplyDamage(damage, owner != null ? owner.gameObject : gameObject);
            Destroy(gameObject);
        }

        /// <summary>Creates a primitive projectile at runtime (used when no prefab is assigned).</summary>
        public static EnemyExampleProjectile3D CreateDefault(Vector3 position)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "EnemyExample_Projectile3D (runtime)";
            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                Destroy(col);
            }
            go.transform.position = position;
            go.transform.localScale = Vector3.one * 0.3f;
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.material.color = new Color(1f, 0.85f, 0.1f);
            return go.AddComponent<EnemyExampleProjectile3D>();
        }
    }
}
