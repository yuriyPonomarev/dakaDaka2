using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Emberdelve.Core;
using Emberdelve.Combat;
using Emberdelve.Data;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
// The inspection HUD reads the same widgets in both kinds of preview.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Emberdelve.Editor")]
#endif

namespace Emberdelve.UI
{
    /// <summary>Builds and renders the shared widgets. Derived controllers supply the state.</summary>
    public abstract class HudWidgets : MonoBehaviour
    {
        protected readonly IItemCard[] _beltItems = new IItemCard[HotbarCapacity];
        protected readonly int[] _beltCounts = new int[HotbarCapacity];

        protected virtual void CreateDeveloperPanel() { }
        protected virtual void CreateBag() { }
        protected virtual void PopulateBelt() { }

        /// <summary>Short HUD text for a reaction.</summary>
        private static string ReactionLabel(CombatReactionKind kind)
        {
            switch (kind)
            {
                case CombatReactionKind.BlockWeak: return "BLOCKED";
                case CombatReactionKind.BlockMid: return "BLOCKED  HARD";
                case CombatReactionKind.BlockHeavy: return "BLOCKED  HEAVY";
                case CombatReactionKind.Deflected: return "PARRIED";
                case CombatReactionKind.GuardBroken: return "GUARD BROKEN";
                default: return string.Empty;
            }
        }

        protected const float ToastDuration = 2.6f;
        private const float HitMarkerDuration = 0.28f;
        protected const float VignetteDuration = 0.55f;

        // B2: combo pips and hit-marker variants. Names are used by the HUD gates.
        internal const int MaxComboPips = 5;
        private const float ComboPipSize = 10f;
        private const float ComboPipPitch = 16f;
        private const float ComboWindowQuantum = 32f;

        protected Canvas _canvas;
        protected RectTransform _root;
        protected RectTransform _inventoryRow;
        protected Text _bagSummaryLabel;

        protected UnityEngine.UI.Text _roomLabel;
        protected UnityEngine.UI.Image _roomBack;
        protected float _nextWayfinding;
        protected Text _classLabel;
        protected Text _weaponLabel;
        protected Text _objectiveLabel;
        protected Text _raidCountdownLabel;
        protected Image _raidCountdownBack;
        private Text _royaleZoneLabel;
        protected Image _royaleZoneBack;
        protected Text _statusLabel;
        protected Text _spectatorLabel;
        protected UnityEngine.UI.Image _impactGuardBuff;
        protected UnityEngine.UI.Text _impactGuardLabel;
        protected float _nextImpactGuardPlayerSearch;
        private Text _healthLabel;
        private Image _healthFill;
        private RectTransform _healthFillRect;
        protected Text _ammoLabel;
        protected Image _ammoFill;
        protected RectTransform _ammoFillRect;
        private Text _manaLabel;
        private Image _manaFill;
        private RectTransform _manaFillRect;
        protected Text _kitLabel;
        protected readonly SkillSlotWidget[] _skillSlots = new SkillSlotWidget[Emberdelve.Net.Rules.SkillNetLimits.ActiveSlots];
        protected Text _promptLabel;
        private Image _holdFill;
        private Image _holdBack;
        private RectTransform _holdFillRect;
        protected Text _toastLabel;
        protected Text _pauseLabel;
        private Image _vignette;
        private RectTransform _hitMarker;
        private Image _hitSlashA;
        private Image _hitSlashB;
        private HitLocation _lastHitLocation = HitLocation.Unspecified;

        // B2 combo pips: one pip per step of the held weapon's chain, under the crosshair, plus a thin window bar.
        protected RectTransform _comboPips;
        private readonly Image[] _comboPipImages = new Image[MaxComboPips];
        private Image _comboWindowBar;
        private int _pipsStep = -1;
        private int _pipsTotal = -1;
        private int _pipsWindowQ = -1;
        protected RectTransform _crosshair;

        // Combat reaction cue under the combo pips: what locks the player out (blocked hit, parried attack, broken guard) and
        // how much of it is left. Presentation of the authority's state (PlayerRig.CombatReaction); it decides nothing.
        private RectTransform _reactionCue;
        private Text _reactionLabel;
        private Image _reactionFill;
        private RectTransform _reactionFillRect;
        private CombatReactionKind _reactionShownKind = CombatReactionKind.None;
        private const float ReactionBarWidth = 120f;

        protected float _toastTimer;
        private float _hitMarkerTimer;
        protected float _vignetteTimer;
        protected float _holdProgress;
        protected bool _paused;

        /// <summary>Widgets of one skill slot. Built once, then updated from SkillSnapshot values.</summary>
        protected sealed class SkillSlotWidget
        {
            public Image Background;
            public Image Icon;
            public Image CooldownFill;
            public Text KeyLabel;
            public Text NameLabel;
            public Text CostLabel;
            public Text CooldownLabel;
            public Text ReasonLabel;
            public float RejectTimer;
        }

        private const float BarWidth = 340f;
        private const float BarHeight = 20f;
        private const float ManaBarHeight = 14f;
        protected const float SkillRejectFlash = 1.6f;

        // The raid hotbar. HotbarController.Update uses the StackId bound to key N (Inventory.Hotbar, R6c2), so the
        // strip draws the live stack behind each of the six wheel bindings, and an empty chip for a slot with no
        // binding or whose stack has retired. It never shows bag list positions.
        protected const int HotbarCapacity = 6;
        private const float HotbarChipWidth = 76f;
        private const float HotbarChipHeight = 44f;
        private const float HotbarChipGap = 8f;

        // Offsets of each widget's pivot above the window's bottom edge, which is what their bottom-centre
        // anchors are relative to. See RebuildInventory for the neighbour rectangles they were measured against.
        private const float HotbarChipCentre = 50f;
        private const float BagSummaryCentre = 90f;
        private const float BagSummaryWidth = 520f;
        private const float BagSummaryHeight = 22f;

        protected void TickIndicators()
        {
            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;

                if (_toastLabel != null)
                {
                    Color color = _toastLabel.color;
                    color.a = Mathf.Clamp01(_toastTimer / 0.6f);
                    _toastLabel.color = color;
                }
            }

            if (_hitMarkerTimer > 0f)
            {
                _hitMarkerTimer -= Time.unscaledDeltaTime;
                if (_hitMarker != null) _hitMarker.gameObject.SetActive(_hitMarkerTimer > 0f);
            }

            if (_vignetteTimer > 0f)
            {
                _vignetteTimer -= Time.unscaledDeltaTime;
                if (_vignette != null) UiFactory.SetAlphaMask(_vignette, 0.42f * Mathf.Clamp01(_vignetteTimer / VignetteDuration));
            }

        }

        protected internal void ApplyCombatReaction(in CombatReactionState state)
        {
            if (_reactionCue == null) return;
            bool show = state.IsActive;
            if (_reactionCue.gameObject.activeSelf != show) _reactionCue.gameObject.SetActive(show);
            if (!show)
            {
                _reactionShownKind = CombatReactionKind.None;
                return;
            }

            if (state.Kind != _reactionShownKind)
            {
                _reactionShownKind = state.Kind;
                _reactionLabel.text = ReactionLabel(state.Kind);
                Color tint = ReactionTint(state.Kind);
                _reactionLabel.color = tint;
                _reactionFill.color = new Color(tint.r, tint.g, tint.b, 0.9f);
            }

            float left = 1f - state.Progress;
            _reactionFillRect.sizeDelta = new Vector2(ReactionBarWidth * left, _reactionFillRect.sizeDelta.y);
        }

        /// <summary>Held hits read cool steel, a parried attack amber, a broken guard red.</summary>
        internal static Color ReactionTint(CombatReactionKind kind)
        {
            switch (kind)
            {
                case CombatReactionKind.Deflected: return new Color(1f, 0.62f, 0.25f, 1f);
                case CombatReactionKind.GuardBroken: return new Color(1f, 0.32f, 0.26f, 1f);
                case CombatReactionKind.BlockHeavy: return new Color(0.98f, 0.86f, 0.55f, 1f);
                default: return new Color(0.74f, 0.86f, 0.95f, 1f);
            }
        }

        // Reaction cue test surface.
        internal bool ReactionCueVisible => _reactionCue != null && _reactionCue.gameObject.activeSelf;
        internal string ReactionCueText => _reactionLabel != null ? _reactionLabel.text : string.Empty;
        internal float ReactionCueFill => _reactionFillRect != null ? _reactionFillRect.sizeDelta.x / ReactionBarWidth : 0f;

        protected internal void ApplyComboPips(int step, int total, float windowFraction)
        {
            if (_comboPips == null) return;

            total = Mathf.Clamp(total, 0, MaxComboPips);
            step = Mathf.Clamp(step, 0, total);
            bool show = total >= 2;
            bool windowOpen = show && step > 0 && step < total && windowFraction > 0f;
            int windowQ = windowOpen ? Mathf.Clamp(Mathf.CeilToInt(windowFraction * ComboWindowQuantum), 1, (int)ComboWindowQuantum) : 0;
            if (!show) { step = 0; total = 0; }

            if (step == _pipsStep && total == _pipsTotal && windowQ == _pipsWindowQ) return;
            _pipsStep = step;
            _pipsTotal = total;
            _pipsWindowQ = windowQ;

            if (_comboPips.gameObject.activeSelf != show) _comboPips.gameObject.SetActive(show);
            if (!show) return;

            Color unlit = new Color(0.25f, 0.23f, 0.2f, 0.55f);
            Color lit = windowOpen ? new Color(0.95f, 0.78f, 0.35f, 1f) : new Color(0.7f, 0.55f, 0.3f, 0.9f);
            for (int i = 0; i < _comboPipImages.Length; i++)
            {
                Image pip = _comboPipImages[i];
                if (pip == null) continue;

                bool exists = i < total;
                if (pip.gameObject.activeSelf != exists) pip.gameObject.SetActive(exists);
                if (!exists) continue;

                pip.rectTransform.anchoredPosition = new Vector2((i - (total - 1) * 0.5f) * ComboPipPitch, 0f);
                pip.color = i < step ? lit : unlit;
            }

            if (_comboWindowBar != null)
            {
                if (_comboWindowBar.gameObject.activeSelf != windowOpen) _comboWindowBar.gameObject.SetActive(windowOpen);
                if (windowOpen)
                {
                    float full = total * ComboPipPitch - (ComboPipPitch - ComboPipSize);
                    _comboWindowBar.rectTransform.sizeDelta = new Vector2(full * (windowQ / ComboWindowQuantum), 2f);
                }
            }
        }

        // B2 test surface (the HUD gates read these; the widgets are also found by name under Crosshair / ComboPips).
        internal bool ComboPipsVisible => _comboPips != null && _comboPips.gameObject.activeSelf;
        internal int ComboPipsShown => _pipsTotal;
        internal int ComboPipsLit => _pipsStep;
        internal bool ComboWindowOpen => _comboWindowBar != null && _comboWindowBar.gameObject.activeSelf;
        internal Color HitMarkerColor => _hitSlashA != null ? _hitSlashA.color : default;
        internal float HitMarkerScale => _hitMarker != null ? _hitMarker.localScale.x : 0f;
        internal bool HitMarkerVisible => _hitMarker != null && _hitMarker.gameObject.activeSelf;
        internal HitLocation LastHitMarkerLocation => _lastHitLocation;

        protected static string Heading(float yaw) => Level.DungeonCompass.Heading(yaw);

        protected void BuildHud()
        {
            _canvas = UiFactory.EnsureCanvas("Emberdelve_Hud", 10);
            _root = UiFactory.CreateGroup(_canvas.transform, "HudRoot");
            UiFactory.Stretch(_root);
            CreateDeveloperPanel();

            Color ink = new Color(0.92f, 0.88f, 0.8f, 1f);
            Color dim = new Color(0.75f, 0.7f, 0.62f, 0.75f);

            _roomBack = UiFactory.CreateImage(_root, "RoomWayfindingBack", new Color(.055f, .05f, .04f, .8f),
                new Vector2(290f, 30f), new Vector2(0f, -28f), new Vector2(.5f, 1f), new Vector2(.5f, 1f));
            _roomLabel = UiFactory.CreateText(_root, "RoomWayfinding", "", 15, ink, TextAnchor.MiddleCenter);
            UiFactory.SetRect(_roomLabel.rectTransform, new Vector2(.5f, 1f), new Vector2(.5f, 1f),
                new Vector2(282f, 28f), new Vector2(0f, -28f), new Vector2(.5f, .5f));
            _roomLabel.raycastTarget = false;
            _roomBack.raycastTarget = false;
            DungeonUiStyle.BarBack(_roomBack.transform);
            _roomLabel.gameObject.SetActive(false);
            _roomBack.gameObject.SetActive(false);

            _classLabel = UiFactory.CreateText(_root, "ClassLabel", "Class", 26, ink, TextAnchor.UpperLeft);
            DungeonUiStyle.Heading(_classLabel);
            UiFactory.SetRect(_classLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(420f, 34f), new Vector2(24f, -22f), new Vector2(0f, 1f));

            _objectiveLabel = UiFactory.CreateText(_root, "ObjectiveLabel", "", 16, dim, TextAnchor.UpperLeft);
            UiFactory.SetRect(_objectiveLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(520f, 60f), new Vector2(24f, -58f), new Vector2(0f, 1f));

            _raidCountdownBack = UiFactory.CreateImage(_root, "RaidCountdownBack", new Color(0.07f, 0.06f, 0.05f, 0.88f),
                new Vector2(236f, 48f), new Vector2(-24f, -24f), Vector2.one, Vector2.one);
            _raidCountdownBack.rectTransform.pivot = Vector2.one;
            DungeonUiStyle.Surface(_raidCountdownBack);
            _raidCountdownLabel = UiFactory.CreateText(_root, "RaidCountdownLabel", "RAID  10:00", 20, ink,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.SetRect(_raidCountdownLabel.rectTransform, Vector2.one, Vector2.one,
                new Vector2(220f, 40f), new Vector2(-32f, -28f), Vector2.one);
            _raidCountdownBack.gameObject.SetActive(false);
            _raidCountdownLabel.gameObject.SetActive(false);

            _royaleZoneBack = UiFactory.CreateImage(_root, "RoyaleZoneBack", new Color(.07f, .06f, .05f, .88f),
                new Vector2(236f, 28f), new Vector2(-24f, -76f), Vector2.one, Vector2.one);
            _royaleZoneBack.rectTransform.pivot = Vector2.one;
            DungeonUiStyle.Surface(_royaleZoneBack);
            _royaleZoneLabel = UiFactory.CreateText(_royaleZoneBack.transform, "RoyaleZoneLabel", "", 14, ink,
                TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.Stretch(_royaleZoneLabel.rectTransform);
            _royaleZoneLabel.raycastTarget = false;
            _royaleZoneBack.raycastTarget = false;
            _royaleZoneBack.gameObject.SetActive(false);

            _statusLabel = UiFactory.CreateText(_root, "StatusLabel", "", 16, dim, TextAnchor.UpperLeft);
            UiFactory.SetRect(_statusLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(520f, 26f), new Vector2(24f, -118f), new Vector2(0f, 1f));

            _spectatorLabel = UiFactory.CreateText(_root, "PortalSpectatorLabel", "", 18, ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.SetRect(_spectatorLabel.rectTransform, new Vector2(.5f, 0f), new Vector2(.5f, 0f),
                new Vector2(560f, 32f), new Vector2(0f, 126f));
            _spectatorLabel.raycastTarget = false;
            _spectatorLabel.gameObject.SetActive(false);

            UiFactory.CreateImage(_root, "HealthBack", new Color(0.08f, 0.07f, 0.06f, 0.85f),
                new Vector2(BarWidth, BarHeight), new Vector2(24f + BarWidth * 0.5f, 44f),
                new Vector2(0f, 0f), new Vector2(0f, 0f));

            _healthFill = UiFactory.CreateImage(_root, "HealthFill", new Color(0.52f, 0.09f, 0.075f, 1f),
                new Vector2(BarWidth, BarHeight), new Vector2(24f, 44f), new Vector2(0f, 0f), new Vector2(0f, 0f));
            _healthFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _healthFillRect = _healthFill.rectTransform;
            DungeonUiStyle.Bar(_healthFill);
            DungeonUiStyle.BarBack(_root.Find("HealthBack"));

            _healthLabel = UiFactory.CreateText(_root, "HealthLabel", "100 / 100", 15, ink, TextAnchor.MiddleLeft);
            UiFactory.SetRect(_healthLabel.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(BarWidth, 22f), new Vector2(24f + BarWidth * 0.5f, 74f));

            _weaponLabel = UiFactory.CreateText(_root, "WeaponLabel", "", 18, dim, TextAnchor.MiddleLeft);
            UiFactory.SetRect(_weaponLabel.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(BarWidth, 26f), new Vector2(24f + BarWidth * 0.5f, 104f));

            _ammoLabel = UiFactory.CreateText(_root, "AmmoLabel", "", 20, ink, TextAnchor.MiddleRight);
            UiFactory.SetRect(_ammoLabel.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(320f, 28f), new Vector2(-28f, 74f), new Vector2(1f, 0.5f));

            _ammoFill = UiFactory.CreateImage(_root, "AmmoFill", new Color(0.85f, 0.72f, 0.3f, 1f),
                new Vector2(220f, 10f), new Vector2(-24f - 220f, 48f), new Vector2(1f, 0f), new Vector2(1f, 0f));
            _ammoFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _ammoFillRect = _ammoFill.rectTransform;
            DungeonUiStyle.Bar(_ammoFill);

            UiFactory.CreateImage(_root, "ManaBack", new Color(0.07f, 0.07f, 0.09f, 0.85f),
                new Vector2(BarWidth, ManaBarHeight), new Vector2(24f + BarWidth * 0.5f, 18f),
                new Vector2(0f, 0f), new Vector2(0f, 0f));

            _manaFill = UiFactory.CreateImage(_root, "ManaFill", new Color(0.24f, 0.45f, 0.78f, 1f),
                new Vector2(BarWidth, ManaBarHeight), new Vector2(24f, 18f), new Vector2(0f, 0f), new Vector2(0f, 0f));
            _manaFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _manaFillRect = _manaFill.rectTransform;
            DungeonUiStyle.Bar(_manaFill);
            DungeonUiStyle.BarBack(_root.Find("ManaBack"));

            _manaLabel = UiFactory.CreateText(_root, "ManaLabel", "0 / 0", 14, dim, TextAnchor.MiddleLeft);
            UiFactory.SetRect(_manaLabel.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(220f, 20f), new Vector2(24f + BarWidth + 14f, 15f), new Vector2(0f, 0.5f));

            BuildSkillBar(ink, dim);
            BuildPassiveReadout(dim);

            // Temporary defensive buff above the existing skill row, away from aim and interaction prompts.
            _impactGuardBuff = UiFactory.CreateImage(_root, "ImpactGuardBuff", new Color(.06f, .13f, .17f, .95f),
                new Vector2(220f, 30f), new Vector2(-138f, 232f), Vector2.right, Vector2.right);
            _impactGuardBuff.raycastTarget = false;
            UnityEngine.UI.Image buffAccent = UiFactory.CreateImage(_impactGuardBuff.transform, "GuardAccent", new Color(.48f, .85f, 1f, 1f),
                new Vector2(4f, 22f), new Vector2(-101f, 0f), new Vector2(.5f, .5f), new Vector2(.5f, .5f));
            buffAccent.raycastTarget = false;
            _impactGuardLabel = UiFactory.CreateText(_impactGuardBuff.transform, "ImpactGuardLabel", "", 15,
                new Color(.85f, .96f, 1f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.SetRect(_impactGuardLabel.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f),
                new Vector2(206f, 28f), new Vector2(4f, 0f));
            _impactGuardLabel.raycastTarget = false;
            _impactGuardBuff.gameObject.SetActive(false);

            _promptLabel = UiFactory.CreateText(_root, "PromptLabel", "", 20, ink, TextAnchor.MiddleCenter);
            UiFactory.SetRect(_promptLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(760f, 32f), new Vector2(0f, 258f));

            _holdBack = UiFactory.CreateImage(_root, "HoldBack", new Color(0.08f, 0.07f, 0.06f, 0.85f),
                new Vector2(300f, 12f), new Vector2(0f, 232f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));

            _holdFill = UiFactory.CreateImage(_root, "HoldFill", new Color(0.95f, 0.78f, 0.35f, 1f),
                new Vector2(300f, 12f), new Vector2(-150f, 232f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            _holdFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _holdFillRect = _holdFill.rectTransform;
            // Nothing is being held when the HUD is built: the bar must not sit on screen full until the first hold.
            _holdFill.gameObject.SetActive(false);
            _holdBack.gameObject.SetActive(false);

            _toastLabel = UiFactory.CreateText(_root, "ToastLabel", "", 20, new Color(1f, 0.92f, 0.7f, 0f), TextAnchor.MiddleCenter);
            UiFactory.SetRect(_toastLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(900f, 34f), new Vector2(0f, -140f));

            _pauseLabel = UiFactory.CreateText(_root, "PauseLabel", "PAUSED   -   Esc to resume", 26, ink, TextAnchor.MiddleCenter);
            UiFactory.SetRect(_pauseLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(700f, 40f), new Vector2(0f, 120f));
            _pauseLabel.gameObject.SetActive(false);

            BuildCrosshair(ink);
            BuildHotbar();

            _vignette = UiFactory.CreateImage(_root, "DamageVignette", new Color(0.65f, 0.05f, 0.05f, 0f),
                new Vector2(2400f, 1400f), Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));

            CreateBag();
        }

        protected void ApplyClock(float remaining,bool expired,bool royale,int floor,bool waiting,bool descend)
        {
            bool urgent = !waiting && (expired || remaining <= 10f);
            bool warning = !waiting && remaining <= 60f;
            _raidCountdownLabel.text = waiting ? "PREPARING FLOOR " + floor : expired ? "RAID EXPIRED" :
                urgent ? "FINAL SECONDS  " + FormatRaidClock(remaining) :
                warning ? (descend ? "DESCEND  " : "EXTRACT  ") + FormatRaidClock(remaining) :
                (royale ? "FLOOR " + floor + "  " : "RAID  ") + FormatRaidClock(remaining);
            _raidCountdownLabel.color = urgent ? new Color(1f, 0.72f, 0.58f, 1f) :
                warning ? new Color(1f, 0.87f, 0.56f, 1f) : new Color(0.92f, 0.88f, 0.8f, 1f);
            _raidCountdownBack.color = urgent ? new Color(0.28f, 0.06f, 0.04f, 0.94f) :
                warning ? new Color(0.25f, 0.18f, 0.05f, 0.92f) : new Color(0.07f, 0.06f, 0.05f, 0.88f);
        }

        protected static string PortalStatus(int open, float nextWave)
        {
            if (open > 0) return open == 1 ? "1 portal group open inside the safe zone." : open + " portal groups open inside the safe zone.";
            return nextWave > 0 ? "Next portal wave in " + FormatRaidClock(nextWave) + "."
                : "All portal slots on this floor have been used.";
        }

        protected void ApplyZone(bool outside, float distance, bool completed, bool shrinking, float until)
        {
            _royaleZoneLabel.text = outside ? distance > 0 ? "OUTSIDE ZONE  " + Mathf.CeilToInt(distance) + " m to safety" : "OUTSIDE ZONE"
                : completed ? "FINAL ZONE" : shrinking ? "ZONE SHRINKING"
                : "ZONE CLOSES IN " + Mathf.CeilToInt(until) + " s";
            _royaleZoneLabel.color = outside ? new Color(1f, .65f, .45f) : new Color(.92f, .88f, .8f);
        }

        private static string FormatRaidClock(float seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }

        /// <summary>
        /// The satchel and worn-kit screen, opened with I or Tab. It lives beside the HUD rather than inside it
        /// because it takes over the pointer, and the run layer decides whether the player keeps control while
        /// it is open.
        /// </summary>
        private void BuildCrosshair(Color ink)
        {
            _crosshair = UiFactory.CreateGroup(_root, "Crosshair");
            UiFactory.SetRect(_crosshair, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            Color crossColor = new Color(ink.r, ink.g, ink.b, 0.85f);

            UiFactory.CreateImage(_crosshair, "Dot", crossColor, new Vector2(3f, 3f), Vector2.zero,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            UiFactory.CreateImage(_crosshair, "Top", crossColor, new Vector2(2f, 9f), new Vector2(0f, 12f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            UiFactory.CreateImage(_crosshair, "Bottom", crossColor, new Vector2(2f, 9f), new Vector2(0f, -12f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            UiFactory.CreateImage(_crosshair, "Left", crossColor, new Vector2(9f, 2f), new Vector2(-12f, 0f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            UiFactory.CreateImage(_crosshair, "Right", crossColor, new Vector2(9f, 2f), new Vector2(12f, 0f),
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));

            _hitMarker = UiFactory.CreateGroup(_crosshair, "HitMarker");
            _hitSlashA = UiFactory.CreateImage(_hitMarker, "SlashA", HitMarkerBody.Color, new Vector2(2f, 18f), Vector2.zero,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _hitSlashA.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
            _hitSlashB = UiFactory.CreateImage(_hitMarker, "SlashB", HitMarkerBody.Color, new Vector2(2f, 18f), Vector2.zero,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _hitSlashB.rectTransform.localEulerAngles = new Vector3(0f, 0f, -45f);
            _hitMarker.gameObject.SetActive(false);

            BuildComboPips();
            BuildReactionCue();
        }

        /// <summary>The combat reaction cue: a short word and a draining bar below the combo pips (hidden until a reaction runs).</summary>
        private void BuildReactionCue()
        {
            _reactionCue = UiFactory.CreateGroup(_crosshair, "ReactionCue");
            UiFactory.SetRect(_reactionCue, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, -66f));

            _reactionLabel = UiFactory.CreateText(_reactionCue, "ReactionLabel", "", 15, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UiFactory.SetRect(_reactionLabel.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(220f, 22f), new Vector2(0f, 0f));
            _reactionLabel.raycastTarget = false;

            Image back = UiFactory.CreateImage(_reactionCue, "ReactionBack", new Color(0.05f, 0.05f, 0.06f, 0.7f),
                new Vector2(ReactionBarWidth, 3f), new Vector2(0f, -14f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            back.raycastTarget = false;
            _reactionFill = UiFactory.CreateImage(_reactionCue, "ReactionFill", Color.white,
                new Vector2(ReactionBarWidth, 3f), new Vector2(-ReactionBarWidth * 0.5f, -14f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _reactionFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _reactionFill.raycastTarget = false;
            _reactionFillRect = _reactionFill.rectTransform;
            _reactionCue.gameObject.SetActive(false);
        }

        /// <summary>B2: the combo pips under the crosshair (hidden until a chain weapon is held).</summary>
        private void BuildComboPips()
        {
            _comboPips = UiFactory.CreateGroup(_crosshair, "ComboPips");
            UiFactory.SetRect(_comboPips, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, -40f));

            for (int i = 0; i < MaxComboPips; i++)
            {
                _comboPipImages[i] = UiFactory.CreateImage(_comboPips, "ComboPip" + i, new Color(0.25f, 0.23f, 0.2f, 0.55f),
                    new Vector2(ComboPipSize, ComboPipSize), new Vector2(i * ComboPipPitch, 0f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            }

            _comboWindowBar = UiFactory.CreateImage(_comboPips, "ComboWindow", new Color(0.95f, 0.78f, 0.35f, 0.9f),
                new Vector2(ComboPipPitch * 3f, 2f), new Vector2(0f, -10f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _comboWindowBar.gameObject.SetActive(false);
            _comboPips.gameObject.SetActive(false);
        }

        /// <summary>
        /// Two skill slots, one per active skill. Everything on them arrives through GameEvents: the key the
        /// binding actually uses, the name, the mana cost, and a cooldown panel that shrinks as the skill
        /// recharges. A slot the player cannot afford is visibly different from one still on cooldown.
        /// </summary>
        private const float SkillIconSize = 76f;
        private static Sprite _radialSprite;

        /// <summary>A white sprite: Image.Type.Filled needs one to draw its radial wedge.</summary>
        private static Sprite RadialSprite()
        {
            if (_radialSprite == null)
            {
                Texture2D white = Texture2D.whiteTexture;
                _radialSprite = Sprite.Create(white, new Rect(0f, 0f, white.width, white.height), new Vector2(0.5f, 0.5f), 100f);
                _radialSprite.name = "SkillCooldownRadial";
            }
            return _radialSprite;
        }

        /// <summary>
        /// Active skills as square icons (the same art as the character sheet), the key in the corner, the mana cost under it,
        /// and the cooldown as a dark clockwise wedge that unwinds over the icon with the seconds left on top.
        /// </summary>
        private void BuildSkillBar(Color ink, Color dim)
        {
            const float frame = SkillIconSize + 8f;
            const float gap = 12f;

            RectTransform bar = UiFactory.CreateGroup(_root, "SkillBar");
            // Centred above the quick belt: the bottom-right corner is where the first-person weapon hand sits.
            UiFactory.SetRect(bar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 132f));

            for (int i = 0; i < _skillSlots.Length; i++)
            {
                float x = (i - (_skillSlots.Length - 1) * 0.5f) * (frame + gap);

                Image background = UiFactory.CreateImage(bar, "SkillSlot" + i, new Color(0.075f, 0.07f, 0.06f, 0.92f),
                    new Vector2(frame, frame), new Vector2(x, frame * 0.5f),
                    new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
                DungeonUiStyle.Surface(background);
                SkillSlotWidget widget = new SkillSlotWidget { Background = background };

                widget.Icon = UiFactory.CreateImage(background.transform, "Icon", Color.white,
                    new Vector2(SkillIconSize, SkillIconSize), Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                widget.Icon.preserveAspect = true;
                widget.Icon.raycastTarget = false;

                Image cooldown = UiFactory.CreateImage(background.transform, "CooldownRadial", new Color(0f, 0f, 0f, 0.72f),
                    new Vector2(SkillIconSize, SkillIconSize), Vector2.zero, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                cooldown.sprite = RadialSprite();
                cooldown.type = Image.Type.Filled;
                cooldown.fillMethod = Image.FillMethod.Radial360;
                cooldown.fillOrigin = (int)Image.Origin360.Top;
                cooldown.fillClockwise = false;
                cooldown.fillAmount = 0f;
                cooldown.raycastTarget = false;
                widget.CooldownFill = cooldown;

                widget.CooldownLabel = UiFactory.CreateText(background.transform, "CooldownLabel", "", 24,
                    new Color(1f, 0.9f, 0.72f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);
                UiFactory.SetRect(widget.CooldownLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);

                // Key badge in the top-left corner and the mana cost along the bottom edge, both outside the wedge's centre.
                Image keyBack = UiFactory.CreateImage(background.transform, "KeyBadge", new Color(0.05f, 0.045f, 0.04f, 0.9f),
                    new Vector2(24f, 22f), new Vector2(4f, -4f), new Vector2(0f, 1f), new Vector2(0f, 1f));
                keyBack.rectTransform.pivot = new Vector2(0f, 1f);
                keyBack.raycastTarget = false;
                widget.KeyLabel = UiFactory.CreateText(keyBack.transform, "KeyLabel", "?", 15,
                    new Color(1f, 0.9f, 0.72f, 1f), TextAnchor.MiddleCenter, FontStyle.Bold);
                UiFactory.SetRect(widget.KeyLabel.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

                widget.CostLabel = UiFactory.CreateText(background.transform, "CostLabel", "", 13, new Color(0.62f, 0.78f, 1f, 1f),
                    TextAnchor.LowerRight, FontStyle.Bold);
                UiFactory.SetRect(widget.CostLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(-10f, 18f), new Vector2(0f, 5f), new Vector2(0.5f, 0f));

                widget.ReasonLabel = UiFactory.CreateText(background.transform, "RejectLabel", "", 12,
                    new Color(1f, 0.55f, 0.4f, 0f), TextAnchor.LowerCenter);
                UiFactory.SetRect(widget.ReasonLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(220f, 34f), new Vector2(0f, 4f), new Vector2(0.5f, 0f));
                widget.ReasonLabel.gameObject.SetActive(false);

                _skillSlots[i] = widget;
            }
        }

        /// <summary>Passives are always-on, so they are read out as text rather than as buttons.</summary>
        private void BuildPassiveReadout(Color dim)
        {
            _kitLabel = UiFactory.CreateText(_root, "KitLabel", "", 13, dim, TextAnchor.UpperLeft);
            UiFactory.SetRect(_kitLabel.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(430f, 92f), new Vector2(24f, 132f), new Vector2(0f, 0f));
        }

        /// <summary>
        /// The raid hotbar: the six stacks the 3/4 quick wheels reach, plus one compact line saying what the
        /// rest of the bag is doing. The full 10x4 satchel is not squeezed into the HUD; it is the screen
        /// opened with I or Tab, and this strip only names the stacks the six wheel entries point at.
        /// </summary>
        private void BuildHotbar()
        {
            _inventoryRow = UiFactory.CreateGroup(_root, "InventoryRow");
            UiFactory.SetRect(_inventoryRow, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);

            _bagSummaryLabel = UiFactory.CreateText(_root, "BagSummary", "", 15,
                new Color(0.84f, 0.79f, 0.7f, 0.95f), TextAnchor.MiddleCenter);
            UiFactory.SetRect(_bagSummaryLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(BagSummaryWidth, BagSummaryHeight), new Vector2(0f, BagSummaryCentre));

            PopulateBelt();
        }

        protected void DrawChips(IItemCard[] slots, int[] counts)
        {
            float total = HotbarCapacity * HotbarChipWidth + (HotbarCapacity - 1) * HotbarChipGap;

            for (int i = 0; i < HotbarCapacity; i++)
            {
                float x = -total * 0.5f + (HotbarChipWidth + HotbarChipGap) * i + HotbarChipWidth * 0.5f;

                IItemCard item = slots[i];

                Image chip = UiFactory.CreateImage(_inventoryRow, "Slot" + (i + 1),
                    new Color(0.07f, 0.06f, 0.055f, item != null ? 0.93f : 0.6f),
                    new Vector2(HotbarChipWidth, HotbarChipHeight), new Vector2(x, HotbarChipCentre),
                    new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
                chip.raycastTarget = false;

                // The key glyph is the hint, and it is the key HotbarController reads for this hotbar slot.
                Text key = UiFactory.CreateText(chip.transform, "Key", (i / 3 + 3) + "." + (i % 3 + 1), 12,
                    item != null ? new Color(1f, 0.9f, 0.72f, 1f) : new Color(0.55f, 0.52f, 0.46f, 0.85f),
                    TextAnchor.MiddleCenter, FontStyle.Bold);
                UiFactory.SetRect(key.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(24f, 22f), new Vector2(12f, HotbarChipHeight * 0.5f), new Vector2(0.5f, 0.5f));
                key.raycastTarget = false;

                UiFactory.CreateImage(chip.transform, "KeyDivider", new Color(0.45f, 0.41f, 0.35f, 0.8f),
                    new Vector2(1f, HotbarChipHeight - 12f), new Vector2(26f, HotbarChipHeight * 0.5f),
                    new Vector2(0f, 0f), new Vector2(0f, 0f)).raycastTarget = false;

                if (item == null)
                {
                    Text empty = UiFactory.CreateText(chip.transform, "Empty", "empty", 12,
                        new Color(0.5f, 0.47f, 0.42f, 0.8f), TextAnchor.MiddleCenter);
                    UiFactory.SetRect(empty.rectTransform, Vector2.zero, Vector2.one,
                        new Vector2(-34f, -14f), new Vector2(10f, 0f));
                    empty.raycastTarget = false;
                    continue;
                }

                // The chip's own accent strip carries the item's icon colour, so the name keeps the whole
                // remaining width instead of trading it for a swatch.
                Color accent = item.iconColor;
                accent.a = 1f;
                UiFactory.CreateImage(chip.transform, "Accent", accent, new Vector2(HotbarChipWidth, 4f),
                    new Vector2(HotbarChipWidth * 0.5f, HotbarChipHeight - 2f),
                    new Vector2(0f, 0f), new Vector2(0f, 0f)).raycastTarget = false;

                // Long names wrap inside the chip rather than being cut to fourteen characters; the full name,
                // footprint and summary stay in the satchel screen.
                Text label = UiFactory.CreateText(chip.transform, "Label", HotbarLabel(item, counts[i]), 12,
                    new Color(0.93f, 0.89f, 0.81f, 1f), TextAnchor.MiddleCenter);
                UiFactory.SetRect(label.rectTransform, Vector2.zero, Vector2.one,
                    new Vector2(-30f, -8f), new Vector2(12f, 0f));
                // Best fit shrinks the text to the chip instead of letting a long word break in the middle.
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 8;
                label.resizeTextMaxSize = 12;
                label.horizontalOverflow = HorizontalWrapMode.Wrap;
                label.verticalOverflow = VerticalWrapMode.Truncate;
                label.raycastTarget = false;
            }
        }

        /// <summary>Stack name plus count, hard-cut only when a name is long enough to overflow the chip.</summary>
        private static string HotbarLabel(IItemCard item, int count)
        {
            string name = item.displayName ?? string.Empty;
            if (name.Length > 22) name = name.Substring(0, 22).TrimEnd() + "...";

            return count > 1 ? name + " x" + count : name;
        }

        /// <summary>
        /// One readable line for the bag the four chips do not show: how full the satchel is, what it is worth,
        /// how much is worn, and the key that opens the whole 10x4 grid.
        /// </summary>
        protected void ApplyPlayerHealth(float current, float max)
        {
            if (_healthFill == null) return;

            float fraction = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            _healthFillRect.sizeDelta = new Vector2(BarWidth * fraction, BarHeight);

            if (_healthLabel != null) _healthLabel.text = Mathf.CeilToInt(current) + " / " + Mathf.CeilToInt(max);
        }

        protected void ShowConfirmedHit(HitLocation location, bool headshot)
        {
            if (_hitMarker != null)
            {
                // B2: the marker's look follows the authority's hit location of a hit the local player dealt.
                HitMarkerStyle style = HitMarkerStyleFor(location, headshot);
                _lastHitLocation = location;
                if (_hitSlashA != null) _hitSlashA.color = style.Color;
                if (_hitSlashB != null) _hitSlashB.color = style.Color;
                _hitMarker.localScale = new Vector3(style.Scale, style.Scale, 1f);
                _hitMarker.gameObject.SetActive(true);
                _hitMarkerTimer = style.Duration;
            }
        }

        /// <summary>B2: look of the hit marker for one hit location. Body (and an unknown location) is the original marker.</summary>
        internal readonly struct HitMarkerStyle
        {
            public readonly Color Color;
            public readonly float Scale;
            public readonly float Duration;

            public HitMarkerStyle(Color color, float scale, float duration)
            {
                Color = color; Scale = scale; Duration = duration;
            }
        }

        private static readonly HitMarkerStyle HitMarkerBody = new HitMarkerStyle(new Color(1f, 0.35f, 0.3f, 1f), 1f, HitMarkerDuration);
        private static readonly HitMarkerStyle HitMarkerHead = new HitMarkerStyle(new Color(1f, 0.86f, 0.2f, 1f), 1.45f, 0.38f);
        private static readonly HitMarkerStyle HitMarkerArms = new HitMarkerStyle(new Color(1f, 0.5f, 0.42f, 0.8f), 0.85f, HitMarkerDuration);
        private static readonly HitMarkerStyle HitMarkerLegs = new HitMarkerStyle(new Color(0.95f, 0.58f, 0.5f, 0.7f), 0.75f, HitMarkerDuration);

        /// <summary>Head (or any hit flagged as a headshot) gets the distinct gold, larger marker; arms / hands and legs / feet a smaller, subtler one.</summary>
        internal static HitMarkerStyle HitMarkerStyleFor(HitLocation location, bool headshot)
        {
            if (headshot || location == HitLocation.Head) return HitMarkerHead;
            switch (location)
            {
                case HitLocation.Arms:
                case HitLocation.Hands:
                    return HitMarkerArms;
                case HitLocation.Legs:
                case HitLocation.Feet:
                    return HitMarkerLegs;
                default:
                    return HitMarkerBody;
            }
        }

        protected void ApplyPlayerMana(float current, float max)
        {
            if (_manaFill == null) return;

            float fraction = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            _manaFillRect.sizeDelta = new Vector2(BarWidth * fraction, ManaBarHeight);

            if (_manaLabel != null) _manaLabel.text = $"Mana  {Mathf.RoundToInt(current)} / {Mathf.RoundToInt(max)}";
        }

        protected void ApplySkillState(SkillSnapshot snapshot)
        {
            if (snapshot.Slot < 0 || snapshot.Slot >= _skillSlots.Length) return;

            SkillSlotWidget widget = _skillSlots[snapshot.Slot];
            if (widget == null || widget.Background == null) return;

            if (!snapshot.HasSkill)
            {
                widget.Background.color = new Color(0.05f, 0.05f, 0.05f, 0.6f);
                if (widget.Icon != null) { widget.Icon.sprite = null; widget.Icon.enabled = false; }
                if (widget.KeyLabel != null) widget.KeyLabel.text = string.Empty;
                if (widget.CostLabel != null) widget.CostLabel.text = string.Empty;
                if (widget.CooldownLabel != null) widget.CooldownLabel.text = string.Empty;
                if (widget.CooldownFill != null) widget.CooldownFill.fillAmount = 0f;
                return;
            }

            Sprite icon = SkillIconAtlas.Get(snapshot.SkillId);
            if (widget.Icon != null)
            {
                if (widget.Icon.sprite != icon) widget.Icon.sprite = icon;
                widget.Icon.enabled = true;
                // No art yet: the skill's accent colour fills the square instead of an empty frame.
                Color baseColor = icon != null ? Color.white : snapshot.AccentColor;
                // Ready but short of mana: the icon greys out (a cooldown is shown by the wedge instead).
                widget.Icon.color = snapshot.Castable || !snapshot.Ready
                    ? baseColor
                    : new Color(baseColor.r * 0.45f, baseColor.g * 0.5f, baseColor.b * 0.7f, 1f);
            }
            widget.Background.color = snapshot.Ready && snapshot.Castable
                ? new Color(0.14f, 0.11f, 0.07f, 0.95f)
                : new Color(0.06f, 0.06f, 0.065f, 0.92f);

            if (widget.KeyLabel != null) widget.KeyLabel.text = snapshot.KeyLabel;
            if (widget.CostLabel != null) widget.CostLabel.text = snapshot.ManaCost > 0 ? snapshot.ManaCost.ToString() : string.Empty;

            float fraction = snapshot.CooldownFraction;
            if (widget.CooldownFill != null) widget.CooldownFill.fillAmount = fraction;
            if (widget.CooldownLabel != null)
            {
                float left = snapshot.CooldownRemaining;
                widget.CooldownLabel.text = fraction > 0.001f
                    ? (left < 1f ? left.ToString("0.0") : Mathf.CeilToInt(left).ToString())
                    : string.Empty;
            }
        }

        protected void ApplyHold(float progress)
        {
            _holdProgress = Mathf.Clamp01(progress);
            if (_holdFill == null) return;

            bool active = _holdProgress > 0.001f;
            if (_holdBack != null) _holdBack.gameObject.SetActive(active);
            _holdFill.gameObject.SetActive(active);
            _holdFillRect.sizeDelta = new Vector2(300f * _holdProgress, 12f);
        }

    }
}
