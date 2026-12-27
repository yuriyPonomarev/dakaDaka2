using System.Collections.Generic;
using Emberdelve.Components;
using Unity.CharacterController;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;

namespace Emberdelve.View
{
    public interface ISlicePose
    {
        void Present(float speed, bool crouched, bool grounded, bool dead, float swingElapsed);
    }

    public sealed class SlicePresentation
    {
        public GameObject Player, Enemy;
        public Camera Camera;
        public sealed class Instance
        {
            public GameObject Object;
            public ISlicePose Pose;
            public int Prefab;
            public bool Fresh;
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
            var go = Object.Instantiate(prefab == 1 ? Player : Enemy);
            Instances.Add(new Instance { Object = go, Pose = go.GetComponent<ISlicePose>(), Prefab = prefab, Fresh = true });
            go.SetActive(true);
            return Instances.Count - 1;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ViewSpawnSystem : SystemBase
    {
        public SlicePresentation Pool { get; set; }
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
                float elapsed = -1;
                if (SystemAPI.HasComponent<WeaponState>(actor))
                {
                    var clock = SystemAPI.GetSingleton<NetworkTime>();
                    var tick = local ? clock.ServerTick : clock.InterpolationTick;
                    var onset = SystemAPI.GetComponent<WeaponState>(actor).Started;
                    if (tick.IsValid && onset.IsValid) elapsed = tick.TicksSince(onset) / (float)SliceRoom.Hz;
                }
                item.Pose?.Present(math.length(body.ValueRO.RelativeVelocity.xz), move.ValueRO.Crouched,
                    body.ValueRO.IsGrounded, hp.ValueRO.Value <= 0, elapsed);
                if (!local || !pool.Camera) continue;
                float2 aim = SystemAPI.GetComponent<LookAngles>(actor).Degrees;
                var rotation = Quaternion.Euler(aim.y + 12, aim.x, 0);
                var center = root.position + Vector3.up * (move.ValueRO.Crouched ? 1.05f : 1.66f);
                pool.Camera.transform.SetPositionAndRotation(center + rotation * new Vector3(.52f, 0, -2.7f), rotation);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)), UpdateAfter(typeof(ViewTransformSystem))]
    public partial class ViewDespawnSystem : SystemBase
    {
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null) return;
            using var ecb = new EntityCommandBuffer(Unity.Collections.Allocator.Temp);
            foreach (var (view, actor) in SystemAPI.Query<RefRO<ViewId>>().WithNone<ViewPrefabId>().WithEntityAccess())
            {
                pool.Instances[view.ValueRO.Value].Object.SetActive(false);
                ecb.RemoveComponent<ViewId>(actor);
            }
            ecb.Playback(EntityManager);
        }
    }
}
