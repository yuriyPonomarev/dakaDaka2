using UnityEngine;
using Emberdelve.Combat;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
        private const float QuiverBeltHeight = .075f;
        private const float QuiverSideOfHip = .155f;
        private const float QuiverThighFollow = .82f;

        private enum QuiverContact { None, FallbackDraw, Draw, Reload }

        private QuiverContact _quiverContact;
        private float _quiverContactWeight, _quiverReloadProgress;
        private Transform _quiverArrow, _storedDrawArrow;
        private QuiverContact _lastQuiverAction;
        private float _lastQuiverPhase;
        private Vector3 _actionGripInPelvis, _backNockInBone;
        private Quaternion _actionHandInPelvis;
        // The quiver hand's elbow direction about the shoulder-wrist line, in the pelvis's frame, kept from frame to frame.
        private Vector3 _quiverBend;
        private bool _quiverBendSet;
        private Transform _quiverBackRig, _quiverBackMountBone;

        private void UpdateQuiverMount()
        {
            Transform quiver = _quiver.transform;
            if (!_hips || !_rightUpperLeg || !_rightLowerLeg || _anatomy == null)
            {
                quiver.SetPositionAndRotation(_body.TransformPoint(QuiverPosition),
                    _body.rotation * Quaternion.Euler(QuiverEuler));
                return;
            }

            Quaternion pelvis = _anatomy.PelvisFrame;
            Vector3 outward = pelvis * Vector3.right;
            Vector3 up = pelvis * Vector3.up;
            Vector3 forward = pelvis * Vector3.forward;
            Vector3 hip = _rightUpperLeg.position;
            Vector3 belt = hip + up * QuiverBeltHeight + outward * QuiverSideOfHip + forward * .015f;

            // The mouth is the suspension point. The case pivots under it with the thigh's
            // swing, while the sideways constraint keeps the rigid bottom outside the leg.
            Vector3 thighUp = (hip - _rightLowerLeg.position).normalized;
            Vector3 caseUp = Vector3.Slerp(up, thighUp, QuiverThighFollow) + forward * .11f;
            float inwardAtBottom = Vector3.Dot(caseUp, outward);
            caseUp -= outward * Mathf.Max(.065f, inwardAtBottom + .065f);
            Quaternion turn = Quaternion.LookRotation(Vector3.Cross(outward, caseUp), caseUp);
            quiver.SetPositionAndRotation(belt - turn * QuiverMouth, turn);
        }

        private void QueueQuiverContact(BowPresentation bow, bool reloading, float reloadProgress)
        {
            Transform arrow = bow.transform.Find("NockedArrow");
            Transform bundle = bow.transform.Find("ReloadArrows");
            // Table poses can introduce the same props again on their next frame. Restore their
            // authored size before applying a new extraction or insertion.
            if (arrow) arrow.localScale = Vector3.one;
            if (reloading) BindBackQuiverNock();
            if (bundle)
            {
                bundle.localScale = Vector3.one;
                // Only a rig with a real back case can transfer the bundle from that case.
                // Other rigs keep the weapon's authored reload presentation.
                if (_quiverBackMountBone) bundle.gameObject.SetActive(false);
            }

            if (_rangedTable.State == "draw")
            {
                _quiverContact = QuiverContact.Draw;
                _quiverArrow = arrow;
            }
            else if (reloading && _quiverBackMountBone && _rangedTable.State == "reload")
            {
                _quiverContact = QuiverContact.Reload;
                _quiverReloadProgress = reloadProgress;
                _quiverArrow = bundle;
            }
        }

        private static float ContactWeight(float phase, float start, float arrive, float depart, float end) =>
            PhaseBetween(phase, start, arrive) * (1f - PhaseBetween(phase, depart, end));

        private static float PhaseBetween(float phase, float start, float end) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, phase));

        private void FinishQuiverPose()
        {
            QuiverContact contact = _quiverContact;
            Transform arrow = _quiverArrow;
            _quiverContact = QuiverContact.None;
            _quiverArrow = null;
            if (!_quiver || !_quiver.activeSelf || !_mainObject || _main == null || !_main.CanBowGuard) return;

            Transform quiver = _quiver.transform;
            Vector3 priorMouth = quiver.TransformPoint(QuiverMouth);
            UpdateQuiverMount(); // Uses the final pelvis and leg, after gait, turn, terrain and crouch IK.
            if (!_storedDrawArrow) _storedDrawArrow = quiver.Find("Arrow0");
            if (_storedDrawArrow)
                _storedDrawArrow.gameObject.SetActive(contact != QuiverContact.Draw || _drawProgress < BowPresentation.ArrowTakenAt);

            if (!_right || !_rightShoulder || !_rightElbow) return;
            if (contact == QuiverContact.Draw || contact == QuiverContact.Reload)
                BeginQuiverAction(contact, contact == QuiverContact.Draw ? _drawProgress : _quiverReloadProgress);
            else
                _lastQuiverAction = QuiverContact.None;

            if (contact == QuiverContact.Draw && arrow)
                FollowDrawArrow(quiver, arrow);
            else if (contact == QuiverContact.Reload && arrow)
                TransferReloadArrows(quiver, arrow);
            else if (contact == QuiverContact.FallbackDraw && _quiverContactWeight > 0f)
            {
                Vector3 delta = (quiver.TransformPoint(QuiverMouth) - priorMouth) * _quiverContactWeight;
                ShiftQuiverHand(delta, _quiverContactWeight);
                if (arrow && arrow.gameObject.activeSelf) arrow.position += delta;
            }
        }

        private void BeginQuiverAction(QuiverContact contact, float phase)
        {
            Transform pelvis = _hips ? _hips : _body;
            if (_lastQuiverAction != contact || phase < _lastQuiverPhase)
            {
                _actionGripInPelvis = pelvis.InverseTransformPoint(HandGrip());
                _actionHandInPelvis = Quaternion.Inverse(pelvis.rotation) * _right.rotation;
                _quiverBendSet = false;
            }
            _lastQuiverAction = contact;
            _lastQuiverPhase = phase;
        }

        private void FollowDrawArrow(Transform quiver, Transform arrow)
        {
            float phase = _drawProgress;
            float taken = BowPresentation.ArrowTakenAt, nocked = BowPresentation.ArrowNockedAt;
            const float onString = .36f;
            if (phase >= onString) return;
            bool takenFromCase = phase >= taken;
            arrow.gameObject.SetActive(takenFromCase);
            KeyFist(0, .56f * ContactWeight(phase, .045f, .076f, .285f, onString));

            Transform pelvis = _hips ? _hips : _body;
            Vector3 storedNock = _storedDrawArrow ? _storedDrawArrow.position : quiver.TransformPoint(Vector3.up * .335f);
            Vector3 keyedGrip = HandGrip();
            Vector3 home = pelvis.TransformPoint(_actionGripInPelvis);
            float reach = PhaseBetween(phase, 0f, taken);
            float extract = PhaseBetween(phase, taken, .18f);
            float handoff = PhaseBetween(phase, .14f, nocked);
            Vector3 drawn = storedNock + quiver.up * (.24f * extract) + quiver.right * (.08f * extract);
            float control = PhaseBetween(phase, 0f, .035f) * (1f - handoff);
            Vector3 grip = Vector3.Lerp(keyedGrip, Vector3.Lerp(home, drawn, reach), control);
            PoseQuiverGrip(grip, pelvis.rotation * _actionHandInPelvis, control);

            if (!takenFromCase) return;
            Quaternion turn = Quaternion.Slerp(IntoQuiver(quiver), arrow.rotation, handoff);
            Vector3 nock = Vector3.Lerp(FingerContact(), arrow.position, PhaseBetween(phase, .285f, onString));
            arrow.SetPositionAndRotation(nock, turn);
            LimitShaftInCase(quiver, arrow, 1f - handoff);
        }

        private void TransferReloadArrows(Transform quiver, Transform bundle)
        {
            const float take = .38f, lifted = .51f, entry = .67f, stowed = .85f;
            float phase = _quiverReloadProgress;

            Quaternion chest = ChestNow;
            Vector3 right = chest * Vector3.right;
            Vector3 up = chest * Vector3.up;
            Vector3 forward = chest * Vector3.forward;
            Vector3 back = _quiverBackMountBone.TransformPoint(_backNockInBone);
            Vector3 mouth = quiver.TransformPoint(QuiverMouth);

            Transform pelvis = _hips ? _hips : _body;
            Vector3 home = pelvis.TransformPoint(_actionGripInPelvis);
            float reach = PhaseBetween(phase, 0f, take);
            float extract = PhaseBetween(phase, take, lifted);
            float transfer = PhaseBetween(phase, lifted, entry);
            float insert = PhaseBetween(phase, entry, stowed);
            float release = PhaseBetween(phase, stowed, 1f);
            Vector3 aboveBack = back + up * (.13f * extract) + right * (.16f * extract);
            Vector3 atRim = mouth + quiver.up * Mathf.Lerp(.47f, .025f, insert);
            Vector3 carry = Vector3.Lerp(aboveBack, atRim, transfer) + right * (.12f * Mathf.Sin(Mathf.PI * transfer));
            Vector3 reachBack = Vector3.Lerp(home, carry, reach) + right * (.16f * Mathf.Sin(Mathf.PI * reach));
            float control = PhaseBetween(phase, 0f, .11f) * (1f - release);
            KeyFist(0, .45f * ContactWeight(phase, .28f, take, .83f, .99f));
            Vector3 grip = Vector3.Lerp(FingerContact(), reachBack, control);
            PoseQuiverGrip(grip, pelvis.rotation * _actionHandInPelvis, control);
            MatchQuiverFinger(grip, control);

            if (phase < take || phase >= stowed) return;
            bundle.gameObject.SetActive(true);
            // The first visible nocks line up with the stored arrows. Within the first part
            // of the extraction this becomes a strictly hand-relative prop.
            Vector3 nock = Vector3.Lerp(back, FingerContact(), PhaseBetween(phase, take, .415f));
            Quaternion backAxis = Quaternion.LookRotation(-up - right * .58f + forward * .12f, forward);
            Quaternion intoRim = Quaternion.LookRotation(mouth - nock, quiver.forward);
            Quaternion axis = Quaternion.Slerp(backAxis, intoRim, PhaseBetween(phase, .48f, entry));
            bundle.SetPositionAndRotation(nock, axis);
            float exposed = Mathf.Lerp(.14f, AmmunitionGeometry.NockedArrowLength, extract);
            float insertIntoCase = PhaseBetween(phase, .56f, .645f);
            float finish = 1f - PhaseBetween(phase, .79f, stowed);
            bundle.localScale = new Vector3(finish, finish, finish);
            // Clip each shaft at the mouth along its own ray. At the start of insertion the
            // inner shaft, outer shaft and fletching have different points of entry.
            foreach (Transform shaft in bundle)
            {
                float down = -Vector3.Dot(shaft.forward, quiver.up);
                float above = Vector3.Dot(shaft.position - mouth, quiver.up);
                float toMouth = down > .01f ? Mathf.Max(.001f, above / down + .001f) : exposed;
                float length = Mathf.Lerp(exposed, Mathf.Min(exposed, toMouth), insertIntoCase);
                shaft.localScale = new Vector3(1f, 1f, length / AmmunitionGeometry.NockedArrowLength);
            }
        }

        private Vector3 FingerContact()
        {
            // The pads are just beyond the last visible finger joints.
            var index = _fingers[2];
            var middle = _fingers[5];
            if (!index || !middle || !_fingers[1] || !_fingers[4]) return HandGrip();
            Vector3 indexPad = index.position + (index.position - _fingers[1].position).normalized * .009f;
            Vector3 middlePad = middle.position + (middle.position - _fingers[4].position).normalized * .009f;
            return (indexPad + middlePad) * .5f;
        }

        private void MatchQuiverFinger(Vector3 grip, float weight)
        {
            if (weight <= 0f) return;
            Vector3 correction = (grip - FingerContact()) * weight;
            if (correction.sqrMagnitude < 1e-8f) return;
            Quaternion hand = _right.rotation;
            Vector3 shoulder = _rightShoulder.position;
            Vector3 toward = _right.position + correction - shoulder;
            float distance = toward.magnitude;
            if (distance < .001f) return;
            Vector3 upper = _rightElbow.position - shoulder;
            Vector3 lower = _right.position - _rightElbow.position;
            float upperLength = upper.magnitude, lowerLength = lower.magnitude;
            if (upperLength < .001f || lowerLength < .001f) return;
            Vector3 direction = toward / distance;
            Vector3 pole = Vector3.ProjectOnPlane(upper, direction);
            if (pole.sqrMagnitude < .000001f) pole = Vector3.ProjectOnPlane(ChestNow * Vector3.right, direction);
            float reach = Mathf.Clamp(distance, ShortestReach(upperLength, lowerLength, ElbowMostBent), upperLength + lowerLength - .001f);
            float along = (upperLength * upperLength + reach * reach - lowerLength * lowerLength) / (2f * reach);
            Vector3 elbow = shoulder + direction * along + pole.normalized *
                Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            Vector3 wrist = shoulder + direction * reach;
            _rightShoulder.rotation = Quaternion.FromToRotation(upper, elbow - shoulder) * _rightShoulder.rotation;
            _rightElbow.rotation = Quaternion.FromToRotation(_right.position - _rightElbow.position, wrist - _rightElbow.position) *
                _rightElbow.rotation;
            _right.rotation = hand;
        }

        private void BindBackQuiverNock()
        {
            Transform rig = _anatomy?.Root;
            if (rig == _quiverBackRig) return;
            _quiverBackRig = rig;
            _quiverBackMountBone = null;
            if (rig) CacheBackQuiverNock(rig);
        }

        private void CacheBackQuiverNock(Transform rig)
        {
            foreach (SkinnedMeshRenderer skin in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.name != "QuiverBack" || !skin.sharedMesh) continue;
                var mesh = new Mesh();
                skin.BakeMesh(mesh);
                Vector3[] vertices = mesh.vertices;
                Discard(mesh);
                int highest = -1;
                float height = float.NegativeInfinity;
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 local = _body.InverseTransformPoint(skin.transform.TransformPoint(vertices[i]));
                    vertices[i] = local;
                    if (local.x < .045f || local.z > -.065f || local.y <= height) continue;
                    highest = i;
                    height = local.y;
                }
                if (highest < 0) return;
                BoneWeight[] weights = skin.sharedMesh.boneWeights;
                Transform[] bones = skin.bones;
                if (highest >= weights.Length || weights[highest].boneIndex0 >= bones.Length) return;
                _quiverBackMountBone = bones[weights[highest].boneIndex0];
                if (!_quiverBackMountBone) return;
                _backNockInBone = _quiverBackMountBone.InverseTransformPoint(_body.TransformPoint(vertices[highest]));
                return;
            }
        }

        private void PoseQuiverGrip(Vector3 grip, Quaternion carryTurn, float weight)
        {
            if (weight <= 0f) return;
            Quaternion keyedTurn = _right.rotation;
            Vector3 wrist = _right.position + grip - HandGrip();
            Vector3 pole = ChestNow * new Vector3(.82f, -.34f, -.34f);
            Vector3 authoredPole = _rightElbow.position - _rightShoulder.position;
            ReachArm(_rightShoulder, _rightElbow, _right, wrist,
                SteadyQuiverBend(wrist, Vector3.Slerp(authoredPole.normalized, pole.normalized, weight)), weight);
            _right.rotation = Quaternion.Slerp(keyedTurn, carryTurn, weight);
            Vector3 alongHand = HandGrip() - _right.position;
            Vector3 alongForearm = _right.position - _rightElbow.position;
            if (alongHand.sqrMagnitude < 1e-8f || alongForearm.sqrMagnitude < 1e-8f) return;
            Quaternion cuff = Quaternion.FromToRotation(alongHand, alongForearm);
            _right.rotation = Quaternion.Slerp(Quaternion.identity, cuff, weight) * _right.rotation;
        }

        /// <summary>
        /// The elbow's direction about the shoulder-wrist line turns towards <paramref name="asked"/> at most SwivelRate. The
        /// reload's carry from the back case to the hip passes the hand 17 cm from the shoulder, where that line swings fast
        /// and its asked elbow with it: the Archer's upper arm turned 89 degrees in a frame at 0.65 of the reload, the hand 84
        /// against it (with the chest on our rest, BodySwordMotion.ReferenceChestRest, 15 Dec 2026). As CarryTo keeps its own.
        /// </summary>
        private Vector3 SteadyQuiverBend(Vector3 wrist, Vector3 asked)
        {
            Vector3 line = wrist - _rightShoulder.position;
            if (line.sqrMagnitude < 1e-8f) return asked;
            line.Normalize();
            Vector3 wanted = Vector3.ProjectOnPlane(asked, line);
            if (wanted.sqrMagnitude < 1e-8f) return asked;
            Transform pelvis = _hips ? _hips : _body;
            Vector3 shown = _quiverBendSet ? Vector3.ProjectOnPlane(pelvis.rotation * _quiverBend, line) : Vector3.zero;
            if (shown.sqrMagnitude > 1e-8f && !float.IsInfinity(_poseDt))
            {
                float swivel = Vector3.SignedAngle(shown, wanted, line);
                wanted = Quaternion.AngleAxis(Mathf.Clamp(swivel, -_poseDt * SwivelRate, _poseDt * SwivelRate), line) * shown;
            }
            wanted.Normalize();
            _quiverBend = Quaternion.Inverse(pelvis.rotation) * wanted;
            _quiverBendSet = true;
            return wanted;
        }

        private static Quaternion IntoQuiver(Transform quiver) => Quaternion.LookRotation(-quiver.up, quiver.forward);

        private static void LimitShaftInCase(Transform quiver, Transform arrow, float contact)
        {
            Vector3 mouth = quiver.TransformPoint(QuiverMouth);
            float above = Mathf.Max(.018f, Vector3.Dot(arrow.position - mouth, quiver.up));
            float downward = Mathf.Max(.2f, Vector3.Dot(arrow.forward, -quiver.up));
            float exposed = Mathf.Clamp01(above / (downward * AmmunitionGeometry.NockedArrowLength));
            arrow.localScale = new Vector3(1f, 1f, Mathf.Lerp(1f, exposed, contact));
        }

        private Vector3 HandGrip()
        {
            Transform knuckle = _anatomy?.Middle[0];
            return knuckle ? Vector3.Lerp(_right.position, knuckle.position, .8f) : _right.position;
        }

        private void ShiftQuiverHand(Vector3 delta, float weight)
        {
            if (delta.sqrMagnitude < 1e-8f) return;
            Quaternion hand = _right.rotation;
            Quaternion forearm = _rightElbow.rotation;
            ReachArm(_rightShoulder, _rightElbow, _right, _right.position + delta,
                _rightElbow.position - _rightShoulder.position);
            // Keep the cuff on the forearm while the contact reach redirects that forearm.
            Quaternion follow = _rightElbow.rotation * Quaternion.Inverse(forearm) * hand;
            _right.rotation = Quaternion.Slerp(hand, follow, weight);
        }
    }
}
