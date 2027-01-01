// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;

namespace AirborneVikings
{
    [BepInPlugin(Guid, "Airborne Vikings", Version)]
    [BepInDependency("com.jotunn.jotunn")]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Minor)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "airbornevikings";
        public const string Version = "0.25.1";

        public static BepInEx.Logging.ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            gameObject.AddComponent<SafeLogout>();
            gameObject.AddComponent<BalanceFeel>();
            gameObject.AddComponent<SkyBonds>();
            gameObject.AddComponent<PocketBalloon>();
            gameObject.AddComponent<SkyNight>();
            gameObject.AddComponent<CityBackup>();
            gameObject.AddComponent<WreckSpawner>();
            gameObject.AddComponent<Paraglider>();
            try { new Harmony(Guid).PatchAll(typeof(Plugin).Assembly); }
            catch (Exception e) { Logger.LogError("Balance is limited, the game has changed: " + e); }
            Logger.LogInfo("Unofficial Valheim mod, not made or supported by Iron Gate.");
            Settings.Bind(Config);
            AddTexts();
            PrefabManager.OnVanillaPrefabsAvailable += AddPieces;
        }

        /// <summary>Its own tab in the hammer.</summary>
        private const string Tab = "Airborne";

        /// <summary>All the mod's pieces, and whether they were all created.</summary>
        public static readonly List<string> Names = new List<string>();
        public static bool Complete;

        private void AddPieces()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= AddPieces;
            try
            {
                GameObject fire = PrefabManager.Instance.GetPrefab("fire_pit");
                BorrowWood();
                SkyBuilder.IronPit = PrefabManager.Instance.GetPrefab("fire_pit_iron");
                if (SkyBuilder.IronPit != null && SkyBuilder.IronPit.GetComponent<Fireplace>() == null) SkyBuilder.IronPit = null;
                PrefabBuilder.Camp = fire;
                PrefabBuilder.Brazier = PrefabManager.Instance.GetPrefab("piece_brazierceiling01");
                if (PrefabBuilder.Brazier != null && PrefabBuilder.Brazier.GetComponent<Fireplace>() == null) PrefabBuilder.Brazier = null; // then the fires stand on the deck
                Container hold = PrefabManager.Instance.GetPrefab("Karve").GetComponentInChildren<Container>(true);
                Add("LS_Luftballon", "Raft", "$ls_balloon", go => PrefabBuilder.Build(go, fire, hold, false), new[] {
                    new RequirementConfig("Wood", 20, 0, true), new RequirementConfig("LeatherScraps", 10, 0, true),
                    new RequirementConfig("DeerHide", 8, 0, true), new RequirementConfig("Resin", 10, 0, true),
                    new RequirementConfig("Stone", 5, 0, true) });
                // Decks and bridges should cost only a little more than an ordinary wooden floor with posts. The hides belong in the big balloons,
                // and the blue hide is the airship's stripes. The ooze ferments into marsh gas, which is lighter than air.
                // At most 5 materials: the build menu has 6 slots, and the workbench takes one of them.
                Add("LS_Luftskib", "Karve", "$ls_airship", go => PrefabBuilder.Build(go, fire, hold, true), new[] {
                    new RequirementConfig("FineWood", 40, 0, true), new RequirementConfig("DeerHide", 16, 0, true),
                    new RequirementConfig("TrollHide", 4, 0, true), new RequirementConfig("IronNails", 100, 0, true),
                    new RequirementConfig("SurtlingCore", 4, 0, true) });
                AddWrecks(hold);
                // Black metal and linen come from the plains, and the parts from wrecks
                Add("LS_LuftskibTung", "Karve", "$ls_heavyship", go => PrefabBuilder.Build(go, fire, hold, true, true), new[] {
                    new RequirementConfig("FineWood", 60, 0, true), new RequirementConfig("LinenThread", 20, 0, true),
                    new RequirementConfig("BlackMetal", 10, 0, true), new RequirementConfig("TrollHide", 8, 0, true),
                    new RequirementConfig(Wreckage.Part, 6, 0, true) });
                Add("LS_SkyCenter", "wood_floor", "$ls_center", go => SkyBuilder.Center(go, fire), new[] {
                    new RequirementConfig("FineWood", 30, 0, true), new RequirementConfig("DeerHide", 20, 0, true),
                    new RequirementConfig("LeatherScraps", 20, 0, true), new RequirementConfig("Stone", 20, 0, true),
                    new RequirementConfig("SurtlingCore", 4, 0, true) });
                Add("LS_SkyFoundation", "wood_floor", "$ls_foundation", SkyBuilder.Foundation, new[] {
                    new RequirementConfig("Wood", 8, 0, true), new RequirementConfig("LeatherScraps", 1, 0, true),
                    new RequirementConfig("Resin", 1, 0, true) });
                Add("LS_SkyHeavy", "wood_floor", "$ls_heavy", SkyBuilder.HeavyFoundation, new[] {
                    new RequirementConfig("Wood", 100, 0, true), new RequirementConfig("FineWood", 10, 0, true),
                    new RequirementConfig("IronNails", 20, 0, true), new RequirementConfig("DeerHide", 8, 0, true),
                    new RequirementConfig("Ooze", 6, 0, true) }); // ferments into marsh gas, which is lighter than air
                Add("LS_SkyWalkway", "wood_floor", "$ls_walkway", SkyBuilder.Walkway, new[] {
                    new RequirementConfig("Wood", 6, 0, true), new RequirementConfig("LeatherScraps", 1, 0, true) });
                Add("LS_SkyCorner", "wood_floor", "$ls_corner", go => SkyBuilder.Junction(go, false), new[] {
                    new RequirementConfig("Wood", 4, 0, true), new RequirementConfig("LeatherScraps", 1, 0, true) });
                Add("LS_SkyTee", "wood_floor", "$ls_tee", go => SkyBuilder.Junction(go, true), new[] {
                    new RequirementConfig("Wood", 4, 0, true), new RequirementConfig("LeatherScraps", 1, 0, true) });
                Add("LS_SkyStairs", "wood_floor", "$ls_stairs", SkyBuilder.Stairs, new[] {
                    new RequirementConfig("Wood", 8, 0, true), new RequirementConfig("LeatherScraps", 1, 0, true) });
                Add("LS_SkyPlanter", "wood_floor", "$ls_planter", SkyBuilder.Planter, new[] {
                    new RequirementConfig("Wood", 8, 0, true), new RequirementConfig("LeatherScraps", 1, 0, true) });
                Add("LS_SkyBerry", "wood_floor", "$ls_berry", SkyBuilder.BerryPlanter, new[] {
                    new RequirementConfig("Wood", 12, 0, true), new RequirementConfig("LeatherScraps", 1, 0, true) });
                Add("LS_SkyTreePot", "wood_floor", "$ls_treepot", SkyBuilder.TreePot, new[] {
                    new RequirementConfig("Wood", 20, 0, true), new RequirementConfig("Stone", 20, 0, true),
                    new RequirementConfig("LeatherScraps", 2, 0, true), new RequirementConfig("Resin", 2, 0, true) });
                Add("LS_SkyRailing", "wood_floor", "$ls_railing", SkyBuilder.Railing, new[] {
                    new RequirementConfig("Wood", 1, 0, true) });
                Add("LS_SkyWindmill", "wood_floor", "$ls_windmill", SkyBuilder.Windmill, new[] {
                    new RequirementConfig("Wood", 14, 0, true), new RequirementConfig("FineWood", 2, 0, true),
                    new RequirementConfig("LeatherScraps", 2, 0, true) });
                Add("LS_SkyDock", "wood_floor", "$ls_dock", SkyBuilder.Dock, new[] {
                    new RequirementConfig("Wood", 16, 0, true), new RequirementConfig("FineWood", 2, 0, true),
                    new RequirementConfig("LeatherScraps", 2, 0, true), new RequirementConfig("Resin", 2, 0, true) });
                Add("LS_SkyLift", "wood_floor", "$ls_lift", SkyBuilder.LiftBalloon, new[] {
                    new RequirementConfig("Wood", 8, 0, true), new RequirementConfig("DeerHide", 2, 0, true),
                    new RequirementConfig("LeatherScraps", 3, 0, true), new RequirementConfig("Resin", 2, 0, true) });
                Add("LS_BalloonPump", "wood_floor", "$ls_pump", SkyBuilder.PumpPiece, new[] {
                    new RequirementConfig("Wood", 10, 0, true), new RequirementConfig("DeerHide", 2, 0, true),
                    new RequirementConfig("LeatherScraps", 2, 0, true), new RequirementConfig("Resin", 2, 0, true) });
                Add("LS_SkyElevator", "wood_floor", "$ls_elevator", go => SkyBuilder.Elevator(go, fire), new[] {
                    new RequirementConfig("Wood", 20, 0, true), new RequirementConfig("DeerHide", 4, 0, true),
                    new RequirementConfig("LeatherScraps", 4, 0, true), new RequirementConfig("Resin", 4, 0, true),
                    new RequirementConfig("Stone", 5, 0, true) });
                Add("LS_SkyCargo", "wood_floor", "$ls_cargo", go => SkyBuilder.CargoElevator(go, fire), new[] {
                    new RequirementConfig("Wood", 60, 0, true), new RequirementConfig("DeerHide", 10, 0, true),
                    new RequirementConfig("BronzeNails", 30, 0, true), new RequirementConfig("Resin", 8, 0, true),
                    new RequirementConfig("Stone", 10, 0, true) });
                Add("LS_SkyCradle", "wood_floor", "$ls_skycradle", SkyBuilder.SkyCradle, new[] {
                    new RequirementConfig("Wood", 60, 0, true), new RequirementConfig("FineWood", 10, 0, true),
                    new RequirementConfig("DeerHide", 2, 0, true), new RequirementConfig("LeatherScraps", 4, 0, true),
                    new RequirementConfig("Resin", 4, 0, true) });
                Add("LS_AirshipCradle", "wood_floor", "$ls_cradle", SkyBuilder.Cradle, new[] {
                    new RequirementConfig("Wood", 40, 0, true), new RequirementConfig("FineWood", 10, 0, true),
                    new RequirementConfig("LeatherScraps", 2, 0, true), new RequirementConfig("Resin", 2, 0, true) });
                Add(HangGlider.Prefab, "wood_floor", "$ls_hang", SkyBuilder.HangGliderPiece, new[] {
                    new RequirementConfig("FineWood", 16, 0, true), new RequirementConfig("WolfPelt", 6, 0, true),
                    new RequirementConfig("Silver", 2, 0, true), new RequirementConfig("LeatherScraps", 10, 0, true) }); // unlocks in the Mountains
                AddWings();
                Complete = true;
                if (PocketBalloon.Template != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    PocketBalloon.Template.SetActive(true); // an inactive model cannot be photographed
                    PocketBalloon.Icon = RenderManager.Instance.Render(PocketBalloon.Template, RenderManager.IsometricRotation);
                    PocketBalloon.Template.SetActive(false);
                }
            }
            catch (Exception e) { Logger.LogError("Could not create the craft: " + e); }
        }

        private void AddWings()
        {
            Material hull = PrefabBuilder.HullMaterial(PrefabManager.Instance.GetPrefab("Karve"));
            Paraglider.Template = AddWing(Paraglider.Item, "$ls_glider", 4f, 2, hull, Paraglider.Pack, Paraglider.Wing, new[] {
                new RequirementConfig("FineWood", 8), new RequirementConfig("DeerHide", 10),
                new RequirementConfig("LeatherScraps", 10), new RequirementConfig("BronzeNails", 10) }); // the nails unlock it in the Black Forest
        }

        /// <summary>An item you carry, and the wing that is shown above the player when it is open. The wing is also the icon.</summary>
        private GameObject AddWing(string name, string token, float weight, int level, Material hull, Action<GameObject, Material> pack,
            Func<Transform, Material, GameObject> build, RequirementConfig[] cost)
        {
            CustomItem item = new CustomItem(name, "CapeDeerHide", new ItemConfig
            {
                Name = token, Description = token + "_desc", Weight = weight, StackSize = 1,
                CraftingStation = "piece_workbench", MinStationLevel = level, Requirements = cost
            });
            ItemDrop.ItemData.SharedData shared = item.ItemDrop.m_itemData.m_shared;
            shared.m_maxQuality = 1;
            shared.m_useDurability = false; // it must never fail in the air
            pack(item.ItemPrefab, hull);
            GameObject wing = build(null, hull);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                GameObject shown = new GameObject("ls_pack_icon");
                Paraglider.Rucksack(shown.transform, hull, false);
                Sprite icon = RenderManager.Instance.Render(shown, Quaternion.Euler(-15f, 150f, 0f));
                if (icon != null) item.ItemDrop.m_itemData.m_shared.m_icons = new[] { icon };
                UnityEngine.Object.Destroy(shown);
            }
            if (!ItemManager.Instance.AddItem(item)) Logger.LogError("Jotunn rejected " + name);
            return wing;
        }

        private void AddWrecks(Container hold)
        {
            GameObject karve = PrefabManager.Instance.GetPrefab("Karve");
            CustomItem part = new CustomItem(Wreckage.Part, "Chain", new ItemConfig
                { Name = "$ls_part", Description = "$ls_part_desc", Weight = 6f, StackSize = 10 });
            WreckBuilder.Item(part.ItemPrefab, PrefabBuilder.HullMaterial(karve));
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Sprite icon = RenderManager.Instance.Render(part.ItemPrefab, RenderManager.IsometricRotation);
                if (icon != null) part.ItemDrop.m_itemData.m_shared.m_icons = new[] { icon };
            }
            if (!ItemManager.Instance.AddItem(part)) Logger.LogError("Jotunn rejected " + Wreckage.Part);
            CustomItem log = new CustomItem(LooseLog.Item, "Chain", new ItemConfig
                { Name = LooseLog.Token, Description = "$ls_book_desc", Weight = 0.5f, StackSize = 10 });
            LooseLog.Model(log.ItemPrefab, PrefabBuilder.HullMaterial(karve));
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Sprite icon = RenderManager.Instance.Render(log.ItemPrefab, RenderManager.IsometricRotation);
                if (icon != null) log.ItemDrop.m_itemData.m_shared.m_icons = new[] { icon };
            }
            if (!ItemManager.Instance.AddItem(log)) Logger.LogError("Jotunn rejected " + LooseLog.Item);
            PrefabManager.Instance.AddPrefab(Remains(Wreckage.Prefab, go => WreckBuilder.Build(go, karve, hold)));
            PrefabManager.Instance.AddPrefab(Remains(Wreckage.Ruin, go => WreckBuilder.RuinedCradle(go, karve)));
        }

        /// <summary>Finds the wood of the game, so everything here looks like something built in it.</summary>
        private void BorrowWood()
        {
            foreach (string name in new[] { "wood_floor", "wood_wall", "Karve" })
            {
                GameObject from = PrefabManager.Instance.GetPrefab(name);
                if (from == null || Shapes.Vanilla != null) continue;
                foreach (MeshRenderer r in from.GetComponentsInChildren<MeshRenderer>(true))
                    if (Shapes.Vanilla == null && Shapes.IsGameWood(r.sharedMaterial)) Shapes.Vanilla = r.sharedMaterial;
            }
            WearNTear floor = PrefabManager.Instance.GetPrefab("wood_floor").GetComponent<WearNTear>();
            if (floor != null && floor.m_new != null && floor.m_new != floor.gameObject && floor.m_new.GetComponentInChildren<MeshRenderer>(true) != null) SkyBuilder.FloorTile = floor.m_new;
            Logger.LogInfo("Wood from the game: " + (Shapes.Vanilla != null ? Shapes.Vanilla.name : "not found") + ", floor: " + (SkyBuilder.FloorTile != null ? SkyBuilder.FloorTile.name : "not found"));
        }

        private static GameObject Remains(string name, Action<GameObject> build)
        {
            GameObject go = PrefabManager.Instance.CreateEmptyPrefab(name, true);
            foreach (Renderer r in go.GetComponents<Renderer>()) r.enabled = false; // Jotunn starts from a cube
            foreach (Collider c in go.GetComponents<Collider>()) UnityEngine.Object.DestroyImmediate(c);
            build(go);
            return go;
        }

        private void Add(string name, string basePrefab, string token, Action<GameObject> build, RequirementConfig[] cost)
        {
            PieceConfig config = new PieceConfig
            {
                Name = token,
                Description = token + "_desc",
                PieceTable = "Hammer",
                Category = Tab,
                CraftingStation = "piece_workbench",
                Requirements = cost
            };
            Names.Add(name);
            CustomPiece piece = new CustomPiece(name, basePrefab, config);
            build(piece.PiecePrefab);
            piece.Piece.m_waterPiece = false; // built on land
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                Sprite icon = RenderManager.Instance.Render(piece.PiecePrefab, RenderManager.IsometricRotation);
                if (icon != null) piece.Piece.m_icon = icon;
            }
            if (!PieceManager.Instance.AddPiece(piece)) Logger.LogError("Jotunn rejected " + name);
            else Logger.LogInfo(name + " added to the hammer");
        }

        private static void AddTexts()
        {
            CustomLocalization loc = LocalizationManager.Instance.GetLocalization();
            loc.AddTranslation("English", new Dictionary<string, string> {
                { "ls_balloon", "Hot air balloon" },
                { "ls_balloon_desc", "Feed the fire to rise, let it burn down to sink. The wind decides where you go.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_airship", "Airship" },
                { "ls_airship_desc", "One fire for altitude, one coal fire for the engine. Steers like a ship.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_glider", "Paraglider" }, { "ls_glider_desc", "Wear it on your back. Jump off something high and press jump again, and it unfolds. Steer with your eyes, look down to dive, and press jump to let go." },
                { "ls_glide_start", "Steer with your eyes. Look down to dive" },
                { "ls_hang", "Hang glider" }, { "ls_hang_desc", "Fast and far. Dive to gain speed, look up to turn the speed into height. Too slow, and the nose drops. Take it on your shoulders, run over an edge and fly. It stays where you put it down." },
                { "ls_hang_take", "Take it on your shoulders" }, { "ls_hang_grab", "Run over an edge to fly" }, { "ls_hang_down", "puts it down" },
                { "ls_hang_start", "Look down for speed, up to climb" },
                { "ls_cargo", "Cargo elevator" },
                { "ls_cargo_desc", "Room for a cart or a small herd. Drive in at one end and out at the other. Nothing can break it.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_el_leaves", "Gate to the city" }, { "ls_el_ramp", "Ramp" }, { "ls_el_open", "Open" }, { "ls_el_close", "Close" },
                { "ls_el_ground_only", "The ramp only opens on the ground" }, { "ls_el_moving", "Wait until it stands still" },
                { "ls_el_shut", "Close the gates first" }, { "ls_el_waits", "Waits for you: cargo aboard or an open gate" },
                { "ls_heavyship", "Heavy airship" },
                { "ls_heavyship_desc", "Carries six times as much as the airship. Both lift fires must burn to stay high, and a third one drives the engine.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_fire_fore", "Fore lift fire" }, { "ls_fire_aft", "Aft lift fire" }, { "ls_other_fire", "The other lift fire" }, { "ls_hold_heavy", "Cargo hold" },
                { "ls_part", "Airship part" }, { "ls_part_desc", "Gears and a shaft from an airship that never came home. Nobody knows how to forge them any more." },
                { "ls_wreck", "Airship wreck" }, { "ls_wreck_hold", "Salvage" },
                { "ls_log", "Captain's log" }, { "ls_log_read", "Read" }, { "ls_log_none", "The rest of the pages are gone" }, { "ls_log_known", "It tells of a wreck you already know" },
                { "ls_book", "Ship's logbook" }, { "ls_book_desc", "Water-stained pages by a captain of the air. Use it to read where a ship went down. It falls apart afterwards." },
                { "ls_story_1", "\"The wind turned in the night. No land in sight.\"" }, { "ls_story_2", "\"Out of wood. We burn the benches now.\"" },
                { "ls_story_3", "\"Something large flew past the bag. It looked at us.\"" }, { "ls_story_4", "\"The cook jumped. He said he could see his house.\"" },
                { "ls_story_5", "\"Day 9. Still falling, but slowly.\"" }, { "ls_story_6", "\"Told the helmsman to mind the trees.\"" },
                { "ls_berry", "Berry planter" }, { "ls_berry_desc", "Room for two berry bushes. Plant raspberries, blueberries or cloudberries, and pick from the bushes again and again.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_berry_wait", "Berries in about" }, { "ls_berry_plant", "Plant" }, { "ls_berry_pick", "Choose the berries from your belt" }, { "ls_berry_full", "No more room for bushes" }, { "ls_berry_done", "Planted" },
                { "ls_center", "Sky centre" },
                { "ls_center_desc", "Build it on the ground, step aboard and release the ropes. It rises to a fixed height and stays there for ever.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_foundation", "Sky foundation" },
                { "ls_foundation_desc", "Hangs still on its own balloons. Strong enough for wood, too weak for stone.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_walkway", "Rope bridge" }, { "ls_walkway_desc", "Light and cheap. You can see the ground between the planks.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_dock", "Sky dock" }, { "ls_dock_desc", "Moor a balloon or an airship along the side with the posts. A moored craft needs no fuel.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_lift", "Lift balloon" }, { "ls_lift_desc", "Pulls up the heavy side of a leaning city.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_cradle", "Airship cradle (ground)" }, { "ls_cradle_desc", "Sink down over the beams and the airship settles into them by itself. For the ground. It needs no fuel here.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_skycradle", "Sky cradle" }, { "ls_skycradle_desc", "A berth for the airship in the sky city. Sink down over the opening and it settles by itself. It needs no fuel here.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_cradle_above", "Bring the airship in above the cradle" },
                { "ls_launch_first", "Launch the sky centre first. Press E on the flame" },
                { "ls_elevator", "Sky elevator" }, { "ls_elevator_desc", "A basket between the city and the ground. Put two wood on the fire to rise. After a minute at the city it sinks by itself. Nothing can damage it.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_el_release", "Release the basket" }, { "ls_el_send", "Send the basket down" }, { "ls_el_pull", "Light the winch and pull the basket up" },
                { "ls_el_call", "Call the basket down" }, { "ls_el_here", "The basket is here" },
                { "ls_restored", "The world was opened without Airborne Vikings. Pieces put back:" },
                { "ls_center_busy", "The city hangs on this balloon. Remove everything else first" }, { "ls_craft_busy", "Everybody must step off first" }, { "ls_el_busy", "Somebody is riding in the basket" },
                { "ls_loose", "Part of the city is no longer connected. Attach it again, or it falls apart in" },
                { "ls_center_close", "Too close to another great balloon:" }, { "ls_center_under", "There is a city right above. Launch it somewhere else" },
                { "ls_heavy", "Heavy sky foundation" }, { "ls_heavy_desc", "Ooze ferments into marsh gas, lighter than any hot air. Lifts forges, smelters and hearths, also what normally needs the ground. What stands on it does not tip the city. Connects in the middle of each side.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_city_only", "Attach it to the edge of a sky city" }, { "ls_no_stone", "The sky city cannot carry stone walls" },
                { "ls_pump", "Balloon blower" }, { "ls_pump_desc", "Gives you a small balloon that lasts a minute. Step over an edge and float gently down. Works anywhere.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" }, { "ls_pump_take", "Take a balloon" }, { "ls_pocket", "Small balloon" },
                { "ls_pocket_desc", "You sink gently instead of falling." }, { "ls_pocket_start", "Step over the edge and float down" }, { "ls_el_left", "Sinks by itself in" },
                { "ls_corner", "Rope bridge corner" }, { "ls_corner_desc", "Turns the rope bridge. Rotate to choose left or right.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_tee", "Rope bridge junction" }, { "ls_tee_desc", "Three rope bridges meet here.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_stairs", "Sky stairs" }, { "ls_stairs_desc", "Two metres up or down. Turn it around to go down. New decks attach at the other end, at the new height.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_railing", "Rope railing" }, { "ls_railing_desc", "Point at a floor and it finds the nearest edge. Point further in to fence off a part of it.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_windmill", "Windmill" }, { "ls_windmill_desc", "Turns into the wind. For decoration.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_cradle_pull", "The cradle has you. Let go of the rudder" },
                { "ls_planter", "Hanging planter" }, { "ls_planter_desc", "Room for four crops. Plant with the cultivator. Crops need sunlight and the biome below.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_treepot", "Tree foundation" }, { "ls_treepot_desc", "A bowl of earth with room for one tree. Plant a sapling with the cultivator. Very heavy, so balance the city first.\n<color=#999999>Unofficial mod: Airborne Vikings</color>" },
                { "ls_in_balloon", "The great balloon is in the way" }, { "ls_no_room", "Not enough room for the balloon. Another deck is in the way" },
                { "ls_level", "The city is level" }, { "ls_leans", "The city leans" }, { "ls_limit", "limit" },
                { "ls_too_heavy", "The city leans too much. Build on the other side or add a lift balloon" },
                { "ls_n", "north" }, { "ls_ne", "north-east" }, { "ls_e", "east" }, { "ls_se", "south-east" },
                { "ls_s", "south" }, { "ls_sw", "south-west" }, { "ls_w", "west" }, { "ls_nw", "north-west" },
                { "ls_flame", "Eternal flame" }, { "ls_launch", "Release the ropes" }, { "ls_rising", "Rising..." },
                { "ls_city_blocked", "Remove everything built on it or close to it first" },
                { "ls_post", "Mooring post" }, { "ls_moor", "Moor the nearest craft" }, { "ls_castoff", "Cast off" }, { "ls_moored", "(moored)" },
                { "ls_dock_none", "No craft close enough" }, { "ls_dock_side", "Bring the craft to the side with the posts" }, { "ls_dock_moored", "Mooring" },
                { "ls_fire_lift", "Lift fire" }, { "ls_fire_engine", "Engine" },
                { "ls_heat", "Heat" }, { "ls_alt", "Altitude" }, { "ls_speed", "Speed" }, { "ls_cold", "too cold to fly" },
                { "ls_ladder", "Rope ladder" }, { "ls_wet", "Wet - drying" }, { "ls_returned", "Taken out:" }, { "ls_moder", "(Moder's tailwind)" }, { "ls_hold", "Basket chest" }, { "ls_add", "Add" }, { "ls_rake", "Take one piece out" },
                { "ls_full", "The fire is full" }, { "ls_missing", "You need" } });
            loc.AddTranslation("Danish", new Dictionary<string, string> {
                { "ls_balloon", "Luftballon" },
                { "ls_balloon_desc", "Læg brænde på for at stige, lad bålet brænde ned for at dale. Vinden bestemmer retningen.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_airship", "Luftskib" },
                { "ls_airship_desc", "Et bål til højden og et kulbål til motoren. Styres som et skib.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_glider", "Paraglider" }, { "ls_glider_desc", "Tag den på ryggen. Hop ud fra et højt sted, og tryk hop igen, så folder den sig ud. Styr med øjnene, kig ned for at dykke, og tryk hop for at slippe." },
                { "ls_glide_start", "Styr med øjnene. Kig ned for at dykke" },
                { "ls_hang", "Hangglider" }, { "ls_hang_desc", "Hurtig og langtrækkende. Dyk for at få fart, og kig op for at bytte farten til højde. Går det for langsomt, falder næsen. Tag den på skuldrene, løb ud over en kant og flyv. Den bliver, hvor du lægger den." },
                { "ls_hang_take", "Tag den på skuldrene" }, { "ls_hang_grab", "Løb ud over en kant for at flyve" }, { "ls_hang_down", "lægger den ned" },
                { "ls_hang_start", "Kig ned for fart, op for at stige" },
                { "ls_cargo", "Vareelevator" },
                { "ls_cargo_desc", "Plads til en vogn eller en lille flok dyr. Kør ind i den ene ende og ud i den anden. Intet kan ødelægge den.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_el_leaves", "Låge til byen" }, { "ls_el_ramp", "Rampe" }, { "ls_el_open", "Åbn" }, { "ls_el_close", "Luk" },
                { "ls_el_ground_only", "Rampen kan kun åbnes på jorden" }, { "ls_el_moving", "Vent, til den står stille" },
                { "ls_el_shut", "Luk lågerne først" }, { "ls_el_waits", "Venter på dig: last om bord eller en åben låge" },
                { "ls_heavyship", "Tungt luftskib" },
                { "ls_heavyship_desc", "Bærer seks gange så meget som luftskibet. Begge løftebål skal brænde for at holde højden, og et tredje driver motoren.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_fire_fore", "Forreste løftebål" }, { "ls_fire_aft", "Bageste løftebål" }, { "ls_other_fire", "Det andet løftebål" }, { "ls_hold_heavy", "Lastrum" },
                { "ls_part", "Luftskibsdel" }, { "ls_part_desc", "Tandhjul og en aksel fra et luftskib, der aldrig kom hjem. Ingen ved længere, hvordan de smedes." },
                { "ls_wreck", "Luftskibsvrag" }, { "ls_wreck_hold", "Bjærgegods" },
                { "ls_log", "Kaptajnens logbog" }, { "ls_log_read", "Læs" }, { "ls_log_none", "Resten af siderne mangler" }, { "ls_log_known", "Den fortæller om et vrag, du allerede kender" },
                { "ls_book", "Skibslogbog" }, { "ls_book_desc", "Vandskadede sider af en kaptajn i luften. Brug den for at læse, hvor et skib gik ned. Bagefter falder den fra hinanden." },
                { "ls_story_1", "\"Vinden vendte i nat. Intet land i sigte.\"" }, { "ls_story_2", "\"Ikke mere træ. Nu brænder vi bænkene.\"" },
                { "ls_story_3", "\"Noget stort fløj forbi ballonen. Det kiggede på os.\"" }, { "ls_story_4", "\"Kokken sprang ud. Han sagde, han kunne se sit hus.\"" },
                { "ls_story_5", "\"Dag 9. Vi falder stadig, men langsomt.\"" }, { "ls_story_6", "\"Bad rorgængeren passe på træerne.\"" },
                { "ls_berry", "Plantekasse til bær" }, { "ls_berry_desc", "Plads til to bærbuske. Plant hindbær, blåbær eller multebær, og pluk af buskene igen og igen.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_berry_wait", "Bær om ca." }, { "ls_berry_plant", "Plant" }, { "ls_berry_pick", "Vælg bær fra bæltet" }, { "ls_berry_full", "Der er ikke plads til flere buske" }, { "ls_berry_done", "Plantet" },
                { "ls_center", "Luftcenter" },
                { "ls_center_desc", "Byg det på jorden, gå om bord, og slip rebene. Det stiger til en fast højde og bliver der for altid.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_foundation", "Luftfundament" },
                { "ls_foundation_desc", "Hænger stille i sine egne balloner. Bærer træ, men er for svagt til sten.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_walkway", "Rebbro" }, { "ls_walkway_desc", "Let og billig. Man kan se jorden mellem brædderne.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_dock", "Luftdok" }, { "ls_dock_desc", "Fortøj en ballon eller et luftskib langs siden med pullerterne. Et fortøjet fartøj bruger intet brændsel.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_lift", "Løfteballon" }, { "ls_lift_desc", "Løfter den tunge side af en skæv by.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_cradle", "Luftskibsvugge (jord)" }, { "ls_cradle_desc", "Dal ned over bjælkerne, så lægger luftskibet sig selv til rette. Til brug på jorden. Det bruger intet brændstof her.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_skycradle", "Vugge til luftbyen" }, { "ls_skycradle_desc", "En plads til luftskibet i byen. Dal ned over åbningen, så lægger det sig selv til rette. Det bruger intet brændstof her.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_cradle_above", "Bring luftskibet ind over vuggen" },
                { "ls_launch_first", "Send først centret til vejrs. Tryk E på flammen" },
                { "ls_elevator", "Elevator" }, { "ls_elevator_desc", "En kurv mellem byen og jorden. Læg to stykker brænde på bålet for at stige. Efter et minut ved byen daler den selv. Intet kan skade den.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_el_release", "Frigiv kurven" }, { "ls_el_send", "Send kurven ned" }, { "ls_el_pull", "Tænd op i spillet, og træk kurven op" },
                { "ls_el_call", "Kald kurven ned" }, { "ls_el_here", "Kurven er her" },
                { "ls_restored", "Verdenen har været åben uden Airborne Vikings. Dele sat på plads igen:" },
                { "ls_center_busy", "Byen hænger i denne ballon. Fjern alt det andet først" }, { "ls_craft_busy", "Alle skal stige af først" }, { "ls_el_busy", "Der er nogen undervejs i kurven" },
                { "ls_loose", "En del af byen hænger ikke sammen mere. Byg den fast igen, ellers går den i stykker om" },
                { "ls_center_close", "For tæt på en anden stor ballon:" }, { "ls_center_under", "Der er en by lige ovenover. Send den op et andet sted" },
                { "ls_heavy", "Kraftigt luftfundament" }, { "ls_heavy_desc", "Slim gærer til sumpgas, der løfter mere end varm luft. Bærer smedje, smelteovn og ildsted, også det, der ellers kræver jord. Det, der står på det, tipper ikke byen. Kobles på midt på hver side.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_city_only", "Skal sættes på kanten af en luftby" }, { "ls_no_stone", "Luftbyen kan ikke bære stenvægge" },
                { "ls_pump", "Ballonpuster" }, { "ls_pump_desc", "Giver dig en lille ballon, der holder et minut. Gå ud over en kant, og dal roligt ned. Virker overalt.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" }, { "ls_pump_take", "Tag en ballon" }, { "ls_pocket", "Lille ballon" },
                { "ls_pocket_desc", "Du daler roligt i stedet for at falde." }, { "ls_pocket_start", "Gå ud over kanten, og dal roligt ned" }, { "ls_el_left", "Daler selv om" },
                { "ls_corner", "Hjørne til rebbro" }, { "ls_corner_desc", "Drejer rebbroen. Drej delen for at vælge højre eller venstre.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_tee", "T-stykke til rebbro" }, { "ls_tee_desc", "Her mødes tre rebbroer.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_stairs", "Lufttrappe" }, { "ls_stairs_desc", "To meter op eller ned. Vend den om for at gå nedad. Nye dæk sættes på i den anden ende, i den nye højde.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_railing", "Rebrækværk" }, { "ls_railing_desc", "Peg på et gulv, så finder det den nærmeste kant. Peg længere inde for at indhegne en del af det.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_windmill", "Vindmølle" }, { "ls_windmill_desc", "Drejer op i vinden. Til pynt.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_cradle_pull", "Vuggen har fat. Slip bare roret" },
                { "ls_planter", "Hængende højbed" }, { "ls_planter_desc", "Plads til fire afgrøder. Plant med kultivatoren. Afgrøder kræver sollys og biomet nedenunder.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_treepot", "Træfundament" }, { "ls_treepot_desc", "En kumme jord med plads til ét træ. Plant et frø med kultivatoren. Meget tung, så få byen i balance først.\n<color=#999999>Uofficiel mod: Airborne Vikings</color>" },
                { "ls_in_balloon", "Den store ballon er i vejen" }, { "ls_no_room", "Der er ikke plads til ballonen. Et andet dæk er i vejen" },
                { "ls_level", "Byen er i balance" }, { "ls_leans", "Byen hælder" }, { "ls_limit", "grænse" },
                { "ls_too_heavy", "Byen hælder for meget. Byg i den modsatte side, eller sæt en løfteballon op" },
                { "ls_n", "mod nord" }, { "ls_ne", "mod nordøst" }, { "ls_e", "mod øst" }, { "ls_se", "mod sydøst" },
                { "ls_s", "mod syd" }, { "ls_sw", "mod sydvest" }, { "ls_w", "mod vest" }, { "ls_nw", "mod nordvest" },
                { "ls_flame", "Evig flamme" }, { "ls_launch", "Slip rebene" }, { "ls_rising", "Stiger..." },
                { "ls_city_blocked", "Fjern først alt, der er bygget på det eller tæt ved" },
                { "ls_post", "Pullert" }, { "ls_moor", "Fortøj nærmeste fartøj" }, { "ls_castoff", "Kast los" }, { "ls_moored", "(fortøjet)" },
                { "ls_dock_none", "Intet fartøj er tæt nok på" }, { "ls_dock_side", "Bring fartøjet hen til siden med pullerterne" }, { "ls_dock_moored", "Fortøjer" },
                { "ls_fire_lift", "Højdebål" }, { "ls_fire_engine", "Motor" },
                { "ls_heat", "Varme" }, { "ls_alt", "Højde" }, { "ls_speed", "Fart" }, { "ls_cold", "for koldt til at flyve" },
                { "ls_ladder", "Rebstige" }, { "ls_wet", "Vådt - tørrer" }, { "ls_returned", "Taget ud:" }, { "ls_moder", "(Moders medvind)" }, { "ls_hold", "Kurvekiste" }, { "ls_add", "Læg på:" }, { "ls_rake", "Tag et stykke ud" },
                { "ls_full", "Bålet er fuldt" }, { "ls_missing", "Du mangler" } });
        }
    }
}
