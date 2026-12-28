using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.Feedback
{
    /// <summary>Bounded owner/UI voices, including lobby and paused menus. Imported clips remain shared.</summary>
    public sealed class LocalGameAudio : MonoBehaviour
    {
        private static LocalGameAudio _instance;
        private readonly AudioSource[] _voices = new AudioSource[8];
        // What each voice last started, and its fade-out when a later cue chokes it (start < 0: not fading).
        private readonly WorldSound[] _voiceCue = new WorldSound[8];
        private readonly float[] _fadeStart = new float[8];
        private readonly float[] _fadeSeconds = new float[8];
        private readonly float[] _fadeFrom = new float[8];
        private readonly float[] _lastCue = new float[System.Enum.GetValues(typeof(WorldSound)).Length];
        private AudioListener _fallbackListener;
        private float _nextListenerCheck;
        private int _next;
        public static float MasterVolume { get; set; } = .7f;
        public static float UiVolume { get; set; } = .55f;
        public int PlayedCount { get; private set; }

        public static void Play(WorldSound cue, float gain, float pitch) => PlayChoking(cue, gain, pitch, null, 0f);

        /// <summary>
        /// Plays a cue and fades out, over <paramref name="fadeSeconds"/>, every still-sounding cue that <paramref name="chokes"/>
        /// selects, so a run of related cues (loot finds one after another) never piles up into a wash.
        /// </summary>
        public static void PlayChoking(WorldSound cue, float gain, float pitch, System.Predicate<WorldSound> chokes, float fadeSeconds)
        {
            if (!Application.isPlaying || (Application.isBatchMode &&
                SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)) return;
            bool ui = cue >= WorldSound.UiHover && cue <= WorldSound.ItemMove;
            if (!ui && cue != WorldSound.Death && cue != WorldSound.Extract && cue != WorldSound.Fail && Time.timeScale <= 0f) return;
            if (_instance == null)
            {
                var root = new GameObject("LocalGameAudio");
                DontDestroyOnLoad(root);
                _instance = root.AddComponent<LocalGameAudio>();
            }
            if (chokes != null) _instance.Choke(chokes, fadeSeconds);
            _instance.Emit(cue, gain, pitch, ui);
        }

        private void Awake()
        {
            _instance = this;
            for (int i = 0; i < _lastCue.Length; i++) _lastCue[i] = -10f;
            for (int i = 0; i < _voices.Length; i++)
            {
                var voice = new GameObject("LocalVoice" + i); voice.transform.SetParent(transform, false);
                var source = voice.AddComponent<AudioSource>();
                source.playOnAwake = false; source.spatialBlend = 0; source.reverbZoneMix = 0;
                source.ignoreListenerPause = true;
                _voices[i] = source;
                _fadeStart[i] = -1f;
            }
            SceneManager.sceneLoaded += SceneLoaded;
            RefreshListener();
        }
        private void SceneLoaded(Scene scene, LoadSceneMode mode) => RefreshListener();
        private void Update()
        {
            UpdateFades();
            if (Time.unscaledTime < _nextListenerCheck) return;
            _nextListenerCheck = Time.unscaledTime + .3f;
            RefreshListener();
        }
        private void RefreshListener()
        {
            bool other = SceneManager.GetActiveScene().name != "Lobby";
            foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                if (listener != _fallbackListener && listener.isActiveAndEnabled) { other = true; break; }
            if (!other && _fallbackListener == null) _fallbackListener = gameObject.AddComponent<AudioListener>();
            if (_fallbackListener != null) _fallbackListener.enabled = !other;
        }
        private void Choke(System.Predicate<WorldSound> chokes, float fadeSeconds)
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                AudioSource source = _voices[i];
                if (source == null || !source.isPlaying || _fadeStart[i] >= 0f || !chokes(_voiceCue[i])) continue;
                if (!(fadeSeconds > 0f)) { source.Stop(); continue; }
                _fadeStart[i] = Time.unscaledTime;
                _fadeSeconds[i] = fadeSeconds;
                _fadeFrom[i] = source.volume;
            }
        }
        private void UpdateFades()
        {
            for (int i = 0; i < _voices.Length; i++)
            {
                if (_fadeStart[i] < 0f) continue;
                AudioSource source = _voices[i];
                float k = (Time.unscaledTime - _fadeStart[i]) / _fadeSeconds[i];
                if (source == null || !source.isPlaying || k >= 1f)
                {
                    if (source != null) source.Stop();
                    _fadeStart[i] = -1f;
                    continue;
                }
                source.volume = _fadeFrom[i] * (1f - k) * (1f - k);
            }
        }
        private void Emit(WorldSound cue, float gain, float pitch, bool ui)
        {
            int id = (int)cue;
            if (id < 0 || id >= _lastCue.Length || !float.IsFinite(gain) || !float.IsFinite(pitch)) return;
            float cooldown = cue == WorldSound.UiHover ? .09f : .045f;
            if (Time.unscaledTime - _lastCue[id] < cooldown) return;
            AudioClip clip = GameSoundBank.Next(cue);
            if (clip == null) return;
            _lastCue[id] = Time.unscaledTime;
            int index = _next;
            for (int i = 0; i < _voices.Length; i++)
            { int slot = (_next + i) % _voices.Length; if (!_voices[slot].isPlaying) { index = slot; break; } }
            _next = (index + 1) % _voices.Length;
            AudioSource source = _voices[index];
            source.Stop(); source.clip = clip; source.pitch = Mathf.Clamp(pitch, .8f, 1.2f);
            source.volume = Mathf.Clamp01(gain) * Mathf.Clamp01(MasterVolume) * (ui ? Mathf.Clamp01(UiVolume) : 1f);
            _voiceCue[index] = cue;
            _fadeStart[index] = -1f;
            source.Play(); PlayedCount++;
        }
        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            if (_instance == this) _instance = null;
        }
    }
}
