using System.Collections.Generic;
using Emberdelve.Level;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Emberdelve.Net
{
    /// <summary>
    /// Server-decided rat nest scatters. The server (its RatNest components, which see every spawned player) decides
    /// when a nest scatters or refills; this replicator sends each decision to every client as an event, so each client
    /// runs the same seeded scatter and plays the squeak at the nest through its own WorldAudio: players near the nest
    /// hear it, distant ones do not. A periodic state snapshot covers late joiners and lost order without replaying
    /// effects. Clients never send anything: rats are pure presentation with no gameplay consequence to request.
    /// Nest ids are position hashes, identical on every peer for the same layout; unknown ids are ignored.
    /// </summary>
    public sealed class NetRatNests : MonoBehaviour
    {
        public const string EventMessage = "ember.world.rats.event.v1";
        public const string StateMessage = "ember.world.rats.state.v1";
        public const int EntryBytes = 17; // ulong id, int epoch, byte scattered, int seed
        public const int MaxNests = 256;
        private const float SnapshotInterval = 1f;
        private NetworkManager _network;
        private bool _registered, _subscribed;
        private float _nextSnapshot;

        public void Configure(NetworkManager network) { _network = network; }

        private void Update()
        {
            if (_network == null || !_network.IsListening || _network.CustomMessagingManager == null) return;
            if (!_registered)
            {
                if (_network.IsServer)
                {
                    RatNest.ScatteredAuthoritatively += OnAuthorityChange;
                    RatNest.RestoredAuthoritatively += OnAuthorityChange;
                    _subscribed = true;
                }
                else
                {
                    _network.CustomMessagingManager.RegisterNamedMessageHandler(EventMessage, ReceiveEvent);
                    _network.CustomMessagingManager.RegisterNamedMessageHandler(StateMessage, ReceiveState);
                }
                _registered = true;
            }
            if (!_network.IsServer || Time.unscaledTime < _nextSnapshot) return;
            _nextSnapshot = Time.unscaledTime + SnapshotInterval;
            int count = Mathf.Min(RatNest.Active.Count, MaxNests);
            if (count == 0) return;
            if (RatNest.Active.Count > MaxNests) Debug.LogError("Rat nest snapshot capacity exceeded");
            using (var writer = new FastBufferWriter(4 + count * EntryBytes, Allocator.Temp))
            {
                writer.WriteValueSafe(count);
                for (int i = 0; i < count; i++) WriteEntry(writer, RatNest.Active[i]);
                SendToClients(StateMessage, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private void OnAuthorityChange(RatNest nest)
        {
            if (nest == null || _network == null || !_network.IsServer || !_network.IsListening || _network.CustomMessagingManager == null) return;
            using (var writer = new FastBufferWriter(EntryBytes, Allocator.Temp))
            {
                WriteEntry(writer, nest);
                SendToClients(EventMessage, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private void SendToClients(string message, FastBufferWriter writer, NetworkDelivery delivery)
        {
            foreach (ulong client in _network.ConnectedClientsIds)
                if (client != NetworkManager.ServerClientId)
                    _network.CustomMessagingManager.SendNamedMessage(message, client, writer, delivery);
        }

        public static void WriteEntry(FastBufferWriter writer, RatNest nest) =>
            WriteEntry(writer, nest.StableId, nest.Epoch, nest.IsScattered, nest.ScatterSeed);

        public static void WriteEntry(FastBufferWriter writer, ulong id, int epoch, bool scattered, int seed)
        {
            writer.WriteValueSafe(id); writer.WriteValueSafe(epoch); writer.WriteValueSafe((byte)(scattered ? 1 : 0)); writer.WriteValueSafe(seed);
        }

        private static bool TryReadEntry(FastBufferReader reader, out ulong id, out int epoch, out bool scattered, out int seed)
        {
            reader.ReadValueSafe(out id); reader.ReadValueSafe(out epoch); reader.ReadValueSafe(out byte flag); reader.ReadValueSafe(out seed);
            scattered = flag == 1;
            return flag <= 1 && epoch >= 0;
        }

        /// <summary>One event entry, exactly; named-message readers have already consumed their header.</summary>
        public static bool TryReadEvent(FastBufferReader reader, out ulong id, out int epoch, out bool scattered, out int seed)
        {
            id = 0; epoch = 0; scattered = false; seed = 0;
            if (reader.Length - reader.Position != EntryBytes || !reader.TryBeginRead(EntryBytes)) return false;
            return TryReadEntry(reader, out id, out epoch, out scattered, out seed);
        }

        public struct Entry { public ulong Id; public int Epoch; public bool Scattered; public int Seed; }

        public static bool TryReadState(FastBufferReader reader, List<Entry> entries)
        {
            entries.Clear();
            if (reader.Length - reader.Position < 4 || !reader.TryBeginRead(4)) return false;
            reader.ReadValueSafe(out int count);
            if (count < 0 || count > MaxNests || reader.Length - reader.Position != count * EntryBytes || !reader.TryBeginRead(count * EntryBytes)) return false;
            for (int i = 0; i < count; i++)
            {
                if (!TryReadEntry(reader, out ulong id, out int epoch, out bool scattered, out int seed)) { entries.Clear(); return false; }
                entries.Add(new Entry { Id = id, Epoch = epoch, Scattered = scattered, Seed = seed });
            }
            return true;
        }

        private static RatNest Find(ulong id)
        {
            var active = RatNest.Active;
            for (int i = 0; i < active.Count; i++)
                if (active[i] != null && active[i].StableId == id) return active[i];
            return null;
        }

        private void ReceiveEvent(ulong sender, FastBufferReader reader)
        {
            if (_network.IsServer || sender != NetworkManager.ServerClientId) return;
            if (!TryReadEvent(reader, out ulong id, out int epoch, out bool scattered, out int seed)) return;
            RatNest nest = Find(id);
            if (nest != null) nest.ApplyReplicatedState(epoch, scattered, seed, playEffects: true);
        }

        private readonly List<Entry> _entries = new List<Entry>();

        private void ReceiveState(ulong sender, FastBufferReader reader)
        {
            if (_network.IsServer || sender != NetworkManager.ServerClientId) return;
            if (!TryReadState(reader, _entries)) return;
            foreach (Entry e in _entries)
            {
                RatNest nest = Find(e.Id);
                if (nest != null) nest.ApplyReplicatedState(e.Epoch, e.Scattered, e.Seed, playEffects: false);
            }
        }

        private void OnDestroy()
        {
            if (_subscribed)
            {
                RatNest.ScatteredAuthoritatively -= OnAuthorityChange;
                RatNest.RestoredAuthoritatively -= OnAuthorityChange;
            }
            if (_registered && _network != null && !_network.IsServer && _network.CustomMessagingManager != null)
            {
                _network.CustomMessagingManager.UnregisterNamedMessageHandler(EventMessage);
                _network.CustomMessagingManager.UnregisterNamedMessageHandler(StateMessage);
            }
        }
    }
}
