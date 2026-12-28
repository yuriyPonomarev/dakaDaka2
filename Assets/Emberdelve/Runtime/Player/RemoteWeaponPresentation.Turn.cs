using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        private readonly Vector3[] _turnFeet = new Vector3[2], _turnOffsets = new Vector3[2];
        private readonly float[] _turnFootYaw = new float[2];
        private Vector3 _turnRoot, _turnStart;
        private HumanJointRanges.Body _turnRig;
        private float _turnFacing, _turnPelvis, _turnWeight, _turnPhase, _turnStartYaw, _turnPreviousYaw;
        private int _turnFoot, _turnSteps;
        private float _landingYaw, _landingVelocity;
        private Quaternion _supportTilt = Quaternion.identity;

        // Aiming turns the controller immediately. The lower body catches up by
        // opening one foot and collecting the other around a stationary support.
        private void PoseStationaryTurn(float dt)
        {
            if ((!_sliceBody && _rig == null) || _anatomy == null || !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) ||
                _hips == null || !(dt > 0f) || dt > .12f) return;
            Vector3 root = transform.position;
            float yaw = transform.eulerAngles.y;
            Vector3 moved = root - _turnRoot;
            if (_turnRig != _anatomy || moved.sqrMagnitude > .36f || (_sliceBody ? _sliceMotion.Dead : !_rig.IsInPlay || _rig.IsDead))
            {
                _turnRig = _anatomy;
                SeedTurn(root, yaw);
                return;
            }
            float yawSpeed = Mathf.DeltaAngle(_turnPreviousYaw, yaw) / dt;
            _turnPreviousYaw = yaw;
            _turnRoot = root;
            if (moved.sqrMagnitude > .00000025f)
            {
                _turnWeight = Mathf.MoveTowards(_turnWeight, 0f, dt * 12f);
                _turnSteps = 0;
                if (_turnWeight <= 0f) SeedTurn(root, yaw);
                else ApplyTurnFeet(yaw, 0f, dt);
                return;
            }
            float error = Mathf.DeltaAngle(_turnFacing, yaw);
            if (_turnWeight <= 0f && Mathf.Abs(error) < 1f)
            {
                // Preserve the reference heading across many individually tiny mouse inputs.
                RememberIdleFeet(root, _turnFacing);
                return;
            }
            _turnWeight = Mathf.MoveTowards(_turnWeight, 1f, dt * 15f);
            if (_turnSteps == 0 && Mathf.Abs(error) >= 24f)
            {
                _turnFoot = error > 0f ? 0 : 1;
                _turnSteps = 2;
                BeginTurnStep();
            }
            float transfer = 0f;
            if (_turnSteps > 0)
            {
                _turnPhase = Mathf.Clamp01(_turnPhase + dt / (_turnSteps == 2 ? .30f : .26f));
                float u = _turnPhase * _turnPhase * (3f - 2f * _turnPhase);
                // Lead briefly into the observed turn. Once the input stops there
                // is no predicted motion, including a change of direction midway.
                float ahead = _turnSteps == 2 ? Mathf.Clamp(yawSpeed * .09f, -16f, 16f) : 0f;
                float destinationYaw = _turnFacing + Mathf.Clamp(error + ahead, -100f, 100f);
                _landingYaw = Mathf.SmoothDampAngle(_landingYaw, destinationYaw, ref _landingVelocity, .055f, 450f, dt);
                Vector3 goal = root + Quaternion.Euler(0f, _landingYaw, 0f) * _turnOffsets[_turnFoot];
                goal.y = TurnFloor(goal) + _anatomy.RestAnkleHeight[_turnFoot] + .003f;
                float length = _anatomy.ThighLength[_turnFoot] + _anatomy.ShinLength[_turnFoot];
                float arc = Mathf.Sin(Mathf.PI * _turnPhase);
                _turnFeet[_turnFoot] = Vector3.Lerp(_turnStart, goal, u) + Vector3.up * (length * .115f * arc * arc);
                _turnFootYaw[_turnFoot] = Mathf.LerpAngle(_turnStartYaw, _landingYaw, u);
                transfer = (_turnFoot == 0 ? -1f : 1f) * arc;
                _turnPelvis = Mathf.LerpAngle(_turnFootYaw[0], _turnFootYaw[1], .5f);
                if (_turnPhase >= 1f)
                {
                    _turnSteps--;
                    if (_turnSteps > 0) { _turnFoot = 1 - _turnFoot; BeginTurnStep(); }
                    else _turnFacing = _turnPelvis;
                }
            }
            ApplyTurnFeet(yaw, transfer, dt);
        }

        private void BeginTurnStep()
        {
            _turnPhase = 0f;
            _turnStart = _turnFeet[_turnFoot];
            _turnStartYaw = _landingYaw = _turnFootYaw[_turnFoot];
            _landingVelocity = 0f;
        }

        private void SeedTurn(Vector3 root, float yaw)
        {
            _turnRoot = root;
            _turnPreviousYaw = _turnFacing = _turnPelvis = yaw;
            _turnSteps = 0;
            _turnWeight = 0f;
            _supportTilt = Quaternion.identity;
            RememberIdleFeet(root, yaw);
        }

        private void RememberIdleFeet(Vector3 root, float yaw)
        {
            Quaternion inverse = Quaternion.Euler(0f, -yaw, 0f);
            for (int side = 0; side < 2; side++)
            {
                Vector3 position = _anatomy.Foot[side].position;
                _turnOffsets[side] = inverse * (position - root);
                _turnFeet[side] = position;
                _turnFootYaw[side] = yaw;
            }
        }

        private float TurnFloor(Vector3 ankle)
        {
            if (HasGroundMotion && Physics.Raycast(ankle + Vector3.up * .32f, Vector3.down,
                out var hit, .85f, GroundMask, QueryTriggerInteraction.Ignore) &&
                !hit.transform.IsChildOf(transform)) return hit.point.y;
            return transform.position.y;
        }

        private void ApplyTurnFeet(float yaw, float transfer, float dt)
        {
            Vector3 up = Vector3.up;
            Quaternion pelvisAxes = Quaternion.Euler(0f, _turnPelvis, 0f);
            // Keep the armed upper body, grips and eye together in their solved world pose.
            Transform spine = _lowerSpine != null && _lowerSpine != _hips ? _lowerSpine : _anatomy.Chest;
            if (spine == null || spine == _hips) return;
            Vector3 spineAt = spine.position;
            float spineLength = Vector3.Distance(_hips.position, spineAt);
            Quaternion spineTurn = spine.rotation;
            Remember(_hips);
            Remember(spine);
            _hips.rotation = Quaternion.AngleAxis(Mathf.DeltaAngle(yaw, _turnPelvis) * _turnWeight, up) * _hips.rotation;
            // The hips can roll below the existing lumbar joint without translating
            // that joint inside the skeleton. Limit the roll by its anatomical lever.
            _hips.position += pelvisAxes * Vector3.right * (transfer * spineLength * .26f * _turnWeight);
            float drop = 0f;
            for (int side = 0; side < 2; side++)
            {
                // 0.36 m/s, the 12 mm a frame it moved at 30 Hz; a fixed step a frame settled 4.8 times faster at 144 Hz.
                if (_turnSteps == 0 || side != _turnFoot)
                    _turnFeet[side].y = Mathf.MoveTowards(_turnFeet[side].y,
                        TurnFloor(_turnFeet[side]) + _anatomy.RestAnkleHeight[side] + .003f, .36f * dt);
                Vector3 span = _anatomy.UpperLeg[side].position - _turnFeet[side];
                float reach = .975f * (_anatomy.ThighLength[side] + _anatomy.ShinLength[side]);
                float vertical = Mathf.Sqrt(Mathf.Max(0f, reach * reach - span.x * span.x - span.z * span.z));
                drop = Mathf.Max(drop, span.y - vertical);
            }
            _hips.position -= up * (drop * _turnWeight);
            Vector3 fromSpine = _hips.position - spineAt;
            if (fromSpine.sqrMagnitude > .000001f && spineLength > .001f)
            {
                _hips.position = spineAt + fromSpine.normalized * spineLength;
                _hips.rotation = Quaternion.FromToRotation(spine.position - _hips.position,
                    spineAt - _hips.position) * _hips.rotation;
            }
            // Roll about the same lumbar point just far enough for the planted leg to
            // reach its stationary ankle. The other foot can lift. Let the previous
            // roll release across the weight transfer instead of snapping it to zero.
            _supportTilt = Quaternion.RotateTowards(_supportTilt, Quaternion.identity, dt * 110f);
            if (_turnSteps > 0)
            {
                int side = 1 - _turnFoot;
                Vector3 hipFromSpine = _supportTilt * (_anatomy.UpperLeg[side].position - spineAt);
                Vector3 ankleFromSpine = _turnFeet[side] - spineAt;
                float r = hipFromSpine.magnitude, d = ankleFromSpine.magnitude;
                if (r > .001f && d > .001f)
                {
                    float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .003f;
                    float allowed = Mathf.Acos(Mathf.Clamp((r*r + d*d - reach*reach) / (2f*r*d), -1f, 1f)) * Mathf.Rad2Deg;
                    float need = Mathf.Max(0f, Vector3.Angle(hipFromSpine, ankleFromSpine) - allowed);
                    Quaternion toward = Quaternion.FromToRotation(hipFromSpine, ankleFromSpine);
                    _supportTilt = Quaternion.RotateTowards(Quaternion.identity, toward, need) * _supportTilt;
                }
            }
            Quaternion tilt = Quaternion.Slerp(Quaternion.identity, _supportTilt, _turnWeight);
            _hips.position = spineAt + tilt * (_hips.position - spineAt);
            _hips.rotation = tilt * _hips.rotation;
            spine.rotation = spineTurn;
            for (int side = 0; side < 2; side++)
            {
                Transform upper = _anatomy.UpperLeg[side], lower = _anatomy.LowerLeg[side], foot = _anatomy.Foot[side];
                Quaternion frame = Quaternion.Euler(0f, _turnFootYaw[side], 0f);
                Vector3 knee = upper.position + frame * new Vector3(side == 0 ? .12f : -.12f, 0f, .38f);
                Quaternion shoe = Quaternion.Slerp(foot.rotation, frame * _anatomy.FootRest[side], _turnWeight);
                StanceLeg(side, upper, lower, foot, Vector3.Lerp(foot.position, _turnFeet[side], _turnWeight),
                    Vector3.Lerp(lower.position, knee, _turnWeight), shoe);
                foot.rotation = shoe;
            }
            PoseShoeToes(_turnWeight);
        }
    }
}
