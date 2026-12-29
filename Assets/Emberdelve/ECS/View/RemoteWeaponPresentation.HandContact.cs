using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        // Both views use the final, post-locomotion pose. Never feed an idle
        // correction into the attack sweep, the guard shape or root motion.
        private float _wallPalm, _yieldBlade;
        private Vector3 _palmContact, _palmNormal, _carryNormal, _palmAnchor;
        private Collider _palmSurface;
        private Transform _carryModel;
        private Vector3 _contactRoot;
        private float _carryPush, _carryBlend = 1f;
        private Quaternion _lastTurn = Quaternion.identity;
        private Vector3 _lastPush;

        private void ResetWallHands()
        {
            _wallPalm = _yieldBlade = _carryPush = 0f;
            _carryBlend = 1f;
            _lastTurn = Quaternion.identity;
            _lastPush = Vector3.zero;
            _palmSurface = null;
            _carryModel = null;
        }

        private void PoseWallHands()
        {
            bool empty = !_mainObject && (_main == null || _main.isUnarmed) && !_offObject;
            float dt = Mathf.Clamp(_poseDt, 0f, .25f);
            // A shield owns its raised pose. The sword arm behind it is still
            // carrying, as it is in the first few frames of a wind-up. Fade the
            // previous correction out on that arm only, before any active hit.
            if (_mainObject && HoldsMelee && !_main.twoHanded && CanTouchWall(true) && (_guard || _swing || _recoil))
            {
                _wallPalm = _yieldBlade = _carryPush = 0f;
                _palmSurface = null;
                bool same = _carryModel == _mainObject.transform;
                _carryModel = _mainObject.transform;
                _contactRoot = _body.position;
                bool leaving = (_guard && HoldsShield) || (_swing && _elapsed < Mathf.Min(.15f, _timing.Windup));
                _carryBlend = same && leaving && !_recoil ? Mathf.MoveTowards(_carryBlend, 0f, dt / .15f) : 0f;
                if (_carryBlend > 0f && _lastPush.sqrMagnitude > 0f)
                    ApplyCarry(_carryModel, _lastTurn, _lastPush, 1f);
                return;
            }
            if (!CanTouchWall() || (!empty && !CarryOneHanded))
            {
                ResetWallHands();
                return;
            }

            var hilt = _mainObject ? _mainObject.transform : null;
            if (_carryModel != hilt || (_body.position - _contactRoot).sqrMagnitude > .64f)
                ResetWallHands();
            _carryModel = hilt;
            _contactRoot = _body.position;
            Vector3 forward = _body.forward;
            int mask = PostureFloorMask;
            if (hilt)
            {
                bool resuming = _carryBlend <= 0f;
                _carryBlend = Mathf.MoveTowards(_carryBlend, 1f, dt / .15f);
                YieldToWall(hilt, forward, mask, dt, resuming);
            }
            if (_off != null || _offObject || !string.IsNullOrEmpty(_offId) || !_left || !_leftMiddle || _fingerLimits == null ||
                !_leftShoulder || !_leftElbow)
            {
                _wallPalm = 0f;
                _palmSurface = null;
                return;
            }
            BraceFreePalm(forward, mask, dt);
        }

        private bool CarryOneHanded => HoldsMelee && !_main.twoHanded && _mainObject &&
            PosedFromTable && _table.State == "ready";

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool CanTouchWall(bool includeCombat = false) => _rig != null && _rig.Movement != null && _body && _rig.IsInPlay && !_rig.IsDead &&
            HasHandFrame && (includeCombat || (!_guard && !_swing && !_recoil)) && !_reaction.IsActive && !_jumpPose &&
            _greatChange == GreatChange.None && !_utilityObject && _returnTime <= 0f && PostureFloorMask != 0;
#else
        private bool CanTouchWall(bool includeCombat = false) => false;
#endif

        // Test a narrow lane for each arm. A distant side wall, a trigger,
        // an inclined floor or another piece of our own rig is not a handhold.
        private bool WallAt(Vector3 origin, Vector3 forward, float distance, int mask, out RaycastHit hit)
        {
            return Physics.Raycast(origin, forward, out hit, distance, mask, QueryTriggerInteraction.Ignore) &&
                   Vector3.Dot(hit.normal, forward) < -.58f && Mathf.Abs(hit.normal.y) < .33f &&
                   !hit.transform.IsChildOf(_body);
        }

        private void BraceFreePalm(Vector3 forward, int mask, float dt)
        {
            Vector3 shoulder = _leftShoulder.position;
            float span = Vector3.Distance(shoulder, _leftElbow.position) + Vector3.Distance(_leftElbow.position, _left.position);
            Vector3 probe = shoulder - _body.right * .065f + Vector3.up * .016f;
            probe -= forward * Vector3.Dot(probe - _body.position, forward);
            float target = 0f;
            bool found = WallAt(probe, forward, span + .26f, mask, out var hit);
            // At a jamb the centre ray clears the edge before the trailing
            // fingers. Continue the slide just until the whole hand is clear.
            if (!found && _palmSurface && _wallPalm > 0f)
            {
                Vector3 side = _body.right * .15f;
                found = (WallAt(probe - side, forward, span + .26f, mask, out hit) && hit.collider == _palmSurface) ||
                        (WallAt(probe + side, forward, span + .26f, mask, out hit) && hit.collider == _palmSurface);
                if (found) hit.point = probe + forward * (Vector3.Dot(hit.point - probe, hit.normal) / Vector3.Dot(forward, hit.normal));
            }
            if (found)
            {
                var surface = hit.collider;
                Vector3 normal = hit.normal;
                // Keep the planted wrist still during breathing and step sway.
                // Anchor in collider space, including on an opening door.
                Vector3 at = surface.transform.InverseTransformPoint(hit.point);
                if (_palmSurface != surface || _wallPalm <= 0f) _palmContact = at;
                Vector3 anchor = surface.transform.TransformPoint(_palmContact);
                Vector3 slide = Vector3.ProjectOnPlane(hit.point - anchor, normal);
                anchor = hit.point - Vector3.ClampMagnitude(slide, .075f);
                _palmSurface = surface;
                _palmContact = surface.transform.InverseTransformPoint(anchor);
                _palmAnchor = anchor;
                _palmNormal = normal;
                float reach = Vector3.Distance(shoulder, anchor + normal * PalmPad);
                target = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(span + .18f, span - .055f, reach));
            }
            // The final few degrees of release move the elbow fastest.
            float speed = target < _wallPalm ? Mathf.Clamp(_wallPalm * 16f, 1f, 4.5f) : 7f;
            _wallPalm = Mathf.MoveTowards(_wallPalm, target, dt * speed);
            if (_wallPalm <= 0f)
            {
                _palmSurface = null;
                _wallPalm = 0f;
                return;
            }

            // If a door disappears, release from its last valid location.
            // Lift off before curling. The wrist travels on an arc as the elbow
            // bends, so a partially turned hand needs more room than a flat one.
            float lift = .070f * (1f - _wallPalm);
            Vector3 aim = _palmAnchor + _palmNormal * (_pad + lift);
            Vector3 fingers = Vector3.ProjectOnPlane(Vector3.up - _body.right * .14f, _palmNormal).normalized;
            Vector3 elbow = shoulder - Vector3.up * .34f - _body.right * .17f;
            // KeyArm measures the back of the left hand, opposite the contact normal of the palm.
            Vector3 along = _leftMiddle.position - _left.position;
            Vector3 back = Vector3.Cross(along, _leftIndex.position - _leftLittle.position);
            Quaternion initial = _left.rotation;
            Quaternion flat = Quaternion.LookRotation(fingers, _palmNormal) *
                              Quaternion.Inverse(Quaternion.LookRotation(along, back)) * initial;
            KeyArm(1, aim, elbow, fingers, _palmNormal, _wallPalm, 1f);
            // Finish rotating before the fingertips get to the surface.
            _left.rotation = Quaternion.Slerp(initial, flat, Mathf.Clamp01(_wallPalm * 1.65f));
            OpenWallFingers();
        }

        private Transform _measuredPalm;
        private SkinnedMeshRenderer[] _palmSkins;
        private long _palmWear;
        private float _pad;

        // Measure the centre of the worn palm in the wrist's frame once per
        // equipment change. Exclude the cuff, bent fingers and thumb from the pad.
        private float PalmPad
        {
            get
            {
                if (_measuredPalm != _left || _palmSkins == null)
                {
                    _measuredPalm = _left;
                    _pad = 0f;
                    var model = _left.GetComponentInParent<Animator>();
                    for (int joint = 0; joint < 3; joint++)
                        _palmThumb[joint] = model && model.isHuman
                            ? model.GetBoneTransform(HumanBodyBones.LeftThumbProximal + joint) : null;
                    _palmSkins = model ? model.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                        : System.Array.Empty<SkinnedMeshRenderer>();
                }
                long wear = 1;
                foreach (var skin in _palmSkins)
                    if (skin && skin.enabled && skin.gameObject.activeInHierarchy && skin.sharedMesh)
                        wear = unchecked(wear * 1000003L + skin.sharedMesh.GetInstanceID());
                if (wear == _palmWear && _pad > 0f) return _pad;
                _palmWear = wear;
                Vector3 f = _leftMiddle.position - _left.position;
                Vector3 k = _leftIndex.position - _leftLittle.position;
                Vector3 normal = Vector3.Cross(k, f).normalized;
                Vector3 side = Vector3.Cross(f.normalized, normal);
                float best = 0f;
                foreach (var skin in _palmSkins)
                {
                    if (!skin || !skin.enabled || !skin.gameObject.activeInHierarchy || !skin.sharedMesh || !skin.sharedMesh.isReadable) continue;
                    int hand = System.Array.IndexOf(skin.bones, _left);
                    if (hand < 0) continue;
                    var mesh = skin.sharedMesh;
                    var bind = mesh.bindposes;
                    if (hand >= bind.Length) continue;
                    Matrix4x4 toWorld = _left.localToWorldMatrix * bind[hand];
                    float width = k.magnitude * .42f;
                    float length = f.magnitude;
                    Vector3 along = f.normalized;
                    mesh.GetVertices(WallVertices);
                    Vector3 wrist = _left.position;
                    foreach (var vertex in WallVertices)
                    {
                        Vector3 relative = toWorld.MultiplyPoint3x4(vertex) - wrist;
                        float t = Vector3.Dot(relative, along);
                        if (t < length * .24f || t > length * .90f || Mathf.Abs(Vector3.Dot(relative, side)) > width) continue;
                        float depth = Vector3.Dot(relative, normal);
                        if (depth < .060f) best = Mathf.Max(best, depth);
                    }
                }
                _pad = best >= .012f ? best + .0045f : .034f;
                return _pad;
            }
        }

        private readonly Transform[] _palmThumb = new Transform[3];

        private void OpenWallFingers()
        {
            Vector3 along = (_leftMiddle.position - _left.position).normalized;
            Vector3 across = Vector3.ProjectOnPlane(_leftIndex.position - _leftLittle.position, along).normalized;
            Vector3 into = Vector3.Cross(across, along);
            if (into.sqrMagnitude < .5f) return;
            // Keep the thumb outside the index and bring its pad up beside the palm.
            // These slopes were fitted to the two worn low-poly meshes in metres.
            Vector3 opposition = (along + across * 1.18f).normalized + into * .18f;
            OpenWallDigit(_palmThumb, 0, opposition);
            for (int digit = 0; digit < 4; digit++)
            {
                Vector3 spread = (along + across * ((1.5f - digit) * .075f)).normalized;
                // The two shorter fingers start further back from the plane.
                OpenWallDigit(_leftFingers, 3 * digit, spread + into * (digit < 2 ? .25f : .29f));
            }
        }

        private void OpenWallDigit(Transform[] joints, int start, Vector3 direction)
        {
            for (int i = start; i < start + 3; i++)
            {
                Transform joint = joints[i];
                // The low-poly rig has no child at the fingertip. SegmentEnd
                // supplies its rest axis even for that last joint.
                if (!joint || !_fingerLimits.SegmentEnd(joint, out Vector3 end)) break;
                Vector3 axis = end - joint.position;
                if (axis.sqrMagnitude < 1e-8f) break;
                Remember(joint);
                joint.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(axis, direction),
                    Mathf.Clamp01(_wallPalm * 1.25f)) * joint.rotation;
            }
        }

        private Transform _wallShield;
        private Vector3[] _shieldShape;

        // Shift the carried board before the existing strap solve. The guard
        // remains entirely governed by GuardShieldPose and combat authority.
        private void ClearCarryShield(Transform shield)
        {
            if (!CarryOneHanded || !CanTouchWall()) return;
            Vector3 forward = _body.forward;
            Vector3 origin = shield.position - forward * Vector3.Dot(shield.position - _body.position, forward);
            if (!WallAt(origin, forward, .94f, PostureFloorMask, out var hit)) return;
            if (_wallShield != shield)
            {
                _wallShield = shield;
                _shieldShape = OutlineOf(shield.gameObject, out _);
            }
            // Ease the front face parallel to the stone before pulling back.
            float near = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.85f, .34f, hit.distance));
            shield.rotation = Quaternion.Slerp(shield.rotation,
                Quaternion.LookRotation(-hit.normal, Vector3.up), near);
            float gap = Vector3.Dot(shield.position - hit.point, hit.normal) - .055f;
            if (_shieldShape != null)
            {
                var matrix = shield.localToWorldMatrix;
                foreach (var vertex in _shieldShape)
                    gap = Mathf.Min(gap, Vector3.Dot(matrix.MultiplyPoint3x4(vertex) - hit.point, hit.normal));
            }
            shield.position += hit.normal * Mathf.Max(.085f * near, .014f - gap);
        }

        private void YieldToWall(Transform hilt, Vector3 forward, int mask, float dt, bool resuming)
        {
            Vector3 centre = hilt.position;
            Vector3 origin = centre - forward * Vector3.Dot(centre - _body.position, forward);
            Vector3 tip = HiltEnd(hilt);
            float depth = Mathf.Max(Vector3.Dot(tip - origin, forward), Vector3.Dot(centre - origin, forward) + .11f);
            bool face = WallAt(origin, forward, depth + .26f, mask, out var wall);
            // Also catch a lintel or a door edge that misses the guard's ray.
            if (Physics.Raycast(centre, (tip - centre).normalized, out var edge, (tip - centre).magnitude + .1f, mask,
                    QueryTriggerInteraction.Ignore) && !edge.transform.IsChildOf(_body) &&
                Mathf.Abs(edge.normal.y) < .33f && Vector3.Dot(edge.normal, forward) < -.45f &&
                (!face || Vector3.Dot(tip - edge.point, edge.normal) < Vector3.Dot(tip - wall.point, wall.normal)))
            {
                face = true;
                wall = edge;
            }
            if (!face && _yieldBlade > 0f)
            {
                // Both the guard and the leaning tip can trail the centre ray.
                Vector3 side = _body.right * .16f;
                face = WallAt(origin - side, forward, depth + .26f, mask, out wall) ||
                       WallAt(origin + side, forward, depth + .26f, mask, out wall);
            }
            if (!face && _yieldBlade <= 0f)
            {
                // A guard can end far from the original contact. The next
                // wind-up or guard must not replay that wall's correction.
                _lastPush = Vector3.zero;
                return;
            }
            if (face) _carryNormal = wall.normal;
            Vector3 normal = _carryNormal;
            float gap = face ? Mathf.Min(Vector3.Dot(tip - wall.point, normal),
                Vector3.Dot(centre - wall.point, normal) - .11f) : 1f;
            // A long blade starts yielding earlier, but should not jump to
            // vertical when only its very tip has approached the wall.
            float length = Mathf.Max(.20f, Vector3.Dot(centre - tip, normal));
            float wanted = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.20f, -length, gap));
            // Solve the whole correction first when returning from combat.
            // Measuring clearance on an almost horizontal blade and only then
            // turning it upright would drive the wrist behind the shoulder.
            _yieldBlade = resuming ? wanted : Mathf.MoveTowards(_yieldBlade, wanted, dt * (face ? 9f : 5f));
            if (_yieldBlade <= 0f)
            {
                _lastPush = Vector3.zero;
                _carryPush = 0f;
                return;
            }

            // Fold the point along the plane. Move hand and guard as one rigid
            // object, then measure the remaining clearance of the whole outline.
            Vector3 blade = hilt.up;
            Vector3 tangent = Vector3.ProjectOnPlane(blade, normal);
            if (tangent.sqrMagnitude < .04f) tangent = Vector3.ProjectOnPlane(Vector3.up, normal);
            Quaternion turn = Vector3.Dot(blade, normal) < 0f
                ? Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(blade, tangent), _yieldBlade)
                : Quaternion.identity;
            Vector3 move = normal * (.16f * _yieldBlade);
            if (face)
            {
                float closest = Vector3.Dot(centre - wall.point, normal) - .09f;
                if (_outline != null && _outline.Length > 0)
                {
                    var matrix = hilt.localToWorldMatrix;
                    foreach (var vertex in _outline)
                    {
                        Vector3 point = centre + turn * matrix.MultiplyVector(vertex);
                        closest = Mathf.Min(closest, Vector3.Dot(point - wall.point, normal));
                    }
                }
                else closest = Mathf.Min(closest, Vector3.Dot(centre + turn * (tip - centre) - wall.point, normal));
                move = normal * Mathf.Max(.16f * _yieldBlade, .015f - closest);
            }
            // Keep the extra clearance of the guard on the first frame past
            // the jamb. Release the translation at the same pace as the turn.
            _carryPush = Mathf.Max(move.magnitude, _carryPush - dt * 1.65f);
            _lastPush = normal * _carryPush;
            _lastTurn = turn;
            ApplyCarry(hilt, turn, _lastPush, _yieldBlade);
        }

        private void ApplyCarry(Transform hilt, Quaternion turn, Vector3 move, float poleWeight)
        {
            float blend = Mathf.SmoothStep(0f, 1f, _carryBlend);
            turn = Quaternion.Slerp(Quaternion.identity, turn, blend);
            move *= blend;
            Vector3 centre = hilt.position;
            var wrist = _right.position;
            Quaternion carried = turn * hilt.rotation;
            Vector3 offset = turn * (centre - wrist);
            Quaternion rotation = turn * _right.rotation;
            Vector3 pole = Vector3.Lerp(_rightElbow.position - _rightShoulder.position,
                _body.right * .13f - Vector3.up * .26f - _body.forward * .10f, poleWeight * blend);
            Remember(_rightShoulder);
            Remember(_rightElbow);
            Remember(_right);
            Remember(hilt);
            ReachArm(_rightShoulder, _rightElbow, _right, centre + move - offset, pole, 1f);
            _right.rotation = rotation;
            hilt.SetPositionAndRotation(_right.position + offset, carried);
        }
    }
}
