using Emberdelve.Combat;
using Emberdelve.Core;
using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        private int _rapierSwing;
        private SwingFrame _rapierFrame;
        private Vector3 _rapierPoint, _rapierNormal;
        private float _rapierTouch, _rapierReboundAt, _rapierBlend;
        private bool _rapierPredicted, _rapierRightTrails, _rapierPlanted;
        private float _rapierSupport, _rapierPlant;

        // Cache the accepted grid in aim space for this loadout. Each box
        // contains every sampled segment in its group, including both ends.
        // Empty space costs one overlap query, even while the player turns.
        private sealed class RapierGrid
        {
            private const int GroupSize = 8;
            private readonly int _level = LayerMask.GetMask(GameConfig.LevelLayerName);
            private readonly Vector3[] _bases, _tips;
            private readonly Bounds[] _groups;
            private readonly Bounds _bounds;
            public readonly int Count;

            public RapierGrid(Emberdelve.Data.SwingPatternData pattern, float length, int count)
            {
                Count = count;
                _bases = new Vector3[count + 1];
                _tips = new Vector3[count + 1];
                _groups = new Bounds[count / GroupSize + 1];
                SwingFrame local = new SwingFrame(Vector3.zero, Quaternion.identity);
                for (int i = 0; i <= count; i++)
                {
                    SwingGeometry.PathSegment(local, pattern, length, i / (float)count, out _bases[i], out _tips[i]);
                    ref Bounds box = ref _groups[i / GroupSize];
                    if (i % GroupSize == 0) box = new Bounds(_bases[i], Vector3.zero);
                    else box.Encapsulate(_bases[i]);
                    box.Encapsulate(_tips[i]);
                }
                Bounds all = _groups[0];
                for (int i = 1; i < _groups.Length; i++) all.Encapsulate(_groups[i]);
                _bounds = all;
            }

            public bool Find(SwingFrame frame, out RaycastHit contact, out float fraction)
            {
                bool Blocked(Bounds box) => Physics.CheckBox(frame.Eye + frame.Rotation * box.center,
                    box.extents + Vector3.one * .002f, frame.Rotation, _level, QueryTriggerInteraction.Ignore);

                fraction = 0f;
                contact = default;
                if (!Blocked(_bounds)) return false;
                for (int group = 0; group < _groups.Length; group++)
                {
                    if (!Blocked(_groups[group])) continue;
                    int end = Mathf.Min(Count, (group + 1) * GroupSize - 1);
                    for (int i = group * GroupSize; i <= end; i++)
                    {
                        Vector3 from = frame.Eye + frame.Rotation * _bases[i];
                        Vector3 to = frame.Eye + frame.Rotation * _tips[i];
                        if (!Physics.Linecast(from, to, out var hit, _level, QueryTriggerInteraction.Ignore)) continue;
                        // Reject a grazing or receding blade at the same distance
                        // down the neighbouring segment used by the authority.
                        int other = i < Count ? i + 1 : i - 1;
                        Vector3 near = _bases[other] + (_tips[other] - _bases[other]).normalized * hit.distance;
                        Vector3 travel = frame.Eye + frame.Rotation * near - hit.point;
                        if (Vector3.Dot(travel, hit.normal) * (other - i) >= -.001f) continue;
                        if (Mathf.Abs(hit.normal.y) > .25f) return false;
                        contact = hit;
                        fraction = i / (float)Count;
                        return true;
                    }
                }
                return false;
            }
        }

        private RapierGrid _rapierGrid;

        private void ResetRapierContact()
        {
            _rapierSwing = 0;
            _rapierPredicted = _rapierPlanted = false;
            _rapierPoint = _rapierNormal = Vector3.zero;
            _rapierFrame = default;
            _rapierTouch = _rapierBlend = _rapierPlant = _rapierSupport = 0f;
            _rapierReboundAt = -1f;
        }

        // A forecast can prepare the pose, never stop gameplay or trigger feedback.
        private bool PredictRapierContact(in MeleeSwingStatus swing)
        {
            if (_rapierGrid == null || _rapierGrid.Count != swing.SampleCount)
                _rapierGrid = new RapierGrid(_pattern, _pattern.BladeLength(_main), swing.SampleCount);
            if (!_rapierGrid.Find(swing.PresentationFrame, out var hit, out float u)) return false;
            _rapierPoint = hit.point;
            _rapierNormal = hit.normal;
            _rapierTouch = swing.Timing.Windup + u * swing.Timing.Active;
            return true;
        }

        private void BraceRapier()
        {
            if (_patternId != "rapier_diagonal_rl" || !PosedFromTable || !_mainObject || (!_swing && !_recoil) || _pattern == null ||
                _rig == null || _anatomy == null || !_hips || !_lowerSpine || !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) ||
                !_rig.TryGetComponent(out MeleeCombat melee) || !melee.TryGetSwingPresentation(out var swing) ||
                swing.SampleCount <= 0 || _elapsed < _timing.Windup - .22f) return;

            bool first = _rapierSwing != swing.SwingId;
            if (first)
            {
                ResetRapierContact();
                _rapierSwing = swing.SwingId;
            }
            if (_recoil)
            {
                if (!swing.WallStopped || !swing.HasWallPoint || swing.WallNormal.sqrMagnitude < .9f ||
                    Mathf.Abs(swing.WallNormal.y) > .25f || _table.State != "recoil") return;
                _rapierPoint = swing.WallPoint;
                _rapierNormal = swing.WallNormal;
                if (_rapierReboundAt < 0f) _rapierReboundAt = swing.Elapsed;
                _rapierTouch = _rapierReboundAt;
                _rapierBlend = 1f;
            }
            else
            {
                // A change of aim or origin invalidates the geometric forecast.
                SwingFrame frame = swing.PresentationFrame;
                if (first || frame.Eye != _rapierFrame.Eye || frame.Rotation != _rapierFrame.Rotation)
                {
                    _rapierPredicted = PredictRapierContact(swing);
                    _rapierFrame = frame;
                }
                if (_elapsed > _timing.ActiveEnd + Time.fixedDeltaTime) _rapierPredicted = false;
                _rapierBlend = Mathf.MoveTowards(_rapierBlend, _rapierPredicted ? 1f : 0f, 10f * _poseDt);
            }
            if (_rapierBlend <= 0f || swing.Timing.WallRecoil <= 0f) return;
            float time = _recoil ? swing.Elapsed - _rapierTouch : Mathf.Min(0f, swing.Elapsed - _rapierTouch);
            float lead = Mathf.SmoothStep(0f, 1f, (time + .22f) / .22f);
            float returnTime = Mathf.Min(.34f, swing.Timing.WallRecoil * .7f);
            float body = lead * (1f - Mathf.SmoothStep(0f, 1f, time / returnTime)) * _rapierBlend;
            // Put the lead boot down before impact. Recover it as weight shifts
            // back, keeping the rear pivot until the original stance can take over.
            float support = Mathf.SmoothStep(0f, 1f, (time + .22f) / .060f);
            float exit = time / swing.Timing.WallRecoil;
            _rapierSupport = support * (1f - Mathf.SmoothStep(0f, 1f, (exit - .71f) / .25f)) * _rapierBlend;
            _rapierPlant = Mathf.SmoothStep(0f, 1f, (time + .22f) / .14f) *
                (1f - Mathf.SmoothStep(0f, 1f, (exit - .22f) / .32f)) * _rapierBlend;
            if (body <= 0f && _rapierSupport <= 0f) return;
            float release = (1f - Mathf.SmoothStep(0f, 1f, time / .16f)) * _rapierBlend;
            float open = Mathf.SmoothStep(0f, 1f, (time + .07f) / .07f) * release;
            float bind = Mathf.SmoothStep(0f, 1f, (time + .024f) / .018f) * release;
            CarryRapier(_mainObject.transform, body, open, bind);
        }

        // Keep the solved forearm, hand, fingers and hilt together. Open the arm
        // about its own elbow hinge, then aim the whole chain about the socket.
        private void CarryRapier(Transform hilt, float body, float reach, float bind)
        {
            Vector3 shoulder = _rightShoulder.position, elbow = _rightElbow.position;
            Vector3 tip = HiltEnd(hilt);
            Vector3 upper = elbow - shoulder, fore = _right.position - elbow, distal = tip - elbow;
            Vector3 hinge = Vector3.Cross(upper, fore);
            Vector3 target = _rapierPoint + _rapierNormal * .0005f;
            Vector3 towards = Vector3.ProjectOnPlane(target - _hips.position, Vector3.up);
            if (towards.sqrMagnitude < .01f || hinge.sqrMagnitude < 1e-9f) return;
            Vector3 forward = towards.normalized;
            Vector3 pivot = _lowerSpine.position;
            var right = Plant(_rightUpperLeg, _rightLowerLeg, _rightFoot);
            var left = Plant(_leftUpperLeg, _leftLowerLeg, _leftFoot);
            Quaternion spine = _lowerSpine.rotation, head = _head ? _head.rotation : Quaternion.identity;
            Quaternion neck = _neck ? _neck.rotation : Quaternion.identity;
            Quaternion arm = _rightShoulder.rotation, lower = _rightElbow.rotation;
            Quaternion chest = _anatomy.ChestFrame;
            Remember(_hips);
            Remember(_lowerSpine);
            Remember(_neck);
            Remember(_head);
            float extension = Mathf.Clamp01((towards.magnitude - 1.65f) / .55f);
            // A near wall does not need a lunge from the hips.
            float lean = 32f * extension * body;
            Quaternion trunk = Quaternion.AngleAxis(lean, Vector3.Cross(Vector3.up, forward));
            // Tip the pelvis under the lumbar pivot. This lets the trailing leg
            // open without forcing the lumbar joint to carry the entire bend.
            Quaternion pelvis = Quaternion.AngleAxis(lean * .55f, Vector3.Cross(Vector3.up, forward));
            _hips.position = pivot + pelvis * (_hips.position - pivot);
            _hips.rotation = pelvis * _hips.rotation;
            _lowerSpine.rotation = spine;
            trunk = InsideRanges(_anatomy.PelvisFrame, trunk * chest, HumanJointRanges.Motion.SpineTwist,
                HumanJointRanges.Motion.SpineBend, HumanJointRanges.Motion.SpineSide) * Quaternion.Inverse(chest);
            Vector3 socket = pivot + trunk * (shoulder - pivot);
            float open = Mathf.Max(0f, Vector3.Angle(upper, fore) - 24f);
            Quaternion extend = Quaternion.AngleAxis(open * reach * extension, hinge);
            Vector3 ray = extend * upper + distal;
            // The rear ankle limits how far the hips can advance at this height.
            // Settle the pelvis as the leg extends and refine the remaining axial
            // distance to the tip after each height change.
            // Roll the trailing boot about its planted toe, keeping the lead
            // sole flat. Use the same boot dimensions as the terrain solver.
            float drive = body * extension;
            float support = Mathf.Max(drive, _rapierSupport * extension);
            Vector3 startR = right.Ankle, startL = left.Ankle;
            // Retain the same support foot when a small yaw change crosses
            // the point at which the two feet are level.
            if (!_rapierPlanted)
            {
                _rapierRightTrails = Vector3.Dot(startL - startR, forward) >= 0f;
                _rapierPlanted = true;
            }
            bool rightTrails = _rapierRightTrails;
            PrepareBoot(ref right, 0, rightTrails);
            PrepareBoot(ref left, 1, !rightTrails);
            float stride = .255f * drive;
            float advance = stride;
            for (int i = 0; i < 6 && bind > 0f; i++)
            {
                Vector3 planted = RapierStep(forward * advance, right.Ankle, left.Ankle);
                float missing = (target - socket - planted).magnitude - ray.magnitude;
                if (Mathf.Abs(missing) < .00002f) break;
                // A fresh stance can start farther back than a completed turn.
                // Limit the whole step by leg size, not by a fixed adjustment
                // about the anticipated stride.
                float stance = _anatomy.ThighLength[0] + _anatomy.ShinLength[0];
                advance = Mathf.Clamp(advance + missing, 0f, .4f * stance);
            }
            Vector3 shift = RapierStep(forward * Mathf.Lerp(stride, advance, bind), right.Ankle, left.Ankle);

            if (body <= 0f)
            {
                shift = Vector3.zero;
                SeatBoot(right, 0, startR);
                SeatBoot(left, 1, startL);
                return;
            }

            Vector3 goal = target - socket - shift;
            Vector3 aimed = Vector3.Slerp(ray, goal.normalized * ray.magnitude, bind);
            // Keep the returning tip clear even while the uncorrected animation
            // is still travelling into the side wall.
            float floor = Vector3.Dot(goal, _rapierNormal) + (1f - bind) * body * (_recoil ? .1f : .03f);
            if (Vector3.Dot(aimed, _rapierNormal) < floor)
            {
                float tangent = Mathf.Sqrt(Mathf.Max(0f, aimed.sqrMagnitude - floor * floor));
                aimed = Vector3.ProjectOnPlane(aimed, _rapierNormal).normalized * tangent + _rapierNormal * floor;
            }
            Quaternion aim = Quaternion.FromToRotation(ray, aimed);
            arm = aim * extend * arm;
            lower = aim * lower;
            _hips.position += shift;
            _lowerSpine.rotation = trunk * _lowerSpine.rotation;
            // The neck counterbalances the lean. The camera still follows
            // the eye bones; the same counter-rotation is visible in profile.
            if (_neck && _neck != _head)
                _neck.rotation = Quaternion.Slerp(_neck.rotation, neck, .8f * drive);
            if (_head)
            {
                Quaternion look = head * Quaternion.Inverse(_anatomy.HeadRest);
                _head.rotation = InsideRanges(_anatomy.ChestFrame, look, HumanJointRanges.Motion.NeckTurn,
                    HumanJointRanges.Motion.NeckBend, HumanJointRanges.Motion.NeckSide) * _anatomy.HeadRest;
            }
            _rightShoulder.rotation = arm;
            _rightElbow.rotation = lower;
            hilt.SetPositionAndRotation(_rightElbow.position + aim * (hilt.position - elbow), aim * hilt.rotation);
            SeatBoot(right, 0, startR);
            SeatBoot(left, 1, startL);

            Vector3 LocalToe(int side) => Quaternion.Inverse(_anatomy.FootRest[side]) *
                new Vector3(0f, -_anatomy.RestAnkleHeight[side] - .003f, BootFront);

            void PrepareBoot(ref PlantedLeg leg, int side, bool rear)
            {
                Quaternion frame = leg.FootTurn * Quaternion.Inverse(_anatomy.FootRest[side]);
                if (!rear)
                {
                    float step = _rapierPlant;
                    Vector3 ahead = Vector3.ProjectOnPlane(frame * Vector3.forward, Vector3.up).normalized;
                    float length = .21f * Mathf.SmoothStep(0f, 1f, extension / .8f);
                    leg.Ankle += length * (step * ahead + Vector3.up * (.85f * step * (1f - step)));
                    return;
                }
                // Rotate around the ball of the foot before applying heel lift.
                // This opens the rear leg outwards instead of lifting both heels.
                Quaternion yaw = Quaternion.AngleAxis((side == 0 ? 46f : -46f) * support, Vector3.up);
                Quaternion pitch = Quaternion.AngleAxis(20f * support, frame * Vector3.right);
                Vector3 toe = leg.Ankle + leg.FootTurn * LocalToe(side);
                leg.FootTurn = yaw * pitch * leg.FootTurn;
                leg.Ankle = toe - leg.FootTurn * LocalToe(side);
            }

            void SeatBoot(PlantedLeg leg, int side, Vector3 start)
            {
                Vector3 knee = leg.Knee + shift * .55f + (leg.Ankle - start) * .5f;
                Vector3 local = LocalToe(side);
                Vector3 toe = leg.Ankle + leg.FootTurn * local;
                Quaternion shoe = leg.FootTurn;
                var ankle = HumanJointRanges.For(HumanJointRanges.Motion.Ankle);
                for (int pass = 0; pass < 4; pass++)
                {
                    StanceLeg(side, leg.Upper, leg.Lower, leg.Foot, toe - shoe * local, knee, shoe);
                    leg.Foot.rotation = shoe;
                    float angle = _readings[HumanJointRanges.Slot(HumanJointRanges.Motion.Ankle, side)];
                    if (pass == 3 || !(angle > ankle.Max - 1.9f)) break;
                    Quaternion frame = shoe * Quaternion.Inverse(_anatomy.FootRest[side]);
                    float excess = angle - ankle.Max + 2f;
                    shoe = Quaternion.AngleAxis(excess * support, frame * Vector3.right) * shoe;
                }
            }
        }

        private Vector3 RapierStep(Vector3 delta, Vector3 right, Vector3 left)
        {
            for (int side = 0; side < 2; side++)
            {
                Vector3 leg = _anatomy.UpperLeg[side].position - (side == 0 ? right : left);
                float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .025f;
                Vector3 horizontal = Vector3.ProjectOnPlane(leg + delta, Vector3.up);
                float height = Mathf.Sqrt(Mathf.Max(0f, reach * reach - horizontal.sqrMagnitude));
                delta.y = Mathf.Clamp(height - leg.y, -.16f, delta.y);
            }
            return delta;
        }
    }
}
