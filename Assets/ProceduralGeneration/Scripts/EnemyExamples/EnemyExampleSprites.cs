using UnityEngine;

namespace ProceduralGenerationTool.EnemyExamples
{
    /// <summary>
    /// Tiny generated sprites used as a fallback when a SpriteRenderer of an example has no sprite
    /// (e.g. the built-in reference was removed). 1 world unit at draw mode Simple, FullRect mesh so
    /// Sliced / Tiled size also works.
    /// </summary>
    public static class EnemyExampleSprites
    {
        private const int Resolution = 32;
        private static Sprite square;
        private static Sprite circle;

        public static Sprite Square
        {
            get
            {
                if (square == null) square = Create("EnemyExample_Square", false);
                return square;
            }
        }

        public static Sprite Circle
        {
            get
            {
                if (circle == null) circle = Create("EnemyExample_Circle", true);
                return circle;
            }
        }

        /// <summary>Assigns a generated sprite when the renderer has none. Returns true if it changed.</summary>
        public static bool EnsureSprite(SpriteRenderer renderer, bool round)
        {
            if (renderer == null || renderer.sprite != null) return false;
            renderer.sprite = round ? Circle : Square;
            return true;
        }

        private static Sprite Create(string name, bool round)
        {
            var texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };

            var pixels = new Color32[Resolution * Resolution];
            float half = Resolution * 0.5f;
            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    byte alpha = 255;
                    if (round)
                    {
                        float dx = x + 0.5f - half;
                        float dy = y + 0.5f - half;
                        float edge = half - Mathf.Sqrt(dx * dx + dy * dy);
                        alpha = (byte)(Mathf.Clamp01(edge + 0.5f) * 255f);
                    }
                    pixels[y * Resolution + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, Resolution, Resolution), new Vector2(0.5f, 0.5f),
                Resolution, 0, SpriteMeshType.FullRect);
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }
    }
}
