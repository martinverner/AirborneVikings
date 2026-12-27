// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>Bygger de to fartøjer om fra spillets tømmerflåde og karve.</summary>
    public static class PrefabBuilder
    {
        // Det eneste, der må blive tilbage på det lånte bål: lys, lyd, varme.
        private static readonly HashSet<string> KeepScripts =
            new HashSet<string> { "EffectArea", "LightFlicker", "LightLod", "ZSFX" };

        public static void Build(GameObject prefab, GameObject firePit, Container hold, bool airship)
        {
            Ship ship = prefab.GetComponent<Ship>();
            Material hull = HullMaterial(prefab);
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull), stone = Shapes.Stone(hull);

            // Mast og sejl gøres usynlige, men bliver liggende: Ship-koden bruger dem stadig.
            Hide(ship.m_mastObject);
            Hide(ship.m_sailObject);
            // Mastens "hold fast"-felt og de løse mastereb ligger uden for selve masten.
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
                // Tømmerflåden skjules helt. Dens flader slås fra, når kurven er sat i dækhøjde.
                foreach (MeshRenderer r in prefab.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
                foreach (SkinnedMeshRenderer r in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.enabled = false;
                foreach (Collider c in prefab.GetComponentsInChildren<Collider>(true))
                    if (!c.isTrigger && c.enabled && c != ship.m_floatCollider) oldHull.Add(c);
            }

            Aircraft craft = prefab.AddComponent<Aircraft>();
            craft.m_airship = airship;
            craft.m_oldHull = oldHull.ToArray();
            craft.m_rig = new GameObject("ls_rig").transform;
            craft.m_rig.SetParent(prefab.transform, false);

            if (airship) BuildAirship(craft, wood, rope);
            else BuildBalloon(craft, wood, rope, layer, hold);

            craft.m_fires = new AircraftFire[airship ? 2 : 1];
            for (int i = 0; i < craft.m_fires.Length; i++) craft.m_fires[i] = BuildFire(prefab.transform, firePit, i, stone);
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

            // Rund flettet kurv med åbning agter (270 grader = bagud).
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

            // Kollision: rundt gulv af tre plader og en kreds af vægstykker.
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
        /// Rebstige ned i vandet. Bruger spillets egen Ladder, så E sætter spilleren op på dækket.
        /// Laget piece_nonsolid støder ikke på jord eller vand. Rækkevidden er stor, fordi en svømmende
        /// spillers position ligger halvanden meter under vandoverfladen.
        /// </summary>
        /// <param name="top">Stigens øverste punkt.</param>
        /// <param name="yaw">Retningen ind mod dækket.</param>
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
                ropes.Rope(new Vector3(x, 0.03f, 0.3f), new Vector3(x, -0.01f, 0.02f), 0.022f); // surret til kanten
                ropes.Rope(new Vector3(x, 0f, 0.02f), new Vector3(x, -length, 0f), 0.022f);
            }
            for (float y = 0.24f; y < length; y += 0.25f)
                rungs.Rope(new Vector3(-0.3f, -y, 0f), new Vector3(0.3f, -y, 0f), 0.028f);
            ropes.Build("ls_ladder_ropes", root.transform, rope);
            rungs.Build("ls_ladder_rungs", root.transform, wood);

            // Feltet er større end stigen, så det er let at ramme, når man svømmer i bølger.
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

        /// <summary>Kiste i kurven med samme rum som karvens. Indholdet gemmes i ballonens eget netværksobjekt.</summary>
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

        private static void BuildAirship(Aircraft craft, Material wood, Material rope)
        {
            Transform rig = craft.m_rig;
            Material cloth = Shapes.Cloth(wood, new Color(0.80f, 0.73f, 0.58f), new Color(0.20f, 0.30f, 0.38f), 9, true);
            const float length = 7f, radius = 2.6f, height = 7.2f;
            List<Vector2> profile = new List<Vector2>();
            for (int i = 0; i <= 20; i++)
            {
                float t = i / 10f - 1f;
                profile.Add(new Vector2(Mathf.Max(0.01f, radius * Mathf.Pow(1f - t * t, 0.6f)), t * length));
            }
            Vector3 centre = new Vector3(0f, height, 0f);
            new Shapes().Lathe(profile.ToArray(), true, centre, 28, false).Build("ls_envelope", rig, cloth);

            // Halefinner
            Shapes fins = new Shapes();
            fins.Box(centre + new Vector3(0f, 1.9f, -6f), new Vector3(0.12f, 2.2f, 1.8f), Quaternion.identity);
            fins.Box(centre + new Vector3(0f, 0f, -6f), new Vector3(5.4f, 0.12f, 1.8f), Quaternion.identity);
            fins.Build("ls_fins", rig, cloth);

            // Reb fra den rigtige ræling til dugens underside.
            Shapes gear = new Shapes();
            foreach (float z in new[] { -3.6f, -2.25f, -1.35f, 1.35f, 2.25f, 3.6f })
            {
                float r = radius * Mathf.Pow(1f - z * z / (length * length), 0.6f) * 0.98f;
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 rail = Gunwale(z);
                    gear.Rope(new Vector3(s * rail.x, rail.y - 0.06f, z), centre + new Vector3(s * r * 0.62f, -r * 0.785f, z), 0.03f);
                }
            }
            gear.Build("ls_rigging", rig, rope);

            // En stige i hver side, mellem de to bål
            foreach (int s in new[] { -1, 1 })
                BuildLadder(rig, wood, rope, new Vector3(s * 1.5f, Gunwale(-0.75f).y + 0.02f, -0.75f), s * -90f, 1.7f,
                    new Vector3(s * 0.4f, 0.1f, -0.77f));

            // Propellerne sidder på bukke, der er boltet på rælingen.
            const float px = 2.65f, py = 3.1f, pz = -1.7f; // akslen går over hovedet på besætningen
            Shapes struts = new Shapes();
            foreach (int s in new[] { -1, 1 })
                foreach (float z in new[] { -2.25f, -1.35f })
                {
                    Vector3 rail = Gunwale(z);
                    struts.Rope(new Vector3(s * (rail.x - 0.05f), rail.y - 0.05f, z), new Vector3(s * px, py, pz), 0.06f);
                    struts.Rope(new Vector3(s * (rail.x - 0.02f), rail.y - 0.45f, z), new Vector3(s * px, py, pz), 0.045f);
                }
            struts.Build("ls_struts", rig, wood);

            BuildTurbine(craft, wood, Shapes.Iron(wood), px, py, pz);
            craft.m_propellers = new Transform[2];
            for (int i = 0; i < 2; i++)
            {
                Shapes blades = new Shapes();
                blades.Box(Vector3.zero, new Vector3(0.22f, 0.22f, 0.4f), Quaternion.identity);
                for (int b = 0; b < 3; b++)
                {
                    Quaternion q = Quaternion.Euler(0f, 0f, b * 120f);
                    blades.Box(q * new Vector3(0f, 0.55f, 0f), new Vector3(0.24f, 0.95f, 0.05f), q * Quaternion.Euler(0f, 25f, 0f));
                }
                GameObject go = blades.Build("ls_propeller", rig, wood);
                go.transform.localPosition = new Vector3(i == 0 ? -px : px, py, pz - 0.2f);
                craft.m_propellers[i] = go.transform;
            }
        }

        /// <summary>
        /// Varm luft fra motorbålet stiger gennem tragten og drejer vingehjulet. En lodret aksel og to
        /// tandhjul fører kraften ud til propellerne. Vingehjulet følger varmen, resten følger gearet.
        /// </summary>
        private static void BuildTurbine(Aircraft craft, Material wood, Material iron, float px, float py, float pz)
        {
            Transform rig = craft.m_rig;
            Vector3 at = new Vector3(0f, 0f, pz);

            // Tragt i mandshøjde over ilden. Benene står på rælingen, så dækket er frit at gå på.
            Vector2[] cowl = { new Vector2(0.80f, 2.05f), new Vector2(0.78f, 2.12f), new Vector2(0.42f, 2.38f), new Vector2(0.38f, 2.51f) };
            Shapes stand = new Shapes().Lathe(cowl, false, at, 20, true);
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 })
                {
                    Vector3 rail = Gunwale(pz + sz * 0.75f);
                    stand.Rope(new Vector3(sx * (rail.x - 0.05f), rail.y - 0.05f, rail.z), at + new Vector3(sx * 0.55f, 2.1f, sz * 0.55f), 0.04f);
                }
            // Lejebuk, der holder akslen
            foreach (int sz in new[] { -1, 1 })
                stand.Rope(at + new Vector3(0f, 2.2f, sz * 0.6f), at + new Vector3(0f, py + 0.22f, sz * 0.6f), 0.035f);
            stand.Rope(at + new Vector3(0f, py + 0.2f, -0.62f), at + new Vector3(0f, py + 0.2f, 0.62f), 0.035f);
            foreach (int sx in new[] { -1, 1 })
                stand.Box(new Vector3(sx * (px - 0.02f), py, pz), new Vector3(0.24f, 0.28f, 0.28f), Quaternion.identity);
            stand.Build("ls_turbine_stand", rig, iron);

            // Vingehjul: skråtstillede vinger, som den varme luft skubber rundt
            Shapes rotor = new Shapes().Rope(new Vector3(0f, -0.35f, 0f), new Vector3(0f, 0.62f, 0f), 0.035f);
            rotor.Box(Vector3.zero, new Vector3(0.16f, 0.1f, 0.16f), Quaternion.identity);
            for (int i = 0; i < 8; i++)
            {
                Quaternion q = Quaternion.Euler(0f, i * 45f, 0f);
                rotor.Box(q * new Vector3(0f, 0f, 0.32f), new Vector3(0.22f, 0.02f, 0.46f), q * Quaternion.Euler(0f, 0f, 35f));
            }
            craft.m_turbine = Part(rotor, "ls_turbine", rig, iron, at + new Vector3(0f, 2.62f, 0f));

            // Vandret tandhjul på den lodrette aksel, i indgreb med et lodret på drivakslen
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

        /// <summary>Tandhjul i træ. Det lodrette drejer om x og sidder lidt ude på akslen.</summary>
        private static void Cog(Shapes s, float radius, bool upright)
        {
            Vector3 hub = upright ? new Vector3(0.25f, 0f, 0f) : Vector3.zero;
            for (int i = 0; i < 12; i++)
            {
                Quaternion q = upright ? Quaternion.Euler(i * 30f, 0f, 0f) : Quaternion.Euler(0f, i * 30f, 0f);
                // Tolv overlappende egere giver en rund skive, og enden af hver er en tand.
                if (i < 6) s.Box(hub, upright ? new Vector3(0.06f, radius * 0.5f, radius * 1.7f) : new Vector3(radius * 0.5f, 0.06f, radius * 1.7f), q);
                s.Box(hub + q * new Vector3(0f, 0f, radius * 0.92f), new Vector3(0.05f, 0.05f, radius * 0.24f), q);
            }
        }

        /// <summary>Låner flammer, lys, lyd og varme fra spillets eget bål og fjerner resten.</summary>
        public static GameObject CampFire(Transform parent, GameObject firePit, float scale, out GameObject burning, out GameObject low, out GameObject high)
        {
            // prefab ligger i en inaktiv beholder, så kopien vågner ikke, før vi har ryddet den.
            GameObject copy = Object.Instantiate(firePit, parent, false);
            copy.name = "ls_fire_visual";
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            copy.transform.localScale = Vector3.one * scale;
            Fireplace source = copy.GetComponent<Fireplace>();
            burning = source.m_enabledObject;
            low = source.m_enabledObjectLow;
            high = source.m_enabledObjectHigh;
            // Et fartøj er ikke en base, så bålets basezone på 25 m skal væk (den styrer angreb og spawns).
            if (source.m_playerBaseObject != null) Object.DestroyImmediate(source.m_playerBaseObject);
            for (int pass = 0; pass < 3; pass++)
                foreach (MonoBehaviour b in copy.GetComponentsInChildren<MonoBehaviour>(true))
                    if (b != null && !KeepScripts.Contains(b.GetType().Name)) Object.DestroyImmediate(b);
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) Object.DestroyImmediate(c);
            // Sten og brænde skal heller ikke flimre, når bålet flyver
            foreach (MeshRenderer r in copy.GetComponentsInChildren<MeshRenderer>(true))
                if (r.sharedMaterial != null) r.sharedMaterial = Shapes.Steady(new Material(r.sharedMaterial));
            return copy;
        }

        /// <summary>Undersiden af karvens køl, målt samme sted.</summary>
        public static float Keel(float z)
        {
            float d = Mathf.Abs(z);
            if (d < 2.25f) return -0.51f + 0.02f * d / 2.25f;
            return d < 3.15f ? -0.49f + 0.07f * (d - 2.25f) / 0.9f : -0.42f + 0.14f * (d - 3.15f) / 0.45f;
        }

        /// <summary>Karvens ræling målt på spillets egen model: x = halv bredde, y = højde.</summary>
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

        /// <summary>Soklens højde. Bålet står oven på den.</summary>
        public const float Plinth = 0.35f;

        private static AircraftFire BuildFire(Transform parent, GameObject firePit, int slot, Material stone)
        {
            GameObject root = new GameObject(slot == 0 ? "ls_fire_lift" : "ls_fire_engine");
            root.transform.SetParent(parent, false);
            root.layer = LayerMask.NameToLayer("piece_nonsolid");
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, (0.6f - Plinth) * 0.5f, 0f);
            box.size = new Vector3(1.1f, 0.6f + Plinth, 1.1f);
            Vector2[] wall = { new Vector2(0.62f, -Plinth - 0.03f), new Vector2(0.58f, -0.03f), new Vector2(0.54f, 0f), new Vector2(0.01f, 0f) };
            new Shapes().Lathe(wall, false, Vector3.zero, 20, false).Build("ls_plinth", root.transform, stone);
            AircraftFire fire = root.AddComponent<AircraftFire>();
            fire.m_slot = slot;

            GameObject copy = CampFire(root.transform, firePit, 0.6f, out fire.m_burning, out fire.m_low, out fire.m_high);
            // Varmezonen får sin egen fysikkrop. Ellers tæller Ship alle ved bålet som passagerer,
            // og de bliver hængende på listen, når bålet går ud.
            foreach (EffectArea area in copy.GetComponentsInChildren<EffectArea>(true))
            {
                Rigidbody own = area.gameObject.AddComponent<Rigidbody>();
                own.isKinematic = true;
                own.useGravity = false;
            }
            return fire;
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
