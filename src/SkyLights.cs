// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>Lygterne i en dels balloner. Selve skæret styres samlet af SkyNight.</summary>
    public class SkyLantern : MonoBehaviour
    {
        public static readonly List<SkyLantern> All = new List<SkyLantern>();
        public List<Light> m_lights = new List<Light>();
        public List<GameObject> m_glow = new List<GameObject>();
        public List<GameObject> m_core = new List<GameObject>(); // flammen inde i lygten
        public float m_near;
        private readonly List<float> m_strength = new List<float>();
        private bool m_lit, m_close;
        private float m_level, m_far = 999f, m_seed;
        private bool m_flaming;
        private List<Renderer> m_skins;
        private MaterialPropertyBlock m_block;
        private static readonly int s_color = Shader.PropertyToID("_Color");

        /// <summary>Er lyset tændt eller på vej op?</summary>
        public bool Lit { get { return m_lit; } }

        private void Awake()
        {
            foreach (Light light in m_lights) m_strength.Add(light != null ? light.intensity : 0f);
            Vector3 p = transform.position; // hver lygte får sin egen takt
            m_seed = (p.x * 1.37f + p.z * 2.11f + p.y * 0.73f) % 100f;
        }

        /// <summary>
        /// Flammens styrke omkring 1. Tre bølger, der aldrig falder i takt, så den blafrer uroligt som et bål.
        /// Langsomt og svagt, så det føles levende uden at trække øjnene til sig.
        /// </summary>
        public static float Flame(float time, float seed, float amount)
        {
            float slow = Mathf.Sin(time * 0.7f + seed), wave = 0.45f * Mathf.Sin(time * 1.9f + seed * 1.7f + slow) + 0.35f * Mathf.Sin(time * 3.3f + seed * 2.9f)
                + 0.2f * Mathf.Sin(time * 5.3f + seed * 4.1f);
            return 1f + amount * 0.2f * wave * (0.75f + 0.25f * slow);
        }

        private void OnEnable() { All.Add(this); m_level = 0f; Show(SkyNight.Night > 0.01f); Shine(false); Apply(1f); }
        private void OnDisable() { All.Remove(this); }

        public void Show(bool on)
        {
            foreach (GameObject go in m_glow) if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        public void Shine(bool on)
        {
            m_lit = on;
        }

        /// <summary>Lyset toner op og ned, så det ikke blinker, når man går forbi.</summary>
        public void Fade(float step)
        {
            float want = m_lit ? 1f : 0f;
            // På afstand brænder den roligt, ellers ligner det flimren
            float amount = Settings.LanternFlicker.Value * Mathf.Clamp01((60f - m_far) / 25f);
            bool flaming = SkyNight.Night > 0.01f && amount > 0.01f;
            float flame = flaming ? Flame(Time.time, m_seed, amount) : 1f;
            if (m_level != want || m_level > 0f && (flaming || m_flaming))
            {
                m_level = Mathf.MoveTowards(m_level, want, step);
                Apply(flame);
            }
            if (flaming || m_flaming) Paint(flaming, flame);
            m_flaming = flaming;
        }

        /// <summary>Flammen i lygten følger lyset. Dugen lyser roligt.</summary>
        private void Paint(bool on, float flame)
        {
            if (m_skins == null)
            {
                m_skins = new List<Renderer>();
                foreach (GameObject go in m_core) if (go != null) m_skins.Add(go.GetComponent<MeshRenderer>());
            }
            if (m_block == null) m_block = new MaterialPropertyBlock();
            if (on)
            {
                Color c = SkyNight.Glow.color;
                c.r *= flame; c.g *= flame * flame; c.b *= flame * flame; // svagere flamme er rødere
                m_block.SetColor(s_color, c);
            }
            foreach (Renderer r in m_skins) if (r != null) r.SetPropertyBlock(on ? m_block : null);
        }

        private void Apply(float flame)
        {
            for (int i = 0; i < m_lights.Count && i < m_strength.Count; i++)
            {
                if (m_lights[i] == null) continue;
                m_lights[i].enabled = m_level > 0f;
                m_lights[i].intensity = m_strength[i] * m_level * flame;
            }
        }

        /// <summary>Langt væk er flammen mindre end en prik på skærmen og ville blinke. Så er det kun dugen, der lyser.</summary>
        public void Core(bool night, float distance)
        {
            m_far = distance;
            m_close = distance < (m_close ? 50f : 42f);
            bool on = night && m_close;
            foreach (GameObject go in m_core) if (go != null && go.activeSelf != on) go.SetActive(on);
        }
    }

    /// <summary>
    /// Tænder ballonerne over dækket, når det bliver mørkt. Skæret er lys maling på selve dugen og koster næsten intet.
    /// Rigtige lyskilder er dyre, så kun de nærmeste er tændt ad gangen.
    /// </summary>
    public class SkyNight : MonoBehaviour
    {
        private const int MostLights = 10;
        public static float Night;
        private static Material s_glow;
        private readonly List<SkyLantern> m_order = new List<SkyLantern>();
        private float m_timer;
        private bool m_shown;

        /// <summary>Lysende maling med farver i selve modellen. null, hvis spillet ikke har den.</summary>
        public static Material Glow
        {
            get
            {
                if (s_glow == null)
                {
                    // Den første kan trække lyset en anelse frem foran dugen, så de to flader aldrig slås om pladsen
                    Shader shader = Shader.Find("Hidden/Internal-Colored");
                    if (shader != null)
                    {
                        s_glow = new Material(shader);
                        s_glow.SetFloat("_SrcBlend", 5f);  // alfa
                        s_glow.SetFloat("_DstBlend", 10f); // en minus alfa
                        s_glow.SetFloat("_ZWrite", 0f);
                        s_glow.SetFloat("_ZTest", 4f);     // skjules af det, der står foran
                        s_glow.SetFloat("_Cull", 0f);
                        s_glow.SetFloat("_ZBias", -1f);
                    }
                    else if ((shader = Shader.Find("Sprites/Default")) != null) s_glow = new Material(shader);
                    if (s_glow != null) s_glow.color = new Color(1f, 1f, 1f, 0f);
                }
                return s_glow;
            }
        }

        /// <summary>0 om dagen, 1 om natten, blødt i skumringen. 0,5 er middag.</summary>
        public static float Darkness(float day)
        {
            float fromNoon = Mathf.Abs(day - 0.5f);
            return Mathf.Clamp01((fromNoon - 0.24f) / 0.04f);
        }

        private void Update()
        {
            if (EnvMan.instance == null) return;
            float want = Settings.Lanterns.Value ? Darkness(EnvMan.instance.GetDayFraction()) : 0f;
            Night = Mathf.MoveTowards(Night, want, Time.deltaTime * 0.3f);
            if (Glow != null)
            {
                Color c = Glow.color;
                c.r = c.g = c.b = Settings.LanternStrength.Value;
                c.a = Night;
                Glow.color = c;
            }
            foreach (SkyLantern l in SkyLantern.All) l.Fade(Time.deltaTime * 1.5f);
            m_timer += Time.deltaTime;
            if (m_timer < 0.5f) return;
            m_timer = 0f;
            bool on = Night > 0.01f;
            if (on != m_shown) { m_shown = on; foreach (SkyLantern l in SkyLantern.All) l.Show(on); }

            Camera camera = Utils.GetMainCamera();
            if (camera == null) return;
            Vector3 eye = camera.transform.position;
            m_order.Clear();
            foreach (SkyLantern l in SkyLantern.All)
            {
                l.Core(on, Vector3.Distance(l.transform.position, eye));
                // Spillet fjerner lyset fra den model, man holder, før den sættes
                if (l.m_lights.Count == 0 || l.m_lights[0] == null) continue;
                l.m_near = Vector3.Distance(l.transform.position, eye) - l.m_lights[0].range; // store lygter går forud
                if (l.Lit) l.m_near -= 10f; // den, der er tændt, bliver ved lidt endnu, så to lygter ikke skiftes
                m_order.Add(l);
            }
            m_order.Sort((a, b) => a.m_near.CompareTo(b.m_near));
            int used = 0;
            foreach (SkyLantern l in m_order)
            {
                bool shine = on && used + l.m_lights.Count <= MostLights && l.m_near < 60f;
                if (shine) used += l.m_lights.Count;
                l.Shine(shine);
            }
        }
    }

    /// <summary>
    /// Indflyvningslys ved en vugge. Gult løbelys og lysstråler, når et bemandet luftskib nærmer sig,
    /// grønt når vuggen har fat, og så kan man slippe roret. Imens ses rebene, der trækker skibet ind.
    /// </summary>
    public class CradleLights : MonoBehaviour
    {
        private const float Sight = 150f;
        public List<MeshRenderer> m_lamps = new List<MeshRenderer>();
        public List<MeshRenderer> m_beams = new List<MeshRenderer>();
        public LineRenderer[] m_lines;
        public Vector3[] m_hooks;

        private static Material s_dark, s_amber, s_green, s_amberBeam, s_greenBeam;
        private SkyDock m_dock;
        private float m_timer, m_step;
        private int m_state; // 0 slukket, 1 gul, 2 grøn
        private Aircraft m_guest;

        private void Start()
        {
            m_dock = GetComponent<SkyDock>();
            if (s_dark == null && SkyNight.Glow != null)
            {
                s_dark = Paint(0.16f, 0.13f, 0.09f, 1f);
                s_amber = Paint(1f, 0.62f, 0.12f, 1f);
                s_green = Paint(0.25f, 1f, 0.35f, 1f);
                s_amberBeam = Paint(1f, 0.62f, 0.12f, 0.35f);
                s_greenBeam = Paint(0.25f, 1f, 0.35f, 0.4f);
            }
            Apply();
        }

        private static Material Paint(float r, float g, float b, float a) { return new Material(SkyNight.Glow) { color = new Color(r, g, b, a) }; }

        private void Update()
        {
            if (s_dark == null || m_dock == null) return;
            m_timer += Time.deltaTime;
            if (m_timer > 0.3f)
            {
                m_timer = 0f;
                int state = 0;
                m_guest = m_dock.Guest();
                Vector3 berth = m_dock.Berth(true);
                if (m_guest != null) state = m_guest.Crewed ? 2 : 0;
                else foreach (Aircraft craft in SafeLogout.Crafts)
                    if (craft.m_airship && !craft.Moored && craft.Crewed && Vector3.Distance(craft.transform.position, berth) < Sight) { state = 1; break; }
                if (state != m_state) { m_state = state; Apply(); }
            }
            if (m_state == 1)
            {
                // Lyset løber ind mod vuggen, hurtigere når skibet er tæt på
                m_step += Time.deltaTime * 6f;
                int lit = (int)m_step % (m_lamps.Count / 2 + 2);
                for (int i = 0; i < m_lamps.Count; i++) m_lamps[i].sharedMaterial = i / 2 == lit ? s_amber : s_dark;
            }
            bool pull = m_guest != null && Vector3.Distance(m_guest.transform.position, m_dock.Berth(true)) > 0.6f;
            for (int i = 0; i < m_lines.Length; i++)
            {
                m_lines[i].enabled = pull;
                if (!pull) continue;
                Vector3 a = transform.TransformPoint(m_hooks[i]);
                // Rebet går til det nærmeste hjørne af skibet, så de aldrig krydser
                Vector3 local = m_guest.transform.InverseTransformPoint(a);
                Vector3 b = m_guest.transform.TransformPoint(new Vector3(Mathf.Sign(local.x) * 1.05f, 0.8f, Mathf.Sign(local.z) * 2.2f));
                m_lines[i].SetPosition(0, a);
                m_lines[i].SetPosition(1, b);
            }
        }

        private void Apply()
        {
            if (s_dark == null) return;
            foreach (MeshRenderer lamp in m_lamps) lamp.sharedMaterial = m_state == 2 ? s_green : s_dark;
            foreach (MeshRenderer beam in m_beams)
            {
                beam.enabled = m_state > 0;
                beam.sharedMaterial = m_state == 2 ? s_greenBeam : s_amberBeam;
            }
        }
    }
}
