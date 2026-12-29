#if UNITY_EDITOR || DEVELOPMENT_BUILD
using LaunchMode = Emberdelve.Components.LaunchMode;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Player;

namespace Emberdelve.Feedback
{
    /// <summary>
    /// Listens to gameplay facts and turns them into sound and world flashes. It never inspects
    /// combat state to decide what happened, so the same feedback works unchanged once a server
    /// starts raising those facts from replicated state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FeedbackDirector : MonoBehaviour
    {
        private static readonly Color BlockFlashColor = new Color(0.55f, 0.75f, 1f);

        [Header("Levels")]
        [Range(0f, 1f)] public float masterVolume = 0.7f;
        [Range(0f, 1f)] public float uiVolume = 0.55f;

        [Header("Flash sizes")]
        public float hitFlashSize = 0.16f;
        public float blockFlashSize = 0.22f;

        private WeaponData _lastWeapon;
        private bool _weaponSeeded;
        private bool _weaponDirty;

        private PlayerRig _player;
        private MeleeCombat _melee;
        private WallStopFeedback _wallFeedback;
        private bool _subscribedToPlayer;
        private AudioListener _audioListener;
        private float _nextListenerSearch;
        private CombatReactionKind _lastReaction;
        private float _lastReactionRemaining;

        private void Awake()
        {
            if (GetComponent<DungeonAmbience>() == null) gameObject.AddComponent<DungeonAmbience>();
            if (GetComponent<WorldAudio>() == null) gameObject.AddComponent<WorldAudio>();

        }

        private void OnEnable()
        {
            GameEvents.DamageDealt += OnDamageDealt;
            GameEvents.PlayerDamaged += OnPlayerDamaged;
            GameEvents.GuardContact += OnGuardContact;
            GameEvents.ItemCollected += OnItemCollected;
            GameEvents.ActiveWeaponChanged += OnActiveWeaponChanged;
            GameEvents.RunEnded += OnRunEnded;
            GameEvents.SkillCastRejected += OnSkillRejected;
        }

        private void OnDisable()
        {
            GameEvents.DamageDealt -= OnDamageDealt;
            GameEvents.PlayerDamaged -= OnPlayerDamaged;
            GameEvents.GuardContact -= OnGuardContact;
            GameEvents.ItemCollected -= OnItemCollected;
            GameEvents.ActiveWeaponChanged -= OnActiveWeaponChanged;
            GameEvents.RunEnded -= OnRunEnded;
            GameEvents.SkillCastRejected -= OnSkillRejected;
            UnhookPlayer();
        }

        private void Update()
        {
            LocalGameAudio.MasterVolume = masterVolume;
            LocalGameAudio.UiVolume = uiVolume;
            var worldAudio = GetComponent<WorldAudio>();
            if (worldAudio != null) worldAudio.Volume = masterVolume;
            BindActiveListener();
            PlayReactionCue();
            if (_subscribedToPlayer && _player == null) UnhookPlayer();
            if (_subscribedToPlayer) return;
            if (Emberdelve.Flow.RunDirector.TryScene(out RunDirector director)) HookPlayer(director.Player);
        }

        public void BindPlayer(PlayerRig player)
        {
            if (_player == player && _subscribedToPlayer) return;
            UnhookPlayer();
            HookPlayer(player);
            _nextListenerSearch = 0f;
        }

        private void BindActiveListener()
        {
            // Spectating moves the real camera independently of the owner's aim transform.
            // Keep that listener cached; search only on invalidation or a bounded camera refresh.
            bool valid = _audioListener != null && _audioListener.isActiveAndEnabled;
            if (Time.unscaledTime >= _nextListenerSearch || (!valid && _audioListener != null))
            {
                _nextListenerSearch = Time.unscaledTime + .5f;
                _audioListener = null;
                Camera camera = Camera.main;
                if (camera != null && camera.isActiveAndEnabled && camera.TryGetComponent(out AudioListener candidate) &&
                    candidate.isActiveAndEnabled) _audioListener = candidate;
                if (_audioListener == null)
                    foreach (AudioListener listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None))
                        if (listener.isActiveAndEnabled) { _audioListener = listener; break; }
            }
            WorldAudio.BindListener(_audioListener != null && _audioListener.isActiveAndEnabled ? _audioListener.transform : null);
        }

        private void HookPlayer(PlayerRig player)
        {
            if (player == null || _subscribedToPlayer) return;

            _player = player;
            var actionAudio = player.GetComponent<PlayerActionAudio>();
            if (actionAudio == null) actionAudio = player.gameObject.AddComponent<PlayerActionAudio>();
            actionAudio.Bind(player);
            _melee = player.GetComponent<MeleeCombat>();

            if (_melee != null)
            {

                _melee.WallStopped += OnMeleeWallStopped;
            }

            // B2: wall-stop spark and camera kick for the local player's own swings (visual only).
            if (_wallFeedback == null) _wallFeedback = gameObject.AddComponent<WallStopFeedback>();
            _wallFeedback.Configure(player.Look != null ? player.Look.AimTransform : null);

            _subscribedToPlayer = true;
        }

        private void UnhookPlayer()
        {
            if (!_subscribedToPlayer) return;

            if (_melee != null)
            {

                _melee.WallStopped -= OnMeleeWallStopped;
            }

            _subscribedToPlayer = false;
            _player = null; _melee = null; _weaponSeeded = false;
        }



        private void OnMeleeWallStopped(MeleeSwingStatus status)
        {
            if (_wallFeedback != null) _wallFeedback.Play(status);
            WorldAudio.Play(WorldSound.Metal, _player != null ? _player.AimOrigin : transform.position, .65f);
        }

        private void OnDamageDealt(int playerId, HitFeedback feedback)
        {
            if (!PlayerView.Shows(playerId) || (feedback.Blocked && feedback.Damage == 0f)) return;
            if (feedback.Blocked)
            {

                ImpactFlash.Spawn(feedback.Point, BlockFlashColor, blockFlashSize, source: playerId);
            }
            else
            {

                Color color = feedback.TargetKind == EntityKind.Enemy
                    ? new Color(1f, 0.85f, 0.45f)
                    : new Color(1f, 0.4f, 0.35f);
                ImpactFlash.Spawn(feedback.Point, color, hitFlashSize, source: playerId);
            }
        }

        private void OnPlayerDamaged(int playerId, DamageInfo info)
        {
            if (!float.IsFinite(info.Amount) || info.Amount <= 0f) return;
            // Client hit reports supply their own deduplicated voice; authority events cover all nearby actors.
            PlayerRig actor = ResolveActor(playerId);
            if (PlayerView.SceneMode != LaunchMode.Client && actor != null && !actor.IsDead && actor.Health != null && actor.Health.CurrentHealth > 0f)
                WorldAudio.PlayAttached(WorldSound.Hurt, actor.transform, Vector3.up * 1.4f, .65f);
            ImpactFlash.Spawn(info.Point, new Color(1f, 0.3f, 0.25f), info.Blocked ? blockFlashSize : hitFlashSize, source: info.SourceCombatId);
        }

        /// <summary>
        /// The local player hears its own reaction start: a parried attack rings its weapon (the contact itself is already heard at
        /// the defender's blade), a broken guard cracks. A held hit has its sound at the contact point. A new reaction is one whose
        /// kind changed or whose remaining time jumped up (the same kind started again).
        /// </summary>
        private void PlayReactionCue()
        {
            CombatReactionState state = _player != null && _player.IsLocallyControlled ? _player.CombatReaction : CombatReactionState.None;
            bool started = state.IsActive && (state.Kind != _lastReaction || state.Remaining > _lastReactionRemaining + 0.05f);
            _lastReaction = state.Kind;
            _lastReactionRemaining = state.Remaining;
            if (!started) return;
            // The view takes a short kick with the sound: up and back for a parried weapon, down for a broken guard, a nudge for a heavy block.
            CameraKick kick = _wallFeedback != null ? _wallFeedback.Kick : null;
            if (state.Kind == CombatReactionKind.Deflected)
            {
                WorldAudio.PlayLocal(WorldSound.Parry, 0.75f, 0.82f);
                if (kick != null) kick.Impulse(-2.2f, new Vector3(0f, 0.01f, -0.04f));
            }
            else if (state.Kind == CombatReactionKind.GuardBroken)
            {
                WorldAudio.PlayLocal(WorldSound.ShieldBreak, 0.8f);
                if (kick != null) kick.Impulse(2.5f, new Vector3(0f, -0.02f, -0.03f));
            }
            else if (state.Kind == CombatReactionKind.BlockHeavy && kick != null) kick.Impulse(-1.2f, new Vector3(0f, 0f, -0.03f));
        }

        private void OnGuardContact(int playerId, Vector3 point, bool parried) => PlayGuardContact(point, parried, blockFlashSize, playerId);

        public static void PlayGuardContact(Vector3 point, bool parried, float size = .22f, int source = 0)
        {
            WorldAudio.Play(parried ? WorldSound.Parry : WorldSound.Metal, point, source: source);
            if (parried) ImpactFlash.SpawnParry(point, size, source);
            else ImpactFlash.Spawn(point, BlockFlashColor, size, source: source);
        }

        private void OnItemCollected(int playerId, ItemData item, int totalCollected)
        {
            PlayerRig actor = ResolveActor(playerId);
            if (actor == null) return;
            WorldAudio.PlayAttached(item != null && item.kind == ItemKind.Currency ? WorldSound.Coins : WorldSound.Pickup,
                actor.transform, Vector3.up * 1.2f, .6f);
        }

        private PlayerRig ResolveActor(int playerId)
        {
            if (_player != null && _player.PlayerId == playerId) return _player;
            if (CombatRegistry.TryGet(playerId, out ICombatEntity entity) && entity is PlayerRig actor && actor.PlayerId == playerId)
                return actor;
            if (Emberdelve.Flow.RunDirector.TryScene(out var director) && director.TryGetSession(playerId, out var session))
                return session.Rig;
            return null;
        }

        private void OnActiveWeaponChanged(int playerId, WeaponData weapon)
        {
            if (PlayerView.Shows(playerId)) _weaponDirty = true;
        }

        private void LateUpdate()
        {
            if (!_weaponDirty || _player == null) return;
            _weaponDirty = false;
            // Snapshot restores briefly remove/reapply hands. Compare their final state, not those transient callbacks.
            WeaponData weapon = _player.ActiveWeapon;
            bool changed = _weaponSeeded && _lastWeapon != weapon;
            _weaponSeeded = true; _lastWeapon = weapon;
            if (changed) WorldAudio.PlayAttached(WorldSound.Equip, _player.transform, Vector3.up * 1.2f, .5f);
        }

        private void OnSkillRejected(int playerId, SkillSnapshot skill, string reason)
        { if (PlayerView.Shows(playerId)) WorldAudio.PlayLocal(WorldSound.UiError, .5f); }

        private void OnRunEnded(int playerId, RunResult result)
        {
            if (!PlayerView.Shows(playerId)) return;
            if (result.Outcome == RunState.Extracted) WorldAudio.PlayLocal(WorldSound.Extract, .8f);
            // Death is an actor sound from the observed life-state edge, including observers and environmental deaths.
            else if (result.Outcome != RunState.Dead) WorldAudio.PlayLocal(WorldSound.Fail, .8f);
        }

    }
}
#endif
