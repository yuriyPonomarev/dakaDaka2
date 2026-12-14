using Emberdelve.Combat;
using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        private CharacterController _postureController;
        private HumanJointRanges.Body _postureRig;
        private Vector3 _postureRoot;
        private bool _observerStance, _observerCrouched, _postureGrounded, _jumpPose;
        private float _crouchAmount, _airTime, _takeoffFloor, _landingTime;

        // A remote client has no running movement controller for the other player.
        public void PresentObserverStance(bool? crouched)
        {
            _observerStance = crouched.HasValue;
            _observerCrouched = crouched.GetValueOrDefault();
        }

        private void ResetPosture()
        {
            _postureRig = null;
            _terrainWeight = 0f;
            _crouchPlantsKnown = false;
            _crouchWalking = false;
            _jumpPose = false;
            _crouchAmount = _crouchClearance = _airTime = _landingTime = 0f;
        }

        // A step moves the pelvis, but bent knees absorb much of its motion before it
        // reaches the eyes. Solve in body space before gaze, actions of the arms and
        // crouch/jump. There is no history of view rotation or world-space camera lag.
        private Vector3 _strideEye, _strideVelocity, _strideRoot;
        private float _strideSettle, _strideFlex, _strideLateral, _stairOffset;
        private bool _strideKnown;
        internal float RunSample { private get; set; }
        internal float LongStep { private get; set; }
        private float _strideReach;

        private void SteadyWalkingPosture(float dt)
        {
            if (!_eyeKnown || !_head || !_hips || !_body || _anatomy == null ||
                !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) || !(dt > 0f && dt <= .12f))
            {
                _strideKnown = false;
                return;
            }

            Vector3 eye = _head.position + _head.rotation * _eyeInHead;
            Vector3 local = Quaternion.Inverse(_body.rotation) * (eye - _body.position);
            Vector3 step = _body.position - _strideRoot;
            _strideRoot = _body.position;
            if (!_strideKnown || step.sqrMagnitude > .64f)
            {
                _strideKnown = true;
                _strideEye = local;
                _strideVelocity = Vector3.zero;
                _strideSettle = _strideFlex = _strideLateral = _strideReach = _stairOffset = 0f;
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
                _stairOffset = 0f;
                return;
            }

            float weight = Mathf.SmoothStep(0f, 1f, _strideSettle / .18f);
            // Compensate a small controller contact adjustment in body space.
            // Exclude stairs, takeoff and drops.
            if (_terrainWeight <= 0f && !_jumpPose && Mathf.Abs(step.y) <= .02f)
                _strideEye.y -= step.y;
            // Prepare for the lower crossover stance as the feet spread.
            float entry = _entryDistance < EntryEnd ? .055f : .03f;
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
            _strideEye = Vector3.SmoothDamp(_strideEye, local, ref _strideVelocity, .17f, Mathf.Infinity, dt);
            Vector3 shift = _body.rotation * (_strideEye - local);
            // Keep a little flexion in reserve at mid-stance, especially during
            // crossover. Do not have a straight leg lift its planted boot on a trough.
            float flex = Mathf.Lerp(.021f, .034f, _lateralWeight) * Mathf.SmoothStep(0f, 1f, _strideFlex);
            shift.y -= flex * (1f - .33f * _terrainWeight);
            // The extended walk reaches half a metre in front of the hip.
            // Reserve knee flexion before the heel arrives instead of waiting
            // until the straight leg forces the head down at touchdown.
            float longStep = Mathf.Clamp01(LongStep * 1.65f) * (1f - _lateralWeight) * (1f - _terrainWeight) * (1f - jog);
            _strideReach = Mathf.MoveTowards(_strideReach, longStep, dt * 7f);
            shift.y -= .029f * _strideReach;
            if (_terrainWeight > 0f && !_jumpPose)
            {
                // Absorb a riser in the knees, then recover continuously. Limit the
                // displacement carried across steps and leave jump timing alone.
                // On the landing let the remaining flexion unwind at the same
                // pace as the torso. A constant preload would be released twice,
                // first when the clip stops then again as the stride fades out.
                float settleTime = Mathf.Abs(step.y) <= .001f ? .12f : .03f;
                _stairOffset = Mathf.Clamp((_stairOffset - step.y) * Mathf.Exp(-dt / settleTime), -.055f, .055f);
                shift.y += _stairOffset * _terrainWeight;
            }
            else _stairOffset = 0f;
            // The crossover can traverse more than 75 mm as the forward
            // clip takes over. Allow the filter to finish that transition.
            shift = Vector3.ClampMagnitude(shift, .11f) * weight;

            shift.y += lift;
            Vector3 right = _rightFoot.position, left = _leftFoot.position;
            float runway = _body.position.y;
            if (jog > 0f)
            {
                // A grounded controller rides above the floor on its skin. At
                // touchdown the sole meets the floor, not the capsule origin.
                if (_rig != null && _rig.Movement != null && _postureGrounded && !_jumpPose &&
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
            if (_rig == null || !_rig.IsInPlay || _rig.Class == null || _rig.Movement == null ||
                !_eyeKnown || _anatomy == null || !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1)) return frame;
            Vector3 eye = frame.Eye;
            float height = eye.y - _body.position.y;
            float fullHeight = _rig.Class.standEyeHeight;
            if (height < _rig.Class.crouchEyeHeight - .001f || height >= fullHeight) return frame;
            if (!_observerStance && !_rig.Movement.IsCrouched && _crouchAmount <= 0f) return frame;
            eye.y = _body.position.y + fullHeight;
            return new SwingFrame(eye, frame.Rotation);
        }

        private void PoseBodyMovement(float dt)
        {
            if (_rig == null || !_rig.IsInPlay || _rig.IsDead || _rig.IsInFloorTransit)
            {
                ResetPosture();
                return;
            }
            if (_rig.Movement == null || _rig.Class == null || _anatomy == null ||
                !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) || !(dt > 0f) || dt > .12f) return;
            Vector3 root = transform.position;
            if (_postureRig != _anatomy || Vector3.SqrMagnitude(root - _postureRoot) > .64f)
            {
                ResetPosture();
                _postureRig = _anatomy;
                _postureController = _rig.GetComponent<CharacterController>();
                _postureRoot = root;
                _postureGrounded = true;
            }
            Vector3 travel = root - _postureRoot;
            bool crouched = _observerStance ? _observerCrouched : _rig.Movement.IsCrouched;
            _crouchAmount = Mathf.MoveTowards(_crouchAmount, crouched ? 1f : 0f, dt / .38f);
            float vy = travel.y / dt;
            // Do not mistake a carried step up stairs for a jump. The owner uses actual
            // controller contact. A replica measures its replicated root against the floor.
            float floor = root.y;
            bool measuredFloor = false;
            if (_observerStance || _jumpPose || Mathf.Abs(travel.y) > .003f)
                measuredFloor = PostureFloor(root, out floor);
            bool grounded = _observerStance
                ? measuredFloor && root.y - floor <= .055f
                : _postureController != null && _postureController.enabled &&
                    (_postureController.isGrounded || (_postureController.collisionFlags & CollisionFlags.Below) != 0);

            if (!_jumpPose && _postureGrounded && !grounded && vy > 1.2f &&
                (!_observerStance || (measuredFloor && root.y - floor > .055f)))
            {
                _jumpPose = true;
                _airTime = 0f;
                _landingTime = 0f;
                _takeoffFloor = measuredFloor ? floor : _postureRoot.y;
            }
            else if (_jumpPose && grounded && vy <= .25f && _airTime >= .10f)
            {
                _jumpPose = false;
                _landingTime = .32f;
            }
            _postureGrounded = grounded;
            _postureRoot = root;
            if (_crouchAmount <= 0f && !_jumpPose && _landingTime <= 0f)
            {
                PoseTerrainStep(travel);
                return;
            }

            _terrainWeight = 0f;
            float crouch = Mathf.SmoothStep(0f, 1f, _crouchAmount);
            float leg = _anatomy.ThighLength[0] + _anatomy.ShinLength[0];
            float takeoff = _jumpPose ? Mathf.Clamp01(_airTime / .115f) : 1f;
            float gather = 0f, compression = 0f, hold = 0f;
            if (_jumpPose)
            {
                hold = 1f - Mathf.SmoothStep(0f, 1f, takeoff);
                float fromPlate = Mathf.Max(0f, root.y - _takeoffFloor);
                // The first push keeps the shoes on the launch plate briefly as the
                // knees extend. As the root rises the feet fold under the moving hips.
                compression = fromPlate * hold + leg * .045f * hold;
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
            float eyeDrop = Mathf.Max(0f, _rig.Class.standEyeHeight - _rig.Class.crouchEyeHeight);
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
            float drop = Mathf.Min(limit, Mathf.Min(eyeDrop, limit) * crouch + compression);
            shift -= Vector3.up * Mathf.Max(0f, drop);
            Remember(_hips);
            _hips.position += shift;
            Carry(_mainObject);
            Carry(_offObject);
            Carry(_utilityObject);
            Carry(_quiver);
            Place(0, right);
            Place(1, left);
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
                float high = 0f;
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
        private int PostureFloorMask => _observerStance && _rig.ClientLevelMask.value != 0
            ? _rig.ClientLevelMask.value : _rig.Movement.GroundMask.value;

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
