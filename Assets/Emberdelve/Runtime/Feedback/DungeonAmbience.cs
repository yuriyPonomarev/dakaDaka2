using UnityEngine;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Flow;

namespace Emberdelve.Feedback
{
    /// <summary>
    /// Raid music and room acoustics. Two equally long loops (exploration and combat) start on the same DSP
    /// clock and stay sample-locked; <see cref="CombatMusicBlend"/> cross-fades them from local combat facts.
    /// Actual overhead geometry distinguishes open ruins from covered rooms, including rotated modules.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DungeonAmbience : MonoBehaviour
    {
        public const string ClipResource = "Emberdelve/Audio/DungeonSynthExplore";
        public const string CombatClipResource = "Emberdelve/Audio/DungeonSynthCombat";
        /// <summary>An enemy winding up an attack on the local player this close counts as a fight.</summary>
        public const float EngageRadius = 15f;

        private Emberdelve.Player.PlayerRig _boundPlayer;
        public void BindPlayer(Emberdelve.Player.PlayerRig player) => _boundPlayer = player;
        private AudioSource _ambience;
        private AudioSource _combat;
        private AudioReverbZone _room;
        private RunDirector _director;
        private FeedbackDirector _feedback;
        private Emberdelve.Player.PlayerRig _player;
        private readonly CombatMusicBlend _blend = new CombatMusicBlend();
        private int _mask;
        private float _nextProbe;
        private float _nextEnemyScan;
        private float _target;
        private float _level;
        private bool _covered;
        private bool _started;
        private bool _combatFact;
        private AudioListener _listener;

        /// <summary>Current exploration/combat balance (0..1), for HUD debugging and tests.</summary>
        public float CombatMix => _blend.Mix;

        private void Awake()
        {
            _feedback = GetComponent<FeedbackDirector>();
            _mask = LayerMask.GetMask(GameConfig.LevelLayerName);
            _ambience = CreateLoop(ClipResource);
            _combat = CreateLoop(CombatClipResource);
            if (_ambience.clip != null && _combat.clip != null && _ambience.clip.samples != _combat.clip.samples)
                Debug.LogError("[DungeonAmbience] Exploration and combat loops differ in length; they cannot stay in sync.", this);
            var zone = new GameObject("ListenerRoomReverb");
            zone.transform.SetParent(transform, false);
            _room = zone.AddComponent<AudioReverbZone>();
            _room.minDistance = 1f;
            _room.maxDistance = 2f;
            _room.reverbPreset = AudioReverbPreset.Off;
        }

        private AudioSource CreateLoop(string resource)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.clip = Resources.Load<AudioClip>(resource);
            if (source.clip == null) Debug.LogError("[DungeonAmbience] Missing music clip: " + resource, this);
            source.volume = 0f;
            source.spatialBlend = 0f;
            source.reverbZoneMix = 0f;
            return source;
        }

        private void OnEnable()
        {
            GameEvents.PlayerDamaged += OnPlayerDamaged;
            GameEvents.DamageDealt += OnDamageDealt;
            GameEvents.GuardContact += OnGuardContact;
        }

        private void OnPlayerDamaged(int playerId, DamageInfo damage)
        {
            if (IsLocal(playerId) && damage.SourceKind != EntityKind.Neutral) _combatFact = true;
        }

        private void OnDamageDealt(int playerId, HitFeedback feedback)
        {
            if (IsLocal(playerId)) _combatFact = true;
        }

        private void OnGuardContact(int playerId, Vector3 point, bool parried)
        {
            if (IsLocal(playerId)) _combatFact = true;
        }

        private bool IsLocal(int playerId) => _player != null && playerId == _player.PlayerId;

        private void Update()
        {
            if (_director == null) GameServices.TryGet<RunDirector>(out _director);
            var player = _boundPlayer != null ? _boundPlayer : _director != null ? _director.Player : null;
            _player = player;
            bool running = player != null && !player.IsDead && !player.IsExtracted && (_boundPlayer != null ||
                (_director.State == RunState.Running && _director.LocalPlayerState == RunState.Running));
            // Room acoustics follow the actual listening camera, including spectating after death.
            if (Time.unscaledTime >= _nextProbe)
            {
                _nextProbe = Time.unscaledTime + .35f;
                _listener = null;
                foreach (var candidate in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                    if (candidate.isActiveAndEnabled) { _listener = candidate; break; }
                _covered = _listener != null && Physics.Raycast(_listener.transform.position, Vector3.up, 14f,
                    _mask, QueryTriggerInteraction.Ignore);
                if (_covered && _room.reverbPreset != AudioReverbPreset.User)
                {
                    _room.reverbPreset = AudioReverbPreset.StoneCorridor;
                    _room.reverbPreset = AudioReverbPreset.User;
                    // A short stone-room tail keeps transients readable instead of washing every step in a cavern echo.
                    _room.decayTime = 1.05f;
                    _room.decayHFRatio = .55f;
                    _room.reflectionsDelay = .012f;
                    _room.reverbDelay = .025f;
                }
                else if (!_covered) _room.reverbPreset = AudioReverbPreset.Off;
                KeepLoopsLocked();
            }
            if (_listener != null && _listener.isActiveAndEnabled) _room.transform.position = _listener.transform.position;

            if (running && Time.unscaledTime >= _nextEnemyScan)
            {
                _nextEnemyScan = Time.unscaledTime + .25f;
                if (EnemyWindingUpOn(player)) _combatFact = true;
            }
            _blend.Advance(Time.unscaledDeltaTime, running && _combatFact);
            _combatFact = false;

            _target = running ? (_covered ? .29f : .42f) * (_feedback != null ? _feedback.masterVolume : .7f) : 0f;
            if (running && !_started && _ambience.clip != null)
            {
                // One DSP start time for both loops: they stay sample-locked, so the cross-fade never smears the beat.
                double start = AudioSettings.dspTime + .1;
                _ambience.PlayScheduled(start);
                if (_combat.clip != null) _combat.PlayScheduled(start);
                _started = true;
            }
            _level = Mathf.MoveTowards(_level, _target, Time.unscaledDeltaTime * .25f);
            _ambience.volume = _level * _blend.ExplorationGain;
            _combat.volume = _level * _blend.CombatGain;
            if (!running && _level == 0f && _started) StopLoops();
        }

        private static bool EnemyWindingUpOn(Emberdelve.Player.PlayerRig player)
        {
            if (player == null) return false;
            Vector3 position = player.transform.position;
            foreach (ICombatEntity entity in CombatRegistry.All)
            {
                // Only a committed attack counts: a merely nearby enemy behind a wall must not give itself away.
                if (entity is EnemyAgent enemy && enemy != null && !enemy.IsDead && enemy.IsWindingUp &&
                    enemy.CurrentTargetCombatId == player.CombatId &&
                    (enemy.transform.position - position).sqrMagnitude <= EngageRadius * EngageRadius)
                    return true;
            }
            return false;
        }

        private void KeepLoopsLocked()
        {
            // Re-align only while the combat loop is silent, so a correction is never audible.
            if (!_started || _combat.clip == null || _ambience.clip == null || !_ambience.isPlaying || !_combat.isPlaying) return;
            if (_combat.clip.samples != _ambience.clip.samples || _combat.volume > .001f) return;
            int drift = Mathf.Abs(_combat.timeSamples - _ambience.timeSamples);
            if (drift > 2400 && drift < _ambience.clip.samples - 2400) _combat.timeSamples = _ambience.timeSamples;
        }

        private void StopLoops()
        {
            _ambience.Stop();
            _combat.Stop();
            _started = false;
            _blend.Reset();
        }

        private void OnDisable()
        {
            GameEvents.PlayerDamaged -= OnPlayerDamaged;
            GameEvents.DamageDealt -= OnDamageDealt;
            GameEvents.GuardContact -= OnGuardContact;
            if (_ambience != null && _combat != null) StopLoops();
            _level = 0f;
            if (_ambience != null) _ambience.volume = 0f;
            if (_combat != null) _combat.volume = 0f;
            if (_room != null) _room.reverbPreset = AudioReverbPreset.Off;
        }

        private void OnDestroy()
        {
            // The resource clips are shared. Only the components created by this instance are owned here.
            if (_ambience != null) Destroy(_ambience);
            if (_combat != null) Destroy(_combat);
            if (_room != null) Destroy(_room.gameObject);
        }
    }
}
