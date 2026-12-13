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
        private float _impactProgress, _lastPairSide;
        private bool _braced;

        // The view and the combat segment have different reach. Start transferring
        // weight before the stop, but only an actual wall stop can trigger the rebound.
        private void BraceThrust(Transform hilt)
        {
            Vector3 last = _wallTransfer;
            _wallTransfer = Vector3.zero;
            if (!_recoil) _braced = false;
            if (_patternId != "great_thrust" || (!_swing && !_recoil) || _rig == null ||
                _hips == null || _lowerSpine == null || !_anatomy.HasLeg(0) || !_anatomy.HasLeg(1) ||
                !_rig.TryGetComponent(out MeleeCombat melee) || !melee.TryGetSwingPresentation(out var swing))
                return;

            // Turning away can lose the predicted face before an actual stop.
            _wallTransfer = Vector3.MoveTowards(last, Vector3.zero, 1.8f * _poseDt);
            UpdateTransfer(hilt, swing);
            if (_wallTransfer.sqrMagnitude > 1e-9f) CarryThrust(hilt, HiltEnd(hilt), _wallTransfer);
        }

        private void UpdateTransfer(Transform hilt, in MeleeSwingStatus swing)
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
                        LayerMask.GetMask(GameConfig.LevelLayerName), QueryTriggerInteraction.Ignore))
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
            // The straight thrust translates its tip linearly over the active interval.
            SwingFrame frame = swing.PresentationFrame;
            float length = _pattern.BladeLength(_main);
            SwingGeometry.PathSegment(frame, _pattern, length, 0f, out _, out Vector3 start);
            SwingGeometry.PathSegment(frame, _pattern, length, 1f, out _, out Vector3 end);
            if (!Physics.Linecast(start, end, out var wall, LayerMask.GetMask(GameConfig.LevelLayerName),
                QueryTriggerInteraction.Ignore) || Vector3.Dot(wall.normal, _body.forward) > -.75f) return;

            float fraction = wall.distance / Vector3.Distance(start, end);
            float contact = _timing.Windup + fraction * _timing.Active;
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(contact - .16f, contact + .03f, _elapsed));
            if (weight <= 0f) return;
            Vector3 at = HiltEnd(hilt);
            float depth = Vector3.Dot(at - wall.point, wall.normal);
            float push = Mathf.Min(depth - .01f, Mathf.Clamp(depth, -.25f, .25f) * weight);
            _wallTransfer = -wall.normal * push +
                Vector3.ClampMagnitude(Vector3.ProjectOnPlane(wall.point - at, wall.normal), .12f) * weight;
        }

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
                if (!renderer.enabled || renderer.forceRenderingOff ||
                    renderer.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly ||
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

        private Vector3 PlantedTransfer(Vector3 delta)
        {
            Vector3 shift = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(delta, Vector3.up), .16f);
            for (int side = 0; side < 2; side++)
            {
                Vector3 leg = _anatomy.UpperLeg[side].position - _anatomy.Foot[side].position;
                float reach = _anatomy.ThighLength[side] + _anatomy.ShinLength[side] - .002f;
                Vector3 horizontal = Vector3.ProjectOnPlane(leg + shift, Vector3.up);
                float height = Mathf.Sqrt(Mathf.Max(0f, reach * reach - horizontal.sqrMagnitude));
                shift.y = Mathf.Clamp(height - leg.y, -.085f, shift.y);
            }
            return shift;
        }

        // Rotate the pair of solved arms about the line through BOTH shoulder
        // sockets. Every hand, finger and the prop undergo the same rigid motion.
        // Lean from the waist and close the remaining distance over planted feet.
        private void CarryThrust(Transform hilt, Vector3 tip, Vector3 offset)
        {
            // The first wall sample can arrive while the tip is still high and
            // off-axis. A single cap on XYZ then steals reach from the normal.
            // Limit the approach and the angular correction independently.
            Vector3 forward = _body.forward;
            float advance = Mathf.Clamp(Vector3.Dot(offset, forward), -.25f, .34f);
            offset = forward * advance + Vector3.ClampMagnitude(Vector3.ProjectOnPlane(offset, forward), .22f);
            Vector3 pivot = _lowerSpine.position;
            Vector3 shoulder = (_rightShoulder.position + _leftShoulder.position) * .5f;
            Vector3 axis = (_rightShoulder.position - _leftShoulder.position).normalized;
            Vector3 target = tip + offset;
            float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(tip - pivot, Vector3.up),
                Vector3.ProjectOnPlane(target - pivot, Vector3.up), Vector3.up);
            Quaternion turn = Quaternion.AngleAxis(Mathf.Clamp(yaw, -8f, 8f), Vector3.up);
            float lean = Mathf.Clamp(advance * 62f, -10f, 18f);
            Quaternion trunk = default, arms = default;
            Vector3 center = default, shift = default;
            // Keep the ankles planted. If the hips run out of travel, lean
            // farther from the waist and re-aim the solved pair of arms.
            for (int pass = 0; pass < 5; pass++)
            {
                trunk = turn * Quaternion.AngleAxis(lean, _body.right);
                center = pivot + trunk * (shoulder - pivot);
                arms = trunk;
                Vector3 hinge = trunk * axis;
                for (int pitch = 0; pitch < 5; pitch++)
                {
                    Vector3 ray = arms * (tip - shoulder);
                    Vector3 delta = target - center - ray;
                    shift = PlantedTransfer(delta);
                    float slope = Vector3.Cross(hinge, ray).y;
                    if (Mathf.Abs(delta.y - shift.y) < .00005f || pitch == 4 || Mathf.Abs(slope) < .5f) break;
                    float angle = Mathf.Clamp((delta.y - shift.y) / slope * Mathf.Rad2Deg, -20f, 20f);
                    arms = Quaternion.AngleAxis(angle, hinge) * arms;
                }

                float missing = Vector3.Dot(target - center - shift - arms * (tip - shoulder), forward);
                if (missing < .0001f || lean >= 28f) break;
                float height = Mathf.Max(.18f, center.y - pivot.y);
                lean = Mathf.Min(28f, lean + (missing + .003f) / height * Mathf.Rad2Deg);
            }

            // During recoil the two IK reach limits exchange roles. Carry the
            // sideways motion over neighbouring samples instead of snapping both
            // wrists sideways together. Leave the actual impact unconstrained.
            Vector3 pair = center + arms * ((_left.position + _right.position) * .5f - shoulder);
            float side = Vector3.Dot(pair + shift - _body.position, _body.right);
            if (_braced && _recoilProgress > _impactProgress && _poseDt > 0f)
            {
                float eased = Mathf.MoveTowards(_lastPairSide, side, 2.4f * _poseDt);
                shift = PlantedTransfer(shift + _body.right * (eased - side));
            }
            _lastPairSide = Vector3.Dot(pair + shift - _body.position, _body.right);

            Vector3 ankleR = _rightFoot.position, ankleL = _leftFoot.position;
            Vector3 kneeR = _rightLowerLeg.position, kneeL = _leftLowerLeg.position;
            Quaternion look = _head != null ? _head.rotation : Quaternion.identity;
            Remember(_hips);
            Remember(_lowerSpine);
            Remember(_head);
            Remember(_rightShoulder);
            Remember(_leftShoulder);
            _hips.position += shift;
            _lowerSpine.rotation = trunk * _lowerSpine.rotation;
            Quaternion counter = arms * Quaternion.Inverse(trunk);
            _rightShoulder.rotation = counter * _rightShoulder.rotation;
            _leftShoulder.rotation = counter * _leftShoulder.rotation;
            if (_head != null) _head.rotation = look;
            hilt.SetPositionAndRotation(center + shift + arms * (hilt.position - shoulder), arms * hilt.rotation);
            StanceLeg(0, _rightUpperLeg, _rightLowerLeg, _rightFoot, ankleR, kneeR + shift * .5f, _rightFoot.rotation);
            StanceLeg(1, _leftUpperLeg, _leftLowerLeg, _leftFoot, ankleL, kneeL + shift * .5f, _leftFoot.rotation);
        }
    }
}
