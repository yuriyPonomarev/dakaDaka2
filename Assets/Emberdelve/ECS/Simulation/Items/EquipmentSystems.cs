using Emberdelve.Components;
using Emberdelve.Stats;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;

namespace Emberdelve.Simulation.Items
{
    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderLast = true), UpdateAfter(typeof(InventoryCommandSystem))]
    public partial struct EquipSystem : ISystem
    {
        private const uint EquipmentSource = 0x45515549;
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<ItemRecipes>();

        private static InventoryItem HeldTorch(ulong uid, int width, DynamicBuffer<InventoryItem> items,
            DynamicBuffer<EquippableKit> options, ref ItemBook book)
        {
            int at = InventorySlots.Index(items, uid);
            if (at < 0) return default;
            var row = items[at];
            if (row.X < width || row.X >= width + 6 || row.Y != 0 || row.Count != 1) return default;
            var spec = book.Lookup(row.Item);
            return spec.BeltLimit > 0 && spec.Slot == 1 && spec.Weapon != 0 &&
                EquippableKit.TryFind(options, spec.Weapon, out var kit) && !kit.Ranged && kit.Visual == SliceLoadout.Torch
                ? row : default;
        }

        public void OnUpdate(ref SystemState state)
        {
            var recipes = SystemAPI.GetSingleton<ItemRecipes>();
            foreach (var (version, rev, weapon, kit, gear, items, actor) in
                     SystemAPI.Query<RefRO<InventoryVersion>, RefRW<EquipmentRevision>, RefRW<WeaponState>,
                         RefRW<CombatKitRef>, DynamicBuffer<EquipmentSlotRef>, DynamicBuffer<InventoryItem>>().WithEntityAccess())
            {
                ref var last = ref rev.ValueRW;
                var hands = weapon.ValueRO;
                var prior = last.Current;
                ulong requested = SystemAPI.HasComponent<PlayerCommand>(actor)
                    ? SystemAPI.GetComponent<PlayerCommand>(actor).BeltWeapon : 0;
                bool unchanged = last.Version == version.ValueRO.Value && prior.Weapon == hands.Weapon &&
                    prior.Set == hands.Set && last.Unshielded == hands.Unshielded;
                if (unchanged && requested == last.BeltWeapon) continue;
                // The wheel cannot cancel a swing, draw, reload or channel. Revalidate the
                // actual slot on every inventory change, even while the old hand is busy.
                if (requested != last.BeltWeapon && (hands.Phase != AttackPhase.Idle ||
                    SystemAPI.GetComponent<DrawState>(actor).Start.IsValid ||
                    SystemAPI.GetComponent<AmmoState>(actor).ReloadEnd.IsValid ||
                    (SystemAPI.HasComponent<ConsumableUse>(actor) && SystemAPI.GetComponent<ConsumableUse>(actor).Uid != 0)))
                {
                    if (unchanged) continue;
                    requested = last.BeltWeapon;
                }
                var profile = kit.ValueRO.Value;
                var held = new ActiveWeapon { Set = hands.Set, Weapon = hands.Weapon };
                InventoryItem main = default, torch = default;
                if (SystemAPI.HasBuffer<EquippableKit>(actor) && !SystemAPI.HasComponent<BotTag>(actor))
                {
                    var options = SystemAPI.GetBufferLookup<EquippableKit>(true)[actor];
                    if (requested != 0)
                        torch = HeldTorch(requested, SystemAPI.GetComponent<ContainerInfo>(actor).Width,
                            items, options, ref recipes.Book.Value);
                    if (unchanged && torch.Uid == last.BeltWeapon) continue;
                    bool prepared = SystemAPI.HasComponent<EntryLoadout>(actor);
                    held.Equipped = prepared || prior.Equipped || torch.Uid != 0;
                    InventoryItem first = default, second = default;
                    foreach (var row in items)
                    {
                        if (row.X != -1) continue;
                        switch (row.Y)
                        {
                            case 1: first = row; held.First = recipes.Book.Value.Lookup(row.Item).Weapon; break;
                            case 2: held.FirstShield = true; break;
                            case 12: second = row; held.Second = recipes.Book.Value.Lookup(row.Item).Weapon; break;
                            case 13: held.SecondShield = true; break;
                            default: continue;
                        }
                        held.Equipped = true;
                    }
                    // Ordinary training fixtures have a class kit without inventory instances.
                    // A prepared raid keeps physical slots authoritative even with both hands empty.
                    if (held.Equipped && EquippableKit.TryFind(options, 0, out var fists))
                    {
                        if (held.First == 0) held.First = fists.Weapon;
                        // Only the first set supplies fists. Removing the active backup selects the first set.
                        if (held.Second == 0) hands.Set = held.Set = 0;
                        // A held torch stays in its pocket. Neither weapon set nor its magazine moves.
                        main = torch.Uid != 0 ? torch : hands.Set == 0 ? first : second;
                        held.Weapon = torch.Uid != 0 ? recipes.Book.Value.Lookup(torch.Item).Weapon : held.WeaponAt(hands.Set);
                        held.Item = main.Item;
                        if (!EquippableKit.TryFind(options, held.Weapon, out var selected)) continue;
                        profile = selected.Value;
                        kit.ValueRW.Value = profile;
                        bool changed = hands.Weapon != held.Weapon ||
                            (prior.Equipped && prior.Set == hands.Set && main.Uid != last.MainUid);
                        bool hasShield = torch.Uid == 0 && held.ShieldAt(hands.Set);
                        if (changed)
                        {
                            hands = new WeaponState { Set = hands.Set, Weapon = held.Weapon, Swings = hands.Swings };
                            SystemAPI.SetComponent(actor, default(ComboState));
                            SystemAPI.SetComponent(actor, default(SwingWindow));
                            SystemAPI.SetComponent(actor, new DrawState { Ready = SystemAPI.GetComponent<DrawState>(actor).Ready });
                            SystemAPI.SetComponent(actor, default(GuardState));
                            var ammo = SystemAPI.GetComponent<AmmoState>(actor);
                            ammo.ReloadEnd = default;
                            SystemAPI.SetComponent(actor, ammo);
                        }
                        if (changed || !prior.Equipped || prior.Set != hands.Set || prior.ShieldAt(hands.Set) != hasShield)
                        {
                            hands.Unshielded = !hasShield;
                            if (SystemAPI.HasComponent<RiposteWindow>(actor))
                                SystemAPI.SetComponent(actor, default(RiposteWindow));
                        }
                        weapon.ValueRW = hands;
                        if (prepared)
                        {
                            var entry = SystemAPI.GetComponent<EntryLoadout>(actor);
                            if (entry.PreparedAmmo)
                            {
                                // Recount on every inventory revision, including merges that keep the same UID.
                                var ammo = SystemAPI.GetComponent<AmmoState>(actor);
                                if (entry.MagazineUid != main.Uid || !selected.Ranged) ammo = default;
                                entry.MagazineUid = selected.Ranged ? main.Uid : 0;
                                entry.AmmoItem = !selected.Ranged ? 0u : selected.Visual == SliceLoadout.Warrior
                                    ? recipes.Book.Value.Bolt : recipes.Book.Value.Arrow;
                                ammo.Loaded = entry.Loaded = selected.Ranged ? main.Magazine : 0;
                                ammo.Reserve = entry.CountAmmo(items);
                                if (ammo.Reserve == 0) ammo.ReloadEnd = default;
                                SystemAPI.SetComponent(actor, ammo);
                                SystemAPI.SetComponent(actor, entry);
                            }
                        }
                    }
                }
                last = new EquipmentRevision { Version = version.ValueRO.Value, MainUid = main.Uid,
                    BeltWeapon = torch.Uid, Current = held, Unshielded = hands.Unshielded, BeltPending = true };
                bool ranged = hands.Weapon == profile.Value.Bow;
                bool shield = !ranged && !hands.Unshielded && profile.Value.HasShield;
                SystemAPI.SetComponent(actor, new GuardShapeRef { Kit = profile, Shield = shield });
                var affixes = SystemAPI.GetBuffer<ItemAffix>(actor);
                var mods = SystemAPI.GetBuffer<StatModifier>(actor);
                for (int i = mods.Length - 1; i >= 0; --i) if (mods[i].Source == EquipmentSource) mods.RemoveAt(i);
                gear.Clear();
                var bonus = AttributeBonuses.None;
                foreach (var item in items)
                {
                    if (item.X == -1)
                    {
                        gear.Add(new EquipmentSlotRef { Slot = item.Y, Uid = item.Uid });
                        if ((item.Y <= 2 && (hands.Set == 1 || torch.Uid != 0)) ||
                            (item.Y >= 12 && (hands.Set == 0 || torch.Uid != 0)) ||
                            ((item.Y == 2 || item.Y == 13) && !shield)) continue;
                    }
                    else if (torch.Uid == 0 || item.Uid != torch.Uid) continue;
                    var spec = recipes.Book.Value.Lookup(item.Item);
                    var mod = spec.Bonus;
                    mod.Source = EquipmentSource;
                    bonus = bonus.Plus(spec.Attributes);
                    foreach (var property in affixes)
                    {
                        if (property.Uid != item.Uid) continue;
                        float value = property.Value;
                        switch (property.Stat)
                        {
                            case 6: mod.Armor += value; break;
                            case 7: mod.Health += value; break;
                            case 8: mod.Mana += value; break;
                            case 9: mod.Speed += value; break;
                            case 10: mod.Flat += value; break;
                            case 11: mod.ArrowFlat += value; break;
                            case 12: mod.Regen += value; break;
                            default:
                                int key = property.Stat, n = (int)value;
                                bonus = bonus.Plus(new AttributeBonuses(key == 0 ? n : 0, key == 1 ? n : 0, key == 2 ? n : 0,
                                    key == 3 ? n : 0, key == 4 ? n : 0, key == 5 ? n : 0));
                                break;
                        }
                    }
                    mods.Add(mod);
                }
                var basis = profile.Value.BaseAttributes;
                var effective = basis.WithBonuses(bonus);
                var speeds = profile.Value.SpeedsByDexterity[effective.Dexterity];
                var initial = profile.Value.Ground;
                int Delta(SixAttribute key) => effective.Modifier(key) - basis.Modifier(key);
                mods.Add(new StatModifier { Source = EquipmentSource,
                    Health = Delta(SixAttribute.Constitution) * AttributeRules.HealthPerConstitutionModifier,
                    Mana = Delta(SixAttribute.Intelligence) * AttributeRules.ManaPerIntelligenceModifier,
                    Regen = Delta(SixAttribute.Wisdom) * AttributeRules.ManaRegenPerWisdomModifier,
                    Melee = Delta(SixAttribute.Strength) * AttributeRules.DamagePerModifier,
                    Ranged = Delta(SixAttribute.Dexterity) * AttributeRules.DamagePerModifier,
                    DexteritySpeed = new float3(speeds.Walk-initial.Walk,speeds.Sprint-initial.Sprint,speeds.Crouch-initial.Crouch) });
                SystemAPI.GetBuffer<StatsDirty>(actor).Add(default);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ServerSimulation)]
    [UpdateInGroup(typeof(ItemStage), OrderLast = true), UpdateAfter(typeof(EquipSystem)), UpdateBefore(typeof(DropSystem))]
    [BurstCompile]
    public partial struct BeltSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var inventories = SystemAPI.GetBufferLookup<InventoryItem>(true);
            // Equip marks only a changed inventory or hand state. Do not query
            // the item buffer or write a ghost for unchanged characters.
            foreach (var (revision, actor) in SystemAPI.Query<RefRW<EquipmentRevision>>().WithEntityAccess())
            {
                if (!revision.ValueRO.BeltPending) continue;
                var held = revision.ValueRO.Current;
                var belt = SystemAPI.GetBuffer<BeltSlot>(actor);
                int width = SystemAPI.GetComponent<ContainerInfo>(actor).Width;
                belt.Clear();
                foreach (var item in inventories[actor])
                {
                    if (item.X >= width)
                    {
                        belt.Add(new BeltSlot { Slot = item.X - width, Uid = item.Uid });
                        continue;
                    }
                    if (item.X != -1) continue;
                    if (revision.ValueRO.BeltWeapon == 0 && item.Y == (held.Set == 1 ? 12 : 1)) held.Item = item.Item;
                    switch (item.Y)
                    {
                        case 3: held.Head = item.Item; break;
                        case 4: held.Chest = item.Item; break;
                        case 5: held.Legs = item.Item; break;
                        case 6: held.Back = item.Item; break;
                        case 7: held.Hands = item.Item; break;
                        case 8: held.Feet = item.Item; break;
                    }
                }
                SystemAPI.SetComponent(actor, held);
                revision.ValueRW.BeltPending = false;
            }
        }
    }
}
