#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using System.Collections.Generic;
using Emberdelve.Core;
using Emberdelve.Data;

namespace Emberdelve.Items
{
    /// <summary>
    /// R4/R5: everything one raid owns for loot and item identity, in one object.
    ///
    /// <b>Seed.</b> <see cref="RaidSeed"/> is a 64-bit value chosen when the raid starts (<see cref="RunContext.ResolveRaidSeed"/>:
    /// an explicit seed, else a high-entropy default). Every loot outcome of the raid is a pure function of that seed
    /// and a stable key, so (raidSeed, key) always yields the same contents and a different raidSeed yields different
    /// contents.
    ///
    /// <b>Derivation</b> (all through <see cref="RngMix.Combine"/>, FNV-1a for text; no generator state involved):
    /// <code>
    /// chestSeed(raid, chestId, salt)  = Combine(Combine(Combine(raid, H("chest")),      H(chestId)), uint(salt))
    /// enemyDropSeed(raid, dropKey)    = Combine(Combine(raid, H("enemy-drop")),          H(dropKey))
    /// uidStreamSeed(raid)             = Combine(raid, H("uid"))
    /// table streams                   = Combine(seed, 1) shape, Combine(seed, 2) affixes   (LootTable)
    /// </code>
    /// The authored per-chest seed on the layout stays what it was, a SALT: it separates two chests that share an id
    /// and lets level design re-roll one chest without touching the raid. The chest id is the chest's GameObject
    /// name, which the spawner derives from variant, cell and layout index, so it is stable per layout.
    ///
    /// <b>Identity.</b> <see cref="Issuer"/> is the one UID source of the raid. Chest rolls, enemy drops, the starting
    /// kit (the player's bag is pointed at this issuer by the run) and ground pickups of dropped instances all use
    /// it, so UIDs are unique within the raid across the bag, equipment and the ground. By default UIDs are
    /// UNIQUE BUT NOT REPRODUCIBLE (random 128-bit, each checked against the issuer's own ledger): contents and
    /// affix rolls are deterministic, identities are not, so replaying a raid seed twice into one profile cannot
    /// create duplicate items. A session built with <c>deterministicUids</c> draws UIDs from the seeded uid stream
    /// instead (tests and replay tooling); two such sessions with the same seed issue the same UIDs.
    ///
    /// A new session is created for every run (the run director builds one in Awake), so a retry after a result
    /// screen gets a fresh issuer and, by default, a fresh seed.
    /// </summary>
    public sealed class RaidSession : ITrainingLoot, IGroundItemSink, IGroundStackSink
    {
        private IRaidSessionHost _host;
        private MonoBehaviour Host => (MonoBehaviour)_host;

        void ITrainingLoot.Bind(IRaidSessionHost host) => _host = host;

        public const string ChestDomain = "chest";
        public const string EnemyDropDomain = "enemy-drop";
        public const string UidDomain = "uid";

        public const ulong ScatterStream = 3UL;

        private RaidSession(ulong raidSeed, string seedSource, ItemIdentityIssuer issuer)
        {
            RaidSeed = raidSeed;
            SeedSource = seedSource;
            Issuer = issuer;
        }

        /// <summary>Starts a raid with this seed. <paramref name="seedSource"/> is only a label for logs.</summary>
        public static RaidSession Begin(ulong raidSeed, string seedSource = "explicit", bool deterministicUids = false)
        {
            ItemIdentityIssuer issuer = deterministicUids
                ? ItemIdentityIssuer.CreateSeeded(new DeterministicRng(UidStreamSeed(raidSeed)))
                : ItemIdentityIssuer.CreateLocalTrusted();

            return new RaidSession(raidSeed, seedSource ?? "explicit", issuer);
        }

        public ulong RaidSeed { get; }
        public string SeedSource { get; }

        /// <summary>The raid's one UID source. Never create another issuer for loot of this raid.</summary>
        public ItemIdentityIssuer Issuer { get; }

        void ITrainingLoot.Attach(Player.ITrainingBag bag)
        {
            if (bag is Inventory inventory) inventory.SetIssuer(Issuer);
        }

        public static ulong UidStreamSeed(ulong raidSeed) =>
            RngMix.Combine(raidSeed, RngMix.HashString(UidDomain));

        public ulong ChestSeed(string chestId, int authoredSalt) => ChestSeed(RaidSeed, chestId, authoredSalt);

        public ulong EnemyDropSeed(string dropKey) => EnemyDropSeed(RaidSeed, dropKey);

        public static ulong ChestSeed(ulong raidSeed, string chestId, int authoredSalt)
        {
            ulong h = RngMix.Combine(raidSeed, RngMix.HashString(ChestDomain));
            h = RngMix.Combine(h, RngMix.HashString(chestId));
            return RngMix.Combine(h, unchecked((uint)authoredSalt));
        }

        public static ulong EnemyDropSeed(ulong raidSeed, string dropKey)
        {
            ulong h = RngMix.Combine(raidSeed, RngMix.HashString(EnemyDropDomain));
            return RngMix.Combine(h, RngMix.HashString(dropKey));
        }

        /// <summary>
        /// Rolls one chest's contents: (raid seed, chest id, authored salt) fully determine items, amounts and
        /// affixes; the UIDs come from the raid issuer.
        /// </summary>
        public bool TryRollChest(LootTable table, string chestId, int authoredSalt, ItemCatalog catalog,
            List<LootDrop> output, out string reason)
        {
            if (table == null)
            {
                reason = "no loot table";
                return false;
            }

            return table.TryRollSeeded(ChestSeed(chestId, authoredSalt), output, catalog, Issuer, out reason);
        }

        /// <summary>
        /// Rolls the drops of one enemy that died: the enemy's drop table seeded by (raid seed, drop key). An enemy
        /// without a drop table drops nothing (and reports no error).
        /// </summary>
        public bool TryRollEnemyDrops(EnemyData enemy, string dropKey, ItemCatalog catalog,
            List<LootDrop> output, out string reason)
        {
            if (output == null)
            {
                reason = "no output list";
                return false;
            }

            output.Clear();
            reason = null;

            if (enemy == null || enemy.dropTable == null) return true;

            return enemy.dropTable.TryRollSeeded(EnemyDropSeed(dropKey), output, catalog, Issuer, out reason);
        }

        /// <summary>The deterministic stream a dropped item's scatter position is drawn from (gameplay position, not identity).</summary>
        public DeterministicRng ScatterRng(string dropKey) =>
            new DeterministicRng(EnemyDropSeed(dropKey)).Fork(ScatterStream);

        public override string ToString() =>
            $"raid seed 0x{RaidSeed:X16} ({SeedSource}), uids {(Issuer.IsSeeded ? "seeded" : "random")}, issued {Issuer.MintedCount}";

        /// <summary>U5A: the ground half of a drop. The server lays the dropped instance in the world as a pickup holding that very instance.</summary>
        public bool TryPrepareDropped(ItemInstance instance, Vector3 position, out IPreparedGroundDrop prepared, out string reason)
        {
            prepared = null;
            if (instance == null || instance.Definition == null)
            {
                reason = "no item to lay on the ground";
                return false;
            }

            if (_host.State != RunState.Running)
            {
                reason = "the run is not running: nothing can be dropped";
                return false;
            }

            PreparedGroundDrop staged = null;
            try
            {
                LootPickup pickup = BuildPickupBody(instance.Definition, position, false);
                if (pickup == null)
                {
                    reason = "the ground refused the item";
                    return false;
                }

                staged = new PreparedGroundDrop(pickup, _host);
                pickup.Configure(instance, Host);
                prepared = staged;
                reason = null;
                return true;
            }
            catch
            {
                staged?.Cancel();
                throw;
            }
        }

        public bool TryPrepareDroppedStack(ItemData item, int amount, Vector3 position, out IPreparedGroundDrop prepared, out string reason)
        {
            prepared = null;
            if (_host.State != RunState.Running || item == null || item.IsEquippable || amount <= 0 ||
                amount > item.EffectiveMaxStack || _host.Config == null || _host.Config.itemCatalog == null || !_host.Config.itemCatalog.Contains(item))
            { reason = "the run cannot stage this item stack"; return false; }
            PreparedGroundDrop staged = null;
            try
            {
                LootPickup pickup = BuildPickupBody(item, position, false);
                if (pickup == null) { reason = "the ground refused the stack"; return false; }
                staged = new PreparedGroundDrop(pickup, _host);
                pickup.Configure(item, amount, Host);
                prepared = staged;
                reason = null;
                return true;
            }
            catch { staged?.Cancel(); throw; }
        }

        private sealed class PreparedGroundDrop : IPreparedGroundDrop
        {
            private LootPickup _pickup;
            private bool _published;

            private readonly IRaidSessionHost _owner;
            internal PreparedGroundDrop(LootPickup pickup, IRaidSessionHost owner) { _pickup = pickup; _owner = owner; }

            public void Publish()
            {
                if (_pickup == null || _published) throw new InvalidOperationException("prepared ground drop is no longer publishable");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (_owner.FailNextGroundDropPublicationForProof)
                {
                    _owner.FailNextGroundDropPublicationForProof = false;
                    throw new InvalidOperationException("injected ground publication failure");
                }
#endif
                _published = true;
                _pickup.gameObject.SetActive(true);
            }

            public void Cancel()
            {
                LootPickup pickup = _pickup;
                _pickup = null;
                if (pickup == null) return;
                GameObject root = pickup.gameObject;
                pickup.ClearPreparedInstance();
                try { root.SetActive(false); }
                finally { UnityEngine.Object.Destroy(root); }
            }

            public void Dispose()
            {
                if (!_published) Cancel();
                _pickup = null;
            }
        }

        /// <summary>
        /// R4: rolls the dying enemy's drop table with (raid seed, drop key) and the raid's issuer, then lays the result
        /// on the ground. Carried goods become definition pickups; gear becomes pickups that hold the concrete instance
        /// (UID, rarity, rolled affixes), so taking one gives the bag exactly that item. A table that cannot be produced
        /// drops nothing and logs why.
        /// </summary>
        public void DropEnemyLoot(EnemyData enemy, string dropKey, Vector3 position)
        {
            if (enemy == null || enemy.dropTable == null) return;

            ItemCatalog catalog = _host.Config != null ? _host.Config.itemCatalog : null;
            System.Collections.Generic.List<LootDrop> drops = new System.Collections.Generic.List<LootDrop>();

            if (!TryRollEnemyDrops(enemy, dropKey, catalog, drops, out string reason))
            {
                Debug.LogError($"[Emberdelve][EnemyDrop] {enemy.name} '{dropKey}': drop table refused, nothing dropped - {reason}", Host);
                return;
            }

            DeterministicRng scatter = ScatterRng(dropKey);
            for (int i = 0; i < drops.Count; i++)
            {
                // Position only: a deterministic point in a 0.7 m disc, drawn from the drop's own stream.
                double angle = scatter.NextDouble() * 6.283185307179586;
                double radius = 0.7 * System.Math.Sqrt(scatter.NextDouble());
                Vector3 at = position + new Vector3((float)(System.Math.Cos(angle) * radius), 0.35f, (float)(System.Math.Sin(angle) * radius));

                LootDrop drop = drops[i];
                if (drop.IsRolled) SpawnLootInstance(drop.Instance, at);
                else SpawnLoot(drop.Item, Mathf.Max(1, drop.Amount), at);
            }
        }

        /// <summary>Lays one concrete item on the ground. The pickup holds this very instance until it is taken.</summary>
        public LootPickup SpawnLootInstance(ItemInstance instance, Vector3 worldPosition)
        {
            if (instance == null) return null;

            LootPickup pickup = BuildPickupBody(instance.Definition, worldPosition);
            if (pickup != null) pickup.Configure(instance, Host);
            return pickup;
        }

        public void SpawnLoot(ItemData item, int amount, Vector3 worldPosition)
        {
            if (item == null) return;

            LootPickup pickup = BuildPickupBody(item, worldPosition);
            if (pickup != null) pickup.Configure(item, Mathf.Max(1, amount), Host);
        }

        private LootPickup BuildPickupBody(ItemData item, Vector3 worldPosition, bool activate = true)
        {
            GameObject root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            // Primitive creation itself has no gameplay scripts. Deactivate before adding LootPickup so its Awake
            // runs only after the source has committed and the prepared item becomes visible.
            if (!activate) root.SetActive(false);
            root.name = $"Loot_{item.displayName}";
            root.transform.position = worldPosition;
            _host.ParentDrop(root, worldPosition);
            root.transform.localScale = new Vector3(
                Mathf.Max(0.12f, item.worldSize.x),
                Mathf.Max(0.12f, item.worldSize.y),
                Mathf.Max(0.12f, item.worldSize.z));

            int lootLayer = LayerMask.NameToLayer(GameConfig.LootLayerName);
            if (lootLayer >= 0) root.layer = lootLayer;

            BoxCollider box = root.GetComponent<BoxCollider>();
            if (box != null) box.size = new Vector3(1.9f, 1.9f, 1.9f);

            Renderer renderer = root.GetComponent<Renderer>();
            if (renderer != null && item.worldMaterial != null) renderer.material = item.worldMaterial;

            LootPickup pickup = root.AddComponent<LootPickup>();
            return pickup;
        }
    }
}
#endif
