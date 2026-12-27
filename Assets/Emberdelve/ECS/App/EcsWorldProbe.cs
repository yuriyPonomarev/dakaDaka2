using System;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;

namespace Emberdelve.App
{
    // Attached only to the standalone test scene, never to the lobby or a raid.
    public sealed class EcsWorldProbe : MonoBehaviour
    {
        public static string Result { get; private set; }
        private double _deadline;
        private double _next;
        private bool _loopback;

        private void Awake()
        {
            Result = null;
            _deadline = Time.realtimeSinceStartupAsDouble + 90;
            _loopback = GameBootstrap.CurrentMode() == LaunchMode.Loopback;
        }

        private void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (Result != null || now < _next) return;
            _next = now + .1;
            try
            {
                if (CheckWorlds(out string status)) Finish(true, status);
                else if (now > _deadline) Finish(false, status);
            }
            catch (Exception error) { Finish(false, error.ToString()); }
        }

        private void Finish(bool ok, string status)
        {
            Result = (ok ? "PASS " : "FAIL ") + status;
            Debug.Log("[EcsWorldProbe] " + Result);
#if !UNITY_EDITOR
            if (Application.isBatchMode && Array.IndexOf(Environment.GetCommandLineArgs(), "-ember-ecs-proof") >= 0)
                Application.Quit(ok ? 0 : 1);
#endif
        }

        private bool CheckWorlds(out string status)
        {
            int local = 0, server = 0, client = 0, scenes = 0, drivers = 0, requests = 0;
            int serverId = 0, clientId = 0;
            foreach (var world in World.All)
            {
                if (!world.IsCreated) continue;
                bool isServer = world.IsServer();
                bool isClient = world.IsClient();
                if (isServer) server++;
                if (isClient) client++;
                if (!isServer && !isClient)
                {
                    if (world.Flags != WorldFlags.Game) continue;
                    local++;
                }
                var manager = world.EntityManager;
                if (Singleton(manager, out LaunchRequest request) &&
                    request.Mode == (_loopback ? LaunchMode.Loopback : LaunchMode.Local))
                    requests++;
                if (Singleton(manager, out BootstrapProbe probe) && probe.Revision == 1) scenes++;
                using var driver = manager.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamDriver>());
                drivers += driver.CalculateEntityCount();
                using var joined = manager.CreateEntityQuery(ComponentType.ReadOnly<NetworkStreamInGame>(),
                    ComponentType.ReadOnly<NetworkStreamConnection>(), ComponentType.ReadOnly<NetworkId>());
                if (joined.CalculateEntityCount() != 1) continue;
                int id = joined.GetSingleton<NetworkId>().Value;
                if (isServer) serverId = id;
                if (isClient) clientId = id;
            }
            status = $"local={local} server={server} client={client} scenes={scenes} requests={requests} " +
                     $"drivers={drivers} serverId={serverId} clientId={clientId}";
            if (!_loopback)
                return local == 1 && server == 0 && client == 0 && scenes == 1 && requests == 1 && drivers == 0;
            return local == 0 && server == 1 && client == 1 && scenes == 2 && requests == 2 && drivers == 2
                   && serverId > 0 && serverId == clientId;
        }

        private static bool Singleton<T>(EntityManager manager, out T value) where T : unmanaged, IComponentData
        {
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<T>());
            value = default;
            if (query.CalculateEntityCount() != 1) return false;
            value = query.GetSingleton<T>();
            return true;
        }
    }
}
