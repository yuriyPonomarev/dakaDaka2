using UnityEngine;
using Emberdelve.Data;
using Mob = Emberdelve.Rules.CryptPostPlan.Kind;
using Tick = Unity.NetCode.NetworkTick;
using Emberdelve.Combat;
using Emberdelve.Core;

namespace Emberdelve.AI
{
    /// <summary>
    /// V2 presentation only: drives the skeleton model's Animator from the state the EnemyAgent already exposes. It READS
    /// EnemyAgent / EnemyBrain / HealthComponent and never writes gameplay state (no damage, no movement, no timers): the
    /// agent still moves the root transform and the brain still owns every timing, so the colliders, hit volumes and the
    /// telegraph are exactly what they were with the blockout cubes.
    ///
    /// Animator contract (built by EmberdelveEnemyVisualFactory): Speed (float, m/s), AttackSpeed (float, playback
    /// multiplier of the Attack state), Attack and Hit (triggers), Dead (bool); states Idle, Walk, Run, Attack, Hit, Death.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyVisualDriver : MonoBehaviour, View.ISliceMonster
    {
        public const string SpeedParameter = "Speed";
        public const string AttackSpeedParameter = "AttackSpeed";
        public const string AttackTrigger = "Attack";
        public const string HitTrigger = "Hit";
        public const string DeadParameter = "Dead";

        [SerializeField] private Animator animator;
        [SerializeField] private ParticleSystem bloodEffect;
        [Tooltip("Seconds the measured speed takes to settle (smoothing of the finite difference of the root position).")]
        [SerializeField] private float speedSmoothing = 0.08f;


#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Player.IPreviewEnemy _source;
        private Player.IPreviewEnemy _agent => _source?.Actor != null ? _source : null;
#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static bool DrawAttackLine => Player.PreviewScene.DrawAttackLine?.Invoke() ?? true;
#else
        private static bool DrawAttackLine => true;
#endif
        private byte _soundPhase;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Player.IPreviewHealth _health;
        private Vector3 _lastPosition;
#endif
        private float _speed;
        private bool _phaseDriven;
        private bool _restDriven;
        private bool _releasing;
        /// <summary>The skeleton axeman plays its attack clip out after the recovery (the way back to ready) instead of blending to idle.</summary>
        private bool _tail;
        /// <summary>Ground speed (m/s) above which a body still playing its way back hands over to locomotion.</summary>
        public const float TailBreakSpeed = 0.6f;
        /// <summary>Blend from a broken-off way back into locomotion (s).</summary>
        public const float TailBreakBlend = 0.3f;
        private float _blendInUntil;
        private float _lastTarget;
        private const float AttackBlendIn = 0.12f;
        private const float RecoveryHoldFraction = 0.35f;
        private float _attackPlayedAt = -10f;
        private float _attackPlaybackDuration;
        private float _attackClipLength = 1f;
        private float _overheadClipLength = 1f;
        private bool _hasOverhead;
        /// <summary>The visual is the skeleton axeman's body (its controller has the axeman's own attack states).</summary>
        private bool _axemanBody;
        private int _phaseVariant;
        private int _phaseChosen;
        private EnemyBowRig _bowRig;
        private LocomotionStrides _strides;
        private Vector3 _velocity;
        private float _bodyTurn;
        private int _locoScaleHash;
        private bool _hasLocoScale;
        private bool _dead;
        private bool _hasParameters;
        private int _speedHash, _attackSpeedHash, _attackHash, _hitHash, _deadHash;
        private int _alarmedHash;
        private bool _hasAlarmed;

        public Animator Animator => animator;

        /// <summary>Smoothed horizontal speed (m/s) currently fed to the animator.</summary>
        public float MeasuredSpeed => _speed;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _source = GetComponentInParent<Player.IPreviewEnemy>();
            if (_agent != null) Emberdelve.Feedback.SceneAudio.Preview.Footsteps(_agent.Actor.gameObject);
#endif

            _speedHash = Animator.StringToHash(SpeedParameter);
            _attackSpeedHash = Animator.StringToHash(AttackSpeedParameter);
            _attackHash = Animator.StringToHash(AttackTrigger);
            _hitHash = Animator.StringToHash(HitTrigger);
            _deadHash = Animator.StringToHash(DeadParameter);

            if (animator != null)
            {
                // The agent moves the root; a clip must never move it (or the model away from its colliders).
                animator.applyRootMotion = false;
                SkeletonBreak.Warm(animator);
                _hasParameters = animator.runtimeAnimatorController != null;
                CacheAttackClipLength();
                _hasOverhead = animator.runtimeAnimatorController != null && animator.HasState(0, Animator.StringToHash(EnemyAttackPhase.OverheadState));
                _axemanBody = animator.runtimeAnimatorController != null && animator.HasState(0, Animator.StringToHash(SkeletonAxemanTimeline.States[0]));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (_agent != null) _agent.BindAxeClips(_axemanBody);
#endif
            }
            _bowRig = GetComponent<EnemyBowRig>();
            _strides = GetComponent<LocomotionStrides>();
            _locoScaleHash = Animator.StringToHash(LocomotionGait.ScaleParameter);
            _alarmedHash = Animator.StringToHash(EnemyAnimationParameters.Alarmed);
            if (animator != null)
                foreach (AnimatorControllerParameter p in animator.parameters)
                {
                    if (p.nameHash == _locoScaleHash && p.type == AnimatorControllerParameterType.Float) _hasLocoScale = true;
                    if (p.nameHash == _alarmedHash && p.type == AnimatorControllerParameterType.Bool) _hasAlarmed = true;
                }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void Start()
        {
            if (_agent == null) return;

            _lastPosition = _agent.Actor.transform.position;
            _health = _agent.Vitals;
            if (_health != null) _health.Damaged += HandleDamaged;
        }
#endif

        // The scattered pieces have a world-space physics root, independent of
        // the animator. Keep them for this actor's lifetime, including after looting.
        private SkeletonBreak _remains;
        GameObject View.ISliceMonster.LootBody => _remains && _remains.Scattered ? _remains.gameObject : gameObject;

        private void OnDisable()
        {
            if (_remains) _remains.ShowPieces(false);
        }

        private void OnEnable()
        {
            if (_remains) _remains.ShowPieces(true);
        }

        private void OnDestroy()
        {
            if (_remains) Destroy(_remains.gameObject);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_health != null) _health.Damaged -= HandleDamaged;
#endif
        }

        /// <summary>Length of the clip a state plays, found by the clip's or the state's name; <paramref name="fallback"/> when unknown.</summary>
        private float ClipLengthOf(string state, float fallback)
        {
            RuntimeAnimatorController controller = animator != null ? animator.runtimeAnimatorController : null;
            if (controller == null) return fallback;
            foreach (AnimationClip clip in controller.animationClips)
                if (clip != null && clip.name == state) return Mathf.Max(0.2f, clip.length);
            return fallback;
        }

        private void CacheAttackClipLength()
        {
            RuntimeAnimatorController controller = animator.runtimeAnimatorController;
            if (controller == null) return;

            AnimationClip[] clips = controller.animationClips;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null) continue;
                if (clips[i].name.IndexOf(EnemyAttackPhase.OverheadState, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _overheadClipLength = Mathf.Max(0.2f, clips[i].length);
                else if (clips[i].name.IndexOf("Attack", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _attackClipLength = Mathf.Max(0.2f, clips[i].length);
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void LateUpdate()
        {
            if (animator == null || !_hasParameters || _agent == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            EnemyDormantPose.BlendShieldArm(animator, !_agent.IsDead && !_agent.IsDormant && !_agent.IsWaking, dt);
            if (_agent.IsDead)
            {
                EnemyDormantPose.FinishDead(animator, ref _restDriven);
                if (!_dead)
                {
                    _dead = true;
                    SkeletonBreak.Arm(animator);
                    Emberdelve.Feedback.SceneAudio.PlayAttached(Emberdelve.Feedback.WorldSound.EnemyDeath, _agent.Actor.transform, Vector3.up, .65f);
                    animator.ResetTrigger(_attackHash);
                    animator.ResetTrigger(_hitHash);
                    animator.SetBool(_deadHash, true);
                }

                animator.SetFloat(_speedHash, 0f);
                return;
            }

            if (EnemyDormantPose.Apply(animator, _agent.IsDormant, _agent.IsWaking,
                _agent.WakeElapsed, ref _restDriven))
            {
                _speed = 0f;
                _lastPosition = _agent.Actor.transform.position;
                _agent.RefreshDormantHitPose(animator);
                return;
            }
            _agent.RefreshDormantHitPose(animator);

            // Locomotion: the agent moves the root transform, so the animator speed is the measured ground speed.
            Vector3 position = _agent.Actor.transform.position;
            Vector3 delta = position - _lastPosition;
            delta.y = 0f;
            _lastPosition = position;

            float raw = delta.magnitude / dt;
            float blend = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, speedSmoothing));
            _speed = Mathf.Lerp(_speed, raw, blend);
            _velocity = Vector3.Lerp(_velocity, delta / dt, blend);
            animator.SetFloat(_speedHash, _speed);
            if (_hasAlarmed) animator.SetBool(_alarmedHash, _agent.IsRingingAlarm);

            EnemyAttackPhase phase = _agent.AttackPresentation;
            ApplyGait(phase.Phase == 0, dt);
            bool archer = _agent.IsArcher;
            bool caster = _agent.IsCaster;
            // A caster's charge cue runs from the start of its windup and ends in the throw, so the release itself adds nothing.
            if (caster && phase.Phase == 1 && _soundPhase != 1)
                Emberdelve.Feedback.SceneAudio.PlayAttached(Emberdelve.Feedback.WorldSound.FireballCharge, _agent.Actor.transform, Vector3.up * 1.5f, .9f);
            if (!caster && phase.Phase == 2 && _soundPhase != 2)
                Emberdelve.Feedback.SceneAudio.PlayAttached(archer ? Emberdelve.Feedback.WorldSound.Bow :
                    _agent.UsesCinderClub ? Emberdelve.Feedback.WorldSound.BluntSwing : Emberdelve.Feedback.WorldSound.Swing, _agent.Actor.transform, Vector3.up, .8f);
            _soundPhase = phase.Phase;
            if (_bowRig != null)
            {
                float bowTime = archer ? phase.ArcherNormalizedTime() : 0f;
                _bowRig.SetRaise(archer ? EnemyAttackPhase.ArcherBowRaise(bowTime) : 0f);
                _bowRig.SetDraw(archer && phase.Phase == 1 ? EnemyAttackPhase.ArcherBowDraw(bowTime) : 0f);
            }
            bool fullTail = !archer && !caster && !_agent.UsesCinderClub
                && (_axemanBody || _agent.Data != null && _agent.Data.enemyId == Emberdelve.Data.EnemyData.SkeletonAxemanId);
            if (phase.Phase != 0)
            {
                _tail = false;
                // Recovery hands the body back to idle with a long blend instead of holding the lunge and snapping at its end.
                // A caster's throw plays its own recovery almost to the end before the body is handed back.
                // The skeleton axeman scrubs its recovery to the end and then plays the rest of the clip (reference rule: an attack's clip after
                // its recovery is the way back to ready), so it never releases early.
                bool releaseNow = !fullTail && phase.Phase == 3 && phase.Duration > 0.05f && phase.Elapsed >= phase.Duration * (caster ? 0.85f : RecoveryHoldFraction);
                if (_releasing || releaseNow)
                {
                    if (!_releasing)
                    {
                        _releasing = true;
                        _phaseDriven = false;
                        animator.SetFloat(_attackSpeedHash, 0.35f);
                        animator.CrossFadeInFixedTime("Idle", Mathf.Clamp(phase.Duration - phase.Elapsed + 0.12f, 0.18f, 0.45f));
                    }
                    if (phase.Phase == 3) return;
                    _releasing = false;
                }

                // The attack the server brain chose for this blow (the overhead has its own clip and state).
                int variant = !archer && !_agent.UsesCinderClub && _hasOverhead && _agent.AttackVariantIndex == EnemyAttackPhase.OverheadVariant
                    ? EnemyAttackPhase.OverheadVariant : EnemyAttackPhase.DiagonalVariant;
                if (_phaseDriven) variant = _phaseVariant;
                string stateName = EnemyAttackPhase.StateName(variant);
                float clipLength = variant == EnemyAttackPhase.OverheadVariant ? _overheadClipLength : _attackClipLength;
                // An attack with its own clip timeline and state (the Temple Widow's spinning leap), chosen by the brain like any other.
                int chosen = _phaseDriven ? _phaseChosen : _agent.AttackVariantIndex;
                Emberdelve.Data.SwingPatternData own = archer || _agent.UsesCinderClub ? null : _agent.AttackPatternAt(chosen);
                bool ownTimeline = own != null && own.HasEnemyClipWindows && !string.IsNullOrEmpty(own.enemyStateName)
                    && animator.HasState(0, Animator.StringToHash(own.enemyStateName));
                // A monster without a model of its own wears the skeleton axeman's body (owner, 8 Dec 2026): its attack i plays the axeman's
                // attack i on that clip's own windows, as the network client shows it (NetEnemyViews), so the blow lands in the active phase.
                if (!ownTimeline && _axemanBody && !archer && !caster && !_agent.UsesCinderClub)
                {
                    Emberdelve.Data.SwingPatternData axe = SkeletonAxemanTimeline.Pattern(chosen);
                    if (axe != null && animator.HasState(0, Animator.StringToHash(axe.enemyStateName))) { own = axe; ownTimeline = true; }
                }
                if (ownTimeline) { stateName = own.enemyStateName; clipLength = own.enemyClipSeconds; }
                // A caster throws overhand or underhand, each its own state.
                if (caster) { stateName = _agent.CastStateName; clipLength = ClipLengthOf(stateName, _attackClipLength); }
                // The archer's bow clip has its own timeline (draw held through the windup, release, lower).
                float target = caster ? phase.CasterNormalizedTime(_agent.CastReleaseFraction)
                    : archer ? phase.ArcherNormalizedTime()
                    : ownTimeline ? phase.NormalizedTime(own, chosen) : phase.NormalizedTime(club: _agent.UsesCinderClub, variant: variant);
                if (!_phaseDriven)
                {
                    _phaseVariant = variant;
                    _phaseChosen = chosen;
                    // Enter the attack with a short blend from whatever locomotion pose the body is in (no first-frame pop).
                    _phaseDriven = true;
                    _blendInUntil = Time.time + AttackBlendIn;
                    animator.ResetTrigger(_attackHash);
                    animator.ResetTrigger(_hitHash);
                    animator.SetFloat(_attackSpeedHash, 0f);
                    animator.CrossFadeInFixedTime(stateName, AttackBlendIn, 0, target * clipLength);
                    _lastTarget = target;
                    return;
                }
                if (Time.time < _blendInUntil)
                {
                    // Keep the blend alive; advance the attack state at the phase rate instead of re-playing it.
                    float rate = (target - _lastTarget) / dt;
                    animator.SetFloat(_attackSpeedHash, Mathf.Max(0f, rate * clipLength));
                    _lastTarget = target;
                    return;
                }
                animator.ResetTrigger(_attackHash);
                animator.ResetTrigger(_hitHash);
                animator.SetFloat(_attackSpeedHash, 0f);
                // Smooth the scrub target slightly so frame hitches never jump the pose.
                float smoothed = Mathf.Abs(target - _lastTarget) > 0.2f ? target : Mathf.Lerp(_lastTarget, target, 1f - Mathf.Exp(-dt / 0.03f));
                _lastTarget = smoothed;
                animator.Play(stateName, 0, smoothed);
                animator.Update(0f);
            }
            else
            {
                if (_phaseDriven && fullTail)
                {
                    // the attack state plays on at clip speed from the recovery's end; its exit transition hands it to Idle at the clip's end
                    _tail = true;
                    animator.SetFloat(_attackSpeedHash, 1f);
                }
                else if (_phaseDriven)
                {
                    animator.SetFloat(_attackSpeedHash, 1f);
                    animator.CrossFadeInFixedTime("Idle", 0.22f);
                }
                else if (_tail)
                {
                    // break the way back off into locomotion once the body moves (a chase), with a soft blend
                    AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
                    bool inAttack = !animator.IsInTransition(0) && !state.IsName("Idle") && !state.IsName("Walk") && !state.IsName("Run");
                    if (!inAttack) _tail = false;
                    else if (_speed > TailBreakSpeed)
                    {
                        _tail = false;
                        animator.CrossFadeInFixedTime("Idle", TailBreakBlend);
                    }
                }
                else if (_releasing)
                {
                    animator.SetFloat(_attackSpeedHash, 1f);
                }
                _phaseDriven = false;
                _releasing = false;
            }
        }
#endif

        /// <summary>
        /// Speed-matched locomotion: the walk/run loop plays at the rate of the measured ground speed (backward for a retreat), and the body turns
        /// a little toward a sideways move. The body turn eases back to the facing while an attack is presented (the attack is aimed by the root).
        /// </summary>
        private void ApplyGait(bool free, float dt)
        {
            bool running = animator.GetCurrentAnimatorStateInfo(0).IsName("Run");
            float stride = LocomotionStrides.StrideOf(_rig ? (Component)animator : this, _strides, running);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Transform body = _rig ? transform : _agent.Actor.transform;
#else
            Transform body = transform;
#endif
            LocomotionGait.Resolve(_velocity, body.forward, stride, 1f, out float rate, out float turn);
            if (_hasLocoScale) animator.SetFloat(_locoScaleHash, rate);
            float target = free ? turn : 0f;
            _bodyTurn = Mathf.Lerp(_bodyTurn, target, 1f - Mathf.Exp(-dt / 0.15f));
            Transform visual = _rig ? _rig : transform;
            visual.localRotation = Quaternion.Euler(0f, _bodyTurn, 0f);
        }

        public static float AttackPlaybackSeconds(bool fromWindup, float telegraphSeconds, float swingSeconds) =>
            Mathf.Max(0.02f, (fromWindup ? Mathf.Max(0f, telegraphSeconds) : 0f) + Mathf.Max(0f, swingSeconds));

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void PlayAttack(bool fromWindup)
        {
            float planned = AttackPlaybackSeconds(fromWindup, _agent != null ? _agent.WindupSeconds : 0f,
                _agent != null ? _agent.AttackSwingSeconds : _attackClipLength);
            float playbackSpeed = _attackClipLength / planned;
            animator.SetFloat(_attackSpeedHash, playbackSpeed);
            _attackPlaybackDuration = _attackClipLength / playbackSpeed;
            // A hit queued earlier in this frame must not interrupt the telegraph on the
            // next Animator evaluation after Attack has consumed its own trigger.
            animator.ResetTrigger(_hitHash);
            animator.SetTrigger(_attackHash);
            _attackPlayedAt = Time.time;
        }

        private void HandleDamaged(DamageInfo damage)
        {
            if (_agent != null && !_agent.IsDead && damage.Amount > 0f)
                Emberdelve.Feedback.SceneAudio.PlayAttached(Emberdelve.Feedback.WorldSound.EnemyHurt, _agent.Actor.transform, Vector3.up, .5f);
            if (bloodEffect != null && _agent != null && damage.Amount > 0f)
            {
                Vector3 point = damage.Point;
                if (!float.IsFinite(point.x) || !float.IsFinite(point.y) || !float.IsFinite(point.z) ||
                    (point - _agent.Actor.transform.position).sqrMagnitude > 16f)
                    point = _agent.Actor.transform.position + Vector3.up;
                bloodEffect.transform.position = point;
                Vector3 direction = damage.Direction;
                if (float.IsFinite(direction.x) && float.IsFinite(direction.y) && float.IsFinite(direction.z) && direction.sqrMagnitude > 0.001f)
                    // DamageInfo.Direction points from the attacker into the target. Blood must travel back
                    // out of the impact surface or the target mesh can occlude the whole spray.
                    bloodEffect.transform.rotation = Quaternion.LookRotation(-direction.normalized);
                if (!bloodEffect.isPlaying) bloodEffect.Play();
                bloodEffect.Emit(18);
            }
            if (animator == null || !_hasParameters || _agent == null || _agent.IsDead) return;

            // A flinch must never hide the telegraph: no Hit clip while the windup is running or a swing was just played.
            if (_agent.IsDormant || _agent.IsWaking || _agent.AttackPresentation.Phase != 0 || Time.time - _attackPlayedAt < _attackPlaybackDuration) return;
            animator.SetTrigger(_hitHash);
        }
#endif

        // The ECS view pool owns this root. Only Present advances its animation, from
        // replicated simulation ticks. The rig has no EnemyAgent and never runs LateUpdate.
        internal static GameObject CreateMonster(Mob kind)
        {
            string model = kind switch
            {
                Mob.Archer => "Archer",
                Mob.Mage => "EmberKeeper",
                Mob.Widow => "TempleWidow",
                Mob.Axeman => "SkeletonAxeman",
                Mob.Knight => "OathbrokenKnight",
                _ => throw new System.ArgumentOutOfRangeException(nameof(kind))
            };
            var prefab = Resources.Load<GameObject>("Emberdelve/NetEnemyVisuals/EnemyVisual_" + model);
            if (!prefab) throw new System.InvalidOperationException("Missing visual for " + kind);
            var root = new GameObject(prefab.name);
            var visual = Instantiate(prefab, root.transform, false);
            visual.name = "SkeletonVisual";
            visual.transform.localPosition = Vector3.zero;
            if (visual.TryGetComponent<EnemyVisualDriver>(out var previous))
            {
                previous.enabled = false;
                Destroy(previous);
            }
            Transform blood = visual.transform.Find("BloodHit");
            if (blood) Destroy(blood.gameObject);
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) collider.enabled = false;

            var driver = root.AddComponent<EnemyVisualDriver>();
            driver.enabled = false;
            driver._kind = kind;
            driver._bowRig = visual.GetComponent<EnemyBowRig>();
            driver._strides = visual.GetComponent<LocomotionStrides>();
            driver._rig = visual.transform;
            driver._parameters = driver._hasParameters ? driver.animator.parameters : null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (driver.animator) driver.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
#endif
            if (kind == Mob.Knight)
            {
                driver._knight = visual.GetComponentInChildren<OathbrokenKnightVisual>(true);
                if (driver._knight) driver._knight.BindProxy(root.transform);
            }
            return root;
        }

        private Mob _kind;
        private Transform _rig;
        private AnimatorControllerParameter[] _parameters;
        private OathbrokenKnightVisual _knight;
        private EnemyAttackPhase _attackPhase;
        private int _attackVariant;
        private bool _pendingHit;
        private uint _lastHit;
        private bool IsArcherVisual => _kind == Mob.Archer;
        private bool IsKeeperVisual => _kind == Mob.Mage;
        private bool IsWidowVisual => _kind == Mob.Widow;
        private bool IsAxemanVisual => _kind == Mob.Axeman;

        void View.ISliceMonster.Present(in Components.AttackChoice attack, Tick tick, in Components.Health health,
            Vector3 velocity, bool fresh, in Components.EnemyProfile profile)
        {
            if (_dead || !animator) return;
            bool dead = health.Value <= 0;
            uint hit = health.Hurt.IsValid ? health.Hurt.TickIndexForValidTick : 0;
            // Coalesce flinches during an attack and never replay a previous hit on spawn.
            _pendingHit = !fresh && (_pendingHit || hit != _lastHit);
            _lastHit = hit;
            var phase = new EnemyAttackPhase();
            const float hz = Components.SliceRoom.Hz;
            bool waking = attack.Wake > 0;
            if (!dead && !attack.Dormant && !waking && !attack.Alarmed && attack.Swing.IsValid)
            {
                int elapsed = tick.TicksSince(attack.Swing);
                int active = elapsed-attack.Anticipation;
                int recovery = active-attack.Active;
                if (elapsed >= 0 && recovery < attack.Recovery)
                {
                    byte index = (byte)(active < 0 ? 1 : recovery < 0 ? 2 : 3);
                    float age = (active < 0 ? elapsed : recovery < 0 ? active : recovery)/hz;
                    float duration = (active < 0 ? attack.Anticipation : recovery < 0 ? attack.Active : attack.Recovery)/hz;
                    float recoil = 0;
                    if (attack.Recoil.IsValid && recovery >= 0)
                    {
                        index = 4;
                        if (profile.Kit.IsCreated)
                        {
                            ref var step = ref profile.Kit.Value.Steps[attack.Variant];
                            recoil = Mathf.Lerp(step.ClipWindow.x,step.ClipWindow.y,
                                attack.Active/(float)Mathf.Max(1,step.ActiveEnd-step.Windup));
                        }
                    }
                    phase = new EnemyAttackPhase(index, age, duration, recoil);
                }
            }
            ShowWarning(attack, tick, phase.Phase, profile, fresh);
            if (dead)
            {
                SetDead();
                return;
            }
            if (!fresh && phase.Phase != _attackPhase.Phase)
            {
                if (IsKeeperVisual && phase.Phase == 1)
                    Emberdelve.Feedback.SceneAudio.PlayAttached(Feedback.WorldSound.FireballCharge, transform, Vector3.up * 1.5f, .9f);
                if (!IsKeeperVisual && phase.Phase == 2)
                    Emberdelve.Feedback.SceneAudio.PlayAttached(IsArcherVisual ? Feedback.WorldSound.Bow : Feedback.WorldSound.Swing, transform, Vector3.up, .8f);
            }
            _attackPhase = phase;
            _attackVariant = attack.Variant;
            if (_knight)
            {
                _knight.SetProxyState(waking, attack.Wake / hz, phase, _attackVariant, hit);
                return;
            }
            if (EnemyDormantPose.Apply(animator, attack.Dormant, waking, attack.Wake / hz, ref _restDriven)) return;
            ApplyAttackClock();
            if (_pendingHit && phase.Phase == 0 && HasParameter(_hitHash, AnimatorControllerParameterType.Trigger))
            {
                animator.SetTrigger(_hitHash);
                _pendingHit = false;
            }
            EnemyDormantPose.BlendShieldArm(animator,true,Time.deltaTime);
            velocity.y = 0;
            _velocity = velocity;
            _speed = velocity.magnitude;
            animator.SetFloat(_speedHash,_speed < SpeedParameterCutoff ? 0f : _speed);
            ApplyGait(phase.Phase == 0, Time.deltaTime);
        }

        private Combat.AttackTelegraphVisual _warning;
        private Tick _preview;
        private Vector3[] _bases, _tips;
        private float _done, _room;
        private Vector3 _previewOrigin;
        private bool _ribbon;

        private void ShowWarning(in Components.AttackChoice attack,Tick tick,byte phase,
            in Components.EnemyProfile profile,bool fresh)
        {
            if (!profile.Kit.IsCreated || (phase != 1 && phase != 2) || IsKeeperVisual ||
                (IsArcherVisual && phase != 1))
            {
                if (_warning && _warning.gameObject.activeSelf) _warning.HideSamples();
                _preview = default;
                return;
            }
            if (!_warning)
            {
                var tint = profile.Stats.Tint;
                float half = IsArcherVisual ? EnemyData.ArcherStripHalfAngle : 60;
                _warning = Combat.AttackTelegraphVisual.Create(transform,-half,half,new Color(tint.x,tint.y,tint.z,tint.w));
            }
            Vector3 direction = attack.Direction;
            if (direction.sqrMagnitude < .01f) direction = transform.forward;
            int age = tick.TicksSince(attack.Swing);
            float progress = Mathf.Clamp01(age/(float)Mathf.Max(1,profile.Stats.Windup));
            if (IsArcherVisual)
            {
                _warning.SetState(true,progress,direction,Mathf.Clamp(attack.AimDistance,1,40),false);
                return;
            }
            ref var step = ref profile.Kit.Value.Steps[attack.Variant];
            int samples = step.Warning.Length;
            if (samples == 0) return;
            float done = step.Travel.Length > 0 ? step.Travel[Mathf.Clamp(age,0,step.Travel.Length-1)] : 0;
            float room = step.PassThrough ? step.TravelLength : Mathf.Clamp(attack.AimDistance-step.TravelStop,0,step.TravelLength);
            Vector3 eye = transform.position+Vector3.up*profile.Kit.Value.Eye;
            bool same = !fresh && _preview == attack.Swing && _ribbon == DrawAttackLine;
            if (!same || Mathf.Abs(_done-done) >= .01f || Mathf.Abs(_room-room) >= .01f ||
                (_previewOrigin-eye).sqrMagnitude >= .0001f)
            {
                if (_bases == null || _bases.Length < samples)
                {
                    _bases = new Vector3[samples];
                    _tips = new Vector3[samples];
                }
                for (int i = 0; i < samples; i++)
                {
                    var mark = step.Warning[i];
                    Vector3 delta = Vector3.forward*Mathf.Clamp(mark.Travel-done,0,room);
                    _bases[i] = (Vector3)mark.A+delta;
                    _tips[i] = (Vector3)mark.B+delta;
                }
                _previewOrigin = eye;
                _done = done;
                _room = room;
                _preview = attack.Swing;
                _ribbon = DrawAttackLine;
                _warning.ProjectSamples(_bases,_tips,65,samples/65,step.Radius,eye,Quaternion.LookRotation(direction),_ribbon,same);
            }
            _warning.SetState(true,progress,direction,1f,false);
        }

        GameObject View.ISliceMonster.CreateProjectile()
        {
            if (!IsKeeperVisual) return Combat.ProjectileVisual.CreateModel(null,.8f);
            var weapon = Resources.Load<WeaponData>("Emberdelve/NetWeapons/Weapon_EmberKeeperFireball");
            return Object.Instantiate(weapon.projectilePrefab);
        }

        void View.ISliceMonster.EndProjectile(GameObject model, in Components.AttackChoice attack)
        {
            if (attack.Burst.IsValid && model.TryGetComponent<Combat.IProjectileBurst>(out var burst))
            {
                model.transform.SetParent(null,true);
                burst.Burst(attack.Contact,attack.OnBody);
            }
            else Object.Destroy(model);
        }

        private const float SpeedParameterCutoff = 0.1f;
        private const float KeeperOverhandRelease = 0.58064514f;
        private const float KeeperUnderhandRelease = 0.617647f;
        private const string KeeperUnderhandState = "AttackUnderhand";
        private const string WidowSpinState = "Spin";
        private static SwingPatternData _widowSpin;

        // The widow's spinning leap clip timeline (Pattern_WidowSpin), mirrored: the client has no pattern assets.
        private static SwingPatternData WidowSpin
        {
            get
            {
                if (_widowSpin == null)
                {
                    _widowSpin = ScriptableObject.CreateInstance<SwingPatternData>();
                    _widowSpin.hideFlags = HideFlags.HideAndDontSave;
                    _widowSpin.enemyClipWindows = new Vector4(.26f, .40f, .65f, 1f);
                    _widowSpin.enemyChopLeadSeconds = .28f;
                    _widowSpin.enemyStateName = WidowSpinState;
                    _widowSpin.enemyClipSeconds = 2f;
                }
                return _widowSpin;
            }
        }

        private void ApplyAttackClock()
        {
            if (_attackPhase.Phase != 0)
            {
                _tail = false;
                _phaseDriven = true;
                if (HasParameter(_attackHash, AnimatorControllerParameterType.Trigger)) animator.ResetTrigger(_attackHash);
                if (HasParameter(_hitHash, AnimatorControllerParameterType.Trigger)) animator.ResetTrigger(_hitHash);
                animator.SetFloat(_attackSpeedHash, 0f);
                if (IsArcherVisual)
                {
                    // The bow clip: draw held through the windup, release, lower; the bow rig follows the same clock.
                    float bowTime = _attackPhase.ArcherNormalizedTime();
                    animator.Play(EnemyAttackPhase.DiagonalState, 0, bowTime);
                    if (_bowRig != null)
                    {
                        _bowRig.SetRaise(EnemyAttackPhase.ArcherBowRaise(bowTime));
                        _bowRig.SetDraw(_attackPhase.Phase == 1 ? EnemyAttackPhase.ArcherBowDraw(bowTime) : 0f);
                    }
                    return;
                }
                if (IsKeeperVisual)
                {
                    // A caster's throw: overhand or underhand, each its own state, the clip played to the release at its own pace.
                    bool underhand = _attackVariant == 1 && animator.HasState(0, Animator.StringToHash(KeeperUnderhandState));
                    animator.Play(underhand ? KeeperUnderhandState : EnemyAttackPhase.DiagonalState, 0,
                        _attackPhase.CasterNormalizedTime(underhand ? KeeperUnderhandRelease : KeeperOverhandRelease));
                    return;
                }
                if (IsWidowVisual)
                {
                    // Hook (0) on the shared sword timeline, leap (1) on the overhead timeline, spin (2) on its own clip windows.
                    if (_attackVariant == 2 && animator.HasState(0, Animator.StringToHash(WidowSpinState)))
                    {
                        animator.Play(WidowSpinState, 0, _attackPhase.NormalizedTime(WidowSpin, 2, 0f));
                        return;
                    }
                    int widowVariant = _attackVariant == 1 && _hasOverhead ? EnemyAttackPhase.OverheadVariant : 0;
                    animator.Play(EnemyAttackPhase.StateName(widowVariant), 0, _attackPhase.NormalizedTime(0f, false, widowVariant));
                    return;
                }
                if (IsAxemanVisual)
                {
                    // Each of the axeman's attacks plays its own clip on its own windows (SkeletonAxemanTimeline, mirrored from its patterns).
                    SwingPatternData own = SkeletonAxemanTimeline.Pattern(_attackVariant);
                    if (own != null && animator.HasState(0, Animator.StringToHash(own.enemyStateName)))
                    {
                        animator.Play(own.enemyStateName, 0, _attackPhase.NormalizedTime(own, _attackVariant, 0f));
                        return;
                    }
                }
                int variant = _attackVariant == EnemyAttackPhase.OverheadVariant && _hasOverhead ? EnemyAttackPhase.OverheadVariant : 0;
                animator.Play(EnemyAttackPhase.StateName(variant), 0, _attackPhase.NormalizedTime(0f, false, variant));
            }
            else if (_phaseDriven && IsAxemanVisual)
            {
                // the attack state plays on at clip speed; its exit transition hands it to Idle at the clip's end (EnemyVisualDriver)
                _phaseDriven = false;
                _tail = true;
                animator.SetFloat(_attackSpeedHash, 1f);
            }
            else if (_tail)
            {
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
                bool inAttack = !animator.IsInTransition(0) && !state.IsName("Idle") && !state.IsName("Walk") && !state.IsName("Run");
                if (!inAttack) _tail = false;
                else if (_speed > EnemyVisualDriver.TailBreakSpeed)
                {
                    _tail = false;
                    animator.CrossFadeInFixedTime("Idle", EnemyVisualDriver.TailBreakBlend);
                }
            }
            else if (_phaseDriven)
            {
                _phaseDriven = false;
                animator.SetFloat(_attackSpeedHash, 1f);
                animator.CrossFadeInFixedTime("Idle", 0.08f);
                if (_bowRig != null) { _bowRig.SetRaise(0f); _bowRig.SetDraw(0f); }
            }
        }

        private void SetDead()
        {
            if (_dead) return;
            _dead = true;
            EnemyDormantPose.FinishDead(animator, ref _restDriven);
            if (_knight != null) _knight.SetProxyDead();
            if (animator != null)
            {
                _remains = SkeletonBreak.Arm(animator, true);
                if (_knight == null && HasParameter(_attackHash, AnimatorControllerParameterType.Trigger)) animator.ResetTrigger(_attackHash);
                if (HasParameter(_hitHash, AnimatorControllerParameterType.Trigger)) animator.ResetTrigger(_hitHash);
                if (_knight == null) animator.SetFloat(_speedHash, 0f);
                if (_knight == null && HasParameter(_deadHash, AnimatorControllerParameterType.Bool))
                {
                    animator.SetBool(_deadHash, true);
                }
            }
        }

        private bool HasParameter(int hash, AnimatorControllerParameterType type)
        {
            if (animator == null || animator.runtimeAnimatorController == null) return false;
            var parameters = _parameters;
            if (parameters == null) return false;
            for (int i = 0; i < parameters.Length; i++)
                if (parameters[i].nameHash == hash && parameters[i].type == type) return true;
            return false;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // ---- review / tooling seams (presentation only: they touch the animator and nothing else) ----

        /// <summary>Plays the Attack clip once without involving the brain (graphical review).</summary>
        public void PreviewAttack()
        {
            if (animator == null || !_hasParameters) return;
            PlayAttack(true);
        }

        /// <summary>Plays the Hit clip once (graphical review).</summary>
        public void PreviewHit()
        {
            if (animator == null || !_hasParameters) return;
            animator.SetTrigger(_hitHash);
        }
#endif
    }
}
