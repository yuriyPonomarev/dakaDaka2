#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using Emberdelve.Player;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Emberdelve.Runtime")]

namespace Emberdelve.UI
{
    public interface ISpawnEntries
    {
        void Populate(SpawnTab tab, Action<string, Func<string>> add);
    }

    public interface IHudEvents
    {
        IHudSession Current { get; }
        int NoPlayer { get; }
        int LocalPlayerId { get; }
        bool Shows(int id);
        void Toast(int id, string message);
        void Subscribe(HudController hud);
        void Unsubscribe(HudController hud);
        IHudActor LocalActor(int id);
        bool TryCombo(IHudActor actor, out int step, out int total, out float fraction);
        bool TryLocation(IHudSession session, out float yaw, out string room);
        bool CanSpawn(IHudSession session);
        ISpawnEntries Spawner(IHudSession session);
    }
}
#endif
