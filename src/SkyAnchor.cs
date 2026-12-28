// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// The centre balloon. Built on the ground, rises to a fixed height and stays there for ever.
    /// The height is computed from the world's clock, so all machines see the same without sending positions.
    /// Afterwards it is a perfectly ordinary, stationary piece that you can build on.
    /// </summary>
    public class SkyAnchor : MonoBehaviour
    {
        private ZNetView m_nview;
        private Rigidbody m_body;
        private bool m_done;
        private int m_terrain;
        private float m_clock = -99f;

        private void Awake()
        {
            m_nview = GetComponent<ZNetView>();
            m_terrain = LayerMask.GetMask("terrain");
            if (Ready()) m_nview.Register<float>("LS_Rise", RPC_Rise);
        }

        public bool Ready() { return m_nview != null && m_nview.IsValid() && m_nview.GetZDO() != null; }

        public bool OnGround { get { return Ready() && m_nview.GetZDO().GetLong("ls_rise_t", 0L) == 0L; } }
        /// <summary>0 on the ground, 1 when it hangs in place.</summary>
        public float Progress { get; private set; }
        public bool Rising { get { return Ready() && !OnGround && !m_done; } }

        /// <summary>All cities get the same height, so they can be joined. Over high mountains 10 m are added at a time.</summary>
        public float TargetHeight()
        {
            float water = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f, ground = water;
            Vector3 p = transform.position;
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, 2000f, p.z), Vector3.down, out hit, 4000f, m_terrain)) ground = Mathf.Max(water, hit.point.y);
            return FlightModel.CityHeight(water, ground, Settings.CityHeight.Value);
        }

        /// <summary>
        /// The great balloons are 52 m wide, so the centres must stand further apart than that.
        /// When building, centres still on the ground count as well.
        /// </summary>
        public static bool TooClose(Humanoid user, Vector3 at, SkyAnchor self, bool building)
        {
            float need = Settings.CenterDistance.Value, nearest = float.MaxValue;
            foreach (SkyPiece sky in SkyPiece.All)
            {
                SkyAnchor other = sky.GetComponent<SkyAnchor>();
                if (other == null || other == self || other.OnGround && !building) continue;
                Vector3 d = other.transform.position - at;
                nearest = Mathf.Min(nearest, new Vector2(d.x, d.z).magnitude);
            }
            if (nearest >= need) return false;
            user.Message(MessageHud.MessageType.Center, "$ls_center_close " + Mathf.FloorToInt(nearest) + " / " + Mathf.CeilToInt(need) + " m");
            return true;
        }

        /// <summary>Does any part of a city hang over this spot? The great balloon unfolds 26 m to all sides on its way up.</summary>
        public static bool Under(GameObject center)
        {
            Vector3 p = center.transform.position;
            float reach = Mathf.Max(4f, Mathf.Min(26.5f, Settings.CenterDistance.Value * 0.5f));
            foreach (SkyPiece sky in SkyPiece.All)
                if (sky.gameObject != center && sky.transform.position.y > p.y + 5f && sky.Deck().Distance(p.x, p.z) < reach) return true;
            return false;
        }

        public void Launch(Humanoid user)
        {
            if (!OnGround) return;
            if (TooClose(user, transform.position, this, false)) return;
            // Nothing may already hang in the way up there either.
            if (Under(gameObject))
            {
                user.Message(MessageHud.MessageType.Center, "$ls_center_under");
                return;
            }
            // Loose pieces built onto the ground would fall apart when it rises.
            Collider[] near = Physics.OverlapBox(transform.position + Vector3.up * 5f, new Vector3(4.2f, 5.3f, 4.2f), transform.rotation, LayerMask.GetMask("piece"));
            foreach (Collider c in near)
            {
                Piece piece = c.GetComponentInParent<Piece>();
                if (piece == null || piece.gameObject == gameObject) continue;
                user.Message(MessageHud.MessageType.Center, "$ls_city_blocked");
                return;
            }
            m_nview.InvokeRPC("LS_Rise", TargetHeight());
        }

        private void RPC_Rise(long sender, float height)
        {
            if (!m_nview.IsOwner() || !OnGround) return;
            ZDO zdo = m_nview.GetZDO();
            zdo.Set("ls_rise_from", transform.position.y);
            zdo.Set("ls_rise_to", Mathf.Clamp(height, transform.position.y, 1000f));
            zdo.Set("ls_rise_t", (long)(ZNet.instance.GetTimeSeconds() * 1000.0) + 1L);
        }

        private void FixedUpdate()
        {
            if (m_done || !Ready() || ZNet.instance == null) return;
            ZDO zdo = m_nview.GetZDO();
            long start = zdo.GetLong("ls_rise_t", 0L);
            if (start == 0L) return;
            float from = zdo.GetFloat("ls_rise_from", 0f), to = zdo.GetFloat("ls_rise_to", 0f);
            float seconds = m_clock = FlightModel.Clock(m_clock, (float)(ZNet.instance.GetTimeSeconds() - start / 1000.0), Time.fixedDeltaTime);
            bool finished;
            Vector3 p = transform.position;
            p.y = FlightModel.Rise(from, to, seconds, out finished);

            Progress = finished || to - from < 1f ? 1f : Mathf.Clamp01((p.y - from) / (to - from));

            if (!finished)
            {
                if (m_body == null)
                {
                    m_body = gameObject.AddComponent<Rigidbody>();
                    m_body.isKinematic = true;
                    m_body.useGravity = false;
                    m_body.interpolation = RigidbodyInterpolation.Interpolate; // otherwise it stutters between the physics steps
                }
                m_body.MovePosition(p);
                return;
            }
            if (m_body != null) DestroyImmediate(m_body);
            transform.position = p;
            Physics.SyncTransforms();
            if (m_nview.IsOwner()) zdo.SetPosition(p);
            m_done = true;
        }
    }

    /// <summary>The eternal flame in the middle. Used to release the ropes.</summary>
    public class SkyFlame : MonoBehaviour, Hoverable, Interactable
    {
        private SkyAnchor m_anchor;

        private void Awake() { m_anchor = GetComponentInParent<SkyAnchor>(); }

        public string GetHoverName() { return "$ls_flame"; }
        public float GetHoverOffset() { return 0f; }

        public string GetHoverText()
        {
            if (m_anchor == null) return "";
            string s = "$ls_flame";
            if (m_anchor.OnGround) s += "\n[<color=yellow><b>$KEY_Use</b></color>] $ls_launch (" + Mathf.RoundToInt(m_anchor.TargetHeight() - 30f) + " m)";
            else if (m_anchor.Rising) s += "\n$ls_rising";
            else s += m_anchor.GetComponent<SkyBalance>().StatusText();
            return Localization.instance.Localize(s);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || m_anchor == null || !m_anchor.OnGround) return false;
            m_anchor.Launch(user);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }
    }
}
