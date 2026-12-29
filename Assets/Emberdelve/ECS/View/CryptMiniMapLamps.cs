using System;
using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// The mini-map has far more lamps than the demo shader takes (24 lamps, 8 haze pools, 4 shafts). This keeps
    /// every lamp of the map and hands <see cref="CryptDemoLamps"/> the ones nearest the camera: a lamp counts by the
    /// distance from the camera to the box it lights, so the room you stand in and the rooms seen through its doors
    /// come first.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(CryptDemoLamps))]
    public sealed class CryptMiniMapLamps : MonoBehaviour
    {
        public CryptLightingData.Lamp[] allLamps = new CryptLightingData.Lamp[0];
        public CryptLightingData.Pool[] allPools = new CryptLightingData.Pool[0];
        public CryptLightingData.Shaft[] allShafts = new CryptLightingData.Shaft[0];
        public CryptLightingData.Fog[] allFogs = new CryptLightingData.Fog[0];
        [Tooltip("Seconds between reselections in Play.")] public float interval = 0.2f;

        private CryptDemoLamps _target;
        private float _next;
        private Vector3 _last = new Vector3(float.MaxValue, 0, 0);

        void OnEnable() { _target = GetComponent<CryptDemoLamps>(); _last.x = float.MaxValue; }

        void Update()
        {
            if (Application.isPlaying && Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + interval;
            Camera cam = Camera.main;
            if (cam == null) return;
            Vector3 p = cam.transform.position;
            if ((p - _last).sqrMagnitude < 0.25f) return;
            Select(p);
        }

        /// <summary>Picks the lamps for a camera at <paramref name="focus"/> and applies them at once.</summary>
        public void Select(Vector3 focus)
        {
            if (_target == null) _target = GetComponent<CryptDemoLamps>();
            _last = focus;
            _target.lamps = Nearest(allLamps, CryptDemoLamps.MaxLamps, l => BoxDistance(focus, l.boxMin, l.boxMax) * 100f + (l.position - focus).magnitude);
            _target.pools = Nearest(allPools, CryptDemoLamps.MaxPools, q => (q.centre - focus).magnitude);
            _target.shafts = Nearest(allShafts, CryptDemoLamps.MaxShafts, s => (s.centre - focus).magnitude);
            // a fog bank counts by the distance to its ellipsoid's bounding box, so the bank you stand in comes first
            _target.fogs = Nearest(allFogs, CryptDemoLamps.MaxFogs, q => BoxDistance(focus, q.centre - q.radii, q.centre + q.radii));
            _target.Apply();
        }

        private static float BoxDistance(Vector3 p, Vector3 min, Vector3 max)
        {
            Vector3 d = Vector3.Max(Vector3.Max(min - p, p - max), Vector3.zero);
            return d.magnitude;
        }

        private static T[] Nearest<T>(T[] all, int max, Func<T, float> score)
        {
            if (all == null || all.Length == 0) return new T[0];
            if (all.Length <= max) return (T[])all.Clone();
            var order = new List<(float s, int i)>(all.Length);
            for (int i = 0; i < all.Length; i++) order.Add((score(all[i]), i));
            order.Sort((a, b) => a.s.CompareTo(b.s));
            var result = new T[max];
            for (int i = 0; i < max; i++) result[i] = all[order[i].i];
            return result;
        }
    }
}
