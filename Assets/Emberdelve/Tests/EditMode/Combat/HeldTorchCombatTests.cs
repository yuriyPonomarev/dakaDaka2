using LaunchMode = Emberdelve.Components.LaunchMode;
using System.Linq;
using System.Reflection;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Movement;
using Emberdelve.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.Combat.Tests
{
    public sealed class HeldTorchCombatTests
    {
        private sealed class Ground : IGroundItemSink
        {
            public ItemInstance Item;
            public bool FailPublication;
            public bool Cancelled;
            private sealed class Pending : IPreparedGroundDrop
            {
                private readonly Ground _ground;
                private readonly ItemInstance _item;
                private bool _published;
                public Pending(Ground ground, ItemInstance item) { _ground = ground; _item = item; }
                public void Publish()
                {
                    if (_ground.FailPublication) throw new System.InvalidOperationException("injected torch ground publication failure");
                    _ground.Item = _item;
                    _published = true;
                }
                public void Cancel()
                {
                    if (ReferenceEquals(_ground.Item, _item)) _ground.Item = null;
                    _ground.Cancelled = true;
                    _published = false;
                }
                public void Dispose() { if (!_published) Cancel(); }
            }
            public bool TryPrepareDropped(ItemInstance item, Vector3 position, out IPreparedGroundDrop prepared, out string reason)
            {
                prepared = new Pending(this, item);
                reason = null;
                return true;
            }
        }
        private GameObject _authorityObject;
        private LocalCombatAuthority _authority;
        private ICombatAuthority _previousAuthority;
        private LaunchMode _previousRole;
        private PlayerRig _rig;
        private ItemData _torch;
        private CharacterClassData _character;
        private float _now;
        private IGroundItemSink _previousGround;
        private Ground _ground;
        private static void Lifecycle(object component, string method) => component.GetType()
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(component, null);

        [SetUp] public void Setup()
        {
            Assert.That(OfflineProfileSession.HasRaid, Is.False, "do not consume another fixture's prepared raid");
            _previousRole = PlayerView.SceneMode;
            PlayerView.PreviewMode = LaunchMode.Offline;
            Emberdelve.Combat.CombatRegistry.TryScene(out _previousAuthority);
            _previousGround = PreviewInventoryCommands.GroundSinkOverride;
            _ground = new Ground();
            PreviewInventoryCommands.GroundSinkOverride = _ground;
            _authorityObject = new GameObject("HeldTorchAuthority");
            _authority = _authorityObject.AddComponent<LocalCombatAuthority>();
            Emberdelve.Combat.CombatRegistry.SetPreview(_authority);
            _now = 10f;
            _authority.SetClock(() => _now);
            _character = AssetDatabase.LoadAssetAtPath<CharacterClassData>("Assets/Emberdelve/Data/Class_Warrior.asset");
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            _torch = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Emberdelve/Data/Item_PitchTorch.asset");
            Assert.That(_torch, Is.Not.Null);
            var actor = new GameObject("HeldTorchActor");
            actor.AddComponent<Inventory>();
            actor.AddComponent<Equipment>();
            var loadout = actor.AddComponent<ClassLoadout>();
            _rig = actor.AddComponent<PlayerRig>();
            var melee = actor.AddComponent<MeleeCombat>();
            actor.AddComponent<RangedCombat>();
            Lifecycle(actor.GetComponent<Equipment>(), "Awake");
            Lifecycle(melee, "Awake");
            Lifecycle(loadout, "Awake");
            Lifecycle(actor.GetComponent<PlayerMovement>(), "Awake");
            _rig.ApplyClass(_character, config);
            Assert.That(_authority.KitCount, Is.EqualTo(1));
            Lifecycle(_authority, "TickKits");
        }

        [TearDown] public void Cleanup()
        {
            PreviewInventoryCommands.GroundSinkOverride = _previousGround;
            if (_rig != null)
            {
                Lifecycle(_rig, "OnDestroy");
                Object.DestroyImmediate(_rig.gameObject);
            }
            if (_authority != null) Emberdelve.Combat.CombatRegistry.ReleasePreview(_authority);
            if (_authorityObject != null) Object.DestroyImmediate(_authorityObject);
            if (_previousAuthority != null) Emberdelve.Combat.CombatRegistry.SetPreview(_previousAuthority);
            PlayerView.PreviewMode = _previousRole;
        }

        [Test]
        public void DestroyedInactiveRigDoesNotSurviveTheNextCombatQuery()
        {
            var inactive = new GameObject("Inactive before admission");
            inactive.SetActive(false);
            var actor = inactive.AddComponent<PlayerRig>();
            int id = CombatRegistry.AllocateId();
            CombatRegistry.Register(id, actor);
            Object.DestroyImmediate(inactive);
            Assert.That(CombatRegistry.All.Any(entry => ReferenceEquals(entry,actor)), Is.False);
            Assert.That(CombatRegistry.TryGet(id, out _), Is.False);
            Assert.That(CombatRegistry.TryGet(_rig.CombatId, out var live) && ReferenceEquals(live,_rig), Is.True);
        }

        private ulong AddStack(ItemData item)
        {
            var before = _rig.FixtureBag().Slots.Select(s => s.StackId).ToArray();
            Assert.That(_rig.FixtureBag().TryAdd(item, 1, out var why), Is.True, why);
            return _rig.FixtureBag().Slots.First(s => s.Item == item && !before.Contains(s.StackId)).StackId;
        }

        private ulong TorchStack() => _rig.FixtureBag().Slots.Any(s => s.Item == _torch)
            ? _rig.FixtureBag().Slots.First(s => s.Item == _torch).StackId : AddStack(_torch);

        private void Hold(ulong stack)
        {
            if (_rig.FixtureBag().Hotbar.SlotOf(stack) < 0)
            {
                int free = Enumerable.Range(0, QuickBeltRules.SlotCount).First(i => _rig.FixtureBag().Hotbar.StackIdAt(i) == 0);
                Assert.That(_rig.FixtureBag().Hotbar.TryAssign(free, stack, out var placement), Is.True, placement);
            }
            Assert.That(_rig.FixtureBag().RequestHoldStack(stack, out var why), Is.True, why);
            Assert.That(_rig.Inventory.HeldStackId, Is.EqualTo(stack));
        }

        private void Stow(int set)
        {
            Assert.That(_rig.Inventory.RequestWeaponSet(set, out var why), Is.True, why);
            Assert.That(_rig.Inventory.HeldStackId, Is.Zero);
        }

        private KitView Kit()
        {
            Assert.That(_authority.TryGetKit(_rig.CombatId, out var view), Is.True);
            return view;
        }

        [Test] public void HeldTorchUsesItsOwnMeleeWithoutMovingBagOrEquipment()
        {
            ulong stack = TorchStack();
            string before = LoadoutTransfer.Capture(_rig.FixtureBag(), _rig.FixtureEquipment()).ToJson();
            var main = _rig.FixtureEquipment().MainHandInstance(0);
            int epoch = _rig.WeaponChangeCount;
            Hold(stack);
            Assert.That(_rig.ActiveWeapon, Is.SameAs(_torch.grantedWeapon));
            Assert.That(_rig.HeldMeleeWeapon, Is.SameAs(_torch.grantedWeapon));
            Assert.That(_rig.GetComponent<MeleeCombat>().Weapon, Is.SameAs(_torch.grantedWeapon));
            Assert.That(_rig.GetComponent<MeleeCombat>().enabled, Is.True);
            Assert.That(_rig.GetComponent<RangedCombat>().enabled, Is.False);
            Assert.That(_rig.WeaponInputSuppressed, Is.False);
            Assert.That(_rig.CanGuard, Is.False);
            _rig.SetGuardHeld(true);
            Assert.That(_rig.IsGuarding, Is.False);
            Assert.That(_rig.WeaponChangeCount, Is.GreaterThan(epoch));
            Assert.That(_rig.FixtureEquipment().MainHandInstance(0), Is.SameAs(main));
            Assert.That(LoadoutTransfer.Capture(_rig.FixtureBag(), _rig.FixtureEquipment()).ToJson(), Is.EqualTo(before));
            Stow(0);
            Assert.That(_rig.ActiveWeapon, Is.SameAs(_character.primaryWeapon));
            Assert.That(_rig.HeldMeleeWeapon, Is.Null);
            Assert.That(LoadoutTransfer.Capture(_rig.FixtureBag(), _rig.FixtureEquipment()).ToJson(), Is.EqualTo(before));
        }

        [Test] public void DifferentTorchIdentityChangesEpochButRepeatedSelectionDoesNot()
        {
            ulong first = TorchStack(), second = AddStack(_torch);
            Assert.That(second, Is.Not.EqualTo(first));
            var firstUid = _rig.FixtureBag().Slots.Single(s => s.StackId == first).UidText;
            var secondUid = _rig.FixtureBag().Slots.Single(s => s.StackId == second).UidText;
            Assert.That(secondUid, Is.Not.EqualTo(firstUid));
            Hold(first);
            int epoch = _rig.WeaponChangeCount;
            Hold(first);
            Assert.That(_rig.WeaponChangeCount, Is.EqualTo(epoch));
            Hold(second);
            Assert.That(_rig.WeaponChangeCount, Is.GreaterThan(epoch));
            Assert.That(_rig.ActiveWeapon, Is.SameAs(_torch.grantedWeapon));
            Assert.That(_rig.FixtureBag().Slots.Single(s => s.StackId == first).UidText, Is.EqualTo(firstUid));
            Assert.That(_rig.FixtureBag().Slots.Single(s => s.StackId == second).UidText, Is.EqualTo(secondUid));
        }

        [TestCase(false)] [TestCase(true)]
        public void ConsumablesNeverAcquireTorchMelee(bool ammunition)
        {
            var item = _rig.FixtureBag().Catalog.Items.First(i => i != null &&
                (ammunition ? i.ammoGrant > 0 : i.healAmount > 0));
            ulong stack = _rig.FixtureBag().Slots.Any(s => s.Item == item)
                ? _rig.FixtureBag().Slots.First(s => s.Item == item).StackId : AddStack(item);
            ulong torch = TorchStack();
            Hold(torch);
            if (ammunition)
            {
                string before = _rig.FixtureBag().ToContainerSnapshot().ToJson();
                Assert.That(_rig.FixtureBag().RequestHoldStack(stack, out _), Is.False, "ammunition is bag supply, not a held utility");
                Assert.That(_rig.FixtureBag().Hotbar.TryAssign(5, stack, out _), Is.False);
                Assert.That(_rig.Inventory.HeldStackId, Is.EqualTo(torch), "refused supply selection does not change the held torch");
                Assert.That(_rig.FixtureBag().ToContainerSnapshot().ToJson(), Is.EqualTo(before));
                Stow(1);
                Assert.That(_rig.HeldMeleeWeapon, Is.Null);
                Assert.That(_rig.ActiveWeapon, Is.SameAs(_character.secondaryWeapon));
                return;
            }
            Hold(stack);
            Assert.That(_rig.HeldMeleeWeapon, Is.Null);
            Assert.That(_rig.ActiveWeapon, Is.Null);
            Assert.That(_rig.WeaponInputSuppressed, Is.True);
            Assert.That(_rig.GetComponent<MeleeCombat>().TryBeginSwing(), Is.False);
            Assert.That(_rig.CanGuard, Is.False);
        }

        [TestCase("BloodDraught")]
        [TestCase("LinenBandage")]
        public void LocallySimulatedBodyShowsTheSelectedConsumableAndClearsItOnWeaponSelection(string asset)
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Emberdelve/Data/Item_" + asset + ".asset");
            Assert.That(item, Is.Not.Null);
            var held = _rig.FixtureBag().Slots.FirstOrDefault(slot => slot.Item == item);
            ulong stack = held.StackId != 0 ? held.StackId : AddStack(item);
            Hold(stack);
            PlayerAvatar.Bind(_rig);
            var avatar = _rig.GetComponent<PlayerAvatar>();
            Lifecycle(avatar, "PresentBotCombat");

            var type = item.IsBandage ? typeof(BandageVisual) : typeof(PotionBottleVisual);
            var models = _rig.transform.Cast<Transform>().Where(child => child.GetComponent(type) != null).ToArray();
            Assert.That(models.Length, Is.EqualTo(1), "The shared body must carry the selected bag item.");
            Assert.That(models[0].gameObject.activeSelf, Is.True);
            Assert.That(_rig.transform.Find("RemoteMainHand"), Is.Null);

            _rig.Health.SetHealth(_rig.MaxHealth * .4f);
            Assert.That(_rig.FixtureBag().TryUseStack(stack), Is.True);
            var channel = _rig.GetComponent<ConsumableChannel>();
            Assert.That(channel.ChannelStackId, Is.EqualTo(stack));
            // EditMode has no movement ticks. The actor is standing for the entire use.
            channel.SpeedRatioOverride = () => 0f;
            channel.Tick(item.useChannelSeconds * .5f);
            Lifecycle(avatar, "PresentBotCombat");
            var clock = _rig.GetComponent<PotionDrinkPresentation>();
            Assert.That(clock.IsDrinking, Is.True, channel.LastCancelReason);
            Assert.That(clock.Progress, Is.EqualTo(.5f).Within(.001f));
            Assert.That(models[0] != null && models[0].gameObject.activeSelf, Is.True);

            if (item.IsBandage)
            {
                Stow(0);
                channel.Tick(.01f);
                Assert.That(channel.CancelledDrinks, Is.EqualTo(1));
            }
            else
            {
                channel.Tick(item.useChannelSeconds);
                Assert.That(channel.CompletedDrinks, Is.EqualTo(1));
                Stow(0);
            }
            Lifecycle(avatar, "PresentBotCombat");
            Assert.That(clock.IsDrinking, Is.False);
            Assert.That(models[0] == null || !models[0].gameObject.activeSelf, Is.True);
            Assert.That(_rig.transform.Find("RemoteMainHand"), Is.Not.Null);
        }

        [Test] public void WoundLinenKeepsItsFirstTurnOnTheArmAsTheSpoolTravels()
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Emberdelve/Data/Item_LinenBandage.asset");
            var spool = BandageVisual.Create(item, _rig.transform);
            var view = spool.GetComponent<BandageVisual>();
            var winding = typeof(BandageVisual).GetMethod("ShowWinding", BindingFlags.Instance | BindingFlags.NonPublic);
            var arm = new Vector3(.04f, 1.35f, .34f);
            var initial = arm + Vector3.up * .05f;
            foreach (float phase in new[] { .35f, .75f })
            {
                spool.transform.SetPositionAndRotation(arm + new Vector3(phase * .15f, .10f, .03f),
                    Quaternion.Euler(0, phase * 90f, 0));
                view.SetApplyProgress(phase, true);
                winding?.Invoke(view, new object[] { arm, Vector3.right, Vector3.up, .05f, phase, 1f });
                var strip = spool.transform.Find("Linen on forearm");
                Assert.That(strip, Is.Not.Null, "A winding must already touch the receiving forearm.");
                var vertices = strip.GetComponent<MeshFilter>().sharedMesh.vertices;
                var fixedEnd = strip.TransformPoint((vertices[0] + vertices[1]) * .5f);
                Assert.That(Vector3.Distance(fixedEnd, initial), Is.LessThan(.001f));
                var end = strip.TransformPoint((vertices[vertices.Length-1] + vertices[vertices.Length-2]) * .5f);
                var tail = spool.transform.Find("Loose cloth end");
                var liveEnd = tail.TransformPoint(Vector3.forward * .5f);
                Assert.That(Vector3.Distance(liveEnd, end), Is.LessThan(.001f));
            }
            view.SetApplyProgress(0f, false);
            winding?.Invoke(view, new object[] { arm, Vector3.right, Vector3.up, .05f, 0f, 0f });
            Assert.That(spool.transform.Find("Linen on forearm").GetComponent<Renderer>().enabled, Is.False);
        }

        [Test] public void DrinkingCanLiftAndReseatTheExistingGreatHelmWithoutMovingTheHead()
        {
            var body = _rig.GetComponent<RemoteWeaponPresentation>();
            var helmet = _rig.GetComponentsInChildren<SkinnedMeshRenderer>().Single(skin => skin.name == "GreatHelm");
            var head = _rig.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
            Vector3 headAtRest = head.position;
            var baked = new Mesh();
            try
            {
                Vector3 Lowest()
                {
                    helmet.BakeMesh(baked);
                    return baked.vertices.Select(helmet.transform.TransformPoint).OrderBy(v => v.y).First();
                }
                float rest = Lowest().y;
                var move = typeof(RemoteWeaponPresentation).GetMethod("SetHelmLift", BindingFlags.Instance | BindingFlags.NonPublic);
                move?.Invoke(body, new object[] { 1f });
                Assert.That(helmet.gameObject.activeInHierarchy && helmet.enabled, Is.True);
                Assert.That(Lowest().y - rest, Is.GreaterThan(.105f), "Raise the physical lower rim and mail clear of the lips.");
                Assert.That(Vector3.Distance(head.position, headAtRest), Is.LessThan(.001f));
                move?.Invoke(body, new object[] { 0f });
                Assert.That(Lowest().y, Is.EqualTo(rest).Within(.001f));
            }
            finally { Object.DestroyImmediate(baked); }
        }

        [Test] public void InterruptedBandageReleasesContactBeforeBothHandsReturnToCarry()
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Emberdelve/Data/Item_LinenBandage.asset");
            var existing = _rig.FixtureBag().Slots.FirstOrDefault(slot => slot.Item == item);
            ulong stack = existing.StackId != 0 ? existing.StackId : AddStack(item);
            Hold(stack);
            _rig.Health.SetHealth(_rig.MaxHealth * .4f);
            Assert.That(_rig.FixtureBag().TryUseStack(stack), Is.True);
            var channel = _rig.GetComponent<ConsumableChannel>();
            channel.SpeedRatioOverride = () => 0f;
            var view = _rig.GetComponent<RemoteWeaponPresentation>();
            var avatar = _rig.GetComponent<PlayerAvatar>();
            var rig = _rig.transform.Find("ClassAvatar").GetComponentInChildren<Animator>();
            var right = rig.GetBoneTransform(HumanBodyBones.RightHand);
            var left = rig.GetBoneTransform(HumanBodyBones.LeftHand);
            const float dt = 1f / 30f;
            void Sample()
            {
                Lifecycle(view, "Update");
                Lifecycle(avatar, "PresentBotCombat");
                view.PoseNow(dt);
            }
            for (int i = 0; i < 61; i++) { channel.Tick(dt); Sample(); }
            Assert.That(channel.ChannelProgress, Is.InRange(.50f, .52f));
            var linen = _rig.transform.Cast<Transform>().Single(t => t.GetComponent<BandageVisual>() != null);
            var strip = linen.Find("Linen on forearm");
            Assert.That(strip != null && strip.GetComponent<Renderer>().enabled, Is.True, "Cancel an already wound strip.");
            var points = new Vector3[2, 27];
            points[0,0] = right.position; points[1,0] = left.position;
            _rig.Health.ApplyDamage(new DamageInfo(1f, _rig.transform.position, Vector3.forward,
                _rig.transform.position, 0, EntityKind.Neutral, DamageType.Physical, false, false, 0));
            Assert.That(channel.CancelledDrinks, Is.EqualTo(1));
            Assert.That(_rig.Inventory.HeldStackId, Is.EqualTo(stack));
            int detached = -1;
            for (int i = 1; i < points.GetLength(1); i++)
            {
                Sample();
                points[0,i] = right.position; points[1,i] = left.position;
                if (detached < 0 && !strip.GetComponent<Renderer>().enabled) detached = i;
            }
            Assert.That(detached, Is.GreaterThan(0));
            for (int hand = 0; hand < 2; hand++)
            {
                Vector3 start = points[hand,0];
                Vector3 path = points[hand,points.GetLength(1)-1] - start;
                Assert.That(path.magnitude, Is.GreaterThan(.22f), "The raised hand must actually return to carry.");
                Assert.That(Vector3.Distance(start, points[hand,detached]), Is.LessThan(.035f),
                    "Release the linen while the wrists remain at the last contact.");
                for (int i = 1; i < points.GetLength(1); i++)
                {
                    Vector3 step = points[hand,i] - points[hand,i-1];
                    Assert.That(Vector3.Dot(step, path.normalized), Is.GreaterThan(-.008f),
                        "A returning wrist must not rebound up its path.");
                    Assert.That(step.magnitude, Is.LessThan(path.magnitude * .18f),
                        "Do not spend a fifth of the entire lowering stroke in one 30 Hz frame.");
                }
            }
        }

        [Test] public void TorchRoundTripPreservesSpentMagazineAndLooseReserve()
        {
            Stow(1);
            var weapon = _rig.FixtureEquipment().MainHandInstance(1);
            int reserve = Kit().Reserve;
            Assert.That(Kit().Magazine, Is.GreaterThan(0));
            Assert.That(_authority.TryForfeitRound(_rig.CombatSender, _rig.CombatId), Is.True);
            int magazine = Kit().Magazine;
            ulong torch = TorchStack();
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Hold(torch);
                Assert.That(_rig.ActiveWeapon, Is.SameAs(_torch.grantedWeapon));
                Assert.That(_rig.FixtureEquipment().MainHandInstance(1), Is.SameAs(weapon));
                Stow(1);
                Assert.That(_rig.ActiveWeapon, Is.SameAs(_character.secondaryWeapon));
                Assert.That(Kit().Magazine, Is.EqualTo(magazine));
                Assert.That(Kit().Reserve, Is.EqualTo(reserve));
                Assert.That(_rig.GetComponent<RangedCombat>().Magazine, Is.EqualTo(magazine));
                Assert.That(_rig.GetComponent<RangedCombat>().Reserve, Is.EqualTo(reserve));
            }
        }

        [Test] public void BagAmmoAfterTorchRequiresDrawnRangedWeaponAndPreservesMagazine()
        {
            Stow(1);
            var selected = _rig.ActiveWeapon;
            var pack = _rig.FixtureBag().Catalog.Items.First(i => i != null && i.ammoGrant > 0 && i.MatchesAmmo(selected));
            ulong stack = _rig.FixtureBag().Slots.Any(s => s.Item == pack)
                ? _rig.FixtureBag().Slots.First(s => s.Item == pack).StackId : AddStack(pack);
            var ranged = _rig.GetComponent<RangedCombat>();
            int reserve = Kit().Reserve, magazine = Kit().Magazine;
            Assert.That((long)reserve + pack.ammoGrant, Is.LessThanOrEqualTo((long)ranged.MaxReserve),
                "authored starter reserve leaves room for one whole compatible pack");
            int packs = _rig.FixtureBag().Slots.Where(s => s.Item == pack).Sum(s => s.Count);
            ulong torch = TorchStack(); Hold(torch);
            ulong revision = _rig.Inventory.Revision;
            Assert.That(_rig.FixtureBag().RequestHoldStack(stack, out _), Is.False);
            Assert.That(_rig.FixtureBag().TryUseStack(stack), Is.False, "a torch is not the matching drawn ranged weapon");
            Assert.That(_rig.Inventory.Revision, Is.EqualTo(revision));
            Assert.That(_rig.Inventory.HeldStackId, Is.EqualTo(torch));
            Assert.That(_rig.FixtureBag().Slots.Where(s => s.Item == pack).Sum(s => s.Count), Is.EqualTo(packs));
            Assert.That(Kit().Reserve, Is.EqualTo(reserve));
            Stow(1);
            Assert.That(_rig.ActiveWeapon, Is.SameAs(selected));
            Assert.That(ranged.Weapon, Is.SameAs(selected));
            Assert.That(_rig.FixtureBag().TryUseStack(stack), Is.True);
            Assert.That(_rig.FixtureBag().Slots.Where(s => s.Item == pack).Sum(s => s.Count), Is.EqualTo(packs - 1));
            Assert.That(Kit().Reserve, Is.EqualTo(reserve + pack.ammoGrant));
            Assert.That(Kit().Magazine, Is.EqualTo(magazine));
            Stow(1);
            Assert.That(ranged.Reserve, Is.EqualTo(reserve + pack.ammoGrant));
            Assert.That(ranged.Magazine, Is.EqualTo(magazine));
        }

        [TestCase(false)] [TestCase(true)]
        public void HeldTorchGroundDropCommitsCombatTransitionOnlyAfterPublication(bool failPublication)
        {
            ulong stack = TorchStack();
            Hold(stack);
            var item = _rig.FixtureBag().Slots.Single(s => s.StackId == stack).Instance;
            var melee = _rig.GetComponent<MeleeCombat>();
            Assert.That(melee.TryBeginSwing(), Is.True);
            int swing = melee.LastSwingId, epoch = _rig.WeaponChangeCount;
            ulong revision = _rig.Inventory.Revision;
            string before = LoadoutTransfer.Capture(_rig.FixtureBag(), _rig.FixtureEquipment()).ToJson();
            var underlying = _rig.FixtureEquipment().MainHandInstance(0);
            _ground.FailPublication = failPublication;
            var authority = _rig.FixtureBag().CommandAuthority;
            Assert.That(authority.TryCreateLocalCommand(InventoryCommandKind.Drop, stack, 0, Vector2Int.zero,
                EquipmentSlot.None, item.Uid, System.Guid.Empty, out var command, out var why), Is.True, why);
            var result = authority.Submit(_rig, command);
            Assert.That(result.Accepted, Is.EqualTo(!failPublication), result.Reason);
            Assert.That(_rig.FixtureEquipment().MainHandInstance(0), Is.SameAs(underlying));
            if (failPublication)
            {
                Assert.That(result.Changed, Is.False);
                Assert.That(_ground.Cancelled, Is.True);
                Assert.That(_ground.Item, Is.Null);
                Assert.That(_rig.Inventory.HeldStackId, Is.EqualTo(stack));
                Assert.That(_rig.FixtureBag().Slots.Single(s => s.StackId == stack).Instance, Is.SameAs(item));
                Assert.That(_rig.Inventory.Revision, Is.EqualTo(revision));
                Assert.That(LoadoutTransfer.Capture(_rig.FixtureBag(), _rig.FixtureEquipment()).ToJson(), Is.EqualTo(before));
                Assert.That(_rig.WeaponChangeCount, Is.EqualTo(epoch));
                Assert.That(_rig.ActiveWeapon, Is.SameAs(_torch.grantedWeapon));
                Assert.That(melee.Weapon, Is.SameAs(_torch.grantedWeapon));
                Assert.That(melee.LastSwingId, Is.EqualTo(swing), "failed publication must not reinitialize combat");
            }
            else
            {
                Assert.That(result.Changed, Is.True);
                Assert.That(_ground.Item, Is.SameAs(item));
                Assert.That(_rig.Inventory.HeldStackId, Is.Zero);
                Assert.That(_rig.FixtureBag().Slots.Any(s => s.UidText == item.UidText), Is.False);
                Assert.That(_rig.WeaponChangeCount, Is.GreaterThan(epoch), "drop commits the epoch before returning");
                Assert.That(_rig.ActiveWeapon, Is.SameAs(_character.primaryWeapon));
                Assert.That(melee.Weapon, Is.SameAs(_character.primaryWeapon), "no Update or extra combat intent is needed to restore the hand");
            }
            _now += .01f;
            _authority.StepSwings();
            Assert.That(_authority.TryGetMeleeSwingStatus(swing, out var status), Is.True);
            Assert.That(status.Finished, Is.EqualTo(!failPublication));
            Assert.That(status.EndReason, Is.EqualTo(failPublication ? SwingEndReason.None : SwingEndReason.WeaponChanged));
        }

        [Test] public void ReturningHeldTorchToBagStowsItUntilExplicitlyDrawnAgain()
        {
            ulong torch = TorchStack(); Hold(torch);
            int pocket = _rig.FixtureBag().Hotbar.SlotOf(torch);
            Assert.That(_rig.FixtureBag().TryGetStack(torch, out var utility), Is.True);
            var free = _rig.FixtureBag().FindFreeOrigin(utility.Item.EffectiveFootprint);
            Assert.That(_rig.FixtureBag().TryMove(utility.Index, free, out var reason), Is.True, reason);
            Assert.That(_rig.Inventory.HeldStackId, Is.Zero);
            Assert.That(_rig.FixtureBag().Hotbar.TryAssign(pocket, torch, out reason), Is.True, reason);
            Assert.That(_rig.Inventory.HeldStackId, Is.Zero, "returning to belt must not silently draw it again");
        }
        private sealed class TorchTarget : ICombatEntity, IHitShapeProvider
        {
            public int CombatId { get; } = CombatRegistry.AllocateId();
            public EntityKind Kind => EntityKind.Enemy;
            public int TeamId => CombatTeams.MonsterTeam;
            public Vector3 CombatCenter { get; set; }
            public Collider HeadCollider => null;
            public bool IsDead => false;
            public float CurrentHealth => 100f;
            public float MaxHealth => 100f;
            public readonly System.Collections.Generic.List<DamageInfo> Hits = new System.Collections.Generic.List<DamageInfo>();
            public void CollectHitShapes(System.Collections.Generic.List<HitShape> shapes) =>
                shapes.Add(new HitShape(HitLocation.Body, CombatCenter, CombatCenter + Vector3.down * .3f, .17f));
            public void ApplyDamage(DamageInfo damage) => Hits.Add(damage);
        }

        [Test]
        public void TorchChainRequiresOpenerHitsOncePerStepWithFireAndResets()
        {
            Hold(TorchStack());
            var weapon = _torch.grantedWeapon;
            Assert.That(weapon.ComboLength, Is.EqualTo(2));
            Assert.That(_rig.TryGetAimPose(out var eye, out var yaw, out var pitch), Is.True);
            var target = new TorchTarget { CombatCenter = eye + _rig.AimDirection * .85f - Vector3.up * .16f };
            CombatRegistry.Register(target.CombatId, target);
            try
            {
                var skip = new MeleeSwingIntent(_rig.CombatId, weapon.weaponId, 1, 1, yaw, pitch, CombatRegistry.NextSequence(_rig.CombatId));
                Assert.That(_authority.TryBeginMeleeSwing(_rig.CombatSender, skip, out _, out _), Is.False);
                var melee = _rig.GetComponent<MeleeCombat>();
                for (int step = 0; step < 2; step++)
                {
                    Assert.That(melee.TryBeginSwing(), Is.True);
                    Assert.That(melee.ActivePattern, Is.SameAs(weapon.swingPatterns[step]));
                    Assert.That(_authority.TryGetMeleeSwingStatus(melee.LastSwingId, out var status), Is.True);
                    Assert.That(status.ComboStep, Is.EqualTo(step));
                    _now += Mathf.Max(status.RepeatInterval, status.Timing.Total) + .01f;
                    _authority.StepSwings();
                    Assert.That(target.Hits.Count, Is.EqualTo(step + 1));
                    Assert.That(target.Hits[step].Type, Is.EqualTo(DamageType.Fire));
                    Assert.That(target.Hits[step].Amount, Is.Positive);
                }
                Assert.That(_authority.TryGetExpectedComboStep(_rig.CombatId, out var next), Is.True);
                Assert.That(next, Is.Zero);
            }
            finally { CombatRegistry.Unregister(target.CombatId, target); }
        }

        [Test] public void OrdinaryAuthorityAcceptsTorchSwingAndLocksIdentityUntilAttackEnds()
        {
            ulong first = TorchStack(), second = AddStack(_torch);
            Hold(second); // Both identities are physically eligible; the refusal below proves the attack lock.
            Hold(first);
            var melee = _rig.GetComponent<MeleeCombat>();
            Assert.That(melee.TryBeginSwing(), Is.True, "the real authority accepts the held torch's authored attack");
            Assert.That(melee.ActivePattern, Is.SameAs(_torch.grantedWeapon.swingPatterns[0]));
            Assert.That(_authority.TryGetMeleeSwingStatus(melee.LastSwingId, out var status), Is.True);
            Assert.That(status.Finished, Is.False);
            int epoch = _rig.WeaponChangeCount;
            Assert.That(_rig.FixtureBag().RequestHoldStack(second, out _), Is.False, "public identity changes remain attack-locked");
            Assert.That(_rig.Inventory.RequestWeaponSet(0, out _), Is.False, "stowing must not bypass an accepted swing lock");
            Assert.That(_rig.Inventory.HeldStackId, Is.EqualTo(first));
            Assert.That(_rig.WeaponChangeCount, Is.EqualTo(epoch));
        }
    }
}
