#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Emberdelve.AI;
using Emberdelve.App;
using Unity.Entities;
using Unity.Transforms;
using ECS = Emberdelve.Components;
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

        private SliceLauncher raid;
        private Entity spawn;
        private int floor;
        private Vector3 flightPosition;
        private const string OfflineOnly = "Доступно только в одиночном рейде";

        public void BindRaid(SliceLauncher session)
        {
            if (Noclip) SetNoclip(false);
            if (FreezeMonsters) SetFreeze(false);
            if (ScaleIndex != 3) { ScaleIndex = 3; Time.timeScale = 1; }
            KeepHealth = false;
            rig = null;
            raid = session;
            spawn = Entity.Null;
            hasStart = false;
        }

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
            if (ScaleIndex != 3) { ScaleIndex = 3; if (NetLobbyBridge.AllowsOfflineTools) Time.timeScale = 1f; }
        }

        public string ToggleNoclip() {
            if (!NetLobbyBridge.AllowsOfflineTools) return OfflineOnly;
            if (raid && !Noclip)
            {
                if (!TestKitRaid.TryOwner(raid,out var em,out var actor)) return "Нет игрока";
                flightPosition = em.GetComponentData<LocalTransform>(actor).Position;
            }
            SetNoclip(!Noclip); return Noclip ? "Полёт сквозь стены: вкл (пробел/Ctrl — вверх/вниз, Shift — быстрее)" : "Полёт сквозь стены: выкл"; }
        /// <summary>God mode: health is put back to full every frame. Works in any mode, on Alt+G.</summary>
        public string ToggleHealth() { if (!NetLobbyBridge.AllowsOfflineTools) return OfflineOnly; KeepHealth = !KeepHealth; return KeepHealth ? "Режим бога: вкл (здоровье держится полным)" : "Режим бога: выкл"; }
        public string ToggleFreeze() { if (!NetLobbyBridge.AllowsOfflineTools) return OfflineOnly; SetFreeze(!FreezeMonsters); return FreezeMonsters ? "Монстры остановлены" : "Монстры снова действуют"; }

        public string StepTime(int direction)
        {
            if (!NetLobbyBridge.AllowsOfflineTools) return "Скорость времени меняется только в офлайн-игре";
            ScaleIndex = Mathf.Clamp(ScaleIndex + direction, 0, Scales.Length - 1);
            Time.timeScale = Scales[ScaleIndex];
            return "Скорость времени x" + Scales[ScaleIndex].ToString("0.##");
        }

        public string Teleport(Camera view)
        {
            if (!NetLobbyBridge.AllowsOfflineTools) return OfflineOnly;
            if (raid && view)
            {
                if (!TestKitRaid.TryOwner(raid,out var em,out var actor)) return "Нет игрока";
                using var query = em.CreateEntityQuery(typeof(Unity.Physics.PhysicsWorldSingleton));
                if (!query.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics) ||
                    !physics.CollisionWorld.CastRay(new Unity.Physics.RaycastInput {
                        Start = view.transform.position, End = view.transform.position + view.transform.forward * 300,
                        Filter = new Unity.Physics.CollisionFilter { BelongsTo = (uint)ECS.CollisionLayers.Body,
                            CollidesWith = (uint)ECS.CollisionLayers.World }
                    },out Unity.Physics.RaycastHit target)) return "Под прицелом нет поверхности";
                flightPosition = target.Position + target.SurfaceNormal * (target.SurfaceNormal.y > .5f ? .05f : .6f);
                PlaceOwner(em,actor,flightPosition);
                return "Перенос на " + flightPosition.ToString("F1");
            }
            if (rig == null || view == null) return "Нет игрока";
            Ray ray = new Ray(view.transform.position, view.transform.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, 300f, ~0, QueryTriggerInteraction.Ignore)) return "Под прицелом нет поверхности";
            Vector3 p = hit.point + (hit.normal.y > 0.5f ? Vector3.up * 0.05f : hit.normal * 0.6f);
            Place(p, rig.transform.rotation);
            return "Перенос на " + p.ToString("F1");
        }

        public string Respawn()
        {
            if (!NetLobbyBridge.AllowsOfflineTools) return OfflineOnly;
            if (raid && hasStart && TestKitRaid.TryOwner(raid,out var em,out var actor) && actor == spawn &&
                em.GetComponentData<ECS.RaidSnapshot>(actor).Floor == floor)
            {
                flightPosition = startPosition;
                PlaceOwner(em,actor,startPosition);
                return "Возврат на старт этажа";
            }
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
            if (TestKitRaid.Offline(raid))
            {
                using var query = raid.Server.EntityManager.CreateEntityQuery(typeof(ECS.SliceRoom));
                if (query.TryGetSingleton<ECS.SliceRoom>(out var room))
                {
                    room.FreezeEnemies = on;
                    query.SetSingleton(room);
                }
            }
            if (!on)
            {
                foreach (EnemyAgent e in frozen) if (e != null) e.enabled = true;
                frozen.Clear();
            }
            freezeRefreshAt = 0f;
        }

        private static void PlaceOwner(EntityManager em, Entity actor, Vector3 position)
        {
            var pose = em.GetComponentData<LocalTransform>(actor);
            pose.Position = position;
            em.SetComponentData(actor,pose);
            var body = em.GetComponentData<Unity.CharacterController.KinematicCharacterBody>(actor);
            body.RelativeVelocity = default;
            em.SetComponentData(actor,body);
            var motion = em.GetComponentData<ECS.MoveState>(actor);
            motion.Planar = motion.Drive = default;
            em.SetComponentData(actor,motion);
        }

        private void TickRaid(Camera view, bool freeCamera)
        {
            if (!TestKitRaid.Offline(raid) || (!Active && !KeepHealth && hasStart)) return;
            if (!TestKitRaid.TryOwner(raid,out var em,out var actor)) return;
            int current = em.GetComponentData<ECS.RaidSnapshot>(actor).Floor;
            if (!hasStart || actor != spawn || current != floor)
            {
                floor = current;
                spawn = actor;
                hasStart = true;
                Noclip = false;
                startPosition = em.GetComponentData<LocalTransform>(actor).Position;
            }
            if (KeepHealth) TestKitRaid.Heal(em,actor);
            if (!Noclip || !Active || !view) return;
            var keys = Keyboard.current;
            if (keys != null && !freeCamera)
            {
                var move = new Vector3(keys.dKey.ReadValue()-keys.aKey.ReadValue(),
                    keys.spaceKey.ReadValue()-keys.leftCtrlKey.ReadValue(),keys.wKey.ReadValue()-keys.sKey.ReadValue());
                flightPosition += Quaternion.Euler(0,view.transform.eulerAngles.y,0) * move.normalized *
                    ((keys.leftShiftKey.isPressed ? 18 : 6) * Time.unscaledDeltaTime);
            }
            PlaceOwner(em,actor,flightPosition);
        }

        public void Tick(Camera view, bool freeCamera)
        {
            if (raid) { TickRaid(view,freeCamera); return; }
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
            if (raid && raid.FindLocalActor(out var actor) == 1)
            {
                var em = raid.PresentedClient.EntityManager;
                Vector3 point = em.GetComponentData<LocalTransform>(actor).Position;
                var hp = em.GetComponentData<ECS.Health>(actor);
                sb.Append("  позиция ").Append(point.ToString("F2")).Append("  ")
                    .Append(em.GetComponentData<ECS.MoveState>(actor).Speed.ToString("F2")).AppendLine(" м/с");
                sb.Append("  здоровье ").Append(hp.Value.ToString("F0")).Append(" / ").AppendLine(hp.Max.ToString("F0"));
                return;
            }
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
#endif
