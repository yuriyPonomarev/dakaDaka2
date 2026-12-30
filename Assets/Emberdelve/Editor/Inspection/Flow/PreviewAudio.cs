#if UNITY_EDITOR || DEVELOPMENT_BUILD
using LaunchMode = Emberdelve.Components.LaunchMode;
using Emberdelve.Combat;
using Emberdelve.AI;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Items;
using Emberdelve.Player;
using UnityEngine;

namespace Emberdelve.Feedback
{
    internal sealed class PreviewAudio : IPreviewAudio
    {
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            PreviewAudioInputs.Actor = root => new PreviewActor(root);
            PreviewAudioInputs.Room = root => new PreviewRoom(root);
            SceneAudio.Preview = new PreviewAudio();
            TrainingScene.BindFootsteps = PreviewScene.BindFootsteps = Footsteps;
        }

        public void Install(GameObject root)
        {
            if (!root.GetComponent<DungeonAmbience>()) root.AddComponent<DungeonAmbience>();
            if (!root.GetComponent<WorldAudio>()) root.AddComponent<WorldAudio>();
        }

        private static void Footsteps(GameObject actor)
        {
            if (!actor.GetComponent<WorldFootsteps>()) actor.AddComponent<WorldFootsteps>();
        }

        public void BindActor(Component actor)
        {
            if (!(actor is PlayerRig player)) return;
            var actions = player.GetComponent<PlayerActionAudio>() ?? player.gameObject.AddComponent<PlayerActionAudio>();
            actions.Bind(player);
        }

        public void Mix(GameObject root, float master, float ui, Transform listener)
        {
            LocalGameAudio.MasterVolume = master;
            LocalGameAudio.UiVolume = ui;
            var spatial = root.GetComponent<WorldAudio>();
            if (spatial) spatial.Volume = master;
            WorldAudio.BindListener(listener);
        }
    }

    // Only the old editor fixtures have a PlayerRig. Never install these readers in a release raid.
    internal sealed class PreviewActor : IPreviewActor
    {
        private readonly PlayerRig _rig;
        private readonly EnemyAgent _enemy;
        private RangedCombat _ranged;
        private ConsumableChannel _channel;
        private PotionDrinkPresentation _drink;
        private RoyaleZoneBoundary _zoneBoundary;
        private System.Action<bool> _floor;

        internal PreviewActor(GameObject root)
        {
            _rig = root.GetComponent<PlayerRig>();
            _enemy = root.GetComponent<EnemyAgent>();
        }

        public Component Player => _rig;
        public bool Client => PlayerView.SceneMode == LaunchMode.Client;
        public bool Crouched => _rig && _rig.Movement && _rig.Movement.IsCrouched;
        public bool Dead => _rig && _rig.IsDead;
        public bool Audible => (!_rig || (!_rig.IsDead && _rig.IsInPlay)) &&
            (!_enemy || (!_enemy.IsDead && !_enemy.IsDormant && !_enemy.IsWaking));
        public bool CanSample => _rig && !_rig.IsDead && !_rig.IsExtracted;
        public bool Local => _rig.IsLocallyControlled;
        public bool InTransit => _rig.IsInFloorTransit;
        public uint Generation => _rig ? _rig.FloorMovementGeneration : 0;

        public bool AllowsJump()
        {
            if (!_rig || !_rig.Movement || (Client && !Local)) return true;
            _rig.Movement.CaptureStep(out var motion);
            return motion.VerticalVelocity > 0f;
        }

        public void WatchFloor(System.Action<bool> changed)
        {
            if (_rig && _floor != null) _rig.FloorMovementChanged -= OnFloorMovementChanged;
            _floor = changed;
            if (_rig && _floor != null) _rig.FloorMovementChanged += OnFloorMovementChanged;
        }

        private void OnFloorMovementChanged(PlayerRig player) => _floor?.Invoke(player.IsInFloorTransit);

        public PreviewActions ReadActions()
        {
            if (!_ranged) _ranged = _rig.GetComponent<RangedCombat>();
            if (!_channel) _channel = _rig.GetComponent<ConsumableChannel>();
            if (!_drink) _drink = _rig.GetComponent<PotionDrinkPresentation>();
            var weapon = _rig.ActiveWeapon;
            bool ranged = _ranged && weapon && weapon.IsRanged && !_rig.WeaponInputSuppressed;
            bool reloading = ranged && _ranged.IsReloading;
            return new PreviewActions
            {
                Weapon = weapon, Ranged = ranged, Reloading = reloading,
                Drawing = ranged && !reloading && !_rig.IsGuarding && _ranged.IsDrawing,
                Consuming = (_drink && _drink.IsDrinking) || (_channel && _channel.IsChanneling),
                Magazine = _ranged ? _ranged.Magazine : 0
            };
        }

        public bool? IsBandage(string utilityId)
        {
            IHeldItem item = Client ? HandheldUtilityVisual.Find(utilityId) :
                _channel && _channel.IsChanneling ? _channel.ChannelItem : _rig.Inventory?.HeldItem;
            return item != null && item.useChannelSeconds > 0f ? item.IsBandage : (bool?)null;
        }

        public void ResetZone() => _zoneBoundary = null;

        public bool? OutsideZone()
        {
            if (_zoneBoundary == null || !_zoneBoundary.isActiveAndEnabled || !_zoneBoundary.IsVisible)
            {
                _zoneBoundary = Object.FindFirstObjectByType<RoyaleZoneBoundary>();
                // Older floor curtains remain as hidden objects; choose the currently presented floor.
                if (_zoneBoundary != null && !_zoneBoundary.IsVisible)
                    foreach (var candidate in Object.FindObjectsByType<RoyaleZoneBoundary>(FindObjectsSortMode.None))
                        if (candidate.isActiveAndEnabled && candidate.IsVisible) { _zoneBoundary = candidate; break; }
            }
            if (_zoneBoundary == null || !_zoneBoundary.isActiveAndEnabled || !_zoneBoundary.IsVisible)
                return null;
            Vector3 center = _zoneBoundary.transform.position;
            Vector3 position = _rig.transform.position;
            float radius = Mathf.Abs(_zoneBoundary.transform.localScale.x);
            return new Vector2(position.x - center.x, position.z - center.z).sqrMagnitude > radius * radius;
        }

        public bool WantsDryFire()
        {
            var weapon = _rig.ActiveWeapon;
            var input = _rig.Input;
            return _rig.IsInPlay &&
                _ranged.HasAuthoritativeAmmo && _ranged.Magazine == 0 && !_rig.IsGuarding && !_rig.IsGuardStaggered &&
                (_rig.Skills == null || !_rig.Skills.SuppressPrimary) && input != null && input.GameplayInputEnabled &&
                !input.QuickWheelCaptured && !InventoryInputFocus.OwnsEscape && !input.ReloadPressed &&
                !(weapon.reloadWhileHeld && input.ReloadHeld) && !(weapon.CanRangedGuard && input.SecondaryHeld) && input.PrimaryPressed;
        }
    }

    internal sealed class PreviewRoom : IPreviewRoom
    {
        private readonly FeedbackDirector _feedback;
        private RunDirector _director;
        private PlayerRig _player;
        private System.Action _combat;

        internal PreviewRoom(GameObject root) => _feedback = root.GetComponent<FeedbackDirector>();
        public float Volume => _feedback ? _feedback.masterVolume : .7f;

        public bool Running(Component bound)
        {
            if (!_director) RunDirector.TryScene(out _director);
            _player = bound ? bound as PlayerRig : _director ? _director.Player as PlayerRig : null;
            return _player && !_player.IsDead && !_player.IsExtracted && (bound ||
                (_director.State == RunState.Running && _director.LocalPlayerState == RunState.Running));
        }

        public void Listen(System.Action combat)
        {
            _combat = combat;
            GameEvents.PlayerDamaged += OnPlayerDamaged;
            GameEvents.DamageDealt += OnDamageDealt;
            GameEvents.GuardContact += OnGuardContact;
        }

        private void OnPlayerDamaged(int playerId, DamageInfo damage)
        {
            if (IsLocal(playerId) && damage.SourceKind != EntityKind.Neutral) _combat();
        }

        private void OnDamageDealt(int playerId, HitFeedback feedback)
        {
            if (IsLocal(playerId)) _combat();
        }

        private void OnGuardContact(int playerId, Vector3 point, bool parried)
        {
            if (IsLocal(playerId)) _combat();
        }

        private bool IsLocal(int playerId) => _player != null && playerId == _player.PlayerId;

        public void StopListening()
        {
            GameEvents.PlayerDamaged -= OnPlayerDamaged;
            GameEvents.DamageDealt -= OnDamageDealt;
            GameEvents.GuardContact -= OnGuardContact;
            _combat = null;
        }

        public bool Threatened(float radius)
        {
            var player = _player;
            if (player == null) return false;
            Vector3 position = player.transform.position;
            foreach (ICombatEntity entity in CombatRegistry.All)
            {
                // Only a committed attack counts: a merely nearby enemy behind a wall must not give itself away.
                if (entity is EnemyAgent enemy && enemy != null && !enemy.IsDead && enemy.IsWindingUp &&
                    enemy.CurrentTargetCombatId == player.CombatId &&
                    (enemy.transform.position - position).sqrMagnitude <= radius * radius)
                    return true;
            }
            return false;
        }
    }
}
#endif
