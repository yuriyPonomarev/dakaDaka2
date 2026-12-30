using System;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using ConnectionState = Emberdelve.Components.ConnectionState;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.App
{
    // Only the offline server has an adapter. No inventory document comes from a network peer.
    public interface IRaidProfile
    {
        bool Stage(EntityManager server, Entity connection, int preset, out string error);
        bool Finish(EntityManager server, Entity connection, RunResultData result, out string error);
        void Abort(bool admitted);
    }

    public sealed partial class SliceLauncher
    {
        public const string SceneName = "NetworkFloor";
        public static Func<SliceLauncher,IRaidProfile> OpenProfile;
        public static Func<SliceLauncher,bool> TakeLobbyConnection;
        public Action LobbyConnected;
        public Action<string> LobbyClosed;
        [NonSerialized] public IRaidProfile Profile;
        [NonSerialized] public LaunchMode Mode = LaunchMode.Host;
        [NonSerialized] public ushort Port;
        [NonSerialized] public uint LocalSkills;
        [NonSerialized] public string HostAddress = "127.0.0.1";
        [NonSerialized] public bool ListenExternal;
        [NonSerialized] public bool ReturnToLobby;
        public LaunchRequest Launch { get; private set; }
        public RunResultData Result { get; private set; }
        public string Failure { get; private set; }
        public bool Running => Clients != null || Server != null;
        private double receiptAt, retryAt, startedAt;
        private bool staged, admitted, connected, settled, ending;
        private string quitFile;
        private double nextQuitCheck;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private ulong observedRaid;
        private double nextObservation;
#endif

        private void ConfigureRaid()
        {
            if (TakeLobbyConnection?.Invoke(this) == true) return;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-ember-ecs-raid")
                {
                    Profile = OpenProfile?.Invoke(this);
                    if (Profile == null) throw new InvalidOperationException("Start the offline raid through preparation");
                    Mode = LaunchMode.Offline;
                    ReturnToLobby = true;
                    return;
                }
                if (args[i] != "-ember-ecs-server" && args[i] != "-ember-ecs-client" && args[i] != "-ember-ecs-host") continue;
                Mode = args[i] == "-ember-ecs-server" ? LaunchMode.Dedicated :
                    args[i] == "-ember-ecs-host" ? LaunchMode.Host : LaunchMode.Client;
                if (++i >= args.Length) throw new ArgumentException("Expected address:port");
                if (string.IsNullOrWhiteSpace(args[i]) ||
                    !Net.Rules.NetEndpoint.TryParse(args[i],out HostAddress,out int port,out _))
                    throw new ArgumentException("Expected an IPv4 address and a valid port");
                Port = (ushort)port;
                ListenExternal = Mode != LaunchMode.Client && HostAddress == "0.0.0.0";
                if (ListenExternal) HostAddress = "127.0.0.1";
                Players = 1;
                int hero = Array.IndexOf(args, "-ember-class");
                if (hero >= 0 && hero + 1 < args.Length)
                {
                    LocalKit = args[hero + 1] switch
                    {
                        "archer" => SliceLoadout.Archer,
                        "warrior" => SliceLoadout.Warrior,
                        _ => throw new ArgumentException("Expected warrior or archer")
                    };
                }
                int stop = Array.IndexOf(args, "-ember-ecs-quit-file");
                if (Mode == LaunchMode.Dedicated && stop >= 0 && stop+1 < args.Length)
                    quitFile = System.IO.Path.GetFullPath(args[stop+1]);
                return;
            }
            // Entering NetworkFloor through preparation has a live departure lease.
            // A direct scene or test launch must retain its own role and player count.
            if (Profile == null && OpenProfile?.Invoke(this) is IRaidProfile selected)
            {
                Profile = selected;
                ReturnToLobby = true;
                Mode = LaunchMode.Offline;
            }
            else if (Mode == LaunchMode.Host && Players == 1 && Port == 0) Mode = LaunchMode.Offline;
        }

        private void LateUpdate()
        {
            if (!Running || !HasDungeon) return;
            ending = false;
            TickSession();
            PresentArrival();
            if (ending) EndSession();
        }

        private void TickSession()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (quitFile != null && now >= nextQuitCheck)
            {
                nextQuitCheck = now + .5;
                if (System.IO.File.Exists(quitFile)) { ending = true; Application.Quit(); return; }
            }
            if (now < retryAt || !ContentReady(now)) return;
            // Staging copies the loadout. A disconnection before the server admits
            // the player must return the lease and the original equipment.
            if (Profile != null && staged && !admitted)
            {
                using var members = Server.EntityManager.CreateEntityQuery(typeof(ConnectionState),typeof(NetworkStreamInGame));
                admitted = members.TryGetSingleton<ConnectionState>(out var member) && member.Character != Entity.Null;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (admitted && Launch.Mode == LaunchMode.Offline && Launch.RaidNumber != observedRaid && now >= nextObservation)
            {
                nextObservation = now + .25;
                if (ModularOfflineRunProof.Observe(Server, Launch.RaidNumber)) observedRaid = Launch.RaidNumber;
            }
#endif
            if (Clients.Length > 0)
            {
                var received = clientReceipts.GetSingleton<RaidReceipt>().Result;
                if (Mode != LaunchMode.Offline && LobbyClosed != null && !connected && UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                {
                    ending = true;
                    return;
                }
                if (received.Number != 0 && Result.Number == 0)
                {
                    Result = received;
                    receiptAt = now;
                }
                if (clientPeers.TryGetSingleton<NetworkId>(out var id))
                {
                    if (!connected) LobbyConnected?.Invoke();
                    connected = true;
                    if (Profile != null && !staged) StageProfile(id.Value);
                }
                else if (Result.Number == 0 && (connected || now-startedAt > 120))
                {
                    Failure = "Raid connection lost";
                    ending = true;
                    return;
                }
                if (Result.Number == 0) return;
            }
            if (Server != null)
            {
                var em = Server.EntityManager;
                using var sent = em.CreateEntityQuery(typeof(ResultSent));
                if (sent.IsEmptyIgnoreFilter) return;
                if (Profile != null && !settled)
                {
                    var peer = sent.GetSingletonEntity();
                    var actual = em.GetComponentData<ResultSent>(peer).Result;
                    if (actual.Number != Result.Number || actual.Player != Result.Player) return;
                    if (!Profile.Finish(em,peer,actual,out string error))
                    {
                        if (Failure != error) Debug.LogError("[Raid] " + error);
                        Failure = error;
                        retryAt = now+2;
                        return;
                    }
                    Failure = null;
                    settled = true;
                }
                if (receiptAt == 0) receiptAt = now;
                using var confirmed = em.CreateEntityQuery(typeof(ResultAccepted),typeof(ResultSent));
                if (confirmed.CalculateEntityCount() < sent.CalculateEntityCount() && now-receiptAt < 5) return;
                if (Clients.Length == 0 && Result.Number == 0)
                {
                    using var rows = sent.ToComponentDataArray<ResultSent>(Unity.Collections.Allocator.Temp);
                    Result = rows[0].Result;
                }
            }
            if (now-receiptAt >= .75) ending = true;
        }

        private void StageProfile(int player)
        {
            var em = Server.EntityManager;
            using var book = em.CreateEntityQuery(typeof(ItemRecipes));
            if (book.IsEmptyIgnoreFilter) return;
            using var peers = em.CreateEntityQuery(typeof(NetworkId));
            using var connections = peers.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (var connection in connections)
            {
                if (em.GetComponentData<NetworkId>(connection).Value != player) continue;
                if (Profile.Stage(em,connection,(int)LocalKit,out string error)) staged = true;
                else
                {
                    Failure = error;
                    Debug.LogError("[Raid] Entry refused: " + error);
                    ending = true;
                }
                return;
            }
        }

        private void EndSession()
        {
            CloseSession();
            if (ReturnToLobby) SceneManager.LoadScene("Lobby");
        }
    }
}
