// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Rebuilds the pieces of the sky city from the game's wooden floor. They always have full support as wood (100), and the game
    /// needs more than 100 for stone. So you can build in wood up here, but stone walls fall apart.
    /// </summary>
    public static class SkyBuilder
    {
        private const float Top = 0.1f; // the same height as the game's wooden floor, so walls and floors fit

        /// <summary>The iron fire pit of the game. Set before anything is built.</summary>
        public static GameObject IronPit;

        public static void Center(GameObject prefab, GameObject firePit)
        {
            Material hull = Prepare(prefab, 8, 8, 2500f, 8f);
            prefab.GetComponent<Piece>().m_groundOnly = true; // not on top of a city or a floor
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Material cloth = Shapes.Cloth(hull, new Color(0.62f, 0.13f, 0.10f), new Color(0.86f, 0.80f, 0.66f), 32, false, 1024);
            Transform root = prefab.transform;

            PocketBalloon.Template = PocketVisual(hull);

            Transform lean = new GameObject("ls_lean").transform; // leans with the balance of the city
            lean.SetParent(root, false);

            // About 52 m wide and 60 m tall. Measured from the neck.
            Vector2[] points = { new Vector2(6.4f, 0f), new Vector2(11.4f, 4.6f), new Vector2(17.8f, 11.8f), new Vector2(23.2f, 21.2f),
                new Vector2(26f, 32f), new Vector2(24.8f, 42.8f), new Vector2(20f, 51.6f), new Vector2(11.4f, 58f), new Vector2(0.01f, 60.4f) };
            Vector2[] profile = Smooth(points, 4);
            SkyEnvelope.Shape = profile;
            Transform bag = new GameObject("ls_bag").transform;
            bag.SetParent(lean, false);
            bag.localPosition = new Vector3(0f, SkyEnvelope.Neck, 0f);
            new Shapes().Lathe(profile, false, Vector3.zero, 96, true).Build("ls_city_envelope", bag, cloth);
            Glow(prefab, bag, profile, Vector3.zero, 96, 32, RedLight, CreamLight);
            Lantern(prefab, bag, hull, new Vector3(0f, 0.2f, 0f), 7f, new Vector3(0f, -1.5f, 0f), 45f, 1.6f);
            SkyBirds.Feather = Shapes.Iron(hull);
            prefab.AddComponent<SkyBirds>();

            // A net outside the cloth, so you can see that this is what carries
            const int lines = 16;
            Shapes net = new Shapes();
            for (int i = 0; i < lines; i++)
                for (int k = 1; k < profile.Length; k++) net.Rope(OnBag(profile[k - 1], i, lines), OnBag(profile[k], i, lines), 0.13f);
            foreach (int k in new[] { 8, 16, 24 })
                for (int i = 0; i < 48; i++) net.Rope(OnBag(profile[k], i, 48), OnBag(profile[k], i + 1, 48), 0.13f);
            net.Build("ls_city_net", bag, rope);
            Vector2[] hoop = { new Vector2(6.35f, -0.3f), new Vector2(6.85f, -0.3f), new Vector2(6.85f, 0.3f), new Vector2(6.35f, 0.3f), new Vector2(6.35f, -0.3f) };
            new Shapes().Lathe(hoop, false, Vector3.zero, 48, false).Build("ls_city_hoop", bag, wood);

            // Thick ropes from the edge of the deck up to the ring
            SkyEnvelope envelope = prefab.AddComponent<SkyEnvelope>();
            envelope.m_bag = bag;
            envelope.m_ropes = new Transform[lines];
            envelope.m_feet = new Vector3[lines];
            envelope.m_tops = new Vector3[lines];
            for (int i = 0; i < lines; i++)
            {
                float a = i * Mathf.PI * 2f / lines, x = Mathf.Cos(a), z = Mathf.Sin(a), edge = 3.85f / Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
                envelope.m_feet[i] = new Vector3(x * edge, -0.35f, z * edge);
                envelope.m_tops[i] = new Vector3(x * 6.6f, 0f, z * 6.6f);
                envelope.m_ropes[i] = new Shapes().Rope(Vector3.zero, Vector3.forward, 0.07f).Build("ls_city_ropes", lean, rope).transform;
                SkyEnvelope.Stretch(envelope.m_ropes[i], envelope.m_feet[i], bag.localPosition + envelope.m_tops[i]);
            }
            Frame(root, wood, 8f, 8f);
            Pump(root, hull, new Vector3(-2.75f, Top, 2.75f), 135f);

            GameObject flame = new GameObject("ls_flame");
            flame.transform.SetParent(root, false);
            bool iron = IronPit != null; // the big fire bowl of the game stands on its own legs, the camp fire needs a plinth
            flame.transform.localPosition = new Vector3(0f, iron ? Top : Top + 0.8f, 0f);
            flame.layer = LayerMask.NameToLayer("piece");
            BoxCollider box = flame.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, iron ? 0.52f : -0.4f, 0f);
            box.size = iron ? new Vector3(2.9f, 1.04f, 2.9f) : new Vector3(3.1f, 0.8f, 3.1f);
            Vector2[] wall = { new Vector2(2.15f, -0.83f), new Vector2(2.1f, -0.55f), new Vector2(1.95f, -0.5f), new Vector2(1.9f, -0.05f), new Vector2(1.84f, 0f), new Vector2(0.01f, 0f) };
            if (!iron) new Shapes().Lathe(wall, false, Vector3.zero, 36, false).Build("ls_plinth", flame.transform, Shapes.Stone(hull));
            GameObject low, high, burning;
            PrefabBuilder.CampFire(flame.transform, iron ? IronPit : firePit, iron ? 2.2f : 2.6f, out burning, out low, out high, true);
            burning.SetActive(true);
            high.SetActive(true);
            low.SetActive(false);
            // Flames and light do not follow the size by themselves
            foreach (ParticleSystem p in flame.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = p.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.simulationSpace = ParticleSystemSimulationSpace.Local; // the flames follow along upwards
            }
            foreach (Light light in flame.GetComponentsInChildren<Light>(true))
            {
                light.range *= 2.2f;
                light.intensity *= 1.4f;
            }
            flame.AddComponent<SkyFlame>();
            prefab.AddComponent<SkyAnchor>();
            prefab.AddComponent<SkyBalance>().m_lean = lean;
        }

        /// <summary>The balloon blower: a barrel, bellows and a balloon being inflated.</summary>
        public static void PumpPiece(GameObject prefab)
        {
            Material hull = Prepare(prefab, 0, 0, 200f, 0f, false);
            WearNTear wear = prefab.GetComponent<WearNTear>();
            wear.m_noSupportWear = true; // must stand on something, like other furniture
            wear.m_supports = false;
            Pump(prefab.transform, hull, Vector3.zero, 0f);
        }

        private static void Pump(Transform root, Material hull, Vector3 at, float yaw)
        {
            Material wood = Shapes.Planks(hull), iron = Shapes.Iron(hull), rope = Shapes.Hemp(hull);
            GameObject pump = new GameObject("ls_pump");
            pump.transform.SetParent(root, false);
            pump.transform.localPosition = at;
            pump.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            pump.layer = LayerMask.NameToLayer("piece");
            BoxCollider box = pump.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.7f, 0f);
            box.size = new Vector3(0.95f, 1.4f, 0.95f);
            pump.AddComponent<BalloonPump>();

            Vector2[] barrel = { new Vector2(0.34f, 0f), new Vector2(0.42f, 0.25f), new Vector2(0.44f, 0.45f), new Vector2(0.42f, 0.65f), new Vector2(0.34f, 0.9f), new Vector2(0.01f, 0.9f) };
            new Shapes().Lathe(barrel, false, Vector3.zero, 16, false).Build("ls_pump_barrel", pump.transform, wood);
            Shapes metal = new Shapes();
            foreach (float y in new[] { 0.2f, 0.62f })
                metal.Lathe(new[] { new Vector2(0.4f, y), new Vector2(0.455f, y + 0.02f), new Vector2(0.455f, y + 0.08f), new Vector2(0.4f, y + 0.1f) }, false, Vector3.zero, 16, false);
            metal.Lathe(new[] { new Vector2(0.2f, 0.9f), new Vector2(0.09f, 1.05f), new Vector2(0.06f, 1.35f), new Vector2(0.08f, 1.38f) }, false, Vector3.zero, 12, true);
            metal.Build("ls_pump_iron", pump.transform, iron);
            // Bellows with a handle on the side
            Shapes bellows = new Shapes();
            bellows.Box(new Vector3(0f, 0.52f, 0.52f), new Vector3(0.5f, 0.05f, 0.42f), Quaternion.identity);
            bellows.Box(new Vector3(0f, 0.82f, 0.54f), new Vector3(0.5f, 0.05f, 0.46f), Quaternion.Euler(-18f, 0f, 0f));
            bellows.Rope(new Vector3(0f, 0.9f, 0.7f), new Vector3(0f, 1.12f, 1.05f), 0.035f);
            bellows.Build("ls_pump_bellows", pump.transform, wood);
            new Shapes().Box(new Vector3(0f, 0.67f, 0.5f), new Vector3(0.42f, 0.26f, 0.34f), Quaternion.identity).Build("ls_pump_leather", pump.transform, rope);
            new Shapes().Lathe(Small(0.42f, 1.36f), false, Vector3.zero, 20, false).Build("ls_pump_balloon", pump.transform, SmallCloth(hull));
        }

        private static Vector2[] Small(float r, float y)
        {
            return new[] { new Vector2(r * 0.1f, y), new Vector2(r * 0.45f, y + r * 0.5f), new Vector2(r * 0.88f, y + r * 1.2f), new Vector2(r, y + r * 1.8f),
                new Vector2(r * 0.86f, y + r * 2.35f), new Vector2(r * 0.5f, y + r * 2.7f), new Vector2(0.01f, y + r * 2.82f) };
        }

        private static Material SmallCloth(Material hull)
        {
            return Shapes.Cloth(hull, new Color(0.62f, 0.13f, 0.10f), new Color(0.86f, 0.80f, 0.66f), 8, false);
        }

        /// <summary>The small balloon you carry. The origin is at the shoulders.</summary>
        public static GameObject PocketVisual(Material hull)
        {
            GameObject go = new GameObject("ls_pocket_balloon");
            go.SetActive(false);
            Object.DontDestroyOnLoad(go);
            new Shapes().Lathe(Small(0.85f, 1.3f), false, Vector3.zero, 24, false).Build("ls_pocket_bag", go.transform, SmallCloth(hull));
            Shapes line = new Shapes();
            foreach (int s in new[] { -1, 1 }) line.Rope(new Vector3(s * 0.2f, 0f, 0f), new Vector3(s * 0.05f, 1.32f, 0f), 0.018f);
            line.Build("ls_pocket_rope", go.transform, Shapes.Hemp(hull));
            return go;
        }

        private static Vector3 OnBag(Vector2 p, int i, int count)
        {
            float a = i * Mathf.PI * 2f / count, r = p.x + 0.06f;
            return new Vector3(Mathf.Cos(a) * r, p.y, Mathf.Sin(a) * r);
        }

        /// <summary>A smooth curve through the points (Catmull-Rom).</summary>
        private static Vector2[] Smooth(Vector2[] p, int steps)
        {
            Vector2[] r = new Vector2[(p.Length - 1) * steps + 1];
            for (int i = 0; i < r.Length; i++)
            {
                int k = Mathf.Min(i / steps, p.Length - 2);
                float t = i / (float)steps - k;
                Vector2 a = p[Mathf.Max(k - 1, 0)], b = p[k], c = p[k + 1], d = p[Mathf.Min(k + 2, p.Length - 1)];
                r[i] = new Vector2(Mathf.Max(0.01f, Curve(a.x, b.x, c.x, d.x, t)), Curve(a.y, b.y, c.y, d.y, t));
            }
            return r;
        }

        private static float Curve(float a, float b, float c, float d, float t)
        {
            return 0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * t * t + (3f * b - a - 3f * c + d) * t * t * t);
        }

        public static void Foundation(GameObject prefab)
        {
            Material hull = Prepare(prefab, 4, 4, 800f, 4f);
            // It cost 14 wood until 0.25.0. It still weighs as much, or cities that are already built would start to lean
            prefab.GetComponent<SkyPiece>().m_factor = 0.4f * 28.8f / 16.8f;
            Transform root = prefab.transform;
            Frame(root, Shapes.Planks(hull), 4f, 4f);
            Bags(root, hull, 0.95f, new[] { new Vector2(-1f, -1f), new Vector2(1f, -1f), new Vector2(-1f, 1f), new Vector2(1f, 1f) });
        }

        /// <summary>
        /// Heavy foundation, 12x12 metres in 3x3 squares. A big balloon high above each corner lifts everything that stands on it, and the whole floor can be used.
        /// Neighbours attach in the middle of each side, where the ropes are open.
        /// </summary>
        public static void HeavyFoundation(GameObject prefab)
        {
            Material hull = Prepare(prefab, 12, 12, 2500f, 8f);
            SkyPiece sky = prefab.GetComponent<SkyPiece>();
            sky.m_heavy = true;
            sky.m_bag = new Vector3(9f, 17.6f, 0.9f);
            // As strong as iron, so stone and heavy machines can stand on it too
            prefab.GetComponent<WearNTear>().m_materialType = WearNTear.MaterialType.Iron;
            Transform root = prefab.transform;
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull), iron = Shapes.Iron(hull);

            Frame(root, wood, 12f, 12f);
            Shapes beams = new Shapes(), posts = new Shapes(), rails = new Shapes(), ropes = new Shapes(), bands = new Shapes(), bags = new Shapes();
            foreach (int s in new[] { -1, 1 })
            {
                // Double beams lengthwise and crosswise
                beams.Box(new Vector3(s * 2f, Top - 0.42f, 0f), new Vector3(0.32f, 0.3f, 11.8f), Quaternion.identity);
                beams.Box(new Vector3(0f, Top - 0.42f, s * 2f), new Vector3(11.8f, 0.3f, 0.32f), Quaternion.identity);
                beams.Box(new Vector3(s * 5.8f, Top - 0.42f, 0f), new Vector3(0.32f, 0.3f, 11.8f), Quaternion.identity);
                beams.Box(new Vector3(0f, Top - 0.42f, s * 5.8f), new Vector3(11.8f, 0.3f, 0.32f), Quaternion.identity);
                foreach (int z in new[] { -1, 1 })
                {
                    Vector3 c = new Vector3(s * 4f, 0f, z * 4f);
                    // The balloon
                    const float up = 9f; // clear height for houses and chimneys on the whole platform
                    Vector2[] bag = Smooth(new[] { new Vector2(0.7f, up), new Vector2(1.5f, up + 1.2f), new Vector2(2.5f, up + 3f), new Vector2(2.9f, up + 5f),
                        new Vector2(2.6f, up + 6.8f), new Vector2(1.6f, up + 8.1f), new Vector2(0.01f, up + 8.6f) }, 3);
                    bags.Lathe(bag, false, c, 32, true);
                    Glow(prefab, root, bag, c, 32, 8, RedLight, CreamLight);
                    Lantern(prefab, root, hull, c + Vector3.up * (up - 0.25f), 2f, Vector3.zero, 0f, 0f);
                    // The ropes sit right at the edge, so the floor is free
                    foreach (Vector2 e in new[] { new Vector2(5.85f, 5.85f), new Vector2(5.85f, 2.25f), new Vector2(2.25f, 5.85f) })
                    {
                        Vector3 foot = new Vector3(s * e.x, Top, z * e.y);
                        Vector3 dir = new Vector3(foot.x - c.x, 0f, foot.z - c.z).normalized;
                        ropes.Rope(foot, c + dir * 1.5f + Vector3.up * (up + 1.2f), 0.055f);
                        bands.Box(foot, new Vector3(0.28f, 0.12f, 0.28f), Quaternion.identity);
                    }
                    // Rope railing around the corner
                    Vector3 o = new Vector3(s * 5.9f, Top - 0.05f, z * 5.9f), px = new Vector3(s * 2.1f, Top - 0.05f, z * 5.9f), pz = new Vector3(s * 5.9f, Top - 0.05f, z * 2.1f);
                    foreach (Vector3 p in new[] { o, px, pz, (o + px) * 0.5f, (o + pz) * 0.5f }) posts.Rope(p, p + Vector3.up * 1.05f, 0.055f);
                    Rail(rails, px, (o + px) * 0.5f);
                    Rail(rails, (o + px) * 0.5f, o);
                    Rail(rails, o, (o + pz) * 0.5f);
                    Rail(rails, (o + pz) * 0.5f, pz);
                    Solid(root, new Vector3(s * 4f, 0.6f, z * 5.92f), new Vector3(3.9f, 1f, 0.08f));
                    Solid(root, new Vector3(s * 5.92f, 0.6f, z * 4f), new Vector3(0.08f, 1f, 3.9f));
                }
            }
            beams.Build("ls_heavy_beams", root, wood);
            posts.Build("ls_posts", root, wood);
            rails.Build("ls_rails", root, rope);
            ropes.Build("ls_heavy_ropes", root, rope);
            bands.Build("ls_heavy_iron", root, iron);
            bags.Build("ls_heavy_bags", root, Cloth(hull, true));
            Shine(prefab, root, new Vector3(0f, 7.5f, 0f), 20f, 1.4f); // one shared light for the whole floor
        }

        /// <summary>
        /// Suspension bridge: loose planks with air between them, tied to ropes. No balloons underneath, so you can see the ground.
        /// </summary>
        public static void Walkway(GameObject prefab)
        {
            Material hull = Prepare(prefab, 2, 4, 500f, 3f);
            SkyPiece sky = prefab.GetComponent<SkyPiece>();
            sky.m_sides = 12;
            sky.m_face = true; // the end always faces whatever it is attached to
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Transform root = prefab.transform;

            Shapes planks = new Shapes(), posts = new Shapes(), rails = new Shapes();
            for (int i = 0; i < 13; i++)
            {
                float z = -1.86f + i * 0.31f;
                planks.Box(new Vector3(Uneven(i) * 0.04f, Sag(z) - 0.025f, z), new Vector3(1.74f + Uneven(i + 5) * 0.08f, 0.05f, 0.2f), Quaternion.Euler(0f, Uneven(i + 9) * 3f, 0f));
            }
            foreach (int s in new[] { -1, 1 })
            {
                Strand(rails, new Vector3(s * 0.72f, 0f, 0f), 0.035f);
                float x = s * 0.9f;
                foreach (float z in new[] { -1.88f, 0f, 1.88f })
                {
                    posts.Rope(new Vector3(x, -0.15f, z), new Vector3(x, 1.12f, z), 0.045f);
                    rails.Rope(new Vector3(x, 0.05f, z), new Vector3(s * 0.72f, Sag(z) - 0.08f, z), 0.025f);
                }
                Rail(rails, new Vector3(x, 0f, -1.88f), new Vector3(x, 0f, 0f));
                Rail(rails, new Vector3(x, 0f, 0f), new Vector3(x, 0f, 1.88f));
                // Thin vertical ropes between the handrail and the floor
                foreach (float z in new[] { -1.25f, -0.63f, 0.63f, 1.25f })
                    rails.Rope(new Vector3(x, 0.88f, z), new Vector3(s * 0.74f, Sag(z) - 0.05f, z), 0.014f);
                Solid(root, new Vector3(s * 0.93f, 0.6f, 0f), new Vector3(0.08f, 1.0f, 3.9f));
                SmallBalloon(prefab, hull, rails, new Vector3(x, 1.12f, 0f), new Vector3(s * 1.25f, 2.75f, 0f), s > 0);
            }
            Shine(prefab, root, new Vector3(0f, 2.2f, 0f), 8f, 1.1f);
            planks.Build("ls_bridge_planks", root, wood);
            posts.Build("ls_posts", root, wood);
            rails.Build("ls_rails", root, rope);
        }

        /// <summary>Corner and T-piece for the walkway, 2x2 metres. closed is the sides that have a railing.</summary>
        public static void Junction(GameObject prefab, bool tee)
        {
            Material hull = Prepare(prefab, 2, 2, 400f, 2f);
            SkyPiece sky = prefab.GetComponent<SkyPiece>();
            sky.m_sides = tee ? 1 | 2 | 8 : 1 | 8;
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Transform root = prefab.transform;
            Shapes planks = new Shapes(), posts = new Shapes(), rails = new Shapes();
            for (int i = 0; i < 7; i++)
                planks.Box(new Vector3(Uneven(i) * 0.04f, Top - 0.03f, -0.87f + i * 0.29f), new Vector3(1.86f + Uneven(i + 3) * 0.06f, 0.05f, 0.2f), Quaternion.Euler(0f, Uneven(i + 7) * 3f, 0f));
            foreach (int a in new[] { -1, 1 })
            {
                rails.Rope(new Vector3(a * 0.72f, Top - 0.09f, -0.98f), new Vector3(a * 0.72f, Top - 0.09f, 0.98f), 0.035f);
                foreach (int b in new[] { -1, 1 }) posts.Rope(new Vector3(a * 0.9f, -0.15f, b * 0.9f), new Vector3(a * 0.9f, 1.12f, b * 0.9f), 0.045f);
            }
            Vector3 nw = new Vector3(-0.9f, 0f, 0.9f), ne = new Vector3(0.9f, 0f, 0.9f), sw = new Vector3(-0.9f, 0f, -0.9f);
            Rail(rails, nw, ne);
            Solid(root, new Vector3(0f, 0.6f, 0.93f), new Vector3(1.9f, 1f, 0.08f));
            if (!tee)
            {
                Rail(rails, sw, nw);
                Solid(root, new Vector3(-0.93f, 0.6f, 0f), new Vector3(0.08f, 1f, 1.9f));
            }
            if (tee) SmallBalloon(prefab, hull, rails, new Vector3(0f, 0.87f, 0.9f), new Vector3(0f, 2.75f, 1.2f), true);
            else SmallBalloon(prefab, hull, rails, new Vector3(-0.9f, 1.12f, 0.9f), new Vector3(-1.15f, 2.75f, 1.15f), true);
            Shine(prefab, root, new Vector3(0f, 2.2f, 0f), 8f, 1.1f);
            planks.Build("ls_bridge_planks", root, wood);
            posts.Build("ls_posts", root, wood);
            rails.Build("ls_rails", root, rope);
        }

        /// <summary>Stairs of rope and planks: 2 metres up over 4 metres. New decks can be attached at both ends, each at its own height.</summary>
        public static void Stairs(GameObject prefab)
        {
            const float rise = 2f;
            Material hull = Prepare(prefab, 2, 4, 500f, 3f, false);
            SkyPiece sky = prefab.GetComponent<SkyPiece>();
            sky.m_size = new Vector2(2f, 4f);
            sky.m_sides = 12;
            sky.m_face = true;
            sky.m_rise = rise;
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Transform root = prefab.transform;
            foreach (Transform t in root)
                if (t.name == "$hud_snappoint_corner") t.localPosition += Vector3.up * (t.localPosition.z + 2f) * 0.5f;

            float slope = Mathf.Sqrt(16f + rise * rise), pitch = -Mathf.Atan2(rise, 4f) * Mathf.Rad2Deg;
            Solid(root, new Vector3(0f, Top + rise * 0.5f - 0.11f, 0f), new Vector3(2f, 0.2f, slope), pitch);
            Shapes planks = new Shapes(), posts = new Shapes(), rails = new Shapes();
            for (int i = 0; i < 8; i++)
            {
                float z = -1.75f + i * 0.5f;
                planks.Box(new Vector3(Uneven(i) * 0.03f, Top + (z + 2f) * 0.5f - 0.02f, z), new Vector3(1.74f + Uneven(i + 4) * 0.06f, 0.06f, 0.36f), Quaternion.Euler(0f, Uneven(i + 2) * 2f, 0f));
            }
            foreach (int s in new[] { -1, 1 })
            {
                float x = s * 0.9f;
                rails.Rope(new Vector3(s * 0.76f, Top - 0.08f, -1.98f), new Vector3(s * 0.76f, Top + rise - 0.08f, 1.98f), 0.045f);
                Vector3[] foot = new Vector3[3];
                for (int i = 0; i < 3; i++)
                {
                    float z = -1.88f + i * 1.88f;
                    foot[i] = new Vector3(x, (z + 2f) * 0.5f, z);
                    posts.Rope(foot[i] + Vector3.down * 0.15f, foot[i] + Vector3.up * 1.12f, 0.045f);
                    if (i > 0) Rail(rails, foot[i - 1], foot[i]);
                }
                Solid(root, new Vector3(s * 0.93f, 0.6f + rise * 0.5f, 0f), new Vector3(0.08f, 1f, slope), pitch);
                SmallBalloon(prefab, hull, rails, foot[1] + Vector3.up * 1.12f, new Vector3(s * 1.25f, 3.85f, 0f), s > 0);
            }
            Shine(prefab, root, new Vector3(0f, 3.2f, 0f), 9f, 1.1f);
            planks.Build("ls_bridge_planks", root, wood);
            posts.Build("ls_posts", root, wood);
            rails.Build("ls_rails", root, rope);
        }

        /// <summary>A raised bed of 4 x 1.2 metres that hangs on the edge. The back is placed against the city.</summary>
        public static void Planter(GameObject prefab) { Bed(prefab, false); }

        /// <summary>A deeper bed with room for two berry bushes.</summary>
        public static void BerryPlanter(GameObject prefab) { Bed(prefab, true); }

        private static void Bed(GameObject prefab, bool berries)
        {
            float wide = berries ? 2f : 1.2f, half = wide * 0.5f - 0.04f; // half = the outside of the planks
            Material hull = Prepare(prefab, 4, 0, 500f, 3f, false);
            SkyPiece sky = prefab.GetComponent<SkyPiece>();
            sky.m_size = new Vector2(4f, wide);
            sky.m_sides = 8;
            sky.m_face = true;
            sky.m_depth = 0.6f;
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Transform root = prefab.transform;
            const float soil = SkyPlanter.Soil, low = -0.32f;
            Solid(root, new Vector3(0f, (soil + low) * 0.5f, 0f), new Vector3(4f, soil - low, wide));

            Shapes box = new Shapes(), ropes = new Shapes(), posts = new Shapes();
            foreach (int s in new[] { -1, 1 })
            {
                for (int i = 0; i < 4; i++)
                {
                    // Horizontal planks all the way round with small gaps
                    float y = low + 0.11f + i * 0.235f;
                    box.Box(new Vector3(0f, y, s * half), new Vector3(3.92f, 0.215f, 0.06f), Quaternion.identity);
                    box.Box(new Vector3(s * 1.95f, y, 0f), new Vector3(0.06f, 0.215f, wide - 0.14f), Quaternion.identity);
                }
                foreach (float x in new[] { -1.94f, -0.65f, 0.65f, 1.94f }) posts.Box(new Vector3(x, 0.13f, s * (half + 0.025f)), new Vector3(0.11f, 0.98f, 0.07f), Quaternion.identity);
                // Carried by a balloon at each end
                Vector3 ring = new Vector3(s * 1.9f, 1.75f, 0f);
                foreach (int z in new[] { -1, 1 }) ropes.Rope(new Vector3(s * 1.94f, soil + 0.04f, z * half), ring, 0.022f);
                SmallBalloon(prefab, hull, ropes, ring, new Vector3(s * 1.95f, 2.95f, 0f), s > 0);
            }
            box.Box(new Vector3(0f, low + 0.02f, 0f), new Vector3(3.9f, 0.05f, wide - 0.1f), Quaternion.identity);
            box.Build("ls_planter_box", root, wood);
            posts.Build("ls_posts", root, wood);
            ropes.Build("ls_rails", root, rope);
            Shapes earth = new Shapes();
            earth.Box(new Vector3(0f, soil - 0.06f, 0f), new Vector3(3.86f, 0.08f, wide - 0.14f), Quaternion.identity);
            int slots = berries ? 2 : SkyPlanter.Slots;
            float gap = berries ? 1.9f : 1f, mound = berries ? 1.9f : 1f;
            for (int i = 0; i < slots; i++) // a small mound for each plant
                earth.Lathe(new[] { new Vector2(0.4f * mound, soil - 0.03f), new Vector2(0.26f * mound, soil + 0.015f), new Vector2(0.01f, soil + 0.03f) }, false, new Vector3((i - (slots - 1) * 0.5f) * gap, 0f, 0f), 12, false);
            earth.FlatUv(0.6f).Build("ls_planter_soil", root, Shapes.Earth(hull));
            Shine(prefab, root, new Vector3(0f, 2.2f, 0f), 8f, 1.1f);
            SkyPlanter bed = prefab.AddComponent<SkyPlanter>();
            if (!berries) return;
            bed.m_bush = true;
            bed.m_slots = slots;
            bed.m_gap = gap;
            bed.m_half = new Vector2(2.05f, 1.05f);
            prefab.AddComponent<BerryBed>();
        }

        /// <summary>A foundation with a round bowl of soil for one tree. Heavy, so the city needs a counterweight.</summary>
        public static void TreePot(GameObject prefab)
        {
            Material hull = Prepare(prefab, 4, 4, 1200f, 4f);
            prefab.GetComponent<SkyPiece>().m_lift = -220f; // wet soil weighs a lot
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull), iron = Shapes.Iron(hull);
            Transform root = prefab.transform;
            Frame(root, wood, 4f, 4f);
            Bags(root, hull, 0.62f, new[] { new Vector2(-1.36f, -1.36f), new Vector2(1.36f, -1.36f), new Vector2(-1.36f, 1.36f), new Vector2(1.36f, 1.36f) });

            const float soil = SkyPlanter.Soil;
            Vector2[] bowl = { new Vector2(0.01f, -1.15f), new Vector2(0.55f, -1.1f), new Vector2(0.95f, -0.8f), new Vector2(1.18f, -0.35f), new Vector2(1.27f, 0.1f),
                new Vector2(1.36f, soil + 0.06f), new Vector2(1.36f, soil + 0.12f), new Vector2(1.22f, soil + 0.12f), new Vector2(1.2f, soil - 0.08f) };
            new Shapes().Lathe(bowl, false, Vector3.zero, 28, false).Build("ls_pot_bowl", root, wood);
            Shapes bands = new Shapes();
            foreach (Vector2 b in new[] { new Vector2(1.31f, 0.22f), new Vector2(1.35f, 0.5f), new Vector2(1.2f, -0.42f) })
                bands.Lathe(new[] { new Vector2(b.x, b.y - 0.04f), new Vector2(b.x + 0.035f, b.y - 0.03f), new Vector2(b.x + 0.04f, b.y + 0.03f), new Vector2(b.x, b.y + 0.04f) }, false, Vector3.zero, 28, false);
            bands.Build("ls_pot_iron", root, iron);
            // Ropes from the corners of the deck down under the bowl, so you can see that it is heavy
            Shapes slings = new Shapes();
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                {
                    Vector3 a = new Vector3(x * 1.05f, Top - 0.25f, z * 1.05f), m = new Vector3(x * 0.75f, -0.82f, z * 0.75f);
                    slings.Rope(a, m, 0.045f);
                    slings.Rope(m, new Vector3(0f, -1.2f, 0f), 0.045f);
                }
            slings.Build("ls_rails", root, rope);
            new Shapes().Lathe(new[] { new Vector2(1.21f, soil - 0.05f), new Vector2(0.9f, soil + 0.01f), new Vector2(0.4f, soil + 0.05f), new Vector2(0.01f, soil + 0.06f) }, false, Vector3.zero, 28, false)
                .FlatUv(0.6f).Build("ls_planter_soil", root, Shapes.Earth(hull));

            // Round enough to walk around: three boxes inside each other
            float h = soil + 0.1f - Top, y = Top + h * 0.5f;
            Solid(root, new Vector3(0f, y, 0f), new Vector3(2.7f, h, 1.1f));
            Solid(root, new Vector3(0f, y, 0f), new Vector3(1.1f, h, 2.7f));
            Solid(root, new Vector3(0f, y, 0f), new Vector3(2f, h, 2f));

            SkyPlanter pot = prefab.AddComponent<SkyPlanter>();
            pot.m_tree = true;
            pot.m_slots = 1;
            pot.m_half = new Vector2(1.2f, 1.2f);
        }

        /// <summary>A railing of 2 metres. The front points out over the edge.</summary>
        public static void Railing(GameObject prefab)
        {
            Material hull = Prepare(prefab, 0, 0, 200f, 2f, false);
            WearNTear wear = prefab.GetComponent<WearNTear>();
            wear.m_noSupportWear = true; // falls with the deck
            wear.m_supports = false;
            Transform root = prefab.transform;
            // It meets other things with its ends, not with its middle
            List<Transform> ends = new List<Transform>();
            foreach (Transform t in root) if (t.name.StartsWith("$hud_snappoint")) ends.Add(t);
            foreach (Transform t in ends)
            {
                Object.Instantiate(t.gameObject, root, false).transform.localPosition = new Vector3(1f, 0f, 0f);
                t.localPosition = new Vector3(-1f, 0f, 0f);
            }
            Shapes posts = new Shapes(), rails = new Shapes();
            foreach (float x in new[] { -0.94f, 0.94f }) posts.Rope(new Vector3(x, 0f, 0f), new Vector3(x, 1.12f, 0f), 0.05f);
            Rail(rails, new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f));
            Solid(root, new Vector3(0f, 0.55f, 0f), new Vector3(2f, 1.05f, 0.08f));
            posts.Build("ls_posts", root, Shapes.Planks(hull));
            rails.Build("ls_rails", root, Shapes.Hemp(hull));
            prefab.AddComponent<SkyRailing>();
        }

        /// <summary>A windmill for decoration. The blades pass clear above head height.</summary>
        public static void Windmill(GameObject prefab)
        {
            Material hull = Prepare(prefab, 2, 2, 400f, 2f, false);
            WearNTear wear = prefab.GetComponent<WearNTear>();
            wear.m_noSupportWear = true;
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Transform root = prefab.transform;
            Shapes tower = new Shapes();
            const float top = 4.6f;
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                {
                    tower.Rope(new Vector3(x * 0.8f, 0f, z * 0.8f), new Vector3(x * 0.26f, top, z * 0.26f), 0.08f);
                    for (int i = 0; i < 3; i++)
                    {
                        // Diagonal braces all the way round
                        float a = i * 1.4f + 0.1f, b = a + 1.4f, wa = 0.8f - 0.117f * a, wb = 0.8f - 0.117f * b;
                        if (z > 0) tower.Rope(new Vector3(x * wa, a, wa), new Vector3(x * wb, b, -wb), 0.035f);
                        else tower.Rope(new Vector3(-wa, a, x * wa), new Vector3(wb, b, x * wb), 0.035f);
                    }
                }
            tower.Box(new Vector3(0f, top, 0f), new Vector3(0.72f, 0.1f, 0.72f), Quaternion.identity);
            tower.Build("ls_mill_tower", root, wood);
            Solid(root, new Vector3(0f, top * 0.5f, 0f), new Vector3(1.3f, top, 1.3f));

            SkyWindmill mill = prefab.AddComponent<SkyWindmill>();
            GameObject head = new GameObject("ls_mill_head");
            head.transform.SetParent(root, false);
            head.transform.localPosition = new Vector3(0f, top + 0.35f, 0f);
            Shapes house = new Shapes();
            house.Box(new Vector3(0f, 0f, -0.05f), new Vector3(0.55f, 0.5f, 0.95f), Quaternion.identity);
            foreach (int s in new[] { -1, 1 }) house.Box(new Vector3(s * 0.17f, 0.33f, -0.05f), new Vector3(0.5f, 0.05f, 1.1f), Quaternion.Euler(0f, 0f, -s * 38f));
            house.Rope(new Vector3(0f, 0f, 0.3f), new Vector3(0f, 0f, 0.85f), 0.06f);
            house.Box(new Vector3(0f, 0.05f, -0.95f), new Vector3(0.04f, 0.5f, 0.8f), Quaternion.identity);
            house.Build("ls_mill_house", head.transform, wood);
            GameObject sails = new GameObject("ls_mill_sails");
            sails.transform.SetParent(head.transform, false);
            sails.transform.localPosition = new Vector3(0f, 0f, 0.8f);
            Shapes arms = new Shapes(), cloth = new Shapes();
            for (int i = 0; i < 4; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, 0f, i * 90f + 45f);
                arms.Rope(Vector3.zero, turn * new Vector3(0f, 2.35f, 0f), 0.04f);
                arms.Rope(turn * new Vector3(0.62f, 0.55f, 0f), turn * new Vector3(0.62f, 2.3f, 0f), 0.022f);
                foreach (float y in new[] { 0.55f, 1.42f, 2.3f }) arms.Rope(turn * new Vector3(0f, y, 0f), turn * new Vector3(0.62f, y, 0f), 0.022f);
                cloth.Box(turn * new Vector3(0.32f, 1.42f, 0.01f), new Vector3(0.58f, 1.72f, 0.015f), turn * Quaternion.Euler(0f, 14f, 0f));
            }
            arms.Build("ls_mill_arms", sails.transform, wood);
            cloth.Build("ls_mill_cloth", sails.transform, Shapes.Cloth(hull, new Color(0.86f, 0.80f, 0.66f), new Color(0.62f, 0.13f, 0.10f), 3, false));
            mill.m_head = head.transform;
            mill.m_sails = sails.transform;
        }

        // ---------- Light ----------

        private static readonly Color RedLight = new Color(0.95f, 0.27f, 0.11f), CreamLight = new Color(1f, 0.80f, 0.48f),
            GoldLight = new Color(1f, 0.62f, 0.18f), BlueLight = new Color(0.28f, 0.42f, 0.66f);

        private static SkyLantern Lamps(GameObject prefab)
        {
            SkyLantern lamps = prefab.GetComponent<SkyLantern>();
            return lamps != null ? lamps : prefab.AddComponent<SkyLantern>();
        }

        private static void Glow(GameObject prefab, Transform parent, Vector2[] profile, Vector3 at, int sides, int stripes, Color a, Color b, bool core = false)
        {
            GameObject glow = Shapes.Glow("ls_glow", parent, profile, at, sides, stripes, a, b);
            if (glow != null) (core ? Lamps(prefab).m_core : Lamps(prefab).m_glow).Add(glow);
        }

        private static void Shine(GameObject prefab, Transform parent, Vector3 at, float range, float strength)
        {
            GameObject go = new GameObject("ls_light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.62f, 0.30f);
            light.range = range;
            light.intensity = strength;
            light.shadows = LightShadows.None;
            light.enabled = false;
            Lamps(prefab).m_lights.Add(light);
        }

        /// <summary>An iron lantern in the neck of the balloon. range 0 = without a light source of its own.</summary>
        private static void Lantern(GameObject prefab, Transform parent, Material hull, Vector3 at, float size, Vector3 lightAt, float range, float strength)
        {
            Shapes iron = new Shapes();
            float w = 0.09f * size, h = 0.12f * size;
            foreach (int s in new[] { -1, 1 })
            {
                iron.Box(at + new Vector3(0f, s * h, 0f), new Vector3(w * 2.4f, 0.025f * size, w * 2.4f), Quaternion.identity);
                foreach (int z in new[] { -1, 1 }) iron.Rope(at + new Vector3(s * w, -h, z * w), at + new Vector3(s * w, h, z * w), 0.012f * size);
            }
            iron.Rope(at + Vector3.up * h, at + Vector3.up * h * 2f, 0.01f * size);
            iron.Build("ls_lantern", parent, Shapes.Iron(hull));
            Vector2[] core = { new Vector2(w * 0.7f, -h * 0.9f), new Vector2(w * 0.85f, 0f), new Vector2(w * 0.5f, h * 0.9f) };
            Glow(prefab, parent, core, at, 8, 1, new Color(1.35f, 1.05f, 0.6f), new Color(1.35f, 1.05f, 0.6f), true); // a little stronger than the cloth
            if (range > 0f) Shine(prefab, parent, lightAt, range, strength);
        }

        private static void SmallBalloon(GameObject prefab, Material hull, Shapes ropes, Vector3 post, Vector3 at, bool red)
        {
            const float r = 0.5f;
            Transform root = prefab.transform;
            Vector3 neck = at + Vector3.down * r * 1.35f;
            ropes.Rope(post, neck, 0.016f);
            new Shapes().Lathe(Bag(r), false, at, 16, false).Build("ls_small_balloon", root, Cloth(hull, red));
            Glow(prefab, root, Bag(r), at, 16, 8, red ? RedLight : BlueLight, CreamLight);
            Lantern(prefab, root, hull, neck + Vector3.down * 0.13f, 0.8f, Vector3.zero, 0f, 0f);
        }

        /// <summary>Approach lights: lanterns in pairs along the cradle, a beam of light in each corner and ropes that pull the ship in.</summary>
        private static void ApproachLights(GameObject prefab, Material hull, Vector3[] lamps, Vector3[] beams, Vector3[] hooks)
        {
            if (SkyNight.Glow == null) return;
            CradleLights lights = prefab.AddComponent<CradleLights>();
            Transform root = prefab.transform;
            Shapes iron = new Shapes();
            Vector2[] globe = { new Vector2(0.05f, -0.1f), new Vector2(0.11f, 0f), new Vector2(0.05f, 0.1f), new Vector2(0.005f, 0.12f) };
            Color white = new Color(1f, 1f, 1f);
            foreach (Vector3 p in lamps)
            {
                iron.Box(p, new Vector3(0.16f, 0.04f, 0.16f), Quaternion.identity);
                GameObject lamp = Shapes.Glow("ls_approach_lamp", root, globe, p + Vector3.up * 0.13f, 10, 1, white, white);
                lamp.SetActive(true);
                lights.m_lamps.Add(lamp.GetComponent<MeshRenderer>());
            }
            iron.Build("ls_approach_iron", root, Shapes.Iron(hull));
            foreach (Vector3 p in beams)
            {
                MeshRenderer beam = Shapes.Beam(root, p, 0.35f, 16f).GetComponent<MeshRenderer>();
                beam.enabled = false;
                lights.m_beams.Add(beam);
            }
            lights.m_hooks = hooks;
            lights.m_lines = new LineRenderer[hooks.Length];
            for (int i = 0; i < hooks.Length; i++)
            {
                GameObject line = new GameObject("ls_pull_rope");
                line.transform.SetParent(root, false);
                LineRenderer r = line.AddComponent<LineRenderer>();
                r.sharedMaterial = Shapes.Hemp(hull);
                r.useWorldSpace = true;
                r.positionCount = 2;
                r.startWidth = 0.07f;
                r.endWidth = 0.07f;
                r.enabled = false;
                lights.m_lines[i] = r;
            }
        }

        // ---------- The shapes of the suspension bridge ----------

        /// <summary>The bridge sags a little in the middle.</summary>
        private static float Sag(float z) { return Top - 0.05f * (1f - z * z / 4f); }

        /// <summary>A fixed, random-looking number between -1 and 1, so the planks lie slightly crooked in the same way every time.</summary>
        private static float Uneven(int i) { return Mathf.Sin(i * 12.9898f + 4.1f); }

        private static void Strand(Shapes ropes, Vector3 at, float radius)
        {
            for (int i = 0; i < 6; i++)
            {
                float a = -1.98f + i * 0.66f, b = a + 0.66f;
                ropes.Rope(new Vector3(at.x, Sag(a) - 0.085f, a), new Vector3(at.x, Sag(b) - 0.085f, b), radius);
            }
        }

        public static void Dock(GameObject prefab)
        {
            Material hull = Prepare(prefab, 4, 4, 1000f, 4f);
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Transform root = prefab.transform;
            Frame(root, wood, 4f, 4f);
            Bags(root, hull, 0.95f, new[] { new Vector2(-1f, -1f), new Vector2(0.7f, -1f), new Vector2(-1f, 1f), new Vector2(0.7f, 1f) });

            SkyDock dock = prefab.AddComponent<SkyDock>();
            dock.m_ropes = new LineRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                float z = i == 0 ? -1.7f : 1.7f;
                Bollard(root, wood, rope, new Vector3(1.7f, Top, z));

                GameObject line = new GameObject("ls_mooring_rope");
                line.transform.SetParent(root, false);
                LineRenderer r = line.AddComponent<LineRenderer>();
                r.sharedMaterial = rope;
                r.useWorldSpace = true;
                r.positionCount = 6;
                r.startWidth = 0.07f;
                r.endWidth = 0.07f;
                r.enabled = false;
                dock.m_ropes[i] = r;
            }
        }

        /// <summary>A lift balloon of 2x2 metres. Lightens the heavy side of the city.</summary>
        public static void LiftBalloon(GameObject prefab)
        {
            Material hull = Prepare(prefab, 2, 2, 400f, 2f);
            prefab.GetComponent<SkyPiece>().m_lift = 250f;
            prefab.GetComponent<SkyPiece>().m_bag = new Vector3(3f, 7.7f, 0.7f);
            Transform root = prefab.transform;
            Frame(root, Shapes.Planks(hull), 2f, 2f);
            Vector2[] profile = { new Vector2(0.4f, 3.0f), new Vector2(1.0f, 3.8f), new Vector2(1.55f, 4.9f), new Vector2(1.7f, 5.9f),
                new Vector2(1.4f, 6.9f), new Vector2(0.7f, 7.5f), new Vector2(0.01f, 7.7f) };
            Glow(prefab, root, profile, Vector3.zero, 24, 12, GoldLight, CreamLight);
            Lantern(prefab, root, hull, new Vector3(0f, 2.85f, 0f), 1.4f, new Vector3(0f, 2.6f, 0f), 11f, 1.2f);
            new Shapes().Lathe(profile, false, Vector3.zero, 24, true).Build("ls_lift_envelope", root,
                Shapes.Cloth(hull, new Color(0.80f, 0.55f, 0.16f), new Color(0.86f, 0.80f, 0.66f), 12, false));
            Shapes ropes = new Shapes();
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                    ropes.Rope(new Vector3(x * 0.92f, 0f, z * 0.92f), new Vector3(x * 0.71f, 3.8f, z * 0.71f), 0.035f);
            ropes.Build("ls_lift_ropes", root, Shapes.Hemp(hull));
        }

        /// <summary>The height of the ship in the cradle. The rail is then level with the platform, and the keel rests on the beams.</summary>
        public const float CradleHeight = 1.35f;

        /// <summary>A cradle of beams for the airship to lie in, with a platform and stairs on one side.</summary>
        public static void Cradle(GameObject prefab)
        {
            Material hull = Prepare(prefab, 4, 8, 1000f, 5f, false);
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Transform root = prefab.transform;

            Shapes beams = new Shapes(), narrow = new Shapes(), wide = new Shapes();
            foreach (int s in new[] { -1, 1 }) beams.Box(new Vector3(s * 1.05f, 0.2f, 0f), new Vector3(0.3f, 0.3f, 8.4f), Quaternion.identity);
            foreach (float z in new[] { -3.1f, -1.6f, 0.5f, 2.8f })
            {
                Vector3 rail = PrefabBuilder.Gunwale(z);
                float half = rail.x, keel = CradleHeight + PrefabBuilder.Keel(z) - 0.06f, top = CradleHeight + rail.y;
                // The cross beams tie it all together: aft they reach out to the posts with the lights, and forward they carry the platform
                float reach = z < 0f ? 2.62f : 3.7f, left = -2.62f;
                beams.Plank(new Vector3((left + reach) * 0.5f, 0.42f, z), new Vector3(reach - left, 0.26f, 0.3f), Quaternion.identity);
                beams.Box(new Vector3(0f, (0.5f + keel) * 0.5f, z), new Vector3(0.4f, keel - 0.5f, 0.3f), Quaternion.identity);
                GroundArms(z < 0f ? narrow : beams, z, half, keel, top);
                if (z < 0f)
                {
                    // The long hull is still at its widest here
                    Vector3 full = HeavyHull.Rail(z);
                    GroundArms(wide, z, full.x, CradleHeight + PrefabBuilder.Keel(HeavyHull.Shrink(z)) - 0.06f, CradleHeight + full.y);
                }
                Solid(root, new Vector3((left + reach) * 0.5f, 0.3f, z), new Vector3(reach - left, 0.5f, 0.35f));
            }
            beams.Build("ls_cradle_beams", root, wood);
            GameObject thin = narrow.Build("ls_cradle_arms", root, wood), broad = wide.Build("ls_cradle_arms_wide", root, wood);
            broad.SetActive(false);

            // A platform at the height of the rail
            const float px = 2.65f, pw = 2f, pz = 0.9f, pl = 4f, height = 2.1f;
            Shapes deck = new Shapes();
            // The inner strip beside the waist folds away for the broad heavy ship
            const float strip = 0.85f, inner = px - pw * 0.5f, outer = pw - strip;
            deck.Box(new Vector3(inner + strip + outer * 0.5f, height - 0.05f, pz), new Vector3(outer, 0.1f, pl), Quaternion.identity);
            Solid(root, new Vector3(inner + strip + outer * 0.5f, height - 0.1f, pz), new Vector3(outer, 0.2f, pl));
            deck.Box(new Vector3(inner + strip * 0.5f, height - 0.05f, pz + pl * 0.25f), new Vector3(strip, 0.1f, pl * 0.5f), Quaternion.identity);
            Solid(root, new Vector3(inner + strip * 0.5f, height - 0.1f, pz + pl * 0.25f), new Vector3(strip, 0.2f, pl * 0.5f));
            deck.FlatUv(0.8f).Build("ls_cradle_deck", root, wood);
            GameObject fold = new GameObject("ls_cradle_fold");
            fold.transform.SetParent(root, false);
            new Shapes().Box(new Vector3(inner + strip * 0.5f, height - 0.05f, pz - pl * 0.25f), new Vector3(strip, 0.1f, pl * 0.5f), Quaternion.identity)
                .FlatUv(0.8f).Build("ls_cradle_fold_deck", fold.transform, wood);
            Solid(fold.transform, new Vector3(inner + strip * 0.5f, height - 0.1f, pz - pl * 0.25f), new Vector3(strip, 0.2f, pl * 0.5f));
            Shapes props = new Shapes().Plank(new Vector3(inner + 0.1f, height - 0.18f, pz - pl * 0.25f), new Vector3(0.16f, 0.16f, pl * 0.5f), Quaternion.identity);
            foreach (float z in new[] { pz - pl * 0.5f + 0.12f, 0.5f }) props.Rope(new Vector3(inner + 0.1f, height - 0.2f, z), new Vector3(inner + strip + 0.1f, height - 0.95f, z), 0.07f);
            props.Build("ls_cradle_fold_props", fold.transform, wood);
            Shapes frame = new Shapes();
            foreach (int sx in new[] { -1, 1 })
            {
                float x = px + sx * (pw * 0.5f - 0.1f);
                if (sx > 0) frame.Box(new Vector3(x, height - 0.2f, pz), new Vector3(0.16f, 0.2f, pl), Quaternion.identity);
                else
                {
                    frame.Box(new Vector3(x, height - 0.2f, pz + pl * 0.25f), new Vector3(0.16f, 0.2f, pl * 0.5f), Quaternion.identity);
                    frame.Box(new Vector3(inner + strip + 0.1f, height - 0.2f, pz - pl * 0.25f), new Vector3(0.16f, 0.2f, pl * 0.5f), Quaternion.identity);
                }
                foreach (int sz in new[] { -1, 1 })
                {
                    if (sx < 0 && sz < 0) x = inner + strip + 0.1f; // out of the way of the broad waist
                    else x = px + sx * (pw * 0.5f - 0.1f);
                    float z = pz + sz * (pl * 0.5f - 0.12f);
                    frame.Rope(new Vector3(x, 0f, z), new Vector3(x, height - 0.1f, z), 0.1f);
                    frame.Rope(new Vector3(x, height - 0.9f, z), new Vector3(x, height - 0.2f, z - sz * 0.7f), 0.06f);
                    Solid(root, new Vector3(x, height * 0.5f, z), new Vector3(0.2f, height, 0.2f));
                }
            }

            // Stairs: 8 steps of 25 cm, 40 cm deep
            const float sw = 1.6f, z0 = pz + pl * 0.5f, run = 3.2f, rise = 2f;
            for (int i = 1; i <= 8; i++)
            {
                float y = height - i * 0.25f, z = z0 + (i - 0.5f) * 0.4f;
                frame.Box(new Vector3(px, y - 0.03f, z), new Vector3(sw, 0.07f, 0.44f), Quaternion.identity);
            }
            float pitch = Mathf.Atan2(rise, run) * Mathf.Rad2Deg, slope = Mathf.Sqrt(run * run + rise * rise);
            Quaternion tilt = Quaternion.Euler(pitch, 0f, 0f);
            foreach (int s in new[] { -1, 1 })
                frame.Box(new Vector3(px + s * (sw * 0.5f + 0.04f), height - rise * 0.5f - 0.2f, z0 + run * 0.5f), new Vector3(0.09f, 0.3f, slope), tilt);
            Solid(root, new Vector3(px, height - rise * 0.5f - 0.02f, z0 + run * 0.5f) + tilt * new Vector3(0f, -0.08f, 0f), new Vector3(sw, 0.16f, slope), pitch);

            // Handrail along the outside, the rear end and the stairs
            Shapes line = new Shapes();
            float ox = px + pw * 0.5f - 0.07f, back = pz - pl * 0.5f + 0.07f;
            Vector3[] top3 = { new Vector3(inner + strip + 0.1f, height, back), new Vector3(ox, height, back), new Vector3(ox, height, pz), new Vector3(ox, height, z0 - 0.07f) };
            for (int i = 0; i < top3.Length; i++)
            {
                frame.Rope(top3[i], top3[i] + Vector3.up, 0.05f);
                if (i > 0) Rail(line, top3[i - 1], top3[i]);
            }
            Solid(root, new Vector3(ox, height + 0.5f, pz), new Vector3(0.08f, 1f, pl));
            Solid(root, new Vector3(inner + strip + outer * 0.5f, height + 0.5f, back), new Vector3(outer, 1f, 0.08f));
            foreach (int s in new[] { -1, 1 })
            {
                float x = px + s * (sw * 0.5f + 0.04f);
                Vector3 a = new Vector3(x, height, z0 + 0.05f), b = new Vector3(x, 0.1f, z0 + run - 0.05f);
                frame.Rope(a, a + Vector3.up, 0.05f);
                frame.Rope(b, b + Vector3.up, 0.05f);
                Rail(line, a, b);
            }
            foreach (float z in new[] { -3.1f, -1.6f, 0.5f, 2.8f }) // posts for the lights, clear of the broad hull
                foreach (int side in new[] { -1, 1 })
                {
                    if (z > 0f && side > 0) continue; // the platform is there
                    frame.Rope(new Vector3(side * 2.45f, 0f, z), new Vector3(side * 2.45f, 2.12f, z), 0.08f);
                    frame.Rope(new Vector3(side * 2.45f, 1.15f, z), new Vector3(side * 1.8f, 0.5f, z), 0.06f);
                }
            foreach (float x in new[] { inner + strip + 0.1f, px + pw * 0.5f - 0.1f }) frame.Rope(new Vector3(x, 0.4f, 0.5f), new Vector3(x, height - 0.1f, 0.5f), 0.1f); // the platform stands on the cradle
            frame.Build("ls_cradle_frame", root, wood);
            line.Build("ls_cradle_rails", root, rope);

            SkyDock dock = prefab.AddComponent<SkyDock>();
            dock.m_cradle = true;
            dock.m_berth = new Vector3(0f, CradleHeight, 0f);
            dock.m_narrow = new[] { thin, fold };
            dock.m_wide = new[] { broad };
            List<Vector3> lamps = new List<Vector3>();
            // Every light stands on something: a post, or the handrail of the platform
            foreach (float z in new[] { 2.8f, 0.5f, -1.6f, -3.1f })
            {
                lamps.Add(new Vector3(-2.45f, 2.14f, z));
                lamps.Add(z < 0f ? new Vector3(2.45f, 2.14f, z) : new Vector3(ox, height + 1.02f, z > 1f ? z0 - 0.07f : pz));
            }
            ApproachLights(prefab, hull, lamps.ToArray(),
                new[] { new Vector3(-1.9f, 0f, -4.2f), new Vector3(1.9f, 0f, -4.2f), new Vector3(-1.9f, 0f, 4.2f), new Vector3(1.4f, 0f, 4.2f) },
                new[] { new Vector3(-2.45f, 2f, -3.1f), new Vector3(2.45f, 2f, -3.1f), new Vector3(-2.45f, 2f, 2.8f), new Vector3(px - 0.75f, height + 0.7f, pz + 1.75f) });
            Bollard(root, wood, rope, new Vector3(px - 0.75f, height, pz + 1.75f));
        }

        /// <summary>
        /// A cradle for the sky city, 8x12 metres. The ship lies down between two bridges, so the rail is level with the deck.
        /// There is a floor under the hull, so you cannot fall through, and ropes on the outside.
        /// </summary>
        public static void SkyCradle(GameObject prefab)
        {
            Material hull = Prepare(prefab, 8, 12, 1500f, 8f, false);
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull);
            Transform root = prefab.transform;
            Vector3 berth = new Vector3(0f, Top - 0.74f, 1f);
            SkyPiece sky = prefab.GetComponent<SkyPiece>();
            sky.m_size = new Vector2(8f, 12f);
            sky.m_depth = 1.5f;
            sky.m_face = true;
            const float slot = 1.6f, floor = -1.4f, strip = 1f, mouth = slot + strip + 0.1f;

            // Deck: a bridge on each side and a section in towards the city
            Shapes deck = new Shapes(), beams = new Shapes(), line = new Shapes(), narrow = new Shapes(), wide = new Shapes();
            // The inner strips on the outer half fold away for the broad waist of the heavy ship
            GameObject fold = new GameObject("ls_cradle_fold");
            fold.transform.SetParent(root, false);
            Shapes flaps = new Shapes();
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 p = new Vector3(s * (slot + strip * 0.5f), 0f, 3f);
                flaps.Box(p + Vector3.up * (Top - 0.05f), new Vector3(strip, 0.1f, 6f), Quaternion.identity);
                Solid(fold.transform, p + Vector3.up * (Top - 0.13f), new Vector3(strip, 0.26f, 6f));
            }
            flaps.FlatUv(0.8f).Build("ls_cradle_fold_deck", fold.transform, wood);
            Vector3[] at = { new Vector3(-3.3f, 0f, 0f), new Vector3(3.3f, 0f, 0f), new Vector3(0f, 0f, -5f), new Vector3(-2.1f, 0f, -3f), new Vector3(2.1f, 0f, -3f) };
            Vector2[] size = { new Vector2(1.4f, 12f), new Vector2(1.4f, 12f), new Vector2(3.2f, 2f), new Vector2(strip, 6f), new Vector2(strip, 6f) };
            for (int i = 0; i < at.Length; i++)
            {
                float w = size[i].x, l = size[i].y;
                deck.Box(at[i] + Vector3.up * (Top - 0.05f), new Vector3(w, 0.1f, l), Quaternion.identity);
                Solid(root, at[i] + Vector3.up * (Top - 0.13f), new Vector3(w, 0.26f, l));
                foreach (int s in new[] { -1, 1 })
                {
                    beams.Box(at[i] + new Vector3(s * (w * 0.5f - 0.1f), Top - 0.19f, 0f), new Vector3(0.16f, 0.18f, l - 0.04f), Quaternion.identity);
                    beams.Box(at[i] + new Vector3(0f, Top - 0.19f, s * (l * 0.5f - 0.1f)), new Vector3(w - 0.04f, 0.17f, 0.16f), Quaternion.identity);
                }
            }

            // A floor of planks, hung on posts from the bridges
            for (int i = 0; i < 17; i++) deck.Box(new Vector3(0f, floor - 0.04f, -3.75f + i * 0.6f), new Vector3(3.5f, 0.08f, 0.5f), Quaternion.identity);
            Solid(root, new Vector3(0f, floor - 0.1f, 1f), new Vector3(3.5f, 0.2f, 10.1f));
            foreach (int s in new[] { -1, 1 })
            {
                beams.Box(new Vector3(s * 1.6f, floor - 0.16f, 1f), new Vector3(0.18f, 0.18f, 10f), Quaternion.identity);
                for (int i = 0; i < 6; i++)
                {
                    float z = -3.9f + i * 1.96f;
                    (i < 2 ? beams : narrow).Rope(new Vector3(s * 1.7f, floor - 0.2f, z), new Vector3(s * 1.7f, Top - 0.1f, z), 0.08f);
                    if (i >= 2) wide.Rope(new Vector3(s * 1.7f, floor - 0.2f, z), new Vector3(s * 2.75f, Top - 0.1f, z), 0.08f);
                }
            }
            foreach (float z in new[] { -3.1f, -1.6f, 0.5f, 2.8f })
            {
                Vector3 rail = PrefabBuilder.Gunwale(z);
                float keel = berth.y + PrefabBuilder.Keel(z) - 0.06f, zz = berth.z + z;
                beams.Box(new Vector3(0f, (floor + keel) * 0.5f, zz), new Vector3(0.4f, keel - floor + 0.02f, 0.3f), Quaternion.identity);
                // The heavy ship lies with its bow in towards the city, so its long waist is out here.
                bool waist = z > 0.3f;
                SkyArms(waist ? narrow : beams, zz, rail.x, keel);
                if (waist) SkyArms(wide, zz, HeavyHull.Rail(-z).x, keel, slot + strip + 0.12f);
            }

            // Steps up from the bottom
            deck.Box(new Vector3(0f, -0.67f, -3.8f), new Vector3(2.4f, 0.1f, 0.4f), Quaternion.identity);
            Solid(root, new Vector3(0f, -1f, -3.8f), new Vector3(2.4f, 0.76f, 0.4f));

            // Ropes on the outside of all three sides. The side facing the city is open.
            const float ox = 3.93f, end = 5.93f;
            foreach (int s in new[] { -1, 1 })
            {
                for (int i = 0; i <= 4; i++)
                {
                    Vector3 p = new Vector3(s * ox, Top - 0.1f, -end + i * end * 0.5f);
                    beams.Rope(p, p + Vector3.up * 1.1f, 0.05f);
                    if (i > 0) Rail(line, p - Vector3.forward * end * 0.5f, p);
                }
                Vector3 inner = new Vector3(s * mouth, Top - 0.1f, end);
                beams.Rope(inner, inner + Vector3.up * 1.1f, 0.05f);
                Rail(line, inner, new Vector3(s * ox, Top - 0.1f, end));
                Solid(root, new Vector3(s * ox, 0.6f, 0f), new Vector3(0.08f, 1f, 11.9f));
            }
            // The rope across the opening lets the stern of the heavy ship out
            GameObject gate = new GameObject("ls_cradle_gate");
            gate.transform.SetParent(root, false);
            Shapes across = new Shapes();
            Rail(across, new Vector3(-mouth, Top - 0.1f, end), new Vector3(mouth, Top - 0.1f, end));
            across.Build("ls_gate_rope", gate.transform, rope);
            Solid(gate.transform, new Vector3(0f, 0.6f, end), new Vector3(mouth * 2f, 1f, 0.08f));
            foreach (int s in new[] { -1, 1 }) Solid(root, new Vector3(s * (mouth + ox) * 0.5f, 0.6f, end), new Vector3(ox - mouth, 1f, 0.08f));

            deck.FlatUv(0.8f).Build("ls_deck", root, wood);
            beams.Build("ls_beams", root, wood);
            line.Build("ls_cradle_rails", root, rope);
            GameObject thin = narrow.Build("ls_beams_narrow", root, wood), broad = wide.Build("ls_beams_wide", root, wood);
            broad.SetActive(false);
            Bags(root, hull, 0.95f, new[] { new Vector2(-2.85f, -4.2f), new Vector2(2.85f, -4.2f), new Vector2(-3.05f, 0f), new Vector2(3.05f, 0f),
                new Vector2(-3.05f, 4.2f), new Vector2(3.05f, 4.2f) });

            SkyDock dock = prefab.AddComponent<SkyDock>();
            dock.m_cradle = true;
            dock.m_berth = berth;
            dock.m_sternOut = true;
            dock.m_gate = gate;
            dock.m_narrow = new[] { thin, fold };
            dock.m_wide = new[] { broad };
            List<Vector3> lamps = new List<Vector3>();
            for (int i = 4; i >= 0; i--)
                foreach (int side in new[] { -1, 1 }) lamps.Add(new Vector3(side * ox, Top + 1.02f, -end + i * end * 0.5f));
            ApproachLights(prefab, hull, lamps.ToArray(),
                new[] { new Vector3(-ox, 1.2f, -end), new Vector3(ox, 1.2f, -end), new Vector3(-ox, 1.2f, end), new Vector3(ox, 1.2f, end) },
                new[] { new Vector3(-ox, 1f, -end * 0.5f), new Vector3(ox, 1f, -end * 0.5f), new Vector3(-ox, 1f, end), new Vector3(ox, 1f, end) });
            Bollard(root, wood, rope, new Vector3(2.1f, Top, -4.6f));
        }

        /// <summary>A pair of arms under the hull in the cradle on the ground. They follow the curve up along the side.</summary>
        private static void GroundArms(Shapes beams, float z, float half, float keel, float top)
        {
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 a = new Vector3(0f, keel - 0.06f, z), b = new Vector3(s * half * 0.75f, keel + 0.36f, z), c = new Vector3(s * (half + 0.1f), top - 0.3f, z);
                beams.Rope(a, b, 0.1f);
                beams.Rope(b, c, 0.1f);
                beams.Rope(new Vector3(s * (half + 0.25f), 0.3f, z), new Vector3(s * (half + 0.1f), top - 0.15f, z), 0.09f);
                beams.Rope(new Vector3(s * 0.75f, 0.5f, z), b, 0.07f);
            }
        }

        private static void SkyArms(Shapes beams, float z, float half, float keel, float bridge = 1.62f)
        {
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 b = new Vector3(s * half * 0.75f, keel + 0.3f, z);
                beams.Rope(new Vector3(0f, keel - 0.06f, z), b, 0.09f);
                beams.Rope(b, new Vector3(s * bridge, Top - 0.35f, z), 0.09f);
            }
        }

        public const float DeckTop = Top, CarZ = 0.525f;
        public static readonly Vector3 RopeHook = new Vector3(-1.8f, Top - 0.3f, 2.12f);

        /// <summary>
        /// The elevator takes up 4x4 metres: a narrow station in towards the city and two arms that the basket hangs between.
        /// The balloon is narrow, so it clears the station on its way up and down.
        /// </summary>
        public static void Elevator(GameObject prefab, GameObject firePit)
        {
            Material hull = Prepare(prefab, 4, 4, 1500f, 4f, false);
            SkyPiece sky = prefab.GetComponent<SkyPiece>();
            sky.m_size = new Vector2(4f, 4f);
            sky.m_depth = 1f;
            sky.m_face = true;
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull), stone = Shapes.Stone(hull);
            Transform root = prefab.transform;
            SkyElevator lift = prefab.AddComponent<SkyElevator>();

            // The station
            Shapes deck = new Shapes(), beams = new Shapes(), line = new Shapes();
            deck.Box(new Vector3(0f, Top - 0.05f, -1.5f), new Vector3(4f, 0.1f, 1f), Quaternion.identity);
            Solid(root, new Vector3(0f, Top - 0.13f, -1.5f), new Vector3(4f, 0.26f, 1f));
            foreach (int s in new[] { -1, 1 })
            {
                beams.Box(new Vector3(0f, Top - 0.19f, -1.5f + s * 0.4f), new Vector3(3.96f, 0.18f, 0.16f), Quaternion.identity);
                float x = s * 1.8f;
                beams.Box(new Vector3(x, Top - 0.13f, 0.5f), new Vector3(0.3f, 0.24f, 3.1f), Quaternion.identity);
                beams.Rope(new Vector3(x, Top - 1.3f, -1.4f), new Vector3(x, Top - 0.2f, 1.2f), 0.08f);
                beams.Rope(new Vector3(x, Top - 1.35f, -1.4f), new Vector3(x, Top - 0.2f, -1.4f), 0.09f);
                Solid(root, new Vector3(x, Top - 0.13f, 0.5f), new Vector3(0.3f, 0.26f, 3f));
                for (int i = 0; i < 3; i++)
                {
                    Vector3 p = new Vector3(s * 1.9f, Top - 0.05f, -1.05f + i * 1.5f);
                    beams.Rope(p, p + Vector3.up * 1.05f, 0.05f);
                    if (i > 0) Rail(line, p - Vector3.forward * 1.5f, p);
                }
                Solid(root, new Vector3(s * 1.92f, 0.6f, 0.45f), new Vector3(0.08f, 1f, 3f));
            }
            deck.FlatUv(0.8f).Build("ls_deck", root, wood);
            beams.Build("ls_beams", root, wood);
            line.Build("ls_cradle_rails", root, rope);
            Bags(root, hull, 0.48f, new[] { new Vector2(-1.1f, -1.5f), new Vector2(0f, -1.5f), new Vector2(1.1f, -1.5f) });
            Winch(root, lift, firePit, wood, Shapes.Iron(hull), stone, rope);

            // Rope across the opening when the basket is away
            GameObject gate = new GameObject("ls_gate");
            gate.transform.SetParent(root, false);
            Shapes bar = new Shapes();
            Rail(bar, new Vector3(-1.9f, Top, -1.05f), new Vector3(1.9f, Top, -1.05f));
            bar.Build("ls_gate_rope", gate.transform, rope);
            Solid(gate.transform, new Vector3(0f, 0.6f, -1.05f), new Vector3(3.8f, 1f, 0.08f));
            gate.SetActive(false);
            lift.m_gate = gate;

            CallRope(root, lift, rope, stone, RopeHook);

            // The basket. A physics body of its own, so it can carry players while the station stands still.
            GameObject car = new GameObject("ls_car");
            car.transform.SetParent(root, false);
            car.transform.localPosition = new Vector3(0f, Top, CarZ);
            Rigidbody body = car.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate; // otherwise it stutters between the physics steps
            lift.m_car = body;
            int layer = LayerMask.NameToLayer("vehicle");
            const float half = 1.47f;
            Shapes floor = new Shapes(), frame = new Shapes(), rails = new Shapes(), ropes = new Shapes();
            floor.Box(new Vector3(0f, -0.06f, 0f), new Vector3(half * 2f, 0.12f, half * 2f), Quaternion.identity);
            CarSolid(car.transform, layer, new Vector3(0f, -0.12f, 0f), new Vector3(half * 2f, 0.24f, half * 2f));
            foreach (int s in new[] { -1, 1 })
            {
                frame.Box(new Vector3(s * (half - 0.1f), -0.17f, 0f), new Vector3(0.18f, 0.12f, half * 2f), Quaternion.identity);
                CarSolid(car.transform, layer, new Vector3(s * (half - 0.05f), 0.5f, 0f), new Vector3(0.08f, 1f, half * 2f));
                foreach (int t in new[] { -1, 1 })
                {
                    Vector3 corner = new Vector3(s * (half - 0.07f), 0f, t * (half - 0.07f));
                    frame.Rope(corner, corner + Vector3.up * 1.1f, 0.06f);
                    ropes.Rope(corner + Vector3.up * 1.05f, new Vector3(s * 0.62f, 4.1f, t * 0.62f), 0.035f);
                }
                Rail(rails, new Vector3(s * (half - 0.07f), 0f, -half + 0.07f), new Vector3(s * (half - 0.07f), 0f, half - 0.07f));
            }
            Rail(rails, new Vector3(-half + 0.07f, 0f, half - 0.07f), new Vector3(half - 0.07f, 0f, half - 0.07f));
            CarSolid(car.transform, layer, new Vector3(0f, 0.5f, half - 0.05f), new Vector3(half * 2f, 1f, 0.08f));
            frame.Box(new Vector3(1.53f, 0.03f, HoistZ - CarZ), new Vector3(0.22f, 0.08f, 0.14f), Quaternion.identity); // fitting for the winch rope
            floor.FlatUv(0.8f).Build("ls_car_deck", car.transform, wood);
            frame.Build("ls_car_frame", car.transform, wood);
            rails.Build("ls_car_rails", car.transform, rope);
            ropes.Build("ls_car_ropes", car.transform, rope);
            Vector2[] bag = Smooth(new[] { new Vector2(0.5f, 3.3f), new Vector2(0.95f, 4.2f), new Vector2(1.36f, 5.4f), new Vector2(1.5f, 6.7f),
                new Vector2(1.38f, 8f), new Vector2(0.9f, 9f), new Vector2(0.01f, 9.4f) }, 3);
            Glow(prefab, car.transform, bag, Vector3.zero, 36, 12, BlueLight, GoldLight);
            Lantern(prefab, car.transform, hull, new Vector3(0f, 3.15f, 0f), 1.4f, new Vector3(0f, 2.9f, 0f), 11f, 1.2f);
            new Shapes().Lathe(bag, false, Vector3.zero, 36, true).Build("ls_car_envelope", car.transform,
                Shapes.Cloth(hull, new Color(0.20f, 0.30f, 0.38f), new Color(0.80f, 0.55f, 0.16f), 12, false));

            // The fire
            GameObject fire = new GameObject("ls_car_fire");
            fire.transform.SetParent(car.transform, false);
            bool hung = PrefabBuilder.Brazier != null;
            fire.transform.localPosition = hung ? new Vector3(0f, 1.95f, 0f) : new Vector3(0f, 0.35f, 0.35f);
            fire.layer = LayerMask.NameToLayer("piece_nonsolid");
            BoxCollider box = fire.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, hung ? 0.2f : 0.1f, 0f);
            box.size = hung ? new Vector3(0.8f, 0.65f, 0.8f) : new Vector3(1.1f, 0.95f, 1.1f);
            Vector2[] wall = { new Vector2(0.62f, -0.36f), new Vector2(0.58f, -0.03f), new Vector2(0.54f, 0f), new Vector2(0.01f, 0f) };
            if (!hung) new Shapes().Lathe(wall, false, Vector3.zero, 20, false).Build("ls_plinth", fire.transform, stone);
            fire.AddComponent<ElevatorPart>().m_kind = 0;
            GameObject low;
            // The brazier hangs in its chain from the lantern under the bag, above the heads of the passengers
            PrefabBuilder.CampFire(fire.transform, hung ? PrefabBuilder.Brazier : firePit, hung ? 0.55f : 0.6f, out lift.m_burning, out low, out lift.m_high);
            foreach (ParticleSystem p in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = p.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local; // the flames follow the basket
            }
            low.SetActive(false);
            lift.m_burning.SetActive(false);
            lift.m_high.SetActive(false);
        }

        public const float CargoZ = 0.05f, CargoX = 2.4f, CargoLong = 2.95f;

        /// <summary>
        /// The cargo elevator takes up 6x8 metres. You drive through it: leaves in towards the city and a ramp on the outside,
        /// so a cart never has to back up. High walls of thick planks keep the animals in.
        /// </summary>
        public static void CargoElevator(GameObject prefab, GameObject firePit)
        {
            Material hull = Prepare(prefab, 6, 8, 3000f, 6f, false);
            SkyPiece sky = prefab.GetComponent<SkyPiece>();
            sky.m_size = new Vector2(6f, 8f);
            sky.m_depth = 1f;
            sky.m_face = true;
            Material wood = Shapes.Planks(hull, new Color(1f, 1f, 1f)), dark = Shapes.Planks(hull, new Color(0.78f, 0.74f, 0.70f)), rope = Shapes.Hemp(hull), stone = Shapes.Stone(hull), iron = Shapes.Iron(hull);
            Transform root = prefab.transform;
            SkyElevator lift = prefab.AddComponent<SkyElevator>();
            lift.m_cargo = true;
            lift.m_needed = 4;
            lift.m_winchCost = 2;
            lift.m_carZ = CargoZ;
            lift.m_halfX = CargoX;
            lift.m_halfZ = CargoLong;
            lift.m_hook = new Vector3(-2.8f, Top - 0.3f, 3.75f);

            // The station
            Shapes deck = new Shapes(), beams = new Shapes(), line = new Shapes();
            deck.Box(new Vector3(0f, Top - 0.05f, -3.5f), new Vector3(6f, 0.1f, 1f), Quaternion.identity);
            Solid(root, new Vector3(0f, Top - 0.13f, -3.5f), new Vector3(6f, 0.26f, 1f));
            foreach (int s in new[] { -1, 1 })
            {
                beams.Plank(new Vector3(0f, Top - 0.21f, -3.5f + s * 0.38f), new Vector3(5.96f, 0.22f, 0.2f), Quaternion.identity);
                float x = s * 2.8f;
                beams.Plank(new Vector3(x, Top - 0.15f, 0.5f), new Vector3(0.3f, 0.28f, 7f), Quaternion.identity);
                foreach (float z in new[] { 0.4f, 2.9f }) beams.Rope(new Vector3(x, Top - 1.7f, -3.3f), new Vector3(x, Top - 0.24f, z), 0.1f);
                beams.Rope(new Vector3(x, Top - 1.8f, -3.4f), new Vector3(x, Top - 0.2f, -3.4f), 0.11f);
                Solid(root, new Vector3(x, Top - 0.13f, 0.5f), new Vector3(0.3f, 0.26f, 7f));
                for (int i = 0; i < 5; i++)
                {
                    Vector3 p = new Vector3(s * 2.92f, Top - 0.05f, -2.95f + i * 1.7f);
                    beams.Rope(p, p + Vector3.up * 1.05f, 0.05f);
                    if (i > 0) Rail(line, p - Vector3.forward * 1.7f, p);
                }
                Solid(root, new Vector3(s * 2.93f, 0.6f, 0.45f), new Vector3(0.08f, 1f, 7f));
            }
            deck.Build("ls_deck", root, wood);
            beams.Build("ls_beams", root, dark);
            line.Build("ls_cradle_rails", root, rope);
            Bags(root, hull, 0.52f, new[] { new Vector2(-2.3f, -3.5f), new Vector2(-1.15f, -3.5f), new Vector2(0f, -3.5f), new Vector2(1.15f, -3.5f), new Vector2(2.3f, -3.5f) });

            // The same winch as on the small elevator, moved out to the corner
            GameObject corner = new GameObject("ls_winch_place");
            corner.transform.SetParent(root, false);
            corner.transform.localPosition = new Vector3(0.95f, 0f, -2f);
            Winch(corner.transform, lift, firePit, Shapes.Planks(hull), iron, stone, rope);

            GameObject gate = new GameObject("ls_gate");
            gate.transform.SetParent(root, false);
            Shapes bar = new Shapes();
            Rail(bar, new Vector3(-2.9f, Top, -3.05f), new Vector3(2.9f, Top, -3.05f));
            bar.Build("ls_gate_rope", gate.transform, rope);
            Solid(gate.transform, new Vector3(0f, 0.6f, -3.05f), new Vector3(5.8f, 1f, 0.08f));
            gate.SetActive(false);
            lift.m_gate = gate;

            CallRope(root, lift, rope, stone, lift.m_hook);

            // The basket: a pen with a floor of heavy planks
            GameObject car = new GameObject("ls_car");
            car.transform.SetParent(root, false);
            car.transform.localPosition = new Vector3(0f, Top, CargoZ);
            Rigidbody body = car.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            lift.m_car = body;
            Transform c = car.transform;
            int layer = LayerMask.NameToLayer("vehicle");
            const float hx = CargoX, hz = CargoLong, high = 1.75f, open = 1.5f; // open = half the width of the gates
            Shapes floor = new Shapes(), walls = new Shapes(), frame = new Shapes(), bands = new Shapes(), ropes = new Shapes();
            floor.Box(new Vector3(0f, -0.07f, 0f), new Vector3(hx * 2f, 0.14f, hz * 2f), Quaternion.identity);
            CarSolid(c, layer, new Vector3(0f, -0.12f, 0f), new Vector3(hx * 2f, 0.24f, hz * 2f));
            for (int i = 0; i < 4; i++) frame.Plank(new Vector3(0f, -0.19f, -hz + 0.12f + i * (hz * 2f - 0.24f) / 3f), new Vector3(hx * 2f, 0.14f, 0.3f), Quaternion.identity);
            foreach (int s in new[] { -1, 1 })
            {
                for (int i = 0; i < 5; i++)
                {
                    float y = 0.2f + i * 0.345f;
                    float post = (hz - 0.06f) / 3f * (i % 2 == 0 ? -1f : 1f), end = hz - 0.05f; // the boards meet behind a post
                    walls.Plank(new Vector3(s * (hx - 0.06f), y, (post - end) * 0.5f), new Vector3(0.11f, 0.33f, post + end - 0.01f), Quaternion.identity);
                    walls.Plank(new Vector3(s * (hx - 0.06f), y, (post + end) * 0.5f), new Vector3(0.11f, 0.33f, end - post - 0.01f), Quaternion.identity);
                    for (int k = 0; k < 4; k++) // nails
                        foreach (float dy in new[] { -0.08f, 0.08f })
                            bands.Box(new Vector3(s * (hx + 0.055f), y + dy, (hz - 0.06f) * (k * 2f / 3f - 1f)), new Vector3(0.025f, 0.06f, 0.06f), Quaternion.Euler(45f, 0f, 0f));
                    // The short pieces beside the gates
                    foreach (int e in new[] { -1, 1 })
                    {
                        float mid = s * (open + hx) * 0.5f, wide = hx - open - 0.06f;
                        if (s < 0 && e > 0 && i == 2)
                        {
                            // The hole for the wood, right in front of the fire
                            float stub = (wide - HatchWide) * 0.5f;
                            foreach (int k in new[] { -1, 1 }) walls.Plank(new Vector3(mid + k * (HatchWide + stub) * 0.5f, y, hz - 0.06f), new Vector3(stub, 0.33f, 0.11f), Quaternion.identity);
                        }
                        else walls.Plank(new Vector3(mid, y, e * (hz - 0.06f)), new Vector3(wide, 0.33f, 0.11f), Quaternion.identity);
                    }
                }
                // The colliders are higher than the planks, so nothing climbs out
                CarSolid(c, layer, new Vector3(s * (hx - 0.05f), 1.2f, 0f), new Vector3(0.12f, 2.4f, hz * 2f));
                foreach (int e in new[] { -1, 1 })
                    CarSolid(c, layer, new Vector3(s * (open + hx) * 0.5f, 1.2f, e * (hz - 0.05f)), new Vector3(hx - open, 2.4f, 0.12f));
                for (int i = 0; i < 4; i++)
                {
                    float z = (hz - 0.06f) * (i * 2f / 3f - 1f); // the posts stand around the walls, an equal bit out on both sides
                    frame.Plank(new Vector3(s * (hx - 0.06f), high * 0.5f, z), new Vector3(0.23f, high + 0.3f, 0.23f), Quaternion.identity);
                    if (i % 3 == 0) ropes.Rope(new Vector3(s * (hx - 0.06f), high + 0.1f, z), new Vector3(s * 0.75f, 5.3f, Mathf.Sign(z) * 0.9f), 0.045f);
                }
                foreach (int e in new[] { -1, 1 }) frame.Plank(new Vector3(s * (open + 0.1f), high * 0.5f, e * (hz - 0.06f)), new Vector3(0.2f, high + 0.12f, 0.21f), Quaternion.identity);
                foreach (float y in new[] { 0.36f, 1.4f }) bands.Box(new Vector3(s * (hx - 0.01f), y, 0f), new Vector3(0.03f, 0.08f, hz * 2f), Quaternion.identity);
            }
            frame.Plank(new Vector3(hx + 0.1f, 0.05f, HoistZ - 2f - CargoZ), new Vector3(0.24f, 0.1f, 0.16f), Quaternion.identity); // fitting for the winch rope
            floor.Build("ls_car_deck", c, wood);
            walls.Build("ls_car_walls", c, wood);
            frame.Build("ls_car_frame", c, dark);
            ropes.Build("ls_car_ropes", c, rope);

            Hatch(c, bands, new Vector3(-(open + hx) * 0.5f, 0.89f, hz - 0.02f), iron);

            // Two leaves in towards the city
            lift.m_leaves = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                int s = i == 0 ? -1 : 1;
                GameObject leaf = new GameObject("ls_car_leaf");
                leaf.transform.SetParent(c, false);
                leaf.transform.localPosition = new Vector3(s * open, 0f, -hz + 0.05f);
                Panel(leaf.transform, wood, iron, new Vector3(-s * open * 0.5f, 0f, 0f), open - 0.04f, high, layer).m_side = 0;
                lift.m_leaves[i] = leaf.transform;
            }

            // The ramp is hinged at the edge of the floor and lies along +z. Upright it is the gate.
            GameObject ramp = new GameObject("ls_car_ramp");
            ramp.transform.SetParent(c, false);
            ramp.transform.localPosition = new Vector3(0f, -0.03f, hz - 0.03f);
            Shapes planks = new Shapes(), straps = new Shapes();
            for (int i = 0; i < 7; i++) planks.Plank(new Vector3(0f, -0.04f, (i + 0.5f) * SkyElevator.RampLength / 7f), new Vector3(open * 2f - 0.06f, 0.08f, SkyElevator.RampLength / 7f - 0.025f), Quaternion.identity);
            foreach (int s in new[] { -1, 1 })
            {
                straps.Box(new Vector3(s * 1f, -0.095f, SkyElevator.RampLength * 0.5f), new Vector3(0.12f, 0.04f, SkyElevator.RampLength - 0.06f), Quaternion.identity);
                straps.Rope(new Vector3(s * 0.8f, -0.02f, 0f), new Vector3(s * 1.2f, -0.02f, 0f), 0.05f);
            }
            foreach (float y in new[] { 0.03f, -0.13f }) Ring(straps, new Vector3(0f, y, 1.15f), Quaternion.Euler(90f, 0f, 0f));
            planks.Build("ls_ramp_planks", ramp.transform, wood);
            straps.Build("ls_ramp_iron", ramp.transform, iron);
            GameObject tread = new GameObject("ls_car_solid");
            tread.transform.SetParent(ramp.transform, false);
            tread.transform.localPosition = new Vector3(0f, -0.06f, SkyElevator.RampLength * 0.5f);
            tread.layer = layer;
            tread.AddComponent<BoxCollider>().size = new Vector3(open * 2f - 0.04f, 0.12f, SkyElevator.RampLength);
            tread.AddComponent<ElevatorGate>().m_side = 1;
            ramp.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            lift.m_ramp = ramp.transform;


            // The bag is longer than it is wide, so it passes between the arms of the station
            GameObject bagRoot = new GameObject("ls_car_lift");
            bagRoot.transform.SetParent(c, false);
            bagRoot.transform.localScale = new Vector3(1f, 1f, 1.22f);
            Vector2[] bag = Smooth(new[] { new Vector2(0.75f, 5f), new Vector2(1.45f, 6.1f), new Vector2(2.1f, 7.6f), new Vector2(2.38f, 9.4f),
                new Vector2(2.2f, 11.2f), new Vector2(1.45f, 12.7f), new Vector2(0.01f, 13.3f) }, 3);
            Glow(prefab, bagRoot.transform, bag, Vector3.zero, 36, 12, RedLight, GoldLight);
            Lantern(prefab, c, hull, new Vector3(0f, 4.7f, 0f), 1.8f, new Vector3(0f, 3.4f, 0f), 14f, 1.4f);
            new Shapes().Lathe(bag, false, Vector3.zero, 36, true).Build("ls_car_envelope", bagRoot.transform,
                Shapes.Cloth(hull, new Color(0.45f, 0.14f, 0.10f), new Color(0.80f, 0.60f, 0.24f), 12, false));

            // The fire hangs in the corner, out of the way of the cargo. A pipe leads the heat up to the balloon.
            Vector3 hearth = new Vector3(-1.86f, 0.42f, 2.36f);
            bands.Lathe(new[] { new Vector2(0.42f, 1.75f), new Vector2(0.38f, 1.85f), new Vector2(0.13f, 2.1f), new Vector2(0.1f, 2.3f) }, false, new Vector3(hearth.x, 0f, hearth.z), 14, true);
            bands.Rope(new Vector3(hearth.x, 2.25f, hearth.z), new Vector3(-0.3f, 4.95f, 0.4f), 0.1f);
            foreach (int a in new[] { -1, 1 })
                foreach (int b in new[] { -1, 1 }) bands.Rope(new Vector3(hearth.x + a * 0.32f, 0f, hearth.z + b * 0.32f), new Vector3(hearth.x + a * 0.28f, 1.8f, hearth.z + b * 0.28f), 0.025f);
            bands.Build("ls_car_iron", c, iron);
            GameObject fire = new GameObject("ls_car_fire");
            fire.transform.SetParent(c, false);
            bool hung = PrefabBuilder.Brazier != null;
            fire.transform.localPosition = hung ? new Vector3(hearth.x, 0.55f, hearth.z) : hearth;
            fire.layer = LayerMask.NameToLayer("piece_nonsolid");
            BoxCollider reach = fire.AddComponent<BoxCollider>();
            reach.center = new Vector3(0f, 0.15f, 0f);
            reach.size = new Vector3(0.95f, 1.1f, 0.95f);
            CarSolid(c, layer, new Vector3(hearth.x, 0.6f, hearth.z), new Vector3(0.7f, 1.2f, 0.7f)); // animals stay out of the flames
            if (!hung) new Shapes().Lathe(new[] { new Vector2(0.46f, -0.43f), new Vector2(0.43f, -0.03f), new Vector2(0.4f, 0f), new Vector2(0.01f, 0f) }, false, Vector3.zero, 16, false)
                .Build("ls_plinth", fire.transform, stone);
            fire.AddComponent<ElevatorPart>().m_kind = 0;
            if (firePit == null) return;
            GameObject low;
            PrefabBuilder.CampFire(fire.transform, hung ? PrefabBuilder.Brazier : firePit, hung ? 0.7f : 0.42f, out lift.m_burning, out low, out lift.m_high);
            foreach (ParticleSystem p in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = p.main;
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
            low.SetActive(false);
            lift.m_burning.SetActive(false);
            lift.m_high.SetActive(false);
        }

        /// <summary>A gate of upright planks with iron bands. The middle of the panel lies at the given point.</summary>
        private const float HatchWide = 0.4f;

        /// <summary>An iron frame around the hole and a flap that hangs open, so wood can be put on the fire from the outside. The cargo can travel alone.</summary>
        private static void Hatch(Transform car, Shapes frame, Vector3 at, Material iron)
        {
            const float half = HatchWide * 0.5f, tall = 0.17f;
            foreach (int s in new[] { -1, 1 })
            {
                frame.Box(at + new Vector3(s * (half + 0.02f), 0f, 0.02f), new Vector3(0.07f, tall * 2f + 0.14f, 0.07f), Quaternion.identity);
                frame.Box(at + new Vector3(0f, s * (tall + 0.03f), 0.02f), new Vector3(HatchWide + 0.1f, 0.07f, 0.07f), Quaternion.identity);
            }
            // The flap is hinged at the bottom edge and held by two chains
            Quaternion lean = Quaternion.Euler(24f, 0f, 0f);
            Vector3 hinge = at + new Vector3(0f, -tall - 0.02f, 0.07f), tip = hinge + lean * new Vector3(0f, 0f, 0.34f);
            Shapes flap = new Shapes().Box((hinge + tip) * 0.5f, new Vector3(HatchWide, 0.025f, 0.34f), lean);
            foreach (int s in new[] { -1, 1 })
            {
                flap.Box((hinge + tip) * 0.5f + new Vector3(s * (half - 0.015f), 0.03f, 0f), new Vector3(0.03f, 0.05f, 0.34f), lean);
                flap.Rope(tip + new Vector3(s * (half - 0.03f), 0.02f, -0.02f), at + new Vector3(s * (half - 0.01f), tall, 0.06f), 0.01f);
            }
            flap.Rope(hinge + new Vector3(-half, 0f, 0f), hinge + new Vector3(half, 0f, 0f), 0.022f);
            flap.Build("ls_hatch_flap", car, iron);
            GameObject reach = new GameObject("ls_hatch");
            reach.transform.SetParent(car, false);
            reach.transform.localPosition = at + new Vector3(0f, -0.02f, 0.2f);
            reach.layer = LayerMask.NameToLayer("piece_nonsolid");
            reach.AddComponent<BoxCollider>().size = new Vector3(HatchWide + 0.2f, 0.62f, 0.42f);
            reach.AddComponent<ElevatorPart>().m_kind = 0;
        }

        private static ElevatorGate Panel(Transform parent, Material wood, Material iron, Vector3 at, float width, float height, int layer)
        {
            Shapes planks = new Shapes(), bands = new Shapes();
            for (int i = 0; i < 4; i++) planks.Plank(at + new Vector3((i - 1.5f) * width / 4f, height * 0.5f + 0.06f, 0f), new Vector3(width / 4f - 0.015f, height, 0.09f), Quaternion.identity);
            foreach (float y in new[] { 0.36f, 1.4f }) bands.Box(at + new Vector3(0f, y, 0f), new Vector3(width, 0.1f, 0.13f), Quaternion.identity);
            // A ring to pull, on both sides, next to the other leaf
            foreach (int s in new[] { -1, 1 }) Ring(bands, new Vector3(at.x * 1.78f, 1.02f, s * 0.09f), Quaternion.identity);
            planks.Build("ls_leaf_planks", parent, wood);
            bands.Build("ls_leaf_iron", parent, iron);
            GameObject go = new GameObject("ls_car_solid");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at + Vector3.up * 1.2f;
            go.layer = layer;
            go.AddComponent<BoxCollider>().size = new Vector3(width + 0.04f, 2.4f, 0.12f);
            // Click on the gate itself, also while it stands open and nothing bumps into it any more
            GameObject touch = new GameObject("ls_gate_touch");
            touch.transform.SetParent(parent, false);
            touch.transform.localPosition = at + Vector3.up * (height * 0.5f + 0.06f);
            touch.layer = LayerMask.NameToLayer("piece_nonsolid");
            touch.AddComponent<BoxCollider>().size = new Vector3(width, height, 0.2f);
            return touch.AddComponent<ElevatorGate>();
        }

        private static void Ring(Shapes iron, Vector3 at, Quaternion rot)
        {
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f, b = (i + 1) * Mathf.PI / 4f;
                iron.Rope(at + rot * new Vector3(Mathf.Cos(a) * 0.075f, Mathf.Sin(a) * 0.075f, 0f), at + rot * new Vector3(Mathf.Cos(b) * 0.075f, Mathf.Sin(b) * 0.075f, 0f), 0.014f);
            }
            iron.Box(at + rot * new Vector3(0f, 0.08f, 0f), new Vector3(0.06f, 0.06f, 0.05f), rot);
        }

        /// <summary>A rope down to the ground with a stone at the end, so you can call the basket down.</summary>
        private static void CallRope(Transform root, SkyElevator lift, Material rope, Material stone, Vector3 hook)
        {
            lift.m_rope = new Shapes().Rope(Vector3.zero, Vector3.forward, 0.035f).Build("ls_call_rope", root, rope).transform;
            SkyEnvelope.Stretch(lift.m_rope, hook, hook + Vector3.down * 2f);
            GameObject call = new GameObject("ls_call");
            call.transform.SetParent(root, false);
            call.transform.localPosition = hook + Vector3.down * 3.1f;
            call.layer = LayerMask.NameToLayer("piece_nonsolid");
            BoxCollider grip = call.AddComponent<BoxCollider>();
            grip.center = new Vector3(0f, 0.9f, 0f);
            grip.size = new Vector3(0.8f, 1.8f, 0.8f);
            grip.isTrigger = true; // otherwise the game lifts the whole elevator above the deck when it is placed
            Vector2[] weight = { new Vector2(0.32f, -0.1f), new Vector2(0.34f, 0.25f), new Vector2(0.24f, 0.5f), new Vector2(0.01f, 0.55f) };
            new Shapes().Lathe(weight, false, Vector3.zero, 10, false).Build("ls_call_stone", call.transform, stone);
            new Shapes().Rope(new Vector3(0f, 0.5f, 0f), new Vector3(0f, 1.15f, 0f), 0.05f).Build("ls_call_knot", call.transform, rope);
            call.AddComponent<ElevatorPart>().m_kind = 2;
            lift.m_call = call.transform;
        }

        /// <summary>Where the winch rope leaves the pulley and goes straight down to the basket.</summary>
        public const float HoistX = 1.6f, HoistY = Top + 1.5f, HoistZ = 0.44f;

        /// <summary>
        /// The winch on the station: a small fire whose hot air drives a turbine. Through gears it pulls a drum,
        /// which winds the basket's rope up over a pulley on the arm.
        /// </summary>
        private static void Winch(Transform root, SkyElevator lift, GameObject firePit, Material wood, Material iron, Material stone, Material rope)
        {
            const float fx = 1.02f, z = -1.55f;
            GameObject winch = new GameObject("ls_winch");
            winch.transform.SetParent(root, false);
            winch.transform.localPosition = new Vector3(0f, Top, z);
            winch.layer = LayerMask.NameToLayer("piece");
            BoxCollider box = winch.AddComponent<BoxCollider>();
            box.center = new Vector3(1.32f, 0.85f, 0f);
            box.size = new Vector3(1.25f, 1.7f, 0.75f);
            winch.AddComponent<ElevatorPart>().m_kind = 1;
            Transform w = winch.transform;

            // Fireplace and hood
            bool hung = PrefabBuilder.Brazier != null;
            if (!hung) new Shapes().Lathe(new[] { new Vector2(0.36f, 0f), new Vector2(0.34f, 0.2f), new Vector2(0.31f, 0.22f), new Vector2(0.01f, 0.22f) }, false, new Vector3(fx, 0f, 0f), 16, false)
                .Build("ls_plinth", w, stone);
            Shapes metal = new Shapes();
            metal.Lathe(new[] { new Vector2(0.36f, 0.78f), new Vector2(0.34f, 0.84f), new Vector2(0.15f, 1.02f), new Vector2(0.14f, 1.1f) }, false, new Vector3(fx, 0f, 0f), 16, true);
            foreach (int a in new[] { -1, 1 })
                foreach (int b in new[] { -1, 1 })
                    metal.Rope(new Vector3(fx + a * 0.27f, 0f, b * 0.27f), new Vector3(fx + a * 0.23f, 0.82f, b * 0.23f), 0.022f);
            metal.Build("ls_winch_iron", w, iron);

            // The turbine: a horizontal wheel above the hood with a crown gear on the same shaft
            GameObject turbine = new GameObject("ls_winch_turbine");
            turbine.transform.SetParent(w, false);
            turbine.transform.localPosition = new Vector3(fx, 1.16f, 0f);
            Shapes blades = new Shapes();
            for (int i = 0; i < 8; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, i * 45f, 0f);
                blades.Box(turn * new Vector3(0f, 0f, 0.17f), new Vector3(0.11f, 0.015f, 0.24f), turn * Quaternion.Euler(0f, 0f, 35f));
            }
            blades.Rope(new Vector3(0f, -0.08f, 0f), new Vector3(0f, 0.3f, 0f), 0.025f);
            blades.Build("ls_winch_blades", turbine.transform, iron);
            Gear(0.15f, 12, true).Build("ls_winch_crown", turbine.transform, wood).transform.localPosition = new Vector3(0f, 0.17f, 0f);
            lift.m_turbine = turbine.transform;

            // The drum with a gear, horizontal shaft and coiled rope
            GameObject drum = new GameObject("ls_winch_drum");
            drum.transform.SetParent(w, false);
            drum.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            Shapes axle = Gear(0.15f, 12, false, fx + 0.13f);
            axle.Rope(new Vector3(fx + 0.05f, 0f, 0f), new Vector3(1.94f, 0f, 0f), 0.03f);
            foreach (float x in new[] { 1.42f, 1.78f })
                for (int i = 0; i < 4; i++) axle.Box(new Vector3(x, 0f, 0f), new Vector3(0.03f, 0.2f, 0.42f), Quaternion.Euler(i * 45f, 0f, 0f));
            axle.Build("ls_winch_axle", drum.transform, wood);
            Shapes coil = new Shapes();
            for (int i = 0; i < 6; i++)
                for (int k = 0; k < 12; k++) coil.Rope(OnDrum(1.46f + i * 0.055f, k), OnDrum(1.46f + i * 0.055f, k + 1), 0.03f);
            coil.Build("ls_winch_coil", drum.transform, rope);
            lift.m_drum = drum.transform;

            // Stand and pulley
            Shapes stand = new Shapes();
            foreach (float x in new[] { 1.36f, 1.88f })
                foreach (int s in new[] { -1, 1 })
                    stand.Rope(new Vector3(x, 0f, s * 0.3f), new Vector3(x, 1.54f, 0f), 0.04f);
            float pz = HoistZ - 0.14f - z;
            stand.Rope(new Vector3(1.8f, -0.1f, pz), new Vector3(1.8f, 1.62f, pz), 0.06f);
            stand.Rope(new Vector3(1.8f, 0.75f, pz), new Vector3(1.8f, 0f, pz - 0.6f), 0.04f);
            stand.Rope(new Vector3(1.82f, 1.5f, pz), new Vector3(1.54f, 1.5f, pz), 0.03f);
            stand.Build("ls_winch_stand", w, wood);
            GameObject pulley = new GameObject("ls_winch_pulley");
            pulley.transform.SetParent(w, false);
            pulley.transform.localPosition = new Vector3(HoistX, 1.5f, pz);
            Shapes disc = new Shapes();
            for (int i = 0; i < 4; i++) disc.Box(Vector3.zero, new Vector3(0.07f, 0.11f, 0.27f), Quaternion.Euler(i * 45f, 0f, 0f));
            disc.Build("ls_winch_disc", pulley.transform, wood);
            lift.m_pulley = pulley.transform;
            new Shapes().Rope(new Vector3(HoistX, 1.66f, 0f), new Vector3(HoistX, 1.65f, pz), 0.028f).Build("ls_winch_line", w, rope);

            lift.m_hoist = new Shapes().Rope(Vector3.zero, Vector3.forward, 0.028f).Build("ls_hoist", root, rope).transform;
            SkyEnvelope.Stretch(lift.m_hoist, new Vector3(HoistX, HoistY, HoistZ), new Vector3(HoistX, Top, HoistZ));

            GameObject fire = new GameObject("ls_winch_fire"), low, high;
            fire.transform.SetParent(w, false);
            fire.transform.localPosition = new Vector3(fx, 0.2f, 0f);
            lift.m_winchFire = fire;
            if (firePit == null) return;
            GameObject burning;
            PrefabBuilder.CampFire(fire.transform, hung ? PrefabBuilder.Brazier : firePit, hung ? 0.42f : 0.36f, out burning, out low, out high);
            foreach (ParticleSystem p in fire.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = p.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            }
            burning.SetActive(false);
            high.SetActive(false);
            low.SetActive(false);
            lift.m_winchBurning = burning;
            lift.m_winchHigh = high;
        }

        private static Vector3 OnDrum(float x, int k)
        {
            float a = k * Mathf.PI / 6f;
            return new Vector3(x, Mathf.Cos(a) * 0.13f, Mathf.Sin(a) * 0.13f);
        }

        /// <summary>A wooden gear. flat = horizontal about y, otherwise vertical about x at the distance x.</summary>
        private static Shapes Gear(float radius, int teeth, bool flat, float x = 0f)
        {
            Shapes s = new Shapes();
            for (int i = 0; i < teeth; i++)
            {
                Quaternion turn = flat ? Quaternion.Euler(0f, i * 360f / teeth, 0f) : Quaternion.Euler(i * 360f / teeth, 0f, 0f);
                Vector3 center = new Vector3(x, 0f, 0f), thick = flat ? new Vector3(radius * 0.55f, 0.045f, radius * 1.75f) : new Vector3(0.045f, radius * 0.55f, radius * 1.75f);
                if (i < teeth / 2) s.Box(center, thick, turn);
                s.Box(center + turn * new Vector3(0f, 0f, radius * 0.95f), flat ? new Vector3(0.03f, 0.06f, 0.05f) : new Vector3(0.06f, 0.03f, 0.05f), turn);
            }
            return s;
        }

        private static void CarSolid(Transform car, int layer, Vector3 pos, Vector3 size)
        {
            GameObject go = new GameObject("ls_car_solid");
            go.transform.SetParent(car, false);
            go.transform.localPosition = pos;
            go.layer = layer;
            go.AddComponent<BoxCollider>().size = size;
        }

        private static void Rail(Shapes line, Vector3 a, Vector3 b)
        {
            foreach (float y in new[] { 0.5f, 0.95f })
            {
                Vector3 p = a + Vector3.up * y, q = b + Vector3.up * y, mid = (p + q) * 0.5f + Vector3.down * 0.08f;
                line.Rope(p, mid, 0.025f);
                line.Rope(mid, q, 0.025f);
            }
        }

        private static void Bollard(Transform root, Material wood, Material rope, Vector3 pos)
        {
            Post(root, wood, rope, pos).AddComponent<MooringPost>();
        }

        private static GameObject Post(Transform root, Material wood, Material rope, Vector3 pos)
        {
            GameObject post = new GameObject("ls_post");
            post.transform.SetParent(root, false);
            post.transform.localPosition = pos;
            post.layer = LayerMask.NameToLayer("piece");
            BoxCollider box = post.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.5f, 0f);
            box.size = new Vector3(0.45f, 1f, 0.45f);
            Vector2[] bollard = { new Vector2(0.17f, 0f), new Vector2(0.15f, 0.7f), new Vector2(0.23f, 0.78f), new Vector2(0.23f, 0.95f), new Vector2(0.01f, 1f) };
            new Shapes().Lathe(bollard, false, Vector3.zero, 12, false).Build("ls_bollard", post.transform, wood);
            Vector2[] coil = { new Vector2(0.17f, 0.55f), new Vector2(0.21f, 0.58f), new Vector2(0.21f, 0.76f), new Vector2(0.17f, 0.78f) };
            new Shapes().Lathe(coil, false, Vector3.zero, 12, false).Build("ls_coil", post.transform, rope);
            return post;
        }

        /// <summary>The hang glider as it stands on the ground. You can walk through it, so it never blocks a deck.</summary>
        public static void HangGliderPiece(GameObject prefab)
        {
            Material hull = Prepare(prefab, 0, 0, 250f, 0f, false);
            Object.DestroyImmediate(prefab.GetComponent<SkyPiece>()); // not a part of the city
            foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name.StartsWith("$hud_snappoint")) Object.DestroyImmediate(t.gameObject);
            prefab.GetComponent<WearNTear>().m_supports = false;
            GameObject wing = Paraglider.Delta(prefab.transform, hull);
            wing.transform.localPosition = HangGlider.RestPlace;
            wing.transform.localRotation = Quaternion.Euler(HangGlider.RestPitch, 0f, 0f);
            wing.SetActive(true);
            GameObject touch = new GameObject("ls_hang_touch");
            touch.transform.SetParent(prefab.transform, false);
            touch.layer = LayerMask.NameToLayer("piece_nonsolid");
            BoxCollider box = touch.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.9f, -0.1f);
            box.size = new Vector3(3.4f, 1.8f, 2.6f);
            prefab.AddComponent<HangGlider>();
        }

        // ---------- Shared ----------

        private static Material Prepare(GameObject prefab, int width, int length, float health, float reach, bool deck = true)
        {
            SkyPiece sky = prefab.AddComponent<SkyPiece>();
            if (deck) sky.m_size = new Vector2(width, length);
            Material hull = PrefabBuilder.HullMaterial(prefab);
            foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
            foreach (Collider c in prefab.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            List<GameObject> old = new List<GameObject>();
            foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("$hud_snappoint")) old.Add(t.gameObject);
            foreach (GameObject go in old) Object.DestroyImmediate(go);

            // Snap points every 2 metres, also inside the surface, so walls can be placed in the game's own grid.
            for (int x = 0; x <= width; x += 2)
                for (int z = 0; z <= length; z += 2)
                {
                    GameObject snap = new GameObject("$hud_snappoint_corner");
                    snap.transform.SetParent(prefab.transform, false);
                    snap.transform.localPosition = new Vector3(x - width * 0.5f, 0f, z - length * 0.5f);
                    snap.tag = "snappoint";
                    snap.SetActive(false);
                }
            if (deck) Solid(prefab.transform, new Vector3(0f, Top - 0.13f, 0f), new Vector3(width, 0.26f, length));

            WearNTear wear = prefab.GetComponent<WearNTear>();
            wear.m_materialType = WearNTear.MaterialType.Wood;
            wear.m_supports = true;
            wear.m_noSupportWear = false; // the game's name is backwards: false = needs no support itself
            wear.m_noRoofWear = false;    // and false here = takes no damage from rain
            wear.m_burnable = false;
            wear.m_autoCreateFragments = false;
            wear.m_staticPosition = false;
            wear.m_health = health;
            Piece piece = prefab.GetComponent<Piece>();
            piece.m_extraPlacementDistance = (int)reach;
            return hull;
        }

        private static void Solid(Transform root, Vector3 pos, Vector3 size, float pitch = 0f)
        {
            GameObject go = new GameObject("ls_solid");
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            go.layer = LayerMask.NameToLayer("piece");
            go.AddComponent<BoxCollider>().size = size;
        }

        /// <summary>The look of the wooden floor in the game, two metres square. Set before anything is built.</summary>
        public static GameObject FloorTile;
        private static Material s_floorWood;

        /// <summary>Lays the game's own floors side by side, so a foundation looks like any other floor.</summary>
        private static bool GameFloor(Transform root, float width, float length)
        {
            if (FloorTile == null) return false;
            for (float x = 1f - width * 0.5f; x < width * 0.5f; x += 2f)
                for (float z = 1f - length * 0.5f; z < length * 0.5f; z += 2f)
                {
                    GameObject tile = Object.Instantiate(FloorTile, root, false);
                    tile.name = "ls_deck";
                    tile.SetActive(true);
                    foreach (Collider c in tile.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                    // The game keeps a plain copy for long distances in the same place. Both at once would flicker.
                    foreach (Transform t in tile.GetComponentsInChildren<Transform>(true))
                        if (t != null && t != tile.transform && (t.name == "large_lod" || t.name == "high")) Object.DestroyImmediate(t.gameObject);
                    float top = float.MinValue;
                    foreach (MeshFilter m in tile.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (m.sharedMesh == null) continue;
                        Matrix4x4 to = root.worldToLocalMatrix * m.transform.localToWorldMatrix;
                        Bounds b = m.sharedMesh.bounds;
                        for (int i = 0; i < 8; i++)
                            top = Mathf.Max(top, to.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2) * 2 - 1))).y);
                    }
                    foreach (MeshRenderer r in tile.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (s_floorWood == null) s_floorWood = Shapes.Steady(new Material(r.sharedMaterial));
                        r.sharedMaterial = s_floorWood;
                    }
                    tile.transform.localPosition += new Vector3(x, Top - top, z);
                }
            return true;
        }

        private static void Frame(Transform root, Material wood, float width, float length)
        {
            if (!GameFloor(root, width, length))
                new Shapes().Box(new Vector3(0f, Top - 0.05f, 0f), new Vector3(width, 0.1f, length), Quaternion.identity).FlatUv(0.8f).Build("ls_deck", root, wood);
            Shapes beams = new Shapes();
            for (float x = -width * 0.5f + 0.12f; x <= width * 0.5f; x += (width - 0.24f) / Mathf.Max(1f, width * 0.5f))
                beams.Box(new Vector3(x, Top - 0.19f, 0f), new Vector3(0.16f, 0.18f, length - 0.04f), Quaternion.identity);
            foreach (int s in new[] { -1, 1 })
                beams.Box(new Vector3(0f, Top - 0.19f, s * (length * 0.5f - 0.1f)), new Vector3(width - 0.04f, 0.17f, 0.16f), Quaternion.identity);
            beams.Build("ls_beams", root, wood);
        }

        private static Vector2[] Bag(float r)
        {
            // A balloon with the bottom facing down
            return new[] { new Vector2(r * 0.18f, -r * 1.35f), new Vector2(r * 0.55f, -r * 0.95f), new Vector2(r * 0.88f, -r * 0.4f),
                new Vector2(r, r * 0.1f), new Vector2(r * 0.85f, r * 0.6f), new Vector2(r * 0.5f, r * 0.9f), new Vector2(0.01f, r) };
        }

        private static Material Cloth(Material hull, bool red)
        {
            Color cream = new Color(0.86f, 0.80f, 0.66f);
            return Shapes.Cloth(hull, red ? new Color(0.62f, 0.13f, 0.10f) : new Color(0.20f, 0.30f, 0.38f), cream, 8, false);
        }

        /// <summary>Balloons under the deck, held in nets. They are what carries it.</summary>
        private static void Bags(Transform root, Material hull, float r, Vector2[] spots)
        {
            Material rope = Shapes.Hemp(hull), red = Cloth(hull, true), blue = Cloth(hull, false);
            Shapes a = new Shapes(), b = new Shapes(), net = new Shapes();
            float y = Top - 0.28f - r * 0.95f;
            for (int i = 0; i < spots.Length; i++)
            {
                Vector3 at = new Vector3(spots[i].x, y, spots[i].y);
                (i == 0 || i == 3 ? a : b).Lathe(Bag(r), false, at, 16, false);
                for (int k = 0; k < 6; k++)
                {
                    float w = k * Mathf.PI / 3f;
                    Vector3 dir = new Vector3(Mathf.Cos(w), 0f, Mathf.Sin(w));
                    Vector3 side = at + dir * (r * 1.02f) + Vector3.up * (r * 0.1f), foot = at + dir * (r * 0.2f) + Vector3.down * (r * 1.36f);
                    Vector3 hook = new Vector3(at.x + dir.x * r * 0.98f, Top - 0.2f, at.z + dir.z * r * 0.98f);
                    net.Rope(hook, side, 0.018f);
                    net.Rope(side, at + dir * (r * 0.9f) + Vector3.down * (r * 0.42f), 0.018f);
                    net.Rope(at + dir * (r * 0.9f) + Vector3.down * (r * 0.42f), foot, 0.018f);
                }
            }
            a.Build("ls_bags_a", root, red);
            b.Build("ls_bags_b", root, blue);
            net.Build("ls_net", root, rope);
        }
    }
}
