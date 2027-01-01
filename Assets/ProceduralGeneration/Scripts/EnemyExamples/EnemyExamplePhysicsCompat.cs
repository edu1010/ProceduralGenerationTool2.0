using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Velocity accessors that compile without obsolete warnings on Unity 2022.3 (velocity)
    /// and Unity 6+ (linearVelocity).
    /// </summary>
    public static class EnemyExamplePhysicsCompat
    {
        public static Vector2 GetVelocity(Rigidbody2D body)
        {
#if UNITY_6000_0_OR_NEWER
            return body.linearVelocity;
#else
            return body.velocity;
#endif
        }

        public static void SetVelocity(Rigidbody2D body, Vector2 velocity)
        {
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = velocity;
#else
            body.velocity = velocity;
#endif
        }

        public static Vector3 GetVelocity(Rigidbody body)
        {
#if UNITY_6000_0_OR_NEWER
            return body.linearVelocity;
#else
            return body.velocity;
#endif
        }

        public static void SetVelocity(Rigidbody body, Vector3 velocity)
        {
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = velocity;
#else
            body.velocity = velocity;
#endif
        }

        private static PhysicsMaterial2D frictionless2D;

        /// <summary>Shared zero-friction material so velocity-driven 2D bodies don't stick to walls.</summary>
        public static PhysicsMaterial2D Frictionless2D
        {
            get
            {
                if (frictionless2D == null)
                {
                    frictionless2D = new PhysicsMaterial2D("EnemyExample_Frictionless2D")
                    {
                        friction = 0f,
                        bounciness = 0f,
                        hideFlags = HideFlags.DontSave
                    };
                }
                return frictionless2D;
            }
        }
    }
}
