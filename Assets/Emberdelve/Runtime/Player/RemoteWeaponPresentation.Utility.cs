using Emberdelve.Combat;
using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        private SkinnedMeshRenderer _greatHelm;
        private Mesh _originalHelm, _liftMesh;
        private Vector3 _mouthInHead;
        private bool _hasMouth;
        private float _utilityPhase, _helmLift, _returnTime;
        private readonly Vector3[] _lastUtilityWrist = new Vector3[2], _lastUtilityElbow = new Vector3[2];
        private readonly Quaternion[] _lastUtilityHandTurn = new Quaternion[2];
        private bool _hasUtilityPose;

        private void BindUtilityFace(GameObject model)
        {
            ReleaseUtilityFace();
            _hasMouth = _hasUtilityPose = _wasWrapping = _releasingLinen = false;
            _returnTime = _helmLift = _drinkRaise = 0f;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.name == "GreatHelm") _greatHelm = skin;
                if (skin.name != "Body" || skin.sharedMesh == null) continue;
                // Both original LowPoly bodies use the same sculpted centre of the upper lip.
                if (skin.sharedMesh.name != "Warrior_Body" && skin.sharedMesh.name != "Archer_Body") continue;
                int index = System.Array.IndexOf(skin.bones, _head);
                if (index < 0) continue;
                _mouthInHead = skin.sharedMesh.bindposes[index].MultiplyPoint3x4(new Vector3(0f, 1.6012f, .16259f));
                _hasMouth = true;
            }
        }

        private void SetHelmLift(float amount)
        {
            _helmLift = amount;
            if (_greatHelm == null || !_greatHelm.gameObject.activeInHierarchy) return;
            if (_liftMesh == null)
            {
                if (amount <= 0f) return;
                _originalHelm = _greatHelm.sharedMesh;
                if (_originalHelm == null || !_originalHelm.isReadable) return;
                _liftMesh = Instantiate(_originalHelm);
                _liftMesh.name = _originalHelm.name + " (drink lift)";
                var delta = new Vector3[_liftMesh.vertexCount];
                // The authored great helm and its mail skirt form one removable piece. Its mesh is in model metres.
                for (int i = 0; i < delta.Length; i++) delta[i] = new Vector3(0f, .145f, 0f);
                _liftMesh.AddBlendShapeFrame("Lift whole helm", 100f, delta, null, null);
                _greatHelm.sharedMesh = _liftMesh;
            }
            _greatHelm.SetBlendShapeWeight(_liftMesh.blendShapeCount - 1, amount * 100f);
        }

        private void ReleaseUtilityFace()
        {
            if (_liftMesh != null)
            {
                if (_greatHelm != null && _greatHelm.sharedMesh == _liftMesh) _greatHelm.sharedMesh = _originalHelm;
                Discard(_liftMesh);
            }
            _greatHelm = null; _originalHelm = _liftMesh = null;
        }

        private static float Ease(float from, float to, float t) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

        internal void PresentSliceUtility()
        {
            if (_sliceMotion.Dead || _sliceMotion.Fresh)
            {
                SetUtility(string.Empty, null);
                _returnTime = 0f;
                if (_sliceMotion.Dead) return;
            }

            // The interrupted wrap keeps its roll until the original release has unwound it.
            string key = _sliceMotion.UtilityKey ?? string.Empty;
            if (_sliceMotion.UtilityItem == 0 && (_releasingLinen || CanReleaseLinen)) return;
            if (key != _utilityId) SetUtility(key, null);
        }

        private bool CanReleaseLinen => _wasWrapping && _hasUtilityPose && _utilityPhase < .97f && _drinkRaise > .01f;

        private void PoseUtility()
        {
            LeanWithGaze();
            bool usingItem = _sliceMotion.UtilityItem != 0;
            float p = _sliceMotion.UtilityProgress;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!_sliceBody)
            {
                usingItem = _drink != null && _drink.IsUsingHeldStack;
                p = usingItem ? _drink.Progress : 0f;
            }
#endif
            var linen = _utilityObject.GetComponent<BandageVisual>();
            if (linen != null && !usingItem && CanReleaseLinen)
                BeginLinenRelease(linen);
            _wasWrapping = linen != null && usingItem;
            if (usingItem) { _utilityPhase = p; _releasingLinen = false; }
            if (linen != null && _releasingLinen)
            {
                ReleaseInterruptedLinen(linen);
                CacheUtilityHands();
                return;
            }
            float active = usingItem ? Ease(.05f, .34f, p) * (1f - Ease(.79f, .97f, p)) : 0f;
            _drinkRaise = Mathf.MoveTowards(_drinkRaise, active, _poseDt * 5f);
            var bottle = _utilityObject.GetComponent<PotionBottleVisual>();
            if (bottle != null) PoseDraught(bottle, p, usingItem);
            else if (linen != null) PoseLinen(linen, p, usingItem);
            else
            {
                Vector3 grip = Carried(_body.TransformPoint(new Vector3(.24f, 1.02f, .30f)));
                _utilityObject.transform.SetPositionAndRotation(grip, _body.rotation);
                Reach(_rightShoulder, _rightElbow, _right, grip);
            }
            CacheUtilityHands();
        }

        private void PoseDraught(PotionBottleVisual bottle, float p, bool usingItem)
        {
            Quaternion turn = _leanTurn * _body.rotation;
            Vector3 right = turn * Vector3.right, forward = turn * Vector3.forward, up = turn * Vector3.up;
            Vector3 mouth = _hasMouth && _head != null ? _head.position + _head.rotation * _mouthInHead
                : UtilityEye - up * .085f + forward * .015f;
            bool helmet = _greatHelm != null && _greatHelm.gameObject.activeInHierarchy;
            float lift = helmet && usingItem ? Ease(.03f, .25f, p) * (1f - Ease(.77f, .99f, p)) : 0f;
            SetHelmLift(Mathf.MoveTowards(_helmLift, lift, _poseDt * 7f));
            float sip = usingItem ? Ease(.22f, .44f, p) * (1f - Ease(.70f, .87f, p)) : 0f;
            Quaternion vialTurn = turn * Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(0f, 38f, 0f) * Quaternion.Euler(-103f, 0f, 0f), sip);
            Vector3 axis = vialTurn * Vector3.up;
            Vector3 carry = Carried(_body.TransformPoint(new Vector3(.21f, 1.05f, .34f)));
            Vector3 offered = mouth + right * .14f - up * .07f + forward * .32f;
            Vector3 centre = Vector3.Lerp(carry, offered, _drinkRaise);
            // The authored vial lip is 184 mm from the bottom. Hold the lower glass, leaving its neck clear.
            centre = Vector3.Lerp(centre, mouth + forward * .005f - axis * .136f, sip);
            Vector3 fingers = (forward * .80f + up * .45f).normalized;
            Vector3 actualGrip = GripUtility(centre, fingers, -right, .036f);
            bottle.transform.SetPositionAndRotation(actualGrip - axis * .048f, vialTurn);
            bottle.SetDrinkProgress(p, usingItem);
            if (helmet && _left != null)
            {
                Vector3 rim = mouth - right * .104f + forward * .016f + up * (-.025f + .145f * _helmLift);
                float support = usingItem ? Ease(0f, .07f, p) * (1f - Ease(.90f, 1f, p)) : _helmLift;
                KeyArm(1, rim - up * .072f - right * .030f, rim - right * .24f - up * .24f,
                    up, -right, support);
            }
        }

        private void PoseLinen(BandageVisual linen, float p, bool usingItem)
        {
            Quaternion turn = _leanTurn * _body.rotation;
            Vector3 up = turn * Vector3.up, forward = turn * Vector3.forward, right = turn * Vector3.right;
            Vector3 eye = UtilityEye;
            Vector3 carry = Carried(_body.TransformPoint(new Vector3(.21f, 1.04f, .33f)));
            Vector3 armTarget = eye + right * .055f - up * .145f + forward * .53f;
            KeyArm(1, armTarget, armTarget - right * .38f - up * .07f - forward * .10f,
                (right + forward * .18f).normalized, up, _drinkRaise);
            Vector3 axis = _left != null && _leftElbow != null ? (_left.position - _leftElbow.position).normalized : right;
            Vector3 radial = Vector3.ProjectOnPlane(up, axis).normalized;
            Vector3 tangent = Vector3.Cross(axis, radial);
            Vector3 start = _left != null && _leftElbow != null ? Vector3.Lerp(_leftElbow.position, _left.position, .50f) : armTarget;
            float wrap = Mathf.InverseLerp(.25f, .76f, _utilityPhase) * (usingItem ? 1f : _drinkRaise);
            float a = wrap * Mathf.PI * 3.5f;
            Vector3 normal = radial * Mathf.Cos(a) + tangent * Mathf.Sin(a);
            float radius = _greatHelm != null ? .064f : .052f;
            Vector3 roll = Vector3.Lerp(carry, start + axis * (.063f * wrap) + normal * (radius + .055f), _drinkRaise);
            Quaternion rollTurn = Quaternion.Slerp(turn, Quaternion.LookRotation(Vector3.Cross(axis, normal), normal), _drinkRaise);
            Vector3 hub = rollTurn * Vector3.right;
            Vector3 actualGrip = GripUtility(roll + hub * .056f, forward, -hub, .021f);
            linen.transform.SetPositionAndRotation(actualGrip - hub * .056f - rollTurn * Vector3.up * .055f, rollTurn);
            linen.SetApplyProgress(p, usingItem);
            linen.ShowWinding(start, axis, radial, radius, wrap, _drinkRaise);
        }

        // Place the physical grip in the palm beyond the wrist, then place the prop from the solved hand.
        private Vector3 GripUtility(Vector3 grip, Vector3 fingers, Vector3 palm, float radius)
        {
            if (!HasHandFrame) return grip;
            fingers = Vector3.ProjectOnPlane(fingers, palm).normalized;
            if (fingers.sqrMagnitude < .5f) fingers = Vector3.ProjectOnPlane(_body.up, palm).normalized;
            Vector3 offset = fingers * (.80f * Vector3.Distance(_middle.position, _right.position)) + palm * (.014f + radius);
            Vector3 wrist = grip - offset;
            KeyArm(0, wrist, wrist + _body.TransformVector(new Vector3(.26f, -.23f, -.18f)), fingers, -palm, 1f);
            KeyFist(0, 1f);
            return Vector3.Lerp(_right.position, _middle.position, .80f) + PalmNormal * (.014f + radius);
        }

        private const float ReleaseLinenSeconds = .15f, LowerLinenSeconds = .52f;
        private bool _wasWrapping, _releasingLinen;
        private float _releaseElapsed, _releaseRaise;
        private readonly Vector3[] _releaseWrist = new Vector3[2], _releaseElbow = new Vector3[2];
        private readonly Quaternion[] _releaseTurn = new Quaternion[2];
        private Vector3 _releaseProp;
        private Quaternion _releasePropTurn;

        private void BeginLinenRelease(BandageVisual linen)
        {
            _releasingLinen = true;
            _releaseElapsed = 0f;
            _releaseRaise = _drinkRaise;
            for (int i = 0; i < 2; i++)
            {
                _releaseWrist[i] = _lastUtilityWrist[i];
                _releaseElbow[i] = _lastUtilityElbow[i];
                _releaseTurn[i] = _lastUtilityHandTurn[i];
            }
            _releaseProp = _body.InverseTransformPoint(linen.transform.position);
            _releasePropTurn = Quaternion.Inverse(_body.rotation) * linen.transform.rotation;
        }

        private void ReleaseInterruptedLinen(BandageVisual linen)
        {
            // First slip the loose end free at the last contact. Then lower both hands on one path.
            // Recomputing a circular stroke on a forearm which is already coming down doubles that movement.
            float free = Ease(0f, ReleaseLinenSeconds, _releaseElapsed);
            float lower = Ease(ReleaseLinenSeconds, ReleaseLinenSeconds + LowerLinenSeconds, _releaseElapsed);
            _drinkRaise = _releaseRaise * (1f - lower);
            Quaternion carryTurn = _leanTurn * _body.rotation;
            Vector3 hub = carryTurn * Vector3.right;
            Vector3 carry = Carried(_body.TransformPoint(new Vector3(.21f, 1.04f, .33f)));
            Vector3 endGrip = GripUtility(carry + hub * .056f, carryTurn * Vector3.forward, -hub, .021f);
            Vector3 carryRoot = endGrip - hub * .056f - carryTurn * Vector3.up * .055f;
            Vector3 endOffset = Quaternion.Inverse(_right.rotation) * (carryRoot - _right.position);
            Quaternion endTurn = Quaternion.Inverse(_right.rotation) * carryTurn;

            for (int side = 0; side < 2; side++)
            {
                Transform hand = side == 0 ? _right : _left, elbow = side == 0 ? _rightElbow : _leftElbow;
                Transform shoulder = side == 0 ? _rightShoulder : _leftShoulder;
                Vector3 target = Vector3.Lerp(_body.TransformPoint(_releaseWrist[side]), hand.position, lower);
                Vector3 pole = Vector3.Lerp(_body.TransformPoint(_releaseElbow[side]), elbow.position, lower);
                Quaternion rotation = Quaternion.Slerp(_body.rotation * _releaseTurn[side], hand.rotation, lower);
                Remember(shoulder); Remember(elbow); Remember(hand);
                ReachArm(shoulder, elbow, hand, target, pole - shoulder.position, 1f);
                hand.rotation = rotation;
            }

            Quaternion startTurn = Quaternion.Inverse(_releaseTurn[0]);
            Vector3 startOffset = startTurn * (_releaseProp - _releaseWrist[0]);
            linen.transform.SetPositionAndRotation(
                _right.position + _right.rotation * Vector3.Lerp(startOffset, endOffset, lower),
                _right.rotation * Quaternion.Slerp(startTurn * _releasePropTurn, endTurn, lower));
            linen.SetApplyProgress(_utilityPhase * (1f - lower), lower < 1f);
            Vector3 axis = (_left.position - _leftElbow.position).normalized;
            Vector3 start = Vector3.Lerp(_leftElbow.position, _left.position, .50f);
            linen.ReleaseWinding(start, axis, Vector3.ProjectOnPlane(carryTurn * Vector3.up, axis).normalized,
                _greatHelm != null ? .064f : .052f, Mathf.InverseLerp(.25f, .76f, _utilityPhase), _releaseRaise, free);
            _releaseElapsed += _poseDt;
            if (lower >= 1f) { _releasingLinen = false; _utilityPhase = 0f; }
        }

        private void CacheUtilityHands()
        {
            if (_right == null || _left == null || _rightElbow == null || _leftElbow == null) return;
            for (int side = 0; side < 2; side++)
            {
                var hand = side == 0 ? _right : _left;
                var elbow = side == 0 ? _rightElbow : _leftElbow;
                _lastUtilityWrist[side] = _body.InverseTransformPoint(hand.position);
                _lastUtilityElbow[side] = _body.InverseTransformPoint(elbow.position);
                _lastUtilityHandTurn[side] = Quaternion.Inverse(_body.rotation) * hand.rotation;
            }
            _hasUtilityPose = true;
        }

        private void ReturnFromUtility(bool visible)
        {
            if (_returnTime <= 0f) return;
            if (_sliceBody && visible)
            {
                // Rigged bodies refresh these in PoseLateFrame, ECS poses directly via PoseNow.
                Visibility(_mainRenderers, true);
                Visibility(_offRenderers, true);
            }
            if (!visible || _guard || _swing || _recoil || _drawing || _reaction.Kind != CombatReactionKind.None)
            { _returnTime = 0f; return; }
            _returnTime = Mathf.Max(0f, _returnTime - _poseDt);
            float weight = Ease(0f, .18f, _returnTime);
            for (int side = 0; side < 2; side++)
            {
                Transform hand = side == 0 ? _right : _left, elbow = side == 0 ? _rightElbow : _leftElbow;
                Transform shoulder = side == 0 ? _rightShoulder : _leftShoulder;
                if (hand == null || shoulder == null || elbow == null) continue;
                Vector3 before = hand.position;
                Quaternion turn = hand.rotation;
                Vector3 to = Vector3.Lerp(before, _body.TransformPoint(_lastUtilityWrist[side]), weight);
                Vector3 pole = Vector3.Lerp(elbow.position, _body.TransformPoint(_lastUtilityElbow[side]), weight);
                Remember(shoulder); Remember(elbow); Remember(hand);
                ReachArm(shoulder, elbow, hand, to, pole - shoulder.position);
                hand.rotation = Quaternion.Slerp(turn, _body.rotation * _lastUtilityHandTurn[side], weight);
                GameObject prop = side == 0 ? _mainObject : _offObject;
                if (prop == null) continue;
                Quaternion delta = hand.rotation * Quaternion.Inverse(turn);
                prop.transform.SetPositionAndRotation(hand.position + delta * (prop.transform.position - before), delta * prop.transform.rotation);
                Visibility(side == 0 ? _mainRenderers : _offRenderers, _returnTime <= .12f);
            }
        }
    }
}
