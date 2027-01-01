// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System;
using BepInEx.Configuration;
using UnityEngine;

namespace AirborneVikings
{
    public static class Settings
    {
        public static ConfigEntry<string> LiftFuel, EngineFuel;
        public static ConfigEntry<int> MaxFuel;
        public static ConfigEntry<float> LiftBurn, EngineBurn, HeatSeconds, DrySeconds, WaterHeight;
        public static ConfigEntry<float> HeavyMaxAlt, HeavySpeed, WreckDistance, WreckGap, LogChance;
        public static ConfigEntry<float> GlideSpeed, GlideSink, HangCruise;
        public static ConfigEntry<bool> Wrecks, KeepAnimals, GlideFov;
        public static ConfigEntry<float> BerryTime;
        public static ConfigEntry<int> BerryCost;
        public static ConfigEntry<float> BalloonMaxAlt, AirshipMaxAlt, MaxClimb, MaxSink;
        public static ConfigEntry<float> BalloonWind, AirshipWind, AirshipDrift, AirshipSpeed, AirshipBoatSpeed, AirshipTurn, ModerSpeed;
        public static ConfigEntry<Vector3> BalloonFirePos, AirshipFirePos, AirshipEnginePos;
        public static ConfigEntry<float> CityHeight, BalanceStrength, BalanceLimit, LooseSeconds, CenterDistance, LanternStrength, LanternFlicker, ElevatorHold, PocketSeconds, PocketFall;
        public static ConfigEntry<bool> LooseFall;
        public static ConfigEntry<BalanceMode> Balance;
        public static ConfigEntry<bool> CameraTilt, SafeCradle, Backup, Lanterns, Birds;

        public static void Bind(ConfigFile c)
        {
            const string fire = "1 - Fires", fly = "2 - Flight", place = "3 - Placement";
            LiftFuel = Text(c, fire, "Lift fuel", "Wood", "Prefab name of the fuel for the lift fire");
            EngineFuel = Text(c, fire, "Engine fuel", "Coal", "Prefab name of the fuel for the airship engine");
            MaxFuel = Num(c, fire, "Fuel capacity", 10, 1, 50, "How many pieces of fuel one fire can hold");
            LiftBurn = Num(c, fire, "Seconds per lift fuel", 60f, 5f, 3600f, "Burn time of one piece in the lift fire");
            EngineBurn = Num(c, fire, "Seconds per engine fuel", 90f, 5f, 3600f, "Burn time of one piece at full throttle");
            HeatSeconds = Num(c, fire, "Heat-up time", 30f, 5f, 300f, "Seconds from cold to full heat");
            DrySeconds = Num(c, fire, "Drying time", 10f, 1f, 120f, "Seconds without water before a doused fire lights again");
            WaterHeight = Num(c, fire, "Dousing water height", 0.7f, 0.2f, 3f, "Metres above the deck. The rim and the gunwale are about 0.7 to 0.9");
            BalloonMaxAlt = Num(c, fly, "Balloon max altitude", 120f, 10f, 300f, "Metres above ground or water with a full fire");
            AirshipMaxAlt = Num(c, fly, "Airship max altitude", 100f, 10f, 300f, "Metres above ground or water with a full fire");
            HeavyMaxAlt = Num(c, fly, "Heavy airship max altitude", 90f, 10f, 300f, "Metres above ground or water with both lift fires full");
            // New names in 0.25, when the ships became 30% slower: the old numbers are saved on every machine
            HeavySpeed = Num(c, fly, "Heavy airship speed", 6.3f, 1f, 25f, "m/s with a hot engine in the highest gear");
            MaxClimb = Num(c, fly, "Climb speed", 4f, 0.5f, 10f, "m/s");
            MaxSink = Num(c, fly, "Sink speed", 3f, 0.5f, 6f, "m/s. Slows down by itself near the surface");
            BalloonWind = Num(c, fly, "Balloon wind speed", 9f, 0f, 20f, "m/s in the strongest wind");
            AirshipWind = Num(c, fly, "Airship wind drift, engine hot", 1.5f, 0f, 10f, "m/s in the strongest wind");
            AirshipDrift = Num(c, fly, "Airship wind drift, engine cold", 3f, 0f, 10f, "m/s in the strongest wind");
            AirshipSpeed = Num(c, fly, "Airship speed", 8.4f, 1f, 25f, "m/s with a hot engine in the highest gear");
            AirshipBoatSpeed = Num(c, fly, "Airship speed on water", 8f, 0f, 20f, "m/s with a hot engine in the highest gear, when the lift fire is out and the ship floats");
            AirshipTurn = Num(c, fly, "Airship turn rate", 25f, 5f, 60f, "Degrees per second at full rudder");
            ModerSpeed = Num(c, fly, "Moder speed for the airships", 2f, 1f, 4f, "How many times faster the airships fly with Moder's power, no matter how the wind blows. On the water they get half of the extra speed");
            CityHeight = Num(c, "4 - Sky city", "Height", 60f, 20f, 200f, "Metres above the sea. Every sky centre rises to the same height, so cities can be joined");
            Balance = Any(c, "4 - Sky city", "Balance", BalanceMode.LimitBuilding, null,
                "Off: none. Mild: the city leans. LimitBuilding: also refuses pieces that make a bad lean worse. Collapse: also drops the outermost piece now and then");
            BalanceLimit = Num(c, "4 - Sky city", "Balance limit", 5f, 1f, 8f, "Degrees of lean before LimitBuilding and Collapse react");
            BalanceStrength = Num(c, "4 - Sky city", "Balance strength", 1f, 0.1f, 5f, "Higher makes the city lean more easily");
            ElevatorHold = Num(c, "4 - Sky city", "Elevator wait", 60f, 10f, 3600f, "Seconds the basket stays at the city before it sinks by itself");
            PocketSeconds = Num(c, "4 - Sky city", "Small balloon time", 60f, 10f, 600f, "Seconds a balloon from the balloon blower lasts. It never runs out while you are in the air");
            PocketFall = Num(c, "4 - Sky city", "Small balloon sink speed", 3f, 1f, 8f, "m/s");
            GlideSpeed = Num(c, "4 - Sky city", "Paraglider speed", 10f, 4f, 25f, "m/s when gliding level. Diving is faster");
            GlideSink = Num(c, "4 - Sky city", "Paraglider sink speed", 1.8f, 0.5f, 6f, "m/s when gliding level");
            HangCruise = Num(c, "4 - Sky city", "Hang glider cruising speed", 15f, 10f, 25f, "m/s on the longest glide. It dives up to twice as fast");
            GlideFov = c.Bind("4 - Sky city", "Hang glider wide view", true, new ConfigDescription("The picture widens with the speed of the hang glider. Only affects your own screen. Turn it off if it makes you dizzy"));
            KeepAnimals = Any(c, "4 - Sky city", "Animals stay in the city", true, null, "Animals that can be tamed turn at the edge of the sky city, and are put back if they fall over it");
            CenterDistance = Num(c, "4 - Sky city", "Distance between sky centres", 56f, 8f, 300f, "Metres. The great balloons are 52 m wide, so less than that lets them overlap");
            LooseFall = Any(c, "4 - Sky city", "Loose pieces fall", true, null, "Sky pieces that are no longer connected to a sky centre turn red and break");
            LooseSeconds = Num(c, "4 - Sky city", "Loose piece time", 120f, 10f, 1800f, "Seconds before a loose piece breaks");
            SafeCradle = Any(c, "4 - Sky city", "Unbreakable cradle", false, null, "An airship lying in a cradle takes no damage, and neither does the cradle"); // called Safe cradle and on until 0.24
            Backup = c.Bind("5 - Safety", "Backup and restore", true, new ConfigDescription("Keeps a copy of the city and the craft with every world save, and puts back what Valheim deletes if the world is opened without the mod. Used by the server or host"));
            Lanterns = c.Bind("4 - Sky city", "Lanterns", true, new ConfigDescription("Lights the balloons above the decks at night. Only affects your own screen"));
            LanternStrength = c.Bind("4 - Sky city", "Lantern brightness", 1f, new ConfigDescription("Glow of the balloons at night. Only affects your own screen", new AcceptableValueRange<float>(0.1f, 3f)));
            LanternFlicker = c.Bind("4 - Sky city", "Lantern flicker", 0.6f, new ConfigDescription("How much the lanterns waver like a fire. 0 = steady light. Only affects your own screen, and works while you play", new AcceptableValueRange<float>(0f, 1f)));
            Birds = c.Bind("4 - Sky city", "Birds", true, new ConfigDescription("Birds circle the great balloon by day. Only affects your own screen"));
            CameraTilt = c.Bind("4 - Sky city", "Camera tilt", true, new ConfigDescription("Tilts your own camera while you stand in a leaning city. Turn it off if it makes you dizzy"));
            Wrecks = Any(c, "6 - World", "Airship wrecks", true, null, "Places airship wrecks around the world, also in areas you have already explored");
            WreckGap = Num(c, "6 - World", "Least distance between wrecks", 600f, 0f, 3000f, "Metres. Of wrecks that would lie closer than this, only one is there. Wrecks that have already turned up stay");
            WreckDistance = Num(c, "6 - World", "Wreck spacing", 700f, 300f, 3000f, "Metres. One wreck at most in each square of this size. Changing it in a world in use moves the wrecks you have not found yet");
            LogChance = Num(c, "6 - World", "Logbook in chests", 0.07f, 0f, 1f, "Chance that a chest out in the world holds a logbook that marks a wreck. Only counts for chests nobody has come near yet");
            BerryTime = Num(c, "4 - Sky city", "Berry time", 75f, 1f, 600f, "Minutes before a bush in the berry planter bears fruit. The crops of the game take 67 to 83, wild bushes 300");
            BerryCost = Num(c, "4 - Sky city", "Berries per bush", 5, 1, 50, "How many berries it takes to plant a bush in the berry planter");
            const string p = "Position on the deck (x = sideways, z = forward). Used when a craft is loaded.";
            BalloonFirePos = Any(c, place, "Balloon fire", new Vector3(0f, 0f, 0f), null, p);
            AirshipFirePos = Any(c, place, "Airship lift fire", new Vector3(0f, 0f, 0.15f), null, p);
            AirshipEnginePos = Any(c, place, "Airship engine fire", new Vector3(0f, 0f, -1.7f), null, p);
        }

        private static ConfigEntry<string> Text(ConfigFile c, string section, string key, string value, string text)
        {
            return Any(c, section, key, value, null, text);
        }

        private static ConfigEntry<T> Num<T>(ConfigFile c, string section, string key, T value, T min, T max, string text)
            where T : IComparable
        {
            return Any(c, section, key, value, new AcceptableValueRange<T>(min, max), text);
        }

        private static ConfigEntry<T> Any<T>(ConfigFile c, string section, string key, T value, AcceptableValueBase range, string text)
        {
            // IsAdminOnly: Jotunn lets the server's values apply to all players.
            return c.Bind(section, key, value, new ConfigDescription(text, range,
                new ConfigurationManagerAttributes { IsAdminOnly = true }));
        }
    }
}
