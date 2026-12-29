using System;
using System.Net;
using System.Net.Sockets;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using Unity.Networking.Transport;

namespace Emberdelve.App
{
    // Lobby and local cues start here. SliceLauncher owns the network worlds.
    public sealed class GameBootstrap : ClientServerBootstrap
    {
        public const string LoopbackFlag = "-ember-ecs-loopback";
#if UNITY_EDITOR
        public const string EditorProbeKey = "Emberdelve.EcsProbe.Loopback";
#endif

        public static LaunchMode RequestedMode(string[] arguments)
        {
            return Array.IndexOf(arguments, LoopbackFlag) >= 0 ? LaunchMode.Loopback : LaunchMode.Local;
        }

        internal static LaunchMode CurrentMode()
        {
#if UNITY_EDITOR
            if (UnityEngine.Application.isBatchMode && UnityEditor.SessionState.GetBool(EditorProbeKey, false))
                return LaunchMode.Loopback;
#endif
            return RequestedMode(Environment.GetCommandLineArgs());
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void BindPresentation()
        {
            Feedback.WorldAudio.BlocksSound = View.SceneSurfaces.BlocksSound;
            Feedback.WorldAudio.Roof = View.SceneSurfaces.HasRoof;
            Feedback.WorldAudio.Ground = View.SceneSurfaces.FindFooting;
            Feedback.WorldAudio.SurfaceSound = View.FootstepSurface.FromSupport;
        }

        public override bool Initialize(string defaultWorldName)
        {
            if (CurrentMode() == LaunchMode.Local)
            {
                var local = CreateLocalWorld(defaultWorldName);
                Install(local, new LaunchRequest { Mode = LaunchMode.Local });
                LocalCues.Bind(local);
                return true;
            }

            // IPC and UDP share this non-zero loopback port. Never bind to a LAN interface.
            AutoConnectPort = 0;
            ushort port;
            using (var socket = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                port = (ushort)((IPEndPoint)socket.Client.LocalEndPoint).Port;

            var request = new LaunchRequest
            {
                Mode = LaunchMode.Loopback,
                Address = NetworkEndpoint.LoopbackIpv4.WithPort(port),
                SquadSize = 1,
                Seed = 1
            };
            var server = CreateServerWorld("Emberdelve Server");
            Install(server, request);
            var listen = server.EntityManager.CreateEntity(typeof(NetworkStreamRequestListen));
            server.EntityManager.SetComponentData(listen, new NetworkStreamRequestListen { Endpoint = request.Address });

            var client = CreateClientWorld("Emberdelve Client");
            Install(client, request);
            World.DefaultGameObjectInjectionWorld = client;
            var connect = client.EntityManager.CreateEntity(typeof(NetworkStreamRequestConnect));
            client.EntityManager.SetComponentData(connect, new NetworkStreamRequestConnect { Endpoint = request.Address });
            return true;
        }

        private static void Install(World world, LaunchRequest value)
        {
            var manager = world.EntityManager;
            manager.SetComponentData(manager.CreateEntity(typeof(LaunchRequest)), value);
        }
    }
}
