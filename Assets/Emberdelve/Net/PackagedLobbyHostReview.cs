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
using Emberdelve.Player;
using Emberdelve.Rules;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace Emberdelve.Net
{
    /// <summary>Two packaged windows exercise the visible Lobby and the local host's ordinary result/restart flow.</summary>
    [DefaultExecutionOrder(1000)]
    internal sealed class PackagedLobbyHostReview : MonoBehaviour
    {
        private const string Flag = "-ember-packaged-host-review", PortFlag = "-ember-packaged-host-port";

        private const string RendezvousFlag = "-ember-packaged-rendezvous";
        private const string DuoRetryFlag = "-ember-packaged-duo-retry";
        private const float RendezvousBudget = 85f;
        private const string LootFlag = "-ember-packaged-host-loot";
        private const string LootPanel = "Emberdelve_Hud/CorpseContainerRoot/CorpsePanel";
        private const float LootBudget = 55f;
        private const BindingFlags ViewPrivate = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly FieldInfo ClientHudClock = typeof(NetOwnerSkillView).GetField("_raidClock", ViewPrivate);
        private static readonly FieldInfo ClientHudClockStyle = typeof(NetOwnerSkillView).GetField("_raidClockStyle", ViewPrivate);
        private static readonly FieldInfo ClientHudRunEnded = typeof(NetOwnerSkillView).GetField("_runEnded", ViewPrivate);
        private static readonly FieldInfo LootRegistry = typeof(NetInventoryServer)
            .GetField("_corpseContainers", BindingFlags.Instance | BindingFlags.NonPublic);
        private const string Lobby = "Emberdelve_Lobby/LobbyRoot/", ResultRoot = "Emberdelve_Result/ResultRoot";
        private static readonly string[] Mirrors =
        {
            @"C:\Users\yrapa\OneDrive\Desktop\Unity_DakaDaka\DakaDaka_ci",
            @"D:\DakaDaka_mirrors\ci2", @"D:\DakaDaka_mirrors\ci3", @"D:\DakaDaka_mirrors\review"
        };

        [InputControlLayout(canRunInBackground = true)] public sealed class ReviewKeyboard : Keyboard { }
        [InputControlLayout(canRunInBackground = true)] public sealed class ReviewGamepad : Gamepad { }
        [InputControlLayout(canRunInBackground = true)] public sealed class ReviewLootMouse : Mouse { }

        [Serializable]
        private sealed class HostSession
        {
            public int ordinal;
            public string sessionId;
            public int port;
            public int seed;
            public string layout;
            public int playerId;
            public RoyalePartyMode mode;
        }

        private bool _host, _finished, _classChosen, _erase, _textQueued, _moved, _hit, _hostDamaged, _peerFirst, _peerSecond;
        private bool _peerOutcome, _peerInView, _retryClicked, _resetUi, _resetHealth;
        private string _role, _run, _address;
        private int _port, _joined, _requested, _lastManagerId, _waypoint;
        private float _armedAt, _fieldAt, _firstReadyAt, _resultAt, _screenAt, _retryAt, _secondAt, _readyAfterFrames;
        private float _nextPlanAt, _nextAttackAt, _attackUntil, _interactUntil, _nextInteract, _stalledSince;
        private Vector3 _startPosition, _routeGoal, _progressPosition;
        private RunState _outcome;
        private HostSession _firstSession, _secondSession;
        private NetPlayerRig _owner;
        private ICombatEntity _target;
        private PlayerRig _actor;
        private LocalCombatAuthority _authority;
        private NavGridPathfinder _navigator;
        private ReviewKeyboard _keyboard;
        private ReviewGamepad _pad;
        private Button _field;
        private bool _driveLoot, _lootDeathCustody, _lootPressed, _secondReadyWritten;
        private bool _rendezvous, _duoRetry, _duoPartyConfirmed;
        private int _rendezvousPeer;
        private DateTime _rendezvousVisibleUtc;
        private float _nextRendezvousTrace, _rendezvousVisibleAt, _nextRendezvousMarker, _rendezvousMutualAt;
        private Vector3 _rendezvousOrigin;
        private SkinnedMeshRenderer[] _rendezvousSkins;
        private readonly Plane[] _rendezvousPlanes = new Plane[6];
        private Guid _pendingLootUid, _lootUid;
        private ulong _lootContainerId, _lootEntryId;
        private float _nextLootScan, _lootTargetSince, _lootHoverAt;
        private CorpseLootWorldPresenter _lootPresenter;
        private CorpseContainerDocument _lootDocument;
        private MonoBehaviour _lootTarget;
        private LootPickup _pendingFloorItem;
        private ReviewLootMouse _lootMouse;
        private readonly HashSet<int> _attemptedLoot = new HashSet<int>();
        private readonly List<Vector3> _path = new List<Vector3>(), _candidate = new List<Vector3>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Arm()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, Flag) < 0) return;
            try
            {
                string role = Arg(args, Flag);
                if ((role != "a" && role != "b") || Application.isBatchMode ||
                    (Application.platform != RuntimePlatform.WindowsPlayer && Application.platform != RuntimePlatform.WindowsEditor) ||
                    !ushort.TryParse(Arg(args, PortFlag), NumberStyles.None, CultureInfo.InvariantCulture, out ushort port) || port < 49152 ||
                    args.Any(arg => arg.StartsWith("-", StringComparison.Ordinal) && arg.TrimStart('-').StartsWith("ember", StringComparison.OrdinalIgnoreCase) &&
                        arg != Flag && arg != PortFlag && arg != RendezvousFlag && arg != DuoRetryFlag && arg != "--ember-profile-dir" && (arg != LootFlag || role != "a")))
                    throw new ArgumentException("expected role a/b, an explicit ephemeral IPv4 loopback port and an isolated profile, alone");
                string profile = ClaimProfile(Arg(args, "--ember-profile-dir"), role);
                var driver = new GameObject("PackagedLobbyHostReview").AddComponent<PackagedLobbyHostReview>();
                DontDestroyOnLoad(driver.gameObject);
                driver._role = role;
                driver._host = role == "a";
                driver._duoRetry = Array.IndexOf(args, DuoRetryFlag) >= 0;
                driver._rendezvous = driver._duoRetry || Array.IndexOf(args, RendezvousFlag) >= 0;
                driver._driveLoot = driver._host && Array.IndexOf(args, LootFlag) >= 0;
                driver._port = port;
                driver._address = "127.0.0.1:" + port;
                driver._run = Path.GetDirectoryName(profile);
                driver._armedAt = Time.unscaledTime;
                driver.gameObject.AddComponent<PackagedRaidFrames>().Begin(profile);
                GameEvents.RunEnded += driver.OnResult;
                driver.Log("armed profile=" + profile + " address=" + driver._address);
            }
            catch (Exception error) { Debug.LogWarning("[PackagedLobbyHostReview] incomplete stage=configuration reason=" + error.Message); }
        }

        private static string Arg(string[] args, string name)
        {
            int index = Array.LastIndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        private static string ClaimProfile(string profile, string role)
        {
            if (string.IsNullOrEmpty(profile) || profile.Length < 4 || profile[1] != ':' ||
                (profile[2] != '\\' && profile[2] != '/')) throw new ArgumentException("absolute Windows profile path required");
            string path = Path.GetFullPath(profile).TrimEnd('\\', '/');
            string run = Path.GetDirectoryName(path);
            string acceptance = run != null ? Path.GetDirectoryName(run) : null;
            if (!Mirrors.Any(mirror => string.Equals(acceptance, Path.Combine(mirror, "Logs", "acceptance"), StringComparison.OrdinalIgnoreCase)) ||
                Path.GetFileName(path) != "profile-host-" + role ||
                !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(run), @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,80}\z"))
                throw new ArgumentException("expected <authorized mirror>/Logs/acceptance/<run>/profile-host-" + role);
            for (string ancestor = path; !string.IsNullOrEmpty(ancestor); ancestor = Path.GetDirectoryName(ancestor))
                if (Directory.Exists(ancestor) && (File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("profile path contains a reparse point");
            Directory.CreateDirectory(path);
            if (Directory.EnumerateFileSystemEntries(path).Any()) throw new IOException("profile is not fresh");
            using (var file = new FileStream(Path.Combine(path, ".packaged-host-review"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(file)) writer.WriteLine(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            return path;
        }

        private void Update()
        {
            if (_finished) return;
            float now = Time.unscaledTime;
            try
            {
                if (now - _armedAt > 200f && (!_rendezvous || _secondAt == 0f)) { Finish("review deadline"); return; }
                var launch = NetBootstrap.LaunchArgs;
                if (launch != null && (launch.ListenAny || launch.Address != "127.0.0.1" || launch.Port != _port ||
                    launch.ScriptSpec != null || NetRole.Current != (_host ? NetRoleKind.Host : NetRoleKind.Client)))
                { Finish("runtime loopback or role mismatch"); return; }
                if (_requested > _joined && (NetLobbyBridge.Phase == NetLobbyPhase.Refused || NetLobbyBridge.Phase == NetLobbyPhase.Failed))
                { Finish("product " + NetLobbyBridge.Phase + " " + NetLobbyBridge.Status); return; }
                if (_host) UpdateHost(now);
                else UpdatePeer(now);
            }
            catch (Exception error) { Finish(error.GetType().Name + " " + error.Message); }
        }

        private void UpdateHost(float now)
        {
            if (_joined == 0)
            {
                if (_requested == 0) DriveLobby(1, now);
                ObserveJoin(1, now);
                return;
            }
            if (_retryClicked)
            {
                if (_duoRetry && _requested < 2) DriveLobby(2, now);
                ObserveJoin(2, now);
                if (_joined == 2)
                {
                    var secondPeer = OtherRig(_owner);
                    if (secondPeer != null && !_peerSecond)
                    {
                        _peerSecond = true;
                        Log("confirmed stage=host-sees-peer session=" + _secondSession.sessionId + " id=" + secondPeer.ServerPlayerId.Value);
                    }
                    ObserveSecondFloorReady(now);
                }
                if (!_finished && now - _retryAt > 70f && (!_rendezvous || _secondAt == 0f)) Finish("new host and peer active-floor HUD deadline");
                return;
            }
            ObserveHostLootTransfer();
            if (_resultAt > 0f)
            {
                DriveResult(now);
                return;
            }
            if (_owner == null || !_owner.IsSpawned) { Finish("host player disappeared before result"); return; }
            NetPlayerRig peer = OtherRig(_owner);
            if (peer == null)
            {
                if (now - _firstReadyAt > 35f) Finish("first peer did not join");
                return;
            }
            if (!_peerFirst)
            {
                _peerFirst = true;
                _readyAfterFrames = now + 3f;
                Log("confirmed stage=host-sees-peer session=" + _firstSession.sessionId + " id=" + peer.ServerPlayerId.Value);
            }
            if (now < _readyAfterFrames) return;
            if (_driveLoot && _lootUid == Guid.Empty && now - _readyAfterFrames < LootBudget &&
                (_lootPresenter?.IsContainerUiOpen == true || !ThreatWithinReach()) && DriveHostLoot(now)) return;
            if (_lootPresenter?.IsContainerUiOpen == true) CloseLootPanel();
            DriveHostCombat(now);
        }

        private void UpdatePeer(float now)
        {
            if (_joined < 2 && _requested == _joined && NetRole.IsOffline && TryReadHost(_joined + 1, out HostSession session))
            {
                if (session.ordinal == 1) _firstSession = session;
                else _secondSession = session;
                DriveLobby(session.ordinal, now);
            }
            if (_requested > _joined) ObserveJoin(_requested, now);
            if (_joined == 2)
            {
                ObserveSecondFloorReady(now);
                return;
            }
            if (_joined != 1 || _owner == null || !_owner.IsSpawned) return;
            var host = OtherRig(_owner);
            if (host == null) return;
            bool visible = InView(host.transform.position + Vector3.up * 1.1f);
            if (!_peerInView && visible)
            {
                _peerInView = true;
                Log("confirmed stage=host-in-peer-camera id=" + host.ServerPlayerId.Value);
            }
            CombatVitalsWire vitals = host.Vitals.Value;
            if (!_peerOutcome && (vitals.Dead || vitals.Extracted))
            {
                _peerOutcome = true;
                Log("confirmed stage=peer-observed-host-result id=" + host.ServerPlayerId.Value + " dead=" + vitals.Dead +
                    " extracted=" + vitals.Extracted + " inCamera=" + visible + " ownAlive=" + !_owner.Vitals.Value.Dead);
            }
            if (_peerOutcome || _actor.IsDead) { Pad(Vector2.zero, Vector2.zero); return; }
            Vector3 position = host.transform.position;
            Walk(position, position + Vector3.up * 1.05f, 4.5f, now);
        }

        private RoyalePartyMode SessionMode(int ordinal) => _duoRetry && ordinal == 2 ? RoyalePartyMode.Duo : RoyalePartyMode.Solo;

        private void DriveLobby(int ordinal, float now)
        {
            if (!NetRole.IsOffline || NetLobbyBridge.Phase == NetLobbyPhase.Connecting || EventSystem.current == null) return;
            Button field = ButtonAt(Lobby + "OnlinePanel/AddressField");
            Button action = ButtonAt(Lobby + "OnlinePanel/" + (_host ? "HostButton" : "JoinButton"));
            if (!Usable(field) || !Usable(action)) return;
            if (_field != field)
            {
                _field = field;
                _fieldAt = now;
                _classChosen = _erase = _textQueued = false;
            }
            if (now - _fieldAt > 12f) { Finish("address field did not show the approved loopback endpoint"); return; }
            var selectedMode = SessionMode(ordinal);
            if (!_classChosen)
            {
                if (!Click(ButtonAt(Lobby + "RoyaleModePanel/Mode" + selectedMode)) || !Click(ButtonAt(Lobby + "Card_warrior"))) return;
                if (RunContext.SelectedRoyaleMode != selectedMode || !Click(field)) return;
                Log("confirmed stage=lobby-mode-button ordinal=" + ordinal + " mode=" + selectedMode);
                InputSystem.RegisterLayout<ReviewKeyboard>();
                _keyboard = InputSystem.AddDevice<ReviewKeyboard>();
                _keyboard.MakeCurrent();
                _classChosen = true;
                return; // Give the ordinary panel its Update to subscribe to keyboard text events.
            }
            Text label = field.transform.Find("Text")?.GetComponent<Text>();
            if (label == null) return;
            string visible = label.text.TrimEnd('|');
            if (visible == _address)
            {
                if (now - _fieldAt < .75f) return;
                Log("confirmed stage=lobby-address ordinal=" + ordinal + " visible=" + visible + " mode=" + selectedMode);
                if (Click(action))
                {
                    _requested = ordinal;
                    RemoveKeyboard();
                    Log("intent stage=lobby-button ordinal=" + ordinal + " button=" + action.name);
                }
                return;
            }
            if (Keyboard.current != _keyboard) _keyboard.MakeCurrent();
            if (_textQueued) return;
            if (visible.Length > 0)
            {
                InputSystem.QueueStateEvent(_keyboard, _erase ? new KeyboardState() : new KeyboardState(Key.Backspace));
                _erase = !_erase;
            }
            else
            {
                InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
                foreach (char character in _address) InputSystem.QueueTextEvent(_keyboard, character);
                _textQueued = true;
            }
        }

        private static Button ButtonAt(string path) => GameObject.Find(path)?.GetComponent<Button>();
        private static bool Usable(Button button) => button != null && button.IsActive() && button.IsInteractable();

        private static bool Click(Button button)
        {
            if (!Usable(button) || EventSystem.current == null) return false;
            var click = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            return ExecuteEvents.Execute(button.gameObject, click, ExecuteEvents.pointerClickHandler);
        }

        private void ObserveJoin(int ordinal, float now)
        {
            if (ordinal != _requested || ordinal <= _joined || NetLobbyBridge.Phase != NetLobbyPhase.Connected) return;
            NetworkManager manager = NetworkManager.Singleton;
            DungeonModulePlan plan = DungeonModulePlanSession.Current;
            if (manager == null || !manager.IsListening || manager.IsHost != _host || !manager.IsConnectedClient || plan == null) return;
            if (plan.RoyaleMode != SessionMode(ordinal)) { Finish("live plan mode differed from " + SessionMode(ordinal)); return; }
            NetPlayerRig owned = NetPlayerRig.Spawned.FirstOrDefault(rig => rig != null && rig.IsSpawned && rig.IsOwner && rig.NetworkObject.IsPlayerObject);
            if (owned == null || owned.Rig == null || owned.Rig.MaxHealth <= 0f || owned.Rig.Input == null ||
                GameObject.Find("Emberdelve_Hud") == null) return;
            int managerId = manager.GetInstanceID();
            if (ordinal == 2 && managerId == _lastManagerId) return;
            var assembler = FindFirstObjectByType<DungeonModuleSceneAssembler>();
            if (assembler == null || assembler.RuntimeNavGrid == null) return;
            HostSession session = ordinal == 1 ? _firstSession : _secondSession;
            if (_host)
            {
                session = new HostSession { ordinal = ordinal, sessionId = Guid.NewGuid().ToString("N"), port = _port,
                    seed = plan.Seed, layout = plan.LayoutHash, playerId = owned.ServerPlayerId.Value, mode = SessionMode(ordinal) };
                if (ordinal == 2 && _firstSession.seed == session.seed)
                { Finish("new host instance reused the previous raid seed"); return; }
                PublishHost(session);
                if (ordinal == 1) _firstSession = session;
                else _secondSession = session;
            }
            else if (session == null || session.seed != plan.Seed || session.layout != plan.LayoutHash || session.mode != SessionMode(ordinal))
            { Finish("peer plan did not match the visible host session"); return; }

            _joined = ordinal;
            _lastManagerId = managerId;
            _owner = owned;
            _actor = owned.Rig;
            _navigator = new NavGridPathfinder(assembler.RuntimeNavGrid);
            _path.Clear();
            if (_pad == null)
            {
                InputSystem.RegisterLayout<ReviewGamepad>();
                _pad = InputSystem.AddDevice<ReviewGamepad>();
            }
            _startPosition = _progressPosition = _actor.transform.position;
            Log("confirmed stage=" + (_host ? "host-ready" : "peer-join") + " ordinal=" + ordinal + " session=" + session.sessionId +
                " manager=" + managerId + " seed=" + plan.Seed + " layout=" + plan.LayoutHash + " netId=" + owned.NetworkObjectId +
                " playerId=" + owned.ServerPlayerId.Value + " class=" + owned.ClassIdText + " health=" + _actor.CurrentHealth + "/" + _actor.MaxHealth);
            if (ordinal == 1)
            {
                _firstReadyAt = now;
                if (_driveLoot)
                {
                    _lootPresenter = owned.GetComponent<CorpseLootWorldPresenter>();
                    if (_lootPresenter != null) _lootPresenter.ProofStateObserved += OnLootDocument;
                    GameEvents.InventoryChanged += OnHostInventoryChanged;
                }
                if (_host && GameServices.TryGet<ICombatAuthority>(out var combat) && combat is LocalCombatAuthority authority)
                {
                    _authority = authority;
                    _authority.HitResolved += OnHit;
                }
            }
            else
            {
                Log("observed stage=second-admitted-awaiting-floor session=" + session.sessionId + " layoutChanged=" + (_firstSession.layout != session.layout));
            }
        }

        private string SecondReadyMarker(string role) => Path.Combine(_run, "profile-host-" + role, "session-2-play-ready.txt");

        private void ObserveSecondFloorReady(float now)
        {
            if (_rendezvous && _secondAt > 0f)
            {
                DriveRendezvous(now);
                return;
            }
            if (_owner == null || !_owner.IsSpawned || _actor == null || _actor.IsInFloorTransit ||
                _actor.IsDead || !_actor.IsInPlay || !_actor.Input.GameplayInputEnabled || GameObject.Find(ResultRoot) != null) return;
            if (!_secondReadyWritten)
            {
                if (!TryReadActiveFloorHud(out float remaining, out string timer) || _actor.MaxHealth <= 0f) return;
                _resetUi = true;
                _resetHealth = Mathf.Abs(_actor.CurrentHealth - _actor.MaxHealth) < .02f;
                if (!_resetHealth) return;
                _secondReadyWritten = true;
                using (var file = new FileStream(SecondReadyMarker(_role), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(file)) writer.WriteLine(_secondSession.sessionId);
                Log("confirmed stage=fresh-run-ui-health session=" + _secondSession.sessionId + " floor=1 remaining=" +
                    remaining.ToString("F3", CultureInfo.InvariantCulture) + " timer=" + timer + " visibleHud=True oldResult=False fullHealth=" +
                    _actor.CurrentHealth.ToString("F2", CultureInfo.InvariantCulture) + "/" + _actor.MaxHealth.ToString("F2", CultureInfo.InvariantCulture));
                if (_driveLoot && _lootUid != Guid.Empty)
                    Log("observed stage=prior-uid-absent-from-fresh-bag session=" + _secondSession.sessionId + " uid=" + _lootUid.ToString("N") + " absent=" + !HostHolds(_lootUid));
            }
            var secondPeer = OtherRig(_owner);
            if (_secondAt == 0f && SecondPeerReady() && secondPeer != null)
            {
                if (_duoRetry)
                {
                    int party = _owner.ServerPartyId.Value;
                    if (party < 0 || secondPeer.ServerPartyId.Value != party || _actor.PartyId != party ||
                        secondPeer.Rig == null || secondPeer.Rig.PartyId != party || secondPeer.ServerPlayerId.Value == _owner.ServerPlayerId.Value)
                    { Finish("second raid players did not share the ordinary Duo party"); return; }
                    _duoPartyConfirmed = true;
                    Log(FormattableString.Invariant($"confirmed stage=second-raid-duo-party session={_secondSession.sessionId} own={_owner.ServerPlayerId.Value} peer={secondPeer.ServerPlayerId.Value} party={party} distance={Vector3.Distance(_actor.transform.position, secondPeer.transform.position):F2}"));
                }
                _secondAt = now;
                _rendezvousOrigin = _actor.transform.position;
                Log("confirmed stage=two-fresh-floor-one-huds session=" + _secondSession.sessionId);
            }
            if (_secondAt > 0f && now - _secondAt >= 3f) Finish("both windows completed the second floor-one start");
        }

        private string RendezvousMarker(string role) => Path.Combine(_run, "profile-host-" + role, "session-2-rendezvous.txt");

        private void DriveRendezvous(float now)
        {
            if (now - _secondAt >= RendezvousBudget) { Finish("second raid rendezvous deadline"); return; }
            var peer = OtherRig(_owner);
            if (_owner == null || !_owner.IsSpawned || _actor == null || !_actor.IsInPlay || _actor.IsDead ||
                peer == null || peer.Vitals.Value.Dead || peer.Vitals.Value.Extracted)
            { Finish("second raid rendezvous lost a living participant"); return; }
            int ownId = _owner.ServerPlayerId.Value, peerId = peer.ServerPlayerId.Value;
            if ((!_host && peerId != _secondSession.playerId) || (_rendezvousPeer != 0 && _rendezvousPeer != peerId))
            { Finish("second raid rendezvous peer changed"); return; }
            if (_rendezvousPeer == 0)
            {
                _rendezvousPeer = peerId;
                _rendezvousSkins = peer.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                _path.Clear();
                _stalledSince = 0f;
                Log("rendezvous start session=" + _secondSession.sessionId + " own=" + ownId + " peer=" + peerId);
            }
            Vector3 position = _actor.transform.position, target = peer.transform.position;
            Vector3 aim = target + Vector3.up * 1.15f;
            float distance = Vector3.Distance(position, target);
            Camera camera = Camera.main;
            bool visible = distance <= 6.5f && camera != null && camera.isActiveAndEnabled && InView(aim);
            if (visible)
            {
                GeometryUtility.CalculateFrustumPlanes(camera, _rendezvousPlanes);
                visible = Array.Exists(_rendezvousSkins, skin => skin && skin.enabled && skin.gameObject.activeInHierarchy && !skin.forceRenderingOff &&
                    skin.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly &&
                    (camera.cullingMask & (1 << skin.gameObject.layer)) != 0 &&
                    GeometryUtility.TestPlanesAABB(_rendezvousPlanes, skin.bounds));
            }
            if (now >= _nextRendezvousTrace)
            {
                _nextRendezvousTrace = now + 1f;
                Log(FormattableString.Invariant($"rendezvous trace session={_secondSession.sessionId} own={ownId} peer={peerId} elapsed={now - _secondAt:F2} distance={distance:F2} travelled={Vector3.Distance(position, _rendezvousOrigin):F2} cameraLos={visible} frame={Time.frameCount} utc={DateTime.UtcNow:O}"));
            }
            if (!visible)
            {
                _rendezvousVisibleAt = 0f;
                _rendezvousMutualAt = 0f;
                Walk(target, aim, 2.8f, now);
                return;
            }
            Pad(Vector2.zero, LookAt(aim));
            if (_rendezvousVisibleAt == 0f)
            {
                _rendezvousVisibleAt = now;
                _rendezvousVisibleUtc = DateTime.UtcNow;
            }
            if (now - _rendezvousVisibleAt < 1f) return;
            if (now >= _nextRendezvousMarker)
            {
                _nextRendezvousMarker = now + .5f;
                if (!RendezvousFrameRecorded(out DateTime captureUtc)) return;
                Log(FormattableString.Invariant($"rendezvous GameView session={_secondSession.sessionId} own={ownId} peer={peerId} captureUtc={captureUtc:O}"));
                File.WriteAllText(RendezvousMarker(_role), FormattableString.Invariant($"{_secondSession.sessionId} {ownId} {peerId} {DateTime.UtcNow.Ticks}"));
            }
            if (_rendezvousMutualAt == 0f && PeerCameraConfirmed(ownId, peerId))
            {
                _rendezvousMutualAt = now;
                Log(FormattableString.Invariant($"confirmed stage=second-raid-mutual-camera session={_secondSession.sessionId} own={ownId} peer={peerId} distance={distance:F2} elapsed={now - _secondAt:F2} frame={Time.frameCount} utc={DateTime.UtcNow:O}"));
            }
            if (_rendezvousMutualAt > 0f && now - _rendezvousMutualAt >= 3f) Finish("second raid reciprocal camera hold completed");
        }

        private bool RendezvousFrameRecorded(out DateTime utc)
        {
            utc = default;
            string profile = Path.Combine(_run, "profile-host-" + _role);
            try
            {
                using var index = new FileStream(Path.Combine(profile, "gameview.csv"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                index.Position = Math.Max(0, index.Length - 512);
                using var reader = new StreamReader(index);
                string[] fields = reader.ReadToEnd().TrimEnd().Split('\n').Last().Split(',');
                return fields.Length == 7 && DateTime.TryParse(fields[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out utc) &&
                    utc >= _rendezvousVisibleUtc && (DateTime.UtcNow - utc).TotalSeconds <= 2.5 &&
                    long.TryParse(fields[3], out long offset) && long.TryParse(fields[4], out long bytes) &&
                    offset >= 0 && bytes > 0 && offset + bytes <= new FileInfo(Path.Combine(profile, "gameview.mjpg")).Length;
            }
            catch (IOException) { return false; }
        }

        private bool PeerCameraConfirmed(int ownId, int peerId)
        {
            string marker = RendezvousMarker(_host ? "b" : "a");
            try
            {
                if (!File.Exists(marker) || new FileInfo(marker).Length > 128 ||
                    (File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(Path.GetDirectoryName(marker)) & FileAttributes.ReparsePoint) != 0) return false;
                string[] fields = File.ReadAllText(marker).Split(' ');
                return fields.Length == 4 && fields[0] == _secondSession.sessionId &&
                    int.TryParse(fields[1], out int theirs) && theirs == peerId && int.TryParse(fields[2], out int ours) && ours == ownId &&
                    long.TryParse(fields[3], out long ticks) && ticks >= DateTime.UtcNow.Ticks - 2 * TimeSpan.TicksPerSecond &&
                    ticks <= DateTime.UtcNow.Ticks + 2 * TimeSpan.TicksPerSecond;
            }
            catch (IOException) { return false; }
        }

        private bool TryReadActiveFloorHud(out float remaining, out string timer)
        {
            remaining = 0f;
            timer = null;
            if (_host)
            {
                if (!GameServices.TryGet<RunDirector>(out var director)) return false;
                PlayerRaidClock authoritative = director.ClockFor(_actor);
                var clockText = GameObject.Find("Emberdelve_Hud/HudRoot/RaidCountdownLabel")?.GetComponent<Text>();
                var healthText = GameObject.Find("Emberdelve_Hud/HudRoot/HealthLabel")?.GetComponent<Text>();
                if (!authoritative.Enabled || authoritative.Waiting || authoritative.Expired || authoritative.Floor != 1 ||
                    authoritative.MovementGeneration != _actor.FloorMovementGeneration || authoritative.RemainingSeconds <= 0f ||
                    clockText == null || !clockText.isActiveAndEnabled || !clockText.text.StartsWith("FLOOR 1", StringComparison.Ordinal) ||
                    healthText == null || !healthText.isActiveAndEnabled ||
                    healthText.text != Mathf.CeilToInt(_actor.CurrentHealth) + " / " + Mathf.CeilToInt(_actor.MaxHealth)) return false;
                remaining = authoritative.RemainingSeconds;
                timer = clockText.text;
                return true;
            }
            RaidClockWire replicated = _owner.RaidClock.Value;
            var view = _owner.GetComponent<NetOwnerSkillView>();
            if (!replicated.IsValid || !replicated.Enabled || replicated.Waiting || replicated.Expired || replicated.Floor != 1 ||
                replicated.MovementGeneration != _actor.FloorMovementGeneration || replicated.RemainingSeconds <= 0f ||
                view == null || !view.isActiveAndEnabled || !(ClientHudRunEnded?.GetValue(view) is false) ||
                ClientHudClockStyle?.GetValue(view) == null || !(ClientHudClock?.GetValue(view) is RaidClockWire drawn) || !drawn.Equals(replicated)) return false;
            remaining = drawn.RemainingSeconds;
            timer = "IMGUI floor 1 raid time";
            return true;
        }

        private bool SecondPeerReady()
        {
            string marker = SecondReadyMarker(_host ? "b" : "a");
            try
            {
                return File.Exists(marker) && new FileInfo(marker).Length <= 64 &&
                    (File.GetAttributes(marker) & FileAttributes.ReparsePoint) == 0 &&
                    (File.GetAttributes(Path.GetDirectoryName(marker)) & FileAttributes.ReparsePoint) == 0 &&
                    File.ReadAllText(marker).Trim() == _secondSession.sessionId;
            }
            catch (IOException) { return false; }
        }

        private static NetPlayerRig OtherRig(NetPlayerRig own) => NetPlayerRig.Spawned.FirstOrDefault(rig =>
            rig != null && rig != own && rig.IsSpawned && rig.NetworkObject.IsPlayerObject && rig.ServerPlayerId.Value > 0);

        private string Marker(int ordinal) => Path.Combine(_run, "profile-host-a", "host-session-" + ordinal + ".json");

        private void PublishHost(HostSession session)
        {
            using var file = new FileStream(Marker(session.ordinal), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(file);
            writer.WriteLine(JsonUtility.ToJson(session));
        }

        private bool TryReadHost(int ordinal, out HostSession session)
        {
            session = null;
            string file = Marker(ordinal);
            try
            {
                if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0 ||
                    (File.GetAttributes(Path.GetDirectoryName(file)) & FileAttributes.ReparsePoint) != 0 || new FileInfo(file).Length > 512) return false;
                session = JsonUtility.FromJson<HostSession>(File.ReadAllText(file));
            }
            catch (IOException) { return false; } // The host may still be closing its one-write marker file.
            catch (ArgumentException) { return false; }
            return session != null && session.ordinal == ordinal && session.port == _port && session.playerId > 0 && session.mode == SessionMode(ordinal) &&
                Guid.TryParseExact(session.sessionId, "N", out _) && !string.IsNullOrEmpty(session.layout) &&
                (ordinal == 1 || _firstSession != null && session.sessionId != _firstSession.sessionId && session.seed != _firstSession.seed);
        }

        private void OnResult(int id, RunResult result)
        {
            if (!_host || _finished || _joined != 1 || _owner == null || id != _owner.ServerPlayerId.Value || _resultAt > 0f) return;
            _outcome = result.Outcome;
            _resultAt = Time.unscaledTime;
            if (_driveLoot && _lootUid != Guid.Empty && result.Outcome == RunState.Dead && !HostHolds(_lootUid))
                ObserveHostDeathCustody(id);
            Log("confirmed stage=host-result session=" + _firstSession.sessionId + " playerId=" + id + " outcome=" + _outcome +
                " kills=" + result.EnemiesSlain + " items=" + result.ItemsCollected);
        }

        private void DriveResult(float now)
        {
            Pad(Vector2.zero, Vector2.zero);
            // Descend automatically reopens the host before Lobby can show a mode selector.
            Button retry = ButtonAt(ResultRoot + (_duoRetry ? "/LobbyButton" : "/RunAgainButton"));
            if (!Usable(retry))
            {
                if (now - _resultAt > 12f) Finish("visible host result did not offer the required retry route");
                return;
            }
            if (_screenAt == 0f) { _screenAt = now; Log("confirmed stage=host-result-ui outcome=" + _outcome); }
            if (now - _screenAt < 9f || !Click(retry)) return;
            _retryClicked = true;
            _requested = _duoRetry ? 1 : 2;
            _retryAt = now;
            Log("intent stage=result-button name=" + retry.name + " from=" + _firstSession.sessionId);
        }

        private bool ThreatWithinReach()
        {
            Vector3 position = _actor.transform.position;
            return CombatRegistry.All.Any(entity => entity is Component component && component != null &&
                !entity.IsDead && IsHostile(entity) && (component.transform.position - position).sqrMagnitude < 9f &&
                Clear(position, component.transform.position));
        }

        private bool DriveHostLoot(float now)
        {
            if (_lootPresenter == null || _actor.IsDead || !_actor.IsInPlay) return false;
            if (_lootPresenter.IsContainerUiOpen)
            {
                Pad(Vector2.zero, Vector2.zero);
                if (now - _lootTargetSince > 20f)
                {
                    Log("incomplete stage=host-loot-attempt reason=container selection deadline");
                    CloseLootPanel();
                    SkipLootTarget();
                }
                else TryTakeVisibleGear(now);
                return true;
            }
            if (_lootTarget != null && now - _lootTargetSince > 16f)
            {
                Log("incomplete stage=host-loot-attempt target=" + _lootTarget.name + " reason=approach deadline");
                SkipLootTarget();
            }
            if (_lootTarget == null && now >= _nextLootScan)
            {
                _nextLootScan = now + .8f;
                _lootTarget = FindLootTarget();
                if (_lootTarget != null)
                {
                    _lootTargetSince = now;
                    _path.Clear();
                    Log("route stage=host-loot target=" + _lootTarget.name + " session=" + _firstSession.sessionId);
                }
            }
            if (_lootTarget == null) return false;
            Vector3 ground = _lootTarget is LootPickup drop ? drop.HomePosition : _lootTarget.transform.position;
            Collider collider = _lootTarget.GetComponentInChildren<Collider>();
            Vector3 aim = collider != null ? collider.bounds.center : ground + Vector3.up * .45f;
            var interactor = _actor.GetComponent<Interactor>();
            if (interactor != null && _lootTarget is IInteractable target && ReferenceEquals(interactor.CurrentTarget, target) &&
                target.CanInteract(_actor, out _) && Vector3.Angle(_actor.AimDirection, aim - _actor.AimOrigin) < 14f)
            {
                if (now >= _nextInteract)
                {
                    float hold = target is IActorHoldDuration actorHold ? actorHold.ResolveHoldDuration(_actor) : target.HoldDuration;
                    _interactUntil = now + (target.RequiresHold ? Mathf.Clamp(hold + .5f, .4f, 9f) : .15f);
                    _nextInteract = _interactUntil + .6f;
                    if (target is LootPickup floor && floor.Instance != null)
                    {
                        _pendingFloorItem = floor;
                        _lootContainerId = _lootEntryId = 0;
                        _pendingLootUid = floor.Instance.Uid;
                        Log("observed stage=authority-loot-source session=" + _firstSession.sessionId + " floorId=" + floor.NetworkLootId + " uid=" + floor.Instance.UidText);
                    }
                }
                Pad(Vector2.zero, LookAt(aim), interact: now < _interactUntil);
            }
            else Walk(ground, aim, .95f, now);
            return true;
        }

        private MonoBehaviour FindLootTarget()
        {
            IEnumerable<MonoBehaviour> visible = FindObjectsByType<LootPickup>(FindObjectsSortMode.None)
                .Where(item => item.NetworkLootId != 0 && !item.IsSpent && item.Instance != null).Cast<MonoBehaviour>()
                .Concat(FindObjectsByType<ChestInteractable>(FindObjectsSortMode.None)
                    .Where(chest => chest.Variant != ChestVariant.Sealed && (!chest.IsRolled || chest.RemainingUnits > 0)))
                .Concat(FindObjectsByType<CorpseWorldInteractable>(FindObjectsSortMode.None));
            Vector3 origin = _actor.transform.position;
            MonoBehaviour chosen = null;
            float best = float.PositiveInfinity;
            foreach (MonoBehaviour item in visible.Where(item => !_attemptedLoot.Contains(item.GetInstanceID()) &&
                         Mathf.Abs(item.transform.position.y - origin.y) < 2.5f)
                         .OrderBy(item => Flat(item.transform.position - origin).sqrMagnitude).Take(12))
            {
                Vector3 goal = item.transform.position;
                if (!_navigator.TryFindPath(origin, goal, _candidate) || _candidate.Count == 0 ||
                    Flat(_candidate[_candidate.Count - 1] - goal).sqrMagnitude > 4f) continue;
                float cost = Flat(_candidate[0] - origin).magnitude;
                for (int i = 1; i < _candidate.Count; i++) cost += Flat(_candidate[i] - _candidate[i - 1]).magnitude;
                cost += Flat(_candidate[_candidate.Count - 1] - goal).magnitude;
                if (item is ChestInteractable chest && !chest.IsRolled) cost += chest.Variant == ChestVariant.Supply ? 4f : 2f;
                if (cost < best) { best = cost; chosen = item; }
            }
            return chosen;
        }

        private void OnLootDocument(CorpseContainerDocument document)
        {
            if (document != null && _lootPresenter != null && _lootPresenter.IsContainerUiOpenFor(document.corpseId)) _lootDocument = document;
        }

        private void TryTakeVisibleGear(float now)
        {
            var document = _lootDocument;
            if (document?.entries == null || !_lootPresenter.IsContainerUiOpenFor(document.corpseId)) return;
            var eligible = document.entries.Where(item => item?.item != null && Guid.TryParseExact(item.item.uid, "N", out _)).ToArray();
            if (eligible.Length == 0)
            {
                Log("incomplete stage=host-loot-attempt container=" + document.corpseId + " reason=no instance gear");
                CloseLootPanel();
                SkipLootTarget();
                return;
            }
            if (_lootPressed)
            {
                if (_lootMouse != null && _lootMouse.added)
                    InputSystem.QueueStateEvent(_lootMouse, new MouseState { position = _lootMouse.position.ReadValue() });
                return;
            }
            foreach (var item in eligible)
            {
                GameObject cell = GameObject.Find(LootPanel + "/Contents/Loot_" + item.entryId);
                if (cell == null || !(cell.transform is RectTransform rect)) continue;
                if (!TryLedgerEntry(document.corpseId, item.entryId, item.item.uid)) continue;
                Vector2 pixel = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
                if (!RectTransformUtility.RectangleContainsScreenPoint(rect, pixel) || pixel.x < 0 || pixel.x > Screen.width ||
                    pixel.y < 0 || pixel.y > Screen.height) continue;
                if (_lootMouse == null)
                {
                    InputSystem.RegisterLayout<ReviewLootMouse>();
                    _lootMouse = InputSystem.AddDevice<ReviewLootMouse>();
                }
                _lootMouse.MakeCurrent();
                if (_lootContainerId != document.corpseId || _lootEntryId != item.entryId)
                {
                    _lootContainerId = document.corpseId;
                    _lootEntryId = item.entryId;
                    _pendingFloorItem = null;
                    _pendingLootUid = Guid.ParseExact(item.item.uid, "N");
                    _lootHoverAt = now;
                    Log("observed stage=authority-loot-source session=" + _firstSession.sessionId + " container=" + document.corpseId +
                        " entry=" + item.entryId + " revision=" + document.revision + " uid=" + item.item.uid);
                }
                var pointer = new MouseState { position = pixel };
                if (now - _lootHoverAt >= .4f)
                {
                    pointer = pointer.WithButton(MouseButton.Right);
                    _lootPressed = true;
                    Log("intent stage=visible-loot-rmb container=" + document.corpseId + " entry=" + item.entryId + " screen=" + pixel);
                }
                InputSystem.QueueStateEvent(_lootMouse, pointer);
                return;
            }
            var pageLabel = GameObject.Find(LootPanel + "/Page")?.GetComponent<Text>();
            if (now < _nextInteract || pageLabel == null || string.IsNullOrEmpty(pageLabel.text) ||
                !int.TryParse(pageLabel.text.Split('/')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int page)) return;
            int pageForItem = eligible.Min(item => string.IsNullOrEmpty(item.slot) ? item.y / 5 + 1 : page);
            if (page != pageForItem && Click(ButtonAt(LootPanel + (page < pageForItem ? "/NextPage" : "/PreviousPage"))))
                _nextInteract = now + .65f;
        }

        private static Dictionary<ulong, CorpseContainerModel> ReadLootLedger() =>
            NetInventoryServer.Current == null ? null : LootRegistry?.GetValue(NetInventoryServer.Current) as Dictionary<ulong, CorpseContainerModel>;

        private static bool TryLedgerEntry(ulong container, ulong entry, string uid) =>
            ReadLootLedger()?.TryGetValue(container, out CorpseContainerModel model) == true &&
            model.TryGetEntry(entry, out CorpseItemView row) && row.Uid == uid;

        private bool HostHolds(Guid uid) => _actor != null && uid != Guid.Empty && CountHeld(_actor, uid) > 0;

        private static int CountHeld(PlayerRig rig, Guid uid) =>
            (rig.Inventory?.Slots.Count(slot => slot.Instance != null && slot.Instance.Uid == uid) ?? 0) +
            (rig.Equipment?.WornInstances.Count(item => item != null && item.Uid == uid) ?? 0);

        private static int CountWorldHolders(Guid uid, Dictionary<ulong, CorpseContainerModel> ledger)
        {
            int carried = NetPlayerRig.Spawned.Where(rig => rig != null && rig.Rig != null)
                .Select(rig => rig.Rig).Distinct().Sum(rig => CountHeld(rig, uid));
            int floor = FindObjectsByType<LootPickup>(FindObjectsSortMode.None)
                .Count(item => !item.IsSpent && item.Instance != null && item.Instance.Uid == uid);
            string uidText = uid.ToString("N");
            int corpse = ledger.Values.Sum(model => model.CopyEntries().Count(item => item.Uid == uidText));
            return carried + floor + corpse;
        }

        private void OnHostInventoryChanged(int id)
        {
            if (_actor != null && id == _actor.PlayerId) ObserveHostLootTransfer();
        }

        private void ObserveHostLootTransfer()
        {
            if (!_driveLoot || _joined != 1 || _lootUid != Guid.Empty || !HostHolds(_pendingLootUid) ||
                NetIdentityTable.Current?.TryGetByClient(NetworkManager.ServerClientId, out NetIdentity identity) != true || identity.Rig != _actor) return;
            var ledger = ReadLootLedger();
            if ((_pendingFloorItem != null && !_pendingFloorItem.IsSpent) || ledger == null ||
                CountWorldHolders(_pendingLootUid, ledger) != 1) return;
            _lootUid = _pendingLootUid;
            string location = _actor.Inventory.HoldsInstanceUid(_lootUid) ? "bag" : "equipment";
            Log("confirmed stage=host-exact-uid session=" + _firstSession.sessionId + " playerId=" + identity.PlayerId +
                " uid=" + _lootUid.ToString("N") + " location=" + location + " bagRevision=" + _actor.Inventory.Revision);
            // Container callbacks are synchronous on the host. The next Update closes the completed panel through its visible button.
        }

        private void ObserveHostDeathCustody(int playerId)
        {
            var ledger = ReadLootLedger();
            if (ledger == null) return;
            var entries = ledger.SelectMany(pair => pair.Value.CopyEntries().Select(item => (Container: pair, Item: item)))
                .Where(entry => entry.Item.Uid == _lootUid.ToString("N")).ToArray();
            if (entries.Length != 1 || entries[0].Container.Value.Kind != "player" || entries[0].Container.Value.SourcePlayerId != playerId ||
                CountWorldHolders(_lootUid, ledger) != 1) return;
            _lootDeathCustody = true;
            Log("confirmed stage=host-death-custody session=" + _firstSession.sessionId + " playerId=" + playerId +
                " uid=" + _lootUid.ToString("N") + " corpse=" + entries[0].Container.Key + " entry=" + entries[0].Item.EntryId);
        }

        private void SkipLootTarget()
        {
            if (_lootTarget != null) _attemptedLoot.Add(_lootTarget.GetInstanceID());
            _lootTarget = null;
            _lootDocument = null;
            _lootPressed = false;
        }

        private void CloseLootPanel()
        {
            Click(ButtonAt(LootPanel + "/Close"));
            RemoveLootMouse();
        }

        private void RemoveLootMouse()
        {
            if (_lootMouse != null && _lootMouse.added) InputSystem.RemoveDevice(_lootMouse);
            _lootMouse = null;
        }

        private void DriveHostCombat(float now)
        {
            if (_actor.IsDead || !_actor.IsInPlay || !_actor.Input.GameplayInputEnabled)
            { Pad(Vector2.zero, Vector2.zero); return; }
            Vector3 position = _actor.transform.position;
            if (now >= _nextPlanAt)
            {
                _nextPlanAt = now + .8f;
                _target = ClosestReachableHostile(position);
            }
            if (_target == null || _target.IsDead)
            { Pad(Vector2.zero, Vector2.zero); return; }
            Vector3 target = _target.CombatCenter;
            Vector3 feet = _target is Component component ? component.transform.position : target - Vector3.up;
            bool ready = Walk(feet, target, 1.4f, now);
            bool needsAttack = !_hit || (_driveLoot && _lootUid == Guid.Empty && now - _readyAfterFrames < LootBudget);
            if (needsAttack && ready && Vector3.Angle(_actor.AimDirection, target - _actor.AimOrigin) < 12f && now >= _nextAttackAt)
            {
                _nextAttackAt = now + 1.3f;
                _attackUntil = now + .25f;
                Log("intent stage=host-primary targetCombat=" + _target.CombatId + " kind=" + _target.Kind);
            }
            if (ready) Pad(Vector2.zero, LookAt(target), attack: needsAttack && now < _attackUntil);
        }

        private ICombatEntity ClosestReachableHostile(Vector3 origin)
        {
            ICombatEntity chosen = null;
            float best = float.PositiveInfinity;
            foreach (ICombatEntity candidate in CombatRegistry.All.Where(item => item is Component component && component != null &&
                         !item.IsDead && IsHostile(item) && Mathf.Abs(item.CombatCenter.y - origin.y) < 4f)
                         .OrderBy(item => Flat(item.CombatCenter - origin).sqrMagnitude).Take(8))
            {
                Vector3 goal = ((Component)candidate).transform.position;
                if (Flat(goal - origin).magnitude < 3f && Clear(origin, goal)) return candidate;
                if (!_navigator.TryFindPath(origin, goal, _candidate) || _candidate.Count == 0 ||
                    Flat(_candidate[_candidate.Count - 1] - goal).magnitude > 2f) continue;
                float distance = Flat(_candidate[0] - origin).magnitude;
                for (int i = 1; i < _candidate.Count; i++) distance += Flat(_candidate[i] - _candidate[i - 1]).magnitude;
                distance += Flat(_candidate[_candidate.Count - 1] - goal).magnitude;
                if (distance < best) { best = distance; chosen = candidate; }
            }
            return chosen;
        }

        private bool IsHostile(ICombatEntity opponent) => opponent.Kind == EntityKind.Enemy ||
            (opponent is PlayerRig rig && rig.PartyId != _actor.PartyId && rig.TryGetComponent<NetPlayerRig>(out var net) &&
             net.IsSpawned && !net.NetworkObject.IsPlayerObject && net.OwnerClientId == NetworkManager.ServerClientId);

        private void OnHit(CombatHitReport hit)
        {
            if (_finished || _joined != 1 || _actor == null || hit.Amount <= 0f) return;
            if (hit.AttackerId == _actor.CombatId && CombatRegistry.TryGet(hit.TargetId, out ICombatEntity victim) && IsHostile(victim) && !_hit)
            {
                _hit = true;
                Log("confirmed stage=host-attack-hit session=" + _firstSession.sessionId + " attackerCombat=" + hit.AttackerId +
                    " targetCombat=" + hit.TargetId + " kind=" + victim.Kind + " damage=" + hit.Amount + " weapon=" + hit.WeaponId);
            }
            if (hit.TargetId == _actor.CombatId && (!_hostDamaged || hit.Killed) &&
                CombatRegistry.TryGet(hit.AttackerId, out ICombatEntity attacker) && IsHostile(attacker))
            {
                _hostDamaged = true;
                Log("confirmed stage=host-took-hit session=" + _firstSession.sessionId + " attackerCombat=" + hit.AttackerId +
                    " kind=" + attacker.Kind + " damage=" + hit.Amount + " killed=" + hit.Killed);
            }
        }

        private bool Walk(Vector3 target, Vector3 aim, float stop, float now)
        {
            Vector3 origin = _actor.transform.position;
            if (!_moved && Flat(origin - _startPosition).sqrMagnitude > 1f)
            {
                _moved = true;
                Log("confirmed stage=ordinary-movement from=" + _startPosition + " to=" + origin);
            }
            if (Flat(origin - target).magnitude <= stop && Mathf.Abs(origin.y - target.y) < 2f && Clear(origin, target))
            { Pad(Vector2.zero, LookAt(aim)); return true; }
            if (_path.Count == 0 || _waypoint >= _path.Count || Flat(target - _routeGoal).sqrMagnitude > 1.5f)
            {
                _navigator.TryFindPath(origin, target, _path);
                _routeGoal = target;
                _waypoint = 0;
            }
            while (_waypoint < _path.Count && Flat(origin - _path[_waypoint]).sqrMagnitude < .32f) _waypoint++;
            Vector3 waypoint = _waypoint < _path.Count ? _path[_waypoint] : target;
            Vector3 delta = Flat(waypoint - origin);
            if (_stalledSince == 0f || Flat(origin - _progressPosition).sqrMagnitude > .09f)
            { _stalledSince = now; _progressPosition = origin; }
            if (now - _stalledSince > .8f && TryDoor(delta, now)) return false;
            if (_waypoint >= _path.Count && !Clear(origin, target))
            { Pad(Vector2.zero, LookAt(aim)); return false; }
            if (now - _stalledSince > 3f) { _path.Clear(); _stalledSince = now; }
            Vector3 local = Quaternion.Euler(0f, -_actor.transform.eulerAngles.y, 0f) * delta.normalized;
            Pad(new Vector2(local.x, local.z) * Mathf.Clamp(delta.magnitude, .35f, .9f),
                LookAt(Flat(origin - target).magnitude < stop + 2f ? aim : waypoint + Vector3.up * 1.15f));
            return false;
        }

        private bool TryDoor(Vector3 direction, float now)
        {
            var interactor = _actor.GetComponent<Interactor>();
            if (!(interactor?.CurrentTarget is DungeonDoorInteractable door) || door.IsOpen || !door.CanInteract(_actor, out _) ||
                Vector3.Dot(direction.normalized, Flat(door.transform.position - _actor.transform.position).normalized) < .55f) return false;
            if (now >= _nextInteract) { _interactUntil = now + .14f; _nextInteract = now + .75f; }
            Pad(Vector2.zero, LookAt(door.transform.position + Vector3.up * 1.1f), interact: now < _interactUntil);
            return true;
        }

        private Vector2 LookAt(Vector3 position)
        {
            Vector3 aim = position - _actor.AimOrigin;
            Vector3 forward = _actor.AimDirection;
            float yaw = Mathf.DeltaAngle(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg);
            float pitch = (Mathf.Atan2(aim.y, Flat(aim).magnitude) - Mathf.Atan2(forward.y, Flat(forward).magnitude)) * Mathf.Rad2Deg;
            Vector2 error = new Vector2(yaw, pitch);
            return error.sqrMagnitude < 3f ? Vector2.zero : error.normalized * Mathf.Clamp(error.magnitude / 45f, .18f, .94f);
        }

        private static Vector3 Flat(Vector3 value) => new Vector3(value.x, 0f, value.z);
        private static int LevelMask => LayerMask.GetMask(GameConfig.LevelLayerName, GameConfig.InteractLayerName);
        private static bool Clear(Vector3 origin, Vector3 groundTarget) => !Physics.Linecast(origin + Vector3.up * .9f,
            new Vector3(groundTarget.x, origin.y + .9f, groundTarget.z), LevelMask, QueryTriggerInteraction.Ignore);

        private static bool InView(Vector3 point)
        {
            Camera camera = Camera.main;
            if (camera == null) return false;
            Vector3 screen = camera.WorldToViewportPoint(point);
            return screen.z > 0f && screen.x > .05f && screen.x < .95f && screen.y > .05f && screen.y < .95f &&
                !Physics.Linecast(camera.transform.position, point, LevelMask, QueryTriggerInteraction.Ignore);
        }

        private void Pad(Vector2 move, Vector2 look, bool attack = false, bool interact = false)
        {
            if (_pad == null || !_pad.added) return;
            var state = new GamepadState { leftStick = move, rightStick = look, rightTrigger = attack ? 1f : 0f };
            InputSystem.QueueStateEvent(_pad, state.WithButton(GamepadButton.North, interact));
        }

        private void RemoveKeyboard()
        {
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            _keyboard = null;
        }

        private void Finish(string reason)
        {
            if (_finished) return;
            _finished = true;
            Missing("first-join", _joined >= 1, reason);
            Missing("ordinary-movement", _moved, reason);
            Missing("second-join", _joined == 2, reason);
            Missing("fresh-hud", _resetUi, reason);
            Missing("fresh-full-health", _resetHealth, reason);
            Missing("both-fresh-floor-one-huds", _secondAt > 0f, reason);
            if (_duoRetry) Missing("second-raid-duo-party", _duoPartyConfirmed, reason);
            if (_rendezvous) Missing("second-raid-mutual-camera", _rendezvousMutualAt > 0f && reason == "second raid reciprocal camera hold completed", reason);
            if (_host)
            {
                Missing("first-peer", _peerFirst, reason);
                Missing("host-attack-hit", _hit, reason);
                if (_driveLoot)
                {
                    Missing("host-exact-uid", _lootUid != Guid.Empty, reason);
                    Missing("host-death-custody", _lootDeathCustody, reason);
                }
                Missing("host-took-hit", _hostDamaged, reason);
                Missing("host-result-ui", _screenAt > 0f, reason);
                Missing("result-button", _retryClicked, reason);
                Missing("second-peer", _peerSecond, reason);
            }
            else
            {
                Missing("host-in-peer-camera", _peerInView, reason);
                Missing("peer-observed-host-result", _peerOutcome, reason);
            }
            RemoveKeyboard();
            RemoveLootMouse();
            if (_pad != null && _pad.added) InputSystem.RemoveDevice(_pad);
            Log("finished reason=" + reason);
        }

        private void Missing(string stage, bool confirmed, string reason)
        { if (!confirmed) Log("incomplete stage=" + stage + " reason=" + reason); }

        private void OnApplicationQuit() => Finish("process quit");

        private void OnDestroy()
        {
            GameEvents.RunEnded -= OnResult;
            if (_authority != null) _authority.HitResolved -= OnHit;
            if (_lootPresenter != null) _lootPresenter.ProofStateObserved -= OnLootDocument;
            GameEvents.InventoryChanged -= OnHostInventoryChanged;
            RemoveLootMouse();
            RemoveKeyboard();
            if (_pad != null && _pad.added) InputSystem.RemoveDevice(_pad);
        }

        private void Log(string message) => Debug.Log("[PackagedLobbyHostReview][" + _role + "] " + message);
    }
}
#endif
