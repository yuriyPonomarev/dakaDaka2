#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Flow;
using Emberdelve.Interaction;
using Emberdelve.Items;
using Emberdelve.Level;
using Emberdelve.Net.Rules;
using Emberdelve.Player;
using Emberdelve.Rules;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace Emberdelve.Net
{
    /// <summary>A bounded, local packaged raid review through the ordinary client action maps.</summary>
    [DefaultExecutionOrder(1000)]
    internal sealed class PackagedRaidReview : MonoBehaviour
    {
        private const string ClientFlag = "-ember-packaged-raid-review", ServerFlag = "-ember-packaged-raid-observer";
        private const string LandingProbeFlag = "-ember-packaged-landing-probe";
        private const string LandingRefusal = NetTuning.LogPrefix + "[server] Royale population: Destination landing position is unavailable";
        private static readonly FieldInfo PopulationFloors = typeof(RoyaleFloorCoordinator)
            .GetField("_floors", BindingFlags.Instance | BindingFlags.NonPublic);
        private const string SlotA = "packaged-review-a", SlotB = "packaged-review-b";
        private const float JoinBudget = 85f, InitialLootBudget = 55f, RaidBudget = 210f, ResultHold = 10f;
        private static readonly string[] Mirrors =
        {
            @"C:\Users\yrapa\OneDrive\Desktop\Unity_DakaDaka\DakaDaka_ci",
            @"D:\DakaDaka_mirrors\ci2", @"D:\DakaDaka_mirrors\ci3", @"D:\DakaDaka_mirrors\review"
        };
        // These are read-only snapshots of private registries. No listener or RPC is added by this helper.
        private static readonly FieldInfo ServerContainers = typeof(NetInventoryServer)
            .GetField("_corpseContainers", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo EnemyEntries = typeof(NetEnemyViews)
            .GetField("Entries", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly Type EnemyEntry = EnemyEntries?.FieldType.GetGenericArguments()[1];
        private static readonly FieldInfo EnemyHealth = EnemyEntry?.GetField("Health");
        private static readonly FieldInfo EnemyHasVitals = EnemyEntry?.GetField("HasVitals");

        [InputControlLayout(canRunInBackground = true)]
        public sealed class ReviewPad : Gamepad { }

        private sealed class LootTarget
        {
            public MonoBehaviour View;
            public Vector3 Position;
            public Guid Uid;
            public string Label;
        }

        private string _role, _landingProbePath;
        private bool _landingFailureRecorded;
        private float _armedAt, _joinedAt, _startAt, _nextLootScan, _nextInteract, _interactUntil, _targetSince;
        private float _nextAttack, _attackUntil, _attackAt, _healthBeforeSwing, _nextServerSample;
        private float _resultAt, _resultVisibleAt, _retryAt, _observerDeathAt, _nextRoute, _stalledSince, _enemyCacheAt;
        private int _playerId, _otherId, _resultPlayerId, _attackTarget, _hitCountBeforeSwing, _enemyId, _waypoint;
        private int _loggedAttackTarget;
        private ulong _originalObject;
        private uint _takeSequence;
        private bool _ready, _finished, _moved, _clientHit, _observerSawPeer, _observerMovedPeer, _observerOutcome, _observerAliveAtOutcome, _peerInView;
        private bool _serverHit, _serverOutcome, _serverHostileDeath, _serverDeathCustody, _serverJoined, _serverObserverUnavailable;
        private RunState _outcome;
        private Vector3 _startPosition, _otherFirstPosition, _routeGoal, _progressPosition, _enemyPosition;
        private Guid _uid, _pendingUid, _serverUid;
        private NetPlayerRig _owner, _nearbyAdventurer, _attackAdventurer;
        private NetInputSender _move;
        private Interactor _interactor;
        private NetInventoryClient _inventory;
        private ReviewPad _pad;
        private NavGridPathfinder _nav;
        private LootTarget _loot;
        private CorpseContainerDocument _container;
        private float _containerReceivedAt;
        private LocalCombatAuthority _authority;
        private readonly List<Vector3> _route = new List<Vector3>(), _candidateRoute = new List<Vector3>();
        private readonly HashSet<int> _attemptedLoot = new HashSet<int>();
        private readonly HashSet<string> _offeredUids = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _previousLocations = new Dictionary<string, string>(StringComparer.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Arm()
        {
            string[] args = Environment.GetCommandLineArgs();
            bool client = Array.IndexOf(args, ClientFlag) >= 0;
            bool server = Array.IndexOf(args, ServerFlag) >= 0;
            if (!client && !server) return;

            string role = server ? "server" : Arg(args, ClientFlag);
            string join = Arg(args, "-ember-lobby-autojoin");
            bool incompatible = args.Any(arg => arg.StartsWith("-ember-net-", StringComparison.Ordinal) &&
                (arg.Contains("proof") || arg.Contains("dev-shove") || arg.Contains("script") || arg.Contains("fixture") || arg.Contains("no-enemies"))) ||
                args.Any(arg => arg.StartsWith("-ember-royale-", StringComparison.Ordinal) && arg != "-ember-royale-mode");
            if (client == server || incompatible ||
                (server && (!string.Equals(Arg(args, "-ember-net"), "server", StringComparison.OrdinalIgnoreCase) || join != null)) ||
                (client && (role != "a" && role != "b" || Application.isBatchMode || Arg(args, "-ember-net") != null ||
                            !IsLoopbackJoin(join) || Arg(args, "-ember-slot") != (role == "a" ? SlotA : SlotB))) ||
                (Arg(args, "-ember-listen") is string listen && listen != "loopback") ||
                (Arg(args, "-ember-address") is string address && address != "127.0.0.1"))
            {
                Debug.LogWarning("[PackagedRaidReview] incomplete stage=configuration reason=expected fixed local server or ordinary lobby client a/b with matching slot");
                return;
            }
            try
            {
                string profile = ClaimFreshProfile(Arg(args, "--ember-profile-dir"), role);
                var review = new GameObject("PackagedRaidReview").AddComponent<PackagedRaidReview>();
                DontDestroyOnLoad(review.gameObject);
                review._role = role;
                if (client && Array.IndexOf(args, "-ember-packaged-frames") >= 0)
                    review.gameObject.AddComponent<PackagedRaidFrames>().Begin(profile);
                review._armedAt = Time.unscaledTime;
                GameEvents.RunEnded += review.OnRunEnded;
                if (server && Array.IndexOf(args, LandingProbeFlag) >= 0)
                {
                    review._landingProbePath = Path.Combine(profile, "initial-landing-refusal.txt");
                    Application.logMessageReceived += review.OnLandingRefusal;
                }
                review.Log("armed profile=" + profile);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[PackagedRaidReview] incomplete stage=profile reason=" + error.Message);
            }
        }

        private static string Arg(string[] args, string name)
        {
            int index = Array.LastIndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        private static bool IsLoopbackJoin(string value) => value != null && value.StartsWith("127.0.0.1:", StringComparison.Ordinal) &&
            ushort.TryParse(value.Substring(10), NumberStyles.None, CultureInfo.InvariantCulture, out ushort port) && port > 0;

        private static string ClaimFreshProfile(string profile, string role)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor && Application.platform != RuntimePlatform.WindowsPlayer)
                throw new IOException("the packaged review is scoped to the Windows mirrors");
            if (string.IsNullOrEmpty(profile) || !Path.IsPathRooted(profile) || profile.Length < 4 || profile[1] != ':' ||
                (profile[2] != '\\' && profile[2] != '/'))
                throw new IOException("an absolute --ember-profile-dir is required");
            string full = Path.GetFullPath(profile).TrimEnd('\\', '/');
            string run = Path.GetDirectoryName(full);
            string acceptance = run != null ? Path.GetDirectoryName(run) : null;
            if (!Mirrors.Any(mirror => string.Equals(acceptance, Path.Combine(mirror, "Logs", "acceptance"), StringComparison.OrdinalIgnoreCase)) ||
                Path.GetFileName(full) != "profile-" + role || !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(run), @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,80}\z"))
                throw new IOException("profile must be an authorized mirror/Logs/acceptance/<run>/profile-" + role);
            for (string part = full; !string.IsNullOrEmpty(part); part = Path.GetDirectoryName(part))
                if (Directory.Exists(part) && (File.GetAttributes(part) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("profile path contains a reparse point");
            Directory.CreateDirectory(full);
            if (Directory.EnumerateFileSystemEntries(full).Any()) throw new IOException("profile is not fresh");
            using (var claim = new FileStream(Path.Combine(full, ".packaged-raid-review"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(claim)) writer.WriteLine(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            return full;
        }

        private void Update()
        {
            if (_finished) return;
            float now = Time.unscaledTime;
            NetLaunchArgs launch = NetBootstrap.LaunchArgs;
            if (launch != null && (launch.ListenAny || launch.Address != "127.0.0.1" || launch.ScriptSpec != null))
            { Finish("network scope mismatch"); return; }
            if (_role == "server") { UpdateServer(now); return; }
            if (_retryAt > 0f) { ObserveRetry(now); return; }
            if (!_ready && !TryAttachClient(now))
            {
                if (now - _armedAt > JoinBudget) Finish("lobby join or second player did not become ready");
                return;
            }
            if (_resultAt > 0f && _role == "a") { ShowAndRetry(now); return; }
            if (now - _joinedAt > RaidBudget) { Finish("raid deadline"); return; }
            if (_owner == null || !_owner.IsSpawned) { Finish("owned rig disconnected"); return; }
            NetPlayerRig other = ObserveOther(now);
            if (!_moved && FlatDistance(_owner.transform.position, _startPosition) > 1f)
            {
                _moved = true;
                Log("confirmed stage=client-movement from=" + _startPosition + " to=" + _owner.transform.position);
            }
            if (now < _startAt || _owner.Rig.IsDead || !_owner.Rig.IsInPlay) { Pad(Vector2.zero, Vector2.zero); return; }
            if (_role == "b") { FollowAsObserver(other, now); return; }
            if (!_owner.Rig.Input.GameplayInputEnabled && !_inventory.IsOpen) { Pad(Vector2.zero, Vector2.zero); return; }
            UpdateActor(now);
        }

        private bool TryAttachClient(float now)
        {
            if (NetLobbyBridge.Phase != NetLobbyPhase.Connected || !NetRole.IsClientOnly || DungeonModulePlanSession.Current == null) return false;
            _owner = OwnedRig();
            if (_owner == null || _owner.Rig?.Input == null || _owner.Vitals.Value.MaxHealth <= 0f) return false;
            _inventory = _owner.GetComponent<NetInventoryClient>();
            _move = _owner.GetComponent<NetInputSender>();
            _interactor = _owner.GetComponent<Interactor>();
            if (_inventory == null || !_inventory.IsOwnerReady || _move == null || _interactor == null || OtherRig(_owner) == null) return false;
            var assembler = FindFirstObjectByType<DungeonModuleSceneAssembler>();
            NavGridData grid = assembler != null ? assembler.RuntimeNavGrid : null;
            if (grid == null) return false;
            _nav = new NavGridPathfinder(grid);
            _inventory.CorpseContainerReceived += OnContainer;
            _inventory.CorpseTransferResultReceived += OnTakeResult;
            InputSystem.RegisterLayout<ReviewPad>();
            _pad = InputSystem.AddDevice<ReviewPad>();
            _playerId = _owner.ServerPlayerId.Value;
            _originalObject = _owner.NetworkObjectId;
            _startPosition = _progressPosition = _owner.transform.position;
            _joinedAt = now;
            _startAt = now + 12f;
            _ready = true;
            Log("confirmed stage=lobby-join id=" + _playerId + " netObject=" + _originalObject + " class=" + _owner.ClassIdText + " warmup=12");
            return true;
        }

        private static NetPlayerRig OwnedRig() => NetPlayerRig.Spawned.FirstOrDefault(rig => rig != null && rig.IsSpawned && rig.IsOwner && rig.NetworkObject.IsPlayerObject);
        private static NetPlayerRig OtherRig(NetPlayerRig owner) => NetPlayerRig.Spawned.FirstOrDefault(rig =>
            rig != null && rig != owner && rig.IsSpawned && rig.NetworkObject.IsPlayerObject && rig.ServerPlayerId.Value > 0);

        private NetPlayerRig ObserveOther(float now)
        {
            NetPlayerRig other = OtherRig(_owner);
            if (other == null) return null;
            int id = other.ServerPlayerId.Value;
            if (!_observerSawPeer)
            {
                _observerSawPeer = true;
                _otherId = id;
                _otherFirstPosition = other.transform.position;
                Log("confirmed stage=peer-replicated id=" + id + " pos=" + other.transform.position);
            }
            if (!_observerMovedPeer && id == _otherId && FlatDistance(other.transform.position, _otherFirstPosition) > 1f)
            {
                _observerMovedPeer = true;
                Log("confirmed stage=peer-motion id=" + id + " pos=" + other.transform.position);
            }
            bool visible = _role == "b" && PeerVisible(other);
            if (visible && !_peerInView && id == _otherId)
            {
                _peerInView = true;
                Log("confirmed stage=peer-in-camera id=" + id + " pos=" + other.transform.position);
            }
            CombatVitalsWire vitals = other.Vitals.Value;
            if (!_observerOutcome && id == _otherId && (vitals.Dead || vitals.Extracted))
            {
                _observerOutcome = true;
                _observerDeathAt = now;
                CombatVitalsWire own = _owner.Vitals.Value;
                _observerAliveAtOutcome = own.MaxHealth > 0f && !own.Dead && !own.Extracted;
                Log("confirmed stage=peer-outcome id=" + id + " dead=" + vitals.Dead + " extracted=" + vitals.Extracted +
                    " ownAlive=" + _observerAliveAtOutcome + " inCamera=" + visible + " distance=" + FlatDistance(_owner.transform.position, other.transform.position).ToString("F1", CultureInfo.InvariantCulture));
            }
            if (_role == "b" && _observerOutcome && (id != _otherId || now - _observerDeathAt > 16f))
                Finish(id != _otherId ? "observed replacement player id=" + id : "peer outcome captured");
            return other;
        }

        private bool PeerVisible(NetPlayerRig other)
        {
            Camera camera = Camera.main;
            if (camera == null) return false;
            Vector3 center = other.transform.position + Vector3.up * 1.12f;
            Vector3 viewport = camera.WorldToViewportPoint(center);
            int mask = LayerMask.GetMask(GameConfig.LevelLayerName, GameConfig.InteractLayerName);
            return viewport.z > 0f && viewport.x > .05f && viewport.x < .95f && viewport.y > .05f && viewport.y < .95f &&
                !Physics.Linecast(camera.transform.position, center, mask, QueryTriggerInteraction.Ignore);
        }

        private void FollowAsObserver(NetPlayerRig other, float now)
        {
            if (_finished) return;
            if (other == null || _observerOutcome) { Pad(Vector2.zero, Vector2.zero); return; }
            Vector3 position = other.transform.position;
            if (WalkToward(position, position + Vector3.up * 1.15f, 4.5f, now)) Pad(Vector2.zero, LookAt(position + Vector3.up * 1.15f));
        }

        private void UpdateActor(float now)
        {
            PlayerRig rig = _owner.Rig;
            if (_pendingUid != Guid.Empty && HasUid(rig, _pendingUid))
            {
                _uid = _pendingUid;
                _pendingUid = Guid.Empty;
                Log("confirmed stage=client-exact-uid uid=" + _uid.ToString("N") + " bagRevision=" + rig.Inventory.Revision);
                CloseContainer();
                DropTarget();
            }
            if (!_clientHit && _attackTarget != 0 && now - _attackAt < 2.4f &&
                TryReadCombatTarget(_attackTarget, _attackAdventurer, out float hp, out int hits) &&
                hits > _hitCountBeforeSwing && hp < _healthBeforeSwing)
            {
                _clientHit = true;
                Log("observed stage=target-vitals-after-owner-attack target=" + _attackTarget +
                    " kind=" + (_attackAdventurer != null ? "adventurer" : "enemy") + " before=" + _healthBeforeSwing + " after=" + hp +
                    " authorityAttribution=see-server-observer");
            }
            if (_inventory.IsOpen)
            {
                Pad(Vector2.zero, Vector2.zero);
                if (_loot != null) ReadContainer(now);
                return;
            }
            if (now >= _enemyCacheAt)
            {
                _enemyCacheAt = now + .25f;
                _nearbyAdventurer = FindNearbyAdventurer(rig);
                if (_nearbyAdventurer != null)
                {
                    _enemyId = _nearbyAdventurer.ServerPlayerId.Value;
                    _enemyPosition = _nearbyAdventurer.transform.position;
                }
                else NetEnemyViews.TryGetNearestAliveProxy(rig.transform.position, out _enemyId, out _enemyPosition);
            }
            bool canFight = _enemyId != 0 && Mathf.Abs(rig.transform.position.y - _enemyPosition.y) < 3f;
            bool nearbyThreat = canFight && FlatDistance(rig.transform.position, _enemyPosition) < 3.2f &&
                ClearAlong(rig.transform.position, _enemyPosition);
            bool searchLoot = _uid == Guid.Empty && (now < _startAt + InitialLootBudget || _clientHit || !canFight);
            if (searchLoot && !nearbyThreat && WalkToLoot(now)) return;
            if (_uid != Guid.Empty && _clientHit && canFight)
            {
                if (WalkToward(_enemyPosition, _enemyPosition + Vector3.up, 1.5f, now)) Pad(Vector2.zero, LookAt(_enemyPosition + Vector3.up));
                return; // Give the active enemy AI a chance to end the run through combat.
            }
            if (canFight)
            {
                Vector3 aim = _enemyPosition + Vector3.up * 1.05f;
                bool near = WalkToward(_enemyPosition, aim, 1.45f, now);
                if (near && Facing(aim, 9f) && now >= _nextAttack)
                {
                    _nextAttack = now + 1.65f;
                    _attackUntil = now + .22f;
                    if (_loggedAttackTarget != _enemyId)
                    {
                        _loggedAttackTarget = _enemyId;
                        Log("intent stage=primary-attack target=" + _enemyId + " kind=" + (_nearbyAdventurer != null ? "adventurer" : "enemy"));
                    }
                    if (TryReadCombatTarget(_enemyId, _nearbyAdventurer, out _healthBeforeSwing, out _hitCountBeforeSwing))
                    {
                        _attackTarget = _enemyId;
                        _attackAdventurer = _nearbyAdventurer;
                        _attackAt = now;
                    }
                }
                if (near) Pad(Vector2.zero, LookAt(aim), attack: now < _attackUntil);
                return;
            }
            if (searchLoot && WalkToLoot(now)) return;
            Pad(Vector2.zero, Vector2.zero);
        }

        private bool WalkToLoot(float now)
        {
            if (_loot != null && (_loot.View == null || now - _targetSince > 20f)) RejectTarget("expired or removed");
            if (_loot == null && now >= _nextLootScan)
            {
                _nextLootScan = now + .8f;
                _loot = FindLoot();
                if (_loot != null)
                {
                    _targetSince = now;
                    _nextRoute = 0f;
                    _route.Clear();
                    Log("route stage=loot target=" + _loot.Label + " pos=" + _loot.Position + " uid=" + _loot.Uid.ToString("N"));
                }
            }
            if (_loot == null) return false;
            Vector3 aim = _loot.Position;
            bool targeted = ReferenceEquals(_interactor.CurrentTarget, _loot.View);
            bool near = WalkToward(aim, aim, targeted ? 1.35f : .85f, now, requireClear: false);
            if (near && targeted && _loot.View is IInteractable target && Facing(aim, 12f) && target.CanInteract(_owner.Rig, out _) && now >= _nextInteract)
            {
                _nextInteract = now + (target.RequiresHold ? Mathf.Max(1f, target.HoldDuration + 1.25f) : .65f);
                float hold = target is IActorHoldDuration actorHold ? actorHold.ResolveHoldDuration(_owner.Rig) : target.HoldDuration;
                _interactUntil = now + (target.RequiresHold ? Mathf.Clamp(hold + .55f, .35f, 9f) : .13f);
                if (_loot.Uid != Guid.Empty) _pendingUid = _loot.Uid;
                Log("intent stage=interact target=" + _loot.Label + " hold=" + target.RequiresHold);
            }
            if (near) Pad(Vector2.zero, LookAt(aim), interact: targeted && now < _interactUntil);
            return true;
        }

        private LootTarget FindLoot()
        {
            var candidates = new List<LootTarget>();
            foreach (LootPickup item in FindObjectsByType<LootPickup>(FindObjectsSortMode.None))
                if (item.NetworkLootId != 0 && !item.IsSpent && _inventory.TryGetFloorLootProofItem(item.NetworkLootId, out ItemSnapshot snapshot) &&
                    Guid.TryParseExact(snapshot.uid, "N", out Guid uid))
                    candidates.Add(new LootTarget { View = item, Uid = uid, Position = item.HomePosition, Label = "floor:" + item.NetworkLootId });
            foreach (ChestInteractable chest in FindObjectsByType<ChestInteractable>(FindObjectsSortMode.None))
                if (_inventory.HasChestState(chest.ChestId) && (!chest.IsRolled || chest.RemainingUnits > 0))
                    candidates.Add(new LootTarget { View = chest, Position = InteractPoint(chest), Label = "chest:" + chest.ChestId });
            foreach (CorpseWorldInteractable corpse in FindObjectsByType<CorpseWorldInteractable>(FindObjectsSortMode.None))
                if (corpse.CorpseId != 0)
                    candidates.Add(new LootTarget { View = corpse, Position = InteractPoint(corpse), Label = "container:" + corpse.CorpseId });
            Vector3 origin = _owner.transform.position;
            LootTarget best = null;
            float bestLength = float.PositiveInfinity;
            foreach (LootTarget candidate in candidates.Where(item => !_attemptedLoot.Contains(item.View.GetInstanceID()) &&
                     Mathf.Abs(origin.y - item.Position.y) < 3f).OrderBy(item => FlatDistance(origin, item.Position)).Take(12))
            {
                if (FlatDistance(origin, candidate.Position) >= bestLength) continue;
                if (!_nav.TryFindPath(origin, candidate.Position, _candidateRoute) || _candidateRoute.Count == 0 ||
                    FlatDistance(_candidateRoute[_candidateRoute.Count - 1], candidate.Position) > 2f) continue;
                float length = FlatDistance(origin, _candidateRoute[0]);
                for (int i = 1; i < _candidateRoute.Count; i++) length += FlatDistance(_candidateRoute[i - 1], _candidateRoute[i]);
                length += FlatDistance(_candidateRoute[_candidateRoute.Count - 1], candidate.Position);
                if (length < bestLength) { best = candidate; bestLength = length; }
            }
            return best;
        }

        private static Vector3 InteractPoint(MonoBehaviour view)
        {
            Collider collider = view.GetComponentInChildren<Collider>();
            return collider != null ? collider.bounds.center : view.transform.position;
        }

        private void OnContainer(CorpseContainerDocument document)
        {
            if (document == null) return;
            _container = document;
            _containerReceivedAt = Time.unscaledTime;
        }

        private void ReadContainer(float now)
        {
            if (now - _targetSince > 24f) { RejectTarget("container interaction deadline"); return; }
            var presenter = _owner.GetComponent<CorpseLootWorldPresenter>();
            if (presenter == null || !presenter.IsContainerUiOpen || _container == null || !presenter.IsContainerUiOpenFor(_container.corpseId)) return;
            var entry = _container.entries?.Where(item => item?.item != null && Guid.TryParseExact(item.item.uid, "N", out _))
                .OrderBy(item => item.revealIn).FirstOrDefault();
            if (entry == null) { RejectTarget("server container has no instance-backed gear"); return; }
            if (_takeSequence != 0 || now < _containerReceivedAt + entry.revealIn + .25f) return;
            if (_inventory.RequestCorpseTransfer(_container.corpseId, entry.entryId, 1, _container.revision,
                    _owner.Rig.Inventory.Revision, null, out _takeSequence))
            {
                _pendingUid = Guid.ParseExact(entry.item.uid, "N");
                Log("intent stage=container-take container=" + _container.corpseId + " entry=" + entry.entryId + " uid=" + entry.item.uid + " seq=" + _takeSequence);
            }
        }

        private void OnTakeResult(ulong id, uint sequence, bool accepted, ulong revision, ulong bagRevision, string reason)
        {
            if (sequence == 0 || sequence != _takeSequence) return;
            Log("receipt stage=container-take container=" + id + " seq=" + sequence + " accepted=" + accepted + " bagRevision=" + bagRevision + " reason=" + reason);
            if (!accepted) RejectTarget("server refused transfer " + reason);
        }

        private void RejectTarget(string reason)
        {
            if (_loot?.View != null) _attemptedLoot.Add(_loot.View.GetInstanceID());
            Log("incomplete stage=loot-attempt target=" + (_loot?.Label ?? "-") + " reason=" + reason);
            CloseContainer();
            DropTarget();
        }

        private void DropTarget()
        {
            _loot = null;
            _takeSequence = 0;
            _container = null;
            _interactUntil = 0f;
            _nextRoute = 0f;
            _route.Clear();
        }

        private void CloseContainer()
        {
            if (_owner != null) _owner.GetComponent<CorpseLootWorldPresenter>()?.CloseContainerUi();
        }

        private static bool HasUid(PlayerRig rig, Guid uid) => rig.Inventory.HoldsInstanceUid(uid) ||
            rig.Equipment.WornInstances.Any(item => item != null && item.UidText == uid.ToString("N"));

        private NetPlayerRig FindNearbyAdventurer(PlayerRig owner)
        {
            Vector3 position = owner.transform.position;
            return NetPlayerRig.Spawned.Where(rig => IsHostileAdventurer(rig, owner.PartyId) &&
                    rig.Vitals.Value.MaxHealth > 0f && !rig.Vitals.Value.Dead && !rig.Vitals.Value.Extracted &&
                    Mathf.Abs(rig.transform.position.y - position.y) < 1.5f && FlatDistance(position, rig.transform.position) < 3.2f &&
                    ClearAlong(position, rig.transform.position))
                .OrderBy(rig => FlatDistance(position, rig.transform.position)).FirstOrDefault();
        }

        private static bool IsHostileAdventurer(NetPlayerRig rig, int partyId) => rig != null && rig.IsSpawned &&
            rig.OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId && !rig.NetworkObject.IsPlayerObject &&
            rig.ServerPlayerId.Value > 0 && rig.ServerPartyId.Value != partyId;

        private static bool TryReadCombatTarget(int id, NetPlayerRig adventurer, out float health, out int hits)
        {
            if (adventurer != null)
            {
                health = adventurer.Vitals.Value.Health;
                hits = NetCombatFx.HitsOn(id);
                return true;
            }
            hits = NetCombatFx.EnemyHits;
            health = 0f;
            if (!(EnemyEntries?.GetValue(null) is System.Collections.IDictionary entries) || !entries.Contains(id)) return false;
            object entry = entries[id];
            if (!(EnemyHasVitals?.GetValue(entry) is true) || !(EnemyHealth?.GetValue(entry) is float value)) return false;
            health = value;
            return true;
        }

        private bool WalkToward(Vector3 target, Vector3 aim, float stop, float now, bool requireClear = true)
        {
            Vector3 origin = _owner.transform.position;
            if (FlatDistance(origin, target) < stop && Mathf.Abs(origin.y - target.y) < 2f && (!requireClear || ClearAlong(origin, target))) return true;
            if (now >= _nextRoute && (_route.Count == 0 || _waypoint >= _route.Count || FlatDistance(target, _routeGoal) > 1f))
            {
                _nextRoute = now + .6f;
                _routeGoal = target;
                _waypoint = 0;
                _nav.TryFindPath(origin, target, _route);
            }
            while (_waypoint < _route.Count && FlatDistance(origin, _route[_waypoint]) < .52f) _waypoint++;
            if (FlatDistance(origin, _progressPosition) > .25f) { _progressPosition = origin; _stalledSince = now; }
            if (_stalledSince == 0f) _stalledSince = now;
            Vector3 waypoint = _waypoint < _route.Count ? _route[_waypoint] : target;
            if (now - _stalledSince > .8f && TryOpenDoor(origin, waypoint, now)) return false;
            if (_waypoint >= _route.Count && !ClearAlong(origin, target))
            {
                Pad(Vector2.zero, LookAt(aim));
                return false;
            }
            if (now - _stalledSince > 3f) { _nextRoute = 0f; _route.Clear(); _stalledSince = now; }
            Vector3 delta = waypoint - origin;
            delta.y = 0f;
            Vector3 local = Quaternion.Euler(0f, -_move.ViewYaw, 0f) * delta.normalized;
            Vector3 look = FlatDistance(origin, target) < stop + 1.4f ? aim : waypoint + Vector3.up * 1.3f;
            Pad(new Vector2(local.x, local.z) * Mathf.Clamp(delta.magnitude, .35f, .85f), LookAt(look));
            return false;
        }

        private static bool ClearAlong(Vector3 origin, Vector3 target)
        {
            Vector3 from = origin + Vector3.up * .8f;
            Vector3 end = new Vector3(target.x, from.y, target.z);
            int mask = LayerMask.GetMask(GameConfig.LevelLayerName, GameConfig.InteractLayerName);
            return mask == 0 || !Physics.Linecast(from, end, mask, QueryTriggerInteraction.Ignore);
        }

        private bool TryOpenDoor(Vector3 origin, Vector3 waypoint, float now)
        {
            Vector3 direction = waypoint - origin;
            direction.y = 0f;
            if (direction.sqrMagnitude < .01f) return false;
            var door = FindObjectsByType<DungeonDoorInteractable>(FindObjectsSortMode.None)
                .Where(item => !item.IsOpen && FlatDistance(item.transform.position, origin) < 2.4f &&
                    Vector3.Dot(direction.normalized, (item.transform.position - origin).normalized) > .55f && item.CanInteract(_owner.Rig, out _))
                .OrderBy(item => FlatDistance(item.transform.position, origin)).FirstOrDefault();
            if (door == null) return false;
            Vector3 aim = InteractPoint(door);
            bool targeted = ReferenceEquals(_interactor.CurrentTarget, door);
            if (targeted && Facing(aim, 13f) && now >= _nextInteract)
            {
                _nextInteract = now + .7f;
                _interactUntil = now + .15f;
            }
            Pad(Vector2.zero, LookAt(aim), interact: targeted && now < _interactUntil);
            return true;
        }

        private Vector2 AimDifference(Vector3 target)
        {
            Vector3 delta = target - _owner.Rig.AimOrigin;
            float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(delta.y, new Vector2(delta.x, delta.z).magnitude) * Mathf.Rad2Deg;
            return new Vector2(Mathf.DeltaAngle(_move.ViewYaw, yaw), _move.ViewPitch - pitch);
        }

        private bool Facing(Vector3 target, float tolerance) => AimDifference(target).sqrMagnitude <= tolerance * tolerance;
        private Vector2 LookAt(Vector3 target)
        {
            Vector2 diff = AimDifference(target);
            if (diff.sqrMagnitude < 2f) return Vector2.zero;
            return diff.normalized * Mathf.Clamp(diff.magnitude / 45f, .18f, .94f);
        }

        private void Pad(Vector2 move, Vector2 look, bool interact = false, bool attack = false)
        {
            if (_pad == null || !_pad.added) return;
            var state = new GamepadState { leftStick = move, rightStick = look, rightTrigger = attack ? 1f : 0f };
            InputSystem.QueueStateEvent(_pad, state.WithButton(GamepadButton.North, interact));
        }

        private void OnRunEnded(int id, RunResult result)
        {
            if (_finished) return;
            if (_role == "server")
            {
                if (NetIdentityTable.Current?.TryGetByPlayer(id, out NetIdentity row) == true && row.Slot == SlotA)
                {
                    _serverOutcome = true;
                    _resultPlayerId = id;
                    _resultAt = Time.unscaledTime;
                    _nextServerSample = 0f;
                    Log("confirmed stage=authority-result id=" + id + " outcome=" + result.Outcome + " items=" + result.ItemsCollected + " kills=" + result.EnemiesSlain);
                }
                return;
            }
            if (_playerId <= 0 || id != _playerId || _resultAt > 0f) return;
            _outcome = result.Outcome;
            _resultAt = Time.unscaledTime;
            Log("confirmed stage=owner-result id=" + id + " outcome=" + result.Outcome + " items=" + result.ItemsCollected);
            if (_role == "b" && !_observerOutcome) Finish("observer's own run ended before the peer outcome");
        }

        private void ShowAndRetry(float now)
        {
            Pad(Vector2.zero, Vector2.zero);
            var root = GameObject.Find("Emberdelve_Result/ResultRoot");
            var button = root != null ? root.transform.Find("RunAgainButton")?.GetComponent<Button>() : null;
            if (button != null && button.IsActive() && button.IsInteractable())
            {
                if (_resultVisibleAt == 0f) { _resultVisibleAt = now; Log("confirmed stage=result-screen outcome=" + _outcome); }
                if (now - _resultVisibleAt >= ResultHold)
                {
                    _retryAt = now;
                    Log("intent stage=result-button name=RunAgainButton");
                    button.onClick.Invoke();
                }
            }
            else if (now - _resultAt > ResultHold + 8f) Finish("result button was unavailable");
        }

        private void ObserveRetry(float now)
        {
            if (NetLobbyBridge.Phase == NetLobbyPhase.Refused || NetLobbyBridge.Phase == NetLobbyPhase.Failed)
            {
                Finish("product retry " + NetLobbyBridge.Phase + ": " + NetLobbyBridge.Status);
                return;
            }
            NetPlayerRig replacement = OwnedRig();
            if (now - _retryAt > 1f && NetLobbyBridge.Phase == NetLobbyPhase.Connected &&
                replacement != null && replacement != _owner && replacement.NetworkObjectId != _originalObject && !replacement.Vitals.Value.Dead)
            {
                Log("confirmed stage=retry-joined id=" + replacement.ServerPlayerId.Value + " netObject=" + replacement.NetworkObjectId);
                Finish("retry connected");
            }
            else if (now - _retryAt > 65f) Finish("retry did not yield a new living owned rig");
        }

        // Subscribe to the existing synchronous failure cue so the same tick's physics state is sampled.
        // No physics sync, placement changes or population retries occur in this observer.
        private void OnLandingRefusal(string condition, string stack, LogType type)
        {
            if (_landingFailureRecorded || condition != LandingRefusal || NetRole.Current != NetRoleKind.DedicatedServer) return;
            _landingFailureRecorded = true;
            Application.logMessageReceived -= OnLandingRefusal;
            try
            {
                var lines = DescribeInitialLanding().ToArray();
                using (var file = new FileStream(_landingProbePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                using (var writer = new StreamWriter(file))
                    foreach (string line in lines) writer.WriteLine(line);
                foreach (string line in lines) Log("landing-probe " + line);
            }
            catch (Exception error) { Log("incomplete stage=landing-probe reason=" + error.Message); }
        }

        private static IEnumerable<string> DescribeInitialLanding()
        {
            if (!GameServices.TryGet<RunDirector>(out var director))
            { yield return "incomplete director unavailable"; yield break; }
            var coordinator = director.FloorCoordinator;
            if (director.TryGetRoyaleFloorClock(1, out _, out _) || !coordinator.IsAdmissionClosed(1) ||
                !coordinator.TryGetVacantParty(1, out int party) ||
                !(PopulationFloors?.GetValue(coordinator) is System.Collections.IDictionary floors) || floors[1] == null)
            { yield return "incomplete no closed first-floor admission with a vacancy"; yield break; }
            object floor = floors[1];
            var type = floor.GetType();
            if (!(type.GetField("Map")?.GetValue(floor) is DungeonModuleSceneAssembler map) ||
                !(type.GetField("Mode")?.GetValue(floor) is RoyalePartyMode mode) ||
                !(type.GetField("PartySlots")?.GetValue(floor) is Dictionary<int, int> parties) ||
                !(type.GetField("ActorSlots")?.GetValue(floor) is Dictionary<int, int> actors))
            { yield return "incomplete floor authority seat data unavailable"; yield break; }

            var roster = new RoyaleRoster(mode);
            if (!parties.TryGetValue(party, out int group))
            {
                group = 0;
                while (parties.ContainsValue(group)) group++;
            }
            int slot = Enumerable.Range(group * roster.PartySize, roster.PartySize).First(index => !actors.ContainsValue(index));
            DungeonLayoutData layout = map.RuntimeLayout;
            DungeonModulePlan plan = coordinator.CopyPreparedPlan(1);
            string summary = "utc=" + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture) + " frame=" + Time.frameCount +
                " floor=1 party=" + party + " slot=" + slot + " reserved=" + actors.Count + "/" + roster.Capacity +
                " seatOwners=" + string.Join(",", actors.OrderBy(pair => pair.Value).Select(pair => pair.Value + ":" + pair.Key)) +
                " mode=" + mode + " seed=" + plan?.Seed + " hash=" + plan?.LayoutHash;
            if (layout == null || slot >= layout.playerSpawns.Count)
            { yield return summary + " failed=layout-or-anchor"; yield break; }
            var cell = layout.playerSpawns[slot];
            Vector3 point = layout.CellCenterWorld(cell) + Vector3.up * .15f;
            Vector3 bottom = point + Vector3.up * .38f, top = point + Vector3.up * 1.44f;
            const float radius = .36f;
            var nav = map.RuntimeNavGrid;
            RoomSpec room = layout.rooms.FirstOrDefault(room => cell.x >= room.minCell.x && cell.x <= room.maxCell.x &&
                cell.y >= room.minCell.y && cell.y <= room.maxCell.y);
            bool authoredClear = DungeonModuleSceneAssembler.TryFindClearSpawnCell(layout, map.transform, cell, cell, cell, out _);
            bool blocked = Physics.CheckCapsule(bottom, top, radius, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            Collider[] contacts = Physics.OverlapCapsule(bottom, top, radius, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            var secret = map.GetComponentsInChildren<DungeonDoorInteractable>(true).FirstOrDefault(door => door.ContainsSecretRoomPoint(point));
            var ground = Physics.RaycastAll(point + Vector3.up * .5f, Vector3.down, .85f, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            bool supported = ground.Any(hit => hit.collider != null && hit.collider.transform.IsChildOf(map.transform) &&
                hit.normal.y >= .7f && Mathf.Abs(hit.point.y - layout.origin.y) <= .1f);
            string failed = authoredClear ? (blocked ? "all-layer-capsule" : "state-mismatch") : secret != null ? "secret-room" :
                contacts.Any(hit => hit != null && hit.transform.IsChildOf(map.transform)) ? "map-descendant-capsule" :
                !supported ? "ground-support" : "authored-shape-state-mismatch";
            yield return summary + " failed=" + failed + " cell=" + cell + " position=" + Point(point) + " room=" + (room?.roomName ?? "-") +
                " nav=" + (nav != null ? nav.name : "-") + " navWalkable=" + (nav != null && nav.IsWalkable(cell.x, cell.y)) +
                " navCenter=" + (nav != null ? Point(nav.CellCenter(cell.x, cell.y)) : "-") +
                " authoredClear=" + authoredClear + " supported=" + supported + " secret=" + (secret != null ? secret.name : "-") +
                " capsuleBottom=" + Point(bottom) + " capsuleTop=" + Point(top) + " radius=0.36 mask=all triggers=ignore";
            foreach (Collider hit in contacts.Where(hit => hit != null).OrderBy(hit => hit.GetInstanceID()))
            {
                EnemyAgent enemy = hit.GetComponentInParent<EnemyAgent>();
                PlayerRig actor = hit.GetComponentInParent<PlayerRig>();
                LootPickup loot = hit.GetComponentInParent<LootPickup>();
                yield return "overlap id=" + hit.GetInstanceID() + " type=" + hit.GetType().Name + " path=" + Hierarchy(hit.transform) +
                    " layer=" + hit.gameObject.layer + ":" + LayerMask.LayerToName(hit.gameObject.layer) +
                    " mapChild=" + hit.transform.IsChildOf(map.transform) + " center=" + Point(hit.bounds.center) + " size=" + Point(hit.bounds.size) +
                    " enemy=" + (enemy != null ? enemy.CombatId + ":" + enemy.Brain?.State + ":" + Point(enemy.transform.position) : "-") +
                    " player=" + (actor != null ? actor.PlayerId + ":transit=" + actor.IsInFloorTransit : "-") + " floorLoot=" + (loot != null ? loot.NetworkLootId.ToString() : "-");
            }
            foreach (RaycastHit hit in ground.Where(hit => hit.collider != null).OrderBy(hit => hit.distance))
                yield return "support-hit type=" + hit.collider.GetType().Name + " path=" + Hierarchy(hit.collider.transform) +
                    " point=" + Point(hit.point) + " normalY=" + hit.normal.y.ToString("F4", CultureInfo.InvariantCulture) +
                    " mapChild=" + hit.collider.transform.IsChildOf(map.transform);
        }

        private static string Hierarchy(Transform item)
        {
            string path = item.name;
            for (Transform parent = item.parent; parent != null; parent = parent.parent) path = parent.name + "/" + path;
            return path;
        }

        private static string Point(Vector3 point) => string.Format(CultureInfo.InvariantCulture, "({0:F4},{1:F4},{2:F4})", point.x, point.y, point.z);

        private void UpdateServer(float now)
        {
            if (NetRole.Current != NetRoleKind.DedicatedServer)
            { if (now - _armedAt > 3f) Finish("observer requires dedicated server"); return; }
            if (_authority == null && GameServices.TryGet<ICombatAuthority>(out var combat) && combat is LocalCombatAuthority authority)
            { _authority = authority; _authority.HitResolved += OnServerHit; }
            if (now >= _nextServerSample)
            {
                _nextServerSample = now + .3f;
                SampleCustody();
            }
            if (_serverOutcome && now - _resultAt > 20f || now - _armedAt > JoinBudget + RaidBudget + 65f) Finish("observer window ended");
        }

        private void OnServerHit(CombatHitReport hit)
        {
            if (_finished || hit.Amount <= 0f) return;
            NetIdentity row = NetIdentityTable.Current?.All.FirstOrDefault(item => item.Slot == SlotA && item.Rig != null);
            if (row == null) return;
            if (!_serverHostileDeath && hit.Killed && hit.TargetId == row.Rig.CombatId &&
                TryHostileKind(hit.AttackerId, row.PartyId, out string attackerKind))
            {
                _serverHostileDeath = true;
                Log("confirmed stage=authority-hostile-killed-player id=" + row.PlayerId + " attackerCombat=" + hit.AttackerId +
                    " kind=" + attackerKind + " weapon=" + hit.WeaponId);
            }
            if (_serverHit || hit.AttackerId != row.Rig.CombatId || !TryHostileKind(hit.TargetId, row.PartyId, out string targetKind)) return;
            _serverHit = true;
            Log("confirmed stage=authority-hit id=" + row.PlayerId + " targetCombat=" + hit.TargetId + " kind=" + targetKind +
                " weapon=" + hit.WeaponId + " damage=" + hit.Amount.ToString("F3", CultureInfo.InvariantCulture) + " killed=" + hit.Killed);
        }

        private static bool TryHostileKind(int combatId, int partyId, out string kind)
        {
            kind = null;
            if (!CombatRegistry.TryGet(combatId, out ICombatEntity entity)) return false;
            if (entity.Kind == EntityKind.Enemy) { kind = "enemy"; return true; }
            if (entity is PlayerRig rig && rig.TryGetComponent<NetPlayerRig>(out var view) && IsHostileAdventurer(view, partyId))
            { kind = "adventurer"; return true; }
            return false;
        }

        private void SampleCustody()
        {
            NetIdentityTable table = NetIdentityTable.Current;
            if (table == null || NetInventoryServer.Current == null) return;
            var locations = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            void Record(string uid, string location)
            {
                if (string.IsNullOrEmpty(uid)) return;
                if (!locations.TryGetValue(uid, out var where)) locations[uid] = where = new List<string>();
                where.Add(location);
            }
            foreach (LootPickup item in FindObjectsByType<LootPickup>(FindObjectsSortMode.None))
                if (!item.IsSpent && item.Instance != null)
                {
                    Record(item.Instance.UidText, "floor:" + item.NetworkLootId);
                    _offeredUids.Add(item.Instance.UidText);
                }
            foreach (NetIdentity row in table.All.Where(row => row.Rig != null && row.Rig.Inventory != null && row.Rig.Equipment != null &&
                         (row.Slot == SlotA || row.Slot == SlotB)))
            {
                string owner = row.Slot + ":" + row.PlayerId;
                if (row.Slot == SlotA && !_serverJoined) { _serverJoined = true; Log("confirmed stage=authority-join id=" + row.PlayerId + " pos=" + row.Rig.transform.position); }
                foreach (InventorySlot slot in row.Rig.Inventory.Slots) Record(slot.UidText, "bag:" + owner + ":" + slot.Origin);
                for (int i = 0; i < row.Rig.Equipment.WornInstances.Count; i++)
                {
                    ItemInstance item = row.Rig.Equipment.WornInstances[i];
                    if (item != null) Record(item.UidText, "equipment:" + owner + ":" + i);
                }
            }
            if (ServerContainers?.GetValue(NetInventoryServer.Current) is Dictionary<ulong, CorpseContainerModel> containers)
            {
                foreach (var pair in containers)
                foreach (CorpseItemView item in pair.Value.CopyEntries())
                    if (item.IsGear)
                    {
                        _offeredUids.Add(item.Uid);
                        Record(item.Uid, "container:" + pair.Value.Kind + ":" + pair.Value.SourcePlayerId + ":" + pair.Key + ":" + item.EntryId);
                    }
            }
            else if (!_serverObserverUnavailable)
            {
                _serverObserverUnavailable = true;
                Log("incomplete stage=authority-containers reason=server registry unavailable");
            }
            foreach (var pair in locations)
            {
                pair.Value.Sort(StringComparer.Ordinal);
                string current = string.Join("|", pair.Value);
                if (!_previousLocations.TryGetValue(pair.Key, out string previous) || previous != current)
                    Log("custody uid=" + pair.Key + " from=" + (previous ?? "-") + " to=" + current);
                _previousLocations[pair.Key] = current;
                if (_offeredUids.Contains(pair.Key) && _serverUid == Guid.Empty && pair.Value.Count == 1 &&
                    (current.StartsWith("bag:" + SlotA + ":", StringComparison.Ordinal) || current.StartsWith("equipment:" + SlotA + ":", StringComparison.Ordinal)) &&
                    Guid.TryParseExact(pair.Key, "N", out _serverUid))
                    Log("confirmed stage=authority-exact-uid uid=" + pair.Key + " location=" + current);
                if (!_serverDeathCustody && _serverOutcome && _serverUid != Guid.Empty && pair.Key == _serverUid.ToString("N") && pair.Value.Count == 1 &&
                    current.StartsWith("container:player:" + _resultPlayerId + ":", StringComparison.Ordinal))
                {
                    _serverDeathCustody = true;
                    Log("confirmed stage=authority-death-custody uid=" + pair.Key + " location=" + current);
                }
            }
            foreach (string uid in _previousLocations.Keys.Where(uid => !locations.ContainsKey(uid)).ToArray())
            {
                Log("custody uid=" + uid + " from=" + _previousLocations[uid] + " to=-");
                _previousLocations.Remove(uid);
            }
        }

        private void Finish(string reason)
        {
            if (_finished) return;
            _finished = true;
            if (_role == "server")
            {
                Missing("authority-join", _serverJoined, reason);
                Missing("authority-hit", _serverHit, reason);
                Missing("authority-exact-uid", _serverUid != Guid.Empty, reason);
                Missing("authority-result", _serverOutcome, reason);
                Missing("authority-hostile-killed-player", _serverHostileDeath, reason);
                Missing("authority-death-custody", _serverDeathCustody, reason);
            }
            else
            {
                Missing("lobby-join", _ready, reason);
                Missing("peer-replicated", _observerSawPeer, reason);
                if (_role == "b")
                {
                    Missing("peer-motion", _observerMovedPeer, reason);
                    Missing("peer-in-camera", _peerInView, reason);
                    Missing("peer-outcome", _observerOutcome, reason);
                    Missing("observer-alive-at-peer-outcome", _observerAliveAtOutcome, reason);
                }
                else
                {
                    Missing("client-movement", _moved, reason);
                    Missing("client-exact-uid", _uid != Guid.Empty, reason);
                    Missing("target-vitals-after-owner-attack", _clientHit, reason);
                    Missing("owner-result", _resultAt > 0f, reason);
                    Missing("result-screen", _resultVisibleAt > 0f, reason);
                    Missing("retry-joined", reason == "retry connected", reason);
                }
            }
            Log("finished reason=" + reason);
            ReleaseInput();
        }

        private void Missing(string stage, bool confirmed, string reason)
        { if (!confirmed) Log("incomplete stage=" + stage + " reason=" + reason); }

        private void ReleaseInput()
        {
            if (_pad != null && _pad.added) InputSystem.RemoveDevice(_pad);
            _pad = null;
        }

        private void OnApplicationQuit() => Finish("process quit");

        private void OnDestroy()
        {
            GameEvents.RunEnded -= OnRunEnded;
            Application.logMessageReceived -= OnLandingRefusal;
            if (_authority != null) _authority.HitResolved -= OnServerHit;
            if (_inventory != null)
            {
                _inventory.CorpseContainerReceived -= OnContainer;
                _inventory.CorpseTransferResultReceived -= OnTakeResult;
            }
            ReleaseInput();
        }

        private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
        private void Log(string message) => Debug.Log("[PackagedRaidReview][" + _role + "] " + message);
    }
}
#endif
