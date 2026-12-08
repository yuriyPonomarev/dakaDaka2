using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.Player
{
    /// <summary>
    /// Renders the local player's camera from its transform plus <see cref="Offset"/> (camera-local: x right, y up, z forward),
    /// without moving the transform: the aim origin, the swing and the guard volumes, and everything else that reads the camera's
    /// transform stay where they are (<see cref="CombatEyeMotion"/>). The view matrix is set just before the camera renders, from
    /// the transform as it is at that moment, and handed back to Unity when the offset is zero or this component is disabled.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CombatEyeView : MonoBehaviour
    {
        private Camera _camera;
        private bool _overridden;

        /// <summary>Camera-local eye offset (m) for the next rendered frame.</summary>
        public Vector3 Offset { get; set; }

        /// <summary>The view of <paramref name="camera"/>, added on first use (play mode only; null otherwise).</summary>
        public static CombatEyeView For(Camera camera)
        {
            if (camera == null || !Application.isPlaying) return null;
            CombatEyeView view = camera.GetComponent<CombatEyeView>();
            return view != null ? view : camera.gameObject.AddComponent<CombatEyeView>();
        }

        /// <summary>The view matrix of a camera whose view matrix is <paramref name="view"/>, moved by a camera-local offset.</summary>
        public static Matrix4x4 Shifted(Matrix4x4 view, Vector3 offset) =>
            // View space looks down -Z: a step forward is -Z there, and the world moves the other way.
            Matrix4x4.Translate(new Vector3(-offset.x, -offset.y, offset.z)) * view;

        private void Awake() => _camera = GetComponent<Camera>();

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += BeforeRender;

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeRender;
            Release();
        }

        private void BeforeRender(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera || _camera == null) return;
            Vector3 offset = Offset;
            if (offset.sqrMagnitude < 1e-8f || float.IsNaN(offset.x) || float.IsNaN(offset.y) || float.IsNaN(offset.z)) { Release(); return; }
            _camera.ResetWorldToCameraMatrix();
            _camera.worldToCameraMatrix = Shifted(_camera.worldToCameraMatrix, offset);
            _overridden = true;
        }

        private void Release()
        {
            if (!_overridden || _camera == null) return;
            _camera.ResetWorldToCameraMatrix();
            _overridden = false;
        }
    }
}
