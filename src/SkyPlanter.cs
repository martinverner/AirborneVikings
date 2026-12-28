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

        public bool m_tree;
        public int m_slots = Slots;
        public Vector2 m_half = new Vector2(2.05f, 0.65f); // half the size of the soil

        private void Awake()
        {
            ZNetView nview = GetComponent<ZNetView>();
            if (nview != null && nview.IsValid() && nview.GetZDO() != null) All.Add(this);
        }

        private void OnDestroy() { All.Remove(this); }

        private Vector3 Slot(int i) { return transform.TransformPoint(new Vector3(i - (m_slots - 1) * 0.5f, Soil, 0f)); }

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
            int n = Physics.OverlapSphereNonAlloc(slot + Vector3.up * 0.2f, m_tree ? 0.7f : 0.32f, s_hits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                if (s_hits[i].transform.IsChildOf(ghost.transform)) continue;
                if (s_hits[i].GetComponentInParent<Plant>() != null || s_hits[i].GetComponentInParent<Pickable>() != null) return true;
                // A tree, or the stump of one that has been felled
                if (m_tree && (s_hits[i].GetComponentInParent<TreeBase>() != null || s_hits[i].GetComponentInParent<Destructible>() != null)) return true;
            }
            return false;
        }

        /// <summary>The planter takes crops, the bowl takes trees. Neither can use climbing plants.</summary>
        public bool Accepts(GameObject go)
        {
            Plant plant = go.GetComponent<Plant>();
            if (plant == null || plant.m_attachDistance > 0f) return false;
            foreach (GameObject grown in plant.m_grownPrefabs)
                if (grown == null || (m_tree ? grown.GetComponent<TreeBase>() == null : grown.GetComponent<Pickable>() == null)) return false;
            return true;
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
