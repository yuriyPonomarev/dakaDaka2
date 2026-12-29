using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// A body's crossbow reload held as the reference holds it (owner, 6 Dec 2026: "ПОЧЕМУ РУКИ НЕ НА ОРУЖИИ?": both hands were
    /// off the crossbow from 1.2 to 2.0 s).
    ///
    /// Source: AM_Crossbow_Stand_Reload and its weapon clip AM_WP_Crossbow_Stand_Reload (measured into
    /// D:/DarkAndDarker-study/Player/Crossbow/bones/AM_Crossbow_Stand_Reload.json and tp_ranged.md). Decoded facts: the
    /// goat's-foot lever is shown 0.334-3.160 s; the string is drawn 1.30-2.20 s from 27.7 to 9.5 cm ahead of the grip; the bolt
    /// is shown from 2.706 s and lies in its groove by 3.0 s. Measured from the clip: the left hand rides the weapon 11 cm ahead of
    /// its grip to 1.10 s, regrips 18 cm forward under the prod (1.10-1.23 s) and back (2.40-2.50 s); the right hand holds the
    /// lever's handle 31-33 cm from its claw while the claw rides the string, about 7 cm behind it.
    ///
    /// Our crossbow differs: it was laid out round a pistol grip under the prod (removed, owner, 7 Dec 2026), so its prod stands where the reference's grip is and the whole
    /// weapon sat 30 cm lower along its axis than the reference's while the reference stood it upright, the hands up at the
    /// reference's prod and lever and ours on nothing. Adaptation (ours): the crossbow slides 30 cm along its axis while it is
    /// lowered and tilted (0.43-1.10 s), so its string stands where the reference's does, and slides back while it is raised; the
    /// left hand moves with it, takes our prod at the reference's regrip and keeps it until the raise (the reference's second
    /// regrip, back to its grip, would put ours behind where our pistol grip was); the right hand keeps the reference's own path from the
    /// moment it leaves the stock, so it holds the lever (<see cref="CrossbowGoatsFoot"/>) and seats the bolt.
    /// </summary>
    public static partial class BodyRangedMotion
    {
        /// <summary>Reference seconds of the crossbow reload: the reload event and the clip's end.</summary>
        public const float CrossbowReloadEvent = 2.673f, CrossbowReloadEnd = 3.46f;
        /// <summary>How far (m) our crossbow slides ahead along its axis while its string is drawn.</summary>
        public const float CrossbowReloadSlide = .30f;
        /// <summary>The lever is shown from its placing on the stock to when the hand leaves it (reference 0.334 s and ~2.5 s).</summary>
        public const float GoatsFootShown = .40f, GoatsFootHidden = 2.50f;

        // The string drawn (share of the full draw) every 0.1 s from 1.2 s, measured from the reference's string_mid.
        private static readonly float[] ReloadPull = { 0f, .011f, .172f, .307f, .44f, .565f, .677f, .777f, .873f, .95f, .995f, 1f };

        private static float Ease(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - from) / (to - from)));

        /// <summary>How far along its slide the crossbow is at reference second t.</summary>
        public static float CrossbowReloadSlideAt(float t)
        {
            if (t < 2.45f) return Ease(.43f, 1.10f, t);
            // A slow drift back while the right hand fetches the bolt keeps the left arm from straightening; the rest with the raise.
            if (t < 3.15f) return 1f - .4f * Ease(2.45f, 3.15f, t);
            return .6f * (1f - Ease(3.15f, CrossbowReloadEnd, t));
        }

        // How much of the slide the right hand does not share: none on the stock (0 and the end), all from the lever on.
        private static float RightOffStock(float t) => t < 2.45f ? Ease(.05f, .43f, t) : CrossbowReloadSlideAt(t);

        /// <summary>The string drawn (0..1) at reference second t of the crossbow reload.</summary>
        public static float CrossbowReloadPull(float t)
        {
            if (t >= CrossbowReloadEvent) return 1f;
            float i = (t - 1.2f) / .1f;
            if (i <= 0f) return 0f;
            int k = Mathf.Min(ReloadPull.Length - 2, (int)i);
            return Mathf.Lerp(ReloadPull[k], ReloadPull[k + 1], Mathf.Clamp01(i - k));
        }

        /// <summary>The bolt at reference second t: below 0 not shown, 0..1 from above the groove into it (2.85-3.05 s).</summary>
        public static float CrossbowReloadBolt(float t) => t < 2.85f ? -1f : Ease(2.85f, 3.05f, t);

        private struct HandInWeapon { public Vector3 Hand, Fingers, Palm; }

        private static bool _holdsKnown;
        private static HandInWeapon _stockHold, _prodHold;

        private static HandInWeapon LeftIn(in Pose p)
        {
            Quaternion inv = Quaternion.Inverse(Quaternion.LookRotation(p.Ahead, p.Up));
            return new HandInWeapon { Hand = inv * (p.LeftHand - p.Weapon), Fingers = inv * p.LeftFingers, Palm = inv * p.LeftPalm };
        }

        private static HandInWeapon Blend(in HandInWeapon a, in HandInWeapon b, float t) => new HandInWeapon
        {
            Hand = Vector3.Lerp(a.Hand, b.Hand, t), Fingers = Vector3.Slerp(a.Fingers, b.Fingers, t).normalized, Palm = Vector3.Slerp(a.Palm, b.Palm, t).normalized,
        };

        /// <summary>
        /// The reload's key pose at reference second t with our crossbow's slide and the hands that go with it (see the class notes).
        /// </summary>
        public static Pose CrossbowReloadHeld(in Pose pose, float t)
        {
            if (!_holdsKnown)
            {
                // The left hand on the stock before the regrip (1.0 s) and under the prod while the string is drawn (1.8 s).
                _stockHold = LeftIn(AtPhase(CrossbowReload, 1.0f / CrossbowReloadEvent));
                _prodHold = LeftIn(AtPhase(CrossbowReload, 1.8f / CrossbowReloadEvent));
                _prodHold.Hand.z -= CrossbowReloadSlide;
                _holdsKnown = true;
            }
            Pose held = pose;
            float slide = CrossbowReloadSlide * CrossbowReloadSlideAt(t);
            held.Weapon = pose.Weapon + pose.Ahead * slide;
            Quaternion frame = Quaternion.LookRotation(pose.Ahead, pose.Up);
            HandInWeapon left = LeftIn(pose);
            if (t >= 1.0f && t < 1.10f) left = Blend(left, _stockHold, Ease(1.0f, 1.10f, t));
            else if (t >= 1.10f && t < 3.15f) left = Blend(_stockHold, _prodHold, Ease(1.10f, 1.23f, t));
            else if (t >= 3.15f) left = Blend(_prodHold, left, Ease(3.15f, CrossbowReloadEnd, t));
            held.LeftHand = held.Weapon + frame * left.Hand;
            held.LeftElbow = pose.LeftElbow + (held.LeftHand - pose.LeftHand);
            held.LeftFingers = (frame * left.Fingers).normalized;
            held.LeftPalm = (frame * left.Palm).normalized;
            Vector3 right = pose.Ahead * (slide - CrossbowReloadSlide * RightOffStock(t));
            held.RightHand = pose.RightHand + right;
            held.RightElbow = pose.RightElbow + right;
            return held;
        }
    }
}
