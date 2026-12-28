// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Taking a craft apart. The raft and the Karve cannot be removed with the hammer and burst into raft and Karve
    /// planks, and the craft inherited both. Here they come apart into the pieces they are really made of.
    /// </summary>
    public static class Wreck
    {
        private const float ClothCell = 2.8f, WoodCell = 1.3f;

        /// <summary>Called on the prefab: the hammer works, and the planks of the borrowed ship are gone.</summary>
        public static void Prepare(GameObject prefab)
        {
            prefab.GetComponent<Piece>().m_canBeRemoved = true;
            WearNTear wear = prefab.GetComponent<WearNTear>();
            wear.m_autoCreateFragments = true; // the game then asks every player's machine for fragments, see FragmentPatch
            WithoutPlanks(wear.m_destroyedEffect);
            WithoutPlanks(wear.m_hitEffect);
            WithoutPlanks(wear.m_switchEffect);
        }

        private static void WithoutPlanks(EffectList effects)
        {
            if (effects == null || effects.m_effectPrefabs == null) return;
            List<EffectList.EffectData> keep = new List<EffectList.EffectData>();
            foreach (EffectList.EffectData e in effects.m_effectPrefabs)
                if (e != null && e.m_prefab != null && !IsPlanks(e.m_prefab.name)) keep.Add(e);
            effects.m_effectPrefabs = keep.ToArray();
        }

        /// <summary>vfx_Destroyed_Raft, vfx_Damaged_Raft and the same for the Karve.</summary>
        public static bool IsPlanks(string effect)
        {
            return effect.StartsWith("vfx_Destroyed_") || effect.StartsWith("vfx_Damaged_");
        }

        /// <summary>Which lump of the mesh a triangle belongs to.</summary>
        public static Vector3Int Cell(Vector3 middle, float size)
        {
            return new Vector3Int(Mathf.FloorToInt(middle.x / size), Mathf.FloorToInt(middle.y / size), Mathf.FloorToInt(middle.z / size));
        }

        public static void Scatter(Aircraft craft)
        {
            Vector3 heart = craft.transform.position + Vector3.up;
            Rigidbody body = craft.GetComponent<Rigidbody>();
            Vector3 speed = body != null ? body.linearVelocity : Vector3.zero;
            foreach (MeshRenderer r in craft.GetComponentsInChildren<MeshRenderer>(false))
            {
                MeshFilter filter = r.GetComponent<MeshFilter>();
                if (!r.enabled || !r.isVisible || filter == null || filter.sharedMesh == null) continue;
                bool cloth = r.name == "ls_envelope";
                if (!r.name.StartsWith("ls_") || !filter.sharedMesh.isReadable || filter.sharedMesh.subMeshCount != 1)
                    Throw(r, filter.sharedMesh, Vector3.zero, false, false, heart, speed);
                else Split(r, filter.sharedMesh, cloth, heart, speed);
            }
        }

        /// <summary>Sorts the triangles into lumps that lie close together. Every triangle ends up in exactly one.</summary>
        public static ICollection<List<int>> Lumps(IList<Vector3> v, IList<int> t, float size)
        {
            Dictionary<Vector3Int, List<int>> lumps = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < t.Count; i += 3)
            {
                Vector3Int cell = Cell((v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f, size);
                List<int> lump;
                if (!lumps.TryGetValue(cell, out lump)) lumps[cell] = lump = new List<int>();
                lump.Add(t[i]); lump.Add(t[i + 1]); lump.Add(t[i + 2]);
            }
            return lumps.Values;
        }

        private static void Split(MeshRenderer source, Mesh mesh, bool cloth, Vector3 heart, Vector3 speed)
        {
            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector4[] tan = mesh.tangents;
            Vector2[] uv = mesh.uv;
            foreach (List<int> lump in Lumps(v, mesh.triangles, cloth ? ClothCell : WoodCell))
            {
                Dictionary<int, int> map = new Dictionary<int, int>();
                List<int> order = new List<int>(), tris = new List<int>();
                Vector3 middle = Vector3.zero;
                foreach (int old in lump)
                {
                    int at;
                    if (!map.TryGetValue(old, out at)) { map[old] = at = order.Count; order.Add(old); middle += v[old]; }
                    tris.Add(at);
                }
                middle /= order.Count;
                List<Vector3> pv = new List<Vector3>(), pn = new List<Vector3>();
                List<Vector4> pt = new List<Vector4>();
                List<Vector2> pu = new List<Vector2>();
                foreach (int old in order)
                {
                    pv.Add(v[old] - middle);
                    if (n.Length == v.Length) pn.Add(n[old]);
                    if (tan.Length == v.Length) pt.Add(tan[old]);
                    if (uv.Length == v.Length) pu.Add(uv[old]);
                }
                Mesh part = new Mesh { name = "ls_wreck" };
                part.SetVertices(pv);
                if (pn.Count > 0) part.SetNormals(pn);
                if (pt.Count > 0) part.SetTangents(pt);
                if (pu.Count > 0) part.SetUVs(0, pu);
                part.SetTriangles(tris, 0);
                part.RecalculateBounds();
                Throw(source, part, middle, cloth, true, heart, speed);
            }
        }

        private static void Throw(MeshRenderer source, Mesh mesh, Vector3 middle, bool cloth, bool own, Vector3 heart, Vector3 speed)
        {
            GameObject go = new GameObject("ls_wreck");
            go.layer = LayerMask.NameToLayer("effect");
            go.transform.position = source.transform.TransformPoint(middle);
            go.transform.rotation = source.transform.rotation;
            go.transform.localScale = source.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
            // Only the wood lands on the ground. Rags of cloth drift down and may sink into it.
            if (!cloth) go.AddComponent<BoxCollider>().size = Vector3.Max(mesh.bounds.size * 0.8f, Vector3.one * 0.05f);
            Rigidbody body = go.AddComponent<Rigidbody>();
            body.linearDamping = cloth ? 1.6f : 0.1f;
            body.angularDamping = cloth ? 0.8f : 0.2f;
            Vector3 away = (go.transform.position - heart).normalized;
            body.linearVelocity = speed + away * (cloth ? 1.5f : 2.5f) + Random.onUnitSphere;
            body.angularVelocity = Random.onUnitSphere * (cloth ? 1.2f : 3f);
            WreckPart part = go.AddComponent<WreckPart>();
            part.m_mesh = own ? mesh : null;
            Object.Destroy(go, Random.Range(cloth ? 4f : 3f, cloth ? 7f : 5f));
        }
    }

    /// <summary>Frees the mesh made for one fragment.</summary>
    public class WreckPart : MonoBehaviour
    {
        public Mesh m_mesh;

        private void OnDestroy()
        {
            if (m_mesh != null) Destroy(m_mesh);
        }
    }

    [HarmonyPatch(typeof(WearNTear), "RPC_CreateFragments")]
    internal static class FragmentPatch
    {
        private static bool Prefix(WearNTear __instance)
        {
            Aircraft craft = __instance.GetComponent<Aircraft>();
            if (craft == null) return true;
            Wreck.Scatter(craft);
            return false;
        }
    }
}
