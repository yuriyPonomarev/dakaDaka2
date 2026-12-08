using System.Collections.Generic;
using Emberdelve.Interaction;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// Keeps only the URP point and spot lights nearest the camera switched on. This project's URP draws at most
    /// 32 additional lights in view (desktop D3D11: <c>UniversalRenderPipeline.maxVisibleAdditionalLights</c> = 32) and
    /// silently drops the rest, near ones included, so a whole map of lamps (the crypt mini-map in the raid's look,
    /// 2 Dec 2026: up to 24 a module) went dark. A light the player has put out (<see cref="WorldLightInteractable"/>)
    /// stays out. <see cref="Refresh"/> can be called with an eye position (Edit Mode stills).
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class CryptLightBudget : MonoBehaviour
    {
        [Tooltip("Lights kept on around the camera (URP's limit is 32; a few are left for the player's torch and monsters).")]
        [Min(1)] public int budget = 26;
        [Tooltip("Seconds between choices; lights only change at these moments.")]
        [Min(0.05f)] public float interval = 0.2f;

        private readonly List<Light> _lights = new List<Light>();
        private readonly List<WorldLightInteractable> _switches = new List<WorldLightInteractable>();
        private readonly List<(float score, int index)> _order = new List<(float, int)>();
        private float _next, _rescan;

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            Camera cam = Camera.main;
            if (cam != null) Refresh(cam.transform.position);
        }

        /// <summary>Switches on the <see cref="budget"/> lights that matter most at <paramref name="eye"/>, the rest off.</summary>
        public void Refresh(Vector3 eye)
        {
            if (_lights.Count == 0 || Time.unscaledTime >= _rescan || !Application.isPlaying) Rescan();
            _order.Clear();
            for (int i = 0; i < _lights.Count; i++)
            {
                Light l = _lights[i];
                if (l == null) continue;
                if (_switches[i] != null && !_switches[i].IsLit) { l.enabled = false; continue; }
                // nearer and wider-reaching lights first: distance to the edge of the light's reach
                _order.Add((Vector3.Distance(eye, l.transform.position) - l.range * 0.6f, i));
            }
            _order.Sort((a, b) => a.score.CompareTo(b.score));
            for (int k = 0; k < _order.Count; k++) _lights[_order[k].index].enabled = k < budget;
        }

        private void Rescan()
        {
            _rescan = Time.unscaledTime + 1f;
            _lights.Clear();
            _switches.Clear();
            foreach (Light l in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (l.type != LightType.Point && l.type != LightType.Spot) continue;
                if (l.gameObject.scene != gameObject.scene) continue;
                _lights.Add(l);
                _switches.Add(l.GetComponentInChildren<WorldLightInteractable>(true));   // the raid installs it as the light's child
            }
        }
    }
}
