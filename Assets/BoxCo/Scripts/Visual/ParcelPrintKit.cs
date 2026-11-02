using System.Collections.Generic;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>Procedural ink for the scanner's QR and recipient print, with no runtime font lookup.</summary>
    public static class ParcelPrintKit
    {
        private static readonly Dictionary<int, Material> QrMaterials = new Dictionary<int, Material>();
        private static readonly Dictionary<string, Material> NameMaterials = new Dictionary<string, Material>();
        private static readonly Dictionary<int, Material> StreakMaterials = new Dictionary<int, Material>();
        private static Material _cornerShade;
        private static readonly Dictionary<Mesh, Mesh> OutwardPatches = new Dictionary<Mesh, Mesh>();

        /// <summary>
        /// Parcel-owned stamp geometry, grouped by material instead of one renderer per impression.
        /// Unlike fixed QR/name patches, arbitrary stamp positions must never enter the global mesh cache.
        /// </summary>
        public sealed class StampMesh
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly List<int> _triangles = new List<int>();

            public void Add(Vector3 size, Vector3 center, Vector3 across, Vector3 up, Vector3 normal,
                float side, bool crushed, float skin)
            {
                if (side <= 0f)
                {
                    return;
                }
                float halfAcross = Mathf.Abs(Vector3.Dot(size, across)) * 0.5f;
                float halfUp = Mathf.Abs(Vector3.Dot(size, up)) * 0.5f;
                float x = Vector3.Dot(center, across);
                float y = Vector3.Dot(center, up);
                float left = Mathf.Max(-side * 0.5f, -halfAcross - x);
                float right = Mathf.Min(side * 0.5f, halfAcross - x);
                float bottom = Mathf.Max(-side * 0.5f, -halfUp - y);
                float top = Mathf.Min(side * 0.5f, halfUp - y);

                // Clip the footprint rather than shifting its centre inward at an edge. Texture coordinates
                // still refer to the full stamp, so the cropped portion cannot stretch or wrap onto a neighbour.
                int steps = crushed ? 6 : 1;
                int first = _vertices.Count;
                for (int row = 0; row <= steps; row++)
                {
                    for (int column = 0; column <= steps; column++)
                    {
                        float dx = Mathf.Lerp(left, right, (float)column / steps);
                        float dy = Mathf.Lerp(bottom, top, (float)row / steps);
                        Vector3 point = center + across * dx + up * dy;
                        _vertices.Add((crushed ? MeshKit.CrushPoint(point, size) : point) + normal * skin);
                        _normals.Add(normal);
                        _uv.Add(new Vector2(0.5f - dx / side, 0.5f + dy / side));
                    }
                }
                for (int row = 0; row < steps; row++)
                {
                    for (int column = 0; column < steps; column++)
                    {
                        int a = first + row * (steps + 1) + column;
                        int b = a + 1;
                        int c = a + steps + 1;
                        int d = c + 1;
                        _triangles.Add(a); _triangles.Add(b); _triangles.Add(c);
                        _triangles.Add(b); _triangles.Add(d); _triangles.Add(c);
                    }
                }
            }

            public Mesh Build()
            {
                var mesh = new Mesh { name = "parcel stamp batch" };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uv);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        public static Mesh FacePatch(Vector3 size, Vector3 center, Vector3 across, Vector3 up,
            Vector3 normal, float width, float height, bool crushed)
        {
            Mesh source = MeshKit.FacePatch(size, center, across, up, normal, width, height, crushed);
            if (OutwardPatches.TryGetValue(source, out Mesh patch))
            {
                return patch;
            }

            // FacePatch's winding opposes its outward normals, so this copy is seen from the other side: flip
            // the culling and mirror U with it, or every name and print reads backwards from outside the box.
            patch = Object.Instantiate(source);
            patch.name = "outward parcel ink";
            int[] triangles = patch.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int swap = triangles[i + 1];
                triangles[i + 1] = triangles[i + 2];
                triangles[i + 2] = swap;
            }
            patch.triangles = triangles;
            Vector2[] uv = patch.uv;
            for (int i = 0; i < uv.Length; i++)
            {
                uv[i] = new Vector2(1f - uv[i].x, uv[i].y);
            }
            patch.uv = uv;
            OutwardPatches.Add(source, patch);
            return patch;
        }

        // A compact uppercase Cyrillic print face. The supplied name remains mixed case in data and UI.
        private static readonly Dictionary<int, string[]> Glyphs = new Dictionary<int, string[]>
        {
            [0x0410] = Rows(".###./#...#/#...#/#####/#...#/#...#/#...#"),
            [0x0411] = Rows("#####/#..../#..../####./#...#/#...#/####."),
            [0x0412] = Rows("####./#...#/#...#/####./#...#/#...#/####."),
            [0x0413] = Rows("#####/#..../#..../#..../#..../#..../#...."),
            [0x0414] = Rows(".###./#...#/#...#/#...#/#...#/#####/#...#"),
            [0x0415] = Rows("#####/#..../#..../####./#..../#..../#####"),
            [0x0401] = Rows("#.#.#/#####/#..../####./#..../#..../#####"),
            [0x0416] = Rows("#.#.#/#.#.#/.###./..#../.###./#.#.#/#.#.#"),
            [0x0417] = Rows(".###./#...#/....#/..##./....#/#...#/.###."),
            [0x0418] = Rows("#...#/#..##/#.#.#/##..#/#...#/#...#/#...#"),
            [0x0419] = Rows("#.#.#/#..##/#.#.#/##..#/#...#/#...#/#...#"),
            [0x041A] = Rows("#...#/#..#./#.#../##.../#.#../#..#./#...#"),
            [0x041B] = Rows("..###/.#..#/.#..#/.#..#/.#..#/#...#/#...#"),
            [0x041C] = Rows("#...#/##.##/#.#.#/#.#.#/#...#/#...#/#...#"),
            [0x041D] = Rows("#...#/#...#/#...#/#####/#...#/#...#/#...#"),
            [0x041E] = Rows(".###./#...#/#...#/#...#/#...#/#...#/.###."),
            [0x041F] = Rows("#####/#...#/#...#/#...#/#...#/#...#/#...#"),
            [0x0420] = Rows("####./#...#/#...#/####./#..../#..../#...."),
            [0x0421] = Rows(".####/#..../#..../#..../#..../#..../.####"),
            [0x0422] = Rows("#####/..#../..#../..#../..#../..#../..#.."),
            [0x0423] = Rows("#...#/#...#/.#.#./..#../..#../.#.../#...."),
            [0x0424] = Rows("..#../.###./#.#.#/#.#.#/.###./..#../..#.."),
            [0x0425] = Rows("#...#/.#.#./..#../..#../..#../.#.#./#...#"),
            [0x0426] = Rows("#...#/#...#/#...#/#...#/#...#/#####/....#"),
            [0x0427] = Rows("#...#/#...#/#...#/.####/....#/....#/....#"),
            [0x0428] = Rows("#.#.#/#.#.#/#.#.#/#.#.#/#.#.#/#.#.#/#####"),
            [0x0429] = Rows("#.#.#/#.#.#/#.#.#/#.#.#/#.#.#/#####/....#"),
            [0x042A] = Rows("##.../.#.../.####/.#..#/.#..#/.#..#/.####"),
            [0x042B] = Rows("#...#/#...#/####./#..##/#..##/#..##/####."),
            [0x042C] = Rows("#..../#..../####./#...#/#...#/#...#/####."),
            [0x042D] = Rows("####./....#/....#/..###/....#/....#/####."),
            [0x042E] = Rows("#..../#..../#.##./##..#/##..#/##..#/#.##."),
            [0x042F] = Rows(".####/#...#/#...#/.####/..#.#/.#..#/#...#"),
            [0x002E] = Rows("...../...../...../...../...../.##../.##.."),
            [0x002D] = Rows("...../...../...../.###./...../...../....."),
            [0x002F] = Rows("....#/....#/...#./..#../.#.../#..../#...."),
            ['0'] = Rows(".###./#...#/#..##/#.#.#/##..#/#...#/.###."),
            ['1'] = Rows("..#../.##../..#../..#../..#../..#../.###."),
            ['2'] = Rows(".###./#...#/....#/...#./..#../.#.../#####"),
            ['3'] = Rows("#####/...#./..#../...#./....#/#...#/.###."),
            ['4'] = Rows("...#./..##./.#.#./#..#./#####/...#./...#."),
            ['5'] = Rows("#####/#..../####./....#/....#/#...#/.###."),
            ['6'] = Rows("..##./.#.../#..../####./#...#/#...#/.###."),
            ['7'] = Rows("#####/....#/...#./..#../.#.../.#.../.#..."),
            ['8'] = Rows(".###./#...#/#...#/.###./#...#/#...#/.###."),
            ['9'] = Rows(".###./#...#/#...#/.####/....#/...#./.##..")
        };

        private static string[] Rows(string rows) => rows.Split('/');

        public static Material Qr(int objectId, Color ink)
        {
            if (QrMaterials.TryGetValue(objectId, out Material cached))
            {
                return cached;
            }

            const int modules = 29;
            const int border = 2;
            const int scale = 4;
            const int side = (modules + border * 2) * scale;
            var pixels = new Color32[side * side];
            uint state = unchecked((uint)objectId * 747796405u + 2891336453u);

            for (int y = 0; y < modules; y++)
            {
                for (int x = 0; x < modules; x++)
                {
                    bool finder = Finder(x, y, 0, 0) || Finder(x, y, modules - 7, 0)
                        || Finder(x, y, 0, modules - 7);
                    bool reserved = NearFinder(x, y, 0, 0) || NearFinder(x, y, modules - 7, 0)
                        || NearFinder(x, y, 0, modules - 7);
                    state ^= state << 13;
                    state ^= state >> 17;
                    state ^= state << 5;
                    bool dark = finder || (!reserved && (state & 1u) != 0);
                    if (!dark)
                    {
                        continue;
                    }

                    for (int py = 0; py < scale; py++)
                    {
                        for (int px = 0; px < scale; px++)
                        {
                            pixels[((y + border) * scale + py) * side + (x + border) * scale + px] = ink;
                        }
                    }
                }
            }

            Material material = MaterialKit.Decal(Texture(side, side, pixels));
            QrMaterials[objectId] = material;
            return material;
        }

        private static bool NearFinder(int x, int y, int left, int bottom) =>
            x >= left - 1 && x <= left + 7 && y >= bottom - 1 && y <= bottom + 7;

        private static bool Finder(int x, int y, int left, int bottom)
        {
            int dx = x - left;
            int dy = y - bottom;
            return dx >= 0 && dx < 7 && dy >= 0 && dy < 7
                && (dx == 0 || dx == 6 || dy == 0 || dy == 6
                    || (dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4));
        }

        public static Material Name(string name, Color ink)
        {
            name ??= string.Empty;
            if (NameMaterials.TryGetValue(name, out Material cached))
            {
                return cached;
            }

            const int width = 512;
            const int height = 96;
            var pixels = new Color32[width * height];
            string printed = name.ToUpperInvariant();
            int scale = Mathf.Clamp((width - 24) / Mathf.Max(1, printed.Length * 6), 1, 10);
            int left = (width - printed.Length * 6 * scale) / 2;
            int bottom = (height - 7 * scale) / 2;

            for (int letter = 0; letter < printed.Length; letter++)
            {
                if (!Glyphs.TryGetValue(printed[letter], out string[] glyph))
                {
                    continue;
                }

                for (int y = 0; y < 7; y++)
                {
                    for (int x = 0; x < 5; x++)
                    {
                        if (glyph[6 - y][x] != '#')
                        {
                            continue;
                        }

                        for (int py = 0; py < scale; py++)
                        {
                            for (int px = 0; px < scale; px++)
                            {
                                int pixelX = left + (letter * 6 + x) * scale + px;
                                int pixelY = bottom + y * scale + py;
                                if (pixelX >= 0 && pixelX < width && pixelY >= 0 && pixelY < height)
                                {
                                    pixels[pixelY * width + pixelX] = ink;
                                }
                            }
                        }
                    }
                }
            }

            Material material = MaterialKit.Decal(Texture(width, height, pixels));
            NameMaterials[name] = material;
            return material;
        }

        public static Material WetStreak(int seed, Color color)
        {
            if (StreakMaterials.TryGetValue(seed, out Material cached))
            {
                return cached;
            }

            const int side = 64;
            var pixels = new Color32[side * side];
            uint state = unchecked((uint)seed * 747796405u + 2891336453u);
            var spots = new Vector2[10];
            var radius = new float[10];
            for (int i = 0; i < spots.Length; i++)
            {
                spots[i] = new Vector2(Next01(ref state), Next01(ref state));
                radius[i] = Mathf.Lerp(0.10f, 0.17f, Next01(ref state));
            }

            for (int y = 0; y < side; y++)
            {
                for (int x = 0; x < side; x++)
                {
                    Vector2 at = new Vector2((x + 0.5f) / side, (y + 0.5f) / side);
                    float coverage = 0f;
                    for (int i = 0; i < spots.Length; i++)
                    {
                        float edge = Vector2.Distance(at, spots[i]) / radius[i];
                        coverage = Mathf.Max(coverage, Mathf.Clamp01((1f - edge) * 5f));
                    }

                    float alpha = coverage * 0.46f;
                    pixels[y * side + x] = new Color(color.r * alpha, color.g * alpha,
                        color.b * alpha, alpha);
                }
            }

            Material material = MaterialKit.Decal(Texture(side, side, pixels));
            StreakMaterials[seed] = material;
            return material;
        }

        private static float Next01(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x00ffffffu) / 16777216f;
        }

        public static Material CornerShade()
        {
            if (_cornerShade != null)
            {
                return _cornerShade;
            }

            const int side = 64;
            var pixels = new Color32[side * side];
            for (int y = 0; y < side; y++)
            {
                for (int x = 0; x < side; x++)
                {
                    float u = (x + 0.5f) / side;
                    float v = (y + 0.5f) / side;
                    float edge = Mathf.Min(u, 1f - u, v, 1f - v);
                    float alpha = Mathf.Pow(1f - Mathf.Clamp01(edge / 0.17f), 2f) * 0.10f;
                    pixels[y * side + x] = new Color(0f, 0f, 0f, alpha);
                }
            }

            _cornerShade = MaterialKit.Decal(Texture(side, side, pixels));
            return _cornerShade;
        }

        private static Texture2D Texture(int width, int height, Color32[] pixels)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
