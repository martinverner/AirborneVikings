// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// The heavy airship is a Karve with a longer and broader waist, like a barge. The bow keeps its place and shape, so it fits the same cradles,
    /// and everything behind the waist moves aft.
    /// </summary>
    public static class HeavyHull
    {
        public const float Extra = 3.2f, From = 0.3f, To = -2.2f; // metres added, and the part of the Karve that is drawn out

        public const float Broad = 1.45f, Stern = 1.25f; // how much wider the waist and the stern are

        /// <summary>How many times as wide as the Karve the hull is here. The bow is untouched, so it still fits between the decks of a cradle.</summary>
        public static float Width(float z)
        {
            float into = Mathf.Clamp01((From - z) / 1.7f), aft = Mathf.Clamp01((-5.2f - z) / 1.9f);
            into = into * into * (3f - 2f * into);
            aft = aft * aft * (3f - 2f * aft);
            return Mathf.Lerp(1f, Mathf.Lerp(Broad, Stern, aft), into);
        }

        /// <summary>From a place along the Karve to the same place on the long hull.</summary>
        public static float Stretch(float z)
        {
            return z - Extra * Mathf.Clamp01((From - z) / (From - To));
        }

        public static float Shrink(float z)
        {
            if (z >= From) return z;
            if (z <= To - Extra) return z + Extra;
            float whole = From - To;
            return From - (From - z) * whole / (whole + Extra);
        }

        public static Vector3 Rail(float z)
        {
            Vector3 p = PrefabBuilder.Gunwale(Shrink(z));
            p.x *= Width(z);
            p.z = z;
            return p;
        }

        public static void Lengthen(GameObject prefab)
        {
            Transform root = prefab.transform;
            Transform[] all = prefab.GetComponentsInChildren<Transform>(true);
            Vector3[] was = new Vector3[all.Length];
            Matrix4x4[] before = new Matrix4x4[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                was[i] = root.InverseTransformPoint(all[i].position);
                before[i] = root.worldToLocalMatrix * all[i].localToWorldMatrix;
            }
            // Parents come first, and every position is absolute, so nothing moves twice.
            for (int i = 1; i < all.Length; i++)
            {
                Vector3 p = was[i];
                if (Mathf.Abs(p.z) > 0.01f) p.z = Stretch(p.z);
                p.x *= Width(p.z);
                all[i].position = root.TransformPoint(p);
            }

            Dictionary<string, Mesh> done = new Dictionary<string, Mesh>();
            for (int i = 1; i < all.Length; i++)
            {
                MeshFilter filter = all[i].GetComponent<MeshFilter>();
                if (filter != null && (all[i].name == "hull" || all[i].name.StartsWith("watermask")))
                    filter.sharedMesh = Longer(filter.sharedMesh, before[i], root.worldToLocalMatrix * all[i].localToWorldMatrix, done);
                MeshCollider solid = all[i].GetComponent<MeshCollider>();
                if (solid != null && all[i].name.StartsWith("boat"))
                    solid.sharedMesh = Longer(solid.sharedMesh, before[i], root.worldToLocalMatrix * all[i].localToWorldMatrix, done);
                // The game measures buoyancy from the middle of this box, so the box itself must move.
                if (all[i].name != "FloatCollider" && all[i].name != "OnboardTrigger") continue;
                all[i].localPosition += new Vector3(0f, 0f, -Extra * 0.5f);
                BoxCollider box = all[i].GetComponent<BoxCollider>();
                if (box != null) box.size = new Vector3(box.size.x * 1.3f, box.size.y, box.size.z + Extra / all[i].localScale.z);
            }
        }

        private static Mesh Longer(Mesh mesh, Matrix4x4 before, Matrix4x4 after, Dictionary<string, Mesh> done)
        {
            if (mesh == null || !mesh.isReadable) return mesh;
            string key = mesh.GetInstanceID() + " " + before.m00.ToString("0.00") + " " + before.m23.ToString("0.00");
            Mesh made;
            if (done.TryGetValue(key, out made)) return made;
            made = Object.Instantiate(mesh);
            made.name = "ls_" + mesh.name;
            Vector3[] v = mesh.vertices;
            Matrix4x4 back = after.inverse;
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 p = before.MultiplyPoint3x4(v[i]);
                p.z = Stretch(p.z);
                p.x *= Width(p.z);
                v[i] = back.MultiplyPoint3x4(p);
            }
            made.vertices = v;
            made.RecalculateBounds();
            done[key] = made;
            return made;
        }
    }
}
