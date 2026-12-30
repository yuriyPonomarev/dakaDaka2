#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Combat;
using Emberdelve.Items;
using Emberdelve.View;
using Emberdelve.Core;
using DakaDaka.CryptDemo;
using Emberdelve.Level;
using Emberdelve.Player;
using UnityEngine;

namespace Emberdelve.Flow
{
    internal static class PreviewSceneBindings
    {
        private sealed class PreviewSettlement : Player.IPreviewSettlement
        {
            public bool HasProfile => OfflineProfileSession.Current != null;
            public string LastError => OfflineProfileSession.LastError;
            public bool Retry(out string reason) => OfflineProfileSession.RetrySettlement(out reason);
            public bool Abandon(out string reason) => OfflineProfileSession.Abandon(out reason);
        }

        private static void OnFlight(GameEvents.FlightTrack track, Vector3 start, Vector3 end, Data.IWeaponPose weapon)
        {
            var arrow = ProjectileVisual.SpawnArrow(start, end, weapon, true);
            if (!arrow) return;
            track.Moved += (point, direction) => { if (arrow) arrow.MoveAuthoritative(point, direction); };
            track.Ended += (point, body, burst) => { if (arrow) arrow.FinishAuthoritative(point, body, burst); };
        }

        private static bool TraceAttack(IAttackWarning<Material> target, Data.SwingPatternData pattern, Data.WeaponData weapon,
            bool axe, in AttackWarningFrame frame)
        {
            var samples = BladeWarning.Describe(pattern, weapon, frame.Eye, frame.Yaw, frame.Pitch, null, 64, axe);
            if (!samples.IsValid) return false;
            target?.Commit(samples, frame, pattern.trailMaterial);
            return true;
        }

        private static bool StageFloor(int floor, DungeonLayoutData source, DungeonModuleCatalog catalog,
            DungeonModulePlan plan, Vector3 origin, MonoBehaviour host, out IPreviewMap map,
            out IPreviewChests chests, out IPreviewPopulation population, out string reason)
        {
            var director = (RunDirector)host;
            map = null;
            chests = null;
            population = null;
            if (!DungeonModuleSceneAssembler.TryStageFloor(source, catalog, plan, origin,
                    out var stage, out reason, director.RoyaleMode.Value)) return false;
            try
            {
                if (!stage.BindStagedFloorIdentity(floor, out reason)) return false;
                var containers = ChestSpawner.CreateForFloor(stage.RuntimeLayout, director.Config, director, stage.transform, floor);
                if (!containers) { reason = "Destination chests could not be prepared"; return false; }
                var actors = FloorContentSpawner.CreateForFloor(stage.RuntimeLayout, stage.RuntimeNavGrid,
                    director.Config, director, stage.transform, floor, out reason);
                if (!actors) return false;
                chests = containers;
                population = actors;
                map = stage;
                return true;
            }
            finally { if (map == null) stage.DiscardStagedFloor(); }
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            Interaction.SceneState.Notify = GameEvents.RaiseToast;
            LobbyNotifications.Toast = GameEvents.RaiseToast;
            LobbyNotifications.RunStateChanged = GameEvents.RaiseRunState;
            Player.TrainingScene.Settlement = new PreviewSettlement();
            GameEvents.FlightStarted -= OnFlight;
            GameEvents.FlightStarted += OnFlight;
            GameEvents.UtilitySpawned -= HandheldUtilityVisual.Create;
            GameEvents.UtilitySpawned += HandheldUtilityVisual.Create;
            Interaction.PreviewFloor.RoomArt = CryptRoomDetails.For;
            Interaction.PreviewFloor.MarkOpening = CryptRaidLighting.MarkOpening;
            Interaction.PreviewFloor.InstallSeal = (trap, door, host) =>
                trap.gameObject.AddComponent<CryptEmberSeal>().Configure(door, host);
            Interaction.PreviewFloor.UseChestModels = (source, enable) =>
            {
                var models = (ChestVisualSet)source;
                if (enable) ChestVisualSet.Override = models;
                else if (ChestVisualSet.Override == models) ChestVisualSet.Override = null;
            };
            Interaction.PreviewFloor.ChestSizeScale = (source, kind) => ChestVisualSet.SizeScaleFor((ChestVisualSet)source, kind);
            Interaction.PreviewFloor.PlanFloor = DungeonModulePlanner.TryCreate;
            Interaction.PreviewFloor.StageFloor = StageFloor;
            Interaction.PreviewFloor.SyncScene = Physics.SyncTransforms;
            Interaction.PreviewFloor.LandingClear = PreviewQueries.LandingClear;
            Interaction.PreviewFloor.BindPatrol = (host, traveler, floor, grid, patrol) =>
            {
                var rig = (PlayerRig)traveler;
                if (!rig.TryGetComponent<AI.RoyaleBotController>(out var controller))
                    controller = rig.gameObject.AddComponent<AI.RoyaleBotController>();
                return controller.Configure((RunDirector)host, rig, floor, (Core.NavGridData)grid, patrol);
            };
            Interaction.PreviewFloor.Hostile = (a, b) => CombatTeams.AreHostile((ICombatEntity)a, (ICombatEntity)b);
            Interaction.PreviewFloor.ComboStep = id =>
            {
                int step = 0;
                if (CombatRegistry.TryScene(out var authority)) authority.TryGetExpectedComboStep(id, out step);
                return step;
            };
            Interaction.PreviewFloor.FindLayout = () => Object.FindFirstObjectByType<RunDirector>(FindObjectsInactive.Include);
            Interaction.PreviewFloor.ReservePlan = () =>
            {
                var mode = Core.RunContext.SelectedRoyaleMode ?? Rules.RoyalePartyMode.Solo;
                Core.RunContext.SelectRoyaleMode(mode);
                DungeonModulePlanSession.ClearCurrent();
                ulong seed = Core.RunContext.ResolveRaidSeed(out _);
                Core.RunContext.SetNextRaidSeed(seed);
                return (mode, seed);
            };
            Interaction.PreviewFloor.FindPlayer = () => Object.FindFirstObjectByType<PlayerRig>(FindObjectsInactive.Include)?.transform;
            Interaction.PreviewFloor.FindExit = () => Object.FindFirstObjectByType<Interaction.ExtractionPoint>(FindObjectsInactive.Include);
            Interaction.PreviewFloor.FindPickups = () =>
                Object.FindObjectsByType<Items.LootPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Interaction.PreviewFloor.CreatePickup = root => root.AddComponent<Items.LootPickup>();
            Interaction.PreviewFloor.EnsureVitals = root =>
            {
                if (!root.TryGetComponent<HealthComponent>(out _)) root.AddComponent<HealthComponent>();
            };
            Interaction.PreviewFloor.ShowRooms = PreviewRooms.Show;
            Interaction.PreviewFloor.LightRooms = (root, lamps, stream, sources, pools, shafts) =>
                PreviewRooms.Light(root, (CryptDemoLamps)lamps, (CryptMiniMapLamps)stream, sources, pools, shafts);
            TrainingScene.OutfitBot = (owner, seed) =>
            {
                if (owner?.Equipment is not Items.Equipment gear) return "no bag, gear or catalog";
                gear.Initialize(owner);
                return AI.BotOutfitter.Apply(gear, owner.PlayerId, seed);
            };
            TrainingScene.Visible = PreviewQueries.Visible;
            TrainingScene.GroundAmmo = PreviewQueries.GroundAmmo;
            TrainingScene.TryRecoverAmmo = (item, position, limit) =>
            {
                var director = Object.FindFirstObjectByType<RunDirector>();
                if (!director || director.State != Core.RunState.Running) return false;
                if (Object.FindObjectsByType<Items.LootPickup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length >= limit)
                    return false;
                director.SpawnLoot(item, 1, position);
                return true;
            };
            TrainingScene.RefreshTransit = FloorTransitPresentation.UpdateActor;
            TrainingScene.AttachGuard = GuardZoneVisual.Attach;
            TrainingScene.CreateGear = () => new PreviewGear();
            var screens = new PreviewResults();
            UI.ResultScreenController.Session = screens;
            UI.BagPresenter.Source = screens;
            UI.HudController.Events = screens;
            TrainingScene.CreateAttackWarning = (root, left, right, color) => new AttackTrace(root, left, right, color);
            TrainingScene.BindAvatar = PlayerAvatar.Bind;
            TrainingScene.CreateVolumes = (root, scale, height) => new HitVolumeLayout.Humanoid(root, scale, height);
            PreviewScene.OnRetiredFloor = DungeonModuleSceneAssembler.IsPositionOnRetiredFloor;
            TrainingScene.FighterFor = root => root.GetComponent<ITrainingFighter>() is MonoBehaviour fighter
                ? fighter : root.AddComponent<PlayerRig>();
            TrainingScene.Roster = new TrainingRoster();
            TrainingScene.CreateLoot = (seed, source) => Items.RaidSession.Begin(seed, source);
            TrainingScene.CreateChests = ChestSpawner.Ensure;
            TrainingScene.InitialMap = () => Object.FindFirstObjectByType<DungeonModuleSceneAssembler>(FindObjectsInactive.Include);
            TrainingScene.TryAimAngles = SwingGeometry.TryAimAngles;
            TrainingScene.GripDistance = (a, b, c, d) => SwingGeometry.SegmentDistance(a, b, c, d, out _);
            TrainingScene.Warn = TraceAttack;
            TrainingScene.ResetDropKeys = AI.EnemyAgent.ResetDropKeys;
            TrainingScene.EnsureMana = ManaComponent.Ensure;
            TrainingScene.EnsureEquipment = Items.Equipment.Ensure;
            TrainingScene.EnsureStatus = StatusComponent.Ensure;
            TrainingScene.EnsureSkills = root => root.TryGetComponent<Skills.SkillCaster>(out var skills)
                ? skills : root.AddComponent<Skills.SkillCaster>();
            TrainingScene.EnsureHealth = root => root.TryGetComponent<HealthComponent>(out var health)
                ? health : root.AddComponent<HealthComponent>();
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
            PreviewScene.Local = () => RunDirector.TryScene(out var director) ? director.Player as IPreviewBody : null;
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
            return RunDirector.TryScene(out var director) && director.TryGetSession(id, out var session) ? session.Rig as IPreviewBody : null;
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
