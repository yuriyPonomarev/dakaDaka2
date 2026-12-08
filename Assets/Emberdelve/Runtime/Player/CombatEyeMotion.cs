using UnityEngine;
using Emberdelve.Combat;
using Emberdelve.Data;

namespace Emberdelve.Player
{
    /// <summary>
    /// The local player's eye carried by the body in combat, presentation only. The picture is rendered from the aim origin plus
    /// this offset (<see cref="CombatEyeView"/>; aim frame: x right, y up, z forward) and the first-person arms are moved with it,
    /// so every pose keeps its place in the picture. The aim, the swing's damage segment and the guard volumes stay at the aim
    /// origin. The eye never turns.
    ///
    /// Sizes and timing follow the reference's first-person montages, where the camera hangs from the animated upper body and only
    /// translates (Tasks/DARKER_PLAYER_ANIMATION_REFERENCE_20261205.md, section 1): the eye leans 9-18 cm into one-handed strikes and
    /// up to 24 cm into two-handed ones, drops 8-17 cm into a guard, is pushed back 5-16 cm by a held hit and lurches about 15 cm
    /// forward and down when its own attack is parried. The curves are ours: a lean that arrives with the strike and is kept through
    /// a combo, a drop that follows the raised guard, and the reaction's own push envelope.
    /// </summary>
    public static class CombatEyeMotion
    {
        /// <summary>Forward lean at the end of a strike (m): one-handed cut and thrust, two-handed cut and thrust.</summary>
        public const float CutLean = 0.09f, ThrustLean = 0.16f, TwoHandedCutLean = 0.18f, TwoHandedThrustLean = 0.12f;
        /// <summary>How far the eye sinks through a one-handed and a two-handed swing (m).</summary>
        public const float OneHandedDip = 0.04f, TwoHandedDip = 0.10f;
        /// <summary>The lean starts this long before the strike (s).</summary>
        public const float LeanLead = 0.12f;
        /// <summary>The eye with a raised guard: blade in one hand, behind a shield, blade in both hands.</summary>
        public static readonly Vector3 GuardOneHanded = new Vector3(0f, -0.08f, -0.05f);
        public static readonly Vector3 GuardShield = new Vector3(0f, -0.09f, -0.06f);
        public static readonly Vector3 GuardTwoHanded = new Vector3(0f, -0.13f, 0f);
        /// <summary>Peak push of a held hit (light, mid, heavy) and of a parried attack. A broken guard is our own (no reference clip).</summary>
        public static readonly Vector3 BlockWeak = new Vector3(0f, -0.01f, -0.04f), BlockMid = new Vector3(0f, -0.02f, -0.08f), BlockHeavy = new Vector3(0f, -0.03f, -0.10f);
        public static readonly Vector3 Deflected = new Vector3(0f, -0.12f, 0.12f), GuardBroken = new Vector3(0f, -0.06f, -0.03f);
        /// <summary>The eye never leaves the aim origin by more than this (m).</summary>
        public const float MaxOffset = 0.30f;
        /// <summary>Rates (1/s) at which the eye follows: into a lean or a push, and back.</summary>
        public const float RiseRate = 12f, FallRate = 2.5f;

        /// <summary>The eye's lean <paramref name="time"/> seconds into a swing.</summary>
        public static Vector3 Swing(SwingPatternData pattern, in SwingTiming timing, float time, bool twoHanded)
        {
            if (pattern == null || float.IsNaN(time)) return Vector3.zero;
            bool thrust = IsThrust(pattern, timing);
            float lean = twoHanded ? (thrust ? TwoHandedThrustLean : TwoHandedCutLean) : (thrust ? ThrustLean : CutLean);
            float dip = twoHanded ? TwoHandedDip : OneHandedDip;
            float into = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - (timing.Windup - LeanLead)) / (timing.Active + LeanLead)));
            float sink = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / Mathf.Max(1e-3f, timing.Windup + timing.Active)));
            return new Vector3(0f, -dip * sink, lean * into);
        }

        /// <summary>The eye's push by a combat reaction at its current progress (the hands' own envelope).</summary>
        public static Vector3 Reaction(in CombatReactionState state)
        {
            if (!state.IsActive) return Vector3.zero;
            float w = CombatReactionRules.Envelope(state.Progress, CombatReactionPose.Attack, CombatReactionPose.Release);
            switch (state.Kind)
            {
                case CombatReactionKind.BlockWeak: return BlockWeak * w;
                case CombatReactionKind.BlockMid: return BlockMid * w;
                case CombatReactionKind.BlockHeavy: return BlockHeavy * w;
                case CombatReactionKind.Deflected: return Deflected * w;
                case CombatReactionKind.GuardBroken: return GuardBroken * w;
                default: return Vector3.zero;
            }
        }

        /// <summary>The eye with the guard raised by <paramref name="guard"/> (0..1).</summary>
        public static Vector3 Guard(float guard, bool shield, bool twoHanded)
        {
            float g = float.IsNaN(guard) ? 0f : Mathf.Clamp01(guard);
            return (shield ? GuardShield : twoHanded ? GuardTwoHanded : GuardOneHanded) * Mathf.SmoothStep(0f, 1f, g);
        }

        /// <summary>A swing whose blade does not sweep across the view (<see cref="SwingMotion.MinSweep"/>).</summary>
        public static bool IsThrust(SwingPatternData pattern, in SwingTiming timing)
        {
            Vector3 from = pattern.Evaluate(timing.Windup, timing).LocalRotation * Vector3.forward;
            Vector3 to = pattern.Evaluate(timing.ActiveEnd, timing).LocalRotation * Vector3.forward;
            return new Vector2(to.x - from.x, to.y - from.y).magnitude < SwingMotion.MinSweep;
        }

        /// <summary>Follows the target eye offset: quickly into a lean or a push, slowly back.</summary>
        public struct Follower
        {
            public Vector3 Value;

            public Vector3 Step(Vector3 target, float dt)
            {
                if (!(dt > 0f)) return Value;
                target = Vector3.ClampMagnitude(target, MaxOffset);
                float rate = target.sqrMagnitude > Value.sqrMagnitude ? RiseRate : FallRate;
                Value = Vector3.Lerp(Value, target, 1f - Mathf.Exp(-rate * dt));
                return Value;
            }
        }
    }
}
