using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProceduralGenerationTool.Planets
{
    /// <summary>
    /// Builds planet meshes on the CPU: a welded icosphere (midpoint subdivision) displaced along each
    /// vertex direction by layered seeded noise, with elevation-based vertex colours.
    /// Vertex colour alpha carries smoothness for the bundled "Procedural Generation/Planet Surface" shader.
    /// In <see cref="PlanetSurfaceMode.TerrainDetail"/> mode, terrain weights are also written to UV3 (see <see cref="TerrainUVChannel"/>).
    /// </summary>
    public static class PlanetMeshBuilder
    {
        public const string DefaultMeshName = "Procedural Planet";

        /// <summary>
        /// UV channel holding terrain metadata in <see cref="PlanetSurfaceMode.TerrainDetail"/> mode:
        /// (x = sea-level radius, y = rock 0..1, z = signed curvature -1..1 (+ hollow / deposit, - ridge / highlight), w = water 0..1).
        /// Absent in Vertex Color mode; the shader treats x == 0 as "no terrain detail".
        /// </summary>
        public const int TerrainUVChannel = 3;

        private sealed class UnitSphere
        {
            public Vector3[] vertices;
            public int[] triangles;
            public int[] ringStart; // CSR one-ring adjacency: neighbours of i are ring[ringStart[i] .. ringStart[i + 1])
            public int[] ring;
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

            // Drop old streams when switching a reused mesh back to Vertex Color.
            mesh.Clear(keepVertexLayout: false);
            mesh.indexFormat = count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.SetTriangles(sphere.triangles, 0, false);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            if (s.surfaceMode == PlanetSurfaceMode.TerrainDetail)
                mesh.SetUVs(TerrainUVChannel, ComputeTerrainWeights(s, sphere, elevation, mesh.normals, landSpan, fullSpan));
        }

        /// <summary>
        /// Per-vertex terrain weights derived from the generated surface (see <see cref="TerrainUVChannel"/>).
        /// Water uses the same raw elevation / sea-level test as the geometry; rock uses the angle between the
        /// surface normal and radial up; curvature is the radial-height Laplacian over the one-ring divided by the
        /// local squared edge length, smoothed once and normalised by the RMS land curvature, so it does not
        /// depend on radius or subdivision level.
        /// </summary>
        private static Vector4[] ComputeTerrainWeights(PlanetSettings s, UnitSphere sphere, float[] elevation,
                                                       Vector3[] normals, float landSpan, float fullSpan)
        {
            EnsureOneRing(sphere);
            Vector3[] dirs = sphere.vertices;
            int[] ringStart = sphere.ringStart, ring = sphere.ring;
            int count = dirs.Length;

            var water = new float[count];
            var relief = new float[count];
            float band = Mathf.Max(0.04f * fullSpan, 1e-5f);
            for (int i = 0; i < count; i++)
            {
                float aboveSea = elevation[i] - s.seaLevel;
                water[i] = s.ocean ? Smooth01(0.5f - aboveSea / band) : 0f;
                // Use the same displacement as the mesh before multiplying by radius. This keeps
                // round-off in the unit directions from creating curvature on a perfectly flat sphere.
                relief[i] = s.ocean && aboveSea < 0f ? 0f : s.heightScale * Mathf.Max(aboveSea / landSpan, -1f);
            }

            // Radial-height Laplacian (removes the sphere's own curvature) per unit squared edge length.
            var raw = new float[count];
            for (int i = 0; i < count; i++)
            {
                float sumR = 0f, sumE = 0f;
                int a = ringStart[i], b = ringStart[i + 1];
                for (int k = a; k < b; k++)
                {
                    int j = ring[k];
                    sumR += relief[j];
                    sumE += (dirs[j] - dirs[i]).sqrMagnitude;
                }
                int n = b - a;
                raw[i] = n > 0 && sumE > 1e-20f ? (sumR / n - relief[i]) / (sumE / n) : 0f;
            }

            var curvature = new float[count];
            double sqr = 0;
            int land = 0;
            for (int i = 0; i < count; i++)
            {
                float sum = 0f;
                int a = ringStart[i], b = ringStart[i + 1];
                for (int k = a; k < b; k++) sum += raw[ring[k]];
                float c = b > a ? 0.5f * raw[i] + 0.5f * sum / (b - a) : raw[i];
                curvature[i] = c;
                if (water[i] < 0.5f) { sqr += (double)c * c; land++; }
            }
            float rms = land > 0 ? (float)System.Math.Sqrt(sqr / land) : 0f;
            float curvatureScale = rms > 1e-12f && !float.IsInfinity(rms) ? s.curvatureStrength / rms : 0f;

            float halfWidth = Mathf.Max(s.rockSlope * s.blendSoftness * 0.75f, 0.5f);
            float rockStart = s.rockSlope - halfWidth;
            float curveWidth = 0.5f + 1.5f * s.blendSoftness;

            var weights = new Vector4[count];
            for (int i = 0; i < count; i++)
            {
                float dry = 1f - water[i];
                float angle = s.heightScale > 0f
                    ? Mathf.Acos(Mathf.Clamp(Vector3.Dot(normals[i], dirs[i]), -1f, 1f)) * Mathf.Rad2Deg
                    : 0f;
                float rock = Smooth01((angle - rockStart) / (2f * halfWidth)) * dry;

                float c = curvature[i] * curvatureScale;
                float curve = Mathf.Sign(c) * Smooth01((Mathf.Abs(c) - 0.25f) / curveWidth) * dry;

                weights[i] = new Vector4(s.radius, Finite01(rock), Finite(curve), Finite01(water[i]));
            }
            return weights;
        }

        private static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static float Finite(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : Mathf.Clamp(v, -1f, 1f);
        private static float Finite01(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : Mathf.Clamp01(v);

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

        private static void EnsureOneRing(UnitSphere sphere)
        {
            if (sphere.ringStart != null) return;

            // The closed, consistently wound icosphere lists each directed edge exactly once.
            // The resulting neighbour ranges are cached only for levels using Terrain Detail.
            int[] faces = sphere.triangles;
            var offsets = new int[sphere.vertices.Length + 1];
            foreach (int vertex in faces) offsets[vertex + 1]++;
            for (int i = 1; i < offsets.Length; i++) offsets[i] += offsets[i - 1];

            var cursors = (int[])offsets.Clone();
            var neighbours = new int[faces.Length];
            for (int f = 0; f < faces.Length; f += 3)
            {
                int a = faces[f], b = faces[f + 1], c = faces[f + 2];
                neighbours[cursors[a]++] = b;
                neighbours[cursors[b]++] = c;
                neighbours[cursors[c]++] = a;
            }

            sphere.ring = neighbours;
            sphere.ringStart = offsets;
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
