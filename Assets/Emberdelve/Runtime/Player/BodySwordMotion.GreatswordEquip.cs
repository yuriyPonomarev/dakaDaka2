using Emberdelve.Combat;
using UnityEngine;

namespace Emberdelve.Player
{
    public static partial class BodySwordMotion
    {
        // Original paths for this body's shoulders and helmet. On the high arc the
        // right hand alone carries the prop. The free arm joins it below eye level.
        internal const float GreatTake = 8f / 30f, GreatStow = 22f / 30f;
        internal const float GreatEquipEnd = 1.33f, GreatUnequipEnd = 1.10f;

        private static Key AcrossShoulder(float seconds, (int, int, int) hand, (int, int) axis,
            (int, int, int) turn, (int, int, int) elbow, (int, int, int) fingers, int rise) =>
            Great(seconds, hand, axis, turn, (0, 90, -2), elbow, (-5, -20, 16), fingers, (rise, -17, 9, -15));

        private static readonly Key[] GreatEquip =
        {
            AcrossShoulder(0, (25, 167, 14), (218, -21), (28, 8, 16), (20, -3, 10), (-5, 6, 3), 15),
            AcrossShoulder(.15f, (21, 179, -3), (211, -49), (37, 10, 23), (20, 8, 9), (-5, 6, -1), 23),
            AcrossShoulder(GreatTake, (19, 183, -12), (202, -58), (35, 11, 23), (17, 13, 9), (-5, 6, -4), 28),
            AcrossShoulder(.40f, (23, 186, 8), (190, -27), (29, 11, 21), (18, 9, 12), (-4, 8, -2), 25),
            AcrossShoulder(.53f, (20, 176, 27), (168, 13), (21, 8, 18), (17, 1, 16), (-3, 9, 3), 20),
            Great(.61f, (14, 161, 35), (156, 31), (19, 7, 17), (0, 90, -2), (12, -9, 19), (7, -10, 21), (-3, 8, 6), (14, -17, 16, -15)),
            Great(.80f, (8, 138, 40), (131, 61), (14, 8, 14), (0, 90, -2), (8, -20, 17), (3, -21, 19), (-3, 5, 9), (8, -17, 12, -15)),
            Great(1.02f, (9, 141, 39), (135, 68), (8, 5, 8), (0, 90, -2), (8, -19, 18), (2, -20, 20), (-2, 4, 9), (9, -17, 13, -15)),
            new Key { Phase = GreatEquipEnd }
        };

        private static readonly Key[] GreatUnequip =
        {
            new Key { Phase = 0 },
            Great(.14f, (6, 131, 35), (122, 63), (8, 4, 8), (0, 90, -2), (8, -22, 16), (2, -23, 17), (-3, 5, 9), (8, -17, 12, -15)),
            Great(.27f, (5, 142, 39), (133, 60), (16, 7, 15), (0, 90, -2), (9, -17, 18), (5, -19, 19), (-3, 5, 9), (9, -17, 13, -15)),
            Great(.38f, (12, 166, 33), (162, 36), (24, 7, 19), (0, 90, -2), (14, -7, 17), (9, -10, 20), (-3, 9, 6), (15, -17, 17, -15)),
            AcrossShoulder(.52f, (21, 188, 16), (183, -8), (32, 8, 22), (17, 7, 11), (-3, 9, -1), 23),
            AcrossShoulder(.65f, (20, 186, -8), (193, -51), (39, 10, 25), (16, 16, 9), (-4, 7, -4), 28),
            AcrossShoulder(GreatStow, (18, 181, -14), (194, -64), (42, 12, 26), (16, 17, 9), (-4, 7, -5), 28),
            AcrossShoulder(.85f, (20, 178, -10), (200, -58), (41, 13, 25), (18, 12, 9), (-4, 7, -4), 25),
            AcrossShoulder(GreatUnequipEnd, (22, 167, 20), (183, -12), (23, 9, 16), (19, 2, 12), (-3, 9, -1), 15)
        };

        internal static Pose GreatTransfer(bool taking, float seconds, Pose ready)
        {
            Key[] arc = taking ? GreatEquip : GreatUnequip;
            arc[taking ? arc.Length - 1 : 0].Pose = ready;
            for (int i = 0; i < arc.Length; i++) Times[i] = arc[i].Phase;
            Pose pose = Sample(arc, Times, seconds);
            pose.LeftHand = pose.Grip - pose.Blade * RemoteWeaponPresentation.SecondHandBelow;
            return pose;
        }

        // Quiet carry on a walk. RunF changes the carriage, with no second
        // oscillator on top of the animated stride. The legs own the beat.
        internal static void GreatCarry(ref Pose pose, float running, float crouch, float stride)
        {
            if (running <= 0f && crouch <= 0f) return;
            Vector3 offset = new Vector3(.016f, -.012f, -.017f) * running + Vector3.up * (.045f * crouch);
            pose.Grip += offset;
            pose.Blade = Vector3.Slerp(pose.Blade, Direction(141f, 76f), running);
            pose.LeftHand = pose.Grip - pose.Blade * RemoteWeaponPresentation.SecondHandBelow;
            pose.Elbow += offset * .5f;
            pose.LeftElbow += offset * .5f;
            pose.ChestYaw += running * (9f + 6f * stride);
            pose.ChestPitch -= running * 7f;
            pose.Body.ChestTurn = Quaternion.Euler(-pose.ChestPitch, pose.ChestYaw, 0f);
        }
    }

    public sealed partial class RemoteWeaponPresentation
    {
        private enum GreatChange { None, Taking, Stowing }
        private GreatChange _greatChange;
        private float _greatTime, _greatRun;
        private bool _canChangeGreat, _greatStarted;
        private BodySwordMotion.Set _greatOutgoing;
        private BodyRangedMotion.Pose _greatNeighbour;

        private void BeginGreatChange(string next)
        {
            bool taking = next == "two_handed_sword";
            bool stowing = _mainId == "two_handed_sword";
            bool wasChanging = _greatChange != GreatChange.None;
            _greatChange = GreatChange.None;
            if (!taking && !stowing) return;
            bool available = _canChangeGreat && !wasChanging && _main != null && _utilityObject == null &&
                _anatomy != null && _anatomy.HasHand(0) && _anatomy.HasHand(1);
            if (stowing && available && _mainObject && _table.Tables != null)
            {
                _greatChange = GreatChange.Stowing;
                _greatOutgoing = _table.Tables;
                // The next weapon is selected immediately. Only its prop waits for
                // the outgoing one. Keep tracking loaded -> fired during the change.
                // The torso and wrists already blend to the next pose before the
                // prop appears. Ramping its weight from zero again on that frame
                // drops the arms and feet back toward the underlying animation.
                _rangedTable = new BodyRangedMotion.Tracker { Hold = 1f };
            }
            else
            {
                if (_mainId != null) ReleaseGreatsword();
                if (taking && available) _greatChange = GreatChange.Taking;
            }
            _greatNeighbour = taking && BodyRangedMotion.Covers(_main) ? _rangedTable.LastPose : default;
            _greatTime = 0f;
            _greatStarted = false;
        }

        private void FinishGreatChange()
        {
            if (_greatChange == GreatChange.Stowing)
            {
                ReleaseGreatsword();
                Replace(ref _mainObject, ref _mainRenderers, _main, true);
            }
            if (_greatChange != GreatChange.None)
            {
                Visibility(_mainRenderers, true);
                Visibility(_offRenderers, true);
            }
            _greatChange = GreatChange.None;
        }

        private void AdvanceGreatChange()
        {
            _canChangeGreat = _main != null && _utilityObject == null;
            if (_greatChange == GreatChange.None) return;
            bool taking = _greatChange == GreatChange.Taking;
            if (_greatStarted) _greatTime += Mathf.Max(0f, _poseDt);
            _greatStarted = true;
            var ranged = _rig != null && _main != null && _main.IsRanged ? _rig.GetComponent<RangedCombat>() : null;
            // Only an action the body shows ends the change, so every observer sees the same: a press read from the local
            // input stopped it for the owner alone, also when the press began nothing (15 Dec 2026).
            bool interrupted = _guard || _swing || _recoil || _drawing || _reaction.IsActive || _utilityObject != null ||
                (_reloadSet ? _reloadShown : ranged != null && ranged.IsReloading);
            if (!taking && BodyRangedMotion.Covers(_main) && !interrupted)
            {
                if (_rangedTable.WasLoaded && !_crossbowLoaded) interrupted = true;
                else _greatNeighbour = BodyRangedMotion.Step(_rangedTable, _main, false, 0f, false, 0f, _crossbowLoaded,
                    false, default, _poseDt);
            }
            if (interrupted || !_mainObject || float.IsInfinity(_poseDt) ||
                _greatTime + 1e-5f >= (taking ? BodySwordMotion.GreatEquipEnd : BodySwordMotion.GreatUnequipEnd))
            {
                FinishGreatChange();
                return;
            }
            Visibility(_mainRenderers, taking ? _greatTime + 1e-5f >= BodySwordMotion.GreatTake : _greatTime + 1e-5f < BodySwordMotion.GreatStow);
            Visibility(_offRenderers, false);
        }

        private float NeighbourWeight => _greatChange == GreatChange.Taking
            ? Ease(BodySwordMotion.GreatTake, 0f, _greatTime)
            : Ease(BodySwordMotion.GreatStow, BodySwordMotion.GreatUnequipEnd, _greatTime);

        private void GreatReady(ref BodySwordMotion.Pose pose)
        {
            bool running = !_standing && _walkWeight <= .001f && !_jumpPose && _crouchAmount <= 0f;
            _greatRun = Mathf.MoveTowards(_greatRun, running ? 1f : 0f, _poseDt * 5f);
            BodySwordMotion.GreatCarry(ref pose, Mathf.SmoothStep(0f, 1f, _greatRun), Mathf.SmoothStep(0f, 1f, _crouchAmount), _stepReach);
            if (_greatChange != GreatChange.None)
            {
                bool taking = _greatChange == GreatChange.Taking;
                pose = BodySwordMotion.GreatTransfer(taking, _greatTime, pose);
                if (_greatNeighbour.Body.Valid)
                {
                    pose.Body = BodySwordMotion.Stance.Lerp(pose.Body, _greatNeighbour.Body, NeighbourWeight);
                    pose.RightShoulder = Vector2.Lerp(pose.RightShoulder, _greatNeighbour.RightShoulder, NeighbourWeight);
                    pose.LeftShoulder = Vector2.Lerp(pose.LeftShoulder, _greatNeighbour.LeftShoulder, NeighbourWeight);
                }
                _table.Hold = 1f;
                _table.State = taking ? "stand_equip" : "stand_unequip";
            }
            _table.Shown = pose;
        }

        private bool GreatFreeHand(Transform sword, Vector3 grip, Vector3 axis, in BodySwordMotion.Pose pose)
        {
            if (_greatChange == GreatChange.None) return false;
            float together = _greatChange == GreatChange.Taking ? Ease(.39f, .60f, _greatTime) : Ease(.58f, .33f, _greatTime);
            if (together >= 1f) return false;
            Quaternion aim = _frame.Rotation;
            Vector3 eye = _frame.Eye;
            Vector3 fingers = Vector3.ProjectOnPlane(aim * pose.RightFingers, axis).normalized;
            Quaternion turn = Quaternion.LookRotation(axis, Vector3.Cross(axis, fingers)) * Quaternion.Euler(90f, 0f, 0f);
            Vector3 pole = _rightShoulder.position + aim * (pose.Elbow - pose.RightShoulderJoint);
            grip += OffHead(grip, turn, _modelLength);
            HandFit right = FitHiltArm(0, grip, axis, pole, fingers, _hiltRight);
            grip += right.Residual;
            _hiltRight = right.State;
            PlaceHiltHand(0, right, ref _hiltRight);
            sword.SetPositionAndRotation(grip, turn);
            // The left palm opens out beside the ribs as the right passes over the shoulder.
            Vector3 loose = eye + aim * new Vector3(-.21f, -.41f, .30f);
            Vector3 elbow = eye + aim * new Vector3(-.34f, -.54f, .10f);
            KeyArm(1, loose, elbow, aim * Vector3.forward, aim * Vector3.right, 1f);
            if (together > 0f)
            {
                Vector3 support = grip - axis * SecondHandBelow;
                Vector3 hint = _leftShoulder.position + aim * (pose.LeftElbow -
                    BodySwordMotion.GreatShoulder(pose.Body.Pelvis, pose.Body.ChestTurn, -1));
                HandFit left = FitHiltArm(1, support, axis, hint, fingers, _hiltLeft);
                _hiltLeft = left.State;
                PlaceHiltHand(1, left, ref _hiltLeft);
                KeyArm(1, loose, elbow, aim * Vector3.forward, aim * Vector3.right, 1f - together);
            }
            if (NeighbourWeight > 0f && _greatNeighbour.Body.Valid)
            {
                var other = _greatNeighbour;
                KeyArm(0, eye + aim * other.RightHand, eye + aim * other.RightElbow, aim * other.RightFingers, aim * other.RightPalm, NeighbourWeight);
                KeyArm(1, eye + aim * other.LeftHand, eye + aim * other.LeftElbow, aim * other.LeftFingers, aim * other.LeftPalm, NeighbourWeight);
            }
            return true;
        }
    }
}
