// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// The great centre balloon. It is small on the ground, so it can be built among trees, and unfolds while the city rises.
    /// </summary>
    public class SkyEnvelope : MonoBehaviour
    {
        /// <summary>The height of the neck above the deck: small and unfolded. There is room for houses under the big one.</summary>
        public const float NeckSmall = 8.5f, Neck = 11f, Small = 0.25f;

        public Transform m_bag;
        public Transform[] m_ropes;
        public Vector3[] m_feet, m_tops; // m_tops is measured from the middle of the neck at full size

        public static readonly List<SkyEnvelope> All = new List<SkyEnvelope>();

        /// <summary>The shape of the balloon at full size: x is the radius, y the height above the neck.</summary>
        public static Vector2[] Shape;

        private SkyAnchor m_anchor;
        private float m_shown = -1f;

        private void Start()
        {
            m_anchor = GetComponent<SkyAnchor>();
            if (m_anchor != null && m_anchor.Ready()) All.Add(this);
            Apply(m_anchor != null ? m_anchor.Progress : 0f);
        }

        private void OnDestroy() { All.Remove(this); }

        /// <summary>Is the point inside the shape? Measured from the middle of the neck. slack gives a little leeway at the cloth.</summary>
        public static bool Inside(Vector2[] shape, float x, float y, float z, float slack)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            for (int i = 1; i < shape.Length; i++)
            {
                if (y < shape[i - 1].y || y > shape[i].y) continue;
                float t = (y - shape[i - 1].y) / Mathf.Max(0.001f, shape[i].y - shape[i - 1].y);
                return r < shape[i - 1].x + (shape[i].x - shape[i - 1].x) * t - slack;
            }
            return false;
        }

        private static GameObject s_ghost;
        private static MeshRenderer[] s_parts;

        /// <summary>
        /// Does the piece the player holds go into one of the great balloons? Each of its models is tested in the middle,
        /// on the sides and out towards the corners, so the small balloons on a foundation count too.
        /// </summary>
        public static bool Hits(GameObject ghost)
        {
            if (Shape == null || All.Count == 0) return false;
            Vector3 at = ghost.transform.position;
            foreach (SkyEnvelope city in All)
            {
                if (city.gameObject == ghost || city.m_bag == null || (city.transform.position - at).magnitude > 100f) continue;
                if (s_ghost != ghost)
                {
                    s_ghost = ghost;
                    s_parts = ghost.GetComponentsInChildren<MeshRenderer>();
                }
                foreach (MeshRenderer part in s_parts)
                {
                    if (part == null || !part.enabled || part.name == "ls_beam") continue;
                    MeshFilter filter = part.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    Bounds box = filter.sharedMesh.bounds;
                    for (int x = -1; x <= 1; x++)
                        for (int y = -1; y <= 1; y++)
                            for (int z = -1; z <= 1; z++)
                            {
                                float reach = Mathf.Abs(x) + Mathf.Abs(y) + Mathf.Abs(z) > 1 ? 0.75f : 1f;
                                Vector3 p = box.center + Vector3.Scale(box.extents, new Vector3(x, y, z)) * reach;
                                p = city.m_bag.InverseTransformPoint(part.transform.TransformPoint(p));
                                if (Inside(Shape, p.x, p.y, p.z, 0.1f)) return true;
                            }
                }
            }
            return false;
        }

        private void Update()
        {
            float want = m_anchor != null ? m_anchor.Progress : 0f;
            if (want != m_shown) Apply(want);
        }

        private void Apply(float progress)
        {
            m_shown = progress;
            float t = Mathf.SmoothStep(0f, 1f, progress), size = Mathf.Lerp(Small, 1f, t);
            Vector3 neck = new Vector3(0f, Mathf.Lerp(NeckSmall, Neck, t), 0f);
            m_bag.localPosition = neck;
            m_bag.localScale = Vector3.one * size;
            for (int i = 0; i < m_ropes.Length; i++) Stretch(m_ropes[i], m_feet[i], neck + m_tops[i] * size);
        }

        /// <summary>The rope is one metre long along z and is stretched between the two points.</summary>
        public static void Stretch(Transform rope, Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            rope.localPosition = from;
            rope.localRotation = Quaternion.LookRotation(d, Vector3.forward);
            rope.localScale = new Vector3(1f, 1f, d.magnitude);
        }
    }

    /// <summary>You cannot build through the cloth of the great balloon. Applies to all build pieces, also the game's own.
    /// Nor can a new balloon be placed under something that already hangs up there.</summary>
    [HarmonyPatch(typeof(Player), "UpdatePlacementGhost")]
    internal static class EnvelopePatch
    {
        /// <summary>Why the piece cannot stand here. null = it can.</summary>
        public static string Why;

        private static string Reason(GameObject ghost)
        {
            if (ghost == null || !ghost.activeSelf) return null;
            if (SkyEnvelope.Hits(ghost)) return "$ls_in_balloon";
            SkyPiece sky = ghost.GetComponent<SkyPiece>();
            if (sky == null || sky.m_size.x <= 0f) return null;
            if (ghost.GetComponent<SkyAnchor>() != null) return SkyAnchor.Under(ghost) ? "$ls_center_under" : null;
            Deck deck = sky.Deck();
            foreach (SkyPiece other in SkyPiece.All) if (Deck.Clash(deck, other.Deck())) return "$ls_no_room";
            return null;
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(GameObject ___m_placementGhost, ref Player.PlacementStatus ___m_placementStatus)
        {
            Why = Reason(___m_placementGhost);
            if (Why == null) return;
            ___m_placementStatus = Player.PlacementStatus.Invalid;
            Piece piece = ___m_placementGhost.GetComponent<Piece>();
            if (piece != null) piece.SetInvalidPlacementHeightlight(true);
        }
    }
}
