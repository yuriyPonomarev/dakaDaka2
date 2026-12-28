using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using Unity.Transforms;
using ConnectionState = Emberdelve.Components.ConnectionState;
using Emberdelve.Net.Rules;

namespace Emberdelve.Simulation.Player
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SpawnStage))]
    public partial struct PlayerSpawnSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceRoom>();

        private static int PartnerSpawn(NavGrid grid)
        {
            // Keep the entry lane clear. Prefer a spot behind the leader, away from the room centre.
            int best = -1;
            var first = grid.Center(grid.Start);
            float score = float.MaxValue;
            float2 inward = math.normalizesafe(new float2(grid.Origin+grid.Width*grid.Pitch/6)-first.xz);
            for (int z = -4; z <= 4; ++z)
            for (int x = -4; x <= 4; ++x)
            {
                float2 offset = new float2(x,z)*grid.Pitch;
                int index = grid.Index(first+new float3(offset.x,0,offset.y));
                if (index < 0 || grid.Room(index) != 0 || !grid.Graph.Value.Nodes[index].Walkable ||
                    math.lengthsq(offset) < 4 || math.abs(grid.Center(index).y-first.y) > .5f) continue;
                float cost = math.abs(math.length(offset)-2.5f)+math.dot(math.normalize(offset),inward);
                if (cost < score) { score = cost; best = index; }
            }
            if (best < 0) throw new System.InvalidOperationException("No free party spawn in entry room");
            return best;
        }
        public void OnUpdate(ref SystemState state)
        {
            if (SystemAPI.TryGetSingleton<FloorTransit>(out var transit) && transit.Active &&
                SystemAPI.TryGetSingleton<NavGrid>(out var next) &&
                SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message.Floor == transit.Destination)
            {
                foreach (var (member, resident, pose) in SystemAPI.Query<RefRO<PartyMember>, RefRW<FloorResident>,
                             RefRW<LocalTransform>>().WithNone<BotTag>())
                {
                    if (resident.ValueRO.Floor == transit.Destination) continue;
                    int spawnCell = member.ValueRO.Slot == 0 ? next.Start : PartnerSpawn(next);
                    pose.ValueRW.Position = next.Center(spawnCell)+math.up()*.02f;
                    resident.ValueRW.Floor = transit.Destination;
                }
            }
            var requests = SystemAPI.GetSingletonBuffer<SpawnRequest>();
            if (requests.IsEmpty) return;
            var room = SystemAPI.GetSingleton<SliceRoom>();
            var choices = SystemAPI.GetSingletonBuffer<RoomLoadout>(true);
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            bool dungeon = SystemAPI.TryGetSingleton<NavGrid>(out var grid);
            if (!dungeon && !SystemAPI.HasSingleton<EnemyTag>())
                ecb.SetComponent(ecb.Instantiate(room.Enemy), LocalTransform.FromPosition(new float3(0, .02f, 0)));
            foreach (var request in requests)
            {
                if (!SystemAPI.HasComponent<NetworkStreamInGame>(request.Connection)) continue;
                bool restore = SystemAPI.HasComponent<EntryLoadout>(request.Connection);
                if (restore && SystemAPI.GetComponent<EntryLoadout>(request.Connection).Preset != request.Preset)
                {
                    ecb.AddComponent<NetworkStreamRequestDisconnect>(request.Connection);
                    continue;
                }
                var actor = ecb.Instantiate(choices[request.Preset].Prefab);
                if (restore)
                {
                    var grants = SystemAPI.GetBuffer<LootGrant>(request.Connection);
                    ecb.SetBuffer<LootGrant>(actor).CopyFrom(grants);
                    var loadout = SystemAPI.GetComponent<EntryLoadout>(request.Connection);
                    ecb.AddComponent(actor,loadout);
                    if (loadout.PreparedAmmo) ecb.SetComponent(actor,new AmmoState { Loaded = loadout.Loaded, Reserve = loadout.Reserve });
                    ecb.RemoveComponent<LootGrant>(request.Connection);
                    ecb.RemoveComponent<EntryLoadout>(request.Connection);
                }
                float side = request.Slot == 0 ? -1 : 1;
                var spawn = new float3(0,.02f,1.65f*side);
                if (dungeon)
                {
                    spawn = grid.Center(side > 0 ? PartnerSpawn(grid) : grid.Start)+math.up()*.02f;
                    ecb.SetComponent(actor,new FloorResident { Floor = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message.Floor });
                }
                ecb.SetComponent(actor, LocalTransform.FromPositionRotation(spawn,
                    quaternion.RotateY(!dungeon && side > 0 ? math.PI : 0)));
                ecb.SetComponent(actor, new PlayerIdentity { Value = request.Id });
                ecb.SetComponent(actor, new PartyMember { Slot = request.Slot });
                ecb.SetComponent(actor, new GhostOwner { NetworkId = request.Id });
                var member = SystemAPI.GetComponent<ConnectionState>(request.Connection);
                member.Character = actor;
                ecb.SetComponent(request.Connection, member);
                ecb.SetComponent(request.Connection, new CommandTarget { targetEntity = actor });
                ecb.AppendToBuffer(SystemAPI.GetSingletonEntity<SliceRoom>(), new RosterChange
                    { Joined = true, Player = request.Id, Actor = actor, Slot = request.Slot });
            }
            requests.Clear();
            ecb.Playback(state.EntityManager);
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(SpawnStage)), UpdateAfter(typeof(PlayerSpawnSystem))]
    public partial struct LoadoutApplySystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            foreach (var (tuning, weapon, skills, actor) in SystemAPI.Query<RefRO<CharacterTuning>, RefRW<WeaponState>,
                         DynamicBuffer<SkillSlot>>().WithEntityAccess())
            {
                if (weapon.ValueRO.Weapon != 0) continue;
                ref var cls = ref tuning.ValueRO.Class.Value;
                weapon.ValueRW.Weapon = SystemAPI.HasComponent<EntryLoadout>(actor)
                    ? SystemAPI.GetComponent<EntryLoadout>(actor).Weapon : cls.primaryWeapon;
                if (!skills.IsEmpty) continue;
                uint selection = 0;
                foreach (var member in SystemAPI.Query<RefRO<ConnectionState>>())
                    if (member.ValueRO.Character == actor) { selection = member.ValueRO.Skills; break; }
                if (selection != 0)
                {
                    var profile = SystemAPI.GetComponent<CombatKitRef>(actor).Value;
                    ref var kit = ref profile.Value;
                    for (int i = 0; i < 2; ++i)
                    {
                        int pick = SkillNetLimits.Choice(selection,i);
                        int index = pick >= 2 || kit.Preset == SliceLoadout.Archer ? pick+2 : pick;
                        skills.Add(new SkillSlot { Skill = kit.Abilities[index].Id });
                    }
                    int a = SkillNetLimits.Choice(selection,2), b = SkillNetLimits.Choice(selection,3);
                    skills.Add(new SkillSlot { Skill = kit.PassiveIds[a] });
                    skills.Add(new SkillSlot { Skill = kit.PassiveIds[b] });
                    var delta = kit.PassivePairs[a*kit.PassiveIds.Length+b];
                    SystemAPI.GetBuffer<StatModifier>(actor).Add(delta);
                    SystemAPI.GetBuffer<StatsDirty>(actor).Add(default);
                    if (delta.Health > 0) SystemAPI.GetBuffer<DamageEvent>(actor).Insert(0,new DamageEvent {
                        Tick = SystemAPI.GetSingleton<NetworkTime>().ServerTick, Healing = true, Amount = delta.Health });
                    continue;
                }
                for (int i = 0; i < cls.activeSkills.Length; ++i)
                    if (cls.activeSkills[i] != 0) skills.Add(new SkillSlot { Skill = cls.activeSkills[i] });
            }
        }
    }
}
