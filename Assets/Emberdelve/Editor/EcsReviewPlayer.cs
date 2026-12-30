#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.View;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    // Mirror-only review drivers in Tools/Art and Tools/Audio share the real local ghost.
    // Never use a host or a remote client as a writable test world.
    public sealed class EcsReviewPlayer
    {
        private readonly SliceLauncher game;
        private readonly Entity actor;
        private readonly World client;
        private readonly RoomViewSystem view;
        private EntityManager Client => client.EntityManager;
        private EntityManager Server
        {
            get
            {
                if (!IsInPlay || game.Launch.Mode != LaunchMode.Offline || game.Server?.IsCreated != true)
                    throw new InvalidOperationException("A live private offline world is required");
                return game.Server.EntityManager;
            }
        }

        private EcsReviewPlayer(SliceLauncher session, Entity owner)
        {
            game = session;
            actor = owner;
            client = session.PresentedClient;
            view = client.GetExistingSystemManaged<RoomViewSystem>();
        }

        public static EcsReviewPlayer Find()
        {
            var game = SliceLauncher.Presented;
            if (!game || game.Launch.Mode != LaunchMode.Offline || !game.Camera ||
                game.FindLocalActor(out var owner) != 1) return null;
            var player = new EcsReviewPlayer(game,owner);
            if (!player.IsInPlay || player.view == null || !player.Client.HasComponent<ViewId>(owner) ||
                !player.Client.HasComponent<FootstepPhase>(owner)) return null;
            return player;
        }

        public bool IsInPlay => game && game.PresentedClient == client && client.IsCreated &&
            Client.Exists(actor) && Client.HasComponent<RaidSnapshot>(actor) && Client.HasComponent<Health>(actor) &&
            CurrentHealth > 0 && !Client.GetComponentData<RaidSnapshot>(actor).Finished;
        public float CurrentHealth => Client.GetComponentData<Health>(actor).Value;
        public Vector3 Position => Client.GetComponentData<LocalTransform>(actor).Position;
        public float Yaw => Client.GetComponentData<LookAngles>(actor).Degrees.x;
        public Camera Camera => game.Camera;
        public FootstepPhase Steps => Client.GetComponentData<FootstepPhase>(actor);
        public int Swings => Client.GetComponentData<WeaponState>(actor).Swings;
        public IEnumerable<GameObject> Rooms => view.ReviewRooms.Where(room => room);
        public void Aim(float yaw, float pitch) => Input(aim: new float2(yaw,pitch));
        public void Move(Vector2? direction) => Input(direction ?? Vector2.zero);

        public void Input(Vector2? move = null, float2? aim = null, bool jump = false,
            bool? attack = null, bool? interact = null)
        {
            if (!IsInPlay) throw new InvalidOperationException("The review actor left the raid");
            using var query = Client.CreateEntityQuery(typeof(SliceControl));
            var state = query.GetSingleton<SliceControl>();
            if (!state.Automated) state.Next = new PlayerCommand { Aim = Client.GetComponentData<LookAngles>(actor).Degrees };
            state.Automated = true;
            if (move.HasValue) state.Next.Move = new float2(move.Value.x,move.Value.y);
            if (aim.HasValue) state.Next.Aim = aim.Value;
            if (jump) state.Next.Jump.Set();
            if (attack.HasValue && attack.Value != state.Next.AttackHeld)
            {
                if (attack.Value) state.Next.Attack.Set();
                else state.Next.Release.Set();
                state.Next.AttackHeld = attack.Value;
            }
            if (interact.HasValue) state.Next.Interact = interact.Value;
            query.SetSingleton(state);
        }

        public void Release()
        {
            if (!game || game.PresentedClient != client || !client.IsCreated) return;
            using var query = Client.CreateEntityQuery(typeof(SliceControl));
            if (!query.TryGetSingleton<SliceControl>(out var state)) return;
            if (state.Automated) state.Aim = state.Next.Aim;
            state.Automated = false;
            state.Next = default;
            query.SetSingleton(state);
        }

        // Restrict the freeze switch to the art inspection fixtures. Audio reviews leave AI live.
        public int FreezeActors()
        {
            var em = Server;
            using var room = em.CreateEntityQuery(typeof(SliceRoom));
            var state = room.GetSingleton<SliceRoom>();
            state.FreezeEnemies = true;
            room.SetSingleton(state);
            using var enemies = em.CreateEntityQuery(typeof(EnemyBrain));
            using var bots = em.CreateEntityQuery(typeof(BotBrain));
            return enemies.CalculateEntityCount() + bots.CalculateEntityCount();
        }

        public void RequireFrozen()
        {
            using var room = Server.CreateEntityQuery(typeof(SliceRoom));
            if (!room.GetSingleton<SliceRoom>().FreezeEnemies)
                throw new InvalidOperationException("AI was not frozen in the inspection world");
        }

        public IEnumerable<GameObject> Models(PropKind kind)
        {
            using var props = Client.CreateEntityQuery(typeof(FloorProp));
            using var entities = props.ToEntityArray(Allocator.Temp);
            var result = new List<GameObject>();
            foreach (var e in entities)
                if (Client.GetComponentData<FloorProp>(e).Kind == kind && view.ReviewProp(e) is GameObject go && go)
                    result.Add(go);
            return result;
        }

        // Geometry inspection only. Change the private server fixture, then wait for the real
        // replicated prop and client model to catch up before recording an open/closed state.
        public IEnumerator SetFixture(GameObject model, bool changed)
        {
            var em = Server;
            Entity target = Entity.Null;
            using (var props = Client.CreateEntityQuery(typeof(FloorProp)))
            using (var list = props.ToEntityArray(Allocator.Temp))
                foreach (var e in list) if (view.ReviewProp(e) == model) { target = e; break; }
            if (target == Entity.Null) throw new InvalidOperationException("Fixture is no longer visible");
            var prop = Client.GetComponentData<FloorProp>(target);
            bool found = false;
            using (var query = em.CreateEntityQuery(typeof(FloorProp)))
            using (var list = query.ToEntityArray(Allocator.Temp))
                foreach (var e in list)
                {
                    var candidate = em.GetComponentData<FloorProp>(e);
                    if (candidate.Kind != prop.Kind || candidate.Index != prop.Index || candidate.Room != prop.Room) continue;
                    if (prop.Kind == PropKind.Door)
                    {
                        var latch = em.GetComponentData<DoorLatch>(e);
                        latch.Open = changed;
                        em.SetComponentData(e,latch);
                    }
                    else if (prop.Kind == PropKind.Lamp) em.SetComponentData(e,new WorldLight { Dark = changed });
                    else throw new InvalidOperationException("Expected a lamp or a door");
                    found = true;
                    break;
                }
            if (!found) throw new InvalidOperationException("Missing server fixture");
            for (float end = Time.realtimeSinceStartup + 4; Time.realtimeSinceStartup < end;)
            {
                yield return null;
                if (Client.Exists(target) && Client.GetComponentData<PropState>(target).Changed == changed) yield break;
            }
            throw new TimeoutException("Server fixture change did not reach the local client");
        }
    }
}
#endif
