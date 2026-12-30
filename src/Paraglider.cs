// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// How a wing lies in the air, evened out. The player turns in the steps of the physics, a little and then not at all from picture to picture,
    /// and a wing that leaned after that directly would twitch.
    /// </summary>
    public class Attitude
    {
        public float yaw, rate, nose;
        public Attitude(float start) { yaw = start; }

        public void Step(float toYaw, float toNose, float dt)
        {
            if (dt <= 0f) return;
            float part = Mathf.DeltaAngle(yaw, toYaw) * (1f - Mathf.Exp(-9f * dt));
            yaw += part;
            rate += (part / dt - rate) * (1f - Mathf.Exp(-3.5f * dt));
            nose += (toNose - nose) * (1f - Mathf.Exp(-5f * dt));
        }
    }

    /// <summary>
    /// Other mods can make a player taller or shorter. The game keeps what is fastened to a bone at one size,
    /// so the pack takes its size from the bone it hangs on.
    /// </summary>
    public class PackFit : MonoBehaviour
    {
        private const float BoneScale = 95f; // of the skeleton of an ordinary player
        private static readonly AccessTools.FieldRef<Character, GameObject> s_look = AccessTools.FieldRefAccess<Character, GameObject>("m_visual");

        private void Start() { if (transform.parent != null) transform.localScale = Vector3.one / BoneScale; }

        /// <summary>How tall the player is, with 1 as ordinary.</summary>
        public static float Size(Player player)
        {
            GameObject look = s_look(player);
            return look != null ? Mathf.Clamp(look.transform.lossyScale.y / 0.95f, 0.3f, 4f) : 1f;
        }
    }

    /// <summary>In the air under the hang glider the camera moves up and back, and the picture widens with the speed.</summary>
    internal static class GlideCamera
    {
        private static float s_part, s_fast;

        [HarmonyPatch(typeof(GameCamera), "GetCameraPosition")]
        private static class Place
        {
            private static void Postfix(ref Vector3 pos, Quaternion rot)
            {
                Player me = Player.m_localPlayer;
                bool on = me != null && Paraglider.Hanging(me);
                float dt = Time.deltaTime;
                s_part += ((on ? 1f : 0f) - s_part) * (1f - Mathf.Exp(-2.5f * dt));
                s_fast += ((on ? Mathf.Clamp01((me.GetVelocity().magnitude - 12f) / 18f) : 0f) - s_fast) * (1f - Mathf.Exp(-2f * dt));
                if (s_part < 0.002f) return;
                Vector3 move = (Vector3.up * 1.1f - rot * Vector3.forward * 1.8f) * s_part;
                RaycastHit hit;
                if (Physics.SphereCast(pos, 0.35f, move.normalized, out hit, move.magnitude, LayerMask.GetMask("Default", "static_solid", "piece", "terrain", "vehicle"), QueryTriggerInteraction.Ignore))
                    move = move.normalized * hit.distance;
                pos += move;
            }
        }

        /// <summary>The game sets the width of the picture anew each time, so this only adds to it.</summary>
        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        private static class Width
        {
            private static void Postfix(GameCamera __instance)
            {
                if (s_part < 0.002f || !Settings.GlideFov.Value) return;
                Camera eye = __instance.GetComponent<Camera>();
                if (eye != null) eye.fieldOfView = Mathf.Min(110f, eye.fieldOfView + s_part * 5f + s_fast * 14f);
            }
        }
    }

    /// <summary>While somebody glides, the wing decides where the player points and not the game.</summary>
    [HarmonyPatch(typeof(Character), "UpdateRotation")]
    internal static class GlideTurnPatch
    {
        private static bool Prefix(Character __instance, ref float __result)
        {
            if (__instance != Player.m_localPlayer || !Paraglider.IsOpen((Player)__instance)) return true;
            __result = 0f;
            return false;
        }
    }

    /// <summary>
    /// Flying with a wing: the paraglider, slow and forgiving, which you wear as a pack on your back, and the hang glider (see HangGlider),
    /// fast and with a memory of its speed. You steer with your eyes. Each player flies their own, and everyone sees the wings.
    /// </summary>
    public class Paraglider : MonoBehaviour
    {
        public const string Item = "LS_Paraglider";
        private const int None = 0, Para = 1, Hang = 2;
        private const string Key = "ls_glide";
        public static GameObject Template;

        private static readonly AccessTools.FieldRef<Character, float> s_airHeight = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
        private static int s_open;
        private static bool s_wasJump;
        private static float s_angle, s_yaw, s_speed, s_sink, s_changed = -9f, s_still, s_air;

        private readonly Dictionary<Player, Transform> m_shown = new Dictionary<Player, Transform>();
        private readonly Dictionary<Player, Attitude> m_calm = new Dictionary<Player, Attitude>();
        private readonly List<Player> m_gone = new List<Player>();
        private float m_timer;

        public static bool IsOpen(Player player) { return (player == Player.m_localPlayer ? s_open : Shown(player)) != None; }

        /// <summary>Is this player in the air under a hang glider?</summary>
        public static bool Hanging(Player player) { return (player == Player.m_localPlayer ? s_open : Shown(player)) == Hang; }

        private static int Shown(Player player)
        {
            ZNetView nview = player.GetComponent<ZNetView>();
            return nview != null && nview.IsValid() && nview.GetZDO() != null ? nview.GetZDO().GetInt(Key, None) : None;
        }

        private static bool Carries(Player me, int kind)
        {
            if (kind == Hang) return HangGlider.Mine != null;
            string name = AircraftFire.NameOf(Item);
            if (name == null) return false;
            foreach (ItemDrop.ItemData worn in me.GetInventory().GetEquippedItems())
                if (worn.m_shared.m_name == name) return true;
            return false;
        }

        /// <summary>The jump button, read from the same place as the game reads it.</summary>
        public static void Button(Player me, bool jump)
        {
            bool pressed = jump && !s_wasJump;
            s_wasJump = jump;
            if (!pressed || Time.time - s_changed < 0.4f) return;
            if (s_open == Hang)
            {
                if (Time.time - s_changed < 1.2f) return; // a press too many at the edge
                Set(me, None);
                if (HangGlider.Mine != null) HangGlider.Mine.Release();
                return;
            }
            if (s_open != None) { Set(me, None); return; }
            if (s_air < 0.25f || !Free(me)) return;
            int kind = Carries(me, Hang) ? Hang : Carries(me, Para) ? Para : None;
            if (kind == None) return;
            // An ordinary double jump on the ground does not open it.
            if (Low(me, 4f)) return;
            Open(me, kind);
        }

        private static bool Low(Player me, float reach)
        {
            return Physics.Raycast(me.transform.position + Vector3.up * 0.3f, Vector3.down, reach, LayerMask.GetMask("terrain", "piece", "static_solid", "Default", "vehicle"), QueryTriggerInteraction.Ignore);
        }

        private static void Open(Player me, int kind)
        {
            Set(me, kind);
            Vector3 v = me.GetVelocity();
            s_yaw = me.transform.eulerAngles.y;
            s_speed = Mathf.Clamp(kind == Hang ? v.magnitude : new Vector2(v.x, v.z).magnitude, kind == Hang ? 9f : 4f, kind == Hang ? 25f : 14f);
            s_angle = Mathf.Clamp(Mathf.Atan2(v.y, Mathf.Max(2f, new Vector2(v.x, v.z).magnitude)) * Mathf.Rad2Deg, -60f, 0f);
            s_sink = Mathf.Clamp(-v.y, 0f, 25f);
            me.GetSEMan().RemoveStatusEffect(PocketBalloon.EffectName.GetStableHashCode(), true);
            me.Message(MessageHud.MessageType.Center, kind == Hang ? "$ls_hang_start" : "$ls_glide_start");
        }

        private static bool Free(Player me)
        {
            return !me.IsOnGround() && !me.IsSwimming() && !me.IsAttached() && !me.IsDead() && !me.IsTeleporting();
        }

        private static void Set(Player me, int open)
        {
            s_open = open;
            s_changed = Time.time;
            s_still = 0f;
            ZNetView nview = me.GetComponent<ZNetView>();
            if (nview != null && nview.IsValid()) nview.GetZDO().Set(Key, open);
        }

        public static void Glide(Player me, float dt)
        {
            s_air = me.IsOnGround() || me.IsSwimming() ? 0f : s_air + dt;
            // With the hang glider on your shoulders it is enough to run over the edge
            if (s_open == None && s_air > 0.3f && Time.time - s_changed > 1.5f && Carries(me, Hang) && Free(me) && me.GetVelocity().y < 1f && !Low(me, 3f)) Open(me, Hang);
            if (s_open == None) return;
            if (!Free(me) || !Carries(me, s_open)) { Set(me, None); return; }
            Vector3 look = me.GetLookDir();
            float want = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, speed, sink;
            float quick = s_open == Hang ? FlightModel.HangTurn(s_speed) : 75f, forward;
            s_yaw = Mathf.MoveTowardsAngle(s_yaw, want, Mathf.Clamp(Mathf.Abs(Mathf.DeltaAngle(s_yaw, want)) * 1.6f, 0f, quick) * dt);
            if (s_open == Hang)
            {
                FlightModel.Hang(ref s_speed, ref s_angle, FlightModel.HangWish(look.y), Settings.HangCruise.Value, dt);
                forward = s_speed * Mathf.Cos(s_angle * Mathf.Deg2Rad);
                s_sink = -s_speed * Mathf.Sin(s_angle * Mathf.Deg2Rad);
            }
            else
            {
                FlightModel.GlideWish(look.y, Settings.GlideSpeed.Value, Settings.GlideSink.Value, out speed, out sink);
                // The wing takes hold gently, also after a long fall
                forward = s_speed = Mathf.MoveTowards(s_speed, speed, 6f * dt);
                s_sink = Mathf.MoveTowards(s_sink, sink, (s_sink > sink ? 14f : 5f) * dt);
            }
            Vector3 dir = Quaternion.Euler(0f, s_yaw, 0f) * Vector3.forward, wind = Vector3.zero;
            if (EnvMan.instance != null) wind = EnvMan.instance.GetWindDir() * EnvMan.instance.GetWindIntensity() * 3f;
            wind.y = 0f;
            Vector3 v = dir * forward + wind;
            Rigidbody body = me.GetComponent<Rigidbody>();
            Vector3 real = body.linearVelocity;
            // Against a wall or caught in a tree: let go instead of hanging there
            s_still = Time.time - s_changed > 1f && new Vector2(real.x, real.z).magnitude < 0.6f ? s_still + dt : 0f;
            if (s_still > 1.2f) { Set(me, None); return; }
            FlightModel.KeepInWorld(me.transform.position.x, me.transform.position.z, v.x, v.z, out v.x, out v.z);
            body.linearVelocity = new Vector3(v.x, -s_sink, v.z);
            // Through the physics, and never straight on the transform: that would switch off the smoothing between the steps, and everything would stutter
            if (body.interpolation != RigidbodyInterpolation.Interpolate) body.interpolation = RigidbodyInterpolation.Interpolate;
            body.MoveRotation(Quaternion.Euler(0f, s_yaw, 0f));
            // A hard dive into the ground still stings. Pull up before you land.
            float hard = Mathf.Max(0f, s_sink - 8f) + (s_open == Hang ? Mathf.Max(0f, s_speed - 20f) * 0.5f : 0f);
            s_airHeight(me) = me.transform.position.y + (hard > 0f ? Mathf.Min(14f, 4f + hard) : 0f);
        }

        private void Update()
        {
            if (Player.m_localPlayer == null) s_open = None; // logged out in the air
            m_timer += Time.deltaTime;
            if (m_timer > 0.15f) { m_timer = 0f; Refresh(); }
            foreach (KeyValuePair<Player, Transform> pair in m_shown)
            {
                if (pair.Key == null || pair.Value == null) continue;
                Attitude calm;
                if (!m_calm.TryGetValue(pair.Key, out calm)) m_calm[pair.Key] = calm = new Attitude(pair.Key.transform.eulerAngles.y);
                calm.Step(pair.Key.transform.eulerAngles.y, Mathf.Clamp(-pair.Key.GetVelocity().y, 0f, 12f) * 2.2f - 6f, Time.deltaTime);
                Quaternion lean = Quaternion.Euler(calm.nose + Mathf.Sin(Time.time * 1.1f) * 1.5f, calm.yaw, Mathf.Clamp(-calm.rate * 0.45f, -32f, 32f) + Mathf.Sin(Time.time * 1.5f) * 1.5f);
                // It turns around the shoulders, where the lines meet
                pair.Value.position = pair.Key.transform.position + Vector3.up * 1.45f * PackFit.Size(pair.Key);
                pair.Value.rotation = lean;
                // It fills with air over half a second
                pair.Value.localScale = Vector3.MoveTowards(pair.Value.localScale, Vector3.one, Time.deltaTime * 1.8f);
            }
        }

        private void Refresh()
        {
            m_gone.Clear();
            foreach (KeyValuePair<Player, Transform> pair in m_shown) if (pair.Key == null || Shown(pair.Key) != Para) m_gone.Add(pair.Key);
            foreach (Player p in m_gone)
            {
                if (m_shown[p] != null) Destroy(m_shown[p].gameObject);
                m_shown.Remove(p);
                m_calm.Remove(p);
            }
            // Left over from a log-out in the air
            Player me = Player.m_localPlayer;
            if (me != null && s_open == None && Shown(me) != None) me.GetComponent<ZNetView>().GetZDO().Set(Key, None);
            if (Template == null) return;
            foreach (Player p in Player.GetAllPlayers())
            {
                int kind = Shown(p);
                if (m_shown.ContainsKey(p) || kind != Para) continue; // the hang glider is a thing of its own
                GameObject go = Instantiate(Template, p.transform.position + Vector3.up * 1.45f, p.transform.rotation);
                go.transform.localScale = new Vector3(0.25f, 0.4f, 0.4f);
                go.SetActive(true);
                m_shown[p] = go.transform;
            }
        }

        // ---------- Looks ----------

        /// <summary>The wing. The origin is at the shoulders of the player, and it flies towards +z.</summary>
        public static GameObject Wing(Transform parent, Material hull)
        {
            GameObject root = new GameObject("ls_paraglider");
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            if (parent == null) DontDestroyOnLoad(root); // it is made in the main menu and used in the world
            Shapes red = new Shapes(), cream = new Shapes(), lines = new Shapes(), harness = new Shapes();
            const int cells = 15;
            const float radius = 3.7f, high = 4.6f, half = 62f;
            for (int i = 0; i < cells; i++)
            {
                float a = (i - (cells - 1) * 0.5f) / ((cells - 1) * 0.5f) * half, t = Mathf.Abs(a) / half;
                Quaternion q = Quaternion.Euler(0f, 0f, -a);
                Vector3 at = q * new Vector3(0f, radius, 0f) + Vector3.up * (high - radius);
                float chord = 1.75f * Mathf.Sqrt(1f - 0.62f * t * t), wide = 2f * radius * Mathf.Sin(half * 2f / (cells - 1) * 0.5f * Mathf.Deg2Rad) * 1.04f;
                Shapes cell = Mathf.Abs(i - cells / 2) % 4 < 2 ? red : cream;
                // A thick nose and a thin tail, bent like a real wing
                cell.Box(at + q * new Vector3(0f, -0.02f, chord * 0.36f), new Vector3(wide, 0.2f, chord * 0.3f), q * Quaternion.Euler(12f, 0f, 0f));
                cell.Box(at + q * new Vector3(0f, 0.02f, 0.03f), new Vector3(wide, 0.16f, chord * 0.45f), q);
                cell.Box(at + q * new Vector3(0f, -0.05f, -chord * 0.38f), new Vector3(wide, 0.07f, chord * 0.34f), q * Quaternion.Euler(-11f, 0f, 0f));
                if (i % 2 != 0) continue;
                float side = i < cells / 2 ? -1f : i > cells / 2 ? 1f : 0f;
                foreach (float z in new[] { 0.32f, -0.34f })
                    foreach (float s in side == 0f ? new[] { -1f, 1f } : new[] { side })
                        lines.Rope(at + q * new Vector3(0f, -0.08f, chord * z), new Vector3(s * 0.3f, 0.45f, z * 0.3f), 0.011f);
            }
            foreach (int s in new[] { -1, 1 })
            {
                harness.Rope(new Vector3(s * 0.3f, 0.45f, 0.1f), new Vector3(s * 0.2f, 0f, 0.08f), 0.025f);
                harness.Rope(new Vector3(s * 0.3f, 0.45f, -0.1f), new Vector3(s * 0.2f, 0f, -0.12f), 0.025f);
            }
            red.Build("ls_glide_red", root.transform, Plain(hull, new Color(0.58f, 0.13f, 0.10f)));
            cream.Build("ls_glide_cream", root.transform, Plain(hull, new Color(0.88f, 0.80f, 0.62f)));
            lines.Build("ls_glide_lines", root.transform, Shapes.Hemp(hull));
            harness.Build("ls_glide_harness", root.transform, Shapes.Hemp(hull));
            return root;
        }

        /// <summary>
        /// Folded it is a parachute pack. The game fastens whatever is called attach_ and the name of a bone to that bone, so it follows the back.
        /// The origin of the model is the upper end of the spine, with the back at -z.
        /// </summary>
        public static void Pack(GameObject prefab, Material hull)
        {
            for (int i = prefab.transform.childCount - 1; i >= 0; i--)
                if (prefab.transform.GetChild(i).name.StartsWith("attach")) DestroyImmediate(prefab.transform.GetChild(i).gameObject); // the cape it was made from
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            GameObject worn = new GameObject("attach_Spine2");
            worn.transform.SetParent(prefab.transform, false);
            // The bone ends below the shoulders. Lifted so the straps lie on top of them.
            GameObject back = new GameObject("ls_pack_worn");
            back.transform.SetParent(worn.transform, false);
            back.transform.localPosition = new Vector3(0f, 0.13f, -0.015f);
            Rucksack(back.transform, hull, true);
            worn.AddComponent<PackFit>();
            worn.SetActive(false);
            // On the ground it lies on its back
            GameObject lying = new GameObject("ls_pack");
            lying.transform.SetParent(prefab.transform, false);
            lying.transform.localPosition = new Vector3(0f, -0.02f, 0.2f);
            lying.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Rucksack(lying.transform, hull, false);
        }

        public static void Rucksack(Transform parent, Material hull, bool harness)
        {
            Shapes bag = new Shapes(), belts = new Shapes(), metal = new Shapes(), cloth = new Shapes();
            Vector3 mid = new Vector3(0f, -0.19f, -0.25f);
            // The bag, fuller in the middle than at the edges
            bag.Box(mid, new Vector3(0.40f, 0.42f, 0.15f), Quaternion.identity);
            bag.Box(mid + new Vector3(0f, -0.01f, -0.03f), new Vector3(0.34f, 0.36f, 0.19f), Quaternion.identity);
            bag.Box(mid + new Vector3(0f, -0.02f, -0.06f), new Vector3(0.25f, 0.27f, 0.18f), Quaternion.identity);
            // The flap over the top and down the outside
            bag.Box(mid + new Vector3(0f, 0.215f, -0.02f), new Vector3(0.42f, 0.035f, 0.21f), Quaternion.Euler(-8f, 0f, 0f));
            bag.Box(mid + new Vector3(0f, 0.12f, -0.145f), new Vector3(0.36f, 0.2f, 0.03f), Quaternion.Euler(-9f, 0f, 0f));
            // The wing sticks out in a roll at the bottom and a little at the sides of the flap
            Vector2[] roll = { new Vector2(0.01f, -0.27f), new Vector2(0.075f, -0.27f), new Vector2(0.09f, -0.2f), new Vector2(0.09f, 0.2f), new Vector2(0.075f, 0.27f), new Vector2(0.01f, 0.27f) };
            Shapes round = new Shapes().Lathe(roll, true, Vector3.zero, 10, false);
            foreach (int s in new[] { -1, 1 })
            {
                cloth.Box(mid + new Vector3(s * 0.19f, 0.17f, -0.03f), new Vector3(0.06f, 0.06f, 0.13f), Quaternion.Euler(0f, 0f, s * 20f));
                // Two belts around bag and roll, with bronze buckles
                float x = s * 0.1f;
                Belt(belts, mid + new Vector3(x, 0.24f, 0.05f), mid + new Vector3(x, 0.235f, -0.14f), 0.045f);
                Belt(belts, mid + new Vector3(x, 0.235f, -0.14f), mid + new Vector3(x, 0.0f, -0.175f), 0.045f);
                Belt(belts, mid + new Vector3(x, 0.0f, -0.175f), mid + new Vector3(x, -0.24f, -0.15f), 0.045f);
                Belt(belts, mid + new Vector3(x, -0.24f, -0.15f), mid + new Vector3(x, -0.36f, -0.06f), 0.045f);
                Belt(belts, mid + new Vector3(x, -0.36f, -0.06f), mid + new Vector3(x, -0.3f, 0.06f), 0.045f);
                metal.Box(mid + new Vector3(x, 0.0f, -0.185f), new Vector3(0.07f, 0.06f, 0.02f), Quaternion.identity);
            }
            GameObject rolled = round.Build("ls_pack_roll", parent, Plain(hull, new Color(0.62f, 0.14f, 0.11f)));
            rolled.transform.localPosition = mid + new Vector3(0f, -0.27f, -0.04f);
            rolled.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            if (harness)
            {
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3[] way = { new Vector3(s * 0.12f, -0.02f, -0.2f), new Vector3(s * 0.135f, 0.085f, -0.08f), new Vector3(s * 0.14f, 0.09f, 0.04f), new Vector3(s * 0.135f, 0f, 0.15f),
                        new Vector3(s * 0.13f, -0.16f, 0.185f), new Vector3(s * 0.17f, -0.3f, 0.14f), new Vector3(s * 0.205f, -0.35f, 0f), new Vector3(s * 0.17f, -0.36f, -0.18f) };
                    for (int i = 1; i < way.Length; i++) Belt(belts, way[i - 1], way[i], 0.055f);
                }
                Belt(belts, new Vector3(-0.13f, -0.13f, 0.187f), new Vector3(0.13f, -0.13f, 0.187f), 0.045f);
                metal.Box(new Vector3(0f, -0.13f, 0.197f), new Vector3(0.075f, 0.07f, 0.018f), Quaternion.identity);
                // The handle to pull
                Vector3 pull = new Vector3(0.135f, -0.06f, 0.195f);
                cloth.Box(pull, new Vector3(0.075f, 0.035f, 0.035f), Quaternion.Euler(0f, 0f, 12f));
                metal.Rope(pull, new Vector3(0.135f, 0f, 0.165f), 0.006f);
            }
            bag.Build("ls_pack_bag", parent, Shapes.Leather(hull, new Color(0.40f, 0.28f, 0.17f)));
            belts.Build("ls_pack_belts", parent, Shapes.Leather(hull, new Color(0.20f, 0.13f, 0.08f)));
            metal.Build("ls_pack_buckles", parent, Plain(hull, new Color(0.62f, 0.42f, 0.20f)));
            cloth.Build("ls_pack_cloth", parent, Plain(hull, new Color(0.62f, 0.14f, 0.11f)));
        }

        /// <summary>A flat strip of leather from one place to the next.</summary>
        private static void Belt(Shapes belts, Vector3 a, Vector3 b, float width)
        {
            Vector3 dir = b - a;
            Vector3 side = Vector3.right - dir * (Vector3.Dot(Vector3.right, dir) / dir.sqrMagnitude);
            Quaternion rot = Mathf.Abs(dir.x) > 0.8f * dir.magnitude ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.LookRotation(dir, Vector3.Cross(dir, side));
            Vector3 size = Mathf.Abs(dir.x) > 0.8f * dir.magnitude ? new Vector3(0.016f, width, dir.magnitude) : new Vector3(width, 0.016f, dir.magnitude + 0.012f);
            belts.Box((a + b) * 0.5f, size, rot);
        }

        /// <summary>The hang glider: wolf pelts over a wooden frame with silver joints, and a bar to hold on to. The origin is at the hips of the pilot.</summary>
        public static GameObject Delta(Transform parent, Material hull)
        {
            GameObject root = new GameObject("ls_hangglider");
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            if (parent == null) DontDestroyOnLoad(root);
            Shapes sail = new Shapes(), fringe = new Shapes(), silver = new Shapes(), frame = new Shapes().Slender(), lines = new Shapes();
            const float keel = 1.25f, front = 1.9f, back = -1.5f, tipX = 4.5f, tipZ = -1.75f, tipY = 1.45f;
            Vector3 nose = new Vector3(0f, keel, front);
            const int across = 12, along = 6;
            foreach (int s in new[] { -1, 1 })
            {
                // Point u out along the wing, v from the leading edge to the trailing edge. The cloth billows between keel and tube.
                System.Func<float, float, Vector3> at = (u, v) =>
                {
                    float lead = Mathf.Lerp(front, tipZ, u), trail = Mathf.Lerp(back, tipZ - 0.3f, u) + Mathf.Sin(u * Mathf.PI) * 0.45f;
                    float z = Mathf.Lerp(lead, trail, v), rise = Mathf.Sin(u * Mathf.PI) * 0.34f * Mathf.Sin(Mathf.Clamp01(v * 0.75f + 0.15f) * Mathf.PI);
                    return new Vector3(s * u * tipX, Mathf.Lerp(keel, tipY, u) + rise + 0.03f, z);
                };
                Vector3[,] p = new Vector3[across + 1, along + 1];
                for (int i = 0; i <= across; i++)
                    for (int j = 0; j <= along; j++) p[i, j] = at(i / (float)across, j / (float)along);
                sail.Sheet(p);
                // The shaggy ends of the pelts hang out behind the wing
                const int tufts = 44;
                Vector3[,] hair = new Vector3[tufts + 1, 2];
                for (int i = 0; i <= tufts; i++)
                {
                    Vector3 end = at(i / (float)tufts, 1f);
                    hair[i, 0] = end;
                    hair[i, 1] = end + new Vector3(0f, -0.05f, i % 2 == 0 ? -0.03f : -0.12f - 0.05f * (i * 7 % 4));
                }
                fringe.Sheet(hair);
                Vector3 tip = new Vector3(s * tipX, tipY, tipZ), cross = new Vector3(s * 2.35f, 1.33f, 0f);
                frame.Rope(nose, tip, 0.045f);
                frame.Rope(new Vector3(0f, keel - 0.05f, 0.1f), cross, 0.04f);
                // The control frame in front of the chest
                Vector3 top = new Vector3(0f, keel, 0.35f), grip = new Vector3(s * 0.62f, -0.12f, 0.62f);
                frame.Rope(top, grip, 0.03f);
                lines.Rope(grip, cross, 0.01f);
                lines.Rope(grip, nose, 0.01f);
                lines.Rope(grip, new Vector3(0f, keel, back), 0.01f);
                lines.Rope(new Vector3(0f, keel + 0.75f, 0.1f), cross, 0.01f);
                // Silver where the poles meet, and rings along them
                silver.Rope(Vector3.Lerp(tip, nose, 0.035f), Vector3.LerpUnclamped(tip, nose, -0.02f), 0.065f);
                foreach (float k in new[] { 0.3f, 0.62f }) silver.Rope(Vector3.Lerp(nose, tip, k), Vector3.Lerp(nose, tip, k + 0.018f), 0.062f);
                silver.Rope(Vector3.Lerp(cross, top, 0.06f), cross, 0.06f);
                silver.Rope(grip + (top - grip).normalized * 0.12f, grip, 0.045f);
                silver.Rope(new Vector3(s * 0.5f, -0.12f, 0.62f), new Vector3(s * 0.68f, -0.12f, 0.62f), 0.045f);
                silver.Rope(nose, Vector3.Lerp(nose, tip, 0.05f), 0.07f);
                // Harness from the keel to the hips
                lines.Rope(new Vector3(0f, keel, 0f), new Vector3(s * 0.2f, 0.12f, -0.12f), 0.02f);
                lines.Rope(new Vector3(0f, keel, 0f), new Vector3(s * 0.2f, 0.12f, 0.35f), 0.02f);
            }
            frame.Rope(nose, new Vector3(0f, keel, back - 0.25f), 0.05f);
            frame.Rope(new Vector3(-0.64f, -0.12f, 0.62f), new Vector3(0.64f, -0.12f, 0.62f), 0.03f);
            frame.Rope(new Vector3(0f, keel, 0.1f), new Vector3(0f, keel + 0.75f, 0.1f), 0.03f);
            lines.Rope(new Vector3(0f, keel + 0.75f, 0.1f), nose, 0.01f);
            lines.Rope(new Vector3(0f, keel + 0.75f, 0.1f), new Vector3(0f, keel, back), 0.01f);
            silver.Rope(nose + new Vector3(0f, 0f, 0.09f), nose - new Vector3(0f, 0f, 0.22f), 0.08f);
            silver.Rope(new Vector3(0f, keel, back - 0.27f), new Vector3(0f, keel, back - 0.12f), 0.07f);
            silver.Rope(new Vector3(0f, keel + 0.68f, 0.1f), new Vector3(0f, keel + 0.8f, 0.1f), 0.045f);
            Material pelt = Shapes.Pelts(hull);
            sail.FlatUv(0.28f).Build("ls_hang_sail", root.transform, pelt);
            fringe.FlatUv(0.28f).Build("ls_hang_fringe", root.transform, pelt);
            silver.Build("ls_hang_silver", root.transform, Shapes.Silver(hull));
            frame.Build("ls_hang_frame", root.transform, Shapes.Planks(hull));
            lines.Build("ls_hang_lines", root.transform, Shapes.Hemp(hull));
            return root;
        }

        private static Material Plain(Material hull, Color c) { return Shapes.Cloth(hull, c, c, 2, false, 32); }
    }

    [HarmonyPatch(typeof(Player), "SetControls")]
    internal static class GlideButtonPatch
    {
        private static void Prefix(Player __instance, bool jump)
        {
            if (__instance == Player.m_localPlayer) Paraglider.Button(__instance, jump);
        }
    }
}
