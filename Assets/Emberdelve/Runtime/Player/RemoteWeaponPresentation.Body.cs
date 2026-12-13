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
            _crouchAmount = _airTime = _landingTime = 0f;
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
            _crouchAmount = Mathf.MoveTowards(_crouchAmount, crouched ? 1f : 0f, dt * 5f);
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
            float drop = eyeDrop * crouch + compression;
            if (crouch > 0f && !_jumpPose) StepCrouched(travel, dt, leg);
            else { _crouchWalking = false; _crouchPlantsKnown = false; }
            Vector3 right = Target(0), left = Target(1);
            // Preserve each bone's length even at the bottom of a deep squat.
            drop = Mathf.Min(drop, MaxDrop(0, right), MaxDrop(1, left));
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
        private float _crouchStride;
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
            position.y += .085f * leg * arc * arc;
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
