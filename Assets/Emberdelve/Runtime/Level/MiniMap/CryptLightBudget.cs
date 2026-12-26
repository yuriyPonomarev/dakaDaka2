using System.Collections.Generic;
using Emberdelve.Interaction;
using Emberdelve.Player;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// Decides which of the map's URP point and spot lights are on. The player never sees one that is off or switching on, in a
    /// neighbouring room either (owner, 23 Dec 2026): only a lamp whose light cannot touch the picture is out.
    /// Where the crypt's rooms are known, <see cref="CryptRoomSight"/> tells which lamps those are. Up to 139 light one picture
    /// (32,800 views of three maps), so the project keeps URP's own limit for desktops, 256 lights in view
    /// (Packages/com.unity.render-pipelines.universal-config). With the former 32, a lamp seen through a doorway was out in 58 %
    /// of the views. On the other floors the nearest lamps burn, as many as the pipeline draws.
    /// A light the player has put out (<see cref="WorldLightInteractable"/>) stays out.
    /// <see cref="Refresh"/> can be called with an eye position (Edit Mode stills).
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class CryptLightBudget : MonoBehaviour
    {
        /// <summary>As k_MaxVisibleLightCountDesktop in Packages/com.unity.render-pipelines.universal-config.</summary>
        public const int Drawn = 256;
        /// <summary>Places left for the torch in hand, spells and monsters.</summary>
        private const int Spare = 8;

        [Tooltip("Lamps kept on around the camera where the rooms are not known (URP draws 256 lights in view).")]
        [Min(1)] public int around = Drawn - Spare;
        [Tooltip("How many lamps of the lower floors throw shadows, the nearest first: most of theirs can, and each draws the map around it six times.")]
        [Min(0)] public int shadowed = 5;
        [Tooltip("Seconds between choices while the view stays the same, or where the rooms are not known.")]
        [Min(0.05f)] public float interval = 0.2f;

        private readonly List<Light> _lights = new List<Light>();
        private readonly List<WorldLightInteractable> _switches = new List<WorldLightInteractable>();
        private readonly List<(float score, int index)> _order = new List<(float, int)>();
        // Lamps outside the crypt's rooms that throw shadows. A crypt room has one or two of these, at most ten light a picture.
        private readonly Dictionary<Light, LightShadows> _shadows = new Dictionary<Light, LightShadows>();
        private float _next, _rescan, _chosen = float.NegativeInfinity;

        /// <summary>Off: the nearest lamps shine, whatever stands between (comparison renders).</summary>
        public static bool ByRooms = true;

        private void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            if (Time.unscaledTime - _chosen < interval * 2f) return;    // the rooms choose, see Choose
            Camera cam = Camera.main;
            if (cam != null) Refresh(cam.transform.position);
        }

        /// <summary>True when the lamps have waited long enough for another choice from an unchanged view.</summary>
        internal bool IsDue => Time.unscaledTime - _chosen >= interval;

        /// <summary>Every lamp whose light can touch the picture burns, before the picture is drawn.</summary>
        internal void Choose(CryptRoomSight sight)
        {
            _chosen = Time.unscaledTime;
            if (_lights.Count == 0 || Time.unscaledTime >= _rescan) Rescan();
            for (int i = 0; i < _lights.Count; i++)
            {
                Light l = _lights[i];
                if (l == null) continue;
                // a flame's reach breathes by a few per cent
                bool on = (_switches[i] == null || _switches[i].IsLit) && sight.Reaches(l.transform.position, l.range * 1.1f);
                if (l.enabled != on) l.enabled = on;
            }
        }

        /// <summary>The camera has left the crypt's rooms for another floor: its lamps burn in the first picture already.</summary>
        internal void Leave(Vector3 eye)
        {
            if (float.IsNegativeInfinity(_chosen)) return;
            _chosen = float.NegativeInfinity;
            Refresh(eye);
        }

        /// <summary>Switches on the <see cref="around"/> lights that matter most at <paramref name="eye"/>, the rest off.</summary>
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
            _order.Sort(Nearer);
            int shades = 0;
            for (int k = 0; k < _order.Count; k++)
            {
                Light l = _lights[_order[k].index];
                l.enabled = k < around;
                if (!_shadows.TryGetValue(l, out LightShadows shadows)) continue;
                if (shades++ >= shadowed) shadows = LightShadows.None;
                if (l.shadows != shadows) l.shadows = shadows;
            }
        }

        private static readonly System.Comparison<(float score, int index)> Nearer = (a, b) => a.score.CompareTo(b.score);

        private void Rescan()
        {
            _rescan = Time.unscaledTime + 1f;
            _lights.Clear();
            _switches.Clear();
            foreach (Light l in FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (l.type != LightType.Point && l.type != LightType.Spot) continue;
                if (l.gameObject.scene != gameObject.scene) continue;
                // A light a player or bot carries belongs to its owner, not to the map: RunDirector switches off every
                // light a spawned body brings, and the legacy camera fill stays off (PlayerRig.DisableLegacyCameraFill).
                // Switching them back on lit every bot with its own 9-intensity lamp (owner report, 17 Dec 2026).
                if (l.GetComponentInParent<PlayerRig>(true) != null) continue;
                _lights.Add(l);
                _switches.Add(l.GetComponentInChildren<WorldLightInteractable>(true));   // the raid installs it as the light's child
                if (l.shadows != LightShadows.None && !_shadows.ContainsKey(l) && l.GetComponentInParent<MiniMapModuleData>() == null)
                    _shadows.Add(l, l.shadows);
            }
        }
    }
}
