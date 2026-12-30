// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Makes it safe to log out in the air. While you fly, the id of the craft and your place on the deck are saved
    /// in the character's own data. At the next login you are put back in the same place, even if the craft has
    /// moved. If it no longer exists, you fall softly.
    /// </summary>
    public class SafeLogout : MonoBehaviour
    {
        public static readonly List<Aircraft> Crafts = new List<Aircraft>();

        private const string SlowFall = "SlowFall"; // the same effect as the feather cape
        private const float SearchSeconds = 20f;

        private ZNet m_session;
        private Player m_player;
        private bool m_searching, m_slow;
        private float m_timer, m_saveTimer;

        private static string Key { get { return "ls_aboard_" + ZNet.instance.GetWorldUID().ToString(CultureInfo.InvariantCulture); } }

        private static string s_expected = "";

        /// <summary>Is the local player being put back aboard this very craft?</summary>
        public static bool Expects(Aircraft craft) { return s_expected != "" && s_expected == craft.Id; }

        private void Update()
        {
            Player player = Player.m_localPlayer;
            if (player == null || ZNet.instance == null) { m_player = null; return; }

            if (player != m_player)
            {
                // Only the first time in a session. If you die on the way, you should not go back to the ship.
                m_searching = m_session != ZNet.instance && player.m_customData.ContainsKey(Key);
                if (!m_searching) player.m_customData.Remove(Key);
                m_session = ZNet.instance;
                s_expected = m_searching ? player.m_customData[Key].Split('|')[0] : "";
                m_player = player;
                m_timer = 0f;
                m_slow = false;
            }

            if (m_searching) Search(player);
            else
            {
                s_expected = "";
                if (m_slow && (player.IsOnGround() || player.IsSwimming())) StopSlowFall(player);
                m_saveTimer += Time.deltaTime;
                if (m_saveTimer > 0.25f) { m_saveTimer = 0f; Remember(player); }
            }
        }

        private static void Remember(Player player)
        {
            foreach (Aircraft craft in Crafts)
            {
                if (!craft.IsAirborneWith(player)) continue;
                Vector3 p = craft.transform.InverseTransformPoint(player.transform.position);
                player.m_customData[Key] = craft.Id + "|" + F(p.x) + "|" + F(p.y) + "|" + F(p.z);
                return;
            }
            // From the elevator you always come back to the station in the city.
            foreach (SkyElevator lift in SkyElevator.All)
            {
                if (lift.AtBottom || !lift.Carries(player)) continue;
                Vector3 p = lift.Deck;
                player.m_customData[Key] = "lift|" + F(p.x) + "|" + F(p.y) + "|" + F(p.z);
                return;
            }
            // In the air with a small balloon: next time you float gently on down.
            if ((PocketBalloon.Has(player) || Paraglider.IsOpen(player)) && !player.IsOnGround() && !player.IsSwimming()) { player.m_customData[Key] = "air|0|0|0"; return; }
            player.m_customData.Remove(Key);
        }

        private bool SearchLift(Player player, string[] part)
        {
            Vector3 want = new Vector3(Raw(part[1]), Raw(part[2]), Raw(part[3]));
            foreach (SkyElevator lift in SkyElevator.All)
            {
                if (Vector3.Distance(lift.Deck, want) > 1f) continue;
                PutAt(player, lift.Deck);
                return true;
            }
            return false;
        }

        private void PutAt(Player player, Vector3 to)
        {
            player.transform.position = to;
            Rigidbody body = player.GetComponent<Rigidbody>();
            body.position = to;
            body.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            m_searching = false;
            Plugin.Log.LogInfo("Player put back on board after login");
        }

        private void Search(Player player)
        {
            string[] part = player.m_customData[Key].Split('|');
            m_timer += Time.deltaTime;
            if (part.Length == 4 && part[0] == "lift") { if (SearchLift(player, part)) return; }
            else if (part.Length == 4)
                foreach (Aircraft craft in Crafts)
                {
                    if (craft.Id != part[0]) continue;
                    Vector3 seat = new Vector3(P(part[1]), P(part[2]) + 0.15f, P(part[3]));
                    Vector3 to = craft.transform.TransformPoint(seat);
                    if (player.transform.position.y - to.y > 3f) StartSlowFall(player);
                    PutAt(player, to);
                    return;
                }
            if (!player.IsOnGround()) StartSlowFall(player);
            if (m_timer > SearchSeconds || part.Length != 4) m_searching = false;
        }

        private void StartSlowFall(Player player)
        {
            int hash = SlowFall.GetStableHashCode();
            if (m_slow || player.GetSEMan().HaveStatusEffect(hash)) return;
            player.GetSEMan().AddStatusEffect(hash, true);
            m_slow = true;
        }

        private void StopSlowFall(Player player)
        {
            m_slow = false;
            player.GetSEMan().RemoveStatusEffect(SlowFall.GetStableHashCode(), true);
        }

        private static string F(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        private static float P(string s) { return Mathf.Clamp(Raw(s), -5f, 5f); }

        private static float Raw(string s)
        {
            float v;
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0f;
        }
    }
}
