using Unity.Entities;
using Unity.NetCode;

namespace Emberdelve.Components
{
    public struct ProbeReadyRpc : IRpcCommand
    {
        public uint Revision;
    }

    // Baked only into the step 2 test SubScene. No marker in the real lobby or raid.
    public struct BootstrapProbe : IComponentData
    {
        public uint Revision;
    }
}
