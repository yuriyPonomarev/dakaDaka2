using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Combat
{
    /// <summary>The pose and wall contact needed by the inspection scenes. No hit list or authority handle.</summary>
    public readonly struct PreviewSwing
    {
        public readonly SwingFrame PresentationFrame;
        public readonly SwingTiming Timing;
        public readonly float Elapsed, HitStopAt;
        public readonly int SwingId, WallContactSample, SampleCount;
        public readonly bool WallStopped, HasWallPoint, GuardStopped;
        public bool Recoiled => WallStopped || GuardStopped;
        public readonly Vector3 WallPoint, WallNormal;

        public PreviewSwing(int swingId, SwingFrame frame, SwingTiming timing, float elapsed, float hitStopAt,
            int wallSample, int samples, bool wallStopped, bool hasWallPoint, bool guardStopped,
            Vector3 point, Vector3 normal)
        {
            SwingId = swingId;
            PresentationFrame = frame;
            Timing = timing;
            Elapsed = elapsed;
            HitStopAt = hitStopAt;
            WallContactSample = wallSample;
            SampleCount = samples;
            WallStopped = wallStopped;
            HasWallPoint = hasWallPoint;
            GuardStopped = guardStopped;
            WallPoint = point;
            WallNormal = normal;
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public interface IPreviewMelee
    {
        event System.Action<PreviewSwing> WallStopped;
        bool HasQueuedPress { get; }
        string PatternId { get; }
        bool ReadSwing(out PreviewSwing pose);
    }

    public interface IPreviewChannel
    {
        bool IsChanneling { get; }
        bool Cancel(string reason);
        ulong ChannelStackId { get; }
        float ChannelProgress { get; }
    }
#endif
}
