using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Rules;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;
using C = Emberdelve.Components;

namespace Emberdelve.UI
{
    // One widget tree for the two raid modes. This instance stays on an inactive
    // host, so the classic controller never registers events or runs its Update.
    public sealed partial class HudController : IRaidHud
    {
        private bool _snapshotOnly;
        private NetworkTick _lastMarker;
        private Camera _raidCamera;
        private CharacterClassData _raidClass;
        private SkillData[] _raidSkills;
        private (bool initialised, int index, int ticks, bool castable, float cost, int duration)[] _raidSkillState;
        private ItemCatalog _raidCatalog;
        private readonly ItemData[] _beltItems = new ItemData[HotbarCapacity];
        private readonly int[] _beltCounts = new int[HotbarCapacity];
        private uint _bagRevision, _weaponId, _heldWeapon;
        private float _hpShown = -1, _maxShown, _manaShown = -1, _maxManaShown;
        private int _secondsShown = -1, _floorShown, _survivors = -1, _ammoShown = -1, _reserveShown = -1;
        private bool _beltReady, _weaponReady, _outside;
        private int _heldSet;
        private uint _heldUtility;
        private int _gatesShown = -1;
        private string _lastHeading, _lastRoom;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterRaidHud() => HudBindSystem.CreateHud = FromRaid;

        private static IRaidHud FromRaid(Camera camera, ScriptableObject catalog, ScriptableObject hero)
        {
            if (!(catalog is ItemCatalog items) || !(hero is CharacterClassData character)) return null;
            var host = new GameObject("Raid HUD binding");
            host.SetActive(false);
            var view = host.AddComponent<HudController>();
            view._snapshotOnly = true;
            view._raidCamera = camera;
            view._raidCatalog = items;
            view._raidClass = character;
            view._raidSkills = SkillPool.Options(character,SkillSlot.Active).ToArray();
            view.BuildHud();
            view._raidSkillState = new (bool, int, int, bool, float, int)[view._skillSlots.Length];
            host.transform.SetParent(view._canvas.transform,false);
            view._classLabel.text = character.displayName;
            view._kitLabel.gameObject.SetActive(false);
            view._bagSummaryLabel.text = "[1/2] weapons    [3/4] hold for belt    [G] interact    [Tab] bag    [J] effects";
            if (Application.isBatchMode || camera.targetTexture)
            {
                view._canvas.renderMode = RenderMode.ScreenSpaceCamera;
                view._canvas.worldCamera = camera;
                view._canvas.planeDistance = camera.nearClipPlane+.002f;
            }
            return view;
        }

        void IRaidHud.Hide()
        {
            if (_canvas) _canvas.enabled = false;
        }

        void IRaidHud.Dispose()
        {
            if (_canvas) Destroy(_canvas.gameObject);
        }

        private ItemData Resolve(ref C.ItemBook book, uint id)
        {
            if (id == 0) return null;
            _raidCatalog.TryResolveItem(book.Lookup(id).Key.ToString(),out var value,out _);
            return value;
        }

        private void PresentBelt(uint revision, ref C.ItemBook book, DynamicBuffer<C.InventoryItem> items,
            DynamicBuffer<C.BeltSlot> belt)
        {
            if (_beltReady && _bagRevision == revision) return;
            _beltReady = true;
            _bagRevision = revision;
            for (int i = _inventoryRow.childCount-1; i >= 0; --i)
            {
                var old = _inventoryRow.GetChild(i).gameObject;
                old.SetActive(false);
                Destroy(old);
            }
            System.Array.Clear(_beltItems,0,_beltItems.Length);
            foreach (var slot in belt)
            {
                if ((uint)slot.Slot >= HotbarCapacity || slot.Uid == 0) continue;
                foreach (var row in items)
                {
                    if (row.Uid != slot.Uid) continue;
                    _beltItems[slot.Slot] = Resolve(ref book,row.Item);
                    _beltCounts[slot.Slot] = row.Count;
                    break;
                }
            }
            DrawChips(null,_beltItems,_beltCounts);
        }

        private static int TicksLeft(NetworkTick deadline, NetworkTick now) =>
            deadline.IsValid && now.IsValid ? Mathf.Max(0,deadline.TicksSince(now)) : 0;

        void IRaidHud.Present(in RaidHudFrame frame, ref C.ItemBook book, DynamicBuffer<C.InventoryItem> items,
            DynamicBuffer<C.BeltSlot> belt, DynamicBuffer<C.Cooldown> timers)
        {
            if (!_canvas) return;
            _canvas.enabled = true;
            TickIndicators();
            var hit = frame.Weapon.ConfirmedHit;
            if (hit.IsValid && (!_lastMarker.IsValid || hit.IsNewerThan(_lastMarker)))
            {
                _lastMarker = hit;
                if (frame.Now.TicksSince(hit) < C.SliceRoom.Hz / 2)
                    ShowConfirmedHit(frame.Weapon.HitZone, false);
            }
            if (_hpShown != frame.Health.Value || _maxShown != frame.Health.Max)
            {
                if (frame.Health.Value < _hpShown) _vignetteTimer = VignetteDuration;
                ApplyPlayerHealth(_hpShown = frame.Health.Value,_maxShown = frame.Health.Max);
            }
            if (_manaShown != frame.Mana.Value || _maxManaShown != frame.Mana.Max)
                ApplyPlayerMana(_manaShown = frame.Mana.Value,_maxManaShown = frame.Mana.Max);
            var raid = frame.Raid;
            if (_secondsShown != frame.Remaining || _floorShown != raid.Floor || _outside != raid.Outside || _gatesShown != raid.Gates)
            {
                _outside = raid.Outside;
                _gatesShown = raid.Gates;
                _secondsShown = frame.Remaining;
                _floorShown = raid.Floor;
                _raidCountdownBack.gameObject.SetActive(raid.Floor > 0);
                _raidCountdownLabel.gameObject.SetActive(raid.Floor > 0);
                ApplyClock(frame.Remaining,false,true,raid.Floor,false,raid.Floor < RaidProgressRules.FinalFloor);
                _royaleZoneBack.gameObject.SetActive(raid.Radius > 0);
                float duration = raid.DurationTicks/(float)C.SliceRoom.Hz;
                float age = Mathf.Max(0,duration-frame.Remaining);
                float t = duration > 0 ? age/duration : 0;
                bool shrinking = t >= RaidProgressRules.FirstShrink && t < RaidProgressRules.FirstStop ||
                                 t >= RaidProgressRules.SecondShrink && t < RaidProgressRules.FinalStop;
                float start = t < RaidProgressRules.FirstShrink ? RaidProgressRules.FirstShrink : RaidProgressRules.SecondShrink;
                ApplyZone(raid.Outside,0,t >= RaidProgressRules.FinalStop,shrinking,start*duration-age);
                float firstWave = RaidProgressRules.FirstWaveTick(raid.DurationTicks,C.SliceRoom.Hz)/(float)C.SliceRoom.Hz;
                _objectiveLabel.text = raid.Floor < RaidProgressRules.FinalFloor
                    ? "Find a red portal and hold [G] to descend.\n"+PortalStatus(raid.Gates,firstWave-age)
                    : "Recover loot, then hold [G] at the final escape.\nStay inside the zone until you leave.";
            }
            if (_survivors != raid.Alive)
            {
                _survivors = raid.Alive;
                _statusLabel.text = $"{raid.Alive}/{raid.Members} alive";
            }
            var heading = Heading(_raidCamera.transform.eulerAngles.y);
            if (heading != _lastHeading || frame.Room != _lastRoom)
            {
                _lastHeading = heading;
                _lastRoom = frame.Room;
                _roomBack.gameObject.SetActive(true);
                _roomLabel.gameObject.SetActive(true);
                var offset = new Vector2(0f,_root.rect.width >= 1280f ? -28f : -170f);
                _roomLabel.rectTransform.anchoredPosition = _roomBack.rectTransform.anchoredPosition = offset;
                _roomLabel.text = string.IsNullOrEmpty(frame.Room) ? heading : heading+"  |  "+frame.Room;
            }
            _promptLabel.text = string.IsNullOrEmpty(frame.Notice) ? frame.Prompt : frame.Notice;
            if (_holdProgress != frame.Progress) ApplyHold(frame.Progress);
            PresentBelt(frame.Inventory,ref book,items,belt);
            if (frame.Wheel > 0 && QuickAccessWheelView.Active)
                QuickAccessWheelView.Active.ShowBelt(frame.Wheel-1,frame.Sector,_beltItems,_beltCounts);
            if (!frame.Kit.Value.IsCreated) return;
            var handle = frame.Kit.Value;
            ref var kit = ref handle.Value;
            bool bow = frame.Weapon.Weapon != 0 && frame.Weapon.Weapon == kit.Bow;
            if (!_weaponReady || _heldUtility != frame.HeldItem || _heldSet != frame.Weapon.Set || _heldWeapon != frame.Weapon.Weapon || _weaponId != frame.Gear.Item || _ammoShown != frame.Ammo.Loaded || _reserveShown != frame.Ammo.Reserve)
            {
                _weaponReady = true;
                _heldSet = frame.Weapon.Set;
                _heldWeapon = frame.Weapon.Weapon;
                _weaponId = frame.Gear.Item;
                _ammoShown = frame.Ammo.Loaded;
                _reserveShown = frame.Ammo.Reserve;
                bool primary = frame.Gear.Equipped ? frame.Weapon.Set == 0 : kit.IsPrimary(_heldWeapon);
                var item = frame.Gear.Weapon == _heldWeapon ? Resolve(ref book,_weaponId) : null;
                bool empty = frame.Gear.Equipped && frame.Gear.Weapon == _heldWeapon && _weaponId == 0;
                var weapon = empty ? null : item && item.grantedWeapon ? item.grantedWeapon :
                    primary ? _raidClass.primaryWeapon : _raidClass.secondaryWeapon;
                _heldUtility = frame.HeldItem;
                var utility = Resolve(ref book, _heldUtility);
                _weaponLabel.text = utility ? utility.displayName + (utility.healAmount > 0 ? "   [LMB] use" : "   [1/2] weapons") :
                    (weapon ? weapon.displayName : "Unarmed") + (primary ? "" : "  (II)");
                if (utility) bow = false;
                _ammoLabel.gameObject.SetActive(bow);
                _ammoFill.gameObject.SetActive(bow);
                if (bow)
                {
                    string label = weapon && !string.IsNullOrEmpty(weapon.ammoDisplayName) ? weapon.ammoDisplayName : "Ammo";
                    _ammoLabel.text = $"{label}  {_ammoShown} / {_reserveShown}";
                    _ammoFillRect.sizeDelta = new Vector2(220*Mathf.Clamp01((float)_ammoShown/Mathf.Max(1,kit.Magazine)),10);
                }
            }
            int next = frame.Combo.Next;
            int window = next > 0 && next <= kit.Steps.Length ? kit.Steps[next-1].Window : 0;
            ApplyComboPips(next,bow ? 0 : kit.ComboLength,window > 0 ? (float)TicksLeft(frame.Combo.Until,frame.Now)/window : 0);
            for (int i=0;i<_skillSlots.Length;++i)
            {
                int index = i == 0 ? frame.FirstSkill : frame.SecondSkill;
                // The profile stores both class pairs before the universal pair.
                int option = index < 2 ? index : index-2;
                var data = i < 2 && (uint)option < (uint)_raidSkills.Length ? _raidSkills[option] : null;
                ref var previous = ref _raidSkillState[i];
                if (!data || index >= timers.Length || index >= kit.Abilities.Length)
                {
                    if (previous.initialised && previous.index == -1) continue;
                    previous = (true, -1, 0, false, 0, 0);
                    ApplySkillState(SkillSnapshot.Empty(i));
                    continue;
                }
                var spec = kit.Abilities[index];
                int left = TicksLeft(timers[index].Ready,frame.Now);
                bool cast = left == 0 && frame.Mana.Value >= spec.Cost &&
                    (!spec.UsesBow || (bow && frame.Ammo.Loaded >= spec.Count && TicksLeft(frame.DrawReady,frame.Now) == 0));
                // An unchanged slot must not resolve the icon, reformat the cost
                // and touch half a dozen Unity UI components on every render.
                if (previous.initialised && previous.index == index && previous.ticks == left &&
                    previous.castable == cast && previous.cost == spec.Cost && previous.duration == spec.Cooldown) continue;
                previous = (true, index, left, cast, spec.Cost, spec.Cooldown);
                ApplySkillState(new SkillSnapshot(i,true,data.skillId,data.displayName,data.description,"",
                    Mathf.CeilToInt(spec.Cost),spec.Cooldown/(float)C.SliceRoom.Hz,left/(float)C.SliceRoom.Hz,
                    left == 0,cast,i == 0 ? "Q" : "E",data.iconColor));
            }
        }
    }
}
