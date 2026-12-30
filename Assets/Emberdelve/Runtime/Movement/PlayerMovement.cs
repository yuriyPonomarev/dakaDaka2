#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.InputLayer;
using Emberdelve.Net.Rules;
using Emberdelve.Skills;
using Emberdelve.Stats;

namespace Emberdelve.Movement
{
    /// <summary>
    /// CharacterController locomotion only: walk, sprint, crouch, jump, gravity.
    /// No class numbers live here; they arrive through ApplyClass(CharacterClassData).
    /// DesiredMoveIntent is the value a future client would send to the server.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerMovement : MonoBehaviour, Level.ITrainingMotion, Emberdelve.Player.IPreviewMotion, IDashMotion
    {
        [Header("Wiring")]
        [SerializeField] private MonoBehaviour input;
        [SerializeField] private CharacterController controller;
        [SerializeField] private Transform viewTransform;

        [Header("Physics")]
        [SerializeField] private float gravity = -19f;
        [SerializeField] private float speedChangeRate = 11f;
        [SerializeField] private float groundedOffset = -0.22f;
        [SerializeField] private float groundedRadius = 0.32f;
        [SerializeField] private LayerMask groundMask;

        [Header("Crouch")]
        [SerializeField] private float crouchTransitionSpeed = 9f;

        private CharacterClassData _class;
        private CharacterStatStack _stats;
        private StatsComponent _attributes;
        private IMovementStatus _status;
        private Func<EffectiveStatsSnapshot> _effectiveStatsSource;
        private float _horizontalSpeed;
        private float _verticalVelocity;
        private float _terminalVelocity = 55f;
        private float _currentHeight;
        private bool _crouched;
        private bool _guardActive;
        private float _speedPenalty = 1f;
        private IMoveFlowSource _flow;
        private float _jumpCooldown;
        // Reference landing slowdown: time in the air so far, and how long the slowdown after a long fall still lasts.
        private float _airTime;
        private float _landingSlowRemaining;

        /// <summary>Seconds of the landing slowdown left (0 when none).</summary>
        public float LandingSlowRemaining => _landingSlowRemaining;

        // U3A4b: tick-deterministic Step state. The Step path seeds its acceleration ramp from this planar velocity (measured as
        // the transform's own displacement over the dt that was passed in) instead of CharacterController.velocity, which Unity
        // derives from the RENDER delta time. The offline Update path never reads or writes it.
        private Vector2 _stepVelocity;
        // The last Move was stopped sideways: its planar velocity is a wall slide, not a turn (part of the predicted state).
        private bool _sideContact;

        // U3A4b: when set (owning client of a networked player), the speeds and capsule numbers come from the server's resolved values
        // instead of a class asset / attribute stack, so the client can run the same Step.
        private bool _predictionActive;
        private float _predWalk;
        private float _predSprint;
        private float _predCrouch;
        private CharacterClassData _predictionClass;

        // Dash state. The dash is a movement mode, not a teleport: it goes through the same
        // CharacterController.Move call as walking, so walls stop it and the grounded check still applies.
        private Vector3 _dashDirection;
        private float _dashSpeed;
        private float _dashTimeRemaining;
        private bool _dashBlocked;

        public bool IsCrouched => _crouched;
        public bool IsGrounded { get; private set; }
        public bool IsMoving { get; private set; }
        public bool IsDashing => _dashTimeRemaining > 0f;

        /// <summary>True when the current or most recent dash was stopped by geometry instead of finishing.</summary>
        public bool DashWasBlocked => _dashBlocked;
        public float DashProgress => _dashTimeRemaining > 0f ? 1f - Mathf.Clamp01(_dashTimeRemaining / Mathf.Max(0.01f, _dashDurationHint)) : 0f;
        public Vector3 Velocity => controller.velocity;
        public Vector3 DesiredMoveIntent { get; private set; }
        public float SpeedMultiplier { get; private set; } = 1f;

        /// <summary>The layer mask the grounded check uses (a server publishes it so a predicting client checks the same ground).</summary>
        public LayerMask GroundMask => groundMask;

        /// <summary>Seconds of dash the last cast asked for, kept for progress reporting only.</summary>
        private float _dashDurationHint = 0.22f;

        private void Awake()
        {
            if (controller == null) controller = GetComponent<CharacterController>();
            if (input == null || !(input is IPreviewControls)) input = Player.TrainingScene.ControlsFor(gameObject);
            if (viewTransform == null)
            {
                // WASD follows the active camera. On the stock rig the camera is a pitch-only child of the
                // body, so its flattened forward equals the body yaw; resolving it here also covers a rig
                // whose camera is driven independently.
                Camera cam = GetComponentInChildren<Camera>();
                if (cam != null) viewTransform = cam.transform;
            }
            _currentHeight = controller.height;
            ConfigureMoveThreshold();
        }

        public void ApplyClass(CharacterClassData data, LayerMask ground)
        {
            _class = data;
            groundMask = ground;
            _currentHeight = data.standHeight;
            controller.height = _currentHeight;
            controller.radius = 0.34f;
            controller.center = new Vector3(0f, _currentHeight * 0.5f, 0f);
            groundedRadius = controller.radius;
            ConfigureMoveThreshold();
        }

        /// <summary>
        /// Unity discards a CharacterController.Move whose length is below minMoveDistance (default 0.001 m),
        /// and its own CharacterController.minMoveDistance documentation recommends 0. At high frame rates a
        /// class-speed step is already sub-millimetre (3.5 m/s * ~0.0008 s = 0.0028 m, and the Lerp below only
        /// reaches that after several frames), so every discarded step is fed back through controller.velocity
        /// as zero and the acceleration ramp restarts forever: the player crawls instead of reaching class speed.
        ///
        /// Only this threshold is changed here. skinWidth/radius/height/center/stepOffset/slopeLimit, the
        /// collision masks, gravity and every class number stay as authored, and locomotion still goes
        /// through controller.Move, so walls, ledges and the grounded check remain the authority.
        /// Set from Awake as well as ApplyClass so a rig authored before this change (serialized default
        /// 0.001) is corrected before its first Move, and re-asserted whenever class configuration is applied.
        /// </summary>
        private void ConfigureMoveThreshold()
        {
            if (controller == null) return;
            controller.minMoveDistance = 0f;
        }

        /// <summary>Passive movement modifiers from the class kit. Null clears them.</summary>
        public void ApplyStatStack(CharacterStatStack stats) => _stats = stats;

        /// <summary>
        /// The live six-attribute owner (Docs/Design/ATTRIBUTES.md). It supplies the DEX term of the
        /// locomotion rule; the stack above still supplies the passive/gear terms. Null falls back to the
        /// pre-amendment resolution, so a movement component that was never given a class still moves.
        /// </summary>
        public void ApplyAttributeStats(StatsComponent attributes) => _attributes = attributes;

        /// <summary>Uses the rig's version-checked capture while keeping action-state speed factors local.</summary>
        public void ApplyEffectiveStatsSource(Func<EffectiveStatsSnapshot> source) => _effectiveStatsSource = source;

        /// <summary>
        /// The ground speed this character is allowed to produce for a given input state, with the DEX
        /// locomotion rule, passives, gear, guard and any temporary slow already folded in.
        ///
        /// Public and side-effect free on purpose: it is the number a future server compares a client's
        /// reported movement against, and it is the number tools can assert without needing input devices.
        /// It is also the only place these speeds are resolved - Move() below clamps its request to this
        /// result, and the attribute query it uses is the same call, so DEX is applied exactly once.
        /// </summary>
        public float ResolveGroundSpeed(bool sprintHeld, bool crouched)
        {
            if (_class == null) return 0f;

            // U3A4b: a predicting client uses the numbers the server resolved (same precedence: crouch, then sprint, then walk).
            if (_predictionActive) return crouched ? _predCrouch : (sprintHeld ? _predSprint : _predWalk);

            float speed;
            if (crouched)
            {
                speed = ResolveCrouchSpeed();
            }
            else if (sprintHeld)
            {
                speed = ResolveAuthoredSpeed(_class.sprintSpeed, SkillStat.SprintSpeed);
            }
            else
            {
                speed = ResolveWalkSpeed();
            }

            if (_guardActive) speed *= _guardMoveMultiplier > 0f ? _guardMoveMultiplier : _class.guardSpeedMultiplier;
            speed *= _speedPenalty;
            speed *= StatusSpeedMultiplier();

            // D1b: fighting penalties (held weapon, swing phase, guard stagger) - authority-side state.
            if (_flow != null) speed *= Mathf.Clamp(_flow.GetMoveFlowFactor(), 0.05f, 1f);

            return Mathf.Max(0f, speed);
        }

        /// <summary>
        /// Docs/Design/ATTRIBUTES.md walking rule, in the amendment's exact order:
        /// clamp(authoredMoveSpeed * captured DEX score curve * passive/gear multiplier
        ///       + passive/gear flat, 2, 8).
        ///
        /// The multiplier and the flat are read separately from the stack on purpose: CharacterStatStack.Get
        /// computes (base + flat) * multiplier, which is NOT the amendment's order. Sprint and crouch keep
        /// their own authored bases (see ResolveAuthoredSpeed); guard, aim, status, collision, acceleration
        /// and the requested-speed cap below are unchanged.
        /// </summary>
        public float ResolveWalkSpeed()
        {
            if (_class == null) return 0f;
            if (_predictionActive) return _predWalk;

            if (_effectiveStatsSource != null)
            {
                EffectiveStatsSnapshot snapshot = _effectiveStatsSource();
                if (snapshot.IsReady) return snapshot.WalkSpeed;
            }

            float multiplier = _stats != null ? _stats.Multiplier(SkillStat.MoveSpeed) : 1f;
            float flat = _stats != null ? _stats.Flat(SkillStat.MoveSpeed) : 0f;

            if (_attributes != null && _attributes.IsReady) return _attributes.ResolveMoveSpeed(multiplier, flat);
            return _stats != null ? _stats.Get(SkillStat.MoveSpeed, _class.moveSpeed) : _class.moveSpeed;
        }

        /// <summary>
        /// Sprint/crouch: the authored base for that mode, the same DEX factor, and that mode's own
        /// passive/gear terms. The authored base is retained rather than clamped into the walking band.
        /// </summary>
        private float ResolveAuthoredSpeed(float authoredBaseSpeed, SkillStat stat)
        {
            if (_class == null) return 0f;

            if (_effectiveStatsSource != null)
            {
                EffectiveStatsSnapshot snapshot = _effectiveStatsSource();
                if (snapshot.IsReady)
                {
                    if (stat == SkillStat.SprintSpeed) return snapshot.SprintSpeed;
                    if (stat == SkillStat.CrouchSpeed) return snapshot.CrouchSpeed;
                }
            }

            float multiplier = _stats != null ? _stats.Multiplier(stat) : 1f;
            float flat = _stats != null ? _stats.Flat(stat) : 0f;

            if (_attributes != null && _attributes.IsReady) return _attributes.ResolveAuthoredSpeed(authoredBaseSpeed, multiplier, flat);
            return _stats != null ? _stats.Get(stat, authoredBaseSpeed) : authoredBaseSpeed;
        }

        /// <summary>
        /// Reference crouch: the resolved walking speed (DEX, move passives and gear included) x the crouch modifier 0.65, then
        /// crouch-speed passives and gear (multiplier, then flat).
        /// </summary>
        private float ResolveCrouchSpeed()
        {
            if (_effectiveStatsSource != null)
            {
                EffectiveStatsSnapshot snapshot = _effectiveStatsSource();
                if (snapshot.IsReady) return snapshot.CrouchSpeed;
            }

            float multiplier = _stats != null ? _stats.Multiplier(SkillStat.CrouchSpeed) : 1f;
            float flat = _stats != null ? _stats.Flat(SkillStat.CrouchSpeed) : 0f;
            return ResolveWalkSpeed() * MovementModifierRules.Crouch * multiplier + flat;
        }

        private float StatusSpeedMultiplier()
        {
            if (_effectiveStatsSource != null)
            {
                EffectiveStatsSnapshot snapshot = _effectiveStatsSource();
                if (snapshot.IsReady) return snapshot.StatusSpeedMultiplier;
            }

            if ((_status as Component) == null) _status = GetComponent<IMovementStatus>();
            return _status != null ? _status.SpeedMultiplier : 1f;
        }

        /// <summary>
        /// Starts a dash. The direction is flattened to the ground plane, the speed is distance / duration,
        /// and nothing here moves the transform: Move() feeds the dash through the controller, which is what
        /// makes walls and ledges real obstacles instead of suggestions.
        /// </summary>
        public bool TryStartDash(Vector3 direction, float distance, float duration, int activationId = 0)
        {
            if (_flow is Emberdelve.Player.ITrainingFighter rig && rig.IsInFloorTransit) return false;
            if (controller == null || _class == null) return false;
            _dashActivationId = activationId;

            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude < 0.0001f) flat = FlatForward(transform.forward);
            flat.Normalize();

            _dashDurationHint = Mathf.Clamp(duration, 0.05f, 2f);
            float seconds = _dashDurationHint;
            float meters = Mathf.Clamp(distance, 0.5f, 20f);

            // Capped so a dash cannot out-run the physics step that has to resolve its collisions.
            _dashSpeed = Mathf.Min(meters / seconds, 24f);
            _dashDirection = flat;
            _dashTimeRemaining = seconds;
            _dashBlocked = false;
            return true;
        }

        /// <summary>True when a dash can start at all (a controller and a class are present).</summary>
        public bool CanDash => controller != null && _class != null;

        public void CancelDash()
        {
            _dashTimeRemaining = 0f;
            _dashActivationId = 0;
        }

        // ---- R1c3: the client moves, the authority validates ------------------------------------------------------

        /// <summary>
        /// Raised once when a dash that was started for an authority activation ends (time ran out or a wall stopped it),
        /// with the activation id and where the character actually is. The rig forwards it to the authority, which
        /// validates it and rolls the position back when it is dishonest. A cancelled dash (death) raises nothing.
        /// </summary>
        public event Action<int, Vector3> DashEnded;

        private int _dashActivationId;

        /// <summary>Offset from the transform to the middle of the capsule, in world units.</summary>
        public Vector3 CapsuleCenterOffset => controller != null ? Vector3.Scale(controller.center, transform.lossyScale) : Vector3.up;

        public float CapsuleRadius => controller != null ? controller.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z) : 0.34f;

        /// <summary>
        /// The authority's rollback: puts the character at <paramref name="position"/> and ends any dash. The controller is
        /// switched off around the write because a CharacterController overrides a transform assignment otherwise.
        /// </summary>
        public void TeleportTo(Vector3 position)
        {
            CancelDash();
            _airTime = 0f;
            _landingSlowRemaining = 0f;
            _horizontalSpeed = 0f;
            _verticalVelocity = 0f;
            _stepVelocity = Vector2.zero;
            _sideContact = false;
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false;
            transform.position = position;
            if (wasEnabled) controller.enabled = true;
            Physics.SyncTransforms();
        }

        // ---- U3A4b: owner prediction support ---------------------------------------------------------------------------------------

        /// <summary>
        /// Owning client of a networked player: configures this movement from the server-resolved numbers so <see cref="Step"/> can run
        /// here too. Creates a private, unsaved class instance carrying only the capsule and jump numbers (nothing else of a class is
        /// used by Step), sets the ground mask and the three speeds. Safe to call again when the server sends new numbers (the step
        /// state is kept). Refused (false) on a component that already has a real class, so the server / offline paths are never
        /// touched.
        /// </summary>
        public bool ApplyPredictionParams(in MoveParamsData p)
        {
            if (!p.IsValid || controller == null) return false;
            if (_class != null && _class != _predictionClass) return false;

            bool first = _predictionClass == null;
            if (first)
            {
                _predictionClass = ScriptableObject.CreateInstance<CharacterClassData>();
                _predictionClass.hideFlags = HideFlags.HideAndDontSave;
                _class = _predictionClass;
            }

            _predictionClass.standHeight = p.StandHeight;
            _predictionClass.crouchHeight = p.CrouchHeight;
            _predictionClass.jumpHeight = p.JumpHeight;
            groundMask = p.GroundMask;

            _predWalk = p.Walk;
            _predSprint = p.Sprint;
            _predCrouch = p.Crouch;
            _predictionActive = true;

            if (first)
            {
                _currentHeight = _crouched ? p.CrouchHeight : p.StandHeight;
                controller.height = _currentHeight;
                controller.radius = 0.34f;
                controller.center = new Vector3(0f, _currentHeight * 0.5f, 0f);
                groundedRadius = controller.radius;
                ConfigureMoveThreshold();
            }

            return true;
        }

        private void OnDestroy()
        {
            if (_predictionClass != null) Destroy(_predictionClass);
            _predictionClass = null;
        }

        // A local preview can restore a step for stair and landing fixtures.
        // Network prediction and resimulation belong to NetCode for Entities.
        public struct PreviewStep
        {
            public float VerticalVelocity, PlanarVx, PlanarVz, JumpCooldown, CapsuleHeight;
            public float AirTime, LandingSlow, DashRemaining, DashSpeed, DashDirX, DashDirZ;
            public bool SideContact, Crouched;
            public bool IsDashing => DashRemaining > 0;
        }

        public void CaptureStep(out PreviewStep state)
        {
            state = new PreviewStep
            {
                VerticalVelocity = _verticalVelocity,
                PlanarVx = _stepVelocity.x,
                PlanarVz = _stepVelocity.y,
                SideContact = _sideContact,
                JumpCooldown = _jumpCooldown,
                CapsuleHeight = _currentHeight,
                Crouched = _crouched,
                AirTime = _airTime,
                LandingSlow = _landingSlowRemaining,
                DashRemaining = _dashTimeRemaining > 0f ? _dashTimeRemaining : 0f,
                DashSpeed = _dashTimeRemaining > 0f ? _dashSpeed : 0f,
                DashDirX = _dashTimeRemaining > 0f ? _dashDirection.x : 0f,
                DashDirZ = _dashTimeRemaining > 0f ? _dashDirection.z : 0f
            };
        }

        /// <summary>Restore a local step after teleporting the preview character.</summary>
        public void RestoreStep(in PreviewStep state)
        {
            _verticalVelocity = state.VerticalVelocity;
            _stepVelocity = new Vector2(state.PlanarVx, state.PlanarVz);
            _sideContact = state.SideContact;
            _jumpCooldown = state.JumpCooldown;
            _crouched = state.Crouched;
            _airTime = state.AirTime > 0f ? state.AirTime : 0f;
            _landingSlowRemaining = state.LandingSlow > 0f ? state.LandingSlow : 0f;
            // A dash in progress is restored with its time, speed and direction. The authority activation id stays as it is: a
            // replayed dash on a client has none, so it reports nothing when it ends (only the server's own dash reports).
            if (state.IsDashing && state.DashSpeed > 0f)
            {
                _dashTimeRemaining = state.DashRemaining;
                _dashSpeed = state.DashSpeed;
                _dashDirection = new Vector3(state.DashDirX, 0f, state.DashDirZ);
                if (_dashDirection.sqrMagnitude > 0.0001f) _dashDirection.Normalize();
                if (_dashDurationHint < state.DashRemaining) _dashDurationHint = state.DashRemaining;
                _dashBlocked = false;
            }
            else _dashTimeRemaining = 0f;
            if (controller != null && state.CapsuleHeight > 0f)
            {
                _currentHeight = state.CapsuleHeight;
                controller.height = _currentHeight;
                controller.center = new Vector3(0f, _currentHeight * 0.5f, 0f);
            }
        }

        /// <summary>A small correction through the controller (walls still stop it). Keeps every velocity.</summary>
        public void NudgeBy(Vector3 delta)
        {
            if (controller == null || !controller.enabled || delta.sqrMagnitude <= 0f) return;
            controller.Move(delta);
        }

        /// <summary>Writes the position without touching any step state (unlike <see cref="TeleportTo"/>). The controller is off around the write.</summary>
        public void PlaceAt(Vector3 position)
        {
            bool wasEnabled = controller != null && controller.enabled;
            if (wasEnabled) controller.enabled = false;
            transform.position = position;
            if (wasEnabled) controller.enabled = true;
            Physics.SyncTransforms();
        }

        private void FinishDash()
        {
            int id = _dashActivationId;
            _dashActivationId = 0;
            if (id != 0) DashEnded?.Invoke(id, transform.position);
        }

        private static Vector3 FlatForward(Vector3 forward)
        {
            Vector3 flat = new Vector3(forward.x, 0f, forward.z);
            return flat.sqrMagnitude < 0.0001f ? Vector3.forward : flat.normalized;
        }

        /// <summary>Guard on or off, with the held item's guard move multiplier (0 or less = the class value).</summary>
        public void SetGuardActive(bool active, float moveMultiplier = -1f)
        {
            _guardActive = active;
            _guardMoveMultiplier = moveMultiplier > 0f && !float.IsNaN(moveMultiplier) ? Mathf.Min(1f, moveMultiplier) : -1f;
        }

        private float _guardMoveMultiplier = -1f;

        /// <summary>D1b: where the combat-flow factor (held-weapon penalty, swing phase, guard stagger) comes from. Null = none.</summary>
        public void SetFlowSource(IMoveFlowSource source) => _flow = source;

        /// <summary>Slows locomotion while a class is aiming, drawing or otherwise committed.</summary>
        public void SetSpeedPenalty(float multiplier) => _speedPenalty = Mathf.Clamp(multiplier, 0.1f, 1f);

        public void SetCrouched(bool value) => _crouched = value;

        /// <summary>
        /// U3A2: true when something other than this component's own Update drives the character - the network layer
        /// calls <see cref="Step"/> with input frames (the server for every player, later the owning client for
        /// prediction). Update then does nothing. Default false: the offline game is driven by Update exactly as before.
        /// </summary>
        public bool ExternalDriven { get; set; }

        // ---- A dead body is scenery ------------------------------------------------------------------------------------------
        // The capsule of a dead character used to stay solid, so a corpse blocked everybody (user report, 25 Nov 2026). The body
        // drops to the floor, then its controller is switched off; it comes back when the character is set up for a new run.
        private bool _corpse, _corpseDisabledController;
        private float _corpseSince;
        /// <summary>Longest a dead body keeps its capsule while it falls (seconds).</summary>
        public const float CorpseSettleLimit = 3f;
        public bool IsCorpse => _corpse;

        public void BeginCorpse()
        {
            if (_corpse) return;
            _corpse = true;
            _corpseSince = 0f;
            _verticalVelocity = Mathf.Min(_verticalVelocity, 0f);
            IsMoving = false;
            DesiredMoveIntent = Vector3.zero;
        }

        public void EndCorpse()
        {
            if (!_corpse) return;
            _corpse = false;
            if (_corpseDisabledController && controller != null) controller.enabled = true;
            _corpseDisabledController = false;
        }

        private void SettleCorpse(float dt)
        {
            if (controller == null || !controller.enabled) return;
            _corpseSince += dt;
            _verticalVelocity = Mathf.Max(-50f, _verticalVelocity + gravity * dt);
            controller.Move(Vector3.up * (_verticalVelocity * dt));
            if (controller.isGrounded || _corpseSince >= CorpseSettleLimit)
            {
                controller.enabled = false;
                _corpseDisabledController = true;
            }
        }

        private void Update()
        {
            if (_corpse) { SettleCorpse(Time.deltaTime); return; }
            if (ExternalDriven) return;
            if (_class == null || input == null || !(input is IPreviewControls controls)) return;

            // The offline path: this frame's device input and the render frame's delta time, as one input frame.
            // Movement stays relative to the live view transform here (not to a yaw number), so this path is the
            // same computation it was before Step existed.
            Vector2 move = controls.Move;
            MoveInputFrame frame = new MoveInputFrame
            {
                MoveX = move.x,
                MoveY = move.y, // Yaw stays 0: this path steers by the view transform, not by a yaw number
                Flags = MoveInputFrame.MakeFlags(controls.SprintHeld, controls.JumpPressed, controls.CrouchPressed)
            };

            StepCore(in frame, Time.deltaTime, true);
        }

        /// <summary>
        /// U3A2: advances the character by ONE input frame of <paramref name="dt"/> seconds: crouch toggle edge, capsule
        /// height, grounded check, jump and gravity, then ground movement or the dash, through the same
        /// CharacterController.Move as before. This is the one entry point a server (or a predicting client) uses; the
        /// frame carries intent only, and every number that matters (speeds, collision, position) is derived here.
        ///
        /// Movement is relative to <see cref="MoveInputFrame.Yaw"/>. Step does not rotate the body or the look pivot
        /// (applying the aim pose from the frame is the caller's job and arrives with the movement stream, U3A4).
        /// Non-finite axes are treated as no input. Does nothing before a class has been applied.
        /// </summary>
        public void Step(in MoveInputFrame frame, float dt)
        {
            if (_class == null || controller == null || _corpse) return;
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) return;
            StepCore(in frame, dt, false);
        }

        private void StepCore(in MoveInputFrame f, float dt, bool relativeToViewTransform)
        {
            if (_flow is Emberdelve.Player.ITrainingFighter rig && rig.IsInFloorTransit)
            {
                IsMoving = false;
                DesiredMoveIntent = Vector3.zero;
                return;
            }
            // U3A4b: the Step path records how far it actually moved over THIS dt; the next Step seeds its ramp from it. The offline
            // Update path (relativeToViewTransform) skips this entirely and keeps seeding from controller.velocity.
            Vector3 before = relativeToViewTransform ? Vector3.zero : transform.position;

            if (f.CrouchToggle && (!_crouched || HasHeadroomToStand())) _crouched = !_crouched;

            UpdateCapsuleHeight(dt);
            GroundedCheck();
            TrackLanding(dt);
            JumpAndGravity(dt, f.Jump);
            Move(dt, in f, relativeToViewTransform);
            if (_landingSlowRemaining > 0f) _landingSlowRemaining = Mathf.Max(0f, _landingSlowRemaining - dt);

            if (!relativeToViewTransform)
            {
                Vector3 after = transform.position;
                _stepVelocity = dt > 0f ? new Vector2((after.x - before.x) / dt, (after.z - before.z) / dt) : Vector2.zero;
            }
        }

        private static readonly Collider[] HeadroomHits = new Collider[8];

        /// <summary>
        /// True when nothing solid fills the space a standing capsule would need above the crouched one. Standing up under
        /// a low ceiling used to grow the capsule into the geometry. Own colliders and triggers do not count.
        /// </summary>
        private bool HasHeadroomToStand()
        {
            if (controller == null || _class == null) return true;
            float radius = controller.radius * 0.95f;
            Vector3 position = transform.position;
            float from = Mathf.Max(radius, _currentHeight - radius);
            float to = Mathf.Max(from, _class.standHeight - radius);
            int count = Physics.OverlapCapsuleNonAlloc(position + Vector3.up * from, position + Vector3.up * to, radius,
                HeadroomHits, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hit = HeadroomHits[i];
                if (hit == null || hit == controller || hit.transform.IsChildOf(transform)) continue;
                return false;
            }
            return true;
        }

        private void UpdateCapsuleHeight(float dt)
        {
            float target = _crouched ? _class.crouchHeight : _class.standHeight;
            _currentHeight = Mathf.MoveTowards(_currentHeight, target, dt * crouchTransitionSpeed);
            controller.height = _currentHeight;
            controller.center = new Vector3(0f, _currentHeight * 0.5f, 0f);
        }

        private void GroundedCheck()
        {
            Vector3 sphere = new Vector3(transform.position.x, transform.position.y + groundedOffset, transform.position.z);
            IsGrounded = Physics.CheckSphere(sphere, groundedRadius, groundMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>Only a fall faster than a normal jump incurs the landing penalty.</summary>
        private void TrackLanding(float dt)
        {
            if (IsGrounded)
            {
                if (MovementModifierRules.HardLanding(_airTime, _verticalVelocity, gravity, _class.jumpHeight))
                    _landingSlowRemaining = MovementModifierRules.LandingSlowTime;
                _airTime = 0f;
            }
            else _airTime = Mathf.Min(_airTime + dt, 60f);
        }

        private void JumpAndGravity(float dt, bool jumpPressed)
        {
            if (IsGrounded)
            {
                if (controller.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
                _jumpCooldown -= dt;

                if (jumpPressed && !_crouched && _jumpCooldown <= 0f)
                {
                    _verticalVelocity = Mathf.Sqrt(_class.jumpHeight * -2f * gravity);
                    _jumpCooldown = 0.2f;
                }
            }

            // The fall speed is capped at the terminal velocity (falling is negative: the cap is a floor at -terminal).
            _verticalVelocity = Mathf.Max(_verticalVelocity + gravity * dt, -_terminalVelocity);
        }

        private void Move(float dt, in MoveInputFrame frame, bool relativeToViewTransform)
        {
            if (IsDashing)
            {
                _sideContact = false;
                MoveDash(dt);
                return;
            }

            // Non-finite intent (a malformed network frame) is no intent; real device input is always finite.
            Vector2 raw = MoveInputFrame.IsFinite(frame.MoveX) && MoveInputFrame.IsFinite(frame.MoveY)
                ? new Vector2(frame.MoveX, frame.MoveY)
                : Vector2.zero;
            if (raw.sqrMagnitude > 1f) raw = raw.normalized;

            float targetSpeed = 0f;
            if (raw.sqrMagnitude > 0.01f)
            {
                // Reference movement modifiers on top of the resolved speed: backpedalling x0.6, the landing slowdown x0.65.
                targetSpeed = ResolveGroundSpeed(frame.Sprint, _crouched) * MovementModifierRules.BackwardFactor(raw.x, raw.y);
                if (_landingSlowRemaining > 0f) targetSpeed *= MovementModifierRules.Landed;
            }

            // Update path: the controller's own velocity, exactly as before. Step path (U3A4b): the dt-consistent planar velocity of the
            // previous Step, so the ramp is a function of (state, frame, dt) only and does not depend on the render frame rate.
            Vector3 direction = relativeToViewTransform
                ? ViewRelativeDirection(raw, viewTransform != null ? viewTransform : transform)
                : ViewRelativeDirection(raw, frame.Yaw);
            Vector2 previous = relativeToViewTransform
                ? new Vector2(controller.velocity.x, controller.velocity.z)
                : _stepVelocity;
            // Small steering corrections (up to 20 degrees) keep the full speed.
            // At a right angle or a reversal there is no speed to carry into the
            // new direction. Use the same acceleration as starting from rest.
            const float steeringCosine = .9396926f;
            float along = previous.x * direction.x + previous.y * direction.z;
            float currentHorizontal = Mathf.Min(previous.magnitude, Mathf.Max(0f, along) / steeringCosine);
            // Pushed along a wall the last move was cut to its share along the wall, not turned: the speed asked for is the
            // slide's over that share (exact for the controller's projection). Read as a turn, every frame cut it again and a
            // diagonal push slid at 13-39 % of the walk depending on the frame rate instead of cos 45 = 71 % (15 Dec 2026).
            if (_sideContact && along > .0001f) currentHorizontal = Mathf.Max(currentHorizontal, previous.sqrMagnitude / along);
            if (Mathf.Abs(currentHorizontal - targetSpeed) > 0.05f)
            {
                _horizontalSpeed = Mathf.Lerp(currentHorizontal, targetSpeed, dt * speedChangeRate);
            }
            else
            {
                _horizontalSpeed = targetSpeed;
            }

            // Bound the *request* to the speed this character is currently allowed to produce.
            // The Lerp above seeds from controller.velocity, and CharacterController.velocity also
            // contains contact / depenetration displacement from the previous Move (wall, enemy body,
            // chest collider). A contact spike therefore re-enters the requested speed and the
            // speedChangeRate decay keeps asking for several times the legal class/passive speed for
            // many frames (measured: intent 34.663 m/s against a resolved 5.824 m/s sprint cap).
            // Only the requested magnitude is clamped, to [0, ResolveGroundSpeed target]. The physical
            // response is left to the controller: no transform write, no velocity write, no collision
            // mask change, so walls and contacts remain the authority on where the body ends up.
            _horizontalSpeed = Mathf.Clamp(_horizontalSpeed, 0f, targetSpeed);

            IsMoving = targetSpeed > 0.05f;
            SpeedMultiplier = BaseMoveSpeed > 0f ? _horizontalSpeed / BaseMoveSpeed : 0f;

            Vector3 desired = direction * _horizontalSpeed;
            DesiredMoveIntent = desired;

            Vector3 motion = desired * dt + new Vector3(0f, _verticalVelocity, 0f) * dt;
            FollowLowerTread(ref motion);
            if (motion.sqrMagnitude > 0f) controller.Move(motion);
            _sideContact = motion.sqrMagnitude > 0f && (controller.collisionFlags & CollisionFlags.Sides) != 0;
        }

        // At walking speed the grounded gravity bias can be slower than a flight of stairs.
        // Look at the new footprint, not last Move's flags (a prediction nudge can replace them).
        private void FollowLowerTread(ref Vector3 motion)
        {
            if (!IsGrounded || motion.y >= 0f) return;
            Vector3 planar = new Vector3(motion.x, 0f, motion.z);
            float travel = planar.magnitude;
            if (travel <= -motion.y || travel > controller.radius) return;

            // A continuous slope also produces a drop between the two rays.
            // Only follow a change in height between two nearly level treads.
            const float minTreadNormalY = .9998f;
            float skin = controller.skinWidth;
            float reach = controller.stepOffset + skin;
            Vector3 next = transform.position + planar;
            if (!Physics.Raycast(next, Vector3.down, out RaycastHit lower, reach, groundMask, QueryTriggerInteraction.Ignore)
                || lower.distance <= skin - motion.y
                || lower.normal.y < minTreadNormalY) return;

            // Require a higher tread within the same footprint. A flat landing or a void
            // ahead keeps the ordinary fall. Never feed this extra displacement into gravity.
            Vector3 rear = next - planar * (controller.radius / travel) + Vector3.up * controller.radius;
            if (!Physics.Raycast(rear, Vector3.down, out RaycastHit upper, controller.radius + reach,
                    groundMask, QueryTriggerInteraction.Ignore)
                || upper.normal.y < minTreadNormalY) return;
            float drop = upper.point.y - lower.point.y;
            if (drop <= skin || drop > controller.stepOffset) return;
            motion.y = -Mathf.Min(travel, lower.distance);
        }

        /// <summary>
        /// Dash movement. Same controller call, same gravity, same grounded check as walking, so a dash into
        /// a wall is stopped by the wall and reports it. The dash ends early on a side collision rather than
        /// pushing through or sliding along an unintended path.
        /// </summary>
        private void MoveDash(float dt)
        {
            _dashTimeRemaining -= dt;

            Vector3 desired = _dashDirection * _dashSpeed;
            DesiredMoveIntent = desired;
            IsMoving = true;
            _horizontalSpeed = _dashSpeed;
            SpeedMultiplier = BaseMoveSpeed > 0f ? _dashSpeed / BaseMoveSpeed : 0f;

            CollisionFlags flags = controller.Move(desired * dt + new Vector3(0f, _verticalVelocity, 0f) * dt);

            if ((flags & CollisionFlags.Sides) != 0)
            {
                _dashBlocked = true;
                _dashTimeRemaining = 0f;
                _horizontalSpeed = 0f;
            }

            if (_dashTimeRemaining <= 0f) FinishDash();
        }

        /// <summary>
        /// The character's own resolved ordinary walking speed, so speed ratios (dash, sprint) stay
        /// comparable across classes and gear instead of using a second, differently ordered formula.
        /// </summary>
        private float BaseMoveSpeed => ResolveWalkSpeed();

        /// <summary>
        /// Maps raw move input (x = strafe, y = forward) into a world-space direction relative to the
        /// view. WASD has to follow where the player is looking; treating raw.x/raw.y as world X/Z made
        /// W always run towards world north no matter which way the camera faced.
        ///
        /// Public and static so the mapping is verifiable without input devices, and so a future server
        /// validating a client's DesiredMoveIntent applies the identical rule.
        /// </summary>
        public static Vector3 ViewRelativeDirection(Vector2 raw, Transform view)
        {
            if (view == null || raw.sqrMagnitude < 0.0001f) return Vector3.zero;

            // Flatten: pitch must not shorten ground movement, and a straight-up view still walks.
            Vector3 forward = new Vector3(view.forward.x, 0f, view.forward.z);
            Vector3 right = new Vector3(view.right.x, 0f, view.right.z);

            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;

            forward.Normalize();
            right.Normalize();

            Vector3 direction = right * raw.x + forward * raw.y;
            return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
        }

        /// <summary>
        /// The same mapping as the Transform overload, from a view yaw in degrees (world Y rotation; 0 looks along +Z,
        /// 90 along +X). This is what a server applies to a client's input frame: it has the number, not the camera.
        /// For a view whose flattened forward is (sin yaw, 0, cos yaw) the two overloads agree.
        /// </summary>
        public static Vector3 ViewRelativeDirection(Vector2 raw, float yawDegrees)
        {
            if (raw.sqrMagnitude < 0.0001f) return Vector3.zero;

            float radians = yawDegrees * Mathf.Deg2Rad;
            float sin = Mathf.Sin(radians);
            float cos = Mathf.Cos(radians);

            Vector3 forward = new Vector3(sin, 0f, cos);
            Vector3 right = new Vector3(cos, 0f, -sin);

            Vector3 direction = right * raw.x + forward * raw.y;
            return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = IsGrounded ? new Color(0.2f, 0.9f, 0.3f, 0.4f) : new Color(0.9f, 0.2f, 0.2f, 0.4f);
            Gizmos.DrawWireSphere(new Vector3(transform.position.x, transform.position.y + groundedOffset, transform.position.z), groundedRadius);
        }
    }
}
#endif
