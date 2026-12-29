using System.Collections.Generic;
using Emberdelve.Combat;
using Emberdelve.Core;
using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        private Transform _measuredHilt;
        private Vector3 _localEnd, _wallImpulse, _wallTransfer;
        private float _impactProgress;
        private bool _braced;

        // The view and the combat segment have different reach. Start transferring
        // weight before the stop, but only an actual wall stop can trigger the rebound.
        private void BraceThrust(Transform hilt)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Vector3 last = _wallTransfer;
            _wallTransfer = Vector3.zero;
            if (!_recoil) _braced = false;
            if (_patternId != "great_thrust" || (!_swing && !_recoil) || _rig == null ||
                _hips == null || _lowerSpine == null || !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) ||
                !_rig.Actor().TryGetComponent(out IPreviewMelee melee) || !melee.ReadSwing(out var swing))
                return;

            // Turning away can lose the predicted face before an actual stop.
            _wallTransfer = Vector3.MoveTowards(last, Vector3.zero, 1.8f * _poseDt);
            UpdateTransfer(hilt, swing);
            if (_wallTransfer.sqrMagnitude > 1e-9f) CarryThrust(hilt, HiltEnd(hilt), _wallTransfer, transferStance: true);
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void UpdateTransfer(Transform hilt, in PreviewSwing swing)
        {
            if (_recoil)
            {
                if (!swing.WallStopped || !swing.HasWallPoint || _table.State != "recoil") return;
                Vector3 normal = swing.WallNormal;
                if (Vector3.Dot(normal, _body.forward) > -.75f) return;
                Vector3 tip = HiltEnd(hilt);
                if (!_braced)
                {
                    _impactProgress = _recoilProgress;
                    _braced = true;
                    Vector3 point = swing.WallPoint;
                    if (Physics.Raycast(point + normal * .05f, -normal, out var hit, .10f,
                        LayerMask.GetMask(Emberdelve.Components.LegacyLayers.Level), QueryTriggerInteraction.Ignore))
                        point = FacingSurface(hit);
                    _wallImpulse = point + normal * .0005f - tip;
                }
                // Yield promptly to the wall, then ease the extra lean back out.
                float remaining = Mathf.Clamp01(1f - (_recoilProgress - _impactProgress) / .26f);
                Vector3 offset = _wallImpulse * (remaining * remaining);
                float behind = Vector3.Dot(swing.WallPoint - tip - offset, normal);
                if (behind > 0f) offset += normal * behind;
                _wallTransfer = offset;
                return;
            }

            if (_elapsed < _timing.Windup - .18f || _elapsed > _timing.ActiveEnd) return;
            // Test the whole thrust, including its non-linear extension and withdrawal.
            SwingFrame frame = swing.PresentationFrame;
            var warning = PreviewScene.BladeSamples(_pattern, _main, 0f, 32);
            int level = LayerMask.GetMask(Emberdelve.Components.LegacyLayers.Level);
            RaycastHit wall = default;
            int sample = 0;
            for (; sample <= warning.SampleCount; sample++)
            {
                warning.SegmentAt(frame, sample, out var start, out var end);
                if (Physics.Linecast(start, end, out wall, level, QueryTriggerInteraction.Ignore)) break;
            }
            if (sample > warning.SampleCount || Vector3.Dot(wall.normal, _body.forward) > -.75f) return;
            float fraction = sample / (float)warning.SampleCount;
            float contact = _timing.Windup + fraction * _timing.Active;
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(contact - .16f, contact + .03f, _elapsed));
            if (weight <= 0f) return;
            Vector3 at = HiltEnd(hilt);
            float depth = Vector3.Dot(at - wall.point, wall.normal);
            float push = Mathf.Min(depth - .01f, Mathf.Clamp(depth, -.25f, .85f) * weight);
            _wallTransfer = -wall.normal * push +
                Vector3.ClampMagnitude(Vector3.ProjectOnPlane(wall.point - at, wall.normal), .12f) * weight;
        }
#endif

        // Measure the actual model once per equip. The data length omits the grip
        // transform and cannot place the end of the rendered mesh on a surface.
        private Vector3 HiltEnd(Transform hilt)
        {
            if (_measuredHilt != hilt)
            {
                _measuredHilt = hilt;
                _localEnd = Vector3.zero;
                foreach (Renderer part in _mainRenderers)
                {
                    if (!part.TryGetComponent(out MeshFilter filter) || !filter.sharedMesh || !filter.sharedMesh.isReadable)
                        continue;
                    Matrix4x4 toHilt = hilt.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                    filter.sharedMesh.GetVertices(WallVertices);
                    foreach (Vector3 vertex in WallVertices)
                    {
                        Vector3 point = toHilt.MultiplyPoint3x4(vertex);
                        if (point.y > _localEnd.y) _localEnd = point;
                    }
                }
                if (_localEnd.y <= 0f) _localEnd = Vector3.up * _modelLength;
            }
            return hilt.TransformPoint(_localEnd);
        }

        // The level's solid blockers can span small openings in the rendered wall.
        // Look only at opaque, front-facing triangles near the hit in the same module.
        // Reuse the scratch buffers across contacts and characters.
        private static readonly List<Vector3> WallVertices = new();
        private static readonly List<int> WallIndices = new();

        private static Vector3 FacingSurface(RaycastHit hit)
        {
            Vector3 best = hit.point;
            float limit = .12f * .12f;
            Transform parent = hit.collider.transform.parent;
            Transform module = parent != null && parent.parent != null ? parent.parent : parent;
            if (module == null) module = hit.collider.transform;
            foreach (MeshRenderer renderer in module.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || ((renderer.forceRenderingOff ||
                    renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) &&
                    !DakaDaka.CryptDemo.CryptRoomSight.Hides(renderer)) ||
                    renderer.bounds.SqrDistance(hit.point) > limit || !renderer.TryGetComponent(out MeshFilter filter)) continue;
                Mesh mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable) continue;
                Matrix4x4 world = renderer.localToWorldMatrix;
                Matrix4x4 local = renderer.worldToLocalMatrix;
                Vector3 p = local.MultiplyPoint3x4(hit.point), n = world.transpose.MultiplyVector(hit.normal).normalized;
                mesh.GetVertices(WallVertices);
                Material[] materials = renderer.sharedMaterials;
                for (int sub = 0; sub < mesh.subMeshCount && sub < materials.Length; sub++)
                {
                    if (!materials[sub] || materials[sub].renderQueue > 2500 || mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                    mesh.GetTriangles(WallIndices, sub);
                    for (int i = 0; i < WallIndices.Count; i += 3)
                    {
                        Vector3 a = WallVertices[WallIndices[i]], b = WallVertices[WallIndices[i+1]], c = WallVertices[WallIndices[i+2]];
                        Vector3 face = Vector3.Cross(b - a, c - a);
                        float facing = Vector3.Dot(face, n);
                        if (facing <= 0f || facing * facing < .8f * face.sqrMagnitude) continue;
                        Vector3 q = p + face * (Vector3.Dot(a - p, face) / face.sqrMagnitude);
                        Vector3 nearest = q;
                        if (Outside(a, b) || Outside(b, c) || Outside(c, a))
                        {
                            nearest = Edge(a, b);
                            Vector3 bc = Edge(b, c), ca = Edge(c, a);
                            if ((bc - p).sqrMagnitude < (nearest - p).sqrMagnitude) nearest = bc;
                            if ((ca - p).sqrMagnitude < (nearest - p).sqrMagnitude) nearest = ca;
                        }
                        Vector3 point = world.MultiplyPoint3x4(nearest);
                        float d = (point - hit.point).sqrMagnitude;
                        if (d >= limit) continue;
                        best = point;
                        limit = d;
                        if (limit < 1e-9f) return best;

                        bool Outside(Vector3 x, Vector3 y) => Vector3.Dot(Vector3.Cross(y - x, q - x), face) < 0f;
                        Vector3 Edge(Vector3 x, Vector3 y) => x + (y - x) * Mathf.Clamp01(Vector3.Dot(p - x, y - x) / (y - x).sqrMagnitude);
                    }
                }
            }
            // Seat the point just inside the edge rather than tangent to the void.
            return best + Vector3.ClampMagnitude(Vector3.ProjectOnPlane(best - hit.point, hit.normal), .002f);
        }

        private Vector3 PlantedTransfer(Vector3 delta, Vector3 ankleR, Vector3 ankleL)
        {
            Vector3 planar = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(delta, Vector3.up), .16f);
            Vector3 shift = Over(planar);
            // The pelvis sinks at most 8.5 cm over the planted feet. Past that it carries less of the lunge forward:
            // unbounded, a lunge from a long stride sank it toward the floor (15 Dec 2026).
            if (shift.y < -.085f)
            {
                float carried = 0f, over = 1f;
                for (int i = 0; i < 10; i++)
                {
                    float mid = .5f * (carried + over);
                    if (Over(planar * mid).y < -.085f) over = mid; else carried = mid;
                }
                shift = Over(planar * carried);
                shift.y = Mathf.Max(shift.y, -.085f);
            }
            return shift;

            Vector3 Over(Vector3 move)
            {
                for (int side = 0; side < 2; side++)
                {
                    Vector3 leg = _anatomy.UpperLeg[side].position - (side == 0 ? ankleR : ankleL);
                    float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .002f;
                    Vector3 horizontal = Vector3.ProjectOnPlane(leg + move, Vector3.up);
                    float height = Mathf.Sqrt(Mathf.Max(0f, reach * reach - horizontal.sqrMagnitude));
                    move.y = Mathf.Min(height - leg.y, move.y);
                }
                return move;
            }
        }

        // Take the excess distance through the stance and shoulders first. The shoulder
        // line is nearly fore-aft at the beginning of the lunge, so it cannot pitch
        // the two arms as a unit without throwing both hands sideways.
        internal bool TryBlade(out Vector3 grip, out Vector3 tip)
        {
            grip = tip = default;
            if (HasPreview || !HoldsMelee || !_mainObject || !_hips || !_lowerSpine ||
                !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) || !_rightShoulder || !_leftShoulder ||
                !_rightElbow || !_leftElbow || !_right || !_left) return false;
            grip = _mainObject.transform.position;
            tip = HiltEnd(_mainObject.transform);
            return (tip - grip).sqrMagnitude > .0001f;
        }

        internal void BraceBlade(Vector3 offset)
        {
            var hilt = _mainObject.transform;
            // The late contact ray can switch from clear to deeply embedded in one
            // tick. Resolve that constraint at the arms, never as an instant lunge
            // of the spine and eyes. The authored swing still drives the body.
            CarryThrust(hilt, HiltEnd(hilt), offset, transferStance: false);
        }

        private void CarryThrust(Transform hilt, Vector3 tip, Vector3 offset, bool transferStance)
        {
            Vector3 target = tip + offset;
            Vector3 ankleR = _rightFoot.position, ankleL = _leftFoot.position;
            Vector3 kneeR = _rightLowerLeg.position, kneeL = _leftLowerLeg.position;
            Quaternion footR = _rightFoot.rotation, footL = _leftFoot.rotation;
            Quaternion look = _head != null ? _head.rotation : Quaternion.identity;
            Vector3 prop = hilt.position - tip;
            Quaternion grip = hilt.rotation;
            var right = Capture(_rightShoulder, _rightElbow, _right);
            var left = Capture(_leftShoulder, _leftElbow, _left);
            // PoseShield has already closed the left hand on the strap. With a
            // shield only the right arm constrains the sword at wall contact.
            Transform shield = _sliceBody && HoldsShield && _offObject ? _offObject.transform : null;
            Vector3 shieldInHand = shield ? _left.InverseTransformPoint(shield.position) : default;
            Quaternion shieldTurn = shield ? Quaternion.Inverse(_left.rotation) * shield.rotation : default;

            float weight = 0f;
            Vector3 shift = default;
            if (transferStance)
            {
                float advance = Vector3.Dot(offset, _body.forward);
                weight = Mathf.Clamp01(advance / .50f);
                Vector3 across = Vector3.ProjectOnPlane(_rightShoulder.position - _leftShoulder.position, Vector3.up);
                float square = Vector3.SignedAngle(across, _body.right, Vector3.up) * weight;
                float lean = Mathf.Clamp(advance * 60f, -10f, 31f);
                Remember(_hips);
                Remember(_lowerSpine);
                Remember(_head);
                _hips.rotation = Quaternion.AngleAxis(square * .5f, Vector3.up) * _hips.rotation;
                shift = PlantedTransfer(_body.forward * (advance * .55f), ankleR, ankleL);
                _hips.position += shift;
                _lowerSpine.rotation = Quaternion.AngleAxis(lean, _body.right) *
                    Quaternion.AngleAxis(square * .5f, Vector3.up) * _lowerSpine.rotation;
                if (_head != null) _head.rotation = look;
                Protract(_rightClavicle, _rightShoulder);
                if (!shield) Protract(_leftClavicle, _leftShoulder);
            }

            // With the point fixed, each wrist describes a sphere. Intersect it with
            // arm reach and rotate the entire grip by the smallest necessary angle.
            Quaternion turn = Quaternion.identity;
            for (int pass = 0; pass < 6; pass++)
            {
                bool moved = Fit(_rightShoulder, right.ray, right.reach);
                if (!shield) moved |= Fit(_leftShoulder, left.ray, left.reach);
                if (!moved) break;
            }
            // Yield if a requested point is outside even the extended stance.
            for (int pass = 0; pass < 3; pass++)
            {
                Limit(_rightShoulder, right.ray, right.reach);
                if (!shield) Limit(_leftShoulder, left.ray, left.reach);
            }
            ReachArm(_rightShoulder, _rightElbow, _right, target - turn * right.ray, turn * right.pole, 1f);
            _right.rotation = turn * right.rotation;
            if (shield)
            {
                Remember(shield);
                shield.SetPositionAndRotation(_left.TransformPoint(shieldInHand), _left.rotation * shieldTurn);
            }
            else
            {
                ReachArm(_leftShoulder, _leftElbow, _left, target - turn * left.ray, turn * left.pole, 1f);
                _left.rotation = turn * left.rotation;
            }
            hilt.SetPositionAndRotation(target + turn * prop, turn * grip);
            if (transferStance)
            {
                StanceLeg(0, _rightUpperLeg, _rightLowerLeg, _rightFoot, ankleR, kneeR + shift * .5f, footR);
                StanceLeg(1, _leftUpperLeg, _leftLowerLeg, _leftFoot, ankleL, kneeL + shift * .5f, footL);
            }

            (Vector3 ray, Vector3 pole, Quaternion rotation, float reach) Capture(Transform shoulder, Transform elbow, Transform hand)
            {
                Remember(shoulder);
                Remember(elbow);
                Remember(hand);
                Vector3 upper = elbow.position - shoulder.position;
                Vector3 pole = Vector3.ProjectOnPlane(upper, hand.position - shoulder.position).normalized;
                return (tip - hand.position, pole, hand.rotation, upper.magnitude + Vector3.Distance(elbow.position, hand.position) - .002f);
            }

            void Protract(Transform collar, Transform shoulder)
            {
                if (collar == null || weight <= 0f) return;
                Remember(collar);
                Quaternion toward = Quaternion.FromToRotation(shoulder.position - collar.position, target - collar.position);
                collar.rotation = Quaternion.RotateTowards(Quaternion.identity, toward, 44f * weight) * collar.rotation;
            }

            bool Fit(Transform shoulder, Vector3 ray, float reach)
            {
                ray = turn * ray;
                Vector3 seek = target - shoulder.position;
                if ((seek - ray).sqrMagnitude <= reach * reach) return false;
                float scale = Mathf.Max(.0001f, 2f * ray.magnitude * seek.magnitude);
                float cosine = (ray.sqrMagnitude + seek.sqrMagnitude - reach * reach) / scale;
                float excess = Vector3.Angle(ray, seek) - Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg;
                if (excess < .001f) return false;
                turn = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(ray, seek), excess) * turn;
                return true;
            }

            void Limit(Transform shoulder, Vector3 ray, float reach)
            {
                Vector3 arm = target - turn * ray - shoulder.position;
                target += Vector3.ClampMagnitude(arm, reach) - arm;
            }
        }
    }
}
