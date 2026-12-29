using LaunchMode = Emberdelve.Components.LaunchMode;
using System;
using System.Collections.Generic;
using Emberdelve.Core;
using Emberdelve.Feedback;
using Emberdelve.Player;
using UnityEngine;

namespace Emberdelve.Level
{
    /// <summary>
    /// A nest of rats in a crypt module. The gameplay authority decides when a living player startles them; the
    /// scatter itself is a deterministic function of (ScatterSeed, StableId, level geometry), so every peer plays
    /// the same run from the replicated epoch and seed. The squeak is a positional world sound played per client.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RatNest : MonoBehaviour
    {
        public const float TriggerRadius = 3.2f;
        public const float RestoreDelay = 75f;
        public const float RestoreClearRadius = 10f;

        private const float TriggerHeight = 1.8f;
        private const float RunSpeed = 4.5f;
        private const float RampTime = .08f;
        private const float WallProbe = .35f;
        private const float ProbeRadius = .05f;
        private const float StepSeconds = 1f / 60f;
        private const float NearActivity = 25f;
        private const float DiveTime = .15f;

        private static readonly List<RatNest> ActiveNests = new List<RatNest>();
        public static IReadOnlyList<RatNest> Active => ActiveNests;
        public static event Action<RatNest> ScatteredAuthoritatively;
        public static event Action<RatNest> RestoredAuthoritatively;

        // Shared living-player cache: one FindObjectsByType per second for all nests.
        private static PlayerRig[] _rigs = Array.Empty<PlayerRig>();
        private static float _rigsRefreshedAt = float.NegativeInfinity;

        [SerializeField] private Mesh idleMesh, runAMesh, runBMesh;
        [SerializeField] private Transform[] rats = Array.Empty<Transform>();
        [SerializeField] private MeshFilter[] filters = Array.Empty<MeshFilter>();
        [SerializeField] private MeshRenderer[] renderers = Array.Empty<MeshRenderer>();
        [SerializeField] private Vector3[] restPos = Array.Empty<Vector3>();
        [SerializeField] private float[] restYaw = Array.Empty<float>();
        [SerializeField] private int layoutSeed;

        private ulong _stableId;
        private bool _idReady;
        private int _epoch, _scatterSeed;
        private bool _scattered, _effects, _simActive;
        private float _scatteredFor, _clock, _accum, _tick, _idleClock;
        private bool _near;
        private System.Random _idleRng;
        private int _levelMask = -1;

        // Per-rat idle state.
        private float[] _idleNext = Array.Empty<float>(), _idleT = Array.Empty<float>();
        private float[] _idleYaw = Array.Empty<float>(), _idleFrom = Array.Empty<float>(), _idleTo = Array.Empty<float>();
        // Per-rat scatter state.
        private Vector3[] _pos = Array.Empty<Vector3>();
        private float[] _heading = Array.Empty<float>(), _yaw = Array.Empty<float>(), _speed = Array.Empty<float>(), _life = Array.Empty<float>();
        private uint[] _rng = Array.Empty<uint>();
        private byte[] _state = Array.Empty<byte>(); // 0 running, 1 diving, 2 gone
        private readonly float[] _squeakAt = new float[2];
        private readonly int[] _squeakRat = new int[2];
        private readonly float[] _squeakPitch = new float[2];
        private readonly bool[] _squeakDone = new bool[2];

        public ulong StableId { get { EnsureId(); return _stableId; } }
        public int Epoch => _epoch;
        public int ScatterSeed => _scatterSeed;
        public bool IsScattered => _scattered;
        public int RatCount => rats != null ? rats.Length : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { ActiveNests.Clear(); _rigs = Array.Empty<PlayerRig>(); _rigsRefreshedAt = float.NegativeInfinity; }

        private void Awake() { _idReady = false; EnsureId(); }
        // Assemblers may move the module after instantiation (Awake); the id must match the final placement on every peer.
        private void Start() { _idReady = false; EnsureId(); }
        private void OnEnable() { if (!ActiveNests.Contains(this)) ActiveNests.Add(this); }
        private void OnDisable() { ActiveNests.Remove(this); }

        private void EnsureId()
        {
            if (_idReady) return;
            Vector3 p = transform.position;
            ulong h = 14695981039346656037UL;
            h = Fnv(h, Mathf.RoundToInt(p.x * 100f));
            h = Fnv(h, Mathf.RoundToInt(p.y * 100f));
            h = Fnv(h, Mathf.RoundToInt(p.z * 100f));
            _stableId = h;
            _idReady = true;
        }

        private static ulong Fnv(ulong h, int v)
        {
            unchecked
            {
                uint u = (uint)v;
                for (int i = 0; i < 4; i++) { h ^= (byte)(u >> (i * 8)); h *= 1099511628211UL; }
                return h;
            }
        }

        private static int Fold(ulong h) => unchecked((int)(h ^ (h >> 32)));

        private static int Mix(int seed, ulong id)
        {
            ulong h = 14695981039346656037UL;
            h = Fnv(h, seed);
            h = Fnv(h, unchecked((int)id));
            h = Fnv(h, unchecked((int)(id >> 32)));
            return Fold(h);
        }

        private static float Range(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

        // ---------------------------------------------------------------- building

        public void Configure(Mesh idle, Mesh runA, Mesh runB, Material material, int ratCount, int seed) =>
            Configure(idle, runA, runB, material, ratCount, seed, null);

        /// <summary>surfaceHeight maps a nest-local (x, z) to the height of the bedding there, so resting rats sit on the straw.</summary>
        public void Configure(Mesh idle, Mesh runA, Mesh runB, Material material, int ratCount, int seed, Func<Vector2, float> surfaceHeight)
        {
            _idReady = false;
            EnsureId();
            idleMesh = idle; runAMesh = runA; runBMesh = runB; layoutSeed = seed;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (!child.name.StartsWith("Rat_", StringComparison.Ordinal)) continue;
                if (Application.isPlaying) Destroy(child.gameObject); else DestroyImmediate(child.gameObject);
            }
            int n = Mathf.Max(0, ratCount);
            rats = new Transform[n]; filters = new MeshFilter[n]; renderers = new MeshRenderer[n];
            restPos = new Vector3[n]; restYaw = new float[n];
            var rng = new System.Random(Mix(seed, _stableId));
            for (int i = 0; i < n; i++)
            {
                float angle = Range(rng, 0f, Mathf.PI * 2f);
                float radius = .12f + .30f * Mathf.Sqrt((float)rng.NextDouble());
                restPos[i] = new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
                if (surfaceHeight != null) restPos[i].y = Mathf.Max(0f, surfaceHeight(new Vector2(restPos[i].x, restPos[i].z)));
                restYaw[i] = Range(rng, 0f, 360f);
                var go = new GameObject("Rat_" + i);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = restPos[i];
                go.transform.localRotation = Quaternion.Euler(0f, restYaw[i], 0f);
                filters[i] = go.AddComponent<MeshFilter>();
                filters[i].sharedMesh = idle;
                renderers[i] = go.AddComponent<MeshRenderer>();
                renderers[i].sharedMaterial = material;
                renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderers[i].receiveShadows = false;
                rats[i] = go.transform;
            }
            _scattered = false; _simActive = false; _epoch = 0; _scatterSeed = 0;
            _idleRng = null;
            _pos = Array.Empty<Vector3>();
            EnsureArrays();
        }

        private void EnsureArrays()
        {
            int n = RatCount;
            if (_pos.Length == n && _idleNext.Length == n) return;
            _idleNext = new float[n]; _idleT = new float[n]; _idleYaw = new float[n]; _idleFrom = new float[n]; _idleTo = new float[n];
            _pos = new Vector3[n]; _heading = new float[n]; _yaw = new float[n]; _speed = new float[n]; _life = new float[n];
            _rng = new uint[n]; _state = new byte[n];
            ResetIdle();
        }

        private void ResetIdle()
        {
            if (_idleRng == null) _idleRng = new System.Random(Mix(layoutSeed, StableId));
            for (int i = 0; i < _idleNext.Length; i++)
            {
                _idleYaw[i] = i < restYaw.Length ? restYaw[i] : 0f;
                _idleT[i] = -1f;
                _idleNext[i] = _idleClock + Range(_idleRng, 1.5f, 4f);
            }
        }

        // ---------------------------------------------------------------- authority

        public bool TryScatterAuthoritatively(Vector3 threatPosition)
        {
            // threatPosition is deliberately unused: the outcome must not depend on it.
            if (PlayerView.SceneMode == LaunchMode.Client || _scattered) return false;
            EnsureId();
            _epoch++;
            ulong h = Fnv(Fnv(Fnv(14695981039346656037UL, unchecked((int)_stableId)), unchecked((int)(_stableId >> 32))), _epoch);
            _scatterSeed = Fold(h);
            BeginScatter(true);
            ScatteredAuthoritatively?.Invoke(this);
            return true;
        }

        public bool TryRestoreAuthoritatively()
        {
            if (PlayerView.SceneMode == LaunchMode.Client || !_scattered) return false;
            RestoreRats();
            RestoredAuthoritatively?.Invoke(this);
            return true;
        }

        public void ApplyReplicatedState(int epoch, bool scattered, int seed, bool playEffects)
        {
            if (PlayerView.SceneMode != LaunchMode.Client) return;
            if (epoch < _epoch) return;
            if (scattered)
            {
                if (epoch == _epoch) return; // already applied (or already restored) this scatter
                if (_scattered) RestoreRats();
                _epoch = epoch;
                _scatterSeed = seed;
                BeginScatter(playEffects);
                if (!playEffects) HideRats();
            }
            else
            {
                _epoch = epoch;
                if (_scattered) RestoreRats();
            }
        }

        // ---------------------------------------------------------------- scatter

        private void BeginScatter(bool effects)
        {
            EnsureId();
            EnsureArrays();
            RestoreVisuals();
            _scattered = true;
            _effects = effects;
            _scatteredFor = 0f; _clock = 0f; _accum = 0f;
            int n = RatCount;
            var rng = new System.Random(Mix(_scatterSeed, _stableId));
            float baseHeading = Range(rng, 0f, 360f);
            for (int i = 0; i < n; i++)
            {
                _pos[i] = rats[i].position;
                _heading[i] = baseHeading + (i / (float)Mathf.Max(1, n)) * 360f + Range(rng, -25f, 25f);
                _yaw[i] = _heading[i];
                _speed[i] = RunSpeed * Range(rng, .8f, 1.2f);
                _life[i] = Range(rng, 1.1f, 2f);
                _rng[i] = (uint)rng.Next() | 1u;
                _state[i] = 0;
                if (filters[i] != null) filters[i].sharedMesh = runAMesh != null ? runAMesh : idleMesh;
            }
            for (int k = 0; k < 2; k++)
            {
                _squeakAt[k] = Range(rng, .15f, .55f);
                _squeakRat[k] = n > 0 ? rng.Next(n) : 0;
                _squeakPitch[k] = Range(rng, .95f, 1.15f);
                _squeakDone[k] = false;
            }
            _simActive = n > 0;
            if (effects) Emberdelve.Components.LocalCues.Sound(WorldSound.RatSqueak, transform.position + Vector3.up * .1f, .9f, source: GetInstanceID());
        }

        private static uint NextRng(ref uint s)
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return s;
        }

        private static float Next01(ref uint s) => (NextRng(ref s) & 0xFFFFFF) / (float)0x1000000;

        /// <summary>Test/diagnostic hook: advances the scatter simulation by one step of dt seconds.</summary>
        public void SimulateForTests(float dt)
        {
            if (_scattered) _scatteredFor += dt;
            if (_simActive) StepSimulation(dt);
        }

        private void StepSimulation(float dt)
        {
            if (_levelMask == -1) _levelMask = LayerMask.GetMask(GameConfig.LevelLayerName);
            _clock += dt;
            for (int k = 0; k < 2; k++)
            {
                if (_squeakDone[k] || _clock < _squeakAt[k]) continue;
                _squeakDone[k] = true;
                if (_effects && _squeakRat[k] < rats.Length && rats[_squeakRat[k]] != null)
                {
                    var rat = rats[_squeakRat[k]];
                    int id = rat.GetInstanceID();
                    Emberdelve.Components.LocalCues.Sound(WorldSound.RatSqueak, rat.position, .75f, _squeakPitch[k],
                        id, Emberdelve.Components.CueFlags.Attached, id);
                }
            }
            bool anyLeft = false;
            int frame = (int)(_clock * 16f) & 1;
            for (int i = 0; i < rats.Length; i++)
            {
                if (_state[i] == 2) continue;
                Transform t = rats[i];
                if (t == null) { _state[i] = 2; continue; }
                anyLeft = true;
                if (_state[i] == 1)
                {
                    float s = 1f - (_clock - _life[i]) / DiveTime;
                    if (s <= 0f)
                    {
                        _state[i] = 2;
                        t.localScale = Vector3.zero;
                        if (renderers[i] != null) renderers[i].enabled = false;
                    }
                    else t.localScale = Vector3.one * s;
                    continue;
                }
                float speed = _speed[i] * Mathf.Min(1f, _clock / RampTime);
                float rad = _heading[i] * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                Vector3 p = _pos[i];
                bool turn = Physics.SphereCast(p + Vector3.up * .1f, ProbeRadius, dir, out _, WallProbe, _levelMask, QueryTriggerInteraction.Ignore);
                if (!turn)
                {
                    Vector3 next = p + dir * (speed * dt);
                    if (Physics.Raycast(next + Vector3.up * .4f, Vector3.down, out RaycastHit hit, .8f, _levelMask, QueryTriggerInteraction.Ignore)
                        && Mathf.Abs(hit.point.y - p.y) <= .3f)
                    {
                        next.y = hit.point.y;
                        _pos[i] = next;
                    }
                    else turn = true;
                }
                if (turn)
                {
                    float amount = 70f + Next01(ref _rng[i]) * 40f;
                    _heading[i] += (NextRng(ref _rng[i]) & 1u) == 0u ? amount : -amount;
                }
                _yaw[i] = Mathf.MoveTowardsAngle(_yaw[i], _heading[i], 900f * dt);
                float phase = _clock * 16f * Mathf.PI * .5f;
                float bob = Mathf.Abs(Mathf.Sin(phase)) * .015f;
                float roll = Mathf.Sin(phase) * 6f;
                Vector3 shown = _pos[i]; shown.y += bob;
                t.SetPositionAndRotation(shown, Quaternion.Euler(0f, _yaw[i], roll));
                Mesh m = frame == 0 ? runAMesh : runBMesh;
                if (m != null && filters[i] != null && filters[i].sharedMesh != m) filters[i].sharedMesh = m;
                if (_clock >= _life[i]) _state[i] = 1;
            }
            if (!anyLeft) _simActive = false;
        }

        private void RestoreRats()
        {
            _scattered = false; _simActive = false; _scatteredFor = 0f;
            RestoreVisuals();
            ResetIdle();
        }

        private void RestoreVisuals()
        {
            for (int i = 0; i < rats.Length; i++)
            {
                if (rats[i] == null) continue;
                rats[i].localScale = Vector3.one;
                rats[i].localPosition = restPos[i];
                rats[i].localRotation = Quaternion.Euler(0f, restYaw[i], 0f);
                if (renderers[i] != null) renderers[i].enabled = true;
                if (filters[i] != null) filters[i].sharedMesh = idleMesh;
            }
        }

        private void HideRats()
        {
            _simActive = false;
            for (int i = 0; i < rats.Length; i++)
            {
                if (_state.Length > i) _state[i] = 2;
                if (renderers[i] != null) renderers[i].enabled = false;
            }
        }

        // ---------------------------------------------------------------- runtime loop

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_scattered)
            {
                _scatteredFor += dt;
                if (_simActive)
                {
                    _accum += dt;
                    int guard = 0;
                    while (_accum >= StepSeconds && guard++ < 6) { _accum -= StepSeconds; StepSimulation(StepSeconds); }
                    if (_accum > StepSeconds) _accum = 0f;
                }
            }
            _tick -= dt;
            if (_tick <= 0f) { _tick = .2f; SlowTick(); }
            if (!_scattered && _near) IdleUpdate(dt);
        }

        private static void RefreshRigs()
        {
            float now = Time.unscaledTime;
            if (now - _rigsRefreshedAt < 1f) return;
            _rigsRefreshedAt = now;
            _rigs = FindObjectsByType<PlayerRig>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        }

        private void SlowTick()
        {
            RefreshRigs();
            Vector3 center = transform.position;
            bool near = false;
            Camera cam = Camera.main;
            if (cam != null && (cam.transform.position - center).sqrMagnitude < NearActivity * NearActivity) near = true;
            bool trigger = false, clear = true;
            for (int i = 0; i < _rigs.Length; i++)
            {
                PlayerRig rig = _rigs[i];
                if (rig == null) continue;
                Vector3 d = rig.transform.position - center;
                if (d.sqrMagnitude < NearActivity * NearActivity) near = true;
                if (rig.IsDead) continue;
                float horizontal = d.x * d.x + d.z * d.z;
                if (horizontal < TriggerRadius * TriggerRadius && Mathf.Abs(d.y) < TriggerHeight) trigger = true;
                if (horizontal < RestoreClearRadius * RestoreClearRadius) clear = false;
            }
            _near = near;
            if (PlayerView.SceneMode == LaunchMode.Client) return;
            if (!_scattered) { if (trigger) TryScatterAuthoritatively(center); }
            else if (_scatteredFor >= RestoreDelay && clear) TryRestoreAuthoritatively();
        }

        private void IdleUpdate(float dt)
        {
            if (_idleRng == null || _idleNext.Length != rats.Length) { EnsureArrays(); ResetIdle(); }
            _idleClock += dt;
            for (int i = 0; i < rats.Length; i++)
            {
                Transform t = rats[i];
                if (t == null) continue;
                if (_idleT[i] < 0f)
                {
                    if (_idleClock < _idleNext[i]) continue;
                    _idleT[i] = 0f;
                    _idleFrom[i] = _idleYaw[i];
                    _idleTo[i] = _idleYaw[i] + Range(_idleRng, -40f, 40f);
                    _idleNext[i] = _idleClock + Range(_idleRng, 1.5f, 4f);
                }
                _idleT[i] += dt;
                float k = Mathf.Clamp01(_idleT[i] / .3f);
                float yaw = Mathf.Lerp(_idleFrom[i], _idleTo[i], k);
                Vector3 local = restPos[i];
                local.y += .01f * Mathf.Sin(k * Mathf.PI);
                t.localPosition = local;
                t.localRotation = Quaternion.Euler(0f, yaw, 0f);
                if (k >= 1f) { _idleYaw[i] = _idleTo[i]; _idleT[i] = -1f; }
            }
        }
    }
}
