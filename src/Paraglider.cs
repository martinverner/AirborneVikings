// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// A wing of cloth that you carry with you. Jump again in the air to open it, and steer with your eyes:
    /// look to the side to turn, down to dive. Each player flies their own, and everyone sees the wings.
    /// </summary>
    public class Paraglider : MonoBehaviour
    {
        public const string Item = "LS_Paraglider";
        private const string Key = "ls_glide";
        public static GameObject Template;

        private static readonly AccessTools.FieldRef<Character, float> s_airHeight = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");
        private static bool s_open, s_wasJump;
        private static float s_yaw, s_speed, s_sink, s_changed = -9f, s_still, s_air;

        private readonly Dictionary<Player, Transform> m_shown = new Dictionary<Player, Transform>();
        private readonly Dictionary<Player, float> m_lastYaw = new Dictionary<Player, float>();
        private readonly List<Player> m_gone = new List<Player>();
        private float m_timer;

        public static bool IsOpen(Player player) { return player == Player.m_localPlayer ? s_open : Shown(player); }

        private static bool Shown(Player player)
        {
            ZNetView nview = player.GetComponent<ZNetView>();
            return nview != null && nview.IsValid() && nview.GetZDO() != null && nview.GetZDO().GetBool(Key, false);
        }

        private static bool Carries(Player me)
        {
            string name = AircraftFire.NameOf(Item);
            return name != null && me.GetInventory().CountItems(name) > 0;
        }

        /// <summary>The jump button, read from the same place as the game reads it.</summary>
        public static void Button(Player me, bool jump)
        {
            bool pressed = jump && !s_wasJump;
            s_wasJump = jump;
            if (!pressed || Time.time - s_changed < 0.4f) return;
            if (s_open) { Set(me, false); return; }
            if (s_air < 0.25f || !Free(me) || !Carries(me)) return;
            // An ordinary double jump on the ground does not open it.
            if (Physics.Raycast(me.transform.position + Vector3.up * 0.3f, Vector3.down, 4f, LayerMask.GetMask("terrain", "piece", "static_solid", "Default", "vehicle"), QueryTriggerInteraction.Ignore)) return;
            Set(me, true);
            Vector3 v = me.GetVelocity();
            s_yaw = me.transform.eulerAngles.y;
            s_speed = Mathf.Clamp(new Vector2(v.x, v.z).magnitude, 4f, 14f);
            s_sink = Mathf.Clamp(-v.y, 0f, 25f);
            me.GetSEMan().RemoveStatusEffect(PocketBalloon.EffectName.GetStableHashCode(), true);
            me.Message(MessageHud.MessageType.Center, "$ls_glide_start");
        }

        private static bool Free(Player me)
        {
            return !me.IsOnGround() && !me.IsSwimming() && !me.IsAttached() && !me.IsDead() && !me.IsTeleporting();
        }

        private static void Set(Player me, bool open)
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
            if (!s_open) return;
            if (!Free(me) || !Carries(me)) { Set(me, false); return; }
            Vector3 look = me.GetLookDir();
            float want = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, speed, sink;
            s_yaw = Mathf.MoveTowardsAngle(s_yaw, want, Mathf.Clamp(Mathf.Abs(Mathf.DeltaAngle(s_yaw, want)) * 1.6f, 0f, 75f) * dt);
            FlightModel.GlideWish(look.y, Settings.GlideSpeed.Value, Settings.GlideSink.Value, out speed, out sink);
            // The wing takes hold gently, also after a long fall
            s_speed = Mathf.MoveTowards(s_speed, speed, 6f * dt);
            s_sink = Mathf.MoveTowards(s_sink, sink, (s_sink > sink ? 14f : 5f) * dt);
            Vector3 dir = Quaternion.Euler(0f, s_yaw, 0f) * Vector3.forward, wind = Vector3.zero;
            if (EnvMan.instance != null) wind = EnvMan.instance.GetWindDir() * EnvMan.instance.GetWindIntensity() * 3f;
            wind.y = 0f;
            Vector3 v = dir * s_speed + wind;
            Rigidbody body = me.GetComponent<Rigidbody>();
            Vector3 real = body.linearVelocity;
            // Against a wall or caught in a tree: let go instead of hanging there
            s_still = Time.time - s_changed > 1f && new Vector2(real.x, real.z).magnitude < 0.6f ? s_still + dt : 0f;
            if (s_still > 1.2f) { Set(me, false); return; }
            FlightModel.KeepInWorld(me.transform.position.x, me.transform.position.z, v.x, v.z, out v.x, out v.z);
            body.linearVelocity = new Vector3(v.x, -s_sink, v.z);
            me.transform.rotation = Quaternion.Euler(0f, s_yaw, 0f);
            s_airHeight(me) = me.transform.position.y + (s_sink > 9f ? 6f : 0f); // a hard dive into the ground still stings a little
        }

        private void Update()
        {
            if (Player.m_localPlayer == null && s_open) s_open = false; // logged out in the air
            m_timer += Time.deltaTime;
            if (m_timer > 0.15f) { m_timer = 0f; Refresh(); }
            foreach (KeyValuePair<Player, Transform> pair in m_shown)
            {
                if (pair.Key == null || pair.Value == null) continue;
                float yaw = pair.Key.transform.eulerAngles.y, last;
                if (!m_lastYaw.TryGetValue(pair.Key, out last)) last = yaw;
                m_lastYaw[pair.Key] = yaw;
                float rate = Time.deltaTime > 0f ? Mathf.DeltaAngle(last, yaw) / Time.deltaTime : 0f, fall = Mathf.Clamp(-pair.Key.GetVelocity().y, 0f, 12f);
                Quaternion lean = Quaternion.Euler(fall * 2.2f - 6f + Mathf.Sin(Time.time * 1.1f) * 1.5f, yaw, Mathf.Clamp(-rate * 0.45f, -32f, 32f) + Mathf.Sin(Time.time * 1.5f) * 1.5f);
                // It turns around the shoulders, where the lines meet
                pair.Value.position = pair.Key.transform.position + Vector3.up * 1.45f;
                pair.Value.rotation = Quaternion.Slerp(pair.Value.rotation, lean, Mathf.Clamp01(Time.deltaTime * 4f));
                // It fills with air over half a second
                pair.Value.localScale = Vector3.MoveTowards(pair.Value.localScale, Vector3.one, Time.deltaTime * 1.8f);
            }
        }

        private void Refresh()
        {
            m_gone.Clear();
            foreach (KeyValuePair<Player, Transform> pair in m_shown) if (pair.Key == null || !Shown(pair.Key)) m_gone.Add(pair.Key);
            foreach (Player p in m_gone)
            {
                if (m_shown[p] != null) Destroy(m_shown[p].gameObject);
                m_shown.Remove(p);
                m_lastYaw.Remove(p);
            }
            // Left over from a log-out in the air
            Player me = Player.m_localPlayer;
            if (me != null && !s_open && Shown(me)) me.GetComponent<ZNetView>().GetZDO().Set(Key, false);
            if (Template == null) return;
            foreach (Player p in Player.GetAllPlayers())
            {
                if (m_shown.ContainsKey(p) || !Shown(p)) continue;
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

        /// <summary>Packed: a roll of cloth with two straps.</summary>
        public static void Pack(GameObject prefab, Material hull)
        {
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            Vector2[] roll = { new Vector2(0.01f, -0.38f), new Vector2(0.13f, -0.38f), new Vector2(0.15f, -0.3f), new Vector2(0.15f, 0.3f), new Vector2(0.13f, 0.38f), new Vector2(0.01f, 0.38f) };
            new Shapes().Lathe(roll, true, Vector3.zero, 14, false).Build("ls_glide_roll", prefab.transform, Plain(hull, new Color(0.58f, 0.13f, 0.10f)));
            Shapes straps = new Shapes();
            foreach (float z in new[] { -0.2f, 0.2f })
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Mathf.PI / 6f, b = (i + 1) * Mathf.PI / 6f;
                    straps.Rope(new Vector3(Mathf.Cos(a) * 0.16f, Mathf.Sin(a) * 0.16f, z), new Vector3(Mathf.Cos(b) * 0.16f, Mathf.Sin(b) * 0.16f, z), 0.02f);
                }
            straps.Build("ls_glide_straps", prefab.transform, Shapes.Hemp(hull));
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
