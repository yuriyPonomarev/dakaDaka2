using System;
using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.InputLayer;
using Emberdelve.Net.Rules;
using Emberdelve.Player;
using Emberdelve.Stats;

namespace Emberdelve.Combat
{
    /// <summary>
    /// Archer draw-and-release state machine plus ammunition bookkeeping. It produces a launch intent;
    /// the authority owns projectile travel, ordered collision, and impact damage.
    /// Ordinary draw charging is LOCAL and the existing launch path still accepts its charge.
    ///
    /// U3B3: on a SERVER the rig of a remote player is <see cref="RemoteDriven"/>. The draw is then the server's own record
    /// (<see cref="ServerDraw"/>, stamped on the server clock by <see cref="ServerBeginDraw"/>), the release carries no charge, and
    /// <see cref="ServerReleaseDraw"/> measures it from that record and fires through the same <see cref="Fire(float)"/> path
    /// (and so the same authority validation) the offline game uses. Update never reads the input device of a remote-driven rig.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerRig))]
    public sealed class RangedCombat : MonoBehaviour
    {
        private const int MaxRayResults = 16;
        private static readonly RaycastHit[] _rayBuffer = new RaycastHit[MaxRayResults];

        [Header("Wiring")]
        [SerializeField] private PlayerRig rig;
        [SerializeField] private GameConfig config;

        private WeaponData _weapon;
        private int _magazine;
        private int _reserve;
        private int _maxReserve;
        private bool _drawing;
        private bool _waitingForRecovery;
        private float _drawStartedAt;
        private WeaponData _drawWeapon;
        private float _drawAuthoredTime;
        private float _drawDuration;
        private bool _reloading;
        private float _reloadTimer;
        private float _reloadDuration;
        private bool _viewBound;
        private bool _remoteGuard;
        private bool _localGuardHeld;
        private string _replicatedAmmoWeapon = "", _replicatedReloadWeapon = "";
        private int _replicatedMagazine, _replicatedReserve;
        private bool _replicatedReloading;
        private float _replicatedReloadProgress, _replicatedReloadDuration;

        public event Action<AttackIntent> AttackStarted;
        public event Action ShotFired;

        private readonly ServerDrawTimer _serverDraw = new ServerDrawTimer();

        /// <summary>U3B3: true on the server rig of a remote player (the draw is driven by network intents, see the class summary).</summary>
        public bool RemoteDriven { get; set; }

        /// <summary>U3B3: the server's record of the running draw (idle for a locally driven rig).</summary>
        public ServerDrawTimer ServerDraw => _serverDraw;

        public WeaponData Weapon => _weapon;
        public int Magazine => NetRole.IsClientOnly ? (HasAuthoritativeAmmo ? _replicatedMagazine : 0) : _magazine;
        public int Reserve => NetRole.IsClientOnly ? (HasAuthoritativeAmmo ? _replicatedReserve : 0) : _reserve;
        public bool HasAuthoritativeAmmo => NetRole.IsClientOnly ? MatchesReplicatedWeapon(_replicatedAmmoWeapon) : _viewBound;
        internal int MaxReserve => _maxReserve;
        /// <summary>R1c2: true once the combat authority pushes its ammunition record here; the numbers are then a display.</summary>
        public bool IsAuthorityView => _viewBound;
        internal bool CanAcceptAmmo(int amount) => _weapon != null && amount > 0 &&
            (long)_reserve + amount <= _maxReserve;
        /// <summary>Rounds the reserve can still take; loose arrows and bolts load up to this many from one stack.</summary>
        internal int ReserveSpace => _weapon != null ? Mathf.Max(0, _maxReserve - _reserve) : 0;
        public bool IsDrawing => _drawing;
        /// <summary>Whether the last draw ended in an accepted shot (false while drawing and after a cancel): a bow's body
        /// plays the release only after a shot, here and on every observer (15 Dec 2026).</summary>
        public bool LastDrawShot => _lastDrawShot;
        private bool _lastDrawShot;
        private float _drawReadyAt = float.NegativeInfinity;

        /// <summary>Move-speed multiplier of a ranged weapon's state: drawn or aimed, reloading, or neither (1). Bad data counts as 1.</summary>
        public static float MoveMultiplier(WeaponData weapon, bool drawing, bool reloading)
        {
            if (weapon == null || !weapon.IsRanged) return 1f;
            float m = drawing ? weapon.drawMoveMultiplier : reloading ? weapon.reloadMoveMultiplier : 1f;
            return float.IsNaN(m) || m <= 0f ? 1f : Mathf.Clamp(m, 0.1f, 1f);
        }
        /// <summary>Seconds before the next draw may begin after the last released shot (0 when free to draw).</summary>
        public float DrawRecoveryRemaining => Mathf.Max(0f, _drawReadyAt - Time.time);
        public bool IsReloading => NetRole.IsClientOnly
            ? _replicatedReloading && rig != null && (!rig.IsLocallyControlled || MatchesReplicatedWeapon(_replicatedReloadWeapon)) && !rig.IsDead && !rig.IsExtracted
            : _reloading;
        /// <summary>Local accepted press capture; U3B must own equivalent server-clock begin/cancel state.</summary>
        public float ActiveDrawDuration => _drawing ? _drawDuration : 0f;
        public float ActiveAuthoredDrawTime => _drawing ? _drawAuthoredTime : 0f;
        public float Charge => _drawing && _drawDuration > 0f
            ? Mathf.Clamp01((Time.time - _drawStartedAt) / _drawDuration) : 0f;
        public float ReloadDuration => NetRole.IsClientOnly ? (IsReloading ? _replicatedReloadDuration : 0f) : _reloadDuration;
        public float ReloadProgress => NetRole.IsClientOnly ? (IsReloading ? _replicatedReloadProgress : 0f)
            : _reloading && _reloadDuration > 0f ? 1f - Mathf.Clamp01(_reloadTimer / _reloadDuration) : 0f;

        private bool MatchesReplicatedWeapon(string id) => rig != null && rig.ActiveWeapon != null
            && rig.ActiveWeapon.IsRanged && !string.IsNullOrEmpty(id) && rig.ActiveWeapon.weaponId == id;

        // Presentation only, including disabled client components. These never feed the authority kit.
        public void ApplyReplicatedAmmo(string weaponId, int magazine, int reserve)
        {
            if (!NetRole.IsClientOnly) return;
            if (rig == null) rig = GetComponent<PlayerRig>();
            bool valid = magazine >= 0 && magazine <= 99 && reserve >= 0 && !string.IsNullOrEmpty(weaponId);
            _replicatedAmmoWeapon = valid ? weaponId : "";
            _replicatedMagazine = valid ? magazine : 0;
            _replicatedReserve = valid ? reserve : 0;
        }

        public void ApplyReplicatedReload(string weaponId, bool reloading, float progress, float duration)
        {
            if (!NetRole.IsClientOnly) return;
            if (rig == null) rig = GetComponent<PlayerRig>();
            bool valid = !string.IsNullOrEmpty(weaponId) && !float.IsNaN(progress) && !float.IsInfinity(progress)
                && progress >= 0f && progress <= 1f && !float.IsNaN(duration) && !float.IsInfinity(duration)
                && duration > 0f && duration <= 120f;
            _replicatedReloadWeapon = valid ? weaponId : "";
            _replicatedReloading = valid && reloading;
            _replicatedReloadProgress = valid ? progress : 0f;
            _replicatedReloadDuration = valid ? duration : 0f;
        }

        /// <summary>R7: the player this component belongs to; every event it raises carries it (0 = no player, e.g. a bare bag in a tool).</summary>
        private int OwnerId
        {
            get
            {
                if (rig == null) rig = GetComponent<PlayerRig>();
                return rig != null ? rig.PlayerId : GameEvents.NoPlayer;
            }
        }

        private void Awake()
        {
            if (rig == null) rig = GetComponent<PlayerRig>();
        }

        /// <summary>
        /// startingMagazine = -1 means "full magazine". A non-negative value restores a partially spent
        /// magazine, which is what ClassLoadout needs so ammo survives a weapon swap instead of refilling
        /// for free.
        /// </summary>
        public void Initialize(WeaponData weapon, int startingReserve = 0, int maxReserve = 0, int startingMagazine = -1)
        {
            InitializeLocal(weapon, startingReserve, maxReserve, startingMagazine);

            // R1c2: the hand changed, so the authority's record learns it. Pools it already holds win over what is passed
            // here (a swap is not a refill); only a weapon it has never seen is adopted.
            if (rig == null) rig = GetComponent<PlayerRig>();
            if (rig != null) rig.SeedKit(KitSeedReason.Weapon);
        }

        private void InitializeLocal(WeaponData weapon, int startingReserve, int maxReserve, int startingMagazine)
        {
            CancelDraw();
            _remoteGuard = false;
            _localGuardHeld = false;
            if (rig != null) rig.SetGuardHeld(false);
            _weapon = weapon;
            _reloadTimer = _reloadDuration = 0f;

            if (weapon == null || !weapon.IsRanged)
            {
                // B1: a reload or draw that was running does not survive the weapon leaving the hand (nothing is refunded or
                // granted: the magazine was already stored by the loadout, an unfinished reload adds no rounds).
                _drawing = false;
                _reloading = false;
                enabled = false;
                return;
            }

            int capacity = Mathf.Clamp(weapon.magazineSize, 1, 99);
            _magazine = startingMagazine < 0 ? capacity : Mathf.Clamp(startingMagazine, 0, capacity);
            _maxReserve = Mathf.Max(0, maxReserve);
            _reserve = Mathf.Clamp(startingReserve, 0, _maxReserve);
            _drawing = false;
            _reloading = false;

            GameEvents.RaiseAmmo(OwnerId, _magazine, _reserve);
        }

        private void Update()
        {
            if (RemoteDriven) { UpdateRemoteDriven(); return; }
            if (_weapon == null || !_weapon.IsRanged || rig == null) { CancelDraw(); if (rig != null) rig.SetGuardHeld(false); return; }

            EmberdelveInput input = rig.Input;
            if (input == null || !input.GameplayInputEnabled || input.QuickWheelCaptured || InventoryInputFocus.OwnsEscape) { CancelDraw(); rig.SetGuardHeld(false); return; }

            if (rig.IsDead || rig.IsExtracted || rig.WeaponInputSuppressed)
            {
                CancelDraw();
                rig.SetGuardHeld(false);
                return;
            }

            var skills = rig.GetComponent<Emberdelve.Skills.SkillCaster>();
            if (skills != null) skills.PollSkillInput();
            if (skills != null && skills.SuppressPrimary) { CancelDraw(); rig.SetGuardHeld(false); return; }

            bool requestedGuard = input.SecondaryHeld && !input.QuickWheelCaptured;
            if (requestedGuard != _localGuardHeld)
            {
                _localGuardHeld = requestedGuard;
                SetRemoteGuard(requestedGuard);
            }
            bool guard = _remoteGuard && _weapon.CanRangedGuard && !_reloading;
            rig.SetGuardHeld(guard);
            if (guard) { CancelDraw(); return; }
            if (_drawing && _drawWeapon != _weapon) CancelDraw();

            float dt = Time.deltaTime;

            if (_reloading)
            {
                // R1c2: with a kit record the authority runs the timer and moves the rounds.
                if (!_viewBound)
                {
                    _reloadTimer -= dt;
                    if (_reloadTimer <= 0f) FinishReload();
                }
            }
            else if ((input.ReloadPressed || (_weapon.reloadWhileHeld && input.ReloadHeld))
                && (!_weapon.reloadWhileHeld || !_drawing) && CanReload)
            {
                if (_viewBound) RequestReload();
                else StartReload();
            }

            // Remember only a fresh press on this bow. A held button coming back from UI cannot arm it.
            // Mouse up and down can share an input update. The release belongs only to the old draw.
            bool recoveringBow = _weapon.releaseRecoverySeconds > 0f;
            bool repressed = input.PrimaryReleased && input.PrimaryPressed && input.PrimaryHeld && recoveringBow;
            bool releaseDraw = input.PrimaryReleased && (_drawing || !repressed);
            bool canDraw = !_drawing && !_reloading && _magazine > 0;
            if (!canDraw || !input.PrimaryHeld || releaseDraw) _waitingForRecovery = false;
            else if (input.PrimaryPressed && recoveringBow && Time.time < _drawReadyAt)
                _waitingForRecovery = true;

            if (canDraw && (input.PrimaryPressed || _waitingForRecovery) && Time.time >= _drawReadyAt)
            {
                _waitingForRecovery = false;
                _drawWeapon = _weapon;
                _drawAuthoredTime = _weapon.drawTime;
                _drawDuration = ActionSpeedRules.DrawDuration(_drawAuthoredTime, rig.ActionSpeedFactor);
                _drawing = true;
                _lastDrawShot = false;
                _drawStartedAt = Time.time;
            }

            // Device resets cancel the action without a release edge. Never fire or keep aiming on a lost hold.
            if (recoveringBow && _drawing && !input.PrimaryHeld && !releaseDraw) CancelDraw();

            if (_drawing)
            {
                rig.SetDrawVisual(Charge);
                rig.SetAimingPenalty(MoveMultiplier(_weapon, true, false));

                if (releaseDraw)
                {
                    float charge = Charge;
                    WeaponData drawnWeapon = _drawWeapon;
                    CancelDraw();
                    _waitingForRecovery = repressed;

                    if (charge >= drawnWeapon.minChargeToFire) Fire(charge);
                    else GameEvents.RaiseToast(OwnerId, "Shot released too early");
                }
            }
            else
            {
                rig.SetDrawVisual(0f);
                rig.SetAimingPenalty(MoveMultiplier(_weapon, false, IsReloading));
            }
        }

        /// <summary>U3B3: per-frame upkeep of a remote-driven rig: the server draw dies with the weapon, the wielder, a reload or an abandoned client.</summary>
        private void UpdateRemoteDriven()
        {
            if (_weapon == null || !_weapon.IsRanged || rig == null || rig.IsDead || rig.WeaponInputSuppressed || _reloading)
            { CancelDraw(); _remoteGuard = false; if (rig != null) rig.SetGuardHeld(false); return; }
            rig.SetGuardHeld(_remoteGuard && _weapon.CanRangedGuard);
            if (_remoteGuard) { CancelDraw(); return; }
            if (_drawing && (_drawWeapon != _weapon || _serverDraw.IsStale(Time.time))) CancelDraw();

            if (_drawing)
            {
                rig.SetDrawVisual(Charge);
                rig.SetAimingPenalty(MoveMultiplier(_weapon, true, false));
            }
            else
            {
                rig.SetDrawVisual(0f);
                rig.SetAimingPenalty(MoveMultiplier(_weapon, false, IsReloading));
            }
        }

        /// <summary>
        /// U3B3, server: the wielder pressed the primary button with a ranged weapon. Starts the SERVER's draw clock (the same duration the
        /// offline press resolves: weapon draw time and the wielder's action speed). False with a reason when nothing started.
        /// </summary>
        public bool ServerBeginDraw(out CombatRefusalCode refusal)
        {
            refusal = CombatRefusalCode.None;
            if (!RemoteDriven) { refusal = CombatRefusalCode.Unsupported; return false; }
            if (rig == null || rig.IsHoldingUtility || _weapon == null || !_weapon.IsRanged) { refusal = CombatRefusalCode.WrongWeapon; return false; }
            if (rig.IsDead) { refusal = CombatRefusalCode.Dead; return false; }
            if (rig.IsGuarding || _remoteGuard) { refusal = CombatRefusalCode.Guarding; return false; }
            if (_reloading || _magazine <= 0) { refusal = CombatRefusalCode.NoAmmo; return false; }
            if (_drawing) { refusal = CombatRefusalCode.AlreadyDrawing; return false; }
            if (Time.time < _drawReadyAt) { refusal = CombatRefusalCode.TooEarly; return false; }

            float authored = _weapon.drawTime;
            float duration = ActionSpeedRules.DrawDuration(authored, rig.ActionSpeedFactor);
            if (!_serverDraw.Begin(Time.time, duration, _weapon.minChargeToFire)) { refusal = CombatRefusalCode.Unsupported; return false; }

            _drawWeapon = _weapon;
            _drawAuthoredTime = authored;
            _drawDuration = duration;
            _drawing = true;
            _lastDrawShot = false;
            _drawStartedAt = Time.time;
            return true;
        }

        /// <summary>
        /// U3B3, server: the wielder released the primary button. The charge is measured from the server's own draw record; a release before
        /// the weapon's minimum charge fires nothing and spends nothing. A release that qualifies goes through <see cref="Fire(float)"/>,
        /// i.e. the authority's launch validation (sequence, cooldown, ammunition, aim, muzzle). <paramref name="charge"/> is the measured
        /// charge in every outcome; <paramref name="authorityReason"/> is the authority's refusal text when it refused the launch.
        /// </summary>
        public bool ServerReleaseDraw(out CombatRefusalCode refusal, out float charge, out string authorityReason)
        {
            refusal = CombatRefusalCode.None;
            charge = 0f;
            authorityReason = string.Empty;
            if (!RemoteDriven) { refusal = CombatRefusalCode.Unsupported; return false; }
            if (!_drawing || !_serverDraw.IsDrawing) { CancelDraw(); refusal = CombatRefusalCode.NotDrawing; return false; }

            WeaponData drawn = _drawWeapon;
            DrawReleaseResult result = _serverDraw.Release(Time.time);
            charge = result.Charge;
            CancelDraw();

            if (rig == null || rig.IsDead) { refusal = CombatRefusalCode.Dead; return false; }
            if (result.Outcome == DrawReleaseOutcome.NotDrawing) { refusal = CombatRefusalCode.NotDrawing; return false; }
            if (result.Outcome == DrawReleaseOutcome.TooEarly) { refusal = CombatRefusalCode.TooEarly; return false; }
            if (drawn == null || drawn != _weapon) { refusal = CombatRefusalCode.WrongWeapon; return false; }

            if (!FireCore(result.Charge, out authorityReason)) { refusal = CombatRefusalCode.Authority; return false; }
            return true;
        }

        public CombatRefusalCode ServerRequestReload()
        {
            if (!RemoteDriven) return CombatRefusalCode.Unsupported;
            if (rig == null || _weapon == null || !_weapon.IsRanged) return CombatRefusalCode.WrongWeapon;
            if (rig.IsDead) return CombatRefusalCode.Dead;
            if (rig.IsGuarding || _remoteGuard) return CombatRefusalCode.Guarding;
            if (_reloading) return CombatRefusalCode.TooEarly;
            if (!GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority)
                || !authority.TryStartReload(rig.CombatSender, rig.CombatId, out _)) return CombatRefusalCode.NoAmmo;
            CancelDraw();
            return CombatRefusalCode.None;
        }

        public CombatRefusalCode SetRemoteGuard(bool held)
        {
            if (!held) { _remoteGuard = false; if (rig != null) rig.SetGuardHeld(false); return CombatRefusalCode.None; }
            if (rig == null || _weapon == null || !_weapon.CanRangedGuard || !rig.CanGuard) return CombatRefusalCode.CannotGuard;
            if (_reloading) return CombatRefusalCode.TooEarly;
            CancelDraw();
            _remoteGuard = true;
            rig.SetGuardHeld(true);
            return CombatRefusalCode.None;
        }

        private bool CanReload => _magazine < _weapon.magazineSize && _reserve > 0;

        private void StartReload()
        {
            _reloading = true;
            _reloadDuration = ActionSpeedRules.ReloadDuration(_weapon.reloadTime, rig != null ? rig.ActionSpeedFactor : 1f);
            _reloadTimer = _reloadDuration;
            CancelDraw();
            GameEvents.RaiseToast(OwnerId, "Reloading...");
        }

        private void RequestReload()
        {
            if (!GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority)) return;
            if (!authority.TryStartReload(rig.CombatSender, rig.CombatId, out _)) return;

            // The authority has started it (and pushed _reloading/_reloadTimer back into this view).
            CancelDraw();
            GameEvents.RaiseToast(OwnerId, "Reloading...");
        }

        /// <summary>R1c2: the authority's ammunition record for the weapon in hand. This component only displays it.</summary>
        internal void ApplyKitView(in KitView view)
        {
            _viewBound = true;
            if (_weapon == null || !_weapon.IsRanged || !view.HasActiveAmmo || view.ActiveWeaponId != _weapon.weaponId) return;
            if (rig != null && rig.Loadout != null && !string.IsNullOrEmpty(view.AmmoPoolId)
                && view.AmmoPoolId != rig.Loadout.ActiveAmmoPoolId) return;

            bool changed = _magazine != view.Magazine || _reserve != view.Reserve;
            _magazine = view.Magazine;
            _reserve = view.Reserve;
            _maxReserve = view.MaxReserve;
            _reloading = view.Reloading;
            _reloadTimer = view.ReloadRemaining;
            _reloadDuration = view.ReloadDuration;
            if (_reloading) CancelDraw();
            if (changed) GameEvents.RaiseAmmo(OwnerId, _magazine, _reserve);
        }

        private void FinishReload()
        {
            _reloading = false;
            _reloadTimer = _reloadDuration = 0f;
            int need = _weapon.magazineSize - _magazine;
            int taken = Mathf.Min(need, _reserve);
            _magazine += taken;
            _reserve -= taken;
            GameEvents.RaiseAmmo(OwnerId, _magazine, _reserve);
        }

        internal void AddAmmo(int amount)
        {
            if (_weapon == null || amount <= 0) return;

            // R1c2: a reserve grant (inventory use, pickup) is an authority operation once a kit record exists.
            if (_viewBound && rig != null && GameServices.TryGet<ICombatAuthority>(out ICombatAuthority granting)
                && granting is LocalCombatAuthority local && local.HostGrantReserve(rig.CombatId, amount))
            {
                return;
            }

            _reserve = _maxReserve > 0 ? Mathf.Min(_reserve + amount, _maxReserve) : _reserve + amount;
            GameEvents.RaiseAmmo(OwnerId, _magazine, _reserve);
        }

        /// <summary>
        /// Ammunition check for skills and tools: the magazine is the only pool, so a skill that wants N
        /// rounds has to find N rounds in the weapon the player is actually holding.
        /// </summary>
        public bool HasAmmo(int count) => _weapon != null && _weapon.IsRanged && _magazine >= Mathf.Max(0, count);

        /// <summary>
        /// Spends rounds from the magazine without reloading and without refilling anything. Returns false
        /// and changes nothing when the magazine cannot cover the request.
        /// </summary>
        public bool TryConsumeAmmo(int count)
        {
            int needed = Mathf.Max(0, count);
            if (needed == 0) return true;
            if (!HasAmmo(needed)) return false;

            _magazine -= needed;
            GameEvents.RaiseAmmo(OwnerId, _magazine, _reserve);
            return true;
        }

        /// <summary>
        /// Gives rounds back to the magazine (never above its capacity). Used by the combat authority when it
        /// cancels an activation it had already charged ammo for.
        /// </summary>
        internal void RefundAmmo(int count)
        {
            if (_weapon == null || !_weapon.IsRanged || count <= 0) return;
            _magazine = Mathf.Min(Mathf.Clamp(_weapon.magazineSize, 1, 99), _magazine + count);
            GameEvents.RaiseAmmo(OwnerId, _magazine, _reserve);
        }

        /// <summary>Abandons an in-progress draw, e.g. because a skill is about to fire instead.</summary>
        public void CancelDraw()
        {
            _waitingForRecovery = false;
            _serverDraw.Cancel();
            _drawing = false;
            _drawWeapon = null;
            _drawStartedAt = _drawAuthoredTime = _drawDuration = 0f;
            if (rig != null)
            {
                rig.SetDrawVisual(0f);
                rig.SetAimingPenalty(1f);
            }
        }

        /// <summary>
        /// Resolves one shot. Public so input, tools and a future networked input source share one path;
        /// damage is still computed by the combat authority from validated geometry only.
        /// </summary>
        public void Fire(float charge = 1f)
        {
            FireCore(charge, out _);
        }

        /// <summary>The body of <see cref="Fire(float)"/>; returns whether the authority accepted the launch and, if not, its reason text.</summary>
        private bool FireCore(float charge, out string rejectReason)
        {
            rejectReason = string.Empty;
            if (rig == null || rig.IsGuarding || _remoteGuard) { rejectReason = "guarding"; return false; }
            // Sequence is allocated per combat id, not per component: swapping between a bow and a
            // rapier must not make the second weapon's first attack look like a replayed command.
            int sequence = CombatRegistry.NextSequence(rig.CombatId);

            Vector3 muzzle = rig.GetMuzzlePosition();
            Vector3 direction = rig.AimDirection;
            float range = Mathf.Max(1f, _weapon.rangedRange);
            AttackIntent intent = new AttackIntent(rig.CombatId, rig.Kind, _weapon, charge, muzzle, direction,
                range, sequence, Time.time);
            bool accepted = GameServices.TryGet<ICombatAuthority>(out ICombatAuthority authority)
                            && authority.LaunchProjectile(rig.CombatSender, intent, out rejectReason);
            // The weapon recovers from the release before the next draw (the reference bow's follow-through).
            if (accepted) _drawReadyAt = Time.time + Mathf.Max(0f, _weapon.releaseRecoverySeconds);
            _lastDrawShot = accepted;

            CombatDiagnostics.Log("ranged-shot",
                $"[RangedCombat] projectile #{sequence} ({_weapon.weaponId}) charge {charge:F2}, accepted={accepted}", this);

            // A rejected launch still consumes the fired round locally, matching the old miss/rejection path.
            // Accepted launches spend it once on the authority.
            if (!accepted)
            {
                if (_viewBound && GameServices.TryGet<ICombatAuthority>(out ICombatAuthority forfeiting)
                    && forfeiting.TryForfeitRound(rig.CombatSender, rig.CombatId))
                {
                    // the record lost the round and pushed it back into this view
                }
                else _magazine = Mathf.Max(0, _magazine - 1);
            }
            GameEvents.RaiseAmmo(OwnerId, _magazine, _reserve);

            AttackStarted?.Invoke(intent);
            ShotFired?.Invoke();

            if (_magazine == 0) GameEvents.RaiseToast(OwnerId, $"Out of {(_weapon != null && !string.IsNullOrEmpty(_weapon.ammoDisplayName) ? _weapon.ammoDisplayName : "ammo")} - press R to reload");
            return accepted;
        }

        private void OnDisable()
        {
            _remoteGuard = false;
            _localGuardHeld = false;
            if (rig != null) rig.SetGuardHeld(false);
            CancelDraw();
            if (rig != null) rig.SetAimingPenalty(1f);
        }
    }
}
