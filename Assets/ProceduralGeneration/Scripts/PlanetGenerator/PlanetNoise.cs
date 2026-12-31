using UnityEngine;

namespace ProceduralGenerationTool.Planets
{
    /// <summary>
    /// Self-contained, seeded 3D value noise. Pure integer hashing + float maths, no global state,
    /// so results only depend on the inputs (deterministic in editor, player and batch mode).
    /// </summary>
    public static class PlanetNoise
    {
        /// <summary>Mixes a seed and a salt into a new well-distributed 32-bit seed.</summary>
        public static uint Mix(int seed, uint salt)
        {
            return Avalanche(unchecked((uint)seed * 0x9E3779B1u + salt * 0x85EBCA77u + 0x632BE5ABu));
        }

        /// <summary>Uniform float in [0, 1) for an integer key.</summary>
        public static float Random01(uint seed, uint key)
        {
            return (Avalanche(seed ^ unchecked(key * 0xC2B2AE3Du)) >> 8) * (1f / 16777216f);
        }

        /// <summary>Smooth value noise in [-1, 1].</summary>
        public static float Value(Vector3 p, uint seed)
        {
            int ix = FloorToInt(p.x), iy = FloorToInt(p.y), iz = FloorToInt(p.z);
            float fx = p.x - ix, fy = p.y - iy, fz = p.z - iz;
            float ux = Fade(fx), uy = Fade(fy), uz = Fade(fz);

            float c000 = Lattice(ix, iy, iz, seed), c100 = Lattice(ix + 1, iy, iz, seed);
            float c010 = Lattice(ix, iy + 1, iz, seed), c110 = Lattice(ix + 1, iy + 1, iz, seed);
            float c001 = Lattice(ix, iy, iz + 1, seed), c101 = Lattice(ix + 1, iy, iz + 1, seed);
            float c011 = Lattice(ix, iy + 1, iz + 1, seed), c111 = Lattice(ix + 1, iy + 1, iz + 1, seed);

            float x00 = c000 + (c100 - c000) * ux, x10 = c010 + (c110 - c010) * ux;
            float x01 = c001 + (c101 - c001) * ux, x11 = c011 + (c111 - c011) * ux;
            float y0 = x00 + (x10 - x00) * uy, y1 = x01 + (x11 - x01) * uy;
            return y0 + (y1 - y0) * uz;
        }

        /// <summary>Layered value noise, normalised to roughly [-1, 1].</summary>
        public static float Fractal(Vector3 p, uint seed, int octaves, float persistence, float lacunarity)
        {
            float sum = 0f, amplitude = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                uint octaveSeed = Avalanche(seed + (uint)i * 0x68E31DA4u);
                sum += Value(p + OctaveOffset(octaveSeed), octaveSeed) * amplitude;
                norm += amplitude;
                amplitude *= persistence;
                p *= lacunarity;
            }
            return norm > 0f ? sum / norm : 0f;
        }

        /// <summary>Sharp-crested ridge noise in [0, 1]; each octave is weighted by the previous one.</summary>
        public static float Ridged(Vector3 p, uint seed, int octaves, float persistence, float lacunarity)
        {
            float sum = 0f, amplitude = 1f, norm = 0f, weight = 1f;
            for (int i = 0; i < octaves; i++)
            {
                uint octaveSeed = Avalanche(seed + (uint)i * 0x1B873593u);
                float n = 1f - Mathf.Abs(Value(p + OctaveOffset(octaveSeed), octaveSeed));
                n *= n;
                n *= weight;
                weight = Mathf.Clamp01(n * 1.5f);
                sum += n * amplitude;
                norm += amplitude;
                amplitude *= persistence;
                p *= lacunarity;
            }
            return norm > 0f ? sum / norm : 0f;
        }

        private static Vector3 OctaveOffset(uint seed)
        {
            // Large per-octave shifts decorrelate layers and keep the lattice origin away from the sphere centre.
            return new Vector3(
                Random01(seed, 1) * 512f - 256f,
                Random01(seed, 2) * 512f - 256f,
                Random01(seed, 3) * 512f - 256f);
        }

        private static float Lattice(int x, int y, int z, uint seed)
        {
            uint h = unchecked((uint)x * 0x8DA6B343u ^ (uint)y * 0xD8163841u ^ (uint)z * 0xCB1AB31Fu ^ seed);
            return (Avalanche(h) >> 8) * (2f / 16777216f) - 1f;
        }

        private static uint Avalanche(uint h)
        {
            unchecked
            {
                h ^= h >> 16;
                h *= 0x7FEB352Du;
                h ^= h >> 15;
                h *= 0x846CA68Bu;
                h ^= h >> 16;
                return h;
            }
        }

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static int FloorToInt(float v)
        {
            int i = (int)v;
            return v < i ? i - 1 : i;
        }
    }
}
