using System;
using UnityEngine;

namespace Emberdelve.Feedback
{
    [DisallowMultipleComponent, RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class VoxelTorchLoop : MonoBehaviour
    {
        [SerializeField] private Mesh[] frames = Array.Empty<Mesh>();
        [SerializeField] private int[] frameEndMilliseconds = Array.Empty<int>();

        private MeshFilter _filter;
        private double _startedAt;

        private void Awake() => _filter = GetComponent<MeshFilter>();

        private void OnEnable()
        {
            _startedAt = Time.timeAsDouble;
            if (frames.Length > 0) _filter.sharedMesh = frames[0];
        }

        private void Update()
        {
            if (frames.Length == 0 || frames.Length != frameEndMilliseconds.Length || frameEndMilliseconds[^1] <= 0)
                return;

            int elapsed = (int)(((Time.timeAsDouble - _startedAt) * 1000) % frameEndMilliseconds[^1]);
            int frame = Array.BinarySearch(frameEndMilliseconds, elapsed);
            Mesh mesh = frames[frame < 0 ? ~frame : frame + 1];
            if (_filter.sharedMesh != mesh) _filter.sharedMesh = mesh;
        }
    }
}
