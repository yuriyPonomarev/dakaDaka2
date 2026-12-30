#if UNITY_EDITOR
using System;
using Mob = Emberdelve.Rules.CryptPostPlan.Kind;
using System.Collections.Generic;
using DakaDaka.CryptDemo;
using Emberdelve.AI;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Level;
using Emberdelve.Interaction;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Solid = Unity.Entities.BlobAssetReference<Unity.Physics.Collider>;

namespace Emberdelve.EditorTools
{
    internal sealed partial class FloorCatalogImporter
    {
        public RaidSettings Raid(Action<Object> track)
        {
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Emberdelve/Data/EmberdelveGameConfig.asset");
            if (!config) throw new InvalidOperationException("Raid configuration missing");
            track(config);
            int seconds = Rules.RaidCountdownRules.NormalizeDurationSeconds(config.raidDurationSeconds);
            return new RaidSettings { DurationTicks = config.enableRaidCountdown ? checked(seconds*SliceRoom.Hz) : 0,
                ExitTicks = Mathf.Max(1,Mathf.CeilToInt(config.extractionHoldDuration*SliceRoom.Hz)), Bots = 1 };
        }

        public EnemyProfile Enemy(Mob kind, Action<Object> track)
        {
            string path = kind switch
            {
                Mob.Archer => "Data/Enemy_HollowBowman",
                Mob.Mage => "Data/Enemy_EmberKeeper",
                Mob.Widow => "Data/Enemy_TempleWidow",
                Mob.Axeman => "Data/Enemy_SkeletonAxeman",
                Mob.Bell => "Data/Enemy_BellKeeper",
                Mob.Knight => "Resources/Emberdelve/Developer/Enemy_OathbrokenKnight",
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            var a = AssetDatabase.LoadAssetAtPath<EnemyData>("Assets/Emberdelve/"+path+".asset");
            if (!a || (!a.IsAlarmRinger && !a.attackWeapon)) throw new InvalidOperationException(path);
            track(a);
            var kit = CombatProfileImporter.Build(true,SliceLoadout.Training,track,a);
            int Ticks(float seconds) => Mathf.CeilToInt(seconds*SliceRoom.Hz-.0001f);
            var stats = new EnemyStats
            {
                Kind = kind, Tint = (Vector4)a.telegraphColor, Reach = a.IsArcher ? a.rangedMaxDistance : a.attackRange,
                Patrol = a.patrolSpeed, Chase = a.chaseSpeed, Turn = Mathf.Deg2Rad*a.turnRate/SliceRoom.Hz,
                Hearing = a.hearingRange, Sight = a.sightRange, Cone = Mathf.Cos(a.sightCone*Mathf.Deg2Rad*.5f),
                Arc = Mathf.Cos((a.IsArcher ? EnemyAgent.ArcherMaxShotOffFacing : a.attackTelegraphCone*.5f)*Mathf.Deg2Rad),
                Memory = Ticks(a.memoryDuration), Windup = Ticks(Mathf.Max(.05f,a.attackWindup)), Cooldown = Ticks(Mathf.Max(.2f,a.attackCooldown)),
                Wake = a.IsArcher ? 0 : Ticks(a.wakeDurationOverride > 0 ? a.wakeDurationOverride : AI.EnemyBrain.WakeSeconds),
                Alarm = a.IsAlarmRinger ? Ticks(a.alarmInterval) : 0,
                Flee = a.IsAlarmRinger ? a.alarmSafeDistance : a.rangedFleeDistance, Hold = a.rangedMinDistance,
                Ranged = a.IsArcher, Angle = a.castLaunchAngle*Mathf.Deg2Rad,
                Underhand = a.castUnderhandAngle*Mathf.Deg2Rad, UnderhandChance = a.castUnderhandChance,
                Recovery = Ticks(a.IsCaster ? a.castRecoverySeconds : EnemyAttackPhase.ArcherRecoverySeconds)
            };
            // The point-blank fallback must end at the hook's reach. In the gap
            // before the leap band, keep closing instead of jumping from melee.
            if (kind == Mob.Widow) stats.Reach = kit.Value.Steps[0].StartBand.y;
            if (a.IsArcher)
            {
                stats.MinSpeed = a.attackWeapon.projectileSpeedMin;
                stats.Splash = a.attackWeapon.projectileSplashRadius;
                stats.SplashDamage = a.attackWeapon.projectileSplashDamage;
            }
            return new EnemyProfile { Stats = stats, Kit = kit };
        }

        public static DungeonModuleCatalog Catalog(int floor) => AssetDatabase.LoadAssetAtPath<DungeonModuleCatalog>(
            "Assets/Emberdelve/Resources/" + RoyaleFloorCatalogs.ResourceFor(floor) + ".asset");

        // Keep the legacy surface for comparison. An edge must also admit the full standing
        // capsule, including contact offset. A thin point probe may pass next to a niche.
        private static byte Clearance(PhysicsScene scene, NavGridData grid, int i, int mask,
            UnityEngine.Collider[] overlaps, out bool fits)
        {
            const float radius = .37f;
            int x = i%grid.width, z = i/grid.width;
            var center = grid.CellCenter(x,z);
            var low = center+Vector3.up*.62f;
            var high = center+Vector3.up*1.43f;
            fits = grid.mask[i] == '.' && scene.OverlapCapsule(low,high,radius,overlaps,mask,
                QueryTriggerInteraction.Ignore) == 0;
            if (!fits) return 0;
            int links = grid.surfaceLinks[i];
            for (int d = 0; d < 8; ++d)
            {
                if ((links & (1 << d)) == 0) continue;
                int dx = d == 0 || d == 4 || d == 5 ? 1 : d == 1 || d >= 6 ? -1 : 0;
                int dz = d == 2 || d == 4 || d == 6 ? 1 : d == 3 || d == 5 || d == 7 ? -1 : 0;
                var delta = grid.CellCenter(x+dx,z+dz)-center;
                if (scene.CapsuleCast(low,high,radius,delta.normalized,out _,delta.magnitude,mask,
                    QueryTriggerInteraction.Ignore)) links &= ~(1 << d);
            }
            return (byte)links;
        }

        public RoomTerrain Terrain(int floor, int module, Action<Object> track, out VesselTemplate[] vessels)
        {
            string path = AssetDatabase.GetAssetPath(Catalog(floor).Modules[module]);
            var root = PrefabUtility.LoadPrefabContents(path);
            var grid = ScriptableObject.CreateInstance<NavGridData>();
            var shapes = new List<CompoundCollider.ColliderBlobInstance>();
            try
            {
                if (root.scene.GetPhysicsScene() == UnityEngine.Physics.defaultPhysicsScene)
                    throw new InvalidOperationException(path);
                root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                var room = root.GetComponent<DungeonModuleDefinition>();
                var mini = root.GetComponent<MiniMapModuleData>();
                if (!mini)
                    for (int i = 0; i < 4; ++i)
                    {
                        var plug = room.Closure((DungeonModuleSockets)(1 << i));
                        if (plug) plug.gameObject.SetActive(false);
                    }
                UnityEngine.Physics.SyncTransforms();
                int level = LayerMask.NameToLayer(LegacyLayers.Level);
                var destructibles = new List<VesselTemplate>();
                int standalone = 0;
                foreach (var c in root.GetComponentsInChildren<UnityEngine.Collider>())
                {
                    if (!c.enabled || c.isTrigger || c.gameObject.layer != level) continue;
                    var original = PrefabUtility.GetCorrespondingObjectFromSource(c);
                    if (original) track(original);
                    var t = c.transform;
                    var size = math.abs((float3)t.lossyScale);
                    // The editor physics scene keeps these colliders for the existing
                    // navigation bake. In the live world each has its own removable shape.
                    if (c is UnityEngine.BoxCollider vessel)
                    {
                        var visual = default(VesselMesh);
                        if (PropDebris.IsBarrelAnchor(t)) visual.Model = ++standalone;
                        else if (t.TryGetComponent<BreakableBarrel>(out var marker))
                        {
                            using var fields = new SerializedObject(marker);
                            visual.First = fields.FindProperty("firstVertex").intValue;
                            visual.Count = fields.FindProperty("vertexCount").intValue;
                            visual.Sides = fields.FindProperty("sides").intValue;
                            visual.Rows = fields.FindProperty("rows").intValue;
                            if (visual.Count <= 0) throw new InvalidOperationException(path+" missing vessel mesh "+t.name);
                        }
                        if (visual.Model != 0 || visual.Count != 0)
                        {
                            destructibles.Add(new VesselTemplate { Position = c.bounds.center, Rotation = t.rotation,
                                Size = size * (float3)vessel.size, Mesh = visual });
                            continue;
                        }
                    }
                    var filter = CollisionMatrix.For(CollisionLayers.World);
                    Solid shape;
                    if (c is UnityEngine.BoxCollider box)
                        shape = Unity.Physics.BoxCollider.Create(new BoxGeometry
                        {
                            Center = default, Orientation = quaternion.identity,
                            Size = size * (float3)box.size, BevelRadius = 0
                        },filter);
                    else if (c is UnityEngine.CapsuleCollider cap)
                    {
                        float radius = cap.radius * math.max(size[(cap.direction+1)%3],size[(cap.direction+2)%3]);
                        float3 axis = default;
                        axis[cap.direction] = math.max(0,cap.height*size[cap.direction]*.5f-radius);
                        shape = Unity.Physics.CapsuleCollider.Create(new CapsuleGeometry
                        { Radius = radius, Vertex0 = -axis, Vertex1 = axis },filter);
                    }
                    else if (c is UnityEngine.SphereCollider ball)
                        shape = Unity.Physics.SphereCollider.Create(new SphereGeometry { Radius = ball.radius*math.cmax(size) },filter);
                    else if (c is UnityEngine.MeshCollider mesh && mesh.sharedMesh)
                    {
                        var model = mesh.sharedMesh;
                        track(model);
                        var points = model.vertices;
                        using var vertices = new NativeArray<float3>(points.Length,Allocator.Temp);
                        var coords = vertices;
                        for (int i = 0; i < points.Length; ++i)
                            coords[i] = t.TransformPoint(points[i])-c.bounds.center;
                        if (mesh.convex || model.name == "Cylinder")
                        {
                            var settings = ConvexHullGenerationParameters.Default;
                            settings.BevelRadius = settings.SimplificationTolerance = 0;
                            shape = Unity.Physics.ConvexCollider.Create(vertices,settings,filter);
                        }
                        else
                        {
                            // Preserve the passage through a small arch. Never cook the room render mesh.
                            var triangles = model.triangles;
                            if (triangles.Length > 3*512) throw new InvalidOperationException(path+" oversized collision "+model.name);
                            using var indices = new NativeArray<int>(triangles,Allocator.Temp);
                            shape = Unity.Physics.MeshCollider.Create(vertices,indices.Reinterpret<int3>(sizeof(int)),filter);
                        }
                        shapes.Add(new CompoundCollider.ColliderBlobInstance
                        { Collider = shape, CompoundFromChild = new RigidTransform(quaternion.identity,c.bounds.center) });
                        continue;
                    }
                    else throw new InvalidOperationException(path + " unsupported " + c.name + " " + c.GetType());
                    shapes.Add(new CompoundCollider.ColliderBlobInstance
                    { Collider = shape, CompoundFromChild = new RigidTransform(t.rotation,c.bounds.center) });
                }
                vessels = destructibles.ToArray();
                var layout = AssetDatabase.LoadAssetAtPath<DungeonLayoutData>("Assets/Emberdelve/Data/DungeonLayout_AshenHalls.asset");
                grid.cellSize = mini ? 1 : layout.CellSize;
                grid.width = grid.height = mini ? (int)MiniMapPlanner.ModuleSize : room.WidthCells;
                grid.origin = new Vector3(-1,0,-1) * (grid.width*grid.cellSize*.5f);
                grid.mask = new string('.',grid.width*grid.height);
                UnityEngine.Physics.SyncTransforms();
                NavGridSurface.Bake(grid,root.transform,1 << level);
                using var builder = new BlobBuilder(Allocator.Temp);
                ref var surface = ref builder.ConstructRoot<RoomSurface>();
                surface.Width = grid.width;
                surface.Pitch = grid.cellSize;
                surface.Entry = mini && mini.hasStart ? mini.start : room.PlayerSpawnAnchor.position;
                surface.Exit = mini && mini.hasExit ? mini.exit : Vector3.zero;
                surface.Post = mini && mini.posts.Length > 0 ? mini.posts[0].position : Vector3.right*4;
                surface.Chest = mini && mini.chests.Length > 0 ? mini.chests[0] : Vector3.left*4;
                var cells = builder.Allocate(ref surface.Cells,grid.mask.Length);
                var scene = root.scene.GetPhysicsScene();
                var overlaps = new UnityEngine.Collider[1];
                for (int i = 0; i < cells.Length; ++i)
                {
                    var links = Clearance(scene,grid,i,1 << level,overlaps,out bool fits);
                    cells[i] = new TerrainSample { Walkable = grid.mask[i] == '.', Links = grid.surfaceLinks[i],
                        Height = grid.surfaceHeights[i], Fits = fits, BodyLinks = links };
                }
                using var children = new NativeArray<CompoundCollider.ColliderBlobInstance>(shapes.ToArray(),Allocator.Temp);
                return new RoomTerrain { Solid = CompoundCollider.Create(children),
                    Surface = builder.CreateBlobAssetReference<RoomSurface>(Allocator.Persistent) };
            }
            finally
            {
                foreach (var part in shapes) part.Collider.Dispose();
                Object.DestroyImmediate(grid);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
