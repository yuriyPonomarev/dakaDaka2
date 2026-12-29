#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Emberdelve.Combat;
using Emberdelve.Components;
using Emberdelve.Data;
using UnityEngine;

namespace Emberdelve.Player
{
    internal static class PreviewScene
    {
        internal static Action<GameObject> BindFootsteps;
        internal static Func<Vector3, bool> OnRetiredFloor;
        internal static Func<IPreviewBody, IPreviewBody, bool> Hostile;
        internal static Func<ISwingPose, IWeaponPose, float, int, IBladeSamples> BladeSamples;
        internal static Func<bool> DrawAttackLine;
        internal static Func<LaunchMode> ReadMode;
        internal static Func<int, bool> Shows;
        internal static Action<Feedback.FeedbackDirector> SubscribeFeedback, UnsubscribeFeedback;
        internal static Func<int> BodyCount;
        internal static Func<int, Component> BodyAt;
        internal static Func<IPreviewBody, Transform> AimTransform, CameraArms, CameraWeapon;
        internal static Action<IPreviewEnemy, Animator> RefreshDormantHitPose;
        internal static Action<IPreviewChest, Transform> BindChest;
        internal static Func<Component[]> Chests;
        internal static Func<IPreviewBody> Local;
        internal static Func<int, IPreviewBody> FindBody;
        internal static Func<IPreviewBody[]> Players;
        internal static Func<Vector3, Component, bool> ContainsPlayer;
        internal static Func<Component[]> Floors;
        internal static Func<bool> CycleTarget;
        internal static Func<bool> InventoryFocused;

        internal static Component Actor(this IPreviewActor actor) => actor as Component;
    }
}
#endif
