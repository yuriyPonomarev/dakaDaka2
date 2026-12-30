#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;

namespace Emberdelve.Items
{
    /// <summary>
    /// The counted half of the loot contract, for a host that can say how much of an offer it actually
    /// committed. A source container (a chest, a pickup on the ground) has to decrement what it holds by the
    /// units that really landed, and <see cref="ILootHost.CollectLoot"/> cannot express a partial result:
    /// its bool is true only when everything landed, so a false leaves the container guessing.
    ///
    /// A host that only implements <see cref="ILootHost"/> keeps working unchanged; the containers fall back
    /// to measuring the bag that host reports, which is what <see cref="LootCollection"/> does explicitly
    /// rather than reading a false as zero.
    /// </summary>
    public interface ICountedLootHost : ILootHost
    {
        /// <summary>
        /// Commits as much of <paramref name="amount"/> as the host can carry and returns the exact number of
        /// units it took: 0 when it took none, <paramref name="amount"/> when it took all of them, and
        /// something in between when it took part. It never returns a negative number or more than was asked.
        /// </summary>
        int CollectLootCounted(IInteractionActor actor, ItemData item, int amount);
    }

    /// <summary>
    /// The optional instance half of the loot contract (U2B9): a host that can take an item that already
    /// exists - one concrete rolled gear item with its UID, its rarity and its accepted affix records - and
    /// take it as <em>that</em> item.
    ///
    /// It is deliberately separate from <see cref="ILootHost"/> and <see cref="ICountedLootHost"/> rather than
    /// an extra method on them: a host written before instances existed keeps compiling and keeps behaving
    /// exactly as it did, and a container can tell the two apart instead of guessing. A host that does not
    /// implement this interface is a refusal for a rolled drop, never a fallback - handing an already-rolled
    /// item to <see cref="ILootHost.CollectLoot"/> would take only its definition, mint a fresh Common
    /// identity and throw the rolled rarity and affixes away.
    /// </summary>
    public interface IInstanceLootHost : ILootHost
    {
        /// <summary>
        /// Takes this exact instance, or refuses and changes nothing. The instance the host accepts is the same
        /// object it was handed: no mint, no copy, no reroll, no quantity change. The reason says why a refusal
        /// happened (no room, a duplicate identity, a run state that may not receive loot, a host that does not
        /// carry instances at all).
        /// </summary>
        bool TryCollectLootInstance(IInteractionActor actor, ItemInstance instance, out string reason);
    }

    /// <summary>A prepared, inactive representation of an exact dropped instance.</summary>
    public interface IPreparedGroundDrop : IDisposable
    {
        /// <summary>Publishes the staged pickup. Implementations must not notify or re-enter gameplay observers and must not fail after successful preparation.</summary>
        void Publish();
        /// <summary>Removes an unpublished or failed staged pickup. It must clear its UID reference before teardown can throw.</summary>
        void Cancel();
    }

    /// <summary>U5A: prepares an inactive ground representation of the exact instance before source ownership changes.</summary>
    public interface IGroundItemSink
    {
        bool TryPrepareDropped(ItemInstance instance, Vector3 position, out IPreparedGroundDrop prepared, out string reason);
    }

    public interface IGroundStackSink
    {
        bool TryPrepareDroppedStack(ItemData item, int amount, Vector3 position,
            out IPreparedGroundDrop prepared, out string reason);
    }

    /// <summary>Owner-side bridge for a public pickup. The server resolves and validates the item id.</summary>
    public interface IFloorLootInteractionAuthority
    {
        bool RequestFloorLootPickup(ulong pickupId);
    }

    /// <summary>
    /// The one rule a loot source uses to find out how much of what it offered actually arrived, so a
    /// partial collection shrinks the source by exactly that much instead of keeping or discarding the whole
    /// offer.
    /// </summary>
    public static class LootCollection
    {
        /// <summary>
        /// Hands <paramref name="amount"/> units to the host and returns how many the host actually committed.
        ///
        /// Counted host: the host's own number, clamped into the range that was offered.
        ///
        /// Legacy bool-only host: the bool cannot name a count, so the count is read off the bag that host
        /// reports - the units the acting player's bag gained during the call are the units that
        /// were committed, and that is what the source is shrunk by. A bag that shrank or gained more than was
        /// offered is clamped, and a disagreement with the host's own bool is logged instead of being guessed.
        /// When the host reports no bag at all there is nothing to measure, and the only reading left is the
        /// documented bool contract (true = everything landed, false = nothing landed), which is exactly the
        /// pre-count behavior: explicit, and never a silent partial credit.
        /// </summary>
        public static int CollectAccepted(ILootHost host, IInteractionActor actor, ItemData item, int amount)
        {
            if (host == null || item == null) return 0;

            int requested = Mathf.Max(0, amount);
            if (requested <= 0) return 0;

            if (host is ICountedLootHost counted)
                return Mathf.Clamp(counted.CollectLootCounted(actor, item, requested), 0, requested);

            ICarriedLoot bag = actor?.Inventory;
            if (bag == null) return host.CollectLoot(actor, item, requested) ? requested : 0;

            int before = bag.TotalUnits;
            bool tookAll = host.CollectLoot(actor, item, requested);
            int committed = Mathf.Clamp(bag.TotalUnits - before, 0, requested);

            if (tookAll && committed != requested)
            {
                Debug.LogWarning($"[Emberdelve][Loot] host {host.GetType().Name} answered true for {requested} " +
                                 $"{item.displayName} but its bag only gained {committed} units; the source is " +
                                 "shrunk by what the bag actually gained, not by the bool.");
            }

            return committed;
        }

        /// <summary>
        /// Hands one already-rolled instance to the host and says whether the host took it.
        ///
        /// A host that implements <see cref="IInstanceLootHost"/> decides for itself - the run host puts the very
        /// instance into the player's bag through the bag's own instance path, so the accepted item is the same
        /// object with the same UID, rarity and rolls.
        ///
        /// A host that does not is a refusal with a reason, and the source keeps the instance it already had.
        /// There is deliberately no fallback to <see cref="ILootHost.CollectLoot"/>: that path is given an
        /// <see cref="ItemData"/> and would remint a Common identity and discard the rolled metadata, which is
        /// the exact thing this contract exists to prevent.
        /// </summary>
        public static bool TryCollectInstance(ILootHost host, IInteractionActor actor, ItemInstance instance, out string reason)
        {
            if (instance == null)
            {
                reason = "no item instance to hand over";
                return false;
            }

            if (host == null)
            {
                reason = "no loot host: the rolled item has nowhere to go";
                return false;
            }

            if (host is IInstanceLootHost instanceHost)
            {
                if (instanceHost.TryCollectLootInstance(actor, instance, out reason)) return true;

                if (string.IsNullOrEmpty(reason))
                {
                    reason = $"host {host.GetType().Name} refused {instance.Describe()}";
                }
                return false;
            }

            reason = $"host {host.GetType().Name} does not implement IInstanceLootHost: " +
                     $"{instance.Definition.displayName} [{instance.UidText}] {instance.Rarity} is not handed to " +
                     "CollectLoot(ItemData), because that path mints a new Common identity and discards the " +
                     "rolled rarity and affixes";
            return false;
        }
    }

    /// <summary>
    /// A piece of loot lying in the world. Interacting with it asks the run layer to add the item to
    /// the inventory; the pickup only disappears when the whole stack landed, so a full bag is a real risk.
    /// A bag that took part of the stack keeps the remainder on the ground with the units that did not land,
    /// so a partial pickup neither duplicates what was carried nor silently throws the rest away, and nothing
    /// is re-rolled or re-created on the way.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LootPickup : MonoBehaviour, IPreviewPickup, IInteractable, Interaction.ILootOutlineTarget
    {
        private static void DressPickup(GameObject root,ItemData item)
        {
            if(item==null || !item.IsRecoveredAmmo || root.transform.Find("RecoveredShaft")!=null)return;
            if (Emberdelve.Interaction.ItemPresentation.Pickup(item.itemId) != null) return;
            var cube=root.GetComponent<Renderer>();if(cube!=null)cube.enabled=false;
            // Relative to the generic loot proxy dimensions, on server and every client.
            Part(root,"RecoveredShaft",new Vector3(0,0,0),new Vector3(.12f,.12f,.9f),item.worldMaterial);
            Part(root,"RecoveredTip",new Vector3(0,0,.46f),new Vector3(.25f,.14f,.08f),item.worldMaterial);
            Part(root,"RecoveredFletching",new Vector3(0,0,-.32f),new Vector3(.48f,.10f,.16f),item.worldMaterial);
        }
        private static void Part(GameObject root,string name,Vector3 position,Vector3 scale,Material material)
        {
            var part=GameObject.CreatePrimitive(PrimitiveType.Cube);part.name=name;part.layer=root.layer;
            part.transform.SetParent(root.transform,false);part.transform.localPosition=position;part.transform.localScale=scale;
            var collider=part.GetComponent<Collider>();if(collider!=null){collider.enabled=false;UnityEngine.Object.Destroy(collider);}
            if(material!=null)part.GetComponent<Renderer>().sharedMaterial=material;
        }

        [Header("Content")]
        [SerializeField] private ItemData item;
        [SerializeField] private int amount = 1;

        // R4: a pickup of worn gear carries the concrete instance (UID, rarity, rolled affixes) it was dropped as.
        // Not serialized: instances only exist at runtime, and a pickup placed in a scene is a plain definition pickup.
        private ItemInstance _instance;

        [Header("Wiring")]
        [Tooltip("Assigned to the RunDirector by the level builder; left empty the pickup searches its parents.")]
        [SerializeField] private MonoBehaviour lootHost;

        [Header("Presentation")]
        [SerializeField] private float bobAmplitude = 0.09f;
        [SerializeField] private float bobSpeed = 1.6f;
        [SerializeField] private float spinSpeed = 42f;

        private ILootHost _host;
        private bool _taken; // U5A: once an instance has been handed to a bag the pickup is spent, even within the frame Unity still lists it
        private bool _collecting;
        private Vector3 _home;
        private float _phase;
        private ulong _networkLootId;
        // Level authoring also calls Configure: retain its cosmetic child across scene save/load.
        [SerializeField, HideInInspector] private GameObject _authoredVisual;
        [SerializeField, HideInInspector] private ItemData _authoredVisualItem;
        [SerializeField, HideInInspector] private bool _proxyWasEnabled;


        public Transform LootVisual => _authoredVisual != null ? _authoredVisual.transform : transform;
        public ItemData Item => _instance != null ? _instance.Definition : item;
        public int Amount => _instance != null ? 1 : Mathf.Max(1, amount);

        /// <summary>The concrete item this pickup holds, or null for a definition+amount pickup.</summary>
        public ItemInstance Instance => _instance;
        bool IPreviewPickup.HasInstance => _instance != null;
        public ulong NetworkLootId => _networkLootId;
        public bool IsSpent => _taken;
        public Vector3 HomePosition => _home;

        public string PromptText
        {
            get
            {
                ItemData shown = Item;
                if (shown == null) return "Take item";
                if (_instance != null) return $"Take {shown.displayName} ({_instance.Rarity})";
                return amount > 1 ? $"Take {shown.displayName} x{amount}" : $"Take {shown.displayName}";
            }
        }
        public bool RequiresHold => false;
        public float HoldDuration => 0f;

        private void Awake()
        {
            _host = lootHost as ILootHost;
            if (_host == null) _host = GetComponentInParent<ILootHost>();
            _home = transform.position;
            // Visual only, and derived from where the pickup lies rather than from a random source.
            Vector3 p = transform.position;
            ulong bits = RngMix.Combine(unchecked((ulong)(long)Mathf.RoundToInt(p.x * 64f)),
                                        unchecked((ulong)(long)Mathf.RoundToInt(p.z * 64f)));
            _phase = (bits >> 40) / 16777216f * Mathf.PI * 2f;
            RefreshAuthoredVisual();
        }

        public void Configure(ItemData newItem, int newAmount, MonoBehaviour newHost)
        {
            _instance = null;
            item = newItem;
            amount = Mathf.Max(1, newAmount);
            lootHost = newHost;
            _host = newHost as ILootHost;
            RefreshAuthoredVisual();
            DressPickup(gameObject,Item);
        }

        // All creation paths keep their existing interaction proxy. Only the visible item model changes.
        private void RefreshAuthoredVisual()
        {
            ItemData shown = Item;
            bool potion = shown != null && (shown.IsBandage || shown.healAmount > 0);
            var authored = shown != null ? Emberdelve.Interaction.ItemPresentation.Pickup(shown.itemId) : null;
            bool modeled = authored != null;
            if (_authoredVisual != null && (potion || modeled) && _authoredVisualItem == shown) return;
            Renderer proxy = GetComponent<Renderer>();
            if (_authoredVisual != null)
            {
                _authoredVisual.SetActive(false);
                if (Application.isPlaying) Destroy(_authoredVisual); else DestroyImmediate(_authoredVisual);
                _authoredVisual = null;
                _authoredVisualItem = null;
                if (proxy != null) proxy.enabled = _proxyWasEnabled;
            }
            if (!potion && !modeled) return;
            _proxyWasEnabled = proxy != null && proxy.enabled;
            if (modeled)
            {
                // Cancel the proxy's non-uniform scale before rotating the item into its resting pose.
                _authoredVisual = new GameObject("ItemLootVisual");
                _authoredVisual.transform.SetParent(transform, false);
                var model = Instantiate(authored, _authoredVisual.transform, false);
                // Front faces up; full-length cloaks no longer extend below the ground proxy.
                model.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            }
            else _authoredVisual = GameEvents.SpawnUtility(shown, transform);
            if (!_authoredVisual) return;
            _authoredVisualItem = shown;
            foreach (Transform part in _authoredVisual.GetComponentsInChildren<Transform>()) part.gameObject.layer = gameObject.layer;
            if (proxy != null) proxy.enabled = false;
            FitAuthoredVisual();
        }

        private void LateUpdate()
        {
            // Network floor snapshots assign the root proxy scale after ConfigureNetworkReplica.
            FitAuthoredVisual();
        }

        private void FitAuthoredVisual()
        {
            if (_authoredVisual == null) return;
            Vector3 scale = transform.lossyScale;
            _authoredVisual.transform.localScale = new Vector3(
                1f / Mathf.Max(.0001f, Mathf.Abs(scale.x)),
                1f / Mathf.Max(.0001f, Mathf.Abs(scale.y)),
                1f / Mathf.Max(.0001f, Mathf.Abs(scale.z)));
        }

        /// <summary>Server-only registry hook; zero means this is still an offline-only pickup.</summary>
        public void SetNetworkLootId(ulong id) => _networkLootId = id;

        /// <summary>Configures a local client replica. It contains presentation data only; the server keeps the item instance.</summary>
        public void ConfigureNetworkReplica(ItemData newItem, int newAmount, ulong id, MonoBehaviour interactionHost = null)
        {
            Configure(newItem, newAmount, interactionHost);
            _networkLootId = id;
        }

        /// <summary>Server invokes the existing source transaction after it has validated the owner, range and LOS.</summary>
        public bool TryCollectFromNetwork(IInteractionActor actor)
        {
            if (_taken || _collecting || Item == null || _host == null) return false;
            int beforeAmount = amount;
            _collecting = true;
            try
            {
                using (GameEventTransaction.Defer()) CollectCore(actor);
                return _taken || amount < beforeAmount;
            }
            finally { _collecting = false; }
        }

        /// <summary>Repositions authored ground loot when a modular run layout is installed after this view has awakened.</summary>
        public void PlaceAt(Vector3 worldPosition)
        {
            transform.position = worldPosition;
            _home = worldPosition;
        }

        /// <summary>Configures this pickup as one concrete item: taking it hands the very same instance to the bag.</summary>
        public void Configure(ItemInstance instance, MonoBehaviour newHost)
        {
            _instance = instance;
            item = instance != null ? instance.Definition : null;
            amount = 1;
            lootHost = newHost;
            _host = newHost as ILootHost;
            RefreshAuthoredVisual();
            DressPickup(gameObject,Item);
        }

        /// <summary>Clears an unpublished staged UID before its inactive pickup is destroyed.</summary>
        internal void ClearPreparedInstance()
        {
            _instance = null;
            item = null;
            amount = 0;
            _taken = true;
        }

        public bool CanInteract(IInteractionActor actor, out string reason)
        {
            if (_taken || _collecting)
            {
                reason = "Already taken";
                return false;
            }
            if (_networkLootId != 0)
            {
                if (!ValidateNetworkInteraction(actor, Emberdelve.Interaction.InteractionRules.ReachOf(_host), out reason)) return false;
            }
            else if (!Emberdelve.Interaction.InteractionRules.Validate(actor, this,
                Emberdelve.Interaction.InteractionRules.ReachOf(_host), _host, out reason)) return false;

            if (Item == null)
            {
                reason = "Empty container";
                return false;
            }

            if (_host == null && _networkLootId == 0)
            {
                reason = "No inventory available";
                return false;
            }

            reason = null;
            return true;
        }

        /// <summary>Shared, animation-stable reach/LOS contract used by the client replica and server authority.</summary>
        public bool ValidateNetworkInteraction(IInteractionActor actor, float reach, out string reason)
        {
            if (actor == null || !actor.IsAlive)
            { reason = "The dead cannot interact"; return false; }
            Vector3 origin = actor.InteractionOrigin;
            Vector3 point = _home;
            if (!IsFinite(origin) || !IsFinite(point) || float.IsNaN(reach) || float.IsInfinity(reach))
            { reason = "Invalid pickup interaction geometry"; return false; }
            Vector3 offset = point - origin;
            float distance = offset.magnitude;
            if (float.IsNaN(distance) || float.IsInfinity(distance) || distance > Mathf.Max(.5f, reach))
            { reason = "Too far away"; return false; }
            if (distance > .24f)
            {
                int levelMask = LayerMask.GetMask(GameConfig.LevelLayerName);
                if (levelMask != 0 && Physics.Raycast(origin, offset / distance, out _, distance - .12f,
                        levelMask, QueryTriggerInteraction.Ignore))
                { reason = "No line of sight"; return false; }
            }
            reason = null;
            return true;
        }

        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public void OnInteractInstant(IInteractionActor actor)
        {
            if (_taken || _collecting) return;
            if (_networkLootId != 0)
            {
                Component component = actor as Component;
                MonoBehaviour[] behaviours = component != null ? component.GetComponents<MonoBehaviour>() : Array.Empty<MonoBehaviour>();
                for (int i = 0; i < behaviours.Length; i++)
                    if (behaviours[i] is IFloorLootInteractionAuthority authority)
                    { authority.RequestFloorLootPickup(_networkLootId); return; }
                return;
            }
            _collecting = true;
            try
            {
                // Observers run after the source has recorded the accepted quantity.
                using (GameEventTransaction.Defer()) CollectCore(actor);
            }
            finally { _collecting = false; }
        }

        private void CollectCore(IInteractionActor actor)
        {
            // Validate before the busy guard applies to external callers.
            if (!Emberdelve.Interaction.InteractionRules.Validate(actor, this,
                Emberdelve.Interaction.InteractionRules.ReachOf(_host), _host, out string reason) || Item == null || _host == null)
            {
                GameEvents.RaiseToast(actor != null ? actor.PlayerId : GameEvents.NoPlayer, reason ?? "Cannot take item");
                return;
            }

            if (_instance != null)
            {
                if (_taken)
                {
                    GameEvents.RaiseToast(actor.PlayerId, "Already taken");
                    return;
                }

                // One concrete item, offered as itself through the instance path. A refusal (full bag, duplicate
                // identity, run not running) leaves this pickup and its instance exactly as they were.
                if (LootCollection.TryCollectInstance(_host, actor, _instance, out string refusal))
                {
                    _taken = true;
                    Destroy(gameObject);
                    return;
                }

                GameEvents.RaiseToast(actor.PlayerId, "Cannot take item");
                Debug.Log($"[Emberdelve][LootPickup] {name}: kept {_instance.Describe()} on the ground - {refusal}");
                return;
            }

            int requested = Mathf.Max(1, amount);
            int accepted = LootCollection.CollectAccepted(_host, actor, item, requested);

            // Nothing moved: the pickup stays exactly as it was, same amount, same object.
            if (accepted <= 0) return;

            int left = requested - accepted;
            if (left <= 0)
            {
                _taken = true;
                Destroy(gameObject);
                return;
            }

            // Partial: only the units the bag did not commit are still lying here.
            amount = left;
            Debug.Log($"[Emberdelve][LootPickup] {name}: took {accepted} of {requested} {item.displayName}, " +
                      $"{amount} left on the ground");
        }

        public void OnHoldComplete(IInteractionActor actor) => OnInteractInstant(actor);

        private void Update()
        {
            if (Item != null && Item.IsRecoveredAmmo) return;
            _phase += Time.deltaTime * bobSpeed;
            Vector3 bob = _home + Vector3.up * (Mathf.Sin(_phase) * bobAmplitude);
            Vector3 delta = bob - transform.position;
            if (delta.sqrMagnitude > 0.0001f) transform.position = bob;
            transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = item != null ? item.iconColor : Color.yellow;
            Gizmos.DrawWireSphere(transform.position, 0.35f);
        }
    }
}
#endif
