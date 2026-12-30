#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Emberdelve.Combat;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Player
{
    public interface IPreviewSealDoor
    {
        bool IsOpen { get; }
        void BindThreshold(GameObject threshold);
    }

    public interface IPreviewSealHost
    {
        Action<Transform> CreateSeal();
    }

    internal interface IPreviewGear
    {
        Transform Muzzle { get; }
        IHeldItem ShownUtility { get; }
        bool ArmsPending { get; }
        Component Visual { get; }
        Component Arms { get; }
        void ResetClass(string classId);
        void PlaySwingVisual(IWeaponPose weapon, ISwingPose pattern);
        void PlaySwingVisual(IWeaponPose weapon, ISwingPose pattern, in SwingTiming timing);
        void PlaySwingRecoil();
        void NoteHitStop();
        void DiscardInheritedVisuals(Transform weaponAnchor);
        void SetDrawVisual(float progress);
        void SetGuardHeldVisual(bool held, bool hasShield);
        void RebuildWeaponVisual(IWeaponPose weapon, Transform weaponAnchor, Transform aimFrame, bool remote);
        void SyncArms(IWeaponPose weapon, IPreviewBody owner, Transform weaponAnchor, Camera targetCamera, string classId);
    }

    internal interface IPreviewSettlement
    {
        bool HasProfile { get; }
        string LastError { get; }
        bool Retry(out string reason);
        bool Abandon(out string reason);
    }

    internal static class TrainingScene
    {
        internal delegate bool FindGround(Vector3 terminal, int levelMask, out Vector3 position);
        internal static FindGround GroundAmmo;
        internal static Func<ItemData, Vector3, int, bool> TryRecoverAmmo;
        internal static Func<Vector3, Vector3, LayerMask, float, bool> Visible;
        internal static Func<ITrainingInventoryOwner, ulong, string> OutfitBot;
        internal static IPreviewSettlement Settlement;
        internal static Func<IPreviewGear> CreateGear;
        internal static Action<IPreviewBody> RefreshTransit, BindAvatar, AttachGuard;
        internal static Func<GameObject, float, float, IHitShapeProvider> CreateVolumes;
        internal static Func<Transform, float, float, Color, IAttackWarning<Material>> CreateAttackWarning;
        internal static Action<GameObject> BindFootsteps;
        internal static Func<bool> InventoryFocused;
        internal static Action<object, bool> SetFocus;
        internal static Func<GameObject, MonoBehaviour> ControlsFor;
        internal static Func<GameObject, MonoBehaviour> FighterFor;
        internal static Func<GameObject, IPreviewMana> EnsureMana;
    }
}
#endif
