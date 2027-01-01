using System.Collections.Generic;
using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Obvious, self-moving target for the enemy sandboxes. Registers itself so example enemies can
    /// find it when no target is assigned and nothing is tagged "Player". Movement is automatic
    /// (circle / ping-pong around its start position); with the legacy Input Manager active, the
    /// arrow keys / WASD take over manual control.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyExampleDemoTarget : MonoBehaviour
    {
        public enum MotionMode { Stationary, Circle, PingPong }
        public enum MotionPlane { XY, XZ }

        private static readonly List<EnemyExampleDemoTarget> active = new List<EnemyExampleDemoTarget>();

        /// <summary>Currently enabled demo targets (read-only view).</summary>
        public static IReadOnlyList<EnemyExampleDemoTarget> Active => active;

        [Tooltip("Automatic movement pattern around the start position.")]
        public MotionMode motion = MotionMode.Circle;

        [Tooltip("XY for 2D sandboxes, XZ for 3D sandboxes.")]
        public MotionPlane plane = MotionPlane.XZ;

        [Tooltip("Circle radius, or half the ping-pong distance (along X).")]
        [Min(0f)] public float radius = 5f;

        [Tooltip("Movement speed along the path in units per second.")]
        [Min(0f)] public float speed = 2f;

        [Tooltip("Arrow keys / WASD switch the target to manual control (legacy Input Manager only).")]
        public bool allowKeyboard = true;

        [Min(0f)] public float keyboardSpeed = 6f;

        private Vector3 center;
        private float pathTime;
        private bool manual;

        private void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
        }

        private void OnDisable()
        {
            active.Remove(this);
        }

        private void Start()
        {
            center = transform.position;
        }

        private void Update()
        {
            if (allowKeyboard && TryKeyboard()) return;
            if (manual || motion == MotionMode.Stationary || radius <= 0f || speed <= 0f) return;

            pathTime += Time.deltaTime;
            Vector2 offset;
            if (motion == MotionMode.Circle)
            {
                float angle = pathTime * speed / radius;
                offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            else
            {
                offset = new Vector2(Mathf.PingPong(pathTime * speed, radius * 2f) - radius, 0f);
            }
            transform.position = center + ToWorld(offset);
        }

        private bool TryKeyboard()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            Vector2 input = Vector2.zero;
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) input.x -= 1f;
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) input.x += 1f;
            if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S)) input.y -= 1f;
            if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W)) input.y += 1f;
            if (input == Vector2.zero) return manual;

            manual = true;
            transform.position += ToWorld(Vector2.ClampMagnitude(input, 1f)) * (keyboardSpeed * Time.deltaTime);
            return true;
#else
            return false;
#endif
        }

        private Vector3 ToWorld(Vector2 planar)
        {
            return plane == MotionPlane.XY ? new Vector3(planar.x, planar.y, 0f) : new Vector3(planar.x, 0f, planar.y);
        }

        /// <summary>Nearest enabled demo target, or null when there is none.</summary>
        public static EnemyExampleDemoTarget FindNearest(Vector3 from)
        {
            EnemyExampleDemoTarget best = null;
            float bestSqr = float.PositiveInfinity;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                EnemyExampleDemoTarget candidate = active[i];
                if (candidate == null)
                {
                    active.RemoveAt(i);
                    continue;
                }
                float sqr = (candidate.transform.position - from).sqrMagnitude;
                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = candidate;
                }
            }
            return best;
        }

        private void OnDrawGizmosSelected()
        {
            if (motion == MotionMode.Stationary || radius <= 0f) return;
            Vector3 c = Application.isPlaying ? center : transform.position;
            Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.8f);
            if (motion == MotionMode.PingPong)
            {
                Gizmos.DrawLine(c + ToWorld(new Vector2(-radius, 0f)), c + ToWorld(new Vector2(radius, 0f)));
                return;
            }
            const int segments = 32;
            Vector3 previous = c + ToWorld(new Vector2(radius, 0f));
            for (int i = 1; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                Vector3 next = c + ToWorld(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
