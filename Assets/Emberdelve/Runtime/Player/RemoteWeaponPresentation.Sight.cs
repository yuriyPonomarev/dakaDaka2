using System.Collections.Generic;
using UnityEngine;

namespace Emberdelve.Player
{
    public sealed partial class RemoteWeaponPresentation
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Posing a body costs a third to half a millisecond, sixteen of them most of a frame. One that no camera sees (BodySight)
        // is posed with the time since its last pose, and keeps that pose on its bones in between, so it never shows the bare clip
        // for the frame a camera takes to find it. The local player's body and everything in sight are posed every frame.

        /// <summary>Seconds between the poses of a body out of sight: near a camera (its shadow may still show) and farther away.</summary>
        public const float UnseenNear = .030f, UnseenFar = .062f, UnseenNearWithin = 12f;
        /// <summary>
        /// Seconds between the poses of a body that is not drawn at all, its shadow included (CryptRoomSight). A camera that comes
        /// to draw it brings the shorter wait back in the next frame; one that sees it gets a new pose in the same frame.
        /// </summary>
        public const float Undrawn = .25f;
        private const float LookEvery = .1f, SeenFor = .5f;

        private readonly List<BonePose> _heldPose = new List<BonePose>(96);
        private readonly HashSet<Transform> _heldBones = new HashSet<Transform>();
        private GameObject _heldMain, _heldOff, _heldUtility;
        private float _sincePose, _poseDue, _nextLook, _seenUntil;
        private bool _wasInView, _unseen, _holds;
        private int _judged = -1;

        /// <summary>This frame shows the last pose again (the body is out of every camera's sight).</summary>
#endif
        public bool HoldsPose { get; private set; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// Whether this frame will show the last pose again, decided once a frame. The avatar asks before it shapes the legs,
        /// which the held pose replaces.
        /// </summary>
        internal bool WillHoldPose
        {
            get
            {
                if (_judged == Time.frameCount) return _holds;
                _judged = Time.frameCount;
                _holds = false;
                if (_rig == null) return false;
                _unseen = Unseen(out _every);
                return _holds = _unseen && _heldPose.Count > 0 && _sincePose + Time.deltaTime < Mathf.Min(_poseDue, _every)
                    && _heldMain == _mainObject && _heldOff == _offObject && _heldUtility == _utilityObject;
            }
        }
        private float _every, _pace;

        // A torch in the hand lights rooms its bearer is not drawn in, so it keeps the shorter wait.
        private bool CarriesLight => _utilityObject != null || (_main != null && _main.weaponId == HandheldTorchVisual.WeaponId);

        private bool IsShown => BodyFirstPersonView.ShowsBody(_rig) && !_rig.IsExtracted && !_rig.IsDead
            && !Level.DungeonModuleSceneAssembler.IsPositionOnRetiredFloor(transform.position);

        private void LateUpdate()
        {
            HoldsPose = false;
            if (_rig == null) return;
            float dt = Time.deltaTime;
            if (WillHoldPose)
            {
                HoldsPose = true;
                _sincePose += dt;
                UpdateBotSwing(!_rig.IsInFloorTransit);
                foreach (BonePose bone in _heldPose)
                {
                    if (bone.Bone == null) continue;
                    Remember(bone.Bone);
                    bone.Bone.localPosition = bone.Position;
                    bone.Bone.localRotation = bone.Rotation;
                }
                return;
            }
            PoseLateFrame(dt + _sincePose);
            _sincePose = 0f;
            // The first wait at a new pace differs from body to body, so that bodies lost from sight together are not posed in the
            // same frames.
            _poseDue = _unseen && (_heldPose.Count == 0 || _every != _pace) ? _every * Mathf.Repeat(GetInstanceID() * .618034f, 1f) : _every;
            _pace = _every;
            KeepPose(_unseen);
        }

        private bool Unseen(out float every)
        {
            every = UnseenFar;
            if (_rig.IsLocallyControlled || !BodySight.Knows || !IsShown) { _seenUntil = 0f; return false; }
            float now = Time.time;
            Vector3 feet = transform.position;
            bool inView = BodySight.InView(feet, out float distance);
            if (!CarriesLight && DakaDaka.CryptDemo.CryptRoomSight.HidesBody(_rig)) every = Undrawn;
            else if (distance < UnseenNearWithin) every = UnseenNear;
            if (inView && (!_wasInView || now >= _nextLook))
            {
                _nextLook = now + LookEvery;
                if (BodySight.Clear(feet)) _seenUntil = now + SeenFor;
            }
            _wasInView = inView;
            return now >= _seenUntil;
        }

        private void KeepPose(bool unseen)
        {
            _heldPose.Clear();
            if (!unseen) return;
            _heldMain = _mainObject; _heldOff = _offObject; _heldUtility = _utilityObject;
            _heldBones.Clear();
            foreach (BonePose changed in _modified)
            {
                Transform bone = changed.Bone;
                if (bone != null && _heldBones.Add(bone))
                    _heldPose.Add(new BonePose { Bone = bone, Position = bone.localPosition, Rotation = bone.localRotation });
            }
        }
#else
        internal bool WillHoldPose => false;
#endif
    }
}
