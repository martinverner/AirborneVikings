// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// An elevator between the sky city and the ground: a small basket with a balloon and a fire, belonging to a station on the edge of the city.
    /// Going up costs two pieces of wood. They last for the trip and a minute up at the city, then the basket sinks by itself.
    /// From the city an empty basket is pulled up by a winch with a small fire. From the ground it is called down for free. The height is computed from the world's clock, so everyone sees the same.
    /// </summary>
    public class SkyElevator : MonoBehaviour
    {
        public const int Needed = 2;
        public static readonly List<SkyElevator> All = new List<SkyElevator>();
        private static readonly AccessTools.FieldRef<Character, float> s_airHeight = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");

        public Rigidbody m_car;
        public GameObject m_gate, m_burning, m_high;
        public Transform m_rope, m_call, m_turbine, m_drum, m_pulley, m_hoist;
        public GameObject m_winchFire, m_winchBurning, m_winchHigh;

        private ZNetView m_nview;
        private int m_ground;
        private float m_ropeTimer = 99f, m_clock = -99f;
        private long m_clockStart;
        private bool m_started, m_arrived = true;
        private float m_spin, m_lastCar = float.NaN;

        private void Awake()
        {
            m_nview = GetComponent<ZNetView>();
            m_ground = LayerMask.GetMask("terrain", "static_solid", "piece");
            if (!Ready()) return;
            All.Add(this);
            m_nview.Register<int>("LS_Elevator", RPC_Elevator);
        }

        private void OnDestroy() { All.Remove(this); }

        private bool Ready() { return m_nview != null && m_nview.IsValid() && m_nview.GetZDO() != null; }

        private float TopY { get { return transform.position.y + SkyBuilder.DeckTop; } }
        public Vector3 Deck { get { return transform.TransformPoint(new Vector3(0f, SkyBuilder.DeckTop + 0.1f, -1.5f)); } }
        public int Fuel { get { return Ready() ? m_nview.GetZDO().GetInt("ls_el_fuel", 0) : 0; } }
        public bool Down { get { return Ready() && m_nview.GetZDO().GetBool("ls_el_down", false); } }
        public bool AtTop { get { return m_arrived && !Down; } }
        public bool AtBottom { get { return m_arrived && Down; } }

        /// <summary>Seconds until the basket lets go of the city and sinks.</summary>
        public float Remaining
        {
            get
            {
                ZDO zdo = m_nview.GetZDO();
                long start = zdo.GetLong("ls_el_t", 0L);
                if (start == 0L || ZNet.instance == null) return Settings.ElevatorHold.Value;
                float trip = Mathf.Max(1f, Mathf.Abs(zdo.GetFloat("ls_el_to", TopY) - zdo.GetFloat("ls_el_from", TopY)) / 2f);
                return Settings.ElevatorHold.Value + trip - (float)(ZNet.instance.GetTimeSeconds() - start / 1000.0);
            }
        }

        /// <summary>Where the basket should be now.</summary>
        private float Height(out bool finished, bool tick = false)
        {
            finished = true;
            ZDO zdo = m_nview.GetZDO();
            long start = zdo.GetLong("ls_el_t", 0L);
            if (start == 0L || ZNet.instance == null) return TopY;
            float seconds = (float)(ZNet.instance.GetTimeSeconds() - start / 1000.0);
            if (tick)
            {
                m_clock = m_clockStart == start ? FlightModel.Clock(m_clock, seconds, Time.fixedDeltaTime) : seconds;
                m_clockStart = start;
                seconds = m_clock;
            }
            return FlightModel.Rise(zdo.GetFloat("ls_el_from", TopY), zdo.GetFloat("ls_el_to", TopY), seconds, out finished);
        }

        /// <summary>The highest point under a spot: ground, rock, building or water.</summary>
        private float SurfaceBelow(Vector3 at)
        {
            float y = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(at.x, transform.position.y - 2f, at.z), Vector3.down, out hit, 1000f, m_ground)) y = Mathf.Max(y, hit.point.y);
            return y;
        }

        private float Bottom()
        {
            float y = float.MinValue;
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    y = Mathf.Max(y, SurfaceBelow(transform.TransformPoint(new Vector3(x * 1.4f, 0f, SkyBuilder.CarZ + z * 1.4f))));
            return Mathf.Min(TopY, y + 0.27f);
        }

        /// <summary>Was it the fire on the station that pulled the basket up? Then it burns until the basket lets go again.</summary>
        private bool Winching { get { return !Down && m_nview.GetZDO().GetBool("ls_el_winch", false); } }

        /// <param name="what">0 = down, 1 = up with the winch, 2 = one piece of wood.</param>
        public void Request(int what) { if (Ready()) m_nview.InvokeRPC("LS_Elevator", what); }

        private void RPC_Elevator(long sender, int what)
        {
            if (!m_nview.IsOwner()) return;
            if (what == 2)
            {
                int fuel = Mathf.Min(Needed, Fuel + 1);
                m_nview.GetZDO().Set("ls_el_fuel", fuel);
                if (fuel < Needed) return;
            }
            Go(what == 0);
            m_nview.GetZDO().Set("ls_el_winch", what == 1);
        }

        private void Go(bool down)
        {
            if (down == Down) return;
            ZDO zdo = m_nview.GetZDO();
            bool finished;
            float from = Height(out finished);
            zdo.Set("ls_el_from", from);
            zdo.Set("ls_el_to", down ? Bottom() : TopY);
            zdo.Set("ls_el_t", (long)(ZNet.instance.GetTimeSeconds() * 1000.0) + 1L);
            zdo.Set("ls_el_down", down);
            if (down) zdo.Set("ls_el_fuel", 0);
        }

        private void FixedUpdate()
        {
            if (!Ready() || m_car == null) return;
            bool finished;
            Vector3 p = transform.TransformPoint(new Vector3(0f, 0f, SkyBuilder.CarZ));
            float target = p.y = Height(out finished, true);
            if (!m_started)
            {
                m_started = true;
                m_car.transform.position = p;
                m_car.position = p;
            }
            // If the world's clock jumps, for example when somebody sleeps, the basket follows at a calm pace with passengers and all.
            p.y = Mathf.MoveTowards(m_car.position.y, p.y, 5f * Time.fixedDeltaTime);
            m_car.MovePosition(p);
            m_arrived = finished && Mathf.Abs(m_car.position.y - target) < 0.02f;
            if (AtTop && m_nview.IsOwner() && ZNet.instance != null)
            {
                // The clock starts when it has been built or has come up. When the wood is used up, it sinks.
                if (m_nview.GetZDO().GetLong("ls_el_t", 0L) == 0L)
                {
                    m_nview.GetZDO().Set("ls_el_from", TopY);
                    m_nview.GetZDO().Set("ls_el_to", TopY);
                    m_nview.GetZDO().Set("ls_el_t", (long)(ZNet.instance.GetTimeSeconds() * 1000.0) + 1L);
                }
                else if (Remaining <= 0f) Go(true);
            }

            // Riding down with the basket is not a fall.
            Player me = Player.m_localPlayer;
            if (me != null && Carries(me)) s_airHeight(me) = me.transform.position.y;
        }

        public bool Carries(Player player)
        {
            if (!Ready()) return false;
            Vector3 p = m_car.transform.InverseTransformPoint(player.transform.position);
            return Mathf.Abs(p.x) < 1.6f && Mathf.Abs(p.z) < 1.6f && p.y > -0.6f && p.y < 3f;
        }

        /// <summary>Is anyone on the way in the basket? Then it must not be removed.</summary>
        public bool Riding { get { return !m_arrived && Occupied(); } }

        private bool Occupied()
        {
            foreach (Player p in Player.GetAllPlayers()) if (Carries(p)) return true;
            return false;
        }

        private void Update()
        {
            if (!Ready()) return;
            Show(m_burning, Fuel > 0);
            Show(m_high, Fuel > 0);
            Show(m_gate, !AtTop);
            Machine();
            m_ropeTimer += Time.deltaTime;
            if (m_ropeTimer < 4f) return;
            m_ropeTimer = 0f;
            Vector3 hook = SkyBuilder.RopeHook, foot = transform.TransformPoint(hook);
            foot.y = Mathf.Min(SurfaceBelow(foot), foot.y - 2f);
            Vector3 local = transform.InverseTransformPoint(foot);
            m_call.localPosition = local;
            SkyEnvelope.Stretch(m_rope, hook, local + Vector3.up * 1.1f);
        }

        /// <summary>The heat turns the turbine. The drum and pulley follow the rope, also when the basket rises or sinks by itself.</summary>
        private void Machine()
        {
            bool fire = Winching;
            Show(m_winchBurning, fire);
            Show(m_winchHigh, fire);
            float dt = Time.deltaTime, y = m_car.transform.position.y;
            m_spin = Mathf.MoveTowards(m_spin, fire ? 420f : 0f, dt * (fire ? 260f : 90f));
            if (m_spin > 0f) m_turbine.Rotate(0f, m_spin * dt, 0f, Space.Self);
            float moved = float.IsNaN(m_lastCar) ? 0f : Mathf.Clamp(y - m_lastCar, -0.5f, 0.5f);
            m_lastCar = y;
            if (moved != 0f)
            {
                float turn = -moved / 0.14f * Mathf.Rad2Deg;
                m_drum.Rotate(turn, 0f, 0f, Space.Self);
                m_pulley.Rotate(turn, 0f, 0f, Space.Self);
            }
            Vector3 top = new Vector3(SkyBuilder.HoistX, SkyBuilder.HoistY, SkyBuilder.HoistZ);
            float down = Mathf.Min(top.y - 0.2f, transform.InverseTransformPoint(m_car.transform.position).y + 0.05f);
            SkyEnvelope.Stretch(m_hoist, top, new Vector3(top.x, down, top.z));
        }

        private static void Show(GameObject go, bool on) { if (go != null && go.activeSelf != on) go.SetActive(on); }
    }

    /// <summary>What you press: the fire in the basket, the post on the station and the rope on the ground.</summary>
    public class ElevatorPart : MonoBehaviour, Hoverable, Interactable
    {
        public int m_kind; // 0 = fire, 1 = post, 2 = rope
        private SkyElevator m_lift;

        private void Awake() { m_lift = GetComponentInParent<SkyElevator>(); }

        public string GetHoverName() { return "$ls_elevator"; }
        public float GetHoverOffset() { return 0f; }

        public string GetHoverText()
        {
            if (m_lift == null) return "";
            const string key = "\n[<color=yellow><b>$KEY_Use</b></color>] ";
            string s = "$ls_elevator";
            if (m_kind == 1) s += m_lift.AtTop ? key + "$ls_el_send" : m_lift.Down ? key + "$ls_el_pull (1 " + (AircraftFire.NameOf(Settings.LiftFuel.Value) ?? Settings.LiftFuel.Value) + ")" : "\n$ls_rising";
            else if (m_kind == 2) s += m_lift.AtBottom ? "\n$ls_el_here" : key + "$ls_el_call";
            else if (m_lift.AtTop) s += key + "$ls_el_release";
            else if (!m_lift.Down) s += "\n$ls_rising";
            else
            {
                string fuel = AircraftFire.NameOf(Settings.LiftFuel.Value) ?? Settings.LiftFuel.Value;
                s += " ( " + fuel + " " + m_lift.Fuel + "/" + SkyElevator.Needed + " )";
                s += key + "$ls_add " + fuel;
            }
            if (m_lift.AtTop && m_kind != 2) s += "\n$ls_el_left " + Mathf.CeilToInt(Mathf.Max(0f, m_lift.Remaining)) + " s";
            return Localization.instance.Localize(s);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || m_lift == null) return false;
            if (m_kind == 1 && !m_lift.AtTop) return m_lift.Down && Burn(user, 1);
            if (m_kind == 1) m_lift.Request(0);
            else if (m_kind == 2) m_lift.Request(0);
            else if (m_lift.AtTop) m_lift.Request(0);
            else return Add(user);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item)
        {
            return m_kind != 2 && m_lift != null && m_lift.Down && item != null
                && item.m_shared.m_name == AircraftFire.NameOf(Settings.LiftFuel.Value) && (m_kind == 1 ? Burn(user, 1) : Add(user));
        }

        private bool Add(Humanoid user)
        {
            return m_lift.Down && m_lift.Fuel < SkyElevator.Needed && Burn(user, 2);
        }

        /// <summary>Takes a piece of wood from the player and passes it on.</summary>
        private bool Burn(Humanoid user, int what)
        {
            string fuel = AircraftFire.NameOf(Settings.LiftFuel.Value);
            if (fuel == null) return false;
            Inventory inv = user.GetInventory();
            if (inv.CountItems(fuel) < 1) { user.Message(MessageHud.MessageType.Center, "$ls_missing " + fuel); return false; }
            inv.RemoveItem(fuel, 1);
            m_lift.Request(what);
            return true;
        }
    }
}
