using UnityEngine;
using Emberdelve.Combat;

namespace Emberdelve.Player
{
    /// <summary>
    /// First-person presentation of a combat reaction (<see cref="CombatReactionState"/>): how far the weapon hand (or the shield) is
    /// knocked out of its pose, in the aim frame (x right, y up, z forward), at a point of the reaction. The reference plays these as
    /// upper-body montages whose bone tracks are not decodable, so the shapes are ours:
    /// - a held hit pushes the guard back toward the face and tips the blade back, harder for a mid / heavy hit;
    /// - a parried attacker's weapon bounces back and up, blade thrown back over the shoulder;
    /// - a broken guard is knocked down and out to the weapon side (a shield down and out to the left).
    /// The push rises fast, holds, and eases back over the end of the lockout, so the hands are back in their pose when the player
    /// can act again. Only the shown hands move: the authority's guard volume is the weapon rig's and is unchanged.
    /// </summary>
    public static class CombatReactionPose
    {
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

        public static Offset Sample(in CombatReactionState state, bool shieldHeld)
        {
            Offset o = Offset.None;
            if (!state.IsActive) return o;

            float w = CombatReactionRules.Envelope(state.Progress, Attack, Release);
            if (w <= 0f) return o;
            o.Weight = w;

            switch (state.Kind)
            {
                case CombatReactionKind.BlockWeak:
                case CombatReactionKind.BlockMid:
                case CombatReactionKind.BlockHeavy:
                {
                    float level = state.Kind == CombatReactionKind.BlockHeavy ? 1f : state.Kind == CombatReactionKind.BlockMid ? 0.65f : 0.35f;
                    Vector3 push = new Vector3(0f, 0.012f, -0.11f) * level;
                    if (shieldHeld) o.Left = new Vector3(-0.015f, 0.02f, -0.12f) * level * w;
                    else
                    {
                        o.Right = push * w;
                        o.RightTurn = Quaternion.Euler(-16f * level * w, 0f, 6f * level * w);
                    }
                    break;
                }
                case CombatReactionKind.Deflected:
                    o.Right = new Vector3(0.07f, 0.09f, -0.15f) * w;
                    o.RightTurn = Quaternion.Euler(-38f * w, 12f * w, -22f * w);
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
