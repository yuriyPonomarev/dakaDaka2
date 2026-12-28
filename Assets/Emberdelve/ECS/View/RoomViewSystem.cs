using System.Collections.Generic;
using Emberdelve.Components;
using Unity.Entities;
using Unity.NetCode;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Emberdelve.View
{
    // The existing graphics prefab can also run without an NGO player or a RunDirector.
    public interface IRaidEffectsView
    {
        void Bind(Camera camera);
        void Register(GameObject module, Transform view, Vector3 chest);
        bool Menu(bool available, bool toggle, bool dismiss);
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class RoomViewSystem : SystemBase
    {
        public GameObject[] Modules;
        public GameObject Door, Wall, Lamp;
        public Mesh BarrelMesh;
        public Material BarrelSurface;
        private readonly GameObject[] rooms = new GameObject[9];
        private readonly Dictionary<Entity,GameObject> props = new();
        private readonly Dictionary<Entity,bool> doorStates = new();
        internal readonly List<Light> Lamps = new();
        private GameObject root;
        private uint layout;
        public IRaidEffectsView Effects { get; private set; }

        protected override void OnCreate() => RequireForUpdate<NavGrid>();
        protected override void OnDestroy()
        {
            Effects = null;
            if (root) Object.Destroy(root);
        }

        // Copy renderers only. Neither legacy behaviours nor their gameplay colliders are instantiated.
        private GameObject Model(GameObject source, Transform parent, Vector3 position, Quaternion rotation, bool terrain)
        {
            var go = new GameObject(source.name);
            go.transform.SetParent(parent,false);
            var prefab = source.transform;
            foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                var mesh = new GameObject(renderer.name);
                mesh.transform.SetParent(go.transform,false);
                var t = renderer.transform;
                mesh.transform.SetLocalPositionAndRotation(prefab.InverseTransformPoint(t.position),
                    Quaternion.Inverse(prefab.rotation)*t.rotation);
                mesh.transform.localScale = t.lossyScale;
                mesh.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var view = mesh.AddComponent<MeshRenderer>();
                view.sharedMaterials = renderer.sharedMaterials;
                view.shadowCastingMode = renderer.shadowCastingMode;
            }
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
                foreach (var sourceLight in source.GetComponentsInChildren<Light>())
                {
                    if (sourceLight.type != LightType.Point) continue;
                    AddLamp(go,prefab.InverseTransformPoint(sourceLight.transform.position),
                        sourceLight.color,sourceLight.intensity,sourceLight.range);
                }
            }
            go.transform.SetPositionAndRotation(position,rotation);
            return go;
        }

        private void AddLamp(GameObject parent, Vector3 at, Color color, float intensity, float range)
        {
            var light = new GameObject("Light").AddComponent<Light>();
            light.transform.SetParent(parent.transform,false);
            light.transform.localPosition = at;
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.enabled = false;
            Lamps.Add(light);
        }

        protected override void OnUpdate()
        {
            if (Modules == null) return;
            uint fingerprint = SystemAPI.GetSingleton<FloorBuilt>().Fingerprint;
            if (root && layout != fingerprint)
            {
                root.SetActive(false);
                Object.Destroy(root);
                root = null;
                Effects = null;
                System.Array.Clear(rooms,0,rooms.Length);
                props.Clear();
                doorStates.Clear();
                Lamps.Clear();
            }
            layout = fingerprint;
            if (!root)
            {
                root = new GameObject("Crypt · client");
                int floor = SystemAPI.GetSingleton<FloorMap>().Plan.Value.Message.Floor;
                if (SystemAPI.GetSingleton<FloorCatalog>().Value.Value.Floors[floor-1].Mini &&
                    SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    var prefab = Resources.Load<GameObject>("Emberdelve/CryptRaidEffects");
                    if (prefab)
                    {
                        var instance = Object.Instantiate(prefab,root.transform,false);
                        Effects = instance.GetComponent<IRaidEffectsView>();
                        Effects?.Bind(World.GetExistingSystemManaged<ViewSpawnSystem>().Pool.Camera);
                    }
                    if (Effects == null) Debug.LogError("Missing crypt effects view");
                }
            }
            int visible = 0;
            bool created = false;
            foreach (var (room,pose) in SystemAPI.Query<RefRO<RoomPlacement>,RefRO<LocalTransform>>().WithAll<RoomVisibility>())
            {
                int c = room.ValueRO.Cell;
                visible |= 1 << c;
                if (rooms[c] || created) continue;
                int first = SystemAPI.GetSingleton<FloorCatalog>().Value.Value.Floors[room.ValueRO.Floor-1].FirstTemplate;
                var module = Modules[first+room.ValueRO.Choice.Module];
                rooms[c] = Model(module,root.transform,pose.ValueRO.Position,pose.ValueRO.Rotation,true);
                if (Effects != null)
                    Effects.Register(module,rooms[c].transform,SystemAPI.GetSingletonBuffer<SpawnPoint>(true)[c].Chest);
                created = true;
            }
            for (int c = 0; c < rooms.Length; ++c)
                if (rooms[c] && rooms[c].activeSelf != ((visible & (1 << c)) != 0)) rooms[c].SetActive(!rooms[c].activeSelf);

            foreach (var (prop,pose,status,entity) in SystemAPI.Query<RefRO<FloorProp>,RefRO<LocalTransform>,
                RefRO<PropState>>().WithEntityAccess())
            {
                var kind = prop.ValueRO.Kind;
                Vector3 p = pose.ValueRO.Position;
                Quaternion rotation = pose.ValueRO.Rotation;
                bool changed = status.ValueRO.Changed;
                if (!props.TryGetValue(entity,out var go))
                {
                    if (kind == PropKind.Barrel)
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
                    else
                    {
                        var model = kind == PropKind.Door ? Door : kind == PropKind.Lamp ? Lamp : Wall;
                        if (!model) continue;
                        float half = kind == PropKind.Door ? 1.19f : kind == PropKind.Lamp ? .8f : 2.5f;
                        go = Model(model,root.transform,p-Vector3.up*half,rotation,false);
                        if (kind == PropKind.Closure) go.transform.localScale = new Vector3(2,1,1);
                    }
                    if (kind == PropKind.Lamp) AddLamp(go,Vector3.up*1.6f,new Color(1,.54f,.22f),3,8);
                    props.Add(entity,go);
                }
                if (kind == PropKind.Door)
                {
                    if (doorStates.TryGetValue(entity,out bool previous) && previous == changed) continue;
                    doorStates[entity] = changed;
                    var turn = changed ? Quaternion.Euler(0,90,0) : Quaternion.identity;
                    var hinge = Vector3.left*.93f;
                    go.transform.SetPositionAndRotation(p-Vector3.up*1.19f+rotation*(hinge-turn*hinge),rotation*turn);
                }
                if (kind == PropKind.Barrel && changed && go.activeSelf)
                {
                    var pieces = new GameObject("Staves");
                    pieces.transform.SetParent(root.transform,false);
                    pieces.transform.position = p;
                    var renderer = go.GetComponentInChildren<MeshRenderer>();
                    for (int i = 0; i < 6; ++i)
                    {
                        var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        board.transform.SetParent(pieces.transform,false);
                        var turn = Quaternion.Euler(0,i*60,0);
                        board.transform.localRotation = turn;
                        board.transform.localPosition = turn*Vector3.forward*.28f;
                        board.transform.localScale = new Vector3(.28f,.8f,.05f);
                        if (renderer) board.GetComponent<Renderer>().sharedMaterial = renderer.sharedMaterial;
                        Object.Destroy(board.GetComponent<BoxCollider>());
                    }
                    Interaction.PropDebris.ThrowBoards(pieces,rotation*Vector3.forward);
                    Object.Destroy(pieces,5);
                    go.SetActive(false);
                }
                if (kind == PropKind.Lamp || kind == PropKind.Barrel)
                {
                    bool show = !changed && (visible & (1 << prop.ValueRO.Room)) != 0;
                    if (go.activeSelf != show) go.SetActive(show);
                }
            }
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup)),UpdateAfter(typeof(RoomViewSystem))]
    public partial class LightBudgetSystem : SystemBase
    {
        private double next;
        protected override void OnUpdate()
        {
            var pool = World.GetExistingSystemManaged<ViewSpawnSystem>().Pool;
            if (pool == null || !pool.Camera || SystemAPI.Time.ElapsedTime < next) return;
            next = SystemAPI.Time.ElapsedTime+.2;
            var lights = World.GetExistingSystemManaged<RoomViewSystem>().Lamps;
            var focus = pool.Camera.transform.position;
            float Distance(Light l) => l.gameObject.activeInHierarchy ?
                (l.transform.position-focus).sqrMagnitude : float.MaxValue;
            lights.Sort((a,b) => Distance(a).CompareTo(Distance(b)));
            for (int i = 0; i < lights.Count; ++i) lights[i].enabled = i < 12 && Distance(lights[i]) < 22*22;
        }
    }
}
