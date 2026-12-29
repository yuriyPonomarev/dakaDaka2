using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.AI
{
    /// <summary>
    /// The skeleton axeman's three attacks on their own clips, in clip seconds of our clips (authored on the reference montage clock by
    /// Tools/Art/SkeletonAxeman/animate.py). One source for the editor builder (EmberdelveSkeletonAxeman: the pattern assets) and the
    /// network client (NetEnemyViews: the client has no pattern assets).
    /// Reference, decoded (D:/DarkAndDarker-study/AnimInventory/cards/SkeletonAxeman.md): AM_SkeletonAxeman_Attack1_Edited 2.867 s,
    /// hit window 1.071..1.134, transition 1.352; Attack2_Edited 2.033 s, window 0.801..1.044, no transition; Attack3_Edited 2.316 s,
    /// window 1.022..1.338, no transition. Our choice: an attack without a transition mark ends its recovery as long after its blow as
    /// Attack1 does (0.218 s); the rest of the clip is the way back to ready.
    /// </summary>
    public static class SkeletonAxemanTimeline
    {
        public const int Count = 3;
        public static readonly string[] States = { "Cleave", "Sweep", "RisingSweep" };
        public static readonly float[] ClipSeconds = { 2.8667f, 2.0333f, 2.3162f };
        /// <summary>Start of the blow, end of the blow and end of the recovery (clip seconds).</summary>
        public static readonly Vector3[] Seconds = { new Vector3(1.071f, 1.134f, 1.352f), new Vector3(.801f, 1.044f, 1.262f), new Vector3(1.022f, 1.338f, 1.556f) };
        /// <summary>Seconds of the telegraph kept for the last of the wind-up, so the strike's start plays at clip speed.</summary>
        public const float LeadSeconds = .14f;

        /// <summary>enemyClipWindows of attack <paramref name="i"/>: normalized clip time of the wind-up pose's end, the blow and the recovery's end.</summary>
        public static Vector4 Windows(int i)
        {
            float l = ClipSeconds[i];
            Vector3 s = Seconds[i];
            return new Vector4((s.x - LeadSeconds) / l, s.x / l, s.y / l, s.z / l);
        }

        private static readonly IEnemyClipTiming[] Patterns = new IEnemyClipTiming[Count];

        /// <summary>A timeline-only pattern of attack <paramref name="i"/> (windows, state, clip length) for a client that has no pattern assets.</summary>
        public static IEnemyClipTiming Pattern(int i)
        {
            if (i < 0 || i >= Count) return null;
            return Patterns[i] ??= new EnemyClipTiming(Windows(i), LeadSeconds, States[i], ClipSeconds[i]);
        }
    }

    // Some replicated attacks only need clip timing. No transient pattern assets are allocated.
    internal sealed class EnemyClipTiming : IEnemyClipTiming
    {
        public Vector4 enemyClipWindows { get; }
        public float enemyChopLeadSeconds { get; }
        public string enemyStateName { get; }
        public float enemyClipSeconds { get; }
        public bool HasEnemyClipWindows => enemyClipWindows.x > 0f && enemyClipWindows.y >= enemyClipWindows.x
            && enemyClipWindows.z > enemyClipWindows.y && enemyClipWindows.w >= enemyClipWindows.z;

        public EnemyClipTiming(Vector4 windows, float lead, string state, float seconds)
        {
            enemyClipWindows = windows;
            enemyChopLeadSeconds = lead;
            enemyStateName = state;
            enemyClipSeconds = seconds;
        }
    }
}
