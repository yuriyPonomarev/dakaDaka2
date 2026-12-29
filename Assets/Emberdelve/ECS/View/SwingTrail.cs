using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>
    /// The afterimage of a swing: a thin additive ribbon along the outer part of the weapon segment, built from the
    /// positions the weapon actually had during the active phase (the same pattern curve the authority sweeps) and
    /// left in the world. It fades out in a fifth of a second after the stroke ends, never hides what is behind it
    /// for long, and has no collider or gameplay query. Buffers are allocated once.
    /// </summary>
    public sealed class SwingTrail : MonoBehaviour
    {
        private const float FadeSeconds = 0.2f;
        private const int MaxPoints = 256;
        private const float DefaultPeakAlpha = 0.4f;

        /// <summary>Ribbon colour (the player's stroke is amber; an enemy's committed attack line is red).</summary>
        public Color Tint = new Color(1f, 0.74f, 0.32f);
        public float PeakAlpha = DefaultPeakAlpha;

        private readonly Vector3[] _vertices = new Vector3[MaxPoints * 2];
        private readonly int[] _indices = new int[(MaxPoints - 1) * 12];
        private int _count;
        private Mesh _mesh;
        private Material _material;
        private MeshRenderer _renderer;
        private bool _ownsMaterial;
        private float _endedAt = -1f;
        private bool _open;

        public int PointCount => _count;

        /// <summary>Current opacity 0..1 (1 while the stroke is open, fading to 0 after it ends).</summary>
        public float Opacity => _open ? 1f : (_endedAt < 0f ? 0f : Mathf.Clamp01(1f - (Time.time - _endedAt) / FadeSeconds));

        private Shader _fallbackShader;

        public static SwingTrail Create(Shader fallbackShader = null)
        {
            GameObject go = new GameObject("Swing_Trail");
            int ignoreLayer = LayerMask.NameToLayer("Ignore Raycast");
            if (ignoreLayer >= 0) go.layer = ignoreLayer;

            SwingTrail trail = go.AddComponent<SwingTrail>();
            trail._fallbackShader = fallbackShader;
            trail._mesh = new Mesh { name = "Emberdelve_SwingTrail" };
            trail._mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = trail._mesh;
            trail._renderer = go.AddComponent<MeshRenderer>();
            trail._renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail._renderer.receiveShadows = false;
            go.SetActive(false);
            return trail;
        }

        public void Begin(Material material = null)
        {
            if (_material != null && _ownsMaterial) { if (Application.isPlaying) Destroy(_material); else DestroyImmediate(_material); }
            _material = null;

            if (material != null)
            {
                _material = new Material(material) { hideFlags = HideFlags.HideAndDontSave };
                _ownsMaterial = true;
            }
            else
            {
                Shader shader = _fallbackShader != null ? _fallbackShader : Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader != null)
                {
                    _material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    _ownsMaterial = true;
                }
            }

            if (_material != null) _renderer.sharedMaterial = _material;
            _count = 0;
            _open = true;
            _endedAt = -1f;
            _mesh.Clear();
            gameObject.SetActive(false);
        }

        private Transform _space;

        /// <summary>
        /// Keeps the ribbon in <paramref name="space"/> (points are still given in world space). The player's own stroke is kept
        /// in the camera's space: it moves and turns with the player, like the arms. In world space it stayed where the swing
        /// began while the player walked or turned (user recording of 25 Nov 2026, 15:05). Null = world space.
        /// </summary>
        public void SetSpace(Transform space)
        {
            if (_space == space && transform.parent == space) return;
            _space = space;
            transform.SetParent(space, false);
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
        }

        public void RestartStroke()
        {
            _count = 0;
            _open = true;
            _endedAt = -1f;
        }

        public void Add(Vector3 basePoint, Vector3 tipPoint, bool flush = true)
        {
            if (!_open || _count >= MaxPoints) return;
            if (_space != null)
            {
                basePoint = transform.InverseTransformPoint(basePoint);
                tipPoint = transform.InverseTransformPoint(tipPoint);
            }

            _vertices[_count * 2] = basePoint;
            _vertices[_count * 2 + 1] = tipPoint;
            _count++;
            if (!flush || _count < 2) return;

            int quads = _count - 1;
            int t = 0;
            for (int i = 0; i < quads; i++)
            {
                int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                _indices[t++] = a; _indices[t++] = b; _indices[t++] = c;
                _indices[t++] = c; _indices[t++] = b; _indices[t++] = d;
                _indices[t++] = a; _indices[t++] = c; _indices[t++] = b;
                _indices[t++] = c; _indices[t++] = d; _indices[t++] = b;
            }

            _mesh.Clear();
            _mesh.SetVertices(_vertices, 0, _count * 2);
            _mesh.SetIndices(_indices, 0, quads * 12, MeshTopology.Triangles, 0);
            _mesh.RecalculateBounds();
            gameObject.SetActive(true);
            ApplyAlpha(PeakAlpha);
        }

        public void EndStroke()
        {
            if (!_open) return;
            _open = false;
            _endedAt = Time.time;
        }

        private void ApplyAlpha(float alpha)
        {
            if (_material == null) return;
            Color c = new Color(Tint.r, Tint.g, Tint.b, alpha);
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", c);
            if (_material.HasProperty("_Color")) _material.SetColor("_Color", c);
        }

        private void Update()
        {
            if (_open) return;
            float opacity = Opacity;
            if (opacity <= 0f) { gameObject.SetActive(false); return; }
            ApplyAlpha(PeakAlpha * opacity);
        }

        private void OnDestroy()
        {
            if (_mesh != null) { if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh); }
            if (_material != null && _ownsMaterial) { if (Application.isPlaying) Destroy(_material); else DestroyImmediate(_material); }
        }
    }
}
