// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>A railing for the edge of a deck.</summary>
    public class SkyRailing : MonoBehaviour
    {
        public static readonly List<SkyRailing> All = new List<SkyRailing>();

        private void Awake()
        {
            ZNetView nview = GetComponent<ZNetView>();
            if (nview != null && nview.IsValid() && nview.GetZDO() != null) All.Add(this);
        }

        private void OnDestroy() { All.Remove(this); }
    }

    /// <summary>The head turns into the wind, and the blades spin according to how hard it blows.</summary>
    public class SkyWindmill : MonoBehaviour
    {
        public Transform m_head, m_sails;
        private float m_spin;

        private void Update()
        {
            if (EnvMan.instance == null || m_head == null) return;
            Vector3 wind = EnvMan.instance.GetWindDir();
            wind.y = 0f;
            if (wind.magnitude > 0.1f)
                m_head.rotation = Quaternion.RotateTowards(m_head.rotation, Quaternion.LookRotation(-wind.normalized, Vector3.up), Time.deltaTime * 12f);
            float want = 15f + EnvMan.instance.GetWindIntensity() * 130f;
            m_spin = Mathf.MoveTowards(m_spin, want, Time.deltaTime * 15f);
            m_sails.Rotate(0f, 0f, m_spin * Time.deltaTime, Space.Self);
        }
    }

    /// <summary>A small flock of birds in a wedge that circles the great balloon by day. Decoration only, made locally for each player.</summary>
    public class SkyBirds : MonoBehaviour
    {
        private const int Count = 7;
        public static Material Feather;

        private readonly List<Transform> m_birds = new List<Transform>();
        private readonly List<Transform> m_wings = new List<Transform>();
        private SkyAnchor m_anchor;
        private float m_angle;
        private bool m_shown;

        private void Start()
        {
            m_anchor = GetComponent<SkyAnchor>();
            if (m_anchor == null || !m_anchor.Ready() || Feather == null) { enabled = false; return; }
            m_angle = Mathf.Abs(transform.position.x * 13f + transform.position.z * 7f) % 360f;
            for (int i = 0; i < Count; i++)
            {
                Transform bird = new GameObject("ls_bird").transform;
                bird.SetParent(transform, false);
                new Shapes().Box(Vector3.zero, new Vector3(0.14f, 0.13f, 0.62f), Quaternion.identity)
                    .Box(new Vector3(0f, 0.03f, 0.42f), new Vector3(0.07f, 0.07f, 0.3f), Quaternion.identity)
                    .Box(new Vector3(0f, 0f, -0.4f), new Vector3(0.2f, 0.03f, 0.24f), Quaternion.identity).Build("ls_bird_body", bird, Feather);
                foreach (int s in new[] { -1, 1 })
                {
                    Transform wing = new GameObject("ls_bird_wing").transform;
                    wing.SetParent(bird, false);
                    wing.localPosition = new Vector3(s * 0.06f, 0.04f, 0.05f);
                    new Shapes().Box(new Vector3(s * 0.32f, 0f, 0f), new Vector3(0.64f, 0.025f, 0.26f), Quaternion.identity)
                        .Box(new Vector3(s * 0.78f, 0f, -0.05f), new Vector3(0.34f, 0.02f, 0.15f), Quaternion.identity).Build("ls_bird_feather", wing, Feather);
                    m_wings.Add(wing);
                }
                bird.gameObject.SetActive(false);
                m_birds.Add(bird);
            }
        }

        private void Update()
        {
            bool on = Settings.Birds.Value && m_anchor.Progress >= 1f && SkyNight.Night < 0.3f;
            if (on != m_shown) { m_shown = on; foreach (Transform b in m_birds) b.gameObject.SetActive(on); }
            if (!on) return;
            m_angle = (m_angle + Time.deltaTime * 9f) % 360f; // one round in 40 seconds
            for (int i = 0; i < m_birds.Count; i++)
            {
                // Wedge: the first in front, the rest in pairs diagonally behind
                int row = (i + 1) / 2, side = i % 2 == 0 ? 1 : -1;
                float a = (m_angle - row * 2.6f) * Mathf.Deg2Rad, r = 38f + row * side * 1.5f;
                float y = 30f + 7f * Mathf.Sin(m_angle * Mathf.Deg2Rad * 2f) + 0.5f * Mathf.Sin(Time.time * 0.9f + i * 1.7f);
                Vector3 p = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                m_birds[i].localPosition = p;
                m_birds[i].localRotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)), Vector3.up) * Quaternion.Euler(0f, 0f, 12f);
                // A few wing beats, then a short glide
                float beat = Mathf.Sin(Time.time * 0.6f + i) > 0.2f ? 8f : Mathf.Sin(Time.time * 8f + i * 0.9f) * 32f;
                m_wings[i * 2].localRotation = Quaternion.Euler(0f, 0f, -beat);
                m_wings[i * 2 + 1].localRotation = Quaternion.Euler(0f, 0f, beat);
            }
        }
    }
}
