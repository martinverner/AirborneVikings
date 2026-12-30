// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    public enum BalanceMode { Off, Mild, LimitBuilding, Collapse }

    /// <summary>How one of the mod's own pieces counts in the balance.</summary>
    public class SkyPiece : MonoBehaviour
    {
        public float m_factor = 0.4f; // carries part of its own weight
        public float m_lift;          // pulls upwards
        public Vector2 m_size;        // the size of the deck. 0 = no deck to put other decks up against
        public bool m_heavy;          // heavy foundation: carries everything that stands on it
        public int m_sides = 15;      // which sides neighbours may attach to, see Deck
        public float m_rise;          // the rise of the stairs
        public bool m_face;           // has an entrance that must face the city
        public float m_depth;         // how far the piece reaches below the deck

        public Vector3 m_bag;         // the balloon above the deck: bottom, top and how far it reaches out over the edge

        public static readonly List<SkyPiece> All = new List<SkyPiece>();

        private void Awake()
        {
            ZNetView nview = GetComponent<ZNetView>();
            if (m_size.x > 0f && nview != null && nview.IsValid() && nview.GetZDO() != null) All.Add(this);
        }

        private void OnDestroy() { All.Remove(this); }

        public Deck Deck()
        {
            Vector3 p = transform.position;
            return new Deck(p.x, p.z, transform.eulerAngles.y, m_size.x * 0.5f, m_size.y * 0.5f) { y = p.y, rise = m_rise, depth = m_depth, sides = m_sides, middle = m_heavy, bagLow = m_bag.x, bagTop = m_bag.y, bagOut = m_bag.z };
        }
    }

    /// <summary>
    /// The balance of the city. Each piece weighs what its materials weigh, and pulls harder the further it stands from
    /// the centre. The pieces never move. The lean is shown with the centre balloon, the camera and a slight slide.
    /// </summary>
    public class SkyBalance : MonoBehaviour
    {
        public const float Radius = 96f;
        public static readonly List<SkyBalance> All = new List<SkyBalance>();
        private static readonly List<Piece> s_pieces = new List<Piece>();
        private static readonly Dictionary<string, float> s_weights = new Dictionary<string, float>();

        public Transform m_lean;

        private SkyAnchor m_anchor;
        private float m_timer = 9f, m_mx, m_mz, m_total, m_angle, m_shown, m_overload;
        private Vector3 m_dir = Vector3.forward;

        public float Angle { get { return m_shown; } }
        public Vector3 Direction { get { return m_dir; } }

        private void Awake()
        {
            m_anchor = GetComponent<SkyAnchor>();
            if (m_anchor != null && m_anchor.Ready()) All.Add(this);
        }

        private void OnDestroy() { All.Remove(this); }

        private static bool On { get { return Settings.Balance.Value != BalanceMode.Off; } }

        /// <summary>The city a point belongs to: the nearest centre that is up.</summary>
        public static SkyBalance CityAt(Vector3 p)
        {
            SkyBalance best = null;
            float bestDistance = Radius;
            foreach (SkyBalance city in All)
            {
                if (city.m_anchor.OnGround || city.m_anchor.Rising || p.y < city.transform.position.y - 12f) continue;
                float d = Vector3.Distance(p, city.transform.position);
                if (d < bestDistance) { best = city; bestDistance = d; }
            }
            return best;
        }

        /// <summary>Is there a centre on the ground right here? Then the piece would be left behind when it takes off.</summary>
        public static bool GroundedNear(Vector3 p)
        {
            foreach (SkyBalance city in All)
                if (city.m_anchor.OnGround && Vector3.Distance(p, city.transform.position) < 14f) return true;
            return false;
        }

        public static float Weight(Piece piece)
        {
            float w;
            if (s_weights.TryGetValue(piece.m_name, out w)) return w;
            w = 0f;
            foreach (Piece.Requirement r in piece.m_resources)
                if (r.m_resItem != null) w += r.m_amount * r.m_resItem.m_itemData.m_shared.m_weight;
            SkyPiece sky = piece.GetComponent<SkyPiece>();
            if (sky != null) w = w * sky.m_factor - sky.m_lift;
            s_weights[piece.m_name] = w;
            return w;
        }

        private void Update()
        {
            m_timer += Time.deltaTime;
            if (m_timer > 2f)
            {
                m_timer = 0f;
                Measure();
            }
            m_shown = Mathf.MoveTowards(m_shown, On ? m_angle : 0f, Time.deltaTime * 1.5f);
            if (m_lean != null) m_lean.rotation = Tilt(m_shown * 0.6f, m_dir) * transform.rotation;
        }

        public static Quaternion Tilt(float degrees, Vector3 dir)
        {
            return Quaternion.AngleAxis(degrees, Vector3.Cross(Vector3.up, dir));
        }

        private void Measure()
        {
            m_mx = m_mz = m_total = 0f;
            if (!On || m_anchor.OnGround || m_anchor.Rising) { m_angle = 0f; return; }
            s_pieces.Clear();
            Piece.GetAllPiecesInRadius(transform.position, Radius, s_pieces);
            Piece outer = null;
            float outerPull = 0f;
            foreach (Piece piece in s_pieces)
            {
                if (piece.gameObject == gameObject || CityAt(piece.transform.position) != this) continue;
                if (OnHeavy(piece.transform.position)) continue;
                float w = Weight(piece);
                Vector3 d = piece.transform.position - transform.position;
                m_mx += w * d.x;
                m_mz += w * d.z;
                m_total += Mathf.Max(0f, w); // lift does not make the city easier to tip
                SkyDock dock = piece.GetComponent<SkyDock>();
                if (dock != null && dock.Guest() != null || piece.GetComponent<SkyElevator>() != null) continue; // never falls off with a ship in it
                float pull = w > 0f ? Vector3.Dot(d, m_dir) : 0f;
                if (pull > outerPull) { outerPull = pull; outer = piece; }
            }
            m_angle = FlightModel.Lean(m_mx, m_mz, m_total, Settings.BalanceStrength.Value);
            Vector3 dir = new Vector3(m_mx, 0f, m_mz);
            if (dir.magnitude > 1f) m_dir = dir.normalized;
            Collapse(outer);
        }

        /// <summary>Only in the hard setting: after a minute of overload the outermost piece falls off every 20 seconds.</summary>
        private void Collapse(Piece outer)
        {
            if (Settings.Balance.Value != BalanceMode.Collapse || m_angle <= Settings.BalanceLimit.Value) { m_overload = 0f; return; }
            m_overload += 2f;
            if (m_overload < 60f || outer == null || !GetComponent<ZNetView>().IsOwner()) return;
            m_overload = 40f;
            WearNTear wear = outer.GetComponent<WearNTear>();
            if (wear != null) wear.Remove(false);
        }

        /// <summary>No, if the city is past the limit and the new piece makes it worse.</summary>
        public bool Allows(Piece piece, Vector3 at)
        {
            if (Settings.Balance.Value != BalanceMode.LimitBuilding && Settings.Balance.Value != BalanceMode.Collapse) return true;
            Measure();
            float w = Weight(piece);
            if (OnHeavy(at) || piece.GetComponent<SkyPiece>() != null && piece.GetComponent<SkyPiece>().m_heavy) return true;
            if (w <= 5f) return true; // a lift balloon must never be refused, and a carrot does not tip a city
            Vector3 d = at - transform.position;
            float after = FlightModel.Lean(m_mx + w * d.x, m_mz + w * d.z, m_total + w, Settings.BalanceStrength.Value);
            return after <= Settings.BalanceLimit.Value || after <= m_angle + 0.001f;
        }

        /// <summary>Does anything hang on the balloon: decks in the city, or something built on the centre's own deck?</summary>
        public bool Carrying()
        {
            if (m_anchor.OnGround) return false;
            foreach (SkyPiece sky in SkyPiece.All)
                if (sky.gameObject != gameObject && sky.GetComponent<SkyAnchor>() == null && CityAt(sky.transform.position) == this) return true;
            s_pieces.Clear();
            Piece.GetAllPiecesInRadius(transform.position, 14f, s_pieces);
            foreach (Piece piece in s_pieces)
            {
                if (piece.gameObject == gameObject || piece.GetComponent<Aircraft>() != null || piece.GetComponent<SkyAnchor>() != null) continue;
                Vector3 p = transform.InverseTransformPoint(piece.transform.position);
                if (Mathf.Abs(p.x) < 4.3f && Mathf.Abs(p.z) < 4.3f && p.y > -1.5f && p.y < 12f) return true;
            }
            return false;
        }

        /// <summary>Does it stand on a heavy foundation? Then the corner balloons lift it, and it does not count in the balance.</summary>
        public static bool OnHeavy(Vector3 p)
        {
            foreach (SkyPiece sky in SkyPiece.All)
            {
                if (!sky.m_heavy) continue;
                Vector3 q = sky.transform.InverseTransformPoint(p);
                if (Mathf.Abs(q.x) < sky.m_size.x * 0.5f + 0.1f && Mathf.Abs(q.z) < sky.m_size.y * 0.5f + 0.1f && q.y > -0.5f && q.y < 25f) return true;
            }
            return false;
        }

        public string StatusText()
        {
            if (!On || m_anchor.OnGround || m_anchor.Rising) return "";
            if (m_angle < 0.5f) return "\n$ls_level";
            string[] names = { "$ls_n", "$ls_ne", "$ls_e", "$ls_se", "$ls_s", "$ls_sw", "$ls_w", "$ls_nw" };
            int i = Mathf.RoundToInt(Mathf.Atan2(m_dir.x, m_dir.z) * Mathf.Rad2Deg / 45f);
            string s = "\n$ls_leans " + m_angle.ToString("0.0") + "° " + names[(i + 8) % 8];
            if (m_angle > Settings.BalanceLimit.Value) s = "<color=#ff9a4a>" + s + "</color>";
            return s + "  ($ls_limit " + Settings.BalanceLimit.Value.ToString("0.0") + "°)";
        }
    }

    /// <summary>What the local player feels of the lean.</summary>
    public class BalanceFeel : MonoBehaviour
    {
        private static float s_angle;
        private static Vector3 s_dir = Vector3.forward;
        private float m_timer, m_away;
        private SkyBalance m_city;
        private SkyElevator m_lift;
        private int m_mask;

        private void Update()
        {
            m_timer += Time.deltaTime;
            if (m_timer > 0.25f) { FindCity(m_timer); m_timer = 0f; }
            float want = m_city != null ? m_city.Angle : 0f;
            // The basket of an elevator hangs on the city. The lean fades on the way down and is gone well before the ground.
            if (m_lift != null) want *= 1f - Mathf.Clamp01((m_lift.Deck.y - m_lift.m_car.position.y - 1f) / 15f);
            s_angle = Mathf.MoveTowards(s_angle, want, Time.deltaTime * 4f);
            if (m_city != null && s_angle < 0.2f) s_dir = m_city.Direction;
            else if (m_city != null) s_dir = Vector3.Slerp(s_dir, m_city.Direction, Time.deltaTime).normalized;
        }

        /// <summary>Only when you stand on the city, not when you fly past. A jump of less than a second counts.</summary>
        private void FindCity(float dt)
        {
            Player p = Player.m_localPlayer;
            if (m_mask == 0) m_mask = LayerMask.GetMask("piece", "vehicle");
            RaycastHit hit;
            if (p != null && SkyBalance.All.Count > 0
                && Physics.Raycast(p.transform.position + Vector3.up * 0.5f, Vector3.down, out hit, 3f, m_mask) && Belongs(hit.collider))
            {
                m_city = SkyBalance.CityAt(m_lift != null ? m_lift.transform.position : p.transform.position);
                m_away = 0f;
                return;
            }
            m_away += dt;
            if (p == null || m_away > 1f) { m_city = null; m_lift = null; }
        }

        /// <summary>Is this a part of the city? Also the basket of an elevator, a moored ship and a cart on the deck.</summary>
        private bool Belongs(Collider under)
        {
            if (under.attachedRigidbody == null) { m_lift = null; return true; }
            SkyElevator lift = under.GetComponentInParent<SkyElevator>();
            Aircraft craft = lift == null ? under.GetComponentInParent<Aircraft>() : null;
            if (lift == null && !(craft != null ? craft.Moored : under.GetComponentInParent<Vagon>() != null)) return false;
            m_lift = lift;
            return true;
        }

        private void FixedUpdate()
        {
            // A slight slide towards the heavy side, only while walking. If you stand still, you stay put.
            Player p = Player.m_localPlayer;
            if (p == null || m_city == null || m_lift != null || s_angle < 1f || !p.IsOnGround() || p.IsAttached() || p.GetMoveDir().magnitude < 0.1f) return;
            p.GetComponent<Rigidbody>().position += s_dir * ((s_angle - 1f) * 0.06f * Time.fixedDeltaTime);
        }

        public static void TiltCamera(Transform camera)
        {
            if (!Settings.CameraTilt.Value || s_angle < 0.05f) return;
            camera.rotation = SkyBalance.Tilt(-s_angle, s_dir) * camera.rotation;
        }
    }

    [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
    internal static class CameraPatch
    {
        private static void Postfix(GameCamera __instance) { BalanceFeel.TiltCamera(__instance.transform); }
    }

    /// <summary>A craft that is pulled into its berth, or lies there, does not wear on the dock or on itself. Everything else can hurt them both.</summary>
    [HarmonyPatch(typeof(ImpactEffect), "OnCollisionEnter")]
    internal static class BerthPatch
    {
        private static bool Prefix(ImpactEffect __instance, Collision info)
        {
            Aircraft craft = __instance.GetComponent<Aircraft>();
            if (craft == null || !craft.Moored || info.collider == null) return true;
            SkyDock dock = info.collider.GetComponentInParent<SkyDock>();
            return dock == null || !craft.IsMooredAt(dock);
        }
    }

    /// <summary>The elevators and a great balloon that carries something never break. With the setting on, a ship in a cradle does not either.</summary>
    [HarmonyPatch(typeof(WearNTear), "ApplyDamage")]
    internal static class CradlePatch
    {
        private static bool Prefix(WearNTear __instance, ref bool __result)
        {
            // The elevator is the way home and must never break.
            if (__instance.GetComponent<SkyElevator>() != null) { __result = false; return false; }
            // The great balloon holds as long as something hangs on it.
            SkyBalance center = __instance.GetComponent<SkyBalance>();
            if (center != null && center.Carrying()) { __result = false; return false; }
            if (!Settings.SafeCradle.Value) return true;
            Aircraft craft = __instance.GetComponent<Aircraft>();
            SkyDock dock = craft == null ? __instance.GetComponent<SkyDock>() : null;
            if (dock != null && dock.m_cradle) craft = dock.Guest();
            if (craft == null || !craft.InCradle) return true;
            __result = false;
            return false;
        }
    }

    /// <summary>The hammer refuses if someone or something would fall down.</summary>
    [HarmonyPatch(typeof(Player), "CheckCanRemovePiece")]
    internal static class RemovePatch
    {
        private static bool Prefix(Player __instance, Piece piece, ref bool __result)
        {
            if (piece == null) return true;
            SkyBalance center = piece.GetComponent<SkyBalance>();
            SkyElevator lift = piece.GetComponent<SkyElevator>();
            Aircraft craft = piece.GetComponent<Aircraft>();
            string why = craft != null && craft.Crewed ? "$ls_craft_busy" : center != null && center.Carrying() ? "$ls_center_busy" : lift != null && lift.Riding ? "$ls_el_busy" : null;
            if (why == null) return true;
            __instance.Message(MessageHud.MessageType.Center, why);
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Player), "TryPlacePiece")]
    internal static class PlacePatch
    {
        /// <summary>Walls, floors and pillars of stone. Hearths, ovens and workbenches are allowed, even when made of stone.</summary>
        private static bool IsStoneWall(Piece piece)
        {
            WearNTear wear = piece.GetComponent<WearNTear>();
            if (wear == null || piece.GetComponentInChildren<Fireplace>(true) != null || piece.GetComponentInChildren<CraftingStation>(true) != null
                || piece.GetComponentInChildren<Smelter>(true) != null) return false;
            if (piece.m_category != Piece.PieceCategory.BuildingStonecutter && piece.m_category != Piece.PieceCategory.BuildingWorkbench) return false;
            switch (wear.m_materialType)
            {
                case WearNTear.MaterialType.Stone:
                case WearNTear.MaterialType.Marble:
                case WearNTear.MaterialType.Ashstone:
                case WearNTear.MaterialType.Ancient: return true;
                default: return false;
            }
        }

        private static bool Prefix(Player __instance, Piece piece, GameObject ___m_placementGhost, ref bool __result)
        {
            if (piece == null || ___m_placementGhost == null || piece.m_repairPiece || piece.m_removePiece) return true;
            Vector3 at = ___m_placementGhost.transform.position;
            if (EnvelopePatch.Why != null)
            {
                __instance.Message(MessageHud.MessageType.Center, EnvelopePatch.Why);
                __result = false;
                return false;
            }
            if (piece.GetComponent<SkyAnchor>() != null && SkyAnchor.TooClose(__instance, at, null, true)) { __result = false; return false; }
            SkyPiece sky = piece.GetComponent<SkyPiece>();
            if (sky != null && sky.m_size.x > 0f && piece.GetComponent<SkyAnchor>() == null && SkyBalance.GroundedNear(at))
            {
                __instance.Message(MessageHud.MessageType.Center, "$ls_launch_first");
                __result = false;
                return false;
            }
            SkyPiece ghost = ___m_placementGhost.GetComponent<SkyPiece>();
            string why = ghost != null && ghost.m_size.x > 0f && ghost.GetComponent<SkyAnchor>() == null && !SkyGridPatch.Attached(ghost) ? "$ls_city_only"
                : SkyBalance.OnHeavy(at) && IsStoneWall(piece) ? "$ls_no_stone" : null;
            if (why != null)
            {
                __instance.Message(MessageHud.MessageType.Center, why);
                __result = false;
                return false;
            }
            SkyBalance city = SkyBalance.CityAt(at);
            if (city == null || city.Allows(piece, at)) return true;
            __instance.Message(MessageHud.MessageType.Center, "$ls_too_heavy" + city.StatusText());
            __result = false;
            return false;
        }
    }
}
