using System.Collections.Generic;
using Emberdelve.Components;
using Unity.CharacterController;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using Unity.Physics;
using UnityEngine;

namespace Emberdelve.View
{
    public struct SlicePoseFrame
    {
        public float Speed, Elapsed, Charge, Reload, ReactionTime, Recoil, Stop, Pitch;
        public int Pattern, Preset;
        public bool Loaded;
        public float Eye;
        public byte Reaction, Strength;
        public float ReactionDuration;
        public bool EnemyAttack, Crouched, Grounded, Dead, Shield, Guard, Bow, Drawing, Reloading, Swing, Recoiling;
    }

    public interface ISlicePose
    {
        void Present(in SlicePoseFrame frame);
        GameObject CreateArrow();
        bool Blade(out Vector3 grip, out Vector3 tip);
        void Brace(Vector3 offset);
    }

    // The view pool owns animation state. The rig adapter knows only the model and its IK.
    public sealed class SliceBody
    {
        private readonly Animator animator;
        private readonly Animation animation;
        private readonly Transform head;
        private readonly Vector3 headScale, eye;
        private string state;
        private bool folded;

        public SliceBody(GameObject root)
        {
            animator = root.GetComponentInChildren<Animator>(true);
            animation = root.GetComponentInChildren<Animation>(true);
            if (!animator || !animator.isHuman) return;
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (!head) return;
            headScale = head.localScale;
            var left = animator.GetBoneTransform(HumanBodyBones.LeftEye);
            var right = animator.GetBoneTransform(HumanBodyBones.RightEye);
            var at = left && right ? (left.position + right.position) * .5f : head.position + root.transform.up * .07f;
            eye = Quaternion.Inverse(head.rotation) * (at + root.transform.forward * .08f - head.position);
        }

        public bool CameraEye(bool firstPerson, out Vector3 position)
        {
            position = default;
            if (!head) return false;
            if (firstPerson) position = head.position + head.rotation * eye;
            if (firstPerson || folded) head.localScale = firstPerson ? headScale * .001f : headScale;
            folded = firstPerson;
            return firstPerson;
        }

        public void Present(in SlicePoseFrame frame)
        {
            float speed = frame.Speed;
            bool crouched = frame.Crouched, grounded = frame.Grounded, dead = frame.Dead;
            string gait = dead ? "Death" : frame.EnemyAttack ? "Attack" : !grounded ? "Jump" : crouched ? "Crouch" :
                speed < Emberdelve.AI.LocomotionGait.StandBelow ? "Idle" : speed > Emberdelve.AI.LocomotionGait.RunFrom ? "Run" : "Walk";
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                if (!animator.HasState(0, Animator.StringToHash(gait))) gait = speed < .15f ? "Idle" : "Walk";
                if (gait != state && animator.HasState(0, Animator.StringToHash(gait)))
                    animator.CrossFadeInFixedTime(gait, .08f, 0);
            }
            else if (animation != null && gait != state && animation.GetClip(gait) != null)
                animation.CrossFade(gait, .08f);
            state = gait;
        }
    }

    public sealed class SlicePresentation
    {
        public GameObject Player, Archer, Enemy;
        public Camera Camera;
        public GameObject Chest;
        public bool FirstPerson;
        public sealed class Instance
        {
            public GameObject Object;
            public ISlicePose Pose;
            public SliceBody Body;
            public int Prefab;
            public bool Fresh;
            public SlicePoseFrame Frame;
            public readonly List<GameObject> Arrows = new();
        }
        public readonly List<Instance> Instances = new();
        public int Rent(int prefab)
        {
            for (int i = 0; i < Instances.Count; i++)
            {
                var item = Instances[i];
                if (item.Prefab != prefab || item.Object.activeSelf) continue;
                item.Fresh = true;
                item.Object.SetActive(true);
                return i;
            }
            var go = UnityEngine.Object.Instantiate(prefab == 1 ? Player : prefab == 3 ? Archer : Enemy);
            go.SetActive(true);
            Instances.Add(new Instance { Object = go, Body = new SliceBody(go), Pose = go.GetComponent<ISlicePose>(),
                Prefab = prefab, Fresh = true });
            return Instances.Count - 1;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ViewSpawnSystem : SystemBase
    {
        public SlicePresentation Pool { get; set; }

        protected override void OnDestroy()
        {
            if (Pool == null) return;
            foreach (var item in Pool.Instances)
                if (item.Object) UnityEngine.Object.Destroy(item.Object);
            Pool.Instances.Clear();
            Pool = null;
        }

        protected override void OnUpdate()
        {
            var pool = Pool;
            if (pool == null) return;
            using var ecb = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);
            foreach (var (prefab, actor) in SystemAPI.Query<RefRO<ViewPrefabId>>().WithNone<ViewId>().WithEntityAccess())
                ecb.AddComponent(actor, new ViewId { Value = pool.Rent(prefab.ValueRO.Value) });
            ecb.Playback(EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(ViewSpawnSystem))]
    public partial class ViewTransformSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            foreach (var (view, pose, body, move, hp, actor) in SystemAPI.Query<RefRO<ViewId>, RefRO<LocalTransform>,
                         RefRO<KinematicCharacterBody>, RefRO<MoveState>, RefRO<Health>>().WithEntityAccess())
            {
                var item = pool.Instances[view.ValueRO.Value];
                var root = item.Object.transform;
                bool local = EntityManager.HasComponent<GhostOwnerIsLocal>(actor) &&
                    EntityManager.IsComponentEnabled<GhostOwnerIsLocal>(actor);
                // Remote LocalTransform already contains NetCode interpolation. Ease owner corrections only.
                Vector3 goal = pose.ValueRO.Position;
                float blend = item.Fresh || !local || (root.position - goal).sqrMagnitude > 1f
                    ? 1f : 1f - Mathf.Exp(-42f * UnityEngine.Time.deltaTime);
                root.SetPositionAndRotation(Vector3.Lerp(root.position, goal, blend), pose.ValueRO.Rotation);
                item.Fresh = false;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(ViewTransformSystem))]
    public partial class PoseInputSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            var clock = SystemAPI.GetSingleton<NetworkTime>();
            foreach (var (view, body, move, hp, reaction, actor) in SystemAPI.Query<RefRO<ViewId>, RefRO<KinematicCharacterBody>,
                         RefRO<MoveState>, RefRO<Health>, RefRO<HitReaction>>().WithEntityAccess())
            {
                var item = pool.Instances[view.ValueRO.Value];
                var frame = new SlicePoseFrame { Speed = math.length(body.ValueRO.RelativeVelocity.xz),
                    Crouched = move.ValueRO.Crouched, Grounded = body.ValueRO.IsGrounded, Dead = hp.ValueRO.Value <= 0 };
                bool own = EntityManager.HasComponent<GhostOwnerIsLocal>(actor) && EntityManager.IsComponentEnabled<GhostOwnerIsLocal>(actor);
                var tick = own ? clock.ServerTick : clock.InterpolationTick;
                if (SystemAPI.HasComponent<WeaponState>(actor) && tick.IsValid)
                {
                    var weapon = SystemAPI.GetComponent<WeaponState>(actor);
                    var draw = SystemAPI.GetComponent<DrawState>(actor);
                    var ammo = SystemAPI.GetComponent<AmmoState>(actor);
                    ref var k = ref SystemAPI.GetComponent<CombatKitRef>(actor).Value.Value;
                    frame.Pitch = SystemAPI.GetComponent<LookAngles>(actor).Degrees.y;
                    frame.Bow = weapon.Weapon == k.Bow;
                    frame.Preset = (int)k.Preset;
                    frame.Eye = frame.Crouched ? k.LowEye : k.Eye;
                    frame.Loaded = ammo.Loaded > 0;
                    frame.Shield = k.HasShield && !frame.Bow && !weapon.Unshielded;
                    frame.Guard = SystemAPI.GetComponent<GuardState>(actor).Raised.IsValid;
                    frame.Drawing = draw.Start.IsValid;
                    frame.Charge = draw.Charge;
                    frame.Reloading = ammo.ReloadEnd.IsValid;
                    if (frame.Reloading) frame.Reload = math.saturate(1f - ammo.ReloadEnd.TicksSince(tick) / (float)k.Reload);
                    if (reaction.ValueRO.Until.IsValid)
                    {
                        frame.Reaction = reaction.ValueRO.Kind;
                        frame.Strength = reaction.ValueRO.Strength;
                        frame.ReactionDuration = reaction.ValueRO.Duration / (float)SliceRoom.Hz;
                        frame.ReactionTime = math.max(0, reaction.ValueRO.Until.TicksSince(tick)) / (float)SliceRoom.Hz;
                    }
                    if (weapon.Started.IsValid && !frame.Bow && weapon.Phase != AttackPhase.Idle)
                    {
                        ref var step = ref k.Steps[weapon.Step];
                        frame.Pattern = step.Pattern;
                        frame.Elapsed = math.max(0, tick.TicksSince(weapon.Started)) / (float)SliceRoom.Hz;
                        frame.Recoiling = weapon.Stopped.IsValid;
                        frame.Swing = !frame.Recoiling;
                        if (frame.Recoiling)
                        {
                            frame.Stop = math.saturate((weapon.Stopped.TicksSince(weapon.Started) - step.Windup) /
                                (float)math.max(1, step.ActiveEnd - step.Windup));
                            frame.Recoil = math.saturate(tick.TicksSince(weapon.Stopped) / (float)math.max(1, step.Recoil));
                        }
                    }
                }
                item.Frame = frame;
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(PoseInputSystem))]
    [UpdateBefore(typeof(WeaponViewSystem))]
    public partial class EnemyViewSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            var tick = SystemAPI.GetSingleton<NetworkTime>().InterpolationTick;
            if (!tick.IsValid) return;
            foreach (var (view,attack) in SystemAPI.Query<RefRO<ViewId>,RefRO<AttackChoice>>())
            {
                var swing = attack.ValueRO.Swing;
                var item = pool.Instances[view.ValueRO.Value];
                item.Frame.EnemyAttack = swing.IsValid && tick.TicksSince(swing) >= 0 &&
                    (attack.ValueRO.Windup > 0 || tick.TicksSince(swing) < SliceRoom.Hz);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(PoseInputSystem))]
    public partial class WeaponViewSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            foreach (var (view, actor) in SystemAPI.Query<RefRO<ViewId>>().WithAll<ViewPrefabId>().WithEntityAccess())
            {
                var item = pool.Instances[view.ValueRO.Value];
                item.Body.Present(in item.Frame);
                item.Pose?.Present(in item.Frame);
                if (item.Pose != null && (item.Frame.Swing || item.Frame.Recoiling) &&
                    item.Pose.Blade(out var grip, out var tip) && SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics))
                {
                    var ray = new RaycastInput { Start = grip, End = tip, Filter = new CollisionFilter
                        { BelongsTo = (uint)CollisionLayers.Projectile, CollidesWith = (uint)CollisionLayers.World } };
                    if (physics.CollisionWorld.CastRay(ray, out var hit))
                        item.Pose.Brace((Vector3)(hit.Position + hit.SurfaceNormal * .005f) - tip);
                }
                if (!SystemAPI.HasBuffer<ProjectileState>(actor) || item.Pose == null) continue;
                var flight = SystemAPI.GetBuffer<ProjectileState>(actor);
                for (int i = 0; i < flight.Length; i++)
                {
                    if (item.Arrows.Count <= i)
                    {
                        var arrow = item.Pose.CreateArrow();
                        arrow.transform.SetParent(item.Object.transform, true);
                        item.Arrows.Add(arrow);
                    }
                    var model = item.Arrows[i];
                    model.SetActive(true);
                    model.transform.SetPositionAndRotation(flight[i].Position, Quaternion.LookRotation(flight[i].Velocity));
                }
                for (int i = flight.Length; i < item.Arrows.Count; i++) item.Arrows[i].SetActive(false);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(WeaponViewSystem))]
    public partial class CameraFollowSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null || !pool.Camera) return;
            foreach (var (view, look, move, kit) in SystemAPI.Query<RefRO<ViewId>, RefRO<LookAngles>, RefRO<MoveState>,
                         RefRO<CombatKitRef>>().WithAll<GhostOwnerIsLocal>())
            {
                var root = pool.Instances[view.ValueRO.Value].Object.transform;
                float2 aim = look.ValueRO.Degrees;
                var instance = pool.Instances[view.ValueRO.Value];
                if (instance.Body.CameraEye(pool.FirstPerson && !instance.Frame.Dead, out var eye))
                {
                    pool.Camera.transform.SetPositionAndRotation(eye, Quaternion.Euler(aim.y, aim.x, 0));
                    continue;
                }
                var rotation = Quaternion.Euler(aim.y + 12, aim.x, 0);
                ref var k = ref kit.ValueRO.Value.Value;
                var center = root.position + Vector3.up * (move.ValueRO.Crouched ? k.LowEye : k.Eye);
                pool.Camera.transform.SetPositionAndRotation(center + rotation * new Vector3(.52f, 0, -2.7f), rotation);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(CameraFollowSystem))]
    public partial class ViewDespawnSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            using var ecb = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);
            foreach (var (view, actor) in SystemAPI.Query<RefRO<ViewId>>().WithNone<ViewPrefabId>().WithEntityAccess())
            {
                pool.Instances[view.ValueRO.Value].Body.CameraEye(false, out _);
                pool.Instances[view.ValueRO.Value].Object.SetActive(false);
                ecb.RemoveComponent<ViewId>(actor);
            }
            ecb.Playback(EntityManager);
        }
    }
}
