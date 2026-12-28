using System;
using System.Net;
using System.Net.Sockets;
using Emberdelve.Components;
using Emberdelve.Feedback;
using Emberdelve.View;
using Unity.Entities;
using Unity.NetCode;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Utilities;
using Unity.Scenes;
using UnityEngine;
using World = Unity.Entities.World;

namespace Emberdelve.App
{
    // Only the standalone slice scene owns these worlds. Keep the existing bootstrap untouched.
    public sealed class SliceLauncher : MonoBehaviour
    {
        public SubScene Content;
        public Camera Camera;
        public int LootSeed = 713;
        [Range(1,3)] public int FloorNumber = 1;
        public int FloorSeedValue = 713;
#if UNITY_EDITOR
        [HideInInspector] public bool SimulateFloorTransport;
#endif
        public GameObject[] Modules;
        public GameObject DoorView, WallView, LampView, BarrelView;
        public bool SpawnChest = true;
        public GameObject PlayerView, EnemyView, ArcherView, ChestView;
        [Tooltip("Network slice test presets. Each client chooses its own kit before connecting.")]
        public SliceLoadout LocalKit, PartnerKit;
        public bool FirstPerson;
        [Range(1, 2)] public int Players = 2;
        public World Server { get; private set; }
        public World[] Clients { get; private set; }
        private bool _oldBackground;

        private void Start()
        {
            _oldBackground = Application.runInBackground;
            Application.runInBackground = true;
            ushort port;
            using (var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                port = (ushort)((IPEndPoint)socket.Client.LocalEndPoint).Port;
            var endpoint = NetworkEndpoint.LoopbackIpv4.WithPort(port);
            var original = NetworkStreamReceiveSystem.DriverConstructor;
            var auto = ClientServerBootstrap.AutoConnectPort;
            try
            {
                ClientServerBootstrap.AutoConnectPort = 0;
                var driver = new SliceDriver();
#if UNITY_EDITOR
                driver.Simulate = SimulateFloorTransport;
#endif
                NetworkStreamReceiveSystem.DriverConstructor = driver;
                Server = ClientServerBootstrap.CreateServerWorld("Slice server");
                Load(Server);
                var manager = Server.EntityManager;
                manager.CreateSingleton(new FloorSeed { Floor = FloorNumber, Seed = FloorSeedValue });
                manager.CreateSingleton(new LootRoom { Seed = unchecked((uint)LootSeed), Serial = SpawnChest ? 0u : 1u });
                manager.SetComponentData(manager.CreateEntity(typeof(NetworkStreamRequestListen)),
                    new NetworkStreamRequestListen { Endpoint = endpoint });
                Clients = new World[Mathf.Clamp(Players, 1, 2)];
                for (int i = 0; i < Clients.Length; i++)
                {
                    var world = Clients[i] = ClientServerBootstrap.CreateClientWorld("Slice client " + (i + 1));
                    Load(world);
                    manager = world.EntityManager;
                    manager.CreateSingleton(new SliceControl { Automated = Application.isBatchMode || i > 0, Preset = (int)(i == 0 ? LocalKit : PartnerKit) });
                    if (i == 0)
                    {
                        world.GetExistingSystemManaged<Emberdelve.UI.HudBindSystem>().Camera = Camera;
                        world.GetExistingSystemManaged<ViewSpawnSystem>().Pool = new SlicePresentation
                            { Chest = ChestView, Player = PlayerView, Archer = ArcherView, Enemy = EnemyView, Camera = Camera, FirstPerson = FirstPerson };
                        if (Modules != null && Modules.Length > 0)
                    {
                        var views = world.GetExistingSystemManaged<RoomViewSystem>();
                        views.Modules = Modules;
                        views.Door = DoorView;
                        views.Wall = WallView;
                        views.Lamp = LampView;
                        views.Barrel = BarrelView;
                    }
                    WorldAudio.BindListener(Camera.transform);
                    }
                    else manager.CreateEntity(typeof(ObserverClient));
                    manager.SetComponentData(manager.CreateEntity(typeof(NetworkStreamRequestConnect)),
                        new NetworkStreamRequestConnect { Endpoint = endpoint });
                }
            }
            finally
            {
                ClientServerBootstrap.AutoConnectPort = auto;
                NetworkStreamReceiveSystem.DriverConstructor = original;
            }
        }

        private void Load(World world)
        {
            var rate = new ClientServerTickRate
            {
                SimulationTickRate = SliceRoom.Hz, NetworkTickRate = SliceRoom.Hz,
                MaxSimulationStepsPerFrame = 8, MaxSimulationStepBatchSize = 1,
                PredictedFixedStepSimulationTickRatio = 1
            };
            rate.ResolveDefaults();
            var manager = world.EntityManager;
            using var rates = manager.CreateEntityQuery(typeof(ClientServerTickRate));
            if (rates.IsEmptyIgnoreFilter) manager.CreateSingleton(rate);
            else rates.SetSingleton(rate);
            SceneSystem.LoadSceneAsync(world.Unmanaged, Content.SceneGUID);
        }

        private void OnDestroy()
        {
            if (Clients != null)
                foreach (var world in Clients)
                    if (world != null && world.IsCreated) world.Dispose();
            if (Server != null && Server.IsCreated) Server.Dispose();
            Application.runInBackground = _oldBackground;
        }

        // Force UDP rather than the in-process IPC shortcut. Simulator settings belong to
        // these client drivers only and never change global Multiplayer Play Mode preferences.
        private sealed class SliceDriver : INetworkStreamDriverConstructor
        {
#if UNITY_EDITOR
            public bool Simulate;
#endif
            public void CreateClientDriver(World world, ref NetworkDriverStore drivers, NetDebug debug)
            {
                var settings = DefaultDriverBuilder.GetNetworkClientSettings();
#if UNITY_EDITOR
                settings.WithSimulatorStageParameters(256, packetDelayMs: Simulate ? 75 : 0,
                    packetDropPercentage: Simulate ? 1 : 0, randomSeed: (uint)world.SequenceNumber + 123);
                settings.WithNetworkSimulatorParameters(0, 0);
                var instance = new NetworkDriverStore.NetworkDriverInstance
                    { driver = NetworkDriver.Create(new UDPNetworkInterface(), settings) };
                DefaultDriverBuilder.CreateClientSimulatorPipelines(ref instance);
                drivers.RegisterDriver(Unity.NetCode.TransportType.Socket, instance);
#else
                DefaultDriverBuilder.RegisterClientUdpDriver(world, ref drivers, debug, settings);
#endif
            }

            public void CreateServerDriver(World world, ref NetworkDriverStore drivers, NetDebug debug) =>
                DefaultDriverBuilder.RegisterServerUdpDriver(world, ref drivers, debug, DefaultDriverBuilder.GetNetworkServerSettings());
        }
    }
}
