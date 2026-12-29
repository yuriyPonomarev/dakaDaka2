#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Combat;
using DakaDaka.CryptDemo;
using Emberdelve.Level;
using Emberdelve.Player;
using UnityEngine;

namespace Emberdelve.Flow
{
    internal static class PreviewSceneBindings
    {
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            Interaction.SceneState.ShowRooms = PreviewRooms.Show;
            Interaction.SceneState.LightRooms = (root, lamps, stream, sources, pools, shafts) =>
                PreviewRooms.Light(root, (CryptDemoLamps)lamps, (CryptMiniMapLamps)stream, sources, pools, shafts);
            TrainingScene.RefreshTransit = FloorTransitPresentation.UpdateActor;
            TrainingScene.AttachGuard = GuardZoneVisual.Attach;
            TrainingScene.CreateGear = () => new PreviewGear();
            TrainingScene.HasLivingAlly = PortalSpectatorCamera.HasLivingAlly;
            TrainingScene.SpectatorFor = owner => owner.TryGetComponent<PortalSpectatorCamera>(out var camera)
                ? camera : owner.AddComponent<PortalSpectatorCamera>();
            TrainingScene.CreateAttackWarning = (root, left, right, color) => new AttackTrace(root, left, right, color);
            TrainingScene.BindAvatar = PlayerAvatar.Bind;
            TrainingScene.CreateVolumes = (root, scale, height) => new HitVolumeLayout.Humanoid(root, scale, height);
            PreviewScene.OnRetiredFloor = DungeonModuleSceneAssembler.IsPositionOnRetiredFloor;
            TrainingScene.FighterFor = root => root.GetComponent<ITrainingFighter>() is MonoBehaviour fighter
                ? fighter : root.AddComponent<PlayerRig>();
            TrainingScene.EnsureMana = ManaComponent.Ensure;
            TrainingScene.ControlsFor = root => root.TryGetComponent<InputLayer.EmberdelveInput>(out var input)
                ? input : root.AddComponent<InputLayer.EmberdelveInput>();
            TrainingScene.SetFocus = (owner, open) =>
            {
                if (open) Core.InventoryInputFocus.Open(owner);
                else Core.InventoryInputFocus.Close(owner);
            };
            TrainingScene.InventoryFocused = PreviewScene.InventoryFocused = () => Core.InventoryInputFocus.OwnsEscape;
            PreviewScene.Hostile = (a, b) => a is Core.ICombatEntity first && b is Core.ICombatEntity second &&
                CombatTeams.AreHostile(first, second);
            PreviewScene.BladeSamples = (pattern, weapon, pitch, count) =>
                BladeWarning.Describe((Data.SwingPatternData)pattern, (Data.WeaponData)weapon, Vector3.zero, 0f, pitch, null, count);
            PreviewScene.DrawAttackLine = () => AI.EnemyAgent.DrawAttackLine;
            PreviewScene.BodyCount = () => CombatRegistry.All.Count;
            PreviewScene.BodyAt = index => CombatRegistry.All[index] as Component;
            PreviewScene.AimTransform = owner => owner is PlayerRig rig && rig != null ? rig.PreviewAimTransform : null;
            PreviewScene.CameraArms = owner => owner is PlayerRig rig && rig != null ? rig.PreviewCameraArms : null;
            PreviewScene.CameraWeapon = owner => owner is PlayerRig rig && rig != null ? rig.PreviewCameraWeapon : null;
            PreviewScene.RefreshDormantHitPose = (enemy, animator) => ((AI.EnemyAgent)enemy).RefreshDormantHitPose(animator);
            PreviewScene.BindChest = (chest, model) => ((Interaction.ChestInteractable)chest).BindModel(model);
            PreviewScene.Chests = () => Object.FindObjectsByType<Interaction.ChestInteractable>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            PreviewScene.ReadMode = () => Core.PlayerView.SceneMode;
            PreviewScene.Shows = Core.PlayerView.Shows;
            PreviewScene.SubscribeFeedback = SubscribeFeedback;
            PreviewScene.UnsubscribeFeedback = UnsubscribeFeedback;
            PreviewScene.Local = () => RunDirector.TryScene(out var director) ? director.Player : null;
            PreviewScene.FindBody = FindBody;
            PreviewScene.CycleTarget = () => UnityEngine.InputSystem.Keyboard.current?.tabKey.wasPressedThisFrame == true;
            PreviewScene.Players = () => Object.FindObjectsByType<PlayerRig>(FindObjectsSortMode.None);
            PreviewScene.Floors = () => Object.FindObjectsByType<DungeonModuleSceneAssembler>(FindObjectsSortMode.None);
            PreviewScene.ContainsPlayer = ContainsPlayer;
            View.PoseAssets.BlockerMask = () => CombatRegistry.TryScene(out ICombatAuthority authority)
                && authority is IPreviewCombatTiming timing ? timing.SwingBlockerMask.value : 0;
        }

        private static void SubscribeFeedback(Feedback.FeedbackDirector view)
        {
            Core.GameEvents.DamageDealt += view.OnDamageDealt;
            Core.GameEvents.PlayerDamaged += view.OnPlayerDamaged;
            Core.GameEvents.GuardContact += view.OnGuardContact;
            Core.GameEvents.ItemCollected += view.OnItemCollected;
            Core.GameEvents.ActiveWeaponChanged += view.OnActiveWeaponChanged;
            Core.GameEvents.RunEnded += view.OnRunEnded;
            Core.GameEvents.SkillCastRejected += view.OnSkillRejected;
        }

        private static void UnsubscribeFeedback(Feedback.FeedbackDirector view)
        {
            Core.GameEvents.DamageDealt -= view.OnDamageDealt;
            Core.GameEvents.PlayerDamaged -= view.OnPlayerDamaged;
            Core.GameEvents.GuardContact -= view.OnGuardContact;
            Core.GameEvents.ItemCollected -= view.OnItemCollected;
            Core.GameEvents.ActiveWeaponChanged -= view.OnActiveWeaponChanged;
            Core.GameEvents.RunEnded -= view.OnRunEnded;
            Core.GameEvents.SkillCastRejected -= view.OnSkillRejected;
        }

        private static IPreviewBody FindBody(int id)
        {
            if (CombatRegistry.TryGet(id, out Core.ICombatEntity entity) && entity is IPreviewBody actor && actor.PlayerId == id)
                return actor;
            return RunDirector.TryScene(out var director) && director.TryGetSession(id, out var session) ? session.Rig : null;
        }

        private static bool ContainsPlayer(Vector3 position, Component floor)
        {
            var map = floor as DungeonModuleSceneAssembler;
            var layout = map != null && map.RuntimeMapValidationComplete && !map.RuntimeContentRetired ? map.RuntimeLayout : null;
            return layout != null && new Rect(layout.origin.x, layout.origin.z, layout.gridWidth * layout.CellSize,
                layout.gridHeight * layout.CellSize).Contains(new Vector2(position.x, position.z));
        }
    }
}
#endif
