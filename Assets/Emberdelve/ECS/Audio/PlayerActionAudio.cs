#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;

namespace Emberdelve.Feedback
{
    /// <summary>Actor foley from observed action edges. Never starts or completes a gameplay action.</summary>
    [DisallowMultipleComponent]
    public sealed class PlayerActionAudio : MonoBehaviour
    {
        private IPreviewActor _actor;
        private Object _weapon;
        private bool _subscribed, _seeded, _drawing, _reloading, _consuming, _inTransit, _floorChanged;
        private bool _sawTransitEntry;
        private uint _floorGeneration;
        private int _reloadStartMagazine;
        private float _nextDryFire, _nextPortal;
        private bool _zoneSeeded;
        private float _nextZoneSample, _nextZoneWarning;
        private bool _hasReplicatedActions, _replicatedDrawing, _replicatedReloading, _replicatedConsuming;
        private string _replicatedWeaponId, _replicatedUtilityId, _sampledWeaponId;

        public void Bind(Component rig)
        {
            if (_actor?.Player == rig && _subscribed) return;
            Unsubscribe();
            _actor = PreviewAudioInputs.Actor(rig ? rig.gameObject : gameObject);
            _seeded = false;
            _hasReplicatedActions = false;
            if (_actor.Player && isActiveAndEnabled)
            {
                _actor.WatchFloor(OnFloorMovementChanged);
                _subscribed = true;
            }
        }

        private void OnEnable() => Bind(_actor?.Player);
        private void OnDisable() { Unsubscribe(); _seeded = false; }

        private void Unsubscribe()
        {
            if (_subscribed) _actor.WatchFloor(null);
            _subscribed = false;
            _floorChanged = false;
            _sawTransitEntry = false;
        }

        private void OnFloorMovementChanged(bool inTransit)
        {
            _floorChanged = true;
            _sawTransitEntry |= inTransit;
        }

        /// <summary>Client presentation only. Owners and observers share one sampler, so neither also emits from its local simulation.</summary>
        public void ApplyReplicatedActionState(bool valid, string weaponId, string utilityId,
            bool drawing, bool reloading, bool consuming)
        {
            if (_actor == null || !_actor.Client) return;
            _hasReplicatedActions = valid;
            if (!valid) { _seeded = false; return; }
            _replicatedWeaponId = weaponId;
            _replicatedUtilityId = utilityId;
            _replicatedDrawing = drawing;
            _replicatedReloading = reloading;
            _replicatedConsuming = consuming;
        }

        private void LateUpdate()
        {
            if (_actor == null || !_actor.CanSample || Time.timeScale <= 0f || (_actor.Client && !_hasReplicatedActions))
            { _seeded = false; return; }
            var sample = _actor.ReadActions();
            var weapon = sample.Weapon;
            bool ranged = sample.Ranged;
            bool reloading = _actor.Client ? _replicatedReloading : sample.Reloading;
            bool drawing = _actor.Client ? _replicatedDrawing : sample.Drawing;
            bool consuming = _actor.Client ? _replicatedConsuming : sample.Consuming;
            int magazine = sample.Magazine;
            bool floorChanged = _floorChanged || _floorGeneration != _actor.Generation || _inTransit != _actor.InTransit;
            if (_actor.Local && _seeded && floorChanged)
            {
                bool entered = _sawTransitEntry || (!_inTransit && _actor.InTransit);
                bool transferBetweenSamples = !_inTransit && !_actor.InTransit && _floorGeneration != _actor.Generation;
                // One cue at entry. Arrival does not repeat it; a whole transfer between snapshots is still audible.
                if ((entered || transferBetweenSamples) && Time.unscaledTime >= _nextPortal)
                {
                    _nextPortal = Time.unscaledTime + 1f;
                    WorldAudio.PlayLocal(WorldSound.Portal, .6f);
                }
            }
            bool weaponChanged = _actor.Client ? _sampledWeaponId != _replicatedWeaponId : _weapon != weapon;
            if (_seeded && weaponChanged && !floorChanged && !_actor.InTransit && !_actor.Local)
                PlayActor(WorldSound.Equip, .5f);
            if (!_seeded || floorChanged || weaponChanged || _actor.InTransit)
            {
                Capture(weapon, drawing, reloading, consuming, magazine);
                return;
            }

            if (drawing && !_drawing) PlayActor(WorldSound.Draw, .55f);
            if (reloading && !_reloading)
            {
                _reloadStartMagazine = magazine;
                PlayActor(WorldSound.Reload, .6f);
            }
            // Cancellation also clears IsReloading. Only an observed ammunition commit earns the latch sound.
            if (_reloading && !reloading && ranged && magazine > _reloadStartMagazine &&
                (!_actor.Client || _actor.Local))
                PlayActor(WorldSound.Equip, .4f);
            if (consuming && !_consuming)
            {
                // Missing utility identity stays silent until a known use starts.
                bool? bandage = _actor.IsBandage(_replicatedUtilityId);
                if (bandage.HasValue) PlayActor(bandage.Value ? WorldSound.Bandage : WorldSound.Potion, .55f);
            }
            if (_actor.Local && ranged && !drawing && !reloading && !consuming &&
                _actor.WantsDryFire() && Time.unscaledTime >= _nextDryFire)
            {
                _nextDryFire = Time.unscaledTime + .2f;
                PlayActor(WorldSound.DryFire, .5f);
            }
            _drawing = drawing;
            _reloading = reloading;
            _consuming = consuming;
            if (_actor.Local) SampleZoneWarning();
        }

        private void PlayActor(WorldSound sound, float gain) =>
            WorldAudio.PlayAttached(sound, _actor.Player.transform, Vector3.up * 1.2f, gain);

        private void SampleZoneWarning()
        {
            if (Time.unscaledTime < _nextZoneSample) return;
            _nextZoneSample = Time.unscaledTime + .5f;
            bool? state = _actor.OutsideZone();
            if (!state.HasValue) { _zoneSeeded = false; return; }
            bool outside = state.Value;
            if (!_zoneSeeded)
            {
                _zoneSeeded = true;
                _nextZoneWarning = Time.unscaledTime + (outside ? 8f : 0f);
                return;
            }
            if (!outside || Time.unscaledTime < _nextZoneWarning) return;
            _nextZoneWarning = Time.unscaledTime + 8f;
            WorldAudio.PlayLocal(WorldSound.ZoneWarning, .6f);
        }

        private void Capture(Object weapon, bool drawing, bool reloading, bool consuming, int magazine)
        {
            _weapon = weapon;
            _sampledWeaponId = _replicatedWeaponId;
            _drawing = drawing;
            _reloading = reloading;
            _consuming = consuming;
            _reloadStartMagazine = magazine;
            _floorGeneration = _actor.Generation;
            _inTransit = _actor.InTransit;
            _floorChanged = false;
            _sawTransitEntry = false;
            _zoneSeeded = false;
            _actor.ResetZone();
            _seeded = true;
        }
    }
}
#endif
