// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Animals know nothing about heights. In the sky city they turn at the edge, and one that is knocked over it anyway
    /// is put back where it last stood. Only animals that can be tamed. The machine that moves the animal does the work.
    /// </summary>
    public static class Herd
    {
        private class Animal { public Vector3 safe, saved; public bool has; public float look, held; public ZNetView nview; public Rigidbody body; public bool ours; public bool read; public Vector3 stood; public float still; public bool told; }

        private const float Ahead = 0.7f, Drop = 2.6f;
        private const string SafeKey = "ls_safe"; // kept with the animal, so it also counts after the world has been loaded
        private static readonly Dictionary<Character, Animal> s_known = new Dictionary<Character, Animal>();
        private static readonly float[] s_ways = { 40f, -40f, 80f, -80f };
        private static int s_mask;

        public static void Forget()
        {
            List<Character> gone = new List<Character>();
            foreach (Character c in s_known.Keys) if (c == null) gone.Add(c);
            foreach (Character c in gone) s_known.Remove(c);
        }

        /// <summary>Is there something to stand on here, or a step down at most?</summary>
        private static bool Floor(Vector3 p, float below)
        {
            if (s_mask == 0) s_mask = LayerMask.GetMask("piece", "vehicle", "terrain", "static_solid", "Default");
            return Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, 0.8f + below, s_mask, QueryTriggerInteraction.Ignore);
        }

        private static readonly AccessTools.FieldRef<Character, float> s_fall = AccessTools.FieldRefAccess<Character, float>("m_maxAirAltitude");

        /// <summary>A floor that does not move, so not the deck of a ship or the basket of an elevator.</summary>
        private static bool Still(Vector3 p)
        {
            RaycastHit hit;
            return Physics.Raycast(p + Vector3.up * 0.8f, Vector3.down, out hit, 2f, s_mask, QueryTriggerInteraction.Ignore) && hit.collider.attachedRigidbody == null;
        }

        private static void Lose(Animal a)
        {
            a.has = false;
            a.held = 0f;
            a.safe = a.saved = Vector3.zero;
            a.nview.GetZDO().Set(SafeKey, Vector3.zero);
        }

        /// <summary>The way towards a place as far as the floor goes, or another way when there is hardly any floor in that direction.</summary>
        private static readonly float[] s_turns = { 0f, 50f, -50f, 100f, -100f, 180f }, s_straight = { 0f };

        /// <summary>Is there floor all the way there in a straight line?</summary>
        public static bool Straight(Vector3 from, Vector3 target)
        {
            Vector3 to;
            if (!Line(from, target, out to, true)) return false;
            to.y = target.y;
            return (to - target).sqrMagnitude < 0.5f;
        }

        public static bool Line(Vector3 from, Vector3 target, out Vector3 to, bool straight = false)
        {
            Vector3 way = target - from;
            way.y = 0f;
            float far = Mathf.Min(way.magnitude, 12f);
            to = from;
            if (far < 0.3f) return false;
            way.Normalize();
            foreach (float turn in straight ? s_straight : s_turns)
            {
                Vector3 dir = Quaternion.Euler(0f, turn, 0f) * way, at = from;
                for (float d = 0.5f; d <= far + 0.25f; d += 0.5f)
                {
                    Vector3 next = from + dir * Mathf.Min(d, far);
                    RaycastHit hit;
                    next.y = at.y + 0.9f;
                    if (!Floor(at, 0.1f) && d > 0.6f) break;
                    if (!Physics.Raycast(next, Vector3.down, out hit, 1.5f, s_mask, QueryTriggerInteraction.Ignore)) break; // the edge, or a drop
                    if (Physics.Raycast(at + Vector3.up * 0.6f, dir, 0.6f, s_mask, QueryTriggerInteraction.Ignore)) break; // a wall
                    next.y = hit.point.y;
                    at = next;
                }
                if ((at - from).sqrMagnitude < 0.8f * 0.8f && far > 1f) continue;
                to = at;
                return true;
            }
            return false;
        }

        public static void Step(Character c)
        {
            Animal a;
            if (!s_known.TryGetValue(c, out a))
            {
                if (s_known.Count > 200) Forget();
                s_known[c] = a = new Animal { nview = c.GetComponent<ZNetView>(), body = c.GetComponent<Rigidbody>(), ours = c.GetComponent<Tameable>() != null && !c.m_flying };
            }
            if (!a.ours || a.body == null || a.nview == null || !a.nview.IsValid() || c.IsDead()) return;
            if (!a.nview.IsOwner()) { a.read = false; return; } // another player looks after it and may have moved it
            if (s_mask == 0) Floor(c.transform.position, 0f);
            Vector3 p = c.transform.position;
            float now = Time.time;
            bool city = SkyBalance.CityAt(p) != null;

            if (!a.read)
            {
                a.read = true;
                a.safe = a.saved = a.nview.GetZDO().GetVec3(SafeKey, Vector3.zero);
                a.has = a.safe != Vector3.zero;
            }

            // Over the edge: back to the last safe place, no matter how long ago it stood there
            if (a.has && p.y < a.safe.y - Drop && !Floor(p, 3f))
            {
                Vector3 back = a.safe + Vector3.up * 0.3f;
                bool ready = ZNetScene.instance != null && ZNetScene.instance.IsAreaReady(a.safe);
                if (ready && !Floor(a.safe, 1.5f))
                {
                    // That floor is gone. The deck around the great flame is always there.
                    SkyBalance around = SkyBalance.CityAt(a.safe);
                    if (around == null) { Lose(a); return; }
                    back = around.transform.position + around.transform.rotation * Vector3.right * 3f + Vector3.up * 0.5f;
                }
                else if (!ready)
                {
                    // The world is still loading, and the animal came before the floor. It waits in the air.
                    a.held += Time.fixedDeltaTime;
                    if (a.held > 60f) { Lose(a); return; }
                }
                a.body.linearVelocity = Vector3.zero;
                a.body.position = back;
                c.transform.position = back;
                s_fall(c) = back.y;
                Physics.SyncTransforms();
                return;
            }
            a.held = 0f;
            // Down on the ground by itself, or taken there: then it does not belong up here any more
            if (!city && a.has && c.IsOnGround() && p.y < a.safe.y - Drop) { Lose(a); return; }
            if (!city || !c.IsOnGround()) return;
            if ((p - a.stood).sqrMagnitude > 1f) { a.stood = p; a.still = now; }
            else if (!a.told && now - a.still > 90f)
            {
                a.told = true;
                BaseAI ai = c.GetBaseAI();
                Plugin.Log.LogInfo(c.name + " has stood still in the sky city for 90 s. Tame: " + c.IsTamed() + ", alerted: " + (ai != null && ai.IsAlerted()) + ", asleep: " + (ai != null && ai.IsSleeping())
                    + ", player: " + (Player.m_localPlayer != null ? Vector3.Distance(Player.m_localPlayer.transform.position, p).ToString("0") : "-") + " m"
                    + (ai != null ? ", strolls " + ai.m_randomMoveRange.ToString("0.#") + " m every " + ai.m_randomMoveInterval.ToString("0.#") + " s" : ""));
            }
            if (now - a.look > 0.4f)
            {
                a.look = now;
                bool firm = Still(p);
                for (int i = 0; i < 4 && firm; i++) firm = Floor(p + Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * 0.6f, 1.2f);
                // Close to the edge is better than nothing
                if (firm || !a.has && Still(p)) { a.safe = p; a.has = true; }
                if (a.has && (a.safe - a.saved).sqrMagnitude > 4f)
                {
                    a.saved = a.safe;
                    a.nview.GetZDO().Set(SafeKey, a.safe);
                }
            }

            Vector3 v = a.body.linearVelocity, flat = new Vector3(v.x, 0f, v.z);
            float speed = flat.magnitude;
            if (speed < 0.1f) return;
            Vector3 dir = flat / speed;
            float reach = Ahead + speed * 0.12f;
            if (Floor(p + dir * reach, 2.2f)) return;
            foreach (float way in s_ways)
            {
                Vector3 side = Quaternion.Euler(0f, way, 0f) * dir;
                if (!Floor(p + side * reach, 2.2f)) continue;
                a.body.linearVelocity = new Vector3(side.x * speed * 0.6f, v.y, side.z * speed * 0.6f);
                return;
            }
            Vector3 home = a.safe - p;
            home.y = 0f;
            home = a.has && home.magnitude > 0.2f && home.magnitude < 8f ? home.normalized * 0.6f : Vector3.zero;
            a.body.linearVelocity = new Vector3(home.x, v.y, home.z);
        }
    }

    /// <summary>
    /// An animal only walks where the game can work out a path, and up in the city it often cannot. Then the animal would stand still for good.
    /// So it gets a straight line instead, as far as there is floor.
    /// </summary>
    internal static class PathPatch
    {
        private static readonly AccessTools.FieldRef<BaseAI, List<Vector3>> s_path = AccessTools.FieldRefAccess<BaseAI, List<Vector3>>("m_path");
        private static readonly AccessTools.FieldRef<BaseAI, bool> s_result = AccessTools.FieldRefAccess<BaseAI, bool>("m_lastFindPathResult");
        private static readonly AccessTools.FieldRef<BaseAI, Vector3> s_born = AccessTools.FieldRefAccess<BaseAI, Vector3>("m_spawnPoint");
        private static int s_told;

        private static bool InCity(BaseAI ai)
        {
            return SkyBalance.All.Count > 0 && Settings.KeepAnimals.Value && ai.GetComponent<Tameable>() != null && SkyBalance.CityAt(ai.transform.position) != null;
        }

        [HarmonyPatch(typeof(BaseAI), "FindPath")]
        private static class Find
        {
            private static void Postfix(BaseAI __instance, Vector3 target, ref bool __result)
            {
                List<Vector3> path = s_path(__instance);
                if (!InCity(__instance)) return;
                Vector3 to;
                // The game's own path may end at the edge nearest to a place out in the air, so a straight line over the floor comes first
                if (__result && path.Count > 0 && !Herd.Straight(__instance.transform.position, target)) return;
                if (!Herd.Line(__instance.transform.position, target, out to)) return;
                path.Clear();
                path.Add(to);
                if (!__result && s_told++ == 0) Plugin.Log.LogInfo("The game found no path for " + __instance.name + " in the sky city, so it walks straight ahead");
                __result = s_result(__instance) = true;
            }
        }

        /// <summary>
        /// Where an animal with nothing to do strolls next. Out in the air is no good: then it would stand at the edge until it picks a new place.
        /// The game asks again at once when we say no. Now and then we say yes anyway, for an animal with walls all around.
        /// </summary>
        [HarmonyPatch(typeof(BaseAI), "IsValidRandomMovePoint")]
        private static class Stroll
        {
            private static void Postfix(BaseAI __instance, Vector3 point, ref bool __result)
            {
                if (!__result || !InCity(__instance)) return;
                Vector3 p = __instance.transform.position;
                // A wild animal always wants back to where it was born. One that came up by elevator would lean over the edge for ever.
                ref Vector3 born = ref s_born(__instance);
                if (Utils.DistanceXZ(born, p) > __instance.m_randomMoveRange || Mathf.Abs(born.y - p.y) > 8f) born = p;
                __result = Herd.Straight(p, point) || Random.value < 0.02f;
            }
        }

        /// <summary>Is the food within reach? A straight line over the floor is good enough.</summary>
        [HarmonyPatch(typeof(BaseAI), "HavePath")]
        private static class Have
        {
            private static void Postfix(BaseAI __instance, Vector3 target, ref bool __result)
            {
                Vector3 to;
                if (__result || !InCity(__instance) || !Herd.Line(__instance.transform.position, target, out to)) return;
                to.y = target.y;
                __result = (to - target).sqrMagnitude < 1f;
            }
        }
    }

    [HarmonyPatch(typeof(Character), "UpdateMotion")]
    internal static class MotionPatch
    {
        /// <summary>After the game has decided the speed for this step.</summary>
        private static void Postfix(Character __instance, float dt)
        {
            if (__instance == Player.m_localPlayer) { Paraglider.Glide((Player)__instance, dt); return; }
            if (SkyElevator.All.Count > 0 && !__instance.IsPlayer()) SkyElevator.Steady(__instance);
            if (SkyBalance.All.Count > 0 && Settings.KeepAnimals.Value && !__instance.IsPlayer()) Herd.Step(__instance);
        }
    }
}
