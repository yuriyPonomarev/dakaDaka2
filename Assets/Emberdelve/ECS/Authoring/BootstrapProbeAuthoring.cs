using Emberdelve.Components;
using Unity.Entities;
using UnityEngine;

namespace Emberdelve.Authoring
{
    public sealed class BootstrapProbeAuthoring : MonoBehaviour
    {
        private sealed class ProbeBaker : Baker<BootstrapProbeAuthoring>
        {
            public override void Bake(BootstrapProbeAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.None), new BootstrapProbe { Revision = 1 });
            }
        }
    }
}
