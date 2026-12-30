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
        public int m_needed = 2, m_winchCost = 1;
        public float m_carZ = SkyBuilder.CarZ, m_halfX = 1.47f, m_halfZ = 1.47f;
        public Vector3 m_hook = SkyBuilder.RopeHook;

        // Only on the cargo elevator: two leaves in towards the city and a ramp on the outside
        public bool m_cargo;
        public Transform m_ramp;
        public Transform[] m_leaves = new Transform[0];
        public const float RampLength = 2.4f;
        private static readonly Collider[] s_hits = new Collider[160];
        private float m_leafAngle, m_rampAngle = -90f, m_rampGoal = -90f, m_loadTimer;
        private bool m_loaded, m_rampOpen;
        public static readonly List<SkyElevator> All = new List<SkyElevator>();
        private static readonly AccessTools.FieldRef<Character, float> s_airHeight = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");

        public Rigidbody m_car;
        public GameObject m_gate, m_burning, m_high;
        public Transform m_rope, m_call, m_turbine, m_drum, m_pulley, m_hoist;
        public GameObject m_winchFire, m_winchBurning, m_winchHigh;

        private ZNetView m_nview;
        private int m_ground, m_touch;
        private float m_ropeTimer = 99f, m_clock = -99f;
        private long m_clockStart;
        private bool m_started, m_arrived = true;
        private float m_spin, m_lastCar = float.NaN;

        private void Awake()
        {
            m_nview = GetComponent<ZNetView>();
            m_touch = LayerMask.NameToLayer("piece_nonsolid");
            m_ground = LayerMask.GetMask("terrain", "static_solid", "piece");
            if (!Ready()) return;
            All.Add(this);
            m_nview.Register<int>("LS_Elevator", RPC_Elevator);
            m_nview.Register<int>("LS_Gate", RPC_Gate);
        }

        private void OnDestroy() { All.Remove(this); }

        private bool Ready() { return m_nview != null && m_nview.IsValid() && m_nview.GetZDO() != null; }

        private float TopY { get { return transform.position.y + SkyBuilder.DeckTop; } }
        public Vector3 Deck { get { return transform.TransformPoint(new Vector3(0f, SkyBuilder.DeckTop + 0.1f, -1.5f)); } }
        public int Fuel { get { return Ready() ? m_nview.GetZDO().GetInt("ls_el_fuel", 0) : 0; } }
        public bool Down { get { return Ready() && m_nview.GetZDO().GetBool("ls_el_down", false); } }
        public bool AtTop { get { return m_arrived && !Down; } }
        public bool AtBottom { get { return m_arrived && Down; } }

        // ---------- Gates ----------

        private bool Flag(string key) { return Ready() && m_nview.GetZDO().GetBool(key, false); }

        /// <summary>The leaves in towards the city open at both ends of the trip, the ramp only on the ground. Nothing opens on the way.</summary>
        public bool CityGate { get { return m_cargo && m_arrived && Flag("ls_el_in"); } }
        public bool Ramp { get { return m_cargo && AtBottom && Flag("ls_el_out"); } }
        public bool Shut { get { return !CityGate && !Ramp; } }

        /// <summary>Is there an animal or a cart in the basket? Then it stays where it is until somebody sends it.</summary>
        public bool Loaded { get { return m_loaded; } }

        public bool CanOpen(int side) { return side == 0 ? m_arrived : AtBottom; }
        public bool IsOpen(int side) { return side == 0 ? CityGate : Ramp; }
        public void RequestGate(int side) { if (Ready()) m_nview.InvokeRPC("LS_Gate", side); }

        private void RPC_Gate(long sender, int side)
        {
            if (!m_nview.IsOwner() || !m_cargo) return;
            bool open = IsOpen(side);
            if (!open && !CanOpen(side)) return;
            m_nview.GetZDO().Set(side == 0 ? "ls_el_in" : "ls_el_out", !open);
        }

        private void Gates(float dt)
        {
            if (!m_cargo || m_ramp == null) return;
            m_leafAngle = Mathf.MoveTowards(m_leafAngle, CityGate ? 96f : 0f, dt * 110f);
            for (int i = 0; i < m_leaves.Length; i++)
            {
                m_leaves[i].localRotation = Quaternion.Euler(0f, i == 0 ? m_leafAngle : -m_leafAngle, 0f);
                // Open leaves are only for show. Otherwise the cart would catch on them.
                foreach (Collider c in m_leaves[i].GetComponentsInChildren<Collider>(true)) if (c.gameObject.layer != m_touch) c.enabled = m_leafAngle < 20f;
            }
            bool open = Ramp;
            if (open && !m_rampOpen)
            {
                // Down until the tip meets the ground
                float ground = float.MinValue;
                for (int x = -1; x <= 1; x++) ground = Mathf.Max(ground, SurfaceBelow(m_car.transform.TransformPoint(new Vector3(x * 1.3f, 0f, m_halfZ + RampLength * 0.95f))));
                m_rampGoal = Mathf.Clamp(Mathf.Asin(Mathf.Clamp((m_car.transform.position.y - ground) / RampLength, -0.3f, 0.6f)) * Mathf.Rad2Deg, -12f, 34f);
            }
            m_rampOpen = open;
            m_rampAngle = Mathf.MoveTowards(m_rampAngle, open ? m_rampGoal : -90f, dt * 60f);
            m_ramp.localRotation = Quaternion.Euler(m_rampAngle, 0f, 0f);
        }

        private bool FindLoad()
        {
            int n = Physics.OverlapBoxNonAlloc(m_car.transform.position + Vector3.up * 1.1f, new Vector3(m_halfX, 1.1f, m_halfZ), s_hits, m_car.transform.rotation,
                LayerMask.GetMask("character", "character_noenv", "vehicle", "Default"), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (s_hits[i].GetComponentInParent<Vagon>() != null) return true;
                Character c = s_hits[i].GetComponentInParent<Character>();
                if (c != null && !c.IsPlayer()) return true;
            }
            return false;
        }

        /// <summary>Loading takes time, so the cargo elevator waits three times as long.</summary>
        private float Hold { get { return Settings.ElevatorHold.Value * (m_cargo ? 3f : 1f); } }

        /// <summary>Seconds until the basket lets go of the city and sinks.</summary>
        public float Remaining
        {
            get
            {
                ZDO zdo = m_nview.GetZDO();
                long start = zdo.GetLong("ls_el_t", 0L);
                if (start == 0L || ZNet.instance == null) return Hold;
                float trip = Mathf.Max(1f, Mathf.Abs(zdo.GetFloat("ls_el_to", TopY) - zdo.GetFloat("ls_el_from", TopY)) / 2f);
                return Hold + trip - (float)(ZNet.instance.GetTimeSeconds() - start / 1000.0);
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
            int n = m_cargo ? 2 : 1; // a larger floor needs more points
            for (int x = -n; x <= n; x++)
                for (int z = -n; z <= n; z++)
                    y = Mathf.Max(y, SurfaceBelow(transform.TransformPoint(new Vector3(x * (m_halfX - 0.07f) / n, 0f, m_carZ + z * (m_halfZ - 0.07f) / n))));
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
                int fuel = Mathf.Min(m_needed, Fuel + 1);
                m_nview.GetZDO().Set("ls_el_fuel", fuel);
                if (fuel < m_needed) return;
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
            zdo.Set("ls_el_in", false);
            zdo.Set("ls_el_out", false);
            if (down) zdo.Set("ls_el_fuel", 0);
        }

        private void FixedUpdate()
        {
            if (!Ready() || m_car == null) return;
            bool finished;
            Vector3 p = transform.TransformPoint(new Vector3(0f, 0f, m_carZ));
            float target = p.y = Height(out finished, true);
            if (!m_started)
            {
                m_started = true;
                m_car.transform.position = p;
                m_car.position = p;
            }
            // If the world's clock jumps, for example when somebody sleeps, the basket follows at a calm pace with passengers and all.
            p.y = Mathf.MoveTowards(m_car.position.y, p.y, 5f * Time.fixedDeltaTime);
            m_speed = Time.fixedDeltaTime > 0f ? (p.y - m_car.position.y) / Time.fixedDeltaTime : 0f;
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
                else if (Remaining <= 0f && Shut && !m_loaded) Go(true);
            }

            // Riding down with the basket is not a fall.
            if (m_cargo)
            {
                foreach (Character c in Character.GetAllCharacters()) if (Carries(c)) s_airHeight(c) = c.transform.position.y;
                return;
            }
            Player me = Player.m_localPlayer;
            if (me != null && Carries(me)) s_airHeight(me) = me.transform.position.y;
        }

        private float m_speed; // of the basket up or down, in this step

        /// <summary>
        /// An animal in a basket on the move gets the speed of the floor. Left to gravity it would fall a little and land again
        /// in every step on the way down, and be pushed up in jerks on the way up.
        /// </summary>
        public static void Steady(Character c)
        {
            foreach (SkyElevator lift in All)
            {
                if (!lift.m_cargo || Mathf.Abs(lift.m_speed) < 0.01f || !lift.Carries(c)) continue;
                ZNetView nview = c.GetComponent<ZNetView>();
                if (nview == null || !nview.IsValid() || !nview.IsOwner()) return;
                float gap = c.transform.position.y - lift.m_car.position.y; // the floor is at the height of the basket itself
                if (gap > 0.6f) return;
                Rigidbody body = c.GetComponent<Rigidbody>();
                Vector3 v = body.linearVelocity;
                v.y = lift.m_speed + Mathf.Clamp(-gap * 6f, -1.5f, 1.5f) + (body.useGravity ? -Physics.gravity.y * Time.fixedDeltaTime : 0f);
                body.linearVelocity = v;
                return;
            }
        }

        public bool Carries(Character player)
        {
            if (!Ready()) return false;
            Vector3 p = m_car.transform.InverseTransformPoint(player.transform.position);
            return Mathf.Abs(p.x) < m_halfX + 0.13f && Mathf.Abs(p.z) < m_halfZ + 0.13f && p.y > -0.6f && p.y < 3f;
        }

        /// <summary>Is anyone on the way in the basket? Then it must not be removed.</summary>
        public bool Riding { get { return !m_arrived && Occupied() || m_loaded; } }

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
            if (m_cargo)
            {
                Gates(Time.deltaTime);
                m_loadTimer += Time.deltaTime;
                if (m_loadTimer > 0.7f) { m_loadTimer = 0f; m_loaded = FindLoad(); }
            }
            m_ropeTimer += Time.deltaTime;
            if (m_ropeTimer < 4f) return;
            m_ropeTimer = 0f;
            Vector3 hook = m_hook, foot = transform.TransformPoint(hook);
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
            if (m_kind == 1) s += m_lift.AtTop ? key + "$ls_el_send" : m_lift.Down ? key + "$ls_el_pull (" + m_lift.m_winchCost + " " + (AircraftFire.NameOf(Settings.LiftFuel.Value) ?? Settings.LiftFuel.Value) + ")" : "\n$ls_rising";
            else if (m_kind == 2) s += m_lift.AtBottom ? "\n$ls_el_here" : key + "$ls_el_call";
            else if (m_lift.AtTop) s += key + "$ls_el_release";
            else if (!m_lift.Down) s += "\n$ls_rising";
            else
            {
                string fuel = AircraftFire.NameOf(Settings.LiftFuel.Value) ?? Settings.LiftFuel.Value;
                s += " ( " + fuel + " " + m_lift.Fuel + "/" + m_lift.m_needed + " )";
                s += key + "$ls_add " + fuel;
            }
            if (m_lift.AtTop && m_kind != 2 && (m_lift.Loaded || !m_lift.Shut)) s += "\n$ls_el_waits";
            else if (m_lift.AtTop && m_kind != 2) s += "\n$ls_el_left " + Mathf.CeilToInt(Mathf.Max(0f, m_lift.Remaining)) + " s";
            return Localization.instance.Localize(s);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || m_lift == null) return false;
            if (m_kind != 2 && !m_lift.Shut && !(m_kind == 1 && m_lift.Down)) { user.Message(MessageHud.MessageType.Center, "$ls_el_shut"); return false; }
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
            if (!m_lift.Shut) { user.Message(MessageHud.MessageType.Center, "$ls_el_shut"); return false; }
            return m_lift.Down && m_lift.Fuel < m_lift.m_needed && Burn(user, 2);
        }

        /// <summary>Takes a piece of wood from the player and passes it on.</summary>
        private bool Burn(Humanoid user, int what)
        {
            string fuel = AircraftFire.NameOf(Settings.LiftFuel.Value);
            if (fuel == null) return false;
            Inventory inv = user.GetInventory();
            int amount = what == 1 ? m_lift.m_winchCost : 1;
            if (inv.CountItems(fuel) < amount) { user.Message(MessageHud.MessageType.Center, "$ls_missing " + (amount > 1 ? amount + " " : "") + fuel); return false; }
            inv.RemoveItem(fuel, amount);
            m_lift.Request(what);
            return true;
        }
    }

    /// <summary>A gate on the cargo elevator. Click on it to open or close it, like any door in the game.</summary>
    public class ElevatorGate : MonoBehaviour, Hoverable, Interactable
    {
        public int m_side; // 0 = the leaves in towards the city, 1 = the ramp
        private SkyElevator m_lift;

        private void Awake() { m_lift = GetComponentInParent<SkyElevator>(); }

        public string GetHoverName() { return m_side == 0 ? "$ls_el_leaves" : "$ls_el_ramp"; }
        public float GetHoverOffset() { return 0f; }

        public string GetHoverText()
        {
            if (m_lift == null) return "";
            bool open = m_lift.IsOpen(m_side);
            string s = GetHoverName();
            if (open || m_lift.CanOpen(m_side)) s += "\n[<color=yellow><b>$KEY_Use</b></color>] " + (open ? "$ls_el_close" : "$ls_el_open");
            else s += "\n" + (m_side == 1 ? "$ls_el_ground_only" : "$ls_el_moving");
            return Localization.instance.Localize(s);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || m_lift == null) return false;
            if (!m_lift.IsOpen(m_side) && !m_lift.CanOpen(m_side))
            {
                user.Message(MessageHud.MessageType.Center, m_side == 1 ? "$ls_el_ground_only" : "$ls_el_moving");
                return false;
            }
            m_lift.RequestGate(m_side);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }
    }
}
