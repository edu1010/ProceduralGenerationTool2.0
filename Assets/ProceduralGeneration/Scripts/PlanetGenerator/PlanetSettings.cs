using System;
using UnityEngine;

namespace ProceduralGenerationTool.Planets
{
    /// <summary>How the planet surface is shaded by the bundled Planet Surface shader.</summary>
    public enum PlanetSurfaceMode
    {
        /// <summary>Elevation vertex colours only (the original look).</summary>
        VertexColor = 0,
        /// <summary>Vertex colours plus per-pixel soil / rock / deposit / water detail blended from terrain weights stored in UV3.</summary>
        TerrainDetail = 1
    }

    /// <summary>All inputs for one procedural planet. Same settings + same seed = same mesh.</summary>
    [Serializable]
    public sealed class PlanetSettings
    {
        public const int MaxSubdivisions = 7;

        [Header("Shape")]
        [Min(0.01f), Tooltip("Sea-level radius in local units.")]
        public float radius = 5f;
        [Range(0, MaxSubdivisions), Tooltip("Icosphere subdivision level. Each level multiplies the triangle count by 4 (5 = 20k triangles, 7 = 327k).")]
        public int subdivisions = 5;
        public int seed = 1234;

        [Header("Terrain")]
        [Range(0f, 0.5f), Tooltip("Peak height above sea level, as a fraction of the radius.")]
        public float heightScale = 0.12f;
        [Min(0.01f), Tooltip("Size of continents. Higher = more, smaller land masses.")]
        public float frequency = 1.1f;
        [Range(1, 8)] public int octaves = 6;
        [Range(0f, 1f), Tooltip("Amplitude kept per octave.")]
        public float persistence = 0.5f;
        [Range(1f, 4f), Tooltip("Frequency multiplier per octave.")]
        public float lacunarity = 2.1f;
        [Range(0f, 2f), Tooltip("Strength of sharp mountain ridges on land.")]
        public float ridgeStrength = 0.8f;
        [Min(0.01f)] public float ridgeFrequency = 2.4f;

        [Header("Ocean")]
        public bool ocean = true;
        [Range(-1f, 1f), Tooltip("Elevation treated as the coastline. Higher = more water. Without an ocean, lower ground becomes dry basins.")]
        public float seaLevel = 0.05f;

        [Header("Craters")]
        [Range(0, 200)] public int craterCount = 0;
        [Tooltip("Crater radius range, as a fraction of the planet radius.")]
        public Vector2 craterSize = new Vector2(0.05f, 0.18f);
        [Range(0f, 1f)] public float craterDepth = 0.35f;
        [Range(0f, 1f)] public float craterRim = 0.35f;

        [Header("Surface")]
        [Tooltip("Land colour from the coast (left) to the highest peaks (right).")]
        public Gradient landGradient = DefaultLandGradient();
        [Tooltip("Water colour from shallow (left) to deep (right).")]
        public Gradient oceanGradient = DefaultOceanGradient();
        [Range(0f, 1f), Tooltip("Polar ice extent. 0 = none.")]
        public float iceCaps = 0.15f;
        public Color iceColor = new Color(0.93f, 0.96f, 1f);
        [Range(0f, 0.3f), Tooltip("Small colour noise that breaks up banding.")]
        public float colorVariation = 0.08f;
        [Range(0f, 1f)] public float landSmoothness = 0.08f;
        [Range(0f, 1f)] public float oceanSmoothness = 0.7f;

        [Header("Texturing")]
        [Tooltip("Vertex Color = original elevation colours. Terrain Detail = adds per-pixel soil, rock (slope), deposit/highlight (curvature) and water detail. Needs the Planet Surface shader.")]
        public PlanetSurfaceMode surfaceMode = PlanetSurfaceMode.VertexColor;
        [Range(1f, 80f), Tooltip("Terrain Detail: surface slope in degrees where rock covers half of the ground.")]
        public float rockSlope = 22f;
        [Range(0.05f, 1f), Tooltip("Terrain Detail: width of the transitions between soil, rock and curvature layers.")]
        public float blendSoftness = 0.5f;
        [Range(0f, 3f), Tooltip("Terrain Detail: strength of deposits in hollows and highlights on ridges (relative to this planet's typical curvature).")]
        public float curvatureStrength = 1f;

        public PlanetSettings Clone()
        {
            var copy = (PlanetSettings)MemberwiseClone();
            copy.landGradient = CopyGradient(landGradient);
            copy.oceanGradient = CopyGradient(oceanGradient);
            return copy;
        }

        /// <summary>Hash of every value that affects the mesh. Equal settings give equal hashes.</summary>
        public int ComputeHash()
        {
            unchecked
            {
                int h = 17;
                void Add(int v) => h = h * 31 + v;
                void AddF(float v) => Add(v.GetHashCode());
                void AddGradient(Gradient g)
                {
                    if (g == null) { Add(0); return; }
                    Add((int)g.mode);
                    foreach (var k in g.colorKeys) { AddF(k.time); Add(k.color.GetHashCode()); }
                    foreach (var k in g.alphaKeys) { AddF(k.time); AddF(k.alpha); }
                }

                AddF(radius); Add(subdivisions); Add(seed);
                AddF(heightScale); AddF(frequency); Add(octaves); AddF(persistence); AddF(lacunarity);
                AddF(ridgeStrength); AddF(ridgeFrequency);
                Add(ocean ? 1 : 0); AddF(seaLevel);
                Add(craterCount); AddF(craterSize.x); AddF(craterSize.y); AddF(craterDepth); AddF(craterRim);
                AddGradient(landGradient); AddGradient(oceanGradient);
                AddF(iceCaps); Add(iceColor.GetHashCode()); AddF(colorVariation);
                AddF(landSmoothness); AddF(oceanSmoothness);
                Add((int)surfaceMode); AddF(rockSlope); AddF(blendSoftness); AddF(curvatureStrength);
                return h;
            }
        }

        /// <summary>Clamps values into the ranges the generator supports (also repairs NaN / null).</summary>
        public void Sanitize()
        {
            radius = Finite(radius, 5f, 0.01f, 100000f);
            subdivisions = Mathf.Clamp(subdivisions, 0, MaxSubdivisions);
            heightScale = Finite(heightScale, 0.12f, 0f, 0.5f);
            frequency = Finite(frequency, 1.1f, 0.01f, 64f);
            octaves = Mathf.Clamp(octaves, 1, 8);
            persistence = Finite(persistence, 0.5f, 0f, 1f);
            lacunarity = Finite(lacunarity, 2.1f, 1f, 4f);
            ridgeStrength = Finite(ridgeStrength, 0.8f, 0f, 2f);
            ridgeFrequency = Finite(ridgeFrequency, 2.4f, 0.01f, 64f);
            seaLevel = Finite(seaLevel, 0.05f, -1f, 1f);
            craterCount = Mathf.Clamp(craterCount, 0, 200);
            float cMin = Finite(craterSize.x, 0.05f, 0.005f, 1f);
            float cMax = Finite(craterSize.y, 0.18f, 0.005f, 1f);
            craterSize = new Vector2(Mathf.Min(cMin, cMax), Mathf.Max(cMin, cMax));
            craterDepth = Finite(craterDepth, 0.35f, 0f, 1f);
            craterRim = Finite(craterRim, 0.35f, 0f, 1f);
            iceCaps = Finite(iceCaps, 0.15f, 0f, 1f);
            colorVariation = Finite(colorVariation, 0.08f, 0f, 0.3f);
            landSmoothness = Finite(landSmoothness, 0.08f, 0f, 1f);
            oceanSmoothness = Finite(oceanSmoothness, 0.7f, 0f, 1f);
            if (surfaceMode != PlanetSurfaceMode.TerrainDetail) surfaceMode = PlanetSurfaceMode.VertexColor;
            rockSlope = Finite(rockSlope, 22f, 1f, 80f);
            blendSoftness = Finite(blendSoftness, 0.5f, 0.05f, 1f);
            curvatureStrength = Finite(curvatureStrength, 1f, 0f, 3f);
            if (landGradient == null) landGradient = DefaultLandGradient();
            if (oceanGradient == null) oceanGradient = DefaultOceanGradient();
        }

        public static Gradient DefaultLandGradient()
        {
            var g = new Gradient();
            g.SetKeys(new[]
            {
                new GradientColorKey(new Color(0.86f, 0.80f, 0.58f), 0f),    // sand
                new GradientColorKey(new Color(0.36f, 0.62f, 0.26f), 0.06f), // lowland grass
                new GradientColorKey(new Color(0.18f, 0.42f, 0.18f), 0.32f), // forest
                new GradientColorKey(new Color(0.45f, 0.38f, 0.30f), 0.58f), // rock
                new GradientColorKey(new Color(0.55f, 0.52f, 0.50f), 0.78f), // high rock
                new GradientColorKey(new Color(0.96f, 0.97f, 1.00f), 0.92f)  // snow
            }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        public static Gradient DefaultOceanGradient()
        {
            var g = new Gradient();
            g.SetKeys(new[]
            {
                new GradientColorKey(new Color(0.24f, 0.66f, 0.78f), 0f),
                new GradientColorKey(new Color(0.08f, 0.34f, 0.62f), 0.25f),
                new GradientColorKey(new Color(0.03f, 0.12f, 0.34f), 1f)
            }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }

        private static Gradient CopyGradient(Gradient source)
        {
            if (source == null) return null;
            var g = new Gradient { mode = source.mode };
            g.SetKeys(source.colorKeys, source.alphaKeys);
            return g;
        }

        private static float Finite(float value, float fallback, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) value = fallback;
            return Mathf.Clamp(value, min, max);
        }
    }
}
