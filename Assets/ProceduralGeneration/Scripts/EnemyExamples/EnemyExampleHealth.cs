using System;
using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Minimal health component used by the demo targets (and usable on enemies). Flashes its
    /// renderers on hit so damage is obvious without any UI.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyExampleHealth : MonoBehaviour, IEnemyExampleDamageable
    {
        public enum DeathBehaviour { Refill, Deactivate, Destroy }

        [Min(1f)] public float maxHealth = 100f;

        [Tooltip("Refill keeps a demo target alive forever; Deactivate/Destroy are for real gameplay objects.")]
        public DeathBehaviour onDeath = DeathBehaviour.Refill;

        [Tooltip("Seconds the renderers flash after taking damage (0 disables the flash).")]
        [Min(0f)] public float flashDuration = 0.12f;

        public Color flashColor = Color.white;

        [SerializeField, Tooltip("Runtime value, shown for debugging.")]
        private float currentHealth;

        [SerializeField, Tooltip("Runtime counters, shown for debugging.")]
        private int hitsTaken;

        [SerializeField] private int deaths;

        /// <summary>(health, damage amount, source)</summary>
        public event Action<EnemyExampleHealth, float, GameObject> Damaged;
        public event Action<EnemyExampleHealth> Died;

        public float CurrentHealth => currentHealth;
        public int HitsTaken => hitsTaken;
        public int Deaths => deaths;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private SpriteRenderer[] sprites;
        private Color[] spriteColors;
        private MeshRenderer[] meshes;
        private MaterialPropertyBlock block;
        private float flashUntil = -1f;
        private bool flashing;

        private void Awake()
        {
            currentHealth = maxHealth;
            sprites = GetComponentsInChildren<SpriteRenderer>(true);
            spriteColors = new Color[sprites.Length];
            for (int i = 0; i < sprites.Length; i++) spriteColors[i] = sprites[i].color;
            meshes = GetComponentsInChildren<MeshRenderer>(true);
            block = new MaterialPropertyBlock();
        }

        public void ApplyDamage(float amount, GameObject source)
        {
            if (!isActiveAndEnabled || amount <= 0f) return;

            currentHealth -= amount;
            hitsTaken++;
            StartFlash();
            Damaged?.Invoke(this, amount, source);

            if (currentHealth > 0f) return;

            deaths++;
            Died?.Invoke(this);
            switch (onDeath)
            {
                case DeathBehaviour.Refill:
                    currentHealth = maxHealth;
                    break;
                case DeathBehaviour.Deactivate:
                    EndFlash();
                    gameObject.SetActive(false);
                    break;
                default:
                    Destroy(gameObject);
                    break;
            }
        }

        /// <summary>Restores full health without touching the counters.</summary>
        public void Heal()
        {
            currentHealth = maxHealth;
        }

        private void Update()
        {
            if (flashing && Time.time >= flashUntil) EndFlash();
        }

        private void OnDisable()
        {
            EndFlash();
        }

        private void StartFlash()
        {
            if (flashDuration <= 0f) return;
            flashUntil = Time.time + flashDuration;
            if (flashing) return;
            flashing = true;

            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null) sprites[i].color = flashColor;
            }
            block.Clear();
            block.SetColor(ColorId, flashColor);
            block.SetColor(BaseColorId, flashColor);
            for (int i = 0; i < meshes.Length; i++)
            {
                if (meshes[i] != null) meshes[i].SetPropertyBlock(block);
            }
        }

        private void EndFlash()
        {
            if (!flashing) return;
            flashing = false;

            for (int i = 0; i < sprites.Length; i++)
            {
                if (sprites[i] != null) sprites[i].color = spriteColors[i];
            }
            block.Clear();
            for (int i = 0; i < meshes.Length; i++)
            {
                if (meshes[i] != null) meshes[i].SetPropertyBlock(block);
            }
        }
    }
}
