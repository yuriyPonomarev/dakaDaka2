#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using Emberdelve.Data;
using static UnityEngine.Object;

namespace Emberdelve.Player
{
    internal sealed class PreviewGear : IPreviewGear
    {
        private WeaponVisualRig _visual;
        private FirstPersonArmsDriver _arms;
        private string _armsClassId;
        private WeaponViewModelSet _viewModels;
        private bool _armsPending;
        private IHeldItem _shownUtility;
        public Transform Muzzle => _visual != null ? _visual.Muzzle : null;
        public IHeldItem ShownUtility => _shownUtility;
        public bool ArmsPending => _armsPending;
        public Component Visual => _visual;
        public Component Arms => _arms;

        public void ResetClass(string classId)
        {
            if (_arms != null && _armsClassId != classId && _viewModels != null && _viewModels.ArmsFor(_armsClassId) != _viewModels.ArmsFor(classId))
            {
                Destroy(_arms.gameObject);
                _arms = null;
            }
        }

        public void PlaySwingVisual(IWeaponPose weapon, ISwingPose pattern)
        {
            if (_visual != null) _visual.PlaySwing(weapon, pattern);
            if (_arms != null && pattern != null) _arms.PlaySwing(pattern.kind, pattern.Timing.Total);
        }

        public void PlaySwingVisual(IWeaponPose weapon, ISwingPose pattern, in SwingTiming timing)
        {
            if (_visual != null) _visual.PlaySwing(weapon, pattern, timing);
            if (_arms != null && pattern != null) _arms.PlaySwing(pattern.kind, timing.Total);
        }

        public void PlaySwingRecoil()
        {
            if (_visual != null) _visual.PlayRecoil();
            if (_arms != null) _arms.PlayRecoil();
        }

        public void NoteHitStop()
        {
            if (_visual != null) _visual.NoteHitStop();
        }

        /// <summary>R7: a rig cloned from a live one inherits a copy of the template's weapon model under the anchor; the clone builds its own, so the copy goes first.</summary>
        public void DiscardInheritedVisuals(Transform weaponAnchor)
        {
            _visual = null;
            _arms = null;
            _armsPending = false;
            if (weaponAnchor == null) return;
            for (int i = weaponAnchor.childCount - 1; i >= 0; i--) Destroy(weaponAnchor.GetChild(i).gameObject);
        }

        public void SetDrawVisual(float progress)
        {
            if (_visual != null) _visual.SetDrawProgress(progress);
        }

        public void SetGuardHeldVisual(bool held, bool hasShield)
        {
            if (_visual != null) _visual.SetGuardHeld(held && !hasShield);
            if (_arms != null) _arms.SetBlock(held);
        }

        public void RebuildWeaponVisual(IWeaponPose weapon, Transform weaponAnchor, Transform aimFrame, bool remote)
        {
            if (_visual != null)
            {
                if (Application.isPlaying) Destroy(_visual.gameObject); else DestroyImmediate(_visual.gameObject); // edit-mode rigs (fixtures)
                _visual = null;
            }

            if (weaponAnchor == null || weapon == null) return;
            _visual = WeaponVisualBuilder.Build(weapon, weaponAnchor, aimFrame);
            // Server/observer rigs still need the swing transform, but their camera weapon is
            // not a world model. PlayerAvatar owns the visible remote hands and equipment.
            if (_visual != null && remote) _visual.HideBlockoutRenderers();
            if (_visual != null && weapon.isUnarmed) _visual.HideBlockoutRenderers(); // U5A: the bare fists have no blockout model, only the swing
        }

        /// <summary>
        /// V3c: dresses the local player's hands with the weapon model (presentation only). The arms exist only for the local,
        /// camera-carrying player in play mode; a weapon without a model (bows, the claw) keeps its blockout visual and shows no arms.
        /// When the rig is not yet known to be local (class applied before the run director assigns control) the attempt is retried.
        /// </summary>
        public void SyncArms(IWeaponPose weapon, IPreviewBody owner, Transform weaponAnchor, Camera targetCamera, string classId)
        {
            bool combatUtility = owner != null && owner.HeldMeleeWeapon != null;
            if (combatUtility) weapon = owner.HeldMeleeWeapon;
            if (_viewModels == null) _viewModels = WeaponViewModelSet.Load();
            if (_arms == null && Application.isPlaying)
            {
                _armsClassId = classId;
                _arms = FirstPersonArmsDriver.Create(weaponAnchor, owner, targetCamera, _viewModels, _armsClassId);
                _armsPending = _arms == null && _viewModels != null && _viewModels.ArmsFor(_armsClassId) != null && weapon != null;
            }

            if (_arms == null)
            {
                _shownUtility = owner?.HeldItem;
                if (_visual != null) _visual.gameObject.SetActive(_shownUtility == null || combatUtility);
                return;
            }
            _armsPending = false;
            _shownUtility = owner?.HeldItem;
            if (_visual != null) _visual.gameObject.SetActive(_shownUtility == null || combatUtility);
            if (_shownUtility != null && !combatUtility)
            {
                _arms.SetVisual(null);
                _arms.SetUtility(_shownUtility);
                _arms.SetBlock(false);
                _arms.gameObject.SetActive(true);
                return;
            }
            bool dressed = weapon != null && (_arms.SetWeapons(weapon, owner != null && !owner.IsHoldingUtility ? owner.OffhandWeapon : null) || weapon.isUnarmed);
            _arms.SetVisual(_visual);
            _arms.gameObject.SetActive(dressed);
            if (dressed)
            {
                if (_visual != null && weapon.weaponId != "hollow_bow" && !weapon.CanCrossbowGuard) _visual.HideBlockoutRenderers();
                _arms.SetBlock(owner != null && owner.IsGuarding);
            }
        }
    }
}
#endif
