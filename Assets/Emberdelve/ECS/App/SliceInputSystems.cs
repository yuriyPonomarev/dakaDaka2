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
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SliceControl>();
        public void OnUpdate(ref SystemState state)
        {
            ref var controls = ref SystemAPI.GetSingletonRW<SliceControl>().ValueRW;
            if (!controls.Automated && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                controls.Locked = !controls.Locked;
            foreach (var (_, actor) in SystemAPI.Query<RefRO<PlayerCommand>>().WithAll<GhostOwnerIsLocal>().WithEntityAccess())
                SystemAPI.SetComponentEnabled<InputLocked>(actor, controls.Locked);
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
                if (!SystemAPI.IsComponentEnabled<InputLocked>(actor))
                {
                    if (controls.Automated)
                    {
                        input = controls.Next;
                        input.Aim.x += party.ValueRO.Slot == 1 ? 180 : 0;
                        controls.Next.Attack = controls.Next.Jump = controls.Next.Crouch = default;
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
                            if (kb.spaceKey.wasPressedThisFrame) input.Jump.Set();
                            if (kb.leftCtrlKey.wasPressedThisFrame || kb.cKey.wasPressedThisFrame) input.Crouch.Set();
                        }
                        if (mouse != null)
                        {
                            var delta = mouse.delta.ReadValue();
                            controls.Aim += new float2(delta.x, -delta.y) * .1f;
                            controls.Aim.y = math.clamp(controls.Aim.y, -85f, 85f);
                            if (mouse.leftButton.wasPressedThisFrame) input.Attack.Set();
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
