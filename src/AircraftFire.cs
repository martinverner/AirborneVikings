// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>A fire aboard. Slot 0 = altitude, slot 1 = engine, slot 2 = the second lift fire of the heavy airship.</summary>
    public class AircraftFire : MonoBehaviour, Hoverable, Interactable
    {
        public int m_slot;
        public GameObject m_burning, m_low, m_high;
        private Aircraft m_craft;
        private float m_lastUse;

        private void Awake() { m_craft = GetComponentInParent<Aircraft>(); }

        private void Update()
        {
            FireModel f = m_craft != null ? m_craft.Fires[m_slot] : null;
            // Lit when there is fuel on it, out when there is none or when the fire is wet.
            bool on = f != null && f.Burning;
            Show(m_burning, on);
            Show(m_high, on);
            Show(m_low, false); // the game's smoking fire for rainy weather

        }

        private static void Show(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        private string FuelPrefab { get { return m_slot == 1 ? Settings.EngineFuel.Value : Settings.LiftFuel.Value; } }

        /// <summary>The internal name of the item, e.g. "$item_wood".</summary>
        private string FuelName() { return NameOf(FuelPrefab); }

        public static string NameOf(string prefab)
        {
            GameObject go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefab) : null;
            ItemDrop drop = go != null ? go.GetComponent<ItemDrop>() : null;
            return drop != null ? drop.m_itemData.m_shared.m_name : null;
        }

        public string GetHoverName() { return m_slot == 1 ? "$ls_fire_engine" : m_slot == 2 ? "$ls_fire_aft" : m_craft != null && m_craft.m_heavy ? "$ls_fire_fore" : "$ls_fire_lift"; }

        public float GetHoverOffset() { return 0f; }

        public string GetHoverText()
        {
            if (m_craft == null) return "";
            FireModel f = m_craft.Fires[m_slot];
            string fuel = FuelName() ?? FuelPrefab;
            string s = GetHoverName() + " ( " + fuel + " " + Mathf.CeilToInt(f.Fuel) + "/" + Settings.MaxFuel.Value + " )\n"
                + (f.Wet ? "<color=#6fb7ff>$ls_wet</color>  " : "") + "$ls_heat " + Mathf.RoundToInt(f.Heat * 100f) + "%  " + m_craft.StatusText(m_slot) + "\n"
                + "[<color=yellow><b>$KEY_Use</b></color>] $ls_add " + fuel + "\n"
                + "[<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] $ls_rake";
            return Localization.instance.Localize(s);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold && Time.time - m_lastUse < 0.25f) return false;
            m_lastUse = Time.time;
            if (alt)
            {
                if (!hold) m_craft.RequestRake(m_slot);
                return !hold;
            }
            return TryAdd(user);
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item)
        {
            return item != null && item.m_shared.m_name == FuelName() && TryAdd(user);
        }

        /// <summary>Puts one piece of fuel in the inventory, or on the floor if it is full.</summary>
        public void GiveBack(Player player)
        {
            GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(FuelPrefab) : null;
            if (player == null || prefab == null) return;
            Inventory inv = player.GetInventory();
            if (inv.CanAddItem(prefab, 1)) inv.AddItem(prefab, 1);
            else Instantiate(prefab, player.transform.position + Vector3.up, Quaternion.identity);
            player.Message(MessageHud.MessageType.TopLeft, "$ls_returned " + FuelName());
        }

        private bool TryAdd(Humanoid user)
        {
            string fuel = FuelName();
            if (fuel == null) return false;
            if (m_craft.Fires[m_slot].Fuel > Settings.MaxFuel.Value - 1f)
            {
                user.Message(MessageHud.MessageType.Center, "$ls_full");
                return false;
            }
            Inventory inv = user.GetInventory();
            if (inv.CountItems(fuel) < 1)
            {
                user.Message(MessageHud.MessageType.Center, "$ls_missing " + fuel);
                return false;
            }
            inv.RemoveItem(fuel, 1);
            m_craft.RequestAdd(m_slot);
            return true;
        }
    }
}
