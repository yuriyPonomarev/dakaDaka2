using LaunchMode = Emberdelve.Components.LaunchMode;
using UnityEngine;
using Emberdelve.AI;
using Emberdelve.Data;
using Emberdelve.Combat;
using Emberdelve.Level;
using Emberdelve.Core;
using Emberdelve.Stats;
namespace Emberdelve.Player
{
    // Cosmetic only: follows the existing rig and cannot move it or add hit shapes.
    // Sample the current PlayerLook and aim before the common body solve (100) and eye camera (25000).
    [DefaultExecutionOrder(50)]
    public sealed class PlayerAvatar : MonoBehaviour, Emberdelve.View.ISlicePose, IFloorBody
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IPreviewBody _preview;
        private IPreviewBody _rig => _preview?.Actor() != null ? _preview : null;
        private ICharacterPose _class;
        private Renderer[] _renderers;
        private float _classMovementFactor;
        private bool Archer => _class != null ? _class.classId == "archer" : _sliceMotion.Archer;
        private bool HasGait => _class != null || _sliceMotion.Walk > 0f;
#else
        private bool Archer => _sliceMotion.Archer;
        private bool HasGait => _sliceMotion.Walk > 0f;
#endif
        private GameObject _model;
        private Animation _animation;
        private Animator _animator;
        private Vector3 _lastPosition;
        private string _state;
        private RemoteWeaponPresentation _weapons;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private GameObject _ownViewModel;
        private IPreviewMelee _melee;
#endif
        private EquippedArmorView _armor;
        private readonly string[] _armorIds = new string[6];
        private bool _hasArmorIds;
        private bool _remoteGuard,_remoteSwing;
        private LocomotionStrides _strides;
        private bool _hasLocoScale;
        private Vector3 _velocity;
        private float _bodyTurn, _legTurn;
        private Vector2 _gaitLimits;
        private float _timeAtRest;
        private int _stillFrames;
        private int _armLayer=-1;
        private string _armState;
        private float _armWeight;
        private static readonly int RunHash = Animator.StringToHash("Run");
        private static readonly int LocoScaleHash=Animator.StringToHash(LocomotionGait.ScaleParameter);
        public void PresentArmor(string head, string chest, string legs, string hands, string feet, string back)
        {
            _hasArmorIds=true;
            _armorIds[0]=head; _armorIds[1]=chest; _armorIds[2]=legs;
            _armorIds[3]=hands; _armorIds[4]=feet; _armorIds[5]=back;
            if(_armor!=null && _armor.BindVisualIds(head,chest,legs,hands,feet,back))
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (_rig != null) _renderers=_model.GetComponentsInChildren<Renderer>(true);
#endif
                if (_sliceView != null) _sliceView.RefreshHeadWear(_animator);
            }
        }
        public void PresentUtility(string itemId) { if (_weapons != null) _weapons.PresentUtility(itemId); }
        public void PresentCombat(string main,string off,string pattern,bool guard,bool swing,float elapsed,SwingTiming timing,SwingFrame frame,
            bool recoil=false,float stopFraction=0f,float recoilProgress=0f,bool bot=false,float hitStopAt=0f)
        {
            _remoteGuard=guard; _remoteSwing=swing || recoil;
            if(_weapons!=null) _weapons.Present(main,off,pattern,guard,swing,elapsed,timing,frame,recoil,stopFraction,recoilProgress,bot,hitStopAt);
        }
        /// <summary>The combat reaction to show on this body (block reaction, parried, guard broken); presentation only.</summary>
        public void PresentReaction(in CombatReactionState state) { if(_weapons!=null) _weapons.PresentReaction(state); }
        // Standalone ECS scene. The object has no IPreviewBody and never reads legacy game state.
        [System.Serializable] public struct SliceGear { public ScriptableObject Melee, Ranged; }
        [HideInInspector] public SliceGear[] Kits;
        [HideInInspector] public ScriptableObject SliceShield;
        private Emberdelve.View.SlicePoseFrame _sliceMotion;
        private bool _onFloor;
        Vector3 IFloorBody.Feet => transform.position;
        bool IFloorBody.IsDead => _sliceMotion.Dead;

        private void OnDisable()
        {
            if (!_onFloor) return;
            View.PoseAssets.LeaveFloor(this);
            _onFloor = false;
        }
        private BodyFirstPersonView _sliceView;
        bool Emberdelve.View.ISlicePose.TryEye(out Vector3 eye)
        {
            eye = default;
            return _weapons != null && _weapons.TrySliceEye(out eye);
        }
        void Emberdelve.View.ISlicePose.YieldToWall(Vector3 retreat) => _weapons.YieldToWall(retreat);
        float Emberdelve.View.ISlicePose.CrouchDrop => _weapons != null ? _weapons.CrouchDrop : 0f;
        bool Emberdelve.View.ISlicePose.CameraEye(bool firstPerson, out Vector3 eye)
        {
            eye = default;
            return _sliceView != null && _sliceView.CameraEye(firstPerson, out eye);
        }
        bool Emberdelve.View.ISlicePose.ReleaseTip(out Vector3 tip, out Vector3 wing)
        {
            tip = wing = default;
            return _weapons && _weapons.TryReleaseTip(out tip, out wing);
        }

        GameObject Emberdelve.View.ISlicePose.CreateArrow(int preset)
        {
            var bow = Kits != null && (uint)preset < (uint)Kits.Length ? Kits[preset].Ranged as IWeaponPose : null;
            return ProjectileVisual.CreateFlightModel(bow);
        }
        bool Emberdelve.View.ISlicePose.Blade(out Vector3 grip, out Vector3 tip)
        {
            grip = tip = default;
            return _weapons && _weapons.TryBlade(out grip, out tip);
        }
        void Emberdelve.View.ISlicePose.Brace(Vector3 offset) => _weapons.BraceBlade(offset);
        // The Mono player otherwise compiles the strike sampler and eased clock
        // inside the first attack. Exercise the pure solver once at local bind.
        // Never feed this sample to an avatar, combat, or a live pose tracker.
        private static bool sampledStrike;
        private static void WarmStrike(IWeaponPose weapon)
        {
            if (sampledStrike || weapon == null || weapon.swingPatterns == null) return;
            var tables = BodySwordMotion.SetFor(weapon);
            if (tables == null) return;
            int first = weapon.comboSteps != null && weapon.comboSteps.Length > 0
                ? weapon.comboSteps[0].patternIndex : 0;
            if ((uint)first >= (uint)weapon.swingPatterns.Length || weapon.swingPatterns[first] == null) return;
            var pattern = weapon.swingPatterns[first];
            var tracker = new BodySwordMotion.Tracker();
            sampledStrike = BodySwordMotion.Step(tracker, tables, pattern, true, 0f, pattern.Timing,
                false, 0f, 0f, false, default, false, 1f / 90f, out _);
        }

        bool Emberdelve.View.ISlicePose.ModelReady => _model != null;
        void Emberdelve.View.ISlicePose.PrepareModel() => PrepareModel();

        private void PrepareModel()
        {
            if (_model != null || transform.childCount == 0) return;
            _model = transform.GetChild(0).gameObject;
            BindModel();
        }

        void Emberdelve.View.ISlicePose.Present(in Emberdelve.View.SlicePoseFrame input)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rig != null) return;
#endif
            if (transform.childCount == 0) return;
            if (input.StandEye <= 0f) return;
            bool dead = input.Dead;
            if (Kits == null || (uint)input.Preset >= (uint)Kits.Length) return;
            var melee = Kits[input.Preset].Melee as IWeaponPose;
            if (_sliceMotion.Dead && _model) _model.transform.localPosition = Vector3.zero;
            _sliceMotion = input;
            // Pooled bodies re-enter on their first valid frame. A portrait never receives one.
            if (!_onFloor && isActiveAndEnabled)
            {
                View.PoseAssets.EnterFloor(this);
                _onFloor = true;
            }
            PrepareModel();
            if (input.Local && _sliceView == null)
            {
                _sliceView = gameObject.AddComponent<BodyFirstPersonView>();
                _sliceView.enabled = false;
                _sliceView.BindModel(_model);
                WarmStrike(melee);
            }
            if (input.Fresh)
            {
                _lastPosition = transform.position;
                _velocity = Vector3.zero;
                _bodyTurn = _legTurn = _timeAtRest = _armWeight = 0f;
                _gaitLimits = Vector2.zero;
                _stillFrames = 0;
                _state = _armState = null;
                // Visibility changes or opening a menu are not a new death.
                // Resume the non-looping clip on the authoritative clock before grounding.
                if (dead && _animator && input.DeathAge > .1f)
                {
                    _animator.PlayInFixedTime("Death", 0, input.DeathAge);
                    if (_armLayer >= 0) _animator.SetLayerWeight(_armLayer, 0f);
                    _animator.Update(0f);
                    _state = "Death";
                }
            }
            _weapons.PresentSliceMotion(in input);
            _weapons.PresentSliceUtility();
            // The death clip owns the body. Leave armor, loot and the animator
            // intact without solving a weapon grip over the clip every frame.
            if (dead)
            {
                _remoteGuard = _remoteSwing = false;
                UpdateLocomotion();
                _weapons.GroundCorpse(_model.transform, input.CorpseFloor);
                return;
            }
            bool striking = !input.Bow && (input.Swing || input.Recoiling);
            var pattern = striking ? melee.swingPatterns[input.Pattern].patternId : string.Empty;
            var timing = new SwingTiming(input.Windup, input.Active, input.Recovery, input.WallRecoil);
            var held = input.Bow ? Kits[input.Preset].Ranged as IWeaponPose : melee;
            var off = input.Shield && SliceShield && SliceShield is IWeaponPose shield ? shield.weaponId : "";
            var frame = new SwingFrame(transform.position + Vector3.up * input.StandEye,
                transform.rotation * Quaternion.Euler(input.Pitch, 0, 0));
            _weapons.PresentReaction(input.ReactionTime > 0 ? new CombatReactionState(
                input.Reaction == 1 ? (CombatReactionKind)input.Strength : CombatReactionKind.Deflected,
                input.ReactionTime, input.ReactionDuration) : default);
            PresentCombat(held.weaponId, off, pattern, input.Guard,
                striking && input.Swing,
                WeaponVisualRig.BodySwingTime(input.Elapsed, input.HitStopAt, timing.Total, input.Recoiling),
                timing, frame, striking && input.Recoiling, input.Stop, input.Recoil, bot: true, hitStopAt: input.HitStopAt);
            _weapons.PresentDraw(held.weaponId, input.Drawing, input.Charge, input.BowShot, input.Volley);
            _weapons.PresentReload(held.weaponId, input.Reloading, input.Reload);
            _weapons.PresentCrossbowLoaded(held.weaponId, input.Loaded);
            UpdateLocomotion();
            _weapons.PoseNow(Time.deltaTime);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static void Bind(IPreviewBody rig)
        {
            var view=rig.Actor().GetComponent<PlayerAvatar>(); if(view==null) view=rig.Actor().gameObject.AddComponent<PlayerAvatar>();
            view._preview = rig; view._melee=rig.Actor().GetComponent<IPreviewMelee>(); view.RefreshModel();
        }
        private void RefreshModel()
        {
            if(_rig==null || _class==_rig.Class) return;
            _class=_rig.Class; if(_model!=null) Destroy(_model);
            _gaitLimits = Vector2.zero;
            _velocity = Vector3.zero;
            _bodyTurn = 0f;
            if(_class==null || !(_class.characterVisual is GameObject prefab) || prefab == null) return;
            _classMovementFactor = _class.MovementFactor;
            _model=Instantiate(prefab,transform); _model.name="ClassAvatar";
            _model.transform.localPosition=Vector3.zero; _model.transform.localRotation=Quaternion.identity;
            BindModel();
        }

#endif
        private void BindModel()
        {
            _animator=_model.GetComponentInChildren<Animator>();
            _animation=_model.GetComponentInChildren<Animation>();
            _strides=_model.GetComponent<LocomotionStrides>();
            _hasLocoScale=false;
            if(_animator!=null) foreach(var p in _animator.parameters) if(p.nameHash==LocoScaleHash && p.type==AnimatorControllerParameterType.Float) _hasLocoScale=true;
            _armor=_model.GetComponent<EquippedArmorView>() ?? _model.AddComponent<EquippedArmorView>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rig != null) _armor.Bind(_rig.Armor);
            else
#endif
                _armor.BindModel();
            if(_hasArmorIds) _armor.BindVisualIds(_armorIds[0],_armorIds[1],_armorIds[2],_armorIds[3],_armorIds[4],_armorIds[5]);
            else _armor.Refresh();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rig != null) _renderers=_model.GetComponentsInChildren<Renderer>(true);
#endif
            if(_weapons==null) _weapons=gameObject.AddComponent<RemoteWeaponPresentation>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rig != null) _weapons.Bind(_rig,_model);
            else
#endif
                _weapons.BindBody(transform, _model);
            _lastPosition=transform.position; _state=null; _legTurn=0f; _timeAtRest=0f; _stillFrames=0;
            _armLayer=_animator!=null ? _animator.GetLayerIndex(AvatarArms.Layer) : -1; _armState=null; _armWeight=0f;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void LateUpdate()
        {
            if (_rig == null) return;
            RefreshModel(); if(_model==null) return;
            // First person is this body seen from its eyes (owner rule, 7 Dec 2026): the local player's view folds the head and
            // renders the camera from the body's eyes. Control can be assigned after the model is built, so this binds late.
            if(_rig.IsLocallyControlled && Application.isPlaying && _ownViewModel!=_model)
            {
                var own=GetComponent<BodyFirstPersonView>(); if(own==null) own=gameObject.AddComponent<BodyFirstPersonView>();
                own.Bind(_rig,_model); _ownViewModel=_model;
            }
            if(_armor!=null && _armor.Refresh()) _renderers=_model.GetComponentsInChildren<Renderer>(true);
            bool visible=BodyFirstPersonView.ShowsBody(_rig) && !_rig.IsExtracted
                && PreviewScene.OnRetiredFloor?.Invoke(transform.position) != true;
            // A body simulated here (a rival bot, or the local player's own body in first person) takes its combat from the local state.
            if (visible && (_rig.IsLocallyControlled || PreviewScene.ReadMode() != LaunchMode.Client && TryGetComponent<IPreviewBot>(out _)))
                PresentBotCombat();
            foreach(var renderer in _renderers) if(renderer!=null && renderer.enabled!=visible) renderer.enabled=visible;
            UpdateLocomotion();
        }
#endif

        private void UpdateLocomotion()
        {
            Vector3 delta=transform.position-_lastPosition; _lastPosition=transform.position; delta.y=0;
            PoseGroundMovement(delta, Time.deltaTime);
        }

        private void PoseGroundMovement(Vector3 delta, float dt)
        {
            float motionBlend = 1f - Mathf.Exp(-dt / .08f);
            if (dt > 0f)
            {
                Vector3 travel = delta / dt;
                _velocity = Vector3.Lerp(_velocity, travel, motionBlend);
                // Opposite samples can cancel for a single tick on a reversal. Keep the loop
                // and the planted-foot phase instead of crossing through Idle and restarting.
                if ((_state == "Walk" || _state == "Run") && _velocity.magnitude <= LocomotionGait.StandBelow
                    && travel.magnitude > LocomotionGait.StandBelow)
                    _velocity = travel.normalized * (LocomotionGait.StandBelow + .001f);
            }
            float speed=_velocity.magnitude;
            bool dead = _sliceMotion.Dead;
            bool own = _sliceMotion.Local;
            bool guarding = _remoteGuard;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rig != null)
            {
                dead = _rig.IsDead;
                own = _rig.IsLocallyControlled;
                guarding |= _rig.IsGuarding;
            }
#endif
            bool fighting = guarding || _remoteSwing;
            // Every body stops the same way: the owner's own and the ones others see (only the owner's counted before, so
            // observers saw the stop about 0.17 s later; 15 Dec 2026). A replica can repeat its interpolated position for a
            // frame when the snapshot buffer runs short, so it rests from its second still frame.
            if (dt > 0f)
            {
                float stillDistance = LocomotionGait.StandBelow * dt;
                bool still = delta.sqrMagnitude < stillDistance * stillDistance;
                _stillFrames = still ? _stillFrames + 1 : 0;
                _timeAtRest = still && (own || _stillFrames > 1) ? _timeAtRest + dt : 0f;
            }
            string gait=GroundGait(speed, motionBlend);
            // With the arm layer the legs keep their gait under a guard or a strike (they used to stand still and slide); the arms
            // take the weapon stance or the guard from the layer. A controller without it keeps the whole-body states.
            string next=dead ? "Death" : _armLayer>=0 ? gait : guarding ? "Block" : _remoteSwing ? "Idle" : gait;
            if(_armLayer>=0)
            {
                string arms=dead || _weapons==null || !_weapons.HoldsMelee ? AvatarArms.Free
                    : guarding ? (_weapons.HoldsShield ? AvatarArms.ShieldGuard : AvatarArms.Guard) : AvatarArms.Armed;
                if(arms!=_armState) { _armState=arms; _animator.CrossFadeInFixedTime(arms,AvatarArms.Fade,_armLayer); }
                _armWeight=Mathf.MoveTowards(_armWeight,arms==AvatarArms.Free ? 0f : 1f,dt*AvatarArms.WeightRate);
                _animator.SetLayerWeight(_armLayer,_armWeight);
            }
            // This frame was sampled before the new CrossFade request. Follow the
            // actual clip through both ends of a sprint, even on a quick release.
            if (_weapons != null && _animator != null)
            {
                float run = _animator.GetCurrentAnimatorStateInfo(0).shortNameHash == RunHash ? 1f : 0f;
                if (_animator.IsInTransition(0))
                {
                    bool entering = _animator.GetNextAnimatorStateInfo(0).shortNameHash == RunHash;
                    run = Mathf.Lerp(run, entering ? 1f : 0f, _animator.GetAnimatorTransitionInfo(0).normalizedTime);
                }
                _weapons.RunSample = run;
            }
            if(next!=_state)
            {
                _state=next;
                if(_animator!=null) _animator.CrossFadeInFixedTime(next,.15f);
                else if(_animation!=null) _animation.CrossFade(next,.15f);
            }
            bool moving=_state=="Walk" || _state=="Run";
            // A walking body keeps its gait's legs and pelvis; a standing one takes the measured stance of its weapon's keys.
            if(_weapons!=null) _weapons.PresentStance(!moving && !dead);
            float stride = LocomotionStrides.StrideOf(_model.transform, _strides, _state == "Run");
            bool archer = Archer;
            float longStep = archer && _state == "Walk"
                ? Mathf.InverseLerp(2.9f, 5.1f, speed) : 0f;
            LocomotionGait.Resolve(_velocity,transform.forward,stride * (1f + .2f * longStep),1f,out float rate,out float turn);
            if(_animator!=null)
            {
                if(_hasLocoScale){ _animator.SetFloat(LocoScaleHash,moving ? rate : 1f); _animator.speed=1f; }
                else _animator.speed=moving ? Mathf.Abs(rate) : 1f;   // older controllers: rate only, no reverse
            }
            float lateral = _weapons != null ? _weapons.LateralWeight(_velocity, moving && !fighting, dt) : 0f;
            // The smoothed velocity crosses false headings on W -> D or D -> SA.
            // Filter yaw once, toward the observed travel direction. Keep the leg
            // cycle on its original smoothed velocity including a strafe reversal.
            float torsoTurn = Mathf.Lerp(turn, turn * .22f, lateral);
            if (moving && !fighting && dt > 0f && delta.sqrMagnitude > .00000001f)
            {
                LocomotionGait.Resolve(delta.normalized, transform.forward, stride, 1f, out _, out float heading);
                float across = Mathf.Abs(Vector3.Dot(delta.normalized, transform.right));
                float side = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.78f, .97f, across));
                torsoTurn = Mathf.Lerp(heading, heading * .22f, side);
            }
            _bodyTurn=Mathf.Lerp(_bodyTurn,moving && !fighting && !dead ? torsoTurn : 0f,1f-Mathf.Exp(-dt/.15f));
            _model.transform.localRotation=Quaternion.Euler(0f,_bodyTurn,0f);
            float legTarget = 0f;
            if (_state == "Walk" && !fighting && speed > LocomotionGait.StandBelow)
            {
                Vector3 heading = rate < 0f ? -_velocity : _velocity;
                float travelYaw = Vector3.SignedAngle(transform.forward, heading, Vector3.up);
                legTarget = Mathf.DeltaAngle(turn, travelYaw);
            }
            _legTurn = Mathf.Lerp(_legTurn, legTarget, 1f - Mathf.Exp(-dt / .15f));
            if (_weapons != null)
            {
                _weapons.LongStep = longStep;
                _weapons.SampleWalkingPose(_state == "Walk", !fighting, dt);
                float pelvisTurn = _weapons.TurnWalkingLegs(_legTurn * (1f - lateral));
                if (_state == "Walk")
                {
                    Vector3 strideHeading = Quaternion.AngleAxis(pelvisTurn, transform.up) * _model.transform.forward;
                    if (lateral < 1f && !_weapons.WillHoldPose) _weapons.ShapeWalkingStep(strideHeading, longStep);
                }
                _weapons.PoseLateralStep(delta, _state == "Run", dt);
            }
        }

        private string GroundGait(float speed, float motionBlend)
        {
            if (!HasGait || speed <= LocomotionGait.StandBelow || _timeAtRest >= .07f)
            {
                _gaitLimits = Vector2.zero;
                return "Idle";
            }
            if (_timeAtRest > 0f && (_state == "Walk" || _state == "Run")) return _state;

            // Observers have the body's motion, but do not receive the owner's keyboard state.
            // Compare against the same class and direction limits that produced that motion.
            Vector3 local = transform.InverseTransformDirection(_velocity);
            float direction = MovementModifierRules.BackwardFactor(local.x, local.z);
            float walk = _sliceMotion.Walk;
            float sprint = _sliceMotion.Sprint;
            bool sprinting = _sliceMotion.Sprinting && !_sliceMotion.Crouched;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rig != null)
            {
                var movement = _rig.Movement;
                sprinting = _rig.IsLocallyControlled && _rig.SprintHeld && movement != null && !movement.IsCrouched;
                if (movement != null)
                {
                    walk = movement.ResolveGroundSpeed(false, false);
                    sprint = movement.ResolveGroundSpeed(true, false);
                }
            }
            if (_class != null && walk <= 0f && sprint <= 0f)
            {
                // A remote observer sees the class and held weapons. Exact movement modifiers are owner-only.
                float factor = _classMovementFactor * (_weapons != null ? _weapons.HeldMovementFactor : 1f);
                if (_remoteGuard)
                    factor *= _weapons != null ? _weapons.ShownGuardMoveMultiplier(_class.guardSpeedMultiplier) : _class.guardSpeedMultiplier;
                walk = _class.moveSpeed * factor;
                sprint = _class.sprintSpeed * factor;
            }
#endif
            // Match the history of the measured velocity when guard or another speed limit changes.
            Vector2 limits = new Vector2(walk, sprint) * direction;
            _gaitLimits = _gaitLimits == Vector2.zero ? limits : Vector2.Lerp(_gaitLimits, limits, motionBlend);
            if (sprinting && sprint > walk && speed > LocomotionGait.RunFrom * direction)
                return "Run";
            float threshold = Mathf.Lerp(_gaitLimits.x, _gaitLimits.y, _state == "Run" ? .35f : .65f);
            return sprint > walk && speed > threshold ? "Run" : "Walk";
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IPreviewRanged _ranged;

        private void PresentBotCombat()
        {
            // The presentation system supplies replicated poses on clients.
            if (PreviewScene.ReadMode() == LaunchMode.Client) return;
            var weapon = _rig.ActiveWeapon;
            // The draw of a locally simulated body (a rival bot) comes straight from its ranged state; remote players get it
            // from the network pose. Without this a bot's bow never moved (user report, 25 Nov 2026).
            if ((_ranged as Component) == null) _ranged = _rig.Actor().GetComponent<IPreviewRanged>();
            if (_weapons != null)
            {
                // A preview uses its own inventory selection.
                var held = _rig.HeldMeleeWeapon == null ? _rig.HeldItem : null;
                _weapons.PresentHeldUtility(held);
                bool ranged = weapon != null && weapon.IsRanged && _ranged != null && !_rig.IsDead;
                _weapons.PresentCrossbowLoaded(weapon != null ? weapon.weaponId : "", ranged && _ranged.Magazine > 0);
                // Only an accepted shot plays a bow's release, for every bow; UI capture, a lost mouse hold or a swap also end a draw.
                bool? bowShot = null;
                if (ranged && !BodyRangedMotion.IsCrossbow(weapon) && _ranged.isActiveAndEnabled && _ranged.Weapon == weapon)
                    bowShot = _ranged.LastDrawShot;
                _weapons.PresentDraw(weapon != null ? weapon.weaponId : "", ranged && _ranged.IsDrawing,
                    ranged ? Mathf.Clamp01(_ranged.Charge) : 0f, bowShot);
            }
            var offhand = _rig.OffhandWeapon;
            string main = weapon != null ? weapon.weaponId : "";
            string off = !_rig.IsHoldingUtility && offhand != null && (weapon == null || !weapon.twoHanded)
                ? offhand.weaponId : "";
            if ((_melee as Component) != null && _melee.ReadSwing(out var swing))
            {
                float stop = Mathf.Clamp01((float)swing.WallContactSample / Mathf.Max(1, swing.SampleCount));
                float recoil = swing.Timing.WallRecoil > 0f
                    ? Mathf.Clamp01((swing.Elapsed - swing.Timing.Windup - swing.Timing.Active * stop) / swing.Timing.WallRecoil) : 1f;
                // The swing keeps the authority's aim, from the eyes where the body stands now. The authority
                // refreshes its eye on fixed steps before the body moves: walking, the hands trailed the body
                // by one frame of travel (8-10 cm) and by two on a combo's first frame (14 Dec 2026). Network
                // clients already place the frame on the body.
                var shown = new SwingFrame(_rig.AimOrigin, swing.PresentationFrame.Rotation);
                PresentCombat(main, off, _melee.PatternId, false, !swing.Recoiled,
                    WeaponVisualRig.BodySwingTime(swing.Elapsed, swing.HitStopAt, swing.Timing.Total, swing.Recoiled),
                    swing.Timing, shown, swing.Recoiled, stop, recoil, true, swing.HitStopAt);
                PresentReaction(_rig.CombatReaction);
                return;
            }
            var frame = new SwingFrame(_rig.AimOrigin, Quaternion.LookRotation(_rig.AimDirection));
            PresentCombat(main, off, "", _rig.IsGuarding, false, 0f, default, frame, bot: true);
            PresentReaction(_rig.CombatReaction);
        }
#endif
    }
}
