// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Where the wrecks lie. The seed of the world decides, so every machine agrees without sending anything,
    /// and worlds that have already been explored get wrecks too.
    /// </summary>
    public static class WreckMap
    {
        private const float WorldRadius = 9800f, StartRadius = 350f;

        /// <summary>One number per square and use. The same everywhere, unlike the hash codes of the system.</summary>
        public static uint Mix(int seed, int x, int z, int n)
        {
            unchecked
            {
                uint h = (uint)seed * 2654435761u ^ (uint)x * 2246822519u ^ (uint)z * 3266489917u ^ (uint)n * 668265263u;
                h ^= h >> 15; h *= 2246822519u;
                h ^= h >> 13; h *= 3266489917u;
                return h ^ h >> 16;
            }
        }

        private static float Part(int seed, int x, int z, int n) { return Mix(seed, x, z, n) / 4294967296f; }

        /// <summary>The place in one square, or false when it has no fit land.</summary>
        public static bool Site(int seed, float square, int x, int z, System.Func<float, float, float> height, System.Func<float, float, bool> land, out Vector3 at)
        {
            at = Vector3.zero;
            if (Part(seed, x, z, 0) > 0.8f) return false; // a few squares are empty, so they do not lie in rows
            for (int i = 1; i <= 10; i++)
            {
                float px = (x + 0.15f + 0.7f * Part(seed, x, z, i * 2)) * square, pz = (z + 0.15f + 0.7f * Part(seed, x, z, i * 2 + 1)) * square, r = Mathf.Sqrt(px * px + pz * pz);
                if (r > WorldRadius || r < StartRadius || !land(px, pz)) continue;
                float y = height(px, pz);
                if (y < 32f) continue;
                float steep = 0f;
                foreach (int s in new[] { -1, 1 })
                    steep = Mathf.Max(steep, Mathf.Max(Mathf.Abs(height(px + s * 7f, pz) - y), Mathf.Abs(height(px, pz + s * 7f) - y)));
                if (steep > 2.5f) continue;
                at = new Vector3(px, y, pz);
                return true;
            }
            return false;
        }

        private static float High(float x, float z) { return WorldGenerator.instance.GetHeight(x, z); }

        private static bool Land(float x, float z)
        {
            Heightmap.Biome b = WorldGenerator.instance.GetBiome(new Vector3(x, 0f, z));
            return b != Heightmap.Biome.Ocean && b != Heightmap.Biome.AshLands && b != Heightmap.Biome.DeepNorth && b != Heightmap.Biome.None;
        }

        public static float Square { get { return Settings.WreckDistance.Value; } }

        private static readonly Dictionary<long, Vector3> s_raw = new Dictionary<long, Vector3>();
        private static int s_seed;
        private static float s_square;

        /// <summary>Every place there could be a wreck. Until 0.25.1 all of them were used.</summary>
        public static bool Raw(int x, int z, out Vector3 at)
        {
            int seed = WorldGenerator.instance.GetSeed();
            if (seed != s_seed || Square != s_square) { s_raw.Clear(); s_seed = seed; s_square = Square; }
            long key = ((long)x << 32) ^ (uint)z;
            if (!s_raw.TryGetValue(key, out at))
            {
                if (!Site(seed, Square, x, z, High, Land, out at)) at = Vector3.zero;
                s_raw[key] = at;
            }
            return at != Vector3.zero;
        }

        public delegate bool Places(int x, int z, out Vector3 at);

        /// <summary>
        /// Of places that lie too close together only the one with the highest number stays. Nothing moves that way,
        /// so a wreck somebody has already found or marked is still where it was.
        /// </summary>
        public static bool Keeps(int seed, float square, float gap, int x, int z, Places raw, out Vector3 at)
        {
            if (!raw(x, z, out at)) return false;
            uint mine = Mix(seed, x, z, 77);
            int reach = Mathf.CeilToInt(gap / square);
            Vector3 other;
            for (int i = -reach; i <= reach; i++)
                for (int k = -reach; k <= reach; k++)
                    if ((i != 0 || k != 0) && Mix(seed, x + i, z + k, 77) > mine && raw(x + i, z + k, out other) && Flat(other - at) < gap * gap) return false;
            return true;
        }

        public static bool Site(int x, int z, out Vector3 at)
        {
            return Keeps(WorldGenerator.instance.GetSeed(), Square, Settings.WreckGap.Value, x, z, Raw, out at);
        }

        /// <summary>The nearest wrecks first, out to the edge of the world.</summary>
        public static List<Vector3> Nearest(Vector3 from, int rings)
        {
            List<Vector3> list = new List<Vector3>();
            int cx = Mathf.FloorToInt(from.x / Square), cz = Mathf.FloorToInt(from.z / Square);
            Vector3 at;
            for (int x = -rings; x <= rings; x++)
                for (int z = -rings; z <= rings; z++)
                    if (Site(cx + x, cz + z, out at)) list.Add(at);
            list.Sort((a, b) => Flat(a - from).CompareTo(Flat(b - from)));
            return list;
        }

        public static float Flat(Vector3 v) { return v.x * v.x + v.z * v.z; }

        /// <summary>The ruins of cradles lie further apart, in a pattern of their own, and never right on top of a wreck.</summary>
        public static float RuinSquare { get { return Square * 1.6f; } }

        public static bool Ruin(int x, int z, out Vector3 at)
        {
            if (!Site(WorldGenerator.instance.GetSeed() ^ 0x3C5A7, RuinSquare, x, z, High, Land, out at)) return false;
            Vector3 wreck;
            int cx = Mathf.FloorToInt(at.x / Square), cz = Mathf.FloorToInt(at.z / Square);
            return !Raw(cx, cz, out wreck) || Flat(wreck - at) > 120f * 120f;
        }

        /// <summary>How many parts can be saved from a wreck. The dangerous lands pay better.</summary>
        public static int Parts(Heightmap.Biome biome)
        {
            switch (biome)
            {
                case Heightmap.Biome.Meadows:
                case Heightmap.Biome.BlackForest: return 1;
                case Heightmap.Biome.Mistlands: return 3;
                default: return 2;
            }
        }
    }

    /// <summary>
    /// Sets up the wrecks as players come near. A key in the world remembers which ones have been placed,
    /// so one that has been cleared away never comes back.
    /// </summary>
    public class WreckSpawner : MonoBehaviour
    {
        private const float Reach = 110f;
        private readonly HashSet<string> m_done = new HashSet<string>();
        private readonly List<Piece> m_pieces = new List<Piece>();
        private float m_timer, m_quiet;
        private ZoneSystem m_world;

        private void Update()
        {
            m_timer += Time.deltaTime;
            if (m_timer < 3f) return;
            m_timer = 0f;
            Player me = Player.m_localPlayer;
            if (me == null || ZoneSystem.instance == null || ZNetScene.instance == null || WorldGenerator.instance == null) { m_quiet = 0f; return; }
            if (m_world != ZoneSystem.instance) { m_world = ZoneSystem.instance; m_done.Clear(); m_quiet = 0f; }
            m_quiet += 3f; // the keys of the world arrive a little after the player
            if (m_quiet < 12f || !Settings.Wrecks.Value || me.IsTeleporting()) return;

            Look(me, WreckMap.Square, "ls_wreck_", false);
            Look(me, WreckMap.RuinSquare, "ls_ruin_", true);
        }

        private void Look(Player me, float square, string name, bool ruin)
        {
            Vector3 p = me.transform.position;
            int cx = Mathf.FloorToInt(p.x / square), cz = Mathf.FloorToInt(p.z / square);
            for (int x = cx - 1; x <= cx + 1; x++)
                for (int z = cz - 1; z <= cz + 1; z++)
                {
                    string key = name + x + "_" + z;
                    Vector3 at;
                    if (m_done.Contains(key) || !(ruin ? WreckMap.Ruin(x, z, out at) : WreckMap.Raw(x, z, out at)) || WreckMap.Flat(at - p) > Reach * Reach) continue;
                    Vector3 kept;
                    if (!ruin && !WreckMap.Site(x, z, out kept) && !WreckLog.Known(at)) continue; // thinned out, unless a logbook has already promised it
                    if (ZoneSystem.instance.GetGlobalKey(key)) { m_done.Add(key); continue; }
                    if (!ZoneSystem.instance.IsZoneLoaded(at) || !ZNetScene.instance.IsAreaReady(at) || !Mine(me, at)) continue;
                    if (!Room(ref at)) continue; // somebody lives there. Try again another time
                    m_done.Add(key);
                    ZoneSystem.instance.SetGlobalKey(key);
                    Quaternion turn = Quaternion.Euler(0f, WreckMap.Mix(7, x, z, 99) % 360u, 0f);
                    Instantiate(ZNetScene.instance.GetPrefab(ruin ? Wreckage.Ruin : Wreckage.Prefab), at, turn);
                    Plugin.Log.LogInfo((ruin ? "The ruin of a cradle at " : "An airship wreck at ") + at.x.ToString("0") + ", " + at.z.ToString("0"));
                }
        }

        /// <summary>With several players close by, only one of their machines may place it.</summary>
        private static bool Mine(Player me, Vector3 at)
        {
            foreach (Player other in Player.GetAllPlayers())
                if (other != me && WreckMap.Flat(other.transform.position - at) < 250f * 250f && other.GetPlayerID() < me.GetPlayerID()) return false;
            return true;
        }

        /// <summary>Finds free ground close to the place, away from rocks, thick trunks and anything players have built.</summary>
        private bool Room(ref Vector3 at)
        {
            int solid = LayerMask.GetMask("Default", "static_solid", "piece");
            for (int i = 0; i < 25; i++)
            {
                float r = i == 0 ? 0f : i <= 8 ? 8f : i <= 16 ? 16f : 26f, a = i * 45f * Mathf.Deg2Rad, y;
                Vector3 p = at + new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                if (!ZoneSystem.instance.GetGroundHeight(p, out y) || y < 30.8f) continue;
                p.y = y;
                m_pieces.Clear();
                Piece.GetAllPiecesInRadius(p, 25f, m_pieces);
                bool built = EffectArea.IsPointInsideArea(p, EffectArea.Type.PlayerBase, 20f) != null;
                foreach (Piece piece in m_pieces) if (piece.IsPlacedByPlayer()) { built = true; break; }
                if (built) return false;
                if (Physics.CheckSphere(p + Vector3.up * 2.5f, 2.2f, solid, QueryTriggerInteraction.Ignore)) continue;
                at = p;
                return true;
            }
            return false;
        }
    }

    /// <summary>A wreck: a chest with airship parts, and a logbook. The ruin of a cradle is the same without the chest.</summary>
    public class Wreckage : MonoBehaviour
    {
        public const string Prefab = "LS_AirshipWreck", Part = "LS_AirshipPart", Ruin = "LS_CradleRuin";
        public Container m_hold;
        private ZNetView m_nview;

        private void Start()
        {
            m_nview = GetComponent<ZNetView>();
            if (m_nview != null && m_nview.IsValid()) InvokeRepeating("Settle", 0.1f, 1f);
            if (m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner() || m_nview.GetZDO().GetBool("ls_loot", false)) return;
            Inventory inv = m_hold != null ? m_hold.GetInventory() : null;
            if (inv == null) return;
            m_nview.GetZDO().Set("ls_loot", true);
            Heightmap.Biome biome = WorldGenerator.instance.GetBiome(transform.position);
            Put(inv, Part, WreckMap.Parts(biome));
            Put(inv, "Coal", Random.Range(5, 16));
            Put(inv, "LeatherScraps", Random.Range(3, 9));
            Put(inv, "Resin", Random.Range(3, 9));
            Put(inv, "Coins", Random.Range(10, 41));
            // Nails only where the player can already make them
            if (biome != Heightmap.Biome.Meadows && biome != Heightmap.Biome.BlackForest) Put(inv, "IronNails", Random.Range(10, 26));
        }

        /// <summary>
        /// Lays the wreck on the ground: the whole of it leans with the slope, and the loose things stand where the ground is under them.
        /// It waits for the ground to be loaded, since a wreck can be seen from further away than that.
        /// </summary>
        private void Settle()
        {
            if (!m_nview.IsValid()) return;
            ZDO zdo = m_nview.GetZDO();
            Vector3 at = transform.position;
            if (ZoneSystem.instance == null || !ZoneSystem.instance.IsZoneLoaded(at)) return;
            if (!zdo.GetBool("ls_settled", false))
            {
                if (!m_nview.IsOwner()) return;
                Quaternion turn = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                float mid, fore, aft, left, right;
                if (!Ground(at, out mid) || !Ground(at + turn * new Vector3(0f, 0f, 3.5f), out fore) || !Ground(at + turn * new Vector3(0f, 0f, -3.5f), out aft)
                    || !Ground(at + turn * new Vector3(-3f, 0f, 0f), out left) || !Ground(at + turn * new Vector3(3f, 0f, 0f), out right)) return;
                Vector3 up = Vector3.Cross(new Vector3(0f, fore - aft, 7f), new Vector3(6f, right - left, 0f)).normalized;
                up = Vector3.RotateTowards(Vector3.up, up, 25f * Mathf.Deg2Rad, 0f);
                // Between the middle and the mean of the sides, so it neither hangs over a hollow nor drowns in a bump
                at.y = Mathf.Min(mid, (mid + (fore + aft + left + right) / 4f) / 2f);
                zdo.SetPosition(at);
                zdo.SetRotation(turn * Quaternion.FromToRotation(Vector3.up, up));
                zdo.Set("ls_settled", true);
            }
            transform.position = zdo.GetPosition();
            transform.rotation = zdo.GetRotation();
            foreach (Transform part in transform)
            {
                Vector3 foot;
                if (!WreckBuilder.Foot(part, out foot)) continue;
                float y;
                foot = transform.TransformPoint(foot);
                if (Ground(foot, out y)) part.position += Vector3.up * Mathf.Clamp(y - foot.y, -2f, 2f);
            }
            CancelInvoke("Settle");
        }

        private static bool Ground(Vector3 p, out float y) { return ZoneSystem.instance.GetGroundHeight(p, out y); }

        private static void Put(Inventory inv, string item, int amount)
        {
            GameObject prefab = ObjectDB.instance.GetItemPrefab(item);
            if (prefab != null) inv.AddItem(prefab, amount);
            else Plugin.Log.LogWarning("The wreck is missing " + item);
        }
    }

    /// <summary>
    /// The captain's log. The one in the ruin of a cradle always tells of a wreck, the one in a wreck only now and then.
    /// Each knows of one wreck and no more.
    /// </summary>
    public class WreckLog : MonoBehaviour, Hoverable, Interactable
    {
        public const int Stories = 6;
        private const string Shows = "ls_shows";
        private static readonly MethodInfo s_near = AccessTools.Method(typeof(Minimap), "HavePinInRange");
        public bool m_always;

        public string GetHoverName() { return "$ls_log"; }
        public float GetHoverOffset() { return 0f; }
        public string GetHoverText() { return Localization.instance.Localize("$ls_log\n[<color=yellow><b>$KEY_Use</b></color>] $ls_log_read"); }
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }

        private uint Dice(int use)
        {
            // The square and not the exact place, because a wreck may be moved a little when it is set up
            float square = WreckMap.Square;
            return WreckMap.Mix(WorldGenerator.instance.GetSeed(), Mathf.FloorToInt(transform.position.x / square), Mathf.FloorToInt(transform.position.z / square), use);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || Minimap.instance == null || WorldGenerator.instance == null) return false;
            if (!m_always && Dice(41) % 4u != 0u)
            {
                user.Message(MessageHud.MessageType.Center, "$ls_story_" + (1 + Dice(42) % Stories));
                return true;
            }
            ZNetView nview = GetComponentInParent<ZNetView>();
            if (nview == null || !nview.IsValid()) return false;
            Vector3 at = nview.GetZDO().GetVec3(Shows, Vector3.zero);
            if (at == Vector3.zero)
            {
                if (!Unknown(transform.position, out at)) { user.Message(MessageHud.MessageType.Center, "$ls_log_none"); return true; }
                nview.ClaimOwnership();
                nview.GetZDO().Set(Shows, at);
            }
            if (Known(at)) user.Message(MessageHud.MessageType.Center, "$ls_log_known");
            else Mark(at);
            return true;
        }

        public static bool Known(Vector3 at) { return s_near != null && (bool)s_near.Invoke(Minimap.instance, new object[] { at, 40f }); }

        private static void Mark(Vector3 at) { Minimap.instance.DiscoverLocation(at, Minimap.PinType.Icon3, Localization.instance.Localize("$ls_wreck"), true); }

        /// <summary>The nearest wreck that is not on your map yet.</summary>
        private static bool Unknown(Vector3 from, out Vector3 found)
        {
            foreach (Vector3 at in WreckMap.Nearest(from, 6))
            {
                if (WreckMap.Flat(at - from) < 60f * 60f || Known(at)) continue; // this one, or one you know
                found = at;
                return true;
            }
            found = Vector3.zero;
            return false;
        }

        /// <summary>A loose logbook from a chest. Reading it marks a wreck and wears it out.</summary>
        public static bool Read(Vector3 from, Inventory inventory, ItemDrop.ItemData book)
        {
            Vector3 at;
            if (Minimap.instance == null || WorldGenerator.instance == null || !Unknown(from, out at)) return false;
            inventory.RemoveOneItem(book);
            // The map and the inventory each wait for the other one to close, so with both open neither can be closed
            if (InventoryGui.instance != null) InventoryGui.instance.Hide();
            Mark(at);
            return true;
        }
    }

    /// <summary>The loose logbook: now and then in the chests of the world, and read by using it.</summary>
    public static class LooseLog
    {
        public const string Item = "LS_ShipLog", Token = "$ls_book";

        [HarmonyPatch(typeof(Container), "AddDefaultItems")]
        private static class Chests
        {
            private static void Postfix(Container __instance)
            {
                if (!Settings.Wrecks.Value || Random.value >= Settings.LogChance.Value) return;
                string name = __instance.name;
                if (!name.StartsWith("TreasureChest") && !name.StartsWith("loot_chest")) return;
                GameObject book = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(Item) : null;
                if (book != null) __instance.GetInventory().AddItem(book, 1);
            }
        }

        [HarmonyPatch(typeof(Humanoid), "UseItem")]
        private static class Reading
        {
            private static bool Prefix(Humanoid __instance, Inventory inventory, ItemDrop.ItemData item)
            {
                if (item == null || item.m_shared.m_name != Token || __instance != Player.m_localPlayer) return true;
                if (inventory == null) inventory = __instance.GetInventory();
                if (!inventory.ContainsItem(item)) return false;
                if (!WreckLog.Read(__instance.transform.position, inventory, item)) __instance.Message(MessageHud.MessageType.Center, "$ls_log_none");
                return false;
            }
        }

        public static void Model(GameObject prefab, Material hull)
        {
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            GameObject book = new GameObject("ls_book");
            book.transform.SetParent(prefab.transform, false);
            WreckBuilder.OpenBook(book.transform, hull, new Vector3(0f, 0.05f, 0f), 1.2f);
        }
    }

    public static class WreckBuilder
    {
        /// <summary>Where a loose thing touches the ground. The hull and what is tied to it stay together.</summary>
        public static bool Foot(Transform part, out Vector3 foot)
        {
            foot = part.localPosition;
            foot.y = 0f;
            if (part.name == "ls_wreck_fin") { foot = new Vector3(6.3f, 0f, -0.8f); return true; }
            return part.name == "ls_wreck_hold" || part.name == "ls_wreck_crate" || part.name == "ls_wreck_log" || part.name == "ls_wreck_engine" || part.name == "ls_wreck_bag" || part.name.StartsWith("ls_ruin_loose");
        }

        /// <summary>Gears and a propeller blade on an iron shaft. Used both as the item and in the wreck.</summary>
        public static void PartModel(Transform parent, Material wood, Material iron, float scale)
        {
            Shapes metal = new Shapes(), blade = new Shapes();
            metal.Rope(new Vector3(-0.34f, 0f, 0f) * scale, new Vector3(0.34f, 0f, 0f) * scale, 0.035f * scale);
            for (int g = 0; g < 2; g++)
            {
                float x = g == 0 ? -0.16f : 0.02f, r = g == 0 ? 0.24f : 0.16f;
                for (int i = 0; i < 12; i++)
                {
                    Quaternion q = Quaternion.Euler(i * 30f, 0f, 0f);
                    if (i < 6) metal.Box(new Vector3(x, 0f, 0f) * scale, new Vector3(0.05f, r * 0.5f, r * 1.7f) * scale, q);
                    metal.Box(new Vector3(x, 0f, 0f) * scale + q * new Vector3(0f, 0f, r * 0.95f) * scale, new Vector3(0.05f, r * 0.24f, r * 0.24f) * scale, q);
                }
            }
            foreach (float a in new[] { 20f, 200f })
            {
                Quaternion q = Quaternion.Euler(a, 0f, 0f);
                blade.Box(new Vector3(0.28f, 0f, 0f) * scale + q * new Vector3(0f, 0.25f, 0f) * scale, new Vector3(0.03f, 0.4f, 0.12f) * scale, q * Quaternion.Euler(0f, 25f, 0f));
            }
            metal.Build("ls_part_iron", parent, iron);
            blade.Build("ls_part_blade", parent, wood);
        }

        /// <summary>The item. It borrows the behaviour of a chain lying on the ground and gets its own look.</summary>
        public static void Item(GameObject prefab, Material hull)
        {
            foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            PartModel(prefab.transform, Shapes.Planks(hull), Shapes.Iron(hull), 0.9f);
        }

        public static void Build(GameObject prefab, GameObject karve, Container source)
        {
            Transform root = prefab.transform;
            ZNetView nview = prefab.GetComponent<ZNetView>();
            nview.m_persistent = true;
            nview.m_distant = true; // can be seen from far off, so you can spot it from the air
            nview.m_type = ZDO.ObjectType.Solid;
            int solid = LayerMask.NameToLayer("static_solid");
            Material hull = PrefabBuilder.HullMaterial(karve);
            Material wood = Shapes.Planks(hull), rope = Shapes.Hemp(hull), iron = Shapes.Iron(hull);
            Material cloth = Shapes.Cloth(hull, new Color(0.62f, 0.57f, 0.45f), new Color(0.17f, 0.23f, 0.28f), 9, true);

            // The hull of a broken Karve on its side, sunk a little into the ground
            Transform ship = karve.transform.Find("ship"), broken = ship != null ? ship.Find("visual_broken") : null;
            GameObject wreck = new GameObject("ls_wreck_hull");
            wreck.transform.SetParent(root, false);
            wreck.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            wreck.transform.localRotation = Quaternion.Euler(-7f, 0f, 38f);
            if (broken != null)
            {
                GameObject look = Object.Instantiate(broken.gameObject, wreck.transform, false);
                look.name = "ls_wreck_broken";
                look.SetActive(true);
                foreach (Transform t in look.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("watermask")) t.gameObject.SetActive(false);
                Transform walls = ship.Find("smallboat_colliders");
                if (walls != null) Object.Instantiate(walls.gameObject, wreck.transform, false).name = "ls_wreck_solid";
            }
            foreach (Transform t in wreck.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = solid;

            // The bag has collapsed over the stern and lies on the ground behind it
            List<Vector2> profile = new List<Vector2>();
            for (int i = 0; i <= 16; i++)
            {
                float t = i / 8f - 1f, torn = i % 3 == 1 ? 0.82f : 1f;
                profile.Add(new Vector2(Mathf.Max(0.01f, 2.5f * Mathf.Pow(1f - t * t, 0.6f) * torn), t * 6f));
            }
            GameObject bag = new Shapes().Lathe(profile.ToArray(), true, Vector3.zero, 24, true).Build("ls_wreck_bag", root, cloth);
            bag.transform.localPosition = new Vector3(2.6f, 0.5f, -3.6f);
            bag.transform.localRotation = Quaternion.Euler(4f, 52f, 9f);
            bag.transform.localScale = new Vector3(1.15f, 0.36f, 1f);
            GameObject soft = new GameObject("ls_wreck_bag_solid");
            soft.transform.SetParent(bag.transform, false);
            soft.layer = solid;
            soft.AddComponent<BoxCollider>().size = new Vector3(3.2f, 2.6f, 7.5f);

            // Bent ribs that held the bag, a tail fin standing up, and a broken propeller. They show above bushes and grass.
            Shapes ribs = new Shapes(), ropes = new Shapes(), fin = new Shapes();
            foreach (float z in new[] { -1.9f, 0.4f, 2.4f })
            {
                Vector3 last = new Vector3(-1.1f, 0.3f, z);
                for (int i = 1; i <= 7; i++)
                {
                    float a = i / 7f * 2.2f;
                    Vector3 p = new Vector3(-1.1f + Mathf.Sin(a) * 1.9f, 0.3f + a * 1.65f, z + a * 0.25f);
                    ribs.Rope(last, p, 0.06f);
                    if (i == 7) ropes.Rope(p, p + new Vector3(0.15f, -1.5f, 0.1f), 0.025f);
                    last = p;
                }
            }
            ribs.Build("ls_wreck_ribs", root, wood);
            ropes.Rope(new Vector3(0.9f, 1.2f, -2.6f), new Vector3(2.4f, 0.9f, -4.2f), 0.03f);
            ropes.Rope(new Vector3(0.2f, 1.3f, -3f), new Vector3(1.6f, 1.1f, -5f), 0.03f);
            ropes.Build("ls_wreck_ropes", root, rope);
            fin.Box(new Vector3(6.3f, 1.4f, -0.8f), new Vector3(0.12f, 3.4f, 1.9f), Quaternion.Euler(10f, 52f, 14f));
            fin.Build("ls_wreck_fin", root, cloth);
            GameObject engine = new GameObject("ls_wreck_engine");
            engine.transform.SetParent(root, false);
            engine.transform.localPosition = new Vector3(-2.3f, 0.42f, -1.4f);
            engine.transform.localRotation = Quaternion.Euler(25f, 30f, 28f);
            PartModel(engine.transform, wood, iron, 2.6f);

            // The chest has slid out and stands on the ground
            GameObject chest = Crate(root, wood, new Vector3(-2.4f, 0.3f, 1.3f), -24f, new Vector3(1.0f, 0.6f, 0.6f), true);
            chest.name = "ls_wreck_hold";
            Container box = chest.AddComponent<Container>();
            box.m_rootObjectOverride = nview;
            box.m_name = "$ls_wreck_hold";
            box.m_width = 4;
            box.m_height = 2;
            box.m_bkg = source.m_bkg;
            box.m_openEffects = source.m_openEffects;
            box.m_closeEffects = source.m_closeEffects;
            box.m_destroyedLootPrefab = source.m_destroyedLootPrefab;
            Crate(root, wood, new Vector3(-3.3f, 0.2f, 0.1f), 33f, new Vector3(0.5f, 0.5f, 0.5f), false);
            Crate(root, wood, new Vector3(-1.9f, 0.16f, 3.2f), 70f, new Vector3(0.7f, 0.45f, 0.45f), false);

            Log(root, hull, wood, new Vector3(-2.7f, 0f, 2.5f), false);
            Breakable(prefab, karve);
            prefab.AddComponent<Wreckage>().m_hold = box;
        }

        /// <summary>The logbook on a barrel lid.</summary>
        private static void Log(Transform root, Material hull, Material wood, Vector3 at, bool always)
        {
            GameObject log = new GameObject("ls_wreck_log");
            log.transform.SetParent(root, false);
            log.transform.localPosition = at;
            log.layer = LayerMask.NameToLayer("piece_nonsolid");
            BoxCollider reach = log.AddComponent<BoxCollider>();
            reach.center = new Vector3(0f, 0.45f, 0f);
            reach.size = new Vector3(0.7f, 0.95f, 0.7f);
            Vector2[] barrel = { new Vector2(0.01f, -0.3f), new Vector2(0.26f, -0.3f), new Vector2(0.32f, 0.3f), new Vector2(0.27f, 0.72f), new Vector2(0.01f, 0.72f) };
            new Shapes().Lathe(barrel, false, Vector3.zero, 14, false).Build("ls_wreck_barrel", log.transform, wood);
            OpenBook(log.transform, hull, new Vector3(0f, 0.75f, 0f), 1f);
            log.AddComponent<WreckLog>().m_always = always;
        }

        public static void OpenBook(Transform parent, Material hull, Vector3 at, float scale)
        {
            Shapes book = new Shapes(), pages = new Shapes();
            foreach (int s in new[] { -1, 1 })
            {
                Quaternion q = Quaternion.Euler(0f, 0f, s * 8f);
                book.Box(at + new Vector3(s * 0.12f, 0f, 0f) * scale, new Vector3(0.24f, 0.02f, 0.32f) * scale, q);
                pages.Box(at + new Vector3(s * 0.115f, 0.025f, 0f) * scale, new Vector3(0.21f, 0.03f, 0.28f) * scale, q);
            }
            book.Build("ls_wreck_book", parent, Shapes.Cloth(hull, new Color(0.30f, 0.12f, 0.08f), new Color(0.30f, 0.12f, 0.08f), 2, false, 32));
            pages.Build("ls_wreck_pages", parent, Shapes.Cloth(hull, new Color(0.92f, 0.87f, 0.72f), new Color(0.92f, 0.87f, 0.72f), 2, false, 32));
        }

        /// <summary>May be cleared away with an axe.</summary>
        private static void Breakable(GameObject prefab, GameObject karve)
        {
            WearNTear wear = karve.GetComponent<WearNTear>();
            Destructible tough = prefab.AddComponent<Destructible>();
            tough.m_health = 600f;
            tough.m_hitEffect = wear.m_hitEffect;
            tough.m_destroyedEffect = new EffectList { m_effectPrefabs = System.Array.FindAll(wear.m_destroyedEffect.m_effectPrefabs, e => e.m_prefab != null && !Wreck.IsPlanks(e.m_prefab.name)) };
        }

        /// <summary>What is left of an old airship cradle: grey beams, broken arms, a fallen platform, and a torn pennant that shows from afar.</summary>
        public static void RuinedCradle(GameObject prefab, GameObject karve)
        {
            Transform root = prefab.transform;
            ZNetView nview = prefab.GetComponent<ZNetView>();
            nview.m_persistent = true;
            nview.m_distant = true;
            nview.m_type = ZDO.ObjectType.Solid;
            Material hull = PrefabBuilder.HullMaterial(karve), wood = Shapes.Planks(hull, new Color(0.62f, 0.66f, 0.58f)), rope = Shapes.Hemp(hull);

            // Two long beams, one of them broken in the middle
            Shapes beams = new Shapes(), ropes = new Shapes();
            beams.Plank(new Vector3(-1.05f, 0.14f, 0f), new Vector3(0.3f, 0.3f, 8.4f), Quaternion.Euler(1f, 0f, 0f));
            beams.Plank(new Vector3(1.0f, 0.16f, -2.3f), new Vector3(0.3f, 0.3f, 3.9f), Quaternion.Euler(-2f, 2f, 0f));
            beams.Plank(new Vector3(1.3f, 0.1f, 2.3f), new Vector3(0.3f, 0.3f, 3.6f), Quaternion.Euler(3f, 9f, 12f));
            float[] at = { -3.1f, -1.6f, 0.5f, 2.8f }, turned = { 0f, 3f, -2f, 14f };
            for (int i = 0; i < 4; i++)
            {
                float z = at[i];
                beams.Plank(new Vector3(0f, i == 3 ? 0.3f : 0.42f, z), new Vector3(3.5f, 0.24f, 0.3f), Quaternion.Euler(0f, turned[i], i == 3 ? 5f : 0f));
                if (i < 3) beams.Plank(new Vector3(0f, 0.75f, z), new Vector3(0.4f, 0.45f, 0.3f), Quaternion.identity);
                Block(root, new Vector3(0f, 0.3f, z), new Vector3(3.5f, 0.5f, 0.35f), Quaternion.Euler(0f, turned[i], 0f));
                float half = PrefabBuilder.Gunwale(z).x;
                foreach (int s in new[] { -1, 1 })
                {
                    int state = (i * 2 + (s > 0 ? 1 : 0)) % 5; // 0 and 3 stand, 1 is a stump, 2 has lost its top, 4 is gone
                    if (state == 4 || i == 3 && s > 0) continue;
                    Vector3 a = new Vector3(0f, 0.9f, z), b = new Vector3(s * half * 0.75f, 1.3f, z), c = new Vector3(s * (half + 0.1f), 1.85f, z);
                    if (state == 1) { beams.Rope(a, Vector3.Lerp(a, b, 0.55f), 0.1f); continue; }
                    beams.Rope(a, b, 0.1f);
                    beams.Rope(b, state == 2 ? Vector3.Lerp(b, c, 0.4f) : c, 0.1f);
                    beams.Rope(new Vector3(s * 0.75f, 0.5f, z), b, 0.07f);
                    if (state == 2) continue;
                    beams.Rope(new Vector3(s * (half + 0.25f), 0.2f, z), c, 0.09f);
                    ropes.Rope(c, c + new Vector3(s * 0.1f, -0.9f, 0.15f), 0.025f);
                }
            }
            beams.Build("ls_ruin_beams", root, wood);

            // Two arms that have fallen off
            Shapes arm = new Shapes().Rope(new Vector3(-0.8f, 0.08f, 0f), new Vector3(0.5f, 0.1f, 0.3f), 0.1f).Rope(new Vector3(0.5f, 0.1f, 0.3f), new Vector3(1.1f, 0.35f, 0.5f), 0.1f);
            arm.Build("ls_ruin_loose_arm", root, wood).transform.localPosition = new Vector3(2.6f, 0f, 3.6f);
            new Shapes().Plank(new Vector3(0f, 0.08f, 0f), new Vector3(0.2f, 0.18f, 2.1f), Quaternion.Euler(4f, 70f, 8f)).Build("ls_ruin_loose_beam", root, wood).transform.localPosition = new Vector3(-2.6f, 0f, -3.2f);

            // The platform has come down at one end. Some of the boards are gone.
            GameObject deck = new GameObject("ls_ruin_loose_deck");
            deck.transform.SetParent(root, false);
            deck.transform.localPosition = new Vector3(3.6f, 0f, 0.4f);
            Quaternion fallen = Quaternion.Euler(-24f, 0f, 3f);
            Shapes boards = new Shapes(), posts = new Shapes();
            Vector3 mid = new Vector3(0f, 0.98f, 0f);
            for (int i = 0; i < 12; i++)
            {
                if (i == 3 || i == 7 || i == 8) continue;
                boards.Plank(mid + fallen * new Vector3(i % 4 == 1 ? 0.12f : 0f, 0f, -1.85f + i * 0.335f), new Vector3(2f, 0.08f, 0.31f), fallen * Quaternion.Euler(0f, i % 5 == 2 ? 7f : 0f, 0f));
            }
            foreach (int s in new[] { -1, 1 })
            {
                boards.Plank(mid + fallen * new Vector3(s * 0.85f, -0.13f, 0f), new Vector3(0.16f, 0.18f, 4f), fallen);
                posts.Rope(new Vector3(s * 0.9f, -0.3f, 1.8f), new Vector3(s * 0.9f, s > 0 ? 2.8f : 1.75f, 1.75f), 0.1f);
                posts.Rope(new Vector3(s * 0.9f, -0.3f, -1.8f), new Vector3(s * 1.05f, 0.75f, -2.05f), 0.1f);
            }
            boards.Build("ls_ruin_boards", deck.transform, wood);
            posts.Build("ls_ruin_posts", deck.transform, wood);
            Block(deck.transform, mid, new Vector3(2f, 0.24f, 4f), fallen);

            // The pole with the pennant
            GameObject mast = new GameObject("ls_ruin_loose_mast");
            mast.transform.SetParent(root, false);
            mast.transform.localPosition = new Vector3(-2.7f, 0f, 1.9f);
            Vector3 top = new Vector3(0.45f, 5.6f, 0.2f);
            new Shapes().Rope(new Vector3(0f, -0.4f, 0f), top, 0.09f).Build("ls_ruin_pole", mast.transform, wood);
            Vector3[,] rag = new Vector3[7, 4];
            for (int i = 0; i < 7; i++)
                for (int j = 0; j < 4; j++)
                    rag[i, j] = top + new Vector3(-i * 0.24f, -0.1f - j * 0.27f * (1f - i * 0.09f) - i * 0.09f - (i % 2 == 1 && j == 3 ? 0.16f : 0f), Mathf.Sin(i * 1.1f) * 0.13f);
            new Shapes().Sheet(rag).Build("ls_ruin_rag", mast.transform, Shapes.Cloth(hull, new Color(0.45f, 0.14f, 0.11f), new Color(0.45f, 0.14f, 0.11f), 2, false, 32));
            Block(mast.transform, new Vector3(0.15f, 1.5f, 0.05f), new Vector3(0.22f, 3.6f, 0.22f), Quaternion.identity);
            ropes.Build("ls_ruin_ropes", root, rope);

            Crate(root, wood, new Vector3(1.9f, 0.2f, -3.3f), 25f, new Vector3(0.55f, 0.5f, 0.5f), false);
            Log(root, hull, wood, new Vector3(-2.3f, 0f, -0.5f), true);
            Breakable(prefab, karve);
            prefab.AddComponent<Wreckage>();
        }

        private static void Block(Transform parent, Vector3 at, Vector3 size, Quaternion rot)
        {
            GameObject go = new GameObject("ls_ruin_solid");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localRotation = rot;
            go.layer = LayerMask.NameToLayer("static_solid");
            go.AddComponent<BoxCollider>().size = size;
        }

        private static GameObject Crate(Transform root, Material wood, Vector3 at, float yaw, Vector3 size, bool chest)
        {
            Shapes s = new Shapes().Box(Vector3.zero, size, Quaternion.identity);
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                    s.Box(new Vector3(x * size.x * 0.48f, 0f, z * size.z * 0.48f), new Vector3(0.09f, size.y + 0.05f, 0.09f), Quaternion.identity);
            s.Box(Vector3.up * size.y * 0.52f, new Vector3(size.x + 0.08f, 0.07f, size.z + 0.08f), Quaternion.identity);
            GameObject go = s.Build("ls_wreck_crate", root, wood);
            go.transform.localPosition = at;
            go.transform.localRotation = Quaternion.Euler(chest ? 0f : 9f, yaw, chest ? 4f : 13f);
            go.layer = LayerMask.NameToLayer(chest ? "piece" : "static_solid");
            go.AddComponent<BoxCollider>().size = size + Vector3.one * 0.08f;
            return go;
        }
    }
}
