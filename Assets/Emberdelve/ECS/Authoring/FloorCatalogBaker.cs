using Emberdelve.Components;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using Unity.Mathematics;
using Unity.Physics;
using UnityEngine;

namespace Emberdelve.Authoring
{
    public interface IFloorImporter
    {
        RoomTerrain Terrain(int floor, int module, System.Action<Object> track, out VesselTemplate[] vessels);
        EnemyProfile Enemy(Rules.CryptPostPlan.Kind kind, System.Action<Object> track);
        RaidSettings Raid(System.Action<Object> track);
        BlobAssetReference<FloorDefinitions> Build(System.Action<Object> track);
    }

    public sealed class FloorCatalogBaker : Baker<SliceRoomAuthoring>
    {
        private BlobAssetReference<Unity.Physics.Collider> Shape(float3 size, float3 offset = default)
        {
            var shape = Unity.Physics.BoxCollider.Create(new BoxGeometry
            { Size = size, Center = offset, Orientation = quaternion.identity, BevelRadius = 0 },
                CollisionMatrix.For(CollisionLayers.World));
            AddBlobAsset(ref shape,out _);
            return shape;
        }

        private BlobAssetReference<Unity.Physics.Collider> Lever()
        {
            var material = Unity.Physics.Material.Default;
            material.CollisionResponse = CollisionResponsePolicy.RaiseTriggerEvents;
            var shape = Unity.Physics.BoxCollider.Create(new BoxGeometry
            {
                Size = new float3(.5f,.77f,.47f), Center = new float3(0,0,-.17f), Orientation = quaternion.identity,
                BevelRadius = 0
            },CollisionMatrix.For(CollisionLayers.Interact),material);
            AddBlobAsset(ref shape,out _);
            return shape;
        }

        // Plug_Rubble adds a low apron in front of each half of the masonry.
        private BlobAssetReference<Unity.Physics.Collider> Rubble(BlobAssetReference<Unity.Physics.Collider> wall, bool pair)
        {
            using var parts = new NativeArray<CompoundCollider.ColliderBlobInstance>(pair ? 3 : 2,Allocator.Temp);
            var colliders = parts;
            colliders[0] = new CompoundCollider.ColliderBlobInstance { Collider = wall, CompoundFromChild = RigidTransform.identity };
            using var debris = Unity.Physics.BoxCollider.Create(new BoxGeometry
            {
                Size = new float3(2.8f,.9f,1.6f), Orientation = quaternion.identity, BevelRadius = 0
            },CollisionMatrix.For(CollisionLayers.World));
            for (int i = 1; i < parts.Length; ++i)
                colliders[i] = new CompoundCollider.ColliderBlobInstance
                {
                    Collider = debris, CompoundFromChild = new RigidTransform(quaternion.identity,new float3(0,-.9f,i == 1 ? 1.3f : -1.3f))
                };
            var shape = CompoundCollider.Create(parts);
            AddBlobAsset(ref shape,out _);
            return shape;
        }

        public override void Bake(SliceRoomAuthoring source)
        {
#if UNITY_EDITOR
            var types = UnityEditor.TypeCache.GetTypesDerivedFrom<IFloorImporter>();
            if (types.Count != 1) throw new System.InvalidOperationException("Floor importer required");
            var importer = (IFloorImporter)System.Activator.CreateInstance(types[0]);
            var definitions = importer.Build(asset => DependsOn(asset));
            AddBlobAsset(ref definitions,out _);
            var room = GetEntity(TransformUsageFlags.None);
            AddComponent(room,new FloorCatalog { Value = definitions });
            if (source.Dungeon)
            {
                // The profiles come from editor adapters discovered by reflection.
                // Their assembly is outside the baker's automatic version tracking.
                DependsOn(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.MonoScript>(
                    "Assets/Emberdelve/Editor/FloorTerrainImporter.cs"));
                DependsOn(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.MonoScript>(
                    "Assets/Emberdelve/Editor/CombatProfileImporter.cs"));
                AddComponent(room,importer.Raid(asset => DependsOn(asset)));
                AddComponent<RaidState>(room);
                AddComponent<RaidSeed>(room);
                AddComponent<RaidClock>(room);
                AddComponent<PopulationTarget>(room);
                AddComponent<FloorPhase>(room);
                AddBuffer<RosterEntry>(room);
                AddComponent<ZoneState>(room);
                AddComponent<FloorTransit>(room);
                AddComponent<DescentPortal>(room);
                AddComponent<ExtractionPoint>(room);
                AddBuffer<GroupHold>(room);
                var monsters = AddBuffer<EnemyProfile>(room);
                for (int i = 1; i <= (int)Rules.CryptPostPlan.Kind.Knight; ++i)
                {
                    var monster = importer.Enemy((Rules.CryptPostPlan.Kind)i,asset => DependsOn(asset));
                    AddBlobAsset(ref monster.Kit,out _);
                    monsters.Add(monster);
                }
                // Outer edges have one half plug. A seam between rooms has two back to back.
                var wall = Shape(new float3(2,2.7f,.5f),new float3(0,0,.25f));
                var wallPair = Shape(new float3(2,2.7f,1));
                AddComponent(room,new FloorShapes
                {
                    Door = Shape(new float3(1.86f,2.38f,.16f)),
                    Jamb = Shape(new float3(.16f,2.38f,.18f),new float3(-.86f,0,0)),
                    Wall = wall, WallPair = wallPair, Rubble = Rubble(wall,false), RubblePair = Rubble(wallPair,true),
                    Passage = Shape(new float3(2,2.7f,.94f), new float3(0,1.35f,0)), Lever = Lever(),
                    Closure = Shape(new float3(4,8,.65f)),
                    Barrel = Shape(new float3(.76f,1.22f,.76f)), Lamp = Shape(new float3(.24f,1.6f,.24f))
                });
            }
            var templates = AddBuffer<RoomTemplate>(room);
            for (int i = 0; i < definitions.Value.Floors.Length; ++i)
            {
                ref var floor = ref definitions.Value.Floors[i];
                int vesselBound = 0;
                for (int j = 0; j < floor.Modules.Length; ++j)
                {
                    var template = CreateAdditionalEntity(TransformUsageFlags.ManualOverride);
                    AddComponent<Prefab>(template);
                    AddComponent(template,new RoomPlacement { Module = floor.Modules[j].Id, Floor = i+1, Cell = -1 });
                    AddComponent(template,LocalTransform.Identity);
                    AddComponent<LocalToWorld>(template);
                    if (source.Dungeon)
                    {
                        var terrain = importer.Terrain(i+1,j,asset => DependsOn(asset),out var vessels);
                        // Crypt modules cannot repeat. Other floors can reuse a module in every cell.
                        vesselBound = floor.Mini ? vesselBound + vessels.Length : math.max(vesselBound,9*vessels.Length);
                        if (vesselBound + 9 > FloorChanges.Capacity)
                            throw new System.InvalidOperationException("Vessel snapshot too small for floor "+(i+1));
                        var destructibles = AddBuffer<VesselTemplate>(template);
                        foreach (var item in vessels)
                        {
                            var baked = item;
                            baked.Shape = Shape(item.Size);
                            destructibles.Add(baked);
                        }
                        AddBlobAsset(ref terrain.Surface,out _);
                        AddBlobAsset(ref terrain.Solid,out _);
                        AddComponent(template,terrain);
                        AddComponent<RoomVisibility>(template);
                    }
                    AddBuffer<RoomLink>(template);
                    templates.Add(new RoomTemplate { Prefab = template });
                }
            }
#endif
        }
    }
}
