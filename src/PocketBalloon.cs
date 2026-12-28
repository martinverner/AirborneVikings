// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// A small balloon on a string. It lasts 60 seconds, and you float down gently instead of falling.
    /// If the time runs out in the air, it holds until you are down.
    /// </summary>
    public class SE_PocketBalloon : SE_Stats
    {
        public override void UpdateStatusEffect(float dt)
        {
            base.UpdateStatusEffect(dt);
            if (m_time > m_ttl - 1.5f && !m_character.IsOnGround() && !m_character.IsSwimming()) m_time = m_ttl - 1.5f;
        }
    }

    /// <summary>The balloon blower on the great balloon.</summary>
    public class BalloonPump : MonoBehaviour, Hoverable, Interactable
    {
        public string GetHoverName() { return "$ls_pump"; }
        public float GetHoverOffset() { return 0f; }

        public string GetHoverText()
        {
            return Localization.instance.Localize("$ls_pump\n[<color=yellow><b>$KEY_Use</b></color>] $ls_pump_take (" + Mathf.RoundToInt(Settings.PocketSeconds.Value) + " s)");
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            Player player = user as Player;
            if (hold || player == null) return false;
            PocketBalloon.Give(player);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }
    }

    /// <summary>Shows the balloon above everyone who has one, for the other players too.</summary>
    public class PocketBalloon : MonoBehaviour
    {
        public const string EffectName = "LS_PocketBalloon";
        public static GameObject Template;
        public static Sprite Icon;

        private readonly Dictionary<Player, GameObject> m_shown = new Dictionary<Player, GameObject>();
        private readonly List<Player> m_gone = new List<Player>();
        private float m_timer;

        public static bool Has(Player player) { return player.GetSEMan().HaveStatusEffect(EffectName.GetStableHashCode()); }

        public static void Give(Player player)
        {
            SE_PocketBalloon effect = ScriptableObject.CreateInstance<SE_PocketBalloon>();
            effect.name = EffectName;
            effect.m_name = "$ls_pocket";
            effect.m_tooltip = "$ls_pocket_desc";
            effect.m_icon = Icon;
            effect.m_ttl = Settings.PocketSeconds.Value;
            effect.m_maxMaxFallSpeed = Settings.PocketFall.Value;
            effect.m_fallDamageModifier = -1f;
            effect.m_startMessageType = MessageHud.MessageType.Center;
            effect.m_startMessage = "$ls_pocket_start";
            player.GetSEMan().RemoveStatusEffect(EffectName.GetStableHashCode(), true); // a new balloon starts over
            player.GetSEMan().AddStatusEffect(effect, true);
        }

        private void Update()
        {
            m_timer += Time.deltaTime;
            if (m_timer > 0.2f) { m_timer = 0f; Refresh(); }
            foreach (KeyValuePair<Player, GameObject> pair in m_shown)
            {
                if (pair.Key == null || pair.Value == null) continue;
                // Sways a little and leans back at speed
                Vector3 v = pair.Key.GetVelocity();
                Quaternion lean = Quaternion.Euler(Mathf.Clamp(-v.z * 3f, -25f, 25f) + Mathf.Sin(Time.time * 1.3f) * 4f, 0f, Mathf.Clamp(v.x * 3f, -25f, 25f) + Mathf.Sin(Time.time * 1.7f) * 4f);
                pair.Value.transform.position = pair.Key.transform.position + Vector3.up * 1.5f;
                pair.Value.transform.rotation = Quaternion.Slerp(pair.Value.transform.rotation, lean, Time.deltaTime * 3f);
            }
        }

        private void Refresh()
        {
            Player me = Player.m_localPlayer;
            if (me != null)
            {
                ZNetView nview = me.GetComponent<ZNetView>();
                if (nview != null && nview.IsValid() && nview.IsOwner())
                {
                    bool has = Has(me);
                    if (nview.GetZDO().GetBool("ls_pocket", false) != has) nview.GetZDO().Set("ls_pocket", has);
                }
            }
            m_gone.Clear();
            foreach (KeyValuePair<Player, GameObject> pair in m_shown)
                if (pair.Key == null || !Wears(pair.Key)) m_gone.Add(pair.Key);
            foreach (Player p in m_gone)
            {
                if (m_shown[p] != null) Destroy(m_shown[p]);
                m_shown.Remove(p);
            }
            if (Template == null) return;
            foreach (Player p in Player.GetAllPlayers())
            {
                if (m_shown.ContainsKey(p) || !Wears(p)) continue;
                GameObject go = Instantiate(Template, p.transform.position + Vector3.up * 1.5f, Quaternion.identity);
                go.SetActive(true);
                m_shown[p] = go;
            }
        }

        private static bool Wears(Player player)
        {
            ZNetView nview = player.GetComponent<ZNetView>();
            return nview != null && nview.IsValid() && nview.GetZDO() != null && nview.GetZDO().GetBool("ls_pocket", false);
        }
    }
}
