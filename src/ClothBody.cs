// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// The balloon cloth bumps into trees, rocks, hills and buildings. It is measured with a few spheres instead of real colliders:
    /// a collider that size would block the camera, move the centre of mass and get in the way of building.
    /// </summary>
    public static class ClothBody
    {
        // Height above the deck, distance along the keel, radius
        private static readonly Vector3[] s_balloon = { new Vector3(10.4f, 0f, 3.9f), new Vector3(6.3f, 0f, 2.1f) };
        private static readonly Vector3[] s_airship = {
            new Vector3(7.2f, 0f, 2.55f), new Vector3(7.2f, 2.4f, 2.35f), new Vector3(7.2f, -2.4f, 2.35f),
            new Vector3(7.2f, 4.6f, 1.75f), new Vector3(7.2f, -4.6f, 1.75f) };

        private static readonly Vector3[] s_heavy = {
            new Vector3(7.7f, -1.6f, 2.95f), new Vector3(7.7f, 1.4f, 2.75f), new Vector3(7.7f, -4.6f, 2.75f),
            new Vector3(7.7f, 4.4f, 2f), new Vector3(7.7f, -7.6f, 2f) };

        private static readonly Collider[] s_near = new Collider[48];
        private static SphereCollider s_probe;
        private static int s_mask;

        /// <summary>Pushes the craft out of whatever the cloth touches. Returns true when it touches something.</summary>
        public static bool Push(Aircraft craft, Rigidbody body, bool pieces)
        {
            if (s_probe == null)
            {
                // Only used for measuring. It lies far below the world and touches nothing.
                GameObject go = new GameObject("ls_cloth_probe");
                Object.DontDestroyOnLoad(go);
                go.transform.position = new Vector3(0f, -20000f, 0f);
                s_probe = go.AddComponent<SphereCollider>();
                s_probe.isTrigger = true;
                s_mask = LayerMask.GetMask("Default", "static_solid", "terrain");
            }
            int mask = pieces ? s_mask | LayerMask.GetMask("piece") : s_mask;
            Vector3 speed = body.linearVelocity, sum = Vector3.zero, twist = Vector3.zero;
            bool touched = false;
            foreach (Vector3 s in craft.m_heavy ? s_heavy : craft.m_airship ? s_airship : s_balloon)
            {
                Vector3 centre = craft.m_rig.TransformPoint(new Vector3(0f, s.x, s.y));
                int n = Physics.OverlapSphereNonAlloc(centre, s.z, s_near, mask, QueryTriggerInteraction.Ignore);
                s_probe.radius = s.z;
                for (int i = 0; i < n; i++)
                {
                    Collider c = s_near[i];
                    if (c == null || c.attachedRigidbody != null) continue; // loose things and the craft itself
                    Vector3 away;
                    float depth;
                    if (!Physics.ComputePenetration(s_probe, centre, Quaternion.identity, c, c.transform.position, c.transform.rotation, out away, out depth)) continue;
                    // The cloth slides off sideways. It never rests on a treetop, or the craft could not land in a wood.
                    if (away.y > 0f) away.y = 0f;
                    if (away.sqrMagnitude < 0.01f) continue;
                    away.Normalize();
                    Vector3 push = away * FlightModel.ClothPush(depth, -Vector3.Dot(speed, away));
                    speed += push * Time.fixedDeltaTime; // the next contact sees what this one has already stopped
                    sum += push;
                    twist += Vector3.Cross(centre - body.worldCenterOfMass, push);
                    touched = true;
                }
            }
            if (!touched) return false;
            body.WakeUp();
            body.AddForce(sum, ForceMode.Acceleration);
            // The craft swings and turns a little with the blow. Level() brings it back.
            body.AddTorque(Vector3.ClampMagnitude(twist * 0.02f, 3f), ForceMode.Acceleration);
            return true;
        }
    }
}
