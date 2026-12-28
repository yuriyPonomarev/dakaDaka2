using System;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.Simulation.World;
using Unity.Entities;
using Unity.NetCode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    [InitializeOnLoad]
    public static class EmberdelveNetEcsRaidGate
    {
        private const string Pending = "Emberdelve.NetEcsRaid";
        private const int Seed = 2043687868;
        private static int frame, checks, stage;
        private static NetworkTick started;
        private static int initial;
        private static double deadline;

        static EmberdelveNetEcsRaidGate()
        {
            if (Application.isBatchMode && SessionState.GetBool(Pending,false)) EditorApplication.update += Poll;
        }

        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            EditorSceneManager.OpenScene(EmberdelveEcsSliceBuilder.FloorScene);
            var launcher = Object.FindFirstObjectByType<SliceLauncher>();
            launcher.Players = 2;
            launcher.SimulateFloorTransport = true;
            launcher.FloorNumber = 1;
            launcher.FloorSeedValue = Seed;
            SessionState.SetBool(Pending,true);
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            EditorApplication.EnterPlaymode();
        }

        private static void Check(bool valid, string description)
        {
            if (!valid) throw new InvalidOperationException(description);
            ++checks;
        }

        private static void Finish(bool pass)
        {
            SessionState.EraseBool(Pending);
            EditorApplication.update -= Poll;
            EcsProbeGates.Report("NetEcsRaid",pass,checks);
        }

        private static T Read<T>(EntityManager em) where T : unmanaged, IComponentData
        {
            using var q = em.CreateEntityQuery(typeof(T));
            return q.GetSingleton<T>();
        }

        private static bool Snapshot(World world, int members, RaidPhase phase, out RaidSnapshot snapshot)
        {
            using var q = world.EntityManager.CreateEntityQuery(typeof(GhostOwnerIsLocal),typeof(RaidSnapshot));
            if (!q.TryGetSingleton(out snapshot)) return false;
            return snapshot.Members == members && snapshot.Phase == phase;
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || !Application.isPlaying || frame == Time.frameCount) return;
            frame = Time.frameCount;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (deadline == 0) deadline = now + 330;
                if (now > deadline) throw new TimeoutException("Raid stage " + stage);
                var game = Object.FindFirstObjectByType<SliceLauncher>();
                if (!game || game.Clients == null || game.Clients.Length != 2) return;
                var em = game.Server.EntityManager;
                var first = game.Clients[0];
                var second = game.Clients[1];
                if (stage == 0)
                {
                    ref var ready = ref second.Unmanaged.ResolveSystemStateRef(second.GetExistingSystem<FloorReadySystem>());
                    ready.Enabled = false;
                    if (!Snapshot(first,2,RaidPhase.Running,out var solo)) return;
                    var target = Read<PopulationTarget>(em);
                    Check(target.Ready && target.Bots == 1 && target.Enemies == 10,"Population");
                    using var monsters = em.CreateEntityQuery(typeof(EnemyBrain),typeof(ViewPrefabId),typeof(Health));
                    using var actors = monsters.ToEntityArray(Unity.Collections.Allocator.Temp);
                    int[] counts = new int[7], expected = { 0,3,3,1,2,0,1 }, hp = { 0,55,50,60,70,45,115 };
                    foreach (var actor in actors)
                    {
                        var role = em.GetComponentData<EnemyBrain>(actor).Stats.Kind;
                        Check(ViewPrefabId.Role(em.GetComponentData<ViewPrefabId>(actor).Value) == role &&
                            em.GetComponentData<Health>(actor).Max == hp[(int)role],"Wrong visual or health for "+role);
                        var tuning = em.GetComponentData<EnemyBrain>(actor).Stats;
                        ref var kit = ref em.GetComponentData<CombatKitRef>(actor).Value.Value;
                        Check(Mathf.Approximately(kit.Eye,AI.EnemyAgent.AttackEyeHeight),"Attack origin "+role);
                        if (!tuning.Ranged)
                        {
                            Check(kit.ComboLength == 3 && em.HasBuffer<MeleeContact>(actor),"Missing attack variants "+role);
                            for (int i = 0; i < kit.ComboLength; ++i)
                            {
                                ref var step = ref kit.Steps[i];
                                Check(step.Pattern == i && step.StartBand.y > 0 && step.Path.Length > 1 &&
                                    (step.Warning.Length == 65 || step.Warning.Length == 130) &&
                                    step.Path[0].Tick == step.Windup && step.Path[step.Path.Length-1].Tick == step.ActiveEnd &&
                                    step.End > step.ActiveEnd && step.ActiveEnd > step.Windup,"Wrong sweep "+role+" "+i);
                                if (step.TravelLength > 0) Check(step.Travel.Length == tuning.Windup+step.End+1,
                                    "Travel timeline "+role+" "+i);
                            }
                            if (role == Rules.CryptPostPlan.Kind.Widow)
                                Check(kit.Steps[2].PassThrough && kit.Steps[2].FollowUp == 0 && kit.Steps[2].Warning.Length == 130,"Widow spin and follow-up");
                        }
                        if (role == Rules.CryptPostPlan.Kind.Mage)
                            Check(tuning.Underhand > tuning.Angle && tuning.UnderhandChance > 0 && tuning.UnderhandChance < 1,
                                "Two fireball trajectories");
                        ++counts[(int)role];
                    }
                    for (int i = 0; i < counts.Length; ++i) Check(counts[i] == expected[i],"Crypt role "+i+" count "+counts[i]);
                    Check(Read<RaidSeed>(em).Value == Seed && Read<FloorPhase>(em).Status == FloorStatus.Ready,"Floor");
                    var clock = Read<RaidClock>(em);
                    started = clock.Started;
                    initial = clock.RemainingTicks;
                    Check(solo.Started.Equals(started) && started.IsValid && solo.Floor == 1 && solo.Alive == 2,"First owner");
                    Check(clock.DurationTicks == 600 * SliceRoom.Hz && solo.DurationTicks == clock.DurationTicks,"Config");
                    var edge = started;
                    edge.Add((uint)clock.DurationTicks-1);
                    Check(RaidClock.Remaining(edge,started,clock.DurationTicks) == 1 && solo.SecondsLeft(edge) == 1,"Last tick");
                    edge.Add(1);
                    Check(solo.SecondsLeft(edge) == 0 && RaidClock.Remaining(edge,started,0) == 0,"Time boundary");
                    Debug.Log("[Raid] floor=1, humans=1, bot=1, mobs=10, running");
                    ready.Enabled = true;
                    ++stage;
                }
                else if (stage == 1)
                {
                    if (!Snapshot(first,3,RaidPhase.Running,out var a) || !Snapshot(second,3,RaidPhase.Running,out var b)) return;
                    Check(a.Alive == 3 && b.Alive == 3 && b.Started.Equals(started) && a.Started.Equals(started),"Late owner");
                    Check(Read<RaidClock>(em).RemainingTicks < initial,"Clock restarted or stopped");
                    var client = second.EntityManager;
                    using var conn = client.CreateEntityQuery(typeof(NetworkId));
                    client.AddComponent<NetworkStreamRequestDisconnect>(conn.GetSingletonEntity());
                    Debug.Log("[Raid] late owner received the original start tick, disconnect requested");
                    ++stage;
                }
                else if (stage == 2)
                {
                    if (!Snapshot(first,2,RaidPhase.Running,out var alone)) return;
                    using var members = em.CreateEntityQuery(typeof(RosterEntry));
                    var roster = members.GetSingletonBuffer<RosterEntry>(true);
                    int left = 0;
                    foreach (var entry in roster)
                        if (!entry.Connected && !entry.Bot && !entry.Eliminated) ++left;
                    Check(roster.Length == 3 && left == 1 && alone.Alive == 2 && alone.Started.Equals(started),"Disconnect treated as death");
                    // Advance only the test clock to its last two ticks, keeping transport time intact.
                    using var timer = em.CreateEntityQuery(ComponentType.ReadWrite<RaidClock>());
                    var clock = timer.GetSingleton<RaidClock>();
                    clock.Started.Subtract((uint)clock.DurationTicks-2);
                    timer.SetSingleton(clock);
                    Debug.Log("[Raid] detached member retained, advancing clock");
                    ++stage;
                }
                else if (Snapshot(first,2,RaidPhase.Expired,out var final))
                {
                    Check(Read<RaidState>(em).Phase == RaidPhase.Expired && Read<RaidClock>(em).Expired,"Timeout");
                    Check(Read<FloorPhase>(em).Status == FloorStatus.Closed && final.Finished &&
                        final.SecondsLeft(Read<NetworkTime>(em).ServerTick) == 0,"Floor did not close");
                    Debug.Log("[Raid] server and owner expired, floor closed");
                    Finish(true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[Raid] " + ex);
                Finish(false);
            }
        }
    }
}
