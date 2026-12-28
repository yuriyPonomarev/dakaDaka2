using UnityEngine;
using Emberdelve.Components;

namespace Emberdelve.Feedback
{
    /// <summary>
    /// Short-lived camera-facing contact spark. A transparent procedural quad replaces the old solid cube.
    /// </summary>
    public sealed class ImpactFlash : MonoBehaviour
    {
        private static Material _surface;
        private static MaterialPropertyBlock _properties;
        private static int _users;
        private Color _tint;
        private static readonly Color ParryColor = new Color(1f, .74f, .26f);

        private float _age;
        private float _duration;
        private float _startSize;
        private float _widthScale = 1f;
        private Vector3 _velocity;
        private Renderer _renderer;

        public static void Spawn(Vector3 point, Color color, float size, float duration = 0.18f, int source = 0)
        {
            if (!LocalCues.TryPost(new CueEvent { Type = CueKind.ImpactFlash, Source = source, Point = point,
                    Tint = (Vector4)color, Strength = size, Duration = duration }))
                Show(point, color, size, duration);
        }

        internal static void Show(Vector3 point, Color color, float size, float duration)
            => SpawnFlash(point, color, size, duration, Vector3.zero, 1f);

        public static void SpawnParry(Vector3 point, float size, int source = 0)
        {
            if (!LocalCues.TryPost(new CueEvent { Type = CueKind.ParrySparks, Point = point, Strength = size, Source = source }))
                ShowParry(point, size);
        }

        internal static void ShowParry(Vector3 point, float size)
        {
            var camera = Camera.main;
            if (camera == null) return;
            Show(point, ParryColor, size * 1.15f, .22f);
            var plane = camera.transform;
            const int sparks = 5;
            for (int i = 0; i < sparks; i++)
            {
                float angle = (i + .25f) * (2f * Mathf.PI / sparks);
                Vector3 direction = plane.right * Mathf.Cos(angle) + plane.up * Mathf.Sin(angle);
                SpawnFlash(point, ParryColor, size * .48f, .23f, direction * (i % 2 == 0 ? 2.3f : 1.7f), .3f);
            }
        }

        private static void SpawnFlash(Vector3 point, Color color, float size, float duration, Vector3 velocity, float widthScale)
        {
            GameObject root = GameObject.CreatePrimitive(PrimitiveType.Quad);
            root.name = widthScale < 1f ? "ParrySpark" : "ImpactFlash";

            Collider collider = root.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.Destroy(collider);

            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            if (ignoreLayer >= 0) root.layer = ignoreLayer;

            root.transform.position = point;

            Renderer renderer = root.GetComponent<Renderer>();
            if (renderer != null)
            {
                if (!_surface) _surface = CreateSurface();
                renderer.sharedMaterial = _surface;
                ++_users;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            ImpactFlash flash = root.AddComponent<ImpactFlash>();
            flash._tint = color;
            flash._renderer = renderer;
            flash.Configure(duration, size, velocity, widthScale);
        }

        private void Configure(float duration, float size, Vector3 velocity, float widthScale)
        {
            _duration = Mathf.Max(0.03f, duration);
            _startSize = Mathf.Max(.02f, size);
            _velocity = velocity;
            _widthScale = widthScale;
            transform.localScale = new Vector3(_widthScale, 1f, 1f) * _startSize;
            SetTint();
            FaceCamera();
        }

        private void Update()
        {
            _age += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_age / _duration);

            float scale = Mathf.Lerp(_startSize, _startSize * 2.4f, t);
            transform.localScale = new Vector3(_widthScale, 1f, 1f) * scale;
            transform.position += _velocity * Time.unscaledDeltaTime;

            _tint.a = 1f - t;
            SetTint();

            if (t >= 1f) Destroy(gameObject);
        }

        private void LateUpdate() => FaceCamera();

        private void FaceCamera()
        {
            var camera = Camera.main;
            if (camera == null) return;
            var forward = camera.transform.forward;
            var screenVelocity = Vector3.ProjectOnPlane(_velocity, forward);
            transform.rotation = screenVelocity.sqrMagnitude > .001f
                ? Quaternion.LookRotation(forward, screenVelocity) : camera.transform.rotation;
        }

        private void SetTint()
        {
            if (!_renderer) return;
            // SetPropertyBlock copies the values, so every quad has its own fade.
            _properties ??= new MaterialPropertyBlock();
            _properties.SetColor("_BaseColor", _tint);
            _properties.SetColor("_Color", _tint);
            _renderer.SetPropertyBlock(_properties);
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(_renderer,null) || --_users != 0) return;
            if (_surface) Destroy(_surface);
            _surface = null;
        }

        private static Material CreateSurface()
        {
            // Resources inclusion retains this tiny URP pass in players; Shader.Find-only fallbacks can be stripped.
            Shader shader = Resources.Load<Shader>("Emberdelve/ImpactFlash");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            Material material = new Material(shader);
            material.hideFlags = HideFlags.HideAndDontSave;

            return material;
        }
    }
}
