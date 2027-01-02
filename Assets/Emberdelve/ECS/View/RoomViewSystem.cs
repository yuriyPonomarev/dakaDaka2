using System.Collections.Generic;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.View
{
    // The graphics prefab is driven by the client floor snapshot.
    public interface IRaidEffectsView
    {
        GameObject Rubble { get; }
        void Opening(int a, int b, Vector3 at, Vector3 inward, bool secret);
        void Passage(Transform lever, Vector3 threshold, bool open);
        void Complete(GameObject[] rooms, Transform fixtures);
        bool HidesBody(Vector3 feet);
        void Bind(Camera camera, FloorEffectsMenu menu);
        void Register(GameObject module, Transform view, Vector3 chest);
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RoomViewSystem : SystemBase
    {
        public string[] ModuleCatalogs;
        private int currentFloor;
#if EMBER_RAID_SAMPLE
        private static readonly bool traceDescent =
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-ember-sample-descent") >= 0;
#endif
        public static System.Func<string,Object,GameObject[]> LoadModules;
        private GameObject[] currentCatalog;
        private ResourceRequest upcoming;
        private int upcomingFloor;

        // Start streaming only when an open portal is near this client.
        // This request does not assemble rooms or change simulation readiness.
        internal void ApproachGate(int floor)
        {
            if (ModuleCatalogs == null || floor != currentFloor || floor < 1 ||
                floor >= ModuleCatalogs.Length || upcoming != null) return;
            upcomingFloor = floor + 1;
            upcoming = Resources.LoadAsync<ScriptableObject>(ModuleCatalogs[floor]);
        }

        public GameObject GetModule(int floor, int module)
        {
            // The HUD may ask for the new name before the first room is instantiated.
            // Both paths share the same catalog, owned by the presenting client only.
            if (currentCatalog == null || currentFloor != floor)
            {
                if (ModuleCatalogs == null || floor < 1 || floor > ModuleCatalogs.Length)
                    throw new System.InvalidOperationException("No visual catalog for floor " + floor);
                string resource = ModuleCatalogs[floor-1];
                var ready = upcomingFloor == floor && upcoming != null && upcoming.isDone ? upcoming.asset : null;
#if EMBER_RAID_SAMPLE
                double beginLoad = UnityEngine.Time.realtimeSinceStartupAsDouble;
#endif
                var catalog = LoadModules?.Invoke(resource,ready);
#if EMBER_RAID_SAMPLE
                if (traceDescent)
                    Debug.Log($"[RaidPhase] catalog={floor} ready={ready != null} ms={(UnityEngine.Time.realtimeSinceStartupAsDouble-beginLoad)*1000:F2}");
#endif
                upcoming = null;
                upcomingFloor = 0;
                if (catalog == null) throw new System.InvalidOperationException("Missing room catalog " + resource);
                currentFloor = floor;
                currentCatalog = catalog;
            }
            if ((uint)module >= (uint)currentCatalog.Length || !currentCatalog[module])
                throw new System.InvalidOperationException($"Missing room {module} on floor {floor}");
            return currentCatalog[module];
        }

        public string GetModuleName(int floor, int module) => GetModule(floor,module).name;

        public GameObject Door, Wall, Lamp;
        public Mesh BarrelMesh;
        public Material BarrelSurface;
        private readonly GameObject[] rooms = new GameObject[9];
        private readonly List<BoxCollider>[] barrelModels = new List<BoxCollider>[9];
        private readonly HashSet<int> brokenBatches = new();
        private readonly HashSet<(int room, BoxCollider box)> rubbleTerrain = new();
        private readonly Dictionary<Entity,GameObject> props = new();
        private readonly Dictionary<Entity,(Transform Hinge, float Swing)> doorStates = new();
#if UNITY_EDITOR
        public System.Collections.Generic.IReadOnlyList<GameObject> ReviewRooms => rooms;
        public GameObject ReviewProp(Entity prop) => props.TryGetValue(prop,out var model) ? model : null;
#endif
        internal readonly List<(Light Lamp, LightShadows Shadows)> Lamps = new();
        private GameObject root;
        private FloorMist mist;
        private FloorEffectsMenu menu;
        // Lamps that are out and barrels that are broken, as the mist knows them.
        private readonly HashSet<Entity> mistChanges = new();

        /// <summary>The J panel of this floor. True while it is open.</summary>
        public bool Menu(bool available, bool toggle, bool dismiss) => menu && menu.Menu(available,toggle,dismiss);

        // The panel holds the switch of the mist, so both begin together.
        private void CreateMistAndPanel(Camera eye, bool firstFloor)
        {
            mist = root.AddComponent<FloorMist>();
            using var terrain = new Unity.Collections.NativeArray<MistGround.Room>(rooms.Length,Unity.Collections.Allocator.TempJob);
            var solids = terrain;
            foreach (var (solid,room,pose) in SystemAPI.Query<RefRO<Unity.Physics.PhysicsCollider>,RefRO<RoomPlacement>,RefRO<LocalTransform>>())
                solids[room.ValueRO.Cell] = new MistGround.Room { Solid = solid.ValueRO.Value,
                    Place = new Unity.Mathematics.RigidTransform(pose.ValueRO.Rotation,pose.ValueRO.Position) };
            mist.Lay(eye,SystemAPI.GetSingleton<NavGrid>(),terrain,firstFloor);
            menu = root.AddComponent<FloorEffectsMenu>();
            menu.Bind(eye,mist,firstFloor ? DakaDaka.CryptDemo.EffectsPanelKind.Raid : DakaDaka.CryptDemo.EffectsPanelKind.MistOnly);
        }

        // Lamps are switches. The mist hears of a prop only when its state has changed.
        private void TellMist(Entity prop, PropKind kind, bool changed, Transform view, Vector3 at)
        {
            if (!mist || !(changed ? mistChanges.Add(prop) : mistChanges.Remove(prop))) return;
            if (kind == PropKind.Lamp) mist.SetLit(view,!changed);
            else if (changed) mist.Unwrap(at);
        }

        private readonly List<Mesh> detailMeshes = new();

        private void ReleaseGeometry()
        {
            foreach (var mesh in detailMeshes) if (mesh) Object.Destroy(mesh);
            detailMeshes.Clear();
        }
        private Transform fixtures;
        private bool passageOpen;
        private uint layout;
        private int loaded;
        // The server can start before the client has drawn the new room.
        public int PresentedFloor { get; private set; }
        public int ReadyFloor { get; private set; }
        public IRaidEffectsView Effects { get; private set; }

        protected override void OnCreate() => RequireForUpdate<NavGrid>();
        protected override void OnDestroy()
        {
            ReleaseGeometry();
            Effects = null;
            currentCatalog = null;
            upcoming = null;
            if (root) Object.Destroy(root);
        }

        // Keep authored local transforms, particle links, materials and light settings.
        // Never enable a classic gameplay component when constructing a client view.
        private readonly List<Component> inspect = new();
        private void CopyBranch(Transform source, Transform parent)
        {
            source.GetComponentsInChildren(true,inspect);
            bool visualOnly = true, draws = false;
            foreach (var c in inspect)
            {
                if (c is Renderer || c is Light) draws = true;
                if (!(c is Transform || c is MeshFilter || c is MeshRenderer || c is ParticleSystem ||
                    c is ParticleSystemRenderer || c is Light || c is Feedback.TorchFlicker ||
                    c is UnityEngine.Rendering.Universal.UniversalAdditionalLightData))
                    visualOnly = false;
            }
            inspect.Clear();
            if (!draws) return;
            if (visualOnly)
            {
                var copy = Object.Instantiate(source,parent,false);
                copy.name = source.name;
                return;
            }

            // Props can share a parent with a rat nest or a breakable. Copy just
            // the rendering data on that node and keep its descendants in place.
            var group = new GameObject(source.name);
            group.layer = source.gameObject.layer;
            group.transform.SetParent(parent,false);
            group.transform.SetLocalPositionAndRotation(source.localPosition,source.localRotation);
            group.transform.localScale = source.localScale;
            group.SetActive(source.gameObject.activeSelf);
            CopySurface(source,group);
            foreach (Transform child in source) CopyBranch(child,group.transform);
        }

        private static void CopySurface(Transform source, GameObject group)
        {
            if (source.TryGetComponent<MeshRenderer>(out var mesh) && source.TryGetComponent<MeshFilter>(out var filter))
            {
                group.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var renderer = group.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = mesh.sharedMaterials;
                renderer.shadowCastingMode = mesh.shadowCastingMode;
                renderer.receiveShadows = mesh.receiveShadows;
                renderer.enabled = mesh.enabled;
                if (source.TryGetComponent<Interaction.CryptPropBatch>(out _))
                    group.AddComponent<Interaction.CryptPropBatch>();
            }
        }

        // Other floors still use the renderer-only conversion.
        private GameObject Model(GameObject source, Transform parent, Vector3 position, Quaternion rotation, bool terrain, int room = -1)
        {
            var go = new GameObject(source.name);
            go.transform.SetParent(parent,false);
            var prefab = source.transform;
            go.transform.SetPositionAndRotation(position,rotation);
            bool original = source == Door || (Effects != null && source != Lamp);
            if (original)
            {
                CopySurface(prefab,go);
                foreach (Transform child in prefab) CopyBranch(child,go.transform);
            }
            else RoomDressing.Copy(prefab,go.transform,terrain ? detailMeshes : null,
                terrain ? barrelModels[room] = new List<BoxCollider>() : null);
            if (terrain)
            {
                int layer = LayerMask.NameToLayer(LegacyLayers.Level);
                foreach (var box in source.GetComponentsInChildren<BoxCollider>())
                {
                    if (!box.enabled || box.isTrigger || box.gameObject.layer != layer) continue;
                    var size = Vector3.Scale(box.size,box.transform.lossyScale);
                    if (Mathf.Abs(size.x*size.z) < 3 || box.transform.rotation != prefab.rotation) continue;
                    var debris = go.AddComponent<BoxCollider>();
                    debris.center = prefab.InverseTransformPoint(box.transform.TransformPoint(box.center));
                    debris.size = new Vector3(Mathf.Abs(size.x),Mathf.Abs(size.y),Mathf.Abs(size.z));
                }
                go.layer = layer;
                if (original) return go;
                foreach (var sourceLight in source.GetComponentsInChildren<Light>())
                {
                    if (sourceLight.type != LightType.Point) continue;
                    bool flickers = sourceLight.TryGetComponent<Feedback.TorchFlicker>(out _);
                    float power = sourceLight.intensity;
                    if (flickers && power > 7f) power = 7f+(power-7f)*.32f;
                    var lamp = AddLamp(go,prefab.InverseTransformPoint(sourceLight.transform.position),
                        sourceLight.color,power,sourceLight.range,sourceLight.shadows);
                    lamp.shadowStrength = sourceLight.shadowStrength;
                    lamp.shadowBias = sourceLight.shadowBias;
                    lamp.shadowNormalBias = sourceLight.shadowNormalBias;
                    if (flickers) lamp.gameObject.AddComponent<Feedback.TorchFlicker>();
                    Feedback.WorldLightAppearance.Configure(lamp);
                }
            }
            return go;
        }

        private static bool NoGraphics =>
            SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

        // The large slabs already have graphics-side collisions. Only materialize
        // small stairs, rotated stones and nearby walls when a prop actually breaks.
        private void DebrisTerrain(int cell, Vector3 point)
        {
            var plan = SystemAPI.GetSingleton<FloorMap>().Plan;
            var prefab = GetModule(plan.Value.Message.Floor,plan.Value.Cells[cell].Module).transform;
            var room = rooms[cell];
            var local = room.transform.InverseTransformPoint(point);
            int level = LayerMask.NameToLayer(LegacyLayers.Level);
            foreach (var box in prefab.GetComponentsInChildren<BoxCollider>())
            {
                if (!box.enabled || box.isTrigger || box.gameObject.layer != level) continue;
                var t = box.transform;
                var size = Vector3.Scale(box.size,t.lossyScale);
                if (Mathf.Abs(size.x*size.z) >= 3 && t.rotation == prefab.rotation) continue;
                size = new Vector3(Mathf.Abs(size.x),Mathf.Abs(size.y),Mathf.Abs(size.z));
                var center = prefab.InverseTransformPoint(t.TransformPoint(box.center));
                var rotation = Quaternion.Inverse(prefab.rotation)*t.rotation;
                var offset = Quaternion.Inverse(rotation)*(local-center);
                if (new Bounds(Vector3.zero,size).SqrDistance(offset) > 16f || rubbleTerrain.Contains((cell,box))) continue;
                if (Interaction.PropDebris.IsBarrelAnchor(t) || t.name.Contains("_KitBarrel_") ||
                    t.name.Contains("_KitUrn_") || t.name.StartsWith("Clay_")) continue;
                rubbleTerrain.Add((cell,box));
                var owner = room;
                if (rotation != Quaternion.identity)
                {
                    owner = new GameObject("Debris collision") { layer = level };
                    owner.transform.SetParent(room.transform,false);
                    owner.transform.SetLocalPositionAndRotation(center,rotation);
                    center = Vector3.zero;
                }
                var collider = owner.AddComponent<BoxCollider>();
                collider.center = center;
                collider.size = size;
            }
        }

        private Light AddLamp(GameObject parent, Vector3 at, Color color, float intensity, float range,
            LightShadows shadows = LightShadows.None)
        {
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(parent.transform,false);
            light.transform.localPosition = at;
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.enabled = false;
            Lamps.Add((light,shadows));
            return light;
        }

        protected override void OnUpdate()
        {
            if (ModuleCatalogs == null) return;
            uint fingerprint = SystemAPI.GetSingleton<FloorBuilt>().Fingerprint;
#if EMBER_RAID_SAMPLE
            double started = traceDescent ? UnityEngine.Time.realtimeSinceStartupAsDouble : 0;
#endif
            PresentedFloor = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message.Floor;
            ReadyFloor = 0;
            if (root && layout != fingerprint)
            {
                root.SetActive(false);
                ReleaseGeometry();
                Object.Destroy(root);
                root = null;
                mist = null;
                menu = null;
                Effects = null;
                System.Array.Clear(rooms,0,rooms.Length);
                System.Array.Clear(barrelModels,0,barrelModels.Length);
                brokenBatches.Clear();
                rubbleTerrain.Clear();
                loaded = 0;
                props.Clear();
                doorStates.Clear();
                mistChanges.Clear();
                Lamps.Clear();
            }
            layout = fingerprint;
            if (!root)
            {
                root = new GameObject("Crypt · client");
                fixtures = new GameObject("Wall plugs").transform;
                fixtures.SetParent(root.transform,false);
                int floor = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message.Floor;
                bool mini = SystemAPI.GetSingleton<FloorCatalog>().Value.Value.Floors[floor-1].Mini;
                var eye = NoGraphics ? null : World.GetExistingSystemManaged<ViewSpawnSystem>().Pool.Camera;
                if (eye) CreateMistAndPanel(eye,mini);
                if (mini && eye)
                {
                    var prefab = Resources.Load<GameObject>("Emberdelve/CryptRaidEffects");
                    if (prefab)
                    {
                        var instance = Object.Instantiate(prefab,root.transform,false);
                        Effects = instance.GetComponent<IRaidEffectsView>();
                        Effects?.Bind(eye,menu);
                    }
                    if (Effects == null) Debug.LogError("Missing crypt effects view");
                    else
                    {
                        var map = SystemAPI.GetSingleton<FloorMap>().Plan;
                        ref var seams = ref map.Value.Seams;
                        for (int i = 0; i < seams.Length; ++i)
                        {
                            var seam = seams[i];
                            bool secret = map.Value.Message.Passage == i;
                            if (seam.B >= 0 && (seam.Through || secret))
                                Effects.Opening(seam.A,seam.B,new Vector3(seam.X,0,seam.Z),
                                    new Vector3(seam.IntoX,0,seam.IntoZ),secret);
                        }
                    }
                }
                // The mist on the floor replaces the distance fog. The effects of floor 1 remember that of the scene before.
                if (eye) RenderSettings.fog = false;
            }
            int visible = 0;
            // Draw the starting rooms first, then prepare the rest one per frame.
            // Static crypt lights and mist must survive room changes, including
            // shadows and light spilling from a room behind the player.
            int pending = -1;
            RoomPlacement placement = default;
            LocalTransform transform = default;
            bool priority = false;
            foreach (var (room,pose,flag) in SystemAPI.Query<RefRO<RoomPlacement>,RefRO<LocalTransform>,EnabledRefRO<RoomVisibility>>()
                .WithOptions(EntityQueryOptions.IgnoreComponentEnabledState))
            {
                int cell = room.ValueRO.Cell;
                if (flag.ValueRO) visible |= 1 << cell;
                if (rooms[cell] || priority || (!flag.ValueRO && (Effects == null || pending >= 0))) continue;
                priority = flag.ValueRO;
                pending = cell;
                placement = room.ValueRO;
                transform = pose.ValueRO;
            }
#if EMBER_RAID_SAMPLE
            double setUp = traceDescent ? UnityEngine.Time.realtimeSinceStartupAsDouble : 0;
#endif
            if (pending >= 0)
            {
                var module = GetModule(placement.Floor,placement.Choice.Module);
                var go = rooms[pending] = Model(module,root.transform,transform.Position,transform.Rotation,true,pending);
                if (mist)
                {
                    mist.Wrap(module.transform,go.transform.localToWorldMatrix*module.transform.worldToLocalMatrix);
                    if (SystemAPI.TryGetSingletonBuffer<SpawnPoint>(out var spots,true) && pending < spots.Length)
                    {
                        mist.Wrap(new Bounds((Vector3)spots[pending].Chest+Vector3.up*.4f,new Vector3(1.2f,.8f,1.2f)));
                    }
                }
                if (Effects != null)
                {
                    Effects.Register(module,go.transform,SystemAPI.GetSingletonBuffer<SpawnPoint>(true)[pending].Chest);
                    RoomDetailMesh.Build(go.transform, detailMeshes);
                    var lights = go.transform.Find("Lights");
                    if (lights) foreach (var source in lights.GetComponentsInChildren<Light>())
                        Feedback.WorldLightAppearance.Configure(source);
                    if (++loaded == rooms.Length) Effects.Complete(rooms,fixtures);
                }
                if (mist) mist.AddLamps(go.transform);
            }
#if EMBER_RAID_SAMPLE
            double placed = traceDescent ? UnityEngine.Time.realtimeSinceStartupAsDouble : 0;
#endif
            if (Effects == null)
                for (int c = 0; c < rooms.Length; ++c)
                    if (rooms[c] && rooms[c].activeSelf != ((visible & (1 << c)) != 0)) rooms[c].SetActive(!rooms[c].activeSelf);

            foreach (var (prop,pose,status,entity) in SystemAPI.Query<RefRO<FloorProp>,RefRO<LocalTransform>,
                RefRO<PropState>>().WithEntityAccess())
            {
                var kind = prop.ValueRO.Kind;
                int cell = prop.ValueRO.Room;
                var vessel = prop.ValueRO.Vessel;
                Vector3 p = pose.ValueRO.Position;
                Quaternion rotation = pose.ValueRO.Rotation;
                bool changed = status.ValueRO.Changed;
                if (kind == PropKind.Barrel && vessel.Count > 0)
                {
                    if (!changed || !rooms[cell] || !brokenBatches.Add(prop.ValueRO.Index)) continue;
                    var batch = rooms[cell].GetComponentInChildren<Interaction.CryptPropBatch>(true);
                    if (!batch) throw new System.InvalidOperationException("Missing vessel batch in "+rooms[cell].name);
                    bool scatter = pending != cell && (visible & (1 << cell)) != 0 && !NoGraphics;
                    if (scatter) DebrisTerrain(cell,p);
                    batch.Break(vessel.First,vessel.Count,vessel.Sides,vessel.Rows,Vector3.zero,scatter);
                    continue;
                }
                bool created = !props.TryGetValue(entity,out var go);
                if (created)
                {
                    if (kind == PropKind.Lever)
                    {
                        go = new GameObject("Hidden passage");
                        go.transform.SetParent(root.transform,false);
                        go.transform.SetPositionAndRotation(p,rotation);
                    }
                    else if (kind == PropKind.Passage)
                    {
                        go = Model(Wall,root.transform,p,rotation,false);
                        Model(Wall,go.transform,p,rotation*Quaternion.Euler(0,180,0),false);
                    }
                    else if (kind == PropKind.Barrel && vessel.Model > 0)
                    {
                        if (!rooms[cell]) continue;
                        var anchor = barrelModels[cell][vessel.Model-1];
                        go = Model(anchor.gameObject,root.transform,
                            p-rotation*Vector3.Scale(anchor.center,anchor.transform.lossyScale),rotation,false);
                    }
                    else if (kind == PropKind.Barrel)
                    {
                        if (!BarrelMesh || !BarrelSurface) continue;
                        go = new GameObject("RusticBarrel");
                        go.transform.SetParent(root.transform,false);
                        go.AddComponent<MeshFilter>().sharedMesh = BarrelMesh;
                        go.AddComponent<MeshRenderer>().sharedMaterial = BarrelSurface;
                        // The imported pivot is on the floor. Align the mesh bounds to the ECS shape.
                        var b = BarrelMesh.bounds;
                        var scale = new Vector3(.76f/b.size.x,1.22f/b.size.y,.76f/b.size.z);
                        go.transform.localScale = scale;
                        go.transform.SetPositionAndRotation(p-rotation*Vector3.Scale(b.center,scale),rotation);
                    }
                    else if (kind == PropKind.Closure)
                    {
                        var map = SystemAPI.GetSingleton<FloorMap>().Plan;
                        var choice = map.Value.Cells[cell];
                        var room = GetModule(map.Value.Message.Floor,choice.Module);
                        var panel = RoomDressing.Panel(room.transform,prop.ValueRO.Index,choice.Turns);
                        go = new GameObject(panel.name);
                        go.transform.SetParent(fixtures,false);
                        go.transform.SetPositionAndRotation(p,Quaternion.Euler(0,90*choice.Turns,0)*panel.localRotation);
                        go.transform.localScale = panel.localScale;
                        CopySurface(panel,go);
                    }
                    else if (kind == PropKind.Wall && Effects != null)
                    {
                        var map = SystemAPI.GetSingleton<FloorMap>().Plan;
                        var seam = map.Value.Seams[prop.ValueRO.Index];
                        var halfPlug = seam.Fill == Rules.SeamFill.Rubble && Effects.Rubble ? Effects.Rubble : Wall;
                        var at = p-Vector3.up*1.35f;
                        go = Model(halfPlug,fixtures,at,rotation,false);
                        if (seam.B >= 0)
                            Model(halfPlug,go.transform,at,rotation*Quaternion.Euler(0,180,0),false);
                    }
                    else
                    {
                        var model = kind == PropKind.Door ? Door : kind == PropKind.Lamp ? Lamp : Wall;
                        if (!model) continue;
                        float half = kind == PropKind.Door ? 1.19f : kind == PropKind.Lamp ? .8f : 1.35f;
                        go = Model(model,root.transform,p-Vector3.up*half,rotation,false);
                    }
                    if (kind == PropKind.Lamp)
                        Feedback.WorldLightAppearance.Configure(AddLamp(go,Vector3.up*1.6f,new Color(1,.54f,.22f),3,8));
                    props.Add(entity,go);
                    if (mist && kind == PropKind.Lamp) mist.AddLamps(go.transform);
                    if (mist && kind == PropKind.Barrel) mist.Wrap(go.transform,Matrix4x4.identity);
                }
                if (kind == PropKind.Lever)
                {
                    if (created || passageOpen != changed)
                    {
                        passageOpen = changed;
                        Effects?.Passage(go.transform,SystemAPI.GetComponent<PassageLever>(entity).Threshold,changed);
                    }
                    continue;
                }
                if (kind == PropKind.Passage)
                {
                    float lift = changed ? 3.1f : 0f;
                    if (go.transform.position.y != lift) go.transform.position = p + Vector3.up*lift;
                    continue;
                }
                if (kind == PropKind.Door)
                {
                    // Plug_Door has a masonry frame on its root. Only the leaf pivots.
                    float target = changed ? 1f : 0f;
                    if (!doorStates.TryGetValue(entity,out var door))
                        door = (go.transform.Find("Hinge"),target);
                    else if (door.Swing == target) continue;
                    else door.Swing = Mathf.MoveTowards(door.Swing,target,UnityEngine.Time.deltaTime/.43f);
                    if (door.Hinge)
                        door.Hinge.localRotation = Quaternion.Euler(0,Mathf.SmoothStep(0,95,door.Swing),0);
                    doorStates[entity] = door;
                }
                if (kind == PropKind.Barrel && changed && go.activeSelf && !created && !NoGraphics)
                {
                    DebrisTerrain(cell,p);
                    var anchor = vessel.Model > 0 ? barrelModels[cell][vessel.Model-1] : null;
                    var boards = anchor ? anchor.transform.parent.Find("Broken_Staves") : null;
                    var at = anchor ? go.transform.position : p-Vector3.up*.61f;
                    Interaction.PropDebris.ScatterBarrel(root.transform,at,rotation,boards,go);
                }
                if (kind == PropKind.Lamp || kind == PropKind.Barrel)
                {
                    TellMist(entity,kind,changed,go.transform,p);
                    bool show = !changed && (visible & (1 << prop.ValueRO.Room)) != 0;
                    if (go.activeSelf != show) go.SetActive(show);
                }
            }
            // No pending visible cells. Background rooms can keep streaming.
            if (visible != 0 && !priority) ReadyFloor = PresentedFloor;
#if EMBER_RAID_SAMPLE
            if (traceDescent)
            {
                double end = UnityEngine.Time.realtimeSinceStartupAsDouble;
                if (end-started > .008)
                    Debug.Log($"[RaidPhase] room={pending} frame={UnityEngine.Time.frameCount} setup={(setUp-started)*1000:F2} model={(placed-setUp)*1000:F2} fixtures={(end-placed)*1000:F2}");
            }
#endif
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)),UpdateAfter(typeof(RoomViewSystem))]
    public partial class LightBudgetSystem : SystemBase
    {
        // CryptLightBudget reserves eight URP lights for weapons, skills and enemies.
        private const int Around = 256-8, Shadows = 5;
        private readonly List<(float Score,int Index)> order = new();
        private double next;
        private int lastCount;
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null || !pool.Camera) return;
            var lights = World.GetExistingSystemManaged<RoomViewSystem>().Lamps;
            if (SystemAPI.Time.ElapsedTime < next && lastCount == lights.Count) return;
            lastCount = lights.Count;
            next = SystemAPI.Time.ElapsedTime+.2;
            var focus = pool.ObserverTarget ? pool.ObserverTarget.position : pool.Camera.transform.position;
            order.Clear();
            for (int i = 0; i < lights.Count; ++i)
            {
                var lamp = lights[i].Lamp;
                if (!lamp || !lamp.gameObject.activeInHierarchy) continue;
                order.Add((Vector3.Distance(focus,lamp.transform.position)-.6f*lamp.range,i));
            }
            order.Sort();
            int shadowed = 0;
            for (int i = 0; i < order.Count; ++i)
            {
                var (lamp,shadows) = lights[order[i].Index];
                bool lit = i < Around;
                if (lamp.enabled != lit) lamp.enabled = lit;
                if (!lit || shadows == LightShadows.None) continue;
                var mode = shadowed++ < Shadows ? shadows : LightShadows.None;
                if (lamp.shadows != mode) lamp.shadows = mode;
            }
        }
    }
}
