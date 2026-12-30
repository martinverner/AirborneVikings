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
        private class Animal { public Vector3 safe; public float when = -99f, look; public ZNetView nview; public Rigidbody body; public bool ours; }

        private const float Ahead = 0.7f, Drop = 2.6f, Remember = 12f;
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

        public static void Step(Character c)
        {
            Animal a;
            if (!s_known.TryGetValue(c, out a))
            {
                if (s_known.Count > 200) Forget();
                s_known[c] = a = new Animal { nview = c.GetComponent<ZNetView>(), body = c.GetComponent<Rigidbody>(), ours = c.GetComponent<Tameable>() != null && !c.m_flying };
            }
            if (!a.ours || a.body == null || a.nview == null || !a.nview.IsValid() || !a.nview.IsOwner() || c.IsDead()) return;
            Vector3 p = c.transform.position;
            float now = Time.time;
            bool city = SkyBalance.CityAt(p) != null;

            // Over the edge: back to the last safe place, as long as that is still there
            if (now - a.when < Remember && p.y < a.safe.y - Drop && !Floor(p, 3f))
            {
                if (!Floor(a.safe, 1.5f)) { a.when = -99f; return; }
                a.body.linearVelocity = Vector3.zero;
                a.body.position = a.safe + Vector3.up * 0.3f;
                c.transform.position = a.safe + Vector3.up * 0.3f;
                Physics.SyncTransforms();
                return;
            }
            if (!city || !c.IsOnGround()) return;
            if (now - a.look > 0.4f)
            {
                a.look = now;
                bool firm = true;
                for (int i = 0; i < 4 && firm; i++) firm = Floor(p + Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * 0.6f, 1.2f);
                if (firm) { a.safe = p; a.when = now; }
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
            home = now - a.when < Remember && home.magnitude > 0.2f ? home.normalized * 0.6f : Vector3.zero;
            a.body.linearVelocity = new Vector3(home.x, v.y, home.z);
        }
    }

    [HarmonyPatch(typeof(Character), "UpdateMotion")]
    internal static class MotionPatch
    {
        /// <summary>After the game has decided the speed for this step.</summary>
        private static void Postfix(Character __instance, float dt)
        {
            if (__instance == Player.m_localPlayer) { Paraglider.Glide((Player)__instance, dt); return; }
            if (SkyBalance.All.Count > 0 && Settings.KeepAnimals.Value && !__instance.IsPlayer()) Herd.Step(__instance);
        }
    }
}
