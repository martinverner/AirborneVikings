// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Puts the hands of a player around a pole and stretches the legs out behind. It works on top of whatever the game is animating,
    /// after the animation of each picture, so nothing has to be put back.
    /// </summary>
    public class Grip
    {
        private class Side
        {
            public float s; // -1 = left, 1 = right
            public Transform arm, fore, hand, index, middle, pinky, thigh, shin, foot;
            public readonly List<Transform> fingers = new List<Transform>();
            public readonly List<Quaternion> open = new List<Quaternion>();
        }

        private static readonly float[] s_curl = { 50f, 70f, 45f };
        private readonly Side[] m_sides = new Side[2];
        public readonly bool Complete;

        public Grip(GameObject look)
        {
            Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
            foreach (Transform t in look.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones[t.name] = t;
            Complete = true;
            for (int i = 0; i < 2; i++)
            {
                string n = i == 0 ? "Left" : "Right";
                Side a = m_sides[i] = new Side { s = i == 0 ? -1f : 1f };
                Complete &= bones.TryGetValue(n + "Arm", out a.arm) & bones.TryGetValue(n + "ForeArm", out a.fore) & bones.TryGetValue(n + "Hand", out a.hand)
                    & bones.TryGetValue(n + "HandIndex1", out a.index) & bones.TryGetValue(n + "HandMiddle1", out a.middle) & bones.TryGetValue(n + "HandPinky1", out a.pinky)
                    & bones.TryGetValue(n + "UpLeg", out a.thigh) & bones.TryGetValue(n + "Leg", out a.shin) & bones.TryGetValue(n + "Foot", out a.foot);
                foreach (string f in new[] { "Index", "Middle", "Ring", "Pinky" })
                    for (int k = 1; k <= 3; k++)
                    {
                        Transform t;
                        if (!bones.TryGetValue(n + "Hand" + f + k, out t)) continue;
                        a.fingers.Add(t);
                        a.open.Add(t.localRotation);
                    }
            }
        }

        /// <summary>
        /// Hold on. hold = the place on the pole for the right hand in the space of the wing, mirrored for the left. finger = where the fingers point
        /// before they close, thumb = the way along the pole to the thumb, elbow = where the elbow goes. All for the right hand.
        /// </summary>
        public void Hold(Transform wing, Vector3 hold, Vector3 finger, Vector3 thumb, Vector3 elbow, float weight)
        {
            if (!Complete || weight <= 0f) return;
            foreach (Side a in m_sides)
            {
                Vector3 f = wing.rotation * Mirror(finger, a.s).normalized, th = wing.rotation * Mirror(thumb, a.s).normalized;
                Vector3 back = Vector3.Cross(f, th) * -a.s; // away from the palm
                // The pole lies in the hollow where the fingers begin
                Vector3 wrist = wing.position + wing.rotation * Mirror(hold, a.s) - f * 0.085f + back * 0.035f;
                Quaternion was = a.arm.rotation;
                Reach(a, wrist, wing.rotation * Mirror(elbow, a.s), weight);

                Vector3 nowF = a.middle.position - a.hand.position, nowT = a.index.position - a.pinky.position;
                Quaternion turned = Quaternion.LookRotation(f, th) * Quaternion.Inverse(Quaternion.LookRotation(nowF, nowT)) * a.hand.rotation;
                a.hand.rotation = Quaternion.Slerp(a.hand.rotation, turned, weight);
                Vector3 axis = Vector3.Cross(f, -back);
                for (int i = 0; i < a.fingers.Count; i++)
                {
                    a.fingers[i].localRotation = Quaternion.Slerp(a.fingers[i].localRotation, a.open[i], weight);
                    a.fingers[i].rotation = Quaternion.AngleAxis(s_curl[i % 3] * weight, axis) * a.fingers[i].rotation;
                }
            }
        }

        private static Vector3 Mirror(Vector3 v, float s) { return new Vector3(v.x * s, v.y, v.z); }

        /// <summary>Shoulder and elbow, solved as the triangle they are.</summary>
        private static void Reach(Side a, Vector3 target, Vector3 elbow, float weight)
        {
            float upper = Vector3.Distance(a.arm.position, a.fore.position), lower = Vector3.Distance(a.fore.position, a.hand.position);
            Vector3 way = target - a.arm.position;
            float d = Mathf.Clamp(way.magnitude, 0.05f, (upper + lower) * 0.995f);
            way.Normalize();
            float cos = Mathf.Clamp((upper * upper + d * d - lower * lower) / (2f * upper * d), -1f, 1f);
            Vector3 side = (elbow - way * Vector3.Dot(elbow, way)).normalized;
            Vector3 joint = a.arm.position + way * upper * cos + side * upper * Mathf.Sqrt(1f - cos * cos), end = a.arm.position + way * d;
            Point(a.arm, a.fore, joint - a.arm.position, weight);
            Point(a.fore, a.hand, end - a.fore.position, weight);
        }

        /// <summary>Turns a bone so the next one lies in this direction.</summary>
        private static void Point(Transform bone, Transform next, Vector3 dir, float weight)
        {
            bone.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(next.position - bone.position, dir), weight) * bone.rotation;
        }

        /// <summary>The legs hang straight out behind and swing a little. down = from the hips towards the feet, belly = the way the pilot faces.</summary>
        public void Trail(Vector3 down, Vector3 belly, float weight)
        {
            if (!Complete || weight <= 0f) return;
            foreach (Side a in m_sides)
            {
                float sway = Mathf.Sin(Time.time * 1.7f + a.s * 0.8f) * 0.05f;
                Point(a.thigh, a.shin, down + belly * (0.03f + sway), weight);
                Point(a.shin, a.foot, down - belly * (0.12f - sway), weight);
            }
        }
    }
}
