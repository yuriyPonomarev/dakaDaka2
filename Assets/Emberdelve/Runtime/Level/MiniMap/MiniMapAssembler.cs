#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Reflection;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Flow;
using Emberdelve.Interaction;
using Emberdelve.Level;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// Assembles the random crypt mini-map when the scene starts: plans it (<see cref="MiniMapPlanner"/>), places the
    /// baked modules with their quarter turns, fills every doorway (closed door, open archway, rubble or brickwork),
    /// bakes the monster navigation over the result, hands the run its layout (start, exit, chests) before the run
    /// starts, raises the monsters and feeds the lamp streamer. Seed 0 picks a new map every run. Offline only; the
    /// network raid has its own planner and assembler.
    /// </summary>
    [DefaultExecutionOrder(-11000)]
    public sealed class MiniMapAssembler : MonoBehaviour
    {
        [Header("Map")]
        [Tooltip("0: a new map every run; otherwise this map every run.")] public int seed;
        [Tooltip("The network raid hosts this map (DungeonModuleSceneAssembler in mini-map mode, owner 2 Dec 2026): no map of its own at Awake; the raid's plan drives AssembleForRaid.")]
        public bool raidHosted;
        public MiniMapRules rules = new MiniMapRules();
        public MiniMapModuleData[] modules = new MiniMapModuleData[0];
        public GameObject plugWall, plugRubble, plugDoor;
        public CryptRoomDetails details = new CryptRoomDetails();

        [Header("Run")]
        public RunDirector director;
        public GameConfig config;
        public DungeonLayoutData layoutTemplate;
        public ChestSpawnSpec chestTemplate;
        public EnemyData servitor, boss;
        public GameObject servitorVisual, bossVisual;
        [Tooltip("The second ordinary post of every other room holds an archer; the third, in up to maxBellKeepers rooms, a Bell Keeper.")]
        public EnemyData archer, bellKeeper;
        public GameObject archerVisual, bellKeeperVisual;
        public int maxBellKeepers = 2;
        [Tooltip("Owner, 1 Dec 2026: the skeleton mage (fireballs in an arc) holds the second ordinary post of rooms 1, 5, 9...; the dagger widow the first post of rooms 3, 7, 11...")]
        public EnemyData emberKeeper, templeWidow, skeletonAxeman;
        public GameObject emberKeeperVisual, templeWidowVisual, skeletonAxemanVisual;
        [Tooltip("Owner, 1 Dec 2026: the old skeleton with the one-handed sword (the servitor sentry) is taken off the map; the posts it held stay empty. On = raise it again.")]
        public bool raiseServitors = false;
        public Transform playerRig;
        public Transform exitPortal;

        [Header("Chests")]
        [Tooltip("Low-poly chest models of this map, handed to the chest spawner while the map lives (ChestVisualSet.Override).")]
        public ChestVisualSet chestVisuals;
        [Tooltip("Loot table of each chest kind. A kind without a table is not placed (Supply falls back to the chest template's).")]
        public LootTable supplyTable, emberTable, sealedTable, jewelerTable;
        [Tooltip("Chests stood against north or south walls in addition to every module's authored chest spot.")]
        public int extraChests = 14;
        [Tooltip("Wall spots are added beyond extraChests until the map holds this many chests (authored spots that are not clear drop out).")]
        public int targetChests = 24;
        [Tooltip("Fewest cells between two chests; half of it (plus one) from the start, the exit and every monster post.")]
        public int chestSpacing = 6;

        [Header("Light")]
        public CryptDemoLamps lamps;
        public CryptMiniMapLamps stream;

        [Header("Last assembly")]
        public int lastSeed;
        [TextArea(3, 12)] public string lastReport;

        private Transform _root;
        public MiniMapPlan Plan { get; private set; }
        public NavGridData Nav { get; private set; }
        public DungeonLayoutData Layout { get; private set; }

        void Awake()
        {
            if (!Application.isPlaying || raidHosted) return;
            if (chestVisuals != null) ChestVisualSet.Override = chestVisuals;
            int s = seed != 0 ? seed : (int)(System.DateTime.UtcNow.Ticks & 0x7FFFFFFF) | 1;
            Debug.Log("[MiniMap] " + Assemble(s, true), this);
        }

        void OnDestroy()
        {
            if (chestVisuals != null && ChestVisualSet.Override == chestVisuals) ChestVisualSet.Override = null;
        }

        /// <summary>Removes the last assembled map (edit-mode previews).</summary>
        public void Clear()
        {
            if (_root == null) { var old = transform.Find("Assembled"); if (old != null) _root = old; }
            if (_root != null) { if (Application.isPlaying) Destroy(_root.gameObject); else DestroyImmediate(_root.gameObject); }
            _root = null;
        }

        /// <summary>
        /// The network raid's floor (owner, 2 Dec 2026): what the raid's assembler hands in and what this map built for it.
        /// Every process builds the geometry, doorways, navigation and layout; only the authority raises the monsters.
        /// </summary>
        public sealed class RaidFloor
        {
            public Transform parent;
            public DungeonLayoutData template;
            public bool authority;
            public readonly List<Transform> moduleRoots = new List<Transform>();
            public readonly List<DungeonDoorInteractable> doors = new List<DungeonDoorInteractable>();
            public readonly List<EnemyAgent> monsters = new List<EnemyAgent>();
            /// <summary>Every monster post of the placed modules, on every process (monsters are raised by the authority only).</summary>
            public readonly List<Vector3> posts = new List<Vector3>();
            public Vector3 exit;
            public float exitYaw;
            public bool ok;
        }

        /// <summary>Builds the map for <paramref name="mapSeed"/>. <paramref name="live"/>: also install it in the run and raise the monsters.</summary>
        public string Assemble(int mapSeed, bool live) { return AssembleCore(mapSeed, null, live, null); }

        /// <summary>Builds the network raid's floor for a map the raid has already planned (see MiniMapRaidPlan).</summary>
        public string AssembleForRaid(MiniMapPlan plan, RaidFloor raid) { return AssembleCore(plan.seed, plan, true, raid); }

        private string AssembleCore(int mapSeed, MiniMapPlan given, bool live, RaidFloor raid)
        {
            if (raid == null) Clear();
            lastSeed = mapSeed;
            var report = new System.Text.StringBuilder("seed " + mapSeed + ": ");
            MiniMapPlan plan = given;
            if (plan == null)
            {
                var specs = new List<MiniModuleSpec>();
                foreach (var m in modules) specs.Add(new MiniModuleSpec { id = m.moduleId, role = m.role, usableSockets = m.usableSockets });
                if (!MiniMapPlanner.TryCreate(mapSeed, specs, rules, out plan, out string reason))
                {
                    lastReport = report + "PLAN FAILED: " + reason;
                    if (live && director != null) director.enabled = false;
                    return lastReport;
                }
            }
            Plan = plan;

            if (raid != null) _root = raid.parent;
            else
            {
                _root = new GameObject("Assembled").transform;
                _root.SetParent(transform, false);
                if (!Application.isPlaying) _root.gameObject.hideFlags = HideFlags.DontSave;
            }

            // modules
            int cells = plan.width * plan.height;
            var placed = new MiniMapModuleData[cells];
            var rot = new Quaternion[cells];
            for (int c = 0; c < cells; c++)
            {
                rot[c] = Quaternion.Euler(0f, 90f * plan.cellTurns[c], 0f);
                MiniMapModuleData prefab = modules[plan.cellModule[c]];
                GameObject go = Instantiate(prefab.gameObject, plan.CellCentre(c), rot[c], _root);
                go.name = prefab.moduleId + " (" + (c % plan.width) + "," + (c / plan.width) + " turn " + plan.cellTurns[c] + ")";
                placed[c] = go.GetComponent<MiniMapModuleData>();
                if (raid != null)
                {
                    CryptRaidLighting.PrepareRoom(placed[c]);
                    details.Dress(placed[c]);
                }
                if (raid != null) raid.moduleRoots.Add(go.transform);
                report.Append(prefab.moduleId).Append(c % plan.width == plan.width - 1 ? " | " : ", ");
            }

            // doorways
            var allLamps = new List<CryptLightingData.Lamp>();
            int doors = 0, open = 0, rubble = 0, wall = 0;
            var plugs = new GameObject("Doorways").transform;
            plugs.SetParent(_root, false);
            for (int i = 0; i < plan.sockets.Count; i++)
            {
                PlannedSocket s = plan.sockets[i];
                if (raid != null && plan.passage == i)
                {
                    var secret = CryptPassage.Install(plugs, s, plan, plugWall, details, director, placed[s.cellB].moduleId == "Library");
                    raid.doors.Add(secret);
                    report.Append("secret " + i + " at " + s.position + ". ");
                    continue;
                }
                switch (s.fill)
                {
                    case SocketFill.Door:
                        doors++;
                        var door = Instantiate(plugDoor, s.position, Quaternion.LookRotation(s.intoA), plugs);
                        door.name = "Door " + i;
                        var interact = door.GetComponentInChildren<DungeonDoorInteractable>();
                        if (interact != null)
                        {
                            var leafCollider = door.transform.Find("Hinge/LeafCollider");
                            interact.Configure("door_mm_" + i, door.transform.Find("Hinge"), leafCollider != null ? leafCollider.GetComponent<Collider>() : null, 95f);
                            interact.ForbidEnemyOpening();
                            if (raid != null) raid.doors.Add(interact);
                        }
                        if (raid != null) CryptRaidLighting.MarkOpening(plugs, s);
                        else DoorwayLamps(s, placed, allLamps);
                        break;
                    case SocketFill.Open:
                        open++;
                        if (raid != null) CryptRaidLighting.MarkOpening(plugs, s);
                        else DoorwayLamps(s, placed, allLamps);
                        break;
                    default:
                        if (s.fill == SocketFill.Rubble) rubble++; else wall++;
                        GameObject halfPlug = s.fill == SocketFill.Rubble ? plugRubble : plugWall;
                        Instantiate(halfPlug, s.position, Quaternion.LookRotation(s.intoA), plugs).name = s.fill + " " + i + "A";
                        if (s.cellB >= 0) Instantiate(halfPlug, s.position, Quaternion.LookRotation(-s.intoA), plugs).name = s.fill + " " + i + "B";
                        break;
                }
            }
            report.Append(doors + " doors, " + open + " open archways, " + rubble + " rubble, " + wall + " bricked; links " + plan.links.Count +
                          ", start-exit " + plan.startExitSteps + " steps. ");
            Physics.SyncTransforms();

            // light: every module's lamps turned with it, plus the doorway fills
            var allPools = new List<CryptLightingData.Pool>();
            var allShafts = new List<CryptLightingData.Shaft>();
            for (int c = 0; c < cells; c++)
            {
                MiniMapModuleData d = placed[c];
                Vector3 o = plan.CellCentre(c);
                bool odd = (plan.cellTurns[c] & 1) == 1;
                foreach (var l in d.lamps)
                {
                    Vector3 a = o + rot[c] * l.boxMin, b = o + rot[c] * l.boxMax;
                    allLamps.Add(new CryptLightingData.Lamp { position = o + rot[c] * l.position, tint = l.tint, falloff = l.falloff, flicker = l.flicker,
                        boxMin = Vector3.Min(a, b), boxMax = Vector3.Max(a, b) });
                }
                foreach (var p in d.pools)
                    allPools.Add(new CryptLightingData.Pool { centre = o + rot[c] * p.centre, radii = odd ? new Vector3(p.radii.z, p.radii.y, p.radii.x) : p.radii, strength = p.strength, flicker = p.flicker });
                foreach (var sh in d.shafts)
                {
                    Vector3 sl = rot[c] * new Vector3(sh.slope.x, 0f, sh.slope.y);
                    allShafts.Add(new CryptLightingData.Shaft { centre = o + rot[c] * sh.centre, radii = odd ? new Vector3(sh.radii.z, sh.radii.y, sh.radii.x) : sh.radii,
                        slope = new Vector2(sl.x, sl.z), strength = sh.strength });
                }
            }
            if (lamps != null && stream != null)
            {
                lamps.lamps = allLamps.ToArray();
                stream.allLamps = allLamps.ToArray();
                stream.allPools = allPools.ToArray();
                stream.allShafts = allShafts.ToArray();
                stream.allFogs = new CryptLightingData.Fog[0];
                var urp = new GameObject("URP lights").transform;
                urp.SetParent(_root, false);
                foreach (var l in allLamps)
                {
                    var light = new GameObject("URP light").AddComponent<Light>();
                    light.transform.SetParent(urp, false);
                    light.transform.position = l.position;
                    light.type = LightType.Point;
                    float peak = Mathf.Max(0.001f, Mathf.Max(l.tint.x, Mathf.Max(l.tint.y, l.tint.z)));
                    light.color = new Color(l.tint.x / peak, l.tint.y / peak, l.tint.z / peak);
                    light.intensity = 3f * peak;
                    light.range = 9f;
                    light.shadows = LightShadows.None;
                }
            }

            // start, exit, chests and the monster navigation over the assembled map
            MiniMapModuleData startModule = placed[plan.startCell], exitModule = placed[plan.exitCell];
            Vector3 start = plan.CellCentre(plan.startCell) + rot[plan.startCell] * (startModule.hasStart ? startModule.start : Vector3.up * 0.1f);
            Vector3 exit = plan.CellCentre(plan.exitCell) + rot[plan.exitCell] * (exitModule.hasExit ? exitModule.exit : Vector3.zero);
            float exitYaw = exitModule.exitYaw + 90f * plan.cellTurns[plan.exitCell];
            float half = MiniMapPlanner.ModuleSize * 0.5f;
            var origin = new Vector3(-half, 0f, -half);
            int gw = Mathf.RoundToInt(plan.width * MiniMapPlanner.ModuleSize), gh = Mathf.RoundToInt(plan.height * MiniMapPlanner.ModuleSize);

            Nav = ScriptableObject.CreateInstance<NavGridData>();
            Nav.name = "MiniMap_Nav_" + mapSeed;
            Nav.width = gw; Nav.height = gh; Nav.cellSize = 1f; Nav.origin = origin; Nav.navPlaneHeight = 0f;
            Nav.mask = new string('.', gw * gh);
            int levelMask = config != null && config.levelMask.value != 0 ? config.levelMask.value : LayerMask.GetMask(GameConfig.LevelLayerName);
            NavGridSurface.Bake(Nav, _root, levelMask);
            HashSet<VectorInt> reach = Reach(Nav, start);

            DungeonLayoutData template = raid != null ? raid.template : layoutTemplate;
            Layout = template != null ? Instantiate(template) : ScriptableObject.CreateInstance<DungeonLayoutData>();
            Layout.name = "MiniMap_Layout_" + mapSeed;
            Layout.levelName = "Crypt";
            Layout.gridWidth = gw; Layout.gridHeight = gh; Layout.cellSize = 1; Layout.origin = origin;
            Vector2Int startCell = Layout.CellFromWorld(start);
            Layout.playerStartCell = startCell;
            Layout.playerSpawns.Clear(); Layout.playerSpawns.Add(startCell);
            Layout.extractionCell = Layout.CellFromWorld(exit);
            if (raid != null)
            {
                raid.posts.Clear();
                for (int c = 0; c < plan.width * plan.height; c++)
                    foreach (var p in placed[c].posts) raid.posts.Add(plan.CellCentre(c) + rot[c] * p.position);
                RaidLayout(plan, reach, startCell);
            }
            _encounters = raid == null ? null : new CryptEncounters(plan, placed);
            string chests = PlaceChests(plan, placed, rot, reach, start, exit, mapSeed, levelMask);
            bool exitReachable = reach.Contains(Nav.CellFromWorld(exit));
            report.Append("nav " + reach.Count + " cells reachable, exit " + (exitReachable ? "reachable" : "NOT REACHABLE") +
                          ", " + chests + ". ");

            if (raid != null)
            {
                raid.exit = exit; raid.exitYaw = exitYaw;
                if (raid.authority) report.Append(RaiseMonsters(plan, placed, rot, reach, raid));
                // Same boundary as room visibility: live graphical clients only, once per floor.
                if (CryptRoomSight.Install(_root, plan, placed, plugs) != null)
                {
                    var effects = Resources.Load<GameObject>("Emberdelve/CryptRaidEffects");
                    if (effects) Instantiate(effects, _root, false);
                    else Debug.LogWarning("Crypt raid effects prefab missing", this);
                }
                raid.ok = true;
                lastReport = report.ToString();
                return lastReport;
            }

            if (exitPortal != null)
            {
                exitPortal.SetPositionAndRotation(exit + Vector3.up * 1.25f, Quaternion.Euler(0f, exitYaw, 0f));
                Physics.SyncTransforms();
            }

            if (live)
            {
                if (playerRig != null)
                {
                    var cc = playerRig.GetComponent<CharacterController>();
                    if (cc != null) cc.enabled = false;
                    playerRig.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f * plan.cellTurns[plan.startCell] + 45f, 0f));
                    if (cc != null) cc.enabled = true;
                }
                if (director != null && !director.SetRuntimeLayout(Layout)) report.Append("RunDirector refused the layout. ");
                report.Append(RaiseMonsters(plan, placed, rot, reach));
            }
            else
            {
                int posts = 0, lost = 0;
                for (int c = 0; c < cells; c++)
                    foreach (var p in placed[c].posts)
                    {
                        posts++;
                        if (!reach.Contains(Nav.CellFromWorld(plan.CellCentre(c) + rot[c] * p.position))) lost++;
                    }
                report.Append(posts + " monster posts" + (lost > 0 ? ", " + lost + " NOT ON REACHABLE NAV" : ", all reachable") + ".");
            }
            lastReport = report.ToString();
            return lastReport;
        }

        private string RaiseMonsters(MiniMapPlan plan, MiniMapModuleData[] placed, Quaternion[] rot, HashSet<VectorInt> reach, RaidFloor raid = null)
        {
            if (director == null || config == null || servitor == null) return "monsters skipped (missing data). ";
            var parent = new GameObject("Enemies").transform;
            parent.SetParent(_root, false);
            if (raid != null) Layout.enemySpawns.Clear();
            FieldInfo tolerance = typeof(EnemyAgent).GetField("waypointTolerance", BindingFlags.Instance | BindingFlags.NonPublic);
            int made = 0, skipped = 0, archers = 0, keepers = 0, mages = 0, widows = 0, axemen = 0, empty = 0;
            // a bell's alarm reaches the whole room it rings in: the mini-map's rooms are ModuleSize across
            int moduleCells = Mathf.Max(1, Mathf.RoundToInt(MiniMapPlanner.ModuleSize / Mathf.Max(0.01f, Nav.cellSize)));
            for (int c = 0; c < placed.Length; c++)
            {
                int ordinary = 0;
                foreach (var p in placed[c].posts)
                {
                    Vector3 wp = plan.CellCentre(c) + rot[c] * p.position;
                    if (!reach.Contains(Nav.CellFromWorld(wp))) { skipped++; continue; }
                    bool isBoss = p.boss && boss != null && bossVisual != null;
                    EnemyData kind = servitor;
                    GameObject visual = servitorVisual;
                    string name = p.name;
                    if (isBoss) { kind = boss; visual = bossVisual; }
                    else
                    {
                        ordinary++;
                        if (_encounters != null)
                        {
                            switch (_encounters.Post(c, ordinary))
                            {
                                case CryptEncounters.Kind.Axeman: kind = skeletonAxeman; visual = skeletonAxemanVisual; axemen++; break;
                                case CryptEncounters.Kind.Widow: kind = templeWidow; visual = templeWidowVisual; widows++; break;
                                case CryptEncounters.Kind.Archer: kind = archer; visual = archerVisual; archers++; break;
                                case CryptEncounters.Kind.Mage: kind = emberKeeper; visual = emberKeeperVisual; mages++; break;
                                case CryptEncounters.Kind.Bell when keepers < maxBellKeepers:
                                    kind = bellKeeper; visual = bellKeeperVisual; keepers++; break;
                                default: empty++; continue;
                            }
                            if (kind == null || visual == null) { skipped++; continue; }
                            name = kind.displayName + " " + p.name;
                        }
                        else if (ordinary == 2 && c % 2 == 0 && archer != null && archerVisual != null) { kind = archer; visual = archerVisual; name = "Archer " + p.name; archers++; }
                        else if (ordinary == 2 && c % 4 == 1 && emberKeeper != null && emberKeeperVisual != null)
                        { kind = emberKeeper; visual = emberKeeperVisual; name = "Ember Keeper " + p.name; mages++; }
                        else if (ordinary == 1 && c % 4 == 3 && templeWidow != null && templeWidowVisual != null)
                        { kind = templeWidow; visual = templeWidowVisual; name = "Temple Widow " + p.name; widows++; }
                        else if (ordinary == 1 && c % 4 == 1 && skeletonAxeman != null && skeletonAxemanVisual != null)
                        { kind = skeletonAxeman; visual = skeletonAxemanVisual; name = "Skeleton Axeman " + p.name; axemen++; }
                        else if (ordinary == 3 && keepers < maxBellKeepers && bellKeeper != null && bellKeeperVisual != null)
                        { kind = bellKeeper; visual = bellKeeperVisual; name = "Bell Keeper " + p.name; keepers++; }
                    }
                    if (kind == servitor && !raiseServitors) { empty++; continue; }
                    EnemyAgent agent = EnemyAgent.CreateForFloor(kind, Nav, config, director, parent, wp, visual, name);
                    if (agent == null) { skipped++; continue; }
                    agent.AlarmModuleCells = moduleCells;
                    if (_encounters != null && !isBoss && (kind == archer || kind == emberKeeper))
                    {
                        foreach (var s in plan.sockets)
                        {
                            if (plan.passage >= 0 && s.position == plan.sockets[plan.passage].position) continue;
                            if (s.fill != SocketFill.Open || (s.cellA != c && s.cellB != c)) continue;
                            int other = s.cellA == c ? s.cellB : s.cellA;
                            if (other == _encounters.Refuge || other == plan.startCell) continue;
                            Vector3 inward = s.cellA == c ? s.intoA : -s.intoA;
                            Vector3 near = s.position + inward * 2f, far = s.position - inward * 3f;
                            if (!reach.Contains(Nav.CellFromWorld(near)) || !reach.Contains(Nav.CellFromWorld(far))) continue;
                            agent.SetPassagePatrol(near, far);
                            break;
                        }
                    }
                    agent.transform.rotation = Quaternion.Euler(0f, p.yaw + 90f * plan.cellTurns[c], 0f);
                    // the raid turns for the next waypoint 0.85 m early, which cuts corners on this 1 m grid
                    if (tolerance != null) tolerance.SetValue(agent, 0.25f);
                    if (agent.GetComponent<HealthComponent>() == null) agent.gameObject.AddComponent<HealthComponent>();
                    if (raid != null)
                    {
                        // the raid's run layout lists every monster it carries (content readiness: records == monsters)
                        raid.monsters.Add(agent);
                        Layout.enemySpawns.Add(new EnemySpawnSpec { cell = Layout.CellFromWorld(wp), enemy = kind });
                    }
                    made++;
                }
            }
            return made + " monsters (" + archers + " archers, " + keepers + " bell keepers, " + mages + " ember keepers, " + widows + " temple widows, " + axemen + " skeleton axemen)"
                + (empty > 0 ? ", " + empty + " servitor posts left empty" : "") + (skipped > 0 ? ", " + skipped + " skipped" : "") + ".";
        }

        /// <summary>
        /// The raid's run layout over the mini-map: a room per module, a player spawn in every module (the start module's
        /// own start first; the others at the reachable cell nearest the module's centre), the template's loot moved to
        /// reachable cells of the combat rooms. Chests and monsters are filled by PlaceChests and RaiseMonsters.
        /// </summary>
        private void RaidLayout(MiniMapPlan plan, HashSet<VectorInt> reach, Vector2Int startCell)
        {
            Layout.rooms.Clear();
            Layout.corridors.Clear();
            Layout.enemySpawns.Clear();
            Layout.playerSpawns.Clear();
            int cells = plan.width * plan.height;
            float half = MiniMapPlanner.ModuleSize * 0.5f;
            var taken = new HashSet<Vector2Int>();
            for (int c = 0; c < cells; c++)
            {
                Vector2Int lo = Layout.CellFromWorld(plan.CellCentre(c) + new Vector3(-half + 1f, 0f, -half + 1f));
                Vector2Int hi = Layout.CellFromWorld(plan.CellCentre(c) + new Vector3(half - 1f, 0f, half - 1f));
                Layout.rooms.Add(new RoomSpec { roomName = modules[plan.cellModule[c]].moduleId, minCell = lo, maxCell = hi });
            }
            // the start module first (cell 0 of the raid's plan), then the rest in cell order
            Layout.playerSpawns.Add(startCell); taken.Add(startCell);
            for (int c = 0; c < cells; c++)
            {
                if (c == plan.startCell) continue;
                if (NearestReachable(plan.CellCentre(c), reach, taken, out Vector2Int cell)) { Layout.playerSpawns.Add(cell); taken.Add(cell); }
            }
            Layout.playerStartCell = startCell;
            if (Layout.lootSpawns != null)
                for (int i = 0; i < Layout.lootSpawns.Count; i++)
                {
                    if (Layout.lootSpawns[i] == null) continue;
                    int c = 1 + i % Mathf.Max(1, cells - 2);
                    Vector3 near = plan.CellCentre(c) + new Vector3(((i * 7) % 9) - 4f, 0f, ((i * 5) % 9) - 4f);
                    if (NearestReachable(near, reach, taken, out Vector2Int cell)) { Layout.lootSpawns[i].cell = cell; taken.Add(cell); }
                }
        }

        private bool NearestReachable(Vector3 world, HashSet<VectorInt> reach, HashSet<Vector2Int> taken, out Vector2Int best)
        {
            best = default;
            Vector2Int centre = Layout.CellFromWorld(world);
            for (int r = 0; r < 16; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                        var cell = new Vector2Int(centre.x + dx, centre.y + dy);
                        if (taken.Contains(cell)) continue;
                        if (!GroundLevelPatch(Nav.CellFromWorld(Layout.CellCenterWorld(cell)), reach)) continue;
                        best = cell;
                        return true;
                    }
            return false;
        }

        /// <summary>
        /// A reachable cell on the raid's ground level (the run places players and loot at y = 0) with its eight neighbours
        /// reachable on that level too: no dais, pyramid step or pit, where a body set at y = 0 would stand inside a collider
        /// or in the air (a spawn on the Pyramid's dais fell through the world on 2 Dec 2026).
        /// </summary>
        private bool GroundLevelPatch(VectorInt cell, HashSet<VectorInt> reach)
        {
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    var n = new VectorInt(cell.x + dx, cell.y + dy);
                    if (!reach.Contains(n)) return false;
                    if (Nav.HasSurfaceHeights && Nav.IsInside(n.x, n.y) && Mathf.Abs(Nav.surfaceHeights[n.y * Nav.width + n.x]) > 0.2f) return false;
                }
            return true;
        }

        private void DoorwayLamps(PlannedSocket s, MiniMapModuleData[] placed, List<CryptLightingData.Lamp> into)
        {
            // a dim warm fill just inside the doorway on each side, so the way on reads from across the room
            foreach (int side in new[] { 0, 1 })
            {
                int cell = side == 0 ? s.cellA : s.cellB;
                if (cell < 0) continue;
                Vector3 inward = side == 0 ? s.intoA : -s.intoA;
                Vector3 centre = Plan.CellCentre(cell);
                float h = placed[cell].wallHeight, r = MiniMapPlanner.ModuleSize * 0.5f - 0.5f;
                into.Add(new CryptLightingData.Lamp { position = s.position + inward * 1.9f + Vector3.up * 2.3f, tint = new Vector3(0.95f, 0.6f, 0.28f), falloff = 0.75f,
                    flicker = 3.3f + (s.position.x + s.position.z) * 0.01f, boxMin = centre + new Vector3(-r, -0.5f, -r), boxMax = centre + new Vector3(r, h, r) });
            }
        }

        // ------------------------------------------------------------------ chests

        /// <summary>
        /// Chests of every kind (owner, 30 Nov 2026: more chests over the whole low-poly map). Every module's authored spot
        /// stays; extra spots stand against a north or south wall (the spawner turns a chest only 0 or 180 degrees), with
        /// the cells either side and two rows in front open, a wall behind, floor under and head room above, away from the
        /// start, the exit, monster posts and other chests, and only where the chest does not cut any reachable cell off.
        /// Richer kinds lie deeper: spots are ranked by walking distance from the start, sealed chests take the deepest,
        /// jeweler caches and ember chests the deeper two thirds, supply chests the rest. Same seed, same chests.
        /// </summary>
        private string PlaceChests(MiniMapPlan plan, MiniMapModuleData[] placed, Quaternion[] rot, HashSet<VectorInt> reach,
            Vector3 start, Vector3 exit, int mapSeed, int levelMask)
        {
            Layout.chestSpawns.Clear();
            Physics.SyncTransforms();
            _chestScale = 1f;
            foreach (ChestVariant kind in System.Enum.GetValues(typeof(ChestVariant)))
            {
                Vector3 size = ChestSpawner.SizeFor(kind) * ChestVisualSet.SizeScaleFor(chestVisuals, kind);
                _chestScale = Mathf.Max(_chestScale, Mathf.Max(size.x / 1.35f, Mathf.Max(size.z / 0.95f, size.y / 1.05f)));
            }
            int cells = plan.width * plan.height, lost = 0;
            VectorInt startCell = Nav.CellFromWorld(start);
            var avoid = new List<VectorInt> { startCell, Nav.CellFromWorld(exit) };
            for (int c = 0; c < cells; c++)
                foreach (var p in placed[c].posts) avoid.Add(Nav.CellFromWorld(plan.CellCentre(c) + rot[c] * p.position));

            if (_encounters != null)
            {
                foreach (var loot in Layout.lootSpawns)
                    if (loot != null) avoid.Add(new VectorInt(loot.cell.x, loot.cell.y));
                foreach (var s in plan.sockets)
                    if (s.cellB >= 0) avoid.Add(Nav.CellFromWorld(s.position));
            }
            var tiers = new List<TierLanding>(3);
            if (_encounters != null)
                foreach (var room in placed)
                {
                    switch (room.moduleId)
                    {
                        case "Library": tiers.Add(new TierLanding(room, new Vector3(9.5f,5,3.5f), new Vector3(6.5f,0,-7.5f))); break;
                        case "Chapel": tiers.Add(new TierLanding(room, new Vector3(-13.5f,4,-6.5f), new Vector3(-7.5f,0,-5.5f))); break;
                        case "PitHall": tiers.Add(new TierLanding(room, new Vector3(2.5f,-6,3.75f), new Vector3(1.5f,0,7.5f))); break;
                    }
                }
            Dictionary<VectorInt, List<Vector3>> clutter = CollectClutter(tiers);
            var shifts = new Dictionary<VectorInt, float>();
            int crowded = 0;
            var spots = new List<VectorInt>();
            for (int c = 0; c < cells; c++)
                foreach (Vector3 lp in placed[c].chests)
                {
                    VectorInt cell = Nav.CellFromWorld(plan.CellCentre(c) + rot[c] * lp);
                    if (!reach.Contains(cell)) { lost++; continue; }
                    if (!TryClearShift(cell, reach, clutter, levelMask, out float shift)) { crowded++; continue; }
                    shifts[cell] = shift;
                    spots.Add(cell);
                }

            var candidates = new List<VectorInt>();
            foreach (VectorInt cell in reach)
                if (IsWallSpot(cell, reach, levelMask) && TryClearShift(cell, reach, clutter, levelMask, out float shift))
                {
                    candidates.Add(cell);
                    shifts[cell] = shift;
                }
            candidates.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));   // a HashSet has no stable order
            var random = new System.Random(mapSeed ^ 0x3C5E57);
            for (int i = candidates.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (candidates[i], candidates[j]) = (candidates[j], candidates[i]); }
            var blocked = new HashSet<VectorInt>(spots);
            int open = Connected(reach, blocked, startCell), added = 0;
            int wanted = Mathf.Max(extraChests, targetChests - spots.Count);
            int Room(VectorInt c) => c.x / 32 + c.y / 32 * plan.width;
            int[] perRoom = new int[cells];
            foreach (var spot in spots) perRoom[Room(spot)]++;
            // Fill the scarce rooms before spending the rest of the budget. The seeded order
            // breaks ties. If a room has no suitable wall, also try a freestanding cache.
            var fallback = new List<VectorInt>();
            if (_encounters != null)
            {
                foreach (var cell in reach)
                {
                    if (Near(cell, avoid, 3) || Near(cell, spots, chestSpacing) || !GroundLevelPatch(cell, reach)) continue;
                    if (Mathf.Abs(Nav.CellCenter(cell.x, cell.y).y) > .05f) continue;
                    fallback.Add(cell);
                }
                fallback.Sort((a,b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
                for (int i = fallback.Count - 1; i > 0; i--)
                { int j = random.Next(i + 1); (fallback[i], fallback[j]) = (fallback[j], fallback[i]); }
            }
            int wallCount = candidates.Count;
            candidates.AddRange(fallback);
            for (int pass = _encounters == null ? 5 : 1; pass <= 5 && added < wanted; pass++)
            for (int ci = 0; ci < candidates.Count && added < wanted; ci++)
            {
                var cell = candidates[ci];
                int room = Room(cell);
                if (_encounters != null)
                {
                    int cap = _encounters.ChestLimit(room);
                    if (perRoom[room] >= Mathf.Min(pass, cap + (pass == 5 ? 1 : 0))) continue;
                    if (ci >= wallCount)
                    {
                        if (Near(cell, spots, chestSpacing) || !TryClearShift(cell, reach, clutter, levelMask, out float freeShift)) continue;
                        if (!MapRaycast(Nav.CellCenter(cell.x, cell.y) + Vector3.up * .45f, Vector3.down, .6f, levelMask, out var support)
                            || Mathf.Abs(support.point.y) > .06f) continue;
                        shifts[cell] = freeShift;
                    }
                }
                if (Near(cell, spots, chestSpacing) || Near(cell, avoid, chestSpacing / 2 + 1)) continue;
                blocked.Add(cell);
                int after = Connected(reach, blocked, startCell);
                if (after != open - 1) { blocked.Remove(cell); continue; }   // it would cut some cells off
                open = after;
                spots.Add(cell);
                perRoom[room]++;
                added++;
            }

            Dictionary<VectorInt, int> depth = Distances(reach, startCell);
            int DepthOf(VectorInt v) => depth.TryGetValue(v, out int d) ? d : 0;
            int Score(VectorInt cell) => DepthOf(cell) + (_encounters?.TreasureBonus(Room(cell)) ?? 0);
            spots.Sort((a,b) =>
            {
                int rank = Score(b).CompareTo(Score(a));
                return rank != 0 ? rank : a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);
            });
            if (_encounters != null)
            {
                // Spread the two sealed caches between the vault and another defended room.
                int other = spots.FindIndex(c => Room(c) != plan.exitCell && _encounters.IsGuarded(Room(c)));
                if (spots.Count > 1 && Room(spots[0]) == plan.exitCell && other > 1)
                    (spots[1], spots[other]) = (spots[other], spots[1]);
            }
            int n = spots.Count;
            var kinds = new ChestVariant[n];
            int k = 0;
            for (int i = 0; i < (sealedTable != null ? Mathf.Max(1, n / 10) : 0) && k < n; i++) kinds[k++] = ChestVariant.Sealed;
            var window = new List<int>();
            for (int i = k; i < k + (n - k) * 2 / 3; i++) window.Add(i);
            for (int i = window.Count - 1; i > 0; i--) { int j = random.Next(i + 1); (window[i], window[j]) = (window[j], window[i]); }
            int jewelers = jewelerTable != null ? Mathf.Max(2, n / 7) : 0, embers = emberTable != null ? Mathf.Max(3, n / 3) : 0;
            for (int i = k; i < n; i++) kinds[i] = ChestVariant.Supply;
            for (int w = 0; w < window.Count; w++)
            {
                if (w < jewelers) kinds[window[w]] = ChestVariant.Jeweler;
                else if (w < jewelers + embers) kinds[window[w]] = ChestVariant.Ember;
            }

            // The passage offers a shortcut to a valuable cache. Preserve the economy and
            // seed count by exchanging variants rather than adding an extra loot roll.
            if (_encounters != null && plan.passage >= 0 && jewelerTable != null)
            {
                var socket = plan.sockets[plan.passage];
                int far = placed[socket.cellB].moduleId == "Library" ? socket.cellA : socket.cellB;
                int jewel = System.Array.IndexOf(kinds, ChestVariant.Jeweler);
                int nearest = -1;
                float distance = float.PositiveInfinity;
                for (int i = 0; i < n; i++)
                {
                    if (Room(spots[i]) != far) continue;
                    float d = (Nav.CellCenter(spots[i].x,spots[i].y) - socket.position).sqrMagnitude;
                    if (d < distance) { nearest = i; distance = d; }
                }
                if (nearest >= 0 && jewel >= 0 && kinds[nearest] != ChestVariant.Sealed)
                    (kinds[nearest],kinds[jewel]) = (kinds[jewel],kinds[nearest]);
            }
            int chestSeed = 401 + (mapSeed & 0xFFFF);
            var counts = new int[4];
            for (int i = 0; i < n; i++)
            {
                LootTable table = TableFor(kinds[i]);
                if (table == null) continue;
                VectorInt cell = spots[i];
                bool northOpen = reach.Contains(new VectorInt(cell.x, cell.y + 1));
                float moved = shifts.TryGetValue(cell, out float s) ? s : 0f;
                Layout.chestSpawns.Add(new ChestSpawnSpec
                {
                    cell = new Vector2Int(cell.x, cell.y), variant = kinds[i], seed = chestSeed++, lootTable = table,
                    bodyMaterial = chestTemplate != null ? chestTemplate.bodyMaterial : null,
                    lidMaterial = chestTemplate != null ? chestTemplate.lidMaterial : null,
                    yaw = northOpen ? 0f : 180f,
                    offset = new Vector2(0f, northOpen ? moved : -moved),
                });
                counts[(int)kinds[i]]++;
            }
            foreach (var tier in tiers) MoveTierReward(tier, reach, clutter, levelMask);
            return Layout.chestSpawns.Count + " chests (" + counts[(int)ChestVariant.Supply] + " supply, " + counts[(int)ChestVariant.Ember] + " ember, " +
                   counts[(int)ChestVariant.Jeweler] + " jeweler, " + counts[(int)ChestVariant.Sealed] + " sealed; " + added + " extra)" +
                   (lost > 0 ? ", " + lost + " authored spots unreachable" : "") +
                   (crowded > 0 ? ", " + crowded + " authored spots not clear" : "");
        }

        private readonly struct TierLanding
        {
            public readonly Transform Room;
            public readonly Vector3 Target, Entry;

            public TierLanding(MiniMapModuleData room, Vector3 target, Vector3 entry)
            {
                Room = room.transform;
                Target = Room.TransformPoint(target);
                Entry = Room.TransformPoint(entry);
            }
        }

        // A 2D nav cell cannot tell the deck from the floor underneath it. Use surveyed
        // landings with their own support, approach and lid tests, retaining the original
        // reward, loot seed and position in the deterministic spawn list.
        private void MoveTierReward(TierLanding tier, HashSet<VectorInt> reach,
            Dictionary<VectorInt, List<Vector3>> clutter, int mask)
        {
            Vector3 entry = tier.Entry;
            if (!reach.Contains(Nav.CellFromWorld(entry)) || !Supported(entry)) return;
            Vector3 p = tier.Target;
            Vector2Int cell=Layout.CellFromWorld(p);
            ChestSpawnSpec move=null;
            foreach (var spec in Layout.chestSpawns)
            {
                if (spec.cell==cell) return;
                Vector3 v=tier.Room.InverseTransformPoint(spec.Ground(Layout));
                if (Mathf.Abs(v.x)>=16 || Mathf.Abs(v.z)>=16 || spec.variant==ChestVariant.Sealed ||
                    spec.variant==ChestVariant.Jeweler) continue;
                if (move==null || spec.variant==ChestVariant.Ember) move=spec;
            }
            if (move==null) return;
            bool Supported(Vector3 point) =>
                MapRaycast(point+Vector3.up*.39f,Vector3.down,.5f,mask,out var hit)
                && Mathf.Abs(hit.point.y-point.y)<.04f && hit.normal.y>.98f;
            foreach (float x in new[]{-ClearHalfWidth,ClearHalfWidth})
                foreach (float z in new[]{-ClearHalfDepth,ClearHalfDepth})
                    if (!Supported(p+new Vector3(x,0,z))) return;
            foreach(int front in new[]{1,-1})
            {
                var approach=p+Vector3.forward*(front*(ClearHalfDepth+.65f));
                if (!Supported(approach)) continue;
                var clearance=new Bounds();
                clearance.SetMinMax(p+new Vector3(-ClearHalfWidth,FloorGap,-ClearHalfDepth-(front>0?LidReach:0)),
                    p+new Vector3(ClearHalfWidth,LidHigh,ClearHalfDepth+(front<0?LidReach:0)));
                if (!IsClear(clearance,Nav.CellFromWorld(p),clutter,mask) ||
                    !IsClear(new Bounds(approach+Vector3.up, new Vector3(.8f,1.88f,.8f)),Nav.CellFromWorld(approach),clutter,mask)) continue;
                move.stairAccess=Layout.CellFromWorld(entry);
                move.cell=cell;
                // The pit stash sits a quarter metre off centre, clear of the broken planks.
                Vector3 shift = p - Layout.CellCenterWorld(cell);
                move.offset = new Vector2(shift.x, shift.z);
                move.elevation=p.y-Layout.origin.y;
                move.yaw=front>0?0:180;
                return;
            }
        }

        // The largest chest (Sealed, 1.35 x 0.95 x 1.05 m) decides the room every spot must have, so any kind fits it.
        // Measured for the standard sealed chest (1.35 x 0.95 x 1.05 m) and multiplied by _chestScale: the largest chest of
        // this map's set relative to that one, once the set's per-kind sizeScale is applied (1 Dec: chests made bigger).
        private CryptEncounters _encounters;
        private float _chestScale = 1f;
        private float ClearHalfWidth => 0.70f * _chestScale;
        private float ClearHalfDepth => 0.48f * _chestScale;
        private float ClearHeight => 1.08f * _chestScale;
        private const float FloorGap = 0.05f;      // the floor itself is not clutter
        private const float WallGap = 0.02f;       // the chest's back may touch the wall behind it
        // The lid hinges on the back top edge and opens 95 degrees (LowPolyChestVisualSet), so its top swings back past the
        // hinge by about its height plus a tenth of its depth (0.45 m for the sealed lid) and up to about 1.6 m: that space must be free too.
        // Smaller chests hinge further forward than the largest box's back (the jeweler cache by 0.28 m), so the zone reaches
        // LidForward past that back as well.
        private float LidReach => 0.50f * _chestScale;
        private float LidForward => 0.35f * _chestScale;
        private float LidLow => 0.50f * _chestScale;
        private float LidHigh => 1.75f * _chestScale;
        private float MaxShift => 0.55f * _chestScale;
        private const float ShiftStep = 0.05f;

        /// <summary>
        /// The chest's box at a spot, in world space: centred on the cell, its front toward the open side (north when north is
        /// reachable), its back shortened by <see cref="WallGap"/> so the wall it stands against does not count.
        /// </summary>
        private Bounds ChestBox(VectorInt cell, HashSet<VectorInt> reach, float shift, bool lid)
        {
            Vector3 centre = Nav.CellCenter(cell.x, cell.y);
            float front = reach.Contains(new VectorInt(cell.x, cell.y + 1)) ? 1f : -1f;
            // z measured toward the front; the body, or the space behind its hinge that the opening lid swings through
            float zMin = lid ? -ClearHalfDepth + shift - LidReach : -ClearHalfDepth + WallGap + shift;
            float zMax = lid ? -ClearHalfDepth + shift + LidForward : ClearHalfDepth + shift;
            if (front < 0f) { float t = zMin; zMin = -zMax; zMax = -t; }
            var min = new Vector3(centre.x - ClearHalfWidth, lid ? LidLow : FloorGap, centre.z + zMin);
            var max = new Vector3(centre.x + ClearHalfWidth, lid ? LidHigh : ClearHeight, centre.z + zMax);
            var box = new Bounds();
            box.SetMinMax(min, max);
            return box;
        }

        /// <summary>
        /// The smallest move off the wall (0 to <see cref="MaxShift"/> m toward the open side) at which both the chest and
        /// the space its lid swings through are clear. False when there is none.
        /// </summary>
        private bool TryClearShift(VectorInt cell, HashSet<VectorInt> reach, Dictionary<VectorInt, List<Vector3>> clutter, int levelMask, out float shift)
        {
            for (shift = 0f; shift <= MaxShift + 0.001f; shift += ShiftStep)
                if (IsClear(ChestBox(cell, reach, shift, false), cell, clutter, levelMask) && IsClear(ChestBox(cell, reach, shift, true), cell, clutter, levelMask))
                    return true;
            shift = 0f;
            return false;
        }

        /// <summary>
        /// True when nothing of the assembled map stands where the chest would: no level collider in its box, and no vertex
        /// of any mesh inside it either (rubble, offerings and other dressing often have no collider; the stone chunk found
        /// inside an opened chest on 30 Nov 2026 was one of them).
        /// </summary>
        private bool IsClear(Bounds box, VectorInt cell, Dictionary<VectorInt, List<Vector3>> clutter, int levelMask)
        {
            // every layer: dressing such as coffins, plinths and candelabra has colliders off the level layer. Only the map's own
            // colliders count, so the same plan gives the same chests on every process (the network raid's server and clients
            // differ in players, scene monsters and loot at this moment).
            foreach (Collider hit in Physics.OverlapBox(box.center, box.extents, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                if (_root != null && hit.transform.IsChildOf(_root) && (playerRig == null || !hit.transform.IsChildOf(playerRig))) return false;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!clutter.TryGetValue(new VectorInt(cell.x + dx, cell.y + dy), out List<Vector3> points)) continue;
                    for (int i = 0; i < points.Count; i++) if (box.Contains(points[i])) return false;
                }
            return true;
        }

        /// <summary>
        /// Every mesh vertex of the assembled map between the floor and chest height, bucketed by nav cell. Floors and
        /// ceilings fall outside the height band; a mesh that cannot be read contributes the corners of its bounds when
        /// it is small (dressing), and nothing when it is large (its colliders speak for it).
        /// </summary>
        private Dictionary<VectorInt, List<Vector3>> CollectClutter(List<TierLanding> tiers)
        {
            var clutter = new Dictionary<VectorInt, List<Vector3>>();
            // Keep the ground pass unchanged. Only retain upper/lower vertices in the three
            // candidate footprints, including both approach directions and the swept lid.
            float half = Mathf.Max(ClearHalfWidth, ClearHalfDepth + Mathf.Max(LidReach, 1.1f));
            float height = Mathf.Max(LidHigh, 2f);
            var zones = new Bounds[tiers.Count];
            for (int i = 0; i < tiers.Count; i++)
                zones[i] = new Bounds(tiers[i].Target + Vector3.up * (height * .5f),
                    new Vector3(2 * half, height, 2 * half));
            bool InLootBand(Vector3 w)
            {
                if (w.y > FloorGap && w.y < LidHigh) return true;
                foreach (var zone in zones)
                    if (zone.Contains(w)) return true;
                return false;
            }
            void Add(Vector3 w)
            {
                if (!InLootBand(w)) return;
                VectorInt key = Nav.CellFromWorld(w);
                if (!clutter.TryGetValue(key, out List<Vector3> list)) clutter[key] = list = new List<Vector3>();
                list.Add(w);
            }
            if (_root == null) return clutter;
            var vertices = new List<Vector3>();
            foreach (MeshFilter filter in _root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null) continue;
                Bounds b = renderer.bounds;
                if (b.max.y <= FloorGap || b.min.y >= LidHigh)
                {
                    bool nearTier = false;
                    foreach (var zone in zones)
                        if (zone.Intersects(b)) { nearTier = true; break; }
                    if (!nearTier) continue;
                }
                if (!mesh.isReadable)
                {
                    if (b.size.magnitude > 1.5f) continue;
                    for (int i = 0; i < 8; i++)
                        Add(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    Add(b.center);
                    continue;
                }
                Matrix4x4 m = filter.transform.localToWorldMatrix;
                mesh.GetVertices(vertices);
                for (int i = 0; i < vertices.Count; i++) Add(m.MultiplyPoint3x4(vertices[i]));
            }
            return clutter;
        }

        private LootTable TableFor(ChestVariant kind)
        {
            switch (kind)
            {
                case ChestVariant.Ember: return emberTable;
                case ChestVariant.Sealed: return sealedTable;
                case ChestVariant.Jeweler: return jewelerTable;
                default: return supplyTable != null ? supplyTable : chestTemplate != null ? chestTemplate.lootTable : null;
            }
        }

        private bool IsWallSpot(VectorInt c, HashSet<VectorInt> reach, int levelMask)
        {
            bool north = reach.Contains(new VectorInt(c.x, c.y + 1)), south = reach.Contains(new VectorInt(c.x, c.y - 1));
            if (north == south) return false;                       // a wall on exactly one of the two sides
            int front = north ? 1 : -1;
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!reach.Contains(new VectorInt(c.x + dx, c.y))) return false;              // room for its width
                if (!reach.Contains(new VectorInt(c.x + dx, c.y + front))) return false;      // three clear rows in front
                if (!reach.Contains(new VectorInt(c.x + dx, c.y + 2 * front))) return false;
                if (!reach.Contains(new VectorInt(c.x + dx, c.y + 3 * front))) return false;     // it may move up to 0.55 m off the wall
            }
            Vector3 centre = Nav.CellCenter(c.x, c.y);
            centre.y = 0f;
            if (!MapRaycast(centre + Vector3.up * 0.5f, new Vector3(0f, 0f, -front), 1.0f, levelMask, out _)) return false;
            if (!MapRaycast(centre + Vector3.up * 0.5f, Vector3.down, 0.8f, levelMask, out RaycastHit floor) ||
                Mathf.Abs(floor.point.y) > 0.12f) return false;
            if (MapRaycast(centre + Vector3.up * 0.1f, Vector3.up, Mathf.Max(2.2f, LidHigh + 0.3f), levelMask, out _)) return false;
            return true;
        }

        /// <summary>
        /// The nearest hit on the assembled map's own colliders. Anything else in the scene (the raid's authored monsters on
        /// the server, players) is ignored, so every process of the network raid places the same chests (2 Dec 2026: the
        /// server's wall test hit scene monsters the clients do not have and its chest ids differed).
        /// </summary>
        private bool MapRaycast(Vector3 origin, Vector3 direction, float distance, int mask, out RaycastHit nearest)
        {
            nearest = default;
            bool found = false;
            foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, distance, mask, QueryTriggerInteraction.Ignore))
            {
                if (_root == null || !hit.transform.IsChildOf(_root) || (playerRig != null && hit.transform.IsChildOf(playerRig))) continue;
                if (!found || hit.distance < nearest.distance) { nearest = hit; found = true; }
            }
            return found;
        }

        private static bool Near(VectorInt cell, List<VectorInt> others, int cells)
        {
            for (int i = 0; i < others.Count; i++)
                if (Mathf.Abs(others[i].x - cell.x) < cells && Mathf.Abs(others[i].y - cell.y) < cells) return true;
            return false;
        }

        /// <summary>Cells of <paramref name="reach"/> still connected to the start (4-neighbour) with the blocked cells removed.</summary>
        private int Connected(HashSet<VectorInt> reach, HashSet<VectorInt> blocked, VectorInt start)
        {
            return Distances(reach, start, blocked).Count;
        }

        private Dictionary<VectorInt, int> Distances(HashSet<VectorInt> reach, VectorInt start, HashSet<VectorInt> blocked = null)
        {
            var dist = new Dictionary<VectorInt, int>();
            if (!reach.Contains(start) || (blocked != null && blocked.Contains(start))) return dist;
            var q = new Queue<VectorInt>();
            dist[start] = 0; q.Enqueue(start);
            while (q.Count > 0)
            {
                VectorInt c = q.Dequeue();
                int d = dist[c] + 1;
                for (int i = 0; i < 4; i++)
                {
                    var nb = new VectorInt(c.x + (i == 0 ? 1 : i == 1 ? -1 : 0), c.y + (i == 2 ? 1 : i == 3 ? -1 : 0));
                    if (dist.ContainsKey(nb) || !reach.Contains(nb) || (blocked != null && blocked.Contains(nb))) continue;
                    if (_encounters != null && !Nav.CanTraverse(c.x, c.y, nb.x, nb.y)) continue;
                    dist[nb] = d;
                    q.Enqueue(nb);
                }
            }
            return dist;
        }

        private static HashSet<VectorInt> Reach(NavGridData grid, Vector3 from)
        {
            var seen = new HashSet<VectorInt>();
            VectorInt start = grid.CellFromWorld(from);
            if (!grid.IsWalkable(start.x, start.y)) return seen;
            var q = new Queue<VectorInt>();
            seen.Add(start); q.Enqueue(start);
            while (q.Count > 0)
            {
                VectorInt c = q.Dequeue();
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        var n = new VectorInt(c.x + dx, c.y + dy);
                        if (seen.Contains(n) || !grid.CanTraverse(c.x, c.y, n.x, n.y)) continue;
                        seen.Add(n); q.Enqueue(n);
                    }
            }
            return seen;
        }
    }
}
#endif
