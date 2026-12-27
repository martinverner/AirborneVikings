// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>Al geometri laves i kode, så modden ikke har brug for asset bundles.</summary>
    public class Shapes
    {
        private readonly List<Vector3> m_v = new List<Vector3>();
        private readonly List<Vector2> m_uv = new List<Vector2>();
        private readonly List<int> m_t = new List<int>();

        /// <summary>Omdrejningslegeme. profile = (radius, position langs aksen).</summary>
        public Shapes Lathe(Vector2[] profile, bool alongZ, Vector3 offset, int sides, bool inside)
        {
            // Indersiden ligger en anelse inden for ydersiden, så de to flader ikke flimrer i hinanden.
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

        /// <summary>Lukket tværsnit ført rundt i en bue (grader). Bruges til kurven med åbning.</summary>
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
        /// Lysende skal lige uden på en ballon, med samme striber som dugen. Farverne ligger i modellen,
        /// kraftigst nederst ved lygten. Den er slukket, til SkyNight tænder den.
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
            // Skubbes ud vinkelret på dugen, også i toppen, hvor den ligger fladt. Ellers flimrer de to flader på afstand.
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
                        // Farver i modellen skal være lineære, ellers brænder de ud til hvidt i mørket
                        float up = Mathf.Clamp01((p.y - low) / Mathf.Max(0.01f, high - low)), shine = 0.42f * (1f - 0.68f * up);
                        colors.Add(new Color(Mathf.Pow(stripe.r, 2.2f) * shine, Mathf.Pow(stripe.g, 2.2f) * shine, Mathf.Pow(stripe.b, 2.2f) * shine, 1f));
                    }
                    t.Add(k); t.Add(k + 2); t.Add(k + 1); t.Add(k + 1); t.Add(k + 2); t.Add(k + 3);
                }
            GameObject go = Lit(name, parent, v, colors, t);
            go.SetActive(false);
            return go;
        }

        /// <summary>Lodret lysstråle af to krydsede flader, der toner ud opad.</summary>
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

        /// <summary>Kopierer et materiale fra skroget, så dugen får samme lys, regn og tåge som resten af spillet.</summary>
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

        /// <summary>Flettet pil til kurven.</summary>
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

        /// <summary>Planker med årer langs v. Skrogets egen tekstur er et atlas og kan ikke bruges på nye former.</summary>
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

        /// <summary>Mørkt, hamret smedejern til turbinen.</summary>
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

        /// <summary>Murede sten i forbandt, til soklerne under bålene.</summary>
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

        /// <summary>Mørk muldjord.</summary>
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

        /// <summary>Snoet hampereb.</summary>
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

        /// <summary>Lægger teksturen fladt ovenfra, så gulvet får lige planker.</summary>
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
        /// Spillets byggemateriale bølger og skifter farve efter, hvor i verden det er. Det ser fint ud på en væg,
        /// men på noget, der bevæger sig, flimrer det, og dugen buler ud gennem lyset. Så det slås fra.
        /// </summary>
        public static Material Steady(Material m)
        {
            foreach (string slot in new[] { "_RippleDistance", "_ValueNoise", "_ValueNoiseVertex" })
                if (m.HasProperty(slot)) m.SetFloat(slot, 0f);
            return Snowless(m);
        }

        public static Material Snowless(Material m)
        {
            // Materialet lægger sne på alt, der vender opad, når det er højt nok oppe, og det er slået til fra start.
            // I spillets byggemateriale er knappen et heltal, i sejlenes er den et kommatal.
            if (m.HasInteger("_AddSnow")) m.SetInteger("_AddSnow", 0);
            if (m.HasFloat("_AddSnow")) m.SetFloat("_AddSnow", 0f);
            return m;
        }
    }
}
