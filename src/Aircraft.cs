// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Ligger oven på et almindeligt skib. Spillets egen Ship-kode slipper skroget, når det er
    /// løftet fri af vandet, og så er det kræfterne herfra, der flyver det.
    /// Kun den maskine, der ejer objektet på netværket, regner fysik. De andre læser fra ZDO.
    /// </summary>
    public class Aircraft : MonoBehaviour
    {
        public bool m_airship;
        public Transform m_rig;
        public AircraftFire[] m_fires;
        public Transform[] m_propellers;
        public Transform m_turbine, m_crown, m_shaft;
        private float m_turbineSpin, m_driveSpin;
        public Collider[] m_oldHull;   // tømmerflådens egne flader, som kurven erstatter

        public readonly FireModel[] Fires = { new FireModel(), new FireModel() };

        private static readonly string[] FuelKey = { "ls_fuel0", "ls_fuel1" };
        private static readonly string[] HeatKey = { "ls_heat0", "ls_heat1" };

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

        /// <summary>Fast id, der følger fartøjet i verdenens gemte data.</summary>
        public string Id { get; private set; }
        private readonly WaterVolume[] m_waterCache = new WaterVolume[2];
        private bool m_moder;
        private Vector3 m_course;      // hvor Moders vind skal blæse ballonen hen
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

        private float MaxAltitude { get { return m_airship ? Settings.AirshipMaxAlt.Value : Settings.BalloonMaxAlt.Value; } }

        // ---------- Placering ----------

        private void PlaceOnDeck()
        {
            // Karvens mål er kendte, så dens rig er tegnet direkte i skibets koordinater.
            float deck = m_airship ? 0.01f : DeckHeight(0f, 0f);
            m_rig.localPosition = new Vector3(0f, m_airship ? 0f : deck, 0f);
            if (m_oldHull != null)
                foreach (Collider c in m_oldHull) if (c != null) c.enabled = false;
            for (int i = 0; i < m_fires.Length; i++)
            {
                Vector3 p = !m_airship ? Settings.BalloonFirePos.Value
                    : i == 0 ? Settings.AirshipFirePos.Value : Settings.AirshipEnginePos.Value;
                m_fires[i].transform.localPosition = new Vector3(p.x, deck + p.y + PrefabBuilder.Plinth, p.z);
            }
        }

        /// <summary>Finder dækkets højde ved at skyde en stråle ned på skibets egne kollisionsflader.</summary>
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

        // ---------- Bål ----------

        public void RequestAdd(int slot) { if (Ready()) m_nview.InvokeRPC("LS_AddFuel", slot); }
        public void RequestRake(int slot) { if (Ready()) m_nview.InvokeRPC("LS_Rake", slot); }

        private void RPC_AddFuel(long sender, int slot) { ChangeFuel(slot, 1f); }

        /// <summary>Hele stykker går tilbage til spilleren. Det sidste, der allerede brænder, er tabt.</summary>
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

        // ---------- Fortøjning ----------

        private bool m_moored;
        private Vector3 m_berth;
        private float m_berthYaw, m_moorPoll, m_noDock, m_castOff = 100f;
        private bool m_fromAbove;
        private float m_clearHeight;
        private Vector3 m_leftBerth = Vector3.one * 1e6f;

        /// <summary>Lagt i en vugge. Så tager hverken skib eller vugge skade.</summary>
        public bool InCradle { get { return m_moored && m_fromAbove; } }

        public bool Moored { get { return m_moored; } }

        public bool IsMooredAt(SkyDock dock)
        {
            return m_moored && (m_airship || !dock.m_cradle) && Vector3.Distance(dock.Berth(m_airship), m_berth) < 0.5f;
        }

        public void RequestMoor(SkyDock dock)
        {
            if (Ready()) m_nview.InvokeRPC("LS_Moor", dock.Berth(m_airship), new Vector3(dock.BerthYaw(this), dock.m_cradle ? 1f : 0f, 0f));
        }

        public void RequestCastOff() { if (Ready()) m_nview.InvokeRPC("LS_CastOff"); }

        /// <param name="how">x = retning, y = 1 når pladsen nås oppefra.</param>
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
            m_ship.Stop(); // roret kan slippes
            Player me = Player.m_localPlayer;
            if (me != null && m_ship.IsPlayerInBoat(me)) me.Message(MessageHud.MessageType.Center, "$ls_cradle_pull");
        }

        private void RPC_CastOff(long sender) { if (m_nview.IsOwner()) CastOff(); }

        private void CastOff()
        {
            m_nview.GetZDO().Set("ls_moored", false);
            // Ud af en vugge skal det først lodret op, så skroget går fri af bjælker og dæk.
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

        /// <summary>I høj fart flyver man forbi. I laveste gear, eller når det daler, griber vuggen fat.</summary>
        public bool SlowEnough { get { return Mathf.Abs(Gear()) < 0.4f && m_body.linearVelocity.magnitude < 9f; } }

        public bool Crewed { get { return m_ship != null && m_ship.HasPlayerOnboard(); } }

        /// <summary>Kommer luftskibet langsomt ind over en ledig vugge, trækker den det til sig og retter det ind.</summary>
        private void FindCradle(float dt)
        {
            m_castOff += dt;
            if ((transform.position - m_leftBerth).magnitude > 15f || m_castOff > 60f) m_leftBerth = Vector3.one * 1e6f; // fri af vuggen, den lagde fra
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
        /// Holder fartøjet ved dokken uden brændsel. Det lægger selv fra, når nogen er om bord og ilden kan
        /// bære det: ballonen når bålet er varmt nok, luftskibet når det sættes i gear.
        /// </summary>
        private void FlyMoored(float dt, bool crew)
        {
            m_grounded = false;
            m_checkedStart = true;
            bool dock = false;
            foreach (SkyDock d in SkyDock.All) if (IsMooredAt(d)) { dock = true; break; }
            // Dokken kan ligge i en zone, der ikke er hentet. Så bliver fartøjet hængende, til man ved, at den er væk.
            m_noDock = dock || Player.m_localPlayer == null ? 0f : m_noDock + dt;
            if (m_noDock > 5f && !ZNetScene.instance.IsAreaReady(m_berth)) m_noDock = 0f;
            bool lift = crew && Fires[0].Burning && m_target >= m_altitude;
            // Mens vuggen trækker, tæller kun høj fart som en fortrydelse.
            bool pulled = m_fromAbove && Vector3.Distance(transform.position, m_berth) > 0.5f;
            if (m_noDock > 5f || lift && (m_airship ? Mathf.Abs(Gear()) > (pulled ? 0.5f : 0f) : m_target > m_altitude + 2f)) { CastOff(); return; }

            Quaternion berth = Quaternion.Euler(0f, m_berthYaw, 0f);
            Vector3 away = berth * (m_airship ? Vector3.right : Vector3.forward), d3 = m_berth - transform.position;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float turn = Vector3.SignedAngle(fwd, berth * Vector3.forward, Vector3.up);
            // Vent over vuggen, til skibet også vender rigtigt.
            Vector3 want, vel = m_body.linearVelocity;
            if (m_fromAbove) FlightModel.Settle(d3.x, d3.y, d3.z, Mathf.Clamp((Mathf.Abs(turn) - 2f) * 0.5f, 0f, 2.5f), out want.x, out want.y, out want.z);
            else FlightModel.Moor(d3.x, d3.y, d3.z, away.x, away.y, away.z, 0.3f, 1f, out want.x, out want.y, out want.z);
            m_body.WakeUp();
            m_body.AddForce(new Vector3(FlightModel.Approach(vel.x, want.x, 3f, 5f),
                FlightModel.Approach(vel.y, want.y, 3f, 5f) - Physics.gravity.y, FlightModel.Approach(vel.z, want.z, 3f, 5f)), ForceMode.Acceleration);
            Level(FlightModel.TurnToward(turn * Mathf.Deg2Rad, 0.5f));
        }

        // ---------- Moders kraft ----------

        private void RPC_Course(long sender, Vector3 dir)
        {
            dir.y = 0f;
            if (m_nview.IsOwner() && dir.magnitude > 0.1f) m_course = dir.normalized;
        }

        /// <summary>
        /// Ballonen har intet ror, så den, der har Moders kraft, peger vinden ud med blikket.
        /// Kigger man ned på bålet eller i kisten, holdes den sidste kurs.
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

        // ---------- Flyvning ----------

        /// <summary>Dækket ligger højst så langt over vandet, når skroget flyder.</summary>
        private const float AfloatDepth = -0.9f;

        /// <summary>Gear som på et skib: -0,3 bak, 0 stop, op til 1 fuld fart.</summary>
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
            // Samme kald som spillet selv bruger til at give skibe medvind.
            m_moder = crew && m_ship.IsWindControllActive();
            if (m_moder) SendCourse(dt);
            else m_course = Vector3.zero;
            MeasureAltitude(dt);
            // Uden folk om bord går fartøjet ned og venter på stedet.
            m_target = crew ? FlightModel.TargetAltitude(Fires[0].Heat, MaxAltitude) : -1f;
            m_moorPoll += dt;
            if (!owner && m_moorPoll > 0.5f) { m_moorPoll = 0f; ReadMooring(); }
            if (!owner)
            {
                // Andre maskiner regner ikke fysik, men skal vide, om det flyver, for at huske passagerer.
                m_grounded = !m_moored && (m_altitude < 2f || m_depth > AfloatDepth);
                m_checkedStart = false;
                return;
            }

            BurnFires(dt, crew);
            m_saveTimer += dt;
            if (m_saveTimer > 0.5f) { m_saveTimer = 0f; Save(); }
            if (m_moored) { FlyMoored(dt, crew); return; }
            FindCradle(dt);

            // Bliver verdenen hentet, mens fartøjet hænger i luften, skal det flyve videre og ikke falde ned.
            if (!m_checkedStart)
            {
                m_checkedStart = true;
                m_grounded = m_altitude < 2f || m_depth > AfloatDepth;
                m_hold = !m_grounded && !crew;
                m_holdTimer = 0f;
                m_holdPos = transform.position;
            }
            // Ligger det på vandet uden opdrift, overtager spillets egen bådfysik, så det følger bølgerne.
            else if (!m_grounded && m_target < 0f && m_depth > AfloatDepth) m_grounded = true;

            // Hentet i luften: hæng helt stille, til besætningen er tilbage, dog højst et halvt minut.
            if (m_hold)
            {
                if (Player.m_localPlayer != null) m_holdTimer += dt;
                // Venter ingen på at komme om bord igen, daler det med det samme.
                if (crew || m_holdTimer > 30f || m_holdTimer > 2f && !SafeLogout.Expects(this)) m_hold = false;
            }

            if (m_grounded)
            {
                // Uden et brændende bål letter den aldrig, heller ikke på restvarme.
                if (!Fires[0].Burning || m_target < 0f || m_target < m_altitude + 0.5f)
                {
                    if (crew) Sail();
                    return;
                }
                m_grounded = false;
                m_stalled = 0f;
            }
            Fly(dt, crew);
        }

        /// <summary>Alle maskiner måler selv. Bølgerne er ens hos alle, så det skal ikke sendes over nettet.</summary>
        private void CheckWater(float dt)
        {
            m_waterTimer += dt;
            if (m_waterTimer < 0.2f) return;
            for (int i = 0; i < m_fires.Length; i++)
            {
                // Vandet skal ind over kurvens kant eller rælingen, før det når ilden.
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
            float max = Settings.MaxFuel.Value, warm = Settings.HeatSeconds.Value;
            if (!crew)
            {
                // Bål med brændsel holder pause, når ingen er om bord. Tomme og våde bål bliver kolde.
                for (int i = 0; i < m_fires.Length; i++)
                    if (!Fires[i].Burning) Fires[i].Step(dt, max, 1f, 0f, warm);
                return;
            }
            Fires[0].Step(dt, max, Settings.LiftBurn.Value, 1f, warm);
            // Motoren gløder på lavt blus i frigear.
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

        /// <summary>Spillets hav løber ud over kanten ved 10.420 m. Fartøjet stopper før og skubbes roligt tilbage.</summary>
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

            // Lodret
            float climb = FlightModel.WantedClimb(m_altitude, m_target, Settings.MaxClimb.Value, Settings.MaxSink.Value);
            if (m_hold) climb = Mathf.Clamp(m_holdPos.y - transform.position.y, -1f, 1f);
            float up = FlightModel.Approach(vel.y, climb, 2f, 6f) - Physics.gravity.y;

            // Rører vi noget på vej ned, er vi landet (jord, tag eller vand).
            m_stalled = climb < -0.4f && vel.y > climb * 0.3f && m_altitude < 6f || climb < -0.4f && Mathf.Abs(vel.y) < 0.05f
                ? m_stalled + dt : 0f;
            if (!m_hold && m_stalled > 1.5f && m_target < m_altitude) { m_grounded = true; return; }

            // Vandret
            Vector3 wind = Vector3.zero;
            if (crew && EnvMan.instance != null)
                wind = EnvMan.instance.GetWindDir() * EnvMan.instance.GetWindIntensity();
            wind.y = 0f;
            float clear = Mathf.Clamp01((m_altitude - 1f) / 5f);
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float strength = 0f;
            if (m_moder)
            {
                // Medvind: vinden følger stævnen i stedet for vejret.
                strength = FlightModel.ModerWind(EnvMan.instance != null ? EnvMan.instance.GetWindIntensity() : 0f);
                wind = fwd * strength;
            }
            float drift = Settings.BalloonWind.Value;
            if (m_airship)
            {
                // Uden kul driver skibet langsomt med vinden. Med varm motor holder det igen,
                // og med Moders kraft kommer medvinden i stedet som ekstra fart nedenfor.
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
                float speed = Settings.AirshipSpeed.Value + (power > 0f ? Settings.ModerBonus.Value * strength : 0f);
                want += fwd * power * speed;
                turn = m_ship.GetRudderValue() * Settings.AirshipTurn.Value * Mathf.Deg2Rad
                    * Mathf.Clamp01(0.25f + Mathf.Abs(power));
                if (Fires[1].Heat < 0.03f) turn = 0f;
            }
            if (m_hold) want = Vector3.ProjectOnPlane(m_holdPos - transform.position, Vector3.up);
            if (m_airship && m_castOff < 10f && transform.position.y < m_clearHeight) { want = Vector3.zero; turn = 0f; }
            want = KeepInWorld(want);
            float ax = FlightModel.Approach(vel.x, want.x, 0.6f, 3f);
            float az = FlightModel.Approach(vel.z, want.z, 0.6f, 3f);
            m_body.AddForce(new Vector3(ax, up, az), ForceMode.Acceleration);

            // Hold skroget vandret, og drej efter roret. Rør 0 = kursen holdes.
            Level(turn);
        }

        /// <summary>
        /// Motorbåd: ligger luftskibet på vandet uden løftebål, skubber propellerne det stadig frem, så længe motoren er varm.
        /// Spillets egen bådfysik holder det oppe på bølgerne. Uden kul kan man kun ro, som på andre skibe.
        /// </summary>
        private void Sail()
        {
            if (!m_airship || m_depth < AfloatDepth || Fires[1].Heat < 0.03f) return;
            float power = Gear() * Mathf.Clamp01(Fires[1].Heat * 1.25f);
            if (power == 0f) return;
            Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float speed = Settings.AirshipBoatSpeed.Value;
            if (m_moder && power > 0f)
                speed += Settings.ModerBonus.Value * FlightModel.ModerWind(EnvMan.instance != null ? EnvMan.instance.GetWindIntensity() : 0f);
            float push = FlightModel.Approach(Vector3.Dot(m_body.linearVelocity, fwd), power * speed, 0.6f, 2f);
            m_body.WakeUp();
            // Motoren skubber kun. Vandet bremser.
            if (push * power > 0f) m_body.AddForce(fwd * push, ForceMode.Acceleration);
            float rudder = m_ship.GetRudderValue();
            if (Mathf.Abs(rudder) < 0.02f) return;
            float turn = rudder * Settings.AirshipTurn.Value * Mathf.Deg2Rad * Mathf.Clamp01(0.25f + Mathf.Abs(power));
            m_body.AddTorque(Vector3.up * FlightModel.Approach(m_body.angularVelocity.y, turn, 2f, 2f), ForceMode.Acceleration);
        }

        private void Level(float turn)
        {
            Vector3 spin = m_body.angularVelocity;
            Vector3 level = Vector3.Cross(transform.up, Vector3.up) * 6f - new Vector3(spin.x, 0f, spin.z) * 3f;
            level.y = FlightModel.Approach(spin.y, turn, 2f, 2f);
            m_body.AddTorque(level, ForceMode.Acceleration);
        }

        // ---------- Visning ----------

        private void Update()
        {
            // Unity laver tomme felter om til tomme lister ved kopiering, så typen afgør det, ikke null.
            if (!m_airship || m_turbine == null || !Ready()) return;
            // Vingehjulet drejer af varmen alene. Tandhjul, aksel og propeller kobles til med gearet.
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
            if (m_moored) t += "  $ls_moored";
            if (m_moder) t += "  $ls_moder";
            return "$ls_alt " + Mathf.Max(0, Mathf.RoundToInt(m_altitude)) + " m -> " + t;
        }
    }
}
