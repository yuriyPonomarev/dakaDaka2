using Unity.Entities;
using Unity.Networking.Transport;

namespace Emberdelve.Components
{
    public enum LaunchMode : byte { Local, Loopback, Offline, Host, Dedicated, Client }

    // One instance per world. Launch settings are never sent as gameplay state.
    public struct LaunchRequest : IComponentData
    {
        public LaunchMode Mode;
        public NetworkEndpoint Address;
        public byte SquadSize;
        public ulong Seed, RaidNumber;
    }
}
