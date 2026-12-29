#if UNITY_EDITOR || DEVELOPMENT_BUILD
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
            private readonly int _level = LayerMask.GetMask(Emberdelve.Components.LegacyLayers.Level);
            private readonly Vector3[] _bases, _tips;
            private readonly Bounds[] _groups;
            private readonly Bounds _bounds;
            public readonly int Count;

            public readonly float Pitch, Radius;

            public RapierGrid(IBladeSamples warning, float pitch)
            {
                int count = Count = warning.SampleCount;
                Pitch = pitch;
                Radius = warning.SweepRadius;
                _bases = new Vector3[count + 1];
                _tips = new Vector3[count + 1];
                _groups = new Bounds[count / GroupSize + 1];
                SwingFrame local = new SwingFrame(Vector3.zero, 0f, pitch);
                Quaternion inverse = Quaternion.Inverse(local.Rotation);
                for (int i = 0; i <= count; i++)
                {
                    warning.SegmentAt(local, i, out var a, out var b);
                    _bases[i] = inverse * a;
                    _tips[i] = inverse * b;
                    ref Bounds box = ref _groups[i / GroupSize];
                    if (i % GroupSize == 0) box = new Bounds(_bases[i], Vector3.zero);
                    else box.Encapsulate(_bases[i]);
                    box.Encapsulate(_tips[i]);
                }
                Bounds all = _groups[0];
                for (int i = 1; i < _groups.Length; i++) all.Encapsulate(_groups[i]);
                _bounds = all;
            }

            public bool EarlierShield(SwingFrame frame, GuardShieldShape shield, float radius,
                ref int end, out Vector3 sample)
            {
                for (int i = 0; i < end; i++)
                {
                    Vector3 a = frame.Eye + frame.Rotation * _bases[i];
                    Vector3 b = frame.Eye + frame.Rotation * _tips[i];
                    if (!shield.TrySweep(a, b, radius, out float distance)) continue;
                    sample = a + (b - a).normalized * distance;
                    end = i;
                    return true;
                }
                sample = default;
                return false;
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
                        if (!WallContactRules.EntersWall(Vector3.Dot(travel, hit.normal) * (other - i), Count)) continue;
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
            _rapierApproach = default;
            _rapierGuardExit = _rapierCheckedGuard = _rapierShieldAhead = false;
            _rapierShieldPoint = _rapierShieldOffset = default;
            _rapierDefender = null;
            _rapierGuardFrame = default;
            _rapierShieldTouch = _rapierExtraStep = 0f;
        }

        // A forecast can prepare the pose, never stop gameplay or trigger feedback.
        private bool PredictRapierContact(in PreviewSwing swing)
        {
            float pitch = -BodyAimOffset.PitchOf(swing.PresentationFrame.Rotation);
            if (_rapierGrid == null || _rapierGrid.Count != swing.SampleCount || Mathf.Abs(pitch - _rapierGrid.Pitch) > .5f)
                _rapierGrid = new RapierGrid(PreviewScene.BladeSamples(_pattern, _main, pitch, swing.SampleCount), pitch);
            if (!_rapierGrid.Find(swing.PresentationFrame, out var hit, out float u)) return false;
            _rapierPoint = hit.point;
            _rapierNormal = hit.normal;
            _rapierTouch = swing.Timing.Windup + u * swing.Timing.Active;
            return true;
        }

        private bool _rapierCheckedGuard, _rapierShieldAhead;
        private float _rapierShieldTouch, _rapierExtraStep;
        private IPreviewBody _rapierDefender;
        private Vector3 _rapierShieldOffset;
        private SwingFrame _rapierGuardFrame;
        private Vector3 _rapierShieldPoint;
        private static readonly Collider[] NearbyGuards = new Collider[8];

        // One local check when committing to a near-wall cut. This only aims
        // the arm. The wall forecast still drives the feet, and authority
        // still decides whether the shield actually stops this swing.
        private void CheckRapierGuard(in PreviewSwing swing)
        {
            _rapierCheckedGuard = true;
            int count = Physics.OverlapSphereNonAlloc(_rapierPoint, 1.65f, NearbyGuards,
                1 << LayerMask.NameToLayer(Emberdelve.Components.LegacyLayers.Player), QueryTriggerInteraction.Ignore);
            int end = Mathf.RoundToInt((_rapierTouch - swing.Timing.Windup) * swing.SampleCount / swing.Timing.Active);
            Vector3 point = default;
            RemoteWeaponPresentation defender = null;
            for (int i = 0; i < count; i++)
            {
                var collider = NearbyGuards[i];
                NearbyGuards[i] = null;
                if (!collider.TryGetComponent(out IPreviewBody other) || other == _rig || other.IsDead ||
                    PreviewScene.Hostile?.Invoke(_rig, other) != true || !other.TryGetGuardShield(out var shield) ||
                    !other.Actor().TryGetComponent(out RemoteWeaponPresentation view) || view._offRenderers == null || !view._offObject || !view.HoldsShield ||
                    !_rapierGrid.EarlierShield(swing.PresentationFrame, shield, _rapierGrid.Radius, ref end, out var sample))
                    continue;
                defender = view;
                point = sample;
            }
            if (!defender || !defender.TryShieldSurface(point, _rightShoulder.position, out _rapierShieldPoint)) return;
            _rapierDefender = defender._rig;
            _rapierGuardFrame = swing.PresentationFrame;
            _rapierShieldOffset = defender._offObject.transform.InverseTransformPoint(_rapierShieldPoint);
            _rapierShieldTouch = swing.Timing.Windup + swing.Timing.Active * end / swing.SampleCount;
            _rapierShieldAhead = true;
            // Prepare the longer lead step before the sole lands. Once the
            // foot is loaded, keep it in place even if the guard drops.
            float distance = Vector3.ProjectOnPlane(_rapierShieldPoint - _body.position, Vector3.up).magnitude;
            _rapierExtraStep = .115f * Mathf.SmoothStep(0f, 1f, (distance - 1.8f) / .50f);
        }

        // The swept sphere centre may lie outside the visible trim. Pick a
        // reachable vertex on the attacker's side of the actual raised model.
        private bool TryShieldSurface(Vector3 point, Vector3 socket, out Vector3 surface)
        {
            surface = default;
            Vector3 toward = point + (socket - point).normalized * .14f;
            float best = .32f * .32f;
            bool found = false;
            foreach (var renderer in _offRenderers)
            {
                if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy ||
                    !renderer.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh || !filter.sharedMesh.isReadable)
                    continue;
                filter.sharedMesh.GetVertices(WallVertices);
                Matrix4x4 world = renderer.localToWorldMatrix;
                foreach (Vector3 vertex in WallVertices)
                {
                    Vector3 v = world.MultiplyPoint3x4(vertex);
                    float d = (v - toward).sqrMagnitude;
                    if (d >= best) continue;
                    surface = v;
                    best = d;
                    found = true;
                }
            }
            return found;
        }

        private void BraceRapier()
        {
            if (_patternId != "rapier_diagonal_rl" || !PosedFromTable || !_mainObject || (!_swing && !_recoil) || _pattern == null ||
                _rig == null || _anatomy == null || !_hips || !_lowerSpine || !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) ||
                !_rig.Actor().TryGetComponent(out IPreviewMelee melee) || !melee.ReadSwing(out var swing) ||
                swing.SampleCount <= 0 || _elapsed < _timing.Windup - .22f) return;

            bool first = _rapierSwing != swing.SwingId;
            if (first)
            {
                ResetRapierContact();
                _rapierSwing = swing.SwingId;
            }
            if (_recoil)
            {
                if (swing.GuardStopped)
                {
                    RecoverRapierGuard(_mainObject.transform, swing);
                    return;
                }
                if (!swing.WallStopped || !swing.HasWallPoint || swing.WallNormal.sqrMagnitude < .9f ||
                    Mathf.Abs(swing.WallNormal.y) > .25f || _table.State != "recoil") return;
                _rapierShieldAhead = false;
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
            if (_rapierBlend <= 0f || swing.Timing.WallRecoil <= 0f)
            {
                _rapierApproach = default;
                return;
            }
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
            if (!_recoil && !_rapierCheckedGuard && _rapierPredicted && time >= -.216f && swing.Timing.Active > 0f)
                CheckRapierGuard(swing);
            if (_rapierShieldAhead)
            {
                // Reject a dropped guard or a change of aim before committing.
                if (!_rapierPredicted || _rapierDefender?.Actor() == null || !_rapierDefender.TryGetGuardShield(out var current) ||
                    Vector3.Distance(current.Position, _rapierShieldPoint) > .85f ||
                    Quaternion.Angle(_rapierGuardFrame.Rotation, swing.PresentationFrame.Rotation) > 10f ||
                    Vector3.Distance(_rapierGuardFrame.Eye, swing.PresentationFrame.Eye) > .28f)
                    _rapierShieldAhead = false;
                else
                {
                    _rapierShieldPoint = current.Position + current.Rotation * (_rapierShieldOffset * current.Scale);
                    time = Mathf.Min(0f, swing.Elapsed - _rapierShieldTouch);
                }
            }
            float open = Mathf.SmoothStep(0f, 1f, (time + .07f) / .07f) * release;
            float bind = Mathf.SmoothStep(0f, 1f, (time + .024f) / .018f) * release;
            if (_rapierShieldAhead)
            {
                // Start steering during preparation, before opening the elbow.
                // Arrive at the raised rim on the swept sample.
                bind = Mathf.SmoothStep(0f, 1f, (time + .120f) / .117f) * release;
                open = Mathf.SmoothStep(0f, 1f, (time + .098f) / .095f) * release;
            }
            CarryRapier(_mainObject.transform, body, open, bind);
        }

        // The table tracks its own recoil, not the extra near-wall pose seen
        // on the previous frame. Keep that pose only while this swing owns it.
        private struct RapierApproach
        {
            public float Body, Advance, Plant, Support;
            public Quaternion Upper, Elbow, Wrist;
        }
        private RapierApproach _rapierApproach;
        private bool _rapierGuardExit;

        private void RecoverRapierGuard(Transform hilt, in PreviewSwing swing)
        {
            if (!swing.GuardStopped || _rapierApproach.Body <= 0f || swing.SampleCount <= 0) return;
            if (!_rapierGuardExit)
            {
                _rapierGuardExit = true;
                _rapierReboundAt = swing.Elapsed;
                _rapierPredicted = false;
            }
            // The first presented stop may be a simulation tick after the hit.
            // Start at the last shown load and finish before authority releases it.
            float stop = swing.Timing.Windup + swing.Timing.Active * swing.WallContactSample / swing.SampleCount;
            float remaining = stop + swing.Timing.WallRecoil - _rapierReboundAt;
            if (remaining <= 0f) return;
            float time = Mathf.Max(0f, swing.Elapsed - _rapierReboundAt);
            float exit = time / remaining;
            float body = _rapierApproach.Body *
                (1f - Mathf.SmoothStep(0f, 1f, time / Mathf.Min(.34f, remaining * .7f)));
            _rapierPlant = _rapierApproach.Plant * (1f - Mathf.SmoothStep(0f, 1f, (exit - .22f) / .32f));
            _rapierSupport = _rapierApproach.Support * (1f - Mathf.SmoothStep(0f, 1f, (exit - .71f) / .25f));
            if (body <= 0f && _rapierSupport <= 0f) return;

            // Keep the lead sole down until the weight has begun to move back.
            // The predicted point is no longer an aim target or a contact.
            CarryRapier(hilt, body, 0f, 0f);
            // Carry the arrested arm back with the socket. Join the return
            // side of the table only, after its unimpeded follow-through.
            float fade = Mathf.SmoothStep(0f, 1f, (exit - .40f) / .32f);
            if (fade >= 1f) return;

            // Blend joints, never endpoints. The table's grip stays fixed in
            // the palm as the forearm and wrist pass into the live recoil.
            Vector3 grip = _right.InverseTransformPoint(hilt.position);
            Quaternion turn = Quaternion.Inverse(_right.rotation) * hilt.rotation;
            Quaternion upper = Quaternion.Slerp(_body.rotation * _rapierApproach.Upper, _rightShoulder.rotation, fade);
            Quaternion elbow = Quaternion.Slerp(_rapierApproach.Elbow, Quaternion.Inverse(_rightShoulder.rotation) * _rightElbow.rotation, fade);
            Quaternion wrist = Quaternion.Slerp(_rapierApproach.Wrist, Quaternion.Inverse(_rightElbow.rotation) * _right.rotation, fade);
            _rightShoulder.rotation = upper;
            _rightElbow.rotation = upper * elbow;
            _right.rotation = _rightElbow.rotation * wrist;
            hilt.SetPositionAndRotation(_right.TransformPoint(grip), _right.rotation * turn);

            // The live table can still sweep into the wall or the ground.
            // Limit the whole chain as one rotation, preserving every length.
            Vector3 socket = _rightShoulder.position;
            Vector3 ray = HiltEnd(hilt) - socket;
            Vector3 safe = ray;
            Limit(_rapierNormal, Vector3.Dot(_rapierPoint - socket, _rapierNormal) + Mathf.Min(.008f, time * .3f));
            Limit(Vector3.up, _body.position.y - socket.y + .02f);
            if (safe == ray) return;
            Quaternion lift = Quaternion.FromToRotation(ray, safe);
            _rightShoulder.rotation = lift * _rightShoulder.rotation;
            hilt.SetPositionAndRotation(socket + lift * (hilt.position - socket), lift * hilt.rotation);

            void Limit(Vector3 normal, float min)
            {
                if (Vector3.Dot(safe, normal) >= min) return;
                float length = Mathf.Sqrt(Mathf.Max(0f, safe.sqrMagnitude - min * min));
                safe = Vector3.ProjectOnPlane(safe, normal).normalized * length + normal * min;
            }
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
            Vector3 wall = target;
            if (_rapierShieldAhead)
            {
                target = _rapierShieldPoint;
                // Unfold the wrist towards the forearm for a high parry.
                // Keep the entire prop, palm and fingers on the same pivot.
                Quaternion align = Quaternion.FromToRotation(tip - _right.position, fore);
                float straighten = Mathf.Clamp(Vector3.Angle(tip - _right.position, fore) - 22f, 0f, 31f);
                Quaternion unfold = Quaternion.RotateTowards(Quaternion.identity, align, straighten * reach);
                _right.rotation = unfold * _right.rotation;
                hilt.SetPositionAndRotation(_right.position + unfold * (hilt.position - _right.position), unfold * hilt.rotation);
                distal = HiltEnd(hilt) - elbow;
            }
            Vector3 towards = Vector3.ProjectOnPlane(wall - _hips.position, Vector3.up);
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
            float open = Mathf.Max(0f, Vector3.Angle(upper, fore) - (_rapierShieldAhead ? 17f : 24f));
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
            float stride = (.255f + (_rapierShieldAhead ? _rapierExtraStep : 0f)) * drive;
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
                advance = Mathf.Clamp(advance + missing, 0f, (_rapierShieldAhead ? .46f : .4f) * stance);
            }
            // Do not chase the changing arm length with the pelvis while
            // unfolding the arm. Refine the reach over the final portion only.
            float transfer = _rapierShieldAhead ? Mathf.SmoothStep(0f, 1f, (bind - .80f) / .20f) : bind;
            if (_rapierShieldAhead)
                advance = Mathf.Clamp(advance, stride - .055f, stride + .045f);
            float step = _rapierGuardExit
                ? _rapierApproach.Advance * (body / _rapierApproach.Body)
                : Mathf.Lerp(stride, advance, transfer);
            Vector3 shift = RapierStep(forward * step, right.Ankle, left.Ankle);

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
            float floor = Vector3.Dot(wall - socket - shift, _rapierNormal) + (1f - bind) * body * (_recoil ? .1f : .03f);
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

            if (!_recoil && !_rapierGuardExit)
            {
                _rapierApproach = new RapierApproach
                {
                    Body = body, Advance = step, Support = _rapierSupport, Plant = _rapierPlant,
                    Upper = Quaternion.Inverse(_body.rotation) * _rightShoulder.rotation,
                    Elbow = Quaternion.Inverse(_rightShoulder.rotation) * _rightElbow.rotation,
                    Wrist = Quaternion.Inverse(_rightElbow.rotation) * _right.rotation
                };
            }

            Vector3 LocalToe(int side) => Quaternion.Inverse(_anatomy.FootRest[side]) *
                new Vector3(0f, -_anatomy.RestAnkleHeight[side] - .003f, BootFront);

            void PrepareBoot(ref PlantedLeg leg, int side, bool rear)
            {
                Quaternion frame = leg.FootTurn * Quaternion.Inverse(_anatomy.FootRest[side]);
                if (!rear)
                {
                    float step = _rapierPlant;
                    Vector3 ahead = Vector3.ProjectOnPlane(frame * Vector3.forward, Vector3.up).normalized;
                    float length = (.21f + _rapierExtraStep) * Mathf.SmoothStep(0f, 1f, extension / .8f);
                    leg.Ankle += (side == 0 ? 1f : -1f) * _body.right * (.18f * _rapierExtraStep * step);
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
                if (_rapierShieldAhead && _rapierExtraStep > 0f && _rapierPlant > 0f && rightTrails == (side == 1))
                    AlignLeadKnee(leg, side);
            }
        }

        // A longer step to a raised guard can fold the lead thigh inward.
        // On the knee's circle about the hip-to-ankle axis, take the nearest
        // point in the allowed half-plane. Neither endpoint has to move.
        private void AlignLeadKnee(PlantedLeg leg, int side)
        {
            float limit = (HumanJointRanges.For(HumanJointRanges.Motion.HipSide).Min + .05f) * Mathf.Deg2Rad;
            Vector3 normal = _anatomy.PelvisFrame * new Vector3(
                (side == 0 ? 1f : -1f) * Mathf.Cos(limit), Mathf.Sin(limit), 0f);
            Vector3 thigh = leg.Lower.position - leg.Upper.position;
            if (Vector3.Dot(normal, thigh) >= 0f) return;
            Vector3 axis = (leg.Foot.position - leg.Upper.position).normalized;
            Vector3 centre = axis * Vector3.Dot(thigh, axis);
            Vector3 radial = thigh - centre;
            Vector3 outward = Vector3.ProjectOnPlane(normal, axis);
            float scale = outward.magnitude;
            if (scale < .0001f) return;
            outward /= scale;
            float offset = -Vector3.Dot(centre, normal) / scale;
            float span = radial.sqrMagnitude - offset * offset;
            Vector3 tangent = Vector3.ProjectOnPlane(radial, outward);
            if (span <= 0f || tangent.sqrMagnitude < 1e-8f) return;
            Vector3 target = outward * offset + tangent.normalized * Mathf.Sqrt(span);
            Quaternion shoe = leg.Foot.rotation;
            leg.Upper.rotation = Quaternion.FromToRotation(radial, target) * leg.Upper.rotation;
            leg.Foot.rotation = shoe;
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
#endif
