using System.Collections.Generic;
using Emberdelve.Components;
using Unity.Burst;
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
        public float StandEye, LowEye, Walk, Sprint;
        public float Windup, Active, Recovery, WallRecoil;
        public bool Local, Sprinting, Fresh, Archer;
        public byte Reaction, Strength;
        public float ReactionDuration, HitStopAt, HurtAge, DeathAge;
        public float2 HurtDirection;
        public UnityEngine.Plane CorpseFloor;
        public uint UtilityItem;
        public string UtilityKey;
        public float UtilityProgress;
        public bool EnemyAttack, Crouched, Grounded, Dead, Shield, Guard, Bow, Drawing, Volley, BowShot, Reloading, Swing, Recoiling;
    }

    public interface ISliceMonster
    {
        void Present(in AttackChoice attack, NetworkTick tick, in Health health, Vector3 velocity, bool fresh, in EnemyProfile profile);
        GameObject LootBody { get; }
        GameObject CreateProjectile();
        void EndProjectile(GameObject model, in AttackChoice attack);
    }

    public interface ISlicePose
    {
        bool ModelReady { get; }
        void PrepareModel();
        void Present(in SlicePoseFrame frame);
        void PresentArmor(string head, string chest, string legs, string hands, string feet, string back);
        bool TryEye(out Vector3 eye);
        void YieldToWall(Vector3 retreat);
        float CrouchDrop { get; }
        bool CameraEye(bool firstPerson, out Vector3 eye);
        bool ReleaseTip(out Vector3 tip, out Vector3 wing);
        GameObject CreateArrow(int preset);
        bool Blade(out Vector3 grip, out Vector3 tip);
        void Brace(Vector3 offset);
    }

    // The view pool owns animation state. The rig adapter knows only the model and its IK.
    public sealed class SliceBody
    {
        private readonly Animator animator;
        private readonly Animation animation;
        private string state;

        public SliceBody(GameObject root)
        {
            animator = root.GetComponentInChildren<Animator>(true);
            animation = root.GetComponentInChildren<Animation>(true);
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
        public static System.Func<Rules.CryptPostPlan.Kind,GameObject> CreateMonster;
        public GameObject Player, Archer, Enemy;
        public Camera Camera;
        public Transform ObserverTarget;
        public GameObject Chest;
        public bool FirstPerson;
        public sealed class Instance
        {
            public GameObject Object;
            public ISlicePose Pose;
            public SliceBody Body;
            public ISliceMonster Monster;
            public int Prefab;
            public bool Fresh, Hidden;
            public SlicePoseFrame Frame;
            public NetworkTick StoppedSwing, TipTick, Launched;
            public Vector3 ReadyTip, ReadyWing, LaunchShift, LaunchWing;
#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
            public float BraceEyeStep;
            public bool Braced;
#endif
            public Vector3 CorpseOrigin;
            public UnityEngine.Plane CorpseFloor;
            public ActiveWeapon Gear;
            // Projectiles live in world space. A hidden shooter must not hide an
            // arrow in the camera or wake a distant rig on every shot.
            public readonly List<GameObject> Arrows = new();
            public readonly List<uint> ArrowWeapons = new();

            public void ClearProjectiles()
            {
                foreach (var arrow in Arrows)
                    if (arrow) UnityEngine.Object.Destroy(arrow);
                Arrows.Clear();
                ArrowWeapons.Clear();
                StoppedSwing = TipTick = Launched = default;
                LaunchShift = default;
            }
        }
        public readonly List<Instance> Instances = new();
        public int Rent(int prefab)
        {
            int free = -1;
            for (int i = 0; i < Instances.Count; i++)
            {
                var item = Instances[i];
                if (item.Prefab != prefab || item.Hidden || item.Object.activeSelf) continue;
                if (item.Monster != null)
                {
                    // A fallen skeleton's rig may already have disassembled.
                    UnityEngine.Object.Destroy(item.Object);
                    free = i;
                    break;
                }
                item.Fresh = true;
                item.Object.SetActive(true);
                return i;
            }
            var kind = ViewPrefabId.Role(prefab);
            var go = kind == Rules.CryptPostPlan.Kind.None ?
                UnityEngine.Object.Instantiate(prefab == 1 ? Player : prefab == 3 ? Archer : Enemy) : CreateMonster(kind);
            go.SetActive(true);
            var pose = go.GetComponent<ISlicePose>();
            var monster = go.GetComponent<ISliceMonster>();
            var instance = new Instance { Object = go, Body = pose == null && monster == null ? new SliceBody(go) : null,
                Monster = monster, Pose = pose, Prefab = prefab, Fresh = true };
            if (free >= 0) { Instances[free] = instance; return free; }
            Instances.Add(instance);
            return Instances.Count - 1;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [RequireMatchingQueriesForUpdate]
    public partial class ViewSpawnSystem : SystemBase
    {
        public SlicePresentation Pool { get; set; }

        protected override void OnDestroy()
        {
            if (Pool == null) return;
            foreach (var item in Pool.Instances)
            {
                item.ClearProjectiles();
                if (item.Object) UnityEngine.Object.Destroy(item.Object);
            }
            Pool.Instances.Clear();
            Emberdelve.Player.BodySight.Release(Pool.Camera);
            Pool.Camera = null;
            Pool.ObserverTarget = null;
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
        private readonly UnityEngine.Plane[] frustum = new UnityEngine.Plane[6];
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            var rooms = World.GetExistingSystemManaged<RoomViewSystem>()?.Effects;
            if (pool.Camera) GeometryUtility.CalculateFrustumPlanes(pool.Camera,frustum);
            int visible = 0;
            if (SystemAPI.TryGetSingleton<NavGrid>(out var grid))
                foreach (var room in SystemAPI.Query<RefRO<RoomPlacement>>().WithAll<RoomVisibility>())
                    visible |= 1 << room.ValueRO.Cell;
            foreach (var (view, pose, body, move, hp, actor) in SystemAPI.Query<RefRO<ViewId>, RefRO<LocalTransform>,
                         RefRO<KinematicCharacterBody>, RefRO<MoveState>, RefRO<Health>>().WithEntityAccess())
            {
                var item = pool.Instances[view.ValueRO.Value];
                var root = item.Object.transform;
                bool local = EntityManager.HasComponent<GhostOwnerIsLocal>(actor) &&
                    EntityManager.IsComponentEnabled<GhostOwnerIsLocal>(actor);
                // The pool keeps ownership of an occupied view even when its body is hidden.
                int cell = !local && visible != 0 ? grid.Index(pose.ValueRO.Position) : -1;
                // Keep nearby bodies and a generous margin for weapons and sudden turns.
                Vector3 center = (Vector3)pose.ValueRO.Position + Vector3.up;
                bool outside = !local && cell >= 0 && root != pool.ObserverTarget && pool.Camera &&
                    (center - pool.Camera.transform.position).sqrMagnitude > 64 &&
                    (!GeometryUtility.TestPlanesAABB(frustum,new Bounds(center,Vector3.one*6)) ||
                     rooms != null && rooms.HidesBody(pose.ValueRO.Position));
                bool hidden = cell >= 0 && root != pool.ObserverTarget && ((visible & (1 << grid.Room(cell))) == 0 || outside);
                if (hidden != item.Hidden)
                {
                    // Bind a newly spawned remote rig while it is still active. Mesh
                    // measurements need the actual armour and active child renderers.
                    // Do not advance animation, solve a pose or register a hidden body.
                    if (hidden && item.Pose != null && !item.Pose.ModelReady &&
                        SystemAPI.HasComponent<ActiveWeapon>(actor) &&
                        SystemAPI.TryGetSingleton<ItemRecipes>(out var recipes) && recipes.Book.IsCreated)
                    {
                        PoseInputSystem.ApplyArmor(item, SystemAPI.GetComponent<ActiveWeapon>(actor), ref recipes.Book.Value);
                        item.Pose.PrepareModel();
                    }
                    item.Hidden = hidden;
                    item.Fresh = true;
                    item.Object.SetActive(!hidden);
                }
                if (hidden) continue;
                // Remote LocalTransform already contains NetCode interpolation. Ease owner corrections only.
                Vector3 goal = pose.ValueRO.Position;
                item.Fresh |= (root.position - goal).sqrMagnitude > 1f;
                float blend = item.Fresh || !local ? 1f : 1f - Mathf.Exp(-42f * UnityEngine.Time.deltaTime);
                root.SetPositionAndRotation(Vector3.Lerp(root.position, goal, blend), pose.ValueRO.Rotation);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(ViewTransformSystem))]
    public partial class PoseInputSystem : SystemBase
    {
        private static string Key(ref ItemBook book, uint id) => id == 0 ? string.Empty : book.Lookup(id).Key.ToString();

        internal static void ApplyArmor(SlicePresentation.Instance item, in ActiveWeapon gear, ref ItemBook book)
        {
            ref var last = ref item.Gear;
            if (!item.Fresh && gear.Head == last.Head && gear.Chest == last.Chest && gear.Legs == last.Legs &&
                gear.Hands == last.Hands && gear.Feet == last.Feet && gear.Back == last.Back) return;
            item.Pose.PresentArmor(Key(ref book, gear.Head), Key(ref book, gear.Chest), Key(ref book, gear.Legs),
                Key(ref book, gear.Hands), Key(ref book, gear.Feet), Key(ref book, gear.Back));
            last = gear;
        }

        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            var clock = SystemAPI.GetSingleton<NetworkTime>();
            bool hasRecipes = SystemAPI.TryGetSingleton<ItemRecipes>(out var recipes) && recipes.Book.IsCreated;
            var heldItem = SystemAPI.TryGetSingleton<SliceControl>(out var controls) ? controls.HeldItem : 0;
            foreach (var (view, body, move, hp, reaction, actor) in SystemAPI.Query<RefRO<ViewId>, RefRO<KinematicCharacterBody>,
                         RefRO<MoveState>, RefRO<Health>, RefRO<HitReaction>>().WithEntityAccess())
            {
                var item = pool.Instances[view.ValueRO.Value];
                if (item.Hidden) continue;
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
                    frame.Preset = (int)k.VisualPreset;
                    frame.Archer = k.Preset == SliceLoadout.Archer;
                    frame.StandEye = k.Eye;
                    frame.LowEye = k.LowEye;
                    frame.Loaded = ammo.Loaded > 0;
                    frame.Shield = k.HasShield && !frame.Bow && !weapon.Unshielded;
                    frame.Guard = SystemAPI.GetComponent<GuardState>(actor).Raised.IsValid;
                    frame.Drawing = draw.Start.IsValid;
                    frame.Volley = draw.PreparedSkill > 0 && draw.PreparedSkill <= k.Abilities.Length &&
                        k.Abilities[draw.PreparedSkill - 1].Count == 3;
                    frame.BowShot = draw.Ready.IsValid && draw.Ready.IsNewerThan(tick);
                    frame.Charge = draw.Charge;
                    frame.Reloading = ammo.ReloadEnd.IsValid;
                    if (item.Pose != null)
                    {
                        if (hasRecipes && SystemAPI.HasComponent<ActiveWeapon>(actor))
                            ApplyArmor(item, SystemAPI.GetComponent<ActiveWeapon>(actor), ref recipes.Book.Value);
                        if (!frame.Dead && hasRecipes && SystemAPI.HasComponent<UtilityAppearance>(actor))
                        {
                            if (own && heldItem != 0 && recipes.Book.Value.Lookup(heldItem).Weapon == 0)
                                frame.UtilityKey = Key(ref recipes.Book.Value, heldItem);
                            var utility = SystemAPI.GetComponent<UtilityAppearance>(actor);
                            if (utility.Start.IsValid && utility.Duration > 0)
                            {
                                int elapsed = tick.TicksSince(utility.Start);
                                if (elapsed >= 0 && elapsed < utility.Duration)
                                {
                                    frame.UtilityItem = utility.Item;
                                    frame.UtilityKey = item.Frame.UtilityItem == utility.Item
                                        ? item.Frame.UtilityKey : Key(ref recipes.Book.Value, utility.Item);
                                    frame.UtilityProgress = (elapsed + 1f) / utility.Duration;
                                }
                            }
                        }
                        frame.Local = own;
                        frame.Fresh = item.Fresh;
                        // AirTicks uses the generous landing slowdown probe. Drive the pose
                        // from actual motor support so takeoff is not applied halfway up the jump.
                        frame.Grounded = move.ValueRO.Surface != 0;
                        frame.Sprinting = own && SystemAPI.HasComponent<PlayerCommand>(actor) && SystemAPI.GetComponent<PlayerCommand>(actor).Sprint;
                        ref var cls = ref SystemAPI.GetComponent<CharacterTuning>(actor).Class.Value;
                        float factor = SystemAPI.GetComponent<StatBlock>(actor).Movement;
                        if (weapon.Weapon != 0)
                        {
                            factor *= frame.Bow ? k.BowMove : weapon.Unshielded ? k.UnshieldedMove : k.SwordMove;
                            if (frame.Guard) factor *= k.GuardMove;
                            else if (frame.Drawing) factor *= k.DrawMove;
                            else if (frame.Reloading) factor *= k.ReloadMove;
                        }
                        frame.Walk = cls.moveSpeed * factor;
                        frame.Sprint = cls.sprintSpeed * factor;
                    }
                    if (frame.Reloading) frame.Reload = math.saturate(1f - ammo.ReloadEnd.TicksSince(tick) / (float)math.max(1, ammo.ReloadTicks > 0 ? ammo.ReloadTicks : k.Reload));
                    if (frame.Dead && hp.ValueRO.Hurt.IsValid)
                        frame.DeathAge = math.max(0, tick.TicksSince(hp.ValueRO.Hurt)) / (float)SliceRoom.Hz;
                    frame.HurtAge = reaction.ValueRO.Impact.IsValid
                        ? tick.TicksSince(reaction.ValueRO.Impact) / (float)SliceRoom.Hz : -1f;
                    frame.HurtDirection = reaction.ValueRO.ImpactDirection;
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
                        // Combo overrides and action speed are already baked into these
                        // ticks. Drive the visible blade on the same clock as its sweep.
                        const float seconds = 1f / SliceRoom.Hz;
                        frame.Pattern = step.Pattern;
                        frame.Windup = step.Windup * seconds;
                        frame.Active = (step.ActiveEnd - step.Windup) * seconds;
                        frame.Recovery = (step.End - step.ActiveEnd) * seconds;
                        frame.WallRecoil = step.Recoil * seconds;
                        frame.Elapsed = math.max(0, tick.TicksSince(weapon.Started)) / (float)SliceRoom.Hz;
                        frame.Recoiling = weapon.Stopped.IsValid;
                        frame.Swing = !frame.Recoiling;
                        if (frame.Swing && weapon.FirstMeleeHit.IsValid && weapon.FirstMeleeHit.IsNewerThan(weapon.Started))
                        {
                            // On a predicted body the hit may arrive after the contact pose.
                            // Never snap back through frames the viewer already saw.
                            float contact = weapon.FirstMeleeHit.TicksSince(weapon.Started) * seconds;
                            frame.HitStopAt = item.StoppedSwing == weapon.Started && item.Frame.HitStopAt > 0
                                ? item.Frame.HitStopAt : math.max(contact, item.Frame.Swing && own ? item.Frame.Elapsed : 0f);
                            item.StoppedSwing = weapon.Started;
                        }
                        if (frame.Recoiling)
                        {
                            frame.Stop = math.saturate((weapon.Stopped.TicksSince(weapon.Started) - step.Windup) /
                                (float)math.max(1, step.ActiveEnd - step.Windup));
                            frame.Recoil = math.saturate(tick.TicksSince(weapon.Stopped) / (float)math.max(1, step.Recoil));
                        }
                    }
                }
                if (item.Monster != null) frame.Fresh = item.Fresh;
                if (item.Pose == null || tick.IsValid) item.Fresh = false;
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
            SystemAPI.TryGetSingletonBuffer<EnemyProfile>(out var profiles,true);
            foreach (var (view,attack,hp,body) in SystemAPI.Query<RefRO<ViewId>,RefRO<AttackChoice>,RefRO<Health>,RefRO<KinematicCharacterBody>>())
            {
                var swing = attack.ValueRO.Swing;
                var item = pool.Instances[view.ValueRO.Value];
                if (item.Hidden) continue;
                if (item.Monster != null)
                {
                    int role = (int)ViewPrefabId.Role(item.Prefab)-1;
                    var profile = profiles.IsCreated && (uint)role < (uint)profiles.Length ? profiles[role] : default;
                    item.Monster.Present(attack.ValueRO,tick,hp.ValueRO,body.ValueRO.RelativeVelocity,item.Frame.Fresh,profile);
                }
                item.Frame.EnemyAttack = swing.IsValid && tick.TicksSince(swing) >= 0 &&
                    (attack.ValueRO.Windup > 0 || tick.TicksSince(swing) < SliceRoom.Hz);
            }
        }
    }

    // The local blade's first wall check otherwise enters the managed physics
    // query stack in the first frame of an attack. Keep both queries synchronous
    // so the hand still yields before the camera reads the corrected head pose.
    [BurstCompile]
    internal static class PoseContacts
    {
        [BurstCompile]
        public static void CorpseSupport(ref CollisionWorld world, in float3 feet, out float3 point, out float3 normal)
        {
            point = feet;
            normal = math.up();
            var ray = new RaycastInput { Start = feet + math.up() * .08f, End = feet - math.up() * 8f,
                Filter = new CollisionFilter { BelongsTo = (uint)CollisionLayers.Body, CollidesWith = (uint)CollisionLayers.World } };
            if (!world.CastRay(ray, out var hit) || hit.SurfaceNormal.y <= .45f) return;
            point = hit.Position;
            // Span several treads. A single contact normal on stairs is always flat.
            float3 slope = default;
            for (int i = 0; i < 4; i++)
            {
                float3 axis = i < 2 ? new float3(1,0,0) : new float3(0,0,1);
                float3 offset = axis * ((i & 1) == 0 ? .6f : -.6f);
                ray.Start = point + offset + math.up() * .55f;
                ray.End = point + offset - math.up() * .55f;
                if (world.CastRay(ray, out var sample) && sample.SurfaceNormal.y > .45f)
                    slope += offset * ((sample.Position.y - point.y) / (.6f * .6f * 2f));
            }
            normal = math.normalize(math.up() - slope);
        }

        [BurstCompile]
        public static int Blade(ref CollisionWorld world, in float3 start, in float3 end,
            in CollisionFilter solids, out float3 point)
        {
            // RaycastInput.QueryContext contains a bool. Construct it on the Burst
            // side so only blittable parameters cross the direct-call boundary.
            var ray = new RaycastInput { Start = start, End = end, Filter = solids };
            point = default;
            if (!world.CastRay(ray, out var hit)) return 0;
            point = hit.Position + hit.SurfaceNormal * .005f;
            return 1;
        }

        [BurstCompile]
        public static int Eyes(ref CollisionWorld world, in float3 origin, in float3 reach,
            in CollisionFilter solids, out float3 offset)
        {
            const float clearance = .16f;
            offset = default;
            float length = math.length(reach);
            if (length <= .001f || !world.SphereCast(origin, clearance, reach / length, length, out var wall, solids))
                return 0;
            offset = reach * (wall.Fraction - 1f);
            return 1;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(PoseInputSystem))]
    public partial class WeaponViewSystem : SystemBase
    {
#if EMBER_RAID_SAMPLE
        private static readonly bool traceCosts =
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-ember-sample-phases") >= 0;
#endif
        // A single curve in world space, sampled backwards from the ballistic tip.
        // Match the visible shaft on the last frame before release and converge on
        // the authority trace. Rollback and pool reuse cannot connect two trails.
        private static void PresentFlight(GameObject model, in ProjectileState shot, SlicePresentation.Instance item)
        {
            Vector3 velocity = shot.Velocity;
            Vector3 tip = shot.Position;
            var turn = velocity.sqrMagnitude > 1e-8f ? Quaternion.LookRotation(velocity) : Quaternion.identity;
            if (item.Monster != null)
            {
                model.transform.SetPositionAndRotation(tip, turn);
                return;
            }

            if (item.Launched != shot.Born && (!item.Launched.IsValid || shot.Born.IsNewerThan(item.Launched)))
            {
                item.Launched = shot.Born;
                Vector3 offset = item.ReadyTip - (Vector3)shot.Origin;
                item.LaunchShift = item.TipTick.IsValid && math.abs(shot.Born.TicksSince(item.TipTick)) <= SliceRoom.Hz / 5
                    && offset.sqrMagnitude < 2.25f ? offset : Vector3.zero;
                item.LaunchWing = item.LaunchShift != Vector3.zero ? item.ReadyWing : Vector3.zero;
            }
            Vector3 shift = item.Launched == shot.Born ? item.LaunchShift + (shot.Lane - 1) * item.LaunchWing : Vector3.zero;
            // A missing pose sample (e.g. a newly visible shooter) must not put
            // the fletching on the near plane of the shooter's camera.
            if (item.Frame.Local && shift == Vector3.zero && shot.Range < .7f)
            {
                model.SetActive(false);
                return;
            }
            float range = shot.Range;
            float speed = Mathf.Max(1f, velocity.magnitude);
            float gravity = shot.Gravity;
            Vector3 Point(float t)
            {
                float distance = Mathf.Max(0, range - t * speed);
                Vector3 past = tip - velocity * t - Vector3.up * (.5f * gravity * t * t);
                float blend = Mathf.SmoothStep(1, 0, distance / 5f);
                return past + shift * blend;
            }
            model.transform.SetPositionAndRotation(Point(0), turn);
            if (!model.TryGetComponent<LineRenderer>(out var streak)) return;
            float seconds = Mathf.Min(.28f, Mathf.Max(0, range - (shift == Vector3.zero ? .7f : 0)) / speed);
            streak.enabled = seconds > 0;
            if (!streak.enabled) return;
            for (int i = 0; i < streak.positionCount; i++)
                streak.SetPosition(i, Point(seconds * i / (streak.positionCount - 1)));
        }

        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            bool hasWorld = SystemAPI.TryGetSingleton<PhysicsWorldSingleton>(out var physics);
            var solids = new CollisionFilter
                { BelongsTo = (uint)CollisionLayers.Projectile, CollidesWith = (uint)CollisionLayers.World };
            foreach (var (view, actor) in SystemAPI.Query<RefRO<ViewId>>().WithAll<ViewPrefabId>().WithEntityAccess())
            {
                var item = pool.Instances[view.ValueRO.Value];
#if EMBER_RAID_SAMPLE
                double poseStart = traceCosts ? UnityEngine.Time.realtimeSinceStartupAsDouble : 0;
#endif
                if (!item.Hidden)
                {
                    if (item.Frame.Dead && item.Pose != null && hasWorld)
                    {
                        var origin = item.Object.transform.position;
                        if (item.Frame.Fresh || item.CorpseFloor.normal.y == 0f || (origin - item.CorpseOrigin).sqrMagnitude > .0004f)
                        {
                            var world = physics.CollisionWorld;
                            PoseContacts.CorpseSupport(ref world, origin, out var point, out var normal);
                            item.CorpseOrigin = origin;
                            item.CorpseFloor = new UnityEngine.Plane(normal, point);
                        }
                        item.Frame.CorpseFloor = item.CorpseFloor;
                    }
                    if (item.Pose != null) item.Pose.Present(in item.Frame);
                    else item.Body?.Present(in item.Frame);
                }
#if EMBER_RAID_SAMPLE
                double wallStart = traceCosts ? UnityEngine.Time.realtimeSinceStartupAsDouble : 0;
#endif
                if (!item.Hidden && !item.Frame.Dead && item.Pose != null && hasWorld)
                {
                    var world = physics.CollisionWorld;
#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
                    item.Braced = false;
                    item.BraceEyeStep = 0f;
#endif
                    if ((item.Frame.Swing || item.Frame.Recoiling) && item.Pose.Blade(out var grip, out var tip))
                    {
                        if (PoseContacts.Blade(ref world, grip, tip, solids, out var point) != 0)
                        {
#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
                            bool track = item.Pose.TryEye(out var beforeBrace);
#endif
                            item.Pose.Brace((Vector3)point - tip);
#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
                            if (track && item.Pose.TryEye(out var afterBrace))
                            {
                                item.Braced = true;
                                item.BraceEyeStep = Vector3.Distance(beforeBrace,afterBrace);
                            }
#endif
                        }
                    }

                    // A lunge can carry the eyes beyond the character capsule, even
                    // after the blade has rebounded. Sweep from inside that capsule
                    // to the posed eyes, including helmet and near-plane clearance.
                    if (item.Pose.TryEye(out var eye))
                    {
                        float3 origin = item.Object.transform.position;
                        origin.y = eye.y;
                        float3 reach = (float3)eye - origin;
                        if (PoseContacts.Eyes(ref world, origin, reach, solids, out var offset) != 0)
                            item.Pose.YieldToWall((Vector3)offset);
                    }
                }
#if EMBER_RAID_SAMPLE
                double end = traceCosts ? UnityEngine.Time.realtimeSinceStartupAsDouble : 0;
                if (end-poseStart > .004)
                    Debug.Log($"[RaidPhase] {(item.Frame.Swing ? "swing" : "body")}={UnityEngine.Time.frameCount} local={item.Frame.Local} pose={(wallStart-poseStart)*1000:F2} wall={(end-wallStart)*1000:F2} fresh={item.Frame.Fresh} preset={item.Frame.Preset} bow={item.Frame.Bow} dead={item.Frame.Dead}");
#endif
                if (!SystemAPI.HasBuffer<ProjectileState>(actor) || (item.Pose == null && item.Monster == null)) continue;
                var flight = SystemAPI.GetBuffer<ProjectileState>(actor);
                if (!item.Hidden && item.Pose != null && item.Frame.Bow && item.Frame.Loaded &&
                    item.Pose.ReleaseTip(out var tipPosition, out var wing))
                {
                    var clock = SystemAPI.GetSingleton<NetworkTime>();
                    item.TipTick = item.Frame.Local ? clock.ServerTick : clock.InterpolationTick;
                    item.ReadyTip = tipPosition;
                    item.ReadyWing = wing;
                }
                for (int i = 0; i < flight.Length; i++)
                {
                    uint source = flight[i].Weapon;
                    if (item.Arrows.Count <= i || item.ArrowWeapons[i] != source)
                    {
                        var visual = SystemAPI.GetComponent<CombatKitRef>(actor).Value.Value.VisualPreset;
                        if (source != 0 && SystemAPI.HasBuffer<EquippableKit>(actor) &&
                            EquippableKit.TryFind(SystemAPI.GetBufferLookup<EquippableKit>(true)[actor], source, out var launched))
                            visual = launched.Visual;
                        var arrow = item.Monster != null ? item.Monster.CreateProjectile() : item.Pose.CreateArrow((int)visual);
                        if (i == item.Arrows.Count)
                        {
                            item.Arrows.Add(arrow);
                            item.ArrowWeapons.Add(source);
                        }
                        else
                        {
                            item.Arrows[i].SetActive(false);
                            UnityEngine.Object.Destroy(item.Arrows[i]);
                            item.Arrows[i] = arrow;
                            item.ArrowWeapons[i] = source;
                        }
                    }
                    var model = item.Arrows[i];
                    if (!model.activeSelf) model.SetActive(true);
                    PresentFlight(model, flight[i], item);
                }
                for (int i = item.Arrows.Count-1; i >= flight.Length; --i)
                {
                    if (item.Monster == null)
                    {
                        if (item.Arrows[i].activeSelf) item.Arrows[i].SetActive(false);
                    }
                    else
                    {
                        item.Monster.EndProjectile(item.Arrows[i],SystemAPI.GetComponent<AttackChoice>(actor));
                        item.Arrows.RemoveAt(i);
                        item.ArrowWeapons.RemoveAt(i);
                    }
                }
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
                if (instance.Pose != null && instance.Pose.CameraEye(pool.FirstPerson && !instance.Frame.Dead, out var eye))
                {
                    pool.Camera.transform.SetPositionAndRotation(eye, Quaternion.Euler(aim.y, aim.x, 0));
                    continue;
                }
                var rotation = Quaternion.Euler(aim.y + 12, aim.x, 0);
                ref var k = ref kit.ValueRO.Value.Value;
                float height = instance.Pose != null ? k.Eye - instance.Pose.CrouchDrop
                    : move.ValueRO.Crouched ? k.LowEye : k.Eye;
                var center = root.position + Vector3.up * height;
                pool.Camera.transform.SetPositionAndRotation(center + rotation * new Vector3(.52f, 0, -2.7f), rotation);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(CameraFollowSystem))]
    [RequireMatchingQueriesForUpdate]
    public partial class ViewDespawnSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            using var ecb = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);
            foreach (var (view, actor) in SystemAPI.Query<RefRO<ViewId>>().WithNone<ViewPrefabId>().WithEntityAccess())
            {
                pool.Instances[view.ValueRO.Value].ClearProjectiles();
                pool.Instances[view.ValueRO.Value].Pose?.CameraEye(false, out _);
                pool.Instances[view.ValueRO.Value].Hidden = false;
                pool.Instances[view.ValueRO.Value].Object.SetActive(false);
                ecb.RemoveComponent<ViewId>(actor);
            }
            ecb.Playback(EntityManager);
        }
    }
}
