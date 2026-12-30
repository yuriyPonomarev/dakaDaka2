#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Emberdelve.App;
using Emberdelve.Components;
using Emberdelve.View;
using Unity.CharacterController;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Networking.Transport.Utilities;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    [InitializeOnLoad]
    public static class EmberdelveNetEcsSliceGate
    {
        private const string Pending = "Emberdelve.NetEcsSlice";
        private static readonly int[] Rtt = { 0, 50, 150 };
        private static int _checks, _phase, _bad, _lastFrame;
        private static bool _sent;
        private static bool _archery;
        private static RewindSample _rewind;
        private static int _action;
        private static double _nextAction;
        private static float _startHp;
        private static int _startDamage;
        private static double _start, _deadline, _nextLog;
        private static readonly float[] Peak = new float[2];
        private static readonly float3[] Previous = new float3[2];
        private static float _largest, _excess;
        private static int _swingSounds, _hitSounds;
        private static SliceLauncher _game;

        static EmberdelveNetEcsSliceGate()
        {
            if (Application.isBatchMode && SessionState.GetBool(Pending, false)) EditorApplication.update += Poll;
        }

        public static void Run()
        {
            EcsProbeGates.RequireBatch();
            EditorSceneManager.OpenScene(EmberdelveEcsSliceBuilder.MainScene);
            SessionState.SetBool(Pending, true);
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            EditorApplication.EnterPlaymode();
        }

        private static void Check(bool valid, string context)
        {
            _checks++;
            if (valid) return;
            _bad++;
            Debug.LogError("[Slice] " + context);
        }

        private static void Finish()
        {
            SessionState.EraseBool(Pending);
            EditorApplication.update -= Poll;
            EcsProbeGates.Report("NetEcsSlice", _bad == 0, _checks);
        }

        private static int Count<T>(World world) where T : unmanaged, IComponentData
        {
            using var q = world.EntityManager.CreateEntityQuery(typeof(T));
            return q.CalculateEntityCount();
        }

        private static T Read<T>(World world) where T : unmanaged, IComponentData
        {
            using var q = world.EntityManager.CreateEntityQuery(typeof(T));
            return q.GetSingleton<T>();
        }

        private static Entity Owner(World world)
        {
            using var q = world.EntityManager.CreateEntityQuery(typeof(PlayerCommand), typeof(GhostOwnerIsLocal));
            using var local = q.ToEntityArray(Allocator.Temp);
            return local.Length == 1 ? local[0] : Entity.Null;
        }

        // Reattach the exact body returned by the real client disconnect. A fresh
        // clone, or a weapon change that rebuilds renderers, would mask a stale rig.
        private static void CheckPooledEquipment(World client, SlicePresentation.Instance disconnected)
        {
            var spawn = client.GetExistingSystemManaged<ViewSpawnSystem>();
            var release = client.GetExistingSystemManaged<ViewDespawnSystem>();
            var pool = spawn.Pool;
            var em = client.EntityManager;
            foreach (var ranged in new[] { false, true })
            {
                int prefab = ranged ? 3 : disconnected.Prefab;
                var frame = new SlicePoseFrame
                {
                    Fresh = true, StandEye = 1.65f, LowEye = 1.1f, Walk = 3, Sprint = 5, Grounded = true,
                    Archer = ranged, Bow = ranged, Shield = !ranged, Loaded = true,
                    Preset = (int)(ranged ? SliceLoadout.Archer : SliceLoadout.Warrior)
                };
                Entity actor = Entity.Null;
                SlicePresentation.Instance Rent()
                {
                    actor = em.CreateEntity(typeof(ViewPrefabId));
                    em.SetComponentData(actor, new ViewPrefabId { Value = prefab });
                    spawn.Update();
                    var item = pool.Instances[em.GetComponentData<ViewId>(actor).Value];
                    Check(item.Fresh && !item.Hidden && item.Object.activeSelf, "Returned body must be active and fresh");
                    item.Pose.PresentArmor("barbute", "", "", "", "", "");
                    item.Pose.Present(frame);
                    item.Fresh = false;
                    return item;
                }
                void Release()
                {
                    em.DestroyEntity(actor);
                    release.Update();
                    Check(!em.Exists(actor), "Retired actor still owns the pooled body");
                    actor = Entity.Null;
                }
                var before = Rent();
                if (!ranged) Check(ReferenceEquals(before, disconnected), "Failed to reuse disconnected player");
                var root = before.Object;
                bool Shown(Renderer r) => r && r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;
                Renderer[] Parts(string name) => root.GetComponentsInChildren<Transform>(true)
                    .Where(t => t.name == name && t.gameObject.activeInHierarchy)
                    .SelectMany(t => t.GetComponentsInChildren<Renderer>(true)).Where(Shown).ToArray();
                var main = Parts("RemoteMainHand");
                var other = Parts(ranged ? "HipQuiver" : "RemoteOffHand");
                var helmet = root.GetComponentsInChildren<Renderer>(true)
                    .Where(r => r.name.StartsWith("Worn_barbute_", StringComparison.Ordinal) && Shown(r)).ToArray();
                string label = ranged ? "bow and quiver" : "sword and shield";
                Check(main.Length > 0 && other.Length > 0 && helmet.Length > 0,
                    $"Missing initial {label} or helmet: {main.Length}/{other.Length}/{helmet.Length}");
                var dead = frame;
                dead.Fresh = false;
                dead.Dead = true;
                dead.CorpseFloor = new UnityEngine.Plane(Vector3.up,root.transform.position);
                before.Pose.Present(dead);
                Check(!main.Any(Shown) && !other.Any(Shown) && helmet.All(Shown), "Corpse equipment " + label);
                Release();
                Check(!root.activeSelf, "Retired body remained visible");
                var after = Rent();
                Check(ReferenceEquals(before, after) && after.Object == root, "Pool replaced the body " + label);
                Check(main.All(Shown) && other.All(Shown) && helmet.All(Shown), "Cached equipment not restored " + label);
                after.Pose.PresentArmor("", "", "", "", "", "");
                Check(!helmet.Any(Shown), "Previous owner's helmet visible on empty loadout");
                Debug.Log($"[SlicePool] {label} instance={root.GetInstanceID()} main={main.Length} secondary={other.Length} armor={helmet.Length}");
                Release();
            }
        }

        private static void Poll()
        {
            if (!EditorApplication.isPlaying || !Application.isPlaying || Time.frameCount == _lastFrame) return;
            _lastFrame = Time.frameCount;
            try
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (_deadline == 0) _deadline = now + 100;
                if (now > _deadline) throw new TimeoutException("Waiting for both clients and ghosts in phase " + _phase);
                if (!_game) _game = Object.FindFirstObjectByType<SliceLauncher>();
                if (!_game || _game.Clients == null || _game.Clients.Any(w => w == null)) return;
                var server = _game.Server;
                var clients = _game.Clients;
                if (_phase == Rtt.Length)
                {
                    if (Count<PlayerIdentity>(server) != 2 || Count<ViewId>(clients[0]) != 2) return;
                    var pool = clients[0].GetExistingSystemManaged<ViewSpawnSystem>().Pool;
                    Check(pool.Instances.Count(v => !v.Object.activeSelf) == 1, "Disconnected view not pooled");
                    Debug.Log("[Slice] disconnect: one actor removed, two views remain");
                    CheckPooledEquipment(clients[0], pool.Instances.Single(v => !v.Object.activeSelf));
                    EcsBattlePlayback.Run(server, Check);
                    using var room = server.EntityManager.CreateEntityQuery(typeof(SliceRoom));
                    var presets = server.EntityManager.GetBuffer<RoomLoadout>(room.GetSingletonEntity(), true);
                    EcsRosterReplay.Run(server.EntityManager.GetComponentData<CombatKitRef>(presets[(int)SliceLoadout.Warrior].Prefab),
                        server.EntityManager.GetComponentData<CombatKitRef>(presets[(int)SliceLoadout.Archer].Prefab),
                        server.EntityManager.GetComponentData<CombatKitRef>(room.GetSingleton<SliceRoom>().Enemy));
                    Finish();
                    return;
                }
                if (Count<PlayerIdentity>(server) != 3 || clients.Any(w => Count<PlayerIdentity>(w) != 3 ||
                    Owner(w) == Entity.Null) || Count<ViewId>(clients[0]) != 3)
                {
                    if (now < _nextLog) return;
                    _nextLog = now + 5;
                    foreach (var w in new[] { server, clients[0], clients[1] })
                        Debug.Log($"[Slice] {w.Name} room={Count<SliceRoom>(w)} ids={Count<NetworkId>(w)} " +
                            $"inGame={Count<NetworkStreamInGame>(w)} actors={Count<PlayerIdentity>(w)} views={Count<ViewId>(w)}");
                    return;
                }
                if (_rewind != null)
                {
                    if (!_rewind.Poll(server,clients,now)) return;
                    _rewind = null;
                    _deadline = now + 55;
                    _startDamage = Read<SliceMetrics>(server).Applied;
                }
                if (_archery)
                {
                    Archery(server,clients,now);
                    return;
                }
                if (_start == 0)
                {
                    Check(Read<ClientServerTickRate>(server).SimulationTickRate == SliceRoom.Hz, "Server tick rate");
                    Check(Read<PhysicsStep>(server).SimulationType == SimulationType.NoPhysics, "Dynamics enabled");
                    Check(Count<PhysicsWorldHistorySingleton>(server) == 1, "History absent");
                    Check(Count<NetworkStreamInGame>(server) == 2, "Two connections");
                    foreach (var w in clients)
                    {
                        var actor = Owner(w);
                        var em = w.EntityManager;
                        Check(em.HasComponent<PredictedGhost>(actor), "Owner ghost not predicted");
                        Check(em.GetBuffer<SkillSlot>(actor).Length == 2, "Loadout slots");
                        using var enemies = em.CreateEntityQuery(typeof(EnemyTag));
                        Check(!em.HasComponent<PredictedGhost>(enemies.GetSingletonEntity()), "Enemy must interpolate");
                    }
                    // A snapshot may arrive before the first full prediction on
                    // loopback. Force both arrival orders independent of host timing.
                    var observed = new SwingWindow();
                    var swing = new WeaponState { Phase = AttackPhase.Windup, Swings = 1 };
                    Check(observed.Observe(in swing), "First snapshot did not start a hit list");
                    swing.Phase = AttackPhase.Active;
                    Check(!observed.Observe(in swing), "Active tick erased earlier contacts");
                    swing.Swings++;
                    Check(observed.Observe(in swing) && !observed.Observe(in swing),
                        "Skipped windup did not start exactly one new hit list");
                    swing.Phase = AttackPhase.Idle;
                    Check(!observed.Observe(in swing) && !observed.Open, "Idle kept the previous hit list open");
                    EcsCombatReplay.Check(server,Check);
                    // Extra test durability allows one target to survive the delay matrix without resetting its state.
                    using (var enemy = server.EntityManager.CreateEntityQuery(typeof(EnemyTag)))
                    {
                        var actor = enemy.GetSingletonEntity();
                        server.EntityManager.GetBuffer<StatModifier>(actor).Add(new StatModifier { Health = 1000 });
                        server.EntityManager.GetBuffer<StatsDirty>(actor).Add(default);
                        var hp = server.EntityManager.GetComponentData<Health>(actor);
                        hp.Max = hp.Value = _startHp = hp.Max + 1000;
                        server.EntityManager.SetComponentData(actor,hp);
                    }
                    Begin(now);
                }
                double elapsed = now - _start;
                for (int i = 0; i < clients.Length; ++i)
                {
                    var w = clients[i];
                    using var control = w.EntityManager.CreateEntityQuery(typeof(SliceControl));
                    var owner = Owner(w);
                    float3 pos = w.EntityManager.GetComponentData<LocalTransform>(owner).Position;
                    float side = w.EntityManager.GetComponentData<PartyMember>(owner).Slot == 0 ? 1f : -1f;
                    var drive = new PlayerCommand();
                    // Move off centre, then return to the line of attack independently of render rate.
                    if (elapsed < .9 && pos.x * side < .45f) drive.Move.x = 1;
                    else if (elapsed >= .9 && elapsed < 1.9 && math.abs(pos.x) > .035f) drive.Move.x = -math.sign(pos.x) * side;
                    // The initial spacing is deliberately outside some measured
                    // blade paths. Close the gap with normal player input before
                    // testing delivery. Keep both lateral motion and rollback live.
                    if (elapsed < 1.9 && math.abs(pos.z) > 1.38f) drive.Move.y = 1;
                    if (elapsed >= 1.9) drive.Aim.x = math.degrees(math.atan2(-pos.x * side, math.abs(pos.z)));
                    if (elapsed > 2.2 && !_sent)
                    {
                        float distance = math.length(pos.xz);
                        Check(distance > .75f && distance < 1.5f, $"Owner outside melee fixture range {distance:F3}");
                        Debug.Log($"[Slice] {w.Name} slot={side} attack from={pos} yaw={drive.Aim.x:F2}");
                        drive.Attack.Set();
                    }
                    control.SetSingleton(new SliceControl { Automated = true, Next = drive });
                    Peak[i] = math.max(Peak[i], math.abs(pos.x));
                    if (elapsed > .1)
                    {
                        float step = math.distance(Previous[i], pos);
                        _largest = math.max(_largest, step);
                        _excess = math.max(_excess, step - 5.2f * Time.unscaledDeltaTime);
                    }
                    Previous[i] = pos;
                }
                if (elapsed > 2.2) _sent = true;
                using (var fresh = clients[0].EntityManager.CreateEntityQuery(typeof(FreshCue)))
                {
                    foreach (var cue in fresh.GetSingletonBuffer<FreshCue>(true))
                    {
                        if (cue.Value.Type == CueKind.Swing) _swingSounds++;
                        if (cue.Value.Type == CueKind.Impact) _hitSounds++;
                    }
                }
                if (elapsed < 3.6) return;
                var metrics = Read<SliceMetrics>(server);
                Debug.Log($"[Slice] rtt={Rtt[_phase]} loss=1% displacement={Peak[0]:F3}/{Peak[1]:F3} " +
                    $"maxStep={_largest:F3} excess={_excess:F3} totalSwings={metrics.Swings} contacts={metrics.Contacts} " +
                    $"damage={metrics.Applied} rewound={metrics.HistoricHits} maxDelayTicks={metrics.LargestDelay} " +
                    $"cues={_swingSounds}/{_hitSounds} replay={Read<SliceMetrics>(clients[0]).Replayed}/{Read<SliceMetrics>(clients[1]).Replayed}");
                Check(Peak.Min() > .3f, "Both owners must move");
                Check(_excess < .15f, "Discontinuity above 15 cm beyond travel allowance");
                Check(metrics.Swings == 2 * (_phase + 1) && metrics.Applied == metrics.Swings, "Missing or duplicate strikes");
                foreach (var w in clients)
                {
                    var m = Read<SliceMetrics>(w);
                    var window = w.EntityManager.GetComponentData<SwingWindow>(Owner(w));
                    Check(m.Contacts == _phase + 1 && m.Swings == m.Contacts && window.Ordinal == m.Swings,
                        $"Owner contacts on {w.Name} swings={m.Swings} snapshots={m.SnapshotSwings} contacts={m.Contacts} neutral={m.Neutral} ordinal={window.Ordinal}");
                }
                Debug.Log($"[Slice] owner swings observed first in snapshots={Read<SliceMetrics>(clients[0]).SnapshotSwings}/{Read<SliceMetrics>(clients[1]).SnapshotSwings}");
                if (++_phase < Rtt.Length) { Begin(now); return; }
                Check(metrics.HistoricHits == 6 && metrics.LargestDelay > 1, "No usable rollback world");
                Check(_swingSounds == 6 && _hitSounds == 6, "Missing or duplicate swing/impact cue");
                Check(Read<PhysicsWorldHistorySingleton>(server).LatestStoredTick.IsValid, "Empty physics history");
                using (var enemies = server.EntityManager.CreateEntityQuery(typeof(EnemyTag)))
                {
                    var hp = server.EntityManager.GetComponentData<Health>(enemies.GetSingletonEntity());
                    Check(metrics.TotalDamage > 0 && math.abs(hp.Value - (_startHp - metrics.TotalDamage)) < .001f,
                        "Server health did not change exactly once per hit");
                }
                Check(clients.All(w => Read<SliceMetrics>(w).Replayed > 0), "No observed swing re-prediction");
                Check(SliceRoute.Compare(server) == 6, "Movement tolerance");
                _archery = true;
                _nextAction = now;
                _startDamage = metrics.Applied;
                _phase--;
                if (Environment.GetEnvironmentVariable("EMBER_SAMPLE_REWIND") == "1")
                {
                    _rewind = new RewindSample(server,clients,now);
                    _deadline = now + 155;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[Slice] " + ex);
                _bad++;
                Finish();
            }
        }

        // Opt in for the C1 sample without adding a long soak to regular gates.
        // Compare each owner's prediction to a single unblocked server ledger
        // entry in the same interval. Never offset a missed hit with a duplicate.
        private sealed class RewindSample
        {
            private const int Attempts = 60;
            private readonly int[] ids = new int[2];
            private readonly int[] contacts = new int[2];
            private readonly int[] swings = new int[2];
            private readonly int[] matches = new int[2];
            private readonly int target;
            private readonly Entity room;
            private readonly System.Text.StringBuilder log = new("round,owner,shown,applied,tick,damage,historyInPair\n");
            private int round, cursor, historic, goodPairs;
            private double due;

            public RewindSample(World server, World[] clients, double now)
            {
                var em = server.EntityManager;
                using var rooms = em.CreateEntityQuery(typeof(SliceRoom));
                room = rooms.GetSingletonEntity();
                if (!em.HasBuffer<CombatLedger>(room)) em.AddBuffer<CombatLedger>(room);
                cursor = em.GetBuffer<CombatLedger>(room).Length;
                historic = Read<SliceMetrics>(server).HistoricHits;
                using var enemies = em.CreateEntityQuery(typeof(EnemyTag));
                var actor = enemies.GetSingletonEntity();
                target = em.GetComponentData<PlayerIdentity>(actor).Value;
                em.GetBuffer<StatModifier>(actor).Add(new StatModifier { Health = 12000 });
                em.GetBuffer<StatsDirty>(actor).Add(default);
                var hp = em.GetComponentData<Health>(actor);
                hp.Value = hp.Max += 12000;
                em.SetComponentData(actor, hp);
                for (int i = 0; i < clients.Length; ++i)
                {
                    ids[i] = clients[i].EntityManager.GetComponentData<PlayerIdentity>(Owner(clients[i])).Value;
                    var m = Read<SliceMetrics>(clients[i]);
                    contacts[i] = m.Contacts;
                    swings[i] = m.Swings;
                }
                due = now + .5;
                Debug.Log($"[Rewind] start pairs={Attempts} rtt={Rtt[_phase]} loss=1%");
            }

            public bool Poll(World server, World[] clients, double now)
            {
                if (now < due) return false;
                if (round > 0)
                {
                    var ledger = server.EntityManager.GetBuffer<CombatLedger>(room, true);
                    int history = Read<SliceMetrics>(server).HistoricHits;
                    int rewound = history - historic;
                    historic = history;
                    bool both = true;
                    for (int i = 0; i < clients.Length; ++i)
                    {
                        var m = Read<SliceMetrics>(clients[i]);
                        int shown = m.Contacts - contacts[i];
                        Check(m.Swings - swings[i] == 1 && shown == 1, $"C1 round {round} owner {ids[i]} shown={shown}");
                        contacts[i] = m.Contacts;
                        swings[i] = m.Swings;
                        int hits = 0;
                        CombatLedger entry = default;
                        for (int j = cursor; j < ledger.Length; ++j)
                        {
                            var row = ledger[j];
                            if (row.Source != ids[i]) continue;
                            Check(!row.Blocked && row.Target == target && row.Amount > 0, "C1 expected an undefended dummy");
                            if (row.Blocked || row.Target != target || row.Amount <= 0) continue;
                            ++hits;
                            entry = row;
                        }
                        Check(hits <= 1, $"C1 duplicate for owner {ids[i]} in round {round}");
                        if (shown == 1 && hits == 1) ++matches[i]; else both = false;
                        uint tick = entry.Tick.IsValid ? entry.Tick.TickIndexForValidTick : 0;
                        log.AppendLine(FormattableString.Invariant($"{round},{ids[i]},{shown},{hits},{tick},{entry.Amount:R},{rewound}"));
                    }
                    Check(rewound == ledger.Length - cursor, $"C1 missing history on round {round}");
                    if (both && rewound == 2) ++goodPairs;
                    cursor = ledger.Length;
                    if (round == Attempts)
                    {
                        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),"rewind.csv"),log.ToString());
                        Debug.Log($"[Rewind] rtt={Rtt[_phase]} loss=1% owners={matches[0]}/{matches[1]} pairs={goodPairs}/{Attempts}");
                        Check(matches.All(n => n >= Attempts * .95), "C1 below 95% confirmation");
                        // With 60/60 successful pairs the one-sided exact 95% lower
                        // bound is 0.05^(1/60) = 0.9513, assuming independent trials.
                        Check(goodPairs == Attempts, "C1 sample cannot support a 95% lower bound");
                        return true;
                    }
                }
                foreach (var w in clients)
                {
                    using var query = w.EntityManager.CreateEntityQuery(typeof(SliceControl));
                    var control = query.GetSingleton<SliceControl>();
                    control.Next.Attack.Set();
                    query.SetSingleton(control);
                }
                ++round;
                // Spacing exceeds the opening swing, combo window and transport delay.
                due = now + 1.55 + .01 * (round % 7);
                return false;
            }
        }

        private static void Archery(World server, World[] clients, double now)
        {
            if (now < _nextAction) return;
            var client = clients[0];
            var em = client.EntityManager;
            var owner = Owner(client);
            using var control = em.CreateEntityQuery(typeof(SliceControl));
            var cmd = new PlayerCommand { Aim = new float2(0, 10) };
            var metrics = Read<SliceMetrics>(server);
            var ammo = em.GetComponentData<AmmoState>(owner);
            ref var kit = ref em.GetComponentData<CombatKitRef>(owner).Value.Value;
            Debug.Log($"[CombatReplay] action={_action} arrows={metrics.Arrows} damage={metrics.Applied} casts={metrics.Casts} " +
                $"ammo={ammo.Loaded}/{ammo.Reserve} predicted={Read<SliceMetrics>(client).Arrows}");
            _nextAction = now + .95;
            switch (_action++)
            {
                case 0: cmd.SecondSkill.Set(); _nextAction = now + 4; break;
                case 1:
                    Check(metrics.Casts == 1 && metrics.Applied == _startDamage + 1, "Battle cry");
                    cmd.Swap.Set();
                    break;
                case 2: cmd.Attack.Set(); cmd.AttackHeld = true; _nextAction = now + 1.8; break;
                case 3: cmd.Release.Set(); _nextAction = now + kit.FireDelay / (double)SliceRoom.Hz + .25; break;
                case 4:
                    Check(metrics.Arrows == 1 && ammo.Loaded == kit.Magazine - 1, "Draw and release");
                    cmd.FirstSkill.Set();
                    _nextAction = now + 1.8;
                    break;
                case 5:
                    Check(metrics.Arrows == 1 && metrics.Casts == 1 && ammo.Loaded == kit.Magazine - 1, "Volley fired before click");
                    cmd.Attack.Set();
                    break;
                case 6:
                    Check(metrics.Arrows == 4 && ammo.Loaded == kit.Magazine - 4, "Spread shot");
                    // Holding the cooldown must reject a second request.
                    cmd.FirstSkill.Set();
                    break;
                case 7:
                    Check(metrics.Arrows == 4 && metrics.Casts == 2, "Duplicate skill");
                    cmd.SecondSkill.Set();
                    _nextAction = now + 1.8;
                    break;
                case 8:
                    Check(metrics.Arrows == 4 && metrics.Casts == 2 && ammo.Loaded == kit.Magazine - 4, "Piercing shot fired before click");
                    cmd.Attack.Set();
                    break;
                case 9:
                    Check(metrics.Arrows == 5 && ammo.Loaded == kit.Magazine - 5 && metrics.Casts == 3, "Piercing shot");
                    Check(metrics.Applied > _startDamage + 1, "No projectile hit the target");
                    cmd.Reload.Set();
                    _nextAction = now + 3.2;
                    break;
                case 10:
                {
                    using var secondInput = clients[1].EntityManager.CreateEntityQuery(typeof(SliceControl));
                    var other = Owner(clients[1]);
                    int slot = clients[1].EntityManager.GetComponentData<PartyMember>(other).Slot;
                    var dash = new PlayerCommand { Aim = new float2(slot == 0 ? 90 : -90, 0) };
                    dash.FirstSkill.Set();
                    secondInput.SetSingleton(new SliceControl { Automated = true, Next = dash });
                    break;
                }
                case 11:
                {
                    using var secondInput = clients[1].EntityManager.CreateEntityQuery(typeof(SliceControl));
                    var other = Owner(clients[1]);
                    float x = clients[1].EntityManager.GetComponentData<LocalTransform>(other).Position.x;
                    Check(metrics.Casts == 4 && x > 4f && x < 4.85f, $"Dash did not reach or passed wall x={x}");
                    var attack = secondInput.GetSingleton<SliceControl>();
                    attack.Next.Attack.Set();
                    secondInput.SetSingleton(attack);
                    _nextAction = now + 1.4;
                    break;
                }
                default:
                {
                    Check(metrics.WallHits == 1, $"Wall recoil count {metrics.WallHits}");
                    Check(ammo.Loaded == kit.Magazine && ammo.Reserve == kit.Reserve - 5, "Reload conservation");
                    Check(Read<SliceMetrics>(client).Arrows == 5 && em.GetBuffer<ProjectileState>(owner).Length == 0,
                        "Projectile replay or stale flight");
                    Check(clients.All(w => Read<SliceMetrics>(w).Neutral == Read<SliceMetrics>(w).Contacts), "Non-neutral contact");
                    _archery = false;
                    _phase = Rtt.Length;
                    var second = clients[1].EntityManager;
                    using var connection = second.CreateEntityQuery(typeof(NetworkId));
                    second.AddComponent<NetworkStreamRequestDisconnect>(connection.GetSingletonEntity());
                    _deadline = now + 15;
                    return;
                }
            }
            control.SetSingleton(new SliceControl { Automated = true, Next = cmd });
        }

        private static void Begin(double now)
        {
            _start = now;
            _sent = false;
            Peak[0] = Peak[1] = _largest = _excess = 0;
            var parameters = new SimulatorUtility.Parameters
            {
                Mode = ApplyMode.AllPackets, PacketDelayMs = Rtt[_phase] / 2, PacketDropPercentage = 1
            };
            foreach (var w in _game.Clients)
            {
                w.EntityManager.CompleteAllTrackedJobs();
                var driver = Read<NetworkStreamDriver>(w);
                NetworkSimulatorSettings.RefreshSimulationPipelineParametersLive(in parameters, ref driver.DriverStore);
            }
        }
    }
}
#endif
