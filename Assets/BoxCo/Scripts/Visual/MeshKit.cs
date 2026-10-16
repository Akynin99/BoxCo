using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// Generates the meshes the whole visual style is made of: chamfered boxes, low-poly cylinders,
    /// cones, spheres and jittered rocks. No asset is imported anywhere in the game's look - every shape
    /// comes out of here.
    ///
    /// Everything is flat shaded, which is most of what "low poly" means to the eye: vertices are
    /// deliberately not shared between faces, so each facet keeps its own normal and catches the light as
    /// a plane. The chamfer is the other half of the style - a raw box has razor edges that read as
    /// programmer art, and a two-centimetre bevel is the difference.
    ///
    /// Meshes are cached by their parameters and shared between every user. A hundred parcels are one
    /// mesh; what varies per object is the material, never the geometry.
    /// </summary>
    public static class MeshKit
    {
        private static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<int> Triangles = new List<int>();
        private static Vector3 _centroid;

        /// <summary>
        /// A unit square in the XY plane, facing +Z, with the texture coordinates a decal needs.
        ///
        /// Built rather than taken from PrimitiveType.Quad, and that is the whole point of it: which
        /// way a Unity primitive quad faces is a thing people argue about, and a mark that turns out to
        /// be printed on the inside of a box is not something a comment can fix. This one faces +Z
        /// because it says so here.
        ///
        /// Decals and their deformable face patches have UVs; the solid geometry stays flat colour.
        /// </summary>
        public static Mesh Decal()
        {
            const string key = "decal";
            if (Cache.TryGetValue(key, out Mesh cached))
            {
                return cached;
            }

            var mesh = new Mesh { name = key };
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f)
            });

            mesh.SetUVs(0, new List<Vector2>
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f)
            });

            // Wound so the visible side is the one the +Z normal points out of.
            mesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            mesh.SetNormals(new List<Vector3>
            {
                Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward
            });

            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>
        /// A box with chamfered edges. Size is the full outer size; the bevel eats inward from it, and is
        /// clamped so a thin plank never inverts.
        /// </summary>
        public static Mesh Box(Vector3 size, float bevel)
        {
            float b = Mathf.Min(bevel, size.x * 0.33f, size.y * 0.33f, size.z * 0.33f);
            if (b <= 0.0005f)
            {
                b = 0f;
            }

            string key = $"box:{size.x:0.###}:{size.y:0.###}:{size.z:0.###}:{b:0.####}";
            if (Cache.TryGetValue(key, out Mesh cached))
            {
                return cached;
            }

            Begin();

            float hx = size.x * 0.5f, hy = size.y * 0.5f, hz = size.z * 0.5f;

            // A corner point pulled inward by the bevel on every axis except the face's own. These three
            // families of points are the entire vertex set: faces, edge strips and corner facets all
            // connect them in different orders.
            Vector3 PX(int sx, int sy, int sz) => new Vector3(sx * hx, sy * (hy - b), sz * (hz - b));
            Vector3 PY(int sx, int sy, int sz) => new Vector3(sx * (hx - b), sy * hy, sz * (hz - b));
            Vector3 PZ(int sx, int sy, int sz) => new Vector3(sx * (hx - b), sy * (hy - b), sz * hz);

            foreach (int s in new[] { -1, 1 })
            {
                Quad(PX(s, 1, 1), PX(s, 1, -1), PX(s, -1, -1), PX(s, -1, 1));
                Quad(PY(1, s, 1), PY(1, s, -1), PY(-1, s, -1), PY(-1, s, 1));
                Quad(PZ(1, 1, s), PZ(1, -1, s), PZ(-1, -1, s), PZ(-1, 1, s));
            }

            if (b > 0f)
            {
                foreach (int sx in new[] { -1, 1 })
                {
                    foreach (int sy in new[] { -1, 1 })
                    {
                        Quad(PX(sx, sy, 1), PX(sx, sy, -1), PY(sx, sy, -1), PY(sx, sy, 1));
                    }

                    foreach (int sz in new[] { -1, 1 })
                    {
                        Quad(PX(sx, 1, sz), PX(sx, -1, sz), PZ(sx, -1, sz), PZ(sx, 1, sz));
                    }
                }

                foreach (int sy in new[] { -1, 1 })
                {
                    foreach (int sz in new[] { -1, 1 })
                    {
                        Quad(PY(1, sy, sz), PY(-1, sy, sz), PZ(-1, sy, sz), PZ(1, sy, sz));
                    }
                }

                foreach (int sx in new[] { -1, 1 })
                {
                    foreach (int sy in new[] { -1, 1 })
                    {
                        foreach (int sz in new[] { -1, 1 })
                        {
                            Tri(PX(sx, sy, sz), PY(sx, sy, sz), PZ(sx, sy, sz));
                        }
                    }
                }
            }

            return Finish(key);
        }

        /// <summary>
        /// A bowed parcel shell. The six parcel dimensions each get one shared mesh; subdividing the
        /// bevelled source keeps its rounded corners while giving the walls room to bend.
        /// </summary>
        public static Mesh CrushedBox(Vector3 size, float bevel)
            => CrushedPart(size, Vector3.zero, size, bevel);

        public static Mesh CrushedPart(Vector3 partSize, Vector3 center, Vector3 parcelSize, float bevel)
        {
            string key = $"crushed:{partSize.x:0.####}:{partSize.y:0.####}:{partSize.z:0.####}:"
                + $"{center.x:0.####}:{center.y:0.####}:{center.z:0.####}:"
                + $"{parcelSize.x:0.####}:{parcelSize.y:0.####}:{parcelSize.z:0.####}:{bevel:0.####}";
            if (Cache.TryGetValue(key, out Mesh cached))
            {
                return cached;
            }

            Mesh source = Box(partSize, bevel);
            Vector3[] original = source.vertices;
            int[] sourceTriangles = source.triangles;
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            const int steps = 4;

            for (int t = 0; t < sourceTriangles.Length; t += 3)
            {
                Vector3 a = original[sourceTriangles[t]];
                Vector3 b = original[sourceTriangles[t + 1]];
                Vector3 c = original[sourceTriangles[t + 2]];
                int first = vertices.Count;

                for (int row = 0; row <= steps; row++)
                {
                    for (int column = 0; column <= steps - row; column++)
                    {
                        float u = (float)row / steps;
                        float v = (float)column / steps;
                        Vector3 local = a * (1f - u - v) + b * u + c * v;
                        vertices.Add(CrushPoint(local + center, parcelSize) - center);
                    }
                }

                int At(int row, int column) => first + row * (steps + 1) - row * (row - 1) / 2 + column;
                for (int row = 0; row < steps; row++)
                {
                    for (int column = 0; column < steps - row; column++)
                    {
                        triangles.Add(At(row, column));
                        triangles.Add(At(row + 1, column));
                        triangles.Add(At(row, column + 1));
                        if (column < steps - row - 1)
                        {
                            triangles.Add(At(row + 1, column));
                            triangles.Add(At(row + 1, column + 1));
                            triangles.Add(At(row, column + 1));
                        }
                    }
                }
            }

            var mesh = new Mesh { name = key };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>The same deformation is used for the shell, tape and anything printed on it.</summary>
        public static Vector3 CrushPoint(Vector3 point, Vector3 size)
        {
            float height = Mathf.Clamp01(point.y / size.y + 0.5f);
            float bow = Mathf.Sin(height * Mathf.PI) * 0.085f + height * 0.045f;
            float radial = Mathf.Clamp01(Mathf.Max(Mathf.Abs(point.x) / (size.x * 0.5f),
                Mathf.Abs(point.z) / (size.z * 0.5f)));
            float uneven = Mathf.Sin(point.x / size.x * 7f + point.z / size.z * 5f) * 0.018f;
            point.x *= 1f - bow;
            point.z *= 1f - bow * 0.85f;
            point.y -= size.y * height * height * (0.015f + 0.07f * (1f - radial) + uneven);
            return point;
        }

        /// <summary>A decal patch that follows the bowed parcel rather than floating off a flat plane.</summary>
        public static Mesh FacePatch(Vector3 size, Vector3 center, Vector3 across, Vector3 up,
            Vector3 normal, float width, float height, bool crushed)
        {
            string key = $"patch:{size.x:R}:{size.y:R}:{size.z:R}:"
                + $"{center.x:R}:{center.y:R}:{center.z:R}:"
                + $"{across.x:R}:{across.y:R}:{across.z:R}:"
                + $"{up.x:R}:{up.y:R}:{up.z:R}:"
                + $"{normal.x:R}:{normal.y:R}:{normal.z:R}:{width:R}:{height:R}:{crushed}";
            if (Cache.TryGetValue(key, out Mesh cached))
            {
                return cached;
            }

            const int steps = 6;
            var vertices = new Vector3[(steps + 1) * (steps + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[steps * steps * 6];
            int index = 0;
            for (int y = 0; y <= steps; y++)
            {
                for (int x = 0; x <= steps; x++)
                {
                    float u = (float)x / steps;
                    float v = (float)y / steps;
                    Vector3 point = center + across * ((u - 0.5f) * width)
                        + up * ((v - 0.5f) * height);
                    vertices[index] = (crushed ? CrushPoint(point, size) : point) + normal * 0.005f;
                    uv[index] = new Vector2(u, v);
                    index++;
                }
            }

            bool reverse = Vector3.Dot(Vector3.Cross(across, up), normal) < 0f;
            index = 0;
            for (int y = 0; y < steps; y++)
            {
                for (int x = 0; x < steps; x++)
                {
                    int a = y * (steps + 1) + x;
                    int b = a + 1;
                    int c = a + steps + 1;
                    int d = c + 1;
                    if (reverse)
                    {
                        triangles[index++] = a; triangles[index++] = b; triangles[index++] = c;
                        triangles[index++] = b; triangles[index++] = d; triangles[index++] = c;
                    }
                    else
                    {
                        triangles[index++] = a; triangles[index++] = c; triangles[index++] = b;
                        triangles[index++] = b; triangles[index++] = c; triangles[index++] = d;
                    }
                }
            }

            var mesh = new Mesh { name = "parcel face patch" };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            var normals = new Vector3[vertices.Length];
            for (int i = 0; i < normals.Length; i++)
            {
                normals[i] = normal;
            }
            mesh.normals = normals;
            mesh.RecalculateBounds();
            Cache[key] = mesh;
            return mesh;
        }

        /// <summary>A low-poly cylinder standing on Y. Few segments on purpose - the facets are the look.</summary>
        public static Mesh Cylinder(float radius, float height, int segments = 8)
            => Frustum(radius, radius, height, segments);

        /// <summary>A cone, or with a top radius a frustum - tree crowns, lamp shades, funnels.</summary>
        public static Mesh Frustum(float bottomRadius, float topRadius, float height, int segments = 8)
        {
            string key = $"fru:{bottomRadius:0.###}:{topRadius:0.###}:{height:0.###}:{segments}";
            if (Cache.TryGetValue(key, out Mesh cached))
            {
                return cached;
            }

            Begin();

            float hy = height * 0.5f;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2f / segments;
                float a1 = (i + 1) * Mathf.PI * 2f / segments;
                Vector3 b0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * bottomRadius + Vector3.down * hy;
                Vector3 b1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * bottomRadius + Vector3.down * hy;
                Vector3 t0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * topRadius + Vector3.up * hy;
                Vector3 t1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * topRadius + Vector3.up * hy;

                Quad(b0, b1, t1, t0);
                Tri(new Vector3(0f, -hy, 0f), b1, b0);
                if (topRadius > 0.001f)
                {
                    Tri(new Vector3(0f, hy, 0f), t0, t1);
                }
            }

            return Finish(key);
        }

        /// <summary>A faceted sphere - heads, bush tops, boulders before they are roughed up.</summary>
        public static Mesh Sphere(float radius, int segments = 8, int rings = 5)
            => LatticeSphere($"sph:{radius:0.###}:{segments}:{rings}", radius, segments, rings, 0f, 0);

        /// <summary>
        /// A rock: a faceted sphere whose vertices are pushed in and out by a seeded hash. The same seed
        /// is the same rock on every machine, which is what lets scenery be built locally everywhere.
        /// </summary>
        public static Mesh Rock(float radius, int seed)
            => LatticeSphere($"rock:{radius:0.###}:{seed}", radius, 7, 5, 0.35f, seed);

        private static Mesh LatticeSphere(string key, float radius, int segments, int rings, float jitter, int seed)
        {
            if (Cache.TryGetValue(key, out Mesh cached))
            {
                return cached;
            }

            Begin();

            // Positions on a lat-long grid, jittered per grid point BEFORE faces are cut, so neighbouring
            // facets still share their corners and the rock stays watertight.
            Vector3 At(int i, int j)
            {
                float u = (float)i / segments * Mathf.PI * 2f;
                float v = (float)j / rings * Mathf.PI;
                var p = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));

                if (jitter > 0f && j > 0 && j < rings)
                {
                    int wrapped = i % segments;
                    float h = Mathf.Abs(Mathf.Sin(seed * 12.9898f + wrapped * 78.233f + j * 37.719f) * 43758.5453f);
                    p *= 1f + ((h - Mathf.Floor(h)) - 0.5f) * 2f * jitter;
                }

                return p * radius;
            }

            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < segments; i++)
                {
                    Vector3 a = At(i, j), b = At(i + 1, j), c = At(i + 1, j + 1), d = At(i, j + 1);
                    if (j == 0)
                    {
                        Tri(a, b, c);
                    }
                    else if (j == rings - 1)
                    {
                        Tri(a, b, d);
                    }
                    else
                    {
                        Quad(a, b, c, d);
                    }
                }
            }

            return Finish(key);
        }

        // -------------------------------------------------------------------------------------------------
        // Assembly. Triangles are wound by where the centroid is, not by argument order: with three point
        // families and every sign combination, per-case winding is exactly the kind of code that ships
        // one inverted facet nobody notices until the light moves.
        // -------------------------------------------------------------------------------------------------

        private static void Begin()
        {
            Vertices.Clear();
            Triangles.Clear();
            _centroid = Vector3.zero;
        }

        private static void Tri(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 outward = (a + b + c) / 3f - _centroid;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f)
            {
                (b, c) = (c, b);
            }

            int start = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Triangles.Add(start);
            Triangles.Add(start + 1);
            Triangles.Add(start + 2);
        }

        private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Tri(a, b, c);
            Tri(a, c, d);
        }

        private static Mesh Finish(string key)
        {
            var mesh = new Mesh { name = key };
            mesh.SetVertices(Vertices);
            mesh.SetTriangles(Triangles, 0);

            // Vertices are never shared between facets, so recalculating gives every face its own flat
            // normal - which is the entire lighting model of the style.
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            Cache[key] = mesh;
            return mesh;
        }
    }
}
