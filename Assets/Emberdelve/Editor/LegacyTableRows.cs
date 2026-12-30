#if UNITY_EDITOR
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Level;
using Unity.Mathematics;

namespace Emberdelve.EditorTools
{
    internal sealed partial class LegacyTableImporter
    {
        private void Copy(ref LampBlob d, DakaDaka.CryptDemo.CryptLightingData.Lamp s)
        {
            Vector(ref d.position, s.position);
            Vector(ref d.tint, s.tint);
            Value(ref d.falloff, s.falloff);
            Value(ref d.flicker, s.flicker);
            Vector(ref d.boxMin, s.boxMin);
            Vector(ref d.boxMax, s.boxMax);
        }

        private void Copy(ref PoolBlob d, DakaDaka.CryptDemo.CryptLightingData.Pool s)
        {
            Vector(ref d.centre, s.centre);
            Vector(ref d.radii, s.radii);
            Value(ref d.strength, s.strength);
            Value(ref d.flicker, s.flicker);
        }

        private void Copy(ref ShaftBlob d, DakaDaka.CryptDemo.CryptLightingData.Shaft s)
        {
            Vector(ref d.centre, s.centre);
            Vector(ref d.radii, s.radii);
            Value(ref d.slope, (float2)s.slope);
            Value(ref d.strength, s.strength);
        }

        private void Copy(ref PostBlob d, DakaDaka.CryptDemo.MiniMapModuleData.Post s)
        {
            Vector(ref d.position, s.position);
            Value(ref d.yaw, s.yaw);
            StringValue(ref d.name, s.name);
            Value(ref d.boss, s.boss);
        }

        private void Copy(ref RoomSpecBlob d, Emberdelve.Level.RoomSpec s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            StringValue(ref d.roomName, s.roomName);
            Cell(ref d.minCell, s.minCell);
            Cell(ref d.maxCell, s.maxCell);
        }

        private void Copy(ref CorridorSpecBlob d, Emberdelve.Level.CorridorSpec s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            StringValue(ref d.corridorName, s.corridorName);
            Cell(ref d.fromCell, s.fromCell);
            Cell(ref d.toCell, s.toCell);
            Value(ref d.width, s.width);
        }

        private void Copy(ref LootSpawnSpecBlob d, Emberdelve.Level.LootSpawnSpec s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            Cell(ref d.cell, s.cell);
            Reference(ref d.item, s.item);
            Value(ref d.amount, s.amount);
        }

        private void Copy(ref EnemySpawnSpecBlob d, Emberdelve.Level.EnemySpawnSpec s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            Cell(ref d.cell, s.cell);
            Reference(ref d.enemy, s.enemy);
        }

        private void Copy(ref TorchSpecBlob d, Emberdelve.Level.TorchSpec s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            Cell(ref d.cell, s.cell);
            Value(ref d.height, s.height);
            Value(ref d.range, s.range);
            Value(ref d.intensity, s.intensity);
        }

        private void Copy(ref ChestSpawnSpecBlob d, Emberdelve.Level.ChestSpawnSpec s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            Cell(ref d.cell, s.cell);
            Value(ref d.variant, (int)s.variant);
            Value(ref d.seed, s.seed);
            Reference(ref d.lootTable, s.lootTable);
            Reference(ref d.bodyMaterial, s.bodyMaterial);
            Reference(ref d.lidMaterial, s.lidMaterial);
            Value(ref d.yaw, s.yaw);
            Value(ref d.offset, (float2)s.offset);
            Value(ref d.elevation, s.elevation);
        }

        private void Copy(ref ItemVisualBlob d, Emberdelve.Items.ItemVisualCatalog.Entry s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            StringValue(ref d.itemId, s.itemId);
            Reference(ref d.worldPrefab, s.worldPrefab);
            Reference(ref d.icon, s.icon);
            Rows(ref d.worn, s.worn, Copy);
            Copy(ref d.skin, s.skin);
            Copy(ref d.cloth, s.cloth);
        }

        private void Copy(ref CurvePointBlob d, Emberdelve.Stats.CurvePoint s)
        {
            Value(ref d.x, s.x);
            Value(ref d.value, s.value);
        }

        private void Copy(ref StatModifierBlob d, Emberdelve.Data.StatModifier s)
        {
            Value(ref d.stat, (int)s.stat);
            Value(ref d.mode, (int)s.mode);
            Value(ref d.value, s.value);
        }

        private void Copy(ref AttributeBonusEntryBlob d, Emberdelve.Data.AttributeBonusEntry s)
        {
            Value(ref d.attribute, (int)s.attribute);
            Value(ref d.amount, s.amount);
        }

        private void Copy(ref LootEntryBlob d, Emberdelve.Data.LootEntry s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            Reference(ref d.item, s.item);
            Value(ref d.minAmount, s.minAmount);
            Value(ref d.maxAmount, s.maxAmount);
            Value(ref d.weight, s.weight);
            Value(ref d.maxCopies, s.maxCopies);
            Value(ref d.affixRarity, (int)s.affixRarity);
        }

        private void Copy(ref RarityWeightBlob d, Emberdelve.Data.RarityWeight s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            Value(ref d.rarity, (int)s.rarity);
            Value(ref d.weight, s.weight);
        }

        private void Copy(ref SwingKeyBlob d, Emberdelve.Data.SwingKey s)
        {
            Value(ref d.t, s.t);
            Vector(ref d.basePos, s.basePos);
            Value(ref d.bladeYaw, s.bladeYaw);
            Value(ref d.bladePitch, s.bladePitch);
        }

        private void Copy(ref ComboStepBlob d, Emberdelve.Data.ComboStep s)
        {
            Value(ref d.patternIndex, s.patternIndex);
            Value(ref d.damageMultiplier, s.damageMultiplier);
            Value(ref d.windupScale, s.windupScale);
            Value(ref d.recoveryScale, s.recoveryScale);
            Value(ref d.activeScale, s.activeScale);
            Value(ref d.comboWindow, s.comboWindow);
        }

        private void Copy(ref ImpactZoneBlob d, Emberdelve.Data.ImpactZone s)
        {
            Value(ref d.from, s.from);
            Value(ref d.multiplier, s.multiplier);
        }

        private void Copy(ref ProjectileFalloffKeyBlob d, Emberdelve.Ballistics.ProjectileFalloffKey s)
        {
            Value(ref d.time, s.time);
            Value(ref d.scale, s.scale);
        }

        private void Copy(ref WearPartBlob d, Emberdelve.Items.ItemVisualCatalog.WearPart s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            Value(ref d.bone, (int)s.bone);
            Reference(ref d.mesh, s.mesh);
            Rows(ref d.materials, s.materials, Reference);
            Vector(ref d.localPosition, s.localPosition);
            Vector(ref d.localEuler, s.localEuler);
            Vector(ref d.localScale, s.localScale);
        }

        private void Copy(ref WearSkinBlob d, Emberdelve.Items.ItemVisualCatalog.WearSkin s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            StringValue(ref d.rendererName, s.rendererName);
            Reference(ref d.mesh, s.mesh);
            Rows(ref d.boneNames, s.boneNames, StringValue);
            Rows(ref d.materials, s.materials, Reference);
            Vector(ref d.localPosition, s.localPosition);
            Vector(ref d.localEuler, s.localEuler);
            Vector(ref d.localScale, s.localScale);
        }

        private void Copy(ref WearClothBlob d, Emberdelve.Items.ItemVisualCatalog.WearCloth s)
        {
            Value(ref d.Present, s != null);
            if (s == null) return;
            StringValue(ref d.anchorBone, s.anchorBone);
            Reference(ref d.mesh, s.mesh);
            Rows(ref d.materials, s.materials, Reference);
            Value(ref d.columns, s.columns);
            Value(ref d.rows, s.rows);
            Rows(ref d.rest, s.rest, Vector);
            Vector(ref d.back, s.back);
            Rows(ref d.rowClearance, s.rowClearance, Scalar);
            Rows(ref d.colliders, s.colliders, Copy);
        }

        private void Copy(ref ClothCapsuleBlob d, Emberdelve.Items.ItemVisualCatalog.ClothCapsule s)
        {
            StringValue(ref d.boneA, s.boneA);
            StringValue(ref d.boneB, s.boneB);
            Vector(ref d.localA, s.localA);
            Vector(ref d.localB, s.localB);
            Value(ref d.radius, s.radius);
        }
    }
}
#endif
