using Emberdelve.Components;
using UnityEngine;

namespace Emberdelve.Feedback
{
    /// <summary>Convert a moving scene source to an emitter id and a position at the time of the cue.</summary>
    public static class SceneAudio
    {
        public static void PlayAttached(WorldSound sound, Transform emitter, Vector3 localOffset,
            float gain = 1f, float pitch = 1f)
        {
            if (emitter) LocalCues.PlayAttached(sound, emitter.GetInstanceID(), emitter.TransformPoint(localOffset),
                localOffset, gain, pitch);
        }

        public static void StopAttached(Transform emitter)
        {
            if (emitter) LocalCues.StopAttached(emitter.GetInstanceID());
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static IPreviewAudio Preview { get; set; }
#endif
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    internal interface IPreviewAudio
    {
        void Install(GameObject root);
        void Footsteps(GameObject actor);
        void BindActor(Component actor);
        void Mix(GameObject root, float master, float ui, Transform listener);
    }
#endif
}
