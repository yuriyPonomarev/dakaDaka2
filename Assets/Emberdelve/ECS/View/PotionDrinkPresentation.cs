#if UNITY_EDITOR || DEVELOPMENT_BUILD
using LaunchMode = Emberdelve.Components.LaunchMode;
using Emberdelve.Core;
using Emberdelve.Combat;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>Read-only shared drink clock for owner hands and observers.</summary>
    public sealed class PotionDrinkPresentation : MonoBehaviour
    {
        private IPreviewBody _preview;
        private IPreviewBody _rig => _preview?.Actor() != null ? _preview : null;
        private IPreviewChannel _channel;
        private bool _networkDrinking;
        private float _progress, _duration, _sampledAt;
        public static PotionDrinkPresentation Ensure(IPreviewBody rig)
        {
            if (rig == null) return null;
            var view = rig.Actor().GetComponent<PotionDrinkPresentation>();
            if (view == null) view = rig.Actor().gameObject.AddComponent<PotionDrinkPresentation>();
            view._preview = rig;
            return view;
        }
        private IPreviewChannel Channel
        {
            get { if ((_channel as Component) == null) _channel = GetComponent<IPreviewChannel>(); return _channel; }
        }
        public bool IsDrinking => _rig != null && !_rig.IsDead && !_rig.IsExtracted &&
            (PreviewScene.ReadMode() == LaunchMode.Client ? _networkDrinking : Channel != null && Channel.IsChanneling);
        // A newly selected stack must not inherit the previous stack's unfinished gesture.
        // On clients the replicated pose and consumption state already come from the server.
        internal bool IsUsingHeldStack => IsDrinking && (PreviewScene.ReadMode() == LaunchMode.Client ||
            (_rig.HeldItem != null && Channel.ChannelStackId == _rig.HeldStackId));
        public float Progress => !IsDrinking ? 0f : PreviewScene.ReadMode() == LaunchMode.Client
            ? Mathf.Clamp01(_progress + Mathf.Min(.15f, Time.unscaledTime - _sampledAt) / Mathf.Max(.01f, _duration))
            : Channel.ChannelProgress;
        public void ApplyNetwork(bool drinking, float progress, float duration)
        {
            if (_networkDrinking == drinking && _progress == progress && _duration == duration) return;
            _networkDrinking = drinking;
            _progress = Mathf.Clamp01(progress); _duration = duration; _sampledAt = Time.unscaledTime;
        }
        // Uncork, raise, sip, lower: the item is consumed only after the full authority channel.
        public static float Raise(float progress) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, .38f, progress)) *
            (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.80f, 1f, progress)));
    }
}
#endif
