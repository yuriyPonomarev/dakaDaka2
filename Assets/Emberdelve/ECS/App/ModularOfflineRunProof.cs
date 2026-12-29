#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Emberdelve.Components;
using Unity.Entities;
using UnityEngine;

namespace Emberdelve.App
{
    // One observation per actual start. Explicit seed replays are valid and reported separately.
    internal static class ModularOfflineRunProof
    {
        private static ulong previous;
        private static int seed;
        private static uint layout;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => previous = 0;

        internal static bool Observe(World server, ulong number)
        {
            if (previous == number) return true;
            var em = server.EntityManager;
            using var raids = em.CreateEntityQuery(typeof(RaidState));
            using var floors = em.CreateEntityQuery(typeof(FloorPhase));
            using var maps = em.CreateEntityQuery(typeof(FloorMap));
            using var grids = em.CreateEntityQuery(typeof(NavGrid));
            if (!raids.TryGetSingleton<RaidState>(out var state) || state.Phase != RaidPhase.Running ||
                !floors.TryGetSingleton<FloorPhase>(out var floor) || floor.Number != 1 || floor.Status != FloorStatus.Ready ||
                !maps.TryGetSingleton<FloorMap>(out var map) || !map.Plan.IsCreated ||
                !grids.TryGetSingleton<NavGrid>(out var grid) || !grid.Graph.IsCreated) return false;
            var message = map.Plan.Value.Message;
            if (message.Floor != floor.Number) return false;
            var variation = previous == 0 ? "first" : message.Seed == seed ? "repeat-seed" :
                layout == message.Layout ? "repeat-layout" : "changed";
            Debug.Log($"[modular-offline-proof] run-started raid={number} seed={message.Seed} hash={message.Layout} previous={previous} variation={variation}");
            previous = number;
            seed = message.Seed;
            layout = message.Layout;
            return true;
        }
    }
}
#endif
