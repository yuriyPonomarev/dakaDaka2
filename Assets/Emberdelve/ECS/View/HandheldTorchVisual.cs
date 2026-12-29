using Emberdelve.Feedback;
using UnityEngine;

namespace Emberdelve.Player
{
    /// <summary>The flame belongs to the equipped item, never to the camera or the bag.</summary>
    // Both first-person and remote hand poses run at100; orient the flame after those bones move.
    [DefaultExecutionOrder(200)]
    public sealed class HandheldTorchVisual : MonoBehaviour
    {
        public const string WeaponId = Components.TorchState.WeaponId;
        public const float LightIntensity = 4.5f;
        public const float LightRange = 12f;
        public Light source;
        public Transform flame;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Components.ITorchBearer _bearer;
#endif
        private Vector3 _flameScale;
        private Vector3 _flameLocal;
        private bool _hasAnchor;
        private GameObject _haze;
        private void Awake()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _bearer = GetComponentInParent<Components.ITorchBearer>();
#endif
            if (flame != null) CacheAnchor();
            if (source == null) return;
            WorldLightAppearance.Configure(source);
            source.range = LightRange;
            var haze = source.transform.Find("LocalLightHaze");
            if (haze != null) { _haze = haze.gameObject; _haze.SetActive(false); }
        }

        private void CacheAnchor()
        {
            _flameLocal = flame.localPosition;
            _flameScale = flame.localScale;
            _hasAnchor = true;
        }

        public void AlignFlame()
        {
            if (flame == null) return;
            if (!_hasAnchor) CacheAnchor(); // Edit Mode previews do not run Awake.
            // Keep the prefab's volume and particles together at the burning wrap. The light
            // rises into the fire, even when the head points down at the end of a strike.
            Vector3 head = transform.TransformPoint(_flameLocal);
            flame.SetPositionAndRotation(head, Quaternion.identity);
            if (source != null) source.transform.position = head + Vector3.up * .12f;
        }

        private void LateUpdate()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            bool lit = !(_bearer is Component owner) || !owner || (!_bearer.IsDead && !_bearer.IsExtracted);
#else
            bool lit = true;
#endif
            if (source != null)
            {
                source.enabled = lit;
                source.intensity = LightIntensity * (1f + .07f * Mathf.Sin(Time.time * 9f) + .035f * Mathf.Sin(Time.time * 23f));
            }
            // The room-light haze is too large at arm's length and reads as an orange ball.
            if (_haze != null) _haze.SetActive(false);
            if (flame != null)
            {
                flame.gameObject.SetActive(lit);
                // Heat rises vertically even while the wooden shaft is tilted in a hand.
                AlignFlame();
                flame.localScale = Vector3.Scale(_flameScale, new Vector3(1f, 1f + .07f * Mathf.Sin(Time.time * 13f), 1f));
            }
        }
    }
}
