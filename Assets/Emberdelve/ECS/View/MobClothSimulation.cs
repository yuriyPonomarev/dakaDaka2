using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Emberdelve.AI
{
    /// <summary>How much work a monster's cloth gets this frame. <see cref="ClothBudget"/> decides it.</summary>
    public enum ClothTier : byte
    {
        /// <summary>Cloth rides rigidly with its anchor bone in the modelled drape; costs nothing.</summary>
        Off,
        /// <summary>Cloth keeps its last simulated shape relative to the anchor (a corpse at rest).</summary>
        Frozen,
        /// <summary>Simulated every second frame with one sub-step.</summary>
        Reduced,
        /// <summary>Simulated every frame.</summary>
        Full,
    }

    /// <summary>
    /// Secondary motion of a monster's hanging cloth (tabard panels, a mantle hem): a small grid of points baked into the
    /// prefab under one rig bone (<see cref="Anchor"/>). The cloth meshes are skinned to those points, so a point left at its
    /// baked place shows the modelled drape; simulating moves them. The top row is pinned; the rest is integrated in world
    /// space, pulled back toward the drape row by row, and kept off the legs by capsules that follow the rig. Columns may
    /// close into a ring. Presentation only: no gameplay, physics or network state is read or written.
    /// <see cref="ClothBudget"/> drives every instance from one place and limits how many are simulated.
    /// The solver keeps its state in flat float arrays over the existing points only: the player runs on Mono, where
    /// this is several times cheaper than Vector3 arithmetic over the full grid.
    /// A monster may carry several (a skirt on the hips and a cape on the chest), one per baked grid.
    /// </summary>
    public sealed class MobClothSimulation : MonoBehaviour
    {
        public const int Revision = 2;

        [Serializable]
        public struct Capsule
        {
            public Transform boneA, boneB;
            public Vector3 localA, localB;
            public float radius;
        }

        // Tuning shared by every monster cloth. Lengths are metres at rig scale 1 and scale with the anchor.
        public const float MaxStep = 1f / 60f;
        public const int FullSubsteps = 3, ReducedSubsteps = 1;
        public const int FullIterations = 2, ReducedIterations = 2;
        public const float MaxFrame = 0.1f;
        public const float Gravity = 9.81f;
        public const float AirDrag = 3f;
        public const float DragCeiling = 6f;
        public const float MaxSpeed = 14f;
        public const float MaxStretch = 1.04f;
        public const float SwingSine = 0.97f;       // a point never swings further than about 76 degrees from its hanging line
        public const float MinDrop = 0.05f;         // ... and stays this fraction of its length below its pinned point
        public const float FloorClearance = 0.03f;
        public const float ContactFriction = 0.35f;
        public const float TeleportDistance = 2.5f;
        public const float BlendSeconds = 0.25f;    // easing between the modelled drape and the simulated cloth
        public const float FreezeAfterDeath = 4f;   // a corpse's cloth stops being simulated this long after death

        [SerializeField] private Transform anchor;
        [SerializeField] private Transform[] points;       // row-major, columns x rows; null where the cloth has no point
        [SerializeField] private Vector3[] rest;           // anchor-local, matching points
        [SerializeField] private int columns, rows;
        [SerializeField] private bool ring;
        [SerializeField] private float clearance = 0.015f;
        // The modelled drape already hangs under gravity, so the cloth feels only part of it; the rest would sag it off the drape.
        [SerializeField] private float gravityScale = 1f;
        [SerializeField] private float[] followRate;       // per row: pull toward the modelled drape, 1/s
        [SerializeField] private Capsule[] capsules;
        [SerializeField] private Renderer[] renderers;

        // Built on first use. Everything below is indexed by slot: the existing points, top row first.
        private bool _prepared, _live, _atRest = true;
        private int _n, _pinned;
        private int[] _grid, _above, _pinOf, _row, _left, _right, _up, _down;
        private Transform[] _point;
        private Vector3[] _restLocal;
        private float[] _hang, _rowFraction;
        private Quaternion[] _restFrameInverse;
        private Vector3[] _restAcross;   // anchor-local direction across the cloth, for a point with no neighbour on either side
        private float[] _px, _py, _pz, _vx, _vy, _vz, _sx, _sy, _sz, _tx, _ty, _tz, _bx, _by, _bz, _follow;
        private Vector3[] _shownLocal; private Quaternion[] _shownRotation;
        private int[] _linkA, _linkB; private float[] _linkLength, _linkStretch, _linkCompress;
        private float[] _stepStretch, _stepCompress; private float _strengthStep = -1f;
        private float[] _strengthKinds, _strengthKindsNow; private int[] _stretchKind, _compressKind;
        private Vector3[] _capA, _capB, _capABefore, _capBBefore;
        private float[] _cax, _cay, _caz, _cdx, _cdy, _cdz, _cInverse, _cRadius;
        private Transform _actor;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private Components.IClothOwner _agent;
#endif
        private Vector3 _lastAnchor;
        private float _pending, _weight, _deadFor, _owed;
        private ClothTier _tier = ClothTier.Off;

        public Transform Anchor => anchor;
        public int Columns => columns;
        public int Rows => rows;
        public bool Ring => ring;
        public int PointCount { get { Prepare(); return _n; } }
        public int LinkCount { get { Prepare(); return _linkA.Length; } }
        public int CapsuleCount { get { Prepare(); return capsules.Length; } }
        public ClothTier Tier => _tier;
        public bool AtRest => _atRest;
        public IReadOnlyList<Renderer> Renderers => renderers;
        public Vector3 Point(int slot) { Prepare(); return _point[slot].position; }
        public int GridIndex(int slot) { Prepare(); return _grid[slot]; }
        /// <summary>Where the point would be in the modelled drape for the rig's current pose.</summary>
        public Vector3 RestPoint(int slot) { Prepare(); return Target(slot, anchor.localToWorldMatrix); }
        public void CapsuleNow(int index, out Vector3 a, out Vector3 b, out float radius)
        {
            Prepare();
            var capsule = capsules[index];
            a = capsule.boneA.TransformPoint(capsule.localA); b = capsule.boneB.TransformPoint(capsule.localB);
            radius = capsule.radius * Scale();
        }

        /// <summary>Called by the editor bake. Points must be children of <paramref name="anchorBone"/> placed at <paramref name="restLocal"/>.</summary>
        public void Configure(Transform anchorBone, Transform[] gridPoints, Vector3[] restLocal,
            int gridColumns, int gridRows, bool closesIntoRing, float[] rowFollowRate, Capsule[] bodyCapsules,
            Renderer[] clothRenderers, float pointClearance, float clothGravityScale = 1f)
        {
            int count = gridColumns * gridRows;
            if (gridPoints == null || restLocal == null || gridPoints.Length != count || restLocal.Length != count)
                throw new ArgumentException("The cloth grid does not match its size.");
            for (int index = gridColumns; index < count; index++)
                if (gridPoints[index] != null && gridPoints[index - gridColumns] == null)
                    throw new ArgumentException("Every cloth point below the top row needs the point above it.");
            anchor = anchorBone; points = gridPoints; rest = restLocal;
            columns = gridColumns; rows = gridRows; ring = closesIntoRing;
            followRate = rowFollowRate; capsules = bodyCapsules; renderers = clothRenderers; clearance = pointClearance;
            gravityScale = Mathf.Clamp01(clothGravityScale);
            _prepared = false;
        }

        private void OnEnable()
        {
            _live = false;
            if (Application.isPlaying) ClothBudget.Register(this);
        }

        private void OnDisable() => ClothBudget.Unregister(this);

        private float Scale()
        {
            Vector3 scale = anchor.lossyScale;
            return Mathf.Max(1e-4f, (Mathf.Abs(scale.x) + Mathf.Abs(scale.y) + Mathf.Abs(scale.z)) / 3f);
        }

        /// <summary>True when one of the cloth renderers was drawn by a camera in the last frame.</summary>
        public bool IsSeen()
        {
            if (renderers == null) return false;
            foreach (var shown in renderers) if (shown != null && shown.enabled && shown.isVisible) return true;
            return false;
        }

        /// <summary>A corpse's cloth settles and then keeps its shape instead of being simulated.</summary>
        public bool CorpseAtRest(float deltaTime)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_actor == null) FindActor();
            if (!(_agent is Component owner) || !owner || !_agent.IsDead) { _deadFor = 0f; return false; }
            _deadFor += deltaTime;
            return _deadFor >= FreezeAfterDeath;
#else
            return false;
#endif
        }

        private void FindActor()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _agent = GetComponentInParent<Components.IClothOwner>();
            _actor = _agent is Component owner && owner ? owner.transform : transform;
#else
            _actor = transform;
#endif
        }

        /// <summary>
        /// One frame of the cloth at the given tier. <paramref name="phase"/> spreads reduced cloths over the two frames of their
        /// cycle. Returns true when the points were simulated this frame.
        /// </summary>
        public bool Advance(ClothTier tier, float deltaTime, int phase)
        {
            if (anchor == null || points == null) return false;
            Prepare();
            ClothTier was = _tier;
            _tier = tier;
            if (tier == ClothTier.Frozen) { _live = false; return false; }
            if (tier == ClothTier.Off)
            {
                if (was == ClothTier.Full || was == ClothTier.Reduced)
                    for (int slot = 0; slot < _n; slot++) { _shownLocal[slot] = _point[slot].localPosition; _shownRotation[slot] = _point[slot].localRotation; }
                _live = false;
                if (_weight > 0f)
                {
                    _weight = Mathf.Max(0f, _weight - deltaTime / BlendSeconds);
                    WriteBlend();
                }
                return false;
            }
            if (tier == ClothTier.Reduced)
            {
                _pending += deltaTime;
                if (((Time.frameCount + phase) & 1) != 0 && _live) return false;
                deltaTime = _pending;
            }
            _pending = 0f;
            _weight = Mathf.Min(1f, _weight + deltaTime / BlendSeconds);
            Run(deltaTime, tier == ClothTier.Reduced);
            return true;
        }

        /// <summary>Puts every point back in the modelled drape immediately (hidden cloth, tests).</summary>
        public void ResetToRest()
        {
            if (anchor == null || points == null) return;
            Prepare();
            for (int slot = 0; slot < _n; slot++) _point[slot].SetLocalPositionAndRotation(_restLocal[slot], Quaternion.identity);
            _weight = 0f; _live = false; _atRest = true; _tier = ClothTier.Off;
        }

        /// <summary>Advances the cloth by <paramref name="deltaTime"/> at full detail and shows the result without easing (tests, reviews).</summary>
        public void Simulate(float deltaTime, bool reduced = false)
        {
            if (anchor == null || points == null) return;
            Prepare();
            _weight = 1f;
            Run(deltaTime, reduced);
        }

        private void Run(float deltaTime, bool reduced)
        {
            if (_actor == null) FindActor();
            float scale = Scale();
            Vector3 anchorNow = anchor.position;
            bool jumped = (anchorNow - _lastAnchor).sqrMagnitude > TeleportDistance * TeleportDistance * scale * scale;
            bool settle = !_live || jumped || float.IsNaN(_px[_n - 1]);
            if (!settle && deltaTime > 1e-6f)
            {
                // Above 60 Hz the cloth steps at most every 1/60 s (a reduced cloth too), over the time owed since its last step;
                // between steps the points ride with the anchor bone (they are its children). Steps of 1/60 s or longer behave alike; shorter ones
                // still caught a cuff round the widow's shin at 90-200 Hz (mirror probe, 1 Dec 2026), never at 30 or 60 Hz.
                _owed += Mathf.Min(deltaTime, MaxFrame);
                if (_owed < MaxStep * 0.999f) return;
            }
            Matrix4x4 place = anchor.localToWorldMatrix;
            for (int slot = 0; slot < _n; slot++)
            {
                Vector3 target = Target(slot, place);
                _tx[slot] = target.x; _ty[slot] = target.y; _tz[slot] = target.z;
            }
            for (int index = 0; index < capsules.Length; index++)
            {
                _capA[index] = capsules[index].boneA.TransformPoint(capsules[index].localA);
                _capB[index] = capsules[index].boneB.TransformPoint(capsules[index].localB);
            }
            if (settle) { Settle(); _owed = 0f; }
            else if (deltaTime > 1e-6f)
            {
                float frame = Mathf.Min(_owed, MaxFrame);
                _owed = 0f;
                int steps = Mathf.Clamp(Mathf.FloorToInt(frame / MaxStep + 1e-3f), 1, reduced ? ReducedSubsteps : FullSubsteps);
                int iterations = reduced ? ReducedIterations : FullIterations;
                float step = frame / steps;
                // The pull moves the point and so feeds its velocity: it acts as a spring of stiffness rate / step. Scaled by
                // step / MaxStep it is the same spring for every step length (as tuned at the 1/60 s step a 30 or 60 Hz frame
                // uses); unscaled, a 144 Hz frame made the cloth twice as stiff as at 30 Hz (mirror probe, 1 Dec 2026).
                float stepShare = step / MaxStep;
                for (int row = 0; row < rows; row++)
                {
                    float rate = followRate != null && row < followRate.Length ? followRate[row] : 0f;
                    _follow[row] = rate > 0f ? 1f - Mathf.Exp(-rate * step * stepShare) : 0f;
                }
                float floor = _actor != null ? _actor.position.y + FloorClearance * scale : float.NegativeInfinity;
                Vector3 carried = (anchorNow - _lastAnchor) / frame;
                for (int index = 1; index <= steps; index++) Step(step, index / (float)steps, scale, floor, carried, iterations);
            }
            for (int slot = 0; slot < _pinned; slot++) { _bx[slot] = _tx[slot]; _by[slot] = _ty[slot]; _bz[slot] = _tz[slot]; }
            Array.Copy(_capA, _capABefore, _capA.Length);
            Array.Copy(_capB, _capBBefore, _capB.Length);
            _lastAnchor = anchorNow;
            WriteBones();
            _atRest = false;
        }

        private Vector3 Target(int slot, Matrix4x4 place) => place.MultiplyPoint3x4(_restLocal[slot]);

        private void Prepare()
        {
            if (_prepared) return;
            _prepared = true;
            int count = columns * rows;
            var slotOf = new int[count];
            var active = new List<int>();
            for (int index = 0; index < count; index++) { slotOf[index] = -1; if (points[index] != null) { slotOf[index] = active.Count; active.Add(index); } }
            _n = active.Count;
            _grid = active.ToArray();
            _pinned = 0;
            while (_pinned < _n && _grid[_pinned] < columns) _pinned++;
            _point = new Transform[_n]; _restLocal = new Vector3[_n];
            _hang = new float[_n]; _rowFraction = new float[_n]; _restFrameInverse = new Quaternion[_n]; _restAcross = new Vector3[_n];
            _above = new int[_n]; _pinOf = new int[_n]; _row = new int[_n]; _left = new int[_n]; _right = new int[_n]; _up = new int[_n]; _down = new int[_n];
            _px = new float[_n]; _py = new float[_n]; _pz = new float[_n]; _vx = new float[_n]; _vy = new float[_n]; _vz = new float[_n];
            _sx = new float[_n]; _sy = new float[_n]; _sz = new float[_n]; _tx = new float[_n]; _ty = new float[_n]; _tz = new float[_n];
            _bx = new float[_n]; _by = new float[_n]; _bz = new float[_n]; _follow = new float[Mathf.Max(1, rows)];
            _shownLocal = new Vector3[_n]; _shownRotation = new Quaternion[_n];
            int Slot(int row, int column) { int index = At(row, column); return index < 0 ? -1 : slotOf[index]; }
            for (int slot = 0; slot < _n; slot++)
            {
                int index = _grid[slot], row = index / columns, column = index - row * columns;
                _point[slot] = points[index];
                _restLocal[slot] = rest[index];
                _row[slot] = row;
                _above[slot] = row == 0 ? -1 : slotOf[index - columns];
                _pinOf[slot] = slotOf[column];
                _hang[slot] = row == 0 ? 0f : _hang[_above[slot]] + (rest[index] - rest[index - columns]).magnitude;
                _rowFraction[slot] = rows > 1 ? row / (float)(rows - 1) : 0f;
                int right = Slot(row, column + 1), left = Slot(row, column - 1), down = Slot(row + 1, column), up = Slot(row - 1, column);
                _right[slot] = right < 0 ? slot : right; _left[slot] = left < 0 ? slot : left;
                _down[slot] = down < 0 ? slot : down; _up[slot] = up < 0 ? slot : up;
            }
            for (int slot = 0; slot < _n; slot++)
            {
                // A lone hanging strip has nobody beside it: its across direction is the ring's tangent at its place.
                Vector3 across = _restLocal[_right[slot]] - _restLocal[_left[slot]];
                if (across.sqrMagnitude < 1e-10f) across = Vector3.Cross(Vector3.up, new Vector3(_restLocal[slot].x, 0f, _restLocal[slot].z));
                _restAcross[slot] = across.sqrMagnitude > 1e-12f ? across.normalized : Vector3.right;
            }
            for (int slot = 0; slot < _n; slot++)
                _restFrameInverse[slot] = Frame(_restLocal, slot, Quaternion.identity, out Quaternion frame) ? Quaternion.Inverse(frame) : Quaternion.identity;

            var a = new List<int>(); var b = new List<int>(); var length = new List<float>(); var stretch = new List<float>(); var compress = new List<float>();
            void Link(int from, int to, float pull, float push)
            {
                if (from < 0 || to < 0) return;
                a.Add(from); b.Add(to); length.Add((_restLocal[to] - _restLocal[from]).magnitude); stretch.Add(pull); compress.Add(push);
            }
            // Same structure as the worn cloak: hanging lines first (top to bottom), then across, one diagonal per cell, then bending.
            for (int row = 1; row < rows; row++) for (int column = 0; column < columns; column++) Link(Slot(row - 1, column), Slot(row, column), 1f, 0.3f);
            for (int row = 1; row < rows; row++) for (int column = 0; column < columns; column++) Link(Slot(row, column), Slot(row, column + 1), 1f, 0.12f);
            for (int row = 1; row < rows; row++) for (int column = 0; column < columns; column++)
            {
                if (((row + column) & 1) == 0) Link(Slot(row - 1, column), Slot(row, column + 1), 0.6f, 0.1f);
                else Link(Slot(row - 1, column + 1), Slot(row, column), 0.6f, 0.1f);
            }
            for (int row = 2; row < rows; row++) for (int column = 0; column < columns; column++) Link(Slot(row - 2, column), Slot(row, column), 0f, 0.22f);
            for (int row = 1; row < rows; row++) for (int column = 0; column < columns; column++) Link(Slot(row, column), Slot(row, column + 2), 0f, 0.18f);
            _linkA = a.ToArray(); _linkB = b.ToArray(); _linkLength = length.ToArray(); _linkStretch = stretch.ToArray(); _linkCompress = compress.ToArray();
            _stepStretch = new float[_linkA.Length]; _stepCompress = new float[_linkA.Length]; _strengthStep = -1f;
            // A handful of distinct strengths: rescaling them per step costs a few powers, not two per link.
            var kinds = stretch.Concat(compress).Distinct().ToList();
            _strengthKinds = kinds.ToArray(); _strengthKindsNow = new float[kinds.Count];
            _stretchKind = stretch.Select(s => kinds.IndexOf(s)).ToArray(); _compressKind = compress.Select(s => kinds.IndexOf(s)).ToArray();

            var kept = new List<Capsule>();
            if (capsules != null) foreach (var capsule in capsules) if (capsule.boneA != null && capsule.boneB != null) kept.Add(capsule);
            capsules = kept.ToArray();
            int capsuleCount = capsules.Length;
            _capA = new Vector3[capsuleCount]; _capB = new Vector3[capsuleCount]; _capABefore = new Vector3[capsuleCount]; _capBBefore = new Vector3[capsuleCount];
            _cax = new float[capsuleCount]; _cay = new float[capsuleCount]; _caz = new float[capsuleCount];
            _cdx = new float[capsuleCount]; _cdy = new float[capsuleCount]; _cdz = new float[capsuleCount];
            _cInverse = new float[capsuleCount]; _cRadius = new float[capsuleCount];
            _live = false;
        }

        /// <summary>Grid index of a column/row, wrapping around a ring; -1 off the sheet.</summary>
        private int At(int row, int column)
        {
            if (row < 0 || row >= rows) return -1;
            if (column >= columns || column < 0)
            {
                if (!ring) return -1;
                column = ((column % columns) + columns) % columns;
            }
            return row * columns + column;
        }

        /// <summary>Places the cloth in its modelled drape without motion (spawn, teleport, becoming visible).</summary>
        private void Settle()
        {
            for (int slot = 0; slot < _n; slot++)
            {
                _px[slot] = _bx[slot] = _tx[slot]; _py[slot] = _by[slot] = _ty[slot]; _pz[slot] = _bz[slot] = _tz[slot];
                _vx[slot] = _vy[slot] = _vz[slot] = 0f;
            }
            Array.Copy(_capA, _capABefore, _capA.Length);
            Array.Copy(_capB, _capBBefore, _capB.Length);
            _live = true;
        }

        private void Step(float step, float progress, float scale, float floor, Vector3 carried, int iterations)
        {
            int n = _n, pinnedCount = _pinned;
            float[] px = _px, py = _py, pz = _pz, vx = _vx, vy = _vy, vz = _vz, sx = _sx, sy = _sy, sz = _sz, tx = _tx, ty = _ty, tz = _tz;
            float fall = Gravity * gravityScale * scale * step;
            float maxSpeed = MaxSpeed * scale;
            float dragRate = AirDrag * step, dragBend = AirDrag / (DragCeiling * scale);
            for (int slot = 0; slot < pinnedCount; slot++)
            {
                sx[slot] = px[slot]; sy[slot] = py[slot]; sz[slot] = pz[slot];
                // The pinned edge moves evenly through the frame, so sub-steps do not see it jump.
                px[slot] = _bx[slot] + (tx[slot] - _bx[slot]) * progress;
                py[slot] = _by[slot] + (ty[slot] - _by[slot]) * progress;
                pz[slot] = _bz[slot] + (tz[slot] - _bz[slot]) * progress;
            }
            for (int slot = pinnedCount; slot < n; slot++)
            {
                float x = px[slot], y = py[slot], z = pz[slot];
                sx[slot] = x; sy[slot] = y; sz[slot] = z;
                float ux = vx[slot], uy = vy[slot] - fall, uz = vz[slot];
                float speed = (float)Math.Sqrt(ux * ux + uy * uy + uz * uz);
                float keepSpeed = 1f - dragRate * (0.55f + 0.75f * _rowFraction[slot]) / (1f + dragBend * speed);
                if (speed * keepSpeed > maxSpeed) keepSpeed = maxSpeed / speed;
                ux *= keepSpeed; uy *= keepSpeed; uz *= keepSpeed;
                vx[slot] = ux; vy[slot] = uy; vz[slot] = uz;
                px[slot] = x + ux * step; py[slot] = y + uy * step; pz[slot] = z + uz * step;
            }

            int[] linkA = _linkA, linkB = _linkB;
            // A link's strength is its share of the error removed per pass at the 1/60 s step; more steps a second would make
            // soft links stiffer, so the share is rescaled to the step.
            if (Math.Abs(step - _strengthStep) > 0.01f * step)
            {
                _strengthStep = step;
                float share = step / MaxStep;
                for (int kind = 0; kind < _strengthKinds.Length; kind++)
                {
                    float strength = _strengthKinds[kind];
                    _strengthKindsNow[kind] = strength >= 1f ? 1f : strength <= 0f ? 0f : 1f - Mathf.Pow(1f - strength, share);
                }
                for (int link = 0; link < _stepStretch.Length; link++)
                {
                    _stepStretch[link] = _strengthKindsNow[_stretchKind[link]];
                    _stepCompress[link] = _strengthKindsNow[_compressKind[link]];
                }
            }
            float[] linkLength = _linkLength, linkStretch = _stepStretch, linkCompress = _stepCompress;
            int links = linkA.Length;
            for (int pass = 0; pass < iterations; pass++)
                for (int link = 0; link < links; link++)
                {
                    int a = linkA[link], b = linkB[link];
                    float dx = px[b] - px[a], dy = py[b] - py[a], dz = pz[b] - pz[a];
                    float square = dx * dx + dy * dy + dz * dz;
                    float wanted = linkLength[link] * scale;
                    float strength = square > wanted * wanted ? linkStretch[link] : linkCompress[link];
                    if (strength <= 0f || square < 1e-12f) continue;
                    float factor = (1f - wanted / (float)Math.Sqrt(square)) * strength;
                    // Only the first point of a link can be pinned (links run downward or along a row below the pinned one).
                    if (a < pinnedCount) { px[b] -= dx * factor; py[b] -= dy * factor; pz[b] -= dz * factor; }
                    else
                    {
                        factor *= 0.5f; dx *= factor; dy *= factor; dz *= factor;
                        px[a] += dx; py[a] += dy; pz[a] += dz;
                        px[b] -= dx; py[b] -= dy; pz[b] -= dz;
                    }
                }

            int capsuleCount = _capA.Length;
            for (int capsule = 0; capsule < capsuleCount; capsule++)
            {
                Vector3 a = Vector3.LerpUnclamped(_capABefore[capsule], _capA[capsule], progress);
                Vector3 b = Vector3.LerpUnclamped(_capBBefore[capsule], _capB[capsule], progress);
                float dx = b.x - a.x, dy = b.y - a.y, dz = b.z - a.z;
                float along = dx * dx + dy * dy + dz * dz;
                _cax[capsule] = a.x; _cay[capsule] = a.y; _caz[capsule] = a.z; _cdx[capsule] = dx; _cdy[capsule] = dy; _cdz[capsule] = dz;
                _cInverse[capsule] = along > 1e-8f ? 1f / along : 0f;
                _cRadius[capsule] = capsules[capsule].radius * scale + clearance * scale;
            }

            // Per 1/60 s step, like the pull: unscaled, more steps a second would hold the cloth on the body harder.
            float keep = Mathf.Pow(1f - ContactFriction, step / MaxStep);
            float inverseStep = 1f / step;
            float[] follow = _follow;
            for (int slot = pinnedCount; slot < n; slot++)
            {
                // Each row is pulled toward the modelled drape; the pull fades down the cloth so the hem moves most.
                float pull = follow[_row[slot]];
                float x = px[slot], y = py[slot], z = pz[slot];
                if (pull > 0f) { x += (tx[slot] - x) * pull; y += (ty[slot] - y) * pull; z += (tz[slot] - z) * pull; }

                // Cloth does not stretch: the point stays within its link length of the one above (already final this step).
                int above = _above[slot];
                float ax = px[above], ay = py[above], az = pz[above];
                float limit = (_hang[slot] - _hang[above]) * scale * MaxStretch;
                float hx = x - ax, hy = y - ay, hz = z - az;
                float hang = hx * hx + hy * hy + hz * hz;
                if (hang > limit * limit)
                {
                    float shrink = limit / (float)Math.Sqrt(hang);
                    x = ax + hx * shrink; y = ay + hy * shrink; z = az + hz * shrink;
                }
                bool touched = false;
                for (int capsule = 0; capsule < capsuleCount; capsule++)
                {
                    float rx = x - _cax[capsule], ry = y - _cay[capsule], rz = z - _caz[capsule];
                    float dx = _cdx[capsule], dy = _cdy[capsule], dz = _cdz[capsule];
                    float t = (rx * dx + ry * dy + rz * dz) * _cInverse[capsule];
                    if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                    rx -= dx * t; ry -= dy * t; rz -= dz * t;
                    float radius = _cRadius[capsule];
                    float distance = rx * rx + ry * ry + rz * rz;
                    if (distance >= radius * radius) continue;
                    touched = true;
                    if (distance > 1e-10f)
                    {
                        float outward = radius / (float)Math.Sqrt(distance) - 1f;
                        x += rx * outward; y += ry * outward; z += rz * outward;
                    }
                    else
                    {
                        // On the axis there is no outward direction: go back toward the modelled drape.
                        float ox = tx[slot] - x, oz = tz[slot] - z, size = (float)Math.Sqrt(ox * ox + oz * oz);
                        if (size > 1e-4f) { x += ox / size * radius; z += oz / size * radius; } else z += radius;
                    }
                }

                float ux = (x - sx[slot]) * inverseStep, uy = (y - sy[slot]) * inverseStep, uz = (z - sz[slot]) * inverseStep;
                // Friction against the body slows the cloth relative to the wearer, not relative to the ground.
                if (touched)
                {
                    ux = carried.x + (ux - carried.x) * keep; uy = carried.y + (uy - carried.y) * keep; uz = carried.z + (uz - carried.z) * keep;
                }

                // Hard limits move the point without adding the correction to its velocity.
                int pin = _pinOf[slot];
                float ox2 = x - px[pin], oy2 = y - py[pin], oz2 = z - pz[pin];
                float hangLength = _hang[slot] * scale;
                float side = ox2 * ox2 + oz2 * oz2;
                float maxSide = SwingSine * hangLength;
                if (side > maxSide * maxSide) { float shrink = maxSide / (float)Math.Sqrt(side); ox2 *= shrink; oz2 *= shrink; ux *= shrink; uz *= shrink; }
                float maxHeight = -MinDrop * hangLength;
                if (oy2 > maxHeight) { oy2 = maxHeight; if (uy > 0f) uy = 0f; }
                x = px[pin] + ox2; y = py[pin] + oy2; z = pz[pin] + oz2;
                if (y < floor) { y = floor; if (uy < 0f) uy = 0f; }
                px[slot] = x; py[slot] = y; pz[slot] = z;
                vx[slot] = ux; vy[slot] = uy; vz[slot] = uz;
            }
        }

        private void WriteBones()
        {
            Quaternion anchorRotation = anchor.rotation;
            bool easing = _weight < 1f;
            Transform parent = easing ? _point[0].parent : null;
            for (int slot = 0; slot < _n; slot++)
            {
                Vector3 position = new Vector3(_px[slot], _py[slot], _pz[slot]);
                Quaternion rotation = FrameNow(slot, anchorRotation, out Quaternion frame) ? frame * _restFrameInverse[slot] : anchorRotation;
                if (!easing) { _point[slot].SetPositionAndRotation(position, rotation); continue; }
                // Fading in from the modelled drape: mix in the anchor's frame.
                float weight = _weight * _weight * (3f - 2f * _weight);
                Vector3 local = parent.InverseTransformPoint(position);
                Quaternion localRotation = Quaternion.Inverse(parent.rotation) * rotation;
                _point[slot].SetLocalPositionAndRotation(Vector3.LerpUnclamped(_restLocal[slot], local, weight),
                    Quaternion.SlerpUnclamped(Quaternion.identity, localRotation, weight));
            }
        }

        private void WriteBlend()
        {
            // Fading out to the modelled drape from the last shown shape (kept in the anchor's frame).
            float weight = _weight * _weight * (3f - 2f * _weight);
            for (int slot = 0; slot < _n; slot++)
                _point[slot].SetLocalPositionAndRotation(Vector3.LerpUnclamped(_restLocal[slot], _shownLocal[slot], weight),
                    Quaternion.SlerpUnclamped(Quaternion.identity, _shownRotation[slot], weight));
            if (_weight <= 0f) _atRest = true;
        }

        /// <summary>Orientation of the cloth at a slot from the current positions; false where it is degenerate.</summary>
        private bool FrameNow(int slot, Quaternion anchorRotation, out Quaternion frame)
        {
            int r = _right[slot], l = _left[slot], d = _down[slot], u = _up[slot];
            var across = new Vector3(_px[r] - _px[l], _py[r] - _py[l], _pz[r] - _pz[l]);
            var down = new Vector3(_px[d] - _px[u], _py[d] - _py[u], _pz[d] - _pz[u]);
            return MakeFrame(across, down, anchorRotation * _restAcross[slot], out frame);
        }

        private bool Frame(Vector3[] at, int slot, Quaternion anchorRotation, out Quaternion frame) =>
            MakeFrame(at[_right[slot]] - at[_left[slot]], at[_down[slot]] - at[_up[slot]], anchorRotation * _restAcross[slot], out frame);

        /// <summary>
        /// Rotation whose forward is the cloth's normal and whose up runs up the cloth. Both are normalised here: Unity's
        /// LookRotation logs a message (with a stack trace) for a short forward vector, which costs far more than the cloth.
        /// </summary>
        private static bool MakeFrame(Vector3 across, Vector3 down, Vector3 fallbackAcross, out Quaternion frame)
        {
            if (across.sqrMagnitude < 1e-10f) across = fallbackAcross;
            float downLength = down.magnitude;
            Vector3 normal = Vector3.Cross(down, across);
            float normalLength = normal.magnitude;
            if (downLength < 1e-5f || normalLength < 1e-9f) { frame = Quaternion.identity; return false; }
            frame = Quaternion.LookRotation(normal / normalLength, down / -downLength);
            return true;
        }
    }
}
