using System.Collections.Generic;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DakaDaka.TestKit
{
    /// <summary>
    /// Free mode: walking a level without the game pushing back. Flight through geometry, health kept full, the
    /// monsters stopped, a jump to the point under the crosshair, time scale, and a readout of the movement.
    /// Everything is switched back when the mode or a toggle is turned off.
    /// </summary>
    public sealed class TestKitFree
    {
        private static readonly float[] Scales = { 0.1f, 0.25f, 0.5f, 1f, 2f, 4f };

        public bool Active { get; private set; }
        public bool Noclip { get; private set; }
        public bool KeepHealth { get; private set; }
        public bool FreezeMonsters { get; private set; }
        public int ScaleIndex { get; private set; } = 3;

        private PlayerRig rig;
        private Vector3 startPosition;
        private Quaternion startRotation;
        private bool hasStart;
        private readonly List<EnemyAgent> frozen = new List<EnemyAgent>();
        private float freezeRefreshAt;

        public void Bind(PlayerRig localRig)
        {
            if (localRig == rig) return;
            if (Noclip) SetNoclip(false);
            rig = localRig;
            hasStart = rig != null;
            if (hasStart) { startPosition = rig.transform.position; startRotation = rig.transform.rotation; }
        }

        public void SetActive(bool on)
        {
            Active = on;
            if (on) return;
            if (Noclip) SetNoclip(false);
            SetFreeze(false);   // god mode is its own switch (Alt+G) and stays as it is
            if (ScaleIndex != 3) { ScaleIndex = 3; if (NetRole.IsOffline) Time.timeScale = 1f; }
        }

        public string ToggleNoclip() { SetNoclip(!Noclip); return Noclip ? "Полёт сквозь стены: вкл (пробел/Ctrl — вверх/вниз, Shift — быстрее)" : "Полёт сквозь стены: выкл"; }
        /// <summary>God mode: health is put back to full every frame. Works in any mode, on Alt+G.</summary>
        public string ToggleHealth() { KeepHealth = !KeepHealth; return KeepHealth ? "Режим бога: вкл (здоровье держится полным)" : "Режим бога: выкл"; }
        public string ToggleFreeze() { SetFreeze(!FreezeMonsters); return FreezeMonsters ? "Монстры остановлены" : "Монстры снова действуют"; }

        public string StepTime(int direction)
        {
            if (!NetRole.IsOffline) return "Скорость времени меняется только в офлайн-игре";
            ScaleIndex = Mathf.Clamp(ScaleIndex + direction, 0, Scales.Length - 1);
            Time.timeScale = Scales[ScaleIndex];
            return "Скорость времени x" + Scales[ScaleIndex].ToString("0.##");
        }

        public string Teleport(Camera view)
        {
            if (rig == null || view == null) return "Нет игрока";
            Ray ray = new Ray(view.transform.position, view.transform.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, 300f, ~0, QueryTriggerInteraction.Ignore)) return "Под прицелом нет поверхности";
            Vector3 p = hit.point + (hit.normal.y > 0.5f ? Vector3.up * 0.05f : hit.normal * 0.6f);
            Place(p, rig.transform.rotation);
            return "Перенос на " + p.ToString("F1");
        }

        public string Respawn()
        {
            if (rig == null || !hasStart) return "Нет игрока";
            Place(startPosition, startRotation);
            return "Возврат на старт";
        }

        private void Place(Vector3 position, Quaternion rotation)
        {
            CharacterController cc = rig.GetComponent<CharacterController>();
            bool was = cc != null && cc.enabled;
            if (cc != null) cc.enabled = false;
            rig.transform.SetPositionAndRotation(position, rotation);
            if (cc != null) cc.enabled = was;
            Physics.SyncTransforms();
        }

        private void SetNoclip(bool on)
        {
            Noclip = on;
            if (rig == null) return;
            if (rig.Movement != null) rig.Movement.enabled = !on;
            CharacterController cc = rig.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = !on;
            if (!on) Physics.SyncTransforms();
        }

        private void SetFreeze(bool on)
        {
            FreezeMonsters = on;
            if (!on)
            {
                foreach (EnemyAgent e in frozen) if (e != null) e.enabled = true;
                frozen.Clear();
            }
            freezeRefreshAt = 0f;
        }

        public void Tick(Camera view, bool freeCamera)
        {
            if (rig == null) return;
            if (KeepHealth && rig.Health != null && !rig.Health.IsDead && rig.Health.CurrentHealth < rig.Health.MaxHealth)
                rig.Health.SetHealth(rig.Health.MaxHealth);
            if (!Active) return;

            if (FreezeMonsters && Time.unscaledTime >= freezeRefreshAt)
            {
                freezeRefreshAt = Time.unscaledTime + 1f;
                foreach (EnemyAgent e in Object.FindObjectsByType<EnemyAgent>(FindObjectsSortMode.None))
                    if (e.enabled) { e.enabled = false; frozen.Add(e); }
            }

            // flight: the character controller and the movement component are off, the rig is moved directly
            if (Noclip && !freeCamera && view != null)
            {
                Keyboard keys = Keyboard.current;
                if (keys == null) return;
                Vector3 move = Vector3.zero;
                if (keys.wKey.isPressed) move += Vector3.forward;
                if (keys.sKey.isPressed) move += Vector3.back;
                if (keys.dKey.isPressed) move += Vector3.right;
                if (keys.aKey.isPressed) move += Vector3.left;
                Vector3 world = Quaternion.Euler(0f, view.transform.eulerAngles.y, 0f) * move;
                if (keys.spaceKey.isPressed) world += Vector3.up;
                if (keys.leftCtrlKey.isPressed) world += Vector3.down;
                float speed = keys.leftShiftKey.isPressed ? 18f : 6f;
                rig.transform.position += world.normalized * (speed * Time.unscaledDeltaTime);
            }
        }

        /// <summary>Lines for the panel: where the character is and what it stands on.</summary>
        public void Describe(System.Text.StringBuilder sb)
        {
            if (rig == null) return;
            Vector3 p = rig.transform.position;
            Vector3 v = rig.Movement != null && rig.Movement.enabled ? rig.Movement.Velocity : Vector3.zero;
            sb.Append("  позиция ").Append(p.x.ToString("F2")).Append(", ").Append(p.y.ToString("F2")).Append(", ").Append(p.z.ToString("F2")).Append('\n');
            sb.Append("  скорость ").Append(new Vector2(v.x, v.z).magnitude.ToString("F2")).Append(" м/с, по вертикали ").Append(v.y.ToString("F2"));
            if (rig.Movement != null) sb.Append(rig.Movement.IsGrounded ? ", на земле" : ", в воздухе");
            sb.Append('\n');
            if (Physics.Raycast(p + Vector3.up * 0.4f, Vector3.down, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                sb.Append("  под ногами: ").Append(hit.collider.name).Append(" (слой ").Append(LayerMask.LayerToName(hit.collider.gameObject.layer))
                  .Append("), уклон ").Append(Vector3.Angle(hit.normal, Vector3.up).ToString("F0")).Append("°\n");
            if (rig.Health != null) sb.Append("  здоровье ").Append(rig.Health.CurrentHealth.ToString("F0")).Append(" / ").Append(rig.Health.MaxHealth.ToString("F0")).Append('\n');
        }

        public float TimeScale => Scales[ScaleIndex];
    }
}
