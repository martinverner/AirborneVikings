// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>A dock with room for one craft along one side. A moored craft uses no fuel to stay up.</summary>
    public class SkyDock : MonoBehaviour
    {
        public static readonly List<SkyDock> All = new List<SkyDock>();

        /// <summary>A cradle that the airship lands down into. Otherwise a quay.</summary>
        public bool m_cradle;
        public Vector3 m_berth; // the ship's place in the cradle
        public bool m_sternOut;       // the bow must point in towards the city
        public GameObject m_gate;     // opens for the stern of the heavy ship
        public GameObject[] m_narrow = new GameObject[0], m_wide = new GameObject[0]; // beams that follow the hull that lies there
        public LineRenderer[] m_ropes;
        private const float Reach = 16f;
        private float m_timer;
        private Aircraft m_guest;

        private void Awake()
        {
            ZNetView nview = GetComponent<ZNetView>();
            if (nview != null && nview.IsValid() && nview.GetZDO() != null) All.Add(this);
        }

        private void OnDestroy() { All.Remove(this); }

        /// <summary>The airship lies along the quay with its propellers clear of it. The balloon's opening faces it.</summary>
        public Vector3 Berth(Aircraft craft)
        {
            // The heavy ship lies further forward along the quay, because it is longer aft.
            if (craft.m_heavy && !m_cradle) return transform.TransformPoint(new Vector3(4.3f, -0.66f, 0.2f));
            return Berth(craft.m_airship);
        }

        public Vector3 Berth(bool airship)
        {
            if (m_cradle) return transform.TransformPoint(m_berth);
            return transform.TransformPoint(airship ? new Vector3(3.55f, -0.66f, -1.4f) : new Vector3(3.85f, -0.38f, 0f));
        }

        /// <summary>In the cradle the bow may point either way, so the ship never has to be turned around.</summary>
        public float BerthYaw(Aircraft craft)
        {
            float yaw = transform.eulerAngles.y;
            if (!m_cradle) return yaw + (craft.m_airship ? 0f : 90f);
            // The long stern of the heavy ship only has room on one side.
            if (craft.m_heavy) return m_sternOut ? yaw + 180f : yaw;
            return Vector3.Dot(craft.transform.forward, transform.forward) >= 0f ? yaw : yaw + 180f;
        }

        public const float ReachAcross = 10f, ReachUp = 15f;

        /// <summary>Is the ship so close to the cradle that it can be pulled in?</summary>
        public bool InReach(Aircraft craft)
        {
            Vector3 p = craft.transform.position - Berth(true);
            return p.x * p.x + p.z * p.z < ReachAcross * ReachAcross && p.y > 0f && p.y < ReachUp;
        }

        public Aircraft Guest()
        {
            foreach (Aircraft craft in SafeLogout.Crafts) if (craft.IsMooredAt(this)) return craft;
            return null;
        }

        public void Use(Humanoid user)
        {
            Aircraft guest = Guest();
            if (guest != null) { guest.RequestCastOff(); return; }
            Aircraft best = null;
            float bestDistance = Reach;
            bool wrongSide = false;
            foreach (Aircraft craft in SafeLogout.Crafts)
            {
                if (craft.Moored || m_cradle && !craft.m_airship) continue;
                float d = Vector3.Distance(craft.transform.position, Berth(craft));
                if (d > bestDistance) continue;
                Vector3 p = transform.InverseTransformPoint(craft.transform.position);
                if (m_cradle ? p.y < m_berth.y + 1.3f && (p - m_berth).magnitude > 0.5f : p.x < 1.2f) { wrongSide = true; continue; }
                best = craft;
                bestDistance = d;
            }
            if (best == null) { user.Message(MessageHud.MessageType.Center, wrongSide ? (m_cradle ? "$ls_cradle_above" : "$ls_dock_side") : "$ls_dock_none"); return; }
            best.RequestMoor(this);
            user.Message(MessageHud.MessageType.Center, "$ls_dock_moored");
        }

        /// <summary>
        /// Makes room for the heavy ship as long as one is close, also just after it has cast off.
        /// Every machine does this for itself.
        /// </summary>
        private void FitHeavy()
        {
            bool near = false;
            foreach (Aircraft craft in SafeLogout.Crafts)
                if (craft.m_heavy && Vector3.Distance(craft.transform.position, Berth(true)) < 16f) { near = true; break; }
            if (m_gate != null && m_gate.activeSelf == near) m_gate.SetActive(!near);
            foreach (GameObject go in m_narrow) if (go != null && go.activeSelf == near) go.SetActive(!near);
            foreach (GameObject go in m_wide) if (go != null && go.activeSelf != near) go.SetActive(near);
        }

        private void Update()
        {
            m_timer += Time.deltaTime;
            if (m_cradle) { if (m_timer > 0.3f) { m_timer = 0f; FitHeavy(); } return; }
            if (m_ropes == null) return;
            if (m_timer > 0.5f) { m_timer = 0f; m_guest = Guest(); }
            bool show = m_guest != null && Vector3.Distance(m_guest.transform.position, Berth(m_guest)) < 3f;
            for (int i = 0; i < m_ropes.Length; i++)
            {
                m_ropes[i].enabled = show;
                if (!show) continue;
                Vector3 a = transform.TransformPoint(new Vector3(1.7f, 0.85f, i == 0 ? -1.7f : 1.7f));
                Vector3 b = m_guest.transform.TransformPoint(m_guest.m_airship
                    ? (i == 0 ? new Vector3(-1.36f * (m_guest.m_heavy ? HeavyHull.Width(-0.3f) : 1f), 0.72f, -0.3f) : new Vector3(-0.76f, 0.95f, 3.1f))
                    : new Vector3(i == 0 ? 1.2f : -1.2f, 1.4f, -1.25f));
                for (int k = 0; k < 6; k++)
                {
                    float t = k / 5f;
                    m_ropes[i].SetPosition(k, Vector3.Lerp(a, b, t) + Vector3.down * (0.25f * 4f * t * (1f - t)));
                }
            }
        }
    }

    public class MooringPost : MonoBehaviour, Hoverable, Interactable
    {
        private SkyDock m_dock;

        private void Awake() { m_dock = GetComponentInParent<SkyDock>(); }

        public string GetHoverName() { return "$ls_post"; }
        public float GetHoverOffset() { return 0f; }

        public string GetHoverText()
        {
            if (m_dock == null) return "";
            return Localization.instance.Localize("$ls_post\n[<color=yellow><b>$KEY_Use</b></color>] "
                + (m_dock.Guest() != null ? "$ls_castoff" : "$ls_moor"));
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || m_dock == null) return false;
            m_dock.Use(user);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }
    }
}
