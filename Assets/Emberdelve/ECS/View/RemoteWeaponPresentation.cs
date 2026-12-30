using System.Collections.Generic;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Level;
using UnityEngine;
namespace Emberdelve.Player
{
    [DefaultExecutionOrder(100)]
    public sealed partial class RemoteWeaponPresentation : MonoBehaviour, IClothPoseSource
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        , IPreviewGuardModel
#endif
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IPreviewBody _preview;
        private IPreviewBody _rig => _preview?.Actor() != null ? _preview : null;
        private PotionDrinkPresentation _drink;
        private bool HasPreview => _rig != null;
        private bool PreviewInactive => _rig == null || !_rig.IsInPlay || _rig.IsDead;
        private float PreviewEye => _rig != null && _rig.Class != null ? _rig.Class.standEyeHeight : 1.68f;
        private bool PreviewHidden => _rig != null && !IsShown;
        private (bool Reloading, float Progress) PreviewReload()
        {
            var ranged = _rig != null ? _rig.Actor().GetComponent<IPreviewRanged>() : null;
            return ranged != null ? (ranged.IsReloading, ranged.ReloadProgress) : default;
        }
#else
        private bool HasPreview => false;
        private bool PreviewInactive => true;
        private const float PreviewEye = 1.68f;
        private bool PreviewHidden => false;
        private (bool Reloading, float Progress) PreviewReload() => default;
#endif
        private float _drinkRaise;
        private Transform _right, _left, _rightElbow, _leftElbow, _rightShoulder, _leftShoulder;
        private Transform _rightClavicle, _leftClavicle, _neck, _head;
        // The second hand of a two-handed grip: its knuckles and finger joints (index, middle, ring, little x three joints).
        private Transform _leftIndex, _leftLittle, _leftMiddle;
        private readonly Transform[] _leftFingers=new Transform[12];
        // The bow hand on the riser (BowHandFit.Grip), built from the body's animator when it first holds a bow.
        private BowHandFit.Grip _bowGrip;
        private Animator _bowGripFrom;
        private Transform _spine;
        // The torso and legs a one-handed sword's table turns (BodySwordMotion): the pelvis turns over planted feet.
        private Transform _hips,_lowerSpine,_leftUpperLeg,_leftLowerLeg,_leftFoot,_rightUpperLeg,_rightLowerLeg,_rightFoot;
        private BodySwordMotion.Tracker _table=new BodySwordMotion.Tracker();
        // The body's joints for the anatomical ranges every pose keeps (HumanJointRanges); null on a body that is not humanoid.
        private HumanJointRanges.Body _anatomy;
        private readonly float[] _readings=new float[HumanJointRanges.MotionCount*2];
        /// <summary>The sword table's memory for this body; review tools that rebuild the body every frame hand over one they keep.</summary>
        public BodySwordMotion.Tracker SwordTracker { get => _table; set => _table=value ?? new BodySwordMotion.Tracker(); }
        private BodyRangedMotion.Tracker _rangedTable=new BodyRangedMotion.Tracker();
        /// <summary>The bow and crossbow table's memory (review tools that rebuild the body each frame keep one, as for the sword).</summary>
        public BodyRangedMotion.Tracker RangedTracker { get => _rangedTable; set => _rangedTable=value ?? new BodyRangedMotion.Tracker(); }
        /// <summary>True when the last pose came from the sword table (observability for review tools and tests).</summary>
        public bool PosedFromTable { get; private set; }
        // Seconds since the previous pose: the frame's time in play, a review tool's step, or infinity (snap) for a still.
        private float _poseDt=float.PositiveInfinity;
        private AttackTelegraphVisual _attackTell;
        private ISwingPose _tellPattern;
        private float _tellPitch;
        private readonly List<BonePose> _modified = new List<BonePose>(7);
        private struct BonePose { public Transform Bone; public Vector3 Position; public Quaternion Rotation; }
        private void Remember(Transform bone)
        {
            if(bone!=null) _modified.Add(new BonePose { Bone=bone, Position=bone.localPosition, Rotation=bone.localRotation });
        }
        private void Update()
        {
            // Undo last frame's cosmetic IK before legacy Animation samples the next pose. Newest first, so that a bone remembered
            // twice in a frame (the legs when a foot pivots) ends at its first, animated pose.
            for(int i=_modified.Count-1;i>=0;i--) { var pose=_modified[i]; if(pose.Bone!=null) { pose.Bone.localPosition=pose.Position; pose.Bone.localRotation=pose.Rotation; } }
            _modified.Clear();
        }
        private GameObject _mainObject,_offObject,_utilityObject;
        private string _utilityId;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Vector3 UtilityEye => _sliceBody ? _frame.Eye : Carried(_rig.AimOrigin);
#else
        private Vector3 UtilityEye => _frame.Eye;
#endif
        public void PresentUtility(string itemId) => SetUtility(itemId, null);
        internal void PresentHeldUtility(IHeldItem item) => SetUtility(item != null ? item.itemId : "", item);
        private void SetUtility(string itemId, IHeldItem item)
        {
            if (_utilityId == itemId && (string.IsNullOrEmpty(itemId) || _utilityObject != null)) return;
            _returnTime = _hasUtilityPose && string.IsNullOrEmpty(itemId) ? .18f : 0f;
            _hasUtilityPose = _wasWrapping = _releasingLinen = false;
            _utilityPhase = 0f;
            if (_helmLift > 0f) SetHelmLift(0f);
            _utilityId=itemId;
            _drinkRaise=0f;
            if (_utilityObject != null) { _utilityObject.SetActive(false); Discard(_utilityObject); }
            _utilityObject=HandheldUtilityVisual.Create(item != null ? item : HandheldUtilityVisual.Find(itemId),transform);
        }
        private Renderer[] _mainRenderers,_offRenderers;
        private BowPresentation _guardBow;
        private IWeaponPose _main,_off;
        private string _mainId,_offId,_patternId;
        private ISwingPose _pattern;
        private bool _guard,_swing;
        private bool _drawing;
        private float _drawProgress;
        private bool? _bowShot;
        private bool _crossbowLoaded;
        public void PresentCrossbowLoaded(string weapon, bool loaded) =>
            _crossbowLoaded = loaded && weapon == _mainId && _main != null && _main.CanCrossbowGuard;
        private bool _reloadSet, _reloadShown; private float _reloadProgressShown;
        /// <summary>
        /// A reload to show (a body without a ranged component of its own: review tools). Otherwise the body's IPreviewRanged says.
        /// </summary>
        public void PresentReload(string weapon, bool reloading, float progress)
        {
            _reloadSet = true; _reloadShown = reloading && weapon == _mainId; _reloadProgressShown = Mathf.Clamp01(progress);
        }
        // Read the posed launch point while the string is still drawn. During pickup the
        // loose arrow rides the quiver hand, so an early shot uses the bow's shelf line.
        internal bool TryReleaseTip(out Vector3 tip, out Vector3 wing)
        {
            tip = wing = default;
            if (!_mainObject || !_mainObject.activeInHierarchy || _main == null || !_main.IsRanged) return false;
            if (BodyRangedMotion.IsCrossbow(_main))
            {
                Transform bolt = _mainObject.transform.Find("Crossbow_Bolt");
                if (!bolt || !bolt.gameObject.activeInHierarchy) return false;
                tip = bolt.position + bolt.forward * (.5f * Mathf.Max(.3f, _main.projectileLength));
                return true;
            }
            if (!_drawing || !_guardBow || !_guardBow.isActiveAndEnabled) return false;
            wing = _guardBow.WingTipOffset;
            tip = _guardBow.transform.TransformPoint(_guardBow.Nock)
                + _guardBow.ArrowOnStringRotation * Vector3.forward * AmmunitionGeometry.NockedArrowLength;
            return true;
        }

        public void PresentDraw(string weapon, bool drawing, float progress, bool? bowShot = null, bool volley = false)
        {
            _drawing = drawing && weapon == _mainId && !_guard && !_swing && !_recoil
                && !float.IsNaN(progress) && !float.IsInfinity(progress) && progress >= 0f && progress <= 1f;
            _drawProgress = _drawing ? progress : 0f;
            _bowShot = weapon == _mainId ? bowShot : null;
            if (_guardBow) _guardBow.ShowVolley(_drawing && volley);
        }
        private bool _soundPlayed;
        private float _elapsed,_modelLength=1;
        private SwingTiming _timing;
        private SwingFrame _frame;
        private WeaponViewModelSet _models;
        private static readonly Dictionary<string,IWeaponPose> Weapons=new Dictionary<string,IWeaponPose>();
        private Transform _body;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public void Bind(IPreviewBody rig,GameObject model)
        {
            _preview = rig; _body=rig.Actor().transform; _drink=PotionDrinkPresentation.Ensure(rig); BindBones(model);
            rig.BindGuard(this);
        }
#endif
        /// <summary>Bind the raid or review body. PoseNow applies the supplied frame to the same skeleton.</summary>
        public void BindBody(Transform body,GameObject model)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _preview = null;
            _drink=null;
#endif
            _body=body;
            BindBones(model);
        }
        public void PoseNow() => PoseNow(float.PositiveInfinity);
        /// <summary>As <see cref="PoseNow()"/>, <paramref name="deltaTime"/> seconds after the previous pose (blends and the sword table's clocks run; 0 repeats the same frame).</summary>
        public void PoseNow(float deltaTime)
        {
            _poseDt=deltaTime;
            _gazeLeaned=false;
            NextStanceEye();
            TwistSpine();
            if ((_sliceBody || HasPreview) && _utilityObject != null) PoseUtility();
            FinishPose(_sliceBody);
        }

        private void FinishPose(bool returnUtility)
        {
            PoseHeld();
            if (returnUtility) ReturnFromUtility(true);
            SettleLateralShoes();
            PoseStationaryTurn(_poseDt);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            BraceRapier();
#endif
            NoteShownStep();
            PoseBodyMovement(_poseDt);
            FinishQuiverPose();
            PoseWallHands();
            LimitFingers();
            SettleStringCarry();
            RestoreFrame();
        }
        // Last on every pose: the fingers back inside their anatomical ranges (owner, 7 Dec 2026: no finger bent inside out).
        private FingerJointLimits _fingerLimits;
        private void LimitFingers() => _fingerLimits?.Apply(Remember);
        private static void Discard(Object o) { if(o==null) return; if(Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        private void BindBones(GameObject model)
        {
            FinishGreatChange();
            ResetWallHands();
            _canChangeGreat = false;
            _greatRun = 0f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            ResetRapierContact();
            _rapierGrid = null;
#endif
            if (_mainId == "two_handed_sword") ReleaseGreatsword();
            _stringFit = _walkWeight = _walkCarryWeight = _bowCarryWeight = _stepReach = _swayTurnStep = _swayRollStep = _carrySway = _swayGate = 0f;
            _shownReachKnown = _eyeSideKnown = false;
            _carrySwayPosed = false;
            _strideKnown = false;
            _rapierShieldWeight = 0f;
            _models=WeaponViewModelSet.Load();
            _right=_left=_rightElbow=_leftElbow=_rightShoulder=_leftShoulder=_spine=null;
            _hips=_lowerSpine=_leftUpperLeg=_leftLowerLeg=_leftFoot=_rightUpperLeg=_rightLowerLeg=_rightFoot=null;
            _rightClavicle=_leftClavicle=_neck=_head=null; _leftIndex=_leftLittle=_leftMiddle=null; _eyeKnown=false;
            _index=_little=_middle=null; _holdWeight=0f; _swivelSet=false; _twistSet=false; _secondSet=false; _switch=1f; _poseSource=0; _rightArm=default; _leftArm=default;
            var animator=model.GetComponentInChildren<Animator>();
            _anatomy=HumanJointRanges.Body.From(animator);
            _bowGrip=null; _bowGripFrom=animator!=null && animator.isHuman ? animator : null;   // measured at its first bow
            _fingerLimits=FingerJointLimits.For(animator);
            if(animator!=null && animator.isHuman)
            {
                _right=animator.GetBoneTransform(HumanBodyBones.RightHand); _left=animator.GetBoneTransform(HumanBodyBones.LeftHand);
                _rightElbow=animator.GetBoneTransform(HumanBodyBones.RightLowerArm); _leftElbow=animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                _rightShoulder=animator.GetBoneTransform(HumanBodyBones.RightUpperArm); _leftShoulder=animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _spine=animator.GetBoneTransform(HumanBodyBones.Chest) ?? animator.GetBoneTransform(HumanBodyBones.Spine);
                _rightClavicle=animator.GetBoneTransform(HumanBodyBones.RightShoulder); _leftClavicle=animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
                _neck=animator.GetBoneTransform(HumanBodyBones.Neck) ?? animator.GetBoneTransform(HumanBodyBones.Head);
                _head=animator.GetBoneTransform(HumanBodyBones.Head);
                _eyeKnown=BodyFirstPersonView.EyeInHead(animator,model.transform,PreviewEye,out _eyeInHead,out _);
                _headVolume=HeadVolume.Measure(model,animator);
                _hips=animator.GetBoneTransform(HumanBodyBones.Hips); _lowerSpine=animator.GetBoneTransform(HumanBodyBones.Spine);
                _leftUpperLeg=animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg); _leftLowerLeg=animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                _leftFoot=animator.GetBoneTransform(HumanBodyBones.LeftFoot); _rightUpperLeg=animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                _rightLowerLeg=animator.GetBoneTransform(HumanBodyBones.RightLowerLeg); _rightFoot=animator.GetBoneTransform(HumanBodyBones.RightFoot);
                _index=animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
                _little=animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
                _middle=animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                if(_index==null || _little==null || _middle==null) _index=_little=_middle=null;
                _leftIndex=animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
                _leftLittle=animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
                _leftMiddle=animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                if(_leftIndex==null || _leftLittle==null || _leftMiddle==null) _leftIndex=_leftLittle=_leftMiddle=null;
                for(int finger=0;finger<4;finger++) for(int joint=0;joint<3;joint++)
                    _leftFingers[finger*3+joint]=animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal+finger*3+joint);
                for(int finger=0;finger<4;finger++) for(int joint=0;joint<3;joint++)
                    _fingers[finger*3+joint]=animator.GetBoneTransform(HumanBodyBones.RightIndexProximal+finger*3+joint);
                BindUtilityFace(model);
                return;
            }
            foreach(var bone in model.GetComponentsInChildren<Transform>())
            {
                if(bone.name=="wrist.r") _right=bone;
                if(bone.name=="wrist.l") _left=bone;
                if(bone.name=="upperarm.r") _rightShoulder=bone;
                if(bone.name=="upperarm.l") _leftShoulder=bone;
                if(bone.name=="lowerarm.r") _rightElbow=bone;
                if(bone.name=="lowerarm.l") _leftElbow=bone;
                if(bone.name=="spine03") _spine=bone;
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearCache() => Weapons.Clear();
        // _walkWeight: the legs walk (stride shaping, stairs). _walkCarryWeight: the walk also sways the
        // chest and the carried bow, which an attack or a raised guard holds still.
        private float _walkWeight, _walkCarryWeight, _bowCarryWeight, _stepReach;
        // The step's phase for the chest: the shown feet's reach (right ahead of left) over its own running span, so every body
        // and step length sways alike (the reference has one run for every body). The turn follows it at once, the roll 28 degrees
        // of the step behind (the reference's run, see WalkShoulderTurn). The gate fades the sway in and out over SwayFade.
        private float _swayTurnStep, _swayRollStep, _swayGate, _shownReach, _reachSquare = WalkFullReach * WalkFullReach * .5f;
        private bool _shownReachKnown;
        // The eyes' running side place in the body while the chest sways (see SwayWithStep).
        private float _eyeSideMean;
        private bool _eyeSideKnown;

        /// <summary>
        /// The chest's turn and roll at the full step (degrees each way). The shoulders turn against the stepping legs, as in the
        /// reference's run with each weapon (owner's choice C, 17 Dec 2026: the upper body as in that run, for every weapon).
        /// <c>AS_ArmingSword_Stand_RunF</c>, <c>AS_HeaterShield_RunF</c>, <c>AS_Zweihander_Stand_RunF</c>, <c>AS_Rapier_Stand_RunF</c>:
        /// the line between the upper arms turns 17.8 degrees peak to peak against the leg ahead, in phase with the feet, and
        /// rolls 4.6 the step's 28 degrees behind; <c>AS_Longbow_Stand_RunF</c> turns 21.9 and rolls 5.1. Measured in
        /// <c>Logs/acceptance/upper-body-walk-20261217</c> (tools/refmetrics.py and the harmonics against the feet's reach). Our
        /// values give those peaks on our body: 8.2 and 2.1 gave the warrior's shoulders 14.9 and 3.3 (17 Dec, second pass); with
        /// the bow, whose arms hold the shoulders against the chest's roll, 10.2 and 4.5 gave 24.5 and 4.8 at the archer's own step
        /// (fourth pass, scaled to the full reach below). On the shown feet's own span (seventh pass) 9.8 and 2.9 gave 18.9 and
        /// 4.9, the bow's 9.1 and 4.8 gave 21.5 and 5.6.
        /// </summary>
        public const float WalkShoulderTurn = 9.2f, WalkShoulderRoll = 2.7f, WalkBowShoulderTurn = 9.1f, WalkBowShoulderRoll = 4.4f;
        /// <summary>The warrior's full reach of the right foot ahead of the left at the W pace (m, either way): the span the
        /// step's phase starts from before the shown feet's own running span is known, and half of it the least span (a short
        /// shuffle sways less).</summary>
        public const float WalkFullReach = .8f;
        /// <summary>The shown feet's span follows over this time (s, about two steps); the sway fades in and out over
        /// <see cref="SwayFade"/> (s): letting go of W in one 60 Hz frame turned the shoulders 7 degrees in 17 ms and moved the
        /// sword hand 4.4 cm (director, v01, 17 Dec).</summary>
        public const float ReachSpanTime = .8f, SwayFade = .25f;

        internal void SampleWalkingPose(bool walking, float dt) => SampleWalkingPose(walking, true, dt);

        // Sample the animated feet before the lateral correction or weapon IK. Their relative
        // travel preserves the phase on backward steps and across changes of direction.
        // An attack keeps the walking legs and stills only the carry: the stride shaping held the
        // planted rear leg in reach, and without it the pelvis dropped 1.1-1.4 cm a frame as the rear
        // foot lifted, three frames running (walk max 0.86; 14 Dec 2026).
        internal void SampleWalkingPose(bool walking, bool carry, float dt)
        {
            _walkWeight = Mathf.MoveTowards(_walkWeight, walking ? 1f : 0f, dt * StanceRate);
            bool swaying = walking && carry;
            bool rapier = _mainId == "ember_rapier";
            bool settlingRapier = rapier && !walking && carry;
            _walkCarryWeight = Mathf.MoveTowards(_walkCarryWeight, swaying ? 1f : 0f,
                settlingRapier ? dt / SwayFade : dt * StanceRate);
            if (_body == null || _leftFoot == null || _rightFoot == null || _hips == null) return;
            // The legs still take a full stride. Feed only the slower, smaller part of
            // that motion into the shared chest and bow carry, never into aim or timing.
            float follow = 1f - Mathf.Exp(-dt / .065f);
            float reach = Vector3.Dot(_rightFoot.position - _leftFoot.position, _body.forward);
            _stepReach = Mathf.Lerp(_stepReach, swaying ? .32f * Mathf.Clamp(reach, -.8f, .8f) : 0f, follow);
            // The chest's step phase from the feet as last shown, over the shown reach's running span, unclamped within a long
            // stride (a clamp at the reach's peak would put a corner in the turn). The roll's 47 ms lag is the reference's 28 degrees
            // at our 0.55 s cycle. Only the forward step sways the chest (the reference's runs go ahead): across, the crossing feet
            // hold one ahead of the other the whole cycle.
            // The greatsword's own steps (WalkGreatFeet) go twice as often as its pelvis. On them its chest shook 3.35 times a second
            // (176 degrees/s at the peak, the sword 128) and turned with its pelvis, not against it (director, v02); the chest
            // counters the pelvis with its animation's feet until those steps keep the animation's pace: while the greatsword is
            // held, not only while its own steps run, since those end 0.07 s before the walk does and the switch of source
            // turned the shoulders 6 degrees in one 120 Hz tick (v03 trial).
            float shown = _mainId == "two_handed_sword" || !_shownReachKnown ? reach : _shownReach;
            if (swaying && dt > 0f) _reachSquare = Mathf.Lerp(_reachSquare, shown * shown, 1f - Mathf.Exp(-dt / ReachSpanTime));
            float span = Mathf.Max(Mathf.Sqrt(2f * _reachSquare), .5f * WalkFullReach);
            _swayGate = Mathf.MoveTowards(_swayGate, swaying ? 1f : 0f, dt / SwayFade);
            if (_swayGate <= 0f) _eyeSideKnown = false;   // the eyes' running place starts afresh with the next walk
            // The rapier stands with the left foot well ahead. Feeding that new
            // stance back as a step pulls the guard across the view on release.
            // Keep the last moving phase and let the carry fade do the settling.
            if (settlingRapier && _walkCarryWeight > 0f) return;
            float phase = Mathf.Clamp(shown / span, -1.5f, 1.5f) * Mathf.SmoothStep(0f, 1f, _swayGate) * (1f - _lateralWeight);
            // The shown feet are a frame old; the turn's own smoothing is kept short (3 ms): at 12 ms the shoulders came 19 degrees
            // of the step after the reference's (170 against 189, seventh pass). At a stop the feet close in 0.1 s and the
            // shoulders unwound 9 degrees with them, 1.5 degrees a 120 Hz tick (eighth pass, the director's limit 1); out of the
            // walk the turn eases back over 60 ms.
            float turn = Mathf.Lerp(_swayTurnStep, phase, 1f - Mathf.Exp(-dt / (swaying ? .003f : .06f)));
            // A quick restart can find the boots opposite the phase we held on
            // release. Rejoin at most as fast as a normal two-cycle/s stride.
            _swayTurnStep = rapier && swaying ? Mathf.MoveTowards(_swayTurnStep, turn, 4f * Mathf.PI * dt) : turn;
            _swayRollStep = Mathf.Lerp(_swayRollStep, phase, 1f - Mathf.Exp(-dt / .047f));
        }

        // Fit the ankle track to the distance the root travels during the shared walk cycle.
        internal void ShapeWalkingStep(Vector3 heading, float longStep)
        {
            if (_walkWeight <= 0f && longStep <= 0f) return;
            if (_anatomy == null || _hips == null || _rightUpperLeg == null || _leftUpperLeg == null ||
                _rightLowerLeg == null || _leftLowerLeg == null || _rightFoot == null || _leftFoot == null) return;
            Vector3 right = _rightFoot.position, left = _leftFoot.position;
            Vector3 middle = (_rightUpperLeg.position + _leftUpperLeg.position) * .5f;
            // The hip joints define the animated pelvis width, including its yaw on a strafe.
            Vector3 sagittal = Vector3.Cross(_rightUpperLeg.position - _leftUpperLeg.position, Vector3.up).normalized;
            Vector3 drop = Vector3.up * (.03f * longStep);
            if (longStep > 0f)
            {
                Remember(_hips);
                _hips.position -= drop;
            }
            Extend(0, _rightUpperLeg, _rightLowerLeg, _rightFoot, right);
            Extend(1, _leftUpperLeg, _leftLowerLeg, _leftFoot, left);

            void Extend(int side, Transform upper, Transform lower, Transform foot, Vector3 ankle)
            {
                float along = Vector3.Dot(ankle - middle, heading);
                float carry = Mathf.Clamp(along * .55f, -.13f, .13f) * longStep;
                if (carry < 0f)
                    carry *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.36f, -.14f, along));
                Vector3 offset = heading * carry;
                if (_walkWeight > 0f)
                {
                    // The rear shoe still bears weight as it passes behind the hips. Keep the
                    // extension through that part of stance and limit it to the leg's reach.
                    // In the regular walk the incoming knee is already extended. Adding forward
                    // reach there would push the foot forward as soon as the knee bends.
                    float regular = Mathf.Clamp((along - .24f) * .09f, -.04f, 0f);
                    float extended = Mathf.Clamp(.03f + along * .7f, -.07f, .18f);
                    float extension = Mathf.Lerp(regular, extended, longStep);
                    offset = Vector3.Lerp(offset, sagittal * extension, _walkWeight);
                }
                // The soft boot rolls onto its forefoot behind the pelvis. Raise the ankle
                // there to retain sole contact without lifting the lead foot off the floor.
                float toeRoll = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.05f, -.21f, along));
                Vector3 target = ankle + offset + Vector3.up * (.02f * toeRoll * longStep);
                Vector3 delta = target - upper.position;
                float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .002f;
                float planarReach = Mathf.Sqrt(Mathf.Max(0f, reach * reach - delta.y * delta.y));
                Vector3 planar = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(delta, Vector3.up), planarReach);
                target = upper.position + planar + Vector3.up * delta.y;
                // Carry the animation's knee plane to the new ankle direction. A fixed world
                // knee target can twist the thigh as a nearly straight leg extends past it.
                Vector3 originalLeg = ankle - (upper.position + drop);
                Quaternion swing = Quaternion.FromToRotation(originalLeg, target - upper.position);
                Vector3 knee = upper.position + swing * (lower.position - upper.position);
                StanceLeg(side, upper, lower, foot, target, knee, foot.rotation);
            }
        }

        // The pelvis follows the lateral step. Keep the torso in its sampled pose so
        // the eyes and held weapon continue to follow the player's aim.
        internal float TurnWalkingLegs(float yaw)
        {
            if (_leftUpperLeg == null || _rightUpperLeg == null || Mathf.Abs(yaw) < .05f) return 0f;
            Vector3 up = _body.up;
            float pelvisTurn = 0f;
            if (_hips != null && _lowerSpine != null)
            {
                pelvisTurn = Mathf.Clamp(yaw * .7f, -28f, 28f);
                Vector3 spinePosition = _lowerSpine.position;
                Quaternion spineRotation = _lowerSpine.rotation;
                Remember(_hips);
                Remember(_lowerSpine);
                _hips.rotation = Quaternion.AngleAxis(pelvisTurn, up) * _hips.rotation;
                _lowerSpine.SetPositionAndRotation(spinePosition, spineRotation);
            }
            // Keeping the remaining turn small preserves the space between the boots.
            Quaternion turn = Quaternion.AngleAxis(Mathf.Clamp(yaw - pelvisTurn, -12f, 12f), up);
            Remember(_leftUpperLeg);
            Remember(_rightUpperLeg);
            _leftUpperLeg.rotation = turn * _leftUpperLeg.rotation;
            _rightUpperLeg.rotation = turn * _rightUpperLeg.rotation;
            return pelvisTurn;
        }

        private static IWeaponPose Resolve(string id)
        {
            if(string.IsNullOrEmpty(id)) return null;
            if (Weapons.TryGetValue(id, out var found) && (found as UnityEngine.Object) != null) return found;
            Weapons.Clear();
            foreach(var weapon in View.PoseAssets.LoadedWeapons()) Weapons[weapon.weaponId]=weapon;
            Weapons.TryGetValue(id,out found); return found;
        }
        private bool _recoil, _bot;
        /// <summary>A melee weapon is in the main hand (not fists, a torch or a ranged weapon).</summary>
        public bool HoldsMelee => _main!=null && !_main.IsRanged && !_main.isUnarmed && _main.weaponId!=HandheldTorchVisual.WeaponId;
        public bool HoldsShield => _off!=null && _off.IsShield;
        internal float HeldMovementFactor => Rules.CombatMath.HeldFactor(
            _main != null ? _main.heldMoveSpeedPenalty : 0f,
            HoldsShield && (_main == null || !_main.twoHanded) ? _off.heldMoveSpeedPenalty : 0f, 0f);
        internal float ShownGuardMoveMultiplier(float classDefault)
        {
            IWeaponPose item = HoldsShield && (_main == null || !_main.twoHanded) ? _off : _main;
            return Mathf.Clamp(item != null ? item.guardMoveMultiplier : classDefault, .1f, 1f);
        }
        private float _stopFraction, _recoilProgress;
        private CombatReactionState _reaction;
        /// <summary>A body shows a reaction a little larger than the player's own view does, so it reads from a few metres away.</summary>
        public const float BodyReactionScale = 1.25f;
        /// <summary>The combat reaction this body shows (the owner's CombatReaction, or the replicated one).</summary>
        public void PresentReaction(in CombatReactionState state) => _reaction = state;
        /// <summary>The reaction offset of this frame in the aim frame (observability for gates and review tools).</summary>
        public CombatReactionPose.Offset ReactionOffset => CombatReactionPose.Scale(CombatReactionPose.Sample(_reaction, HoldsShield), 1f);
        public void Present(string main,string off,string pattern,bool guard,bool swing,float elapsed,SwingTiming timing,SwingFrame frame,
            bool recoil=false,float stopFraction=0f,float recoilProgress=0f,bool bot=false,float hitStopAt=0f)
        {
            if (_sliceBody && _utilityObject != null)
            {
                main = off = pattern = string.Empty;
                guard = swing = recoil = false;
                if (_quiver != null && _quiver.activeSelf) _quiver.SetActive(false);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rapierSwing != 0 && (pattern != _patternId || main != _mainId || (!swing && !recoil))) ResetRapierContact();
#endif
            _table.HitStopAt = swing && !recoil ? hitStopAt : 0f;
            _bot=bot;
            _recoil=recoil; _stopFraction=stopFraction; _recoilProgress=recoilProgress;
            if (main != _mainId)
            {
                BeginGreatChange(main);
                _stringFit=0f; _mainId=main; _main=Resolve(main); _patternId=null;
                if (_greatChange != GreatChange.Stowing) Replace(ref _mainObject,ref _mainRenderers,_main,true);
            }
            if(off!=_offId) { _offId=off; _off=Resolve(off); Replace(ref _offObject,ref _offRenderers,_off,false); }
            if(pattern!=_patternId)
            {
                _patternId=pattern; _pattern=null;
                if(_main!=null && _main.swingPatterns!=null) foreach(var candidate in _main.swingPatterns)
                    if(candidate!=null && candidate.patternId==pattern) { _pattern=candidate; break; }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!swing || !_swing || elapsed < _elapsed - .03f) _soundPlayed = false;
            if (swing && !_soundPlayed && elapsed >= timing.Windup && elapsed <= timing.ActiveEnd &&
                _rig != null && !_rig.IsLocallyControlled)
            {
                _soundPlayed = true;
                Emberdelve.Feedback.SceneAudio.PlayAttached(Emberdelve.Components.LocalCues.SwingFor(_mainId), _rig.Actor().transform, Vector3.up * 1.4f, .7f);
            }
#endif
            _guard=guard; _swing=swing && _pattern!=null; _elapsed=elapsed; _timing=timing; _frame=StandingPoseFrame(frame);
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Read the body's final pose, including its lean, squat and impact reaction. Only the
        // locally simulated rig supplies contacts to the authority. No client transform is sent.
        bool IPreviewGuardModel.TryGuardModel(IWeaponPose weapon, bool shield, out GuardAttachment pose, out float length)
        {
            if (TryGuardModel(weapon, shield, out Transform model, out length))
            {
                pose = new GuardAttachment(model.position, model.rotation, model.lossyScale);
                return true;
            }
            pose = default;
            return false;
        }
#endif

        public bool TryGuardModel(IWeaponPose weapon, bool shield, out Transform model, out float length)
        {
            model = null;
            length = _modelLength;
            if (!_guard || _swing || _recoil || _greatChange == GreatChange.Stowing || weapon == null ||
                !isActiveAndEnabled || PreviewHidden) return false;
            if (shield)
            {
                if (!HoldsShield || _offId != weapon.weaponId || !_offObject) return false;
                model = _offObject.transform;
            }
            else
            {
                if (HoldsShield || _mainId != weapon.weaponId || !_mainObject) return false;
                model = _mainObject.transform;
                if (weapon.CanBowGuard && _guardBow != null) model = _guardBow.transform;
            }
            return model.gameObject.activeInHierarchy;
        }

        private void Replace(ref GameObject target,ref Renderer[] renderers,IWeaponPose weapon,bool main)
        {
            if(target!=null) { target.SetActive(false); Discard(target); } target=null; renderers=null;
            if(main) _outline=null;
            if(weapon==null || weapon.isUnarmed) return;
            var entry=_models!=null ? _models.Find(weapon.weaponId) : null;
            if(entry!=null)
            {
                target=Instantiate(entry.prefab,transform);
                if(main) _modelLength=Mathf.Max(.01f,entry.length);
            }
            else
            {
                var visual=WeaponVisualBuilder.Build(weapon,transform);
                if(visual==null) return;
                visual.enabled=false; target=visual.gameObject; if(main) _modelLength=1;
            }
            target.name=main ? "RemoteMainHand" : "RemoteOffHand";
            foreach(var collider in target.GetComponentsInChildren<Collider>()) Discard(collider);
            renderers=target.GetComponentsInChildren<Renderer>(true);
            if(main)
            {
                // Only melee carries use the blade outline for head and wall
                // clearance. A drawn bow uses its own moving limbs and nock.
                if (!weapon.IsRanged) _outline=OutlineOf(target,out _outlineReach);
                else _outlineReach=0f;
                _guardBow = weapon.CanBowGuard ? target.GetComponentInChildren<BowPresentation>(true) : null;
            }
        }
        private static void Visibility(Renderer[] renderers,bool visible)
        {
            if(renderers==null) return;
            foreach(var renderer in renderers) if(renderer!=null) renderer.enabled=visible;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void PoseLateFrame(float dt)
        {
            if(_rig==null) return;
            bool visible=IsShown;
            UpdateBotSwing(visible && !_rig.IsInFloorTransit);
            _poseDt=dt; _gazeLeaned=false; NextStanceEye();
            if (!visible) { FinishGreatChange(); _canChangeGreat = false; }
            Visibility(_mainRenderers,visible); Visibility(_offRenderers,visible);
            // The quiver belongs to a carried bow; PoseBow shows and places it.
            if(_quiver!=null && _quiver.activeSelf && !(visible && _main!=null && _main.CanBowGuard)) _quiver.SetActive(false);
            // The owner's remote model must not leave a second point light/flame running.
            if (_mainObject != null && _main != null && _main.weaponId == HandheldTorchVisual.WeaponId)
                _mainObject.SetActive(visible);
            if (_utilityObject != null)
            {
                _utilityObject.SetActive(visible);
                if (visible) PoseUtility();
            }
            if(!visible)
            {
                ResetPosture();
                ResetWallHands();
                _returnTime=0f; if (_helmLift>0f) SetHelmLift(0f);
                _drawing=false; _drawProgress=0f;
                var hiddenBow=_mainObject!=null ? _mainObject.GetComponentInChildren<BowPresentation>() : null;
                if(hiddenBow!=null) hiddenBow.SetDraw(0f);
                _shownReachKnown=false;
                RestoreFrame();
                return;
            }
            FinishPose(true);
        }
#endif

        // Sample the walking stride before terrain IK replants a foot on a new tread.
        // That ankle correction is not a change of phase for the shoulders.
        private void NoteShownStep()
        {
            _shownReachKnown = _body != null && _leftFoot != null && _rightFoot != null;
            if (_shownReachKnown) _shownReach = Vector3.Dot(_rightFoot.position - _leftFoot.position, _body.forward);
        }

        // ---- The arm as a skeleton, not two free bones ------------------------------------------------------------------------
        // The elbow is a hinge. Its axis in each bone's own space is a constant of the rig; it is read from the animated pose
        // (upper arm x forearm, once the elbow is visibly bent) and every posed arm is then built on that axis: the upper arm
        // rolls so that the forearm flexes the way it does in the animation, never sideways or backwards.
        private struct ArmRig { public bool Known; public float Bend; public Quaternion Upper, Lower; }
        private ArmRig _rightArm,_leftArm;
        private const float HingeSeenFrom=12f, HingeSureAt=60f;

        private static void LearnHinge(ref ArmRig rig,Transform shoulder,Transform elbow,Transform wrist)
        {
            if(shoulder==null || elbow==null || wrist==null || rig.Bend>=HingeSureAt) return;
            Vector3 upper=elbow.position-shoulder.position, lower=wrist.position-elbow.position;
            float bend=Vector3.Angle(upper,lower);
            if(bend<HingeSeenFrom || bend<=rig.Bend) return;
            Vector3 hinge=Vector3.Cross(upper,lower).normalized;
            rig.Upper=Quaternion.Inverse(Quaternion.LookRotation(upper.normalized,hinge))*shoulder.rotation;
            rig.Lower=Quaternion.Inverse(Quaternion.LookRotation(lower.normalized,hinge))*elbow.rotation;
            rig.Known=true; rig.Bend=bend;
        }

        // Places the two arm bones for an elbow at `elbowAt` and a wrist at `wristAt`; the elbow points along `bend`.
        private static void SetArm(in ArmRig rig,Transform shoulder,Transform elbow,Transform wrist,Vector3 elbowAt,Vector3 wristAt,Vector3 bend)
        {
            Vector3 upper=elbowAt-shoulder.position, lower=wristAt-elbowAt;
            Vector3 hinge=Vector3.Cross(upper,-bend);
            if(rig.Known && hinge.sqrMagnitude>1e-8f && upper.sqrMagnitude>1e-8f && lower.sqrMagnitude>1e-8f)
            {
                hinge.Normalize();
                shoulder.rotation=Quaternion.LookRotation(upper.normalized,hinge)*rig.Upper;
                elbow.rotation=Quaternion.LookRotation(lower.normalized,hinge)*rig.Lower;
                return;
            }
            shoulder.rotation=Quaternion.FromToRotation(elbow.position-shoulder.position,upper)*shoulder.rotation;
            elbow.rotation=Quaternion.FromToRotation(wrist.position-elbow.position,wristAt-elbow.position)*elbow.rotation;
        }

        private void PoseHeld()
        {
            LearnHinge(ref _rightArm,_rightShoulder,_rightElbow,_right);
            LearnHinge(ref _leftArm,_leftShoulder,_leftElbow,_left);
            // The table paths lean after their stance (it sets the trunk); every other pose leans first, before its arms reach.
            AdvanceGreatChange();
            if (_greatChange == GreatChange.Stowing)
            {
                PosedFromTable = PoseFromTable(_mainObject.transform);
                return;
            }
            if(!PosesFromTable()) LeanWithGaze();
            if (_main != null && _main.isUnarmed && _pattern != null && (_swing || _recoil) && _utilityObject == null)
                PosePunch();
            if(_mainObject!=null)
            {
                var t=_mainObject.transform;
                if(_anatomy!=null && BodyRangedMotion.Covers(_main))
                {
                    PoseRangedFromTable(t);
                }
                else if(_guard && _main.CanBowGuard)
                {
                    GuardModel.ApplyBow(t,_frame.Eye,_frame.Rotation);
                    var bow=t.GetComponentInChildren<BowPresentation>();
                    if(bow!=null) { bow.SetDraw(0f); bow.ShowArrow(false); }
                    PlaceQuiver();
                    HoldPoint(_leftShoulder,_leftElbow,_left,t.TransformPoint(BowGuardPose.LeftGrip),LeftElbowHint,1f);
                    HoldPoint(_rightShoulder,_rightElbow,_right,t.TransformPoint(BowGuardPose.RightGrip),RightElbowHint,1f);
                }
                else if(_main.CanBowGuard)
                {
                    PoseBow(t);
                }
                else if(_main.CanCrossbowGuard)
                {
                    CrossbowGoatsFoot.Hide(t);
                    if(_guard) GuardModel.ApplyCrossbow(t,_frame.Eye,_frame.Rotation);
                    else
                    {
                        t.localScale=Vector3.one;
                        // Both clients see the same ready weapon frame used by the authority's
                        // muzzle; the idle wrist must not drive a separate lower weapon pose.
                        t.SetPositionAndRotation(_frame.Eye+_frame.Rotation*CrossbowGuardPose.ReadyPosition,
                            _frame.Rotation*CrossbowGuardPose.ReadyRotation);
                    }
                var reload = PreviewReload();
                var crossbow = t.GetComponent<WeaponVisualRig>();
                if (crossbow != null) crossbow.SetCrossbowState(_crossbowLoaded, reload.Reloading, reload.Progress);
                // The arms keep their lengths: a grip out of reach is approached, the bones are never stretched to it.
                HoldPoint(_rightShoulder,_rightElbow,_right,t.TransformPoint(FirstPersonArmsDriver.CrossbowRightGrip),RightElbowHint,1f);
                HoldPoint(_leftShoulder,_leftElbow,_left,t.TransformPoint(FirstPersonArmsDriver.CrossbowLeftGrip(!_guard && reload.Reloading,reload.Progress)),LeftElbowHint,1f);
                }
                else if (_main.weaponId == HandheldTorchVisual.WeaponId)
                {
                    PoseTorch(t);
                }
                else if(HasHandFrame && !_main.IsRanged)
                {
                    PoseMelee(t);
                    PoseRapierReaction(t);
                }
                else if(_recoil && _pattern!=null)
                {
                    WeaponVisualRig.SampleRecoil(_pattern,_stopFraction,_recoilProgress,_guard,out var position,out var rotation,_main!=null&&_main.twoHanded);
                    Vector3 start=_frame.Eye+_frame.Rotation*position;
                    t.localScale=Vector3.one*(_pattern.BladeLength(_main)/_modelLength);
                    t.SetPositionAndRotation(ReachAndHold(start),_frame.Rotation*rotation*Quaternion.Euler(90,0,0));
                }
                else if(_swing && _elapsed<_timing.Total && _pattern!=null)
                {
                    var pose=_pattern.Evaluate(_elapsed,_timing);
                    _frame.BladeSegment(pose,_pattern.BladeLength(_main),out var start,out _);
                    t.localScale=Vector3.one*(_pattern.BladeLength(_main)/_modelLength);
                    t.SetPositionAndRotation(ReachAndHold(start),_frame.Rotation*pose.LocalRotation*Quaternion.Euler(90,0,0));
                }
                else if(_guard && !_main.IsRanged)
                {
                    GuardBladePose.ResolveRoot(_frame.Eye,_frame.Rotation,true,out var position,out var rotation,_main.twoHanded);
                    t.SetPositionAndRotation(position,rotation*Quaternion.Euler(90,0,0));
                    t.localScale=Vector3.one*(GuardBladePose.BladeSizeFor(_main.twoHanded).z/_modelLength);
                    Reach(_rightShoulder,_rightElbow,_right,position);
                }
                else
                {
                    t.localScale=Vector3.one;
                    t.SetPositionAndRotation(_right!=null ? _right.position : _body.position+Vector3.up,
                        _body.rotation*(_main.IsRanged ? Quaternion.identity : Quaternion.Euler(150,0,-12)));
                }
            }
            if(_offObject!=null)
            {
                if(HoldsShield) PoseShield(_offObject.transform);
                else
                {
                    _offObject.transform.localScale=Vector3.one;
                    _offObject.transform.SetPositionAndRotation(_left!=null ? _left.position : _body.position+Vector3.up,
                        _body.rotation*Quaternion.Euler(0,-30,0));
                }
            }
        }

        // Midspan of the hand strap on the inside of WV_kite_shield, in prefab-root metres.
        // The second vertical strap sits further along the forearm. Positive Z faces the opponent.
        private static readonly Vector3 KiteHandStrap = new Vector3(.075f,.182f,-.003f);
        // Keep the outside edge clear of the returning sword even at the widest torso turn.
        private const float KiteCarryTurn = 38f * Mathf.Deg2Rad;

        // With the rapier the animated left wrist hangs beside the ribs. Bring
        // the board forward and in, keeping the strap as the hand's IK target.
        private static readonly Vector3 RapierShieldReach = new Vector3(.114f, -.09f, .21f);
        private float _rapierShieldWeight;

        private void PoseShield(Transform shield)
        {
            bool rapier = _mainId == "ember_rapier";
            bool ready = rapier && !_swing && !_recoil && !_reaction.IsActive && _table.State == "ready";
            _rapierShieldWeight = rapier ? Mathf.MoveTowards(_rapierShieldWeight, ready ? 1f : 0f, _poseDt * StanceRate) : 0f;
            if(_guard)
            {
                var raised=GuardShieldPose.Resolve(_frame.Eye,_frame.Rotation);
                var push=CombatReactionPose.Sample(_reaction,true);
                if(push.Weight>0f) raised=new GuardShieldShape(raised.Position+_frame.Rotation*(push.Left*BodyReactionScale),raised.Rotation,raised.Scale);
                GuardModel.ApplyShield(shield,raised);
            }
            else
            {
                // Pivot about the carried shield centre as the torso turns through a cut. Moving
                // the board forward instead would place it across the returning sword blade.
                Quaternion rotation=_body.rotation*Quaternion.Euler(0,-30,0);
                // The hand it hangs on rode the chest's step sway whole; the board moves as the weapon frame does (SwayedLikeWeapon).
                Vector3 carry=_left!=null ? SwayedLikeWeapon(_left.position) : _body.position+Vector3.up;
                if (_rapierShieldWeight > 0f)
                {
                    Quaternion lean = _frameCarried ? _leanOnlyTurn : Quaternion.identity;
                    carry += lean * _body.rotation * RapierShieldReach * Mathf.SmoothStep(0f, 1f, _rapierShieldWeight);
                }
                // Let the shield arm open before the chest snaps through the first cut.
                // Keep the board outside the shoulder on an arc, returning to the carried
                // pose before the blade crosses the body. The strap still drives the grip.
                if (_swing && _patternId == "arming_cut_1" && !_recoil && _timing.Windup > 0f)
                {
                    float phase = _elapsed / _timing.Windup;
                    float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.22f, .55f, phase))
                        * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.94f, 1.24f, phase)));
                    Vector3 local = _body.InverseTransformPoint(carry);
                    float sweep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.49f, 1.12f, phase));
                    Vector3 arc = new Vector3(-.48f - .085f * Mathf.Sin(Mathf.PI * sweep), local.y, Mathf.Lerp(.38f, -.32f, sweep));
                    carry = _body.TransformPoint(Vector3.Lerp(local, arc, weight));
                }
                if(_leftShoulder!=null && _leftElbow!=null && _left!=null)
                {
                    Vector3 radial=Vector3.ProjectOnPlane(carry-_leftShoulder.position,_body.up);
                    float radius=radial.magnitude;
                    if(radius>.001f)
                    {
                        // Keep half a forearm of space behind the board for the arm and its plate.
                        float clearance=.5f*Vector3.Distance(_leftElbow.position,_left.position);
                        float cone=Mathf.Acos(Mathf.Clamp01(clearance/radius));
                        Vector3 restNormal=rotation*Vector3.forward;
                        Vector3 normal=Vector3.RotateTowards(radial/radius,restNormal,cone,0f);
                        normal=Vector3.RotateTowards(restNormal,normal,KiteCarryTurn,0f);
                        rotation=Quaternion.LookRotation(normal,_body.up);
                    }
                }
                GuardModel.SetWorldScale(shield,GuardShieldPose.Scale);
                shield.SetPositionAndRotation(carry,rotation);
                ClearCarryShield(shield);
            }

            if(_leftShoulder==null || _leftElbow==null || _left==null) return;
            Vector3 strap=shield.TransformPoint(KiteHandStrap);
            Remember(_leftShoulder);
            Remember(_leftElbow);
            Remember(_left);
            if(_leftMiddle==null)
            {
                ReachArm(_leftShoulder,_leftElbow,_left,strap-shield.forward*.07f,HintFrame*LeftElbowHint,1f);
                return;
            }

            // Thumb uppermost on the vertical strap. The fingers enter from the wearer's side,
            // then close back around the leather while the wrist and arm stay inside the shield.
            Vector3 knuckles=shield.up;
            Vector3 fingers=(shield.right*.475f+shield.forward*.88f).normalized;
            Vector3 palm=-Vector3.Cross(fingers,knuckles).normalized;
            Vector3 currentK=(_leftIndex.position-_leftLittle.position).normalized;
            Vector3 currentF=Vector3.ProjectOnPlane(_leftMiddle.position-_left.position,currentK).normalized;
            if(currentF.sqrMagnitude<.5f || currentK.sqrMagnitude<.5f) return;
            Quaternion turn=Quaternion.LookRotation(knuckles,fingers)*Quaternion.Inverse(Quaternion.LookRotation(currentK,currentF));
            Quaternion orientation=turn*_left.rotation;
            // From the middle knuckle to the strap through the padded gauntlet's curved fingers.
            Vector3 wristToGrip=turn*(_leftMiddle.position-_left.position)+palm*.018f+shield.forward*.017f;
            Vector3 bend=-shield.forward*2f-shield.right*.7f-shield.up*.45f;
            ReachArm(_leftShoulder,_leftElbow,_left,strap-wristToGrip,bend,1f);
            _left.rotation=orientation;
            CloseFist(_leftFingers,fingers,palm);
        }

        // ---- A bow held by a body -------------------------------------------------------------------------------------------
        // Carried low in the bow hand. To shoot, the bow arm is raised and held out towards the target, the string hand takes
        // the string and draws it back to the face, the elbow out to the side and level with the shoulder.
        public static readonly Vector3 BowCarry=new Vector3(-.27f,-.60f,.28f), BowAim=new Vector3(-.05f,-.14f,.56f);
        public static readonly Vector3 BowCarryEuler=new Vector3(18f,-25f,-40f), BowAimEuler=new Vector3(0f,-5f,-8f);
        /// <summary>The pull of the string on a body (first person frames its own): straight back to the face.</summary>
        public const float BodyDrawSide=0f, BodyDrawDepth=.34f;
        /// <summary>Raising and lowering the bow (1/s), and how far behind a held point the wrist stays (m).</summary>
        public const float BowRaiseRate=5f, PalmBehind=.07f;
        /// <summary>How long the bow stays raised after a shot (seconds).</summary>
        public const float BowFollowThrough=.45f;
        private float _bowRaise,_lastDrawAt=float.NegativeInfinity;
        private Vector3 _releasePoint;
        // A quiver on the right hip of whoever carries a bow (body space), and where its mouth is (quiver space).
        public static readonly Vector3 QuiverPosition=new Vector3(.21f,.90f,-.03f), QuiverEuler=new Vector3(-16f,0f,-7f), QuiverMouth=new Vector3(0f,.20f,0f);
        private GameObject _quiver;

        private void PlaceQuiver()
        {
            if(_quiver==null)
            {
                _quiver=new GameObject("HipQuiver");
                _quiver.transform.SetParent(transform,false);
                QuiverPart("Case",new Vector3(0f,0f,0f),new Vector3(.075f,.36f,.075f),_main.gripMaterial);
                QuiverPart("Rim",new Vector3(0f,.175f,0f),new Vector3(.085f,.02f,.085f),_main.shaftMaterial);
                // Five low-poly arrows, nocks up and fletching clear of the rim; cut short, since their heads stay inside the case.
                for(int i=0;i<5;i++)
                {
                    float a=i*Mathf.PI*2f/5f+.3f, spread=i==0 ? 0f : 1f;
                    var arrow=new GameObject("Arrow"+i).transform; arrow.SetParent(_quiver.transform,false);
                    arrow.localPosition=new Vector3(Mathf.Cos(a)*.019f*spread,.335f+(i%2)*.012f,Mathf.Sin(a)*.019f*spread);
                    arrow.localRotation=Quaternion.Euler(Mathf.Sin(a)*4f*spread,i*71f,-Mathf.Cos(a)*4f*spread)*Quaternion.Euler(90f,0f,0f);
                    AmmunitionGeometry.CreateModel(arrow,AmmunitionKind.Arrow,.45f,_main.shaftMaterial).layer=gameObject.layer;
                }
            }
            if(!_quiver.activeSelf) _quiver.SetActive(true);
            UpdateQuiverMount();
        }

        private void QuiverPart(string name,Vector3 position,Vector3 size,Material material)
        {
            var part=GameObject.CreatePrimitive(PrimitiveType.Cube); part.name=name;
            var collider=part.GetComponent<Collider>(); collider.enabled=false; Discard(collider);
            part.transform.SetParent(_quiver.transform,false); part.transform.localPosition=position; part.transform.localScale=size;
            part.layer=gameObject.layer;
            if(material!=null) part.GetComponent<Renderer>().sharedMaterial=material;
        }
        private static readonly Vector3 BowArmHint=new Vector3(-.5f,-1f,-.15f), DrawArmHint=new Vector3(1f,.1f,-.35f);

        private void PoseBow(Transform t)
        {
            bool draw = _drawing && !PreviewReload().Reloading;
            // After the release the bow arm stays up for a moment (the string has snapped forward, the arrow is on its way).
            if(draw) _lastDrawAt=Time.time;
            bool up=draw || (Application.isPlaying && Time.time-_lastDrawAt<BowFollowThrough);
            _bowRaise=Application.isPlaying ? Mathf.MoveTowards(_bowRaise,up ? 1f : 0f,_poseDt*BowRaiseRate) : (draw ? 1f : 0f);
            float raised=Mathf.SmoothStep(0f,1f,_bowRaise);
            t.localScale=Vector3.one;
            Quaternion rotation=_frame.Rotation*Quaternion.Slerp(Quaternion.Euler(BowCarryEuler),Quaternion.Euler(BowAimEuler),raised);
            Vector3 grip=_frame.Eye+_frame.Rotation*Vector3.Lerp(BowCarry,BowAim,raised);
            t.SetPositionAndRotation(grip,rotation);
            var bow=t.GetComponentInChildren<BowPresentation>();
            if(bow==null) return;
            t.position+=grip-bow.transform.position;   // the bow hand holds the grip of the bow, wherever the root of the model is
            bow.SetDrawShape(BodyDrawSide,BodyDrawDepth);
            float progress=draw ? _drawProgress : 0f;
            bow.SetDraw(BowPresentation.StringDraw(progress)*raised);
            Vector3 animatedHand=_right!=null ? _right.position : grip;
            // Side-on to the target with the bow up: the bow shoulder forward, the string shoulder back.
            TurnChest(BowStanceYaw*raised);
            if(_leftClavicle!=null) { Remember(_leftClavicle); SwingMotion.SwingClavicle(_leftClavicle,_leftShoulder,grip,raised,ChestNow); }
            HoldPoint(_leftShoulder,_leftElbow,_left,grip,BowArmHint,1f);
            PlaceQuiver();
            if(draw && progress<BowPresentation.ArrowNockedAt)
            {
                // The draw begins at the quiver: down for an arrow, up with it to the string.
                Vector3 mouth=_quiver.transform.TransformPoint(QuiverMouth), string0=bow.transform.TransformPoint(bow.Nock), target;
                if(progress<BowPresentation.ArrowTakenAt)
                {
                    target=Vector3.Lerp(animatedHand,mouth,Mathf.SmoothStep(0f,1f,progress/BowPresentation.ArrowTakenAt));
                    bow.ShowArrow(false);
                }
                else
                {
                    float k=Mathf.SmoothStep(0f,1f,(progress-BowPresentation.ArrowTakenAt)/(BowPresentation.ArrowNockedAt-BowPresentation.ArrowTakenAt));
                    target=Vector3.Lerp(mouth,string0,k)+_body.right*(.10f*Mathf.Sin(Mathf.PI*k));
                    bow.PlaceArrow(target,Quaternion.Slerp(_quiver.transform.rotation*Quaternion.LookRotation(Vector3.down,Vector3.forward),bow.ArrowOnStringRotation,k*k));
                }
                _quiverContact=QuiverContact.FallbackDraw;
                _quiverContactWeight=ContactWeight(progress,0f,BowPresentation.ArrowTakenAt,BowPresentation.ArrowTakenAt,BowPresentation.ArrowNockedAt);
                if(progress>=BowPresentation.ArrowTakenAt) _quiverArrow=bow.transform.Find("NockedArrow");
                _releasePoint=_body.InverseTransformPoint(target);
                HoldPoint(_rightShoulder,_rightElbow,_right,target,progress<BowPresentation.ArrowTakenAt ? RightElbowHint : DrawArmHint,1f);
                return;
            }
            bow.ShowArrow(draw);
            // The string hand lets go with the shot: it stays where the string was released while the bow is still up.
            Vector3 nock=bow.transform.TransformPoint(bow.Nock);
            if(draw) _releasePoint=_body.InverseTransformPoint(nock);
            HoldPoint(_rightShoulder,_rightElbow,_right,draw ? nock : _body.TransformPoint(_releasePoint),DrawArmHint,raised);
        }

        // The hand (not the wrist) on a point: the wrist stays a palm behind it, the bones keep their lengths.
        private void HoldPoint(Transform shoulder,Transform elbow,Transform wrist,Vector3 point,Vector3 hint,float weight)
        {
            if(shoulder==null || elbow==null || wrist==null || weight<=0f) return;
            Remember(shoulder); Remember(elbow); Remember(wrist);
            Vector3 toward=point-shoulder.position;
            Vector3 target=point-toward.normalized*PalmBehind;
            if(weight<1f) target=Vector3.Lerp(wrist.position,target,weight);
            ReachArm(shoulder,elbow,wrist,target,HintFrame*hint);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void UpdateBotSwing(bool visible)
        {
            bool posing = visible && _bot && _pattern != null && (_recoil || (_swing && _elapsed < _timing.Total));
            // The local body also uses the bot pose path. Only opponents need a ground warning.
            bool warning = posing && !_rig.IsLocallyControlled && _swing && _elapsed < _timing.Windup;
            if (warning && _tellPattern != _pattern)
            {
                if (_attackTell != null)
                {
                    _attackTell.gameObject.SetActive(false);
                    Destroy(_attackTell.gameObject);
                }
                _pattern.YawRange(out float minYaw, out float maxYaw);
                _attackTell = AttackTelegraphVisual.Create(transform, minYaw, maxYaw, new Color(1f, .32f, .18f));
                _tellPattern = _pattern;
                _tellPitch = float.PositiveInfinity;
            }
            if (warning && _attackTell != null)
            {
                float pitch = -BodyAimOffset.PitchOf(_frame.Rotation);
                if (Mathf.Abs(_tellPitch - pitch) > .5f)
                {
                    _tellPitch = pitch;
                    _attackTell.ProjectSweep(PreviewScene.BladeSamples(_pattern, _main, pitch, 64));
                }
            }
            if (_attackTell != null)
                _attackTell.SetState(warning, warning ? _elapsed / _timing.Windup : 0f, _frame.Rotation * Vector3.forward,
                    warning ? _pattern.EffectiveReach(_main) : 0f, false);

            if (posing) TwistSpine();
        }
#endif

        // The torso follows the strike: a part of the blade's turn and pitch away from its rest pose.
        private void TwistSpine()
        {
            bool posing = _bot && _pattern != null && (_recoil || (_swing && _elapsed < _timing.Total));
            if (!posing || _spine == null) return;
            // A body that holds its weapon in the fist turns its chest with the shown hand instead (TurnGirdle, from PoseMelee).
            if (HasHandFrame && _main != null && !_main.IsRanged) return;
            SwingPose rest = _pattern.RestPose;
            SwingPose swing = _recoil
                ? SwingPose.Lerp(_pattern.ActivePose(_stopFraction), rest, _recoilProgress)
                : _pattern.Evaluate(_elapsed, _timing);
            float yaw = Mathf.Clamp((swing.Yaw - rest.Yaw) * .3f, -35f, 35f);
            float pitch = Mathf.Clamp((swing.Pitch - rest.Pitch) * .25f, -25f, 25f);
            Remember(_spine);
            Quaternion facing = _body.rotation;
            _spine.rotation = facing * Quaternion.Euler(pitch, yaw, 0f) * Quaternion.Inverse(facing) * _spine.rotation;
        }
        // The bare hand uses the same resolved swing clock and aim-space keys as the authority.
        private void PosePunch()
        {
            if (_rightShoulder == null || _rightElbow == null || _right == null) return;
            float weight = _recoil ? 1f - _recoilProgress : _elapsed < _timing.Windup
                ? Mathf.InverseLerp(0f, _timing.Windup, _elapsed)
                : 1f - Mathf.InverseLerp(_timing.ActiveEnd, _timing.Total, _elapsed);
            weight = Mathf.SmoothStep(0f, 1f, weight);
            if (weight <= 0f) return;

            SwingPose sample = _recoil
                ? SwingPose.Lerp(_pattern.ActivePose(_stopFraction), _pattern.RestPose, _recoilProgress)
                : _pattern.Evaluate(_elapsed, _timing);
            Vector3 start = _pattern.ActivePose(0f).Base, end = _pattern.ActivePose(1f).Base;
            Vector3 path = end - start;
            float extension = Mathf.Clamp01(Vector3.Dot(sample.Base - start, path) / Mathf.Max(.0001f, path.sqrMagnitude));
            TurnChest(Mathf.Lerp(5f, -12f, extension) * weight);

            Quaternion aim = _frame.Rotation;
            Vector3 eye = _frame.Eye;
            // Fit the end of the game sweep to this body's arm, keeping the whole active stroke.
            Vector3 endWorld = eye + aim * end;
            float arm = Vector3.Distance(_rightShoulder.position, _rightElbow.position) + Vector3.Distance(_rightElbow.position, _right.position);
            Vector3 endOnArm = _rightShoulder.position + Vector3.ClampMagnitude(endWorld - _rightShoulder.position, .96f * arm);
            Vector3 wrist = eye + aim * sample.Base + (endOnArm - endWorld) * extension;
            Vector3 elbow = eye + aim * Vector3.Lerp(new Vector3(.35f,-.53f,-.02f), new Vector3(.25f,-.32f,.22f), extension);
            KeyArm(0, wrist, elbow, (wrist - elbow).normalized, aim * Vector3.up, weight);
            if (_middle != null)
            {
                // Continue the solved forearm through the knuckles even when the elbow hint
                // is off the anatomical hinge. Turning the wrist leaves its timed path intact.
                Quaternion straight = Quaternion.FromToRotation(_middle.position - _right.position, _right.position - _rightElbow.position);
                Remember(_right);
                _right.rotation = Quaternion.Slerp(Quaternion.identity, straight, weight) * _right.rotation;
            }
            _fingerLimits?.CloseEmptyFist(true, weight, Remember);
            if (_off == null)
            {
                Vector3 left = eye + aim * new Vector3(-.18f,-.24f,.20f);
                Vector3 tucked = eye + aim * new Vector3(-.32f,-.52f,-.02f);
                KeyArm(1, left, tucked, (left - tucked).normalized, aim * Vector3.left, weight);
                _fingerLimits?.CloseEmptyFist(false, weight, Remember);
            }
        }

        // ---- A melee weapon held by a humanoid body -------------------------------------------------------------------------
        // The weapon is always drawn in the hand (the hand's own frame: blade out of the thumb side of the fist). A strike, its
        // recoil and a guard only tell the right arm where to carry it and which way the blade points; the arm blends into and
        // out of that over a few frames, so nothing snaps between the carried pose and a strike.
        private Transform _index,_little,_middle;
        private float _holdWeight;
        private Vector3 _holdGrip,_holdBlade;   // body space, kept while the arm blends back out
        private float _holdReach=.8f,_holdScale=1f;
        private bool HasHandFrame => _index!=null && _right!=null && _rightElbow!=null && _rightShoulder!=null;
        private static readonly Vector3 RightElbowHint=new Vector3(.6f,-1f,-.35f), LeftElbowHint=new Vector3(-.6f,-1f,-.35f);
        /// <summary>Speed (1/s) at which the arm takes up and gives up a strike or guard pose.</summary>
        public const float HoldBlendIn=14f, HoldBlendOut=7f;
        /// <summary>Seconds over which the held arm goes from one source of its pose to the next (guard, strike, recoil, reaction).</summary>
        public const float SwitchSeconds=.09f;
        private int _poseSource; private ISwingPose _posePattern; private float _switch=1f, _switchReach, _switchScale;
        private Vector3 _switchGrip, _switchBlade;

        private readonly Transform[] _fingers=new Transform[12];   // right index, middle, ring, little: proximal, intermediate, distal
        private static readonly float[] FistCurl={ 65f, 150f, 215f };
        // Palm side of a right hand: fingers x knuckle line (index minus little), whatever the rig's bone axes are.
        private Vector3 PalmNormal => Vector3.Cross(_middle.position-_right.position,KnuckleAxis).normalized;
        private Vector3 PalmCentre => Vector3.Lerp(_right.position,_middle.position,.8f)+PalmNormal*.025f;

        // Closes the right hand's fingers around the handle: every segment is turned from the hand's finger direction towards the palm.
        private void CloseFist() => CloseFist(_fingers,Vector3.ProjectOnPlane(_middle.position-_right.position,KnuckleAxis).normalized,PalmNormal);

        private void CloseFist(Transform[] fingers,Vector3 along,Vector3 palm)
        {
            for(int finger=0;finger<4;finger++)
            {
                for(int joint=0;joint<3;joint++)
                {
                    Transform bone=fingers[finger*3+joint];
                    if(bone==null) break;
                    Transform next=joint<2 ? fingers[finger*3+joint+1] : (bone.childCount>0 ? bone.GetChild(0) : null);
                    Remember(bone);
                    float angle=FistCurl[joint]*Mathf.Deg2Rad;
                    Vector3 wanted=along*Mathf.Cos(angle)+palm*Mathf.Sin(angle);
                    Vector3 current=next!=null ? next.position-bone.position : Vector3.zero;
                    if(current.sqrMagnitude<1e-10f)
                    {
                        // No tip bone: carry the previous segment's turn on.
                        if(joint>0 && bone.parent!=null) bone.localRotation=Quaternion.identity;
                        continue;
                    }
                    bone.rotation=Quaternion.FromToRotation(current,wanted)*bone.rotation;
                }
            }
        }
        private Vector3 KnuckleAxis => (_index.position-_little.position).normalized;

        /// <summary>How far the arm is extended (fraction of its length) through a strike: drawn back in the wind-up, thrown out in the strike, eased back after it.</summary>
        public static readonly Vector3 GuardGrip=new Vector3(.17f,-.36f,.38f), GuardBlade=new Vector3(-.50f,.80f,.30f);
        public static readonly Vector3 TwoHandedGuardGrip=new Vector3(.08f,-.42f,.36f), TwoHandedGuardBlade=new Vector3(-.36f,.90f,.24f);

        public static float StrikeReach(float elapsed,SwingTiming timing)
        {
            float windup=Mathf.Max(.01f,timing.Windup), end=timing.ActiveEnd;
            if(elapsed<timing.Windup) return Mathf.Lerp(.72f,.58f,Mathf.SmoothStep(0f,1f,elapsed/windup));
            if(elapsed<end) return Mathf.Lerp(.58f,.95f,Mathf.SmoothStep(0f,1f,(elapsed-timing.Windup)/Mathf.Max(.01f,timing.Active*.6f)));
            return Mathf.Lerp(.95f,.72f,Mathf.SmoothStep(0f,1f,(elapsed-end)/Mathf.Max(.01f,timing.Total-end)));
        }

        // A high diagonal blow followed by a wider return across the body. The shaft starts
        // accelerating before contact and follows through past it, even on a short active window.
        private void PoseTorch(Transform torch)
        {
            float cut = 0f, weight = 0f;
            bool backhand = _pattern != null && _pattern.kind == SwingKind.HorizontalRightToLeft;
            if (_pattern != null && (_recoil || _swing))
            {
                float lead = .4f * _timing.Active;
                float start = _timing.Windup - lead, finish = _timing.ActiveEnd + lead;
                float time = _recoil ? _timing.Windup + _stopFraction * _timing.Active : _elapsed;
                cut = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, finish, time));
                float blend = _recoil ? 1f - _recoilProgress : time < start
                    ? Mathf.InverseLerp(0f, start, time)
                    : 1f - Mathf.InverseLerp(finish, _timing.Total, time);
                weight = Mathf.SmoothStep(0f, 1f, blend);
            }

            // Both cuts share a carry. A wall stop leaves the path at the contact sample.
            float Angle(float carry, float high, float low, float right, float left) =>
                Mathf.Lerp(carry, backhand ? Mathf.Lerp(right, left, cut) : Mathf.Lerp(high, low, cut), weight);
            Quaternion aim = _frame.Rotation;
            Vector3 grip = _frame.Eye + aim * new Vector3(Angle(.28f, -.06f, .34f, .46f, -.16f),
                Angle(-.31f, .12f, -.55f, -.05f, -.42f), .52f);
            if (!HasHandFrame)
            {
                torch.SetPositionAndRotation(ReachAndHold(grip), aim * Quaternion.Euler(
                    Angle(38f, -5f, 113f, 48f, 102f), Angle(0f, -28f, 22f, 70f, -74f), 0f));
                return;
            }

            TurnGirdle(grip, weight);
            Vector3 upper = aim * Quaternion.Euler(Angle(32f, -12f, 25f, 9f, 22f),
                Angle(32f, 18f, 38f, 62f, -17f), 0f) * Vector3.forward;
            Vector3 lower = aim * Quaternion.Euler(Angle(-16f, -60f, 52f, -32f, 25f),
                Angle(-9f, -38f, -6f, 0f, -49f), 0f) * Vector3.forward;
            Vector3 elbow = _rightShoulder.position + upper * Vector3.Distance(_rightShoulder.position, _rightElbow.position);
            Vector3 wrist = elbow + lower * Vector3.Distance(_rightElbow.position, _right.position);
            Quaternion hand = aim * Quaternion.Euler(Angle(6f, -49f, 73f, -8f, 48f),
                Angle(4f, -30f, 14f, 16f, -40f), Angle(0f, 25f, -17f, -49f, 45f));
            KeyArm(0, wrist, elbow, hand * Vector3.forward, hand * Vector3.right, 1f, 1f);
            _cant = GripCant;
            PlaceInFist(torch, 1f);
        }

        // A short sword uses the animated stance and a procedural wrist. The idle
        // right knee points too far out even before a strike. Swivel the knee about
        // the hip-to-ankle line, keeping both the foot's position and its facing.
        // Measure the blended pose: guarding and releasing a block can both exceed
        // the avatar's radial limit even though the procedural hand alone is valid.
        private void SettleShortSword()
        {
            if (_anatomy == null) return;
            HumanJointRanges.Measure(_anatomy, _readings);
            float roll = _readings[HumanJointRanges.Slot(HumanJointRanges.Motion.HipRoll, 0)];
            if (!float.IsNaN(roll))
            {
                var range = HumanJointRanges.For(HumanJointRanges.Motion.HipRoll);
                float kept = EaseIntoRange(roll, range.Min + RangeMargin, range.Max - RangeMargin);
                if (Mathf.Abs(kept - roll) > .01f)
                {
                    Transform thigh = _anatomy.UpperLeg[0], foot = _anatomy.Foot[0];
                    Remember(thigh); Remember(foot);
                    Quaternion facing = foot.rotation;
                    thigh.rotation = Quaternion.AngleAxis(kept - roll, foot.position - thigh.position) * thigh.rotation;
                    foot.rotation = facing;
                }
            }

            // Carry the entire arm out of the chest before seating the prop.
            // A rigid shoulder turn preserves elbow flexion and forearm twist.
            float across = _readings[HumanJointRanges.Slot(HumanJointRanges.Motion.ArmAcross, 0)];
            float maxAcross = HumanJointRanges.For(HumanJointRanges.Motion.ArmAcross).Max - RangeMargin;
            // Keep the correction local to the end of the wind-up. The hand
            // has room to follow the blade again as it enters the active arc.
            float outward = across - EaseUnder(across, maxAcross, 4f);
            if (outward > .01f)
            {
                Remember(_rightShoulder);
                Vector3 axis = Vector3.Cross(_rightElbow.position - _rightShoulder.position,
                    _anatomy.ChestFrame * Vector3.right);
                _rightShoulder.rotation = Quaternion.AngleAxis(outward, axis) * _rightShoulder.rotation;
            }
            float side = _readings[HumanJointRanges.Slot(HumanJointRanges.Motion.WristSide, 0)];
            float relax = EaseIntoRange(side, -WristUlnar + RangeMargin, WristRadial - RangeMargin) - side;
            if (Mathf.Abs(relax) > .01f)
            {
                Remember(_right);
                Vector3 palm = Vector3.Cross(_middle.position - _right.position, KnuckleAxis);
                _right.rotation = Quaternion.AngleAxis(relax, palm) * _right.rotation;
            }
        }

        // The first short cut folds back beside the temple. Take the whole arm
        // out to the sword side during the wind-up, preserving the wrist and
        // elbow angles. Ease entirely back onto the cut before first contact.
        private void OpenShortSwordWindup()
        {
            if (!_swing || _recoil || _patternId != "short_cut_1" || _timing.Windup <= 0f ||
                _anatomy == null || !_eyeKnown || !_head) return;
            float time = _elapsed / _timing.Windup;
            float weight = Ease(.055f, .255f, time) * Ease(1f, .83f, time);
            if (weight <= 0f) return;
            Vector3 eye = _head.position + _head.rotation * _eyeInHead;
            Vector3 right = _frame.Rotation * Vector3.right;
            Vector3 shoulder = _rightShoulder.position;
            Vector3 arm = _rightElbow.position - shoulder, fore = _right.position - _rightElbow.position;
            Vector3 cuff = arm + .6f * fore;
            float reach = cuff.magnitude;
            if (reach < .01f) return;
            float offset = Vector3.Dot(right, eye - shoulder) + .155f;
            float held = Vector3.Dot(right, cuff);
            if (held >= offset) return;
            float angle = Mathf.Asin(Mathf.Clamp(offset / reach, -1f, 1f)) -
                Mathf.Asin(Mathf.Clamp(held / reach, -1f, 1f));
            Vector3 axis = Vector3.Cross(cuff, right);
            float degrees = Mathf.Min(angle * Mathf.Rad2Deg, 48f) * weight;
            Quaternion chest = Quaternion.Inverse(_anatomy.ChestFrame);
            bool InRange(float turn)
            {
                Quaternion local = chest * Quaternion.AngleAxis(turn, axis);
                Vector3 upper = local * arm.normalized;
                float roll = HumanJointRanges.ArmRoll(upper, local * fore.normalized);
                return upper.x >= -.70f && upper.z >= -.85f &&
                    (float.IsNaN(roll) || (roll >= -ShoulderOutward + RangeMargin && roll <= ShoulderInwardMost - RangeMargin));
            }
            if (!InRange(degrees))
            {
                float lower = 0f, higher = degrees;
                for (int i = 0; i < 6; i++)
                {
                    float mid = (lower + higher) * .5f;
                    if (InRange(mid)) lower = mid;
                    else higher = mid;
                }
                degrees = lower;
            }
            Remember(_rightShoulder);
            _rightShoulder.rotation = Quaternion.AngleAxis(degrees, axis) * _rightShoulder.rotation;
        }

        private void PoseMelee(Transform t)
        {
            PosedFromTable=PoseFromTable(t);
            if(PosedFromTable) return;
            LeanWithGaze();
            bool carried=false, thrusting=false; Vector3 grip=default, blade=default; float reach=.8f, scale=1f, carriedWeight=1f;
            int source=0;   // what the shown pose comes from: 1 recoil, 2 strike, 3 guard, 4 a reaction from the guard stance
            if(_recoil && _pattern!=null)
            {
                WeaponVisualRig.SampleRecoil(_pattern,_stopFraction,_recoilProgress,_guard,out var position,out var rotation,_main.twoHanded);
                grip=_frame.Eye+_frame.Rotation*position; blade=_frame.Rotation*rotation*Vector3.forward;
                reach=Mathf.Lerp(.9f,.7f,_recoilProgress); scale=_pattern.BladeLength(_main)/_modelLength; carried=true; source=1;
            }
            else if(_swing && _elapsed<_timing.Total && _pattern!=null)
            {
                scale=_pattern.BladeLength(_main)/_modelLength; carried=true; source=2;
                if(SwingMotion.TrySample(_pattern,_timing,_elapsed,SwingMotion.For(true,_main.twoHanded),out var shownHand,out var shownBlade,out var shownTravel,out float shown))
                {
                    thrusting=shownTravel.sqrMagnitude<.01f;
                    // A cut is shown the way the player's own arms show it: drawn back, swept across with the blade trailing, followed through.
                    grip=_frame.Eye+_frame.Rotation*shownHand; blade=_frame.Rotation*shownBlade; reach=.97f; carriedWeight=shown;
                }
                else
                {
                    var pose=_pattern.Evaluate(_elapsed,_timing);
                    _frame.BladeSegment(pose,_pattern.BladeLength(_main),out grip,out _);
                    blade=_frame.Rotation*pose.LocalRotation*Vector3.forward;
                    reach=StrikeReach(_elapsed,_timing);
                }
            }
            else if(_guard && !HoldsShield)   // behind a shield the weapon arm keeps its carried stance: the shield is the guard
            {
                // Shown guard: the hands in front of the chest, the blade up and across the body. The block volume is the
                // authority's own (laid out for the defender's view, above an arm's natural reach); a body keeps a human stance.
                grip=_frame.Eye+_frame.Rotation*(_main.twoHanded ? TwoHandedGuardGrip : GuardGrip);
                blade=_frame.Rotation*(_main.twoHanded ? TwoHandedGuardBlade : GuardBlade).normalized; reach=.92f;
                scale=GuardBladePose.BladeSizeFor(_main.twoHanded).z/_modelLength; carried=true; source=3;
            }
            // A combat reaction knocks the shown weapon hand out of its pose (a parried weapon bounces back, a held hit pushes the
            // guard). With no swing or guard to start from, the reaction starts from the guard stance.
            CombatReactionPose.Offset react=CombatReactionPose.Sample(_reaction,HoldsShield);
            if(react.Weight>0f && (react.Right.sqrMagnitude>0f || Quaternion.Angle(Quaternion.identity,react.RightTurn)>.1f))
            {
                if(!carried)
                {
                    grip=_frame.Eye+_frame.Rotation*(_main.twoHanded ? TwoHandedGuardGrip : GuardGrip);
                    blade=_frame.Rotation*(_main.twoHanded ? TwoHandedGuardBlade : GuardBlade).normalized; reach=.92f;
                    scale=GuardBladePose.BladeSizeFor(_main.twoHanded).z/_modelLength; carried=true; carriedWeight=react.Weight; source=4;
                }
                grip+=_frame.Rotation*(react.Right*BodyReactionScale);
                blade=_frame.Rotation*(react.RightTurn*(Quaternion.Inverse(_frame.Rotation)*blade));
            }
            if(carried)
            {
                Vector3 heldGrip=_body.InverseTransformPoint(grip), heldBlade=_body.InverseTransformDirection(blade);
                // A new source of the pose (the guard to a riposte, one strike of a combo to the next, a strike to its recoil) is
                // taken up from where the hand is over SwitchSeconds instead of at once (owner, 6 Dec 2026: no jerk in any attack;
                // the great sword's hand jumped 58 degrees in 1/60 s from the guard into the riposte's first pose).
                if(_holdWeight>0f && (source!=_poseSource || _pattern!=_posePattern))
                {
                    _switchGrip=_holdGrip; _switchBlade=_holdBlade; _switchReach=_holdReach; _switchScale=_holdScale; _switch=0f;
                }
                _poseSource=source; _posePattern=_pattern;
                if(_switch<1f)
                {
                    _switch=float.IsInfinity(_poseDt) ? 1f : Mathf.MoveTowards(_switch,1f,_poseDt/SwitchSeconds);
                    float w=Mathf.SmoothStep(0f,1f,_switch);
                    heldGrip=Vector3.Lerp(_switchGrip,heldGrip,w); heldBlade=Vector3.Slerp(_switchBlade,heldBlade,w);
                    reach=Mathf.Lerp(_switchReach,reach,w); scale=Mathf.Lerp(_switchScale,scale,w);
                }
                _holdGrip=heldGrip; _holdBlade=heldBlade; _holdReach=reach; _holdScale=scale;
            }
            else _poseSource=0;
            float holdTarget=carried ? carriedWeight : 0f;
            _holdWeight=Mathf.MoveTowards(_holdWeight,holdTarget,_poseDt*(holdTarget>=_holdWeight ? HoldBlendIn : HoldBlendOut));
            if(_holdWeight<=0f) _swivelSet=_twistSet=_secondSet=false;
            // A thrust is made with the handle laid along the palm (the blade continues the forearm); a cut with it across the palm.
            if(carried) _cantWanted=thrusting ? ThrustCant : GripCant;
            EaseCant(_cantWanted,_holdWeight);

            if(_holdWeight>0f)
            {
                // The chest and the weapon shoulder go with the hand before the arm is solved from that shoulder.
                TurnGirdle(_body.TransformPoint(_holdGrip),Mathf.SmoothStep(0f,1f,_holdWeight));
                Remember(_rightShoulder); Remember(_rightElbow); Remember(_right);
                Quaternion shoulder=_rightShoulder.localRotation, elbow=_rightElbow.localRotation, hand=_right.localRotation;
                CarryTo(_body.TransformPoint(_holdGrip),_body.TransformDirection(_holdBlade).normalized,_holdReach);
                if(_holdWeight<1f)
                {
                    float w=Mathf.SmoothStep(0f,1f,_holdWeight);
                    _rightShoulder.localRotation=Quaternion.Slerp(shoulder,_rightShoulder.localRotation,w);
                    _rightElbow.localRotation=Quaternion.Slerp(elbow,_rightElbow.localRotation,w);
                    _right.localRotation=Quaternion.Slerp(hand,_right.localRotation,w);
                }
            }

            if (_mainId == "ashen_short_sword")
            {
                SettleShortSword();
                OpenShortSwordWindup();
            }
            Vector3 along=PlaceInFist(t,Mathf.Lerp(1f,_holdScale,_holdWeight));

            if(_main.twoHanded && _left!=null && _leftElbow!=null && _leftShoulder!=null)
            {
                Vector3 second=PalmCentre-along*SecondHandBelow;
                if(_leftClavicle!=null) { Remember(_leftClavicle); SwingMotion.SwingClavicle(_leftClavicle,_leftShoulder,second,1f,ChestNow); }
                Remember(_leftShoulder); Remember(_leftElbow); Remember(_left);
                GripSecondHand(second,along);
            }
        }

        // Closes the fist and puts the weapon in it at the given scale; returns the blade's direction.
        private Vector3 PlaceInFist(Transform t,float scale)
        {
            CloseFist();
            Vector3 knuckles=KnuckleAxis;
            Vector3 fingers=Vector3.ProjectOnPlane(_middle.position-_right.position,knuckles).normalized;
            t.localScale=Vector3.one*scale;
            // Blade out of the thumb side of the fist, leaning towards the fingers by the grip's cant, its edge towards the knuckles.
            Vector3 along=BladeInHand(knuckles,fingers);
            t.SetPositionAndRotation(PalmCentre,Quaternion.LookRotation(along,Vector3.Cross(along,fingers))*Quaternion.Euler(90,0,0));
            return along;
        }

        // ---- A one-handed sword from the table of measured key poses (BodySwordMotion) --------------------------------------
        // The sword hand goes to the key's grip, the elbow towards the key's elbow, the blade as near the key's blade as the
        // wrist, the forearm and the upper arm allow (their ranges are HumanJointRanges'); the free hand to its key with its elbow
        // kept inside the upper arm's turn; the pelvis turns over the feet, the chest and the head by the key's turns, each inside
        // its range (a turn the spine cannot take is taken by the pelvis, one the hips cannot take by the feet). The arm blends in
        // from the animated pose when the table takes over (as a strike does in the other path).

        /// <summary>The neck turns the head at most this far (degrees) from the chest.</summary>
        public static readonly float NeckTurnLimit=HumanJointRanges.For(HumanJointRanges.Motion.NeckTurn).Max;
        /// <summary>Degrees kept inside a joint's range when a pose is brought back into it.</summary>
        public const float RangeMargin=2f;
        /// <summary>How far back (degrees) a weapon key may bend the trunk from the pelvis: the earlier limit, which the keys
        /// were tuned and checked under. The wider range (45) is the gaze lean's (owner, 7 Dec 2026).</summary>
        public const float KeyTrunkBack=-30f;
        /// <summary>Of the back lean past <see cref="KeyTrunkBack"/> that the view asks of the trunk, the share the neck takes
        /// instead (owner, 7 Dec 2026: halfway between keeping the 30 and leaning as far as the reference).</summary>
        public const float TrunkBackGivenUp=.5f;

        /// <summary>Room (metres) kept off the head as worn by the weapon's outline (its own outermost vertices), by the fist
        /// round the grip (the handle's line <see cref="FistReach"/> either way of the grip), and by the blade's line (about half a
        /// blade's width).</summary>
        public const float OutlineHeadRoom=.005f, FistHeadRoom=.035f, FistReach=.05f, BladeHeadRoom=.02f;
        /// <summary>Most vertices a weapon's outline keeps; past it, of the vertices in each slab this long (metres) along the
        /// weapon, the outermost along each of the head's directions stand for it.</summary>
        public const int OutlineMost=512; public const float OutlineSlab=.05f;

        /// <summary>How far (metres) the last pose moved the sword hand to keep the weapon off the head (0 when it was clear).</summary>
        public float HeadPush { get; private set; }

        private HeadVolume _headVolume;
        // The main weapon's outline in its own frame and its farthest point from the grip.
        private Vector3[] _outline; private float _outlineReach;

        // The weapon's outline in its own frame: its vertices (OutlineMost at most; past it, of those in each OutlineSlab along
        // the blade, its up, the outermost along each of HeadVolume.Directions). Null when no mesh of it can be read.
        private static Vector3[] OutlineOf(GameObject target,out float reach)
        {
            reach=0f;
            Transform root=target.transform;
            var slabs=new Dictionary<int,List<Vector3>>();
            foreach(var filter in target.GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh=filter.sharedMesh;
                if(mesh==null || !mesh.isReadable || filter.GetComponent<MeshRenderer>()==null) continue;
                foreach(Vector3 v in mesh.vertices)
                {
                    Vector3 p=root.InverseTransformPoint(filter.transform.TransformPoint(v));
                    int slab=Mathf.FloorToInt(p.y/OutlineSlab);
                    if(!slabs.TryGetValue(slab,out var list)) slabs[slab]=list=new List<Vector3>();
                    list.Add(p);
                }
            }
            if(slabs.Count==0) return null;
            var kept=new HashSet<Vector3>();
            foreach(var list in slabs.Values) kept.UnionWith(list);
            if(kept.Count>OutlineMost)
            {
                kept.Clear();
                foreach(var list in slabs.Values)
                    foreach(Vector3 d in HeadVolume.Directions)
                    {
                        Vector3 best=list[0]; float most=float.MinValue;
                        foreach(Vector3 p in list) { float x=Vector3.Dot(d,p); if(x>most) { most=x; best=p; } }
                        kept.Add(best);
                    }
            }
            var points=new Vector3[kept.Count]; kept.CopyTo(points);
            foreach(Vector3 p in points) reach=Mathf.Max(reach,p.magnitude);
            return points;
        }

        /// <summary>
        /// The head as worn (helmet, hood, jaw) in the head bone's frame: the convex shell of the vertices that hang from the head,
        /// the jaw and the eyes, held as their farthest reach along 26 directions (the faces, edges and corners of a cube), the
        /// planes' corners eased by a smooth maximum. Measured once on the body's own meshes when it is bound (7 Dec 2026: the
        /// Warrior's helmet 18 x 25 x 27 cm, the Archer's hood 32 x 26 x 30 cm); a body whose meshes cannot be read has none,
        /// and its weapon is not kept off.
        /// </summary>
        public struct HeadVolume
        {
            /// <summary>The 26 directions, head bone frame.</summary>
            public static readonly Vector3[] Directions=BuildDirections();
            /// <summary>Metres the planes' corners are eased over.</summary>
            public const float Ease=.005f;
            /// <summary>The farthest vertex along each of <see cref="Directions"/>.</summary>
            public float[] Reach;
            public bool Valid => Reach!=null;

            private static Vector3[] BuildDirections()
            {
                var list=new List<Vector3>();
                for(int x=-1;x<=1;x++) for(int y=-1;y<=1;y++) for(int z=-1;z<=1;z++)
                    if(x!=0 || y!=0 || z!=0) list.Add(new Vector3(x,y,z).normalized);
                return list.ToArray();
            }

            /// <summary>Signed distance (metres) from a point in the head bone's frame to the shell (the farthest of its planes,
            /// smoothly); negative inside.</summary>
            public float Distance(Vector3 p)
            {
                float most=float.MinValue;
                for(int i=0;i<Directions.Length;i++) most=Mathf.Max(most,Vector3.Dot(Directions[i],p)-Reach[i]);
                float sum=0f;
                for(int i=0;i<Directions.Length;i++) sum+=Mathf.Exp((Vector3.Dot(Directions[i],p)-Reach[i]-most)/Ease);
                return most+Ease*Mathf.Log(sum);
            }

            // Distance is a smooth maximum, so it is at least the distance to any one
            // plane. If both endpoints clear the SAME plane, the entire segment clears
            // it. Keep a small margin for rounding and use the exact solver near contact.
            internal bool ClearsSegment(Vector3 a, Vector3 b, float room)
            {
                for (int i = 0; i < Directions.Length; i++)
                {
                    float limit = Reach[i] + room + 1e-5f;
                    Vector3 normal = Directions[i];
                    if (Vector3.Dot(normal, a) > limit && Vector3.Dot(normal, b) > limit)
                        return true;
                }
                return false;
            }

            /// <summary>The way out from a point (the distance's gradient), head bone frame.</summary>
            public Vector3 Outward(Vector3 p)
            {
                float most=float.MinValue;
                for(int i=0;i<Directions.Length;i++) most=Mathf.Max(most,Vector3.Dot(Directions[i],p)-Reach[i]);
                Vector3 way=Vector3.zero;
                for(int i=0;i<Directions.Length;i++) way+=Directions[i]*Mathf.Exp((Vector3.Dot(Directions[i],p)-Reach[i]-most)/Ease);
                return way.normalized;
            }

            /// <summary>The head volume of a body: its skinned meshes' vertices weighted most to the head, jaw or eyes, and the
            /// rigid meshes hung under the head, as the body stands.</summary>
            public static HeadVolume Measure(GameObject model,Animator animator)
            {
                var volume=new HeadVolume();
                Transform head=animator!=null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
                if(head==null || model==null) return volume;
                var bones=new HashSet<Transform>();
                foreach(HumanBodyBones b in new[]{HumanBodyBones.Head,HumanBodyBones.Jaw,HumanBodyBones.LeftEye,HumanBodyBones.RightEye})
                { Transform t=animator.GetBoneTransform(b); if(t!=null) bones.Add(t); }
                Quaternion back=Quaternion.Inverse(head.rotation);
                var points=new List<Vector3>();
                Mesh baked=null;
                foreach(var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    Mesh mesh=skin.sharedMesh;
                    if(mesh==null || !mesh.isReadable || !skin.enabled) continue;
                    Transform[] skinBones=skin.bones;
                    var isHead=new bool[skinBones.Length]; bool any=false;
                    for(int i=0;i<skinBones.Length;i++) any|=isHead[i]=skinBones[i]!=null && bones.Contains(skinBones[i]);
                    if(!any) continue;
                    BoneWeight[] weights=mesh.boneWeights;
                    if(baked==null) baked=new Mesh();
                    skin.BakeMesh(baked,true);
                    Vector3[] vertices=baked.vertices;
                    Matrix4x4 m=Matrix4x4.TRS(skin.transform.position,skin.transform.rotation,Vector3.one);
                    for(int i=0;i<vertices.Length && i<weights.Length;i++)
                    {
                        BoneWeight w=weights[i];
                        int bone=w.boneIndex0; float most=w.weight0;
                        if(w.weight1>most) { bone=w.boneIndex1; most=w.weight1; }
                        if(w.weight2>most) { bone=w.boneIndex2; most=w.weight2; }
                        if(w.weight3>most) bone=w.boneIndex3;
                        if(bone>=0 && bone<isHead.Length && isHead[bone]) points.Add(back*(m.MultiplyPoint3x4(vertices[i])-head.position));
                    }
                }
                if(baked!=null) Discard(baked);
                foreach(var filter in head.GetComponentsInChildren<MeshFilter>())
                {
                    var shown=filter.GetComponent<MeshRenderer>();
                    if(filter.sharedMesh==null || !filter.sharedMesh.isReadable || shown==null || !shown.enabled) continue;
                    foreach(Vector3 v in filter.sharedMesh.vertices) points.Add(back*(filter.transform.TransformPoint(v)-head.position));
                }
                if(points.Count<8) return volume;
                var reach=new float[Directions.Length];
                for(int i=0;i<reach.Length;i++)
                {
                    float far=float.MinValue;
                    foreach(Vector3 p in points) far=Mathf.Max(far,Vector3.Dot(Directions[i],p));
                    reach[i]=far;
                }
                volume.Reach=reach;
                return volume;
            }
        }

        /// <summary>
        /// How far (world) a weapon held with its fist's centre at <paramref name="centre"/> and turned <paramref name="weapon"/>
        /// must move, its turn kept, to pass the head as worn with room to spare: its outline <see cref="OutlineHeadRoom"/> off it,
        /// the fist <see cref="FistHeadRoom"/>, the blade's line <see cref="BladeHeadRoom"/>; zero when it does. A key pose
        /// measured on the reference's body can carry the weapon closer to its face than our heads (helmet, hood) leave room
        /// for: owner, 7 Dec 2026, the riposte's wind-up crossed the Warrior's helmet by 1.1-1.4 cm for 4-5 frames from 0.22 s,
        /// with the crossguard's end (8 cm across the blade). Checked on the hand as solved, not the key's: a hilt held as a disc
        /// round the key's blade pushed the second cut 8 cm where its crossguard pointed away and the wrist's limit kept the
        /// blade itself clear; the turn carried from the last frame lagged the riposte's wind-up by 2 cm.
        /// </summary>
        private Vector3 OffHead(Vector3 centre,Quaternion weapon,float length)
        {
            if(_head==null || !_headVolume.Valid) return Vector3.zero;
            Quaternion turn=_head.rotation, back=Quaternion.Inverse(turn), held=back*weapon;
            Vector3 along=held*Vector3.up, c=back*(centre-_head.position), start=c;
            for(int pass=0;pass<3;pass++)
            {
                float shortBy=0f;
                Vector3 near=c;
                bool across=true;
                // Only search the line and outline where they can actually push the weapon.
                Vector3 split=c+along*FistReach;
                if(!_headVolume.ClearsSegment(c-along*FistReach,split,FistHeadRoom))
                {
                    near=Least(c,along,-FistReach,FistReach);
                    shortBy=FistHeadRoom-_headVolume.Distance(near);
                }
                if(!_headVolume.ClearsSegment(split,c+along*length,BladeHeadRoom))
                {
                    Vector3 tip=Least(c,along,FistReach,length);
                    float s=BladeHeadRoom-_headVolume.Distance(tip);
                    if(s>shortBy) { shortBy=s; near=tip; }
                }
                // The distance changes no faster than the point moves: an outline all farther than its reach is clear.
                if(_outline!=null && _headVolume.Distance(c)-_outlineReach<OutlineHeadRoom)
                    foreach(Vector3 p in _outline)
                    {
                        Vector3 q=c+held*p;
                        if(_headVolume.ClearsSegment(q,q,OutlineHeadRoom)) continue;
                        float s=OutlineHeadRoom-_headVolume.Distance(q);
                        if(s>shortBy) { shortBy=s; near=q; across=false; }
                    }
                if(shortBy<=1e-4f) break;
                // Out from the nearest point; a line's across it (along it nothing changes).
                Vector3 outward=_headVolume.Outward(near);
                if(across) { Vector3 flat=Vector3.ProjectOnPlane(outward,along); if(flat.sqrMagnitude>1e-6f) outward=flat.normalized; }
                c+=outward*shortBy;
            }
            return turn*(c-start);
        }

        // The point of the weapon's line between `from` and `to` metres along it nearest the head shell.
        private Vector3 Least(Vector3 grip,Vector3 along,float from,float to)
        {
            for(int i=0;i<24;i++)
            {
                float a=from+(to-from)*.382f, b=from+(to-from)*.618f;
                if(_headVolume.Distance(grip+along*a)<_headVolume.Distance(grip+along*b)) to=b; else from=a;
            }
            return grip+along*((from+to)*.5f);
        }

        // The extra overhead has a weapon path but no full-body keys. Keep
        // the sword stance and lift the grip from that stance, instead of
        // fading the arm to the unarmed idle at both ends of the attack.
        private void PoseArmingOverhead(ref BodySwordMotion.Pose pose)
        {
            float at = _recoil ? _timing.Windup + _timing.Active * _stopFraction : _elapsed;
            if (!SwingMotion.TrySample(_pattern, _timing, at, SwingMotion.Body,
                out var grip, out var blade, out _, out float weight)) return;
            if (_recoil) weight *= Ease(1f, 0f, _recoilProgress);

            // The generic wind-up goes above the shoulder's reach. Raise the
            // collar beside the temple and let the elbow travel out with it.
            // Release onto the sampled cut at the original contact time.
            float high = Mathf.InverseLerp(0f, .52f, grip.y);
            grip += new Vector3(.165f, -.30f, .14f) * high;
            pose.Grip = Vector3.Lerp(pose.Grip, grip, weight);
            pose.Blade = Vector3.Slerp(pose.Blade, blade, weight).normalized;
            pose.RightShoulder.x += 26f * high * weight;
            pose.RightShoulderJoint.y += .068f * high * weight;
            pose.Elbow += new Vector3(.10f, .36f, -.06f) * (high * weight);
        }

        private bool PoseFromTable(Transform t)
        {
            bool stowing = _greatChange == GreatChange.Stowing;
            BodySwordMotion.Set tables=stowing ? _greatOutgoing : BodySwordMotion.SetFor(_main);
            if(tables==null) { _table.Hold=0f; _cantShiftSet=false; return false; }
            bool shield=!stowing && HoldsShield;
            bool great=stowing || _mainId == "two_handed_sword";
            bool overhead = _mainId == "arming_sword" && _patternId == "sword_overhead" && (_swing || _recoil) &&
                !_reaction.IsActive && !stowing;
            if (!BodySwordMotion.Step(_table, tables, _pattern, _swing && !overhead, _elapsed, _timing,
                _recoil && !overhead, _stopFraction, _recoilProgress, _guard && !shield && !overhead,
                _reaction, shield, _poseDt, out var pose))
            { _cantShiftSet=false; return false; }
            if (overhead) PoseArmingOverhead(ref pose);
            if (great && (_greatChange != GreatChange.None || _table.State == "ready"))
                GreatReady(ref pose);
            _table.Hold=_holdWeight=Mathf.MoveTowards(_table.Hold,1f,_poseDt*HoldBlendIn);
            float w=Mathf.SmoothStep(0f,1f,_holdWeight);
            if(pose.Body.Valid && _anatomy!=null) PoseStance(pose.Body,w); else TurnBody(pose,w);
            // Every melee weapon carried at the ready sways with the step; an attack, a guard or a reaction holds the chest still.
            float carry = tables == BodySwordMotion.Rapier ? Mathf.SmoothStep(0f, 1f, _walkCarryWeight) : _walkCarryWeight;
            CarrySway(_table.State == "ready" && !overhead && !_guard && !_reaction.IsActive && _greatChange == GreatChange.None ? carry : 0f, false, pose.Grip);
            LeanWithGaze();
            // The keys' grips in the view frame, which the lean has carried with the chest.
            Quaternion aim=_frame.Rotation; Vector3 eye=_frame.Eye;
            // Behind a raised shield the right hand is still carrying, not guarding.
            if (_guard && shield) eye.y += _stairCarry;
            Vector3 grip=eye+aim*pose.Grip, blade=(aim*pose.Blade).normalized;
            // The collar bones as the key's shoulders rise and turn (a key without its shoulder joint swings them towards the hands).
            bool keyedShoulders=pose.RightShoulderJoint.sqrMagnitude>1e-8f;
            if(_rightClavicle!=null)
            {
                Remember(_rightClavicle);
                if(keyedShoulders) SwingMotion.TurnClavicle(_rightClavicle,_rightShoulder,pose.RightShoulder.x,pose.RightShoulder.y,w,ChestNow);
                else SwingMotion.SwingClavicle(_rightClavicle,_rightShoulder,grip,w,ChestNow);
            }
            if(keyedShoulders && !shield && _leftClavicle!=null) { Remember(_leftClavicle); SwingMotion.TurnClavicle(_leftClavicle,_leftShoulder,pose.LeftShoulder.x,pose.LeftShoulder.y,w,ChestNow); }
            if(great && _anatomy!=null && _anatomy.HasHand(0) && _anatomy.HasHand(1))
            {
                if (GreatFreeHand(t,grip,blade,pose)) return true;
                PoseGreatsword(t,grip,blade,eye+aim*pose.Elbow,eye+aim*pose.LeftElbow,w);
                BraceThrust(t);
                return true;
            }
            Remember(_rightShoulder); Remember(_rightElbow); Remember(_right);
            Quaternion shoulder=_rightShoulder.localRotation, elbow=_rightElbow.localRotation, hand=_right.localRotation;
            CarryTo(grip,blade,1f,eye+aim*pose.Elbow,aim*pose.RightFingers,aim*pose.RightPalm,keyedShoulders ? eye+aim*pose.RightShoulderJoint : (Vector3?)null,keepOffHead:true);
            // The handle's lean the solve shifted it to (see CantShiftFor); the other path's easing goes on from here.
            _cantWanted=_cant=GripCant+_cantShift; _cantEased=_cant; _cantGoal=_cant; _cantT=1f; _cantSpeed=_cantShiftSpeed;
            if(w<1f)
            {
                _rightShoulder.localRotation=Quaternion.Slerp(shoulder,_rightShoulder.localRotation,w);
                _rightElbow.localRotation=Quaternion.Slerp(elbow,_rightElbow.localRotation,w);
                _right.localRotation=Quaternion.Slerp(hand,_right.localRotation,w);
            }
            if(_anatomy!=null && _rightClavicle!=null)
            {
                if(_swing && _table.State=="arming_cut_1")
                    ClearCutSleeve(w,_table.StrikeClock.At(_elapsed),_timing);
                else if(_table.GuardCutWeight>0f)
                    ClearCutSleeve(w*_table.GuardCutWeight,_table.StrikeClock.At(_table.GuardCutAt),_table.TailTiming);
            }
            if(!shield && _left!=null && _leftElbow!=null && _leftShoulder!=null)
            {
                Remember(_leftShoulder); Remember(_leftElbow); Remember(_left);
                Quaternion ls=_leftShoulder.localRotation, le=_leftElbow.localRotation;
                ReachFreeArm(eye+aim*pose.LeftHand,eye+aim*pose.LeftElbow);
                // The riposte too: with the chest on our rest (BodySwordMotion.ReferenceChestRest) its free arm stood 61.7 degrees
                // behind the chest at 0.217 s (range 60; 15 Dec 2026).
                if((_table.State=="guard" || _table.State=="arming_riposte") && _main.weaponId=="arming_sword" && _off==null && _anatomy!=null)
                    LimitGuardFreeArm();
                if(w<1f)
                {
                    _leftShoulder.localRotation=Quaternion.Slerp(ls,_leftShoulder.localRotation,w);
                    _leftElbow.localRotation=Quaternion.Slerp(le,_leftElbow.localRotation,w);
                }
                if(_main.weaponId=="arming_sword" && _off==null) ClearFreeHandAtKnee(w);
            }
            PlaceInFist(t,1f);
            return true;
        }

        // The sword guard leaves the other hand free. When the torso turns under it,
        // carry the whole free arm forward about the shoulder, preserving its local roll.
        private void LimitGuardFreeArm()
        {
            Quaternion chest=_anatomy.ChestFrame;
            Vector3 upper=Quaternion.Inverse(chest)*(_leftElbow.position-_leftShoulder.position).normalized;
            float behind=Mathf.Asin(Mathf.Clamp(-upper.z,-1f,1f))*Mathf.Rad2Deg;
            float maximum=HumanJointRanges.For(HumanJointRanges.Motion.ArmBehind).Max;
            if(behind<=maximum-RangeMargin) return;
            Vector3 side=new Vector3(upper.x,upper.y,0f);
            if(side.sqrMagnitude<1e-8f) side=Vector3.down;
            float limited=EaseUnder(behind,maximum,RangeMargin)*Mathf.Deg2Rad;
            Vector3 wanted=side.normalized*Mathf.Cos(limited)-Vector3.forward*Mathf.Sin(limited);
            Quaternion rotate=Quaternion.FromToRotation(Vector3.down,wanted)
                             *Quaternion.Inverse(Quaternion.FromToRotation(Vector3.down,upper));
            _leftShoulder.rotation=chest*rotate*Quaternion.Inverse(chest)*_leftShoulder.rotation;
        }

        // The drawn-across sleeve meets the tabard at the end of cut one. Bring the
        // collar forward while the elbow passes the ribs, keeping the solved fist frame.
        private void ClearCutSleeve(float weight,float seconds,in SwingTiming timing)
        {
            float t=seconds-timing.ActiveEnd;
            if(t<=-.25f*timing.Active || t>=.4f*timing.Recovery) return;
            float enter=Mathf.InverseLerp(-.25f*timing.Active,0f,t);
            float leave=Mathf.InverseLerp(.4f*timing.Recovery,.075f*timing.Recovery,t);
            float fit=weight*Mathf.SmoothStep(0f,1f,enter)*Mathf.SmoothStep(0f,1f,leave);
            Vector3 shoulder=_rightShoulder.position, elbow=_rightElbow.position, fist=_right.position;
            Vector3 upper=elbow-shoulder, fore=fist-elbow, axis=(fist-shoulder).normalized;
            Vector3 plane=Vector3.Cross(upper,fore);
            if(plane.sqrMagnitude<1e-8f) return;
            Quaternion armFrame=Quaternion.Inverse(Quaternion.LookRotation(upper,plane))*_rightShoulder.rotation;
            Quaternion foreFrame=Quaternion.Inverse(Quaternion.LookRotation(fore,plane))*_rightElbow.rotation;
            Quaternion handFrame=_right.rotation;
            Quaternion collar=Quaternion.AngleAxis(-9f*fit,_anatomy.ChestFrame*Vector3.up);
            Vector3 start=_rightClavicle.position+collar*(shoulder-_rightClavicle.position);
            Vector3 reach=fist-start;
            float d=reach.magnitude, a=upper.magnitude, b=fore.magnitude;
            if(d<=Mathf.Abs(a-b)+.001f || d>=a+b-.001f) return;
            Vector3 direction=reach/d;
            // The elbow's plane turned 8 degrees (2 before): with the chest on our rest (BodySwordMotion.ReferenceChestRest) the
            // forearm went 0.9 cm into the trunk at 0.617 s; 13 degrees of collar instead of 9 left it there (15 Dec 2026).
            Vector3 pole=Quaternion.AngleAxis(8f*fit,direction)*Quaternion.FromToRotation(axis,direction)
                         *Vector3.ProjectOnPlane(upper,axis).normalized;
            float along=(a*a+d*d-b*b)/(2f*d);
            Vector3 joint=start+direction*along+pole*Mathf.Sqrt(Mathf.Max(0f,a*a-along*along));
            Vector3 hinge=Vector3.Cross(joint-start,fist-joint);
            _rightClavicle.rotation=collar*_rightClavicle.rotation;
            _rightShoulder.rotation=Quaternion.LookRotation(joint-start,hinge)*armFrame;
            _rightElbow.rotation=Quaternion.LookRotation(fist-joint,hinge)*foreFrame;
            _right.rotation=handFrame;
            KeepForearmTurn(ForearmTwist-RangeMargin);
        }

        /// <summary>
        /// Turning the elbow's plane about a held hand turns the forearm from thumb-up as much (HumanJointRanges, Forearm). Past
        /// <paramref name="limit"/> the hand turns with the forearm: the sleeve's plane turned 8 degrees took the forearm to -83.8
        /// at the end of cut one (range 80; 15 Dec 2026).
        /// </summary>
        private void KeepForearmTurn(float limit)
        {
            if(_index==null || _little==null) return;
            Vector3 fore=_right.position-_rightElbow.position;
            if(fore.sqrMagnitude<1e-8f) return;
            fore.Normalize();
            Vector3 thumbUp=Vector3.ProjectOnPlane(_rightShoulder.position-_rightElbow.position,fore);
            Vector3 knuckles=Vector3.ProjectOnPlane(_index.position-_little.position,fore);
            if(thumbUp.sqrMagnitude<1e-8f || knuckles.sqrMagnitude<1e-8f) return;
            float turn=Vector3.SignedAngle(thumbUp,knuckles,fore);
            float over=turn-Mathf.Clamp(turn,-limit,limit);
            if(over!=0f) _right.rotation=Quaternion.AngleAxis(-over,fore)*_right.rotation;
        }

        // The hanging fingers of the leading hand approach the padded knee when the torso folds over it.
        // Extend the free wrist around its knuckles, preserving the key's arm, grip and finger curl.
        private void ClearFreeHandAtKnee(float weight)
        {
            if(_leftMiddle==null || _leftLowerLeg==null) return;
            float down=Mathf.InverseLerp(65f,80f,-_gazePitch);
            if(down<=0f) return;
            float palm=Vector3.Distance(_left.position,_leftMiddle.position);
            float distance=Vector3.Distance(_left.position,_leftLowerLeg.position);
            float near=Mathf.InverseLerp(2.4f*palm,2.18f*palm,distance);
            float degrees=7f*weight*Mathf.SmoothStep(0f,1f,near)*Mathf.SmoothStep(0f,1f,down);
            if(degrees>0f)
                _left.rotation=Quaternion.AngleAxis(degrees,_leftLittle.position-_leftIndex.position)*_left.rotation;
        }

        /// <summary>
        /// Most share of a free elbow's bend across the chest (the bend's direction on the chest's sideways axis, towards the
        /// other side), and the share over which a key asking for more is eased into it. Searched in 5-degree steps from the
        /// key's (later bisected), the riposte's free elbow left the key by 22 degrees within a frame where the key crossed the
        /// limit, and came back over three (owner, 7 Dec 2026: no jerk anywhere).
        /// </summary>
        public const float FreeElbowAcross=.25f, FreeElbowEase=.4f;

        // The free (left) hand to `hand` with the elbow as near `elbowWanted` as the upper arm's turn allows and never in front
        // of the chest: the elbow's swing about the shoulder-hand line is searched outwards from the key's, eased off the chest.
        private void ReachFreeArm(Vector3 hand,Vector3 elbowWanted)
        {
            Vector3 shoulder=_leftShoulder.position;
            float upper=Vector3.Distance(shoulder,_leftElbow.position), lower=Vector3.Distance(_leftElbow.position,_left.position);
            Vector3 line=hand-shoulder; float distance=line.magnitude;
            if(distance<1e-4f || upper<1e-4f || lower<1e-4f) return;
            line/=distance;
            Vector3 start=Vector3.ProjectOnPlane(elbowWanted-shoulder,line);
            if(start.sqrMagnitude<1e-6f) start=Vector3.ProjectOnPlane(HintFrame*LeftElbowHint,line);
            start.Normalize();
            Quaternion chest=ChestNow;
            HumanJointRanges.Range roll=HumanJointRanges.For(HumanJointRanges.Motion.ArmRoll);
            float reach=ArmReach(distance,upper,lower);
            float along=(upper*upper+reach*reach-lower*lower)/(2f*reach), height=Mathf.Sqrt(Mathf.Max(0f,upper*upper-along*along));
            Vector3 chosen=start, across=chest*Vector3.left;
            // The elbow kept out of the chest: the bend's share across it (towards the other side) is eased into
            // FreeElbowAcross (tanh, see FreeElbowEase). The bend swung about the shoulder-hand line has that share
            // a cos(swing) + b sin(swing); the swing nearest the key's that gives the eased share is solved for.
            float from=0f, a=Vector3.Dot(start,across);
            if(a<-FreeElbowAcross+FreeElbowEase)
            {
                float b=Vector3.Dot(Quaternion.AngleAxis(90f,line)*start,across), r=Mathf.Sqrt(a*a+b*b);
                float want=-EaseUnder(-a,FreeElbowAcross,FreeElbowEase);
                float most=Mathf.Atan2(b,a)*Mathf.Rad2Deg, off=r>1e-5f ? Mathf.Acos(Mathf.Clamp(want/r,-1f,1f))*Mathf.Rad2Deg : 0f;
                from=Mathf.Abs(most-off)<=Mathf.Abs(most+off) ? most-off : most+off;
            }
            bool Fits(float swing,out Vector3 bend)
            {
                bend=Quaternion.AngleAxis(swing,line)*start;
                Vector3 elbowAt=shoulder+line*along+bend*height, wristAt=shoulder+line*reach;
                if(Vector3.Dot(bend,across)<-FreeElbowAcross-.01f) return false;   // in front of the chest
                float r=HumanJointRanges.ArmRoll(HumanJointRanges.InFrame(chest,1,elbowAt-shoulder).normalized,HumanJointRanges.InFrame(chest,1,wristAt-elbowAt).normalized);
                return float.IsNaN(r) || (r>=roll.Min+RangeMargin && r<=Mathf.Min(roll.Max,ShoulderInward)-RangeMargin);
            }
            for(int i=0;i<=36;i++)
            {
                float step=(i%2==0 ? 1f : -1f)*((i+1)/2)*5f, swing=from+step;   // 0, -5, +5, -10, +10 ... degrees from there
                if(!Fits(swing,out Vector3 bend)) continue;
                if(i>0)
                {
                    // The edge of what fits, between this swing and the one 5 degrees nearer the key's on its side (which did
                    // not fit): taken in 5-degree steps the elbow went out and back by a step as the key moved (owner, 7 Dec
                    // 2026: no jerk anywhere; the riposte's free elbow swung 7, -6, 4 degrees a frame where the reference's
                    // swings 9, 0).
                    float fits=swing, misses=swing-Mathf.Sign(step)*5f;
                    for(int k=0;k<8;k++)
                    {
                        float mid=.5f*(fits+misses);
                        if(Fits(mid,out Vector3 between)) { fits=mid; bend=between; } else misses=mid;
                    }
                }
                chosen=bend; break;
            }
            ReachArm(_leftShoulder,_leftElbow,_left,hand,chosen);
        }

        // The pelvis, the spine, the chest and the head turned (yaw) and leaned (pitch, relative to the ready stance) by the key.
        // The spine twists at most its range: a chest turned further brings the pelvis along.
        // ---- The lean towards the view (the reference's aim offset, BodyAimOffset) ----------------------------------------------
        // The pelvis and the spine turn about the view's side axis by their shares of the view pitch, parent first, so the upper
        // chest and the arms on it turn by the whole pitch and the hands reach their grips (in the view frame) as at a level view.
        // The pelvis turns over the feet: both legs reach back to where the feet stood. The head rides on the chest, as the
        // reference's does. Owner, 7 Dec 2026: the trunk leans back halfway between our earlier 30 and the reference's 57
        // (HumanJointRanges, trunk back 45); the neck takes the rest of the view.

        /// <summary>How fast the shown lean follows the replicated view (s): about one network tick, so its steps do not show.</summary>
        public const float GazeFollow=.08f;
        private float _gazePitch;
        private bool _gazeKnown,_gazeLeaned;
        /// <summary>The view pitch the body leans for now (degrees, + up; smoothed).</summary>
        public float GazePitch=>_gazePitch;

        // The main weapon is posed from a key table, whose stance sets the trunk: it leans after that stance (PoseHeld's dispatch).
        private bool PosesFromTable()
        {
            if(_mainObject==null || _main==null) return false;
            if(_anatomy!=null && BodyRangedMotion.Covers(_main)) return true;
            return !_main.CanBowGuard && !_main.CanCrossbowGuard && HasHandFrame && !_main.IsRanged && _main.weaponId!=HandheldTorchVisual.WeaponId;
        }

        // A direct hit bends the spine first, then the head follows while the
        // chest recovers. Keep both grips on the same carrier as the gaze layer.
        private const float HurtRecovery = .45f;
        private void LeanFromHit(Transform low, Transform chest)
        {
            float age = _sliceMotion.HurtAge;
            var away = _sliceMotion.HurtDirection;
            Vector3 axis = new Vector3(away.y, 0f, -away.x);
            if (axis.sqrMagnitude < .001f) axis = -_body.right;
            float kick = Ease(0f, .075f, age) * Ease(.25f, .075f, age);
            float follow = Ease(.045f, .17f, age) * Ease(HurtRecovery, .17f, age);
            // Preserve the silhouette of a committed attack or raised guard.
            float bend = (12f * kick - 3f * follow) * (_swing || _guard || _drawing ? .55f : 1f);
            float lower = low != null ? bend * .5f : 0f;
            Lean(low, lower, axis);
            Lean(chest, bend - lower, axis);
            if (_anatomy == null || !_anatomy.Head || !_anatomy.Chest) return;
            Transform head = _anatomy.Head;
            Quaternion turn = Quaternion.AngleAxis(7f * follow, axis) * head.rotation * Quaternion.Inverse(_anatomy.HeadRest);
            Remember(head);
            head.rotation = InsideRanges(_anatomy.ChestFrame, turn, HumanJointRanges.Motion.NeckTurn,
                HumanJointRanges.Motion.NeckBend, HumanJointRanges.Motion.NeckSide) * _anatomy.HeadRest;
        }

        private void LeanWithGaze()
        {
            if(_gazeLeaned) return;
            _gazeLeaned=true;
            SteadyWalkingPosture(_poseDt);
            float pitch=BodyAimOffset.PitchOf(_frame.Rotation);
            _gazePitch=_gazeKnown && !float.IsInfinity(_poseDt) ? Mathf.Lerp(_gazePitch,pitch,1f-Mathf.Exp(-Mathf.Max(0f,_poseDt)/GazeFollow)) : pitch;
            // The camera turns immediately. During a fast reversal the smoothed chest used to
            // leave the raised shield behind the eyes. Limit the lag of the entire arm chain,
            // keeping the wrist, strap and board together in both views.
            if (_guard && HoldsShield)
                _gazePitch = Mathf.Clamp(_gazePitch, pitch - 6f, pitch + 6f);
            _gazeKnown=true;
            // A pose that did not set the step's sway this frame (no weapon at the ready) lets it go.
            if(!_carrySwayPosed) _carrySway=Mathf.MoveTowards(_carrySway,0f,(float.IsInfinity(_poseDt) ? 1f : Mathf.Max(0f,_poseDt))*StanceRate);
            _carrySwayPosed=false;
            _swayed=false;
            bool leaning=Mathf.Abs(_gazePitch)>=.1f;
            bool swaying=_carrySway>1e-4f && (Mathf.Abs(_swayTurnStep)>1e-4f || Mathf.Abs(_swayRollStep)>1e-4f);
            // A raised guard is also a gameplay hit shape. Its frame stays put.
            Vector3 stair = _guard ? Vector3.zero : Vector3.up * _stairCarry;
            bool hurt = _sliceBody && _sliceMotion.HurtAge > 0f && _sliceMotion.HurtAge < HurtRecovery;
            if((!leaning && !swaying && !hurt && stair.y==0f) || _body==null) return;
            Transform chest=_anatomy!=null && _anatomy.Chest!=null ? _anatomy.Chest : _spine;
            if(chest==null) return;
            Quaternion chestBefore=ChestNow;
            Vector3 right=_frame.Rotation*Vector3.right; right.y=0f;
            right=right.sqrMagnitude>.01f ? right.normalized : _body.right;
            // The remote body shows no crouch yet: the standing shares.
            float pelvis=0f, lower=0f, mid=0f, upper=0f;
            if(leaning)
            {
                pelvis=BodyAimOffset.Turn(BodyAimOffset.Pelvis,_gazePitch,false); lower=BodyAimOffset.Turn(BodyAimOffset.LowerSpine,_gazePitch,false);
                mid=BodyAimOffset.Turn(BodyAimOffset.MidSpine,_gazePitch,false); upper=BodyAimOffset.Turn(BodyAimOffset.UpperSpine,_gazePitch,false);
            }
            Transform low=_lowerSpine!=null && _lowerSpine!=chest && _lowerSpine!=_hips ? _lowerSpine : null;
            // The reference's spine_03 carries the collar bones; ours is the bone they hang from when it lies above the chest.
            Transform high=_rightClavicle!=null ? _rightClavicle.parent : _neck!=null ? _neck.parent : null;
            if(high==null || high==chest || !high.IsChildOf(chest)) high=null;
            bool legs=_anatomy!=null && _hips!=null && _hips!=chest && _leftUpperLeg!=null && _leftLowerLeg!=null && _leftFoot!=null
                && _rightUpperLeg!=null && _rightLowerLeg!=null && _rightFoot!=null;
            // A share without its bone goes to the next bone up the chain.
            if(!legs) { lower+=pelvis; pelvis=0f; }
            if(low==null) { mid+=lower; lower=0f; }
            if(high==null) { mid+=upper; upper=0f; }
            // The weapon frame rides on the bone the arms hang from, as the reference's arms do: its turn and shift by the lean.
            Transform carrier=high!=null ? high : chest;
            Vector3 carrierAt=carrier.position; Quaternion carrierTurn=carrier.rotation;
            Vector3 heading=_frame.Rotation*Vector3.forward; heading.y=0f;
            Quaternion level=heading.sqrMagnitude>1e-4f ? Quaternion.LookRotation(heading.normalized,Vector3.up) : _body.rotation;
            // The step's sway turns the chest first and moves the weapon frame its own way (option C, 17 Dec 2026); the lean then
            // carries that frame on its carrier bone.
            Vector3 swayFrom=carrierAt, swayTo=carrierAt; Quaternion swayTurn=Quaternion.identity;
            if(swaying) SwayWithStep(chest,low,carrier,_frame.Eye+stair+level*_carrySwayHeld,out swayFrom,out swayTo,out swayTurn);
            Vector3 leanAt=carrier.position; Quaternion leanFrom=carrier.rotation;
            if(Mathf.Abs(pelvis)>1e-3f)
            {
                Vector3 ankleL=_leftFoot.position, ankleR=_rightFoot.position, kneeL=_leftLowerLeg.position, kneeR=_rightLowerLeg.position;
                Quaternion footL=_leftFoot.rotation, footR=_rightFoot.rotation;
                Lean(_hips,pelvis,right);
                StanceLeg(1,_leftUpperLeg,_leftLowerLeg,_leftFoot,ankleL,kneeL,footL);
                StanceLeg(0,_rightUpperLeg,_rightLowerLeg,_rightFoot,ankleR,kneeR,footR);
                // A pelvis tilted back over planted feet extends both hips, by more than the tilt (the hip joints lie off its
                // pivot): the anatomy audit, 7 Dec, had the reference's 33 degrees take a hip to -42, its range ends at -30. The
                // pelvis leans back as far as the hips allow; the lower spine takes the rest.
                float most=HumanJointRanges.For(HumanJointRanges.Motion.HipBend).Min+RangeMargin;
                for(int pass=0;pass<3 && pelvis<0f;pass++)
                {
                    HumanJointRanges.Measure(_anatomy,_readings);
                    float hips=Mathf.Min(_readings[HumanJointRanges.Slot(HumanJointRanges.Motion.HipBend,0)],_readings[HumanJointRanges.Slot(HumanJointRanges.Motion.HipBend,1)]);
                    if(float.IsNaN(hips) || hips>=most-.05f) break;
                    float back=Mathf.Min(most-hips,-pelvis);   // the part of the tilt the hips cannot take
                    Lean(_hips,back,right); pelvis+=back;
                    StanceLeg(1,_leftUpperLeg,_leftLowerLeg,_leftFoot,ankleL,kneeL,footL);
                    StanceLeg(0,_rightUpperLeg,_rightLowerLeg,_rightFoot,ankleR,kneeR,footR);
                    if(low!=null) lower-=back; else mid-=back;
                }
            }
            // The owner's halfway (7 Dec 2026) between (a) keeping the whole trunk, pelvis to the bone the arms hang from, inside
            // the earlier 30 degrees back (KeyTrunkBack) with the rest of the view in the neck, and (b) the reference's lean
            // (its trunk takes 57 of a 90 degree look up): the trunk gives up half of what (a) would take off, and never bends
            // past its range (HumanJointRanges, trunk back 45). The three bones give it up alike; the neck takes it, so the
            // face still looks along the view (the weapon, riding on the chest, points that much lower than the view).
            float neckBack=0f, trunk=lower+mid+upper;
            if(trunk<0f && _anatomy!=null)
            {
                HumanJointRanges.Measure(_anatomy,_readings);
                float bent=_readings[HumanJointRanges.Slot(HumanJointRanges.Motion.SpineBend,0)];
                float least=KeyTrunkBack+RangeMargin;
                float most=HumanJointRanges.For(HumanJointRanges.Motion.SpineBend).Min+RangeMargin;
                if(!float.IsNaN(bent) && bent+trunk<least)
                {
                    // degrees of back lean the trunk gives up
                    float cut=Mathf.Min(Mathf.Max(TrunkBackGivenUp*(least-(bent+trunk)),most-(bent+trunk)),-trunk);
                    float keep=(trunk+cut)/trunk;
                    lower*=keep; mid*=keep; upper*=keep; neckBack=-cut;
                }
            }
            Lean(low,lower,right);
            Lean(chest,mid,right);
            if (hurt && chest != _hips) LeanFromHit(low, chest);
            // With the weapon's own lean added, the chest stays inside the spine's ranges from the pelvis.
            if(_anatomy!=null && _anatomy.Chest==chest && _hips!=null && chest!=_hips)
            {
                Quaternion now=_anatomy.ChestFrame;
                Quaternion inside=InsideRanges(_anatomy.PelvisFrame,now,HumanJointRanges.Motion.SpineTwist,HumanJointRanges.Motion.SpineBend,HumanJointRanges.Motion.SpineSide);
                if(Quaternion.Angle(inside,now)>.01f) { Remember(chest); chest.rotation=inside*_anatomy.ChestRest; }
            }
            Lean(high,upper,right);
            Lean(_neck!=null && _neck!=chest && _neck!=high ? _neck : null,neckBack,right);
            // The keys were measured at a level view: the level frame (same eye, the view's heading) carried by the lean. The
            // hands then keep their level pose on the chest, and the blade points about where the body looks.
            // Without a sway the frame is the lean's alone: a point at the carrier bone goes where that bone went. The sway's own
            // move of the frame comes first, then the lean's (one rigid move, swayFrom -> swayTo, turned by swayTurn and the lean).
            Quaternion moved=carrier.rotation*Quaternion.Inverse(leanFrom);
            _givenFrame=_frame; _frameCarried=true; _leanTurn=moved*swayTurn; _leanFrom=swayFrom-stair; _leanTo=carrier.position+moved*(swayTo-leanAt);
            _leanOnlyAt=leanAt; _leanOnlyTo=carrier.position; _leanOnlyTurn=moved;
            // The arms' chest frame turns with the whole carrier bone, the step's sway included (the collar bones ride the chest).
            _leanFix=Quaternion.Inverse(ChestNow)*(carrier.rotation*Quaternion.Inverse(carrierTurn))*chestBefore;
            _frame=new SwingFrame(Carried(_frame.Eye),_leanTurn*level);
        }

        // ---- The step's sway of the chest ------------------------------------------------------------------------------------------
        // Owner's choice C (17 Dec 2026): the upper body as in the reference's run with each weapon, for every weapon. Until then
        // only the arming sword's chest turned, 1.25 degrees each way (14 Dec), under hands held still in the view frame. Now the
        // chest turns against the stepping leg (WalkShoulderTurn) and rolls with it, and the weapon frame rides on the bone the
        // arms hang from, as the gaze lean carries it: the weapon follows the chest, in both views (the first person's camera
        // stands at this body's eyes).
        private float _carrySway;              // how far the chest sways with the step now (0..1), set by the weapon's pose
        private bool _carrySwayPosed, _carrySwayBow;
        private Vector3 _carrySwayHeld;        // the weapon's held point in the level view frame (the key's grip, the bow's riser)

        /// <summary>
        /// How the weapon follows the chest's sway, from the reference's runs: the chest (spine_03) turns 17.9 degrees peak to
        /// peak, the hands only 4-6 (hand_r 4.8 with the arming sword, hand_l 4.0 with the longbow), and the held grip moves on
        /// its own way: with a sword ahead and back about as the chest carries it (9.3 cm against 9.0) but only a quarter of
        /// that sideways (1.9 against 10.3); the longbow's riser a fifth ahead (1.3 against 6.9) and two fifths sideways
        /// (5.2 against 13.1). The frame turns that share of the chest's turn about the held point. On our body the sword's grip
        /// went 6.4 cm ahead at the chest's carry (17 Dec, second pass), so it takes a quarter more to reach the reference's 9.5.
        /// Behind a shield (<c>AS_HeaterShield_RunF</c>) the sword hand goes only 5.4 cm ahead and the shield hand 9.4; at the
        /// sword's share ours went 9.4 and 19.2 (fourth pass: the board hangs wide of the spine), hence their own shares.
        /// </summary>
        public const float SwayFrameTurn = .27f, SwayHeldAhead = 1.25f, SwayHeldSide = .25f,
            BowSwayFrameTurn = .22f, BowSwayHeldAhead = .2f, BowSwayHeldSide = .4f,
            ShieldSwordHeldAhead = .72f, ShieldHeldAhead = .61f;
        /// <summary>The bow's free string hand's own swing ahead and back at the full step (m, either way), see PoseRangedFromTable.</summary>
        public const float BowFreeHandSwing = .06f;

        /// <summary>The weapon's pose sets how far its chest sways with the step this frame, before <see cref="LeanWithGaze"/>:
        /// <paramref name="weight"/> as given for the bow (its carry already fades with the draw), approached at
        /// <see cref="StanceRate"/> otherwise, so an attack or a guard stills the chest without a jump.</summary>
        private void CarrySway(float weight,bool bow,Vector3 held)
        {
            float dt=float.IsInfinity(_poseDt) ? 1f : Mathf.Max(0f,_poseDt);
            weight=Mathf.Clamp01(weight);
            _carrySway=bow ? weight : Mathf.MoveTowards(_carrySway,weight,dt*StanceRate);
            _carrySwayBow=bow; _carrySwayPosed=true; _carrySwayHeld=held;
        }

        // Turn the lower spine and the chest (half each, so the chest turns the whole sway) about the body's up and forward axes.
        // The head keeps its turn: the neck takes half of the sway back, the head the rest, so the face looks where it did (the
        // reference's head turns 0.9 degrees). The eyes stay where they were: the chest's turn and roll carry the neck's base, and
        // the neck leans back over it. Sideways the neck also takes 60% of the eyes' own sway about their running place (EyeSideKeep):
        // the reference's eye moves 1.1 cm sideways in its run, ours 2.6 before this sway, and the first person's weapon went 5.3 cm
        // sideways against the eyes (director, v01). The legs and pelvis are left alone:
        // shifting the pelvis and re-planting the feet put a boot 4-6.5 cm into the floor as a side step stopped
        // (LateralFootworkTests, 17 Dec). The weapon frame's move is returned as a rigid move of the held point (from -> to,
        // turned by turn); see SwayFrameTurn.
        private void SwayWithStep(Transform chest,Transform low,Transform carrier,Vector3 held,out Vector3 from,out Vector3 to,out Quaternion frameTurn)
        {
            Vector3 carrierAt=carrier.position; Quaternion carrierTurn=carrier.rotation;
            bool seeing=_eyeKnown && _head!=null;
            Vector3 eyeBefore=seeing ? _head.position+_head.rotation*_eyeInHead : Vector3.zero;
            float turn=(_carrySwayBow ? WalkBowShoulderTurn : WalkShoulderTurn)*_swayTurnStep*_carrySway;
            float roll=(_carrySwayBow ? WalkBowShoulderRoll : WalkShoulderRoll)*_swayRollStep*_carrySway;
            Quaternion body=_body.rotation;
            Quaternion sway=body*Quaternion.Euler(0f,turn,roll)*Quaternion.Inverse(body);
            Transform head=_anatomy!=null && _anatomy.Head!=null ? _anatomy.Head : _head;
            Quaternion headTurn=head!=null ? head.rotation : Quaternion.identity;
            Quaternion half=Quaternion.Slerp(Quaternion.identity,sway,.5f);
            if(low!=null && low!=chest && chest.IsChildOf(low)) { Remember(low); low.rotation=half*low.rotation; Remember(chest); chest.rotation=half*chest.rotation; }
            else { Remember(chest); chest.rotation=sway*chest.rotation; }
            Transform neck=null;
            if(head!=null && head.IsChildOf(chest))
            {
                neck=_neck!=null && _neck!=chest && _neck!=head && _neck.IsChildOf(chest) && head.IsChildOf(_neck) ? _neck : null;
                if(neck!=null) { Remember(neck); neck.rotation=Quaternion.Inverse(half)*neck.rotation; }
                Remember(head); head.rotation=headTurn;
            }
            // The held point as the chest would carry it, then its own share ahead and sideways (the vertical as carried).
            Quaternion moved=carrier.rotation*Quaternion.Inverse(carrierTurn);
            Vector3 rigid=carrier.position+moved*(held-carrierAt)-held;
            Vector3 right=_body.right, ahead=_body.forward, up=_body.up;
            float side=_carrySwayBow ? BowSwayHeldSide : SwayHeldSide;
            float forward=_carrySwayBow ? BowSwayHeldAhead : HoldsShield ? ShieldSwordHeldAhead : SwayHeldAhead;
            from=held;
            to=held+right*(side*Vector3.Dot(rigid,right))+ahead*(forward*Vector3.Dot(rigid,ahead))+up*Vector3.Dot(rigid,up);
            frameTurn=Quaternion.Slerp(Quaternion.identity,moved,_carrySwayBow ? BowSwayFrameTurn : SwayFrameTurn);
            _swayed=true; _swayRigidAt=carrierAt; _swayRigidTurn=moved; _swayRigidTo=_swayTurnedTo=carrier.position;
            if(!seeing || neck==null || !_head.IsChildOf(neck) || !head.IsChildOf(neck)) return;
            float eyeSide=Vector3.Dot(eyeBefore-_body.position,right);
            if(!_eyeSideKnown) { _eyeSideMean=eyeSide; _eyeSideKnown=true; }
            else if(_poseDt>0f && !float.IsInfinity(_poseDt)) _eyeSideMean=Mathf.Lerp(_eyeSideMean,eyeSide,1f-Mathf.Exp(-_poseDt/ReachSpanTime));
            float steady=Mathf.Clamp((1f-EyeSideKeep)*(eyeSide-_eyeSideMean),-.03f,.03f)*_carrySway*Mathf.SmoothStep(0f,1f,_swayGate);
            Vector3 eyeWant=eyeBefore-right*steady;
            // The head keeps its turn, so the head bone itself moves by the eyes' miss.
            Vector3 pivot=neck.position, headNow=head.position;
            Vector3 headWant=headNow+(eyeWant-(_head.position+_head.rotation*_eyeInHead));
            Vector3 was=headNow-pivot, want=headWant-pivot;
            if((headWant-headNow).sqrMagnitude<1e-10f || was.sqrMagnitude<1e-6f || want.sqrMagnitude<1e-6f) return;
            neck.rotation=Quaternion.FromToRotation(was,want)*neck.rotation;
            head.rotation=headTurn;
        }

        /// <summary>The share of the eyes' own side sway about their running place kept while the chest sways (see SwayWithStep).
        /// The reference's eyes go 1.1 cm across a step; keeping .4 left ours 1.4-1.8 and the rapier hand 4.2 cm across the first
        /// person's view (director, v02: at most 4); .25 gives about 1.0 and 3.9.</summary>
        public const float EyeSideKeep = .25f;

        // This frame's sway, for a point that rode the chest through it (the animated left hand the carried shield hangs on): the
        // chest carried it whole; it keeps the share the reference's hands show of its
        // own carry by the chest's turn, ahead and sideways (ShieldHeldAhead, SwayHeldSide), as the held grip does. Each hand on its
        // own: the reference's shield hand goes ahead as its shoulder does, 9.4 cm, against the sword hand.
        private bool _swayed;
        private Vector3 _swayRigidAt,_swayRigidTo,_swayTurnedTo,_leanOnlyAt,_leanOnlyTo;
        private Quaternion _swayRigidTurn=Quaternion.identity,_leanOnlyTurn=Quaternion.identity;
        private Vector3 SwayedLikeWeapon(Vector3 point)
        {
            if(!_swayed || !_frameCarried) return point;
            Vector3 beforeLean=_leanOnlyAt+Quaternion.Inverse(_leanOnlyTurn)*(point-_leanOnlyTo);
            Vector3 beforeSway=_swayRigidAt+Quaternion.Inverse(_swayRigidTurn)*(beforeLean-_swayRigidTo);
            Vector3 rigid=_swayTurnedTo+_swayRigidTurn*(beforeSway-_swayRigidAt)-beforeSway;
            Vector3 right=_body.right, ahead=_body.forward, up=_body.up;
            Vector3 swayed=beforeSway+right*(SwayHeldSide*Vector3.Dot(rigid,right))+ahead*(ShieldHeldAhead*Vector3.Dot(rigid,ahead))+up*Vector3.Dot(rigid,up);
            return _leanOnlyTo+_leanOnlyTurn*(swayed-_leanOnlyAt);
        }

        // The frame as presented, put back once the body is posed (the lean carries a copy with the chest for this frame only).
        private SwingFrame _givenFrame;
        private bool _frameCarried;
        private Quaternion _leanTurn=Quaternion.identity;   // the lean's turn of the bone the arms hang from (while carried)
        private Vector3 _leanFrom,_leanTo;                   // where that bone was before the lean and is after it
        // A point placed on the body at a level view, moved as the lean moved the bone the arms hang from.
        private Vector3 Carried(Vector3 point)=>_frameCarried ? _leanTo+_leanTurn*(point-_leanFrom) : point;
        private void RestoreFrame()
        {
            if(!_frameCarried) return;
            _frame=_givenFrame; _frameCarried=false; _leanTurn=Quaternion.identity; _leanFix=Quaternion.identity; _swayed=false;
        }

        // The body's axes as the arms see them: turned by the lean while the frame is carried, so the elbow hints and the elbow
        // kept from the last frame lean with the chest (the two-handed guard's left elbow, at a view 85 degrees down, otherwise
        // rolled to 99 degrees, past the arm's 65).
        private Quaternion HintFrame=>_frameCarried ? _leanTurn*_body.rotation : _body.rotation;
        // The chest's frame as the arms see it while the frame is carried: turned with the bone they hang from, as the
        // reference's arms ride on spine_03. That bone leans the spine_03 share past the chest (21 degrees at a view 85 up); read
        // on the chest itself, the collar bones' key turns and the shoulder's roll limits would turn against the carried grips.
        private Quaternion _leanFix=Quaternion.identity;

        private void Lean(Transform bone,float degrees,Vector3 axis)
        {
            if(bone==null || Mathf.Abs(degrees)<1e-3f) return;
            Remember(bone);
            bone.rotation=Quaternion.AngleAxis(degrees,axis)*bone.rotation;
        }

        private void TurnBody(in BodySwordMotion.Pose pose,float w)
        {
            Vector3 up=_body.up, right=_body.right;
            float chest=pose.ChestYaw*w;
            HumanJointRanges.Range spine=HumanJointRanges.For(HumanJointRanges.Motion.SpineTwist);
            float pelvis=Mathf.Clamp(pose.PelvisYaw*w,chest-(spine.Max-RangeMargin),chest-(spine.Min+RangeMargin));
            BodySwordMotion.Pose ready=(_table.Tables ?? BodySwordMotion.Arming).Ready;
            float lean=-(pose.ChestPitch-ready.ChestPitch)*w;   // + leans forward
            TurnHips(pelvis);
            float twist=chest-pelvis;
            Transform lower=_lowerSpine!=null && _lowerSpine!=_spine && _lowerSpine!=_hips ? _lowerSpine : null;
            float share=lower!=null ? .5f : 0f;
            if(lower!=null)
            {
                Remember(lower);
                lower.rotation=Quaternion.AngleAxis(twist*share,up)*lower.rotation;
                lower.rotation=Quaternion.AngleAxis(lean*share,Quaternion.AngleAxis(pelvis+twist*share,up)*right)*lower.rotation;
            }
            if(_spine!=null)
            {
                Remember(_spine);
                _spine.rotation=Quaternion.AngleAxis(twist*(1f-share),up)*_spine.rotation;
                _spine.rotation=Quaternion.AngleAxis(lean*(1f-share),Quaternion.AngleAxis(chest,up)*right)*_spine.rotation;
            }
            if(_neck!=null)
            {
                float head=pose.HeadYaw*w;
                float neck=Mathf.Clamp(head-chest,-(NeckTurnLimit-RangeMargin),NeckTurnLimit-RangeMargin);
                float nod=-(pose.HeadPitch-ready.HeadPitch)*w-lean;
                Remember(_neck);
                _neck.rotation=Quaternion.AngleAxis(neck,up)*_neck.rotation;
                _neck.rotation=Quaternion.AngleAxis(nod,Quaternion.AngleAxis(chest+neck,up)*right)*_neck.rotation;
            }
        }

        // ---- A bow or a crossbow from the table of measured key poses (BodyRangedMotion) ----------------------------------------
        // The weapon goes where the reference holds its own (origin, ahead, up; the bow's string as drawn), both wrists to the key's
        // with the elbows towards the key's, both hands turned so their fingers and palms face as the key's, the stance as the key's.

        /// <summary>How far a full draw moves our bow's nock straight back (m): the reference's string travels 39.6 cm.</summary>
        public const float TableDrawDepth=.396f;

        private void PoseRangedFromTable(Transform t)
        {
            var reload = PreviewReload();
            bool reloading = _reloadSet ? _reloadShown : reload.Reloading;
            float progress = _reloadSet ? _reloadProgressShown : reload.Progress;
            bool crossbow=BodyRangedMotion.IsCrossbow(_main);
            var pose=BodyRangedMotion.Step(_rangedTable,_main,_drawing,_drawProgress,reloading,progress,_crossbowLoaded,_guard,_reaction,
                float.IsInfinity(_poseDt) ? 0f : _poseDt, _bowShot);
            _rangedTable.Hold=Mathf.MoveTowards(_rangedTable.Hold,1f,(float.IsInfinity(_poseDt) ? 1f : _poseDt)*HoldBlendIn);
            float w=Mathf.SmoothStep(0f,1f,_rangedTable.Hold);
            if(pose.Body.Valid) PoseStance(pose.Body,w); else TurnChest(0f);
            // The bow at the ready sways with the step's chest, the whole keyed bow frame with it (hands, arrows and riser share
            // it); it stills as the draw takes the arrow, so the nock, full draw and release keep the combat frame. The crossbow
            // keeps its frame: the reference runs with it only aimed (AS_Crossbow_Aim_RunF, shoulders 4.3 degrees; ours 4.5).
            bool carrying = !crossbow && !_guard && !_reaction.IsActive && _rangedTable.State == "ready";
            float poseDt = float.IsInfinity(_poseDt) ? 1f : _poseDt;
            if (carrying)
                _bowCarryWeight = Mathf.MoveTowards(_bowCarryWeight, _walkCarryWeight, poseDt * 8f);
            else if (!crossbow && _rangedTable.State == "draw")
                _bowCarryWeight = Mathf.Min(_bowCarryWeight, _walkCarryWeight * (1f - Mathf.SmoothStep(0f, 1f, _drawProgress / BowPresentation.ArrowTakenAt)));
            else
                _bowCarryWeight = 0f;
            CarrySway(_bowCarryWeight, true, pose.Weapon);
            LeanWithGaze();
            Quaternion aim=_frame.Rotation; Vector3 eye=_frame.Eye;   // the view frame, carried with the chest by the lean and the sway
            // The string hand once it has let go: in the view's own frame, not moved onto the sight or canted with the bow.
            Vector3 eyeFree=eye; Quaternion aimFree=aim;
            Quaternion turn=aim*Quaternion.LookRotation(pose.Ahead,pose.Up);
            Vector3 at=eye+aim*pose.Weapon;
            t.localScale=Vector3.one;
            float reloadAt=crossbow ? _rangedTable.CrossbowReloadSeconds : -1f;
            if(crossbow)
            {
                t.SetPositionAndRotation(at,turn);
                var rig=t.GetComponent<WeaponVisualRig>();
                // A reload shows the string and the bolt on the reference's own timing (the lever draws the string).
                if(rig!=null)
                {
                    if(reloadAt>=0f) rig.SetCrossbowShown(BodyRangedMotion.CrossbowReloadPull(reloadAt),BodyRangedMotion.CrossbowReloadBolt(reloadAt));
                    else rig.SetCrossbowState(_crossbowLoaded,reloading,progress);
                }
            }
            else
            {
                var bow=t.GetComponentInChildren<BowPresentation>();
                if(bow!=null)
                {
                    Quaternion local=Quaternion.Inverse(t.rotation)*bow.transform.rotation;
                    t.rotation=turn*Quaternion.Inverse(local);
                    t.position+=at-bow.transform.position;
                    bow.SetDrawShape(0f,TableDrawDepth);
                    bow.SetDraw(pose.Draw);
                    // The bow, both hands and the arrows move together onto the line of sight (see ArrowOnSight).
                    Vector3 shift=ArrowOnSight(bow,BodyRangedMotion.BowRaised(pose),pose.Arrow==1 && pose.Draw>.01f);
                    t.position+=shift; eye+=shift;
                    // The aimed bow canted about its arrow's line, the hands, the elbows and the arrows with it (see BowCant).
                    Quaternion cant=BowCant(bow,BodyRangedMotion.BowRaised(pose),out Vector3 pivot);
                    if(cant!=Quaternion.identity)
                    {
                        t.SetPositionAndRotation(pivot+cant*(t.position-pivot),cant*t.rotation);
                        eye=pivot+cant*(eye-pivot); aim=cant*aim;
                    }
                    // The arrow: in the string hand on its way to the string, then on the string (SetDraw puts it there).
                    if(pose.Arrow==1 && pose.HasArrowPoints && pose.Draw<=.01f)
                    {
                        Vector3 tail=eye+aim*pose.ArrowTail, tip=eye+aim*pose.ArrowTip;
                        if((tip-tail).sqrMagnitude>1e-6f) bow.PlaceArrow(tail,Quaternion.LookRotation(tip-tail,aim*Vector3.up));
                    }
                    else bow.ShowArrow(pose.Arrow==1 && pose.Draw>.01f);
                    bool bundle=pose.Arrow==2 && pose.HasArrowPoints;
                    Vector3 bundleTail=eye+aim*pose.ArrowTail, bundleTip=eye+aim*pose.ArrowTip;
                    bow.PlaceBundle(bundleTail,bundle && (bundleTip-bundleTail).sqrMagnitude>1e-6f ? Quaternion.LookRotation(bundleTip-bundleTail,aim*Vector3.up) : Quaternion.identity,bundle);
                }
                else t.SetPositionAndRotation(at,turn);
                PlaceQuiver();
            }
            // The shoulders rise and come forward as the reference's do, before the arms reach from them.
            if(_rightClavicle!=null) { Remember(_rightClavicle); SwingMotion.TurnClavicle(_rightClavicle,_rightShoulder,pose.RightShoulder.x,pose.RightShoulder.y,w,ChestNow); }
            if(_leftClavicle!=null) { Remember(_leftClavicle); SwingMotion.TurnClavicle(_leftClavicle,_leftShoulder,pose.LeftShoulder.x,pose.LeftShoulder.y,w,ChestNow); }
            KeyArm(1,eye+aim*pose.LeftHand,eye+aim*pose.LeftElbow,aim*pose.LeftFingers,aim*pose.LeftPalm,w);
            // The bow hand onto our riser's grip (owner, 7 Dec 2026: the little finger had gone and the fingers sank into the wood):
            // its palm bones at the body's own rest, then the reference's hand moved, unturned, until the riser runs through its palm
            // with the index under the shelf, as the first-person hand holds it (BowHandFit).
            var heldBow=crossbow || w<=0f ? null : t.GetComponentInChildren<BowPresentation>();
            Vector3 bowWrist=eye+aim*pose.LeftHand; bool fitted=false;
            if(heldBow!=null)
            {
                if(_bowGrip==null && _bowGripFrom!=null) { _bowGrip=BowHandFit.Grip.For(_bowGripFrom,true); _bowGripFrom=null; }
                _bowGrip?.RestPalm(Remember);
                if(_bowGrip!=null && _bowGrip.HoldPoint(out Vector3 hold,out _,out float indexAbove))
                { bowWrist+=heldBow.transform.TransformPoint(BowHandFit.GripOnBow(indexAbove))-hold; fitted=true; }
            }
            // The bow arm straight in the draw and the shot (see StraightBowArm): the bow, both hands and the arrows go along the
            // arrow's line until the bow hand is an arm's length from its shoulder.
            Vector3 push=heldBow!=null ? StraightBowArm(heldBow,bowWrist,BodyRangedMotion.BowRaised(pose)) : Vector3.zero;
            if(heldBow==null) { BowPush=0f; BowArmStraight=0f; }
            if(push!=Vector3.zero) { t.position+=push; eye+=push; bowWrist+=push; }
            // Keep the right hand in the same frame as the moving visual contact on both views.
            Vector3 rightWrist=eye+aim*pose.RightHand, stringElbow=eye+aim*pose.RightElbow;
            Quaternion rightFrame=Quaternion.LookRotation(aim*pose.RightFingers,aim*pose.RightPalm);
            float letGo=FreeStringHand(crossbow);
            if(letGo>0f)
            {
                rightWrist=Vector3.Lerp(rightWrist,eyeFree+aimFree*pose.RightHand,letGo);
                stringElbow=Vector3.Lerp(stringElbow,eyeFree+aimFree*pose.RightElbow,letGo);
                rightFrame=Quaternion.Slerp(rightFrame,Quaternion.LookRotation(aimFree*pose.RightFingers,aimFree*pose.RightPalm),letGo);
            }
            // The free string hand at the ready swings ahead and back against the feet, as the reference's does in its run
            // (AS_Longbow_Stand_RunF: hand_r 14.1 cm peak to peak, 156 degrees from the right foot's reach; 7.9 of it is its
            // shoulder carried by the chest, the rest the arm's own swing). The bow frame carries it only a fifth of that
            // (BowSwayHeldAhead), so it stood at the belt under the turning chest (director, v01: 2-3 cm). After the let-go blend, which places the free hand.
            if(!crossbow && _rangedTable.State=="ready" && _carrySwayBow)
            {
                Vector3 swing=_body.forward*(-BowFreeHandSwing*_swayTurnStep*_carrySway);
                rightWrist+=swing; stringElbow+=.5f*swing;
            }

            bool fitting=heldBow!=null && _mainId=="hollow_bow" && _rangedTable.StringFingersShown;
            bool onString=fitting && _rangedTable.State=="draw";
            if(onString)
            {
                bool carryingArrow=pose.Arrow==1 && pose.HasArrowPoints && pose.Draw<=.01f;
                _stringFit=carryingArrow ? Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.30f,.42f,_drawProgress))
                    : Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.445f,.57f,_drawProgress));
                if(_stringFit>0f)
                {
                    float depth=heldBow.Draw;
                    Vector3 grip=heldBow.transform.TransformPoint(heldBow.Nock);
                    Quaternion inv=Quaternion.Inverse(t.rotation);
                    // Calibrated against the final skinned glove. Interpolate the wrist as the two branches move.
                    Vector3 seatedOffset=Vector3.Lerp(
                        new Vector3(-.0047f,-.0415f,-.1427f),new Vector3(-.00884f,-.04775f,-.13473f),depth);
                    Quaternion hook=Quaternion.Slerp(
                        Quaternion.LookRotation(new Vector3(.13698f,.30505f,.94243f),new Vector3(.91217f,.33212f,-.24009f)),
                        Quaternion.LookRotation(new Vector3(.1856f,.36308f,.91308f),new Vector3(.88254f,.34698f,-.31737f)),depth);
                    if(carryingArrow)
                    {
                        // One visible model is shared by the free and seated poses. Bring the two
                        // frames together before their authored handoff, keeping the fingers with it.
                        Vector3 free=eye+aim*pose.ArrowTail;
                        Vector3 along=aim*(pose.ArrowTip-pose.ArrowTail);
                        Quaternion seated=heldBow.ArrowOnStringRotation;
                        Quaternion freeFrame=along.sqrMagnitude>1e-6f ? Quaternion.LookRotation(along,aim*Vector3.up) : seated;
                        float turnIn=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.36f,.55f,_drawProgress));
                        float arrive=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.515f,.57f,_drawProgress));
                        Quaternion carried=Quaternion.Slerp(freeFrame,seated,turnIn);
                        // Approach on a curve in the contact plane, so the open middle
                        // finger clears the lower branch before curling back into the hook.
                        Vector3 offset=inv*(free-grip);
                        float approach=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.48f,.532f,_drawProgress));
                        offset.x=Mathf.Lerp(offset.x,-.35f*offset.z,approach);
                        grip+=t.rotation*offset*(1f-arrive);
                        heldBow.PlaceArrow(grip,carried);
                        Quaternion localTurn=inv*carried*Quaternion.Inverse(seated)*t.rotation;
                        seatedOffset=localTurn*seatedOffset;
                        hook=localTurn*hook;
                    }
                    _stringShift=inv*(grip-rightWrist)+seatedOffset;
                    _stringTurn=hook*Quaternion.Inverse(inv*rightFrame);
                }
            }
            else _stringFit=!fitting ? 0f : Mathf.MoveTowards(_stringFit,0f,Mathf.Max(0f,_poseDt)*7f);
            float fit=_stringFit;
            if(fit>0f)
            {
                // On release carry only the last pose correction, never the rapidly receding contact.
                rightWrist+=t.rotation*_stringShift*fit;
                rightFrame=t.rotation*Quaternion.Slerp(Quaternion.identity,_stringTurn,fit)*Quaternion.Inverse(t.rotation)*rightFrame;
            }
            if(onString && fit>0f) ReachStringShoulder(rightWrist,fit*w);
            KeyArm(0,rightWrist,stringElbow,rightFrame*Vector3.forward,rightFrame*Vector3.up,w,onString ? fit : 0f);
            if(fitting && _rangedTable.State=="release") RelaxStringWrist(w);
            else if(onString && fit>0f && pose.Draw<=.01f) RelaxStringWrist(w*fit,true);
            if(heldBow!=null && (fitted || push!=Vector3.zero))
                KeyArm(1,bowWrist,eye+aim*pose.LeftElbow,aim*pose.LeftFingers,aim*pose.LeftPalm,w,BowArmStraight);
            // The hands that hold close round what they hold (owner, 6 Dec 2026: "ПОЧЕМУ РУКИ НЕ НА ОРУЖИИ?"): the bow hand round
            // the riser or the crossbow's fore-stock always, the other hand round the crossbow's stock or its string, and round the
            // bow's string or its arrows while it has them. The bow's free hand keeps its own fingers.
            CarryFallenBow(t);
            if(!crossbow && !_guard && !_reaction.IsActive)
            {
                var quiverBow=t.GetComponentInChildren<BowPresentation>();
                if(quiverBow!=null) QueueQuiverContact(quiverBow,reloading,progress);
            }
            KeyFist(1,w);
            if(heldBow!=null) _bowGrip?.Close(heldBow.transform,Remember);
            RangedRightHolds=crossbow || pose.Draw>.01f || pose.Arrow!=0;
            if(!crossbow && _rangedTable.StringFingersShown)
            {
                float[] bends=_rangedTable.StringFingers;
                if(fit>0f)
                {
                    System.Array.Copy(bends,_seatedBends,bends.Length);
                    for(int i=0;i<HookBends.Length;i++)
                        _seatedBends[i]=Mathf.Lerp(bends[i],HookBends[i],fit);
                    bends=_seatedBends;
                }
                BendRightFingers(bends,w);
                if(fit>0f && _right!=null && _index!=null && _little!=null && _middle!=null)
                {
                    float relax=_rangedTable.State=="release" ? 4f*fit*(1f-fit) : 0f;
                    FitDigit(0,20f*fit-6f*relax,7.8f*fit-19f*relax,-4.9f*fit,w);
                    float open=onString ? Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.475f,.532f,_drawProgress))
                        *Mathf.SmoothStep(1f,0f,Mathf.InverseLerp(.548f,.572f,_drawProgress)) : 0f;
                    // Ease through the first part of release even on short presentation steps.
                    float away=_rangedTable.State=="release" ? Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,.175f,1f-fit))
                        *Mathf.SmoothStep(1f,0f,Mathf.InverseLerp(.175f,.42f,1f-fit)) : 0f;
                    FitDigit(3,-37.6f*fit-13f*relax-17f*open-14f*away,
                        -22.1f*fit-21f*relax-34f*open-19f*away,4f*fit,w);
                }
            }
            else if(RangedRightHolds) KeyFist(0,w);
            if(crossbow) PoseGoatsFoot(t,reloadAt);
        }

        /// <summary>The most the bow is moved sideways onto the line of sight (m; a safeguard: about 5 cm is needed).</summary>
        public const float MostArrowShift=.15f;
        /// <summary>How far the bow was moved sideways onto the line of sight in the last pose (m, right positive; for reviews).</summary>
        public float ArrowShift { get; private set; }
        /// <summary>How fast the shift follows a new solution (m/s): about 5 cm in an eighth of a second, never a jump in a frame.</summary>
        public const float ArrowShiftRate=.4f;
        /// <summary>
        /// The least share of the view's right in the normal to the plane of the arrow and the sight for the shift to be solved: below it
        /// a sideways move hardly turns the arrow's line towards the sight and the solution runs away (it jumped 13 cm in one frame
        /// as the bow came down after the shot).
        /// </summary>
        public const float ArrowSightCondition=.5f;
        /// <summary>
        /// How much further left the aimed bow stands beyond the shift that puts the arrow on the sight (m). Owner, 8 Dec 2026, after
        /// the recordings: first "move the bow 7 cm more to the left when aiming", then "back 5 cm to the right". Given as far as the
        /// bow is raised, like the shift, on every body, so both views show it.
        /// </summary>
        public const float AimBowLeft=.02f;
        /// <summary>
        /// How far the aimed bow is canted, its top to the left (degrees; owner, 8 Dec 2026: "turn the bow itself 45 degrees to the
        /// left so the arrow's path shows better").
        /// </summary>
        public const float AimBowCant=45f;
        private float _stringHandFree;
        /// <summary>
        /// How far the string hand has left the bow's frame (0 on the string, 1 free). The reference flicks the released hand back
        /// past the ear in its view: 17-18 cm right of its camera, 7 cm below and 23-27 cm behind (AM_Longbow_Stand_Attack
        /// 3.6-3.8 s, 23-29 cm from the head bone). Carried with the bow's 45 degree cant about the arrow's line, ours came 9 cm
        /// in towards the head and lay 16.6 cm from it (15 Dec 2026). The keys still pass the face canted for the first
        /// twentieth of a second; the hand then leaves the bow's frame over the next 0.15 s, and the draw takes it back.
        /// </summary>
        private float FreeStringHand(bool crossbow)
        {
            string state=_rangedTable.State;
            if(crossbow) return _stringHandFree=0f;
            if(state=="release") return _stringHandFree=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.05f,.2f,_rangedTable.ReleaseFor));
            float goal=state=="ready" ? 1f : 0f;
            return _stringHandFree=float.IsInfinity(_poseDt) ? goal : Mathf.MoveTowards(_stringHandFree,goal,Mathf.Max(0f,_poseDt)*6f);
        }
        /// <summary>The bow's cant in the last pose (degrees, top to the left positive; for reviews).</summary>
        public float BowCantShown { get; private set; }

        /// <summary>
        /// The turn that cants the aimed bow by <see cref="AimBowCant"/>, given as far as the bow is raised to aim
        /// (<see cref="BodyRangedMotion.BowRaised"/>), about the line of its arrow on the string through the nock. The arrow keeps
        /// its line, and so its place on the sight (<see cref="ArrowOnSight"/>). The bow, both hands, their elbows and the arrows in
        /// the hand turn with it as one, so the grip on the riser and the string hand at the nock hold. Every body gets it, so
        /// third person shows the same pose.
        /// </summary>
        private Quaternion BowCant(BowPresentation bow,float raised,out Vector3 pivot)
        {
            pivot=bow.transform.TransformPoint(bow.Nock);
            BowCantShown=AimBowCant*Mathf.Clamp01(raised);
            if(BowCantShown<=0f) return Quaternion.identity;
            // A positive turn about the arrow's forward line takes up to the left: the top limb goes left as the archer sees it.
            return Quaternion.AngleAxis(BowCantShown,bow.ArrowOnStringRotation*Vector3.forward);
        }
        /// <summary>
        /// The bend left in the bow arm's elbow in the draw and the shot (degrees). Owner, 8 Dec 2026: "the hand that holds the bow
        /// must be straight (not bent at the elbow) while drawing and shooting". The reference keeps it bent: 46-50 degrees from the
        /// full draw to the shot (AM_Longbow_Stand_Attack 2.0-3.43 s, elbow 130-134 degrees inside), 26 at the release (3.47 s).
        /// </summary>
        public const float AimBowArmBend=5f;
        /// <summary>The most the bow is moved along its arrow's line to straighten the bow arm (m; a safeguard: the raise needs up to 15 cm).</summary>
        public const float MostBowPush=.2f;
        /// <summary>
        /// How far the bow is raised (<see cref="BodyRangedMotion.BowRaised"/>) when the bow arm is straight. The reference raises its
        /// bow over 0.45-0.8 of the draw and pulls the string over 0.7-0.9 (raised 0.77 when the pull starts), so the arm straightens
        /// as the bow comes up and is straight before the string is pulled, and stays straight after the shot until the bow comes down.
        /// </summary>
        public const float BowArmStraightRaised=.75f;
        /// <summary>How fast the straight bow arm comes in as the draw starts and goes as the shot ends (1/s: in a quarter second).</summary>
        public const float BowArmStraightRate=4f;
        /// <summary>How far the bow was moved along its arrow's line in the last pose to straighten the bow arm (m, ahead positive; for reviews).</summary>
        public float BowPush { get; private set; }
        /// <summary>How far the bow arm was straightened in the last pose (0 the reference's arm, 1 straight; for reviews).</summary>
        public float BowArmStraight { get; private set; }
        // The contact is furthest away on the raise. Swing only the right collar bone to cover
        // the missing reach, preserving the length of both arm segments and the opposite grip.
        private void ReachStringShoulder(Vector3 wrist,float weight)
        {
            if(_rightClavicle==null || _rightShoulder==null || _rightElbow==null || _right==null) return;
            Vector3 collar=_rightShoulder.position-_rightClavicle.position;
            Vector3 goal=wrist-_rightClavicle.position;
            float radius=collar.magnitude, distance=goal.magnitude;
            if(radius<.001f || distance<.001f) return;
            float arm=Vector3.Distance(_rightShoulder.position,_rightElbow.position)+Vector3.Distance(_rightElbow.position,_right.position);
            float reach=(goal-collar).magnitude;
            // Keep a small elbow bend. Ease into the extra reach before the arm goes straight.
            float wanted=EaseUnder(reach,.97f*arm,.012f);
            if(wanted>=reach) return;
            float cosine=(radius*radius+distance*distance-wanted*wanted)/(2f*radius*distance);
            float arc=Vector3.Angle(collar,goal)-Mathf.Acos(Mathf.Clamp(cosine,-1f,1f))*Mathf.Rad2Deg;
            Vector3 axis=Vector3.Cross(collar,goal);
            if(arc<=0f || axis.sqrMagnitude<1e-10f) return;
            Remember(_rightClavicle);
            _rightClavicle.rotation=Quaternion.AngleAxis(Mathf.Min(arc,SwingMotion.ClavicleKeyLimit)*weight,axis.normalized)*_rightClavicle.rotation;
        }

        // Match HumanJointRanges' wrist frame as the hand leaves the contact and turns back.
        private void RelaxStringWrist(float weight,bool keepContact=false)
        {
            if(_rightElbow==null || _right==null || _anatomy==null || !_anatomy.HasHand(0)) return;
            Vector3 fingers=(_middle.position-_right.position).normalized;
            Vector3 palm=Vector3.Cross(fingers,KnuckleAxis).normalized;
            Vector3 fore=Vector3.ProjectOnPlane(_right.position-_rightElbow.position,palm);
            if(fore.sqrMagnitude<1e-8f || palm.sqrMagnitude<1e-8f) return;
            float side=Mathf.DeltaAngle(_anatomy.RestWristSide[0],Vector3.SignedAngle(fore,fingers,palm));
            float kept=EaseUnder(side,WristRadial-RangeMargin,RangeEase);
            if(kept>=side) return;
            if(keepContact && _rightShoulder!=null)
            {
                // Swivel the elbow around the shoulder-to-hand axis. Keep the glove in
                // its visual contact frame and leave both segment lengths untouched.
                Vector3 axis=_right.position-_rightShoulder.position;
                if(axis.sqrMagnitude<1e-8f) return;
                Quaternion hand=_right.rotation;
                float arc=Mathf.Max(-24f,kept-side);
                _rightShoulder.rotation=Quaternion.AngleAxis(arc*weight,axis.normalized)*_rightShoulder.rotation;
                _right.rotation=hand;
            }
            else _right.rotation=Quaternion.AngleAxis((kept-side)*weight,palm)*_right.rotation;
        }

        // Additive right-hand keys for the transfer out of the hip case. Coordinates are
        // body-local millimetres, axis-angle degrees and elbow swivel degrees. The prop,
        // finger curls and other hand stay with the original pose and joint limit passes.
        private static readonly (Vector3 shift, Vector3 turn, float swivel)[] CarryOffsets =
        {
            default,
            (new Vector3(4.2f,3.1f,0.8f),new Vector3(-3.4f,5.4f,0.2f),-0.7f),
            (new Vector3(3.6f,3.9f,1.1f),new Vector3(-3.1f,4.1f,-0.2f),1.7f),
            (new Vector3(4.9f,0.2f,2.6f),new Vector3(-5.6f,3.5f,-0.5f),-1.3f),
            (new Vector3(5.1f,1.7f,-2.6f),new Vector3(-6.3f,4.8f,3.3f),-4.9f),
            (new Vector3(2.3f,2.0f,-3.1f),new Vector3(-10.2f,4.2f,6.3f),-5.5f),
            (new Vector3(-4.2f,2.0f,-5.5f),new Vector3(-17.4f,4.0f,13.5f),-7.5f),
            (new Vector3(14.8f,3.3f,0.4f),new Vector3(-29.7f,-20.3f,26.5f),9.0f),
            (new Vector3(8.9f,-3.6f,7.9f),new Vector3(-29.8f,-16.1f,25.2f),1.2f),
            (new Vector3(6.2f,-2.9f,7.4f),new Vector3(-19.4f,-0.4f,9.7f),-8.7f),
            (new Vector3(4.6f,-4.6f,1.6f),new Vector3(-8.8f,3.9f,-1.5f),-3.5f),
            (new Vector3(6.1f,-4.7f,-1.7f),new Vector3(0.1f,8.8f,-11.8f),1.9f),
            (new Vector3(1.7f,-8.6f,-4.3f),new Vector3(16.1f,1.8f,3.8f),2.6f),
            (new Vector3(-4.9f,-9.8f,0.3f),new Vector3(12.6f,-7.1f,5.2f),0.9f),
            default
        };

        // Local clearance between the broader carry poses. Each offset and its
        // first derivative go to zero at both ends of its normalized time window.
        private static readonly (float center, float radius, Vector3 shift, Vector3 turn, float swivel)[] CarryClearance =
        {
            (.162f,.019f,new Vector3(1.2f,1f,-.6f),Vector3.zero,0f),
            (.212f,.019f,new Vector3(2f,.3f,.2f),new Vector3(-3.3f,-2f,1.7f),.3f),
            (.237f,.019f,new Vector3(.9f,-.3f,.5f),new Vector3(-2.8f,-2.4f,1.5f),1.1f),
            (.264f,.015f,new Vector3(2.3f,2.6f,-.7f),new Vector3(-1f,.3f,1.8f),-.4f),
            (.307f,.014f,new Vector3(.5f,0f,0f),new Vector3(-.4f,0f,0f),0f),
            (.336f,.014f,new Vector3(10f,-3.8f,.8f),new Vector3(3f,7f,-5f),0f),
            (.363f,.013f,new Vector3(1.5f,-1f,1f),new Vector3(2f,1.8f,-1.4f),0f),
            (.39f,.02f,new Vector3(-7.5f,-7f,-1.7f),new Vector3(-1f,-3f,2f),0f)
        };

        private void SettleStringCarry()
        {
            if(!_drawing || _mainId!="hollow_bow" || _rangedTable.State!="draw" || !_rangedTable.StringFingersShown
                || !_right || !_rightShoulder || !_rightElbow || !_body || !_quiver || !_quiver.activeSelf) return;
            float phase=_drawProgress;
            if(phase<=.05f || phase>=.56f) return;
            Quaternion hand=_right.rotation;
            Vector3 axis=_right.position-_rightShoulder.position;
            if(axis.sqrMagnitude<1e-8f) return;
            if(phase<.41f)
            {
                // Sample the measured carry in normalized draw time, at 2.5% intervals.
                // Ease into the untouched table pose by the end of the transfer.
                float key=(phase-.05f)/.025f;
                int at=Mathf.Clamp(Mathf.FloorToInt(key),0,CarryOffsets.Length-2);
                float t=at==CarryOffsets.Length-2 ? Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.375f,.395f,phase)) : key-at;
                var a=CarryOffsets[at];
                var b=CarryOffsets[at+1];
                Vector3 shift=Vector3.Lerp(a.shift,b.shift,t);
                Vector3 turn=Vector3.Lerp(a.turn,b.turn,t);
                float swivel=Mathf.Lerp(a.swivel,b.swivel,t);
                foreach(var arc in CarryClearance)
                {
                    float distance=(phase-arc.center)/arc.radius;
                    if(Mathf.Abs(distance)>=1f) continue;
                    float weight=1f-distance*distance;
                    weight*=weight;
                    shift+=arc.shift*weight;
                    turn+=arc.turn*weight;
                    swivel+=arc.swivel*weight;
                }
                Vector3 goal=_right.position+_body.rotation*shift*.001f;
                turn=_body.rotation*turn;
                Vector3 pole=Quaternion.AngleAxis(swivel,(goal-_rightShoulder.position).normalized)
                    *(_rightElbow.position-_rightShoulder.position);
                ReachArm(_rightShoulder,_rightElbow,_right,goal,pole,1f);
                _right.rotation=turn.sqrMagnitude>1e-8f ? Quaternion.AngleAxis(turn.magnitude,turn.normalized)*hand : hand;
                if(phase<=.395f) return;
                axis=_right.position-_rightShoulder.position;
                hand=_right.rotation;
            }

            // Let the elbow turn under the cuff as the hand comes up. Rotating about
            // the shoulder-hand line leaves the wrist point and both lengths intact.
            float rise=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.395f,.465f,phase));
            float settle=Mathf.SmoothStep(1f,0f,Mathf.InverseLerp(.475f,.56f,phase));
            _rightShoulder.rotation=Quaternion.AngleAxis(-22f*rise*settle,axis.normalized)*_rightShoulder.rotation;
            _right.rotation=hand;
        }

        private float _stringFit;
        private Vector3 _stringShift;
        private Quaternion _stringTurn=Quaternion.identity;
        private readonly float[] _seatedBends=new float[BodyRangedMotion.StringFingerJoints];
        private static readonly float[] HookBends={ -8.2f,48.6f,72.5f,50.3f,78.7f,56.2f };
        private void FitDigit(int slot,float curl,float inner,float spread,float weight)
        {
            Transform root=_fingers[slot], joint=_fingers[slot+1];
            if(root==null || joint==null) return;
            Vector3 axis=-KnuckleAxis;
            Vector3 normal=Vector3.Cross(root.position-_right.position,axis).normalized;
            joint.rotation=Quaternion.AngleAxis(inner*weight,axis)*joint.rotation;
            root.rotation=Quaternion.AngleAxis(spread*weight,normal)*Quaternion.AngleAxis(curl*weight,axis)*root.rotation;
        }
        private float _bowArmGate;

        /// <summary>
        /// The move along the line of the bow's arrow that puts the bow hand's wrist (`wrist`, on our riser's grip) an arm's length
        /// from its shoulder, the elbow bent <see cref="AimBowArmBend"/>. The bow, both hands, their elbows and the arrows go with it,
        /// so the grip and the string hand at the nock hold, and the arrow keeps its line and so its place on the sight
        /// (<see cref="ArrowOnSight"/>): only the string hand's anchor goes ahead or back with the bow. Given in the draw and the
        /// release (eased in and out over <see cref="BowArmStraightRate"/>) as the bow is raised to aim (all of it from
        /// <see cref="BowArmStraightRaised"/>), on every body, so both views show it. At the release the reference's bow hand
        /// goes ahead; a straight arm cannot, so the bow comes back by as much and the hand stays on the grip.
        /// </summary>
        private Vector3 StraightBowArm(BowPresentation bow,Vector3 wrist,float raised)
        {
            BowPush=0f;
            string state=_rangedTable.State;
            float gate=state=="draw" || state=="release" ? 1f : 0f;
            _bowArmGate=float.IsInfinity(_poseDt) ? gate : Mathf.MoveTowards(_bowArmGate,gate,Mathf.Max(0f,_poseDt)*BowArmStraightRate);
            BowArmStraight=Mathf.SmoothStep(0f,1f,_bowArmGate)*Mathf.SmoothStep(0f,1f,Mathf.Clamp01(raised/BowArmStraightRaised));
            if(BowArmStraight<=0f || _leftShoulder==null || _leftElbow==null || _left==null) return Vector3.zero;
            Vector3 shoulder=_leftShoulder.position;
            float upper=Vector3.Distance(shoulder,_leftElbow.position), lower=Vector3.Distance(_leftElbow.position,_left.position);
            float length=Mathf.Sqrt(upper*upper+lower*lower+2f*upper*lower*Mathf.Cos(AimBowArmBend*Mathf.Deg2Rad));
            Vector3 along=bow.ArrowOnStringRotation*Vector3.forward, v=wrist-shoulder;
            // |v + along d| = length, the root nearest the reference's hold.
            float b=Vector3.Dot(along,v), room=b*b-v.sqrMagnitude+length*length;
            float d=room>0f ? -b+Mathf.Sqrt(room) : -b;
            BowPush=Mathf.Clamp(d,-MostBowPush,MostBowPush)*BowArmStraight;
            return along*BowPush;
        }
        private Vector3 _eyeInHead; private bool _eyeKnown;
        // How far the weapon key's chest and head moved the eye above the pelvis since the last frame, in body space.
        // A walking strike lunges with them; the walk's eye steadying used to hold that back with the pelvis (10 cm
        // back and 3.5 cm down on a thrust, 14 Dec 2026).
        private Vector3 _stanceEyeStep, _stanceEyeAbove;
        private bool _stanceEyeBefore, _stanceEyeNow;
        private Vector3 EyeInBody() => Quaternion.Inverse(_body.rotation)*(_head.position+_head.rotation*_eyeInHead-_body.position);
        private void NextStanceEye() { _stanceEyeBefore=_stanceEyeNow; _stanceEyeNow=false; _stanceEyeStep=Vector3.zero; }
        private float _arrowShiftGoal, _arrowShiftShown;

        /// <summary>
        /// Moves the drawn bow sideways (along the view's right) until its arrow's line runs through the eyes' line of sight, so the
        /// nocked arrow points at the middle of the view: the centre of the screen in first person, whose camera stands at these
        /// eyes (owner, 8 Dec 2026: "shift the bow a little right so the nocked arrow points exactly at the centre of the screen,
        /// fix third person too"). The reference's hold put the arrow beside the line of sight. A line is drawn through the
        /// centre of a view exactly when it lies in one plane with the view's axis: the shift that puts it there is solved from
        /// the posed head's eyes (<see cref="BodyFirstPersonView.EyeInHead"/>), the view's heading and the arrow's line while the
        /// arrow is on the string and the solution is well conditioned (<see cref="ArrowSightCondition"/>), and kept from the last such
        /// frame otherwise (the shot, the bow coming down, the next arrow's pick); the shift shown follows it at
        /// <see cref="ArrowShiftRate"/> and is given as far as the bow is raised to aim (<see cref="BodyRangedMotion.BowRaised"/>), so
        /// it comes and goes with the raise. Every body gets it, so third person shows the same pose.
        /// </summary>
        private Vector3 ArrowOnSight(BowPresentation bow,float raised,bool onString)
        {
            ArrowShift=0f;
            if(!_eyeKnown || _head==null) return Vector3.zero;
            Quaternion view=(_frameCarried ? _givenFrame : _frame).Rotation;
            Vector3 sight=view*Vector3.forward, right=view*Vector3.right;
            if(onString && raised>0f)
            {
                Vector3 seeing=_head.position+_head.rotation*_eyeInHead;
                Vector3 nock=bow.transform.TransformPoint(bow.Nock), along=bow.ArrowOnStringRotation*Vector3.forward;
                Vector3 across=Vector3.Cross(along,sight);
                float turn=Vector3.Dot(right,across);
                // Along the sight the arrow is drawn through the centre wherever it is; nearly across the right, unsolvable.
                if(across.sqrMagnitude>1e-8f && Mathf.Abs(turn)>=ArrowSightCondition*across.magnitude)
                    _arrowShiftGoal=Mathf.Clamp(-Vector3.Dot(nock-seeing,across)/turn,-MostArrowShift,MostArrowShift);
            }
            _arrowShiftShown=float.IsInfinity(_poseDt) ? _arrowShiftGoal : Mathf.MoveTowards(_arrowShiftShown,_arrowShiftGoal,Mathf.Max(0f,_poseDt)*ArrowShiftRate);
            float s=(_arrowShiftShown-AimBowLeft)*Mathf.Clamp01(raised);
            ArrowShift=s;
            return right*s;
        }

        /// <summary>
        /// The bow's string hand bent finger by finger as the reference's (owner, 8 Dec 2026: "what is happening with the finger when
        /// shooting the bow?"): it used to close into the sword's fist (65, 85, 65 degrees on every finger) from the arrow's pick to
        /// the shot, and to drop back to the clip's open hand in one frame as the arrow left. The reference hooks the string with its
        /// index and middle fingers, ring and little curled into the palm, and opens them over a third of a second after the shot
        /// (BodyRangedMotion.StringFingers.cs, measured by Tools/DarkerReference/finger_keys.py). Each segment is turned from its own
        /// knuckle's line (wrist to knuckle, across the knuckle line) towards the palm by its joints' summed bend; blended in from the
        /// animated fingers by w. The thumb keeps its own.
        /// </summary>
        private void BendRightFingers(float[] bend,float w)
        {
            if(_right==null || _index==null || _little==null || _middle==null || w<=0f || bend==null || bend.Length<12) return;
            var before=new Quaternion[_fingers.Length];
            for(int i=0;i<_fingers.Length;i++) if(_fingers[i]!=null) before[i]=_fingers[i].localRotation;
            Vector3 k=KnuckleAxis;
            for(int finger=0;finger<4;finger++)
            {
                Transform knuckle=_fingers[finger*3];
                if(knuckle==null) continue;
                Vector3 along=Vector3.ProjectOnPlane(knuckle.position-_right.position,k);
                if(along.sqrMagnitude<1e-10f) continue;
                along.Normalize();
                Vector3 palm=Vector3.Cross(along,k).normalized;   // a right hand's palm side
                float sum=0f;
                for(int joint=0;joint<3;joint++)
                {
                    Transform bone=_fingers[finger*3+joint];
                    if(bone==null) break;
                    Transform next=joint<2 ? _fingers[finger*3+joint+1] : (bone.childCount>0 ? bone.GetChild(0) : null);
                    Remember(bone);
                    sum+=bend[finger*3+joint]*Mathf.Deg2Rad;
                    Vector3 current=next!=null ? next.position-bone.position : Vector3.zero;
                    if(current.sqrMagnitude<1e-10f)
                    {
                        // No tip bone (our rig ends at the distal bone): the end segment carries the previous segment's turn on
                        // (as CloseFist), then bends by its own joint across the knuckle line towards the palm.
                        if(joint==2)
                        {
                            bone.localRotation=Quaternion.identity;
                            bone.rotation=Quaternion.AngleAxis(bend[finger*3+joint],-k)*bone.rotation;
                        }
                        continue;
                    }
                    Vector3 wanted=along*Mathf.Cos(sum)+palm*Mathf.Sin(sum);
                    bone.rotation=Quaternion.FromToRotation(current,wanted)*bone.rotation;
                }
            }
            if(w<1f) for(int i=0;i<_fingers.Length;i++) if(_fingers[i]!=null) _fingers[i].localRotation=Quaternion.Slerp(before[i],_fingers[i].localRotation,w);
        }

        // The goat's-foot lever while a body reloads its crossbow: on the string, its handle in the right fist from 1.0 s (the
        // reference's hand reaches it then and draws from 1.3 s) until 2.4 s, when the hand lets go; shown 0.40-2.50 s.
        private void PoseGoatsFoot(Transform weapon,float at)
        {
            if(at<BodyRangedMotion.GoatsFootShown || at>=BodyRangedMotion.GoatsFootHidden) { CrossbowGoatsFoot.Hide(weapon); return; }
            var lever=CrossbowGoatsFoot.Ensure(weapon);
            float follow=at<2.40f ? Mathf.SmoothStep(0f,1f,(at-1.0f)/.2f) : -1f;
            Vector3 hand=RightGripPoint(out bool known);
            lever.Pose(BodyRangedMotion.CrossbowReloadPull(at),weapon.InverseTransformPoint(hand),known ? follow : 0f);
        }

        // The middle of the right fist's grip: four fifths from the wrist to the middle finger's base, 2.5 cm into the palm.
        private Vector3 RightGripPoint(out bool known)
        {
            known=_right!=null && _index!=null && _little!=null && _middle!=null;
            if(!known) return _right!=null ? _right.position : Vector3.zero;
            Vector3 k=(_index.position-_little.position).normalized;
            Vector3 f=Vector3.ProjectOnPlane(_middle.position-_right.position,k).normalized;
            Vector3 palm=Vector3.Cross(f,k).normalized;
            return Vector3.Lerp(_right.position,_middle.position,.8f)+palm*.025f;
        }

        /// <summary>Whether the right hand held the bow's string or arrows, or the crossbow, in the last ranged table pose.</summary>
        public bool RangedRightHolds { get; private set; }

        /// <summary>Closes one hand (0 right, 1 left) round the weapon, blended in from its animated fingers by w.</summary>
        private void KeyFist(int side,float w)
        {
            Transform hand=side==0 ? _right : _left, index=side==0 ? _index : _leftIndex, little=side==0 ? _little : _leftLittle, middle=side==0 ? _middle : _leftMiddle;
            Transform[] fingers=side==0 ? _fingers : _leftFingers;
            if(hand==null || index==null || little==null || middle==null || w<=0f) return;
            var before=new Quaternion[fingers.Length];
            for(int i=0;i<fingers.Length;i++) if(fingers[i]!=null) before[i]=fingers[i].localRotation;
            Vector3 k=(index.position-little.position).normalized;
            Vector3 f=Vector3.ProjectOnPlane(middle.position-hand.position,k).normalized;
            // A left hand's palm is on the other side of (fingers x knuckles) than a right hand's.
            Vector3 palm=side==0 ? Vector3.Cross(f,k).normalized : -Vector3.Cross(f,k).normalized;
            CloseFist(fingers,f,palm);
            if(w<1f) for(int i=0;i<fingers.Length;i++) if(fingers[i]!=null) fingers[i].localRotation=Quaternion.Slerp(before[i],fingers[i].localRotation,w);
        }

        // One arm to a key: the wrist to its place with the elbow towards the key's, then the hand turned so its fingers (wrist to
        // the middle finger's base) and its palm face as the key's. Blended in from the animated pose by w. `exact` (0-1) takes the
        // wrist all the way to a target the arm can reach, past the ease at the end of its reach (see ArmReach).
        /// <summary>
        /// How far (m) a key's elbow must stand off our shoulder-wrist line before its side of the line is taken as it is. Read
        /// from our shoulder (not the reference's: ours stands lower and further back) a near-straight arm's elbow can cross
        /// that line within a frame: after the crossbow's reload the string arm's upper arm turned 168 degrees in three frames
        /// (15 Dec 2026). Nearer the line the bend eases to the arm's natural side, down and out (RightElbowHint, LeftElbowHint).
        /// </summary>
        public const float ElbowSideSure=.05f;

        private Vector3 SureElbowSide(int side,Vector3 shoulder,Vector3 wrist,Vector3 elbowAt)
        {
            Vector3 line=wrist-shoulder, bend=elbowAt-shoulder;
            if(line.sqrMagnitude<1e-8f) return bend;
            Vector3 off=Vector3.ProjectOnPlane(bend,line.normalized);
            float d=off.magnitude;
            if(d>=ElbowSideSure) return bend;
            Vector3 natural=Vector3.ProjectOnPlane(HintFrame*(side==0 ? RightElbowHint : LeftElbowHint),line.normalized);
            if(natural.sqrMagnitude<1e-8f) return bend;
            return bend+natural.normalized*(ElbowSideSure-d);
        }

        private void KeyArm(int side,Vector3 wrist,Vector3 elbowAt,Vector3 fingers,Vector3 palm,float w,float exact=0f)
        {
            Transform shoulder=side==0 ? _rightShoulder : _leftShoulder, elbow=side==0 ? _rightElbow : _leftElbow, hand=side==0 ? _right : _left;
            if(shoulder==null || elbow==null || hand==null) return;
            Remember(shoulder); Remember(elbow); Remember(hand);
            Quaternion s0=shoulder.localRotation, e0=elbow.localRotation, h0=hand.localRotation;
            ReachArm(shoulder,elbow,hand,wrist,SureElbowSide(side,shoulder.position,wrist,elbowAt),exact);
            if(_anatomy!=null && _anatomy.HasHand(side))
            {
                Vector3 f=_anatomy.Middle[side].position-hand.position, across=_anatomy.Index[side].position-_anatomy.Little[side].position;
                Vector3 p=side==1 ? Vector3.Cross(f,across) : Vector3.Cross(across,f);
                if(f.sqrMagnitude>1e-8f && p.sqrMagnitude>1e-8f && fingers.sqrMagnitude>1e-8f && palm.sqrMagnitude>1e-8f)
                    hand.rotation=Quaternion.LookRotation(fingers,palm)*Quaternion.Inverse(Quaternion.LookRotation(f,p))*hand.rotation;
            }
            if(w<1f)
            {
                shoulder.localRotation=Quaternion.Slerp(s0,shoulder.localRotation,w);
                elbow.localRotation=Quaternion.Slerp(e0,elbow.localRotation,w);
                hand.localRotation=Quaternion.Slerp(h0,hand.localRotation,w);
            }
        }

        // ---- The whole body from a key's stance (BodySwordMotion.Stance) ---------------------------------------------------
        // The pelvis goes where the key has it and turns as the key turns it, the chest and the head turn as the key turns them
        // (the lower spine and the neck take half of each change), the legs reach the key's ankles with the knees towards the
        // key's knees and the feet turned as the key's. Every joint stays inside HumanJointRanges: a twist, bend or lean the
        // spine or the neck cannot take is left out, a knee bends at most KneeMostBent, a thigh turns at most the hip's roll.
        // While the body walks or runs the legs and the pelvis keep the gait (StanceWeight); the trunk and the head still turn.

        private bool _standing=true;
        private float _stanceWeight=1f;
        /// <summary>Speed (1/s) at which the keyed legs give way to a gait and come back when the body stops.</summary>
        public const float StanceRate=6f;
        /// <summary>Whether the body stands (its legs may take the measured stance) or walks or runs (they keep the gait).</summary>
        public void PresentStance(bool standing) => _standing=standing;
        /// <summary>How far the legs and the pelvis follow the measured stance now (0 walking, 1 standing).</summary>
        public float StanceWeight => _stanceWeight;

        private void PoseStance(in BodySwordMotion.Stance s,float w)
        {
            // The first gait sample still belongs to the old clip. Blend timed
            // poses in either mode. PoseNow() passes infinity for a single key.
            _stanceWeight = Mathf.MoveTowards(_stanceWeight, _standing ? 1f : 0f, _poseDt * StanceRate);
            Quaternion body=_body.rotation; Vector3 root=_body.position;
            float scale=_anatomy.RestHipsHeight>.1f ? _anatomy.RestHipsHeight/BodySwordMotion.ReferencePelvisHeight : 1f;
            // An armed walking body keeps the feet supplied by its gait even when this
            // presentation has not received a separate standing request.
            float stance = Mathf.Min(_stanceWeight, 1f - _walkWeight);
            if (_mainId == "ember_rapier") stance = Mathf.SmoothStep(0f, 1f, stance);
            float legs = w * stance * (1f - _lateralWeight);
            // Where the feet stood before the pelvis moves: a walking body keeps its gait's feet.
            Vector3 ankleL=_leftFoot!=null ? _leftFoot.position : Vector3.zero, ankleR=_rightFoot!=null ? _rightFoot.position : Vector3.zero;
            Vector3 kneeL=_leftLowerLeg!=null ? _leftLowerLeg.position : Vector3.zero, kneeR=_rightLowerLeg!=null ? _rightLowerLeg.position : Vector3.zero;
            Quaternion footL=_leftFoot!=null ? _leftFoot.rotation : Quaternion.identity, footR=_rightFoot!=null ? _rightFoot.rotation : Quaternion.identity;
            if(_hips!=null && legs>0f)
            {
                // The key places the hip joints' midpoint (the reference pelvis bone sits on them; a rig's hips bone may not).
                Remember(_hips);
                _hips.rotation=Quaternion.Slerp(_hips.rotation,body*s.PelvisTurn*_anatomy.HipsRest,legs);
                Vector3 joints=_leftUpperLeg!=null && _rightUpperLeg!=null ? (_leftUpperLeg.position+_rightUpperLeg.position)*.5f : _hips.position;
                Vector3 wanted=root+body*(s.Pelvis*scale)-(joints-_hips.position);
                _hips.position=Vector3.Lerp(_hips.position,wanted,legs);
            }
            // The chest: its key turn, inside the spine's twist, bend and sideways ranges from the pelvis.
            Transform chest=_anatomy.Chest;
            if(chest!=null && chest!=_hips)
            {
                Quaternion pelvis=_anatomy.PelvisFrame;
                Quaternion chestTurn = s.ChestTurn;
                Quaternion keyed=InsideRanges(pelvis,body*chestTurn,HumanJointRanges.Motion.SpineTwist,HumanJointRanges.Motion.SpineBend,HumanJointRanges.Motion.SpineSide,KeyTrunkBack);
                // A measured key's chest on our rest chest (BodySwordMotion.ReferenceChestRest). The fix is the chest bone's alone:
                // shared with the lower spine it tipped that back 3-4.5 degrees (the reference's stands upright) and carried the
                // shoulders and the head back with it.
                Quaternion wanted=keyed;
                if(s.RestFix>0f)
                    wanted=InsideRanges(pelvis,body*chestTurn*Quaternion.Slerp(Quaternion.identity,BodySwordMotion.ReferenceChestRest,s.RestFix),
                        HumanJointRanges.Motion.SpineTwist,HumanJointRanges.Motion.SpineBend,HumanJointRanges.Motion.SpineSide,KeyTrunkBack);
                Quaternion target=Quaternion.Slerp(_anatomy.ChestFrame,wanted,w)*_anatomy.ChestRest;
                Transform lower=_lowerSpine!=null && _lowerSpine!=chest && _lowerSpine!=_hips ? _lowerSpine : null;
                if(lower!=null)
                {
                    Remember(lower);
                    Quaternion shared=Quaternion.Slerp(_anatomy.ChestFrame,keyed,w)*_anatomy.ChestRest;
                    lower.rotation=Quaternion.Slerp(Quaternion.identity,shared*Quaternion.Inverse(chest.rotation),.5f)*lower.rotation;
                }
                Remember(chest); chest.rotation=target;
            }
            // The head: its key turn, inside the neck's ranges from the chest; the neck bone takes half of the change.
            Transform head=_anatomy.Head;
            if(head!=null && _anatomy.Chest!=null)
            {
                Quaternion wanted=InsideRanges(_anatomy.ChestFrame,body*s.HeadTurn,HumanJointRanges.Motion.NeckTurn,HumanJointRanges.Motion.NeckBend,HumanJointRanges.Motion.NeckSide);
                Quaternion now=head.rotation*Quaternion.Inverse(_anatomy.HeadRest);
                Quaternion target=Quaternion.Slerp(now,wanted,w)*_anatomy.HeadRest;
                if(_neck!=null && _neck!=head)
                {
                    Remember(_neck);
                    _neck.rotation=Quaternion.Slerp(Quaternion.identity,target*Quaternion.Inverse(head.rotation),.5f)*_neck.rotation;
                }
                Remember(head); head.rotation=target;
            }
            if(_eyeKnown && _head!=null && _body!=null && _hips!=null)
            {
                // The eye above the pelvis as the key's chest and head place it. The walk's eye steadying follows a strike's
                // change of it at once and keeps filtering only the gait's own motion. Measured from the chest instead, it
                // missed the lunge of the spine below the chest (eye 5.75 cm per frame squared sideways in a walking thrust).
                Vector3 above=EyeInBody()-Quaternion.Inverse(_body.rotation)*(_hips.position-_body.position);
                if(_stanceEyeBefore) _stanceEyeStep+=above-_stanceEyeAbove;
                _stanceEyeAbove=above; _stanceEyeNow=true;
            }
            // The lateral gait already solved the planted ankle and level sole. Reaching
            // to that same ankle from the weapon layer would pitch the toes back into the floor.
            if (_lateralWeight >= 1f) return;
            // The legs: to the key's ankles and knees, or back to where the gait had them.
            Vector3 Blend(Vector3 now,Vector3 key) => Vector3.Lerp(now,root+body*(key*scale),legs);
            // An ankle as far above the body's own rest ankle as the reference's is above its rest ankle.
            Vector3 Ankle(Vector3 now,Vector3 key,int side)
            {
                Vector3 local=key*scale; local.y=(key.y-BodySwordMotion.ReferenceAnkleHeight)*scale+_anatomy.RestAnkleHeight[side];
                return Vector3.Lerp(now,root+body*local,legs);
            }
            StanceLeg(1,_leftUpperLeg,_leftLowerLeg,_leftFoot,Ankle(ankleL,s.AnkleL,1),Blend(kneeL,s.KneeL),Quaternion.Slerp(footL,body*s.FootTurnL*_anatomy.FootRest[1],legs));
            StanceLeg(0,_rightUpperLeg,_rightLowerLeg,_rightFoot,Ankle(ankleR,s.AnkleR,0),Blend(kneeR,s.KneeR),Quaternion.Slerp(footR,body*s.FootTurnR*_anatomy.FootRest[0],legs));
        }

        // A turn of a body part (world, its body frame) brought inside the yaw / bend / sideways ranges of the joint below it,
        // read as HumanJointRanges reads them (relative to the parent frame): what lies beyond a range is turned back.
        // bendLeast, when given, raises the bend range's lower end (degrees, before the margin).
        private static Quaternion InsideRanges(Quaternion parent,Quaternion turn,HumanJointRanges.Motion yaw,HumanJointRanges.Motion bend,HumanJointRanges.Motion side,float bendLeast=float.NegativeInfinity)
        {
            Quaternion relative=Quaternion.Inverse(parent)*turn;
            for(int pass=0;pass<3;pass++)
            {
                Vector3 ahead=relative*Vector3.forward, up=relative*Vector3.up;
                float y=Mathf.Atan2(ahead.x,ahead.z)*Mathf.Rad2Deg, b=Mathf.Atan2(up.z,up.y)*Mathf.Rad2Deg, sd=Mathf.Atan2(up.x,up.y)*Mathf.Rad2Deg;
                float oy=Over(y,yaw), ob=Over(b,bend,bendLeast), os=Over(sd,side);
                if(oy==0f && ob==0f && os==0f) break;
                // Undo the excess about the parent's own axes: yaw about up, bend about right (+ forward), sideways about ahead (+ right).
                relative=Quaternion.AngleAxis(-oy,Vector3.up)*Quaternion.AngleAxis(-ob,Vector3.right)*Quaternion.AngleAxis(os,Vector3.forward)*relative;
            }
            return parent*relative;
        }

        private static float Over(float value,HumanJointRanges.Motion motion,float least=float.NegativeInfinity)
        {
            HumanJointRanges.Range r=HumanJointRanges.For(motion);
            float max=r.Max-RangeMargin, min=Mathf.Max(r.Min,least)+RangeMargin;
            return value>max ? value-max : value<min ? value-min : 0f;
        }

        // One leg to an ankle with the knee towards a point (two-bone reach, the knee bent at most KneeMostBent); a thigh turned
        // past the hip's roll range swings its knee back about the hip-ankle line; the foot turned as given, inside the ankle's range.
        private void StanceLeg(int side,Transform upper,Transform lower,Transform foot,Vector3 ankle,Vector3 kneeToward,Quaternion footTurn,float? stairSoftness=null)
        {
            if(upper==null || lower==null || foot==null) return;
            Remember(upper); Remember(lower); Remember(foot);
            Vector3 hip=upper.position;
            float thigh=_anatomy.ThighLength[side], shin=_anatomy.ShinLength[side];
            if(thigh<1e-4f || shin<1e-4f) { thigh=Vector3.Distance(hip,lower.position); shin=Vector3.Distance(lower.position,foot.position); }
            Vector3 toward=ankle-hip; float distance=toward.magnitude;
            if(distance<1e-4f) return;
            toward/=distance;
            float reach=Mathf.Clamp(distance,ShortestReach(thigh,shin,KneeMostBent),thigh+shin-.001f);
            Vector3 bend=Vector3.ProjectOnPlane(kneeToward-hip,toward);
            if(bend.sqrMagnitude<1e-6f) bend=Vector3.ProjectOnPlane(_body.forward,toward);
            bend.Normalize();
            float along, height;
            if (stairSoftness.HasValue && TryTreadSolution(side, upper, lower, foot, hip+toward*reach,
                hip+bend, stairSoftness.Value, out var kneePoint, out var anklePoint))
            {
                // Keep the solved triangle, letting the existing hip-roll guard
                // rotate its bend plane without a second solve or a second writer.
                reach = Vector3.Dot(anklePoint - hip, toward);
                along = Vector3.Dot(kneePoint - hip, toward);
                height = Vector3.Dot(kneePoint - hip, bend);
            }
            else
            {
                along=(thigh*thigh+reach*reach-shin*shin)/(2f*reach);
                height=Mathf.Sqrt(Mathf.Max(0f,thigh*thigh-along*along));
            }
            HumanJointRanges.Range roll=HumanJointRanges.For(HumanJointRanges.Motion.HipRoll);
            for(int pass=0;pass<3;pass++)
            {
                Vector3 knee=hip+toward*along+bend*height;
                upper.rotation=Quaternion.FromToRotation(lower.position-hip,knee-hip)*upper.rotation;
                lower.rotation=Quaternion.FromToRotation(foot.position-lower.position,hip+toward*reach-lower.position)*lower.rotation;
                foot.rotation=footTurn;
                HumanJointRanges.Measure(_anatomy,_readings);
                // The turn read from the knee's hinge at any bend, its excess taken back in full from BentEnough on and less
                // and less below it: a straight leg's turn is read from its foot, which the knee's swing does not change, and
                // switching between the two readings at BentEnough swung the knee 30 degrees within a frame (owner, 7 Dec 2026:
                // the crossbow reload's right knee jumped 4 cm at 2.2 s and back at 2.57 s).
                float r=HumanJointRanges.HipRollAtHinge(_anatomy,side);
                if(float.IsNaN(r)) break;
                float over=r>roll.Max-RangeMargin ? r-(roll.Max-RangeMargin) : r<roll.Min+RangeMargin ? r-(roll.Min+RangeMargin) : 0f;
                float kneeBend=_readings[HumanJointRanges.Slot(HumanJointRanges.Motion.Knee,side)];
                over*=float.IsNaN(kneeBend) ? 0f : Mathf.SmoothStep(0f,1f,(kneeBend-.5f*HumanJointRanges.BentEnough)/(.5f*HumanJointRanges.BentEnough));
                if(Mathf.Abs(over)<.5f) break;
                // + roll is the thigh turned inward: the right knee swings back out about the hip-ankle line (+ about it for the right).
                bend=Quaternion.AngleAxis(side==0 ? -over : over,toward)*bend;
            }
            // The ankle: the angle between the shin and the toes (HumanJointRanges' Ankle) kept inside its range, eased into its
            // ends (EaseIntoRange) as the wrist's and the forearm's are, by turning the foot in the plane of the shin and the
            // toes. It was clamped (a stop at the end of the range within a frame), about the shin x up: an axis that is none for
            // an upright shin. Pitching about the foot's own side axis instead turned the guard's right toes 6 degrees further
            // from the reference's heading (7 Dec 2026), so the plane stays.
            Vector3 shinNow=foot.position-lower.position, toesNow=foot.rotation*Quaternion.Inverse(_anatomy.FootRest[side])*Vector3.forward;
            Vector3 hinge=Vector3.Cross(shinNow,toesNow);
            if(hinge.sqrMagnitude>1e-8f)
            {
                HumanJointRanges.Range ankleRange=HumanJointRanges.For(HumanJointRanges.Motion.Ankle);
                float angle=Vector3.Angle(shinNow,toesNow), ankleAngle=angle-_anatomy.RestAnkle[side];
                float o=ankleAngle-EaseIntoRange(ankleAngle,ankleRange.Min+RangeMargin,ankleRange.Max-RangeMargin);
                if(Mathf.Abs(o)>1e-3f)
                {
                    Vector3 toesTo=Quaternion.AngleAxis(angle-o,hinge.normalized)*shinNow.normalized;
                    foot.rotation=Quaternion.FromToRotation(toesNow,toesTo)*foot.rotation;
                }
            }
        }

        private struct PlantedLeg { public Transform Upper,Lower,Foot; public Quaternion UpperTurn,LowerTurn,FootTurn; public Vector3 Knee,Ankle; }

        private static PlantedLeg Plant(Transform upper,Transform lower,Transform foot) => new PlantedLeg
        {
            Upper=upper, Lower=lower, Foot=foot,
            UpperTurn=upper!=null ? upper.rotation : Quaternion.identity, LowerTurn=lower!=null ? lower.rotation : Quaternion.identity,
            FootTurn=foot!=null ? foot.rotation : Quaternion.identity,
            Knee=lower!=null ? lower.position : Vector3.zero, Ankle=foot!=null ? foot.position : Vector3.zero,
        };

        // The pelvis turns about the vertical; the legs keep their own turn and the feet stay where they stood (two-bone reach).
        // A thigh turned past the hip's range brings its foot round on the spot (the leg pivots about the ankle).
        private void TurnHips(float yaw)
        {
            if(_hips==null || Mathf.Abs(yaw)<.01f) return;
            PlantedLeg left=Plant(_leftUpperLeg,_leftLowerLeg,_leftFoot), right=Plant(_rightUpperLeg,_rightLowerLeg,_rightFoot);
            Remember(_hips);
            _hips.rotation=Quaternion.AngleAxis(yaw,_body.up)*_hips.rotation;
            KeepFoot(left); KeepFoot(right);
            if(_anatomy==null) return;
            PivotFoot(ref right,0); PivotFoot(ref left,1);
        }

        private void PivotFoot(ref PlantedLeg leg,int side)
        {
            if(leg.Upper==null || leg.Lower==null || leg.Foot==null) return;
            HumanJointRanges.Range range=HumanJointRanges.For(HumanJointRanges.Motion.HipRoll);
            for(int pass=0;pass<3;pass++)
            {
                HumanJointRanges.Measure(_anatomy,_readings);
                float roll=_readings[HumanJointRanges.Slot(HumanJointRanges.Motion.HipRoll,side)];
                if(float.IsNaN(roll)) return;
                float over=roll>range.Max-RangeMargin ? roll-(range.Max-RangeMargin) : roll<range.Min+RangeMargin ? roll-(range.Min+RangeMargin) : 0f;
                if(Mathf.Abs(over)<.5f) return;
                // + roll is the thigh turned inward: the right foot turns out to the right (+ about up), the left to the left.
                Quaternion turn=Quaternion.AngleAxis(side==0 ? over : -over,_body.up);
                leg.UpperTurn=turn*leg.UpperTurn; leg.LowerTurn=turn*leg.LowerTurn; leg.FootTurn=turn*leg.FootTurn;
                leg.Knee=leg.Ankle+turn*(leg.Knee-leg.Ankle);
                KeepFoot(leg);
            }
        }

        private void KeepFoot(in PlantedLeg leg)
        {
            if(leg.Upper==null || leg.Lower==null || leg.Foot==null) return;
            Remember(leg.Upper); Remember(leg.Lower); Remember(leg.Foot);
            leg.Upper.rotation=leg.UpperTurn; leg.Lower.rotation=leg.LowerTurn;
            Vector3 hip=leg.Upper.position;
            float thigh=Vector3.Distance(hip,leg.Lower.position), shin=Vector3.Distance(leg.Lower.position,leg.Foot.position);
            Vector3 toward=leg.Ankle-hip; float distance=toward.magnitude;
            if(distance>1e-4f && thigh>1e-4f && shin>1e-4f)
            {
                toward/=distance;
                float reach=Mathf.Clamp(distance,ShortestReach(thigh,shin,KneeMostBent),thigh+shin-.001f);
                float along=(thigh*thigh+reach*reach-shin*shin)/(2f*reach);
                Vector3 bend=Vector3.ProjectOnPlane(leg.Knee-hip,toward);
                if(bend.sqrMagnitude<1e-6f) bend=Vector3.ProjectOnPlane(_body.forward,toward);
                Vector3 knee=hip+toward*along+bend.normalized*Mathf.Sqrt(Mathf.Max(0f,thigh*thigh-along*along));
                leg.Upper.rotation=Quaternion.FromToRotation(leg.Lower.position-hip,knee-hip)*leg.Upper.rotation;
                leg.Lower.rotation=Quaternion.FromToRotation(leg.Foot.position-leg.Lower.position,hip+toward*reach-leg.Lower.position)*leg.Lower.rotation;
            }
            leg.Foot.rotation=leg.FootTurn;
        }

        // The shoulder girdle of a body: the chest turns with the weapon hand (the head keeps looking where it looked) and the
        // weapon shoulder swings towards the hand's target. See SwingMotion.GirdleYaw.
        private void TurnGirdle(Vector3 hand,float weight)
        {
            if(weight<=0f) return;
            TurnChest(SwingMotion.GirdleYaw(Quaternion.Inverse(_frame.Rotation)*(hand-_frame.Eye))*weight);
            if(_rightClavicle!=null) { Remember(_rightClavicle); SwingMotion.SwingClavicle(_rightClavicle,_rightShoulder,hand,weight,ChestNow); }
        }

        private void TurnChest(float yaw)
        {
            if(_spine==null || Mathf.Abs(yaw)<.01f) return;
            // A trunk leaning towards the view turns about its own leaning axis (about the world's up it would bend sideways).
            Quaternion turn=Quaternion.AngleAxis(yaw,_frameCarried ? _frame.Rotation*Vector3.up : _body.up);
            Remember(_spine);
            _spine.rotation=turn*_spine.rotation;
            if(_neck!=null) { Remember(_neck); _neck.rotation=Quaternion.Inverse(turn)*_neck.rotation; }
        }

        /// <summary>How far below the main fist the second hand holds a two-handed weapon (metres along the handle).</summary>
        public const float SecondHandBelow=.15f;

        // The second hand closes round the handle at `point`. Its knuckle line lies along the handle (index towards the blade), its
        // fingers continue its own forearm (a straight wrist) and the handle runs through the fist. It used to be only a wrist
        // moved next to the handle, hand open and unturned (user, 26 Nov 2026: "the left hand looks very bad").
        private void GripSecondHand(Vector3 point,Vector3 handle)
        {
            Vector3 hint=HintFrame*LeftElbowHint;
            if(_leftMiddle==null) { ReachArm(_leftShoulder,_leftElbow,_left,point,hint); return; }
            Vector3 wristTarget=point, fingers=Vector3.zero;
            for(int pass=0;pass<3;pass++)
            {
                ReachArm(_leftShoulder,_leftElbow,_left,wristTarget,hint);
                fingers=SecondHandFingers(_left.position-_leftElbow.position,handle);
                Vector3 nowK=(_leftIndex.position-_leftLittle.position).normalized;
                Vector3 nowF=Vector3.ProjectOnPlane(_leftMiddle.position-_left.position,nowK);
                if(nowF.sqrMagnitude<1e-8f) return;
                _left.rotation=Quaternion.LookRotation(handle,fingers)*Quaternion.Inverse(Quaternion.LookRotation(nowK,nowF.normalized))*_left.rotation;
                // A left hand's palm is on the other side of (fingers x knuckles) than a right hand's.
                Vector3 palm=-Vector3.Cross(fingers,handle).normalized;
                float reach=Vector3.Distance(_left.position,_leftMiddle.position)*.8f;
                wristTarget=point-(fingers*reach+palm*.025f);
            }
            _secondFingers=Quaternion.Inverse(HintFrame)*fingers; _secondSet=true;
            Vector3 k=(_leftIndex.position-_leftLittle.position).normalized;
            Vector3 f=Vector3.ProjectOnPlane(_leftMiddle.position-_left.position,k).normalized;
            CloseFist(_leftFingers,f,-Vector3.Cross(f,k).normalized);
        }

        private Vector3 _secondFingers; private bool _secondSet;   // the second hand's fingers about the handle, in the body's space

        // The second hand's fingers about the handle: as near its forearm's line as a straight wrist puts them, but a fist round a
        // handle cannot roll over it in a frame (owner, 6 Dec 2026: no jerk in any attack; the great sword's left hand turned
        // 176 degrees in 1/60 s when its forearm passed along the handle and the forearm's side of the handle changed). The
        // roll is kept unless the wrist would bend more by keeping it than TwistKeep of the roll it saves, and turns at most
        // TwistRate.
        private Vector3 SecondHandFingers(Vector3 forearm,Vector3 handle)
        {
            Vector3 wanted=Vector3.ProjectOnPlane(forearm,handle);
            float sin=forearm.sqrMagnitude>1e-8f ? Mathf.Clamp01(wanted.magnitude/forearm.magnitude) : 0f;
            Vector3 kept=_secondSet ? Vector3.ProjectOnPlane(HintFrame*_secondFingers,handle) : Vector3.zero;
            if(kept.sqrMagnitude<1e-8f)
                return wanted.sqrMagnitude>1e-8f ? wanted.normalized : Vector3.ProjectOnPlane(_body.forward,handle).normalized;
            kept.Normalize();
            if(wanted.sqrMagnitude<1e-8f) return kept;
            float roll=Vector3.SignedAngle(kept,wanted,handle), chosen=roll, best=float.MaxValue;
            // A roll r short of the wanted one bends the wrist acos(sin*cos r) off its forearm.
            for(int i=0;i<=12;i++)
            {
                float r=roll*i/12f;
                float score=Mathf.Acos(Mathf.Clamp(sin*Mathf.Cos((roll-r)*Mathf.Deg2Rad),-1f,1f))*Mathf.Rad2Deg+TwistKeep*Mathf.Abs(r);
                if(score<best) { best=score; chosen=r; }
            }
            float step=float.IsInfinity(_poseDt) ? chosen : Mathf.Clamp(chosen,-_poseDt*TwistRate,_poseDt*TwistRate);
            return Quaternion.AngleAxis(step,handle)*kept;
        }

        /// <summary>An archer stands side-on to the target: the chest turns this far (degrees) with the bow raised.</summary>
        public const float BowStanceYaw=32f;

        /// <summary>Carries the fist's centre towards <paramref name="grip"/> (as far as <paramref name="reach"/> of the arm allows) with the blade along <paramref name="blade"/>.</summary>
        private void CarryTo(Vector3 grip,Vector3 blade,float reach) => CarryTo(grip,blade,reach,null);

        // The chest's frame as it stands now (right, up, forward), for the collar bones.
        private Quaternion ChestNow => (_anatomy!=null ? _anatomy.ChestFrame : _body.rotation)*_leanFix;

        /// <summary>How much a degree of the elbow away from a key pose's elbow weighs against a degree of the blade off its direction.</summary>
        public const float ElbowPull=1f;

        /// <summary>
        /// How far (metres) the reference's elbow stands off its own shoulder-grip line before its swing about that line is held in
        /// full: with the arm all but straight (the end of a cut, a thrust: 3 to 7 cm) the swing is barely shown and pulls less.
        /// The key's elbow read from our shoulder instead swung 130 degrees and back in the second cut's wind-up (our shoulder is
        /// not the reference's, which rises 16 cm there; owner, 7 Dec 2026: no jerk anywhere).
        /// </summary>
        public const float ElbowSure=.1f;

        /// <summary>
        /// As <see cref="CarryTo(Vector3,Vector3,float)"/>; with <paramref name="elbowWanted"/> (a measured key's elbow, world) the
        /// elbow may swing all the way round the shoulder-wrist line and is drawn towards that elbow. The wrist, the forearm and the
        /// upper arm stay inside their ranges either way: what they cannot give of the blade's direction is left out.
        /// </summary>
        private void CarryTo(Vector3 grip,Vector3 blade,float reach,Vector3? elbowWanted) => CarryTo(grip,blade,reach,elbowWanted,Vector3.zero,Vector3.zero);

        /// <summary>
        /// As above, with the key's own hand (<paramref name="handFingers"/>, <paramref name="handPalm"/>: the reference's sword
        /// hand, world): the hand is turned as near it as holds the blade along <paramref name="blade"/>, the forearm, the wrist's
        /// bend and its sideways bend each inside their ranges (see <see cref="SolveWrist"/>). With <paramref name="keyShoulder"/>
        /// (the reference's shoulder, world) the elbow's swing is read on the reference's own arm (see <see cref="ElbowSure"/>).
        /// </summary>
        private void CarryTo(Vector3 grip,Vector3 blade,float reach,Vector3? elbowWanted,Vector3 handFingers,Vector3 handPalm,Vector3? keyShoulder=null,bool keepOffHead=false)
        {
            _handKeyed=false;
            if(handFingers.sqrMagnitude>1e-6f && handPalm.sqrMagnitude>1e-6f)
            {
                // The key's hand in our hand's terms (fingers, knuckle line from the little finger to the index, palm side
                // fingers x knuckles); the reference's palm normal is knuckles x fingers. Our fist holds the blade at its own lean
                // (BladeInHand, the reference's 13 degrees from it): the key's hand turned the least that brings our blade onto the key's.
                Vector3 keyF=handFingers.normalized, keyK=Vector3.Cross(keyF,handPalm.normalized);
                if(keyK.sqrMagnitude>1e-6f)
                {
                    keyK.Normalize();
                    Quaternion onto=Quaternion.FromToRotation(BladeInHand(keyK,keyF,GripCant),blade.normalized);
                    _keyFingers=onto*keyF; _keyKnuckles=onto*keyK; _handKeyed=true;
                }
            }
            Vector3 shoulder=_rightShoulder.position;
            float arm=Vector3.Distance(shoulder,_rightElbow.position)+Vector3.Distance(_rightElbow.position,_right.position);
            Vector3 toward=grip-shoulder;
            float distance=toward.magnitude;
            Vector3 target=distance>1e-4f ? shoulder+toward/distance*EaseUnder(distance,arm*reach,ArmReachEase) : grip;
            float upper=Vector3.Distance(shoulder,_rightElbow.position), lower=Vector3.Distance(_rightElbow.position,_right.position);

            // Where the fist's centre sits from the wrist, in the hand's own frame (fingers, knuckle line, palm).
            Vector3 middleFromWrist=_middle.position-_right.position;
            Vector3 k=KnuckleAxis, f=Vector3.ProjectOnPlane(middleFromWrist,k).normalized, n=Vector3.Cross(f,k);
            Vector3 offset=PalmCentre-_right.position;
            Vector3 palm=new Vector3(Vector3.Dot(offset,f),Vector3.Dot(offset,k),Vector3.Dot(offset,n));
            _keyWristSideOffset=0f;
            if(_handKeyed && _anatomy!=null && _anatomy.HasHand(0) && !float.IsNaN(_anatomy.RestWristSide[0]))
            {
                // HumanJointRanges reads the middle knuckle's actual direction and subtracts the avatar's neutral.
                // The solver poses the perpendicular direction so it can also keep the fist's centre on the grip.
                float middleSide=Mathf.Atan2(Vector3.Dot(middleFromWrist,k),Vector3.Dot(middleFromWrist,f))*Mathf.Rad2Deg;
                _keyWristSideOffset=Mathf.DeltaAngle(_anatomy.RestWristSide[0],middleSide);
            }

            // The elbow's swing about the shoulder-wrist line is free: take the one that asks least of the forearm and the wrist
            // (and, for a key pose, keeps the elbow nearest the key's). The upper arm's own turn is read on the chest.
            Quaternion chest=ChestNow;
            Vector3 hint=HintFrame*RightElbowHint, outward=chest*Vector3.right;
            _solveUp=chest*Vector3.up;
            Vector3 wantedBend=Vector3.zero;
            bool keyed=elbowWanted.HasValue;
            float pull=1f;
            if(keyed)
            {
                // The key's elbow off its own shoulder-grip line, turned onto ours (the least turn from the one line to the other).
                Vector3 line=(target-shoulder).normalized;
                if(keyShoulder.HasValue && (grip-keyShoulder.Value).sqrMagnitude>1e-6f)
                {
                    Vector3 keyLine=(grip-keyShoulder.Value).normalized;
                    wantedBend=Quaternion.FromToRotation(keyLine,line)*Vector3.ProjectOnPlane(elbowWanted.Value-keyShoulder.Value,keyLine);
                    pull=Mathf.SmoothStep(0f,1f,wantedBend.magnitude/ElbowSure);
                }
                else wantedBend=Vector3.ProjectOnPlane(elbowWanted.Value-shoulder,line);
                keyed=wantedBend.sqrMagnitude>1e-6f;
            }
            float effort=keyed ? 0f : SwingEffort;
            float bestCost=float.MaxValue; Vector3 bestBend=Vector3.zero;
            int count=keyed ? 36 : 18, bestAt=0; float first=keyed ? -180f : -90f;
            // A key pose's elbow is searched near where it is shown (SwivelWindow either way), not round the whole circle: the
            // second cut's wind-up asks the forearm for 125 degrees of turn, and the best elbow over the circle flipped from 40 to
            // 160 degrees and back; the elbow then swung 120 degrees at SwivelRate and back (owner, 7 Dec 2026: no jerk anywhere).
            Vector3 searchLine=(target-shoulder).sqrMagnitude>1e-8f ? (target-shoulder).normalized : _body.forward;
            Vector3 hintFlat=Vector3.ProjectOnPlane(hint,searchLine), shownFlat=keyed && _swivelSet ? Vector3.ProjectOnPlane(HintFrame*_elbowDir,searchLine) : Vector3.zero;
            bool local=hintFlat.sqrMagnitude>1e-6f && shownFlat.sqrMagnitude>1e-6f;
            float shownSwing=local ? Vector3.SignedAngle(hintFlat,shownFlat,searchLine) : 0f;
            for(int i=0;i<=count;i++)
            {
                float swing=first+i*10f;
                if(local && Mathf.Abs(Mathf.DeltaAngle(swing,shownSwing))>SwivelWindow) { _swingCost[i]=float.MaxValue; continue; }
                float cost=SolveWrist(shoulder,target,upper,lower,hint,outward,swing,blade,out _,out _,out Vector3 swungBend,out _,effort);
                if(keyed) { float off=Vector3.Angle(swungBend,wantedBend); cost+=ElbowPull*pull*off*off; }
                _swingCost[i]=cost;
                if(cost<bestCost) { bestCost=cost; bestBend=swungBend; bestAt=i; }
            }
            // Between the 10-degree samples: the vertex of the parabola through the best one and its neighbours, so the best elbow
            // moves smoothly rather than in 10-degree steps (the thrust's recovery stepped and stopped by turns at 0.97 s).
            int before=bestAt-1, after=bestAt+1;
            if(keyed) { if(before<0) before=count-1; if(after>count) after=1; }
            if(before>=0 && after<=count)
            {
                float lo=_swingCost[before], mid=_swingCost[bestAt], hi=_swingCost[after], curve=lo-2f*mid+hi;
                if(curve>1e-6f && lo<float.MaxValue && hi<float.MaxValue)
                {
                    float shift=Mathf.Clamp(.5f*(lo-hi)/curve,-.5f,.5f);
                    if(Mathf.Abs(shift)>.01f)
                        SolveWrist(shoulder,target,upper,lower,hint,outward,first+(bestAt+shift)*10f,blade,out _,out _,out bestBend,out _,effort);
                }
            }
            // The elbow's own direction about the shoulder-wrist line is kept from frame to frame and swings towards the best one
            // at most SwivelRate. A swing angle counted from the hint jumped when that line passed near the hint (owner, 6 Dec
            // 2026: the riposte's grip beside the shoulder threw the elbow 16 cm forward and back in two frames).
            Vector3 lineDir=distance>1e-4f ? toward/distance : _body.forward;
            if(bestBend.sqrMagnitude<1e-6f) bestBend=Vector3.ProjectOnPlane(hint,lineDir).normalized;
            Vector3 shownBend=_swivelSet ? Vector3.ProjectOnPlane(HintFrame*_elbowDir,lineDir) : Vector3.zero;
            if(shownBend.sqrMagnitude<1e-6f) shownBend=bestBend;
            else
            {
                shownBend.Normalize();
                float swivel=Vector3.SignedAngle(shownBend,bestBend,lineDir);
                shownBend=Quaternion.AngleAxis(Mathf.Clamp(swivel,-_poseDt*SwivelRate,_poseDt*SwivelRate),lineDir)*shownBend;
            }
            if(shownBend.sqrMagnitude>1e-6f) { _elbowDir=Quaternion.Inverse(HintFrame)*shownBend; _swivelSet=true; }

            Vector3 wristTarget=target, fingers=f, knuckles=k, bend=hint; float twist=0f;
            // The wrist goes where the fist's centre lands on the target, and the hand is turned for the forearm it is drawn on:
            // the last pass's wrist is the one the arm reaches to. Turning the hand for one forearm and drawing another let the
            // wrist's sideways bend drift 15 degrees after the thrust had stopped (owner, 6 Dec 2026: the sword jerked at the end of
            // the thrust; the reference's blade stays still there).
            for(int pass=0;pass<3;pass++)
            {
                SolveWrist(shoulder,wristTarget,upper,lower,_swivelSet ? HintFrame*_elbowDir : hint,outward,0f,blade,out fingers,out knuckles,out bend,out twist,effort,final:true);
                if(pass==2) break;
                Vector3 normal=Vector3.Cross(fingers,knuckles);
                wristTarget=target-(fingers*palm.x+knuckles*palm.y+normal*palm.z);
            }
            // With keepOffHead the weapon as this hand will hold it is kept off the head (see OffHead): the fist's centre moved
            // and the wrist solved again for it, its turn being known only now.
            if(keepOffHead)
            {
                Vector3 asked=target;
                for(int fix=0;fix<3;fix++)
                {
                    Vector3 shown=BladeInHand(knuckles,fingers,GripCant+(_handKeyed ? _cantShiftNext : _cantShift));
                    Vector3 away=OffHead(target,Quaternion.LookRotation(shown,Vector3.Cross(shown,fingers))*Quaternion.Euler(90,0,0),_modelLength);
                    if(away.sqrMagnitude<1e-8f) break;
                    target+=away; wristTarget=target;
                    for(int pass=0;pass<3;pass++)
                    {
                        SolveWrist(shoulder,wristTarget,upper,lower,_swivelSet ? HintFrame*_elbowDir : hint,outward,0f,blade,out fingers,out knuckles,out bend,out twist,effort,final:true);
                        if(pass==2) break;
                        wristTarget=target-(fingers*palm.x+knuckles*palm.y+Vector3.Cross(fingers,knuckles)*palm.z);
                    }
                }
                HeadPush=Vector3.Distance(asked,target);
            }
            _twist=_twistNext; _side=_sideNext; _shownTwist=_shownTwistNext; _twistSpeed=_twistSpeedNext; _twistSet=true;
            if(_handKeyed) { _cantShift=_cantShiftNext; _cantShiftSpeed=_cantShiftSpeedNext; _cantShiftSet=true; }
            _handKeyed=false;
            ReachArm(_rightShoulder,_rightElbow,_right,wristTarget,bend);
            // Half of the turn is the forearm's own (pronation / supination), the rest shows at the wrist.
            Vector3 forearm=(_right.position-_rightElbow.position).normalized;
            _rightElbow.rotation=Quaternion.AngleAxis(twist*.5f,forearm)*_rightElbow.rotation;
            Vector3 nowK=KnuckleAxis, nowF=Vector3.ProjectOnPlane(_middle.position-_right.position,nowK);
            if(nowF.sqrMagnitude<1e-8f) return;
            _right.rotation=Quaternion.LookRotation(knuckles,fingers)*Quaternion.Inverse(Quaternion.LookRotation(nowK,nowF.normalized))*_right.rotation;
        }

        // ---- Joint limits of the weapon arm (degrees) -------------------------------------------------------------------------
        /// <summary>The handle lies across the palm: the blade leans from the knuckle line towards the fingers by this much.</summary>
        public const float GripCant=20f;
        /// <summary>The same lean in a thrust (the handle along the palm).</summary>
        public const float ThrustCant=50f;
        /// <summary>The most a key pose's handle leans in the fist where the wrist lacks bend towards the little finger (degrees).</summary>
        public const float CantMost=70f;
        /// <summary>Seconds the grip takes to settle into a new lean, as long as a strike's hand-over (BodySwordMotion.SwingBlendIn).</summary>
        public const float CantSeconds=BodySwordMotion.SwingBlendIn;
        private float _cant=GripCant, _cantWanted=GripCant, _cantGoal=GripCant, _cantEased=GripCant, _cantFrom, _cantFromSpeed, _cantSpeed, _cantT=1f;

        /// <summary>The handle's least lean in the fist (degrees), where the wrist lacks bend towards the thumb.</summary>
        public const float CantLeast=5f;
        /// <summary>Seconds the handle's shift in the fist takes to follow what the wrist lacks (critically damped).</summary>
        public const float CantFollow=.02f;
        private float _cantShift, _cantShiftSpeed, _cantShiftNext, _cantShiftSpeedNext; private bool _cantShiftSet;

        // A key pose's sword (the table path): the key's hand is taken at the cut's lean, and the handle shifts in the fist by as
        // much as the wrist's sideways bend lacks (a lean of 1 degree moves that bend by 1 degree: both turn about the palm's
        // normal), so the blade stays on the key's where the wrist alone cannot turn it. The reference's sword is fixed in its
        // hand and its wrist bends 70 degrees towards the little finger in the thrust's lunge; ours bends 38. A fixed thrust lean
        // from the thrust's first frame turned the key's hand back past the range in the wind-up and the blade stalled and leapt
        // as the wrist came back into it; the cut's lean through the lunge threw the blade 26 degrees in a frame against the
        // reference's 3; a lean following last frame's lack came a frame late (owner, 7 Dec 2026: no jerk anywhere).
        // The shift starts and ends without a corner: it takes over from the wrist through a knee CantKnee wide, and eases into
        // CantLeast and CantMost over CantEase (a hard stop there turned the riposte's fist 22, 27, 25 degrees a frame against
        // the reference's 17, 13, 6 as the handle's lean ran 20, 10, 5.7: owner, 7 Dec 2026, no jerk anywhere).
        private static float CantShiftFor(float sideWanted)
        {
            float lo=-WristUlnar+RangeMargin, hi=WristRadial-RangeMargin, e=Mathf.Min(RangeEase,.2f*(hi-lo));
            float shift=SoftKnee(lo+e-sideWanted,CantKnee)-SoftKnee(sideWanted-(hi-e),CantKnee);
            return shift<0f ? -EaseUnder(-shift,GripCant-CantLeast,CantEase) : EaseUnder(shift,CantMost-GripCant,CantEase);
        }

        /// <summary>Width (degrees) of the knee through which the handle's shift takes over from the wrist's sideways bend.</summary>
        public const float CantKnee=4f;
        /// <summary>Degrees over which the handle's shift eases into its least and most lean.</summary>
        public const float CantEase=10f;

        // max(0, x) with its corner rounded over -k..k (a parabola meeting both lines with their slopes).
        private static float SoftKnee(float x,float k) => x<=-k ? 0f : x>=k ? x : (x+k)*(x+k)/(4f*k);

        // The handle shifts in the palm eased in and out: at a constant rate it started at full speed when a thrust ended (owner,
        // 6 Dec 2026: no jerk in any attack; the blade turned 9 degrees in the first frame after the thrust's recovery). Eased by
        // a critically damped follower it still started at once (owner, 7 Dec 2026: the thrust's first frames turned the blade 6
        // degrees per 1/30 s in a calm hand, before the arm moved): the lean now goes over CantSeconds by the hand-over's quintic
        // (PoseHandOver), from where it is and how fast it turns, with no sudden start. The weight lays it back to the cut's lean.
        private void EaseCant(float goal,float weight)
        {
            if(float.IsInfinity(_poseDt)) { _cantEased=_cantGoal=goal; _cantSpeed=0f; _cantT=1f; }
            else if(_poseDt>0f)
            {
                if(goal!=_cantGoal) { _cantFrom=_cantEased-goal; _cantFromSpeed=_cantSpeed; _cantGoal=goal; _cantT=0f; }
                float before=_cantEased;
                _cantT=Mathf.Min(1f,_cantT+_poseDt/CantSeconds);
                float s=_cantT, s3=s*s*s;
                _cantEased=goal+_cantFrom*(1f-10f*s3+15f*s3*s-6f*s3*s*s)+_cantFromSpeed*CantSeconds*(s-6f*s3+8f*s3*s-3f*s3*s*s);
                _cantSpeed=(_cantEased-before)/_poseDt;
            }
            _cant=Mathf.Lerp(GripCant,_cantEased,Mathf.SmoothStep(0f,1f,weight));
        }
        /// <summary>Sideways bend of the wrist: towards the little finger (blade forward) and towards the thumb (blade back).</summary>
        public const float WristUlnar=40f, WristRadial=20f;
        /// <summary>Turn of the forearm either way from thumb-up (palm down / palm up).</summary>
        public const float ForearmTwist=80f;
        /// <summary>
        /// Turn of the upper arm about its own length: forearm swung outward / inward across the body. The arm solvers keep
        /// inside <see cref="ShoulderInward"/>; the body's range inward is <see cref="ShoulderInwardMost"/> (owner, 14 Dec 2026;
        /// was 65): the reference's high two-handed hold turns the right upper arm 94-127 inward (AM_Longsword_Stand_Attack_02
        /// 0.8-1.3 s, Stand_Attack_03 0-0.1 s, Guard_Attack_01 0.6-1.0 s). A solver goes past 65 only where its weapon needs
        /// it (the greatsword's third cut): elsewhere the wider turn crossed the forearms (14 Dec 2026 measurements).
        /// </summary>
        public const float ShoulderOutward=85f, ShoulderInward=65f, ShoulderInwardMost=100f;
        /// <summary>Degrees per second the elbow may swing to a better position.</summary>
        public const float SwivelRate=360f;
        /// <summary>Degrees either way of the shown elbow within which a key pose's elbow is searched each frame.</summary>
        public const float SwivelWindow=35f;
        private readonly float[] _swingCost=new float[37];
        private Vector3 _elbowDir; private bool _swivelSet;   // the elbow's direction off the shoulder-wrist line, in the body's space
        /// <summary>
        /// Degrees per second the forearm may turn (pronation / supination), and the degrees of blade direction a degree of change
        /// of that turn must buy. Without them a blade near the forearm's line (a thrust) made the turn it asks for jump and the
        /// hand flip from one end of its range to the other in one frame (owner, 6 Dec 2026: the sword jerked at the end of the
        /// thrust; 161 degrees at 0.90 s and back at 1.00 s).
        /// </summary>
        public const float TwistRate=900f, TwistKeep=.35f;
        /// <summary>Degrees per second the wrist may bend sideways: its whole range in a tenth of a second.</summary>
        public const float SideRate=600f;
        // The forearm's turn and the wrist's sideways bend shown last frame, and this frame's (kept when the arm is solved).
        private float _twist, _side, _twistNext, _sideNext, _shownTwist, _shownTwistNext, _twistSpeed, _twistSpeedNext; private bool _twistSet;
        /// <summary>Seconds the shown forearm turn takes to settle on the turn chosen (a critically damped ease).</summary>
        public const float TwistEase=.05f;
        /// <summary>
        /// The sine of a key hand's palm against the forearm (37 degrees) below which the palm stops saying how far the forearm
        /// turns: with the wrist bent towards 90 degrees the forearm's turn and the wrist's sideways bend give the same hand. There the
        /// turn keeps last frame's, letting in the turn the palm asks for only as surely as it says it (see <see cref="KeyedHand"/>).
        /// The rapier's thrust cocks the wrist this far at the end of its wind-up; the turn asked for went +21, -17, -1, -35, +40,
        /// +12, -19 degrees on successive frames and the hand rolled 29 degrees in 1/60 s against the reference's 5 (8 Dec 2026);
        /// with the turn kept it runs 29, 26, 21, 14, 13, 20, 10, -23 and the hand turns at most 16 (stick export, 30 Hz).
        /// </summary>
        public const float TwistSure=.6f;

        // The key's hand for this frame's arm (CarryTo with a key's hand): fingers and knuckle line, world, turned onto the blade.
        private Vector3 _keyFingers,_keyKnuckles; private bool _handKeyed;
        private float _keyWristSideOffset;
        /// <summary>
        /// Most degrees inside each end of a range over which a turn asked for beyond it is eased into the end (a fifth of the
        /// range at most). The sword's wind-up asks the forearm and the wrist for more than they have at up to 35 degrees a
        /// frame (the reference's own forearm turns 119 degrees there); a narrow bend stopped them within a frame and the blade
        /// stalled and caught up (owner, 7 Dec 2026: no jerk anywhere).
        /// </summary>
        public const float RangeEase=15f;

        // x inside lo..hi; within the ease of an end it bends over smoothly (tanh: no change of slope or of curvature at the
        // bend) and approaches the end without reaching it.
        private static float EaseIntoRange(float x,float lo,float hi)
        {
            float e=Mathf.Min(RangeEase,.2f*(hi-lo)), a=lo+e, b=hi-e;
            if(x>b) return b+e*Tanh((x-b)/e);
            if(x<a) return a+e*Tanh((x-a)/e);
            return x;
        }

        private static float Tanh(float v) { if(v>9f) return 1f; if(v<-9f) return -1f; float e=Mathf.Exp(2f*v); return (e-1f)/(e+1f); }

        private Vector3 BladeInHand(Vector3 knuckles,Vector3 fingers) => BladeInHand(knuckles,fingers,_cant);

        private static Vector3 BladeInHand(Vector3 knuckles,Vector3 fingers,float cant) =>
            (knuckles*Mathf.Cos(cant*Mathf.Deg2Rad)+fingers*Mathf.Sin(cant*Mathf.Deg2Rad)).normalized;

        /// <summary>
        /// The hand a human arm can give a blade direction with the elbow swung by <paramref name="swing"/> degrees about the
        /// shoulder-wrist line. The wrist does not twist: the forearm turns (thumb-up is neutral, the knuckle line towards the
        /// shoulder) by at most <see cref="ForearmTwist"/>, and the wrist bends sideways within <see cref="WristRadial"/> and
        /// <see cref="WristUlnar"/>. What the limits cannot give is left out: the blade then points where the hand can hold it.
        /// Returns how much was asked beyond the limits (plus a small price for effort), for choosing the elbow's swing.
        /// </summary>
        /// <summary>The price of swinging the elbow away from its usual place, per degree squared (none for a key pose's elbow).</summary>
        public const float SwingEffort=.12f;
        private Vector3 _solveUp=Vector3.up;   // the chest's up for the upper arm's neutral turn (set by CarryTo)

        private float SolveWrist(Vector3 shoulder,Vector3 wrist,float upper,float lower,Vector3 hint,Vector3 outward,float swing,Vector3 blade,
            out Vector3 fingers,out Vector3 knuckles,out Vector3 bend,out float twist,float swingEffort=SwingEffort,bool final=false)
        {
            fingers=knuckles=bend=Vector3.zero; twist=0f;
            Vector3 line=wrist-shoulder;
            float distance=line.magnitude;
            if(distance<1e-4f) return float.MaxValue;
            line/=distance;
            float reach=ArmReach(distance,upper,lower);
            bend=Vector3.ProjectOnPlane(hint,line);
            if(bend.sqrMagnitude<1e-4f) bend=Vector3.ProjectOnPlane(-_body.forward,line);
            bend=Quaternion.AngleAxis(swing,line)*bend.normalized;
            float along=(upper*upper+reach*reach-lower*lower)/(2f*reach);
            Vector3 elbow=shoulder+line*along+bend*Mathf.Sqrt(Mathf.Max(0f,upper*upper-along*along));
            Vector3 forearm=(shoulder+line*reach-elbow).normalized;
            Vector3 thumbUp=Vector3.ProjectOnPlane(shoulder-elbow,forearm);
            if(thumbUp.sqrMagnitude<1e-4f) thumbUp=Vector3.ProjectOnPlane(-bend,forearm);
            thumbUp.Normalize();

            if(_handKeyed && KeyedHand(forearm,thumbUp,out fingers,out knuckles,out twist,out float handOver,final))
            {
                Vector3 upperKeyed=(elbow-shoulder).normalized;
                Vector3 hingeKeyed=Vector3.Cross(upperKeyed,-bend), neutralKeyed=Quaternion.FromToRotation(-_solveUp,upperKeyed)*-outward;
                float rollKeyed=hingeKeyed.sqrMagnitude>1e-6f ? Vector3.SignedAngle(neutralKeyed,hingeKeyed,upperKeyed) : 0f;
                float rollOverKeyed=rollKeyed<-ShoulderOutward ? -ShoulderOutward-rollKeyed : rollKeyed>ShoulderInward ? rollKeyed-ShoulderInward : 0f;
                return handOver+4f*rollOverKeyed*rollOverKeyed+swingEffort*swing*swing+(Vector3.Dot(bend,outward)<-.25f ? 1e6f : 0f);
            }
            float bendWanted=90f-_cant-Vector3.Angle(forearm,blade);
            float sideways=Mathf.Clamp(bendWanted,-WristRadial,WristUlnar);
            // The solved arm (not the elbow search) turns its wrist and forearm at most at their rates from last frame's.
            if(final && _twistSet) sideways=Mathf.MoveTowards(_side,sideways,_poseDt*SideRate);
            Vector3 across=Vector3.ProjectOnPlane(blade,forearm);
            float twistWanted=across.sqrMagnitude>1e-4f ? Vector3.SignedAngle(thumbUp,across,forearm) : _twistSet ? _twist : 0f;
            twist=Mathf.Clamp(twistWanted,-ForearmTwist,ForearmTwist);
            if(_twistSet)
            {
                // With the blade near the forearm's line (a thrust) the turn asked for is ill-defined: a turn of d degrees moves
                // the blade only 2 asin(sin a sin(d/2)), a its angle to the forearm. Of the turn asked for (clamped), last frame's
                // turn and the end of the range it is held at, take the one whose blade is nearest the key's, a degree of change
                // costing TwistKeep degrees of blade.
                float sin=Mathf.Clamp01(across.magnitude);
                float Score(float c) => 2f*Mathf.Asin(Mathf.Clamp01(sin*Mathf.Sin(Mathf.Abs(Mathf.DeltaAngle(c,twistWanted))*.5f*Mathf.Deg2Rad)))*Mathf.Rad2Deg
                    +TwistKeep*Mathf.Abs(c-_twist);
                float kept=Mathf.Clamp(_twist,-ForearmTwist,ForearmTwist), end=_twist<0f ? -ForearmTwist : ForearmTwist;
                float chosen=twist, score=Score(twist);
                if(Score(kept)<score) { chosen=kept; score=Score(kept); }
                if(Score(end)<score) chosen=end;
                twist=final ? Mathf.MoveTowards(_twist,chosen,_poseDt*TwistRate) : chosen;
            }
            float twistMiss=Mathf.DeltaAngle(twist,twistWanted);
            if(final)
            {
                _twistNext=twist; _sideNext=sideways;
                // The hand shows the turn eased (critically damped over TwistEase): a step of the turn chosen (the blade leaving
                // the forearm's line after a thrust) is not shown in one frame (owner, 6 Dec 2026: the thrust's recovery turned the
                // forearm 19 degrees in one frame). The choice itself goes on from the turn chosen, so the ease does not feed back.
                if(_twistSet && !float.IsInfinity(_poseDt) && _poseDt>0f)
                {
                    float speed=_twistSpeed;
                    _shownTwistNext=Mathf.SmoothDamp(_shownTwist,twist,ref speed,TwistEase,float.PositiveInfinity,_poseDt);
                    _twistSpeedNext=speed; twist=_shownTwistNext;
                }
                else { _shownTwistNext=twist; _twistSpeedNext=0f; }
            }

            Vector3 neutral=Quaternion.AngleAxis(twist,forearm)*thumbUp;
            float c=Mathf.Cos(sideways*Mathf.Deg2Rad), s=Mathf.Sin(sideways*Mathf.Deg2Rad);
            fingers=(forearm*c-neutral*s).normalized;
            knuckles=(neutral*c+forearm*s).normalized;

            // The upper arm's own turn that this elbow position needs, from the neutral where a hanging arm flexes forward.
            Vector3 upperArm=(elbow-shoulder).normalized;
            Vector3 hinge=Vector3.Cross(upperArm,-bend), neutralHinge=Quaternion.FromToRotation(-_solveUp,upperArm)*-outward;
            float roll=hinge.sqrMagnitude>1e-6f ? Vector3.SignedAngle(neutralHinge,hinge,upperArm) : 0f;
            float rollOver=roll<-ShoulderOutward ? -ShoulderOutward-roll : roll>ShoulderInward ? roll-ShoulderInward : 0f;

            float over=(bendWanted-sideways)*(bendWanted-sideways)+twistMiss*twistMiss+4f*rollOver*rollOver;
            float effort=.04f*twist*twist+swingEffort*swing*swing;
            return over+effort+(Vector3.Dot(bend,outward)<-.25f ? 1e6f : 0f);   // the elbow does not cross in front of the chest
        }

        /// <summary>
        /// The sword hand turned as the key's hand (<see cref="_keyFingers"/>, <see cref="_keyKnuckles"/>) on this forearm: the
        /// forearm's turn from thumb-up, then the wrist bent towards the palm, then sideways towards the thumb (the three
        /// readings of HumanJointRanges), each eased into its range. The key's hand already holds the blade where the key has it,
        /// so the blade follows wherever the ranges allow, and the forearm turns as the reference's does instead of being worked
        /// out from the blade, which cannot tell it where the blade lies along the forearm (owner, 7 Dec 2026: the sword jerked at
        /// 0.87 s of the first cut; the forearm stayed at the end of its turn and then caught up 76 degrees in four frames).
        /// Near the wrist's gimbal (the key's palm along the forearm) the forearm keeps last frame's turn (<see cref="TwistSure"/>).
        /// Returns false when the key's palm lies along the forearm and no turn was shown yet; the cost is how far the ranges cut it.
        /// </summary>
        private bool KeyedHand(Vector3 forearm,Vector3 thumbUp,out Vector3 fingers,out Vector3 knuckles,out float twist,out float over,bool final)
        {
            fingers=knuckles=Vector3.zero; twist=0f; over=0f;
            Vector3 palmKey=Vector3.Cross(_keyFingers,_keyKnuckles);
            Vector3 line=Vector3.Cross(palmKey,forearm);   // the knuckle line at a straight wrist (its palm then on this forearm)
            float sure=line.magnitude;                     // the sine of the palm against the forearm: how surely it gives the turn
            float twistWanted;
            if(sure>1e-3f) twistWanted=Vector3.SignedAngle(thumbUp,line,forearm);
            else if(_twistSet) twistWanted=_twist;
            else return false;
            if(_twistSet && sure<TwistSure)
            {
                // The palm's turn let in as surely as it gives it: the hand a turn misses by grows with the sine, so the share
                // goes with its square (a share per 1/30 s, the same over any frame time).
                float take=(sure/TwistSure)*(sure/TwistSure);
                take=float.IsInfinity(_poseDt) ? 1f : 1f-Mathf.Pow(1f-take,Mathf.Clamp(_poseDt*30f,0f,30f));
                twistWanted=_twist+Mathf.DeltaAngle(_twist,twistWanted)*take;
                line=Quaternion.AngleAxis(twistWanted,forearm)*thumbUp;
            }
            line.Normalize();
            Vector3 palm=Vector3.Cross(forearm,line);
            float bendWanted=Mathf.Atan2(-Vector3.Dot(palmKey,forearm),Vector3.Dot(palmKey,palm))*Mathf.Rad2Deg;
            Vector3 bent=(forearm*Mathf.Cos(bendWanted*Mathf.Deg2Rad)+palm*Mathf.Sin(bendWanted*Mathf.Deg2Rad)).normalized;
            float sideWanted=Mathf.Atan2(Vector3.Dot(_keyFingers,line),Vector3.Dot(_keyFingers,bent))*Mathf.Rad2Deg;
            // The handle's shift in the fist (CantShiftFor): in full for the elbow's search, followed over CantFollow for the hand shown.
            float shift=CantShiftFor(sideWanted);
            if(final)
            {
                float speed=_cantShiftSpeed;
                if(_cantShiftSet && !float.IsInfinity(_poseDt)) shift=_poseDt>0f ? Mathf.SmoothDamp(_cantShift,shift,ref speed,CantFollow,Mathf.Infinity,_poseDt) : _cantShift;
                else speed=0f;
                _cantShiftNext=shift; _cantShiftSpeedNext=speed;
            }
            sideWanted+=shift;

            HumanJointRanges.Range wristBend=HumanJointRanges.For(HumanJointRanges.Motion.WristBend);
            HumanJointRanges.Range wristSide=HumanJointRanges.For(HumanJointRanges.Motion.WristSide);
            float side=EaseIntoRange(sideWanted,wristSide.Min+RangeMargin-_keyWristSideOffset,wristSide.Max-RangeMargin-_keyWristSideOffset);
            float c=Mathf.Cos(side*Mathf.Deg2Rad), s=Mathf.Sin(side*Mathf.Deg2Rad);
            float bendMin=wristBend.Min+RangeMargin, bendMax=wristBend.Max-RangeMargin;
            if(c>0f && _anatomy!=null && _anatomy.HasHand(0))
            {
                // The wrist reading projects the forearm off the final knuckle line. A sideways bend scales its forward
                // component by cos(side), so the measured bend is steeper than the intermediate rotation.
                float neutral=_anatomy.RestWristBend[0];
                float measuredMin=Mathf.Max(bendMin,SolverWristBend(bendMin+neutral,c));
                float measuredMax=Mathf.Min(bendMax,SolverWristBend(bendMax+neutral,c));
                if(measuredMin<measuredMax) { bendMin=measuredMin; bendMax=measuredMax; }
            }
            float bendTo=EaseIntoRange(bendWanted,bendMin,bendMax);
            float bendSin=Mathf.Sin(bendTo*Mathf.Deg2Rad), bendCos=Mathf.Cos(bendTo*Mathf.Deg2Rad);
            // Forearm roll is read from the projected final knuckles. Once bend and side are set, that projection adds
            // an angle to the twist even though the intermediate thumb-up frame itself is inside the nominal limit.
            float twistOffset=c>0f ? Mathf.Atan2(-bendSin*s,c)*Mathf.Rad2Deg : 0f;
            float twistMin=-ForearmTwist+RangeMargin, twistMax=ForearmTwist-RangeMargin;
            twist=EaseIntoRange(twistWanted,Mathf.Max(twistMin,twistMin-twistOffset),Mathf.Min(twistMax,twistMax-twistOffset));
            over=(twistWanted-twist)*(twistWanted-twist)+(bendWanted-bendTo)*(bendWanted-bendTo)+(sideWanted-side)*(sideWanted-side);

            Vector3 across=Quaternion.AngleAxis(twist,forearm)*thumbUp;
            Vector3 palmShown=Vector3.Cross(forearm,across);
            Vector3 toward=forearm*bendCos+palmShown*bendSin;
            fingers=(toward*c+across*s).normalized;
            knuckles=(across*c-toward*s).normalized;
            if(final)
            {
                // The solver of the other path goes on from here if the table lets go (its sideways bend is + towards the little finger).
                _twistNext=twist; _sideNext=-side; _shownTwistNext=twist; _twistSpeedNext=0f;
            }
            return true;
        }

        private static float SolverWristBend(float measured,float sideCos)
        {
            float angle=measured*Mathf.Deg2Rad;
            return Mathf.Atan2(Mathf.Sin(angle)*sideCos,Mathf.Cos(angle))*Mathf.Rad2Deg;
        }

        /// <summary>The elbow and the knee bend at most this far (degrees; HumanJointRanges).</summary>
        public static readonly float ElbowMostBent=HumanJointRanges.For(HumanJointRanges.Motion.Elbow).Max, KneeMostBent=HumanJointRanges.For(HumanJointRanges.Motion.Knee).Max;

        /// <summary>
        /// Metres at each end of an arm's reach (elbow fully bent, arm straight) over which a wrist asked for beyond that end is
        /// eased towards it (tanh). Clamped, the hand stopped within a frame where the arm ran out of length (owner, 7 Dec 2026:
        /// no jerk anywhere; the bow's guard carried the string hand out of reach at 15 cm a frame and it stopped dead at 0.27 s
        /// with the elbow snapping straight).
        /// </summary>
        public const float ArmReachEase=.03f;

        // The shoulder-to-wrist distance an arm takes for a wrist asked for at `distance`: itself inside the reach, eased into
        // either end of it.
        private static float ArmReach(float distance,float upper,float lower)
        {
            float lo=ShortestReach(upper,lower,ElbowMostBent), hi=upper+lower-.001f, e=Mathf.Min(ArmReachEase,.25f*(hi-lo)), a=lo+e;
            if(distance<a) return a+e*Tanh((distance-a)/e);
            return EaseUnder(distance,hi,e);
        }

        // x below most, bending over within `ease` of it smoothly (tanh) and approaching it without reaching it.
        private static float EaseUnder(float x,float most,float ease)
        {
            float b=most-ease;
            return x>b ? b+ease*Tanh((x-b)/ease) : x;
        }

        // The shortest shoulder-to-wrist (hip-to-ankle) distance a two-bone limb has with its middle joint bent `mostBent` degrees.
        private static float ShortestReach(float upper,float lower,float mostBent)
        {
            float inside=(180f-mostBent)*Mathf.Deg2Rad;
            return Mathf.Max(Mathf.Abs(upper-lower)+.001f,Mathf.Sqrt(Mathf.Max(0f,upper*upper+lower*lower-2f*upper*lower*Mathf.Cos(inside))));
        }

        // Two-bone reach with the elbow towards `bend` (world). Bone lengths are kept: an unreachable target is approached, never stretched to.
        // `exact` (0-1) blends from the eased reach (ArmReach) to the target itself wherever the arm reaches it.
        private void ReachArm(Transform shoulder,Transform elbow,Transform wrist,Vector3 target,Vector3 bendDirection,float exact=0f)
        {
            Vector3 direction=target-shoulder.position;
            float distance=direction.magnitude;
            float upper=Vector3.Distance(shoulder.position,elbow.position);
            float lower=Vector3.Distance(elbow.position,wrist.position);
            if(distance<.001f || upper<.001f || lower<.001f) return;
            direction/=distance;
            Vector3 bend=Vector3.ProjectOnPlane(bendDirection,direction);
            if(bend.sqrMagnitude<.0001f) bend=Vector3.ProjectOnPlane(-_body.forward,direction);
            float reach=ArmReach(distance,upper,lower);
            if(exact>0f) reach=Mathf.Lerp(reach,Mathf.Clamp(distance,ShortestReach(upper,lower,ElbowMostBent),upper+lower-.001f),Mathf.Clamp01(exact));
            float along=(upper*upper+reach*reach-lower*lower)/(2*reach);
            Vector3 elbowTarget=shoulder.position+direction*along+bend.normalized*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
            SetArm(shoulder==_rightShoulder ? _rightArm : _leftArm,shoulder,elbow,wrist,elbowTarget,shoulder.position+direction*reach,bend.normalized);
        }

        /// <summary>
        /// The damage segment of a swing starts further from the body than an arm is long (it is laid out for the first-person
        /// view). The right arm reaches towards it only as far as it can with a slightly bent elbow, and the weapon is held in
        /// that hand: the blade keeps the swing's direction, the hand keeps the weapon. Returns where the weapon's grip goes.
        /// </summary>
        private Vector3 ReachAndHold(Vector3 segmentStart)
        {
            if(_rightShoulder==null || _rightElbow==null || _right==null) return segmentStart;
            float arm=Vector3.Distance(_rightShoulder.position,_rightElbow.position)+Vector3.Distance(_rightElbow.position,_right.position);
            Vector3 toward=segmentStart-_rightShoulder.position;
            float reach=Mathf.Min(toward.magnitude,arm*.94f);
            Vector3 grip=toward.sqrMagnitude>1e-6f ? _rightShoulder.position+toward.normalized*reach : segmentStart;
            Reach(_rightShoulder,_rightElbow,_right,grip);
            return _right.position;
        }

        private void Reach(Transform shoulder,Transform elbow,Transform wrist,Vector3 target)
        {
            if(wrist==null) return;
            Remember(shoulder); Remember(elbow); Remember(wrist);
            if(shoulder!=null && elbow!=null)
            {
                Vector3 direction=target-shoulder.position;
                float distance=direction.magnitude;
                float upper=Vector3.Distance(shoulder.position,elbow.position);
                float lower=Vector3.Distance(elbow.position,wrist.position);
                if(distance>.001f && upper>.001f && lower>.001f)
                {
                    direction/=distance;
                    Vector3 bend=Vector3.ProjectOnPlane(elbow.position-shoulder.position,direction);
                    if(bend.sqrMagnitude<.0001f) bend=Vector3.ProjectOnPlane(-_body.forward,direction);
                    if(bend.sqrMagnitude<.0001f) bend=Vector3.Cross(direction,Vector3.up);
                    float reach=ArmReach(distance,upper,lower);
                    float along=(upper*upper+reach*reach-lower*lower)/(2*reach);
                    Vector3 elbowTarget=shoulder.position+direction*along+bend.normalized*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
                    SetArm(shoulder==_rightShoulder ? _rightArm : _leftArm,shoulder,elbow,wrist,elbowTarget,shoulder.position+direction*reach,bend.normalized);
                }
            }
            // The bones keep their length (HumanJointRanges, skeleton rules): an unreachable target is approached, the hand is
            // never pulled off the forearm to meet it.
            if(shoulder==null || elbow==null) wrist.position=target;
        }
        private void OnDestroy() { ReleaseTreadIK(); ReleaseUtilityFace(); if(_quiver!=null) Discard(_quiver); if(_mainObject!=null) Destroy(_mainObject); if(_offObject!=null) Destroy(_offObject); if(_utilityObject!=null) Destroy(_utilityObject); }
    }
}
