// Airborne Vikings - Copyright (c) 2026 martinverner and contributors
// SPDX-License-Identifier: GPL-3.0-or-later (with the linking permission in LICENSE-EXCEPTION.md)
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace AirborneVikings
{
    /// <summary>
    /// The hang glider is a thing you build, and it stays where you leave it. Take it on your shoulders, run over an edge and fly.
    /// It is the same object all the way, so it can never get lost: whoever has it writes down where it is,
    /// and if the pilot disappears it sinks to the ground by itself.
    /// </summary>
    [DefaultExecutionOrder(500)] // after the game has moved the bones
    public class HangGlider : MonoBehaviour, Hoverable, Interactable
    {
        public const string Prefab = "LS_DeltaWing";
        private const string PilotKey = "ls_pilot", DropKey = "ls_drop", WingName = "ls_hangglider";
        private const float Water = 30f, SinkSpeed = 5f;
        public static readonly Vector3 RestPlace = new Vector3(0f, -0.177f, 0.5f);
        public const float RestPitch = -29.7f; // standing on the bar and the end of the keel

        /// <summary>The one the local player has on the shoulders.</summary>
        public static HangGlider Mine;

        private static readonly AccessTools.FieldRef<Character, GameObject> s_visual = AccessTools.FieldRefAccess<Character, GameObject>("m_visual");
        private static readonly MethodInfo s_input = AccessTools.Method(typeof(Player), "TakeInput");

        private ZNetView m_nview;
        private Transform m_wing;
        private Collider[] m_solids;
        private Player m_pilot, m_prone;
        private float m_since, m_taken, m_lost, m_look, m_write, m_bank, m_folded = 1f;
        private Attitude m_calm;
        private Grip m_grip;
        private Player m_gripper;
        private float m_hold;
        private int m_loose;

        private void Awake()
        {
            m_nview = GetComponent<ZNetView>();
            m_wing = transform.Find(WingName);
            m_solids = GetComponentsInChildren<Collider>(true);
        }

        private bool Real { get { return m_nview != null && m_nview.IsValid(); } }
        private ZDO Data { get { return m_nview.GetZDO(); } }

        // ---------- Hands ----------

        public string GetHoverName() { return "$ls_hang"; }
        public float GetHoverOffset() { return 0f; }
        public string GetHoverText() { return Localization.instance.Localize("$ls_hang\n[<color=yellow><b>$KEY_Use</b></color>] $ls_hang_take"); }
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            Player me = user as Player;
            if (hold || me == null || me != Player.m_localPlayer || !Real || Mine != null) return false;
            if (Data.GetLong(PilotKey, 0L) != 0L || me.IsAttached() || me.IsSwimming() || me.InInterior()) return false;
            m_nview.ClaimOwnership();
            Data.Set(PilotKey, me.GetPlayerID());
            Mine = this;
            m_taken = Time.time;
            me.HideHandItems();
            me.Message(MessageHud.MessageType.Center, Localization.instance.Localize("$ls_hang_grab\n[<color=yellow><b>$KEY_Use</b></color>] $ls_hang_down"));
            return true;
        }

        /// <summary>Lets go of it. It sinks to whatever is below and stands there.</summary>
        public void Release()
        {
            if (Mine == this) Mine = null;
            if (!Real) return;
            if (!m_nview.IsOwner()) m_nview.ClaimOwnership();
            Vector3 at = transform.position;
            if (m_pilot != null) at = m_pilot.transform.position + Vector3.up * 0.2f;
            Data.SetPosition(at);
            Data.SetRotation(Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
            Data.Set(DropKey, true);
            Data.Set(PilotKey, 0L);
            transform.position = at;
        }

        /// <summary>The use button puts it down, unless you look at something else that can be used, or write in the chat.</summary>
        private bool WantsDown(Player me)
        {
            if (Time.time - m_taken < 0.5f || !me.IsOnGround() || me.GetHoverObject() != null) return false;
            if (!ZInput.GetButtonDown("Use") && !ZInput.GetButtonDown("JoyUse")) return false;
            return s_input == null || (bool)s_input.Invoke(me, null);
        }

        private void Update()
        {
            if (!Real) return;
            m_since += Time.deltaTime;
            long id = Data.GetLong(PilotKey, 0L);
            m_pilot = id != 0L ? Player.GetPlayer(id) : null;
            foreach (Collider c in m_solids) if (c != null && c.enabled != (id == 0L)) c.enabled = id == 0L;

            Player me = Player.m_localPlayer;
            if (Mine == this)
            {
                if (me == null || id != me.GetPlayerID()) { Mine = null; return; } // someone else was quicker
                if (me.IsSwimming() || me.IsDead() || me.IsAttached() || me.IsTeleporting() || me.InInterior() || WantsDown(me)) Release();
                return;
            }
            if (id != 0L)
            {
                // Left over from a log-out, or the pilot is gone
                bool gone = m_pilot == null ? m_nview.IsOwner() : m_pilot == me;
                m_lost = gone ? m_lost + Time.deltaTime : 0f;
                if (m_lost > 5f) { m_lost = 0f; Release(); }
                return;
            }
            m_lost = 0f;
            if (m_nview.IsOwner()) Rest();
        }

        // ---------- On the ground ----------

        /// <summary>Sinks after it has been let go, and also if the floor under it goes away. The ground must have been loaded first.</summary>
        private void Rest()
        {
            if (ZNetScene.instance == null || !ZNetScene.instance.IsAreaReady(transform.position)) return;
            RaycastHit hit;
            Vector3 at = Data.GetPosition();
            if (!Data.GetBool(DropKey, true))
            {
                m_look += Time.deltaTime;
                if (m_look < 5f || m_since < 30f) return;
                m_look = 0f;
                m_loose = at.y <= Water + 0.05f || Below(at, 1.2f, out hit) ? 0 : m_loose + 1;
                if (m_loose >= 4) { m_loose = 0; Data.Set(DropKey, true); }
                return;
            }
            if (m_since < 8f && m_since > 1f) return; // just loaded with the world: wait for the floor
            float step = SinkSpeed * Time.deltaTime;
            bool ground = Below(at, step + 0.05f, out hit);
            if (ground && hit.point.y >= Water)
            {
                at.y = hit.point.y;
                Vector3 up = Vector3.RotateTowards(Vector3.up, hit.normal, 25f * Mathf.Deg2Rad, 0f);
                Data.SetRotation(Quaternion.FromToRotation(Vector3.up, up) * Quaternion.Euler(0f, transform.eulerAngles.y, 0f));
                Data.Set(DropKey, false);
            }
            else if (at.y - step <= Water && at.y > Water - 20f)
            {
                at.y = Water; // it floats
                Data.Set(DropKey, false);
            }
            else at.y -= step;
            Data.SetPosition(at);
        }

        private static bool Below(Vector3 at, float reach, out RaycastHit hit)
        {
            return Physics.Raycast(at + Vector3.up * 0.8f, Vector3.down, out hit, 0.8f + reach,
                LayerMask.GetMask("terrain", "piece", "static_solid", "Default", "vehicle"), QueryTriggerInteraction.Ignore);
        }

        // ---------- What everybody sees ----------

        private void LateUpdate()
        {
            if (!Real || m_wing == null) return;
            bool carried = m_pilot != null && Data.GetLong(PilotKey, 0L) != 0L, flying = carried && Paraglider.Hanging(m_pilot);
            m_folded = Mathf.MoveTowards(m_folded, carried ? 0f : 1f, Time.deltaTime * 4f);
            m_wing.localPosition = RestPlace * m_folded;
            m_wing.localRotation = Quaternion.Euler(RestPitch * m_folded, 0f, 0f);
            if (!carried)
            {
                Straighten();
                m_calm = null;
                if (Data.GetLong(PilotKey, 0L) != 0L) return;
                Vector3 to = Data.GetPosition();
                transform.position = (to - transform.position).sqrMagnitude > 100f ? to : Vector3.Lerp(transform.position, to, Mathf.Clamp01(Time.deltaTime * 15f));
                transform.rotation = Quaternion.Slerp(transform.rotation, Data.GetRotation(), Mathf.Clamp01(Time.deltaTime * 6f));
                return;
            }

            // The wing points where it flies, and leans into the turn
            Vector3 fly = m_pilot.GetVelocity();
            float yaw = m_pilot.transform.eulerAngles.y, nose = !flying ? -9f : fly.sqrMagnitude > 4f ? Mathf.Clamp(Mathf.Atan2(-fly.y, new Vector2(fly.x, fly.z).magnitude) * Mathf.Rad2Deg, -30f, 55f) : 0f;
            if (m_calm == null) m_calm = new Attitude(yaw);
            m_calm.Step(yaw, nose, Time.deltaTime);
            m_bank = Mathf.MoveTowards(m_bank, flying ? 1f : 0f, Time.deltaTime * 2f);
            transform.rotation = Quaternion.Euler(m_calm.nose + Mathf.Sin(Time.time * 1.2f) * 1.2f, m_calm.yaw, Mathf.Clamp(-m_calm.rate * 0.9f, -48f, 48f) * m_bank + Mathf.Sin(Time.time * 0.9f) * 1.2f);
            // On the ground it is carried a little further back, so the hands reach the poles
            transform.position = m_pilot.transform.position + Vector3.up * 1.1f * PackFit.Size(m_pilot) - Quaternion.Euler(0f, m_calm.yaw, 0f) * Vector3.forward * 0.15f * (1f - m_bank);
            if (flying) Lie();
            else Straighten();
            Hands(flying);

            if (Mine != this || !m_nview.IsOwner()) return;
            m_write += Time.deltaTime;
            if (m_write < 0.1f) return;
            m_write = 0f;
            Data.SetPosition(transform.position);
            Data.SetRotation(transform.rotation);
        }

        /// <summary>The pilot lies under the wing. Only the look is turned, not the player itself.</summary>
        private void Lie()
        {
            GameObject look = s_visual(m_pilot);
            if (look == null) return;
            m_prone = m_pilot;
            Quaternion lie = transform.rotation * Quaternion.Euler(72f, 0f, 0f);
            look.transform.rotation = lie;
            // The hips hang in the harness, a little under the keel
            look.transform.position = transform.position + transform.rotation * new Vector3(0f, 0.05f, -0.1f) - lie * new Vector3(0f, PackFit.Size(m_pilot), 0f);
        }

        /// <summary>Both hands on the bar in the air, and on the slanting poles when it is carried.</summary>
        private void Hands(bool flying)
        {
            GameObject look = s_visual(m_pilot);
            if (look == null) return;
            if (m_grip == null || m_gripper != m_pilot) { m_grip = new Grip(look); m_gripper = m_pilot; m_hold = 0f; }
            m_hold = Mathf.MoveTowards(m_hold, m_pilot.InAttack() || m_pilot.IsDead() ? 0f : 1f, Time.deltaTime * 4f);
            if (flying)
            {
                Quaternion lie = look.transform.rotation;
                m_grip.Trail(lie * Vector3.down, lie * Vector3.forward, m_bank);
                m_grip.Hold(transform, new Vector3(0.3f, -0.12f, 0.62f), new Vector3(0f, -0.25f, 1f), new Vector3(-1f, 0f, 0f), new Vector3(1f, 0.15f, -0.5f), m_hold);
            }
            else m_grip.Hold(transform, new Vector3(0.446f, 0.264f, 0.544f), new Vector3(-0.15f, 0f, 1f), new Vector3(-0.41f, 0.9f, -0.18f), new Vector3(0.6f, -1f, -0.2f), m_hold);
        }

        private void Straighten()
        {
            if (m_prone == null) return;
            GameObject look = s_visual(m_prone);
            m_prone = null;
            if (look == null) return;
            look.transform.localPosition = Vector3.zero;
            look.transform.localRotation = Quaternion.identity;
        }

        private void OnDestroy()
        {
            Straighten();
            if (Mine == this) Mine = null;
        }
    }
}
