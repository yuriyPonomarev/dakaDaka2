using UnityEngine;
using UnityEngine.InputSystem;

namespace Emberdelve.Feedback
{
    public sealed class PixelFxPreview : MonoBehaviour
    {
        [SerializeField] private PixelFxPlayer[] effects;
        [SerializeField] private AudioSource[] cues;

        private float _nextPlay;

        private void OnEnable() => _nextPlay = Time.time + 0.9f;

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (Time.time >= _nextPlay || (keyboard != null && keyboard.spaceKey.wasPressedThisFrame))
                Replay();

            if (keyboard == null)
                return;

            if (keyboard.digit1Key.wasPressedThisFrame) PlaySingle(0);
            if (keyboard.digit2Key.wasPressedThisFrame) PlaySingle(1);
            if (keyboard.digit3Key.wasPressedThisFrame) PlaySingle(2);
        }

        private void Replay()
        {
            for (int i = 0; i < effects.Length; i++)
                Play(i);
            _nextPlay = Time.time + 4f;
        }

        private void PlaySingle(int index)
        {
            Play(index);
            _nextPlay = Time.time + 4f;
        }

        private void Play(int index)
        {
            effects[index].Play();
            if (cues[index] != null)
                cues[index].Play();
        }
    }
}
