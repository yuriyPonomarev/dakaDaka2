using UnityEngine;

namespace Emberdelve.Combat
{
    public interface IMoveFlowSource
    {
        float GetMoveFlowFactor();
    }

    public interface IMovementStatus
    {
        float SpeedMultiplier { get; }
    }
}

namespace Emberdelve.InputLayer
{
    /// <summary>Frame sampled by the host of a training scene. Device bindings stay in the application.</summary>
    public interface IPreviewControls
    {
        Vector2 Move { get; }
        Vector2 Look { get; }
        bool JumpPressed { get; }
        bool SprintHeld { get; }
        bool CrouchPressed { get; }
        void SetGameplayInputEnabled(bool enabled);
        bool GameplayInputEnabled { get; }
        bool PrimaryPressed { get; }
        bool PrimaryHeld { get; }
        bool PrimaryReleased { get; }
        bool SecondaryHeld { get; }
        bool InteractPressed { get; }
        bool InteractHeld { get; }
        bool ReloadHeld { get; }
        bool ReloadPressed { get; }
        bool SwapPressed { get; }
        bool Skill1Pressed { get; }
        bool Skill2Pressed { get; }
        bool InventoryPressed { get; }
        bool PausePressed { get; }
        bool InventoryFocused { get; }
        bool QuickWheelCaptured { get; set; }
        Vector2 PointerPosition { get; }
        bool QuickWheelHeld(int group);
        bool QuickWheelPressed(int group);
        bool SlotPressed(int index);
        string SkillKeyLabel(int slot);
    }
}
