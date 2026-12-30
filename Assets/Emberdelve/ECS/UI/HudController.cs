#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.InputLayer;
using Emberdelve.Items;
using Emberdelve.Player;

namespace Emberdelve.UI
{
    /// <summary>Connects the shared widgets to events from the authored training scenes.</summary>
    [DisallowMultipleComponent]
    public sealed class HudController : HudWidgets
    {
        protected override void CreateDeveloperPanel() => _developerSpawn = new DeveloperSpawnPanel(_root);
        protected override void CreateBag() => BuildInventoryScreen();
        protected override void PopulateBelt() => RebuildInventory();

        public static IHudEvents Events { internal get; set; }
        private IHudActor _impactGuardPlayer;

        private IHudSession _director;
        private InventoryScreenController _inventoryScreen;

        private DeveloperSpawnPanel _developerSpawn;

        private void Awake()
        {
            BuildHud();
        }

        private void OnEnable()
        {
            Events.Subscribe(this);
        }

        private void OnDisable()
        {
            _developerSpawn?.Close();
            Events.Unsubscribe(this);
        }

        private void Update()
        {
            TickIndicators();
            // The caster only raises an event when a slot changes state; the cooldown wedge unwinds every frame.
            var player = (_director as Component) != null ? _director.Player : null;
            if (player != null && player.HasSkills)
                for (int i = 0; i < _skillSlots.Length; i++) ApplySkillState(player.SkillAt(i));

            for (int i = 0; i < _skillSlots.Length; i++)
            {
                SkillSlotWidget widget = _skillSlots[i];
                if (widget == null || widget.RejectTimer <= 0f) continue;

                widget.RejectTimer -= Time.unscaledDeltaTime;
                if (widget.ReasonLabel != null)
                {
                    widget.ReasonLabel.gameObject.SetActive(widget.RejectTimer > 0f);
                    Color color = widget.ReasonLabel.color;
                    color.a = Mathf.Clamp01(widget.RejectTimer / 0.5f);
                    widget.ReasonLabel.color = color;
                }
            }

            if ((_director as Component) == null) _director = Events.Current;
            _developerSpawn?.Tick(_director);
            if (_developerSpawn == null || !_developerSpawn.IsOpen)
                UpdateInventoryScreen();
            UpdateComboPips();
            UpdateRaidCountdown();
            UpdateWayfinding();
            UpdateImpactGuardBuff();
            UpdateCombatReaction();
            UpdatePortalSpectator();
        }

        private void UpdateCombatReaction()
        {
            IHudActor local = (_impactGuardPlayer as Component) != null ? _impactGuardPlayer : null;
            bool live = _root != null && _root.gameObject.activeInHierarchy && local != null && !local.IsPortalSpectating;
            ApplyCombatReaction(live ? local.CombatReaction : CombatReactionState.None);
        }

        /// <summary>Shows or hides the reaction cue for <paramref name="state"/>. Only writes UI when something changed.</summary>

        private void UpdatePortalSpectator()
        {
            if (_spectatorLabel == null) return;
            var local = (_impactGuardPlayer as Component) != null ? _impactGuardPlayer : null;
            bool watching = local != null && local.IsPortalSpectating;
            if (_crosshair != null && _crosshair.gameObject.activeSelf == watching) _crosshair.gameObject.SetActive(!watching);
            if (_spectatorLabel.gameObject.activeSelf != watching) _spectatorLabel.gameObject.SetActive(watching);
            if (!watching) return;
            _spectatorLabel.text = ResultScreenController.DescribeSpectator(local.Spectator);
        }

        private void UpdateImpactGuardBuff()
        {
            if (_impactGuardBuff == null) return;
            int localId = Events.LocalPlayerId;
            if ((_impactGuardPlayer as Component) != null && (_impactGuardPlayer.PlayerId != localId || !_impactGuardPlayer.IsLocallyControlled))
                _impactGuardPlayer = null;
            if ((_impactGuardPlayer as Component) == null && Time.unscaledTime >= _nextImpactGuardPlayerSearch)
            {
                _nextImpactGuardPlayerSearch = Time.unscaledTime + .5f;
                _impactGuardPlayer = Events.LocalActor(localId);
            }
            IHudActor local = (_impactGuardPlayer as Component) != null ? _impactGuardPlayer : null;
            float remaining = local != null && !local.IsDead && !local.IsExtracted ? local.ImpactGuardRemaining : 0f;
            bool visible = _root != null && _root.gameObject.activeInHierarchy && remaining > 0f && !float.IsInfinity(remaining);
            if (_impactGuardBuff.gameObject.activeSelf != visible) _impactGuardBuff.gameObject.SetActive(visible);
            if (visible) _impactGuardLabel.text = "IMPACT GUARD  " + remaining.ToString("0.0") + "s";
        }

        /// <summary>
        /// B2: reads the authority's chain state (read-only) for the held weapon and shows it as pips. Hidden for any
        /// weapon without a combo chain (ranged, shield, single pattern) and when no authority reports a chain.
        /// </summary>
        private void UpdateComboPips()
        {
            if (_comboPips == null) return;

            if ((_director as Component) == null) _director = Events.Current;
            if (_director != null && Events.TryCombo(_director.Player, out int step, out int total, out float fraction))
            {
                ApplyComboPips(step, total, fraction);
                return;
            }

            ApplyComboPips(0, 0, 0f);
        }

        /// <summary>
        /// B2: draws the pips. <paramref name="total"/> below 2 hides the whole group (no chain). Pips below
        /// <paramref name="step"/> are lit; the window bar shows <paramref name="windowFraction"/> of the combo window
        /// left while a continuation is still possible (step between 1 and total - 1). Only writes UI when something changed.
        /// </summary>

        private void UpdateInventoryScreen()
        {
            if (_inventoryScreen == null || _inventoryScreen.IsLootCompanion) return;

            if ((_director as Component) == null) _director = Events.Current;

            IHudActor rig = _director != null ? _director.Player : null;
            IPreviewControls input = rig != null ? rig.Input : null;
            bool running = _director == null || (_director.State == RunState.Running && _director.LocalPlayerState == RunState.Running);

            if (input != null && running && input.InventoryPressed && InventoryScreenController.LastCloseFrame != Time.frameCount)
            {
                _inventoryScreen.Toggle();

                if (_director != null) _director.SetInventoryOpen(_inventoryScreen.IsOpen);
            }

            _inventoryScreen.HandlePointer();
        }

        private void UpdateWayfinding()
        {
            if (_roomLabel == null || Time.unscaledTime < _nextWayfinding) return;
            _nextWayfinding = Time.unscaledTime + .12f;
            if ((_director as Component) == null) _director = Events.Current;
            float yaw = 0f;
            string room = null;
            bool visible = !_paused && (_inventoryScreen == null || !_inventoryScreen.IsOpen) &&
                Events.TryLocation(_director, out yaw, out room);
            _roomLabel.gameObject.SetActive(visible);
            _roomBack.gameObject.SetActive(visible);
            if (!visible) return;
            Vector2 offset = new Vector2(0f, _root.rect.width >= 1280f ? -28f : -170f);
            _roomLabel.rectTransform.anchoredPosition = offset;
            _roomBack.rectTransform.anchoredPosition = offset;
            string label = Heading(yaw) + "  |  " + room;
            if (_roomLabel.text != label) _roomLabel.text = label;
        }

        private void UpdateRaidCountdown()
        {
            if ((_director as Component) == null) _director = Events.Current;
            bool visible = _director != null && _director.RaidCountdownEnabled;
            if (_raidCountdownBack != null && _raidCountdownBack.gameObject.activeSelf != visible)
                _raidCountdownBack.gameObject.SetActive(visible);
            if (_raidCountdownLabel != null && _raidCountdownLabel.gameObject.activeSelf != visible)
                _raidCountdownLabel.gameObject.SetActive(visible);
            if (!visible || _raidCountdownLabel == null || _raidCountdownBack == null)
            {
                if (_royaleZoneBack != null) _royaleZoneBack.gameObject.SetActive(false);
                return;
            }

            float remaining = _director.RaidSecondsRemaining;
            bool expired = _director.RaidExpired;
            bool royale = _director.Royale;
            PlayerRaidClock clock = royale ? _director.Clock : default;
            bool waiting = royale && clock.Waiting;
            bool descend = royale && clock.Floor < 3;
            if (royale && _objectiveLabel != null)
                _objectiveLabel.text = waiting ? "Preparing the next floor. Your carried loot stays with you."
                    : descend ? "Find a red portal and press [F] to descend.\n" + DescentObjective(clock.Floor)
                    : "Recover loot, then hold [F] at the final escape.\nStay inside the zone until you leave.";
            UpdateRoyaleZone(royale && !waiting ? clock.Floor : 0);
            ApplyClock(remaining,expired,royale,clock.Floor,waiting,descend);
        }

        private string DescentObjective(int floor)
        {
            if (!_director.TryPortals(floor, out int open, out double nextWave)) return "";
            return PortalStatus(open,(float)nextWave);
        }

        private void UpdateRoyaleZone(int floor)
        {
            if (_royaleZoneBack == null) return;
            if (!_director.TryZone(floor, out var sample, out var position))
            {
                _royaleZoneBack.gameObject.SetActive(false);
                return;
            }
            _royaleZoneBack.gameObject.SetActive(true);

            float distance = Vector2.Distance(new Vector2(position.x, position.z), new Vector2((float)sample.X, (float)sample.Z));
            float outside = distance - (float)sample.Radius;
            ApplyZone(outside > 0, outside, sample.Completed, sample.Shrinking, (float)sample.SecondsToBoundary);
        }

        private void BuildInventoryScreen()
        {
            GameObject screenObject = new GameObject("Emberdelve_InventoryScreen");
            screenObject.transform.SetParent(_canvas.transform, false);

            if ((_director as Component) == null) _director = Events.Current;

            _inventoryScreen = screenObject.AddComponent<InventoryScreenController>();
            _inventoryScreen.Configure(_director, _director != null ? _director.Player : null);

            // The host stays active so the controller keeps its bag/gear subscriptions and its per-frame
            // pointer handling; only the screen's own visual root is switched off until Open() is called.
        }

        // The scene preview fills the same six belt cells as the ECS snapshot.
        private void RebuildInventory()
        {
            if (_inventoryRow == null) return;

            for (int i = _inventoryRow.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(_inventoryRow.GetChild(i).gameObject);
            }

            if ((_director as Component) == null) _director = Events.Current;
            if (_director == null) return;

            IBagView inventory = _director != null ? _director.Inventory : null;
            if (inventory == null) return;
            for (int i = 0; i < HotbarCapacity; ++i)
            {
                bool found = inventory.TryGetBeltStack(i, out var slot);
                _beltItems[i] = found ? slot.Item : null;
                _beltCounts[i] = found ? slot.Count : 0;
            }
            DrawChips(_beltItems, _beltCounts);
            UpdateBagSummary(inventory);
        }

        private void UpdateBagSummary(IBagView inventory)
        {
            if (_bagSummaryLabel == null || inventory == null) return;

            _bagSummaryLabel.text = $"1/2 weapons   hold 3/4 quick wheels   LMB use held item   [I] bag";
        }

        internal void OnPlayerHealth(int playerId, float current, float max)
        {
            if (!Events.Shows(playerId)) return;
            ApplyPlayerHealth(current, max);
        }

        internal void OnPlayerDamaged(int playerId, DamageInfo info)
        {
            if (!Events.Shows(playerId)) return;
            bool tookDamage = float.IsFinite(info.Amount) && info.Amount > 0f;
            if (!tookDamage)
            {
                if (info.Blocked) Events.Toast(playerId, info.GuardBroken ? "GUARD BROKEN" : "Blocked");
                return;
            }

            _vignetteTimer = VignetteDuration;
            // D1b: a broken guard says so (the block was engaged but the hit's impact power reached its resist).
            string label = info.GuardBroken ? "GUARD BROKEN" : info.Blocked ? "Blocked" : "Hit";
            Events.Toast(playerId, $"{label}  -{Mathf.RoundToInt(info.Amount)} HP");
        }

        internal void OnDamageDealt(int playerId, HitFeedback feedback)
        {
            if (!Events.Shows(playerId)) return;
            ShowConfirmedHit(feedback.Location, feedback.Headshot);
        }

        internal void OnGuardContact(int playerId, Vector3 point, bool parried)
        {
            if (parried && playerId != Events.NoPlayer && Events.Shows(playerId)) Events.Toast(playerId, "Parry");
        }

        internal void OnItemCollected(int playerId, IItemCard item, int totalCollected)
        {
            if (!Events.Shows(playerId)) return;
            Events.Toast(playerId, $"Took {item.displayName}  (+{item.value} value)");
        }

        internal void OnInventoryChanged(int playerId)
        {
            if (!Events.Shows(playerId)) return;
            RebuildInventory();
            ApplyActiveWeapon(_director?.Player?.Weapon);
        }

        internal void OnHotbarChanged(int playerId)
        {
            if (!Events.Shows(playerId)) return;
            RebuildInventory();
        }

        internal void OnAmmo(int playerId, int current, int reserve)
        {
            if (!Events.Shows(playerId)) return;
            if (_ammoLabel == null) return;

            _ammoLabel.gameObject.SetActive(true);
            _ammoFill.gameObject.SetActive(true);

            int magazineCapacity = 1;
            string ammoName = "Ammo";

            if (_director != null && _director.Player != null)
            {
                var ranged = _director.Player.Ranged;
                if (ranged != null)
                {
                    magazineCapacity = Mathf.Max(1, ranged.magazineSize);
                    if (!string.IsNullOrEmpty(ranged.ammoDisplayName)) ammoName = ranged.ammoDisplayName;
                }
            }

            _ammoLabel.text = $"{ammoName}  {current} / {reserve}";

            _ammoFillRect.sizeDelta = new Vector2(220f * Mathf.Clamp01(current / (float)magazineCapacity), 10f);
        }

        internal void OnPlayerMana(int playerId, float current, float max)
        {
            if (!Events.Shows(playerId)) return;
            ApplyPlayerMana(current, max);
        }

        internal void OnSkillState(int playerId, SkillSnapshot snapshot)
        {
            if (!Events.Shows(playerId)) return;
            ApplySkillState(snapshot);
        }

        internal void OnSkillRejected(int playerId, SkillSnapshot snapshot, string reason)
        {
            if (!Events.Shows(playerId)) return;
            if (snapshot.Slot < 0 || snapshot.Slot >= _skillSlots.Length) return;

            SkillSlotWidget widget = _skillSlots[snapshot.Slot];
            if (widget == null || widget.ReasonLabel == null) return;

            Color color = widget.ReasonLabel.color;
            color.a = 1f;
            widget.ReasonLabel.color = color;
            widget.ReasonLabel.text = reason ?? string.Empty;
            widget.ReasonLabel.gameObject.SetActive(true);
            widget.RejectTimer = SkillRejectFlash;
        }

        internal void OnPrompt(int playerId, string prompt)
        {
            if (!Events.Shows(playerId)) return;
            if (_promptLabel == null) return;
            _promptLabel.text = prompt ?? string.Empty;
        }

        internal void OnHold(int playerId, float progress)
        {
            if (!Events.Shows(playerId)) return;
            ApplyHold(progress);
        }

        internal void OnObjective(string objective)
        {
            if (_objectiveLabel != null) _objectiveLabel.text = objective ?? string.Empty;
        }

        internal void OnStatus(int playerId, string status)
        {
            if (!Events.Shows(playerId)) return;
            if (_statusLabel != null) _statusLabel.text = status ?? string.Empty;
        }

        internal void OnToast(int playerId, string message)
        {
            if (!Events.Shows(playerId)) return;
            if (_toastLabel == null) return;
            _toastLabel.text = message ?? string.Empty;

            Color color = _toastLabel.color;
            color.a = 1f;
            _toastLabel.color = color;

            _toastTimer = ToastDuration;
        }

        internal void OnActiveWeapon(int playerId, IWeaponCard weapon)
        {
            if (!Events.Shows(playerId)) return;
            ApplyActiveWeapon(weapon);
        }

        private void ApplyActiveWeapon(IWeaponCard weapon)
        {
            if (_weaponLabel == null) return;
            var held = _director?.Player?.Held;
            if (held != null) { _weaponLabel.text = held.displayName + (held.healAmount > 0 || held.ammoGrant > 0 ? "  [LMB]" : ""); return; }
            // D3c: weapon set 2 is marked; set 1 reads exactly as before.
            string setTag = _director?.Player?.WeaponSet == 1 ? "  (II)" : string.Empty;
            _weaponLabel.text = (weapon != null ? weapon.displayName : "Unarmed") + setTag;
        }

        // R7: the HUD follows the run-wide state AND the local player's own run state (the local player dying hides it even
        // while a teammate or another party keeps the run going).
        internal void OnPlayerRunState(int playerId, RunState state)
        {
            if (!Events.Shows(playerId) || playerId == Events.NoPlayer) return;
            OnRunState(state);
        }

        internal void OnRunState(RunState state)
        {
            if (_root == null) return;

            bool gameplay = state == RunState.Running || state == RunState.Paused || state == RunState.Briefing;
            if ((_director as Component) == null) _director = Events.Current;
            if (_director != null && (_director.LocalPlayerState == RunState.Dead || _director.LocalPlayerState == RunState.Extracted))
                gameplay = false;
            _root.gameObject.SetActive(gameplay);

            if (gameplay && state == RunState.Running)
            {
                if ((_director as Component) == null) _director = Events.Current;
                if (_director != null && _director.Player != null)
                {
                    IClassCard classData = _director.Player.Class;
                    if (_classLabel != null && classData != null) _classLabel.text = classData.displayName;

                    // Seed the bar from live rig state as well as from the event stream: class setup can
                    // raise the very first health change before this HUD is listening.
                    ApplyPlayerHealth(_director.Player.CurrentHealth, _director.Player.MaxHealth);
                    ApplyActiveWeapon(_director.Player.Weapon);

                    var actor = _director.Player;
                    ApplyPlayerMana(actor.CurrentMana, actor.MaxMana);
                    if (actor.HasSkills)
                    {
                        for (int i = 0; i < _skillSlots.Length; i++) ApplySkillState(actor.SkillAt(i));
                        if (_kitLabel != null) _kitLabel.gameObject.SetActive(false);
                    }

                    bool ranged = actor.RangedEnabled;
                    if (!ranged && _ammoLabel != null) _ammoLabel.gameObject.SetActive(false);
                    if (!ranged && _ammoFill != null) _ammoFill.gameObject.SetActive(false);
                }

                // Seed the hotbar from the live bag here too. The session assigns its Inventory only after
                // ApplyClass has already handed out the starting kit, so the InventoryChanged raised by that
                // kit reaches RebuildInventory while The session.Inventory is still null and is dropped, and a
                // class that starts with an empty bag never raises one at all. Running is the first state in
                // which the director's bag exists, so this is the point where the strip is built - from the
                // bag itself, not from an invented event. RebuildInventory keeps its own destroy/rebuild path
                // and its own director/bag null guards, so an empty bag still yields the four empty chips.
                RebuildInventory();
            }
        }

        /// <summary>
        /// The pause label, and the one moment the run layer is told again that the satchel still holds the
        /// pointer. The session.TogglePause re-enables gameplay input before it raises this notification and
        /// re-locks the cursor after it, so a resume out of pause while the satchel is open would otherwise
        /// leave the player looking at an open screen whose next click is also an attack. Re-running the
        /// run layer's own SetInventoryOpen contract from here puts the input gate back the way Open() set
        /// it; the cursor itself belongs to the screen that is open and is re-asserted there.
        /// </summary>
        internal void OnPause(bool paused)
        {
            _paused = paused;
            if (_pauseLabel != null) _pauseLabel.gameObject.SetActive(paused);

            if (_inventoryScreen == null) return;
            if ((_director as Component) == null) _director = Events.Current;

            // Closed, this is the same call the toggle already made: the run layer keeps control and keeps
            // the cursor locked. Open, it is the difference between a tab that can be clicked and a swing.
            if (_director != null) _director.SetInventoryOpen(_inventoryScreen.IsOpen);
        }
    }
}
#endif
