// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// A planter with four fixed spots for crops, or a bowl with room for exactly one tree.
    /// </summary>
    public class SkyPlanter : MonoBehaviour
    {
        public const float Soil = 0.56f;
        public const int Slots = 4;
        public static readonly List<SkyPlanter> All = new List<SkyPlanter>();
        private static readonly Collider[] s_hits = new Collider[64];

        public bool m_tree, m_bush;
        public float m_gap = 1f; // metres between the spots
        public int m_slots = Slots;
        public Vector2 m_half = new Vector2(2.05f, 0.65f); // half the size of the soil

        private void Awake()
        {
            ZNetView nview = GetComponent<ZNetView>();
            if (nview != null && nview.IsValid() && nview.GetZDO() != null) All.Add(this);
        }

        private void OnDestroy() { All.Remove(this); }

        private Vector3 Slot(int i) { return transform.TransformPoint(new Vector3((i - (m_slots - 1) * 0.5f) * m_gap, Soil, 0f)); }

        /// <summary>The bed something stands in, or null.</summary>
        public static SkyPlanter At(Vector3 p)
        {
            foreach (SkyPlanter bed in All)
            {
                Vector3 q = bed.transform.InverseTransformPoint(p);
                if (Mathf.Abs(q.x) < bed.m_half.x && Mathf.Abs(q.z) < bed.m_half.y && q.y > 0.2f && q.y < 1.2f) return bed;
            }
            return null;
        }

        /// <summary>The nearest free spot.</summary>
        public bool Free(Vector3 near, GameObject ghost, out Vector3 at)
        {
            at = near;
            float best = float.MaxValue;
            for (int i = 0; i < m_slots; i++)
            {
                Vector3 slot = Slot(i);
                float d = (slot - near).sqrMagnitude;
                if (d >= best || Taken(slot, ghost)) continue;
                best = d;
                at = slot;
            }
            return best < float.MaxValue;
        }

        private bool Taken(Vector3 slot, GameObject ghost)
        {
            int n = Physics.OverlapSphereNonAlloc(slot + Vector3.up * 0.2f, m_tree || m_bush ? 0.7f : 0.32f, s_hits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                if (s_hits[i].transform.IsChildOf(ghost.transform)) continue;
                if (s_hits[i].GetComponentInParent<Plant>() != null || s_hits[i].GetComponentInParent<Pickable>() != null) return true;
                // A tree, or the stump of one that has been felled
                if (m_tree && (s_hits[i].GetComponentInParent<TreeBase>() != null || s_hits[i].GetComponentInParent<Destructible>() != null)) return true;
            }
            return false;
        }

        /// <summary>Something you pick that grows out again, such as a raspberry bush.</summary>
        private static bool IsBush(GameObject go)
        {
            Pickable fruit = go.GetComponent<Pickable>();
            return fruit != null && fruit.m_respawnTimeMinutes > 0f;
        }

        /// <summary>The planter takes crops, the bowl takes trees. Neither can use climbing plants.</summary>
        public bool Accepts(GameObject go)
        {
            // Mods that let you plant berries either place the bush itself or a young plant that becomes one.
            if (m_bush && IsBush(go)) return true;
            Plant plant = go.GetComponent<Plant>();
            if (plant == null || plant.m_attachDistance > 0f) return false;
            foreach (GameObject grown in plant.m_grownPrefabs)
                if (grown == null || m_bush != IsBush(grown) || (m_tree ? grown.GetComponent<TreeBase>() == null : grown.GetComponent<Pickable>() == null)) return false;
            return true;
        }
    }

    /// <summary>
    /// The berry planter. Put berries in the soil and a bush grows up from them. It is the game's own bush,
    /// so it bears fruit again and again, and it does not need another mod.
    /// </summary>
    public class BerryBed : MonoBehaviour, Hoverable, Interactable
    {
        private static readonly string[] Berries = { "Raspberry", "Blueberries", "Cloudberry" };
        private static readonly string[] Bushes = { "RaspberryBush", "BlueberryBush", "CloudberryBush" };
        private SkyPlanter m_bed;

        private void Awake() { m_bed = GetComponent<SkyPlanter>(); }

        public string GetHoverName() { return "$ls_berry"; }
        public float GetHoverOffset() { return 0f; }

        private bool Room(out Vector3 at) { return m_bed.Free(transform.position, gameObject, out at); }

        public string GetHoverText()
        {
            Vector3 at;
            string s = "$ls_berry\n";
            if (!Room(out at)) return Localization.instance.Localize(s + "$ls_berry_full");
            string kinds = "";
            foreach (string b in Berries) kinds += (kinds == "" ? "" : ", ") + (AircraftFire.NameOf(b) ?? b);
            return Localization.instance.Localize(s + "[<color=yellow><b>$KEY_Use</b></color>] $ls_berry_plant (" + Settings.BerryCost.Value + "x " + kinds + ")\n[<color=yellow><b>1-8</b></color>] $ls_berry_pick");
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold) return false;
            for (int i = 0; i < Berries.Length; i++)
                if (user.GetInventory().CountItems(AircraftFire.NameOf(Berries[i])) >= Settings.BerryCost.Value) return Plant(user, i);
            user.Message(MessageHud.MessageType.Center, "$ls_missing " + Settings.BerryCost.Value + " " + AircraftFire.NameOf(Berries[0]) + " / " + AircraftFire.NameOf(Berries[1]) + " / " + AircraftFire.NameOf(Berries[2]));
            return false;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item)
        {
            for (int i = 0; i < Berries.Length; i++)
                if (item != null && item.m_shared.m_name == AircraftFire.NameOf(Berries[i])) { Plant(user, i); return true; }
            return false;
        }

        private bool Plant(Humanoid user, int kind)
        {
            Vector3 at;
            string berry = AircraftFire.NameOf(Berries[kind]);
            GameObject bush = ZNetScene.instance.GetPrefab(Bushes[kind]);
            if (bush == null || !Room(out at)) { user.Message(MessageHud.MessageType.Center, "$ls_berry_full"); return false; }
            if (user.GetInventory().CountItems(berry) < Settings.BerryCost.Value)
            {
                user.Message(MessageHud.MessageType.Center, "$ls_missing " + Settings.BerryCost.Value + " " + berry);
                return false;
            }
            user.GetInventory().RemoveItem(berry, Settings.BerryCost.Value);
            // A new bush has no berries yet. They come after the same time as the crops, see BerryTime.
            GameObject made = Instantiate(bush, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            Pickable fruit = made.GetComponent<Pickable>();
            if (fruit != null) fruit.SetPicked(true);
            user.Message(MessageHud.MessageType.Center, "$ls_berry_done");
            return true;
        }
    }

    /// <summary>
    /// Wild bushes take 300 minutes to bear fruit again. In the berry planter it takes as long as for carrots and the other crops,
    /// and you can see how far it has come.
    /// </summary>
    internal static class BerryTime
    {
        private static bool Tended(Pickable bush)
        {
            if (bush.m_respawnTimeMinutes <= 0f) return false;
            SkyPlanter bed = SkyPlanter.At(bush.transform.position);
            return bed != null && bed.m_bush;
        }

        /// <summary>A little different from time to time, as with the crops: 4000 to 5000 seconds.</summary>
        public static float Minutes(long picked, float mean) { return mean * (0.889f + 0.222f * (picked / 10000000L % 101L) / 100f); }

        [HarmonyPatch(typeof(Pickable), "UpdateRespawn")]
        private static class Sooner
        {
            private static void Prefix(Pickable __instance)
            {
                ZNetView nview = __instance.GetComponent<ZNetView>();
                if (nview == null || !nview.IsValid() || !Tended(__instance)) return;
                __instance.m_respawnTimeMinutes = Minutes(nview.GetZDO().GetLong(ZDOVars.s_pickedTime, 0L), Settings.BerryTime.Value);
            }
        }

        [HarmonyPatch(typeof(Pickable), "GetHoverText")]
        private static class Wait
        {
            private static void Postfix(Pickable __instance, ref string __result)
            {
                if (!string.IsNullOrEmpty(__result) || !__instance.GetPicked() || ZNet.instance == null) return;
                ZNetView nview = __instance.GetComponent<ZNetView>();
                if (nview == null || !nview.IsValid() || !Tended(__instance)) return;
                long picked = nview.GetZDO().GetLong(ZDOVars.s_pickedTime, 0L);
                double left = Minutes(picked, Settings.BerryTime.Value);
                if (picked > 1L) left -= (ZNet.instance.GetTime() - new System.DateTime(picked)).TotalMinutes;
                __result = Localization.instance.Localize(__instance.GetHoverName() + "\n$ls_berry_wait " + Mathf.Max(1, Mathf.CeilToInt((float)left)) + " min");
            }
        }
    }

    /// <summary>In a planter the soil is always ready, and the spots are far enough apart. Sun and biome count as usual.</summary>
    [HarmonyPatch(typeof(Plant), "UpdateHealth")]
    internal static class PlantSoilPatch
    {
        private static void Prefix(Plant __instance)
        {
            if (__instance.m_needCultivatedGround && SkyPlanter.At(__instance.transform.position) != null) __instance.m_needCultivatedGround = false;
        }
    }

    [HarmonyPatch(typeof(Plant), "HaveGrowSpace")]
    internal static class PlantSpacePatch
    {
        private static void Postfix(Plant __instance, ref bool __result)
        {
            if (!__result && SkyPlanter.At(__instance.transform.position) != null) __result = true;
        }
    }

    /// <summary>The game lets plants fall down to the terrain. Those in a planter stay up as long as the planter is there.</summary>
    [HarmonyPatch(typeof(StaticPhysics), "CheckFall")]
    internal static class PlantFallPatch
    {
        private static bool Prefix(StaticPhysics __instance)
        {
            return SkyPlanter.All.Count == 0 || SkyPlanter.At(__instance.transform.position) == null;
        }
    }
}
