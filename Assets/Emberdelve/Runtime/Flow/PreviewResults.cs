#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Interaction;
using Emberdelve.UI;
using System.Collections.Generic;
using Emberdelve.Level;
using Emberdelve.AI;
using Emberdelve.Player;
using Emberdelve.Rules;
using UnityEngine;

namespace Emberdelve.Flow
{
    internal sealed class PreviewResults : UI.IResultSession, UI.IBagEvents, IHudEvents
    {
        IHudSession IHudEvents.Current => RunDirector.TryScene(out var director) ? director : null;
        public int LocalPlayerId => PlayerView.LocalPlayerId;
        public IHudActor LocalActor(int id)
        {
            foreach (var actor in UnityEngine.Object.FindObjectsByType<PlayerRig>(FindObjectsSortMode.None))
                if (actor.IsLocallyControlled && actor.PlayerId == id) return actor;
            return null;
        }

        public bool TryCombo(IHudActor owner, out int step, out int total, out float fraction)
        {
            step = total = 0;
            fraction = 0f;
            var actor = owner as PlayerRig;
            var weapon = actor != null ? actor.ActiveWeapon : null;
            if (weapon == null || !weapon.HasComboChain ||
                !CombatRegistry.TryScene(out ICombatAuthority authority) || !(authority is IComboStateSource source) ||
                !source.TryGetComboState(actor.CombatId, out step, out total, out float remaining)) return false;
            fraction = remaining <= 0f ? 0f : Mathf.Clamp01(remaining / weapon.ComboWindowAfter(step - 1));
            return true;
        }

        public bool TryLocation(IHudSession session, out float yaw, out string room)
        {
            yaw = 0f;
            room = null;
            var director = session as RunDirector;
            var player = director != null ? director.Player : null;
            if (player == null || !player.IsInPlay || player.IsDead || director.State != RunState.Running ||
                director.LocalPlayerState != RunState.Running) return false;
            var layout = director.RoyaleMode.HasValue && director.LocalSession != null
                ? director.FloorCoordinator.ActiveLayoutFor(director.LocalSession.Floor) : director.Layout;
            if (layout == null) return false;
            yaw = player.Look != null ? player.Look.AimTransform.eulerAngles.y : player.transform.eulerAngles.y;
            room = DungeonWayfinding.RoomAt(layout, player.transform.position);
            return true;
        }

        public void Subscribe(HudController hud)
        {
            GameEvents.PlayerHealthChanged += hud.OnPlayerHealth;
            GameEvents.PlayerDamaged += hud.OnPlayerDamaged;
            GameEvents.GuardContact += hud.OnGuardContact;
            GameEvents.DamageDealt += hud.OnDamageDealt;
            GameEvents.ItemCollected += hud.OnItemCollected;
            GameEvents.InventoryChanged += hud.OnInventoryChanged;
            GameEvents.HotbarChanged += hud.OnHotbarChanged;
            GameEvents.AmmoChanged += hud.OnAmmo;
            GameEvents.PlayerManaChanged += hud.OnPlayerMana;
            GameEvents.SkillStateChanged += hud.OnSkillState;
            GameEvents.SkillCastRejected += hud.OnSkillRejected;
            GameEvents.InteractionPromptChanged += hud.OnPrompt;
            GameEvents.InteractionHoldChanged += hud.OnHold;
            GameEvents.ObjectiveChanged += hud.OnObjective;
            GameEvents.StatusLineChanged += hud.OnStatus;
            GameEvents.ActiveWeaponChanged += hud.OnActiveWeapon;
            GameEvents.ToastRaised += hud.OnToast;
            GameEvents.RunStateChanged += hud.OnRunState;
            GameEvents.PlayerRunStateChanged += hud.OnPlayerRunState;
            GameEvents.PauseChanged += hud.OnPause;
        }

        public void Unsubscribe(HudController hud)
        {
            GameEvents.PlayerHealthChanged -= hud.OnPlayerHealth;
            GameEvents.PlayerDamaged -= hud.OnPlayerDamaged;
            GameEvents.GuardContact -= hud.OnGuardContact;
            GameEvents.DamageDealt -= hud.OnDamageDealt;
            GameEvents.ItemCollected -= hud.OnItemCollected;
            GameEvents.InventoryChanged -= hud.OnInventoryChanged;
            GameEvents.HotbarChanged -= hud.OnHotbarChanged;
            GameEvents.AmmoChanged -= hud.OnAmmo;
            GameEvents.PlayerManaChanged -= hud.OnPlayerMana;
            GameEvents.SkillStateChanged -= hud.OnSkillState;
            GameEvents.SkillCastRejected -= hud.OnSkillRejected;
            GameEvents.InteractionPromptChanged -= hud.OnPrompt;
            GameEvents.InteractionHoldChanged -= hud.OnHold;
            GameEvents.ObjectiveChanged -= hud.OnObjective;
            GameEvents.StatusLineChanged -= hud.OnStatus;
            GameEvents.ActiveWeaponChanged -= hud.OnActiveWeapon;
            GameEvents.ToastRaised -= hud.OnToast;
            GameEvents.RunStateChanged -= hud.OnRunState;
            GameEvents.PlayerRunStateChanged -= hud.OnPlayerRunState;
            GameEvents.PauseChanged -= hud.OnPause;
        }

        private static bool Ready(RunDirector director) => PlayerView.SceneMode == LaunchMode.Offline && director != null
            && director.State == RunState.Running && director.LocalSession is { IsRunning: true }
            && director.Player != null && !director.Player.IsDead && director.Config != null && director.Layout != null;
        public bool CanSpawn(IHudSession session) => Ready(session as RunDirector);
        public ISpawnEntries Spawner(IHudSession session) => new SpawnEntries((RunDirector)session);

        private sealed class SpawnEntries : ISpawnEntries
        {
            private readonly RunDirector _director;
            private int _serial;

            internal SpawnEntries(RunDirector director)
            {
                _director = director;
            }

            private string SpawnEnemy(EnemyData enemy, string appearance)
            {
                var visual = Resources.Load<GameObject>("Emberdelve/NetEnemyVisuals/EnemyVisual_" + appearance);
                return SpawnEnemy(enemy, visual);
            }

            private string SpawnEnemy(EnemyData enemy, GameObject visual)
            {
                if (!TryPlacement(new Vector3(1f, 2.45f, 1f), out var map, out var point, out var reason)) return reason;
                var agent = EnemyAgent.CreateForFloor(enemy, map.RuntimeNavGrid, _director.Config, _director, map.transform,
                    point, visual, "Dev_Enemy_" + ++_serial);
                if (agent == null) return "Enemy could not be spawned.";
                if (enemy.IsOathbrokenKnight)
                {
                    Vector3 towardPlayer = Vector3.ProjectOnPlane(_director.Player.transform.position - point, Vector3.up);
                    if (towardPlayer.sqrMagnitude > .01f)
                        agent.transform.rotation = Quaternion.LookRotation(towardPlayer);
                }
                return "Spawned " + enemy.displayName + ".";
            }

            private string SpawnChest(ChestSpawnSpec source, bool alternate)
            {
                Vector3 size = ChestSpawner.SizeFor(source.variant);
                size.y *= 1.3f;
                if (!TryPlacement(size, out var map, out var point, out var reason)) return reason;
                var spec = new ChestSpawnSpec
                {
                    variant = source.variant, seed = unchecked(source.seed + ++_serial),
                    lootTable = source.lootTable, bodyMaterial = source.bodyMaterial, lidMaterial = source.lidMaterial
                };
                float yaw = _director.Player.transform.position.z < point.z ? 180f : 0f;
                ChestSpawner.CreateChest(spec, map.transform, point, "Dev_Chest_" + spec.variant + "_" + _serial,
                    _director, false, yaw, alternate);
                return "Spawned " + spec.variant + " chest" + (alternate ? " (alternate)." : ".");
            }

            private string SpawnLoot(ItemData item)
            {
                Vector3 size = Vector3.Max(item.worldSize, Vector3.one * .2f) * 1.9f;
                if (!TryPlacement(size, out _, out var point, out var reason)) return reason;
                _director.SpawnLoot(item, 1, point + Vector3.up * (size.y * .5f + .04f));
                return "Spawned " + item.displayName + ".";
            }

            private bool TryPlacement(Vector3 size, out DungeonModuleSceneAssembler map, out Vector3 ground, out string reason)
            {
                map = null;
                ground = default;
                reason = "Enter an offline raid to spawn objects.";
                if (!Ready(_director)) return false;

                var player = _director.Player;
                Vector3 position = player.transform.position;
                foreach (var candidate in UnityEngine.Object.FindObjectsByType<DungeonModuleSceneAssembler>(FindObjectsSortMode.None))
                {
                    var nav = candidate.RuntimeNavGrid;
                    if (nav == null) continue;
                    var cell = nav.CellFromWorld(position);
                    if (!nav.IsInside(cell.x, cell.y)) continue;
                    map = candidate;
                    break;
                }
                reason = "The current room is still loading.";
                if (map == null || DungeonModuleSceneAssembler.IsPositionOnRetiredFloor(position)) return false;

                return PreviewSpawnProbe.TryPlacement(position, player.transform.forward, _director.Config.levelMask,
                    map.RuntimeNavGrid, size, out ground, out reason);
            }

            public void Populate(SpawnTab tab, Action<string, Func<string>> add)
            {
                var layout = _director.Layout;
                switch (tab)
                {
                    case SpawnTab.Enemies:
                        var seen = new HashSet<string>();
                        foreach (var spec in layout.enemySpawns)
                        {
                            var enemy = spec?.enemy;
                            if (enemy == null || !seen.Add(enemy.enemyId)) continue;
                            // each monster in its own body (the old mannequin skeletons are out of the game, owner 8 Dec 2026)
                            add(enemy.displayName, () => SpawnEnemy(enemy, EnemyData.VisualVariantFor(enemy, 0)));
                        }
                        const string knightPath = "Emberdelve/Developer/Enemy_OathbrokenKnight";
                        var knight = Resources.Load<EnemyData>(knightPath);
                        var knightVisual = Resources.Load<GameObject>(knightPath + "_Visual");
                        if (knight != null && knightVisual != null)
                            add(knight.displayName, () => SpawnEnemy(knight, knightVisual));
                        break;
                    case SpawnTab.Chests:
                        var variants = new HashSet<ChestVariant>();
                        var visuals = ChestVisualSet.Load();
                        foreach (var spec in layout.chestSpawns)
                        {
                            if (spec?.lootTable == null || !variants.Add(spec.variant)) continue;
                            add(spec.variant + " chest", () => SpawnChest(spec, false));
                            if (visuals != null && visuals.Find(spec.variant)?.alternateModel != null)
                                add(spec.variant + " chest (alternate)", () => SpawnChest(spec, true));
                        }
                        break;
                    case SpawnTab.Loot:
                        var catalog = _director.Config.itemCatalog;
                        if (catalog != null)
                            foreach (var item in catalog.Items)
                                if (item != null) add(item.displayName, () => SpawnLoot(item));
                        break;
                }
            }
        }

        public event Action<int, RunResult> RunEnded
        {
            add => GameEvents.RunEnded += value;
            remove => GameEvents.RunEnded -= value;
        }

        public Items.IBagSession Current => RunDirector.TryScene(out var director) ? director : null;
        public int NoPlayer => GameEvents.NoPlayer;
        public bool Client => PlayerView.SceneMode == LaunchMode.Client;
        public void Toast(int id, string message) => GameEvents.RaiseToast(id, message);
        public void Subscribe(UI.IBagObserver observer)
        {
            GameEvents.InventoryChanged += observer.OnInventoryChanged;
            GameEvents.EquipmentChanged += observer.OnEquipmentChanged;
            GameEvents.RunStateChanged += observer.OnRunState;
            GameEvents.PlayerRunStateChanged += observer.OnPlayerRunState;
        }

        public void Unsubscribe(UI.IBagObserver observer)
        {
            GameEvents.InventoryChanged -= observer.OnInventoryChanged;
            GameEvents.EquipmentChanged -= observer.OnEquipmentChanged;
            GameEvents.RunStateChanged -= observer.OnRunState;
            GameEvents.PlayerRunStateChanged -= observer.OnPlayerRunState;
        }

        public bool Shows(int id) => PlayerView.Shows(id);
        public bool Offline => PlayerView.SceneMode == LaunchMode.Offline;

        public IPreviewBody FallenAlly(GameObject owner)
        {
            if (PlayerView.SceneMode == LaunchMode.Client)
                return DungeonModulePlanSession.Current?.RoyaleMode is RoyalePartyMode.Duo or RoyalePartyMode.Trio
                    ? owner.GetComponent<IPreviewBody>() : null;
            return RunDirector.TryScene(out var director) && director.HasTeamDescent ? director.Player as IPreviewBody : null;
        }

        public bool HasLivingAlly(IPreviewBody actor) => PortalSpectatorCamera.HasLivingAlly(actor);
        public IPreviewSpectator SpectatorFor(IPreviewBody actor)
        {
            var owner = ((Component)actor).gameObject;
            return owner.TryGetComponent<PortalSpectatorCamera>(out var camera)
                ? camera : owner.AddComponent<PortalSpectatorCamera>();
        }

        public bool Navigate(bool restart)
        {
            if (!RunDirector.TryScene(out var director)) return false;
            if (restart) director.RestartRun();
            else director.ReturnToLobby();
            return true;
        }
    }
}
#endif
