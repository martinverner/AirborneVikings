// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System;

namespace AirborneVikings
{
    /// <summary>A fire: wood burns down, and the heat follows with some lag.</summary>
    public class FireModel
    {
        public float Fuel;   // pieces of fuel left
        public float Heat;   // 0..1
        public float DryIn;  // seconds until a wet fire can burn again

        public bool Wet { get { return DryIn > 0f; } }
        public bool Burning { get { return Fuel > 0f && !Wet; } }

        /// <summary>Every time water reaches the fire, the drying time starts over. So it does not light in high waves.</summary>
        public void Water(bool underWater, float dt, float drySeconds)
        {
            DryIn = underWater ? Math.Max(0.1f, drySeconds) : Math.Max(0f, DryIn - dt);
        }

        public void Step(float dt, float maxFuel, float secondsPerFuel, float burnFactor, float heatSeconds)
        {
            if (!Wet) Fuel = Math.Max(0f, Fuel - dt * burnFactor / Math.Max(1f, secondsPerFuel));
            float target = Burning ? Math.Min(1f, Fuel / Math.Max(1f, maxFuel)) : 0f;
            float step = dt / Math.Max(1f, heatSeconds);
            // The fire cools faster than it heats up, and an empty or wet fire loses its heat in a few seconds.
            if (Heat > target) step *= Burning ? 2f : 5f;
            Heat = Heat < target ? Math.Min(target, Heat + step) : Math.Max(target, Heat - step);
        }
    }

    /// <summary>Pure maths without Unity, so it can be tested outside the game.</summary>
    public static class FlightModel
    {
        public const float LiftOffHeat = 0.15f;

        /// <summary>
        /// The paraglider. Level or upwards it flies as slowly and as far as it can. The more you look down, the faster it dives.
        /// up is the vertical part of the look direction, -1..1. A little downwards is normal for the camera and counts as level.
        /// </summary>
        public static void GlideWish(float up, float speed, float sink, out float wantSpeed, out float wantSink)
        {
            float dive = Math.Max(0f, Math.Min(1f, (-up - 0.3f) / 0.6f));
            wantSpeed = speed * (1f + 0.8f * dive);
            wantSink = sink + 13f * dive * dive;
        }

        public const float HangSlow = 8f, HangFast = 32f, HangTrim = -4.5f;

        /// <summary>
        /// The angle a hang glider pilot asks for, in degrees. Looking a little down, with the camera above and behind, gives the longest glide.
        /// Looking level already climbs, so nobody has to fly with the camera down under the wing.
        /// </summary>
        public static float HangWish(float up)
        {
            up += 0.2f;
            if (up > 0f) return HangTrim + (28f - HangTrim) * Math.Min(1f, up / 0.55f);
            return HangTrim - (52f + HangTrim) * Math.Max(0f, Math.Min(1f, (-up - 0.15f) / 0.6f));
        }

        /// <summary>
        /// The hang glider trades height for speed and back. It glides at cruise on the best angle.
        /// Too slow, and the nose drops by itself until there is speed again.
        /// </summary>
        public static void Hang(ref float speed, ref float angle, float wish, float cruise, float dt)
        {
            const float g = 9.81f, rad = (float)Math.PI / 180f;
            float grip = Math.Max(0f, Math.Min(1f, (speed - HangSlow) / 3f));      // 0 = stalled
            // Left to itself, the wing lowers its nose until it is back at cruise. Looking up overrides that.
            float easy = 1f - Math.Max(0f, Math.Min(1f, (wish - HangTrim) / 10f));
            wish -= Math.Min(12f, Math.Max(0f, cruise - speed) * 2f) * easy;
            wish = Math.Min(wish, -14f + (28f + 14f) * grip);
            float step = 38f * dt;
            angle += Math.Max(-step, Math.Min(step, wish - angle));
            // Half of the drag grows with speed and half with slowness, so the longest glide is at cruise and not at a crawl.
            float q = speed * speed / (cruise * cruise), drag = g * (float)Math.Sin(-HangTrim * rad) * 0.5f * (q + 1f / Math.Max(0.05f, q));
            speed += (-g * (float)Math.Sin(angle * rad) - drag) * dt;
            speed = Math.Max(HangSlow * 0.8f, Math.Min(HangFast, speed));
        }

        /// <summary>Turn rate in degrees per second. A fast wing turns in wider curves.</summary>
        public static float HangTurn(float speed) { return Math.Max(18f, Math.Min(52f, 760f / Math.Max(1f, speed))); }

        /// <summary>The heat of two lift fires together. Both full = 1. One full and one out = a quarter, just enough to limp home low.</summary>
        public static float TwoFires(float a, float b)
        {
            return Math.Min(a, b) * 0.75f + Math.Max(a, b) * 0.25f;
        }

        /// <summary>The height above the surface that the heat can carry. Below 0 = not enough heat, the craft goes down.</summary>
        public static float TargetAltitude(float heat, float maxAltitude)
        {
            if (heat <= LiftOffHeat) return -1f;
            return 3f + (heat - LiftOffHeat) / (1f - LiftOffHeat) * (maxAltitude - 3f);
        }

        /// <summary>
        /// How hard the cloth is pushed back, in m/s2. A soft spring, plus a brake that only works on the way in,
        /// so the craft stops against a trunk instead of being thrown back.
        /// </summary>
        public static float ClothPush(float depth, float speedIn)
        {
            return Math.Min(depth * 20f, 12f) + Math.Min(Math.Max(speedIn, 0f) * 14f, 160f);
        }

        public static float WantedClimb(float altitude, float target, float maxClimb, float maxSink)
        {
            float v = target < 0f ? -maxSink : (target - altitude) * 0.3f;
            v = Math.Max(-maxSink, Math.Min(maxClimb, v));
            // Soft landing: slow down close to the surface.
            float soft = 1f + Math.Max(0f, altitude - 2f) * 0.3f;
            return Math.Max(v, -soft);
        }

        /// <summary>The terrain is smoothed: quickly up over hills, slowly down into valleys.</summary>
        public static float SmoothSurface(float current, float sample, float dt)
        {
            float d = sample - current;
            return current + Math.Max(-1.5f * dt, Math.Min(6f * dt, d));
        }

        /// <summary>The strength of the wind, 0..1. Even a light wind gives some speed (Moder, and drifting without coal).</summary>
        public static float ModerWind(float intensity)
        {
            return 0.25f + 0.75f * Math.Max(0f, Math.Min(1f, intensity));
        }

        /// <summary>Turn rate (rad/s) towards a wanted heading. The angle is signed, in radians.</summary>
        public static float TurnToward(float angle, float maxRate)
        {
            return Math.Max(-maxRate, Math.Min(maxRate, angle * 0.8f));
        }

        /// <summary>A fixed height in the world, raised in steps of 10 m until there are at least 15 m clear above the ground.</summary>
        public static float CityHeight(float water, float ground, float height)
        {
            float y = water + height;
            while (y < ground + 15f) y += 10f;
            return y;
        }

        /// <summary>Soft climb: 2 m/s on average, slow start and stop.</summary>
        public static float Rise(float from, float to, float seconds, out bool finished)
        {
            float total = Math.Max(1f, Math.Abs(to - from) / 2f), t = Math.Max(0f, Math.Min(1f, seconds / total));
            finished = seconds >= total;
            return finished ? to : from + (to - from) * t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Wanted speed down into a cradle. The ship is first pulled up over the edge, then in over the berth, and only lowered when it is lined up.
        /// wait is extra metres to wait above, while the ship turns into place.
        /// </summary>
        public static void Settle(float dx, float dy, float dz, float wait, out float vx, out float vy, out float vz)
        {
            float off = (float)Math.Sqrt(dx * dx + dz * dz), above = -dy;
            vy = Math.Max(-2f, Math.Min(2.5f, (dy + Math.Min(3f, Math.Max(0f, off - 0.12f) * 5f) + wait) * 0.9f));
            float pull = off < 0.5f ? 1f : Math.Max(0f, Math.Min(1f, above - 1.4f));
            float v = Math.Min(3.5f, off * 0.9f) * pull / Math.Max(0.001f, off);
            vx = dx * v;
            vz = dz * v;
        }

        /// <summary>
        /// A steady clock for movement. The world's clock jumps as seen from the physics, so we count ourselves and only correct slowly towards it.
        /// </summary>
        public static float Clock(float mine, float world, float dt)
        {
            float next = mine + dt, off = world - next;
            return Math.Abs(off) > 0.6f ? world : next + off * 0.02f;
        }

        /// <summary>
        /// Wanted speed in towards the berth. If the craft is off line, it is first held out in the direction out:
        /// to the side at a quay, upwards at a cradle. slack is how far off line it may be, and steep how fast it gives way.
        /// </summary>
        public static void Moor(float dx, float dy, float dz, float outX, float outY, float outZ, float slack, float steep, out float vx, out float vy, out float vz)
        {
            float side = dx * outX + dy * outY + dz * outZ, ax = dx - side * outX, ay = dy - side * outY, az = dz - side * outZ;
            float off = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
            float away = Math.Min(3f, Math.Max(0f, off - slack) * steep);
            vx = (dx + outX * away) * 0.9f; vy = (dy + outY * away) * 0.9f; vz = (dz + outZ * away) * 0.9f;
            float v = (float)Math.Sqrt(vx * vx + vy * vy + vz * vz);
            if (v > 2.5f) { vx *= 2.5f / v; vy *= 2.5f / v; vz *= 2.5f / v; }
        }

        /// <summary>Lean in degrees: the distance of the centre of gravity from the centre, damped by the centre's own counterweight. 8 at most.</summary>
        public static float Lean(float momentX, float momentZ, float weight, float strength)
        {
            float offset = (float)Math.Sqrt(momentX * momentX + momentZ * momentZ) / (1500f + Math.Max(0f, weight));
            return Math.Min(8f, offset * 3f * strength);
        }

        public const float WorldLimit = 10300f;

        /// <summary>Removes outward speed at the edge of the world and gives a gentle push back if you have gone too far.</summary>
        public static void KeepInWorld(float px, float pz, float vx, float vz, out float x, out float z)
        {
            x = vx; z = vz;
            float r = (float)Math.Sqrt(px * px + pz * pz);
            if (r <= WorldLimit) return;
            float nx = px / r, nz = pz / r, outward = vx * nx + vz * nz;
            float allowed = -Math.Min(3f, (r - WorldLimit) * 0.2f);
            if (outward <= allowed) return;
            x += nx * (allowed - outward);
            z += nz * (allowed - outward);
        }

        public static float Approach(float have, float want, float gain, float maxAccel)
        {
            return Math.Max(-maxAccel, Math.Min(maxAccel, (want - have) * gain));
        }
    }
}
