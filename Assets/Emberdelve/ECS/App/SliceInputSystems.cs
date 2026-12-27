using Emberdelve.Components;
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
        private uint lastContainer;
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceControl>();
        public void OnUpdate(ref SystemState state)
        {
            ref var controls = ref SystemAPI.GetSingletonRW<SliceControl>().ValueRW;
            if (!controls.Automated && Keyboard.current != null)
            {
                if (Keyboard.current.iKey.wasPressedThisFrame) controls.BagOpen = !controls.BagOpen;
                if (Keyboard.current.escapeKey.wasPressedThisFrame)
                {
                    if (controls.BagOpen) controls.BagOpen = false;
                    else controls.Locked = !controls.Locked;
                }
            }
            foreach (var (access, hp, actor) in SystemAPI.Query<RefRO<ContainerAccess>,RefRO<Health>>()
                         .WithAll<GhostOwnerIsLocal>().WithEntityAccess())
            {
                uint number = access.ValueRO.Number;
                if (!controls.Automated && number != 0 && lastContainer != number) controls.BagOpen = true;
                lastContainer = number;
                if (hp.ValueRO.Value <= 0) controls.BagOpen = false;
                SystemAPI.SetComponentEnabled<InputLocked>(actor, controls.Locked || controls.BagOpen);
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
                if (controls.Automated) input.Aim = controls.Next.Aim;
                if (party.ValueRO.Slot == 1) input.Aim.x += 180;
                if (!SystemAPI.IsComponentEnabled<InputLocked>(actor))
                {
                    if (controls.Automated)
                    {
                        input = controls.Next;
                        input.Aim.x += party.ValueRO.Slot == 1 ? 180 : 0;
                        controls.Next = new PlayerCommand { Aim = controls.Next.Aim, Move = controls.Next.Move,
                            Sprint = controls.Next.Sprint, Guard = controls.Next.Guard, Interact = controls.Next.Interact };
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
                            if (kb.rKey.wasPressedThisFrame) input.Reload.Set();
                            if (kb.tabKey.wasPressedThisFrame) input.Swap.Set();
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
                            if (mouse.leftButton.wasPressedThisFrame) input.Attack.Set();
                            if (mouse.leftButton.wasReleasedThisFrame) input.Release.Set();
                            input.Guard = mouse.rightButton.isPressed;
                        }
                        input.Aim = controls.Aim;
                        if (party.ValueRO.Slot == 1) input.Aim.x += 180;
                    }
                }
                cmd.ValueRW = input;
            }
        }
    }
}
