using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        private float _lateralPhase, _lateralWeight;

        // A diagonal still uses the normal stride. Derive the side from observed movement,
        // so the owner, a remote observer and a bot can pose the same body.
        internal float LateralWeight(Vector3 groundVelocity, bool moving, float dt)
        {
            float side = Vector3.Dot(groundVelocity, transform.right);
            float across = Mathf.Abs(side) / Mathf.Max(.001f, groundVelocity.magnitude);
            float target = moving ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.78f, .97f, across)) : 0f;
            // Reverse travel along the same path on A <-> D, including a planted
            // foot. A new stride starts only after the lateral layer has faded.
            _startLateral = _lateralWeight <= 0f && target > 0f;
            if (_startLateral)
            {
                _entrySupport = side < 0f ? 1 : 0;
                _lateralPhase = side < 0f ? .425f : .675f;
                // Only plant a stationary launch. A departing walk can have its
                // support boot 40 cm behind the hips. Holding it through another
                // half metre to the side would pull the whole torso to the floor.
                _entryDistance = _hasShoePose && _strideFlex <= .4f ? 0f : float.PositiveInfinity;
            }
            _lateralWeight = Mathf.MoveTowards(_lateralWeight, target, dt * 7f);
            return _lateralWeight;
        }

        private float _lateralJog, _entryDistance, _settleTime;
        private Vector3 _entryOrigin, _entryFootprint;
        private bool _runningEntry, _runLanding;
        private const float EntryLand = .525f, EntryRelease = .53f, Transfer = 1.27f, EntryEnd = 1.57f;
        private int _entrySupport, _firstToLand;
        private bool _startLateral, _wasStrafing, _hasShoePose, _sliceStride;
        private readonly Pose[] _lastShoe = new Pose[2], _shoeAnchor = new Pose[2];
        private const float StepDownTime = .2f;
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
            bool stationary = displacement.sqrMagnitude < .00000001f;
            if (_anatomy == null || _hips == null || !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1))
            {
                _hasShoePose = _wasStrafing = false;
                _settleTime = 0f;
                return;
            }
            // The smoothed owner root travels a fraction of a millimetre after the
            // last stride. Use the same still threshold as the idle transition.
            bool level = _sliceBody && _sliceMotion.Grounded && !_sliceMotion.Crouched && !_sliceMotion.Dead &&
                !_jumpPose && !_swing && !_recoil && !_greatWalking && !_greatSettling && _terrainWeight <= 0f;
            bool straight = level && !_wasStrafing && _lateralWeight <= 0f;
            float stillDistance = Emberdelve.AI.LocomotionGait.StandBelow * dt;
            if (straight && _standing && displacement.sqrMagnitude < stillDistance * stillDistance) stationary = true;
            bool finishStride = straight && _standing && stationary && _sliceStride && !_sliceMotion.Fresh;
            _sliceStride = straight && !_standing;
            if (!stationary) _settleTime = 0f;
            if (_hasShoePose && (_startLateral || (stationary && _wasStrafing) || finishStride))
            {
                _shoeAnchor[0] = _lastShoe[0];
                _shoeAnchor[1] = _lastShoe[1];
                // A finished turn still holds the feet after SettleLateralShoes.
                // Start from those final world contacts and transfer ownership now,
                // or the fading turn will drag both shoes for two more frames.
                if (_startLateral && !stationary && _turnRig == _anatomy &&
                    _turnWeight >= 1f && _turnSteps == 0 &&
                    (transform.position - _turnRoot).sqrMagnitude <= .36f)
                {
                    for (int side = 0; side < 2; side++)
                    {
                        Quaternion frame = Quaternion.Euler(0f, _turnFootYaw[side], 0f);
                        _shoeAnchor[side] = new Pose(_turnFeet[side], frame * _anatomy.FootRest[side]);
                    }
                    _turnWeight = 0f;
                }
                if (stationary)
                {
                    if (finishStride)
                    {
                        // Crossfading Run directly to the armed stance spreads both
                        // boots along the floor. Reuse the two separate landing arcs.
                        _lateralFloor = transform.position;
                        _lateralNormal = transform.up;
                    }
                    _firstToLand = _lastShoe[0].position.y > _lastShoe[1].position.y ? 0 : 1;
                    _settleTime = 2f * StepDownTime;
                }
            }
            _wasStrafing = !stationary && _lateralWeight > 0f;
            if (_lateralWeight <= 0f) return;
            Vector3 right = transform.right, forward = transform.forward, up = transform.up;
            float leg = _anatomy.ThighLength[0] + _anatomy.ShinLength[0];
            // Observers have no sprint key. The avatar's filtered velocity can
            // still say Walk when the root has already accelerated into a run.
            // Use the same class threshold on this tick's actual lateral travel
            // so the step and its cycle length change together, before touchdown.
            if (!stationary && _entryDistance < EntryEnd && !running && dt > 0f && HasGroundMotion)
            {
                float walk = _sliceMotion.Walk;
                float sprint = _sliceMotion.Sprint;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (!_sliceBody)
                {
                    walk = _rig.Movement.ResolveGroundSpeed(false, false);
                    sprint = _rig.Movement.ResolveGroundSpeed(true, false);
                }
#endif
                float speed = Mathf.Abs(Vector3.Dot(displacement, right)) / dt;
                running = sprint > walk && speed > Mathf.Lerp(walk, sprint, .65f);
            }
            if (!stationary) _lateralJog = Mathf.MoveTowards(_lateralJog, running ? 1f : 0f, dt * 7f);
            float cycle = leg * Mathf.Lerp(1.65f, 2.26f, _lateralJog);
            float distance = Mathf.Clamp(Vector3.Dot(displacement, right), -cycle * .4f, cycle * .4f);
            if (_startLateral) _entryOrigin = transform.position - displacement;
            // A late acceleration can change the next swing but must never
            // translate the footprint that is currently bearing weight.
            if (!stationary && _entryDistance < EntryLand) _runLanding = _runningEntry = running;
            else if (!stationary && _entryDistance < 1.04f && running) _runningEntry = true;
            if (_entryDistance < EntryEnd)
            {
                if (distance * (_entrySupport == 0 ? 1f : -1f) < 0f) _entryDistance = EntryEnd;
                else _entryDistance += Mathf.Abs(distance);
            }
            _lateralPhase = Mathf.Repeat(_lateralPhase + distance / cycle, 1f);
            float swingEnd = Mathf.Lerp(.632f, .79f, _lateralJog);
            float halfWidth = leg * Mathf.Lerp(.105f, .125f, _lateralJog);
            // Both directions use the same stagger: left in front, right behind.
            // Leave room for the whole boot when the ankles exchange sides.
            Vector3 centre = transform.position - forward * (.075f * leg);

            Vector3 ground = transform.position;
            Vector3 normal = up;
            if (HasGroundMotion && Physics.Raycast(ground + up * .38f, -up, out var hit, .66f,
                GroundMask, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(transform))
            {
                ground = hit.point;
                normal = hit.normal;
            }

            _lateralFloor = ground;
            _lateralNormal = normal;
            Vector3 rightGoal = Ankle(0), leftGoal = Ankle(1);
            // The forward clip has its own horizontal sway and stride. Replace it
            // in the common rig so the hip is centred between the two tracks.
            Vector3 hip = _hips.position;
            float transfer = Mathf.Cos(2f * Mathf.PI * (_lateralPhase - .5f * swingEnd));
            Vector3 shift = Vector3.ProjectOnPlane(centre - hip, up) - right * (.015f * leg * transfer);
            float rise = Mathf.Lerp(.035f, .021f, _lateralJog) * transfer * transfer;
            // The reference's side walk (AS_Stand_WalkL/R) carries the pelvis 1.2 cm below its forward walk (AS_Stand_WalkF)
            // and 0.8 cm below its idle, bobbing 6.4 cm. Set 10.5 % of the leg below rest, ours sank 6-7 cm below our forward
            // walk and took the eye with it (15 Dec 2026). The reach of both legs still limits it below.
            float height = ground.y + _anatomy.RestHipsHeight - leg * (.035f - rise);
            height = Mathf.Min(height, ReachableHip(0, _rightUpperLeg, rightGoal), ReachableHip(1, _leftUpperLeg, leftGoal));
            // Reserve enough reach for the shoe that is actually bearing weight.
            // A blended forward clip can otherwise pull that contact off the floor.
            if (_wasStrafing && !_runningEntry && _entryDistance >= EntryRelease && _entryDistance < EntryEnd)
            {
                // In the walk the second foot is in stance by this distance.
                // Evaluate the same track ahead so the shoe finishes its travel
                // before contact, including when a previous run changed the phase.
                float ahead = (1.46f - _entryDistance) * (_entrySupport == 0 ? 1f : -1f);
                _entryFootprint = Ankle(_entrySupport, ahead);
            }
            if (_wasStrafing && _entryDistance < (_runningEntry ? 1.04f : Transfer))
            {
                int planted = _entryDistance < EntryLand ? _entrySupport : 1 - _entrySupport;
                Vector3 contact = _entryDistance < EntryLand ? _shoeAnchor[planted].position : FirstLanding(planted);
                contact += normal * (_anatomy.RestAnkleHeight[planted] + .003f - Vector3.Dot(contact - ground, normal));
                float limit = ReachableHip(planted, planted == 0 ? _rightUpperLeg : _leftUpperLeg, contact, _lateralWeight, true);
                height = Mathf.Min(height, hip.y + (limit - hip.y) / _lateralWeight);
            }
            Remember(_hips);
            _hips.position += _lateralWeight * (shift + up * (height - hip.y));

            var groundTurn = Quaternion.FromToRotation(up, normal) * transform.rotation;
            Place(0, _rightUpperLeg, _rightLowerLeg, _rightFoot, rightGoal);
            Place(1, _leftUpperLeg, _leftLowerLeg, _leftFoot, leftGoal);
            PoseShoeToes(_lateralWeight);

            Vector3 Ankle(int side, float offset = 0f)
            {
                float anatomical = side == 0 ? 1f : -1f;
                float phase = Mathf.Repeat(_lateralPhase + (side == 0 ? 0f : .5f) + offset / cycle, 1f);
                float u = Mathf.Clamp01(phase / swingEnd);
                float progress = Mathf.SmoothStep(0f, 1f, u);
                if (_runningEntry && side == _entrySupport && _entryDistance > 1.04f && _entryDistance < EntryEnd)
                {
                    // Finish horizontal braking before the sole settles. A left
                    // stride traverses this same cyclic track in reverse.
                    float remaining = side == 0 ? 1f - u : u;
                    float lockWeight = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.08f, .16f, remaining));
                    progress = Mathf.Lerp(progress, side == 0 ? 1f : 0f, lockWeight);
                }
                float along = cycle * (progress - phase - (1f - swingEnd) * .5f);
                float arc = Mathf.Sin(Mathf.PI * u);
                // Only the airborne rear shoe arcs back around the front knee.
                // Keep the entire contact interval on a straight, stationary track.
                float clearance = Mathf.InverseLerp(.125f, .625f, arc * arc) * Mathf.InverseLerp(.36f, .19f, phase);
                float track = side == 0 ? -.195f - .09f * (1f - _lateralJog) * Mathf.SmoothStep(0f, 1f, clearance)
                                        : Mathf.Lerp(.29f, .195f, _lateralJog);
                Vector3 goal = centre + right * (anatomical * halfWidth + along + offset) + forward * (track * leg);
                goal -= up * (Vector3.Dot(goal - ground, normal) / Mathf.Max(.45f, Vector3.Dot(up, normal)));
                return goal + up * (_anatomy.RestAnkleHeight[side] + .003f + leg * Mathf.Lerp(.115f, .16f, _lateralJog) * arc * arc);
            }

            float ReachableHip(int side, Transform upper, Vector3 goal, float shiftWeight = 1f, bool supporting = false)
            {
                float length = (supporting && !_runningEntry && _entryDistance >= EntryLand ? .998f : .991f) * (_anatomy.ThighLength[side] + _anatomy.ShinLength[side]);
                float planar = Vector3.ProjectOnPlane(upper.position + shift * shiftWeight - goal, up).sqrMagnitude;
                return goal.y + Mathf.Sqrt(Mathf.Max(0f, length * length - planar)) - (upper.position.y - hip.y);
            }

            void Place(int side, Transform upper, Transform lower, Transform foot, Vector3 goal)
            {
                float anatomical = side == 0 ? 1f : -1f;
                // On the crossover keep the front knee ahead and the rear knee to the outside.
                float cross = Mathf.InverseLerp(.16f, -.15f, Vector3.Dot(rightGoal - leftGoal, right));
                float outward = Mathf.Lerp(side == 0 ? .24f : -.155f, side == 0 ? .4f : -.04f, cross * (1f - _lateralJog));
                Vector3 knee = upper.position + (forward * .32f + right * outward) * leg;
                Quaternion shoe = Quaternion.AngleAxis(anatomical * 11f + 6f, normal) * groundTurn * _anatomy.FootRest[side];
                Quaternion turn = Quaternion.Slerp(foot.rotation, shoe, _lateralWeight);
                StanceLeg(side, upper, lower, foot, Vector3.Lerp(foot.position, goal, _lateralWeight),
                    Vector3.Lerp(lower.position, knee, _lateralWeight), turn);
                // The weight-bearing sole sets the ankle frame after the knee solve.
                foot.rotation = turn;
            }
        }
        // Integrate a short acceleration, constant speed and braking. Keep the
        // ends still while the toes leave or regain contact with the floor.
        private static float EntryTravel(float u)
        {
            float t = Mathf.InverseLerp(.035f, .965f, u);
            float edge = Mathf.Min(t, 1f - t);
            const float ramp = .14f;
            float travel = (edge < ramp ? edge * edge / (2f * ramp) : edge - .5f * ramp) / (1f - ramp);
            return t < .5f ? travel : 1f - travel;
        }

        private Vector3 FirstLanding(int side) => _entryOrigin
            + transform.right * ((_entrySupport == 0 ? 1f : -1f) * (_runLanding ? .73f : .80f))
            + transform.forward * (side == 0 ? -.215f : .17f);

        // Save the final, armed pose rather than the underlying Walk animation.
        // On release the higher shoe completes its swing first. The other stays
        // at its world contact until that transfer, then steps into the idle pose.
        private void SettleLateralShoes()
        {
            if (_anatomy == null || !_rightFoot || !_leftFoot) return;
            // A simulated observer can still be in Run for several ticks after
            // translation stops. Start the lift now but wait for an idle destination
            // before advancing the shoe towards a possibly moving animation target.
            bool settling = _settleTime > 0f;
            float remaining = Mathf.Max(0f, _settleTime - _poseDt);
            if (settling && !_standing && _lateralWeight >= 1f)
                remaining = Mathf.Max(remaining, 1.84f * StepDownTime);
            bool entering = _hasShoePose && _wasStrafing && _entryDistance < EntryEnd;
            if (_lateralNormal.sqrMagnitude > .5f && (settling || entering || (_lateralWeight > 0f && _lateralWeight < 1f)))
            {
                PoseShoeToes(settling ? Mathf.Clamp01(_settleTime / .08f) : 1f);
                Settle(0, _rightUpperLeg, _rightLowerLeg, _rightFoot);
                Settle(1, _leftUpperLeg, _leftLowerLeg, _leftFoot);
            }
            _lastShoe[0] = new Pose(_rightFoot.position, _rightFoot.rotation);
            _lastShoe[1] = new Pose(_leftFoot.position, _leftFoot.rotation);
            _hasShoePose = true;
            _settleTime = remaining;

            void Settle(int side, Transform upper, Transform lower, Transform foot)
            {
                if (!upper || !lower || !foot) return;
                Vector3 normal = _lateralNormal;
                Vector3 ankle = foot.position;
                Quaternion current = foot.rotation;
                float soleDepth = _anatomy.RestAnkleHeight[side] + .003f;
                if (entering)
                {
                    // The standing shoe is a world anchor. The other lands on a
                    // fixed footprint, independent of Walk/Run blend and root speed.
                    Pose start = _shoeAnchor[side];
                    bool support = side == _entrySupport;
                    Vector3 landing = FirstLanding(side);
                    float u = support ? 0f : Mathf.Clamp01(_entryDistance / EntryLand);
                    // Cover a little more distance early, before the root reaches full speed.
                    float pulse = u * (1f - u);
                    float stride = EntryTravel(u + .6f * pulse * pulse);
                    float arc = Mathf.Sin(Mathf.PI * u);
                    Vector3 planted = Vector3.Lerp(start.position, landing, stride);
                    planted += normal * (soleDepth + .105f * arc * Mathf.Lerp(.3f, 1f, arc) - Vector3.Dot(planted - _lateralFloor, normal));
                    var groundTurn = Quaternion.FromToRotation(transform.up, normal) * transform.rotation;
                    var shoe = Quaternion.AngleAxis(side == 0 ? 17f : -5f, normal) * groundTurn * _anatomy.FootRest[side];
                    var facing = Quaternion.Slerp(start.rotation, shoe, stride);
                    if (_runningEntry)
                    {
                        // A run has a flight phase. Join the live swing before its
                        // apex instead of outrunning it with a fixed walking step.
                        float handoff = support ? Mathf.InverseLerp(EntryRelease, 1.04f, _entryDistance)
                            : Mathf.InverseLerp(1.04f, EntryEnd, _entryDistance);
                        // Pick up the swing while it is still accelerating to avoid
                        // adding the blend velocity at the fastest point of the arc.
                        float blend = support ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(EntryRelease, .735f, _entryDistance))
                            : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .92f, handoff));
                        ankle = Vector3.Lerp(planted, ankle, blend);
                        current = Quaternion.Slerp(facing, current, blend);
                        float height = soleDepth + .075f * Mathf.Sin(Mathf.PI * handoff);
                        ankle += normal * Mathf.Max(0f, height - Vector3.Dot(ankle - _lateralFloor, normal));
                    }
                    else if (support && _entryDistance < EntryRelease)
                    {
                        ankle = planted;
                        current = facing;
                    }
                    else if (support)
                    {
                        float u2 = Mathf.InverseLerp(EntryRelease, 1.315f, _entryDistance);
                        float travel = EntryTravel(u2);
                        float join = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.34f, 1.46f, _entryDistance));
                        Vector3 swing = Vector3.Lerp(planted, _entryFootprint, travel);
                        float lift = .095f * Mathf.Sin(Mathf.PI * u2) * Mathf.Clamp01((1f - u2) * 4f);
                        swing += normal * (soleDepth + lift - Vector3.Dot(swing - _lateralFloor, normal));
                        ankle = Vector3.Lerp(swing, ankle, join);
                        current = Quaternion.Slerp(facing, current, travel);
                    }
                    else
                    {
                        // This shoe carries weight until the other is close to
                        // touchdown. The ongoing gait supplies the next lift.
                        // Lift the departing shoe before moving it sideways. At
                        // 4.3 m/s the old handoff moved a loaded heel 33 mm in 1/30 s.
                        float release = Mathf.InverseLerp(Transfer, 1.44f, _entryDistance);
                        float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.15f, 1f, release));
                        float lift = .016f * Mathf.Sin(Mathf.PI * release);
                        ankle = Vector3.Lerp(planted, ankle, blend) + normal * lift;
                        current = Quaternion.Slerp(facing, current, blend);
                    }
                }
                else if (settling)
                {
                    Pose start = _shoeAnchor[side];
                    float progress = Mathf.Clamp01(2f - remaining / StepDownTime - (side == _firstToLand ? 0f : 1f));
                    float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.19f, .81f, progress));
                    float step = Vector3.ProjectOnPlane(ankle - start.position, normal).magnitude;
                    float lift = Mathf.Lerp(.025f, .095f, Mathf.InverseLerp(.04f, .35f, step));
                    ankle = Vector3.Lerp(start.position, ankle, blend) + normal * (lift * Mathf.Sin(Mathf.PI * progress));
                    current = Quaternion.Slerp(start.rotation, current, blend);
                    if (progress > 0f && progress < 1f)
                    {
                        // A fading Run can put a toe below the floor. Measure the lift
                        // above the actual floor rather than above that incoming pose.
                        float clearance = soleDepth + .072f * Mathf.Sin(Mathf.PI * progress);
                        ankle += normal * Mathf.Max(0f, clearance - Vector3.Dot(ankle - _lateralFloor, normal));
                    }
                }
                float ankleHeight = Vector3.Dot(ankle - _lateralFloor, normal);
                ankle += normal * Mathf.Max(0f, soleDepth - ankleHeight);
                Vector3 shoeUp = current * Quaternion.Inverse(_anatomy.FootRest[side]) * Vector3.up;
                Quaternion level = Quaternion.FromToRotation(shoeUp, normal) * current;
                // The shoe extends on both sides of the ankle. A half-shin bounds its
                // horizontal reach on these humanoids; a lifted shoe can retain its pitch.
                float radius = .6f * _anatomy.ShinLength[side];
                float tilt = Mathf.Asin(Mathf.Clamp01((ankleHeight - soleDepth) / radius)) * Mathf.Rad2Deg;
                Quaternion turn = Quaternion.RotateTowards(level, current, tilt);
                if ((ankle - foot.position).sqrMagnitude > 1e-10f)
                    StanceLeg(side, upper, lower, foot, ankle, lower.position, turn);
                Remember(foot);
                foot.rotation = turn;
            }
        }
    }
}
