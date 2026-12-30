using Emberdelve.Components;
using Emberdelve.View;
using Unity.Entities;
using Unity.Mathematics;
using Unity.NetCode;
using UnityEngine.InputSystem;

namespace Emberdelve.App
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(GhostInputSystemGroup))]
    public partial struct UiFocusSystem : ISystem
    {
        private NetworkTick lastSearch;
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceControl>();
        public void OnUpdate(ref SystemState state)
        {
            ref var controls = ref SystemAPI.GetSingletonRW<SliceControl>().ValueRW;
            var game = SliceLauncher.Presented;
            bool presenting = game != null && game.PresentedClient == state.World;
            var keys = controls.Automated || (presenting && game.ChangingFloor) ? null : Keyboard.current;
            bool bag = keys != null && (keys.tabKey.wasPressedThisFrame || keys.iKey.wasPressedThisFrame);
            bool escape = keys != null && keys.escapeKey.wasPressedThisFrame;
            bool toggle = keys != null && keys.jKey.wasPressedThisFrame;
            bool wasOpen = controls.EffectsOpen;
            bool choosing = controls.Wheel > 0;
            if (choosing && (bag || escape || toggle))
            {
                controls.Wheel = 0;
                bag = escape = toggle = false;
            }
            if (!wasOpen)
            {
                if (bag) controls.BagOpen = !controls.BagOpen;
                if (escape)
                {
                    if (controls.BagOpen) controls.BagOpen = false;
                    else controls.Locked = !controls.Locked;
                }
            }
            Entity local = Entity.Null;
            bool alive = false;
            foreach (var (access, hp, actor) in SystemAPI.Query<RefRO<ContainerAccess>,RefRO<Health>>()
                         .WithAll<GhostOwnerIsLocal>().WithEntityAccess())
            {
                uint number = access.ValueRO.Number;
                // Access can persist while looking at the same chest. Only a fresh
                // completed interaction opens loot. Tab always toggles our own bag.
                if (number == 0 || !controls.BagOpen || bag || escape) controls.LootOpen = false;
                var opened = access.ValueRO.Opened;
                if (opened.IsValid && (!lastSearch.IsValid || opened.IsNewerThan(lastSearch)))
                {
                    lastSearch = opened;
                    if (!controls.Automated && number != 0 && !bag && !escape && !controls.BagOpen)
                        controls.BagOpen = controls.LootOpen = true;
                }
                local = actor;
                var raid = SystemAPI.GetComponent<RaidSnapshot>(actor);
                bool loading = presenting && game.ObserveFloor(raid,
                    SystemAPI.TryGetSingleton<FloorMap>(out var map) ? map.Plan.Value.Message.Floor : 0);
                if (loading)
                {
                    controls.LootOpen = false;
                    controls.Wheel = 0;
                }
                alive = hp.ValueRO.Value > 0 && !raid.Finished && raid.Phase != RaidPhase.Transit && !loading;
                if (!alive) controls.BagOpen = false;
            }
            var effects = state.World.GetExistingSystemManaged<RoomViewSystem>()?.Effects;
            controls.EffectsOpen = effects != null && effects.Menu(alive && !controls.Locked && !controls.BagOpen,
                toggle,bag || escape);
            bool blocked = !alive || controls.FreeCamera || controls.Locked || controls.BagOpen || controls.EffectsOpen || wasOpen;
            controls.UseHeld = controls.ChangeUtility = false;
            if (blocked || keys == null) controls.Wheel = 0;
            if (local == Entity.Null) return;
            if (!blocked && keys != null && SystemAPI.HasBuffer<BeltSlot>(local))
            {
                var slots = SystemAPI.GetBufferLookup<BeltSlot>(true)[local];
                var items = SystemAPI.GetBufferLookup<InventoryItem>(true)[local];
                int select = -1;
                if (!choosing)
                {
                    if (keys.digit3Key.wasPressedThisFrame) controls.Wheel = 1;
                    else if (keys.digit4Key.wasPressedThisFrame) controls.Wheel = 2;
                }
                if (controls.Wheel > 0)
                {
                    int group = controls.Wheel - 1;
                    if (choosing && Mouse.current != null)
                    {
                        var v = Mouse.current.position.ReadValue() - new UnityEngine.Vector2(UnityEngine.Screen.width, UnityEngine.Screen.height) * .5f;
                        if (v.sqrMagnitude > 24f * 24f)
                            controls.Sectors[group] = (int)((math.degrees(math.atan2(v.x,v.y)) + 420f) % 360f / 120f);
                    }
                    if (!(group == 0 ? keys.digit3Key : keys.digit4Key).isPressed)
                    {
                        select = group * 3 + controls.Sectors[group];
                        controls.Wheel = 0;
                    }
                }
                bool weapons = !choosing && controls.Wheel == 0 && (keys.digit1Key.wasPressedThisFrame || keys.digit2Key.wasPressedThisFrame);
                if (controls.HeldUid != 0 || select >= 0 || weapons)
                {
                    ulong chosen = 0, prior = 0;
                    foreach (var slot in slots)
                    {
                        if (slot.Uid == controls.HeldUid) prior = slot.Uid;
                        if (select >= 0 && slot.Slot == select) chosen = slot.Uid;
                    }
                    bool changed = weapons || chosen != 0;
                    if (chosen == 0) chosen = prior;
                    if (weapons) chosen = 0;
                    int at = InventorySlots.Index(items,chosen);
                    var channel = SystemAPI.GetComponent<ConsumableUse>(local);
                    controls.ChangeUtility = changed && (channel.Uid != 0 ? channel.Uid : controls.HeldUid) != chosen;
                    controls.HeldUid = at < 0 ? 0 : chosen;
                    controls.HeldItem = at < 0 ? 0 : items[at].Item;
                    controls.UseHeld = at >= 0 && !choosing && controls.Wheel == 0 && Mouse.current != null &&
                        Mouse.current.leftButton.wasPressedThisFrame;
                }
            }
            SystemAPI.SetComponentEnabled<InputLocked>(local,blocked || choosing || controls.Wheel > 0);
            if (!controls.Automated && !controls.FreeCamera && !UnityEngine.Application.isBatchMode && UnityEngine.Application.isFocused)
            {
                bool show = blocked || controls.Wheel > 0;
                var mode = show ? UnityEngine.CursorLockMode.None : UnityEngine.CursorLockMode.Locked;
                if (UnityEngine.Cursor.lockState != mode) UnityEngine.Cursor.lockState = mode;
                if (UnityEngine.Cursor.visible != show) UnityEngine.Cursor.visible = show;
                if (!choosing && controls.Wheel > 0 && Mouse.current != null)
                    Mouse.current.WarpCursorPosition(new UnityEngine.Vector2(UnityEngine.Screen.width, UnityEngine.Screen.height) * .5f);
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(GhostInputSystemGroup)), UpdateAfter(typeof(UiFocusSystem))]
    public partial struct GatherPlayerInputSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceControl>();
        public void OnUpdate(ref SystemState state)
        {
            ref var controls = ref SystemAPI.GetSingletonRW<SliceControl>().ValueRW;
            foreach (var (cmd, party, actor) in SystemAPI.Query<RefRW<PlayerCommand>, RefRO<PartyMember>>()
                         .WithAll<GhostOwnerIsLocal>().WithEntityAccess())
            {
                var input = new PlayerCommand { Aim = controls.Aim };
                if (controls.Automated)
                {
                    input.Aim = controls.Next.Aim;
                    input.BeltWeapon = controls.Next.BeltWeapon;
                }
                else if (controls.HeldUid != 0 && SystemAPI.TryGetSingleton<ItemRecipes>(out var recipes) &&
                         recipes.Book.Value.Lookup(controls.HeldItem).Weapon != 0)
                    input.BeltWeapon = controls.HeldUid;
                if (party.ValueRO.Slot == 1) input.Aim.x += 180;
                if (!SystemAPI.IsComponentEnabled<InputLocked>(actor))
                {
                    if (controls.Automated)
                    {
                        input = controls.Next;
                        input.Aim.x += party.ValueRO.Slot == 1 ? 180 : 0;
                        controls.Next = new PlayerCommand { Aim = controls.Next.Aim, Move = controls.Next.Move,
                            Sprint = controls.Next.Sprint, Guard = controls.Next.Guard, Interact = controls.Next.Interact,
                            AttackHeld = controls.Next.AttackHeld, BeltWeapon = controls.Next.BeltWeapon };
                    }
                    else
                    {
                        var kb = Keyboard.current;
                        var mouse = Mouse.current;
                        if (kb != null)
                        {
                            input.Move = new float2(kb.dKey.ReadValue() - kb.aKey.ReadValue(),
                                kb.wKey.ReadValue() - kb.sKey.ReadValue());
                            input.Sprint = kb.leftShiftKey.isPressed;
                            input.Interact = kb.gKey.isPressed;
                            if (kb.rKey.wasPressedThisFrame || (kb.rKey.isPressed &&
                                SystemAPI.GetComponent<CombatKitRef>(actor).Value.Value.ReloadWhileHeld)) input.Reload.Set();
                            if (kb.digit1Key.wasPressedThisFrame) input.WeaponOne.Set();
                            else if (kb.digit2Key.wasPressedThisFrame) input.WeaponTwo.Set();
                            if (kb.fKey.wasPressedThisFrame) input.Offhand.Set();
                            if (kb.qKey.wasPressedThisFrame) input.FirstSkill.Set();
                            if (kb.eKey.wasPressedThisFrame) input.SecondSkill.Set();
                            if (kb.spaceKey.wasPressedThisFrame) input.Jump.Set();
                            if (kb.leftCtrlKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame) input.Crouch.Set();
                        }
                        if (mouse != null)
                        {
                            var delta = mouse.delta.ReadValue();
                            controls.Aim += new float2(delta.x, -delta.y) * .1f;
                            controls.Aim.y = math.clamp(controls.Aim.y, -85f, 85f);
                            input.AttackHeld = mouse.leftButton.isPressed;
                            if (mouse.leftButton.wasPressedThisFrame) input.Attack.Set();
                            if (mouse.leftButton.wasReleasedThisFrame) input.Release.Set();
                            input.Guard = mouse.rightButton.isPressed;
                        }
                        if (controls.HeldUid != 0)
                        {
                            input.Offhand = input.Reload = default;
                            input.Guard = false;
                            if (input.BeltWeapon == 0)
                            {
                                input.Attack = input.Release = default;
                                input.AttackHeld = false;
                            }
                        }
                        input.Aim = controls.Aim;
                        if (party.ValueRO.Slot == 1) input.Aim.x += 180;
                    }
                }
                input.CancelDraw = SystemAPI.IsComponentEnabled<InputLocked>(actor) || controls.HeldUid != 0;
                // Keep the hand selection through captured frames (wheel release or bag open).
                // Cancelling a bandage costs neither a swing nor a dose.
                if (controls.ChangeUtility) input.ChangeUtility.Set();
                cmd.ValueRW = input;
            }
        }
    }
}
