#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;

namespace Emberdelve.Feedback
{
    /// <summary>Sources for the scene-based test fixtures. Release audio reads ECS cues directly.</summary>
    public static class PreviewAudioInputs
    {
        public static Func<GameObject, IPreviewActor> Actor { internal get; set; }
        public static Func<GameObject, IPreviewRoom> Room { internal get; set; }
    }

    public struct PreviewActions
    {
        public UnityEngine.Object Weapon;
        public int Magazine;
        public bool Ranged, Drawing, Reloading, Consuming;
    }

    public interface IPreviewActor
    {
        Component Player { get; }
        bool Client { get; }
        bool Crouched { get; }
        bool Dead { get; }
        bool Audible { get; }
        bool CanSample { get; }
        bool Local { get; }
        bool InTransit { get; }
        uint Generation { get; }
        bool AllowsJump();
        void WatchFloor(Action<bool> changed);
        PreviewActions ReadActions();
        bool? IsBandage(string utilityId);
        bool WantsDryFire();
        bool? OutsideZone();
        void ResetZone();
    }

    public interface IPreviewRoom
    {
        float Volume { get; }
        bool Running(Component bound);
        void Listen(Action combat);
        void StopListening();
        bool Threatened(float radius);
    }
}
#endif
