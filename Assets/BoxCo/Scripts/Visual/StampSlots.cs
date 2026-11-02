using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// The drawings on the stamp's drum, and the materials that print them.
    ///
    /// One set for the whole game, held here rather than on the stamp, because a print lives on a box
    /// long after the stamp has been put back - and because every machine has to draw slot 2 the same
    /// way, or two players would be looking at different marks on the same cardboard.
    ///
    /// Slots keep their history. §02.1 says redrawing a slot must not change prints already made, so a
    /// slot is a list of drawings rather than one, and a print names the revision it came from. The
    /// drawings start as plain shapes and are meant to be replaced by the player's own in the editor;
    /// what a symbol means is never the game's business, and these are only ink.
    /// </summary>
    public static class StampSlots
    {
        /// <summary>Side of a drawing, in pixels. Small on purpose - it is a rubber stamp.</summary>
        public const int Resolution = 32;
        public const int MaxSlots = 12;

        private static readonly List<List<Material>> Revisions = new List<List<Material>>();
        private static readonly List<List<Material>> WetRevisions = new List<List<Material>>();
        private static readonly List<List<Texture2D>> Drawings = new List<List<Texture2D>>();
        private static Material _smudge;
        private static Material _wetSmudge;
        private static Color _ink = Color.black;

        /// <summary>How many drawings the drum carries.</summary>
        public static int Count => Revisions.Count;

        public static int DrawingVersion { get; private set; }

        /// <summary>The ink prints are made in, so the editor can draw in exactly what will be printed.</summary>
        public static Color Ink => _ink;

        /// <summary>A new connection replays the host's history, never a previous session's static cache.</summary>
        public static void Reset(int slots)
        {
            var textures = new HashSet<Texture>();
            foreach (List<Material> list in Revisions)
            {
                foreach (Material material in list)
                {
                    textures.Add(material.mainTexture);
                    Object.Destroy(material);
                }
            }
            foreach (List<Material> list in WetRevisions)
            {
                foreach (Material material in list)
                {
                    textures.Add(material.mainTexture);
                    Object.Destroy(material);
                }
            }
            foreach (Material material in new[] { _smudge, _wetSmudge })
            {
                if (material != null)
                {
                    textures.Add(material.mainTexture);
                    Object.Destroy(material);
                }
            }
            foreach (Texture texture in textures)
            {
                if (texture != null)
                {
                    Object.Destroy(texture);
                }
            }
            Revisions.Clear();
            WetRevisions.Clear();
            Drawings.Clear();
            Ensure(slots, Color.black);
        }

        /// <summary>
        /// Builds the set once. Safe to call repeatedly; the second call is free unless the count has
        /// changed, which happens when a new depot asks for a different drum.
        /// </summary>
        public static void Ensure(int slots, Color ink)
        {
            ink = Color.black;
            slots = Mathf.Clamp(slots, 1, MaxSlots);
            if (Count == slots && _ink == ink)
            {
                return;
            }

            _ink = ink;
            Revisions.Clear();
            WetRevisions.Clear();
            Drawings.Clear();
            _smudge = null;
            _wetSmudge = null;
            DrawingVersion++;

            for (int i = 0; i < slots; i++)
            {
                Texture2D texture = Draw(DefaultGlyph(i), ink, i);
                Drawings.Add(new List<Texture2D> { texture });
                Revisions.Add(new List<Material> { MaterialKit.Decal(texture) });
                WetRevisions.Add(new List<Material> { MaterialKit.Decal(Blur(texture)) });
            }
        }

        /// <summary>The newest revision of a slot: what the stamp would print right now.</summary>
        public static byte LatestRevision(int slot) =>
            slot >= 0 && slot < Count ? (byte)(Revisions[slot].Count - 1) : (byte)0;

        public static Texture2D TextureOf(int slot, int revision) =>
            slot >= 0 && slot < Count && revision >= 0 && revision < Drawings[slot].Count
                ? Drawings[slot][revision]
                : null;

        /// <summary>
        /// The material for one print. A revision nobody has - a machine that joined before the
        /// drawing arrived - falls back to the newest, which is wrong but visible, and corrects itself
        /// as soon as the drawing does.
        /// </summary>
        public static Material MaterialOf(int slot, int revision)
        {
            if (slot < 0 || slot >= Count)
            {
                return null;
            }

            List<Material> list = Revisions[slot];
            return list[Mathf.Clamp(revision, 0, list.Count - 1)];
        }


        public static Material WetMaterialOf(int slot, int revision)
        {
            if (slot < 0 || slot >= WetRevisions.Count)
            {
                return null;
            }

            List<Material> list = WetRevisions[slot];
            return list[Mathf.Clamp(revision, 0, list.Count - 1)];
        }

        /// <summary>How many bytes one drawing takes on the wire: one bit per pixel.</summary>
        public const int MaskBytes = Resolution * Resolution / 8;

        /// <summary>Reliable history replay is idempotent, so a repeated revision cannot shift all later IDs.</summary>
        public static void LoadRevision(byte slot, byte revision, byte[] mask)
        {
            if (slot >= Count || revision == 0 || revision <= LatestRevision(slot))
            {
                return;
            }
            if (revision != Drawings[slot].Count || mask == null || mask.Length != MaskBytes)
            {
                Debug.LogError("[BOXCO] Stamp drawing history arrived with a missing revision or an invalid mask.");
                return;
            }
            LoadMask(slot, mask);
        }

        /// <summary>
        /// Adds a drawing sent as a bit mask - the form it travels in, because a stamp is one colour
        /// and a thousand booleans is a hundred and twenty-eight bytes.
        /// </summary>
        public static byte LoadMask(int slot, byte[] mask)
        {
            if (mask == null || mask.Length != MaskBytes)
            {
                return LatestRevision(slot);
            }

            var pixels = new Color32[Resolution * Resolution];
            for (int i = 0; i < pixels.Length; i++)
            {
                bool on = (mask[i >> 3] & (1 << (i & 7))) != 0;
                pixels[i] = on ? Premultiplied(_ink, 1f) : new Color32(0, 0, 0, 0);
            }

            return Add(slot, pixels);
        }

        /// <summary>The bits of a drawing that is being sent, packed the same way.</summary>
        public static byte[] PackMask(bool[] on)
        {
            var mask = new byte[MaskBytes];
            if (on == null || on.Length != Resolution * Resolution)
            {
                return mask;
            }

            for (int i = 0; i < on.Length; i++)
            {
                if (on[i])
                {
                    mask[i >> 3] |= (byte)(1 << (i & 7));
                }
            }

            return mask;
        }

        /// <summary>The newest drawing of a slot as bits, for the editor to open with.</summary>
        public static bool[] UnpackLatest(int slot)
        {
            var on = new bool[Resolution * Resolution];
            Texture2D texture = TextureOf(slot, LatestRevision(slot));
            if (texture == null)
            {
                return on;
            }

            Color32[] pixels = texture.GetPixels32();
            for (int i = 0; i < on.Length && i < pixels.Length; i++)
            {
                on[i] = pixels[i].a > 8;
            }

            return on;
        }

        /// <summary>Adds the player's own drawing as a new revision, leaving old prints as they were.</summary>
        public static byte Add(int slot, Color32[] pixels)
        {
            if (slot < 0 || slot >= Count || pixels == null || pixels.Length != Resolution * Resolution
                || Revisions[slot].Count > byte.MaxValue)
            {
                return LatestRevision(slot);
            }

            Texture2D texture = FromPixels(Roughen(pixels, slot));
            Drawings[slot].Add(texture);
            Revisions[slot].Add(MaterialKit.Decal(texture));
            WetRevisions[slot].Add(MaterialKit.Decal(Blur(texture)));
            DrawingVersion++;
            return (byte)(Revisions[slot].Count - 1);
        }

        private static Texture2D Blur(Texture2D original)
        {
            Color32[] source = original.GetPixels32();
            var pixels = new Color32[source.Length];
            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    float sum = 0f;
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int px = Mathf.Clamp(x + dx, 0, Resolution - 1);
                            int py = Mathf.Clamp(y + dy, 0, Resolution - 1);
                            sum += source[py * Resolution + px].a / 255f;
                        }
                    }

                    float alpha = Mathf.Clamp01(sum / 25f * 1.7f);
                    pixels[y * Resolution + x] = Premultiplied(Color.black, alpha);
                }
            }

            Texture2D blurred = FromPixels(pixels);
            blurred.filterMode = FilterMode.Bilinear;
            return blurred;
        }

        /// <summary>What a rubbed-off print leaves; the wet tint needs a lighter stain to remain legible.</summary>
        public static Material Smudge(VisualTheme theme, bool wet)
        {
            Material cached = wet ? _wetSmudge : _smudge;
            if (cached != null)
            {
                return cached;
            }

            var pixels = new Color32[Resolution * Resolution];
            var rng = new System.Random(4242);

            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    float dx = (x - Resolution * 0.5f) / (Resolution * 0.5f);
                    float dy = (y - Resolution * 0.5f) / (Resolution * 0.5f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy) + (float)rng.NextDouble() * 0.25f;
                    float a = Mathf.Clamp01(1f - r) * theme.smudgeOpacity;
                    pixels[y * Resolution + x] = Premultiplied(wet ? theme.smudgeWetColor : theme.smudgeColor, a);
                }
            }

            Material material = MaterialKit.Decal(FromPixels(pixels));
            if (wet)
            {
                _wetSmudge = material;
            }
            else
            {
                _smudge = material;
            }

            return material;
        }

        /// <summary>
        /// The shapes a fresh drum comes with: a ring, a cross, a triangle, a bar, and so on. They
        /// exist so the stamp is usable before anybody has drawn anything, and they mean nothing.
        /// </summary>
        private static bool[,] DefaultGlyph(int slot)
        {
            var mask = new bool[Resolution, Resolution];
            float half = Resolution * 0.5f;

            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);

                    mask[x, y] = (slot % 6) switch
                    {
                        0 => r > 0.55f && r < 0.85f,
                        1 => (Mathf.Abs(dx) < 0.18f || Mathf.Abs(dy) < 0.18f) && r < 0.85f,
                        2 => dy < 0.7f && dy > -0.6f && Mathf.Abs(dx) < (0.7f - dy) * 0.55f,
                        3 => Mathf.Abs(dx) < 0.7f && Mathf.Abs(dy) < 0.24f,
                        4 => Mathf.Abs(Mathf.Abs(dx) - Mathf.Abs(dy)) < 0.2f && r < 0.85f,
                        _ => r < 0.52f
                    };
                }
            }

            return mask;
        }

        private static Texture2D Draw(bool[,] mask, Color ink, int seed)
        {
            var pixels = new Color32[Resolution * Resolution];
            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    pixels[y * Resolution + x] = mask[x, y]
                        ? Premultiplied(ink, 1f)
                        : new Color32(0, 0, 0, 0);
                }
            }

            return FromPixels(Roughen(pixels, seed));
        }

        private static Color32[] Roughen(Color32[] source, int seed)
        {
            var pixels = new Color32[source.Length];
            for (int y = 0; y < Resolution; y++)
            {
                for (int x = 0; x < Resolution; x++)
                {
                    int at = y * Resolution + x;
                    if (source[at].a <= 8)
                    {
                        continue;
                    }

                    int hash = unchecked((x * 73856093) ^ (y * 19349663) ^ (seed * 83492791));
                    bool edge = x == 0 || x == Resolution - 1 || y == 0 || y == Resolution - 1
                        || source[at - 1].a <= 8 || source[at + 1].a <= 8
                        || source[at - Resolution].a <= 8 || source[at + Resolution].a <= 8;
                    if ((edge && (hash & 15) == 0) || (hash & 127) == 1)
                    {
                        continue;
                    }

                    pixels[at] = Premultiplied(Color.black, source[at].a / 255f);
                }
            }

            return pixels;
        }

        /// <summary>
        /// The ghost material blends premultiplied, so the colour has to arrive already multiplied by
        /// its own alpha. Straight alpha through that material comes out glowing.
        /// </summary>
        private static Color32 Premultiplied(Color colour, float alpha) =>
            new Color(colour.r * alpha, colour.g * alpha, colour.b * alpha, alpha);

        private static Texture2D FromPixels(Color32[] pixels)
        {
            var texture = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false)
            {
                // Hard pixels: a stamp is ink on cardboard, and smoothing it turns a mark into a
                // smear. It also matches the faceted look everything else in the depot has.
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }
    }
}
