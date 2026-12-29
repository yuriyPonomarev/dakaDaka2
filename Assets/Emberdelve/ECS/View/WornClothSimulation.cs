using System.Collections.Generic;
using Emberdelve.Items;
using UnityEngine;

namespace Emberdelve.Player
{
    public interface IClothPoseSource
    {
        bool HoldsPose { get; }
    }

    /// <summary>
    /// Secondary motion of a worn sheet (cloak): a small grid of points hung from one rig bone, integrated in world space so the
    /// cloth trails behind a moving wearer and swings on turns and stops, kept off the body by capsules that follow the rig.
    /// The points drive the bones of one skinned mesh. Presentation only: no gameplay, physics or network state is read or written.
    /// </summary>
    [DefaultExecutionOrder(300)] // after PlayerAvatar (0) and RemoteWeaponPresentation (100), which still pose the rig in LateUpdate
    [DisallowMultipleComponent]
    public sealed class WornClothSimulation : MonoBehaviour
    {
        public const int Revision = 14;

        // Tuning shared by every cloak. Lengths are metres at rig scale 1 and are multiplied by the wearer's scale.
        public const float MaxStep = 1f / 75f;        // longest integration step; a 30 fps frame takes three (two let the sheet into the body at 30 fps)
        public const int MaxSubsteps = 4;
        public const float MaxFrame = 0.1f;           // a longer frame (hitch) is simulated as this much
        public const int Iterations = 3;
        public const float Gravity = 9.81f;
        public const float AirDrag = 3f;              // 1/s at low speed: a swing dies out in about a second
        public const float DragCeiling = 6f;          // m/s2 the air resistance levels off toward (about 3.9 at a 3.6 m/s run, 4.4 at a sprint)
        public const float Flutter = 1.4f;            // ripple from the passing air, scaled with the square of the air speed
        public const float FlutterSpeedCap = 4.5f;
        public const float MaxSpeed = 14f;
        public const float MaxStretch = 1.04f;
        public const float SwingSine = 0.94f;         // a point never swings further than about 70 degrees from its hanging line
        public const float MinDrop = 0.2f;            // ... and stays this fraction of its length below its pinned point
        public const float ForwardAllowance = 0.03f;
        public const float FloorClearance = 0.03f;
        public const float ContactFriction = 0.35f;
        public const float TeleportDistance = 2.5f;
        // Rows below the pinned one are pulled toward the modelled drape; the pull fades out down the sheet.
        private static readonly float[] FollowRate = { 0f, 26f, 5f };

        private ItemVisualCatalog.WearCloth _definition;
        private Transform _anchor, _actor;
        private SkinnedMeshRenderer _renderer;
        private Transform[] _points;
        private Transform[] _capsuleA, _capsuleB;
        private Vector3[] _position, _velocity, _start, _target, _pinnedBefore, _normal;
        private Vector3[] _capA, _capB, _capABefore, _capBBefore, _stepA, _stepAxis;
        private float[] _stepInverse, _stepRadius, _x, _y, _z;
        private Quaternion[] _restFrameInverse;
        private float[] _hangLength, _clearance, _rowFraction;
        private int[] _linkA, _linkB;
        private float[] _linkLength, _linkStretch, _linkCompress;
        private int _columns, _rows, _count;
        private Vector3 _lastAnchor;
        private bool _live;
        private float _clock;

        public int PointCount => _count;
        public SkinnedMeshRenderer Renderer => _renderer;
        public Vector3 Point(int index) => _position[index];
        public int CapsuleCount => _capA != null ? _capA.Length : 0;
        public void Capsule(int index, out Vector3 a, out Vector3 b, out float radius)
        { a = _capA[index]; b = _capB[index]; radius = _definition.colliders[index].radius * Scale(); }

        /// <summary>
        /// Builds the renderer and the simulated points for a cloth definition and adds the created objects to <paramref name="parts"/>
        /// (the caller owns and destroys them). Returns null when the rig has no such anchor bone.
        /// </summary>
        public static WornClothSimulation Attach(ItemVisualCatalog.WearCloth definition, Animator animator, Transform actor,
            SkinnedMeshRenderer body, string itemId, List<GameObject> parts)
        {
            if (definition == null || definition.mesh == null || animator == null || definition.rest == null) return null;
            int count = definition.columns * definition.rows;
            if (definition.columns < 2 || definition.rows < 2 || definition.rest.Length != count ||
                definition.mesh.bindposes.Length != count + 1) return null;
            var named = new Dictionary<string, Transform>();
            foreach (var bone in animator.GetComponentsInChildren<Transform>(true))
                if (!named.ContainsKey(bone.name)) named.Add(bone.name, bone);
            if (string.IsNullOrEmpty(definition.anchorBone) || !named.TryGetValue(definition.anchorBone, out var anchorBone)) return null;

            var root = new GameObject("Worn_" + itemId + "_Cloth");
            root.layer = anchorBone.gameObject.layer;
            root.transform.SetParent(anchorBone, false);
            var simulation = root.AddComponent<WornClothSimulation>();
            simulation._definition = definition;
            simulation._anchor = root.transform;
            simulation._actor = actor != null ? actor : animator.transform;
            simulation._columns = definition.columns; simulation._rows = definition.rows; simulation._count = count;

            var bones = new Transform[count + 1];
            bones[0] = root.transform;
            simulation._points = new Transform[count];
            for (int index = 0; index < count; index++)
            {
                var point = new GameObject("p" + index).transform;
                point.gameObject.layer = root.layer;
                point.SetParent(root.transform, false);
                point.localPosition = definition.rest[index];
                simulation._points[index] = point; bones[index + 1] = point;
            }

            // Copy the authored body space without inheriting the body's visibility.
            var shown = new GameObject("Worn_" + itemId + "_ClothSkin", typeof(SkinnedMeshRenderer));
            shown.layer = body != null ? body.gameObject.layer : root.layer;
            if (body != null)
            {
                var parent = VisibleSkinParent(body.transform.parent, simulation._actor, shown.name, parts);
                CopyLocalTransform(shown.transform, body.transform, parent);
            }
            else shown.transform.SetParent(animator.transform, false);
            var skin = shown.GetComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = definition.mesh;
            skin.sharedMaterials = definition.materials;
            skin.bones = bones;
            skin.rootBone = root.transform;
            skin.updateWhenOffscreen = false;
            // The sheet can swing a full length in any direction around its pinned edge.
            var bounds = definition.mesh.bounds;
            float reach = bounds.size.magnitude;
            skin.localBounds = new Bounds(bounds.center, Vector3.one * (2f * reach));
            if (body != null)
            {
                skin.quality = body.quality;
                skin.shadowCastingMode = body.shadowCastingMode;
                skin.receiveShadows = body.receiveShadows;
                skin.renderingLayerMask = body.renderingLayerMask;
                skin.motionVectorGenerationMode = body.motionVectorGenerationMode;
            }
            simulation._renderer = skin;
            simulation.Prepare(named);
            parts.Add(shown);
            parts.Add(root);
            return simulation;
        }

        internal static Transform VisibleSkinParent(Transform original, Transform actor, string skinName,
            List<GameObject> parts)
        {
            if (original == null || original == actor || original.gameObject.activeInHierarchy) return original;

            // Recreate only the inactive branch's transforms. Copying individual local transforms preserves scale and shear.
            var parent = VisibleSkinParent(original.parent, actor, skinName, parts);
            var space = new GameObject(skinName + "_Space");
            CopyLocalTransform(space.transform, original, parent);
            parts.Add(space);
            return space.transform;
        }

        private static void CopyLocalTransform(Transform target, Transform source, Transform parent)
        {
            target.SetParent(parent, false);
            target.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            target.localScale = source.localScale;
        }

        private void Prepare(Dictionary<string, Transform> named)
        {
            var rest = _definition.rest;
            _position = new Vector3[_count]; _velocity = new Vector3[_count]; _start = new Vector3[_count];
            _target = new Vector3[_count]; _normal = new Vector3[_count]; _x = new float[_count]; _y = new float[_count]; _z = new float[_count]; _pinnedBefore = new Vector3[_columns];
            _restFrameInverse = new Quaternion[_count];
            _hangLength = new float[_count]; _clearance = new float[_count]; _rowFraction = new float[_count];
            for (int row = 0; row < _rows; row++)
                for (int column = 0; column < _columns; column++)
                {
                    int index = row * _columns + column;
                    _hangLength[index] = row == 0 ? 0f : _hangLength[index - _columns] + (rest[index] - rest[index - _columns]).magnitude;
                    _clearance[index] = _definition.rowClearance != null && row < _definition.rowClearance.Length ? _definition.rowClearance[row] : 0.04f;
                    _rowFraction[index] = row / (float)(_rows - 1);
                    _restFrameInverse[index] = Frame(rest, index, Quaternion.identity, out _) is Quaternion frame ? Quaternion.Inverse(frame) : Quaternion.identity;
                }

            var a = new List<int>(); var b = new List<int>(); var length = new List<float>(); var stretch = new List<float>(); var compress = new List<float>();
            void Link(int from, int to, float pull, float push)
            { a.Add(from); b.Add(to); length.Add((rest[to] - rest[from]).magnitude); stretch.Add(pull); compress.Add(push); }
            // Hanging lines first, top to bottom: the solver then converges like a chain under its own weight.
            for (int row = 1; row < _rows; row++) for (int column = 0; column < _columns; column++) Link((row - 1) * _columns + column, row * _columns + column, 1f, 0.3f);
            // Across the sheet the cloth may gather (weak against compression), which is what makes folds on a turn.
            for (int row = 1; row < _rows; row++) for (int column = 0; column + 1 < _columns; column++) Link(row * _columns + column, row * _columns + column + 1, 1f, 0.12f);
            for (int row = 1; row < _rows; row++) for (int column = 0; column + 1 < _columns; column++)
            {
                // One diagonal per cell, alternating like a checkerboard, is enough against shear.
                if (((row + column) & 1) == 0) Link((row - 1) * _columns + column, row * _columns + column + 1, 0.6f, 0.1f);
                else Link((row - 1) * _columns + column + 1, row * _columns + column, 0.6f, 0.1f);
            }
            // Bending: second neighbours resist being folded sharply.
            for (int row = 2; row < _rows; row++) for (int column = 0; column < _columns; column++) Link((row - 2) * _columns + column, row * _columns + column, 0f, 0.22f);
            for (int row = 1; row < _rows; row++) for (int column = 0; column + 2 < _columns; column++) Link(row * _columns + column, row * _columns + column + 2, 0f, 0.18f);
            _linkA = a.ToArray(); _linkB = b.ToArray(); _linkLength = length.ToArray(); _linkStretch = stretch.ToArray(); _linkCompress = compress.ToArray();

            var capsules = _definition.colliders ?? System.Array.Empty<ItemVisualCatalog.ClothCapsule>();
            var usedA = new List<Transform>(); var usedB = new List<Transform>(); var kept = new List<ItemVisualCatalog.ClothCapsule>();
            foreach (var capsule in capsules)
            {
                if (string.IsNullOrEmpty(capsule.boneA) || string.IsNullOrEmpty(capsule.boneB)) continue;
                if (!named.TryGetValue(capsule.boneA, out var boneA) || !named.TryGetValue(capsule.boneB, out var boneB)) continue;
                usedA.Add(boneA); usedB.Add(boneB); kept.Add(capsule);
            }
            // Only the capsules the rig can resolve are simulated; keep the definition's order and data for those.
            if (kept.Count != capsules.Length)
            {
                var copy = new ItemVisualCatalog.WearCloth
                {
                    anchorBone = _definition.anchorBone, mesh = _definition.mesh, materials = _definition.materials, columns = _columns, rows = _rows,
                    rest = _definition.rest, back = _definition.back, rowClearance = _definition.rowClearance, colliders = kept.ToArray(),
                };
                _definition = copy;
            }
            _capsuleA = usedA.ToArray(); _capsuleB = usedB.ToArray();
            _capA = new Vector3[kept.Count]; _capB = new Vector3[kept.Count]; _capABefore = new Vector3[kept.Count]; _capBBefore = new Vector3[kept.Count];
            _stepA = new Vector3[kept.Count]; _stepAxis = new Vector3[kept.Count];
            _stepInverse = new float[kept.Count]; _stepRadius = new float[kept.Count];
            _live = false;
        }

        private float Scale()
        {
            Vector3 scale = _anchor.lossyScale;
            return Mathf.Max(1e-4f, (Mathf.Abs(scale.x) + Mathf.Abs(scale.y) + Mathf.Abs(scale.z)) / 3f);
        }

        private IClothPoseSource _wearer;
        private bool _soughtWearer;
        private float _waited;
        private void OnEnable() { _live = false; }

        private void LateUpdate()
        {
            if (_renderer == null || _position == null) return;
            // A hidden wearer (the local player's own body, a culled rival) costs nothing and restarts from the drape when shown.
            if (!_renderer.enabled || !_renderer.isVisible) { _live = false; _waited = 0f; return; }
            // Behind a wall the wearer's body keeps its pose between solves (RemoteWeaponPresentation.HoldsPose); the sheet hangs on
            // its bones and waits with it.
            if (_wearer == null && !_soughtWearer) { _soughtWearer = true; _wearer = GetComponentInParent<IClothPoseSource>(); }
            if (_wearer is Component source && source && _wearer.HoldsPose) { _waited += Time.deltaTime; return; }
            Simulate(Time.deltaTime + _waited);
            _waited = 0f;
        }

        /// <summary>Advances the cloth by <paramref name="deltaTime"/> from the rig's current pose and writes the skin bones.</summary>
        public void Simulate(float deltaTime)
        {
            if (_position == null || _anchor == null) return;
            float scale = Scale();
            var rest = _definition.rest;
            // Only the pinned row and the rows held to the drape need their modelled place every frame.
            int needed = !_live ? _count : Mathf.Min(_count, FollowRate.Length * _columns);
            Matrix4x4 place = _anchor.localToWorldMatrix;
            for (int index = 0; index < needed; index++) _target[index] = place.MultiplyPoint3x4(rest[index]);
            var capsules = _definition.colliders;
            for (int index = 0; index < _capA.Length; index++)
            {
                _capA[index] = _capsuleA[index].TransformPoint(capsules[index].localA);
                _capB[index] = _capsuleB[index].TransformPoint(capsules[index].localB);
            }
            Vector3 anchor = _anchor.position;
            bool jumped = (anchor - _lastAnchor).sqrMagnitude > TeleportDistance * TeleportDistance * scale * scale;
            if (!_live || jumped || float.IsNaN(_position[_count - 1].x))
            {
                for (int index = needed; index < _count; index++) _target[index] = place.MultiplyPoint3x4(rest[index]);
                Settle();
            }
            else if (deltaTime > 1e-6f)
            {
                float frame = Mathf.Min(deltaTime, MaxFrame);
                int steps = Mathf.Clamp(Mathf.CeilToInt(frame / MaxStep), 1, MaxSubsteps);
                float step = frame / steps;
                Vector3 back = _anchor.TransformDirection(_definition.back); back.y = 0f;
                float flat = back.magnitude;
                bool upright = flat > 0.5f * scale;
                if (upright) back /= flat;
                float floor = _actor != null ? _actor.position.y + FloorClearance * scale : float.NegativeInfinity;
                Vector3 carried = (anchor - _lastAnchor) / frame;
                for (int index = 1; index <= steps; index++) Step(step, index / (float)steps, scale, back, upright, floor, carried);
            }
            for (int column = 0; column < _columns; column++) _pinnedBefore[column] = _target[column];
            System.Array.Copy(_capA, _capABefore, _capA.Length);
            System.Array.Copy(_capB, _capBBefore, _capB.Length);
            _lastAnchor = anchor;
            WriteBones();
        }

        /// <summary>Places the sheet in its modelled drape without motion (spawn, teleport, becoming visible).</summary>
        private void Settle()
        {
            System.Array.Copy(_target, _position, _count);
            for (int index = 0; index < _count; index++) _velocity[index] = Vector3.zero;
            _live = true;
        }

        private void Step(float step, float progress, float scale, Vector3 back, bool upright, float floor, Vector3 carried)
        {
            _clock += step;
            float fall = Gravity * scale * step;
            float maxSpeed = MaxSpeed * scale;
            float dragRate = AirDrag * step, dragBend = AirDrag / (DragCeiling * scale);
            var position = _position; var velocityAll = _velocity; var start = _start;
            for (int index = 0; index < _count; index++)
            {
                start[index] = position[index];
                if (index < _columns)
                {
                    // The pinned edge moves evenly through the frame, so sub-steps do not see it jump.
                    position[index] = Vector3.LerpUnclamped(_pinnedBefore[index], _target[index], progress);
                    continue;
                }
                Vector3 velocity = velocityAll[index];
                velocity.y -= fall;
                float speed = Mathf.Sqrt(velocity.x * velocity.x + velocity.y * velocity.y + velocity.z * velocity.z);
                float air = speed / scale;
                if (air > 0.6f)
                {
                    // Travelling ripple across and down the sheet; grows with the air speed, strongest at the hem.
                    int row = index / _columns, column = index - row * _columns;
                    float wave = Mathf.Sin(_clock * 8.5f - row * 0.9f + column * 0.55f) + 0.6f * Mathf.Sin(_clock * 13.7f - row * 1.7f - column * 0.8f + 1.3f);
                    float amount = air < FlutterSpeedCap ? air : FlutterSpeedCap;
                    float push = Flutter * amount * amount * _rowFraction[index] * wave * step * scale;
                    Vector3 normal = _normal[index];
                    velocity.x += normal.x * push; velocity.y += normal.y * push; velocity.z += normal.z * push;
                }
                // Air resistance: proportional at low speed (a swing dies out in about a second) and levelling off toward
                // DragCeiling, so a sprint does not lift the sheet much higher than a run.
                // The hem catches more air than the part lying on the shoulders, so the sheet bellies out instead of tilting like a board.
                float keepSpeed = 1f - dragRate * (0.55f + 0.75f * _rowFraction[index]) / (1f + dragBend * speed);
                if (speed * keepSpeed > maxSpeed) keepSpeed = maxSpeed / speed;
                velocity.x *= keepSpeed; velocity.y *= keepSpeed; velocity.z *= keepSpeed;
                Vector3 point = position[index];
                point.x += velocity.x * step; point.y += velocity.y * step; point.z += velocity.z * step;
                position[index] = point;
            }

            // The link passes are the bulk of the work; they run on plain float arrays.
            float[] x = _x, y = _y, z = _z;
            for (int index = 0; index < _count; index++) { Vector3 p = position[index]; x[index] = p.x; y[index] = p.y; z[index] = p.z; }
            int[] linkA = _linkA, linkB = _linkB;
            float[] linkLength = _linkLength, linkStretch = _linkStretch, linkCompress = _linkCompress;
            int links = linkA.Length, pinnedCount = _columns;
            for (int pass = 0; pass < Iterations; pass++)
                for (int link = 0; link < links; link++)
                {
                    int a = linkA[link], b = linkB[link];
                    float dx = x[b] - x[a], dy = y[b] - y[a], dz = z[b] - z[a];
                    float square = dx * dx + dy * dy + dz * dz;
                    float wanted = linkLength[link] * scale;
                    float strength = square > wanted * wanted ? linkStretch[link] : linkCompress[link];
                    if (strength <= 0f || square < 1e-12f) continue;
                    float factor = (1f - wanted / (float)System.Math.Sqrt(square)) * strength;
                    if (a < pinnedCount) { x[b] -= dx * factor; y[b] -= dy * factor; z[b] -= dz * factor; }
                    else
                    {
                        factor *= 0.5f; dx *= factor; dy *= factor; dz *= factor;
                        x[a] += dx; y[a] += dy; z[a] += dz;
                        x[b] -= dx; y[b] -= dy; z[b] -= dz;
                    }
                }
            for (int index = pinnedCount; index < _count; index++) position[index] = new Vector3(x[index], y[index], z[index]);

            int followed = FollowRate.Length * _columns;
            if (followed > _count) followed = _count;
            for (int index = _columns; index < followed; index++)
                position[index] = Vector3.Lerp(position[index], _target[index], 1f - Mathf.Exp(-FollowRate[index / _columns] * step));

            // Capsules at this moment of the frame.
            var capsules = _definition.colliders;
            int capsuleCount = _capA.Length;
            for (int capsule = 0; capsule < capsuleCount; capsule++)
            {
                Vector3 a = Vector3.LerpUnclamped(_capABefore[capsule], _capA[capsule], progress);
                Vector3 b = Vector3.LerpUnclamped(_capBBefore[capsule], _capB[capsule], progress);
                Vector3 axis = b - a;
                float along = axis.sqrMagnitude;
                _stepA[capsule] = a; _stepAxis[capsule] = axis;
                _stepInverse[capsule] = along > 1e-8f ? 1f / along : 0f;
                _stepRadius[capsule] = capsules[capsule].radius * scale;
            }

            float keep = 1f - ContactFriction;
            float inverseStep = 1f / step;
            for (int index = _columns; index < _count; index++)
            {
                Vector3 point = position[index];
                bool touched = false;
                float clearance = _clearance[index] * scale;
                // Cloth does not stretch: the point stays within its link length of the one above (already final this step),
                // is moved off the body, and is shortened once more in case the body pushed it away from its neighbour.
                Vector3 above = position[index - _columns];
                float limit = (_hangLength[index] - _hangLength[index - _columns]) * scale * MaxStretch;
                for (int round = 0; round < 2; round++)
                {
                    float hx = point.x - above.x, hy = point.y - above.y, hz = point.z - above.z;
                    float length = hx * hx + hy * hy + hz * hz;
                    if (length > limit * limit)
                    {
                        float shrink = limit / Mathf.Sqrt(length);
                        point.x = above.x + hx * shrink; point.y = above.y + hy * shrink; point.z = above.z + hz * shrink;
                    }
                    else if (round == 1) break;
                    for (int capsule = 0; capsule < capsuleCount; capsule++)
                    {
                        Vector3 a = _stepA[capsule], axis = _stepAxis[capsule];
                        float rx = point.x - a.x, ry = point.y - a.y, rz = point.z - a.z;
                        float t = (rx * axis.x + ry * axis.y + rz * axis.z) * _stepInverse[capsule];
                        if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                        rx -= axis.x * t; ry -= axis.y * t; rz -= axis.z * t;
                        float radius = _stepRadius[capsule] + clearance;
                        float distance = rx * rx + ry * ry + rz * rz;
                        if (distance >= radius * radius) continue;
                        touched = true;
                        if (distance > 1e-10f)
                        {
                            float outward = radius / Mathf.Sqrt(distance) - 1f;
                            point.x += rx * outward; point.y += ry * outward; point.z += rz * outward;
                        }
                        // A point on the axis has no outward direction; the wearer's back is the side the cloth belongs to.
                        else point += (upright ? back : Vector3.up) * radius;
                    }
                }
                Vector3 from = start[index];
                Vector3 velocity = new Vector3((point.x - from.x) * inverseStep, (point.y - from.y) * inverseStep, (point.z - from.z) * inverseStep);
                // Friction against the body slows the cloth relative to the wearer, not relative to the ground.
                if (touched)
                {
                    velocity.x = carried.x + (velocity.x - carried.x) * keep; velocity.y = carried.y + (velocity.y - carried.y) * keep;
                    velocity.z = carried.z + (velocity.z - carried.z) * keep;
                }

                // Hard limits move the point without adding the correction to its velocity.
                int row = index / _columns;
                Vector3 pinned = position[index - row * _columns];
                float ox = point.x - pinned.x, oy = point.y - pinned.y, oz = point.z - pinned.z;
                float hangLength = _hangLength[index] * scale;
                float side = ox * ox + oz * oz;
                float maxSide = SwingSine * hangLength;
                if (side > maxSide * maxSide) { float shrink = maxSide / Mathf.Sqrt(side); ox *= shrink; oz *= shrink; velocity.x *= shrink; velocity.z *= shrink; }
                float maxHeight = -MinDrop * hangLength;
                if (oy > maxHeight) { oy = maxHeight; if (velocity.y > 0f) velocity.y = 0f; }
                if (upright)
                {
                    float behind = ox * back.x + oz * back.z;
                    float least = -ForwardAllowance * scale;
                    if (behind < least)
                    {
                        float shift = least - behind;
                        ox += back.x * shift; oz += back.z * shift;
                        float into = velocity.x * back.x + velocity.z * back.z;
                        if (into < 0f) { velocity.x -= back.x * into; velocity.z -= back.z * into; }
                    }
                }
                point.x = pinned.x + ox; point.y = pinned.y + oy; point.z = pinned.z + oz;
                if (point.y < floor) { point.y = floor; if (velocity.y < 0f) velocity.y = 0f; }
                position[index] = point;
                velocityAll[index] = velocity;
            }
        }

        private void WriteBones()
        {
            Quaternion anchor = _anchor.rotation;
            for (int index = 0; index < _count; index++)
            {
                Quaternion rotation = Frame(_position, index, anchor, out Vector3 normal) is Quaternion frame ? frame * _restFrameInverse[index] : anchor;
                _normal[index] = normal;
                _points[index].SetPositionAndRotation(_position[index], rotation);
            }
        }

        /// <summary>Orientation of the sheet at a grid point from its neighbours; null where the sheet is degenerate.</summary>
        private Quaternion? Frame(Vector3[] points, int index, Quaternion fallback, out Vector3 normal)
        {
            int row = index / _columns, column = index % _columns;
            Vector3 across = points[row * _columns + Mathf.Min(column + 1, _columns - 1)] - points[row * _columns + Mathf.Max(column - 1, 0)];
            Vector3 down = points[Mathf.Min(row + 1, _rows - 1) * _columns + column] - points[Mathf.Max(row - 1, 0) * _columns + column];
            normal = Vector3.Cross(down, across);
            float size = normal.magnitude;
            if (size < 1e-9f || down.sqrMagnitude < 1e-9f) { normal = fallback * Vector3.back; return null; }
            normal /= size;
            return Quaternion.LookRotation(normal, -down);
        }
    }
}
