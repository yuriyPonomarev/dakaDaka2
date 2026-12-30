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
    // The enabled scene launcher owns the client camera and the session worlds.
    public sealed partial class SliceLauncher : MonoBehaviour
    {
        public SubScene Content;
        public Camera Camera;
        public int LootSeed = 713;
        [Range(1,3)] public int FloorNumber = 1;
        public int FloorSeedValue = 713;
#if UNITY_EDITOR
        [HideInInspector] public bool SimulateFloorTransport;
#endif
        // Keep only resource keys in the scene. The client resolves one floor at a time.
        public string[] ModuleCatalogs;
        private bool HasDungeon => ModuleCatalogs != null && ModuleCatalogs.Length != 0;
        public GameObject DoorView, WallView, LampView;
        public Mesh BarrelMesh;
        public Material BarrelSurface;
        public ScriptableObject InventoryCatalog, WarriorClass, ArcherClass;
        public bool SpawnChest = true;
        public GameObject PlayerView, EnemyView, ArcherView, ChestView;
        [Tooltip("Network slice test presets. Each client chooses its own kit before connecting.")]
        public SliceLoadout LocalKit, PartnerKit;
        public bool FirstPerson;
        [Range(1, 2)] public int Players = 2;
        public World Server { get; private set; }
        public World[] Clients { get; private set; }
        // Secondary launchers in the same process (observers and test peers)
        // cannot change the active scene's presentation and input policy.
        private static SliceLauncher sceneOwner;
        public static LaunchMode SceneMode =>
            sceneOwner && sceneOwner.Running ? sceneOwner.Launch.Mode : LaunchMode.Offline;

        // Only the first client owns the scene camera. A server or observer has no local actor.
        public static SliceLauncher Presented => sceneOwner && sceneOwner.Running ? sceneOwner : null;
        public World PresentedClient => Clients != null && Clients.Length > 0 &&
            Clients[0]?.IsCreated == true ? Clients[0] : null;

        public int FindLocalActor(out Entity actor)
        {
            actor = Entity.Null;
            var world = PresentedClient;
            if (world == null) return 0;
            using var local = world.EntityManager.CreateEntityQuery(typeof(GhostOwnerIsLocal),
                typeof(PlayerIdentity), typeof(PlayerCommand), typeof(MoveState));
            int count = local.CalculateEntityCount();
            if (count == 1) actor = local.GetSingletonEntity();
            return count;
        }

        private bool _oldBackground;
        private EntityQuery clientPeers, clientReceipts;

        private void Start()
        {
            _oldBackground = Application.runInBackground;
            if (Camera && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Camera.enabled = false;
            if (HasDungeon) ConfigureRaid();
            StartSession();
        }

        public void StartSession()
        {
            if (Running) throw new InvalidOperationException("The session already owns worlds");
            Result = default;
            Failure = null;
            receiptAt = retryAt = 0;
            staged = admitted = connected = settled = false;
            Application.runInBackground = true;
            ushort port = Port;
            if (port == 0)
            {
                if (Mode == LaunchMode.Client) throw new ArgumentException("Client port required");
                using var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                port = (ushort)((IPEndPoint)socket.Client.LocalEndPoint).Port;
            }
            if (!NetworkEndpoint.TryParse(HostAddress,port,out var endpoint,NetworkFamily.Ipv4))
                throw new ArgumentException("IPv4 address required");
            var request = new LaunchRequest { Mode = Mode, Address = endpoint, Seed = unchecked((uint)FloorSeedValue),
                RaidNumber = Mode == LaunchMode.Client ? 0 : (BitConverter.ToUInt64(Guid.NewGuid().ToByteArray(),0) | 1UL),
                SquadSize = (byte)(Mode == LaunchMode.Offline ? 1 : 2) };
            Launch = request;
            var original = NetworkStreamReceiveSystem.DriverConstructor;
            var auto = ClientServerBootstrap.AutoConnectPort;
            try
            {
                ClientServerBootstrap.AutoConnectPort = 0;
                var driver = new SliceDriver { Offline = Mode == LaunchMode.Offline };
#if UNITY_EDITOR
                driver.Simulate = SimulateFloorTransport;
#endif
                NetworkStreamReceiveSystem.DriverConstructor = driver;
                EntityManager manager;
                if (Mode != LaunchMode.Client)
                {
                    Server = ClientServerBootstrap.CreateServerWorld("Slice server");
                    Load(Server);
                    manager = Server.EntityManager;
                    manager.CreateSingleton(request);
                    if (Profile != null) manager.CreateEntity(typeof(PreparedRaid));
                    manager.CreateSingleton(new FloorSeed { Floor = FloorNumber, Seed = FloorSeedValue });
                    manager.CreateSingleton(new LootRoom { Seed = unchecked((uint)LootSeed), Serial = SpawnChest ? 0u : 1u });
                    var listen = ListenExternal ? NetworkEndpoint.AnyIpv4.WithPort(port) : endpoint;
                    manager.SetComponentData(manager.CreateEntity(typeof(NetworkStreamRequestListen)),
                        new NetworkStreamRequestListen { Endpoint = listen });
                }
                Clients = new World[Mode == LaunchMode.Dedicated ? 0 :
                    Mode == LaunchMode.Offline || Mode == LaunchMode.Client ? 1 : Mathf.Clamp(Players,1,2)];
                for (int i = 0; i < Clients.Length; i++)
                {
                    var world = Clients[i] = ClientServerBootstrap.CreateClientWorld("Slice client " + (i + 1));
                    Load(world);
                    manager = world.EntityManager;
                    manager.CreateSingleton(request);
                    manager.CreateSingleton(new RaidReceipt());
                    manager.CreateSingleton(new SliceControl { Automated = Application.isBatchMode || i > 0,
                        Preset = (int)(i == 0 ? LocalKit : PartnerKit), Skills = i == 0 ? LocalSkills : 0 });
                    if (i == 0)
                    {
                        clientPeers = manager.CreateEntityQuery(typeof(NetworkId));
                        clientReceipts = manager.CreateEntityQuery(typeof(RaidReceipt));
                    }
                    if (i == 0 && Camera)
                    {
                        var hud = world.GetExistingSystemManaged<Emberdelve.UI.HudBindSystem>();
                        hud.Camera = Camera;
                        hud.Catalog = InventoryCatalog;
                        hud.Hero = LocalKit == SliceLoadout.Archer ? ArcherClass : WarriorClass;
                        world.GetExistingSystemManaged<ViewSpawnSystem>().Pool = new SlicePresentation
                            { Chest = ChestView, Player = PlayerView, Archer = ArcherView, Enemy = EnemyView, Camera = Camera, FirstPerson = FirstPerson };
                        if (HasDungeon)
                        {
                            var views = world.GetExistingSystemManaged<RoomViewSystem>();
                            views.ModuleCatalogs = ModuleCatalogs;
                            hud.ModuleName = views.GetModuleName;
                            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                                floorView = views;
                            views.Door = DoorView;
                            views.Wall = WallView;
                            views.Lamp = LampView;
                            views.BarrelMesh = BarrelMesh;
                            views.BarrelSurface = BarrelSurface;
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
            if (isActiveAndEnabled && (!sceneOwner || !sceneOwner.Running)) sceneOwner = this;
            startedAt = Time.realtimeSinceStartupAsDouble;
            // Keep the prepared kit in escrow until both local worlds can read the scene.
            waitingForContent = ReturnToLobby && Mode == LaunchMode.Offline && Profile != null;
        }

        private Entity serverContent, clientContent;
        private bool waitingForContent;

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
            var handle = SceneSystem.LoadSceneAsync(world.Unmanaged, Content.SceneGUID);
            if (world == Server) serverContent = handle;
            else if (Clients[0] == world) clientContent = handle;
        }

        private bool ContentReady(double now)
        {
            if (!waitingForContent) return true;
            var server = SceneSystem.GetSceneStreamingState(Server.Unmanaged, serverContent);
            var client = SceneSystem.GetSceneStreamingState(Clients[0].Unmanaged, clientContent);
            bool missingViews = HasDungeon && SlicePresentation.CreateMonster == null;
            if (!missingViews && server == SceneSystem.SceneStreamingState.LoadedSuccessfully &&
                client == SceneSystem.SceneStreamingState.LoadedSuccessfully)
            {
                waitingForContent = false;
                return true;
            }

            if (missingViews || Failed(server) || Failed(client) || now - startedAt >= 120)
            {
                Failure = "Could not load the dungeon. Returned to lobby.";
                Debug.LogError($"[Raid] {Failure} server={server} client={client} missingViews={missingViews}");
                ending = true;
            }
            return false;

            static bool Failed(SceneSystem.SceneStreamingState state) =>
                state == SceneSystem.SceneStreamingState.FailedLoadingSceneHeader ||
                state == SceneSystem.SceneStreamingState.LoadedWithSectionErrors;
        }

        private void OnApplicationQuit() => CloseSession();
        private void OnDestroy() => CloseSession();

        public void CloseSession()
        {
            if (sceneOwner == this) sceneOwner = null;
            ReleaseArrival();
            if (!Running) return;
            if (Profile != null && !settled && Result.Number == 0) Profile.Abort(admitted);
            // Unity can tear down the NetCode worlds before scene OnDestroy on Play mode exit.
            if (Clients != null && Clients.Length > 0 && Clients[0]?.IsCreated == true)
            {
                if (clientPeers != default) clientPeers.Dispose();
                if (clientReceipts != default) clientReceipts.Dispose();
            }
            clientPeers = clientReceipts = default;
            if (Clients != null) foreach (var world in Clients) DisposeWorld(world);
            DisposeWorld(Server);
            Clients = null;
            Server = null;
            Profile = null;
            Application.runInBackground = _oldBackground;
            var closed = LobbyClosed;
            LobbyClosed = null;
            LobbyConnected = null;
            closed?.Invoke(Failure);
        }

        private static void DisposeWorld(World world)
        {
            if (world == null || !world.IsCreated) return;
            ScriptBehaviourUpdateOrder.RemoveWorldFromCurrentPlayerLoop(world);
            world.Dispose();
        }

        // Local raids keep normal NetCode prediction and server authority on an in-process transport.
        // Network sessions and simulated links still use UDP.
        private sealed class SliceDriver : INetworkStreamDriverConstructor
        {
#if UNITY_EDITOR
            public bool Simulate;
#endif
            public bool Offline;
            public void CreateClientDriver(World world, ref NetworkDriverStore drivers, NetDebug debug)
            {
                var settings = DefaultDriverBuilder.GetNetworkClientSettings();
                if (Offline)
                {
                    DefaultDriverBuilder.RegisterClientIpcDriver(world,ref drivers,debug,settings);
                    return;
                }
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

            public void CreateServerDriver(World world, ref NetworkDriverStore drivers, NetDebug debug)
            {
                var settings = DefaultDriverBuilder.GetNetworkServerSettings();
                if (Offline) DefaultDriverBuilder.RegisterServerIpcDriver(world,ref drivers,debug,settings);
                else DefaultDriverBuilder.RegisterServerUdpDriver(world,ref drivers,debug,settings);
            }
        }
    }
}
