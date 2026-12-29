using Emberdelve.Components;
using Emberdelve.Simulation.Items;
using Emberdelve.UI;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.NetCode;
using ConnectionState = Emberdelve.Components.ConnectionState;

namespace Emberdelve.Tests
{
    // Drive the real custody, per-viewer search and server command systems in order.
    public sealed class CorpseInventoryTests
    {
        private World world;
        private EntityManager em;
        private Entity queue, client, actor, corpse;
        private BlobAssetReference<ItemBook> book;
        private SystemHandle apply, search;

        private static InventoryItem Stack(ulong uid,uint item,int x,int y,int count = 1) =>
            new() { Uid = uid, Item = item, X = x, Y = y, Count = count, Limit = count, Width = 1, Height = 1 };

        private Entity Bag()
        {
            var bag = em.CreateEntity(typeof(ContainerInfo),typeof(InventoryVersion),typeof(InventoryItem),
                typeof(ItemAffix),typeof(LootGrant));
            em.SetComponentData(bag,new ContainerInfo { Kind = ContainerKind.Bag, Width = 10, Height = 5 });
            return bag;
        }

        [SetUp]
        public void SetUp()
        {
            world = new World("Corpse inventory", WorldFlags.GameServer);
            em = world.EntityManager;
            apply = world.GetOrCreateSystem<InventoryCommandSystem>();
            search = world.GetOrCreateSystem<LootSearchSystem>();
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<ItemBook>();
            root.Arrow = 3;
            root.Bolt = 4;
            var specs = builder.Allocate(ref root.Items,4);
            specs[0] = new ItemSpec { Stack = new InventoryItem { Item = 1 }, Slot = 3 };
            specs[1] = new ItemSpec { Stack = new InventoryItem { Item = 2 }, BeltLimit = 5 };
            specs[2] = new ItemSpec { Stack = new InventoryItem { Item = 3 } };
            specs[3] = new ItemSpec { Stack = new InventoryItem { Item = 4 } };
            book = builder.CreateBlobAssetReference<ItemBook>(Allocator.Persistent);
            queue = em.CreateEntity(typeof(SliceRoom),typeof(NetworkTime),typeof(ItemRecipes),typeof(ItemUid),
                typeof(BagDeparture),typeof(InventoryIntent));
            em.SetComponentData(queue,new ItemRecipes { Book = book });
            em.SetComponentData(queue,new NetworkTime { ServerTick = new NetworkTick(10) });

            var fallen = Bag();
            em.GetBuffer<InventoryItem>(fallen).Add(Stack(11,1,-1,3));
            em.GetBuffer<InventoryItem>(fallen).Add(Stack(12,2,15,0,3));
            em.GetBuffer<InventoryItem>(fallen).Add(Stack(13,2,9,4));
            em.GetBuffer<ItemAffix>(fallen).Add(new ItemAffix { Uid = 11, Property = 8, Value = 4 });
            corpse = Bag();
            em.AddBuffer<SearchDiscovery>(corpse);
            em.SetComponentData(corpse,new ContainerInfo { Kind = ContainerKind.Corpse, Number = 7,
                HasLoadout = true, Width = 10, Height = 5 });
            em.AddComponentData(corpse,new CorpseOwner { Actor = fallen });
            em.AddComponent<ItemPlacement>(corpse);
            apply.Update(world.Unmanaged);
            Assert.IsTrue(em.GetBuffer<InventoryItem>(fallen).IsEmpty);
            em.RemoveComponent<ItemPlacement>(corpse);

            actor = Bag();
            em.AddComponentData(actor,new GhostOwner { NetworkId = 2 });
            em.AddComponentData(actor,new Health { Value = 1 });
            em.AddComponentData(actor,new InteractionTarget { Value = corpse });
            em.AddComponentData(actor,new HoldProgress { Target = corpse, Completed = true });
            em.AddComponent<ContainerAccess>(actor);
            em.AddBuffer<SearchProgress>(actor);
            em.AddBuffer<RevealedAffix>(actor);
            client = em.CreateEntity(typeof(NetworkStreamConnection),typeof(NetworkStreamInGame));
            em.AddComponentData(client,new NetworkId { Value = 2 });
            em.AddComponentData(client,new ConnectionState { Character = actor });
            search.Update(world.Unmanaged);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            if (book.IsCreated) book.Dispose();
        }

        private InventoryCode Take(ulong id,int x,int y) =>
            Submit(new InventoryRequest { Action = InventoryAction.Take, Source = id, X = x, Y = y });

        private InventoryCode Submit(InventoryRequest request)
        {
            request.BagVersion = em.GetComponentData<InventoryVersion>(actor).Value;
            if (request.Action == InventoryAction.Take || request.Action == InventoryAction.Store)
            {
                request.Container = 7;
                request.OtherVersion = em.GetComponentData<InventoryVersion>(corpse).Value;
            }
            em.GetBuffer<InventoryIntent>(queue).Add(new InventoryIntent { Actor = actor, Connection = client, Request = request });
            apply.Update(world.Unmanaged);
            using var replies = em.CreateEntityQuery(typeof(InventoryResult));
            var result = replies.GetSingleton<InventoryResult>();
            em.DestroyEntity(replies);
            search.Update(world.Unmanaged);
            return result.Code;
        }

        [Test]
        public void RevealedGearBeltAndBagKeepTheirCoordinatesAndCanBeTakenOnce()
        {
            Assert.IsTrue(em.GetComponentData<ContainerAccess>(actor).HasLoadout);
            var found = em.GetBuffer<SearchProgress>(actor);
            Assert.AreEqual(3,found.Length);
            Assert.AreEqual((-1,3),(found[0].X,found[0].Y));
            Assert.AreEqual((15,0),(found[1].X,found[1].Y));
            Assert.AreEqual((9,4),(found[2].X,found[2].Y));
            em.GetBuffer<InventoryItem>(actor).Add(Stack(21,1,-1,3));
            Assert.AreEqual(InventoryCode.Applied,Take(11,-1,3));
            Assert.AreEqual(InventoryCode.Unavailable,Take(11,-1,3));
            Assert.AreEqual(InventoryCode.Applied,Take(12,10,0));
            Assert.AreEqual(InventoryCode.Applied,Take(13,-1,-1));
            var bag = em.GetBuffer<InventoryItem>(actor);
            Assert.AreEqual(4,bag.Length);
            Assert.AreEqual((21UL,0,0),(bag[0].Uid,bag[0].X,bag[0].Y));
            Assert.AreEqual((11UL,-1,3),(bag[1].Uid,bag[1].X,bag[1].Y));
            Assert.AreEqual((12UL,10,3),(bag[2].Uid,bag[2].X,bag[2].Count));
            Assert.AreEqual((13UL,1,0),(bag[3].Uid,bag[3].X,bag[3].Y));
            Assert.AreEqual(11UL,em.GetBuffer<ItemAffix>(actor)[0].Uid);
            Assert.IsTrue(em.GetBuffer<ItemAffix>(corpse).IsEmpty);
            Assert.IsTrue(em.GetBuffer<InventoryItem>(corpse).IsEmpty);
            Assert.IsTrue(em.GetBuffer<SearchProgress>(actor).IsEmpty);
        }

        private void OpenWith(ContainerKind kind,InventoryItem row)
        {
            var info = em.GetComponentData<ContainerInfo>(corpse);
            info.Kind = kind;
            info.HasLoadout = kind == ContainerKind.Corpse;
            em.SetComponentData(corpse,info);
            em.SetComponentData(actor,default(ContainerAccess));
            em.GetBuffer<InventoryItem>(corpse).Clear();
            em.GetBuffer<ItemAffix>(corpse).Clear();
            em.GetBuffer<InventoryItem>(corpse).Add(row);
            search.Update(world.Unmanaged);
        }

        [TestCase(true,true)]
        [TestCase(true,false)]
        [TestCase(false,true)]
        [TestCase(false,false)]
        public void ArmourRightClickEquipsWithChestOpenAndPreservesInstance(bool fromChest,bool occupied)
        {
            var helmet = Stack(31,1,1,0);
            helmet.Rarity = 4;
            helmet.ProfileHigh = 891;
            OpenWith(ContainerKind.Chest,fromChest ? helmet : Stack(32,2,0,0));
            if (occupied) em.GetBuffer<InventoryItem>(actor).Add(Stack(21,1,-1,3));
            if (!fromChest) em.GetBuffer<InventoryItem>(actor).Add(helmet);
            em.GetBuffer<ItemAffix>(fromChest ? corpse : actor).Add(new ItemAffix { Uid = 31, Property = 8, Value = 4 });
            var bag = em.GetBuffer<InventoryItem>(actor);
            var spec = book.Value.Lookup(helmet.Item);
            var command = fromChest ? InventoryShortcut.FromLoot(helmet.Uid,spec.Slot,bag)
                : InventoryShortcut.FromBag(helmet,spec,ContainerKind.Chest,bag);
            Assert.AreEqual(fromChest ? InventoryAction.Take : InventoryAction.Equip,command.Action);
            Assert.AreEqual(InventoryCode.Applied,Submit(command));
            bag = em.GetBuffer<InventoryItem>(actor);
            Assert.AreEqual(occupied ? 2 : 1,bag.Length);
            if (occupied) Assert.That(bag[0].X,Is.GreaterThanOrEqualTo(0));
            var worn = bag[bag.Length-1];
            Assert.AreEqual((31UL,-1,3,4,891UL),(worn.Uid,worn.X,worn.Y,worn.Rarity,worn.ProfileHigh));
            var props = em.GetBuffer<ItemAffix>(actor);
            Assert.AreEqual(1,props.Length);
            Assert.AreEqual((31UL,8u,4f),(props[0].Uid,props[0].Property,props[0].Value));
            Assert.AreEqual(fromChest ? 0 : 1,em.GetBuffer<InventoryItem>(corpse).Length);
            Assert.AreEqual(fromChest ? 2u : 1u,em.GetComponentData<InventoryVersion>(corpse).Value);
        }

        private static InventoryItem Arrows(ulong uid,int x,int count) => new() {
            Uid = uid, Item = 3, X = x, Y = 0, Count = count, Limit = 40, Width = 1, Height = 3 };

        [TestCase(ContainerKind.Chest)]
        [TestCase(ContainerKind.Corpse)]
        public void SearchScalesEachRevealAndDoesNotRestartTheCurrentItem(ContainerKind kind)
        {
            em.AddComponentData(actor, new StatBlock { SearchSpeed = .95f });
            var first = Stack(31,1,0,0);
            first.SearchTicks = 41;
            OpenWith(kind,first);
            var second = Stack(32,2,1,0);
            second.SearchTicks = 54;
            em.GetBuffer<InventoryItem>(corpse).Add(second);
            // Common at 0.95x takes 44 ticks. A gear swap must not shorten a running search.
            em.SetComponentData(actor, new StatBlock { SearchSpeed = 1.12f });
            Advance(53);
            Assert.AreEqual(InventoryCode.Unavailable,Take(31,-1,-1));
            Advance(54);
            Assert.AreEqual(31UL,em.GetBuffer<SearchProgress>(actor)[0].Uid);
            Assert.AreEqual(InventoryCode.Applied,Take(31,-1,-1));
            // Uncommon at 1.12x takes 49 more ticks, even when the previous item is removed.
            Advance(102);
            Assert.AreEqual(InventoryCode.Unavailable,Take(32,-1,-1));
            Advance(103);
            Assert.AreEqual(InventoryCode.Applied,Take(32,-1,-1));
        }

        private void Advance(uint tick)
        {
            em.SetComponentData(queue,new NetworkTime { ServerTick = new NetworkTick(tick) });
            search.Update(world.Unmanaged);
        }

        [Test]
        public void ReopeningAfterLookingAwayRestoresOnlyThisViewersChestAndCorpseDiscoveries()
        {
            void Focus(Entity viewer, Entity target, bool open)
            {
                em.SetComponentData(viewer,new InteractionTarget { Value = target });
                em.SetComponentData(viewer,open ? new HoldProgress { Target = target, Completed = true,
                    CompletedAt = em.GetComponentData<NetworkTime>(queue).ServerTick } : default);
                search.Update(world.Unmanaged);
            }

            var gear = Stack(31,1,0,0);
            gear.SearchTicks = 10;
            OpenWith(ContainerKind.Corpse,gear);
            em.GetBuffer<ItemAffix>(corpse).Add(new ItemAffix { Uid = 31, Property = 8, Value = 4 });
            Advance(20);
            Assert.AreEqual(31UL,em.GetBuffer<SearchProgress>(actor)[0].Uid);
            Focus(actor,Entity.Null,false);
            Assert.AreEqual(Entity.Null,em.GetComponentData<ContainerAccess>(actor).Target);
            Assert.IsTrue(em.GetBuffer<SearchProgress>(actor).IsEmpty);
            Assert.IsTrue(em.GetBuffer<RevealedAffix>(actor).IsEmpty);
            Assert.AreEqual(InventoryCode.Unauthorized,Take(31,-1,-1));

            var chest = Bag();
            em.AddBuffer<SearchDiscovery>(chest);
            em.AddComponentData(chest,new ChestState { Open = true });
            em.SetComponentData(chest,new ContainerInfo { Kind = ContainerKind.Chest, Number = 8, Width = 10, Height = 6 });
            var potions = Stack(32,2,0,0,3);
            potions.SearchTicks = 10;
            em.GetBuffer<InventoryItem>(chest).Add(potions);
            Focus(actor,chest,true);
            Assert.IsTrue(em.GetBuffer<SearchProgress>(actor).IsEmpty);
            Advance(30);
            Assert.AreEqual(32UL,em.GetBuffer<SearchProgress>(actor)[0].Uid);
            Focus(actor,Entity.Null,false);

            var other = em.Instantiate(actor);
            em.SetComponentData(other,new GhostOwner { NetworkId = 3 });
            Focus(other,corpse,true);
            Focus(actor,corpse,false);
            Assert.IsTrue(em.GetBuffer<SearchProgress>(actor).IsEmpty, "Aiming alone must not reopen the view");
            Focus(actor,corpse,true);
            Assert.AreEqual(31UL,em.GetBuffer<SearchProgress>(actor)[0].Uid);
            Assert.AreEqual(31UL,em.GetBuffer<RevealedAffix>(actor)[0].Value.Uid);
            Assert.IsTrue(em.GetBuffer<SearchProgress>(other).IsEmpty);
            Assert.IsTrue(em.GetBuffer<RevealedAffix>(other).IsEmpty);

            // An earlier new stack gets its own timer. The known stack returns with its live count.
            var contents = em.GetBuffer<InventoryItem>(chest);
            contents.ElementAt(0).Count = 2;
            var added = Stack(33,2,1,0);
            added.SearchTicks = 10;
            contents.Insert(0,added);
            em.SetComponentData(chest,new InventoryVersion { Value = 1 });
            Focus(actor,chest,true);
            var found = em.GetBuffer<SearchProgress>(actor);
            Assert.AreEqual(1,found.Length);
            Assert.AreEqual((32UL,2),(found[0].Uid,found[0].Count));
            Assert.IsTrue(em.GetBuffer<RevealedAffix>(actor).IsEmpty);
            Assert.AreEqual(33UL,em.GetComponentData<ContainerAccess>(actor).Searching);
            Advance(40);
            Assert.AreEqual(2,em.GetBuffer<SearchProgress>(actor).Length);
        }

        private void Interact()
        {
            em.SetComponentData(actor,new HoldProgress { Target = corpse, Completed = true,
                CompletedAt = em.GetComponentData<NetworkTime>(queue).ServerTick });
            apply.Update(world.Unmanaged);
            search.Update(world.Unmanaged);
        }

        [Test]
        public void GroundAmmoNeedsAFreshCompletedHoldOnTheCurrentTarget()
        {
            OpenWith(ContainerKind.Ground, Arrows(13,0,1));
            em.SetComponentData(actor, default(ContainerAccess));
            em.GetBuffer<SearchProgress>(actor).Clear();
            em.SetComponentData(actor, default(HoldProgress));
            Assert.AreEqual(InventoryCode.Unauthorized, Take(13,-1,-1));
            Assert.AreEqual(0u, em.GetComponentData<ContainerAccess>(actor).Number);
            var tick = em.GetComponentData<NetworkTime>(queue).ServerTick;
            em.SetComponentData(actor, new HoldProgress { Target = actor, Completed = true, CompletedAt = tick });
            apply.Update(world.Unmanaged);
            Assert.AreEqual(1, em.GetBuffer<InventoryItem>(corpse).Length);
            Assert.IsTrue(em.GetBuffer<InventoryItem>(actor).IsEmpty);
            Interact();
            Assert.IsFalse(em.Exists(corpse));
            Assert.AreEqual(1, em.GetBuffer<InventoryItem>(actor).Length);
            Assert.AreEqual(0u, em.GetComponentData<ContainerAccess>(actor).Number);
        }

        [TestCase(3u)]
        [TestCase(4u)]
        public void InteractPicksUpLooseAmmunitionOnceWithoutOpeningTheBag(uint item)
        {
            var stack = Arrows(13,0,1);
            stack.Item = item;
            stack.SearchTicks = 41;
            OpenWith(ContainerKind.Ground,stack);
            var carried = Arrows(21,0,9);
            carried.Item = item;
            em.GetBuffer<InventoryItem>(actor).Add(carried);
            apply.Update(world.Unmanaged);
            Assert.AreEqual(9,em.GetBuffer<InventoryItem>(actor)[0].Count);
            Interact();
            Assert.IsFalse(em.Exists(corpse));
            Assert.AreEqual(0u,em.GetComponentData<ContainerAccess>(actor).Number);
            Assert.IsTrue(em.GetBuffer<SearchProgress>(actor).IsEmpty);
            apply.Update(world.Unmanaged);
            var bag = em.GetBuffer<InventoryItem>(actor);
            Assert.AreEqual(1,bag.Length);
            Assert.AreEqual((21UL,10),(bag[0].Uid,bag[0].Count));
            Assert.AreEqual(1u,em.GetComponentData<InventoryVersion>(actor).Value);
        }

        [TestCase(38,6)]
        [TestCase(40,8)]
        public void InteractPreservesLooseAmmoThatDoesNotFit(int carried, int left)
        {
            OpenWith(ContainerKind.Ground,Arrows(13,0,8));
            em.GetBuffer<InventoryItem>(actor).Add(Arrows(21,0,carried));
            var filler = Stack(22,1,1,0);
            filler.Width = 9;
            filler.Height = 5;
            em.GetBuffer<InventoryItem>(actor).Add(filler);
            Interact();
            Assert.AreEqual(40,em.GetBuffer<InventoryItem>(actor)[0].Count);
            var remainder = em.GetBuffer<InventoryItem>(corpse)[0];
            Assert.AreEqual((13UL,left),(remainder.Uid,remainder.Count));
            Assert.AreEqual(left,em.GetBuffer<SearchProgress>(actor)[0].Count);
            Assert.AreEqual(7u,em.GetComponentData<ContainerAccess>(actor).Number);
            em.GetBuffer<InventoryItem>(actor).RemoveAt(1);
            em.SetComponentData(queue,new NetworkTime { ServerTick = new NetworkTick(11) });
            apply.Update(world.Unmanaged);
            search.Update(world.Unmanaged);
            Assert.AreEqual(left,em.GetBuffer<InventoryItem>(corpse)[0].Count);
            Assert.AreEqual(InventoryCode.Applied,Take(13,-1,-1));
        }

        [TestCase(ContainerKind.Chest,3u)]
        [TestCase(ContainerKind.Corpse,4u)]
        [TestCase(ContainerKind.Ground,1u)]
        public void InteractStillOpensOtherLootForManualTransfer(ContainerKind kind,uint item)
        {
            OpenWith(kind,Stack(31,item,0,0));
            Interact();
            Assert.IsTrue(em.GetBuffer<InventoryItem>(actor).IsEmpty);
            Assert.AreEqual(31UL,em.GetBuffer<InventoryItem>(corpse)[0].Uid);
            Assert.AreEqual(7u,em.GetComponentData<ContainerAccess>(actor).Number);
            Assert.AreEqual(InventoryCode.Applied,Take(31,-1,-1));
        }

        [TestCase(ContainerKind.Ground)]
        [TestCase(ContainerKind.Chest)]
        [TestCase(ContainerKind.Corpse)]
        public void AutoTakeFillsExistingStacksBeforeLookingForSpace(ContainerKind kind)
        {
            OpenWith(kind,Arrows(13,0,8));
            em.GetBuffer<InventoryItem>(actor).Add(Arrows(21,0,38));
            em.GetBuffer<InventoryItem>(actor).Add(Arrows(22,1,34));
            Assert.AreEqual(InventoryCode.Applied,Take(13,-1,-1));
            var bag = em.GetBuffer<InventoryItem>(actor);
            Assert.AreEqual(2,bag.Length);
            Assert.AreEqual((21UL,40,22UL,40),(bag[0].Uid,bag[0].Count,bag[1].Uid,bag[1].Count));
            Assert.IsTrue(em.GetBuffer<SearchProgress>(actor).IsEmpty);
            if (kind == ContainerKind.Ground) Assert.IsFalse(em.Exists(corpse));
            else Assert.IsTrue(em.GetBuffer<InventoryItem>(corpse).IsEmpty);
        }

        [Test]
        public void FullBagTakesOnlyWhatFitsAndKeepsTheRemainderOnTheCorpse()
        {
            var loot = em.GetBuffer<InventoryItem>(corpse);
            loot[2] = Arrows(13,0,8);
            search.Update(world.Unmanaged);
            em.GetBuffer<InventoryItem>(actor).Add(Arrows(21,0,38));
            var filler = Stack(22,1,1,0);
            filler.Width = 9;
            filler.Height = 5;
            em.GetBuffer<InventoryItem>(actor).Add(filler);
            Assert.AreEqual(InventoryCode.Applied,Take(13,-1,-1));
            Assert.AreEqual(40,em.GetBuffer<InventoryItem>(actor)[0].Count);
            var remainder = em.GetBuffer<SearchProgress>(actor)[2];
            Assert.AreEqual((13UL,6),(remainder.Uid,remainder.Count));
            Assert.AreEqual(InventoryCode.Occupied,Take(13,-1,-1));
            Assert.AreEqual(1u,em.GetComponentData<InventoryVersion>(actor).Value);
            Assert.AreEqual(2u,em.GetComponentData<InventoryVersion>(corpse).Value);
            em.GetBuffer<InventoryItem>(actor).RemoveAt(1);
            Assert.AreEqual(InventoryCode.Applied,Take(13,-1,-1));
            var bag = em.GetBuffer<InventoryItem>(actor);
            Assert.AreEqual(2,bag.Length);
            Assert.AreEqual((13UL,6),(bag[1].Uid,bag[1].Count));
            Assert.AreEqual(11UL,em.GetBuffer<ItemAffix>(corpse)[0].Uid);
        }

        [TestCase("source-affix")]
        [TestCase("bag-affix")]
        [TestCase("rarity")]
        [TestCase("target-cell")]
        public void PickupKeepsSeparateStackIdentitiesWhenRequired(string reason)
        {
            var loot = em.GetBuffer<InventoryItem>(corpse);
            var incoming = Arrows(13,0,1);
            if (reason == "rarity") incoming.Rarity = 2;
            loot[2] = incoming;
            em.GetBuffer<InventoryItem>(actor).Add(Arrows(21,0,1));
            bool affix = reason == "source-affix" || reason == "bag-affix";
            ulong uid = reason == "source-affix" ? 13UL : 21UL;
            if (affix) em.GetBuffer<ItemAffix>(uid == 13 ? corpse : actor).Add(new ItemAffix { Uid = uid, Property = 9 });
            search.Update(world.Unmanaged);
            bool placed = reason == "target-cell";
            Assert.AreEqual(InventoryCode.Applied,placed ? Take(13,7,0) : Take(13,-1,-1));
            var result = em.GetBuffer<InventoryItem>(actor);
            Assert.AreEqual(2,result.Length);
            Assert.AreEqual((21UL,1,13UL,1),(result[0].Uid,result[0].Count,result[1].Uid,result[1].Count));
            Assert.AreEqual(placed ? 7 : 1,result[1].X);
            if (affix) Assert.AreEqual(uid,em.GetBuffer<ItemAffix>(actor)[0].Uid);
            Assert.AreEqual(11UL,em.GetBuffer<ItemAffix>(corpse)[0].Uid);
        }

        [Test]
        public void RejectedPlacementLeavesLoadoutsAffixesAndVersionsIntact()
        {
            var full = Stack(20,2,0,0);
            full.Width = 10;
            full.Height = 5;
            em.GetBuffer<InventoryItem>(actor).Add(full);
            em.GetBuffer<InventoryItem>(actor).Add(Stack(21,1,-1,3));
            em.GetBuffer<InventoryItem>(actor).Add(Stack(22,2,10,0));
            Assert.AreEqual(InventoryCode.Occupied,Take(11,-1,3));
            Assert.AreEqual(InventoryCode.Invalid,Take(11,-1,4));
            Assert.AreEqual(InventoryCode.Invalid,Take(11,11,0));
            Assert.AreEqual(InventoryCode.Occupied,Take(12,10,0));
            Assert.AreEqual(InventoryCode.Occupied,Take(11,-1,-1));
            Assert.AreEqual(3,em.GetBuffer<InventoryItem>(corpse).Length);
            Assert.AreEqual(11UL,em.GetBuffer<ItemAffix>(corpse)[0].Uid);
            Assert.AreEqual(3,em.GetBuffer<InventoryItem>(actor).Length);
            Assert.AreEqual(21UL,em.GetBuffer<InventoryItem>(actor)[1].Uid);
            Assert.IsTrue(em.GetBuffer<ItemAffix>(actor).IsEmpty);
            Assert.AreEqual(0u,em.GetComponentData<InventoryVersion>(actor).Value);
            Assert.AreEqual(1u,em.GetComponentData<InventoryVersion>(corpse).Value);
        }
    }
}
