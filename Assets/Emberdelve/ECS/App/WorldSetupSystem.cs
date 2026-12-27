using System;
using Emberdelve.Components;
using Unity.Entities;

namespace Emberdelve.App
{
    // Scene streaming owns the blob memory. Publish on the same entity so unloading removes all refs.
    [WorldSystemFilter(WorldSystemFilterFlags.LocalSimulation | WorldSystemFilterFlags.ServerSimulation |
                       WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(InitializationSystemGroup), OrderLast = true)]
    public partial struct WorldSetupSystem : ISystem
    {
        private EntityQuery _pending;

        public void OnCreate(ref SystemState state)
        {
            _pending = SystemAPI.QueryBuilder()
                .WithAll<BakedSettings, BakedWeapon, BakedItemCatalog, BakedSkill>()
                .WithAll<BakedEnemy, BakedModule, BakedLootTable>()
                .WithNone<MovementConfig>().Build();
            state.RequireForUpdate(_pending);
        }

        public void OnUpdate(ref SystemState state)
        {
            if (_pending.CalculateEntityCount() != 1 || SystemAPI.HasSingleton<MovementConfig>())
                throw new InvalidOperationException("Only one game catalog may be loaded per world.");
            var owner = _pending.GetSingletonEntity();
            var manager = state.EntityManager;
            var settingsData = manager.GetComponentData<BakedSettings>(owner);
            var weaponData = manager.GetComponentData<BakedWeapon>(owner);
            var itemCatalogData = manager.GetComponentData<BakedItemCatalog>(owner);
            var skillData = manager.GetComponentData<BakedSkill>(owner);
            var enemyData = manager.GetComponentData<BakedEnemy>(owner);
            var moduleData = manager.GetComponentData<BakedModule>(owner);
            var lootTableData = manager.GetComponentData<BakedLootTable>(owner);
            manager.AddComponentData(owner, settingsData.movement);
            manager.AddComponentData(owner, settingsData.combat);
            manager.AddComponentData(owner, settingsData.raid);
            manager.AddComponentData(owner, settingsData.sounds);
            manager.AddComponentData(owner, weaponData.weapons);
            manager.AddComponentData(owner, itemCatalogData.items);
            manager.AddComponentData(owner, skillData.skills);
            manager.AddComponentData(owner, enemyData.enemies);
            manager.AddComponentData(owner, moduleData.modules);
            manager.AddComponentData(owner, lootTableData.loot);
        }
    }
}
