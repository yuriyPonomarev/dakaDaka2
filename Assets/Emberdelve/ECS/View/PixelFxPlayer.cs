using System;
using UnityEngine;

namespace Emberdelve.Feedback
{
    [DisallowMultipleComponent, RequireComponent(typeof(SpriteRenderer))]
    public sealed class PixelFxPlayer : MonoBehaviour
    {
        [SerializeField] private Sprite[] frames = Array.Empty<Sprite>();
        [SerializeField] private int[] frameEndMilliseconds = Array.Empty<int>();
        [SerializeField] private bool playOnEnable = true;
        [SerializeField] private bool faceCamera;
        [SerializeField] private Camera viewCamera;

        private SpriteRenderer _renderer;
        private float _startedAt;
        private int _frame;

        public float Duration => frameEndMilliseconds.Length > 0 ? frameEndMilliseconds[^1] / 1000f : 0f;

        private void Awake() => _renderer = GetComponent<SpriteRenderer>();

        private void OnEnable()
        {
            if (playOnEnable)
                Play();
            else
                _renderer.enabled = false;
        }

        private void OnDisable() => _renderer.enabled = false;

        public void Play()
        {
            if (!isActiveAndEnabled || frames.Length == 0 || frames.Length != frameEndMilliseconds.Length)
                return;

            _startedAt = Time.time;
            _frame = 0;
            _renderer.sprite = frames[0];
            _renderer.enabled = true;
            FaceCamera();
        }

        private void LateUpdate()
        {
            if (!_renderer.enabled)
                return;

            float elapsed = (Time.time - _startedAt) * 1000f;
            if (elapsed >= frameEndMilliseconds[^1])
            {
                _renderer.enabled = false;
                return;
            }

            int frame = _frame;
            while (elapsed >= frameEndMilliseconds[frame])
                frame++;

            if (frame != _frame)
            {
                _frame = frame;
                _renderer.sprite = frames[frame];
            }

            FaceCamera();
        }

        private void FaceCamera()
        {
            if (!faceCamera)
                return;

            Camera camera = viewCamera != null ? viewCamera : Camera.main;
            if (camera != null)
                transform.rotation = camera.transform.rotation;
        }
    }
}
