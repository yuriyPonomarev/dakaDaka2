using UnityEngine;

namespace Emberdelve.Combat
{
    // One subject per enemy. Observers belong to the lifetime of the attacker's hierarchy.
    internal sealed class AttackTrace
    {
        public static event System.Action<AttackTrace, Transform, float, float, Color> Started;
        public event System.Action<float, float> WedgeChanged;
        public event System.Action<bool, float, Vector3, float, bool> PhaseChanged;
        public event System.Action<Vector3> OriginChanged;
        internal interface ISweepView
        {
            void Project<T>(T samples, Sweep sweep) where T : struct, IBladeSamples;
        }

        // One visual consumer per attacker. Keep the constrained value call free of boxing.
        public ISweepView View { get; set; }
        public event System.Action SweepEnded;

        public struct Sweep
        {
            public float Done, Room, Yaw, Pitch;
            public Vector3 Eye, TravelDirection;
            public int Variant;
            public bool Ribbon, Continue;
            public Material Material;
        }

        public AttackTrace(Transform root, float left, float right, Color tint) => Started?.Invoke(this, root, left, right, tint);
        public void SetWedge(float left, float right) => WedgeChanged?.Invoke(left, right);
        public void SetState(bool active, float fraction, Vector3 direction, float reach, bool missed) =>
            PhaseChanged?.Invoke(active, fraction, direction, reach, missed);
        public void Shift(Vector3 delta) => OriginChanged?.Invoke(delta);
        public void Commit<T>(T samples, Sweep sweep) where T : struct, IBladeSamples => View?.Project(samples, sweep);
        public void Clear() => SweepEnded?.Invoke();
    }
}
