using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        private float _lateralPhase, _lateralWeight;
        private int _leadSign;

        // A diagonal still uses the normal stride. Derive the side from observed movement,
        // so the owner, a remote observer and a bot can pose the same body.
        internal float LateralWeight(Vector3 groundVelocity, bool moving, float dt)
        {
            float side = Vector3.Dot(groundVelocity, transform.right);
            float across = Mathf.Abs(side) / Mathf.Max(.001f, groundVelocity.magnitude);
            float target = moving ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.78f, .97f, across)) : 0f;
            int sign = side < 0f ? -1 : 1;
            if (_lateralWeight > 0f && sign != _leadSign) target = 0f;
            if (_lateralWeight <= 0f)
            {
                _leadSign = sign;
                _lateralPhase = 0f;
            }
            _lateralWeight = Mathf.MoveTowards(_lateralWeight, target, dt * 9f);
            return _lateralWeight;
        }

        private float _lateralJog, _lateralStopTime;
        private Vector3 _lateralFloor, _lateralNormal;
        private HumanJointRanges.Body _shoeRig;
        private readonly System.Collections.Generic.List<Transform> _toeBones = new System.Collections.Generic.List<Transform>();
        private readonly System.Collections.Generic.List<Quaternion> _toeRest = new System.Collections.Generic.List<Quaternion>();

        // The foot drives the back of the boot. On the LowPoly rigs its front is also
        // skinned to the individual toes, which still carry the underlying Run clip.
        private void PoseShoeToes(float amount)
        {
            if (_shoeRig != _anatomy)
            {
                _shoeRig = _anatomy;
                _toeBones.Clear();
                _toeRest.Clear();
                var animator = _anatomy.Root.GetComponent<Animator>();
                if (animator != null && animator.avatar != null)
                {
                    var skeleton = animator.avatar.humanDescription.skeleton;
                    BindToes(_leftFoot);
                    BindToes(_rightFoot);

                    void BindToes(Transform foot)
                    {
                        foreach (var bone in foot.GetComponentsInChildren<Transform>())
                        {
                            if (bone == foot) continue;
                            foreach (var rest in skeleton)
                            {
                                if (rest.name != bone.name) continue;
                                _toeBones.Add(bone);
                                _toeRest.Add(rest.rotation);
                                break;
                            }
                        }
                    }
                }
            }
            for (int i = 0; i < _toeBones.Count; i++)
            {
                Remember(_toeBones[i]);
                _toeBones[i].localRotation = Quaternion.Slerp(_toeBones[i].localRotation, _toeRest[i], amount);
            }
        }

        // In stance the shoe has zero world travel. In swing its world position moves
        // smoothly from that contact to the next. Subtract the travelled root distance
        // once to express this path in the moving body frame.
        internal void PoseLateralStep(Vector3 displacement, bool running, float dt)
        {
            if (displacement.sqrMagnitude > .00000001f)
                _lateralStopTime = 0f;
            else if (_lateralWeight > 0f)
                _lateralStopTime = .15f; // fixed-time handoff to the standing clip
            else
                _lateralStopTime = Mathf.Max(0f, _lateralStopTime - dt);
            if (_lateralWeight <= 0f || _anatomy == null || _hips == null ||
                !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1)) return;
            Vector3 right = transform.right, forward = transform.forward, up = transform.up;
            float leg = _anatomy.ThighLength[0] + _anatomy.ShinLength[0];
            _lateralJog = Mathf.MoveTowards(_lateralJog, running ? 1f : 0f, dt * 7f);
            float cycle = leg * Mathf.Lerp(1.24f, 1.94f, _lateralJog);
            float distance = Mathf.Clamp(Vector3.Dot(displacement, right) * _leadSign, 0f, cycle * .4f);
            _lateralPhase = Mathf.Repeat(_lateralPhase + distance / cycle, 1f);
            float swingEnd = Mathf.Lerp(.5f, .72f, _lateralJog);
            float halfWidth = cycle * Mathf.Lerp(.25f, .19f, _lateralJog) + .075f * leg;

            Vector3 ground = transform.position;
            Vector3 normal = up;
            if (_rig.Movement != null && Physics.Raycast(ground + up * .38f, -up, out var hit, .66f,
                _rig.Movement.GroundMask, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(transform))
            {
                ground = hit.point;
                normal = hit.normal;
            }

            _lateralFloor = ground;
            _lateralNormal = normal;
            Vector3 rightGoal = Ankle(0), leftGoal = Ankle(1);
            // Lower into a broad stance as the feet separate; neither support has
            // to give up its contact because the source clip stood too tall.
            Vector3 hip = _hips.position;
            float support = Mathf.Sin(2f * Mathf.PI * _lateralPhase);
            Vector3 shift = right * (-_leadSign * .035f * leg * support);
            float height = ground.y + _anatomy.RestHipsHeight - leg * Mathf.Lerp(.045f, .065f, _lateralJog);
            height = Mathf.Min(height, ReachableHip(0, _rightUpperLeg, rightGoal), ReachableHip(1, _leftUpperLeg, leftGoal));
            Remember(_hips);
            _hips.position += _lateralWeight * (shift + up * (height - hip.y));

            var groundTurn = Quaternion.FromToRotation(up, normal) * transform.rotation;
            Place(0, _rightUpperLeg, _rightLowerLeg, _rightFoot, rightGoal);
            Place(1, _leftUpperLeg, _leftLowerLeg, _leftFoot, leftGoal);
            PoseShoeToes(_lateralWeight);

            Vector3 Ankle(int side)
            {
                float anatomical = side == 0 ? 1f : -1f;
                float phase = Mathf.Repeat(_lateralPhase + (anatomical == _leadSign ? 0f : .5f), 1f);
                float u = Mathf.Clamp01(phase / swingEnd);
                float along = cycle * (Mathf.SmoothStep(0f, 1f, u) - phase - (1f - swingEnd) * .5f);
                Vector3 goal = ground + right * (anatomical * halfWidth + _leadSign * along) + forward * (anatomical * .045f * leg);
                goal -= up * (Vector3.Dot(goal - ground, normal) / Mathf.Max(.45f, Vector3.Dot(up, normal)));
                float arc = Mathf.Sin(Mathf.PI * u);
                return goal + up * (_anatomy.RestAnkleHeight[side] + .003f + leg * Mathf.Lerp(.095f, .19f, _lateralJog) * arc * arc);
            }

            float ReachableHip(int side, Transform upper, Vector3 goal)
            {
                float length = .975f * (_anatomy.ThighLength[side] + _anatomy.ShinLength[side]);
                float planar = Vector3.ProjectOnPlane(upper.position + shift - goal, up).sqrMagnitude;
                return goal.y + Mathf.Sqrt(Mathf.Max(0f, length * length - planar)) - (upper.position.y - hip.y);
            }

            void Place(int side, Transform upper, Transform lower, Transform foot, Vector3 goal)
            {
                float anatomical = side == 0 ? 1f : -1f;
                Vector3 knee = upper.position + (forward * .26f + right * (anatomical * .34f)) * leg;
                Quaternion shoe = Quaternion.AngleAxis(anatomical * 12f + _leadSign * 9f, normal) * groundTurn * _anatomy.FootRest[side];
                Quaternion turn = Quaternion.Slerp(foot.rotation, shoe, _lateralWeight);
                StanceLeg(side, upper, lower, foot, Vector3.Lerp(foot.position, goal, _lateralWeight),
                    Vector3.Lerp(lower.position, knee, _lateralWeight), turn);
                // The weight-bearing sole sets the ankle frame after the knee solve.
                foot.rotation = turn;
            }
        }
        // A stationary root can still have the outgoing Run clip and an armed leg pose.
        // Leave the raised ankle free. Near the floor, limit only the tilt that the
        // height of that ankle permits, after the last weapon solve.
        private void SettleLateralShoes()
        {
            if (_lateralStopTime <= 0f || _lateralWeight >= 1f || _anatomy == null ||
                _lateralNormal.sqrMagnitude < .5f) return;
            PoseShoeToes(1f);
            Settle(0, _rightUpperLeg, _rightLowerLeg, _rightFoot);
            Settle(1, _leftUpperLeg, _leftLowerLeg, _leftFoot);

            void Settle(int side, Transform upper, Transform lower, Transform foot)
            {
                if (!upper || !lower || !foot) return;
                Vector3 normal = _lateralNormal;
                float ankleHeight = Vector3.Dot(foot.position - _lateralFloor, normal);
                float soleDepth = _anatomy.RestAnkleHeight[side] + .003f;
                Vector3 ankle = foot.position + normal * Mathf.Max(0f, soleDepth - ankleHeight);
                Quaternion current = foot.rotation;
                Vector3 shoeUp = current * Quaternion.Inverse(_anatomy.FootRest[side]) * Vector3.up;
                Quaternion level = Quaternion.FromToRotation(shoeUp, normal) * current;
                // The shoe extends on both sides of the ankle. A half-shin bounds its
                // horizontal reach on these humanoids; a lifted shoe can retain its pitch.
                float radius = .6f * _anatomy.ShinLength[side];
                float tilt = Mathf.Asin(Mathf.Clamp01((ankleHeight - soleDepth) / radius)) * Mathf.Rad2Deg;
                Quaternion turn = Quaternion.RotateTowards(level, current, tilt);
                if (ankleHeight < soleDepth)
                    StanceLeg(side, upper, lower, foot, ankle, lower.position, turn);
                Remember(foot);
                foot.rotation = turn;
            }
        }
    }
}
