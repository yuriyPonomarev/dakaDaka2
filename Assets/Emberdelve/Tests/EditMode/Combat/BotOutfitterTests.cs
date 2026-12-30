using LaunchMode = Emberdelve.Components.LaunchMode;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Items;
using Emberdelve.Level;
using Emberdelve.Movement;
using Emberdelve.Player;
using Emberdelve.Rules;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.Combat.Tests
{
    /// <summary>Random bot kits (user request, 26 November 2026): server-spawned bots wear random catalog armor and carry random weapons.</summary>
    public sealed class BotOutfitterTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly EquipmentSlot[] Armor =
            { EquipmentSlot.Head, EquipmentSlot.Chest, EquipmentSlot.Legs, EquipmentSlot.Hands, EquipmentSlot.Feet, EquipmentSlot.Back };

        [Test]
        public void SpawnedBotsWearRandomArmorAndKeepAUsableClassWeapon()
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var previousRole = PlayerView.SceneMode;
            var actors = new List<PlayerRig>();
            DungeonModuleSceneAssembler map = null;
            RunDirector director = null;
            try
            {
                PlayerView.PreviewMode = LaunchMode.Offline; RunContext.ResetHandoff(); DungeonModulePlanSession.Reset();
                CombatRegistry.ResetForRun(); // ids (and bot patrol starts, PlayerId % points) must not depend on earlier fixtures
                RunContext.SelectRoyaleMode(RoyalePartyMode.Solo); RunContext.SetNextRaidSeed(11);
                EditorSceneManager.OpenScene("Assets/Emberdelve/Scenes/Emberdelve_ModularCrypts.unity", OpenSceneMode.Single);
                director = Object.FindFirstObjectByType<RunDirector>(FindObjectsInactive.Include);
                map = Object.FindFirstObjectByType<DungeonModuleSceneAssembler>(FindObjectsInactive.Include);
                director.SetServerMode(true);
                typeof(DungeonModuleSceneAssembler).GetMethod("Awake", Private).Invoke(map, null);
                typeof(RunDirector).GetMethod("Awake", Private).Invoke(director, null);
                typeof(RunDirector).GetMethod("Start", Private).Invoke(director, null);
                var coordinator = director.FloorCoordinator;
                Assert.True(coordinator.TryAdoptInitialMap(map, out var reason), reason);
                var warrior = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
                var archer = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Archer.asset");
                var player = Object.FindFirstObjectByType<PlayerRig>(FindObjectsInactive.Include);
                player.WireRig();
                typeof(PlayerMovement).GetMethod("Awake", Private).Invoke(player.Movement, null);
                Assert.True(director.TryJoin(player, 0, true, archer, out reason), reason);
                actors.Add(player);
                Assert.That(player.Equipment.EquippedInstance(EquipmentSlot.Head), Is.Null, "A human player is not outfitted");

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Emberdelve/Editor/PreviewFighter.prefab");
                var seen = new Dictionary<EquipmentSlot, HashSet<string>>();
                foreach (var slot in Armor) seen[slot] = new HashSet<string>();
                var mains = new HashSet<string>();
                int worn = 0, bots = 0;
                for (int i = 1; i < 16; i++)
                {
                    var character = i % 2 == 0 ? warrior : archer;
                    Assert.True(coordinator.TrySpawnBot(1, i, prefab, character, out var bot, out reason), reason);
                    actors.Add(bot); bots++;

                    var uids = new HashSet<Guid>();
                    foreach (var slot in Armor)
                    {
                        var piece = bot.FixtureEquipment().EquippedInstance(slot);
                        if (piece == null) continue;
                        Assert.That(piece.Definition.equipSlot, Is.EqualTo(slot));
                        Assert.That(piece.Definition.kind, Is.EqualTo(ItemKind.Armor));
                        Assert.True(uids.Add(piece.Uid), "Each worn piece has its own uid");
                        seen[slot].Add(piece.Definition.itemId); worn++;
                    }
                    var first = bot.FixtureEquipment().MainHandInstance(0); var second = bot.FixtureEquipment().MainHandInstance(1);
                    Assert.NotNull(first); Assert.NotNull(second);
                    if (character == archer)
                    {
                        Assert.That(first.Definition.grantedWeapon, Is.EqualTo(archer.primaryWeapon), "The archer keeps the class bow");
                        Assert.False(second.Definition.grantedWeapon.IsRanged);
                        Assert.That(Reserve(bot, archer.primaryWeapon.weaponId), Is.EqualTo(archer.startingReserveAmmo), "The bow keeps its seeded arrows");
                        mains.Add("alt:" + second.Definition.itemId);
                    }
                    else
                    {
                        Assert.False(first.Definition.grantedWeapon.IsRanged);
                        Assert.That(second.Definition.grantedWeapon, Is.EqualTo(warrior.secondaryWeapon), "The warrior keeps the class crossbow");
                        Assert.That(Reserve(bot, warrior.secondaryWeapon.weaponId), Is.EqualTo(warrior.secondaryStartingReserveAmmo));
                        if (first.Definition.grantedWeapon.Hands == HandUse.TwoHanded)
                            Assert.That(bot.Equipment.EquippedInstance(EquipmentSlot.OffHand), Is.Null);
                        mains.Add("main:" + first.Definition.itemId);
                    }
                    Assert.True(uids.Add(first.Uid) && uids.Add(second.Uid));
                    foreach (var stack in bot.FixtureBag().Slots)
                    {
                        Assert.That(stack.Item.equipSlot == EquipmentSlot.Weapon && stack.Item.grantedWeapon != null
                            && !FirstPersonArmsDriver.IsTorch(stack.Item.grantedWeapon), Is.False,
                            "A replaced kit weapon is discarded, not carried: " + stack.Item.itemId);
                        Assert.That(stack.Item.kind == ItemKind.Armor, Is.False, "No armor is left in the bag: " + stack.Item.itemId);
                        if (stack.Instance != null) Assert.True(uids.Add(stack.Instance.Uid), "Bag and worn uids are distinct");
                    }
                    Assert.That(bot.CurrentHealth, Is.EqualTo(bot.MaxHealth).Within(.001f), "A bot enters with full health for its gear");
                }

                Assert.That(worn, Is.GreaterThan(bots * Armor.Length / 2), "Most armor slots are filled");
                foreach (var slot in Armor)
                    if (CatalogCount(player.Inventory.Catalog, slot) > 1)
                        Assert.That(seen[slot].Count, Is.GreaterThan(1), "Different bots roll different " + slot + " pieces");
                Assert.That(mains.Count, Is.GreaterThan(2), "Weapons vary between bots");
            }
            finally
            {
                // Edit mode never calls OnDestroy when the scene closes: unregister the run's director and the bots
                // explicitly, or a later fixture's rig is checked against this run ("Not a player of this run").
                foreach (var actor in actors) if (actor != null) { Lifecycle(actor, "OnDestroy"); Object.DestroyImmediate(actor.gameObject); }
                if (director != null) Lifecycle(director, "OnDestroy");
                if (map != null) typeof(DungeonModuleSceneAssembler).GetMethod("ClearGeneratedModules", Private).Invoke(map, null);
                DungeonModulePlanSession.Reset(); RunContext.ResetHandoff(); PlayerView.PreviewMode = previousRole;
                if (Array.Exists(setup, scene => scene.isActive && scene.isLoaded)) EditorSceneManager.RestoreSceneManagerSetup(setup);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        static void Lifecycle(object component, string method)
            => component.GetType().GetMethod(method, Private).Invoke(component, null);

        static int CatalogCount(ItemCatalog catalog, EquipmentSlot slot)
        {
            int count = 0;
            foreach (var item in catalog.Items) if (item != null && item.kind == ItemKind.Armor && item.equipSlot == slot) count++;
            return count;
        }

        /// <summary>The reserve of the ammunition pool for a weapon id (ClassLoadout keeps the pools privately).</summary>
        static int Reserve(PlayerRig rig, string weaponId)
        {
            var pools = (IEnumerable)typeof(ClassLoadout).GetField("_ammo", Private).GetValue(rig.Loadout);
            foreach (var pool in pools)
                if ((string)pool.GetType().GetField("weaponId").GetValue(pool) == weaponId)
                    return (int)pool.GetType().GetField("reserve").GetValue(pool);
            return -1;
        }
    }
}
