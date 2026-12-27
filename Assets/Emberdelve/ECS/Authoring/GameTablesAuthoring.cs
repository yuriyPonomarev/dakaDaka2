using UnityEngine;
#if UNITY_EDITOR
using System;
using Emberdelve.Components;
using Unity.Entities;
using UnityEditor;
#endif

namespace Emberdelve.Authoring
{
    // One instance in the content SubScene. Keeping references here lets incremental baking track edits.
    [DisallowMultipleComponent]
    public sealed class GameTablesAuthoring : MonoBehaviour
    {
        public UnityEngine.Object[] Sources = System.Array.Empty<UnityEngine.Object>();
    }

#if UNITY_EDITOR
    // The Editor adapter is the only layer allowed to know the old ScriptableObject types.
    public interface ITableImporter
    {
        void Read(UnityEngine.Object[] inputs);
        BlobAssetReference<T> Build<T>() where T : unmanaged;
    }

    public abstract class TableBaker : Baker<GameTablesAuthoring>
    {
        protected ITableImporter Import(GameTablesAuthoring authoring)
        {
            foreach (var asset in authoring.Sources)
            {
                if (!asset) throw new InvalidOperationException("Missing authoring source");
                DependsOn(asset);
            }
            var types = TypeCache.GetTypesDerivedFrom<ITableImporter>();
            if (types.Count != 1) throw new InvalidOperationException("Expected one game table importer.");
            var importer = (ITableImporter)Activator.CreateInstance(types[0]);
            importer.Read(authoring.Sources);
            return importer;
        }

        protected BlobAssetReference<T> Register<T>(ITableImporter importer) where T : unmanaged
        {
            var blob = importer.Build<T>();
            AddBlobAsset(ref blob, out _);
            return blob;
        }
    }

    public sealed class SettingsBaker : TableBaker
    {
        public override void Bake(GameTablesAuthoring authoring)
        {
            var importer = Import(authoring);
            AddComponent(GetEntity(TransformUsageFlags.None), new BakedSettings
            {
                movement = new MovementConfig { Value = Register<MovementBlob>(importer) },
                combat = new CombatConfig { Value = Register<CombatBlob>(importer) },
                raid = new RaidConfig { Value = Register<RaidBlob>(importer) },
                sounds = new CueSoundMapRef { Value = Register<CueSoundMapBlob>(importer) }
            });
        }
    }

    public sealed class WeaponBaker : TableBaker
    {
        public override void Bake(GameTablesAuthoring authoring)
        {
            var importer = Import(authoring);
            AddComponent(GetEntity(TransformUsageFlags.None), new BakedWeapon
            {
                weapons = new WeaponCatalogRef { Value = Register<WeaponCatalogBlob>(importer) }
            });
        }
    }

    public sealed class ItemCatalogBaker : TableBaker
    {
        public override void Bake(GameTablesAuthoring authoring)
        {
            var importer = Import(authoring);
            AddComponent(GetEntity(TransformUsageFlags.None), new BakedItemCatalog
            {
                items = new ItemCatalogRef { Value = Register<ItemCatalogBlob>(importer) }
            });
        }
    }

    public sealed class SkillBaker : TableBaker
    {
        public override void Bake(GameTablesAuthoring authoring)
        {
            var importer = Import(authoring);
            AddComponent(GetEntity(TransformUsageFlags.None), new BakedSkill
            {
                skills = new SkillCatalogRef { Value = Register<SkillCatalogBlob>(importer) }
            });
        }
    }

    public sealed class EnemyBaker : TableBaker
    {
        public override void Bake(GameTablesAuthoring authoring)
        {
            var importer = Import(authoring);
            AddComponent(GetEntity(TransformUsageFlags.None), new BakedEnemy
            {
                enemies = new EnemyCatalogRef { Value = Register<EnemyCatalogBlob>(importer) }
            });
        }
    }

    public sealed class ModuleBaker : TableBaker
    {
        public override void Bake(GameTablesAuthoring authoring)
        {
            var importer = Import(authoring);
            AddComponent(GetEntity(TransformUsageFlags.None), new BakedModule
            {
                modules = new ModuleCatalogRef { Value = Register<ModuleCatalogBlob>(importer) }
            });
        }
    }

    public sealed class LootTableBaker : TableBaker
    {
        public override void Bake(GameTablesAuthoring authoring)
        {
            var importer = Import(authoring);
            AddComponent(GetEntity(TransformUsageFlags.None), new BakedLootTable
            {
                loot = new LootConfig { Value = Register<LootBlob>(importer) }
            });
        }
    }
#endif
}
