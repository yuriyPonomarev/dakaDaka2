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
using Emberdelve.Level;
using Emberdelve.Player;
using Emberdelve.Skills;

namespace Emberdelve.UI
{
    /// <summary>Connects the shared widgets to events from the authored training scenes.</summary>
    [DisallowMultipleComponent]
    public sealed class HudController : HudWidgets
    {
        protected override void CreateDeveloperPanel() => _developerSpawn = new DeveloperSpawnPanel(_root);
        protected override void CreateBag() => BuildInventoryScreen();
        protected override void PopulateBelt() => RebuildInventory();

        private PlayerRig _impactGuardPlayer;

        private RunDirector _director;
        private InventoryScreenController _inventoryScreen;

        private DeveloperSpawnPanel _developerSpawn;

        private void Awake()
        {
            BuildHud();
        }

        private void OnEnable()
        {
            GameEvents.PlayerHealthChanged += OnPlayerHealth;
            GameEvents.PlayerDamaged += OnPlayerDamaged;
            GameEvents.GuardContact += OnGuardContact;
            GameEvents.DamageDealt += OnDamageDealt;
            GameEvents.ItemCollected += OnItemCollected;
            GameEvents.InventoryChanged += OnInventoryChanged;
            GameEvents.HotbarChanged += OnHotbarChanged;
            GameEvents.AmmoChanged += OnAmmo;
            GameEvents.PlayerManaChanged += OnPlayerMana;
            GameEvents.SkillStateChanged += OnSkillState;
            GameEvents.SkillCastRejected += OnSkillRejected;
            GameEvents.InteractionPromptChanged += OnPrompt;
            GameEvents.InteractionHoldChanged += OnHold;
            GameEvents.ObjectiveChanged += OnObjective;
            GameEvents.StatusLineChanged += OnStatus;
            GameEvents.ActiveWeaponChanged += OnActiveWeapon;
            GameEvents.ToastRaised += OnToast;
            GameEvents.RunStateChanged += OnRunState;
            GameEvents.PlayerRunStateChanged += OnPlayerRunState;
            GameEvents.PauseChanged += OnPause;
        }

        private void OnDisable()
        {
            _developerSpawn?.Close();
            GameEvents.PlayerHealthChanged -= OnPlayerHealth;
            GameEvents.PlayerDamaged -= OnPlayerDamaged;
            GameEvents.GuardContact -= OnGuardContact;
            GameEvents.DamageDealt -= OnDamageDealt;
            GameEvents.ItemCollected -= OnItemCollected;
            GameEvents.InventoryChanged -= OnInventoryChanged;
            GameEvents.HotbarChanged -= OnHotbarChanged;
            GameEvents.AmmoChanged -= OnAmmo;
            GameEvents.PlayerManaChanged -= OnPlayerMana;
            GameEvents.SkillStateChanged -= OnSkillState;
            GameEvents.SkillCastRejected -= OnSkillRejected;
            GameEvents.InteractionPromptChanged -= OnPrompt;
            GameEvents.InteractionHoldChanged -= OnHold;
            GameEvents.ObjectiveChanged -= OnObjective;
            GameEvents.StatusLineChanged -= OnStatus;
            GameEvents.ActiveWeaponChanged -= OnActiveWeapon;
            GameEvents.ToastRaised -= OnToast;
            GameEvents.RunStateChanged -= OnRunState;
            GameEvents.PlayerRunStateChanged -= OnPlayerRunState;
            GameEvents.PauseChanged -= OnPause;
        }

        private void Update()
        {
            TickIndicators();
            // The caster only raises an event when a slot changes state; the cooldown wedge unwinds every frame.
            SkillCaster liveCaster = _director != null && _director.Player != null ? _director.Player.Skills : null;
            if (liveCaster != null)
                for (int i = 0; i < _skillSlots.Length; i++) ApplySkillState(liveCaster.Snapshot(i));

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

            if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);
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
            PlayerRig local = _impactGuardPlayer;
            bool live = _root != null && _root.gameObject.activeInHierarchy && local != null && !local.IsPortalSpectating;
            ApplyCombatReaction(live ? local.CombatReaction : CombatReactionState.None);
        }

        /// <summary>Shows or hides the reaction cue for <paramref name="state"/>. Only writes UI when something changed.</summary>

        private void UpdatePortalSpectator()
        {
            if (_spectatorLabel == null) return;
            var local = _impactGuardPlayer;
            bool watching = local != null && local.IsPortalSpectating;
            if (_crosshair != null && _crosshair.gameObject.activeSelf == watching) _crosshair.gameObject.SetActive(!watching);
            if (_spectatorLabel.gameObject.activeSelf != watching) _spectatorLabel.gameObject.SetActive(watching);
            if (!watching) return;
            _spectatorLabel.text = DescribeSpectator(local.GetComponent<IPreviewSpectator>());
        }

        internal static string DescribeSpectator(IPreviewSpectator camera)
        {
            if ((camera as Component) == null || camera.VisibleTarget == null) return "DESCENDING…";
            var target = camera.VisibleTarget;
            string name = target.Class != null ? target.Class.displayName : "Ally";
            return "SPECTATING  " + name + "  #" + target.PlayerId
                + (camera.TargetCount > 1 ? "   •   TAB  SWITCH ALLY" : "");
        }

        private void UpdateImpactGuardBuff()
        {
            if (_impactGuardBuff == null) return;
            int localId = PlayerView.LocalPlayerId;
            if (_impactGuardPlayer != null && (_impactGuardPlayer.PlayerId != localId || !_impactGuardPlayer.IsLocallyControlled))
                _impactGuardPlayer = null;
            if (_impactGuardPlayer == null && Time.unscaledTime >= _nextImpactGuardPlayerSearch)
            {
                _nextImpactGuardPlayerSearch = Time.unscaledTime + .5f;
                // Network owners are runtime PlayerRig views too; avoid depending on the Net assembly.
                foreach (PlayerRig candidate in FindObjectsByType<PlayerRig>(FindObjectsSortMode.None))
                    if (candidate.IsLocallyControlled && candidate.PlayerId == localId)
                    { _impactGuardPlayer = candidate; break; }
            }
            PlayerRig local = _impactGuardPlayer;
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

            if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);
            PlayerRig rig = _director != null ? _director.Player : null;
            WeaponData weapon = rig != null ? rig.ActiveWeapon : null;

            if (weapon != null && weapon.HasComboChain
                && CombatRegistry.TryScene(out ICombatAuthority authority) && authority is IComboStateSource source
                && source.TryGetComboState(rig.CombatId, out int step, out int total, out float remaining))
            {
                // "step" is the NEXT step of the chain, so the open window belongs to the step before it
                float fraction = remaining <= 0f ? 0f : Mathf.Clamp01(remaining / weapon.ComboWindowAfter(step - 1));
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

            if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);

            PlayerRig rig = _director != null ? _director.Player : null;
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
            if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);
            PlayerRig player = _director != null ? _director.Player : null;
            var layout = _director == null ? null : _director.RoyaleMode.HasValue && _director.LocalSession != null
                ? _director.FloorCoordinator.ActiveLayoutFor(_director.LocalSession.Floor) : _director.Layout;
            bool visible = player != null && player.IsInPlay && !player.IsDead && layout != null &&
                _director.State == RunState.Running && _director.LocalPlayerState == RunState.Running &&
                !_paused && (_inventoryScreen == null || !_inventoryScreen.IsOpen);
            _roomLabel.gameObject.SetActive(visible);
            _roomBack.gameObject.SetActive(visible);
            if (!visible) return;
            Vector2 offset = new Vector2(0f, _root.rect.width >= 1280f ? -28f : -170f);
            _roomLabel.rectTransform.anchoredPosition = offset;
            _roomBack.rectTransform.anchoredPosition = offset;
            float yaw = player.Look != null ? player.Look.AimTransform.eulerAngles.y : player.transform.eulerAngles.y;
            string label = Heading(yaw) + "  |  " + DungeonWayfinding.RoomAt(layout, player.transform.position);
            if (_roomLabel.text != label) _roomLabel.text = label;
        }

        private void UpdateRaidCountdown()
        {
            if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);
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
            bool royale = _director.RoyaleMode.HasValue;
            PlayerRaidClock clock = royale ? _director.ClockFor(_director.Player) : default;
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
            var encounter = _director.FloorCoordinator.EncounterFor(floor);
            if (encounter == null || !encounter.TryGetPortalStatus(out int open, out double nextWave)) return "";
            return PortalStatus(open,(float)nextWave);
        }

        private void UpdateRoyaleZone(int floor)
        {
            var actor = _director.Player;
            var encounter = floor > 0 ? _director.FloorCoordinator.EncounterFor(floor) : null;
            if (_royaleZoneBack == null) return;
            if (encounter == null || actor == null || !actor.IsInPlay || actor.IsDead || !encounter.TrySample(out var sample))
            {
                _royaleZoneBack.gameObject.SetActive(false);
                return;
            }
            _royaleZoneBack.gameObject.SetActive(true);

            Vector3 position = actor.transform.position;
            float distance = Vector2.Distance(new Vector2(position.x, position.z), new Vector2((float)sample.X, (float)sample.Z));
            float outside = distance - (float)sample.Radius;
            ApplyZone(outside > 0, outside, sample.Completed, sample.Shrinking, (float)sample.SecondsToBoundary);
        }

        private void BuildInventoryScreen()
        {
            GameObject screenObject = new GameObject("Emberdelve_InventoryScreen");
            screenObject.transform.SetParent(_canvas.transform, false);

            if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);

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

            if (_director == null && !Emberdelve.Flow.RunDirector.TryScene(out _director)) return;

            Inventory inventory = _director != null ? _director.Inventory : null;
            if (inventory == null) return;
            for (int i = 0; i < HotbarCapacity; ++i)
            {
                bool found = inventory.Hotbar.TryGetStack(i, out var slot);
                _beltItems[i] = found ? slot.Item : null;
                _beltCounts[i] = found ? slot.Count : 0;
            }
            DrawChips(_beltItems, _beltCounts);
            UpdateBagSummary(inventory);
        }

        private void UpdateBagSummary(Inventory inventory)
        {
            if (_bagSummaryLabel == null || inventory == null) return;

            Equipment equipment = _director != null && _director.Player != null ? _director.Player.Equipment : null;
            int worn = equipment != null ? equipment.FilledCount : 0;

            _bagSummaryLabel.text = $"1/2 weapons   hold 3/4 quick wheels   LMB use held item   [I] bag";
        }

        private void OnPlayerHealth(int playerId, float current, float max)
        {
            if (!PlayerView.Shows(playerId)) return;
            ApplyPlayerHealth(current, max);
        }

        private void OnPlayerDamaged(int playerId, DamageInfo info)
        {
            if (!PlayerView.Shows(playerId)) return;
            bool tookDamage = float.IsFinite(info.Amount) && info.Amount > 0f;
            if (!tookDamage)
            {
                if (info.Blocked) GameEvents.RaiseToast(playerId, info.GuardBroken ? "GUARD BROKEN" : "Blocked");
                return;
            }

            _vignetteTimer = VignetteDuration;
            // D1b: a broken guard says so (the block was engaged but the hit's impact power reached its resist).
            string label = info.GuardBroken ? "GUARD BROKEN" : info.Blocked ? "Blocked" : "Hit";
            GameEvents.RaiseToast(playerId, $"{label}  -{Mathf.RoundToInt(info.Amount)} HP");
        }

        private void OnDamageDealt(int playerId, HitFeedback feedback)
        {
            if (!PlayerView.Shows(playerId)) return;
            ShowConfirmedHit(feedback.Location, feedback.Headshot);
        }

        private void OnGuardContact(int playerId, Vector3 point, bool parried)
        {
            if (parried && playerId != GameEvents.NoPlayer && PlayerView.Shows(playerId)) GameEvents.RaiseToast(playerId, "Parry");
        }

        private void OnItemCollected(int playerId, ItemData item, int totalCollected)
        {
            if (!PlayerView.Shows(playerId)) return;
            GameEvents.RaiseToast(playerId, $"Took {item.displayName}  (+{item.value} value)");
        }

        private void OnInventoryChanged(int playerId)
        {
            if (!PlayerView.Shows(playerId)) return;
            RebuildInventory();
            ApplyActiveWeapon(_director != null && _director.Player != null && _director.Player.Loadout != null ? _director.Player.Loadout.ActiveWeapon : null);
        }

        private void OnHotbarChanged(int playerId)
        {
            if (!PlayerView.Shows(playerId)) return;
            RebuildInventory();
        }

        private void OnAmmo(int playerId, int current, int reserve)
        {
            if (!PlayerView.Shows(playerId)) return;
            if (_ammoLabel == null) return;

            _ammoLabel.gameObject.SetActive(true);
            _ammoFill.gameObject.SetActive(true);

            int magazineCapacity = 1;
            string ammoName = "Ammo";

            if (_director != null && _director.Player != null)
            {
                RangedCombat ranged = _director.Player.GetComponent<RangedCombat>();
                if (ranged != null && ranged.Weapon != null)
                {
                    magazineCapacity = Mathf.Max(1, ranged.Weapon.magazineSize);
                    if (!string.IsNullOrEmpty(ranged.Weapon.ammoDisplayName)) ammoName = ranged.Weapon.ammoDisplayName;
                }
            }

            _ammoLabel.text = $"{ammoName}  {current} / {reserve}";

            _ammoFillRect.sizeDelta = new Vector2(220f * Mathf.Clamp01(current / (float)magazineCapacity), 10f);
        }

        private void OnPlayerMana(int playerId, float current, float max)
        {
            if (!PlayerView.Shows(playerId)) return;
            ApplyPlayerMana(current, max);
        }

        private void OnSkillState(int playerId, SkillSnapshot snapshot)
        {
            if (!PlayerView.Shows(playerId)) return;
            ApplySkillState(snapshot);
        }

        private void OnSkillRejected(int playerId, SkillSnapshot snapshot, string reason)
        {
            if (!PlayerView.Shows(playerId)) return;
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

        private void OnPrompt(int playerId, string prompt)
        {
            if (!PlayerView.Shows(playerId)) return;
            if (_promptLabel == null) return;
            _promptLabel.text = prompt ?? string.Empty;
        }

        private void OnHold(int playerId, float progress)
        {
            if (!PlayerView.Shows(playerId)) return;
            ApplyHold(progress);
        }

        private void OnObjective(string objective)
        {
            if (_objectiveLabel != null) _objectiveLabel.text = objective ?? string.Empty;
        }

        private void OnStatus(int playerId, string status)
        {
            if (!PlayerView.Shows(playerId)) return;
            if (_statusLabel != null) _statusLabel.text = status ?? string.Empty;
        }

        private void OnToast(int playerId, string message)
        {
            if (!PlayerView.Shows(playerId)) return;
            if (_toastLabel == null) return;
            _toastLabel.text = message ?? string.Empty;

            Color color = _toastLabel.color;
            color.a = 1f;
            _toastLabel.color = color;

            _toastTimer = ToastDuration;
        }

        private void OnActiveWeapon(int playerId, WeaponData weapon)
        {
            if (!PlayerView.Shows(playerId)) return;
            ApplyActiveWeapon(weapon);
        }

        private void ApplyActiveWeapon(WeaponData weapon)
        {
            if (_weaponLabel == null) return;
            var held = _director != null && _director.Player != null && _director.Player.Inventory != null ? _director.Player.Inventory.HeldItem : null;
            if (held != null) { _weaponLabel.text = held.displayName + (held.healAmount > 0 || held.ammoGrant > 0 ? "  [LMB]" : ""); return; }
            // D3c: weapon set 2 is marked; set 1 reads exactly as before.
            string setTag = _director != null && _director.Player != null && _director.Player.Equipment != null &&
                            _director.Player.Equipment.ActiveWeaponSet == 1 ? "  (II)" : string.Empty;
            _weaponLabel.text = (weapon != null ? weapon.displayName : "Unarmed") + setTag;
        }

        // R7: the HUD follows the run-wide state AND the local player's own run state (the local player dying hides it even
        // while a teammate or another party keeps the run going).
        private void OnPlayerRunState(int playerId, RunState state)
        {
            if (!PlayerView.Shows(playerId) || playerId == GameEvents.NoPlayer) return;
            OnRunState(state);
        }

        private void OnRunState(RunState state)
        {
            if (_root == null) return;

            bool gameplay = state == RunState.Running || state == RunState.Paused || state == RunState.Briefing;
            if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);
            if (_director != null && (_director.LocalPlayerState == RunState.Dead || _director.LocalPlayerState == RunState.Extracted))
                gameplay = false;
            _root.gameObject.SetActive(gameplay);

            if (gameplay && state == RunState.Running)
            {
                if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);
                if (_director != null && _director.Player != null)
                {
                    CharacterClassData classData = _director.Player.Class;
                    if (_classLabel != null && classData != null) _classLabel.text = classData.displayName;

                    // Seed the bar from live rig state as well as from the event stream: class setup can
                    // raise the very first health change before this HUD is listening.
                    ApplyPlayerHealth(_director.Player.CurrentHealth, _director.Player.MaxHealth);
                    ApplyActiveWeapon(_director.Player.Loadout != null ? _director.Player.Loadout.ActiveWeapon : null);

                    ApplyPlayerMana(_director.Player.Mana != null ? _director.Player.Mana.CurrentMana : 0f,
                        _director.Player.Mana != null ? _director.Player.Mana.MaxMana : 0f);

                    SkillCaster caster = _director.Player.Skills;
                    if (caster != null)
                    {
                        for (int i = 0; i < _skillSlots.Length; i++) ApplySkillState(caster.Snapshot(i));
                        OnKitChanged(caster);
                    }

                    bool ranged = _director.Player.GetComponent<RangedCombat>() != null
                                  && _director.Player.GetComponent<RangedCombat>().enabled;
                    if (!ranged && _ammoLabel != null) _ammoLabel.gameObject.SetActive(false);
                    if (!ranged && _ammoFill != null) _ammoFill.gameObject.SetActive(false);
                }

                // Seed the hotbar from the live bag here too. RunDirector assigns its Inventory only after
                // ApplyClass has already handed out the starting kit, so the InventoryChanged raised by that
                // kit reaches RebuildInventory while RunDirector.Inventory is still null and is dropped, and a
                // class that starts with an empty bag never raises one at all. Running is the first state in
                // which the director's bag exists, so this is the point where the strip is built - from the
                // bag itself, not from an invented event. RebuildInventory keeps its own destroy/rebuild path
                // and its own director/bag null guards, so an empty bag still yields the four empty chips.
                RebuildInventory();
            }
        }

        /// <summary>Names and short effect lines for the passives, plus the actives, so the kit is readable.</summary>
        private void OnKitChanged(SkillCaster caster)
        {
            if (_kitLabel == null || caster == null) return;
            _kitLabel.gameObject.SetActive(false); // the passives are shown with their icons in the inventory window, not as a HUD list
            return;

            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            builder.Append("PASSIVES\n");

            IReadOnlyList<SkillData> passives = caster.PassiveSkills;
            for (int i = 0; i < passives.Count; i++)
            {
                SkillData passive = passives[i];
                if (passive == null) continue;
                builder.Append(passive.displayName).Append(" - ").Append(passive.ShortSummary).Append('\n');
            }

            _kitLabel.text = builder.ToString().TrimEnd();
        }

        /// <summary>
        /// The pause label, and the one moment the run layer is told again that the satchel still holds the
        /// pointer. RunDirector.TogglePause re-enables gameplay input before it raises this notification and
        /// re-locks the cursor after it, so a resume out of pause while the satchel is open would otherwise
        /// leave the player looking at an open screen whose next click is also an attack. Re-running the
        /// run layer's own SetInventoryOpen contract from here puts the input gate back the way Open() set
        /// it; the cursor itself belongs to the screen that is open and is re-asserted there.
        /// </summary>
        private void OnPause(bool paused)
        {
            _paused = paused;
            if (_pauseLabel != null) _pauseLabel.gameObject.SetActive(paused);

            if (_inventoryScreen == null) return;
            if (_director == null) Emberdelve.Flow.RunDirector.TryScene(out _director);

            // Closed, this is the same call the toggle already made: the run layer keeps control and keeps
            // the cursor locked. Open, it is the difference between a tab that can be clicked and a swing.
            if (_director != null) _director.SetInventoryOpen(_inventoryScreen.IsOpen);
        }
    }
}
#endif
