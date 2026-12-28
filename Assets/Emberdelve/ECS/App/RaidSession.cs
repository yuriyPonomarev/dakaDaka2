using System;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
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
        [NonSerialized] public IRaidProfile Profile;
        [NonSerialized] public LaunchMode Mode = LaunchMode.Host;
        [NonSerialized] public ushort Port;
        [NonSerialized] public string HostAddress = "127.0.0.1";
        [NonSerialized] public bool ListenExternal;
        [NonSerialized] public bool ReturnToLobby;
        public LaunchRequest Launch { get; private set; }
        public RunResultData Result { get; private set; }
        public string Failure { get; private set; }
        public bool Running => Clients != null || Server != null;
        private double receiptAt, retryAt, startedAt;
        private bool staged, connected, settled, ending;

        private void ConfigureRaid()
        {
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
                var parts = args[i].Split(':');
                if (parts.Length != 2 || !ushort.TryParse(parts[1],out Port) || Port == 0)
                    throw new ArgumentException("Invalid address:port");
                HostAddress = parts[0];
                ListenExternal = Mode != LaunchMode.Client && HostAddress == "0.0.0.0";
                if (ListenExternal) HostAddress = "127.0.0.1";
                Players = 1;
                return;
            }
        }

        private void LateUpdate()
        {
            if (!Running || Modules == null || Modules.Length == 0) return;
            ending = false;
            TickSession();
            if (ending) EndSession();
        }

        private void TickSession()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < retryAt) return;
            if (Clients.Length > 0)
            {
                var client = Clients[0].EntityManager;
                using var peers = client.CreateEntityQuery(typeof(NetworkId));
                using var replies = client.CreateEntityQuery(typeof(RaidReceipt));
                var received = replies.GetSingleton<RaidReceipt>().Result;
                if (received.Number != 0 && Result.Number == 0)
                {
                    Result = received;
                    receiptAt = now;
                }
                if (peers.TryGetSingleton<NetworkId>(out var id))
                {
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
