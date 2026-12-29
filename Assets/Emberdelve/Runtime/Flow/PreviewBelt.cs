#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Player;
using Emberdelve.UI;
using UnityEngine;

namespace Emberdelve.Flow
{
    internal sealed class PreviewBelt : QuickAccessWheelView.IPreviewBelt
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install() => QuickAccessWheelView.Preview = new PreviewBelt();

        private HotbarController _controller;
        public bool TryReadOpen()
        {
            _controller = HotbarController.Local;
            if (!_controller || !_controller.isActiveAndEnabled || !_controller.Bag ||
                !_controller.TryGetComponent<PlayerRig>(out var actor) || !actor.IsAlive || !actor.IsInPlay)
                _controller = null;
            return _controller && _controller.WheelOpen;
        }

        public bool ShowStrip => _controller && PlayerView.SceneMode == Components.LaunchMode.Client && !InventoryInputFocus.OwnsEscape;
        public string Held => _controller.Bag.HeldItem ? _controller.Bag.HeldItem.displayName : "weapon";
        public int Group => _controller.WheelGroup;
        public int Selection => _controller.WheelSelection;
        public bool Assigning => _controller.Assigning;
        public void Read(int slot, out IItemCard item, out int count, out IItemDescription instance)
        {
            bool found = _controller.Bag.Hotbar.TryGetStack(slot, out var stack);
            item = found ? stack.Item : null;
            count = found ? stack.Count : 0;
            instance = found ? stack.Instance : null;
        }
    }
}
#endif
