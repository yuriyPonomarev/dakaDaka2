#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Simulation.Combat;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;
using Old = Emberdelve.Combat;

namespace Emberdelve.EditorTools
{
    // Match incoming contacts, not two AI runs whose targets and timings differ.
    // Aim, weapon profiles and status pulses are covered by EcsBattlePlayback.
    internal static class EcsRosterReplay
    {
        public static void Run(CombatKitRef warrior, CombatKitRef archer, CombatKitRef enemy)
        {
            using var world = new World("Matched raid contacts", WorldFlags.GameServer);
            var em = world.EntityManager;
            var room = em.CreateEntity(typeof(SliceRoom), typeof(SliceMetrics), typeof(NetworkTime));
            em.AddBuffer<CombatLedger>(room);
            var resolve = world.GetOrCreateSystem<HitResolveSystem>();
            var apply = world.GetOrCreateSystem<DamageApplySystem>();
            var death = world.GetOrCreateSystem<DeathSystem>();
            var creeps = new[] { "HollowBowman", "HollowBowman", "HollowBowman",
                "EmberKeeper", "EmberKeeper", "EmberKeeper", "SkeletonAxeman", "SkeletonAxeman",
                "TempleWidow", "OathbrokenKnight" };
            const int party = 16, count = 26;
            var units = new Entity[count];
            var health = new Old.HealthComponent[count];
            var weapons = new WeaponData[count];
            var armor = new int[count];
            var names = new string[count];
            var root = new GameObject("Matched raid reference");
            var log = new StringBuilder("tick,from,source,to,target,armor,weapon,held,raw,classicDamage,ecsDamage,classicHP,ecsHP,dead\n");
            try
            {
                for (int i = 0; i < count; ++i)
                {
                    bool mob = i >= party;
                    bool ranged = i % 2 == 1;
                    var kit = mob ? enemy : ranged ? archer : warrior;
                    int hp;
                    if (mob)
                    {
                        names[i] = creeps[i-party];
                        var data = AssetDatabase.LoadAssetAtPath<EnemyData>(names[i] == "OathbrokenKnight"
                            ? EmberdelveOathbrokenKnight.EnemyPath : $"Assets/Emberdelve/Data/Enemy_{names[i]}.asset");
                        hp = data.maxHealth;
                        weapons[i] = data.attackWeapon;
                    }
                    else
                    {
                        names[i] = ranged ? "Archer" : "Warrior";
                        var hero = AssetDatabase.LoadAssetAtPath<CharacterClassData>($"Assets/Emberdelve/Data/Class_{names[i]}.asset");
                        var gear = CombatProfileImporter.Equipment(kit.Value.Value.Preset,hero);
                        weapons[i] = ranged ? gear.ranged : gear.melee;
                        armor[i] = (i % 4) * 15;
                        hp = Mathf.RoundToInt(kit.Value.Value.Stats.MaxHealth);
                    }
                    var body = new GameObject(names[i]);
                    body.transform.SetParent(root.transform);
                    health[i] = body.AddComponent<Old.HealthComponent>();
                    health[i].Configure(hp,0,0);
                    var unit = units[i] = em.CreateEntity(typeof(Simulate),typeof(LocalTransform),typeof(PlayerIdentity),
                        typeof(CombatKitRef),typeof(Health),typeof(StatBlock),typeof(HitReaction),typeof(Dead));
                    if (mob) em.AddComponent<EnemyTag>(unit);
                    else if (i != 0) em.AddComponent<BotTag>(unit);
                    em.SetComponentEnabled<Dead>(unit,false);
                    em.SetComponentData(unit,new PlayerIdentity { Value = i+1 });
                    em.SetComponentData(unit,kit);
                    em.SetComponentData(unit,LocalTransform.Identity);
                    em.SetComponentData(unit,new StatBlock { MaxHealth = hp, Armor = armor[i] });
                    em.SetComponentData(unit,new Health { Max = hp, Value = hp });
                    em.AddBuffer<DamageEvent>(unit);
                    em.AddBuffer<HitCandidate>(unit);
                    em.AddBuffer<ReactionRequest>(unit);
                    em.AddBuffer<ProjectileState>(unit);
                    em.AddBuffer<CueEvent>(unit);
                }

                int events = 0, blocks = 0, kills = 0, botDeaths = 0, mobDeaths = 0;
                float maxDelta = 0;
                for (int turn = 0; turn < 8; ++turn)
                for (int from = 0; from < count; ++from)
                {
                    int to = (from + 5 + turn * 2) % count;
                    if (health[from].IsDead || health[to].IsDead || (from >= party && to >= party)) continue;
                    var tick = new NetworkTick((uint)(100 + 3 * (turn * count + from)));
                    em.SetComponentData(room, new NetworkTime { ServerTick = tick, ServerTickFraction = 1 });
                    var weapon = weapons[from];
                    bool held = to < party && to % 2 == 0 && (turn + to) % 3 == 0;
                    var hit = new DamageInfo(weapon.baseDamage,Vector3.zero,Vector3.forward,Vector3.back,
                        from+1,from >= party ? EntityKind.Enemy : EntityKind.RemotePlayer,weapon.damageType,
                        false,false,0,HitLocation.Body,rangedProjectile: weapon.IsRanged);
                    if (held) { hit = hit.WithReduction(1,out _); ++blocks; }
                    if (Old.DamageResolver.IsArmorMitigated(hit.Type))
                        hit = Old.DamageResolver.ApplyArmorRating(hit,armor[to],weapon.armorPenetration);
                    health[to].ApplyDamage(hit);
                    em.GetBuffer<HitCandidate>(units[from]).Add(new HitCandidate
                    {
                        Target = units[to], Tick = tick, BodyTick = tick, Zone = HitLocation.Body, Arrow = -1,
                        Payload = new DamagePayload { Contact = held ? GuardContact.Shield : GuardContact.Flesh,
                            Damage = weapon.baseDamage, Ranged = weapon.IsRanged,
                            BypassArmor = weapon.damageType != DamageType.Physical && weapon.damageType != DamageType.Pierce }
                    });
                    resolve.Update(world.Unmanaged);
                    apply.Update(world.Unmanaged);
                    death.Update(world.Unmanaged);
                    var ledger = em.GetBuffer<CombatLedger>(room);
                    if (ledger.Length != ++events) throw new InvalidOperationException($"Roster ledger at {events}");
                    var row = ledger[events-1];
                    float hp = em.GetComponentData<Health>(units[to]).Value;
                    bool died = em.IsComponentEnabled<Dead>(units[to]);
                    float delta = Mathf.Max(Mathf.Abs(row.Amount-hit.Amount),Mathf.Abs(hp-health[to].CurrentHealth));
                    maxDelta = Mathf.Max(maxDelta,delta);
                    if (!float.IsFinite(delta) || delta > .0001f || died != health[to].IsDead ||
                        row.Tick != tick || row.Source != from+1 || row.Target != to+1 || row.Blocked != held || row.Zone != hit.Location)
                        throw new InvalidOperationException($"Contact {events} {from}->{to}: classic {hit.Amount:R}/{health[to].CurrentHealth:R}, ECS {row.Amount:R}/{hp:R}");
                    if (died) { ++kills; if (to >= party) ++mobDeaths; else if (to > 0) ++botDeaths; }
                    log.AppendLine(FormattableString.Invariant($"{tick.TickIndexForValidTick},{from+1},{names[from]},{to+1},{names[to]},{armor[to]},{weapon.name},{held},{weapon.baseDamage:R},{hit.Amount:R},{row.Amount:R},{health[to].CurrentHealth:R},{hp:R},{died}"));
                }
                if (events < count || blocks == 0 || botDeaths == 0 || mobDeaths == 0 ||
                    em.GetComponentData<SliceMetrics>(room).Kills != kills)
                    throw new InvalidOperationException($"Incomplete roster replay: events={events} blocks={blocks} kills={kills}");
                if (Application.isBatchMode && !string.IsNullOrEmpty(Application.consoleLogPath))
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.consoleLogPath),"raid-contacts.csv"),log.ToString());
                Debug.Log($"[RaidContacts] players=1 bots=15 mobs=10 contacts={events} held={blocks} kills={kills} botsLeft={15-botDeaths} mobsLeft={10-mobDeaths} maxDelta={maxDelta:R}");
            }
            finally { UnityEngine.Object.Destroy(root); }
        }
    }
}
#endif
