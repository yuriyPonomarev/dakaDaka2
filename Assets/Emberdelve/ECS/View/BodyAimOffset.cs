using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// How far a body leans its pelvis and spine towards where it looks: the reference's aim offset (owner, 7 Dec 2026, option
    /// b: the trunk leans as far as the reference's; Docs/Art/REFERENCE_ANIMATION_RULES.md, "Наклон за взглядом (референс)").
    ///
    /// Decoded from the reference player's AO_Stand_Common and AO_Crouch_Common: one axis, the view pitch from -90 to +90, samples
    /// at 0, +-45 and +-90 joined linearly (the +-45 samples are exactly half of the +-90 ones). Each sample turns the pelvis
    /// and the three spine bones about the body's side axis in mesh space; the turns add up along the chain, so the upper chest,
    /// and the arms hanging from it, turn by the whole view pitch (90.0 up, 88.7 down standing). The neck and head are not
    /// turned by this layer: they ride on the chest. Only the numbers are kept here; no curve or clip of the reference.
    ///
    /// <see cref="Turn"/> gives a bone's turn in degrees about the body's right axis, signed as Unity turns about +x: positive
    /// bends forward (looking down), negative leans back (looking up). Apply it parent first, each bone about the same world
    /// axis, so a child carries its parent's turn and adds its own.
    /// </summary>
    public static class BodyAimOffset
    {
        /// <summary>The bones of the layer, parent first.</summary>
        public const int Pelvis = 0, LowerSpine = 1, MidSpine = 2, UpperSpine = 3, Count = 4;

        /// <summary>The reference's pitch range (degrees); a view beyond it holds the end sample.</summary>
        public const float MaxPitch = 90f;

        // Degrees at a 90 degree look, per bone (pelvis, spine_01, spine_02, spine_03), from AS_Stand_AimOffset_CU / _CD and
        // AS_Crouch_AimOffset_CU / _CD (decoded 7 Dec 2026, D:/DarkAndDarker-study/AnimInventory/aim_offsets.md).
        private static readonly float[] StandUp = { 33.0f, 20.8f, 14.1f, 22.0f };
        private static readonly float[] StandDown = { 13.5f, 25.6f, 41.2f, 8.4f };
        private static readonly float[] CrouchUp = { 34.8f, 18.3f, 16.7f, 19.7f };
        private static readonly float[] CrouchDown = { 16.3f, 31.3f, 27.1f, 15.6f };

        /// <summary>
        /// One bone's turn (degrees about the body's right axis, + forward) for a view pitch in degrees (+ up), standing or
        /// crouched. Linear in the pitch, as the reference's samples are.
        /// </summary>
        public static float Turn(int bone, float pitchUp, bool crouched)
        {
            if (bone < 0 || bone >= Count || float.IsNaN(pitchUp)) return 0f;
            float pitch = Mathf.Clamp(pitchUp, -MaxPitch, MaxPitch);
            float[] at90 = pitch >= 0f ? (crouched ? CrouchUp : StandUp) : (crouched ? CrouchDown : StandDown);
            // Looking up leans back (a negative turn about +x); looking down bends forward.
            return -at90[bone] * pitch / MaxPitch;
        }

        /// <summary>The whole chain's turn (degrees, + forward): what the upper chest turns by.</summary>
        public static float Total(float pitchUp, bool crouched)
        {
            float sum = 0f;
            for (int bone = 0; bone < Count; bone++) sum += Turn(bone, pitchUp, crouched);
            return sum;
        }

        /// <summary>The view pitch (degrees, + up) of a look rotation; 0 for an unset rotation.</summary>
        public static float PitchOf(Quaternion look)
        {
            Vector3 ahead = look * Vector3.forward;
            if (ahead.sqrMagnitude < .25f) return 0f;
            return Mathf.Asin(Mathf.Clamp(ahead.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        }
    }
}
