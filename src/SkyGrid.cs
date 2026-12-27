// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// Et dæk set oppefra. yaw er i grader, hw og hl er halv bredde og længde, y er højden.
    /// sides siger, hvilke sider naboer må sættes på: 1 = højre, 2 = venstre, 4 = forende, 8 = bagende.
    /// </summary>
    public struct Deck
    {
        public float x, z, yaw, hw, hl, y;
        public float rise;  // en trappes forende ligger så meget højere end bagenden
        public float depth; // hvor langt delen rager ned under dækket
        public int sides;
        public float bagLow, bagTop, bagOut; // ballonen over dækket: bund og top over dækket, og hvor langt den når ud over kanten
        public bool middle; // kraftigt fundament: naboer kun midt på hver side, for der er reb i hjørnerne

        public Deck(float x, float z, float yaw, float hw, float hl)
        {
            this.x = x; this.z = z; this.yaw = yaw; this.hw = hw; this.hl = hl;
            y = 0f; rise = 0f; depth = 0f; sides = 15; middle = false; bagLow = bagTop = bagOut = 0f;
        }

        /// <summary>Gangsti med rækværk: kun enderne er åbne.</summary>
        public bool path { get { return (sides & 3) == 0; } set { if (value) sides = 12; } }

        /// <summary>Lodret afstand mellem to dele. 0, hvis de når ind over hinandens højde.</summary>
        public static float Between(Deck a, Deck b) { return Math.Max(0f, Math.Max(a.y - (b.y + b.rise), b.y - (a.y + a.rise))); }

        /// <summary>Lokalt punkt til verden. Samme omdrejning som Unity.</summary>
        public void ToWorld(float lx, float lz, out float wx, out float wz)
        {
            double a = yaw * Math.PI / 180.0;
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            wx = x + lx * c + lz * s;
            wz = z - lx * s + lz * c;
        }

        /// <summary>Overlapper de med mere end slack? Negativ slack fanger også dem, der ligger tæt på.</summary>
        public static bool Overlap(Deck a, Deck b, float slack) { return !Apart(a, b, slack) && !Apart(b, a, slack); }

        /// <summary>Støder ballonen over det ene dæk ind i det andet dæk eller i ballonerne, der hænger under det?</summary>
        public static bool Clash(Deck a, Deck b) { return Pokes(a, b) || Pokes(b, a); }

        private static bool Pokes(Deck low, Deck high)
        {
            if (low.bagTop <= 0f) return false;
            float top = high.y + high.rise + 0.1f - low.y, bottom = high.y - low.y;
            if (top < low.bagLow || bottom - SkyGrid.Headroom > low.bagTop) return false;
            // Selve dækket mod hele ballonen, også der, hvor den når ud over sit eget dæk
            if (bottom - 0.6f < low.bagTop && Overlap(low, high, 0.05f - low.bagOut)) return true;
            // De små balloner under det øverste dæk. En hængebro har ingen.
            return !high.path && Overlap(low, high, 0.05f);
        }

        /// <summary>Vandret afstand fra et punkt til dækkets nærmeste kant. 0 inde på dækket.</summary>
        public float Distance(float px, float pz)
        {
            double a = yaw * Math.PI / 180.0;
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a), dx = px - x, dz = pz - z;
            float lx = Math.Max(0f, Math.Abs(dx * c - dz * s) - hw), lz = Math.Max(0f, Math.Abs(dx * s + dz * c) - hl);
            return (float)Math.Sqrt(lx * lx + lz * lz);
        }

        private static bool Apart(Deck a, Deck b, float slack)
        {
            double r = a.yaw * Math.PI / 180.0, q = (b.yaw - a.yaw) * Math.PI / 180.0;
            float c = (float)Math.Cos(r), s = (float)Math.Sin(r), cq = (float)Math.Abs(Math.Cos(q)), sq = (float)Math.Abs(Math.Sin(q));
            float dx = b.x - a.x, dz = b.z - a.z;
            float lx = Math.Abs(dx * c - dz * s), lz = Math.Abs(dx * s + dz * c);
            return lx > a.hw + b.hw * cq + b.hl * sq - slack || lz > a.hl + b.hw * sq + b.hl * cq - slack;
        }
    }

    public static class SkyGrid
    {
        private const float Magnet = 0.6f, Far = 14f;
        private const int Touching = -1, All = -2;

        /// <summary>Så meget luft skal der være mellem to dæk over hinanden, så ballonerne under det øverste går fri.</summary>
        public const float Headroom = 3.5f;

        /// <summary>
        /// Flytter en ny del ud til den nærmeste ledige kant på de dæk, den ligger inde over eller tæt op ad.
        /// Kanterne flugter i 2 meters gitter. index er det dæk, den hænger på. blocked = der er ingen ledig plads.
        /// </summary>
        /// <param name="face">Delen har en indgang, der altid skal vende ind mod byen.</param>
        public static bool Place(ref Deck piece, IList<Deck> decks, bool face, out int index, out bool blocked)
        {
            index = -1;
            blocked = false;
            bool inside = false;
            foreach (Deck d in decks) if (Level(d, piece) && Deck.Overlap(d, piece, 0.05f)) inside = true;
            // Det dæk, man peger på, kommer først. Så dem, delen rører ved.
            Deck aim = new Deck(piece.x, piece.z, piece.yaw, 0.05f, 0.05f);
            for (int i = 0; i < decks.Count; i++)
                if (Level(decks[i], piece) && Deck.Overlap(decks[i], aim, 0f) && Nearest(ref piece, decks, face, i, float.MaxValue, ref index)) return true;
            if (Nearest(ref piece, decks, face, Touching, float.MaxValue, ref index)) return true;
            // Peger man midt i byen, er alle naboer optaget. Så gælder den nærmeste ledige kant i nærheden.
            if (inside && Nearest(ref piece, decks, face, All, Far * Far, ref index)) return true;
            blocked = inside;
            return false;
        }

        /// <summary>Peger man på dette dæk, eller ligger den nye del i en helt anden højde?</summary>
        private static bool Level(Deck d, Deck piece)
        {
            float over = piece.y - d.y;
            return over > -0.5f && over < 0.5f + piece.depth + d.rise;
        }

        private static bool Nearest(ref Deck piece, IList<Deck> decks, bool face, int only, float best, ref int index)
        {
            Deck found = piece;
            for (int i = 0; i < decks.Count; i++)
            {
                Deck d = decks[i];
                if (only >= 0 ? only != i : !Level(d, piece) || only == Touching && !Deck.Overlap(d, piece, -Magnet)) continue;
                for (int side = 0; side < 4; side++)
                {
                    if ((d.sides & 1 << side) == 0) continue;
                    float reach = side < 2 ? d.hw : d.hl, half = side < 2 ? d.hl : d.hw, sign = side % 2 == 0 ? 1f : -1f;
                    float outward = d.yaw + (side == 0 ? 90f : side == 1 ? -90f : side == 2 ? 0f : 180f);
                    float edge = d.y + (side == 2 ? d.rise : 0f);
                    for (int q = 0; q < 4; q++)
                    {
                        // Hvilken af delens egne sider vender ind mod dækket ved denne drejning?
                        int facing = q == 0 ? 3 : q == 1 ? 0 : q == 2 ? 2 : 1;
                        if ((piece.sides & 1 << facing) == 0) continue;
                        if (face && q != 0 && (piece.rise == 0f || q != 2)) continue;
                        Deck c = piece;
                        c.yaw = outward + q * 90f;
                        float turn = Math.Abs((float)Math.IEEERemainder(c.yaw - piece.yaw, 360.0)) / 90f;
                        // Delen har ingen lukkede sider: spilleren bestemmer drejningen. Ellers vinder den nærmeste, der passer.
                        if (!face && piece.sides == 15 && turn > 0.5001f) continue;
                        c.y = edge - (facing == 2 ? piece.rise : 0f);
                        float along = q % 2 == 0 ? piece.hl : piece.hw, across = q % 2 == 0 ? piece.hw : piece.hl;
                        for (float t = d.middle ? 0f : 2f - half - across; t <= (d.middle ? 0f : half + across - 1.9f); t += 2f)
                        {
                            if (piece.middle && Math.Abs(t) > half + 0.01f) continue;
                            // Et højbed skal ligge an i hele sin længde og ikke stikke ud over hjørnet
                            if (piece.sides == 8 && Math.Abs(t) > Math.Max(0f, half - across) + 0.01f) continue;
                            float at = sign * (reach + along);
                            Try(d, side < 2 ? at : t, side < 2 ? t : at, turn * 0.01f, c, decks, piece, i, ref best, ref found, ref index);
                        }
                    }
                }
            }
            if (index < 0) return false;
            piece = found;
            return true;
        }

        private static void Try(Deck d, float lx, float lz, float cost, Deck c, IList<Deck> decks, Deck wish, int i, ref float best, ref Deck found, ref int index)
        {
            d.ToWorld(lx, lz, out c.x, out c.z);
            cost += (c.x - wish.x) * (c.x - wish.x) + (c.z - wish.z) * (c.z - wish.z);
            if (cost >= best - 0.001f) return;
            foreach (Deck other in decks) if (Deck.Between(other, c) < Headroom && Deck.Overlap(other, c, 0.05f)) return;
            best = cost;
            found = c;
            index = i;
        }

        /// <summary>
        /// Finder den nærmeste frie kant på 2 meter til et rækværk. used er midten af de rækværk, der allerede står der.
        /// Kanter, hvor et andet dæk støder op til, springes over, så man stadig kan gå igennem.
        /// </summary>
        public static bool Edge(float x, float z, float y, IList<Deck> decks, IList<Vector3> used, out Vector3 at, out float yaw)
        {
            at = Vector3.zero;
            yaw = 0f;
            float best = float.MaxValue;
            Deck aim = new Deck(x, z, 0f, 0.05f, 0.05f);
            foreach (Deck d in decks)
            {
                if (d.sides != 15 || Math.Abs(y - d.y) > 0.7f || !Deck.Overlap(d, aim, -0.4f)) continue;
                for (int side = 0; side < 4; side++)
                {
                    float reach = side < 2 ? d.hw : d.hl, half = side < 2 ? d.hl : d.hw, sign = side % 2 == 0 ? 1f : -1f;
                    for (float t = 1f - half; t < half; t += 2f)
                    {
                        if (d.middle && Math.Abs(t) > 1.5f) continue;
                        float px, pz, ox, oz;
                        d.ToWorld(side < 2 ? sign * (reach - 0.08f) : t, side < 2 ? t : sign * (reach - 0.08f), out px, out pz);
                        float cost = (px - x) * (px - x) + (pz - z) * (pz - z);
                        if (cost >= best) continue;
                        d.ToWorld(side < 2 ? sign * (reach + 0.4f) : t, side < 2 ? t : sign * (reach + 0.4f), out ox, out oz);
                        Deck beyond = new Deck(ox, oz, d.yaw, 0.05f, 0.05f);
                        bool taken = false;
                        foreach (Deck o in decks)
                            if ((Math.Abs(o.y - d.y) < 0.5f || Math.Abs(o.y + o.rise - d.y) < 0.5f) && Deck.Overlap(o, beyond, 0f)) { taken = true; break; }
                        if (!taken) foreach (Vector3 u in used)
                            if (Math.Abs(u.x - px) + Math.Abs(u.z - pz) < 0.5f && Math.Abs(u.y - d.y) < 0.5f) { taken = true; break; }
                        if (taken) continue;
                        best = cost;
                        at = new Vector3(px, d.y, pz);
                        yaw = d.yaw + (side == 0 ? 90f : side == 1 ? -90f : side == 2 ? 0f : 180f);
                    }
                }
            }
            return best < float.MaxValue;
        }
    }

    /// <summary>Husker, om en del kræver jord, mens den er ved at blive placeret.</summary>
    public class GroundMemory : MonoBehaviour
    {
        public bool m_only, m_piece, m_cultivated, m_vegetation;
    }

    /// <summary>På et kraftigt fundament må man bygge det, der ellers kræver jord, fx en smelteovn eller et ildsted. Ikke afgrøder.</summary>
    [HarmonyPatch(typeof(Player), "PieceRayTest")]
    internal static class HeavyGroundPatch
    {
        /// <summary>Det højbed, spilleren peger på med en afgrøde.</summary>
        public static SkyPlanter Bed;

        private static void Postfix(Player __instance, GameObject ___m_placementGhost, bool __result, ref Piece piece)
        {
            Bed = null;
            if (___m_placementGhost == null) return;
            Piece ghost = ___m_placementGhost.GetComponent<Piece>();
            if (ghost == null || ghost.GetComponent<SkyPiece>() != null) return;
            GroundMemory memory = ghost.GetComponent<GroundMemory>();
            if (memory == null)
            {
                if (!ghost.m_groundOnly && !ghost.m_groundPiece && !ghost.m_cultivatedGroundOnly && !ghost.m_vegetationGroundOnly) return;
                memory = ___m_placementGhost.AddComponent<GroundMemory>();
                memory.m_only = ghost.m_groundOnly;
                memory.m_piece = ghost.m_groundPiece;
                memory.m_cultivated = ghost.m_cultivatedGroundOnly;
                memory.m_vegetation = ghost.m_vegetationGroundOnly;
            }
            SkyPiece sky = __result && piece != null ? piece.GetComponent<SkyPiece>() : null;
            bool heavy = sky != null && sky.m_heavy;
            SkyPlanter bed = __result && piece != null ? piece.GetComponent<SkyPlanter>() : null;
            if (bed == null && __result && piece != null && piece.GetComponent<Plant>() != null) bed = SkyPlanter.At(piece.transform.position);
            Piece chosen = bed != null ? __instance.GetSelectedPiece() : null;
            if (chosen != null && bed.Accepts(chosen.gameObject)) Bed = bed;
            bool crop = memory.m_cultivated || memory.m_vegetation;
            ghost.m_groundOnly = memory.m_only && Bed == null && (!heavy || crop);
            ghost.m_groundPiece = memory.m_piece && Bed == null && (!heavy || crop);
            ghost.m_cultivatedGroundOnly = memory.m_cultivated && Bed == null;
            ghost.m_vegetationGroundOnly = memory.m_vegetation && Bed == null;
        }
    }

    /// <summary>Byens dele lægger sig altid op ad hinanden og aldrig ind over hinanden. Skift slår det fra som i resten af spillet.</summary>
    [HarmonyPatch(typeof(Player), "UpdatePlacementGhost")]
    internal static class SkyGridPatch
    {
        private static readonly List<Deck> s_decks = new List<Deck>();
        private static readonly List<Vector3> s_rails = new List<Vector3>();
        private static readonly MethodInfo s_players = AccessTools.Method(typeof(Player), "CheckPlacementGhostVSPlayers");

        /// <summary>Et nyt center skal stå frit på jorden og må ikke suges fast til en by, man allerede har.</summary>
        private static void Prefix(GameObject ___m_placementGhost)
        {
            if (___m_placementGhost == null || ___m_placementGhost.GetComponent<SkyAnchor>() == null) return;
            foreach (Transform child in ___m_placementGhost.transform)
                if (child.CompareTag("snappoint")) child.tag = "Untagged";
        }

        private static void Postfix(Player __instance, GameObject ___m_placementGhost, ref Player.PlacementStatus ___m_placementStatus)
        {
            GameObject ghost = ___m_placementGhost;
            if (ghost == null || !ghost.activeSelf) return;
            if (HeavyGroundPatch.Bed != null) { AlignCrop(__instance, ghost, ref ___m_placementStatus); return; }
            if (ghost.GetComponent<SkyRailing>() != null) { AlignRailing(__instance, ghost, ref ___m_placementStatus); return; }
            SkyPiece sky = ghost.GetComponent<SkyPiece>();
            if (sky == null || sky.m_size.x <= 0f || ghost.GetComponent<SkyAnchor>() != null) return;
            Align(__instance, ghost, sky, ref ___m_placementStatus);
            // Byens dele kan kun sættes på en by. På jorden eller frit i luften bliver de røde.
            if (___m_placementStatus == Player.PlacementStatus.Valid && !Attached(sky)) ___m_placementStatus = Player.PlacementStatus.Invalid;
            ghost.GetComponent<Piece>().SetInvalidPlacementHeightlight(___m_placementStatus != Player.PlacementStatus.Valid);
        }

        /// <summary>Rører delen ved et af byens dæk? Elevatoren skal desuden sidde ude på kanten i samme højde, så der er frit ned.</summary>
        public static bool Attached(SkyPiece sky)
        {
            Deck deck = sky.Deck();
            bool edge = sky.GetComponent<SkyElevator>() != null, touches = false;
            foreach (SkyPiece other in SkyPiece.All)
            {
                Deck d = other.Deck();
                float over = Deck.Between(d, deck);
                if (over > SkyBonds.Storey) continue;
                if (edge && Deck.Overlap(d, deck, 0.05f)) return false;
                if (edge && Mathf.Min(Mathf.Abs(d.y - deck.y), Mathf.Abs(d.y + d.rise - deck.y)) > 0.6f) continue;
                if ( Deck.Overlap(d, deck, -SkyBonds.Gap)) touches = true;
            }
            return touches;
        }

        private static void Align(Player player, GameObject ghost, SkyPiece sky, ref Player.PlacementStatus status)
        {
            if (ZInput.GetButton("AltPlace") || ZInput.GetButton("JoyAltPlace")) return;

            Vector3 p = ghost.transform.position;
            s_decks.Clear();
            foreach (SkyPiece other in SkyPiece.All)
            {
                Vector3 o = other.transform.position;
                if (Mathf.Abs(o.y - p.y) > 14f || Mathf.Abs(o.x - p.x) > 24f || Mathf.Abs(o.z - p.z) > 24f) continue;
                s_decks.Add(other.Deck());
            }
            Deck deck = sky.Deck();
            int index;
            bool blocked;
            if (SkyGrid.Place(ref deck, s_decks, sky.m_face, out index, out blocked))
            {
                ghost.transform.position = new Vector3(deck.x, deck.y, deck.z);
                ghost.transform.rotation = Quaternion.Euler(0f, deck.yaw, 0f);
                // Spillet målte mod spilleren på den gamle plads
                if (status == Player.PlacementStatus.BlockedbyPlayer || status == Player.PlacementStatus.Valid)
                    status = s_players != null && (bool)s_players.Invoke(player, null)
                        ? Player.PlacementStatus.BlockedbyPlayer : Player.PlacementStatus.Valid;
            }
            else if (blocked) status = Player.PlacementStatus.MoreSpace;
        }

        /// <summary>Afgrøden sættes på den nærmeste ledige plads i højbedet.</summary>
        private static void AlignCrop(Player player, GameObject ghost, ref Player.PlacementStatus status)
        {
            Vector3 at;
            if (HeavyGroundPatch.Bed.Free(ghost.transform.position, ghost, out at))
            {
                ghost.transform.position = at;
                if (status == Player.PlacementStatus.BlockedbyPlayer || status == Player.PlacementStatus.Valid || status == Player.PlacementStatus.Invalid)
                    status = s_players != null && (bool)s_players.Invoke(player, null)
                        ? Player.PlacementStatus.BlockedbyPlayer : Player.PlacementStatus.Valid;
            }
            else status = Player.PlacementStatus.MoreSpace;
            ghost.GetComponent<Piece>().SetInvalidPlacementHeightlight(status != Player.PlacementStatus.Valid);
        }

        /// <summary>Peger man på et dæk, stiller rækværket sig selv på den nærmeste frie kant.</summary>
        private static void AlignRailing(Player player, GameObject ghost, ref Player.PlacementStatus status)
        {
            if (ZInput.GetButton("AltPlace") || ZInput.GetButton("JoyAltPlace")) return;
            Vector3 p = ghost.transform.position, at;
            s_decks.Clear();
            s_rails.Clear();
            foreach (SkyPiece other in SkyPiece.All)
            {
                Vector3 o = other.transform.position;
                if (Mathf.Abs(o.y - p.y) < 4f && Mathf.Abs(o.x - p.x) < 24f && Mathf.Abs(o.z - p.z) < 24f) s_decks.Add(other.Deck());
            }
            foreach (SkyRailing rail in SkyRailing.All) if (Vector3.Distance(rail.transform.position, p) < 24f) s_rails.Add(rail.transform.position);
            float yaw;
            if (!SkyGrid.Edge(p.x, p.z, p.y, s_decks, s_rails, out at, out yaw)) return;
            ghost.transform.position = at;
            ghost.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (status == Player.PlacementStatus.BlockedbyPlayer || status == Player.PlacementStatus.Valid)
                status = s_players != null && (bool)s_players.Invoke(player, null)
                    ? Player.PlacementStatus.BlockedbyPlayer : Player.PlacementStatus.Valid;
            ghost.GetComponent<Piece>().SetInvalidPlacementHeightlight(status != Player.PlacementStatus.Valid);
        }
    }
}
