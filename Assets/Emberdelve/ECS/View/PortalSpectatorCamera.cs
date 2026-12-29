#if UNITY_EDITOR || DEVELOPMENT_BUILD
using LaunchMode = Emberdelve.Components.LaunchMode;
using Emberdelve.Core;
using UnityEngine;

namespace Emberdelve.Player
{
    [DefaultExecutionOrder(20010)]
    [DisallowMultipleComponent]
    public sealed class PortalSpectatorCamera : MonoBehaviour, IPreviewSpectator
    {
        private readonly RaycastHit[] _hits = new RaycastHit[24];
        private IPreviewBody _owner;
        private Camera _camera;
        private Vector3 _localPosition;
        private Quaternion _localRotation;
        private int _cullingMask;
        private CameraClearFlags _clearFlags;
        private Color _background;
        private bool _tracking;
        private float _nextScan;
        private Component _observedMap;
        private float _nextMapSearch;
        public bool IsDeathSpectating { get; private set; }
        public bool HasLivingAllies { get; private set; }
        public IPreviewBody Target { get; private set; }
        public IPreviewBody VisibleTarget { get; private set; }
        public int TargetCount { get; private set; }

        public static bool HasLivingAlly(IPreviewBody owner)
        {
            if (owner?.Actor() == null || owner.RoyaleFloor == 0) return false;
            foreach (var candidate in PreviewScene.Players())
                if (IsLivingAlly(owner, candidate)) return true;
            return false;
        }

        public bool WatchAfterDeath(IPreviewBody rig)
        {
            if (rig?.Actor() == null || !rig.IsLocallyControlled || !HasLivingAlly(rig)) return false;
            IsDeathSpectating = true;
            Refresh(rig);
            if (_tracking) { SelectTarget(false); return true; }
            IsDeathSpectating = false;
            return false;
        }

        public void StopWatchingAfterDeath()
        {
            if (!IsDeathSpectating) return;
            IsDeathSpectating = false;
            Refresh(_owner);
        }

        public void Refresh(IPreviewBody rig)
        {
            if (rig?.Actor() == null || !rig.IsLocallyControlled || (!rig.IsPortalSpectating && !IsDeathSpectating))
            {
                Restore();
                enabled = false;
                return;
            }
            _owner = rig;
            if (_tracking) return;
            foreach (var camera in rig.Actor().GetComponentsInChildren<Camera>())
                if (camera.enabled && camera.CompareTag("MainCamera")) { _camera = camera; break; }
            if (_camera == null) return;
            _localPosition = _camera.transform.localPosition;
            _localRotation = _camera.transform.localRotation;
            _cullingMask = _camera.cullingMask;
            _clearFlags = _camera.clearFlags;
            _background = _camera.backgroundColor;
            _nextScan = 0;
            _nextMapSearch = 0;
            _tracking = true;
            enabled = true;
        }

        private void LateUpdate()
        {
            if (!_tracking || _camera == null || _owner?.Actor() == null || (!_owner.IsPortalSpectating && !IsDeathSpectating))
            { Restore(); enabled = false; return; }
            bool cycle = PreviewScene.CycleTarget();
            if (cycle || (VisibleTarget != null && !Eligible(VisibleTarget)) || Time.unscaledTime >= _nextScan)
                SelectTarget(cycle);

            bool visible = Eligible(Target) && HasTargetMap(Target);
            VisibleTarget = visible ? Target : null;
            _camera.cullingMask = visible ? _cullingMask : 0;
            _camera.clearFlags = visible ? _clearFlags : CameraClearFlags.SolidColor;
            _camera.backgroundColor = visible ? _background : new Color(.045f, .04f, .035f);
            if (!visible) return;

            Transform followed = Target.Actor().transform;
            Vector3 focus = followed.position + Vector3.up * 1.45f;
            Vector3 offset = Vector3.up * .9f - followed.forward * 3.8f + followed.right * .65f;
            Vector3 direction = offset.normalized;
            float distance = offset.magnitude;
            int hits = Physics.SphereCastNonAlloc(focus, .18f, direction, _hits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
                if (_hits[i].collider != null && _hits[i].collider.GetComponentInParent<IPreviewBody>() == null)
                    distance = Mathf.Min(distance, Mathf.Max(.12f, _hits[i].distance - .12f));
            _camera.transform.SetPositionAndRotation(focus + direction * distance, Quaternion.LookRotation(-direction));
        }

        private void SelectTarget(bool cycle)
        {
            _nextScan = Time.unscaledTime + .25f;
            IPreviewBody first = null, next = null;
            int currentId = Target?.Actor() != null ? Target.PlayerId : -1;
            TargetCount = 0;
            HasLivingAllies = false;
            foreach (var candidate in PreviewScene.Players())
            {
                if (!IsLivingAlly(_owner, candidate)) continue;
                HasLivingAllies = true;
                if (!Eligible(candidate)) continue;
                TargetCount++;
                int id = candidate.PlayerId;
                if (first == null || id < first.PlayerId) first = candidate;
                if (id > currentId && (next == null || id < next.PlayerId)) next = candidate;
            }
            if (cycle || !Eligible(Target))
            {
                if (first != null || !IsDeathSpectating || !IsLivingAlly(_owner, Target)) Target = next != null ? next : first;
            }
        }

        private bool Eligible(IPreviewBody candidate) => IsLivingAlly(_owner, candidate) && candidate.IsInPlay
            && (IsDeathSpectating || candidate.RoyaleFloor == _owner.RoyaleFloor);

        private static bool IsLivingAlly(IPreviewBody owner, IPreviewBody candidate) => candidate?.Actor() != null && candidate != owner
            && candidate.PartyId == owner.PartyId && candidate.RoyaleFloor > 0 && !candidate.IsDead && !candidate.IsExtracted;

        private bool HasTargetMap(IPreviewBody target)
        {
            if (!IsDeathSpectating || PreviewScene.ReadMode() != LaunchMode.Client) return true;
            var position = target.Actor().transform.position;
            bool Contains(Component map) => PreviewScene.ContainsPlayer(position, map);
            if (Contains(_observedMap)) return true;
            if (Time.unscaledTime < _nextMapSearch) return false;
            _nextMapSearch = Time.unscaledTime + .25f;
            foreach (var map in PreviewScene.Floors())
                if (Contains(map)) { _observedMap = map; return true; }
            return false;
        }

        private void OnDisable() => Restore();

        private void Restore()
        {
            if (_tracking && _camera != null)
            {
                _camera.transform.SetLocalPositionAndRotation(_localPosition, _localRotation);
                _camera.cullingMask = _cullingMask;
                _camera.clearFlags = _clearFlags;
                _camera.backgroundColor = _background;
            }
            _tracking = false;
            _observedMap = null;
            Target = null;
            VisibleTarget = null;
            TargetCount = 0;
            HasLivingAllies = false;
        }
    }
}
#endif
