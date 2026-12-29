using Emberdelve.Combat;
using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        // The network scene supplies kinematics and contact without a preview actor or
        // a second CharacterController. Only visual foot placement uses the level layer.
        private Emberdelve.View.SlicePoseFrame _sliceMotion;
        private bool _sliceBody;
        private int _sliceLevel;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool HasGroundMotion => _sliceBody || (_rig != null && _rig.Movement != null);
        private int GroundMask => _sliceBody ? _sliceLevel : _rig.Movement.GroundMask.value;
#else
        private bool HasGroundMotion => _sliceBody;
        private int GroundMask => _sliceLevel;
#endif

        internal void PresentSliceMotion(in Emberdelve.View.SlicePoseFrame frame)
        {
            if (!_sliceBody) _sliceLevel = LayerMask.GetMask(Emberdelve.Components.LegacyLayers.Level);
            _sliceBody = true;
            // Match IsShown on a rig. A pooled view can return with the same
            // weapon IDs, so restore its renderers even without a weapon swap.
            bool changedLife = frame.Dead != _sliceMotion.Dead;
            _sliceMotion = frame;
            if (changedLife)
            {
                FinishGreatChange();
                _canChangeGreat = false;
                Visibility(_mainRenderers, !frame.Dead);
                if (_mainObject && _main != null && _main.weaponId == HandheldTorchVisual.WeaponId)
                    _mainObject.SetActive(!frame.Dead);
                Visibility(_offRenderers, !frame.Dead);
                if (frame.Dead && _quiver != null) _quiver.SetActive(false);
                _swing = _recoil = _guard = _drawing = false;
                _drawProgress = 0f;
                _shownReachKnown = false;
                ResetWallHands();
            }
            if (!frame.Fresh && !changedLife) return;
            ResetPosture();
            _turnRig = null;
            _lateralPhase = _lateralWeight = _lateralJog = 0f;
            _sliceStride = _wasStrafing = _hasShoePose = _runLanding = _runningEntry = false;
            _settleTime = 0f;
        }

        // A retargeted prone clip can keep the pelvis at standing height. Move
        // the whole visual only, preserving the skeleton, armor and actor root.
        internal void GroundCorpse(Transform model, Plane floor)
        {
            if (!_hips || !_head || !_spine) return;
            if (floor.normal.y <= 0f) floor = new Plane(Vector3.up, _body.position);
            Vector3 torso = _head.position - _hips.position;
            float down = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.9f, .15f, Mathf.Abs(torso.normalized.y)));
            if (down <= 0f) return;
            model.rotation = Quaternion.FromToRotation(Vector3.up, Vector3.Lerp(Vector3.up, floor.normal, down)) * model.rotation;
            float gap = Mathf.Min(floor.GetDistanceToPoint(_hips.position) - .13f, floor.GetDistanceToPoint(_spine.position) - .14f);
            model.position -= Vector3.up * (down * gap / floor.normal.y);
        }

        internal bool TrySliceEye(out Vector3 eye)
        {
            eye = default;
            if (!_sliceBody || !_eyeKnown || !_head || !_hips || !_lowerSpine || _anatomy == null ||
                !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1)) return false;
            eye = _head.position + _head.rotation * _eyeInHead;
            return true;
        }

        // Applied to the one visible skeleton, after the blade contact solve.
        // Shift over planted ankles, then take the remaining reach out of the
        // torso lean. Carry both grips rigidly with the shoulders.
        internal void YieldToWall(Vector3 retreat)
        {
            if (!TrySliceEye(out Vector3 eye) || retreat.sqrMagnitude < 1e-8f) return;
            Vector3 right = _rightFoot.position, left = _leftFoot.position;
            Quaternion rightTurn = _rightFoot.rotation, leftTurn = _leftFoot.rotation;
            Vector3 rightKnee = _rightLowerLeg.position, leftKnee = _leftLowerLeg.position;
            Vector3 shift = PlantedTransfer(retreat * .55f, right, left);
            Vector3 pivot = _lowerSpine.position, lever = eye - pivot;
            Vector3 direction = retreat.normalized;
            float advance = Vector3.Dot(lever, direction);
            float reach = Mathf.Sqrt(advance * advance + lever.y * lever.y);
            float target = advance + Vector3.Dot(retreat - shift, direction);
            float wanted = Mathf.Asin(Mathf.Clamp(target / Mathf.Max(.001f, reach), -1f, 1f));
            float lean = Mathf.Clamp((wanted - Mathf.Atan2(advance, lever.y)) * Mathf.Rad2Deg, 0f, 24f);
            Quaternion turn = Quaternion.AngleAxis(lean, Vector3.Cross(Vector3.up, direction));
            // An unusually deep lunge can exhaust the spine angle. Let the legs
            // yield within their reach instead of moving a detached camera.
            shift += direction * Mathf.Max(0f, target - Vector3.Dot(turn * lever, direction));
            Remember(_hips);
            Remember(_lowerSpine);
            _hips.position += shift;
            _lowerSpine.rotation = turn * _lowerSpine.rotation;
            Carry(_mainObject);
            Carry(_offObject);
            Carry(_utilityObject);
            Carry(_quiver);
            StanceLeg(0, _rightUpperLeg, _rightLowerLeg, _rightFoot, right, rightKnee + shift * .5f, rightTurn);
            StanceLeg(1, _leftUpperLeg, _leftLowerLeg, _leftFoot, left, leftKnee + shift * .5f, leftTurn);

            void Carry(GameObject item)
            {
                if (!item || !item.activeSelf || item.transform.IsChildOf(_hips)) return;
                Transform part = item.transform;
                Remember(part);
                part.SetPositionAndRotation(pivot + shift + turn * (part.position - pivot), turn * part.rotation);
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private CharacterController _postureController;
#endif
        private HumanJointRanges.Body _postureRig;
        private Vector3 _postureRoot;
        private bool _observerStance, _observerCrouched, _postureGrounded, _jumpPose;
        private float _crouchAmount, _airTime, _takeoffFloor, _landingTime;
        internal float CrouchDrop { get; private set; }

        // A remote client has no running movement controller for the other player.
        public void PresentObserverStance(bool? crouched)
        {
            _observerStance = crouched.HasValue;
            _observerCrouched = crouched.GetValueOrDefault();
        }

        private void ResetPosture()
        {
            _postureRig = null;
            _strikeSupport = -1;
            _steppingIntoStrike = false;
            _greatSideSupport = -1;
            _greatWalking = _greatSettling = false;
            _greatPlanted = false;
            _terrainWeight = _terrainCarryTime = 0f;
            _stairGrade = _stairOffset = _stairVelocity = 0f;
            _crouchPlantsKnown = false;
            _crouchWalking = false;
            _jumpPose = false;
            _crouchAmount = _crouchClearance = _airTime = _landingTime = 0f;
        }

        // A step moves the pelvis, but bent knees absorb much of its motion before it
        // reaches the eyes. Solve in body space before gaze, actions of the arms and
        // crouch/jump. There is no history of view rotation or world-space camera lag.
        private Vector3 _strideEye, _strideVelocity, _strideRoot;
        private float _strideSettle, _strideFlex, _strideLateral, _stairOffset, _stanceEyeFollow;
        private bool _strideKnown;
        private float _stairCarry, _stairVelocity, _stairGrade;
        internal float RunSample { private get; set; }
        internal float LongStep { private get; set; }
        private float _strideReach;

        // Integrate the grade across a stride, not the instantaneous height of
        // the capsule. Subtract the entire motor step to keep the pelvis in world
        // space. The terrain IK below still plants each boot on its own tread.
        private void FollowGroundGrade(Vector3 step, float dt)
        {
            if (_jumpPose || _terrainCarryTime > 0f || Mathf.Abs(step.y) > .25f)
            {
                _stairGrade = _stairOffset = _stairVelocity = 0f;
                return;
            }

            float rise = 0f, target = 0f;
            if (_terrainWeight > 0f)
            {
                _stairOffset -= step.y;
                step.y = 0f;
                float distance = step.magnitude;
                if (distance > .0005f)
                {
                    // The probes span one metre. Lead the short spatial filter
                    // so the knees start flexing before the capsule crosses a lip.
                    const float lead = .15f;
                    Vector3 direction = step * (1f / distance);
                    Vector3 center = _body.position + direction * (lead - .5f * distance);
                    Vector3 half = direction * .5f;
                    float grade = 0f;
                    if (TerrainFloor(center - half, out var rear) && TerrainFloor(center + half, out var front))
                    {
                        float delta = front.point.y - rear.point.y;
                        if (Mathf.Abs(delta) <= .65f) grade = delta;
                    }
                    _stairGrade = Mathf.Lerp(_stairGrade, grade, 1f - Mathf.Exp(-distance / lead));
                    rise = _stairGrade * distance;
                    // Keep flexion in reserve for the leg on the lower tread.
                    target = -.18f * Mathf.Abs(_stairGrade);
                    dt = Mathf.Min(dt, distance / 3f);
                }
            }
            else
            {
                _stairGrade = 0f;
                if (Mathf.Abs(_stairOffset) < .00001f && Mathf.Abs(_stairVelocity) < .0001f)
                {
                    _stairOffset = _stairVelocity = 0f;
                    return;
                }
            }

            // Correct slow drift and settle onto a landing without feeding
            // individual contacts straight back into the upper body.
            _stairOffset = Mathf.SmoothDamp(_stairOffset + rise, target, ref _stairVelocity,
                _standing ? .10f : .19f, Mathf.Infinity, dt);
            _stairOffset = Mathf.Clamp(_stairOffset, -.22f, .22f);
        }

        private void SteadyWalkingPosture(float dt)
        {
            _stairCarry = 0f;
            if (!_eyeKnown || !_head || !_hips || !_body || _anatomy == null ||
                !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) || !(dt > 0f && dt <= .12f))
            {
                _strideKnown = false;
                return;
            }

            Vector3 local = EyeInBody();
            Vector3 step = _body.position - _strideRoot;
            _strideRoot = _body.position;
            if (!_strideKnown || step.sqrMagnitude > .64f)
            {
                _strideKnown = true;
                _strideEye = local;
                _strideVelocity = Vector3.zero;
                _strideSettle = _strideFlex = _strideLateral = _strideReach = _stairGrade = _stairOffset = _stairVelocity = 0f;
                return;
            }

            // Hold the filter through the walk/idle blend. Reset at rest so stationary
            // actions and the next step start from the actual pose, including weapon swaps.
            _strideFlex = Mathf.MoveTowards(_strideFlex, _standing ? 0f : 1f, dt * 6f);
            _strideSettle = _standing ? Mathf.Max(0f, _strideSettle - dt) : .42f;
            if (_strideSettle <= 0f)
            {
                _strideEye = local;
                _strideVelocity = Vector3.zero;
                _stairGrade = _stairOffset = _stairVelocity = 0f;
                return;
            }

            float weight = Mathf.SmoothStep(0f, 1f, _strideSettle / .18f);
            // Compensate a small controller contact adjustment in body space.
            // Exclude stairs, takeoff and drops.
            if (_terrainWeight <= 0f && !_jumpPose && Mathf.Abs(step.y) <= .02f)
                _strideEye.y -= step.y;
            // Prepare for the lower crossover stance as the feet spread, about 6 cm below the idle. Starting with 2.5 cm left the first
            // trough to the clip below: the eye dropped 2.8 cm in one frame there (15 Dec 2026).
            float entry = _entryDistance < EntryEnd ? .035f : .015f;
            _strideEye.y -= entry * Mathf.Max(0f, _lateralWeight - _strideLateral);
            _strideLateral = _lateralWeight;
            // The retargeted Jog loop lifts the pelvis by 25 cm and spreads the
            // boots by 86 cm. Keep the sampled contact order and centre each swing
            // about the hip on its own side. Lateral steps have their own tracks.
            float jog = Mathf.SmoothStep(0f, 1f, 1.35f * RunSample) * (1f - _lateralWeight);
            float legLength = _anatomy.ThighLength[0] + _anatomy.ShinLength[0];
            float height = _body.position.y + _anatomy.RestHipsHeight - legLength * .055f;
            float lift = .94f * jog * (height - _hips.position.y);
            local.y += lift;
            // A strike's chest and head motion reaches the eye unfiltered, forward and up. Only a strike's, and not sideways,
            // where the eye above the pelvis also carries the gait's roll: passed always, the change made the walk's side sway
            // jerk (0.28 -> 0.97 cm per frame squared) and a stop after a guarded back walk lurch 8 cm (15 Dec 2026).
            _stanceEyeFollow = Mathf.MoveTowards(_stanceEyeFollow, _swing || _recoil ? 1f : 0f, dt * StanceRate);
            Vector3 strike = _stanceEyeStep * _stanceEyeFollow;
            strike.x = 0f;
            _strideEye += strike;
            _strideEye = Vector3.SmoothDamp(_strideEye, local, ref _strideVelocity, .17f, Mathf.Infinity, dt);
            Vector3 shift = _body.rotation * (_strideEye - local);
            // Keep a little flexion in reserve at mid-stance, especially during
            // crossover. Do not have a straight leg lift its planted boot on a trough.
            // 2.6 cm on the side walk: 3.4 cm held its eye another 0.8 cm lower (15 Dec 2026).
            float flex = Mathf.Lerp(.021f, .026f, _lateralWeight) * Mathf.SmoothStep(0f, 1f, _strideFlex);
            shift.y -= flex * (1f - .33f * _terrainWeight);
            // The extended walk reaches half a metre in front of the hip.
            // Reserve knee flexion before the heel arrives instead of waiting
            // until the straight leg forces the head down at touchdown.
            float longStep = Mathf.Clamp01(LongStep * 1.65f) * (1f - _lateralWeight) * (1f - _terrainWeight) * (1f - jog);
            _strideReach = Mathf.MoveTowards(_strideReach, longStep, dt * 7f);
            shift.y -= .029f * _strideReach;
            // Limit the clip correction separately. A full riser can exceed that
            // budget by itself and must never leak through to the eyes or the hands.
            shift = Vector3.ClampMagnitude(shift, .11f) * weight;
            FollowGroundGrade(step, dt);
            float stair = _stairOffset * weight;
            shift.y += stair;
            if (!_swing && !_recoil && !_reaction.IsActive) _stairCarry = stair;
            shift.y += lift;
            Vector3 right = _rightFoot.position, left = _leftFoot.position;
            float runway = _body.position.y;
            if (jog > 0f)
            {
                // A grounded controller rides above the floor on its skin. At
                // touchdown the sole meets the floor, not the capsule origin.
                if (HasGroundMotion && _postureGrounded && !_jumpPose &&
                    PostureFloor(_body.position, out float plate) && Mathf.Abs(plate - runway) <= .06f)
                    runway = plate;
                float low = Mathf.Min(right.y, left.y);
                float flight = Mathf.Clamp((low - _body.position.y - .17f) * .32f, 0f, .045f);
                Vector3 spread = right - left;
                right = RunningAnkle(0, right, spread, low, flight);
                left = RunningAnkle(1, left, -spread, low, flight);
            }
            // The final terrain solver has its own world-space foot targets. Only
            // the part still using the flat stride is limited by the clip ankles.
            float ceiling = Mathf.Min(Reach(0, right), Reach(1, left));
            float clipped = Mathf.Max(0f, shift.y - ceiling) * (1f - _terrainWeight);
            shift.y -= clipped;
            if (clipped > 0f)
            {
                // A fully extended leg must not spring back on the very next tick.
                _strideEye.y -= clipped;
                _strideVelocity.y = Mathf.Min(0f, _strideVelocity.y);
            }
            if (shift.sqrMagnitude < 1e-10f && jog <= 0f) return;
            Remember(_hips);
            _hips.position += shift;
            Plant(0, right);
            Plant(1, left);

            Vector3 RunningAnkle(int side, Vector3 original, Vector3 stride, float low, float flight)
            {
                Transform root = _anatomy.Root;
                float along = .31f * Vector3.Dot(stride, root.forward);
                float extent = .385f * legLength;
                Vector3 goal = _hips.position + root.forward * Mathf.Clamp(along, -extent, extent)
                    + root.right * (legLength * (side == 0 ? .118f : -.118f));
                goal.y = runway + _anatomy.RestAnkleHeight[side] + .003f
                    + flight + .55f * (original.y - low);
                // Keep the landing foot reachable without transferring a
                // single fully extended knee to the head during toe-off.
                Vector3 joint = _anatomy.UpperLeg[side].position + shift;
                float vertical = joint.y - goal.y;
                float length = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .003f;
                float radius = Mathf.Sqrt(Mathf.Max(0f, length * length - vertical * vertical));
                joint.y = goal.y;
                goal = joint + Vector3.ClampMagnitude(goal - joint, radius);
                return Vector3.Lerp(original, goal, jog);
            }

            float Reach(int side, Vector3 ankle)
            {
                Vector3 leg = _anatomy.UpperLeg[side].position - ankle;
                float length = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .001f;
                float x = leg.x + shift.x, z = leg.z + shift.z;
                return Mathf.Sqrt(Mathf.Max(0f, length * length - x * x - z * z)) - leg.y;
            }

            void Plant(int side, Vector3 ankle)
            {
                Transform upper = _anatomy.UpperLeg[side], lower = _anatomy.LowerLeg[side], foot = _anatomy.Foot[side];
                Quaternion frame = foot.rotation;
                Quaternion turn = Quaternion.FromToRotation(foot.position - upper.position, ankle - upper.position);
                Vector3 knee = upper.position + turn * (lower.position - upper.position);
                if (jog > 0f)
                {
                    Transform root = _anatomy.Root;
                    Vector3 ahead = root.forward + root.right * (side == 0 ? .12f : -.12f);
                    knee = Vector3.Lerp(knee, upper.position + ahead * legLength, jog);
                    float high = ankle.y - runway - _anatomy.RestAnkleHeight[side];
                    float roll = Mathf.SmoothStep(0f, 25f, Mathf.InverseLerp(.035f, .24f, high));
                    Quaternion shoe = root.rotation * Quaternion.Euler(roll, 0f, 0f) * _anatomy.FootRest[side];
                    frame = Quaternion.Slerp(frame, shoe, jog);
                }
                StanceLeg(side, upper, lower, foot, ankle, knee, frame);
                foot.rotation = frame;
            }
        }

        // Local and replicated aim already follow the lowered look pivot. The arms
        // are solved before PoseBodyMovement carries the whole body into its squat.
        // Remove the pivot drop from this visual copy so it is applied only once.
        private SwingFrame StandingPoseFrame(SwingFrame frame)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_rig == null || !_rig.IsInPlay || _rig.Class == null || _rig.Movement == null ||
                !_eyeKnown || _anatomy == null || !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1)) return frame;
            Vector3 eye = frame.Eye;
            float height = eye.y - _body.position.y;
            float fullHeight = _rig.Class.standEyeHeight;
            if (height < _rig.Class.crouchEyeHeight - .001f || height >= fullHeight) return frame;
            if (!_observerStance && !_rig.Movement.IsCrouched && _crouchAmount <= 0f) return frame;
            eye.y = _body.position.y + fullHeight;
            return new SwingFrame(eye, frame.Rotation);
#else
            return frame;
#endif
        }

        // A stance key describes the sole at rest plus the unloading arc.
        // Keep that arc separate from the ankle roll fitted by StanceLeg.
        private float GreatFootLift(int side)
        {
            var stance = _table.Shown.Body;
            float y = side == 0 ? stance.AnkleR.y : stance.AnkleL.y;
            return Mathf.Max(0f, y - BodySwordMotion.ReferenceAnkleHeight)
                * (_anatomy.RestHipsHeight / BodySwordMotion.ReferencePelvisHeight);
        }

        // A recovery key can rewind the legs even after the answering step has
        // reached ready. Keep the two contacts through that upper-body blend.
        private struct GreatContact
        {
            public Vector3 Toe;
            public Quaternion Level;
            public Vector3 Heel => Toe - Level * Vector3.forward * (BootFront + BootBack);

            public float DistanceTo(GreatContact other) => Mathf.Max(
                Vector3.Distance(Toe, other.Toe), Vector3.Distance(Heel, other.Heel));
        }

        private GreatContact _greatRight, _greatLeft, _greatFrom;
        private bool _greatPlanted;
        private int _greatSwing;
        private float _greatPhase, _greatClearance;

        private GreatContact GreatTarget(int side, float crouch)
        {
            var stance = _table.Shown.Body;
            Quaternion level = transform.rotation * Quaternion.Slerp(side == 0 ? stance.FootTurnR : stance.FootTurnL,
                Quaternion.identity, crouch);
            Vector3 ankle = _anatomy.Foot[side].position;
            if ((_greatWalking || _greatSettling) && _table.State == "ready" && crouch <= 0f)
            {
                Vector3 key = side == 0 ? stance.AnkleR : stance.AnkleL;
                ankle = transform.position + transform.rotation * key * (_anatomy.RestHipsHeight / BodySwordMotion.ReferencePelvisHeight);
            }
            Vector3 toe = ankle + level * Vector3.forward * BootFront;
            toe.y = 0f;
            return new GreatContact { Toe = toe, Level = level };
        }

        private bool _greatWalking, _greatSettling;
        private float _greatWalkDistance, _greatWalkLength, _greatWalkLift;
        private Vector3 _greatDirection;
        private GreatContact _greatLanding;

        // On level ground, the support toe stays on a particular stone. Drive
        // the free leg by distance covered, even while the run clip fades in.
        private void WalkGreatFeet(Vector3 travel, float dt)
        {
            _greatSettling = false;
            float distance = travel.magnitude;
            Vector3 direction = travel / distance;
            bool forward = Vector3.Dot(direction, transform.forward) > 0f;
            float leg = _anatomy.ThighLength[0] + _anatomy.ShinLength[0];
            float lead = leg * (forward ? .15f : .45f);
            float trail = leg * (forward ? .49f : .16f);
            if (!_greatWalking || Vector3.Dot(direction, _greatDirection) < .7f)
            {
                if (!_greatPlanted)
                {
                    _greatRight = GreatTarget(0, 0f);
                    _greatLeft = GreatTarget(1, 0f);
                }
                _greatWalking = _greatPlanted = true;
                _greatSwing = Vector3.Dot(_greatRight.Toe - _greatLeft.Toe, direction) < 0f ? 0 : 1;
                _greatWalkDistance = 0f;
            }
            _greatDirection = direction;
            bool right = _greatSwing == 0;
            if (_greatWalkDistance <= 0f)
            {
                _greatFrom = right ? _greatRight : _greatLeft;
                GreatContact support = right ? _greatLeft : _greatRight;
                Vector3 planted = support.Toe - support.Level * Vector3.forward * BootFront;
                Vector3 origin = transform.position - travel;
                _greatWalkLength = Mathf.Clamp(Vector3.Dot(planted - origin, direction) + trail, .28f * leg, .72f * leg);
                Vector3 track = transform.right * ((right ? .13f : -.13f) * leg);
                Vector3 toe = origin + direction * (_greatWalkLength + lead) + track + transform.forward * BootFront;
                toe.y = 0f;
                _greatLanding = new GreatContact { Toe = toe, Level = transform.rotation };
            }
            _greatWalkDistance += distance;
            float phase = Mathf.Clamp01(_greatWalkDistance / _greatWalkLength);
            float t = Mathf.SmoothStep(0f, 1f, phase);
            var airborne = new GreatContact {
                Toe = Vector3.Lerp(_greatFrom.Toe, _greatLanding.Toe, t),
                Level = Quaternion.Slerp(_greatFrom.Level, _greatLanding.Level, t)
            };
            _greatWalkLift = Mathf.Sin(phase * Mathf.PI) * Mathf.Lerp(.068f, .14f, Mathf.InverseLerp(2f, 4.5f, distance / dt));
            if (right) _greatRight = airborne;
            else _greatLeft = airborne;
            PlantGreatStance(0, 0f, _greatRight, right ? _greatWalkLift : 0f);
            PlantGreatStance(1, 0f, _greatLeft, right ? 0f : _greatWalkLift);
            if (phase >= 1f)
            {
                _greatSwing = 1 - _greatSwing;
                _greatWalkDistance = 0f;
            }
        }

        private void TransferGreatFeet(float dt)
        {
            GreatContact right = GreatTarget(0, 0f), left = GreatTarget(1, 0f);
            string state = _table.State;
            // GreatEntry already keys the two arcs one after the other.
            bool keyed = state == "guard" || state == "lower" || state == "great_riposte_cut";
            float liftR = 0f, liftL = 0f;
            if (_greatWalking)
            {
                // Land the free boot before releasing the load-bearing shoe.
                _greatWalking = false;
                _greatSettling = true;
                _greatFrom = _greatSwing == 0 ? _greatRight : _greatLeft;
                _greatPhase = 0f;
                _greatClearance = .045f;
            }
            // A guard raised or lowered on the stop keys the feet too. Coming out of a stride, they first land on
            // their targets; snapped there, the boots jumped 37 and 70 cm in one frame (back walk in guard, 15 Dec 2026).
            if (!_greatPlanted || keyed && !_greatSettling)
            {
                _greatPlanted = true;
                _greatSettling = false;
                _greatSwing = -1;
                _greatRight = right;
                _greatLeft = left;
                liftR = GreatFootLift(0);
                liftL = GreatFootLift(1);
            }
            else if (state != "great_riposte_cut back to ready")
            {
                // Both feet can travel in a single shoulder or reaction blend.
                // Unload the larger change first, keeping the other toe fixed.
                if (_greatSwing < 0)
                {
                    float r = _greatRight.DistanceTo(right), l = _greatLeft.DistanceTo(left);
                    float distance = Mathf.Max(r, l);
                    if (distance > .025f)
                    {
                        _greatSwing = r >= l ? 0 : 1;
                        _greatFrom = r >= l ? _greatRight : _greatLeft;
                        _greatPhase = _greatWalkLift = 0f;
                        _greatClearance = Mathf.Clamp(distance * .35f, .030f, .045f);
                    }
                }
                if (_greatSwing >= 0)
                {
                    bool movingRight = _greatSwing == 0;
                    GreatContact target = movingRight ? right : left;
                    _greatPhase = Mathf.Min(1f, _greatPhase + dt / .18f);
                    float u = Mathf.SmoothStep(0f, 1f, _greatPhase);
                    float height = Mathf.Sin(Mathf.PI * _greatPhase) * _greatClearance + _greatWalkLift * (1f - u);
                    var contact = new GreatContact {
                        Toe = Vector3.Lerp(_greatFrom.Toe, target.Toe, u),
                        Level = Quaternion.Slerp(_greatFrom.Level, target.Level, u)
                    };
                    if (movingRight) { _greatRight = contact; liftR = height; }
                    else { _greatLeft = contact; liftL = height; }
                    if (_greatPhase >= 1f) _greatSwing = -1;
                }
            }
            if (_greatSwing < 0 && _stanceWeight >= .999f && _walkWeight <= 0f &&
                _greatRight.DistanceTo(right) <= .025f && _greatLeft.DistanceTo(left) <= .025f) _greatSettling = false;
            PlantGreatStance(0, 0f, _greatRight, liftR);
            PlantGreatStance(1, 0f, _greatLeft, liftL);
        }

        private void PlantGreatStance(int side, float crouch, GreatContact contact, float lift)
        {
            Transform foot = _anatomy.Foot[side], upper = _anatomy.UpperLeg[side], lower = _anatomy.LowerLeg[side];
            Vector3 ankle = foot.position;
            if (!PostureFloor(ankle, out float plate) || Mathf.Abs(plate - transform.position.y) > .09f) return;
            float depth = _anatomy.RestAnkleHeight[side] + BootPad;
            Quaternion level = contact.Level;
            // The stance leg limits dorsiflexion. Rotating around a fixed ankle
            // would push the toe through the floor. Roll about the ball instead.
            Vector3 pivot = new Vector3(0f, -depth, BootFront);
            Vector3 toe = contact.Toe;
            toe.y = plate + lift * Mathf.Lerp(1f, .55f, crouch);
            Vector3 knee = lower.position;
            Quaternion rest = _anatomy.FootRest[side];
            Quaternion frame = level;
            // A long push-off extends the leg. Bring the heel up around the
            // same toe until the ankle enters the two-bone reach sphere.
            float pitch = 0f;
            if (_greatWalking || _greatSettling)
            {
                knee = upper.position + transform.forward * .42f + transform.right * (side == 0 ? .05f : -.05f);
                float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .002f;
                while (pitch < 40f && (toe - frame * pivot - upper.position).sqrMagnitude > reach * reach)
                {
                    pitch += 2f;
                    frame = level * Quaternion.Euler(pitch, 0f, 0f);
                }
            }
            for (int pass = 0; pass < 3; pass++)
            {
                StanceLeg(side, upper, lower, foot, toe - frame * pivot, knee, frame * rest);
                Vector3 ahead = foot.rotation * Quaternion.Inverse(rest) * Vector3.forward;
                float roll = Mathf.Asin(Mathf.Clamp01(-ahead.y)) * Mathf.Rad2Deg;
                Quaternion next = level * Quaternion.Euler(Mathf.Clamp(roll, pitch, 42f) * (1f - crouch), 0f, 0f);
                if (Quaternion.Angle(frame, next) < .25f) break;
                frame = next;
            }
            StanceLeg(side, upper, lower, foot, toe - frame * pivot, knee, frame * rest);
            foot.rotation = frame * rest;
        }

        // On a level stride the low end changes from heel to toe. Lift only
        // the ankle by the missing clearance, preserving the clip's foot roll.
        private void ClearGreatSole(int side)
        {
            Transform foot = _anatomy.Foot[side];
            Vector3 ankle = foot.position;
            if (!PostureFloor(ankle, out float plate) || Mathf.Abs(plate - transform.position.y) > .09f) return;
            Quaternion rotation = foot.rotation;
            Quaternion frame = rotation * Quaternion.Inverse(_anatomy.FootRest[side]);
            float along = (frame * Vector3.forward).y;
            float low = ankle.y - (frame * Vector3.up).y * (_anatomy.RestAnkleHeight[side] + BootPad)
                - Mathf.Abs((frame * Vector3.right).y) * .055f + Mathf.Min(BootFront * along, -BootBack * along);
            if (low >= plate) return;
            ankle.y += plate - low;
            Transform lower = _anatomy.LowerLeg[side];
            StanceLeg(side, _anatomy.UpperLeg[side], lower, foot, ankle, lower.position, rotation);
            foot.rotation = rotation;
        }

        private int _greatSideSupport = -1;

        // A short stop can end while the lateral layer is still fading.
        // SettleLateralShoes then drops its anchor without a fresh entry step.
        // Keep the loaded ankle until the free shoe lands or reach runs out.
        private void ResumeGreatSideStep(bool moving)
        {
            if (!moving)
            {
                _greatSideSupport = _settleTime > StepDownTime ? 1 - _firstToLand : -1;
                return;
            }
            int side = _greatSideSupport;
            if (side < 0) return;
            _greatSideSupport = -1;
            if (!_wasStrafing || _startLateral || _entryDistance < EntryEnd || _lateralNormal.y < .99f) return;
            Vector3 free = _anatomy.Foot[1 - side].position;
            float clearance = Vector3.Dot(free - _lateralFloor, _lateralNormal) - _anatomy.RestAnkleHeight[1 - side];
            if (clearance <= .012f) return;
            Pose plant = _shoeAnchor[side];
            Transform upper = _anatomy.UpperLeg[side], lower = _anatomy.LowerLeg[side], foot = _anatomy.Foot[side];
            float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .001f;
            if ((upper.position - plant.position).sqrMagnitude > reach * reach) return;
            StanceLeg(side, upper, lower, foot, plant.position, lower.position, plant.rotation);
            foot.rotation = plant.rotation;
            _lastShoe[side] = plant;
            _greatSideSupport = side;
        }

        private int _strikeSupport = -1;
        private bool _steppingIntoStrike;
        private Vector3 _strikePlant;
        private Quaternion _strikePlantRotation;
        private float _strikeRest;

        // A cut can start on the walk. When the root stops, the walk still plays out
        // beneath the weapon layer. Leave the low boot planted while the other lands,
        // then lift it into the wider stance instead of dragging it across the floor.
        private void FinishStrikeStep(bool moving, float dt)
        {
            if (moving)
            {
                _steppingIntoStrike = true;
                _strikeSupport = -1;
                return;
            }
            if (_steppingIntoStrike)
            {
                _steppingIntoStrike = false;
                int side = _leftFoot.position.y < _rightFoot.position.y ? 1 : 0;
                Transform support = side == 1 ? _leftFoot : _rightFoot;
                if (support.position.y - transform.position.y > _anatomy.RestAnkleHeight[side] + .045f) return;
                _strikeSupport = side;
                _strikePlant = support.position;
                _strikePlantRotation = support.rotation;
                _strikeRest = 0f;
            }
            if (_strikeSupport < 0) return;
            bool left = _strikeSupport == 1;
            Transform foot = left ? _leftFoot : _rightFoot;
            Transform knee = left ? _leftLowerLeg : _rightLowerLeg;
            float settle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.24f, .46f, _strikeRest));
            float lift = Mathf.Min(.045f, .25f * Vector3.Distance(_strikePlant, foot.position));
            Vector3 ankle = Vector3.Lerp(_strikePlant, foot.position, settle) + Vector3.up * (lift * Mathf.Sin(Mathf.PI * settle));
            StanceLeg(_strikeSupport, left ? _leftUpperLeg : _rightUpperLeg, knee, foot, ankle, knee.position,
                Quaternion.Slerp(_strikePlantRotation, foot.rotation, settle));
            _strikeRest += dt;
            if (_strikeRest >= .46f) _strikeSupport = -1;
        }

        private void PoseBodyMovement(float dt)
        {
            CrouchDrop = 0f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_sliceBody ? _sliceMotion.Dead : _rig == null || !_rig.IsInPlay || _rig.IsDead || _rig.IsInFloorTransit)
#else
            if (!_sliceBody || _sliceMotion.Dead)
#endif
            {
                ResetPosture();
                return;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if ((!_sliceBody && (_rig.Movement == null || _rig.Class == null)) || _anatomy == null ||
#else
            if (_anatomy == null ||
#endif
                !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) || !(dt > 0f) || dt > .12f) return;
            Vector3 root = transform.position;
            if (_postureRig != _anatomy || Vector3.SqrMagnitude(root - _postureRoot) > .64f)
            {
                ResetPosture();
                _postureRig = _anatomy;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _postureController = _sliceBody ? null : _rig.Actor().GetComponent<CharacterController>();
#endif
                _postureRoot = root;
                _postureGrounded = true;
            }
            Vector3 travel = root - _postureRoot;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            bool crouched = _sliceBody ? _sliceMotion.Crouched : _observerStance ? _observerCrouched : _rig.Movement.IsCrouched;
#else
            bool crouched = _sliceMotion.Crouched;
#endif
            _crouchAmount = Mathf.MoveTowards(_crouchAmount, crouched ? 1f : 0f, dt / .38f);
            float vy = travel.y / dt;
            // Do not mistake a carried step up stairs for a jump. The owner uses actual
            // controller contact. A replica measures its replicated root against the floor.
            float floor = root.y;
            bool measuredFloor = false;
            if (_observerStance || _jumpPose || Mathf.Abs(travel.y) > .003f)
                measuredFloor = PostureFloor(root, out floor);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            bool grounded = _sliceBody ? _sliceMotion.Grounded : _observerStance
                ? measuredFloor && root.y - floor <= .055f
                : _postureController != null && _postureController.enabled &&
                    (_postureController.isGrounded || (_postureController.collisionFlags & CollisionFlags.Below) != 0);
#else
            bool grounded = _sliceMotion.Grounded;
#endif

            if (!_jumpPose && _postureGrounded && !grounded && vy > 1.2f &&
                (!_observerStance || (measuredFloor && root.y - floor > .055f)))
            {
                _jumpPose = true;
                _airTime = 0f;
                _landingTime = 0f;
                _takeoffFloor = _sliceBody ? _postureRoot.y : measuredFloor ? floor : _postureRoot.y;
            }
            else if (_jumpPose && grounded && vy <= .25f && _airTime >= .10f)
            {
                _jumpPose = false;
                _landingTime = .32f;
            }
            _postureGrounded = grounded;
            _postureRoot = root;
            bool great = (_mainId == "two_handed_sword" || _greatChange == GreatChange.Stowing) &&
                _table.HasShown && _table.Shown.Body.Valid;
            bool greatStance = great &&
                _standing && _stanceWeight >= .999f && _walkWeight <= 0f && _lateralWeight <= 0f &&
                _turnWeight <= 0f && _terrainWeight <= 0f && !_jumpPose && _landingTime <= 0f &&
                travel.sqrMagnitude < .00000025f;
            Vector3 along = Vector3.ProjectOnPlane(travel, Vector3.up);
            bool level = great && _crouchAmount <= 0f && !_jumpPose && _landingTime <= 0f &&
                _terrainWeight <= 0f && _lateralWeight <= 0f && _turnWeight <= 0f && Mathf.Abs(travel.y) < .02f;
            bool moving = along.sqrMagnitude > .00000025f;
            if (great && _lateralWeight > 0f && _turnWeight <= 0f && _terrainWeight <= 0f &&
                _crouchAmount <= 0f && !_jumpPose && _landingTime <= 0f)
                ResumeGreatSideStep(moving);
            else _greatSideSupport = -1;
            bool greatStride = level && moving && Mathf.Abs(Vector3.Dot(along.normalized, transform.forward)) > .90f;
            bool stopping = level && !moving && _greatPlanted;
            if (!greatStride && !stopping && (!greatStance || _crouchAmount > 0f)) _greatPlanted = _greatWalking = _greatSettling = false;
            if (_crouchAmount <= 0f && !_jumpPose && _landingTime <= 0f)
            {
                PoseTerrainStep(travel);
                if (_terrainWeight <= 0f && (_swing || _recoil) && !great && _lateralWeight <= 0f && _turnWeight <= 0f && Mathf.Abs(travel.y) <= .02f)
                    FinishStrikeStep(moving, dt);
                else
                {
                    _steppingIntoStrike = false;
                    _strikeSupport = -1;
                }
                if ((greatStance || greatStride || stopping) && _terrainWeight <= 0f)
                {
                    PoseShoeToes(1f);
                    if (greatStride) WalkGreatFeet(along, dt);
                    else TransferGreatFeet(dt);
                    return;
                }
                if (great && !greatStance && _terrainWeight <= 0f && _lateralWeight <= 0f && _turnWeight <= 0f)
                {
                    PoseShoeToes(1f);
                    ClearGreatSole(0);
                    ClearGreatSole(1);
                }
                return;
            }

            _steppingIntoStrike = false;
            _strikeSupport = -1;
            _terrainWeight = 0f;
            float crouch = Mathf.SmoothStep(0f, 1f, _crouchAmount);
            float leg = _anatomy.ThighLength[0] + _anatomy.ShinLength[0];
            float gather = 0f, compression = 0f, hold = 0f;
            if (_jumpPose)
            {
                float fromPlate = Mathf.Max(0f, root.y - _takeoffFloor);
                // Several motor ticks may pass before the first airborne render. Release
                // the planted feet by the time the root has risen one short step. Keep
                // this phase monotonic so a correction cannot replant them in mid-air.
                if (_sliceBody)
                    _airTime = Mathf.Max(_airTime, .115f * Mathf.InverseLerp(0f, leg * .22f, fromPlate));
                hold = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_airTime / .115f));
                // The first push keeps the shoes on the launch plate briefly as the
                // knees extend. As the root rises the feet fold under the moving hips.
                // The ECS motor has already launched. Adding another anticipation
                // squat here puts the eyes below their resting height for one frame.
                compression = (fromPlate + (_sliceBody ? 0f : leg * .045f)) * hold;
                float aboveFloor = measuredFloor ? root.y - floor : fromPlate;
                gather = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .55f, aboveFloor)) * (1f - hold);
                _airTime += dt;
            }
            else if (_landingTime > 0f)
            {
                float elapsed = .32f - _landingTime + dt;
                float catchWeight = elapsed < .085f ? Mathf.SmoothStep(0f, 1f, elapsed / .085f)
                    : 1f - Mathf.SmoothStep(0f, 1f, (elapsed - .085f) / .235f);
                compression = leg * .19f * catchWeight;
                _landingTime = Mathf.Max(0f, _landingTime - dt);
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            float eyeDrop = Mathf.Max(0f, _sliceBody ? _sliceMotion.StandEye - _sliceMotion.LowEye
                : _rig.Class.standEyeHeight - _rig.Class.crouchEyeHeight);
#else
            float eyeDrop = Mathf.Max(0f, _sliceMotion.StandEye - _sliceMotion.LowEye);
#endif
            Vector3 shift = -transform.forward * leg * (.135f * crouch + .030f * compression / leg);
            if (crouch > 0f && !_jumpPose) StepCrouched(travel, dt, leg);
            else { _crouchWalking = false; _crouchPlantsKnown = false; }
            Vector3 right = Target(0), left = Target(1);
            // Preserve each bone's length even at the bottom of a deep squat.
            // Ease toward the reachable bottom instead of hitting a knee limit
            // halfway through the descent and waiting there for the remaining ticks.
            float limit = Mathf.Min(MaxDrop(0, right), MaxDrop(1, left));
            // Reserve room for the lifted ankle before it passes under the hip.
            // Otherwise a different knee caps the squat every half stride and the
            // torso pops up when the swing foot passes directly below it.
            bool stepping = _crouchWalking && !_crouchSettled;
            _crouchClearance = Mathf.MoveTowards(_crouchClearance, stepping ? 1f : 0f, dt * 5f);
            if (_crouchClearance > 0f && crouch > 0f)
            {
                if (!measuredFloor) measuredFloor = PostureFloor(root, out floor);
                float reserve = Mathf.Min(MaxDropInStride(0), MaxDropInStride(1));
                limit = Mathf.Lerp(limit, Mathf.Min(limit, reserve), Mathf.SmoothStep(0f, 1f, _crouchClearance));
            }
            // The chase camera follows the reachable squat, without jump compression or weapon sway.
            CrouchDrop = Mathf.Max(0f, Mathf.Min(eyeDrop, limit) * crouch);
            float drop = Mathf.Min(limit, CrouchDrop + compression);
            shift -= Vector3.up * Mathf.Max(0f, drop);
            Remember(_hips);
            _hips.position += shift;
            Carry(_mainObject);
            Carry(_offObject);
            Carry(_utilityObject);
            Carry(_quiver);
            Place(0, right);
            Place(1, left);
            if (greatStance && !_crouchWalking && crouch < 1f)
            {
                PlantGreatStance(0, crouch, GreatTarget(0, crouch), GreatFootLift(0));
                PlantGreatStance(1, crouch, GreatTarget(1, crouch), GreatFootLift(1));
            }
            PoseShoeToes(Mathf.Max(crouch, _jumpPose || compression > 0f ? 1f : 0f));

            Vector3 Target(int side)
            {
                Vector3 goal = _anatomy.Foot[side].position;
                float rest = _anatomy.RestAnkleHeight[side] + .003f;
                if (_jumpPose)
                {
                    float lift = leg * gather * (side == 0 ? .19f : .26f);
                    goal.y = Mathf.Lerp(root.y + rest + lift, _takeoffFloor + rest, hold);
                    goal -= transform.forward * (leg * gather * (side == 0 ? .10f : .13f));
                    return goal;
                }
                // A stationary guard still changes footprints. Preserve the keyed
                // swing above the plate even at the bottom of the squat.
                float high = greatStance ? .55f * GreatFootLift(side) : 0f;
                if (_crouchWalking)
                {
                    Vector3 stride = _crouchPlants[side];
                    goal.x = Mathf.Lerp(goal.x, stride.x, crouch);
                    goal.z = Mathf.Lerp(goal.z, stride.z, crouch);
                    high = stride.y;
                }
                float plate = PostureFloor(goal, out float localFloor) ? localFloor : root.y;
                float weight = _landingTime > 0f || compression > 0f ? 1f : crouch;
                goal.y = Mathf.Lerp(goal.y, plate + rest + high, weight);
                return goal;
            }
            float MaxDropInStride(int side)
            {
                float flex = ShortestReach(_anatomy.ThighLength[side], _anatomy.ShinLength[side], KneeMostBent);
                float y = root.y + _anatomy.RestAnkleHeight[side] + .005f + leg * CrouchStepHeight;
                if (measuredFloor) y += floor - root.y;
                return _anatomy.UpperLeg[side].position.y - y - flex;
            }
            float MaxDrop(int side, Vector3 target)
            {
                Vector3 span = _anatomy.UpperLeg[side].position + shift - target;
                float shortest = ShortestReach(_anatomy.ThighLength[side], _anatomy.ShinLength[side], KneeMostBent) + .002f;
                float y = Mathf.Sqrt(Mathf.Max(0f, shortest * shortest - span.x * span.x - span.z * span.z));
                return Mathf.Max(0f, span.y - y);
            }
            void Place(int side, Vector3 ankle)
            {
                Transform upper = _anatomy.UpperLeg[side], lower = _anatomy.LowerLeg[side], foot = _anatomy.Foot[side];
                Vector3 ahead = transform.forward + (side == 0 ? .25f : -.25f) * transform.right;
                float w = _jumpPose || compression > 0f ? 1f : crouch;
                Quaternion turn = Quaternion.Slerp(foot.rotation, transform.rotation * _anatomy.FootRest[side], w);
                StanceLeg(side, upper, lower, foot, ankle, Vector3.Lerp(lower.position, upper.position + ahead * leg, w), turn);
                foot.rotation = turn;
            }
            void Carry(GameObject item)
            {
                if (item == null || !item.activeSelf || item.transform.IsChildOf(_hips)) return;
                Remember(item.transform);
                item.transform.position += shift;
            }
        }

        // A low stride travels from one planted boot to the other. The x/z coordinates
        // are world contacts; y here is the swing arc above the local plate at that boot.
        private readonly Vector3[] _crouchPlants = new Vector3[2];
        private readonly Vector3[] _crouchHome = new Vector3[2];
        private Vector3 _crouchFrom, _crouchTo;
        private int _crouchSwing, _settlingFeet;
        private const float CrouchStepHeight = .054f;
        private float _crouchStride, _crouchClearance;
        private bool _crouchWalking, _crouchPlantsKnown, _crouchSettled;

        private void StepCrouched(Vector3 travel, float dt, float leg)
        {
            travel.y = 0f;
            float distance = travel.magnitude;
            bool walking = distance > .0001f;
            Vector3 homeR = _anatomy.Foot[0].position, homeL = _anatomy.Foot[1].position;
            homeR.y = homeL.y = 0f;
            if (!_crouchWalking)
            {
                if (!walking)
                {
                    _crouchHome[0] = transform.InverseTransformPoint(homeR);
                    _crouchHome[1] = transform.InverseTransformPoint(homeL);
                    _crouchPlantsKnown = true;
                    _crouchPlants[0] = homeR;
                    _crouchPlants[1] = homeL;
                    return;
                }
                // A character can enter a crouch while already travelling.
                if (!_crouchPlantsKnown || Vector3.ProjectOnPlane(_crouchPlants[0] - transform.position, Vector3.up).sqrMagnitude > leg * leg)
                {
                    _crouchPlants[0] = homeR - travel;
                    _crouchPlants[1] = homeL - travel;
                    _crouchHome[0] = transform.InverseTransformPoint(homeR);
                    _crouchHome[1] = transform.InverseTransformPoint(homeL);
                }
                _crouchWalking = true;
                _crouchSettled = false;
                _crouchSwing = Vector3.Dot(_crouchPlants[0] - _crouchPlants[1], travel) <= 0f ? 0 : 1;
                _crouchStride = 0f;
                _settlingFeet = 0;
            }

            float step = .37f * leg;
            if (walking)
            {
                _crouchSettled = false;
                if (_settlingFeet != 0) { _settlingFeet = 0; _crouchStride = 0f; }
                if (_crouchStride == 0f)
                {
                    _crouchFrom = _crouchPlants[_crouchSwing];
                    Vector3 basePoint = transform.position + transform.right * ((_crouchSwing == 0 ? 1f : -1f) * .13f * leg);
                    _crouchTo = basePoint - travel + travel.normalized * (step * 1.5f);
                    _crouchTo.y = 0f;
                }
                _crouchStride = Mathf.Min(1f, _crouchStride + distance / step);
            }
            else
            {
                if (_crouchSettled) return;
                if (_settlingFeet == 0)
                {
                    _settlingFeet = 2;
                    _crouchStride = 0f;
                }
                if (_crouchStride == 0f)
                {
                    _crouchFrom = _crouchPlants[_crouchSwing];
                    // Recover the held crouch footprint. The outgoing Walk clip can still
                    // swing a grounded foot far forward before it gives way to Idle.
                    _crouchTo = transform.TransformPoint(_crouchHome[_crouchSwing]);
                    _crouchTo.y = 0f;
                }
                _crouchStride = Mathf.Min(1f, _crouchStride + dt / .13f);
            }

            float arc = Mathf.Sin(Mathf.PI * _crouchStride);
            var position = Vector3.Lerp(_crouchFrom, _crouchTo, Mathf.SmoothStep(0f, 1f, _crouchStride));
            // A stop can start with this boot already up. Do not lift it twice.
            position.y = Mathf.Max(position.y, CrouchStepHeight * leg * arc * arc);
            _crouchPlants[_crouchSwing] = position;
            if (_crouchStride < 1f) return;
            _crouchSwing = 1 - _crouchSwing;
            _crouchStride = 0f;
            if (!walking && --_settlingFeet == 0) _crouchSettled = true;
        }

        private readonly RaycastHit[] _postureHits = new RaycastHit[8];
        // A remote rig is initialized as a view. Its disabled motor has not been
        // assigned movement parameters and can retain the prefab's empty ground mask.
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private int PostureFloorMask => !_sliceBody && _observerStance && _rig.ClientLevelMask.value != 0
            ? _rig.ClientLevelMask.value : GroundMask;
#else
        private int PostureFloorMask => GroundMask;
#endif

        private bool PostureFloor(Vector3 point, out float y)
        {
            int hits = Physics.RaycastNonAlloc(point + Vector3.up * .32f, Vector3.down, _postureHits, 3f,
                PostureFloorMask, QueryTriggerInteraction.Ignore);
            float best = float.PositiveInfinity;
            y = transform.position.y;
            for (int i = 0; i < hits; i++)
            {
                var hit = _postureHits[i];
                if (hit.distance >= best || hit.normal.y < .45f || hit.transform.IsChildOf(transform)) continue;
                best = hit.distance;
                y = hit.point.y;
            }
            return !float.IsPositiveInfinity(best);
        }
    }
}
