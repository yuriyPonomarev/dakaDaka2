#if UNITY_EDITOR
using System;
using Emberdelve.Components;
using Emberdelve.Movement;
using Emberdelve.Net.Rules;
using Emberdelve.Simulation.Player;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    internal static class SliceRoute
    {
        public static int Compare(World server)
        {
            var em = server.EntityManager;
            using var query = em.CreateEntityQuery(typeof(SliceRoom));
            var prefab = query.GetSingleton<SliceRoom>().Player;
            var tuning = em.GetComponentData<CharacterTuning>(prefab);
            ref var cls = ref tuning.Class.Value;
            var parameters = new MoveParamsData
            {
                Walk = cls.moveSpeed, Crouch = cls.crouchSpeed, Sprint = cls.sprintSpeed,
                JumpHeight = cls.jumpHeight, StandHeight = cls.standHeight, CrouchHeight = cls.crouchHeight, GroundMask = 1
            };
            var boxes = GameObject.Find("Practice hall").GetComponentsInChildren<BoxCollider>();
            foreach (var box in boxes) box.enabled = true;
            Physics.SyncTransforms();
            using var actors = em.CreateEntityQuery(typeof(MoveState), typeof(Simulate));
            using var active = actors.ToEntityArray(Allocator.Temp);
            foreach (var actor in active) em.SetComponentEnabled<Simulate>(actor, false);
            int passed = 0;
            try
            {
                if (Lane(server, prefab, parameters, "flat", -12, .05f)) passed++;
                if (Lane(server, prefab, parameters, "steps", -9, .1f)) passed++;
                if (Lane(server, prefab, parameters, "slope", -6, .1f)) passed++;
                if (Lane(server, prefab, parameters, "jump", -3, .05f)) passed++;
                if (Lane(server, prefab, parameters, "wall", 4.45f, .05f)) passed++;
                if (Lane(server, prefab, parameters, "door", 10, .05f)) passed++;
            }
            finally
            {
                foreach (var actor in active) em.SetComponentEnabled<Simulate>(actor, true);
                foreach (var box in boxes) box.enabled = false;
            }
            return passed;
        }

        private static bool Lane(World world, Entity prefab, MoveParamsData stats, string lane, float x, float tolerance)
        {
            const float dt = 1f / SliceRoom.Hz;
            var em = world.EntityManager;
            var actor = em.Instantiate(prefab);
            var start = new Vector3(x, .02f, -2f);
            em.SetComponentData(actor, LocalTransform.FromPosition(start));
            em.SetComponentEnabled<Simulate>(actor, true);
            var reference = new GameObject("PhysX baseline " + lane) { layer = 2 };
            reference.transform.position = start;
            var capsule = reference.AddComponent<CharacterController>();
            capsule.skinWidth = .03f;
            capsule.slopeLimit = 52;
            capsule.stepOffset = .32f;
            var legacy = reference.AddComponent<PlayerMovement>();
            if (!legacy.ApplyPredictionParams(in stats)) throw new InvalidOperationException("Legacy movement settings");
            int within = 0, oldTime = 0, newTime = 0, samples = 0;
            float peak = 0, crest = 0, takeoffSpeed = 0, landingSpeed = float.MaxValue;
            Vector3 current = start;
            try
            {
                world.GetExistingSystem<StatRecalcSystem>().Update(world.Unmanaged);
                double now = world.Time.ElapsedTime;
                for (int tick = 1; tick <= 220; tick++)
                {
                    bool jump = lane == "jump" && tick == 23;
                    bool crouch = lane == "door" && (tick == 23 || tick == 100);
                    var axes = new float2(lane == "wall" ? .2f : 0f, 1f);
                    var input = new PlayerCommand { Move = axes };
                    if (jump) input.Jump.Set();
                    if (crouch) input.Crouch.Set();
                    var old = new MoveInputFrame { MoveX = axes.x, MoveY = axes.y, Flags = MoveInputFrame.MakeFlags(false, jump, crouch) };
                    legacy.Step(in old, dt);
                    em.SetComponentData(actor, input);
                    world.PushTime(new TimeData(now + tick * dt, dt));
                    try
                    {
                        world.GetExistingSystem<MoveParamsSystem>().Update(world.Unmanaged);
                        world.GetExistingSystem<CharacterMoveSystem>().Update(world.Unmanaged);
                    }
                    finally { world.PopTime(); }
                    current = em.GetComponentData<LocalTransform>(actor).Position;
                    crest = Mathf.Max(current.y, crest);
                    if (lane == "jump")
                    {
                        var motion = em.GetComponentData<MoveState>(actor);
                        if (jump) takeoffSpeed = motion.Speed;
                        if (motion.LandingTicks > 0) landingSpeed = Mathf.Min(landingSpeed,motion.Speed);
                    }
                    float error = Vector3.Distance(reference.transform.position, current);
                    if (error <= tolerance) within++;
                    samples++;
                    peak = Mathf.Max(peak, error);
                    if (oldTime == 0 && reference.transform.position.z >= 3.6f) oldTime = tick;
                    if (newTime == 0 && current.z >= 3.6f) newTime = tick;
                    if (newTime > 0 && oldTime > 0) break;
                }
                if (lane == "jump")
                {
                    Debug.Log($"[SliceRoute] jump takeoff={takeoffSpeed:F3} landingMin={landingSpeed:F3}");
                    if (takeoffSpeed <= 0 || landingSpeed == float.MaxValue || landingSpeed < .95f * takeoffSpeed)
                        return false;
                }
                bool valid = within >= .95f * samples && newTime > 0 && oldTime > 0 &&
                    Mathf.Abs(newTime - oldTime) <= .02f * oldTime &&
                    (lane != "jump" || crest > .95f) && (lane != "steps" || crest > .5f) &&
                    (lane != "slope" || crest > .6f);
                Debug.Log($"[SliceRoute] {lane} within={within}/{samples} ticks={oldTime}/{newTime} max={peak:F3} " +
                    $"crest={crest:F3} old={reference.transform.position:F3} ecs={current:F3} valid={valid}");
                return valid;
            }
            finally
            {
                reference.SetActive(false);
                Object.Destroy(reference);
                em.DestroyEntity(actor);
            }
        }
    }
}
#endif
