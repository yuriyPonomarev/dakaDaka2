using UnityEngine;

namespace Emberdelve.Combat
{
    // Scene adapters own their material. The trace itself only carries the sampled pose and motion.
    public struct AttackWarningFrame
    {
        public float Done, Room, Yaw, Pitch;
        public Vector3 Eye, TravelDirection;
        public int Variant;
        public bool Ribbon, Continue;
    }

    public interface IAttackWarning<in TStyle>
    {
        void SetWedge(float left, float right);
        void SetState(bool active, float fraction, Vector3 direction, float reach, bool missed);
        void Shift(Vector3 delta);
        void Commit<T>(T samples, AttackWarningFrame sweep, TStyle style) where T : struct, IBladeSamples;
        void Clear();
    }
}
