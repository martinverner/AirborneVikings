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
    /// A deck seen from above. yaw is in degrees, hw and hl are half the width and length, y is the height.
    /// sides says which sides neighbours may attach to: 1 = right, 2 = left, 4 = front, 8 = back.
    /// </summary>
    public struct Deck
    {
        public float x, z, yaw, hw, hl, y;
        public float rise;  // the front of a stair lies this much higher than the back
        public float depth; // how far the piece reaches below the deck
        public int sides;
        public float bagLow, bagTop, bagOut; // the balloon above the deck: bottom and top above the deck, and how far it reaches out over the edge
        public bool middle; // heavy foundation: neighbours only in the middle of each side, because there are ropes in the corners

        public Deck(float x, float z, float yaw, float hw, float hl)
        {
            this.x = x; this.z = z; this.yaw = yaw; this.hw = hw; this.hl = hl;
            y = 0f; rise = 0f; depth = 0f; sides = 15; middle = false; bagLow = bagTop = bagOut = 0f;
        }

        /// <summary>A walkway with railings: only the ends are open.</summary>
        public bool path { get { return (sides & 3) == 0; } set { if (value) sides = 12; } }

        /// <summary>Vertical distance between two pieces. 0 if their heights overlap.</summary>
        public static float Between(Deck a, Deck b) { return Math.Max(0f, Math.Max(a.y - (b.y + b.rise), b.y - (a.y + a.rise))); }

        /// <summary>Local point to world. The same rotation as Unity.</summary>
        public void ToWorld(float lx, float lz, out float wx, out float wz)
        {
            double a = yaw * Math.PI / 180.0;
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            wx = x + lx * c + lz * s;
            wz = z - lx * s + lz * c;
        }

        /// <summary>Do they overlap by more than slack? A negative slack also catches those that lie close.</summary>
        public static bool Overlap(Deck a, Deck b, float slack) { return !Apart(a, b, slack) && !Apart(b, a, slack); }

        /// <summary>Does the balloon above one deck run into the other deck, or into the balloons hanging under it?</summary>
        public static bool Clash(Deck a, Deck b) { return Pokes(a, b) || Pokes(b, a); }

        private static bool Pokes(Deck low, Deck high)
        {
            if (low.bagTop <= 0f) return false;
            float top = high.y + high.rise + 0.1f - low.y, bottom = high.y - low.y;
            if (top < low.bagLow || bottom - SkyGrid.Headroom > low.bagTop) return false;
            // The deck itself against the whole balloon, also where it reaches out over its own deck
            if (bottom - 0.6f < low.bagTop && Overlap(low, high, 0.05f - low.bagOut)) return true;
            // The small balloons under the upper deck. A suspension bridge has none.
            return !high.path && Overlap(low, high, 0.05f);
        }

        /// <summary>Horizontal distance from a point to the nearest edge of the deck. 0 when on the deck.</summary>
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

        /// <summary>This much air is needed between two decks above each other, so the balloons under the upper one are clear.</summary>
        public const float Headroom = 3.5f;

        /// <summary>
        /// Moves a new piece out to the nearest free edge of the decks it lies over or close to.
        /// The edges line up in a 2 metre grid. index is the deck it hangs on. blocked = there is no free place.
        /// </summary>
        /// <param name="face">The piece has an entrance that must always face in towards the city.</param>
        public static bool Place(ref Deck piece, IList<Deck> decks, bool face, out int index, out bool blocked)
        {
            index = -1;
            blocked = false;
            bool inside = false;
            foreach (Deck d in decks) if (Level(d, piece) && Deck.Overlap(d, piece, 0.05f)) inside = true;
            // The deck you point at comes first. Then those the piece touches.
            Deck aim = new Deck(piece.x, piece.z, piece.yaw, 0.05f, 0.05f);
            for (int i = 0; i < decks.Count; i++)
                if (Level(decks[i], piece) && Deck.Overlap(decks[i], aim, 0f) && Nearest(ref piece, decks, face, i, float.MaxValue, ref index)) return true;
            if (Nearest(ref piece, decks, face, Touching, float.MaxValue, ref index)) return true;
            // If you point at the middle of the city, all neighbours are taken. Then the nearest free edge in the area counts.
            if (inside && Nearest(ref piece, decks, face, All, Far * Far, ref index)) return true;
            blocked = inside;
            return false;
        }

        /// <summary>Are you pointing at this deck, or is the new piece at a completely different height?</summary>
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
                        // Which of the piece's own sides faces the deck at this rotation?
                        int facing = q == 0 ? 3 : q == 1 ? 0 : q == 2 ? 2 : 1;
                        if ((piece.sides & 1 << facing) == 0) continue;
                        if (face && q != 0 && (piece.rise == 0f || q != 2)) continue;
                        Deck c = piece;
                        c.yaw = outward + q * 90f;
                        float turn = Math.Abs((float)Math.IEEERemainder(c.yaw - piece.yaw, 360.0)) / 90f;
                        // The piece has no closed sides: the player decides the rotation. Otherwise the nearest one that fits wins.
                        if (!face && piece.sides == 15 && turn > 0.5001f) continue;
                        c.y = edge - (facing == 2 ? piece.rise : 0f);
                        float along = q % 2 == 0 ? piece.hl : piece.hw, across = q % 2 == 0 ? piece.hw : piece.hl;
                        for (float t = d.middle ? 0f : 2f - half - across; t <= (d.middle ? 0f : half + across - 1.9f); t += 2f)
                        {
                            if (piece.middle && Math.Abs(t) > half + 0.01f) continue;
                            // A planter must lie against the edge along its whole length and not stick out past the corner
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
        /// Finds the nearest place for a railing of 2 metres. used is the middle of the railings already there.
        /// A free edge comes first. Edges where another deck adjoins are only used with inside = true, together with the lines
        /// of the grid on the deck itself, so you can also fence in a pen in the middle of a floor.
        /// </summary>
        public static bool Edge(float x, float z, float y, IList<Deck> decks, IList<Vector3> used, out Vector3 at, out float yaw, bool inside = false)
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
                    for (float line = reach; line > (inside ? -0.01f : reach - 0.01f); line -= 2f)
                        for (float t = 1f - half; t < half; t += 2f)
                        {
                            if (d.middle && line == reach && Math.Abs(t) > 1.5f) continue;
                            float px, pz, ox, oz;
                            bool free = line == reach;
                            if (free)
                            {
                                d.ToWorld(side < 2 ? sign * (reach + 0.4f) : t, side < 2 ? t : sign * (reach + 0.4f), out ox, out oz);
                                Deck beyond = new Deck(ox, oz, d.yaw, 0.05f, 0.05f);
                                foreach (Deck o in decks)
                                    if ((Math.Abs(o.y - d.y) < 0.5f || Math.Abs(o.y + o.rise - d.y) < 0.5f) && Deck.Overlap(o, beyond, 0f)) { free = false; break; }
                                if (!free && !inside) continue;
                            }
                            float off = free ? line - 0.08f : line;
                            d.ToWorld(side < 2 ? sign * off : t, side < 2 ? t : sign * off, out px, out pz);
                            float cost = (float)Math.Sqrt((px - x) * (px - x) + (pz - z) * (pz - z)) - (free ? 0.35f : 0f);
                            if (cost >= best) continue;
                            bool taken = false;
                            foreach (Vector3 u in used)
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

    /// <summary>Remembers whether a piece needs ground while it is being placed.</summary>
    public class GroundMemory : MonoBehaviour
    {
        public bool m_only, m_piece, m_cultivated, m_vegetation;
    }

    /// <summary>On a heavy foundation you may build what otherwise needs the ground, e.g. a smelter or a hearth. Not crops.</summary>
    [HarmonyPatch(typeof(Player), "PieceRayTest")]
    internal static class HeavyGroundPatch
    {
        /// <summary>The planter the player points at with a crop.</summary>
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
                if (!ghost.m_groundOnly && !ghost.m_groundPiece && !ghost.m_cultivatedGroundOnly && !ghost.m_vegetationGroundOnly
                    && ghost.GetComponent<Pickable>() == null) return;
                memory = ___m_placementGhost.AddComponent<GroundMemory>();
                memory.m_only = ghost.m_groundOnly;
                memory.m_piece = ghost.m_groundPiece;
                memory.m_cultivated = ghost.m_cultivatedGroundOnly;
                memory.m_vegetation = ghost.m_vegetationGroundOnly;
            }
            SkyPiece sky = __result && piece != null ? piece.GetComponent<SkyPiece>() : null;
            bool heavy = sky != null && sky.m_heavy;
            SkyPlanter bed = __result && piece != null ? piece.GetComponent<SkyPlanter>() : null;
            if (bed == null && __result && piece != null && (piece.GetComponent<Plant>() != null || piece.GetComponent<Pickable>() != null)) bed = SkyPlanter.At(piece.transform.position);
            Piece chosen = bed != null ? __instance.GetSelectedPiece() : null;
            if (chosen != null && bed.Accepts(chosen.gameObject)) Bed = bed;
            bool crop = memory.m_cultivated || memory.m_vegetation;
            ghost.m_groundOnly = memory.m_only && Bed == null && (!heavy || crop);
            ghost.m_groundPiece = memory.m_piece && Bed == null && (!heavy || crop);
            ghost.m_cultivatedGroundOnly = memory.m_cultivated && Bed == null;
            ghost.m_vegetationGroundOnly = memory.m_vegetation && Bed == null;
        }
    }

    /// <summary>The city's pieces always line up against each other and never overlap. Shift turns it off, as in the rest of the game.</summary>
    [HarmonyPatch(typeof(Player), "UpdatePlacementGhost")]
    internal static class SkyGridPatch
    {
        private static readonly List<Deck> s_decks = new List<Deck>();
        private static readonly List<Vector3> s_rails = new List<Vector3>();
        private static readonly MethodInfo s_players = AccessTools.Method(typeof(Player), "CheckPlacementGhostVSPlayers");

        /// <summary>A new centre must stand free on the ground and must not be drawn to a city you already have.</summary>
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
            // The city's pieces can only be attached to a city. On the ground or free in the air they turn red.
            if (___m_placementStatus == Player.PlacementStatus.Valid && !Attached(sky)) ___m_placementStatus = Player.PlacementStatus.Invalid;
            ghost.GetComponent<Piece>().SetInvalidPlacementHeightlight(___m_placementStatus != Player.PlacementStatus.Valid);
        }

        /// <summary>Does the piece touch one of the city's decks? The elevator must also sit out on the edge at the same height, so the way down is clear.</summary>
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
                // The game measured against the player at the old position
                if (status == Player.PlacementStatus.BlockedbyPlayer || status == Player.PlacementStatus.Valid)
                    status = s_players != null && (bool)s_players.Invoke(player, null)
                        ? Player.PlacementStatus.BlockedbyPlayer : Player.PlacementStatus.Valid;
            }
            else if (blocked) status = Player.PlacementStatus.MoreSpace;
        }

        /// <summary>The crop is placed on the nearest free spot in the planter.</summary>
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

        private static readonly List<Piece> s_floors = new List<Piece>();
        private static readonly Dictionary<string, Vector3> s_shapes = new Dictionary<string, Vector3>();

        /// <summary>Is this an ordinary floor? Then its snap points lie in the corners of a level square of at least two metres.</summary>
        private static bool Floor(Piece piece, out Deck deck)
        {
            Transform root = piece.transform;
            deck = new Deck(root.position.x, root.position.z, root.eulerAngles.y, 0f, 0f);
            if (piece.GetComponent<SkyPiece>() != null || root.up.y < 0.99f) return false;
            Vector3 size; // half the width, the height of the surface, half the length
            if (!s_shapes.TryGetValue(piece.name, out size))
            {
                float top = float.MinValue;
                List<Vector3> corners = new List<Vector3>();
                foreach (Transform t in root) if (t.CompareTag("snappoint")) { corners.Add(t.localPosition); top = Mathf.Max(top, t.localPosition.y); }
                float x0 = 0f, x1 = 0f, z0 = 0f, z1 = 0f;
                int level = 0;
                foreach (Vector3 c in corners)
                {
                    if (c.y < top - 0.02f) continue;
                    level++;
                    x0 = Mathf.Min(x0, c.x); x1 = Mathf.Max(x1, c.x); z0 = Mathf.Min(z0, c.z); z1 = Mathf.Max(z1, c.z);
                }
                bool square = level >= 4 && x1 - x0 > 1.9f && z1 - z0 > 1.9f && Mathf.Abs(x0 + x1) < 0.05f && Mathf.Abs(z0 + z1) < 0.05f;
                s_shapes[piece.name] = size = square ? new Vector3(x1, top, z1) : Vector3.zero;
            }
            if (size.x <= 0f) return false;
            deck.hw = size.x;
            deck.hl = size.z;
            deck.y = root.position.y + size.y;
            return true;
        }

        private static void Tag(GameObject ghost, bool on)
        {
            foreach (Transform t in ghost.transform)
                if (t.name.StartsWith("$hud_snappoint")) t.tag = on ? "snappoint" : "Untagged";
        }

        /// <summary>If you point at a floor, the railing places itself on the nearest edge, or on a line of the grid.</summary>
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
            s_floors.Clear();
            Piece.GetAllPiecesInRadius(p, 6f, s_floors);
            foreach (Piece floor in s_floors)
            {
                Deck deck;
                if (Floor(floor, out deck)) s_decks.Add(deck);
            }
            // Without a floor here, the ends of the railing snap like any other piece
            Tag(ghost, !SkyGrid.Edge(p.x, p.z, p.y, s_decks, s_rails, out at, out yaw, true));
            if (at == Vector3.zero) return;
            ghost.transform.position = at;
            ghost.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (status == Player.PlacementStatus.BlockedbyPlayer || status == Player.PlacementStatus.Valid)
                status = s_players != null && (bool)s_players.Invoke(player, null)
                    ? Player.PlacementStatus.BlockedbyPlayer : Player.PlacementStatus.Valid;
            ghost.GetComponent<Piece>().SetInvalidPlacementHeightlight(status != Player.PlacementStatus.Valid);
        }
    }
}
