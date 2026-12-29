using System.Collections.Generic;
using Emberdelve.AI;
using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Interaction;
using Emberdelve.Level;
using Emberdelve.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// Leaves undrawn what the crypt's walls hide from the camera (22 Dec 2026: at the four measured places up to eight of the
    /// nine rooms were drawn behind the walls of the camera's own). Two rooms meet back to back in a metre of stone, so the only
    /// way to see from one into the next is a doorway. Starting from the room the camera stands in, the view is cut down to each
    /// doorway in turn; a renderer that no such view reaches is switched off for that camera. A doorway with a door or a
    /// hidden passage counts as open: the boards have gaps, and nothing then depends on what the door is doing.
    /// The picture stays the same: what could throw a shadow into a room in view (the moon's, or a lamp's through a doorway)
    /// keeps casting it. A camera outside the rooms, or none of the crypt's own, sees everything.
    /// </summary>
    public sealed class CryptRoomSight : MonoBehaviour
    {
        /// <summary>Off: everything is drawn (comparison renders).</summary>
        public static bool Enabled = true;

        private const float Half = MiniMapPlan.ModuleSize * .5f;
        /// <summary>The doorway a view passes through, with a little to spare round the 2 x 2.7 m arch, m.</summary>
        private const float DoorHalf = 1.05f, DoorFoot = -.1f, DoorHead = 2.8f;
        /// <summary>A thing that reaches less than this past the line between two rooms is still inside the wall, m.</summary>
        private const float InWall = .4f;
        /// <summary>This near to a doorway's line the camera stands in both rooms, m.</summary>
        private const float Threshold = .75f;
        private const float Slack = .05f;
        /// <summary>Lower than any pit of the map, m.</summary>
        private const float Deepest = -13f;
        private const int RefreshedPerFrame = 24, FramesPerScan = 20;

        private enum Drawn : byte { Whole, ShadowOnly, Nothing }

        private struct Doorway
        {
            public int A, B;            // rooms
            public Vector3 Centre, IntoA, Along;
        }

        private sealed class Piece
        {
            public Renderer Renderer;
            public Vector3 Min, Max;
            public int Rooms, Shades;   // rooms it stands in; rooms its shadow can reach
            public ShadowCastingMode Casts;
            public Drawn Drawn;
            public bool Moves, Particles;
            public float Reach;         // how far it can swing from where it was last read
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private sealed class Body
        {
            public Component Owner;
            public IPreviewBody Rig;
            public float Radius;
            public bool Hidden;
            public int Shown;           // the last frame in which some camera drew it
            public readonly List<Renderer> Off = new List<Renderer>();
        }
#endif

        // One view into a room: planes that all pass through the eye.
        private struct View { public int Room, First, Count; }
        // The light of the moon or of a shadow-casting lamp that falls through a doorway into the next room.
        private struct Spill { public int From, Room, First, Count; }

        private static readonly List<CryptRoomSight> Live = new List<CryptRoomSight>();
        private static readonly List<Renderer> Found = new List<Renderer>();
        private static readonly Plane[] Frustum = new Plane[6];

        private Transform[] _roots;
        private Vector3[] _centres;
        private float[] _ceilings;
        private int[] _lit;     // per room: the rooms its shadow-casting lamps reach
        private Doorway[] _doorways;
        private float _floor;
        private readonly List<Piece> _pieces = new List<Piece>();
        // Static pieces in the camera room, fully hidden rooms and shadow-only
        // rooms cannot change state until the room masks or their bounds change.
        private readonly List<Piece> _throughDoors = new List<Piece>();
        private readonly List<Piece> _moving = new List<Piece>();
        private readonly List<Light> _roomLights = new List<Light>();
        private readonly Dictionary<Renderer, Piece> _known = new Dictionary<Renderer, Piece>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private readonly List<Body> _bodies = new List<Body>();
        private readonly Dictionary<Component, Body> _bodied = new Dictionary<Component, Body>();
#endif
        private readonly List<View> _views = new List<View>();
        private readonly List<Plane> _planes = new List<Plane>();
        private readonly List<Spill> _spills = new List<Spill>();
        private readonly List<Plane> _spillPlanes = new List<Plane>();
        private readonly List<Vector3> _outline = new List<Vector3>(), _cut = new List<Vector3>();
        private int _levelMask, _scan, _cursor, _entered, _seen, _frame = -1;
        private Vector2 _moon;          // how far a shadow moves per metre it falls
        private Matrix4x4 _lastView;
        private bool _all = true, _stale = true;
        private CryptLightBudget _lamps;
        private Camera _clientCamera;
        private Light[] _clientLights;
        private float _nextChoice;
        private bool Client => _clientLights != null;

        // Only the static floor belongs to this view. The ECS presentation group still
        // controls actors, interactable props, doors and their lifetime.
        public static CryptRoomSight InstallClient(Transform root, Camera camera, GameObject[] cells, float[] heights,
            List<(int A, int B, Vector3 Centre, Vector3 IntoA)> passages, Transform fixtures)
        {
            var go = new GameObject("Room sight");
            go.SetActive(false);
            go.transform.SetParent(root,false);
            var sight = go.AddComponent<CryptRoomSight>();
            sight._clientCamera = camera;
            var lamps = new List<Light>();
            // Scope the budget to the floor, excluding carried lights and interactive ECS props.
            lamps.AddRange(root.GetComponentsInChildren<Light>(true));
            sight._levelMask = LayerMask.GetMask(Emberdelve.Components.LegacyLayers.Level);
            sight._roots = new Transform[cells.Length + 1];
            sight._roots[cells.Length] = fixtures;
            sight._centres = new Vector3[cells.Length];
            sight._ceilings = new float[cells.Length];
            sight._lit = new int[cells.Length];
            for (int c = 0; c < cells.Length; c++)
            {
                lamps.AddRange(cells[c].GetComponentsInChildren<Light>(true));
                sight._roots[c] = cells[c].transform;
                sight._centres[c] = cells[c].transform.position;
                sight._ceilings[c] = heights[c] - .2f;
            }
            sight._clientLights = lamps.ToArray();
            sight._doorways = new Doorway[passages.Count];
            for (int i = 0; i < passages.Count; i++)
            {
                var p = passages[i];
                sight._doorways[i] = new Doorway { A = p.A, B = p.B, Centre = p.Centre,
                    IntoA = p.IntoA, Along = Vector3.Cross(Vector3.up,p.IntoA) };
            }
            go.SetActive(true);
            return sight;
        }

#if DEVELOPMENT_BUILD || EMBER_RAID_SAMPLE
        // Validation during the standalone diagnostic warmup only.
        public static int CheckClientVisibility(Camera camera)
        {
            foreach (var sight in Live)
            {
                if (!sight.Client || sight._clientCamera != camera || sight._all || sight._frame < Time.frameCount-1) continue;
                int checkedPieces = 0;
                foreach (var piece in sight._pieces)
                {
                    if (!piece.Renderer) continue;
                    if (piece.Drawn != sight.Wanted(piece))
                        throw new System.InvalidOperationException("Stale room visibility for " + piece.Renderer.name);
                    ++checkedPieces;
                }
                return checkedPieces;
            }
            return 0;
        }
#endif

        // Camera cuts and gaps in rendering have no reliable visibility sample.
        public bool HidesClientBody(Vector3 feet)
        {
            if (_all || !Enabled || !isActiveAndEnabled || Time.frameCount - _frame > 1 || !_clientCamera ||
                _clientCamera.projectionMatrix * _clientCamera.worldToCameraMatrix != _lastView) return false;
            return HiddenByRooms(feet, 3f);
        }

        private bool HiddenByRooms(Vector3 at, float radius)
        {
            Vector3 min = at + new Vector3(-radius, -radius, -radius), max = at + new Vector3(radius, radius + 1f, radius);
            int rooms = Rooms(min, max);
            return rooms != 0 && (rooms & _seen) == 0 && (Shades(min, max, rooms) & _seen) == 0;
        }

        /// <summary>Watches over an assembled map. <paramref name="rooms"/>: the placed modules in cell order; <paramref name="doorways"/>: the doors and plugs.</summary>
        public static CryptRoomSight Install(Transform root, MiniMapPlan plan, IRoomGeometry[] rooms, Transform doorways)
        {
            if (!Application.isPlaying || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            var go = new GameObject("Room sight");
            go.SetActive(false);
            go.transform.SetParent(root, false);
            var sight = go.AddComponent<CryptRoomSight>();
            sight.Bind(plan, rooms, doorways);
            go.SetActive(true);
            return sight;
        }

        private void Bind(MiniMapPlan plan, IRoomGeometry[] rooms, Transform doorways)
        {
            _levelMask = LayerMask.GetMask(Emberdelve.Components.LegacyLayers.Level);
            _roots = new Transform[rooms.Length + 1];
            _centres = new Vector3[rooms.Length];
            _ceilings = new float[rooms.Length];
            _lit = new int[rooms.Length];
            for (int c = 0; c < rooms.Length; c++)
            {
                _roots[c] = ((Component)rooms[c]).transform;
                _centres[c] = plan.CellCentre(c);
                _ceilings[c] = rooms[c].WallHeight - .2f;
            }
            _roots[rooms.Length] = doorways;
            _doorways = Doorways(plan).ToArray();
            _lamps = FindFirstObjectByType<CryptLightBudget>();
        }

        /// <summary>Doorways of a plan that can be seen through: open archways, doors and the hidden passage.</summary>
        private static List<Doorway> Doorways(MiniMapPlan plan)
        {
            var found = new List<Doorway>();
            for (int i = 0; i < plan.sockets.Count; i++)
            {
                PlannedSocket s = plan.sockets[i];
                if (s.cellB < 0 || (i != plan.passage && s.fill != SocketFill.Door && s.fill != SocketFill.Open)) continue;
                found.Add(new Doorway { A = s.cellA, B = s.cellB, Centre = s.position, IntoA = s.intoA, Along = Vector3.Cross(Vector3.up, s.intoA) });
            }
            return found;
        }

        /// <summary>True while this renderer is undrawn only because a wall hides it; other code should treat it as drawn.</summary>
        public static bool Hides(Renderer renderer)
        {
            foreach (CryptRoomSight sight in Live)
                if (sight._known.TryGetValue(renderer, out Piece piece)) return piece.Drawn != Drawn.Whole;
            return false;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// True while no camera draws this body, its shadow included, because walls hide the room it is in. False in the first
        /// frame after a camera drew it, and for every body no map of the crypt watches over.
        /// </summary>
        public static bool HidesBody(Component owner)
        {
            foreach (CryptRoomSight sight in Live)
                if (sight._bodied.TryGetValue(owner, out Body body)) return body.Hidden && Time.frameCount - body.Shown > 1;
            return false;
        }

        /// <summary>Draws a body again before other code records and changes its renderers.</summary>
        public static void Release(Component owner)
        {
            foreach (CryptRoomSight sight in Live)
                foreach (Body body in sight._bodies)
                    if (body.Owner == owner) sight.Show(body);
        }
#endif

        private void OnEnable()
        {
            Live.Add(this);
            RenderPipelineManager.beginCameraRendering += Look;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Look;
            Live.Remove(this);
            Found.Clear();
            ShowAll();
        }

        private void Look(ScriptableRenderContext context, Camera camera)
        {
            if (Client && camera != _clientCamera) return;
            if (camera.cameraType == CameraType.Preview || (camera.cullingMask & _levelMask) == 0) return;
            if (!Enabled || camera.cameraType != CameraType.Game || camera.orthographic) { ShowAll(); return; }
            Vector3 eye = camera.cameraToWorldMatrix.GetColumn(3);
            int start = RoomsAround(eye);
            if (start == 0)
            {
                ShowAll();
                if (_lamps != null && camera.CompareTag("MainCamera")) _lamps.Leave(eye);
                return;
            }

            if (_frame != Time.frameCount) { _frame = Time.frameCount; Refresh(); }
            Matrix4x4 view = camera.projectionMatrix * camera.worldToCameraMatrix;
            bool moved = _all || _stale || view != _lastView;
            if (moved)
            {
                _lastView = view;
                int seen = _seen, entered = _entered;
                Follow(camera, eye, start);
                if (!Client)
                {
                    foreach (Piece piece in _pieces) Draw(piece, Wanted(piece));
                }
                else if (_all || _stale || seen != _seen || entered != _entered)
                {
                    _throughDoors.Clear();
                    foreach (Piece piece in _pieces)
                    {
                        Draw(piece, Wanted(piece));
                        if (!piece.Moves && !piece.Particles && (piece.Rooms & _seen) != 0 && (piece.Rooms & _entered) == 0)
                            _throughDoors.Add(piece);
                    }
                }
                else
                {
                    foreach (Piece piece in _throughDoors) Draw(piece, Wanted(piece));
                    foreach (Piece piece in _moving) Draw(piece, Wanted(piece));
                }
                _all = _stale = false;
            }
            else
                foreach (Piece piece in _moving) Draw(piece, Wanted(piece));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            foreach (Body body in _bodies) Draw(body);
#endif
            if (Client && (moved || Time.unscaledTime >= _nextChoice))
            {
                _nextChoice = Time.unscaledTime + .2f;
                foreach (var source in _clientLights)
                {
                    if (!source || (source.type != LightType.Point && source.type != LightType.Spot)) continue;
                    ChooseLight(source,true);
                }
            }
            if (_lamps != null && CryptLightBudget.ByRooms && camera.CompareTag("MainCamera") && (moved || _lamps.IsDue)) _lamps.Choose(this);
        }

        /// <summary>
        /// False when no light from there can touch what the camera last looked at. A lamp of the camera's own rooms always can.
        /// So can one that stands in a room seen through a doorway, or shines into that room or the camera's through the stone
        /// (most lamps throw no shadow).
        /// </summary>
        internal bool Reaches(Vector3 lamp, float reach)
        {
            if ((Rooms(lamp, lamp) & _entered) != 0) return true;
            for (int c = 0; c < _centres.Length; c++)
                if ((_entered & 1 << c) != 0 && Near(c, lamp, reach) && Within(_planes, 0, 4, lamp, reach)) return true;
            foreach (View view in _views)
                if (Near(view.Room, lamp, reach) && Within(_planes, view.First, view.Count, lamp, reach)) return true;
            return false;
        }

        internal void ChooseLight(Light lamp, bool lit)
        {
            // Allow for the wobble in the reach of a flame between samples.
            bool on = lit && Reaches(lamp.transform.position,lamp.range * 1.1f);
            if (lamp.enabled != on) lamp.enabled = on;
        }

        private bool Near(int room, Vector3 at, float reach)
        {
            float x = Mathf.Max(0f, Mathf.Abs(at.x - _centres[room].x) - Half), z = Mathf.Max(0f, Mathf.Abs(at.z - _centres[room].z) - Half);
            return x * x + z * z < reach * reach;
        }

        private static bool Within(List<Plane> planes, int first, int count, Vector3 centre, float radius)
        {
            for (int p = first; p < first + count; p++) if (planes[p].GetDistanceToPoint(centre) < -radius) return false;
            return true;
        }

        // ------------------------------------------------------------------ which rooms the camera sees, and how much of them

        private int RoomsAround(Vector3 point)
        {
            int rooms = 0;
            for (int c = 0; c < _centres.Length; c++)
            {
                float away = Mathf.Max(Mathf.Abs(point.x - _centres[c].x), Mathf.Abs(point.z - _centres[c].z)) - Half;
                if (away > Threshold) continue;
                if (point.y < _ceilings[c] && point.y > Deepest) rooms |= 1 << c;
                else if (away < 0f) return 0;       // over the roof of this room
            }
            return rooms;
        }

        private void Follow(Camera camera, Vector3 eye, int start)
        {
            _views.Clear();
            _planes.Clear();
            GeometryUtility.CalculateFrustumPlanes(camera, Frustum);
            for (int i = 0; i < 4; i++) _planes.Add(Frustum[i]);
            _entered = _seen = start;
            for (int c = 0; c < _centres.Length; c++) if ((start & 1 << c) != 0) Through(c, eye, 0, 4, start);
        }

        private void Through(int room, Vector3 eye, int first, int count, int passed)
        {
            foreach (Doorway doorway in _doorways)
            {
                int next = doorway.A == room ? doorway.B : doorway.B == room ? doorway.A : -1;
                if (next < 0 || (passed & 1 << next) != 0) continue;
                Vector3 onward = doorway.A == room ? -doorway.IntoA : doorway.IntoA;
                if (Vector3.Dot(doorway.Centre - eye, onward) <= .01f) continue;
                if (!Open(doorway, eye, _planes, first, count, out int from, out int planes)) continue;
                _views.Add(new View { Room = next, First = from, Count = planes });
                _seen |= 1 << next;
                Through(next, eye, from, planes, passed | 1 << next);
            }
        }

        /// <summary>Cuts a doorway to a view (planes through the eye) and adds the planes of what is left of it.</summary>
        private bool Open(Doorway doorway, Vector3 eye, List<Plane> planes, int first, int count, out int from, out int added)
        {
            from = planes.Count;
            added = 0;
            Vector3 side = doorway.Along * DoorHalf;
            _outline.Clear();
            _outline.Add(doorway.Centre - side + Vector3.up * DoorFoot);
            _outline.Add(doorway.Centre + side + Vector3.up * DoorFoot);
            _outline.Add(doorway.Centre + side + Vector3.up * DoorHead);
            _outline.Add(doorway.Centre - side + Vector3.up * DoorHead);
            for (int p = first; p < first + count; p++)
            {
                Plane plane = planes[p];
                _cut.Clear();
                for (int i = 0; i < _outline.Count; i++)
                {
                    Vector3 a = _outline[i], b = _outline[(i + 1) % _outline.Count];
                    float da = plane.GetDistanceToPoint(a), db = plane.GetDistanceToPoint(b);
                    if (da >= 0f) _cut.Add(a);
                    if (da >= 0f != db >= 0f) _cut.Add(Vector3.Lerp(a, b, da / (da - db)));
                }
                _outline.Clear();
                _outline.AddRange(_cut);
                if (_outline.Count < 3) return false;
            }
            Vector3 middle = Vector3.zero;
            foreach (Vector3 corner in _outline) middle += corner;
            middle /= _outline.Count;
            for (int i = 0; i < _outline.Count; i++)
            {
                Vector3 normal = Vector3.Cross(_outline[i] - eye, _outline[(i + 1) % _outline.Count] - eye);
                if (normal.sqrMagnitude < 1e-8f) continue;      // two corners in one place, as the eye sees them
                normal.Normalize();
                if (Vector3.Dot(normal, middle - eye) < 0f) normal = -normal;
                planes.Add(new Plane(normal, eye));
                added++;
            }
            return true;
        }

        private static bool Inside(List<Plane> planes, int first, int count, Vector3 min, Vector3 max)
        {
            for (int p = first; p < first + count; p++)
            {
                Plane plane = planes[p];
                Vector3 n = plane.normal;
                var far = new Vector3(n.x >= 0f ? max.x : min.x, n.y >= 0f ? max.y : min.y, n.z >= 0f ? max.z : min.z);
                if (Vector3.Dot(n, far) + plane.distance < -Slack) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------ the map's own renderers

        private Drawn Wanted(Piece piece)
        {
            int seen = piece.Rooms & _seen;
            if (seen != 0)
            {
                // smoke and mist fill out only while they are drawn, so where they will be is not known beforehand
                if ((seen & _entered) != 0 || piece.Particles) return Drawn.Whole;
                foreach (View view in _views)
                    if ((seen & 1 << view.Room) != 0 && Inside(_planes, view.First, view.Count, piece.Min, piece.Max)) return Drawn.Whole;
                return piece.Casts != ShadowCastingMode.Off ? Shadow(piece) : Drawn.Nothing;
            }
            return (piece.Shades & _seen) != 0 ? Shadow(piece) : Drawn.Nothing;
        }

        // ShadowsOnly throws the shadow of the front faces alone. A wall skin that must stop light from both sides stays drawn.
        private static Drawn Shadow(Piece piece) => piece.Casts == ShadowCastingMode.TwoSided ? Drawn.Whole : Drawn.ShadowOnly;

        private static void Draw(Piece piece, Drawn drawn)
        {
            if (piece.Drawn == drawn || piece.Renderer == null) return;
            if (drawn == Drawn.ShadowOnly) piece.Renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            else if (piece.Drawn == Drawn.ShadowOnly) piece.Renderer.shadowCastingMode = piece.Casts;
            if (drawn == Drawn.Nothing) piece.Renderer.forceRenderingOff = true;
            else if (piece.Drawn == Drawn.Nothing) piece.Renderer.forceRenderingOff = false;
            piece.Drawn = drawn;
        }

        private void ShowAll()
        {
            if (_all) return;
            _all = true;
            if (Client)
                foreach (var source in _clientLights) if (source) source.enabled = true;
            foreach (Piece piece in _pieces) Draw(piece, Drawn.Whole);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            foreach (Body body in _bodies) Show(body);
#endif
        }

        /// <summary>New renderers one root at a time, a few pieces' bounds, and everything known to move.</summary>
        private void Refresh()
        {
            if (_scan == 0)
            {
                for (int i = 0; i < _roots.Length; i++) Scan(_roots[i]);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (!Client) ScanChests();
#endif
                foreach (Piece piece in _pieces) if (piece.Rooms != -1 && !piece.Particles) _floor = Mathf.Min(_floor, piece.Min.y);
                _floor = Mathf.Max(_floor, Deepest);
                MarkLight();
                foreach (Piece piece in _pieces) Place(piece);
            }
            else if (_scan % FramesPerScan == 0)
            {
                int turn = _scan / FramesPerScan % _roots.Length;
                Scan(_roots[turn]);
                if (turn == 1)
                {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (!Client) ScanChests();
#endif
                    MarkLight();
                }
                for (int i = _pieces.Count - 1; i >= 0; i--)
                {
                    if (_pieces[i].Renderer != null) continue;
                    if (_pieces[i].Moves) _moving.Remove(_pieces[i]);
                    _stale = true;
                    _known.Remove(_pieces[i].Renderer);
                    _pieces.RemoveAt(i);
                }
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!Client && _scan % FramesPerScan == 0) FindBodies();
#endif
            _scan++;
            for (int i = 0; i < RefreshedPerFrame && i < _pieces.Count; i++)
            {
                _cursor = (_cursor + 1) % _pieces.Count;
                if (!_pieces[_cursor].Moves) Read(_pieces[_cursor]);
            }
            foreach (Piece piece in _moving) Read(piece);
        }

        private void Scan(Transform root)
        {
            if (root == null) return;
            root.GetComponentsInChildren(false, Found);
            foreach (Renderer renderer in Found) Add(renderer, null);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void ScanChests()
        {
            foreach (Component chest in PreviewScene.Chests())
            {
                if (RoomsAround(chest.transform.position) == 0) continue;
                chest.GetComponentsInChildren(false, Found);
                foreach (Renderer renderer in Found) Add(renderer, chest);
            }
            // the model stands beside the chest's own cubes, not under them
            foreach (ChestVisualDriver model in FindObjectsByType<ChestVisualDriver>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (model.Chest == null || RoomsAround(model.transform.position) == 0) continue;
                model.GetComponentsInChildren(false, Found);
                foreach (Renderer renderer in Found) Add(renderer, model.Chest);
            }
        }
#endif

        private void Add(Renderer renderer, Component chest)
        {
            if (_known.ContainsKey(renderer) || !renderer.enabled || renderer.forceRenderingOff) return;
            if (renderer.GetComponentInParent<ISceneCombatant>() != null) return;
            var door = chest == null ? renderer.GetComponentInParent<ISceneDoor>() : null;
            var piece = new Piece
            {
                Renderer = renderer, Casts = renderer.shadowCastingMode, Particles = renderer is ParticleSystemRenderer,
                Reach = door != null ? (door.IsSecret ? 3.2f : 2f) : chest != null ? .9f : 0f
            };
            Bounds bounds = renderer.bounds;
            piece.Min = bounds.min;
            piece.Max = bounds.max;
            if (piece.Particles) SpreadMist(piece);
            _known.Add(renderer, piece);
            _pieces.Add(piece);
            Place(piece);
            _stale = true;
        }

        /// <summary>A bank of mist can drift through a wall, and it has no puffs to measure until it is first drawn: allow for its full spread.</summary>
        private static void SpreadMist(Piece piece)
        {
            if (!piece.Renderer.TryGetComponent(out ParticleSystem system)) return;
            ParticleSystem.MainModule main = system.main;
            if (main.startSize.constantMax < 1f) return;
            Transform at = system.transform;
            Vector3 box = system.shape.scale * .5f, spread = Vector3.zero;
            foreach (Vector3 edge in new[] { at.right * box.x, at.up * box.y, at.forward * box.z })
                spread += new Vector3(Mathf.Abs(edge.x), Mathf.Abs(edge.y), Mathf.Abs(edge.z));
            ParticleSystem.VelocityOverLifetimeModule drift = system.velocityOverLifetime;
            float drifted = drift.enabled ? Mathf.Max(Mathf.Abs(drift.x.constantMax), Mathf.Abs(drift.z.constantMax)) * main.startLifetime.constantMax : 0f;
            spread += Vector3.one * (main.startSize.constantMax * .85f + drifted);
            piece.Min = Vector3.Min(piece.Min, at.position - spread);
            piece.Max = Vector3.Max(piece.Max, at.position + spread);
        }

        private void Read(Piece piece)
        {
            if (piece.Renderer == null) return;
            Bounds bounds = piece.Renderer.bounds;
            Vector3 min = bounds.min, max = bounds.max;
            if (piece.Particles)
            {
                min = Vector3.Min(min, piece.Min);
                max = Vector3.Max(max, piece.Max);
            }
            if ((min - piece.Min).sqrMagnitude < 1e-4f && (max - piece.Max).sqrMagnitude < 1e-4f) return;
            piece.Min = min;
            piece.Max = max;
            if (!piece.Moves)
            {
                _stale = true;
                if (!piece.Particles)
                {
                    piece.Moves = true;
                    _moving.Add(piece);
                    piece.Reach = Mathf.Max(piece.Reach, .5f);
                }
            }
            Place(piece);
        }

        private void Place(Piece piece)
        {
            Vector3 reach = Vector3.one * piece.Reach;
            Vector3 min = piece.Min - reach, max = piece.Max + reach;
            piece.Rooms = Rooms(min, max);
            if (piece.Rooms == 0) piece.Rooms = -1;     // wholly inside a wall, or not in the map: never hidden
            piece.Shades = piece.Casts != ShadowCastingMode.Off ? Shades(min, max, piece.Rooms) : 0;
        }

        private int Rooms(Vector3 min, Vector3 max)
        {
            int rooms = 0;
            for (int c = 0; c < _centres.Length; c++)
                if (max.x > _centres[c].x - Half + InWall && min.x < _centres[c].x + Half - InWall
                    && max.z > _centres[c].z - Half + InWall && min.z < _centres[c].z + Half - InWall) rooms |= 1 << c;
            return rooms;
        }

        // ------------------------------------------------------------------ shadows that reach a room in view from another one

        private void MarkLight()
        {
            Light moon = RenderSettings.sun;
            Vector3 fall = moon != null && moon.shadows != LightShadows.None ? moon.transform.forward : Vector3.zero;
            _moon = fall.y < -.05f ? new Vector2(fall.x, fall.z) / -fall.y : Vector2.zero;
            _spills.Clear();
            _spillPlanes.Clear();
            for (int c = 0; c < _centres.Length; c++)
            {
                if (_moon != Vector2.zero)
                    foreach (Doorway doorway in _doorways) Pour(doorway, c, doorway.Centre - fall * 500f);
                _lit[c] = 0;
                if (_roots[c] == null) continue;
                _roots[c].GetComponentsInChildren(false, _roomLights);
                foreach (Light lamp in _roomLights)
                {
                    if (lamp.shadows == LightShadows.None || lamp.type == LightType.Directional) continue;
                    Vector3 at = lamp.transform.position;
                    for (int near = 0; near < _centres.Length; near++)
                    {
                        float x = Mathf.Max(0f, Mathf.Abs(at.x - _centres[near].x) - Half), z = Mathf.Max(0f, Mathf.Abs(at.z - _centres[near].z) - Half);
                        if (x * x + z * z < lamp.range * lamp.range) _lit[c] |= 1 << near;
                    }
                    foreach (Doorway doorway in _doorways)
                        if ((doorway.Centre - at).sqrMagnitude < (lamp.range + 3f) * (lamp.range + 3f)) Pour(doorway, c, at);
                }
            }
        }

        private void Pour(Doorway doorway, int room, Vector3 source)
        {
            int next = doorway.A == room ? doorway.B : doorway.B == room ? doorway.A : -1;
            if (next < 0) return;
            Vector3 onward = doorway.A == room ? -doorway.IntoA : doorway.IntoA;
            if (Vector3.Dot(doorway.Centre - source, onward) <= .01f) return;
            if (Open(doorway, source, _spillPlanes, 0, 0, out int from, out int planes))
                _spills.Add(new Spill { From = room, Room = next, First = from, Count = planes });
        }

        /// <summary>
        /// Rooms into which something between these corners can throw a shadow. What stands lower than the walls of its own
        /// room can do so only through a doorway. The masonry also keeps out the moon, and the lamps on its other side.
        /// </summary>
        private int Shades(Vector3 min, Vector3 max, int rooms)
        {
            int shaded = 0;
            for (int c = 0; c < _centres.Length; c++)
                if ((rooms & 1 << c) != 0 && max.y > _ceilings[c])
                {
                    Vector3 cast = new Vector3(_moon.x, 0f, _moon.y) * Mathf.Max(0f, max.y - _floor);
                    shaded |= _lit[c] | Rooms(Vector3.Min(min, min + cast), Vector3.Max(max, max + cast));
                }
            foreach (Spill spill in _spills)
                if ((rooms & 1 << spill.From) != 0 && (shaded & 1 << spill.Room) == 0
                    && Inside(_spillPlanes, spill.First, spill.Count, min, max)) shaded |= 1 << spill.Room;
            return shaded;
        }

        // ------------------------------------------------------------------ rivals and monsters

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private void FindBodies()
        {
            for (int i = 0, count = PreviewScene.BodyCount(); i < count; i++)
            {
                var owner = PreviewScene.BodyAt(i);
                if (owner == null || !(owner is IPreviewEnemy || owner is IPreviewBody) || _bodied.ContainsKey(owner)) continue;
                var body = new Body { Owner = owner, Rig = owner as IPreviewBody };
                _bodied.Add(owner, body);
                _bodies.Add(body);
            }
            for (int i = _bodies.Count - 1; i >= 0; i--)
                if (_bodies[i].Owner == null) { _bodied.Remove(_bodies[i].Owner); _bodies.RemoveAt(i); }
        }

        private void Draw(Body body)
        {
            if (body.Owner == null) return;
            bool hide = false;
            if (body.Rig?.Actor() == null || (!body.Rig.IsLocallyControlled && !body.Rig.IsInFloorTransit))
            {
                hide = HiddenByRooms(body.Owner.transform.position, Mathf.Max(body.Radius, 2.5f));
            }
            if (!hide) body.Shown = Time.frameCount;
            if (hide == body.Hidden) return;
            if (hide) Hide(body); else Show(body);
        }

        private static void Hide(Body body)
        {
            body.Hidden = true;
            body.Owner.GetComponentsInChildren(false, Found);
            Vector3 at = body.Owner.transform.position;
            float radius = 0f;
            foreach (Renderer renderer in Found)
            {
                if (renderer.forceRenderingOff) continue;
                if (renderer.enabled && !(renderer is ParticleSystemRenderer))
                {
                    Bounds bounds = renderer.bounds;
                    radius = Mathf.Max(radius, Vector3.Distance(bounds.center, at) + bounds.extents.magnitude * .6f);
                }
                renderer.forceRenderingOff = true;
                body.Off.Add(renderer);
            }
            body.Radius = Mathf.Min(radius, 5f);
            // Blows are judged on the monster's bones. A model that stops posing itself while no camera draws it must not stop
            // because of this.
            if (body.Rig?.Actor() != null) return;
            foreach (Animator animator in body.Owner.GetComponentsInChildren<Animator>())
                if (animator.cullingMode == AnimatorCullingMode.CullUpdateTransforms) animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        private void Show(Body body)
        {
            if (!body.Hidden) return;
            body.Hidden = false;
            foreach (Renderer renderer in body.Off) if (renderer != null) renderer.forceRenderingOff = false;
            body.Off.Clear();
        }
#endif
    }
}
