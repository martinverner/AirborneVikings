// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System;
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Alt i luftbyen skal hænge sammen med en af de store balloner, dæk for dæk. Dele, der bliver skilt fra,
    /// pulserer rødt i et par minutter og går så i stykker. Bygges de fast igen inden da, sker der ingenting.
    /// </summary>
    public class SkyBonds : MonoBehaviour
    {
        /// <summary>Så stort et mellemrum og så stor en højdeforskel tæller stadig som sammenhængende.</summary>
        public const float Gap = 0.35f, Storey = 6f;

        private static readonly int s_color = Shader.PropertyToID("_Color"), s_glow = Shader.PropertyToID("_EmissionColor");
        private readonly List<SkyPiece> m_pieces = new List<SkyPiece>();
        private readonly List<Deck> m_decks = new List<Deck>();
        private readonly List<float> m_heights = new List<float>();
        private readonly List<int> m_roots = new List<int>();
        private readonly Dictionary<long, bool> m_known = new Dictionary<long, bool>();
        private readonly Dictionary<SkyPiece, float> m_loose = new Dictionary<SkyPiece, float>(); // sekunder tilbage
        private readonly List<SkyPiece> m_list = new List<SkyPiece>();
        private MaterialPropertyBlock m_block;
        private float m_timer, m_paint;
        private bool m_warned, m_warnedLast;

        private void Update()
        {
            if (Player.m_localPlayer == null || ZNet.instance == null || ZNetScene.instance == null)
            {
                m_loose.Clear();
                m_timer = -5f; // lad verdenen falde på plads først
                return;
            }
            m_timer += Time.deltaTime;
            if (m_timer > 2f) { m_timer = 0f; Check(); }
            m_paint += Time.deltaTime;
            if (m_paint > 0.05f && m_loose.Count > 0) { m_paint = 0f; Paint(); }
        }

        private void Check()
        {
            m_pieces.Clear();
            m_decks.Clear();
            m_heights.Clear();
            m_roots.Clear();
            m_known.Clear();
            foreach (SkyPiece sky in SkyPiece.All)
            {
                SkyAnchor anchor = sky.GetComponent<SkyAnchor>();
                if (anchor != null) m_roots.Add(m_pieces.Count);
                m_pieces.Add(sky);
                m_decks.Add(sky.Deck());
                m_heights.Add(sky.transform.position.y);
            }
            int[] group = Groups(m_decks, m_heights, m_roots);
            m_snow += 1;
            if (m_snow % 3 == 1) Sweep();

            // En løs klump dømmes kun, når alt omkring den er hentet. Ellers kan forbindelsen ligge i en zone, der mangler.
            HashSet<int> unsure = new HashSet<int>();
            for (int i = 0; i < group.Length; i++)
                if (group[i] > 0 && !Known(m_pieces[i].transform.position)) unsure.Add(group[i]);

            float least = float.MaxValue;
            long now = (long)(ZNet.instance.GetTimeSeconds() * 1000.0);
            bool on = Settings.LooseFall.Value;
            for (int i = 0; i < group.Length; i++)
            {
                SkyPiece sky = m_pieces[i];
                ZNetView nview = sky.GetComponent<ZNetView>();
                ZDO zdo = nview.GetZDO();
                if (zdo == null) continue;
                long since = zdo.GetLong("ls_loose", 0L);
                if (group[i] == 0 || !on)
                {
                    if (since != 0L && nview.IsOwner()) zdo.Set("ls_loose", 0L);
                    if (m_loose.Remove(sky)) Clean(sky);
                    continue;
                }
                if (unsure.Contains(group[i])) continue;
                if (since == 0L)
                {
                    since = now;
                    if (nview.IsOwner()) zdo.Set("ls_loose", now);
                }
                float left = Settings.LooseSeconds.Value - (now - since) / 1000f;
                m_loose[sky] = left;
                if (Vector3.Distance(sky.transform.position, Player.m_localPlayer.transform.position) < 60f) least = Mathf.Min(least, left);
                // Lidt forskudt, så klumpen smuldrer i stedet for at forsvinde på én gang
                if (left < -(i % 7) * 0.7f && nview.IsOwner()) sky.GetComponent<WearNTear>().Remove(false);
            }
            Warn(least);
        }

        private int m_snow;
        private static readonly Dictionary<Material, Material> s_clean = new Dictionary<Material, Material>();
        private static readonly HashSet<Material> s_copies = new HashSet<Material>();

        /// <summary>
        /// Spillets egne byggedele får sne på sig så højt oppe, også over sletterne. Dem, der står på en by, får en
        /// kopi af deres materiale uden sne. Alt på jorden, også i bjergene, beholder sit eget.
        /// </summary>
        private void Sweep()
        {
            if (m_decks.Count == 0) return;
            foreach (WearNTear wear in WearNTear.GetAllInstances())
            {
                if (wear == null || !OnCity(wear.transform.position) || wear.GetComponent<SkyPiece>() != null) continue;
                foreach (MeshRenderer r in wear.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Material[] all = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < all.Length; i++)
                    {
                        Material m = all[i], clean;
                        if (m == null || s_copies.Contains(m) || !m.HasProperty("_AddSnow")) continue;
                        if (!s_clean.TryGetValue(m, out clean) || clean == null)
                        {
                            s_clean[m] = clean = Shapes.Snowless(new Material(m));
                            s_copies.Add(clean);
                        }
                        all[i] = clean;
                        changed = true;
                    }
                    if (changed) r.sharedMaterials = all;
                }
            }
        }

        private bool OnCity(Vector3 p)
        {
            for (int i = 0; i < m_decks.Count; i++)
            {
                float up = p.y - m_decks[i].y;
                if (up < -1f || up > 30f || m_decks[i].Distance(p.x, p.z) > 2f) continue;
                SkyAnchor anchor = m_pieces[i].GetComponent<SkyAnchor>();
                if (anchor == null || !anchor.OnGround) return true;
            }
            return false;
        }

        private void Warn(float left)
        {
            if (left == float.MaxValue) { m_warned = m_warnedLast = false; return; }
            bool last = left < 30f;
            if (left < 0f || (last ? m_warnedLast : m_warned)) return;
            m_warned = true;
            m_warnedLast = last;
            Player.m_localPlayer.Message(MessageHud.MessageType.Center, "$ls_loose " + Mathf.CeilToInt(left) + " s");
        }

        private bool Known(Vector3 p)
        {
            long cell = ((long)Mathf.FloorToInt(p.x / 16f) << 32) ^ (uint)Mathf.FloorToInt(p.z / 16f);
            bool known;
            if (!m_known.TryGetValue(cell, out known)) m_known[cell] = known = ZNetScene.instance.IsAreaReady(p);
            return known;
        }

        /// <summary>0 = hænger sammen med en stor ballon. Ellers nummeret på den løse klump.</summary>
        public static int[] Groups(List<Deck> decks, List<float> heights, List<int> roots)
        {
            int[] group = new int[decks.Count];
            for (int i = 0; i < group.Length; i++) group[i] = -1;
            Queue<int> open = new Queue<int>();
            foreach (int r in roots) { group[r] = 0; open.Enqueue(r); }
            int next = 0;
            for (int start = 0; ; start++)
            {
                while (open.Count > 0)
                {
                    int a = open.Dequeue();
                    for (int b = 0; b < group.Length; b++)
                    {
                        if (group[b] >= 0 || Math.Abs(heights[a] - heights[b]) > Storey) continue;
                        if (Math.Abs(decks[a].x - decks[b].x) > 16f || Math.Abs(decks[a].z - decks[b].z) > 16f) continue;
                        if (!Deck.Overlap(decks[a], decks[b], -Gap)) continue;
                        group[b] = group[a];
                        open.Enqueue(b);
                    }
                }
                while (start < group.Length && group[start] >= 0) start++;
                if (start >= group.Length) return group;
                group[start] = ++next;
                open.Enqueue(start);
            }
        }

        private void Paint()
        {
            if (m_block == null) m_block = new MaterialPropertyBlock();
            m_list.Clear();
            m_list.AddRange(m_loose.Keys);
            foreach (SkyPiece sky in m_list)
            {
                if (sky == null) { m_loose.Remove(sky); continue; }
                // Godt et blink i sekundet, og knap tre det sidste halve minut. Hurtigere kan være ubehageligt for øjnene.
                float t = 0.5f + 0.5f * Mathf.Sin(Time.time * (m_loose[sky] < 30f ? 17f : 8f));
                m_block.SetColor(s_color, Color.Lerp(new Color(1f, 0.55f, 0.5f), new Color(1f, 0.12f, 0.08f), t));
                m_block.SetColor(s_glow, new Color(0.35f * t, 0.02f * t, 0.01f * t));
                foreach (MeshRenderer r in sky.GetComponentsInChildren<MeshRenderer>()) r.SetPropertyBlock(m_block);
            }
        }

        private static void Clean(SkyPiece sky)
        {
            if (sky != null) foreach (MeshRenderer r in sky.GetComponentsInChildren<MeshRenderer>(true)) r.SetPropertyBlock(null);
        }
    }
}
