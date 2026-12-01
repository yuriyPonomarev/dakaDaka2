using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.AI
{
    /// <summary>Player setting for monster cloth. Low keeps a few nearby monsters moving; Off shows the modelled drape only.</summary>
    public enum ClothQuality { Off = 0, Low = 1, High = 2 }

    /// <summary>
    /// One place that runs every <see cref="MobClothSimulation"/> once per frame and decides how much each one gets: the nearest
    /// seen monsters are simulated every frame, the next ones every second frame, the rest show the modelled drape. A hidden
    /// cloth costs nothing, a settled corpse keeps its shape, and a headless server or batch run never simulates. When the
    /// measured cost goes over <see cref="FrameBudgetMilliseconds"/>, fewer cloths get the full tier until it fits again.
    /// </summary>
    public static class ClothBudget
    {
        [Serializable]
        public struct Limits
        {
            public int full, reduced;
            public float fullDistance, reducedDistance;
            public Limits(int full, int reduced, float fullDistance, float reducedDistance)
            { this.full = full; this.reduced = reduced; this.fullDistance = fullDistance; this.reducedDistance = reducedDistance; }
        }

        public const string QualityKey = "Emberdelve.ClothQuality";
        public const float Hysteresis = 0.1f;               // a cloth keeps its tier until it is this much farther than the limit
        public const float FrameBudgetMilliseconds = 0.75f; // CPU time all monster cloth may take in a frame
        public const float AdaptSeconds = 0.5f;

        public static Limits For(ClothQuality quality)
        {
            switch (quality)
            {
                case ClothQuality.High: return new Limits(6, 10, 12f, 25f);
                case ClothQuality.Low: return new Limits(2, 4, 8f, 16f);
                default: return new Limits(0, 0, 0f, 0f);
            }
        }

        private static readonly List<MobClothSimulation> Cloths = new List<MobClothSimulation>();
        private static readonly ProfilerMarker TickMarker = new ProfilerMarker("Emberdelve.MobCloth");
        private static readonly Stopwatch Clock = new Stopwatch();
        private static float[] _distance = new float[16];
        private static bool[] _seen = new bool[16];
        private static ClothTier[] _previous = new ClothTier[16], _assigned = new ClothTier[16];
        private static int[] _order = new int[16];
        private static float[] _key = new float[16];
        private static ClothQuality? _quality;
        private static int _fullCap = int.MaxValue;
        private static float _adaptClock, _adaptSum; private static int _adaptFrames;
        private static ClothBudgetDriver _driver;

        /// <summary>Cloths now registered (enabled in Play).</summary>
        public static int Registered => Cloths.Count;
        public static int LastFull { get; private set; }
        public static int LastReduced { get; private set; }
        public static int LastSimulated { get; private set; }
        public static float LastMilliseconds { get; private set; }
        public static float AverageMilliseconds { get; private set; }
        /// <summary>How many cloths may have the full tier after the cost limit; never above the quality's own limit.</summary>
        public static int FullCap => Math.Min(_fullCap, For(Quality).full);

        public static ClothQuality Quality
        {
            get
            {
                if (_quality == null) _quality = (ClothQuality)Mathf.Clamp(PlayerPrefs.GetInt(QualityKey, (int)ClothQuality.High), 0, 2);
                return _quality.Value;
            }
            set
            {
                _quality = value;
                PlayerPrefs.SetInt(QualityKey, (int)value);
                _fullCap = int.MaxValue;
            }
        }

        /// <summary>False on a headless server, in batch runs and outside Play: cloth then always shows the modelled drape.</summary>
        public static bool CanSimulate =>
            Application.isPlaying && !Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Cloths.Clear();
            _quality = null; _fullCap = int.MaxValue; _driver = null;
            _adaptClock = _adaptSum = 0f; _adaptFrames = 0;
            LastFull = LastReduced = LastSimulated = 0; LastMilliseconds = AverageMilliseconds = 0f;
        }

        internal static void Register(MobClothSimulation cloth)
        {
            if (cloth == null || Cloths.Contains(cloth)) return;
            Cloths.Add(cloth);
            if (_driver == null && CanSimulate)
            {
                var host = new GameObject("MobClothBudget") { hideFlags = HideFlags.HideAndDontSave };
                UnityEngine.Object.DontDestroyOnLoad(host);
                _driver = host.AddComponent<ClothBudgetDriver>();
            }
        }

        internal static void Unregister(MobClothSimulation cloth) => Cloths.Remove(cloth);

        /// <summary>
        /// Chooses each cloth's tier. Seen cloths are ranked by distance (a cloth that already has a tier ranks a little nearer, so
        /// two monsters at the same distance do not trade it every frame); the nearest within the full distance get Full up to
        /// <paramref name="fullCap"/>, the next within the reduced distance get Reduced, every other cloth is Off.
        /// </summary>
        public static void Assign(int count, float[] distance, bool[] seen, ClothTier[] previous, Limits limits, int fullCap, ClothTier[] result, int[] order, float[] key)
        {
            int ranked = 0;
            for (int index = 0; index < count; index++)
            {
                result[index] = ClothTier.Off;
                if (!seen[index]) continue;
                float bias = previous[index] == ClothTier.Full ? 1f - Hysteresis : previous[index] == ClothTier.Reduced ? 1f - Hysteresis * 0.5f : 1f;
                key[ranked] = distance[index] * bias;
                order[ranked++] = index;
            }
            Array.Sort(key, order, 0, ranked);
            int full = Math.Min(limits.full, fullCap), reduced = limits.reduced;
            for (int rank = 0; rank < ranked; rank++)
            {
                int index = order[rank];
                float d = key[rank];
                if (full > 0 && d <= limits.fullDistance) { result[index] = ClothTier.Full; full--; }
                else if (reduced > 0 && d <= limits.reducedDistance) { result[index] = ClothTier.Reduced; reduced--; }
            }
        }

        /// <summary>Runs one frame of every registered cloth. Called by the hidden driver after animation.</summary>
        public static void Tick(float deltaTime, Camera viewer)
        {
            using var _ = TickMarker.Auto();
            Clock.Restart();
            int count = Cloths.Count;
            for (int index = count - 1; index >= 0; index--) if (Cloths[index] == null) Cloths.RemoveAt(index);
            count = Cloths.Count;
            int simulated = 0, fullCount = 0, reducedCount = 0;
            var limits = For(Quality);
            if (count > 0)
            {
                if (_distance.Length < count) Grow(count);
                Vector3 eye = viewer != null ? viewer.transform.position : Vector3.zero;
                bool canSee = viewer != null && limits.full + limits.reduced > 0;
                for (int index = 0; index < count; index++)
                {
                    var cloth = Cloths[index];
                    _distance[index] = Vector3.Distance(cloth.Anchor != null ? cloth.Anchor.position : cloth.transform.position, eye);
                    _seen[index] = canSee && cloth.IsSeen();
                    _previous[index] = cloth.Tier;
                }
                Assign(count, _distance, _seen, _previous, limits, FullCap, _assigned, _order, _key);
                for (int index = 0; index < count; index++)
                {
                    var cloth = Cloths[index];
                    ClothTier tier = cloth.CorpseAtRest(deltaTime) ? ClothTier.Frozen : _assigned[index];
                    if (tier == ClothTier.Off && !_seen[index])
                    {
                        // Unseen: back to the modelled drape at once, nobody watches the change.
                        if (!cloth.AtRest) cloth.ResetToRest();
                        continue;
                    }
                    if (cloth.Advance(tier, deltaTime, index)) simulated++;
                    if (tier == ClothTier.Full) fullCount++;
                    else if (tier == ClothTier.Reduced) reducedCount++;
                }
            }
            Clock.Stop();
            LastMilliseconds = (float)Clock.Elapsed.TotalMilliseconds;
            LastSimulated = simulated; LastFull = fullCount; LastReduced = reducedCount;
            Adapt(deltaTime, limits);
        }

        /// <summary>Lowers the full-tier count while the average cost is over budget and raises it again when well under.</summary>
        private static void Adapt(float deltaTime, Limits limits)
        {
            _adaptSum += LastMilliseconds; _adaptFrames++; _adaptClock += deltaTime;
            if (_adaptClock < AdaptSeconds) return;
            AverageMilliseconds = _adaptSum / Math.Max(1, _adaptFrames);
            int cap = Math.Min(_fullCap, limits.full);
            if (AverageMilliseconds > FrameBudgetMilliseconds && cap > 1) _fullCap = cap - 1;
            else if (AverageMilliseconds < FrameBudgetMilliseconds * 0.5f && cap < limits.full) _fullCap = cap + 1;
            _adaptClock = 0f; _adaptSum = 0f; _adaptFrames = 0;
        }

        private static void Grow(int count)
        {
            int size = Mathf.NextPowerOfTwo(count);
            Array.Resize(ref _distance, size); Array.Resize(ref _seen, size); Array.Resize(ref _previous, size);
            Array.Resize(ref _assigned, size); Array.Resize(ref _order, size); Array.Resize(ref _key, size);
        }

        /// <summary>The camera the cloth is judged from: the main camera, else the first enabled one.</summary>
        public static Camera Viewer()
        {
            var main = Camera.main;
            if (main != null) return main;
            foreach (var camera in Camera.allCameras) if (camera.enabled) return camera;
            return null;
        }
    }

    /// <summary>Hidden object that ticks <see cref="ClothBudget"/> after animation and the visuals that pose the rig.</summary>
    [DefaultExecutionOrder(300)]
    [AddComponentMenu("")]
    internal sealed class ClothBudgetDriver : MonoBehaviour
    {
        private void LateUpdate() => ClothBudget.Tick(Time.deltaTime, ClothBudget.Viewer());
    }
}
