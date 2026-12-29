#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Combat;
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
            PreviewScene.RefreshTransit = FloorTransitPresentation.UpdateActor;
            PreviewScene.AttachGuard = GuardZoneVisual.Attach;
            PreviewScene.CreateGear = () => new PreviewGear();
            PreviewScene.CreateAttackWarning = (root, left, right, color) => new AttackTrace(root, left, right, color);
            PreviewScene.BindAvatar = PlayerAvatar.Bind;
            PreviewScene.CreateVolumes = (root, scale, height) => new HitVolumeLayout.Humanoid(root, scale, height);
            PreviewScene.OnRetiredFloor = DungeonModuleSceneAssembler.IsPositionOnRetiredFloor;
            PreviewScene.FighterFor = root => root.GetComponent<ITrainingFighter>() is MonoBehaviour fighter
                ? fighter : root.AddComponent<PlayerRig>();
            PreviewScene.EnsureMana = ManaComponent.Ensure;
            PreviewScene.ControlsFor = root => root.TryGetComponent<InputLayer.EmberdelveInput>(out var input)
                ? input : root.AddComponent<InputLayer.EmberdelveInput>();
            PreviewScene.SetFocus = (owner, open) =>
            {
                if (open) Core.InventoryInputFocus.Open(owner);
                else Core.InventoryInputFocus.Close(owner);
            };
            PreviewScene.InventoryFocused = () => Core.InventoryInputFocus.OwnsEscape;
            PreviewScene.Hostile = (a, b) => a is Core.ICombatEntity first && b is Core.ICombatEntity second &&
                CombatTeams.AreHostile(first, second);
            PreviewScene.BladeSamples = (pattern, weapon, pitch, count) =>
                BladeWarning.Describe((Data.SwingPatternData)pattern, (Data.WeaponData)weapon, Vector3.zero, 0f, pitch, null, count);
            PreviewScene.DrawAttackLine = () => AI.EnemyAgent.DrawAttackLine;
            PreviewScene.Bodies = () => CombatRegistry.All;
            PreviewScene.Chests = () => Object.FindObjectsByType<Interaction.ChestInteractable>(
                FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            PreviewScene.Local = () => RunDirector.TryScene(out var director) ? director.Player : null;
            PreviewScene.FindBody = FindBody;
            PreviewScene.CycleTarget = () => UnityEngine.InputSystem.Keyboard.current?.tabKey.wasPressedThisFrame == true;
            PreviewScene.Players = () => Object.FindObjectsByType<PlayerRig>(FindObjectsSortMode.None);
            PreviewScene.Floors = () => Object.FindObjectsByType<DungeonModuleSceneAssembler>(FindObjectsSortMode.None);
            PreviewScene.ContainsPlayer = ContainsPlayer;
            View.PoseAssets.BlockerMask = () => CombatRegistry.TryScene(out ICombatAuthority authority)
                && authority is IPreviewCombatTiming timing ? timing.SwingBlockerMask.value : 0;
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
