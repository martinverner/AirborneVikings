// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>All geometry is made in code, so the mod needs no asset bundles.</summary>
    public class Shapes
    {
        private readonly List<Vector3> m_v = new List<Vector3>();
        private readonly List<Vector2> m_uv = new List<Vector2>();
        private readonly List<int> m_t = new List<int>();

        /// <summary>A solid of revolution. profile = (radius, position along the axis).</summary>
        public Shapes Lathe(Vector2[] profile, bool alongZ, Vector3 offset, int sides, bool inside)
        {
            // The inside lies slightly within the outside, so the two surfaces do not flicker into each other.
            float widest = 0f;
            foreach (Vector2 p in profile) widest = Mathf.Max(widest, p.x);
            float gap = Mathf.Max(0.02f, widest * 0.004f);
            for (int side = 0; side < (inside ? 2 : 1); side++)
            {
                int start = m_v.Count;
                for (int r = 0; r < profile.Length; r++)
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = s * Mathf.PI * 2f / sides;
                        float radius = side == 0 ? profile[r].x : Mathf.Max(0.005f, profile[r].x - gap);
                        float c = Mathf.Cos(a) * radius, d = Mathf.Sin(a) * radius;
                        m_v.Add(offset + (alongZ ? new Vector3(d, c, profile[r].y) : new Vector3(c, profile[r].y, d)));
                        m_uv.Add(new Vector2((float)s / sides, (float)r / (profile.Length - 1)));
                    }
                for (int r = 0; r < profile.Length - 1; r++)
                    for (int s = 0; s < sides; s++)
                    {
                        int a = start + r * (sides + 1) + s, b = a + sides + 1;
                        if (side == 0) { Tri(a, b, a + 1); Tri(a + 1, b, b + 1); }
                        else { Tri(a, a + 1, b); Tri(a + 1, b + 1, b); }
                    }
            }
            return this;
        }

        /// <summary>A closed cross-section swept through an arc (degrees). Used for the basket with an opening.</summary>
        public Shapes Arc(Vector2[] section, float fromDeg, float toDeg, int steps, float uRepeat)
        {
            int start = m_v.Count, n = section.Length;
            for (int k = 0; k < n; k++)
                for (int end = 0; end < 2; end++)
                {
                    Vector2 p = section[(k + end) % n];
                    for (int s = 0; s <= steps; s++)
                    {
                        float a = Mathf.Deg2Rad * (fromDeg + (toDeg - fromDeg) * s / steps);
                        m_v.Add(new Vector3(Mathf.Cos(a) * p.x, p.y, Mathf.Sin(a) * p.x));
                        m_uv.Add(new Vector2(uRepeat * s / steps, end));
                    }
                }
            for (int k = 0; k < n; k++)
                for (int s = 0; s < steps; s++)
                {
                    int a = start + k * 2 * (steps + 1) + s, b = a + steps + 1;
                    Tri(a, b, a + 1); Tri(a + 1, b, b + 1);
                }
            return this;
        }

        public Shapes Rope(Vector3 a, Vector3 b, float radius)
        {
            Vector3 dir = (b - a).normalized;
            Vector3 x = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 y = Vector3.Cross(dir, x);
            int start = m_v.Count;
            const int n = 6;
            for (int i = 0; i <= n; i++)
            {
                float w = i * Mathf.PI * 2f / n;
                Vector3 o = (x * Mathf.Cos(w) + y * Mathf.Sin(w)) * radius;
                m_v.Add(a + o); m_uv.Add(new Vector2((float)i / n, 0f));
                m_v.Add(b + o); m_uv.Add(new Vector2((float)i / n, (b - a).magnitude));
            }
            for (int i = 0; i < n; i++)
            {
                int k = start + i * 2;
                Tri(k, k + 2, k + 1); Tri(k + 1, k + 2, k + 3);
            }
            return this;
        }

        public Shapes Box(Vector3 center, Vector3 size, Quaternion rot)
        {
            Vector3[] n = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            foreach (Vector3 dir in n)
            {
                Vector3 u = Mathf.Abs(dir.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(dir, u);
                int k = m_v.Count;
                for (int i = 0; i < 4; i++)
                {
                    float su = i == 0 || i == 3 ? -1f : 1f, sw = i < 2 ? -1f : 1f;
                    m_v.Add(center + rot * Vector3.Scale((dir + u * su + w * sw) * 0.5f, size));
                    m_uv.Add(new Vector2(su * 0.5f + 0.5f, sw * 0.5f + 0.5f));
                }
                Tri(k, k + 1, k + 2); Tri(k, k + 2, k + 3);
            }
            return this;
        }

        /// <summary>
        /// One piece of timber for the Timber material. The grain follows the longest side at its true size, and every piece
        /// gets its own board of the texture, so no two next to each other look the same.
        /// </summary>
        public Shapes Plank(Vector3 center, Vector3 size, Quaternion rot)
        {
            int first = m_v.Count, axis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            uint h = WreckMap.Mix(11, m_planks++, Mathf.RoundToInt(center.x * 50f), Mathf.RoundToInt(center.z * 50f));
            float board = (h % 4u) * 0.25f + 0.002f, start = (h >> 4) % 64u / 64f;
            Box(center, size, rot);
            for (int f = 0; f < 6; f++)
            {
                int normal = f < 2 ? 1 : f < 4 ? 0 : 2; // the order of the sides in Box
                int along = normal == axis ? (axis + 1) % 3 : axis, across = 3 - normal - along;
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = Quaternion.Inverse(rot) * (m_v[first + f * 4 + i] - center);
                    float a = At(p, along) + At(size, along) * 0.5f, c = At(p, across) / Mathf.Max(0.3f, At(size, across)) + 0.5f;
                    m_uv[first + f * 4 + i] = new Vector2(board + c * 0.246f, start + a * 0.4f);
                }
            }
            return this;
        }

        private int m_planks;

        private static float At(Vector3 v, int axis) { return axis == 0 ? v.x : axis == 1 ? v.y : v.z; }

        /// <summary>A sheet of cloth through a grid of points, seen from both sides.</summary>
        public Shapes Sheet(Vector3[,] p)
        {
            int n = p.GetLength(0), m = p.GetLength(1);
            for (int side = 0; side < 2; side++)
            {
                int k = m_v.Count;
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < m; j++)
                    {
                        m_v.Add(p[i, j]);
                        m_uv.Add(new Vector2(i / (n - 1f), j / (m - 1f)));
                    }
                for (int i = 0; i < n - 1; i++)
                    for (int j = 0; j < m - 1; j++)
                    {
                        int a = k + i * m + j, b = a + 1, c = a + m, d = c + 1;
                        if (side == 0) { Tri(a, b, d); Tri(a, d, c); }
                        else { Tri(a, d, b); Tri(a, c, d); }
                    }
            }
            return this;
        }

        private void Tri(int a, int b, int c) { m_t.Add(a); m_t.Add(b); m_t.Add(c); }

        public GameObject Build(string name, Transform parent, Material mat)
        {
            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(m_v);
            mesh.SetUVs(0, m_uv);
            mesh.SetTriangles(m_t, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>
        /// A glowing shell just outside a balloon, with the same stripes as the cloth. The colours are in the model,
        /// strongest at the bottom by the lantern. It is off until SkyNight turns it on.
        /// </summary>
        public static GameObject Glow(string name, Transform parent, Vector2[] profile, Vector3 offset, int sides, int stripes, Color a, Color b)
        {
            if (SkyNight.Glow == null) return null;
            List<Vector3> v = new List<Vector3>();
            List<Color> colors = new List<Color>();
            List<int> t = new List<int>();
            float widest = 0f, low = profile[0].y, high = profile[profile.Length - 1].y;
            foreach (Vector2 p in profile) widest = Mathf.Max(widest, p.x);
            float gap = Mathf.Max(0.03f, widest * 0.008f);
            // Pushed out at right angles to the cloth, also at the top, where it lies flat. Otherwise the two surfaces flicker at a distance.
            Vector2[] shell = new Vector2[profile.Length];
            for (int i = 0; i < shell.Length; i++)
            {
                Vector2 before = profile[Mathf.Max(0, i - 1)], after = profile[Mathf.Min(shell.Length - 1, i + 1)];
                float dx = after.x - before.x, dy = after.y - before.y, length = Mathf.Max(0.0001f, Mathf.Sqrt(dx * dx + dy * dy));
                shell[i] = new Vector2(Mathf.Max(0.005f, profile[i].x + gap * dy / length), profile[i].y - gap * dx / length);
            }
            for (int s = 0; s < sides; s++)
                for (int r = 0; r < profile.Length - 1; r++)
                {
                    int k = v.Count;
                    Color stripe = (s * stripes / sides) % 2 == 0 ? a : b;
                    for (int i = 0; i < 4; i++)
                    {
                        Vector2 p = shell[r + i / 2];
                        float w = (s + i % 2) * Mathf.PI * 2f / sides, radius = p.x;
                        v.Add(offset + new Vector3(Mathf.Cos(w) * radius, p.y, Mathf.Sin(w) * radius));
                        // Colours in the model must be linear, or they burn out to white in the dark
                        float up = Mathf.Clamp01((p.y - low) / Mathf.Max(0.01f, high - low)), shine = 0.42f * (1f - 0.68f * up);
                        colors.Add(new Color(Mathf.Pow(stripe.r, 2.2f) * shine, Mathf.Pow(stripe.g, 2.2f) * shine, Mathf.Pow(stripe.b, 2.2f) * shine, 1f));
                    }
                    t.Add(k); t.Add(k + 2); t.Add(k + 1); t.Add(k + 1); t.Add(k + 2); t.Add(k + 3);
                }
            GameObject go = Lit(name, parent, v, colors, t);
            go.SetActive(false);
            return go;
        }

        /// <summary>A vertical beam of light from two crossed planes that fade out upwards.</summary>
        public static GameObject Beam(Transform parent, Vector3 foot, float width, float height)
        {
            if (SkyNight.Glow == null) return null;
            List<Vector3> v = new List<Vector3>();
            List<Color> colors = new List<Color>();
            List<int> t = new List<int>();
            for (int k = 0; k < 2; k++)
            {
                Vector3 side = (k == 0 ? Vector3.right : Vector3.forward) * width * 0.5f;
                int n = v.Count;
                foreach (float y in new[] { 0f, height })
                    foreach (int s in new[] { -1, 1 })
                    {
                        v.Add(foot + side * s + Vector3.up * y);
                        colors.Add(new Color(1f, 1f, 1f, y > 0f ? 0f : 1f));
                    }
                t.Add(n); t.Add(n + 2); t.Add(n + 1); t.Add(n + 1); t.Add(n + 2); t.Add(n + 3);
            }
            return Lit("ls_beam", parent, v, colors, t);
        }

        private static GameObject Lit(string name, Transform parent, List<Vector3> v, List<Color> colors, List<int> t)
        {
            Mesh mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetColors(colors);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = SkyNight.Glow;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        /// <summary>Copies a material from the hull, so the cloth gets the same light, rain and fog as the rest of the game.</summary>
        public static Material Cloth(Material source, Color a, Color b, int stripes, bool rings, int size = 256)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float band = (rings ? y : x) * stripes / (float)size;
                    Color c = (int)band % 2 == 0 ? a : b;
                    float seam = Mathf.Abs(band - Mathf.Round(band)) < 0.04f ? 0.65f : 1f;
                    float weave = 0.9f + 0.1f * Mathf.PerlinNoise(x * 0.35f, y * 0.35f);
                    c *= seam * weave;
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            return Skin(source, tex, px);
        }

        /// <summary>Woven wicker for the basket.</summary>
        public static Material Wicker(Material source)
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int cx = x / 16, cy = y / 8;
                    float across = (y % 8) / 7f * 2f - 1f;
                    float along = (x % 16) / 15f * 2f - 1f;
                    float over = (cx + cy) % 2 == 0 ? 1f : 0.72f;
                    float shade = over * (1f - 0.45f * across * across) * (1f - 0.25f * along * along);
                    Color c = new Color(0.66f, 0.47f, 0.27f) * shade;
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            return Skin(source, tex, px);
        }

        /// <summary>Planks with grain along v. The hull's own texture is an atlas and cannot be used on new shapes.</summary>
        public static Material Planks(Material source)
        {
            const int size = 256, plank = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int n = x / plank, edge = Mathf.Min(x % plank, plank - 1 - x % plank);
                    float tone = 0.82f + 0.09f * ((n * 7 + 3) % 4) / 1.5f;
                    float grain = 0.75f + 0.35f * Mathf.PerlinNoise(x * 0.22f + n * 17f, y * 0.018f + n * 5f);
                    float seam = edge < 2 ? 0.4f : 1f;
                    Color c = new Color(0.42f, 0.29f, 0.18f) * (tone * grain * seam);
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            return Skin(source, tex, px);
        }

        /// <summary>Four weathered boards side by side with the grain along v. Made for Plank. It repeats without a seam.</summary>
        public static Material Timber(Material source, Color tint)
        {
            const int size = 256, board = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int n = x / board;
                    float u = x % board, edge = Mathf.Min(u, board - 1 - u), v = y < size / 2 ? y : size - 1 - y, bend = 0f, knot = 1f;
                    // The grain runs around a knot
                    for (int k = 0; k < 1; k++)
                    {
                        float ku = 14f + (n * 23 + k * 31) % 38, kv = 18f + (n * 37 + k * 61) % 96, du = u - ku, dv = (v - kv) * 0.55f, d = Mathf.Sqrt(du * du + dv * dv);
                        bend += du / Mathf.Max(1f, d) * 7f * Mathf.Exp(-d * d / 90f);
                        if (d < 3.4f) knot = 0.48f + 0.1f * d;
                    }
                    float g = u - bend + 5f * Mathf.PerlinNoise(n * 9f + 3f, v * 0.03f);
                    float broad = Mathf.PerlinNoise(g * 0.11f + n * 31f, v * 0.012f + n * 7f), fine = Mathf.PerlinNoise(g * 0.55f + n * 13f, v * 0.03f + n * 3f);
                    float crack = Mathf.PerlinNoise(g * 0.42f + n * 19f + 50f, v * 0.022f + 20f) > 0.76f ? 0.62f : 1f;
                    float tone = 0.86f + 0.09f * ((n * 7 + 3) % 4);
                    Color c = Color.Lerp(new Color(0.37f, 0.25f, 0.15f), new Color(0.60f, 0.45f, 0.30f), broad * 0.55f + fine * 0.45f);
                    // Weather has turned some of it grey
                    c = Color.Lerp(c, new Color(0.47f, 0.43f, 0.38f), 0.45f * Mathf.PerlinNoise(x * 0.03f + 70f, v * 0.04f + 9f));
                    c = new Color(c.r * tint.r, c.g * tint.g, c.b * tint.b) * (tone * crack * knot * (edge < 2f ? 0.5f : edge < 4f ? 0.8f : 1f));
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            return Skin(source, tex, px);
        }

        /// <summary>Dark hammered wrought iron for the turbine.</summary>
        public static Material Iron(Material source)
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Color c = new Color(0.27f, 0.25f, 0.24f) * (0.7f + 0.5f * Mathf.PerlinNoise(x * 0.17f, y * 0.17f));
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            Material m = Skin(source, tex, px);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.5f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.35f);
            return m;
        }

        /// <summary>Bricked stones in bond, for the plinths under the fires.</summary>
        public static Material Stone(Material source)
        {
            const int size = 256, rows = 9, cols = 10;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float v = y * rows / (float)size;
                    int row = (int)v;
                    float u = x * cols / (float)size + (row % 2) * 0.5f;
                    int col = (int)u % cols;
                    float edge = Mathf.Min(Mathf.Min(u % 1f, 1f - u % 1f), Mathf.Min(v % 1f, 1f - v % 1f));
                    float tone = 0.75f + 0.3f * ((row * 5 + col * 3) % 7) / 6f;
                    float rough = 0.8f + 0.35f * Mathf.PerlinNoise(x * 0.13f, y * 0.13f);
                    Color c = new Color(0.45f, 0.43f, 0.40f) * (tone * rough * (edge < 0.07f ? 0.45f : 1f));
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            return Skin(source, tex, px);
        }

        /// <summary>Dark soil.</summary>
        public static Material Earth(Material source)
        {
            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float grain = 0.55f + 0.45f * Mathf.PerlinNoise(x * 0.31f, y * 0.31f) * (0.7f + 0.3f * Mathf.PerlinNoise(x * 0.9f + 9f, y * 0.9f));
                    Color c = new Color(0.27f, 0.18f, 0.11f) * grain;
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            return Skin(source, tex, px);
        }

        /// <summary>Twisted hemp rope.</summary>
        public static Material Hemp(Material source)
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float twist = 0.7f + 0.3f * Mathf.Abs(((x + y) % 8) / 4f - 1f);
                    Color c = new Color(0.50f, 0.40f, 0.26f) * twist;
                    c.a = 1f;
                    px[y * size + x] = c;
                }
            return Skin(source, tex, px);
        }

        /// <summary>Lays the texture flat from above, so the floor gets straight planks.</summary>
        public Shapes FlatUv(float perMeter)
        {
            for (int i = 0; i < m_v.Count; i++) m_uv[i] = new Vector2(m_v[i].x * perMeter, m_v[i].z * perMeter);
            return this;
        }

        private static Material Skin(Material source, Texture2D tex, Color[] px)
        {
            tex.SetPixels(px);
            tex.Apply(true);
            Material m = new Material(source);
            m.SetTexture("_MainTex", tex);
            m.mainTextureScale = Vector2.one;
            m.mainTextureOffset = Vector2.zero;
            foreach (string slot in new[] { "_BumpMap", "_MetallicGlossMap", "_EmissionMap" })
                if (m.HasProperty(slot)) m.SetTexture(slot, null);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.1f);
            return Steady(m);
        }

        /// <summary>
        /// The game's building material ripples and changes colour depending on where in the world it is. That looks good on a wall,
        /// but on something that moves it flickers, and the cloth bulges out through the glow. So it is turned off.
        /// </summary>
        public static Material Steady(Material m)
        {
            foreach (string slot in new[] { "_RippleDistance", "_ValueNoise", "_ValueNoiseVertex" })
                if (m.HasProperty(slot)) m.SetFloat(slot, 0f);
            return Snowless(m);
        }

        public static Material Snowless(Material m)
        {
            // The material puts snow on everything that faces up when it is high enough, and this is on by default.
            // In the game's building material the switch is an integer, in the sails it is a float.
            if (m.HasInteger("_AddSnow")) m.SetInteger("_AddSnow", 0);
            if (m.HasFloat("_AddSnow")) m.SetFloat("_AddSnow", 0f);
            return m;
        }
    }
}
