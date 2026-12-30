// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Valheim deletes pieces it does not know. If the world is opened without the mod, the city goes and the wooden houses on it fall.
    /// So a copy of the city and the craft is saved every time the world is saved. If any of it is missing next time,
    /// the world has been open without the mod, and what is missing is put back, including chests with their contents.
    /// If you remove something yourself while the mod is running, it is gone from the copy too and does not come back.
    /// </summary>
    public class CityBackup : MonoBehaviour
    {
        public struct Entry
        {
            public int prefab;
            public Vector3 pos;
            public byte[] data;
        }

        private const int Version = 1;
        private static readonly AccessTools.FieldRef<ZDOMan, Dictionary<ZDOID, ZDO>> s_all =
            AccessTools.FieldRefAccess<ZDOMan, Dictionary<ZDOID, ZDO>>("m_objectsByID");
        private static int s_restored;
        private static string s_kept = "";
        private float m_timer;

        private static string FilePath
        {
            get
            {
                // A copied world has the same number and often the old name inside the file as well. Then the name of the file itself counts.
                World current = ZNet.World;
                string world = current != null && !string.IsNullOrEmpty(current.m_worldName) ? current.m_worldName : ZNet.instance.GetWorldName();
                foreach (char c in Path.GetInvalidFileNameChars()) world = world.Replace(c, '_');
                // The mod used to be called HearthAirships. Bring the old copies along.
                string folder = Path.Combine(Application.persistentDataPath, "AirborneVikings"), old = Path.Combine(Application.persistentDataPath, "HearthAirships");
                if (!Directory.Exists(folder) && Directory.Exists(old)) Directory.Move(old, folder);
                return Path.Combine(folder,
                    world + "_" + ZNet.instance.GetWorldUID().ToString(System.Globalization.CultureInfo.InvariantCulture) + ".city");
            }
        }

        /// <summary>Are all the mod's pieces registered in the game? Otherwise the copy must be neither used nor overwritten.</summary>
        private static bool Complete()
        {
            if (!Plugin.Complete || ZNetScene.instance == null) return false;
            foreach (string name in Plugin.Names) if (ZNetScene.instance.GetPrefab(name) == null) return false;
            return true;
        }

        private void Update()
        {
            if (s_restored == 0 || Player.m_localPlayer == null) return;
            m_timer += Time.deltaTime;
            if (m_timer < 6f) return;
            Player.m_localPlayer.Message(MessageHud.MessageType.Center, "$ls_restored " + s_restored);
            s_restored = 0;
            m_timer = 0f;
        }

        // ---------- Save ----------

        public static void Save()
        {
            if (!Settings.Backup.Value || ZNet.instance == null || !ZNet.instance.IsServer() || !Complete()) return;
            try
            {
                List<Entry> entries = Collect();
                string path = FilePath;
                if (entries.Count == 0 && !File.Exists(path)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // The copy from the last session is kept as .old
                if (s_kept != path && File.Exists(path)) File.Copy(path, path + ".old", true);
                s_kept = path;

                ZPackage pkg = new ZPackage();
                pkg.Write(Version);
                pkg.Write(ZNet.instance.GetTimeSeconds());
                pkg.Write(entries.Count);
                foreach (Entry e in entries)
                {
                    pkg.Write(e.prefab);
                    pkg.Write(e.pos);
                    pkg.Write(e.data);
                }
                File.WriteAllBytes(path + ".new", pkg.GetArray());
                if (File.Exists(path)) File.Delete(path);
                File.Move(path + ".new", path);
                Plugin.Log.LogInfo("Backup of the sky city: " + entries.Count + " pieces");
            }
            catch (Exception e) { Plugin.Log.LogError("Backup failed: " + e); }
        }

        private static List<Entry> Collect()
        {
            Dictionary<int, bool> ours = new Dictionary<int, bool>(); // prefab -> carries buildings
            foreach (string name in Plugin.Names)
            {
                SkyPiece sky = ZNetScene.instance.GetPrefab(name).GetComponent<SkyPiece>();
                ours[name.GetStableHashCode()] = sky != null && sky.m_size.x > 0f;
            }
            List<Entry> entries = new List<Entry>();
            List<Vector3> beds = new List<Vector3>();
            int bed = "LS_SkyPlanter".GetStableHashCode(), pot = "LS_SkyTreePot".GetStableHashCode(), berry = "LS_SkyBerry".GetStableHashCode();
            Dictionary<long, List<Vector3>> decks = new Dictionary<long, List<Vector3>>();
            Dictionary<ZDOID, ZDO> all = s_all(ZDOMan.instance);
            foreach (ZDO zdo in all.Values)
            {
                bool deck;
                if (!zdo.IsValid() || !ours.TryGetValue(zdo.GetPrefab(), out deck)) continue;
                entries.Add(Pack(zdo));
                if (!deck) continue;
                Vector3 p = zdo.GetPosition();
                if (zdo.GetPrefab() == bed || zdo.GetPrefab() == pot || zdo.GetPrefab() == berry) beds.Add(p);
                long cell = Cell(p.x, p.z);
                List<Vector3> list;
                if (!decks.TryGetValue(cell, out list)) decks[cell] = list = new List<Vector3>();
                list.Add(p);
            }
            if (decks.Count == 0) return entries;

            // Everything players have built on the city
            Dictionary<int, bool> built = new Dictionary<int, bool>();
            foreach (ZDO zdo in all.Values)
            {
                if (!zdo.IsValid()) continue;
                Vector3 p = zdo.GetPosition();
                if (!OnDeck(decks, p)) continue;
                int prefab = zdo.GetPrefab();
                bool piece;
                if (ours.ContainsKey(prefab)) continue;
                if (!built.TryGetValue(prefab, out piece))
                {
                    GameObject go = ZNetScene.instance.GetPrefab(prefab);
                    built[prefab] = piece = go != null && go.GetComponent<Piece>() != null;
                }
                if (piece && zdo.GetLong("creator", 0L) != 0L || InBed(beds, prefab, p)) entries.Add(Pack(zdo));
            }
            return entries;
        }

        /// <summary>Ripe crops and trees are not build pieces, but those in the city's planters must be included too.</summary>
        private static bool InBed(List<Vector3> beds, int prefab, Vector3 p)
        {
            foreach (Vector3 b in beds)
            {
                if (Mathf.Abs(p.x - b.x) > 2.1f || Mathf.Abs(p.z - b.z) > 2.1f || p.y < b.y + 0.2f || p.y > b.y + 1.2f) continue;
                GameObject go = ZNetScene.instance.GetPrefab(prefab);
                return go != null && (go.GetComponent<Pickable>() != null || go.GetComponent<Plant>() != null || go.GetComponent<TreeBase>() != null);
            }
            return false;
        }

        private static Entry Pack(ZDO zdo)
        {
            ZPackage pkg = new ZPackage();
            zdo.Serialize(pkg);
            return new Entry { prefab = zdo.GetPrefab(), pos = zdo.GetPosition(), data = pkg.GetArray() };
        }

        private static long Cell(float x, float z, int dx = 0, int dz = 0)
        {
            return ((long)(Mathf.FloorToInt(x / 16f) + dx) << 32) ^ (uint)(Mathf.FloorToInt(z / 16f) + dz);
        }

        /// <summary>Above one of the city's decks, or right beside it.</summary>
        public static bool OnDeck(Dictionary<long, List<Vector3>> decks, Vector3 p)
        {
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    List<Vector3> list;
                    if (!decks.TryGetValue(Cell(p.x, p.z, dx, dz), out list)) continue;
                    foreach (Vector3 d in list)
                        if (p.y > d.y - 4f && p.y < d.y + 80f && Mathf.Abs(p.x - d.x) < 14f && Mathf.Abs(p.z - d.z) < 14f) return true;
                }
            return false;
        }

        // ---------- Load ----------

        public static void Restore()
        {
            if (!Settings.Backup.Value || ZNet.m_loadError || ZNet.instance == null || !ZNet.instance.IsServer()) return;
            if (!File.Exists(FilePath)) return;
            if (!Complete()) { Plugin.Log.LogWarning("Some pieces are missing from the game, so the backup is left alone"); return; }
            try
            {
                ZPackage pkg = new ZPackage(File.ReadAllBytes(FilePath));
                if (pkg.ReadInt() != Version) return;
                double saved = pkg.ReadDouble();
                List<Entry> entries = new List<Entry>();
                for (int n = pkg.ReadInt(); n > 0; n--)
                    entries.Add(new Entry { prefab = pkg.ReadInt(), pos = pkg.ReadVector3(), data = pkg.ReadByteArray() });

                // An older version of the world was brought back on purpose. It must not get newer pieces.
                if (ZNet.instance.GetTimeSeconds() < saved - 5.0)
                {
                    Plugin.Log.LogInfo("The world is older than the backup, nothing is restored");
                    return;
                }
                Dictionary<int, List<Vector3>> present = new Dictionary<int, List<Vector3>>();
                foreach (Entry e in entries) if (!present.ContainsKey(e.prefab)) present[e.prefab] = new List<Vector3>();
                foreach (ZDO zdo in s_all(ZDOMan.instance).Values)
                {
                    List<Vector3> list;
                    if (present.TryGetValue(zdo.GetPrefab(), out list)) list.Add(zdo.GetPosition());
                }
                List<Entry> missing = Missing(entries, present);
                foreach (Entry e in missing) Create(e);
                s_restored = missing.Count;
                Plugin.Log.LogInfo("Sky city checked: " + entries.Count + " pieces in the backup, " + missing.Count + " were missing and are back");
            }
            catch (Exception e) { Plugin.Log.LogError("Restoring failed: " + e); }
        }

        /// <summary>What is in the copy but not in the world: the same kind of piece in the same place.</summary>
        public static List<Entry> Missing(List<Entry> saved, Dictionary<int, List<Vector3>> present)
        {
            List<Entry> missing = new List<Entry>();
            foreach (Entry e in saved)
            {
                bool found = false;
                foreach (Vector3 p in present[e.prefab])
                    if (Mathf.Abs(p.x - e.pos.x) < 0.1f && Mathf.Abs(p.y - e.pos.y) < 0.1f && Mathf.Abs(p.z - e.pos.z) < 0.1f) { found = true; break; }
                if (!found) missing.Add(e);
            }
            return missing;
        }

        private static void Create(Entry e)
        {
            if (ZNetScene.instance.GetPrefab(e.prefab) == null) return;
            ZDO zdo = ZDOMan.instance.CreateNewZDO(e.pos, e.prefab);
            zdo.Deserialize(new ZPackage(e.data));
            // Connections point to numbers from the last session. Portals find each other again by name.
            ZDOExtraData.ConnectionType link = zdo.GetConnectionType();
            if (link != ZDOExtraData.ConnectionType.None) zdo.SetConnection(link, ZDOID.None);
            zdo.Set("ls_back", 1 + zdo.GetInt("ls_back", 0)); // so it is saved and sent to others
        }
    }

    [HarmonyPatch(typeof(ZDOMan), "PrepareSave")]
    internal static class BackupSavePatch
    {
        private static void Postfix() { CityBackup.Save(); }
    }

    [HarmonyPatch(typeof(ZNet), "ServerLoadWorld")]
    internal static class BackupLoadPatch
    {
        private static void Postfix() { CityBackup.Restore(); }
    }
}
