// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System;

namespace AirborneVikings
{
    /// <summary>Et bål: brænde brænder ned, og varmen følger efter med træghed.</summary>
    public class FireModel
    {
        public float Fuel;   // stykker brændsel tilbage
        public float Heat;   // 0..1
        public float DryIn;  // sekunder til et vådt bål kan brænde igen

        public bool Wet { get { return DryIn > 0f; } }
        public bool Burning { get { return Fuel > 0f && !Wet; } }

        /// <summary>Hver gang vandet når bålet, starter tørretiden forfra. I høje bølger tænder det derfor ikke.</summary>
        public void Water(bool underWater, float dt, float drySeconds)
        {
            DryIn = underWater ? Math.Max(0.1f, drySeconds) : Math.Max(0f, DryIn - dt);
        }

        public void Step(float dt, float maxFuel, float secondsPerFuel, float burnFactor, float heatSeconds)
        {
            if (!Wet) Fuel = Math.Max(0f, Fuel - dt * burnFactor / Math.Max(1f, secondsPerFuel));
            float target = Burning ? Math.Min(1f, Fuel / Math.Max(1f, maxFuel)) : 0f;
            float step = dt / Math.Max(1f, heatSeconds);
            // Bålet køler hurtigere, end det varmer op, og et tomt eller vådt bål mister varmen på få sekunder.
            if (Heat > target) step *= Burning ? 2f : 5f;
            Heat = Heat < target ? Math.Min(target, Heat + step) : Math.Max(target, Heat - step);
        }
    }

    /// <summary>Ren matematik uden Unity, så den kan testes uden for spillet.</summary>
    public static class FlightModel
    {
        public const float LiftOffHeat = 0.15f;

        /// <summary>Højden over overfladen, som varmen kan bære. Under 0 = ikke nok varme, farten går nedad.</summary>
        public static float TargetAltitude(float heat, float maxAltitude)
        {
            if (heat <= LiftOffHeat) return -1f;
            return 3f + (heat - LiftOffHeat) / (1f - LiftOffHeat) * (maxAltitude - 3f);
        }

        public static float WantedClimb(float altitude, float target, float maxClimb, float maxSink)
        {
            float v = target < 0f ? -maxSink : (target - altitude) * 0.3f;
            v = Math.Max(-maxSink, Math.Min(maxClimb, v));
            // Blød landing: brems ned tæt på overfladen.
            float soft = 1f + Math.Max(0f, altitude - 2f) * 0.3f;
            return Math.Max(v, -soft);
        }

        /// <summary>Terrænet udglattes: hurtigt op over bakker, langsomt ned i dale.</summary>
        public static float SmoothSurface(float current, float sample, float dt)
        {
            float d = sample - current;
            return current + Math.Max(-1.5f * dt, Math.Min(6f * dt, d));
        }

        /// <summary>Vindens styrke 0..1. Selv svag vind giver lidt fart (Moder og drift uden kul).</summary>
        public static float ModerWind(float intensity)
        {
            return 0.25f + 0.75f * Math.Max(0f, Math.Min(1f, intensity));
        }

        /// <summary>Drejefart (rad/s) mod en ønsket retning. Vinklen er med fortegn, i radianer.</summary>
        public static float TurnToward(float angle, float maxRate)
        {
            return Math.Max(-maxRate, Math.Min(maxRate, angle * 0.8f));
        }

        /// <summary>Fast højde i verden, hævet i trin på 10 m, til der er mindst 15 m fri over jorden.</summary>
        public static float CityHeight(float water, float ground, float height)
        {
            float y = water + height;
            while (y < ground + 15f) y += 10f;
            return y;
        }

        /// <summary>Blød stigning: 2 m/s i snit, langsom start og stop.</summary>
        public static float Rise(float from, float to, float seconds, out bool finished)
        {
            float total = Math.Max(1f, Math.Abs(to - from) / 2f), t = Math.Max(0f, Math.Min(1f, seconds / total));
            finished = seconds >= total;
            return finished ? to : from + (to - from) * t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Ønsket fart ned i en vugge. Skibet trækkes først op over kanten, så ind over pladsen, og sænkes først, når det sidder lige.
        /// wait er ekstra meter at vente i højden, mens skibet drejer på plads.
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
        /// Jævnt ur til bevægelser. Verdenens ur går i ryk set fra fysikken, så vi tæller selv og retter kun langsomt ind efter det.
        /// </summary>
        public static float Clock(float mine, float world, float dt)
        {
            float next = mine + dt, off = world - next;
            return Math.Abs(off) > 0.6f ? world : next + off * 0.02f;
        }

        /// <summary>
        /// Ønsket fart ind mod pladsen. Er fartøjet skævt for den, holdes det først ud i retningen out:
        /// til siden ved en kaj, opad ved en vugge. slack er, hvor skævt det må ligge, og steep hvor hurtigt det viger.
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

        /// <summary>Hældning i grader: tyngdepunktets afstand fra centret, dæmpet af centrets egen modvægt. Højst 8.</summary>
        public static float Lean(float momentX, float momentZ, float weight, float strength)
        {
            float offset = (float)Math.Sqrt(momentX * momentX + momentZ * momentZ) / (1500f + Math.Max(0f, weight));
            return Math.Min(8f, offset * 3f * strength);
        }

        public const float WorldLimit = 10300f;

        /// <summary>Fjerner farten udad ved verdens kant og giver et blidt skub ind, hvis man er kommet for langt.</summary>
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
