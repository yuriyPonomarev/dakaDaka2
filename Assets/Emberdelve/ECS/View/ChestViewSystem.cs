using Emberdelve.Components;
using Emberdelve.Interaction;
using Unity.Entities;
using Unity.NetCode;
using UnityEngine;

namespace Emberdelve.View
{
    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class ChestViewSystem : SystemBase
    {
        private GameObject chest;
        private Transform hinge;
        private bool opened;

        private static Transform Hinge(Transform body)
        {
            var lid = body.Find("Lid");
            if (!lid) return null;
            var parts = lid.GetComponentsInChildren<Renderer>(true);
            if (parts.Length == 0) return null;
            // TreasureChest is authored with both origins at its foot and its front facing +Z.
            var bounds = parts[0].bounds;
            for (int i = 1; i < parts.Length; ++i) bounds.Encapsulate(parts[i].bounds);
            var pivot = new GameObject("LidHinge").transform;
            pivot.SetParent(body,false);
            pivot.position = new Vector3(bounds.center.x, bounds.min.y, bounds.min.z);
            lid.SetParent(pivot,true);
            return pivot;
        }

        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null || !pool.Chest) return;
            foreach (var markers in SystemAPI.Query<DynamicBuffer<NearbyLoot>>().WithAll<GhostOwnerIsLocal>())
            foreach (var marker in markers)
            {
                if (marker.Kind != ContainerKind.Chest) continue;
                if (!chest)
                {
                    chest = Object.Instantiate(pool.Chest);
                    hinge = Hinge(chest.transform);
                    opened = marker.Open;
                    if (opened) ChestLidDriver.Open(hinge, true);
                    foreach (var collider in chest.GetComponentsInChildren<Collider>()) collider.enabled = false;
                }
                chest.SetActive(true);
                chest.transform.position = (Vector3)marker.Position - Vector3.up * .43f;
                if (marker.Open && !opened)
                {
                    ChestLidDriver.Open(hinge, false);
                    opened = true;
                }
                return;
            }
            if (chest) chest.SetActive(false);
        }

        protected override void OnDestroy()
        {
            if (chest) Object.Destroy(chest);
        }
    }
}
