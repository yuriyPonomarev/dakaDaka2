#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Stats;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.EditorTools
{
    /// <summary>
    /// Item data of the player armor set added on 26 November 2026: three helmets, three leg pieces and two body pieces.
    /// Their models are authored in code by EmberdelveAuthoredArmor (worn meshes, display prefabs, catalog entries); the
    /// Meshy downloads under Art/Models/AI/Meshy/PlayerArmor are no longer referenced by the catalog or any prefab and this
    /// class does not write visuals, so nothing here can put them back.
    /// Item stats follow the decoded reference armor of the same kind (Docs/Tasks/MESHY_ARMOR_20261126.md): move penalty in
    /// reference points as authored there; armor rating is the reference rating itself: the armor curve (DamageResolver.PhysicalDamageReduction)
    /// is the reference curve shape, so the rating keeps its reference scale.
    /// </summary>
    public static class EmberdelveMeshyArmor
    {
        public enum Kind { Helmet, Legs, Body }

        public sealed class Spec
        {
            public string itemId, asset, displayName, description;
            public Kind kind;
            public Vector2Int footprint;
            public float armor, movePenalty, maxHealth;
            public SixAttribute attribute; public int attributeAmount;
            public int value;
            public Color iconColor;
            public string reference;
        }

        public static readonly Spec[] Specs =
        {
            new Spec { itemId = "leather_cap", asset = "LeatherCap", kind = Kind.Helmet, displayName = "Leather Cap",
                description = "Boiled leather panels over a riveted brow band. Right click to wear.", footprint = new Vector2Int(2, 2),
                armor = 14, movePenalty = 5, attribute = SixAttribute.Constitution, attributeAmount = 0, value = 18,
                iconColor = new Color(.36f, .22f, .12f), reference = "LeatherCap (Leather): AR 14, move -5" },
            new Spec { itemId = "kettle_hat", asset = "KettleHat", kind = Kind.Helmet, displayName = "Kettle Hat",
                description = "A broad iron brim that sheds blows from above. Right click to wear.", footprint = new Vector2Int(2, 2),
                armor = 18, movePenalty = 8, value = 30,
                iconColor = new Color(.32f, .32f, .33f), reference = "KettleHat (Plate): AR 18-19, move -8" },
            new Spec { itemId = "barbute", asset = "Barbute", kind = Kind.Helmet, displayName = "Barbute",
                description = "Closed steel helm with a narrow T-shaped face opening. Right click to wear.", footprint = new Vector2Int(2, 2),
                armor = 22, movePenalty = 10, value = 46,
                iconColor = new Color(.40f, .41f, .43f), reference = "BarbutaHelm (Plate): AR 22-23, move -10" },
            new Spec { itemId = "cloth_trousers", asset = "ClothTrousers", kind = Kind.Legs, displayName = "Cloth Trousers",
                description = "Coarse wool trousers tied at the ankles. Right click to wear.", footprint = new Vector2Int(2, 3),
                armor = 10, movePenalty = 5, value = 14,
                iconColor = new Color(.30f, .28f, .24f), reference = "ClothPants (Cloth): AR 10, move -5" },
            new Spec { itemId = "padded_leggings", asset = "PaddedLeggings", kind = Kind.Legs, displayName = "Padded Leggings",
                description = "Quilted leggings with padded knees. Right click to wear.", footprint = new Vector2Int(2, 3),
                armor = 14, movePenalty = 6, value = 24,
                iconColor = new Color(.45f, .40f, .26f), reference = "PaddedLeggings (Leather): AR 14, move -6" },
            new Spec { itemId = "plate_legs", asset = "PlateLegs", kind = Kind.Legs, displayName = "Plate Legs",
                description = "Steel cuisses, knee cops and greaves over padded wool. Right click to wear.", footprint = new Vector2Int(2, 3),
                armor = 30, movePenalty = 18, value = 52,
                iconColor = new Color(.38f, .39f, .41f), reference = "PlatePants (Plate): AR 30-33, move -18" },
            new Spec { itemId = "padded_gambeson", asset = "Gambeson", kind = Kind.Body, displayName = "Padded Gambeson",
                description = "A thick quilted arming coat. Right click to wear.", footprint = new Vector2Int(2, 3),
                armor = 40, movePenalty = 15, maxHealth = 3, value = 34,
                iconColor = new Color(.40f, .18f, .12f), reference = "HeavyGambeson (Cloth): AR 40, move -15, max health +3" },
            new Spec { itemId = "mail_hauberk", asset = "Hauberk", kind = Kind.Body, displayName = "Mail Hauberk",
                description = "Riveted iron mail to the thighs, belted at the waist. Right click to wear.", footprint = new Vector2Int(2, 3),
                armor = 51, movePenalty = 20, value = 58,
                iconColor = new Color(.30f, .31f, .32f), reference = "ScaledArmor (Chain): AR 51, move -20" },
        };

        public static readonly string[] ItemIds = Specs.Select(s => s.itemId).ToArray();

        // ------------------------------------------------------------------ item data

        /// <summary>Creates the eight ItemData assets when missing and registers them in the item catalog (idempotent).</summary>
        public static ItemData[] EnsureItems()
        {
            var items = new List<ItemData>();
            foreach (var spec in Specs)
            {
                string path = EmberdelvePaths.Data + "/Item_" + spec.asset + ".asset";
                var item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (item == null)
                {
                    item = ScriptableObject.CreateInstance<ItemData>();
                    item.itemId = spec.itemId;
                    item.displayName = spec.displayName;
                    item.description = spec.description;
                    item.kind = ItemKind.Armor;
                    item.value = spec.value;
                    item.maxStack = 1;
                    item.iconColor = spec.iconColor;
                    item.worldMaterial = AssetDatabase.LoadAssetAtPath<ItemData>(EmberdelvePaths.Data + "/Item_BoiledCuirass.asset")?.worldMaterial;
                    item.worldSize = spec.kind == Kind.Helmet ? new Vector3(.3f, .26f, .3f) : new Vector3(.4f, .5f, .2f);
                    item.gridFootprint = spec.footprint;
                    item.equipSlot = spec.kind == Kind.Helmet ? EquipmentSlot.Head : spec.kind == Kind.Legs ? EquipmentSlot.Legs : EquipmentSlot.Chest;
                    var modifiers = new List<StatModifier> { new StatModifier(SkillStat.Armor, SkillModifierMode.Flat, spec.armor) };
                    if (spec.maxHealth > 0) modifiers.Add(new StatModifier(SkillStat.MaxHealth, SkillModifierMode.Flat, spec.maxHealth));
                    item.statModifiers = modifiers.ToArray();
                    item.attributeBonuses = new AttributeBonusEntry[0];
                    item.moveSpeedPenalty = spec.movePenalty;
                    AssetDatabase.CreateAsset(item, path);
                }
                items.Add(item);
            }
            var itemCatalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(EmberdelveAssetLibrary.ItemCatalogPath);
            if (itemCatalog != null)
            {
                var all = (itemCatalog.Items ?? new ItemData[0]).Where(i => i != null).ToList();
                bool added = false;
                foreach (var item in items) if (!all.Contains(item)) { all.Add(item); added = true; }
                if (added && itemCatalog.EditorSetContents(all.ToArray(), itemCatalog.Affixes?.ToArray()))
                    EditorUtility.SetDirty(itemCatalog);
            }
            return items.ToArray();
        }
    }
}
#endif
