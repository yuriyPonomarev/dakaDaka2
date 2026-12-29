using UnityEngine;
using Emberdelve.Combat;

namespace Emberdelve.Player
{
    /// <summary>
    /// First-person presentation of a combat reaction (<see cref="CombatReactionState"/>): how far the weapon hand (or the shield) is
    /// knocked out of its pose, in the aim frame (x right, y up, z forward), at a point of the reaction. The directions follow the
    /// reference's first-person block and parry montages, measured from the guard grip (Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md,
    /// section 5); the sizes and the envelope are ours:
    /// - a held hit pushes the guard down as well as back: a light one barely, a mid one well down and in with the point tipped
    ///   down, a heavy one throws it down past the hip, out of the picture, with the point flung up;
    /// - a parried attacker's weapon drops below the picture (the eye lurches forward and down with it, CombatEyeMotion);
    /// - a broken guard is knocked down and out to the weapon side (a shield down and out to the left): our own, no reference clip.
    /// A shield's held hit keeps its own push (straight back against the strap).
    /// The push rises fast, holds, and eases back over the end of the lockout, so the hands are back in their pose when the player
    /// can act again. Only the shown hands move: the authority's guard volume is the weapon rig's and is unchanged.
    /// </summary>
    public static class CombatReactionPose
    {
        /// <summary>
        /// Presentation weight of a reaction at <paramref name="progress"/> (0..1): a fast rise over the first
        /// <paramref name="attack"/> of the reaction, held, then an eased return over its last <paramref name="release"/>.
        /// 0 outside the reaction. Used for the knock-back of the hands; the lockout itself is the authority's.
        /// </summary>
        public static float Envelope(float progress, float attack, float release)
        {
            if (float.IsNaN(progress) || progress <= 0f || progress >= 1f) return 0f;
            float a = Mathf.Clamp(attack, 0.01f, 0.5f);
            float r = Mathf.Clamp(release, 0.01f, 1f - a);
            if (progress < a) return Mathf.SmoothStep(0f, 1f, progress / a);
            float releaseStart = 1f - r;
            if (progress <= releaseStart) return 1f;
            return 1f - Mathf.SmoothStep(0f, 1f, (progress - releaseStart) / r);
        }

        public struct Offset
        {
            public Vector3 Right;
            public Quaternion RightTurn;
            public Vector3 Left;
            public float Weight;
            public static Offset None => new Offset { RightTurn = Quaternion.identity };
        }

        /// <summary>Share of the reaction the push takes to build, and the share at its end over which it eases back.</summary>
        public const float Attack = 0.12f, Release = 0.55f;

        /// <summary>Peak push of the weapon hand by a held hit (light, mid, heavy) and by a parried attack (aim frame, m).</summary>
        public static readonly Vector3 BlockWeakPush = new Vector3(-0.01f, -0.02f, -0.03f), BlockMidPush = new Vector3(-0.03f, -0.16f, -0.11f),
            BlockHeavyPush = new Vector3(-0.03f, -0.45f, -0.40f), DeflectedDrop = new Vector3(-0.04f, -0.36f, -0.06f);

        /// <summary>The same offset at <paramref name="keep"/> of its strength (0 = none, 1 = unchanged).</summary>
        public static Offset Scale(in Offset offset, float keep)
        {
            float k = float.IsNaN(keep) ? 0f : Mathf.Clamp01(keep);
            if (k <= 0f) return Offset.None;
            return new Offset
            {
                Right = offset.Right * k,
                Left = offset.Left * k,
                RightTurn = Quaternion.Slerp(Quaternion.identity, offset.RightTurn, k),
                Weight = offset.Weight * k,
            };
        }

        /// <param name="rangedGuard">A bow or crossbow held up as a guard: it keeps the plain push back against the hands.</param>
        public static Offset Sample(in CombatReactionState state, bool shieldHeld, bool rangedGuard = false)
        {
            Offset o = Offset.None;
            if (!state.IsActive) return o;

            float w = Envelope(state.Progress, Attack, Release);
            if (w <= 0f) return o;
            o.Weight = w;

            switch (state.Kind)
            {
                case CombatReactionKind.BlockWeak:
                case CombatReactionKind.BlockMid:
                case CombatReactionKind.BlockHeavy:
                {
                    float level = state.Kind == CombatReactionKind.BlockHeavy ? 1f : state.Kind == CombatReactionKind.BlockMid ? 0.65f : 0.35f;
                    if (shieldHeld) o.Left = new Vector3(-0.015f, 0.02f, -0.12f) * level * w;
                    else if (rangedGuard)
                    {
                        o.Right = new Vector3(0f, 0.012f, -0.11f) * level * w;
                        o.RightTurn = Quaternion.Euler(-16f * level * w, 0f, 6f * level * w);
                    }
                    else
                    {
                        bool heavy = state.Kind == CombatReactionKind.BlockHeavy, mid = state.Kind == CombatReactionKind.BlockMid;
                        o.Right = (heavy ? BlockHeavyPush : mid ? BlockMidPush : BlockWeakPush) * w;
                        o.RightTurn = heavy ? Quaternion.Euler(-25f * w, 0f, 8f * w) : Quaternion.Euler((mid ? 12f : 4f) * w, 0f, 0f);
                    }
                    break;
                }
                case CombatReactionKind.Deflected:
                    o.Right = DeflectedDrop * w;
                    o.RightTurn = Quaternion.Euler(10f * w, -8f * w, 0f);
                    break;
                case CombatReactionKind.GuardBroken:
                    if (shieldHeld) o.Left = new Vector3(-0.09f, -0.17f, -0.05f) * w;
                    o.Right = new Vector3(0.10f, -0.15f, -0.06f) * w;
                    o.RightTurn = Quaternion.Euler(28f * w, 0f, -34f * w);
                    break;
            }

            return o;
        }
    }
}
