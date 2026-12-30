#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;

namespace Emberdelve.UI
{
    public interface IBagObserver
    {
        void OnInventoryChanged(int playerId);
        void OnEquipmentChanged(int playerId, IItemCard item, bool equipped);
        void OnRunState(RunState state);
        void OnPlayerRunState(int playerId, RunState state);
    }

    public interface IBagEvents
    {
        IBagSession Current { get; }
        bool Client { get; }
        int NoPlayer { get; }
        bool Shows(int id);
        void Toast(int id, string message);
        void Subscribe(IBagObserver observer);
        void Unsubscribe(IBagObserver observer);
    }

    public static class BagPresenter
    {
        public static IBagEvents Source { internal get; set; }
    }
}
#endif
