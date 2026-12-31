using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralGenerationTool.Planets
{
    /// <summary>
    /// Builds planet meshes on the CPU: a welded icosphere (midpoint subdivision) displaced along each
    /// vertex direction by layered seeded noise, with elevation-based vertex colours.
    /// Vertex colour alpha carries smoothness for the bundled "Procedural Generation/Planet Surface" shader.
    /// </summary>
    public static class PlanetMeshBuilder
    {
        public const string DefaultMeshName = "Procedural Planet";

        private sealed class UnitSphere
        {
            public Vector3[] vertices;
            public int[] triangles;
        }

        private struct Crater
        {
            public Vector3 center;
            public float radius;
        }

        private static readonly Dictionary<int, UnitSphere> sphereCache = new Dictionary<int, UnitSphere>();

        /// <summary>Vertex count of a welded icosphere at the given subdivision level.</summary>
        public static int VertexCount(int subdivisions) => 10 * (1 << (2 * Mathf.Clamp(subdivisions, 0, PlanetSettings.MaxSubdivisions))) + 2;

        /// <summary>Triangle count of a welded icosphere at the given subdivision level.</summary>
        public static int TriangleCount(int subdivisions) => 20 * (1 << (2 * Mathf.Clamp(subdivisions, 0, PlanetSettings.MaxSubdivisions)));

        /// <summary>Creates a new mesh. The caller owns it and must Destroy it when done.</summary>
        public static Mesh CreateMesh(PlanetSettings settings)
        {
            var mesh = new Mesh { name = DefaultMeshName };
            Build(mesh, settings);
            return mesh;
        }

        /// <summary>Clears <paramref name="mesh"/> and fills it with the planet described by <paramref name="settings"/>.</summary>
        public static void Build(Mesh mesh, PlanetSettings settings)
        {
            if (mesh == null) throw new System.ArgumentNullException(nameof(mesh));
            var s = settings != null ? settings.Clone() : new PlanetSettings();
            s.Sanitize();

            UnitSphere sphere = GetUnitSphere(s.subdivisions);
            Vector3[] dirs = sphere.vertices;
            int count = dirs.Length;

            uint continentSeed = PlanetNoise.Mix(s.seed, 1);
            uint ridgeSeed = PlanetNoise.Mix(s.seed, 2);
            uint colorSeed = PlanetNoise.Mix(s.seed, 3);
            uint iceSeed = PlanetNoise.Mix(s.seed, 4);
            Crater[] craters = MakeCraters(s);

            // Pass 1: raw elevation per vertex.
            var elevation = new float[count];
            float eMin = float.MaxValue, eMax = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                float e = RawElevation(dirs[i], s, continentSeed, ridgeSeed, craters);
                elevation[i] = e;
                if (e < eMin) eMin = e;
                if (e > eMax) eMax = e;
            }

            // Normalise against the actual extremes so heightScale is the true peak height and
            // the gradients always span their full range, whatever the noise settings.
            float sea = s.seaLevel;
            float landSpan = Mathf.Max(eMax - sea, 1e-4f);
            float depthSpan = Mathf.Max(sea - eMin, 1e-4f);
            float fullSpan = Mathf.Max(eMax - eMin, 1e-4f);

            var vertices = new Vector3[count];
            var colors = new Color32[count];
            float iceStart = 1f - s.iceCaps;

            for (int i = 0; i < count; i++)
            {
                Vector3 dir = dirs[i];
                float e = elevation[i];
                bool underwater = s.ocean && e < sea;

                float displacement = underwater ? 0f : Mathf.Max((e - sea) / landSpan, -1f);
                vertices[i] = dir * (s.radius * (1f + s.heightScale * displacement));

                Color c;
                float smoothness;
                if (underwater)
                {
                    c = s.oceanGradient.Evaluate(Mathf.Clamp01((sea - e) / depthSpan));
                    smoothness = s.oceanSmoothness;
                }
                else
                {
                    float t = s.ocean ? (e - sea) / landSpan : (e - eMin) / fullSpan;
                    c = s.landGradient.Evaluate(Mathf.Clamp01(t));
                    smoothness = s.landSmoothness;
                }

                if (s.colorVariation > 0f)
                {
                    float jitter = 1f + s.colorVariation * PlanetNoise.Value(dir * 14f, colorSeed);
                    c = new Color(c.r * jitter, c.g * jitter, c.b * jitter);
                }

                if (s.iceCaps > 0f)
                {
                    float latitude = Mathf.Abs(dir.y) + 0.08f * PlanetNoise.Value(dir * 6f, iceSeed);
                    float ice = Mathf.Clamp01((latitude - iceStart) / 0.04f);
                    if (ice > 0f)
                    {
                        c = Color.Lerp(c, s.iceColor, ice);
                        smoothness = Mathf.Lerp(smoothness, 0.35f, ice);
                    }
                }

                c.a = smoothness;
                colors[i] = c;
            }

            mesh.Clear();
            mesh.indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.SetTriangles(sphere.triangles, 0, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        private static float RawElevation(Vector3 dir, PlanetSettings s, uint continentSeed, uint ridgeSeed, Crater[] craters)
        {
            float e = 1.8f * PlanetNoise.Fractal(dir * s.frequency, continentSeed, s.octaves, s.persistence, s.lacunarity);

            if (s.ridgeStrength > 0f)
            {
                // Ridges only rise where there is land, fading in just above the coast.
                float landMask = Mathf.Clamp01((e - s.seaLevel) / 0.25f);
                landMask = landMask * landMask * (3f - 2f * landMask);
                if (landMask > 0f)
                {
                    float ridge = PlanetNoise.Ridged(dir * s.ridgeFrequency, ridgeSeed, Mathf.Max(1, s.octaves - 1), 0.5f, 2.1f);
                    e += s.ridgeStrength * ridge * landMask;
                }
            }

            for (int i = 0; i < craters.Length; i++)
            {
                float r = craters[i].radius;
                float reach = r * 1.4f;
                float sqr = (dir - craters[i].center).sqrMagnitude;
                if (sqr >= reach * reach) continue;

                float t = Mathf.Sqrt(sqr) / r;
                float bowl = t < 1f ? Mathf.Max(t * t - 1f, -0.8f) : 0f; // flat floor near the centre
                float x = (t - 1f) / 0.4f;
                float rim = Mathf.Abs(x) < 1f ? s.craterRim * (1f - x * x) * (1f - x * x) : 0f;
                e += s.craterDepth * (bowl + rim);
            }
            return e;
        }

        private static Crater[] MakeCraters(PlanetSettings s)
        {
            var craters = new Crater[s.craterCount];
            uint seed = PlanetNoise.Mix(s.seed, 5);
            for (int i = 0; i < craters.Length; i++)
            {
                uint k = (uint)i * 4u;
                float z = PlanetNoise.Random01(seed, k) * 2f - 1f;
                float phi = PlanetNoise.Random01(seed, k + 1) * Mathf.PI * 2f;
                float ring = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
                float size = PlanetNoise.Random01(seed, k + 2);
                craters[i] = new Crater
                {
                    center = new Vector3(ring * Mathf.Cos(phi), z, ring * Mathf.Sin(phi)),
                    radius = Mathf.Lerp(s.craterSize.x, s.craterSize.y, size * size) // mostly small, a few large
                };
            }
            return craters;
        }

        private static UnitSphere GetUnitSphere(int subdivisions)
        {
            if (sphereCache.TryGetValue(subdivisions, out var cached)) return cached;
            var sphere = BuildUnitSphere(subdivisions);
            sphereCache[subdivisions] = sphere;
            return sphere;
        }

        private static UnitSphere BuildUnitSphere(int subdivisions)
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var vertices = new List<Vector3>(VertexCount(subdivisions))
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
                new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
                new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1)
            };
            for (int i = 0; i < vertices.Count; i++) vertices[i] = vertices[i].normalized;

            int[] faces =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
            };

            // Unity treats clockwise (seen from outside) as front-facing; enforce outward winding.
            for (int f = 0; f < faces.Length; f += 3)
            {
                Vector3 a = vertices[faces[f]], b = vertices[faces[f + 1]], c = vertices[faces[f + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) < 0f)
                {
                    int tmp = faces[f + 1];
                    faces[f + 1] = faces[f + 2];
                    faces[f + 2] = tmp;
                }
            }

            var midpoints = new Dictionary<long, int>();
            for (int level = 0; level < subdivisions; level++)
            {
                var next = new int[faces.Length * 4];
                midpoints.Clear();
                for (int f = 0, n = 0; f < faces.Length; f += 3)
                {
                    int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                    int ab = Midpoint(a, b, vertices, midpoints);
                    int bc = Midpoint(b, c, vertices, midpoints);
                    int ca = Midpoint(c, a, vertices, midpoints);
                    next[n++] = a; next[n++] = ab; next[n++] = ca;
                    next[n++] = b; next[n++] = bc; next[n++] = ab;
                    next[n++] = c; next[n++] = ca; next[n++] = bc;
                    next[n++] = ab; next[n++] = bc; next[n++] = ca;
                }
                faces = next;
            }

            return new UnitSphere { vertices = vertices.ToArray(), triangles = faces };
        }

        private static int Midpoint(int a, int b, List<Vector3> vertices, Dictionary<long, int> cache)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            if (cache.TryGetValue(key, out int index)) return index;
            index = vertices.Count;
            vertices.Add(((vertices[a] + vertices[b]) * 0.5f).normalized);
            cache[key] = index;
            return index;
        }
    }
}
