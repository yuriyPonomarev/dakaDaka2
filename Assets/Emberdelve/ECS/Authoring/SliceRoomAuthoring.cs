using Emberdelve.Components;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEngine;

namespace Emberdelve.Authoring
{
    public interface IItemRecipes
    {
        BlobAssetReference<ItemBook> Build(System.Action<Object> track);
    }

    public sealed class SliceRoomAuthoring : MonoBehaviour
    {
        [System.Serializable]
        public struct Box
        {
            public Vector3 Center, Size;
            public Quaternion Rotation;
            public bool Door;
        }
        public Box[] Geometry;
        public bool Dungeon;
        public GameObject Player, Enemy;
        public GameObject[] Loadouts = System.Array.Empty<GameObject>();

        private sealed class RoomBaker : Baker<SliceRoomAuthoring>
        {
            public override void Bake(SliceRoomAuthoring a)
            {
                var room = GetEntity(TransformUsageFlags.None);
                AddComponent(room, new SliceRoom
                {
                    Player = GetEntity(a.Player, TransformUsageFlags.Dynamic),
                    Enemy = GetEntity(a.Enemy, TransformUsageFlags.Dynamic)
                });
                var loadouts = AddBuffer<RoomLoadout>(room);
                loadouts.Add(new RoomLoadout { Prefab = GetEntity(a.Player, TransformUsageFlags.Dynamic) });
                foreach (var prefab in a.Loadouts)
                    loadouts.Add(new RoomLoadout { Prefab = GetEntity(prefab, TransformUsageFlags.Dynamic) });
                AddBuffer<SpawnRequest>(room);
                AddBuffer<FloorReady>(room);
                AddBuffer<RosterChange>(room);
                AddComponent<ItemUid>(room);
                AddBuffer<RecoveredRound>(room);
#if UNITY_EDITOR
                var sources = UnityEditor.TypeCache.GetTypesDerivedFrom<IItemRecipes>();
                if (sources.Count != 1) throw new System.InvalidOperationException("Room item importer required");
                var loader = (IItemRecipes)System.Activator.CreateInstance(sources[0]);
                var book = loader.Build(asset => DependsOn(asset));
                var filter = CollisionMatrix.For(CollisionLayers.Interact);
                var chest = Unity.Physics.BoxCollider.Create(new BoxGeometry
                    { Size = new float3(1.05f,.85f,.72f), Orientation = quaternion.identity }, filter);
                // The interaction ray must still find a corpse or drop as the player walks over it.
                var trigger = Unity.Physics.Material.Default;
                trigger.CollisionResponse = CollisionResponsePolicy.RaiseTriggerEvents;
                var parcel = Unity.Physics.BoxCollider.Create(new BoxGeometry
                    { Size = new float3(.6f,.46f,.6f), Orientation = quaternion.identity }, filter, trigger);
                AddBlobAsset(ref book, out _);
                AddBlobAsset(ref chest, out _);
                AddBlobAsset(ref parcel, out _);
                AddComponent(room, new ItemRecipes { Book = book });
                AddComponent(room, new ItemShapes { Chest = chest, Parcel = parcel });
#endif
                AddBuffer<BagDeparture>(room);
                AddBuffer<InventoryIntent>(room);
                AddBuffer<InventoryReply>(room);
                AddComponent<SliceMetrics>(room);
                foreach (var box in a.Geometry)
                {
                    var collider = Unity.Physics.BoxCollider.Create(new BoxGeometry
                    {
                        Size = box.Size, Orientation = quaternion.identity, BevelRadius = 0
                    }, CollisionMatrix.For(CollisionLayers.World));
                    AddBlobAsset(ref collider, out _);
                    var obstacle = CreateAdditionalEntity(TransformUsageFlags.ManualOverride);
                    AddComponent(obstacle, LocalTransform.FromPositionRotation(box.Center, box.Rotation));
                    AddComponent(obstacle, new LocalToWorld { Value = float4x4.TRS(box.Center, box.Rotation, new float3(1)) });
                    AddSharedComponent(obstacle, new PhysicsWorldIndex());
                    AddComponent(obstacle, new PhysicsCollider { Value = collider });
                    if (box.Door) AddComponent(obstacle, new DoorShape { Closed = collider, Open = true });
                }
            }
        }
    }
}
