// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>Rebuilds the two craft from the game's raft and Karve.</summary>
    public static class PrefabBuilder
    {
        // The only things that may remain on the borrowed fire: light, sound, heat.
        private static readonly HashSet<string> KeepScripts =
            new HashSet<string> { "EffectArea", "LightFlicker", "LightLod", "ZSFX" };

        public static void Build(GameObject prefab, GameObject firePit, Container hold, bool airship, bool heavy = false)
        {
            if (heavy) HeavyHull.Lengthen(prefab);
            Ship ship = prefab.GetComponent<Ship>();
            Material hull = HullMaterial(prefab);
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull), stone = Shapes.Stone(hull);

            // The mast and sail are made invisible but stay in place: the Ship code still uses them.
            Hide(ship.m_mastObject);
            Hide(ship.m_sailObject);
            // The mast's "hold on" area and the loose mast ropes lie outside the mast itself.
            foreach (Transform t in prefab.GetComponentsInChildren<Transform>(true))
                if (t.name == "mast" || t.name == "ropes" || t.name == "ladder") Hide(t.gameObject);
            foreach (LineRenderer line in prefab.GetComponentsInChildren<LineRenderer>(true)) line.enabled = false;
            ship.m_sailForceFactor = 0f;
            int layer = HullLayer(prefab);
            List<Collider> oldHull = new List<Collider>();
            if (!airship)
            {
                Hide(ship.m_rudderObject);
                foreach (Collider c in ship.m_shipControlls.GetComponentsInChildren<Collider>(true)) c.enabled = false;
                // The raft is hidden completely. Its surfaces are turned off once the basket is set at deck height.
                foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
                foreach (SkinnedMeshRenderer r in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.enabled = false;
                foreach (Collider c in prefab.GetComponentsInChildren<Collider>(true))
                    if (!c.isTrigger && c.enabled && c != ship.m_floatCollider) oldHull.Add(c);
            }

            Aircraft craft = prefab.AddComponent<Aircraft>();
            craft.m_airship = airship;
            craft.m_heavy = heavy;
            craft.m_oldHull = oldHull.ToArray();
            craft.m_rig = new GameObject("ls_rig").transform;
            craft.m_rig.SetParent(prefab.transform, false);

            if (airship) BuildAirship(craft, wood, rope, heavy);
            else BuildBalloon(craft, wood, rope, layer, hold);

            craft.m_fires = new AircraftFire[heavy ? 3 : airship ? 2 : 1];
            for (int i = 0; i < craft.m_fires.Length; i++) craft.m_fires[i] = Brazier != null ? HangFire(prefab.transform, i, airship ? heavy ? HeavyHeight - HeavyRadius + 0.12f : 4.72f : 4.05f, hull, airship ? heavy ? Shapes.Black : Shapes.Wrought : Color.clear) : BuildFire(prefab.transform, firePit, i, stone);
            if (heavy)
            {
                BuildCargo(craft, prefab.GetComponentInChildren<Container>(true), wood, rope);
                prefab.GetComponent<Rigidbody>().mass *= 1.8f;
                prefab.GetComponent<WearNTear>().m_health *= 1.5f;
            }
            Wreck.Prepare(prefab);
        }

        /// <summary>
        /// The Karve's own chest gets more room and moves to the waist between the two lift fires. It stays the same object,
        /// because it is the one that saves in the ship's network object.
        /// </summary>
        private static void BuildCargo(Aircraft craft, Container hold, Material wood, Material rope)
        {
            Vector3 at = new Vector3(0f, 0f, -1.4f);
            foreach (Renderer r in hold.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            hold.m_width = 8;
            hold.m_height = 4;
            hold.m_name = "$ls_hold_heavy";
            hold.transform.localPosition = at;
            Vector3 scale = hold.transform.localScale, size = new Vector3(2.1f, 0.72f, 1.5f);
            BoxCollider box = hold.GetComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.38f / scale.y, 0f);
            box.size = new Vector3(size.x / scale.x, size.y / scale.y, size.z / scale.z);

            Shapes crates = new Shapes(), lash = new Shapes();
            foreach (int s in new[] { -1, 1 })
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 c = at + new Vector3(side * 0.53f, 0.36f, s * 0.38f);
                crates.Box(c, new Vector3(0.98f, 0.62f, 0.7f), Quaternion.identity);
                crates.Box(c + Vector3.up * 0.33f, new Vector3(1.04f, 0.07f, 0.74f), Quaternion.identity);
                foreach (int x in new[] { -1, 1 })
                    foreach (int z in new[] { -1, 1 }) crates.Box(c + new Vector3(x * 0.47f, 0f, z * 0.33f), new Vector3(0.1f, 0.66f, 0.1f), Quaternion.identity);
                // Ropes over the crates, down to the deck
                for (int k = 0; k < 2 && side > 0; k++)
                {
                    float z = c.z + (k - 0.5f) * 0.34f;
                    lash.Rope(new Vector3(-1.12f, 0.04f, z), new Vector3(-1.08f, 0.75f, z), 0.022f);
                    lash.Rope(new Vector3(-1.08f, 0.75f, z), new Vector3(1.08f, 0.75f, z), 0.022f);
                    lash.Rope(new Vector3(1.08f, 0.75f, z), new Vector3(1.12f, 0.04f, z), 0.022f);
                }
            }
            crates.Build("ls_hold", craft.m_rig, wood);
            lash.Build("ls_hold_ropes", craft.m_rig, rope);
        }

        private static void BuildBalloon(Aircraft craft, Material wood, Material rope, int layer, Container hold)
        {
            Transform rig = craft.m_rig;
            Material cloth = Shapes.Cloth(wood, new Color(0.62f, 0.13f, 0.10f), new Color(0.86f, 0.80f, 0.66f), 16, false);
            Vector2[] profile = {
                new Vector2(0.9f, 4.0f), new Vector2(1.5f, 5.0f), new Vector2(2.6f, 6.6f), new Vector2(3.6f, 8.4f),
                new Vector2(4.1f, 10.2f), new Vector2(3.9f, 11.8f), new Vector2(3.0f, 13.2f), new Vector2(1.6f, 14.1f),
                new Vector2(0.01f, 14.4f) };
            new Shapes().Lathe(profile, false, Vector3.zero, 32, true).Build("ls_envelope", rig, cloth);

            // Round wicker basket with an opening aft (270 degrees = backwards).
            const float r = 1.8f, wall = 0.95f, from = 292f, to = 608f;
            Material wicker = Shapes.Wicker(wood);
            Vector2[] section = { new Vector2(r - 0.18f, -0.05f), new Vector2(r - 0.02f, 0.45f), new Vector2(r, wall),
                new Vector2(r - 0.1f, wall), new Vector2(r - 0.12f, 0.45f), new Vector2(r - 0.28f, -0.05f) };
            new Shapes().Arc(section, from, to, 40, 10f).Build("ls_basket", rig, wicker);

            Shapes frame = new Shapes();
            Vector2[] floor = { new Vector2(0.01f, -0.25f), new Vector2(r - 0.2f, -0.25f), new Vector2(r - 0.12f, -0.12f),
                new Vector2(r - 0.2f, 0f), new Vector2(0.01f, 0f) };
            new Shapes().Lathe(floor, false, Vector3.zero, 32, false).FlatUv(0.8f).Build("ls_floor", rig, wood);
            Vector2[] rim = { new Vector2(r + 0.05f, wall - 0.03f), new Vector2(r + 0.05f, wall + 0.08f),
                new Vector2(r - 0.15f, wall + 0.08f), new Vector2(r - 0.15f, wall - 0.03f) };
            frame.Arc(rim, from, to, 40, 10f);
            frame.Rope(OnCircle(from, r - 0.2f, -0.1f), OnCircle(from, r - 0.05f, wall + 0.12f), 0.08f);
            frame.Rope(OnCircle(to, r - 0.2f, -0.1f), OnCircle(to, r - 0.05f, wall + 0.12f), 0.08f);
            Shapes ropes = new Shapes();
            for (int i = 0; i < 8; i++)
            {
                float a = from + (to - from) * i / 7f;
                ropes.Rope(OnCircle(a, r - 0.05f, wall), OnCircle(a, 0.92f, 4.02f), 0.03f);
            }
            ropes.Build("ls_ropes", rig, rope);
            frame.Build("ls_basket_frame", rig, wood);
            if (Brazier != null)
            {
                // A cross of iron over the mouth of the bag carries the brazier
                Shapes cross = new Shapes();
                foreach (float deg in new[] { 45f, 135f }) cross.Rope(OnCircle(deg, 0.92f, 4.03f), OnCircle(deg + 180f, 0.92f, 4.03f), 0.025f);
                cross.Build("ls_fire_cross", rig, Shapes.Iron(wood));
            }

            // Collision: a round floor of three plates and a ring of wall pieces.
            for (int i = 0; i < 3; i++)
                Solid(rig, layer, new Vector3(0f, -0.125f, 0f), i * 60f, new Vector3((r - 0.2f) * 1.73f, 0.25f, r - 0.2f));
            const int parts = 14;
            for (int i = 0; i < parts; i++)
            {
                float a = from + (to - from) * (i + 0.5f) / parts;
                Solid(rig, layer, OnCircle(a, r - 0.08f, wall * 0.5f), 90f - a, new Vector3(0.74f, wall, 0.12f));
            }
            BuildHold(craft, wood, hold);
            BuildLadder(rig, wood, rope, new Vector3(0f, -0.01f, -1.76f), 0f, 1.04f, new Vector3(0f, 0.1f, -1.15f));
        }

        /// <summary>
        /// Rope ladders down into the water. They use the game's own Ladder, so E puts the player on deck.
        /// The layer piece_nonsolid does not collide with ground or water. The reach is long, because the position
        /// of a swimming player is a metre and a half below the surface.
        /// </summary>
        /// <param name="top">The top point of the ladder.</param>
        /// <param name="yaw">The direction in towards the deck.</param>
        private static void BuildLadder(Transform rig, Material wood, Material rope, Vector3 top, float yaw, float length, Vector3 target)
        {
            GameObject root = new GameObject("ls_ladder");
            root.transform.SetParent(rig, false);
            root.transform.localPosition = top;
            root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.layer = LayerMask.NameToLayer("piece_nonsolid");

            Shapes ropes = new Shapes(), rungs = new Shapes();
            foreach (int sx in new[] { -1, 1 })
            {
                float x = sx * 0.24f;
                ropes.Rope(new Vector3(x, 0.03f, 0.3f), new Vector3(x, -0.01f, 0.02f), 0.022f); // lashed to the edge
                ropes.Rope(new Vector3(x, 0f, 0.02f), new Vector3(x, -length, 0f), 0.022f);
            }
            for (float y = 0.24f; y < length; y += 0.25f)
                rungs.Rope(new Vector3(-0.3f, -y, 0f), new Vector3(0.3f, -y, 0f), 0.028f);
            ropes.Build("ls_ladder_ropes", root.transform, rope);
            rungs.Build("ls_ladder_rungs", root.transform, wood);

            // The area is larger than the ladder, so it is easy to hit when you swim in waves.
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, -length * 0.5f, -0.1f);
            box.size = new Vector3(1.3f, length + 0.4f, 0.4f);

            GameObject seat = new GameObject("ls_ladder_top");
            seat.transform.SetParent(rig, false);
            seat.transform.localPosition = target;
            seat.transform.localRotation = root.transform.localRotation;
            Ladder ladder = root.AddComponent<Ladder>();
            ladder.m_targetPos = seat.transform;
            ladder.m_name = "$ls_ladder";
            ladder.m_useDistance = 5f;
        }

        /// <summary>A chest in the basket with the same room as the Karve's. The contents are saved in the balloon's own network object.</summary>
        private static void BuildHold(Aircraft craft, Material wood, Container source)
        {
            Vector3 size = new Vector3(1.0f, 0.5f, 0.5f);
            Shapes chest = new Shapes();
            chest.Box(Vector3.zero, size, Quaternion.identity);
            chest.Box(new Vector3(0f, 0.27f, 0f), new Vector3(1.08f, 0.08f, 0.58f), Quaternion.identity);
            chest.Box(new Vector3(-0.32f, 0f, 0f), new Vector3(0.09f, 0.52f, 0.54f), Quaternion.identity);
            chest.Box(new Vector3(0.32f, 0f, 0f), new Vector3(0.09f, 0.52f, 0.54f), Quaternion.identity);
            GameObject go = chest.Build("ls_hold", craft.m_rig, wood);
            go.transform.localPosition = new Vector3(0f, 0.26f, 1.2f);
            go.layer = source.gameObject.layer;
            go.AddComponent<BoxCollider>().size = new Vector3(1.08f, 0.62f, 0.58f);

            Container box = go.AddComponent<Container>();
            box.m_rootObjectOverride = craft.GetComponent<ZNetView>();
            box.m_name = "$ls_hold";
            box.m_width = source.m_width;
            box.m_height = source.m_height;
            box.m_bkg = source.m_bkg;
            box.m_openEffects = source.m_openEffects;
            box.m_closeEffects = source.m_closeEffects;
            box.m_destroyedLootPrefab = source.m_destroyedLootPrefab;
        }

        private static Vector3 OnCircle(float degrees, float radius, float y)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
        }

        private static void Solid(Transform rig, int layer, Vector3 pos, float yaw, Vector3 size)
        {
            GameObject go = new GameObject("ls_solid");
            go.transform.SetParent(rig, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.layer = layer;
            go.AddComponent<BoxCollider>().size = size;
        }

        private static void BuildAirship(Aircraft craft, Material wood, Material rope, bool heavy)
        {
            Transform rig = craft.m_rig;
            // The heavy ship: longer and thicker, in the ochre and dark red of the plains
            Material cloth = heavy ? Shapes.Cloth(wood, new Color(0.78f, 0.55f, 0.24f), new Color(0.36f, 0.12f, 0.09f), 11, true)
                : Shapes.Cloth(wood, new Color(0.80f, 0.73f, 0.58f), new Color(0.20f, 0.30f, 0.38f), 9, true);
            System.Func<float, Vector3> gunwale = heavy ? HeavyHull.Rail : (System.Func<float, Vector3>)Gunwale;
            float length = heavy ? HeavyLength : 7f, radius = heavy ? HeavyRadius : 2.6f, height = heavy ? HeavyHeight : 7.2f, middle = heavy ? HeavyMiddle : 0f;
            List<Vector2> profile = new List<Vector2>();
            for (int i = 0; i <= 20; i++)
            {
                float t = i / 10f - 1f;
                profile.Add(new Vector2(Mathf.Max(0.01f, radius * Mathf.Pow(1f - t * t, 0.6f)), t * length));
            }
            Vector3 centre = new Vector3(0f, height, middle);
            new Shapes().Lathe(profile.ToArray(), true, centre, 28, false).Build("ls_envelope", rig, cloth);

            // Tail fins
            Shapes fins = new Shapes();
            float tail = 1f - length;
            fins.Box(centre + new Vector3(0f, heavy ? 1.75f : 1.9f, tail), new Vector3(0.12f, 2.2f, 1.8f), Quaternion.identity);
            fins.Box(centre + new Vector3(0f, 0f, tail), new Vector3(radius * 2f + 0.2f, 0.12f, 1.8f), Quaternion.identity);
            fins.Build("ls_fins", rig, cloth);

            // Ropes from the actual rail to the underside of the cloth.
            Shapes gear = new Shapes();
            foreach (float z in heavy ? new[] { -6.8f, -5.9f, -3.9f, -2.3f, -0.6f, 0.8f, 2.25f, 3.6f } : new[] { -3.6f, -2.25f, -1.35f, 1.35f, 2.25f, 3.6f })
            {
                float d = z - middle, r = radius * Mathf.Pow(1f - d * d / (length * length), 0.6f) * 0.98f;
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 rail = gunwale(z);
                    gear.Rope(new Vector3(s * rail.x, rail.y - 0.06f, z), new Vector3(s * r * 0.62f, height - r * 0.785f, z), heavy ? 0.04f : 0.03f);
                }
            }
            gear.Build("ls_rigging", rig, rope);

            if (heavy) Fittings(rig, Shapes.Iron(wood, Shapes.Black), centre, length, radius);

            // A ladder on each side, between the two fires, or ahead of them on the heavy ship
            float step = heavy ? 1.3f : -0.75f;
            foreach (int s in new[] { -1, 1 })
                BuildLadder(rig, wood, rope, new Vector3(s * 1.5f, gunwale(step).y + 0.02f, step), s * -90f, 1.7f,
                    new Vector3(s * 0.4f, 0.1f, step - 0.02f));

            // The propellers sit on brackets bolted to the rail.
            const float px = 2.65f;
            float py = 3.1f + Raised;
            float pz = heavy ? HeavyEngine : -1.7f; // the shaft passes over the heads of the crew
            Shapes struts = new Shapes();
            foreach (int s in new[] { -1, 1 })
                foreach (float z in heavy ? new[] { pz - 0.45f, pz + 0.45f } : new[] { -2.25f, -1.35f })
                {
                    Vector3 rail = gunwale(z);
                    struts.Rope(new Vector3(s * (rail.x - 0.05f), rail.y - 0.05f, z), new Vector3(s * px, py, pz), 0.06f);
                    struts.Rope(new Vector3(s * (rail.x - 0.02f), rail.y - 0.45f, z), new Vector3(s * px, py, pz), 0.045f);
                }
            struts.Build("ls_struts", rig, wood);

            BuildTurbine(craft, wood, Shapes.Iron(wood, heavy ? Shapes.Black : Shapes.Wrought), px, py, pz, gunwale);
            craft.m_propellers = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                Shapes blades = new Shapes();
                blades.Box(Vector3.zero, new Vector3(0.22f, 0.22f, 0.4f), Quaternion.identity);
                int count = heavy ? 4 : 3;
                for (int b = 0; b < count; b++)
                {
                    Quaternion q = Quaternion.Euler(0f, 0f, b * 360f / count);
                    blades.Box(q * new Vector3(0f, 0.55f, 0f), new Vector3(0.24f, 0.95f, 0.05f), q * Quaternion.Euler(0f, 25f, 0f));
                }
                GameObject go = blades.Build("ls_propeller", rig, wood);
                go.transform.localPosition = new Vector3(i == 0 ? -px : px, py, pz - 0.2f);
                craft.m_propellers[i] = go.transform;
            }
        }

        // The heavy ship. The bag hangs over the middle of the long hull.
        public const float HeavyLength = 9f, HeavyRadius = 3f, HeavyHeight = 7.7f, HeavyMiddle = -1.6f, HeavyEngine = -5f;
        public static readonly Vector3[] HeavyFires = { new Vector3(0f, 0f, 0.15f), new Vector3(0f, 0f, HeavyEngine), new Vector3(0f, 0f, -2.95f) };

        /// <summary>Iron hoops around the waist and along the bag, so you can see that it is built to carry.</summary>
        private static void Fittings(Transform rig, Material iron, Vector3 centre, float length, float radius)
        {
            Shapes bands = new Shapes();
            foreach (float z in new[] { -0.45f, -2.3f, -4.0f })
            {
                Vector3 rail = HeavyHull.Rail(z);
                float keel = Keel(HeavyHull.Shrink(z));
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3[] rib = { new Vector3(s * (rail.x + 0.02f), rail.y + 0.02f, z), new Vector3(s * (rail.x * 0.98f), rail.y - 0.45f, z),
                        new Vector3(s * rail.x * 0.76f, keel + 0.3f, z), new Vector3(0f, keel - 0.03f, z) };
                    for (int i = 1; i < rib.Length; i++) bands.Rope(rib[i - 1], rib[i], 0.045f);
                }
            }
            foreach (float d in new[] { -3.6f, 0f, 3.6f })
            {
                float r = radius * Mathf.Pow(1f - d * d / (length * length), 0.6f) + 0.02f;
                for (int i = 0; i < 28; i++)
                {
                    float a = i * Mathf.PI / 14f, b = (i + 1) * Mathf.PI / 14f;
                    bands.Rope(centre + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, d), centre + new Vector3(Mathf.Cos(b) * r, Mathf.Sin(b) * r, d), 0.035f);
                }
            }
            bands.Build("ls_iron_bands", rig, iron);
        }

        /// <summary>
        /// Hot air from the engine fire rises through the funnel and turns the turbine wheel. A vertical shaft and two
        /// gears carry the power out to the propellers. The turbine follows the heat, the rest follows the gear.
        /// </summary>
        private static void BuildTurbine(Aircraft craft, Material wood, Material iron, float px, float py, float pz, System.Func<float, Vector3> gunwale)
        {
            Transform rig = craft.m_rig;
            Vector3 at = new Vector3(0f, 0f, pz);

            // A funnel above the fire. Its legs stand on the rail, so the deck is free to walk on.
            float up = Raised;
            Vector2[] cowl = { new Vector2(0.80f, 2.05f + up), new Vector2(0.78f, 2.12f + up), new Vector2(0.42f, 2.38f + up), new Vector2(0.38f, 2.51f + up) };
            Shapes stand = new Shapes().Lathe(cowl, false, at, 20, true);
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                {
                    Vector3 rail = gunwale(pz + sz * 0.75f);
                    stand.Rope(new Vector3(sx * (rail.x - 0.05f), rail.y - 0.05f, rail.z), at + new Vector3(sx * 0.55f, 2.1f + up, sz * 0.55f), 0.04f);
                }
            // The bracket that holds the shaft
            foreach (int sz in new[] { -1, 1 })
                stand.Rope(at + new Vector3(0f, 2.2f + up, sz * 0.6f), at + new Vector3(0f, py + 0.22f, sz * 0.6f), 0.035f);
            stand.Rope(at + new Vector3(0f, py + 0.2f, -0.62f), at + new Vector3(0f, py + 0.2f, 0.62f), 0.035f);
            foreach (int sx in new[] { -1, 1 })
                stand.Box(new Vector3(sx * (px - 0.02f), py, pz), new Vector3(0.24f, 0.28f, 0.28f), Quaternion.identity);
            stand.Build("ls_turbine_stand", rig, iron);

            // Turbine wheel: slanted blades, pushed around by the hot air
            Shapes rotor = new Shapes().Rope(new Vector3(0f, -0.35f, 0f), new Vector3(0f, 0.62f, 0f), 0.035f);
            rotor.Box(Vector3.zero, new Vector3(0.16f, 0.1f, 0.16f), Quaternion.identity);
            for (int i = 0; i < 8; i++)
            {
                Quaternion q = Quaternion.Euler(0f, i * 45f, 0f);
                rotor.Box(q * new Vector3(0f, 0f, 0.32f), new Vector3(0.22f, 0.02f, 0.46f), q * Quaternion.Euler(0f, 0f, 35f));
            }
            craft.m_turbine = Part(rotor, "ls_turbine", rig, iron, at + new Vector3(0f, 2.62f + up, 0f));

            // A horizontal gear on the vertical shaft, meshing with a vertical one on the drive shaft
            Shapes crown = new Shapes();
            Cog(crown, 0.27f, false);
            craft.m_crown = Part(crown, "ls_crown", rig, wood, at + new Vector3(0f, py - 0.27f, 0f));

            Shapes shaft = new Shapes().Rope(new Vector3(-px, 0f, 0f), new Vector3(px, 0f, 0f), 0.05f);
            Cog(shaft, 0.25f, true);
            craft.m_shaft = Part(shaft, "ls_shaft", rig, wood, at + new Vector3(0f, py, 0f));
        }

        private static Transform Part(Shapes shape, string name, Transform rig, Material mat, Vector3 pos)
        {
            Transform t = shape.Build(name, rig, mat).transform;
            t.localPosition = pos;
            return t;
        }

        /// <summary>A wooden gear. The vertical one turns about x and sits a little way out on the shaft.</summary>
        private static void Cog(Shapes s, float radius, bool upright)
        {
            Vector3 hub = upright ? new Vector3(0.25f, 0f, 0f) : Vector3.zero;
            for (int i = 0; i < 12; i++)
            {
                Quaternion q = upright ? Quaternion.Euler(i * 30f, 0f, 0f) : Quaternion.Euler(0f, i * 30f, 0f);
                // Twelve overlapping spokes make a round disc, and the end of each one is a tooth.
                if (i < 6) s.Box(hub, upright ? new Vector3(0.06f, radius * 0.5f, radius * 1.7f) : new Vector3(radius * 0.5f, 0.06f, radius * 1.7f), q);
                s.Box(hub + q * new Vector3(0f, 0f, radius * 0.92f), new Vector3(0.05f, 0.05f, radius * 0.24f), q);
            }
        }

        /// <summary>Borrows flames, light, sound and heat from the game's own fire and removes the rest.</summary>
        public static GameObject CampFire(Transform parent, GameObject firePit, float scale, out GameObject burning, out GameObject low, out GameObject high, bool burns = false)
        {
            // the prefab lies in an inactive container, so the copy does not wake up before we have cleaned it.
            GameObject copy = Object.Instantiate(firePit, parent, false);
            copy.name = "ls_fire_visual";
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one * scale;
            Fireplace source = copy.GetComponent<Fireplace>();
            burning = source.m_enabledObject;
            low = source.m_enabledObjectLow;
            high = source.m_enabledObjectHigh;
            // A craft is not a base, so the fire's base area of 25 m must go (it controls raids and spawns).
            foreach (EffectArea area in copy.GetComponentsInChildren<EffectArea>(true))
                if (area.gameObject.name == "PlayerBase") Object.DestroyImmediate(area.gameObject);
            if (source.m_playerBaseObject != null) Object.DestroyImmediate(source.m_playerBaseObject);
            for (int pass = 0; pass < 3; pass++)
                foreach (MonoBehaviour b in copy.GetComponentsInChildren<MonoBehaviour>(true))
                    if (b != null && !KeepScripts.Contains(b.GetType().Name) && !(burns && b is Aoe)) Object.DestroyImmediate(b);
            // The game's own zone that burns whoever walks into the flames. It must never eat the city.
            foreach (Aoe zone in copy.GetComponentsInChildren<Aoe>(true)) { zone.m_hitProps = false; zone.m_hitParent = false; }
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) Object.DestroyImmediate(c);
            if (firePit == Brazier) Warm(copy);
            // Stones and wood must not flicker either when the fire flies
            foreach (MeshRenderer r in copy.GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial != null) r.sharedMaterial = Shapes.Steady(new Material(r.sharedMaterial));
            return copy;
        }

        /// <summary>The underside of the Karve's keel, measured in the same place.</summary>
        public static float Keel(float z)
        {
            float d = Mathf.Abs(z);
            if (d < 2.25f) return -0.51f + 0.02f * d / 2.25f;
            return d < 3.15f ? -0.49f + 0.07f * (d - 2.25f) / 0.9f : -0.42f + 0.14f * (d - 3.15f) / 0.45f;
        }

        /// <summary>The Karve's rail, measured on the game's own model: x = half width, y = height.</summary>
        public static Vector3 Gunwale(float z)
        {
            float[] at = { 0f, 1.35f, 2.25f, 3.15f, 3.6f, 4.05f };
            float[] half = { 1.38f, 1.28f, 1.05f, 0.75f, 0.58f, 0.40f };
            float[] top = { 0.72f, 0.75f, 0.85f, 0.95f, 1.07f, 1.20f };
            float d = Mathf.Abs(z);
            int i = 0;
            while (i < at.Length - 2 && d > at[i + 1]) i++;
            float t = Mathf.Clamp01((d - at[i]) / (at[i + 1] - at[i]));
            return new Vector3(half[i] + (half[i + 1] - half[i]) * t, top[i] + (top[i + 1] - top[i]) * t, z);
        }

        /// <summary>The height of the plinth. The fire stands on top of it.</summary>
        public const float Plinth = 0.35f;

        private static AircraftFire BuildFire(Transform parent, GameObject firePit, int slot, Material stone)
        {
            GameObject root = new GameObject(slot == 1 ? "ls_fire_engine" : "ls_fire_lift");
            root.transform.SetParent(parent, false);
            root.layer = LayerMask.NameToLayer("piece_nonsolid");
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, (0.6f - Plinth) * 0.5f, 0f);
            box.size = new Vector3(1.1f, 0.6f + Plinth, 1.1f);
            Vector2[] wall = { new Vector2(0.62f, -Plinth - 0.03f), new Vector2(0.58f, -0.03f), new Vector2(0.54f, 0f), new Vector2(0.01f, 0f) };
            new Shapes().Lathe(wall, false, Vector3.zero, 20, false).Build("ls_plinth", root.transform, stone);
            AircraftFire fire = root.AddComponent<AircraftFire>();
            fire.m_slot = slot;

            OwnBody(CampFire(root.transform, firePit, 0.6f, out fire.m_burning, out fire.m_low, out fire.m_high));
            return fire;
        }

        /// <summary>The hanging brazier of the game. Set before anything is built.</summary>
        public static GameObject Brazier;

        /// <summary>
        /// The hanging brazier has an orange flame that streams away behind a craft, but a blue one down in the bowl.
        /// Here the one in the bowl gets the colours of the other, so all of it looks like an ordinary fire.
        /// </summary>
        private static void Warm(GameObject copy)
        {
            ParticleSystem[] all = copy.GetComponentsInChildren<ParticleSystem>(true);
            foreach (ParticleSystem p in all)
            {
                // The fire of the game is made for a lamp. One that lifts a ship is bigger: more flames, larger and a little higher.
                if (!p.name.StartsWith("flames") && p.name != "low_flames") continue;
                ParticleSystem.MainModule main = p.main;
                main.startSizeMultiplier *= p.name == "low_flames" ? 1.4f : 1.6f;
                main.startLifetimeMultiplier *= 1.2f;
                main.maxParticles *= 3;
                ParticleSystem.EmissionModule emission = p.emission;
                emission.rateOverTimeMultiplier *= 1.8f;
            }
            foreach (ParticleSystem bowl in all)
            {
                if (bowl.name != "low_flames" || !bowl.customData.enabled) continue;
                foreach (ParticleSystem flame in all)
                {
                    if (!flame.name.StartsWith("flames") || flame.transform.parent != bowl.transform.parent || !flame.customData.enabled) continue;
                    ParticleSystem.CustomDataModule to = bowl.customData, from = flame.customData;
                    foreach (ParticleSystemCustomData slot in new[] { ParticleSystemCustomData.Custom1, ParticleSystemCustomData.Custom2 })
                        if (to.GetMode(slot) == ParticleSystemCustomDataMode.Color && from.GetMode(slot) == ParticleSystemCustomDataMode.Color)
                            to.SetColor(slot, from.GetColor(slot));
                }
            }
        }

        /// <summary>With a hanging fire the whole engine sits a metre higher, so you can walk under it.</summary>
        private static float Raised { get { return Brazier != null ? 1f : 0f; } }

        /// <summary>
        /// The fires hang in braziers. The lift fires hang from the bag above the heads of the crew, so the deck is free,
        /// and the engine's hangs under its funnel, with the chain going up inside.
        /// </summary>
        private static AircraftFire HangFire(Transform parent, int slot, float to, Material hull, Color metal)
        {
            bool engine = slot == 1;
            float scale = engine ? 0.75f : 0.9f, bowl = 1.95f; // the bottom of the bowl above the deck
            GameObject root = new GameObject(engine ? "ls_fire_engine" : "ls_fire_lift");
            root.transform.SetParent(parent, false);
            root.layer = LayerMask.NameToLayer("piece_nonsolid");
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, bowl - Plinth + 0.25f, 0f);
            box.size = new Vector3(1.05f, 0.75f, 1.05f);
            AircraftFire fire = root.AddComponent<AircraftFire>();
            fire.m_slot = slot;
            GameObject copy = CampFire(root.transform, Brazier, scale, out fire.m_burning, out fire.m_low, out fire.m_high);
            copy.transform.localPosition = new Vector3(0f, bowl - Plinth, 0f);
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true)) r.gameObject.layer = root.layer;
            Material forged = Forge(copy, metal);
            if (!engine)
            {
                // More chain, up to the bag
                Shapes chain = new Shapes();
                float from = bowl - Plinth + 1.95f * scale;
                to -= Plinth;
                int links = Mathf.CeilToInt((to - from) / 0.1f);
                for (int i = 0; i < links; i++)
                {
                    Quaternion turn = Quaternion.Euler(0f, i % 2 * 90f, 0f);
                    float y = from + (i + 0.5f) * 0.1f;
                    foreach (int s in new[] { -1, 1 })
                    {
                        chain.Box(new Vector3(0f, y, 0f) + turn * new Vector3(s * 0.026f, 0f, 0f), new Vector3(0.018f, 0.13f, 0.018f), turn);
                        chain.Box(new Vector3(0f, y + s * 0.058f, 0f), new Vector3(0.06f, 0.018f, 0.018f), turn);
                    }
                }
                if (forged != null) chain.Patch(PlainStrip).Build("ls_fire_chain", root.transform, forged);
                else chain.Build("ls_fire_chain", root.transform, Shapes.Iron(hull, metal.a > 0f ? metal : Shapes.Wrought));
            }
            OwnBody(copy);
            return fire;
        }

        // Bowl and chains share one small picture, where the links are cut out. This strip of it is plain bronze from top to bottom.
        private static readonly Rect PlainStrip = new Rect(0.935f, 0.3f, 0.045f, 0.6f);
        private static readonly Color Bronze = new Color(0.74f, 0.57f, 0.39f);

        /// <summary>
        /// Bowl and chains in the metal the craft is built with. The game's own are bronze, and stay so when there is no metal in the craft.
        /// Returns the material, so the extra chain above can be the very same.
        /// </summary>
        private static Material Forge(GameObject copy, Color metal)
        {
            Material made = null;
            foreach (MeshRenderer r in copy.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material m = r.sharedMaterial;
                if (m == null || !m.HasProperty("_Color") || m.mainTexture == null || !m.mainTexture.name.StartsWith("Brazier")) continue;
                if (made == null)
                {
                    made = m; // CampFire has already made a copy of the game's
                    if (metal.a > 0f)
                    {
                        // A little lighter than the plates, or the thin links are lost against the cloth
                        Color c = new Color(metal.r * 1.25f / Bronze.r, metal.g * 1.25f / Bronze.g, metal.b * 1.25f / Bronze.b, 1f);
                        made.SetColor("_Color", c);
                        if (made.HasProperty("_MetalColor")) made.SetColor("_MetalColor", c);
                    }
                }
                r.sharedMaterial = made;
            }
            return made;
        }

        private static void OwnBody(GameObject copy)
        {
            // The heat area gets its own physics body. Otherwise Ship counts everyone near the fire as passengers,
            // and they stay on the list when the fire goes out.
            foreach (EffectArea area in copy.GetComponentsInChildren<EffectArea>(true))
            {
                Rigidbody own = area.gameObject.AddComponent<Rigidbody>();
                own.isKinematic = true;
                own.useGravity = false;
            }
        }

        private static void Hide(GameObject go)
        {
            if (go == null) return;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }

        public static Material HullMaterial(GameObject prefab)
        {
            Material first = null;
            foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.sharedMaterial == null) continue;
                if (first == null) first = r.sharedMaterial;
                if (r.sharedMaterial.shader.name == "Custom/Piece") return r.sharedMaterial;
            }
            return first;
        }

        private static int HullLayer(GameObject prefab)
        {
            Ship ship = prefab.GetComponent<Ship>();
            foreach (Collider c in prefab.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger && c.enabled && c != ship.m_floatCollider) return c.gameObject.layer;
            return prefab.layer;
        }
    }
}
