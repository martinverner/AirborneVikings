// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Sits on top of an ordinary ship. The game's own Ship code lets go of the hull once it is
    /// lifted clear of the water, and from then on the forces here fly it.
    /// Only the machine that owns the object on the network computes physics. The others read from the ZDO.
    /// </summary>
    public class Aircraft : MonoBehaviour
    {
        public bool m_airship;
        public bool m_heavy;   // the long airship with two lift fires
        public Transform m_rig;
        public AircraftFire[] m_fires;
        public Transform[] m_propellers;
        public Transform m_turbine, m_crown, m_shaft;
        private float m_turbineSpin, m_driveSpin;
        public Collider[] m_oldHull;   // the raft's own surfaces, which the basket replaces

        public readonly FireModel[] Fires = { new FireModel(), new FireModel(), new FireModel() }; // lift, engine, second lift

        private static readonly string[] FuelKey = { "ls_fuel0", "ls_fuel1", "ls_fuel2" };
        private static readonly string[] HeatKey = { "ls_heat0", "ls_heat1", "ls_heat2" };

        private ZNetView m_nview;
        private Ship m_ship;
        private Rigidbody m_body;
        private bool m_wasOwner, m_grounded = true, m_surfaceKnown;
        private float m_surface, m_altitude, m_target = -1f, m_stalled, m_saveTimer;
        private int m_terrainMask;
        private float m_waterTimer, m_depth = -100f;
        private bool m_checkedStart, m_hold;
        private float m_holdTimer;
        private Vector3 m_holdPos;

        /// <summary>Fixed id that follows the craft in the world's saved data.</summary>
        public string Id { get; private set; }
        private readonly WaterVolume[] m_waterCache = new WaterVolume[3];
        private bool m_moder;
        private Vector3 m_course;      // where Moder's wind should blow the balloon
        private float m_courseTimer;

        private void Awake()
        {
            m_ship = GetComponent<Ship>();
            m_body = GetComponent<Rigidbody>();
            m_nview = GetComponent<ZNetView>();
            m_terrainMask = LayerMask.GetMask("terrain");
            if (Ready())
            {
                Id = m_nview.GetZDO().GetString("ls_id", "");
                SafeLogout.Crafts.Add(this);
                m_nview.Register<int>("LS_AddFuel", RPC_AddFuel);
                m_nview.Register<int>("LS_Rake", RPC_Rake);
                m_nview.Register<int>("LS_Raked", RPC_Raked);
                m_nview.Register<Vector3>("LS_Course", RPC_Course);
                m_nview.Register<Vector3, Vector3>("LS_Moor", RPC_Moor);
                m_nview.Register("LS_CastOff", RPC_CastOff);
                ReadMooring();
            }
        }

        private void Start() { PlaceOnDeck(); }

        private void OnDestroy() { SafeLogout.Crafts.Remove(this); }

        public bool IsAirborneWith(Player player)
        {
            return Ready() && Id != "" && !m_grounded && m_ship.IsPlayerInBoat(player);
        }

        private void UpdateId(bool owner)
        {
            if (Id != "") return;
            ZDO zdo = m_nview.GetZDO();
            Id = zdo.GetString("ls_id", "");
            if (Id != "" || !owner) return;
            Id = System.Guid.NewGuid().ToString("N");
            zdo.Set("ls_id", Id);
        }

        private bool Ready() { return m_nview != null && m_nview.IsValid() && m_nview.GetZDO() != null; }

        /// <summary>The heat that carries the craft. The heavy ship needs both lift fires: the weaker one decides, and one alone only keeps it off the ground.</summary>
        private float LiftHeat { get { return m_heavy ? FlightModel.TwoFires(Fires[0].Heat, Fires[2].Heat) : Fires[0].Heat; } }

        /// <summary>Can it leave the ground or a berth? Then every lift fire must burn.</summary>
        private bool LiftLit { get { return Fires[0].Burning && (!m_heavy || Fires[2].Burning); } }

        private float MaxAltitude { get { return m_heavy ? Settings.HeavyMaxAlt.Value : m_airship ? Settings.AirshipMaxAlt.Value : Settings.BalloonMaxAlt.Value; } }

        // ---------- Placement ----------

        private void PlaceOnDeck()
        {
            // The Karve's dimensions are known, so its rig is drawn directly in the ship's coordinates.
            float deck = m_airship ? 0.01f : DeckHeight(0f, 0f);
            m_rig.localPosition = new Vector3(0f, m_airship ? 0f : deck, 0f);
            if (m_oldHull != null)
                foreach (Collider c in m_oldHull) if (c != null) c.enabled = false;
            for (int i = 0; i < m_fires.Length; i++)
            {
                Vector3 p = m_heavy ? PrefabBuilder.HeavyFires[i] : !m_airship ? Settings.BalloonFirePos.Value
                    : i == 0 ? Settings.AirshipFirePos.Value : Settings.AirshipEnginePos.Value;
                m_fires[i].transform.localPosition = new Vector3(p.x, deck + p.y + PrefabBuilder.Plinth, p.z);
            }
        }

        /// <summary>Finds the height of the deck by casting a ray down onto the ship's own colliders.</summary>
        private float DeckHeight(float x, float z)
        {
            Ray ray = new Ray(transform.TransformPoint(new Vector3(x, 2.5f, z)), -transform.up);
            float best = float.MaxValue;
            foreach (Collider c in GetComponentsInChildren<Collider>())
            {
                if (c.isTrigger || !c.enabled || c == m_ship.m_floatCollider || c.transform.IsChildOf(m_rig)
                    || c.GetComponent<AircraftFire>() != null) continue;
                RaycastHit hit;
                if (c.Raycast(ray, out hit, 5f) && hit.distance < best) best = hit.distance;
            }
            return best < 5f ? 2.5f - best : 0.3f;
        }

        // ---------- Fire ----------

        public void RequestAdd(int slot) { if (Ready()) m_nview.InvokeRPC("LS_AddFuel", slot); }
        public void RequestRake(int slot) { if (Ready()) m_nview.InvokeRPC("LS_Rake", slot); }

        private void RPC_AddFuel(long sender, int slot) { ChangeFuel(slot, 1f); }

        /// <summary>Whole pieces go back to the player. The last one, already burning, is lost.</summary>
        private void RPC_Rake(long sender, int slot)
        {
            if (!m_nview.IsOwner() || slot < 0 || slot >= m_fires.Length) return;
            if (!m_wasOwner) { Load(); m_wasOwner = true; }
            bool whole = Fires[slot].Fuel >= 1f;
            ChangeFuel(slot, -1f);
            if (whole) m_nview.InvokeRPC(sender, "LS_Raked", slot);
        }

        private void RPC_Raked(long sender, int slot)
        {
            if (slot >= 0 && slot < m_fires.Length) m_fires[slot].GiveBack(Player.m_localPlayer);
        }

        private void ChangeFuel(int slot, float amount)
        {
            if (!m_nview.IsOwner() || slot < 0 || slot >= m_fires.Length) return;
            if (!m_wasOwner) { Load(); m_wasOwner = true; }
            Fires[slot].Fuel = Mathf.Clamp(Fires[slot].Fuel + amount, 0f, Settings.MaxFuel.Value);
            Save();
        }

        private void Load()
        {
            ZDO zdo = m_nview.GetZDO();
            for (int i = 0; i < Fires.Length; i++)
            {
                Fires[i].Fuel = zdo.GetFloat(FuelKey[i], 0f);
                Fires[i].Heat = zdo.GetFloat(HeatKey[i], 0f);
            }
        }

        private void Save()
        {
            ZDO zdo = m_nview.GetZDO();
            for (int i = 0; i < m_fires.Length; i++)
            {
                zdo.Set(FuelKey[i], Fires[i].Fuel);
                zdo.Set(HeatKey[i], Fires[i].Heat);
            }
        }

        // ---------- Mooring ----------

        private bool m_moored;
        private Vector3 m_berth;
        private float m_berthYaw, m_moorPoll, m_noDock, m_castOff = 100f;
        private bool m_fromAbove;
        private float m_clearHeight;
        private Vector3 m_leftBerth = Vector3.one * 1e6f;

        /// <summary>Lying in a cradle. Then neither the ship nor the cradle takes damage.</summary>
        public bool InCradle { get { return m_moored && m_fromAbove; } }

        public bool Moored { get { return m_moored; } }

        public bool IsMooredAt(SkyDock dock)
        {
            return m_moored && (m_airship || !dock.m_cradle) && Vector3.Distance(dock.Berth(this), m_berth) < 0.5f;
        }

        public void RequestMoor(SkyDock dock)
        {
            if (Ready()) m_nview.InvokeRPC("LS_Moor", dock.Berth(this), new Vector3(dock.BerthYaw(this), dock.m_cradle ? 1f : 0f, 0f));
        }

        public void RequestCastOff() { if (Ready()) m_nview.InvokeRPC("LS_CastOff"); }

        /// <param name="how">x = heading, y = 1 when the berth is reached from above.</param>
        private void RPC_Moor(long sender, Vector3 berth, Vector3 how)
        {
            if (!m_nview.IsOwner() || Vector3.Distance(berth, transform.position) > 25f) return;
            ZDO zdo = m_nview.GetZDO();
            zdo.Set("ls_berth", berth);
            zdo.Set("ls_berth_yaw", how.x);
            zdo.Set("ls_berth_up", how.y > 0.5f);
            zdo.Set("ls_moored", true);
            ReadMooring();
            if (!m_fromAbove) return;
            m_ship.Stop(); // the rudder can be let go
            Player me = Player.m_localPlayer;
            if (me != null && m_ship.IsPlayerInBoat(me)) me.Message(MessageHud.MessageType.Center, "$ls_cradle_pull");
        }

        private void RPC_CastOff(long sender) { if (m_nview.IsOwner()) CastOff(); }

        private void CastOff()
        {
            m_nview.GetZDO().Set("ls_moored", false);
            // Out of a cradle it must first go straight up, so the hull clears the beams and decks.
            m_leftBerth = m_fromAbove && m_moored ? m_berth : Vector3.one * 1e6f;
            m_clearHeight = m_fromAbove && m_moored ? transform.position.y + 2.2f : float.MinValue;
            m_moored = false;
            m_castOff = 0f;
            m_grounded = false;
            m_hold = false;
            m_checkedStart = true;
            m_stalled = 0f;
        }

        private void ReadMooring()
        {
            ZDO zdo = m_nview.GetZDO();
            m_moored = zdo.GetBool("ls_moored", false);
            m_berth = zdo.GetVec3("ls_berth", Vector3.zero);
            m_berthYaw = zdo.GetFloat("ls_berth_yaw", 0f);
            m_fromAbove = zdo.GetBool("ls_berth_up", false);
            m_noDock = 0f;
        }

        /// <summary>At high speed you fly past. In the lowest gear, or when it is sinking, the cradle takes hold.</summary>
        public bool SlowEnough { get { return Mathf.Abs(Gear()) < 0.4f && m_body.linearVelocity.magnitude < 6.5f; } }

        public bool Crewed { get { return m_ship != null && m_ship.HasPlayerOnboard(); } }

        /// <summary>When the airship comes slowly in over a free cradle, the cradle pulls it in and straightens it up.</summary>
        private void FindCradle(float dt)
        {
            m_castOff += dt;
            if ((transform.position - m_leftBerth).magnitude > 15f || m_castOff > 60f) m_leftBerth = Vector3.one * 1e6f; // clear of the cradle it cast off from
            if (!m_airship || m_moorPoll < 0.5f && m_moorPoll > dt * 1.5f) return;
            m_moorPoll = 0f;
            if (m_castOff < 8f || m_leftBerth.y < 1e5f || !SlowEnough) return;
            foreach (SkyDock dock in SkyDock.All)
            {
                if (!dock.m_cradle || !dock.InReach(this) || dock.Guest() != null) continue;
                RequestMoor(dock);
                return;
            }
        }

        /// <summary>
        /// Holds the craft at the dock without fuel. It casts off by itself when somebody is aboard and the fire can
        /// carry it: the balloon when the fire is hot enough, the airship when it is put in gear.
        /// </summary>
        private void FlyMoored(float dt, bool crew)
        {
            m_grounded = false;
            m_checkedStart = true;
            bool dock = false;
            foreach (SkyDock d in SkyDock.All) if (IsMooredAt(d)) { dock = true; break; }
            // The dock may lie in a zone that is not loaded. Then the craft stays put until we know that the dock is gone.
            m_noDock = dock || Player.m_localPlayer == null ? 0f : m_noDock + dt;
            if (m_noDock > 5f && !ZNetScene.instance.IsAreaReady(m_berth)) m_noDock = 0f;
            bool lift = crew && LiftLit && m_target >= m_altitude;
            // While the cradle pulls, only high speed counts as changing your mind.
            bool pulled = m_fromAbove && Vector3.Distance(transform.position, m_berth) > 0.5f;
            if (m_noDock > 5f || lift && (m_airship ? Mathf.Abs(Gear()) > (pulled ? 0.5f : 0f) : m_target > m_altitude + 2f)) { CastOff(); return; }

            Quaternion berth = Quaternion.Euler(0f, m_berthYaw, 0f);
            Vector3 away = berth * (m_airship ? Vector3.right : Vector3.forward), d3 = m_berth - transform.position;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float turn = Vector3.SignedAngle(fwd, berth * Vector3.forward, Vector3.up);
            // Wait above the cradle until the ship also points the right way.
            Vector3 want, vel = m_body.linearVelocity;
            if (m_fromAbove) FlightModel.Settle(d3.x, d3.y, d3.z, Mathf.Clamp((Mathf.Abs(turn) - 2f) * 0.5f, 0f, 2.5f), out want.x, out want.y, out want.z);
            else FlightModel.Moor(d3.x, d3.y, d3.z, away.x, away.y, away.z, 0.3f, 1f, out want.x, out want.y, out want.z);
            m_body.WakeUp();
            m_body.AddForce(new Vector3(FlightModel.Approach(vel.x, want.x, 3f, 5f),
                FlightModel.Approach(vel.y, want.y, 3f, 5f) - Physics.gravity.y, FlightModel.Approach(vel.z, want.z, 3f, 5f)), ForceMode.Acceleration);
            Level(FlightModel.TurnToward(turn * Mathf.Deg2Rad, 0.5f));
        }

        // ---------- Moder's power ----------

        private void RPC_Course(long sender, Vector3 dir)
        {
            dir.y = 0f;
            if (m_nview.IsOwner() && dir.magnitude > 0.1f) m_course = dir.normalized;
        }

        /// <summary>
        /// The balloon has no rudder, so whoever has Moder's power points the wind with their eyes.
        /// If you look down at the fire or into the chest, the last course is kept.
        /// </summary>
        private void SendCourse(float dt)
        {
            m_courseTimer += dt;
            if (m_airship || m_courseTimer < 0.3f) return;
            m_courseTimer = 0f;
            Player me = Player.m_localPlayer;
            if (me == null || !m_ship.IsPlayerInBoat(me)) return;
            if (!me.GetSEMan().HaveStatusAttribute(StatusEffect.StatusAttribute.SailingPower)) return;
            Vector3 look = me.GetLookDir();
            if (look.y > -0.35f) m_nview.InvokeRPC("LS_Course", look);
        }

        // ---------- Flight ----------

        /// <summary>The deck is at most this far above the water when the hull is afloat.</summary>
        private const float AfloatDepth = -0.9f;

        /// <summary>Gears as on a ship: -0.3 astern, 0 stop, up to 1 full speed.</summary>
        private float Gear()
        {
            if (!m_airship) return 0f;
            switch (m_ship.GetSpeedSetting())
            {
                case Ship.Speed.Back: return -0.3f;
                case Ship.Speed.Slow: return 0.33f;
                case Ship.Speed.Half: return 0.66f;
                case Ship.Speed.Full: return 1f;
                default: return 0f;
            }
        }

        private void FixedUpdate()
        {
            if (!Ready() || m_body == null) return;
            float dt = Time.fixedDeltaTime;
            bool owner = m_nview.IsOwner();
            if (!owner || !m_wasOwner) Load();
            m_wasOwner = owner;
            UpdateId(owner);

            bool crew = m_ship.HasPlayerOnboard();
            CheckWater(dt);
            // The same call the game itself uses to give ships a tailwind.
            m_moder = crew && m_ship.IsWindControllActive();
            if (m_moder) SendCourse(dt);
            else m_course = Vector3.zero;
            MeasureAltitude(dt);
            // With nobody aboard the craft goes down and waits on the spot.
            m_target = crew ? FlightModel.TargetAltitude(LiftHeat, MaxAltitude) : -1f;
            m_moorPoll += dt;
            if (!owner && m_moorPoll > 0.5f) { m_moorPoll = 0f; ReadMooring(); }
            if (!owner)
            {
                // Other machines do not compute physics, but must know whether it flies, to remember passengers.
                m_grounded = !m_moored && (m_altitude < 2f || m_depth > AfloatDepth);
                m_checkedStart = false;
                return;
            }

            BurnFires(dt, crew);
            m_saveTimer += dt;
            if (m_saveTimer > 0.5f) { m_saveTimer = 0f; Save(); }
            if (m_moored) { FlyMoored(dt, crew); return; }
            FindCradle(dt);

            // If the world is loaded while the craft hangs in the air, it must fly on and not fall down.
            if (!m_checkedStart)
            {
                m_checkedStart = true;
                m_grounded = m_altitude < 2f || m_depth > AfloatDepth;
                m_hold = !m_grounded && !crew;
                m_holdTimer = 0f;
                m_holdPos = transform.position;
            }
            // If it lies on the water without lift, the game's own boat physics take over, so it follows the waves.
            else if (!m_grounded && m_target < 0f && m_depth > AfloatDepth) m_grounded = true;

            // Loaded in the air: hang quite still until the crew is back, but half a minute at most.
            if (m_hold)
            {
                if (Player.m_localPlayer != null) m_holdTimer += dt;
                // If nobody is waiting to come aboard again, it sinks right away.
                if (crew || m_holdTimer > 30f || m_holdTimer > 2f && !SafeLogout.Expects(this)) m_hold = false;
            }

            if (m_grounded)
            {
                // Without a burning fire it never takes off, not even on leftover heat.
                if (!LiftLit || m_target < 0f || m_target < m_altitude + 0.5f)
                {
                    if (crew) Sail();
                    return;
                }
                m_grounded = false;
                m_stalled = 0f;
            }
            Fly(dt, crew);
        }

        /// <summary>Every machine measures for itself. The waves are the same for everyone, so nothing has to be sent.</summary>
        private void CheckWater(float dt)
        {
            m_waterTimer += dt;
            if (m_waterTimer < 0.2f) return;
            for (int i = 0; i < m_fires.Length; i++)
            {
                // The water must come in over the rim of the basket or the rail before it reaches the fire.
                Vector3 deck = m_fires[i].transform.position - transform.up * PrefabBuilder.Plinth;
                float depth = Floating.GetWaterLevel(deck, ref m_waterCache[i]) - deck.y;
                Fires[i].Water(depth > Settings.WaterHeight.Value, m_waterTimer, Settings.DrySeconds.Value);
                if (i > 0) continue;
                m_depth = depth;
            }
            m_waterTimer = 0f;
        }

        private void BurnFires(float dt, bool crew)
        {
            // Ten pieces give full heat. What is above that is a reserve, so a bigger bowl does not change how high each piece takes you.
            float max = Mathf.Min(10f, Settings.MaxFuel.Value), warm = Settings.HeatSeconds.Value;
            if (!crew)
            {
                // Fires with fuel pause when nobody is aboard. Empty and wet fires go cold.
                for (int i = 0; i < m_fires.Length; i++)
                    if (!Fires[i].Burning) Fires[i].Step(dt, max, 1f, 0f, warm);
                return;
            }
            Fires[0].Step(dt, max, Settings.LiftBurn.Value, 1f, warm);
            if (m_heavy) Fires[2].Step(dt, max, Settings.LiftBurn.Value, 1f, warm);
            // The engine glows on a low flame in neutral.
            if (m_airship) Fires[1].Step(dt, max, Settings.EngineBurn.Value, Mathf.Max(0.15f, Mathf.Abs(Gear())), warm);
        }

        private void MeasureAltitude(float dt)
        {
            Vector3 p = transform.position;
            Vector3 ahead = p + new Vector3(m_body.linearVelocity.x, 0f, m_body.linearVelocity.z) * 4f;
            float sample = Mathf.Max(SurfaceAt(p), SurfaceAt(ahead));
            if (!m_surfaceKnown) { m_surface = sample; m_surfaceKnown = true; }
            m_surface = FlightModel.SmoothSurface(m_surface, sample, dt);
            m_altitude = p.y - m_surface;
        }

        private float SurfaceAt(Vector3 p)
        {
            float y = ZoneSystem.instance != null ? ZoneSystem.instance.m_waterLevel : 30f;
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, 2000f, p.z), Vector3.down, out hit, 4000f, m_terrainMask))
                y = Mathf.Max(y, hit.point.y);
            return y;
        }

        /// <summary>The game's ocean spills over the edge at 10,420 m. The craft stops before that and is gently pushed back.</summary>
        private Vector3 KeepInWorld(Vector3 want)
        {
            Vector3 p = transform.position;
            float x, z;
            FlightModel.KeepInWorld(p.x, p.z, want.x, want.z, out x, out z);
            return new Vector3(x, 0f, z);
        }

        private void Fly(float dt, bool crew)
        {
            Vector3 vel = m_body.linearVelocity;
            m_body.WakeUp();

            // Vertical
            float climb = FlightModel.WantedClimb(m_altitude, m_target, Settings.MaxClimb.Value * (m_heavy ? 0.6f : 1f), Settings.MaxSink.Value);
            if (m_hold) climb = Mathf.Clamp(m_holdPos.y - transform.position.y, -1f, 1f);
            float up = FlightModel.Approach(vel.y, climb, 2f, 6f) - Physics.gravity.y;

            // If we touch something on the way down, we have landed (ground, roof or water).
            m_stalled = climb < -0.4f && vel.y > climb * 0.3f && m_altitude < 6f || climb < -0.4f && Mathf.Abs(vel.y) < 0.05f
                ? m_stalled + dt : 0f;
            if (!m_hold && m_stalled > 1.5f && m_target < m_altitude) { m_grounded = true; return; }

            // Horizontal
            Vector3 wind = Vector3.zero;
            if (crew && EnvMan.instance != null)
                wind = EnvMan.instance.GetWindDir() * EnvMan.instance.GetWindIntensity();
            wind.y = 0f;
            float clear = Mathf.Clamp01((m_altitude - 1f) / 5f);
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float strength = 0f;
            if (m_moder)
            {
                // Tailwind: the wind follows the bow instead of the weather.
                strength = FlightModel.ModerWind(EnvMan.instance != null ? EnvMan.instance.GetWindIntensity() : 0f);
                wind = fwd * strength;
            }
            float drift = Settings.BalloonWind.Value;
            if (m_airship)
            {
                // Without coal the ship drifts slowly with the wind. With a hot engine it holds against it,
                // and with Moder's power the tailwind comes as extra speed below instead.
                float engine = Mathf.Clamp01(Fires[1].Heat * 4f);
                float idle = Settings.AirshipDrift.Value, held = m_moder ? 0f : Settings.AirshipWind.Value;
                drift = idle + (held - idle) * engine;
                if (!m_moder && wind.magnitude > 0.001f)
                    wind = wind.normalized * FlightModel.ModerWind(wind.magnitude);
            }
            Vector3 want = wind * clear * drift;
            float turn = 0f;
            if (m_moder && !m_airship && m_course.magnitude > 0.5f)
                turn = FlightModel.TurnToward(Vector3.SignedAngle(fwd, m_course, Vector3.up) * Mathf.Deg2Rad, 0.35f);
            if (m_airship && crew)
            {
                float power = Gear() * Mathf.Clamp01(Fires[1].Heat * 1.25f);
                float speed = (m_heavy ? Settings.HeavySpeed.Value : Settings.AirshipSpeed.Value) + (power > 0f ? Settings.ModerBonus.Value * strength : 0f);
                want += fwd * power * speed;
                turn = m_ship.GetRudderValue() * TurnRate * Mathf.Deg2Rad
                    * Mathf.Clamp01(0.25f + Mathf.Abs(power));
                if (Fires[1].Heat < 0.03f) turn = 0f;
            }
            if (m_hold) want = Vector3.ProjectOnPlane(m_holdPos - transform.position, Vector3.up);
            if (m_airship && m_castOff < 10f && transform.position.y < m_clearHeight) { want = Vector3.zero; turn = 0f; }
            want = KeepInWorld(want);
            float ax = FlightModel.Approach(vel.x, want.x, 0.6f, 3f);
            float az = FlightModel.Approach(vel.z, want.z, 0.6f, 3f);
            m_body.AddForce(new Vector3(ax, up, az), ForceMode.Acceleration);

            // Just out of a dock or cradle the cloth does not catch on the buildings around it.
            ClothBody.Push(this, m_body, m_castOff > 10f);

            // Keep the hull level, and turn with the rudder. Rudder 0 = hold the course.
            Level(turn);
        }

        /// <summary>
        /// Motorboat: when the airship lies on the water without a lift fire, the propellers still push it as long as the engine is hot.
        /// The game's own boat physics keep it on the waves. Without coal you can only row, as on other ships.
        /// </summary>
        private void Sail()
        {
            if (!m_airship || m_depth < AfloatDepth || Fires[1].Heat < 0.03f) return;
            float power = Gear() * Mathf.Clamp01(Fires[1].Heat * 1.25f);
            if (power == 0f) return;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float speed = Settings.AirshipBoatSpeed.Value * (m_heavy ? 0.75f : 1f);
            if (m_moder && power > 0f)
                speed += Settings.ModerBonus.Value * FlightModel.ModerWind(EnvMan.instance != null ? EnvMan.instance.GetWindIntensity() : 0f);
            float push = FlightModel.Approach(Vector3.Dot(m_body.linearVelocity, fwd), power * speed, 0.6f, 2f);
            m_body.WakeUp();
            // The engine only pushes. The water brakes.
            if (push * power > 0f) m_body.AddForce(fwd * push, ForceMode.Acceleration);
            float rudder = m_ship.GetRudderValue();
            if (Mathf.Abs(rudder) < 0.02f) return;
            float turn = rudder * TurnRate * Mathf.Deg2Rad * Mathf.Clamp01(0.25f + Mathf.Abs(power));
            m_body.AddTorque(Vector3.up * FlightModel.Approach(m_body.angularVelocity.y, turn, 2f, 2f), ForceMode.Acceleration);
        }

        private float TurnRate { get { return Settings.AirshipTurn.Value * (m_heavy ? 0.65f : 1f); } }

        private void Level(float turn)
        {
            Vector3 spin = m_body.angularVelocity;
            Vector3 level = Vector3.Cross(transform.up, Vector3.up) * 6f - new Vector3(spin.x, 0f, spin.z) * 3f;
            level.y = FlightModel.Approach(spin.y, turn, 2f, 2f);
            m_body.AddTorque(level, ForceMode.Acceleration);
        }

        // ---------- Display ----------

        private void Update()
        {
            // Unity turns null fields into empty lists when copying, so the type decides, not null.
            if (!m_airship || m_turbine == null || !Ready()) return;
            // The heat alone turns the turbine wheel. Gears, shaft and propellers engage with the gear.
            float dt = Time.deltaTime;
            m_turbineSpin += (Fires[1].Heat * 540f - m_turbineSpin) * Mathf.Clamp01(dt * 0.8f);
            m_driveSpin += (Gear() * Fires[1].Heat * 900f - m_driveSpin) * Mathf.Clamp01(dt * 1.2f);
            m_turbine.Rotate(0f, m_turbineSpin * dt, 0f, Space.Self);
            m_crown.Rotate(0f, m_driveSpin * 0.4f * dt, 0f, Space.Self);
            m_shaft.Rotate(m_driveSpin * 0.4f * dt, 0f, 0f, Space.Self);
            foreach (Transform t in m_propellers) t.Rotate(0f, 0f, m_driveSpin * dt, Space.Self);
        }

        public string StatusText(int slot)
        {
            if (slot == 1) return "$ls_speed " + m_body.linearVelocity.magnitude.ToString("0") + " m/s";
            string t = m_target < 0f ? "$ls_cold" : Mathf.RoundToInt(m_target) + " m";
            // At one fire you can read the other one, so you know which of them holds the ship back
            if (m_heavy) t += "\n" + ($"$ls_other_fire {Mathf.RoundToInt(Fires[slot == 0 ? 2 : 0].Heat * 100f)}%");
            if (m_moored) t += "  $ls_moored";
            if (m_moder) t += "  $ls_moder";
            return "$ls_alt " + Mathf.Max(0, Mathf.RoundToInt(m_altitude)) + " m -> " + t;
        }
    }
}
