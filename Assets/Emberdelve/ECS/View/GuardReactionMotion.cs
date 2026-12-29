using Emberdelve.Combat;
using UnityEngine;

namespace Emberdelve.Player
{
    // A held heavy block gives at the elbows while the guard still covers the torso.
    // On a broken guard the weapon falls clear of that line before the arms recover.
    internal static class GuardReactionMotion
    {
        internal static float LostGuard(float phase)
        {
            float fall = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .29f, phase));
            float recover = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.50f, .95f, phase));
            return fall * (1f - recover);
        }

        internal static BodyRangedMotion.Pose Ranged(BodyRangedMotion.Pose guard, BodyRangedMotion.Pose impact,
            bool crossbow, in CombatReactionState reaction)
        {
            bool holding = reaction.Kind == CombatReactionKind.BlockHeavy;
            if (crossbow && holding) return BodyRangedMotion.Pose.Lerp(guard, impact, .42f);

            // The held bow yields toward the elbow without folding the upper limb
            // out of the guard silhouette. On a loss that same limb turns downward.
            var fallen = guard;
            Vector3 pivot = crossbow ? guard.RightHand : guard.LeftHand;
            Quaternion fall = crossbow ? Quaternion.Euler(39f, -9f, -7f) :
                holding ? Quaternion.Euler(-3f, 4f, -4f) : Quaternion.Euler(8f, -15f, -40f);
            Vector3 shift = crossbow ? new Vector3(-.05f, -.23f, -.11f) :
                holding ? new Vector3(-.018f, -.038f, -.035f) : new Vector3(-.09f, -.35f, -.08f);
            Vector3 Moved(Vector3 point) => pivot + shift + fall * (point - pivot);
            fallen.Weapon = Moved(guard.Weapon);
            fallen.Ahead = fall * guard.Ahead;
            fallen.Up = fall * guard.Up;
            fallen.LeftHand = Moved(guard.LeftHand);
            fallen.RightHand = Moved(guard.RightHand);
            fallen.LeftElbow = Vector3.Lerp(guard.LeftElbow, Moved(guard.LeftElbow), .55f);
            fallen.RightElbow = Vector3.Lerp(guard.RightElbow, Moved(guard.RightElbow), .55f);
            fallen.LeftFingers = fall * guard.LeftFingers;
            fallen.LeftPalm = fall * guard.LeftPalm;
            fallen.RightFingers = fall * guard.RightFingers;
            fallen.RightPalm = fall * guard.RightPalm;
            if (guard.HasArrowPoints)
            {
                fallen.ArrowTip = Moved(guard.ArrowTip);
                fallen.ArrowTail = Moved(guard.ArrowTail);
            }
            float phase = reaction.Progress;
            float amount = holding
                ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .20f, phase)) *
                    (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.48f, .91f, phase)))
                : LostGuard(phase);
            var result = BodyRangedMotion.Pose.Lerp(guard, fallen, amount);
            result.Body = !crossbow && holding ? BodySwordMotion.Stance.Lerp(guard.Body, impact.Body, .32f) : impact.Body;
            return result;
        }
    }

    public sealed partial class RemoteWeaponPresentation
    {
        private Transform _rapierGuardWeapon;
        private Vector3 _rapierGuardHand, _rapierGuardElbow, _rapierGuardGrip;
        private Quaternion _rapierHandTurn, _rapierWeaponTurn;
        private Vector3 _rapierGuardScale;
        private bool _rapierHasGuard, _rapierHoldingHeavy;
        private Quaternion _guardChest, _guardUpper, _guardForearm, _guardWrist;
        private Vector3 _guardHinge;
        private float _guardFlex;

        private float _rapierRelease;
        private Transform _bowGuardWeapon;
        private Vector3 _bowGuardOffset;
        private Quaternion _bowGuardRotation;

        // A dropped bow is still carried by the solved hand. Store the live guard's
        // contact in wrist space; IK may not reach the originally requested point.
        private void CarryFallenBow(Transform weapon)
        {
            if (!_left || !_main.CanBowGuard) return;
            if (!_reaction.IsActive && _guard)
            {
                _bowGuardWeapon = weapon;
                Quaternion back = Quaternion.Inverse(_left.rotation);
                _bowGuardOffset = back * (weapon.position - _left.position);
                _bowGuardRotation = back * weapon.rotation;
            }
            else if (_bowGuardWeapon == weapon && _reaction.IsActive && _reaction.Kind == CombatReactionKind.GuardBroken)
                weapon.SetPositionAndRotation(_left.position + _left.rotation * _bowGuardOffset, _left.rotation * _bowGuardRotation);
        }

        // Record the actual equipped guard before contact. On older rigs the regular
        // melee solver supplies this pose, on the fitted rapier the weapon table does.
        private void PoseRapierReaction(Transform weapon)
        {
            if (_main.weaponId != "ember_rapier" || HoldsShield || !_right || !_rightElbow || !_rightShoulder) return;
            if (_rapierGuardWeapon != weapon)
            {
                _rapierGuardWeapon = weapon;
                _rapierHasGuard = _rapierHoldingHeavy = false;
                _rapierRelease = 0f;
            }
            Vector3 eye = _frame.Eye;
            Quaternion frame = _frame.Rotation;
            var kind = _reaction.Kind;
            bool lost = kind == CombatReactionKind.GuardBroken;
            bool reacting = _reaction.IsActive && (kind == CombatReactionKind.BlockHeavy || lost);
            if (_swing || _recoil || (_reaction.IsActive && !reacting))
            {
                _rapierHoldingHeavy = false;
                _rapierRelease = 0f;
                return;
            }
            if (!reacting && _rapierRelease <= 0f)
            {
                if (_guard) RememberGuard();
                return;
            }
            if (!_rapierHasGuard) RememberGuard();

            float phase = _reaction.Progress;
            float pulse = !reacting ? 0f : lost ? GuardReactionMotion.LostGuard(phase) :
                Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .20f, phase)) *
                (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.47f, .88f, phase)));
            const float releaseSeconds = .18f;
            float mix;
            if (reacting)
            {
                _rapierHoldingHeavy = !lost;
                mix = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .13f, phase));
                _rapierRelease = releaseSeconds;
            }
            else
            {
                // The reaction table ends low. Keep the braced arm until the table has
                // blended back into the held guard. A real release starts lowering immediately.
                if (!_rapierHoldingHeavy || !_guard || !_table.Blend.Active)
                    _rapierRelease = Mathf.Max(0f, _rapierRelease - _poseDt);
                mix = Mathf.SmoothStep(0f, 1f, _rapierRelease / releaseSeconds);
            }
            if (_rapierHoldingHeavy)
            {
                CarryRapierGuard(weapon, frame, pulse, mix);
                return;
            }
            Vector3 give = new Vector3(.16f, -.31f, -.09f);
            Quaternion turn = Quaternion.Slerp(Quaternion.identity,
                Quaternion.Euler(43f, 18f, -23f), pulse);
            Vector3 desiredHand = eye + frame * (_rapierGuardHand + give * pulse);
            Vector3 desiredElbow = eye + frame * (_rapierGuardElbow + give * (.45f * pulse));
            Quaternion wrist = Quaternion.Slerp(_right.rotation, frame * turn * _rapierHandTurn, mix);
            Quaternion sword = Quaternion.Slerp(weapon.rotation, frame * turn * _rapierWeaponTurn, mix);
            Vector3 nativeOffset = weapon.position - _right.position;
            Vector3 offset = Vector3.Lerp(nativeOffset, frame * (turn * _rapierGuardGrip), mix);
            Remember(_rightShoulder); Remember(_rightElbow); Remember(_right); Remember(weapon);
            ReachArm(_rightShoulder, _rightElbow, _right, Vector3.Lerp(_right.position, desiredHand, mix),
                Vector3.Lerp(_rightElbow.position, desiredElbow, mix) - _rightShoulder.position, 1f);
            _right.rotation = wrist;
            weapon.SetPositionAndRotation(_right.position + offset, sword);
            weapon.localScale = Vector3.Lerp(weapon.localScale, _rapierGuardScale, mix);

            void RememberGuard()
            {
                _rapierHasGuard = true;
                Quaternion back = Quaternion.Inverse(frame);
                _rapierGuardHand = back * (_right.position - eye);
                _rapierGuardElbow = back * (_rightElbow.position - eye);
                _rapierGuardGrip = back * (weapon.position - _right.position);
                _rapierHandTurn = back * _right.rotation;
                _rapierWeaponTurn = back * weapon.rotation;
                _rapierGuardScale = weapon.localScale;
                _guardChest = back * ChestNow;
                _guardUpper = back * _rightShoulder.rotation;
                _guardForearm = _rightElbow.localRotation;
                _guardWrist = _right.localRotation;
                Vector3 upper = _rightElbow.position - _rightShoulder.position;
                Vector3 fore = _right.position - _rightElbow.position;
                _guardFlex = Vector3.Angle(upper, fore);
                _guardHinge = _rightElbow.parent.InverseTransformDirection(Vector3.Cross(upper, fore).normalized);
            }
        }

        // The chest recoils under the raised guard. A fixed world-space wrist pulled
        // the arm straight twice. Carry part of the chest turn at the shoulder and
        // let the elbow open a little in its own plane, preserving the wrist and grip.
        private void CarryRapierGuard(Transform weapon, Quaternion frame, float pulse, float mix)
        {
            Remember(_rightShoulder); Remember(_rightElbow); Remember(_right); Remember(weapon);
            Quaternion handBack = Quaternion.Inverse(_right.rotation);
            Vector3 localGrip = handBack * (weapon.position - _right.position);
            Quaternion localTurn = handBack * weapon.rotation;
            Quaternion guardBack = Quaternion.Inverse(_rapierHandTurn);
            Quaternion chestTurn = ChestNow * Quaternion.Inverse(frame * _guardChest);
            Quaternion upper = Quaternion.Slerp(Quaternion.identity, chestTurn, .45f) * frame * _guardUpper;
            float opening = Mathf.Min(6f, Mathf.Max(0f, _guardFlex - 40f)) * pulse;
            Quaternion forearm = Quaternion.AngleAxis(-opening, _guardHinge) * _guardForearm;
            _rightShoulder.rotation = Quaternion.Slerp(_rightShoulder.rotation, upper, mix);
            _rightElbow.localRotation = Quaternion.Slerp(_rightElbow.localRotation, forearm, mix);
            _right.localRotation = Quaternion.Slerp(_right.localRotation, _guardWrist, mix);
            // The hilt stays fixed in the guarding fist throughout the impact.
            float contact = _guard && _reaction.IsActive ? 1f : mix;
            Vector3 grip = Vector3.Lerp(localGrip, guardBack * _rapierGuardGrip, contact);
            Quaternion turn = Quaternion.Slerp(localTurn, guardBack * _rapierWeaponTurn, contact);
            weapon.SetPositionAndRotation(_right.position + _right.rotation * grip, _right.rotation * turn);
            weapon.localScale = Vector3.Lerp(weapon.localScale, _rapierGuardScale, mix);
        }
    }
}
