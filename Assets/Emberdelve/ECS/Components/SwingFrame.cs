using UnityEngine;
using Emberdelve.Data;

namespace Emberdelve.Combat
{
    /// <summary>Read-only segment samples for showing a committed attack, without its resolver or assets.</summary>
    public interface IBladeSamples
    {
        bool IsValid { get; }
        bool Paired { get; }
        float AimPitch { get; }
        int SampleCount { get; }
        float SweepRadius { get; }
        float RemainingTravel(int sample, float done, float room, int variant);
        void SegmentAt(in SwingFrame frame, int sample, out Vector3 start, out Vector3 end, bool left = false);
    }

    /// <summary>The attacker's aim frame: eye position plus the yaw/pitch rotation of its view (no roll).</summary>
    public readonly struct SwingFrame
    {
        public readonly Vector3 Eye;
        public readonly Quaternion Rotation;

        public SwingFrame(Vector3 eye, float yawDegrees, float pitchDegrees)
        {
            Eye = eye;
            Rotation = Quaternion.Euler(pitchDegrees, yawDegrees, 0f);
        }

        public SwingFrame(Vector3 eye, Quaternion rotation)
        {
            Eye = eye;
            Rotation = rotation;
        }

        public void BladeSegment(in SwingPose pose, float bladeLength,
            out Vector3 baseWorld, out Vector3 tipWorld)
        {
            baseWorld = Eye + Rotation * pose.Base;
            Vector3 direction = Rotation * pose.LocalDirection;
            tipWorld = baseWorld + direction * bladeLength;
        }
    }
}

namespace Emberdelve.Data
{
    /// <summary>A sampled weapon pose in the aim frame. Roll is cosmetic only (the damage segment ignores it).</summary>
    public readonly struct SwingPose
    {
        public readonly Vector3 Base;
        public readonly float Yaw;
        public readonly float Pitch;
        public readonly float Roll;

        public SwingPose(Vector3 basePos, float yaw, float pitch, float roll)
        {
            Base = basePos;
            Yaw = yaw;
            Pitch = pitch;
            Roll = roll;
        }

        /// <summary>Unit blade direction in the aim frame.</summary>
        public Vector3 LocalDirection => Quaternion.Euler(Pitch, Yaw, 0f) * Vector3.forward;

        public Quaternion LocalRotation => Quaternion.Euler(Pitch, Yaw, Roll);

        public static SwingPose Lerp(in SwingPose a, in SwingPose b, float k) =>
            new SwingPose(Vector3.Lerp(a.Base, b.Base, k), Mathf.Lerp(a.Yaw, b.Yaw, k),
                Mathf.Lerp(a.Pitch, b.Pitch, k), Mathf.Lerp(a.Roll, b.Roll, k));
    }

    /// <summary>
    /// The resolved timing of ONE swing (authority clock, seconds): the pattern's own phase durations after a combo
    /// step's windup/recovery scales and the finisher's extra recovery were applied (D1b). The authority, the thin
    /// client and the weapon visual all take their phase boundaries from this one value, so a chain step that is
    /// faster or has a longer recovery changes the sweep, the animation and the cooldown floor together.
    /// </summary>
    public readonly struct SwingTiming
    {
        public readonly float Windup;
        public readonly float Active;
        public readonly float Recovery;
        public readonly float WallRecoil;

        public SwingTiming(float windup, float active, float recovery, float wallRecoil)
        {
            Windup = Mathf.Max(0f, windup);
            Active = Mathf.Max(0.02f, active);
            Recovery = Mathf.Max(0f, recovery);
            WallRecoil = Mathf.Max(0f, wallRecoil);
        }

        public float ActiveEnd => Windup + Active;
        public float Total => Windup + Active + Recovery;
    }
}
