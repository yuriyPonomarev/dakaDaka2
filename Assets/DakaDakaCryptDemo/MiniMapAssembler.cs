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
        public MiniMapRules rules = new MiniMapRules();
        public MiniMapModuleData[] modules = new MiniMapModuleData[0];
        public GameObject plugWall, plugRubble, plugDoor;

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
        public EnemyData emberKeeper, templeWidow;
        public GameObject emberKeeperVisual, templeWidowVisual;
        [Tooltip("Owner, 1 Dec 2026: the old skeleton with the one-handed sword (the servitor sentry) is taken off the map; the posts it held stay empty. On = raise it again.")]
        public bool raiseServitors = false;
        public Transform playerRig;
        public Transform exitPortal;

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
            if (!Application.isPlaying) return;
            int s = seed != 0 ? seed : (int)(System.DateTime.UtcNow.Ticks & 0x7FFFFFFF) | 1;
            Debug.Log("[MiniMap] " + Assemble(s, true), this);
        }

        /// <summary>Removes the last assembled map (edit-mode previews).</summary>
        public void Clear()
        {
            if (_root == null) { var old = transform.Find("Assembled"); if (old != null) _root = old; }
            if (_root != null) { if (Application.isPlaying) Destroy(_root.gameObject); else DestroyImmediate(_root.gameObject); }
            _root = null;
        }

        /// <summary>Builds the map for <paramref name="mapSeed"/>. <paramref name="live"/>: also install it in the run and raise the monsters.</summary>
        public string Assemble(int mapSeed, bool live)
        {
            Clear();
            lastSeed = mapSeed;
            var report = new System.Text.StringBuilder("seed " + mapSeed + ": ");
            var specs = new List<MiniModuleSpec>();
            foreach (var m in modules) specs.Add(new MiniModuleSpec { id = m.moduleId, role = m.role, usableSockets = m.usableSockets });
            if (!MiniMapPlanner.TryCreate(mapSeed, specs, rules, out MiniMapPlan plan, out string reason))
            {
                lastReport = report + "PLAN FAILED: " + reason;
                if (live && director != null) director.enabled = false;
                return lastReport;
            }
            Plan = plan;

            _root = new GameObject("Assembled").transform;
            _root.SetParent(transform, false);
            if (!Application.isPlaying) _root.gameObject.hideFlags = HideFlags.DontSave;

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
                report.Append(prefab.moduleId).Append(c % plan.width == plan.width - 1 ? " | " : ", ");
            }

            // doorways
            var allLamps = new List<CryptDemoLamps.Lamp>();
            int doors = 0, open = 0, rubble = 0, wall = 0;
            var plugs = new GameObject("Doorways").transform;
            plugs.SetParent(_root, false);
            for (int i = 0; i < plan.sockets.Count; i++)
            {
                PlannedSocket s = plan.sockets[i];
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
                            interact.Configure("mm_door_" + i, door.transform.Find("Hinge"), leafCollider != null ? leafCollider.GetComponent<Collider>() : null, 95f);
                            interact.ForbidEnemyOpening();
                        }
                        DoorwayLamps(s, placed, allLamps);
                        break;
                    case SocketFill.Open:
                        open++;
                        DoorwayLamps(s, placed, allLamps);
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
            var allPools = new List<CryptDemoLamps.Pool>();
            var allShafts = new List<CryptDemoLamps.Shaft>();
            for (int c = 0; c < cells; c++)
            {
                MiniMapModuleData d = placed[c];
                Vector3 o = plan.CellCentre(c);
                bool odd = (plan.cellTurns[c] & 1) == 1;
                foreach (var l in d.lamps)
                {
                    Vector3 a = o + rot[c] * l.boxMin, b = o + rot[c] * l.boxMax;
                    allLamps.Add(new CryptDemoLamps.Lamp { position = o + rot[c] * l.position, tint = l.tint, falloff = l.falloff, flicker = l.flicker,
                        boxMin = Vector3.Min(a, b), boxMax = Vector3.Max(a, b) });
                }
                foreach (var p in d.pools)
                    allPools.Add(new CryptDemoLamps.Pool { centre = o + rot[c] * p.centre, radii = odd ? new Vector3(p.radii.z, p.radii.y, p.radii.x) : p.radii, strength = p.strength, flicker = p.flicker });
                foreach (var sh in d.shafts)
                {
                    Vector3 sl = rot[c] * new Vector3(sh.slope.x, 0f, sh.slope.y);
                    allShafts.Add(new CryptDemoLamps.Shaft { centre = o + rot[c] * sh.centre, radii = odd ? new Vector3(sh.radii.z, sh.radii.y, sh.radii.x) : sh.radii,
                        slope = new Vector2(sl.x, sl.z), strength = sh.strength });
                }
            }
            if (lamps != null && stream != null)
            {
                lamps.lamps = allLamps.ToArray();
                stream.allLamps = allLamps.ToArray();
                stream.allPools = allPools.ToArray();
                stream.allShafts = allShafts.ToArray();
                stream.allFogs = new CryptDemoLamps.Fog[0];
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

            Layout = layoutTemplate != null ? Instantiate(layoutTemplate) : ScriptableObject.CreateInstance<DungeonLayoutData>();
            Layout.name = "MiniMap_Layout_" + mapSeed;
            Layout.levelName = "Crypt";
            Layout.gridWidth = gw; Layout.gridHeight = gh; Layout.cellSize = 1; Layout.origin = origin;
            Vector2Int startCell = Layout.CellFromWorld(start);
            Layout.playerStartCell = startCell;
            Layout.playerSpawns.Clear(); Layout.playerSpawns.Add(startCell);
            Layout.extractionCell = Layout.CellFromWorld(exit);
            Layout.chestSpawns.Clear();
            int chestSeed = 401 + (mapSeed & 0xFFFF), lostChests = 0;
            for (int c = 0; c < cells; c++)
                foreach (Vector3 lp in placed[c].chests)
                {
                    Vector3 wp = plan.CellCentre(c) + rot[c] * lp;
                    Vector2Int cell = Layout.CellFromWorld(wp);
                    if (!reach.Contains(new VectorInt(cell.x, cell.y))) { lostChests++; continue; }
                    if (chestTemplate != null)
                        Layout.chestSpawns.Add(new ChestSpawnSpec { cell = cell, variant = chestTemplate.variant, seed = chestSeed++, lootTable = chestTemplate.lootTable,
                            bodyMaterial = chestTemplate.bodyMaterial, lidMaterial = chestTemplate.lidMaterial });
                }
            bool exitReachable = reach.Contains(Nav.CellFromWorld(exit));
            report.Append("nav " + reach.Count + " cells reachable, exit " + (exitReachable ? "reachable" : "NOT REACHABLE") +
                          ", " + Layout.chestSpawns.Count + " chests" + (lostChests > 0 ? " (" + lostChests + " unreachable skipped)" : "") + ". ");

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

        private string RaiseMonsters(MiniMapPlan plan, MiniMapModuleData[] placed, Quaternion[] rot, HashSet<VectorInt> reach)
        {
            if (director == null || config == null || servitor == null) return "monsters skipped (missing data). ";
            var parent = new GameObject("Enemies").transform;
            parent.SetParent(_root, false);
            FieldInfo tolerance = typeof(EnemyAgent).GetField("waypointTolerance", BindingFlags.Instance | BindingFlags.NonPublic);
            int made = 0, skipped = 0, archers = 0, keepers = 0, mages = 0, widows = 0, empty = 0;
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
                        if (ordinary == 2 && c % 2 == 0 && archer != null && archerVisual != null) { kind = archer; visual = archerVisual; name = "Archer " + p.name; archers++; }
                        else if (ordinary == 3 && keepers < maxBellKeepers && bellKeeper != null && bellKeeperVisual != null)
                        { kind = bellKeeper; visual = bellKeeperVisual; name = "Bell Keeper " + p.name; keepers++; }
                    }
                    EnemyAgent agent = EnemyAgent.CreateForFloor(kind, Nav, config, director, parent, wp, visual, name);
                    if (agent == null) { skipped++; continue; }
                    agent.AlarmModuleCells = moduleCells;
                    agent.transform.rotation = Quaternion.Euler(0f, p.yaw + 90f * plan.cellTurns[c], 0f);
                        else if (ordinary == 2 && c % 4 == 1 && emberKeeper != null && emberKeeperVisual != null)
                        { kind = emberKeeper; visual = emberKeeperVisual; name = "Ember Keeper " + p.name; mages++; }
                        else if (ordinary == 1 && c % 4 == 3 && templeWidow != null && templeWidowVisual != null)
                        { kind = templeWidow; visual = templeWidowVisual; name = "Temple Widow " + p.name; widows++; }
                    // the raid turns for the next waypoint 0.85 m early, which cuts corners on this 1 m grid
                    if (tolerance != null) tolerance.SetValue(agent, 0.25f);
                    if (agent.GetComponent<HealthComponent>() == null) agent.gameObject.AddComponent<HealthComponent>();
                    if (kind == servitor && !raiseServitors) { empty++; continue; }
                    made++;
                }
            }
            return made + " monsters (" + archers + " archers, " + keepers + " bell keepers, " + mages + " ember keepers, " + widows + " temple widows)"
                + (empty > 0 ? ", " + empty + " servitor posts left empty" : "") + (skipped > 0 ? ", " + skipped + " skipped" : "") + ".";
        }

        private void DoorwayLamps(PlannedSocket s, MiniMapModuleData[] placed, List<CryptDemoLamps.Lamp> into)
        {
            // a dim warm fill just inside the doorway on each side, so the way on reads from across the room
            foreach (int side in new[] { 0, 1 })
            {
                int cell = side == 0 ? s.cellA : s.cellB;
                if (cell < 0) continue;
                Vector3 inward = side == 0 ? s.intoA : -s.intoA;
                Vector3 centre = Plan.CellCentre(cell);
                float h = placed[cell].wallHeight, r = MiniMapPlanner.ModuleSize * 0.5f - 0.5f;
                into.Add(new CryptDemoLamps.Lamp { position = s.position + inward * 1.9f + Vector3.up * 2.3f, tint = new Vector3(0.95f, 0.6f, 0.28f), falloff = 0.75f,
                    flicker = 3.3f + (s.position.x + s.position.z) * 0.01f, boxMin = centre + new Vector3(-r, -0.5f, -r), boxMax = centre + new Vector3(r, h, r) });
            }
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
