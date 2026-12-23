using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.AI
{
    // One local effect per confirmed kill. Dormant monsters also play Death, so
    // entering the animation state alone must never trigger the effect.
    [DefaultExecutionOrder(150)]
    public sealed class SkeletonBreak : MonoBehaviour
    {
        const int MaxBodies = 36;
        // The animator still owns the Death state for gameplay and network observers.
        // Drive the displayed bones from a separate, unit-scale physics hierarchy.
        // Imported FBX scale and the agent's hitboxes never enter the joint solver.
        const float FallLimit = 2.5f;
        const float DriftLimit = 4f;
        const float Lifetime = 18f;
        static readonly int Terrain = LayerMask.GetMask("Default", "Emv_Level");
        Animator source;
        PhysicsMaterial surface;
        readonly List<Mesh> owned = new();
        readonly List<Renderer> hidden = new();
        Vector3 planted;
        GameObject puppet;
        float started;
        bool grounded;
        Vector3 momentum;
        readonly List<(Transform bone, Vector3 position, Quaternion rotation)> pose = new();
        readonly List<(Transform bone, Rigidbody body, Vector3 offset, Quaternion bind)> links = new();

        // Only the raw clip scrubber uses authored contact times.
        public static float Impact(Animator rig) => rig.runtimeAnimatorController?.name switch
        {
            "EnemyVisual_SkeletonAxeman" => 21f / 30,
            "EnemyVisual_Archer" => 87f / 30,
            "EnemyVisual_BellKeeper" => 87f / 30,
            "EnemyVisual_EmberKeeper" => 40f / 30,
            "EnemyVisual_TempleWidow" => 37f / 30,
            "OathbrokenKnight-GreatSword" => 49f / 30,
            _ => 0
        };

        public static void Arm(Animator rig)
        {
            if (!rig || Impact(rig) <= 0) return;
            var effect = Create(rig, rig.gameObject.scene);
            if (!effect.Build())
            {
                Destroy(effect.gameObject);
                return;
            }
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            effect.Dress(false);
            effect.started = Time.time;
            Destroy(effect.gameObject, Lifetime);
        }

        static SkeletonBreak Create(Animator rig, Scene scene)
        {
            var root = new GameObject("Skeleton debris");
            SceneManager.MoveGameObjectToScene(root, scene);
            var effect = root.AddComponent<SkeletonBreak>();
            effect.source = rig;
            effect.planted = rig.transform.position;
            return effect;
        }

        // A quiver, bell or cloak can reach behind the spine capsule. Resolve any
        // overhang against nearby wall planes before displaying or baking the pose.
        readonly List<Plane> walls = new();
        SkinnedMeshRenderer[] skins;
        Mesh wallSample;
        List<Vector3> vertices;
        PhysicsMaterial slip;

        void FindWalls()
        {
            var world = gameObject.scene.GetPhysicsScene();
            for (int i = 0; i < 12; i++)
            {
                var direction = Quaternion.Euler(0, i * 30, 0) * Vector3.forward;
                if (!world.Raycast(planted + .75f * Vector3.up, direction, out var hit, 2f, Terrain,
                        QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.normal.y) > .12f) continue;
                var normal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                bool known = false;
                foreach (var wall in walls)
                    if (Vector3.Dot(wall.normal, normal) > .995f && Mathf.Abs(wall.GetDistanceToPoint(hit.point)) < .03f)
                        known = true;
                if (!known) walls.Add(new Plane(normal, hit.point));
            }
            if (walls.Count == 0) return;
            skins = source.GetComponentsInChildren<SkinnedMeshRenderer>();
            wallSample = new Mesh();
            vertices = new List<Vector3>();
        }

        void ConstrainGear()
        {
            if (walls.Count == 0) return;
            var shift = Vector3.zero;
            foreach (var skin in skins)
            {
                if (!skin || !skin.enabled || skin.forceRenderingOff || !skin.sharedMesh) continue;
                skin.BakeMesh(wallSample);
                wallSample.GetVertices(vertices);
                var matrix = skin.localToWorldMatrix;
                foreach (var wall in walls)
                {
                    Vector3 localNormal = matrix.transpose.MultiplyVector(wall.normal);
                    float minimum = float.PositiveInfinity;
                    for (int i = 0; i < vertices.Count; i++)
                        minimum = Mathf.Min(minimum, Vector3.Dot(vertices[i], localNormal));
                    float gap = wall.GetDistanceToPoint(matrix.MultiplyPoint3x4(Vector3.zero) + shift) + minimum;
                    if (gap < .012f) shift += wall.normal * (.012f - gap);
                }
            }
            links[0].bone.position += shift;
        }

        bool Build()
        {
            var bones = new Dictionary<string, Transform>();
            foreach (var t in source.GetComponentsInChildren<Transform>())
                bones.TryAdd(t.name, t);
            foreach (var key in new[] { "Hips", "Spine", "Neck", "Head", "UpperArm_L", "LowerArm_L", "Hand_L",
                "UpperArm_R", "LowerArm_R", "Hand_R", "UpperLeg_L", "LowerLeg_L", "Foot_L", "UpperLeg_R", "LowerLeg_R", "Foot_R" })
                if (!bones.ContainsKey(key)) return false;

            var hips = bones["Hips"];
            foreach (var t in hips.GetComponentsInChildren<Transform>())
                if (!t.name.StartsWith("ClothPoint_", System.StringComparison.Ordinal))
                    pose.Add((t, t.localPosition, t.localRotation));

            FindWalls();
            // The unpowered legs must slide out under the pelvis even when the
            // shoulder rests against a wall. Debris has its own, grippier surface.
            slip = new PhysicsMaterial("Loose skeleton")
            {
                staticFriction = .025f, dynamicFriction = .025f,
                frictionCombine = PhysicsMaterialCombine.Minimum
            };
            puppet = new GameObject("Articulated fall");
            puppet.transform.SetParent(transform, false);
            var up = (bones["Neck"].position - hips.position).normalized;
            var back = -source.transform.forward;
            var side = source.transform.right;
            float scale = Mathf.Clamp(Vector3.Distance(bones["UpperLeg_L"].position, bones["LowerLeg_L"].position) / .45f, .8f, 1.4f);
            var pelvis = Link(hips, hips.position - up * (.07f * scale), hips.position + up * (.11f * scale), .145f, 7, null, 0, true);
            var torso = Link(bones["Spine"], bones["Spine"].position, bones["Neck"].position, .165f, 10, pelvis, 27, true);
            var head = bones["Head"];
            Link(head, head.position, head.position + up * (.14f * scale), .128f, 3, torso, 32, true);
            foreach (var suffix in new[] { "_L", "_R" })
            {
                var arm = bones["UpperArm" + suffix];
                var elbow = bones["LowerArm" + suffix];
                var thigh = bones["UpperLeg" + suffix];
                var knee = bones["LowerLeg" + suffix];
                var upper = Link(arm, arm.position, elbow.position, .065f, 1.7f, torso, 55);
                Link(elbow, elbow.position, bones["Hand" + suffix].position, .058f, 1.2f, upper, 36);
                var leg = Link(thigh, thigh.position, knee.position, .085f, 4, pelvis, 66);
                Link(knee, knee.position, bones["Foot" + suffix].position, .068f, 2.5f, leg, 58);
            }
            return true;

            Rigidbody Link(Transform bone, Vector3 a, Vector3 b, float radius, float mass, Rigidbody parent, float bend, bool core = false)
            {
                var part = new GameObject(bone.name) { layer = LayerMask.NameToLayer("Ignore Raycast") };
                part.transform.SetParent(puppet.transform, false);
                var axis = b - a;
                var rotation = Quaternion.FromToRotation(Vector3.up, axis.normalized);
                var center = (a + b) * .5f;
                part.transform.SetPositionAndRotation(center, rotation);
                var capsule = part.AddComponent<CapsuleCollider>();
                capsule.sharedMaterial = slip;
                capsule.radius = radius * scale;
                capsule.height = Mathf.Max(2 * capsule.radius, axis.magnitude + capsule.radius * .7f);
                var body = part.AddComponent<Rigidbody>();
                body.excludeLayers = ~Terrain;
                body.mass = mass;
                body.angularDamping = 1.25f;
                body.maxDepenetrationVelocity = 1.5f;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.solverIterations = 10;
                if (parent)
                {
                    var joint = part.AddComponent<CharacterJoint>();
                    joint.connectedBody = parent;
                    joint.anchor = part.transform.InverseTransformPoint(bone.position);
                    joint.autoConfigureConnectedAnchor = false;
                    joint.connectedAnchor = parent.transform.InverseTransformPoint(bone.position);
                    joint.axis = Vector3.up;
                    joint.swingAxis = Vector3.right;
                    joint.lowTwistLimit = new SoftJointLimit { limit = -18 };
                    joint.highTwistLimit = new SoftJointLimit { limit = 18 };
                    joint.swing1Limit = new SoftJointLimit { limit = bend };
                    joint.swing2Limit = new SoftJointLimit { limit = bend * .62f };
                    joint.enableProjection = true;
                    joint.projectionDistance = .03f;
                }
                if (core) part.AddComponent<SkeletonImpact>().Owner = this;
                var inverse = Quaternion.Inverse(rotation);
                links.Add((bone, body, inverse * (bone.position - center), inverse * bone.rotation));
                // Opposite impulses at the shoulders and shins buckle the legs.
                float height = Mathf.Clamp01((center.y - planted.y) / (1.65f * scale));
                body.linearVelocity = back * Mathf.Lerp(-1.85f, 2.35f, height)
                    + side * (.48f * height) - Vector3.up * .68f;
                body.angularVelocity = -side * 1.45f;
                return body;
            }
        }

        internal void Land() => grounded = true;

        void LateUpdate()
        {
            if (!source || !source.isActiveAndEnabled) { Destroy(gameObject); return; }
            foreach (var p in pose) p.bone.SetLocalPositionAndRotation(p.position, p.rotation);
            foreach (var link in links)
            {
                if (link.body == links[0].body)
                    link.bone.position = link.body.position + link.body.rotation * link.offset;
                link.bone.rotation = link.body.rotation * link.bind;
            }
            ConstrainGear();
            support?.Refresh();
            foreach (var panel in fabric) panel.Advance(Time.deltaTime, support);
            if (!grounded && Time.time - started < FallLimit) return;

            momentum = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(links[1].body.linearVelocity, Vector3.up), 2f);
            puppet.SetActive(false);
            Destroy(puppet);
            if (wallSample) Destroy(wallSample);
            Destroy(slip);
            slip = null;
            wallSample = null;
            skins = null;
            vertices = null;
            links.Clear();
            pose.Clear();
            foreach (var panel in fabric) panel.Unpin();
            Scatter();
            if (fabric.Count != 0) StartCoroutine(Drape());
            // Keep the visible meshes, but remove every physics participant even on moving terrain.
            Invoke(nameof(Freeze), DriftLimit);
        }

        void Freeze()
        {
            if (fabric.Count != 0) StepFabric(1f / 60f, true);
            fabric.Clear();
            support = null;
            foreach (var body in GetComponentsInChildren<Rigidbody>())
            {
                body.detectCollisions = false;
                Destroy(body.GetComponent<Collider>());
                Destroy(body);
            }
            if (surface) Destroy(surface);
        }


#if UNITY_EDITOR
        public static SkeletonBreak Preview(Animator rig, Scene scene)
        {
            var effect = Create(rig, scene);
            effect.Dress(true);
            effect.Scatter();
            return effect;
        }

        public void Rewind()
        {
            foreach (var renderer in hidden) if (renderer) renderer.forceRenderingOff = false;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
#endif

        void OnDestroy()
        {
            if (wallSample) Destroy(wallSample);
            if (slip) Destroy(slip);
            foreach (var mesh in owned) Destroy(mesh);
            if (surface) Destroy(surface);
        }

        // Snapshot skinned triangles at impact. BakeMesh also works with non-readable
        // imported FBXs in players. Keep the original atlas, normals and submaterials.
        sealed class Skin
        {
            public Vector3[] position, normal;
            public Vector4[] tangent;
            public Vector2[] uv;
            public Color32[] color;
            public Material[] materials;
            public int[][] indices;
        }

        sealed class Island
        {
            public Skin skin;
            public Bounds bounds;
            public readonly List<(int sub, int offset)> faces = new();
            public float Size => bounds.size.sqrMagnitude;
        }

        static void Split(SkinnedMeshRenderer renderer, Mesh mesh, List<Island> islands)
        {
            renderer.BakeMesh(mesh);
            int n = mesh.vertexCount;
            if (n == 0) return;
            var skin = new Skin
            {
                position = mesh.vertices, normal = mesh.normals, tangent = mesh.tangents,
                uv = mesh.uv, color = mesh.colors32, materials = renderer.sharedMaterials,
                indices = new int[mesh.subMeshCount][]
            };
            var matrix = renderer.localToWorldMatrix;
            var normals = matrix.inverse.transpose;
            var parent = new int[n];
            int Root(int i)
            {
                while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; }
                return i;
            }

            // Flat-shaded edges and UV seams duplicate indices on a single bone.
            var seams = new Dictionary<Vector3Int, int>(n);
            for (int i = 0; i < n; i++)
            {
                skin.position[i] = matrix.MultiplyPoint3x4(skin.position[i]);
                if (skin.normal.Length == n) skin.normal[i] = normals.MultiplyVector(skin.normal[i]).normalized;
                if (skin.tangent.Length == n)
                {
                    Vector4 t = skin.tangent[i];
                    Vector3 v = matrix.MultiplyVector(t).normalized;
                    skin.tangent[i] = new Vector4(v.x, v.y, v.z, t.w);
                }
                var key = Vector3Int.RoundToInt(skin.position[i] * 10000);
                parent[i] = seams.TryGetValue(key, out int other) ? other : i;
                seams[key] = parent[i];
            }
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var idx = skin.indices[sub] = mesh.GetTriangles(sub);
                for (int f = 0; f < idx.Length; f += 3)
                {
                    int root = Root(idx[f]);
                    parent[Root(idx[f + 1])] = root;
                    parent[Root(idx[f + 2])] = root;
                }
            }

            var parts = new Dictionary<int, Island>();
            for (int sub = 0; sub < skin.indices.Length; sub++)
            {
                var idx = skin.indices[sub];
                for (int f = 0; f < idx.Length; f += 3)
                {
                    int root = Root(idx[f]);
                    if (!parts.TryGetValue(root, out var part))
                    {
                        part = new Island { skin = skin, bounds = new Bounds(skin.position[root], Vector3.zero) };
                        parts.Add(root, part);
                        islands.Add(part);
                    }
                    part.faces.Add((sub, f));
                    for (int j = 0; j < 3; j++) part.bounds.Encapsulate(skin.position[idx[f + j]]);
                }
            }
        }

        ClothSupport support;
        readonly List<FallenCloth> fabric = new();
        float fabricTime;

        void Dress(bool preview)
        {
            // Grids reside on the prefab root, above the imported Animator.
            List<Bounds> steps = null;
            var mounts = new Dictionary<Renderer, Transform>();
            foreach (var cloth in source.GetComponentsInParent<MobClothSimulation>(true))
            {
                foreach (var renderer in cloth.Renderers) if (renderer) mounts[renderer] = cloth.Anchor;
                if (!preview) cloth.enabled = false;
            }
            foreach (var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || skin.forceRenderingOff || !skin.sharedMesh) continue;
                if (!mounts.TryGetValue(skin, out var mount))
                {
                    // Hoods, trousers and apron have body weights but no hanging grid.
                    var id = skin.name;
                    string bone = id switch
                    {
                        "TW_Hood" or "Hood | supplied pointed hood with scarf" => "Head",
                        "TW_Pants" or "Apron | flame-marked front panel" => "Hips",
                        "Mantle | ragged left sleeve" => "UpperArm_L",
                        _ => null
                    };
                    if (bone == null) continue;
                    foreach (var link in links)
                        if (link.bone.name == bone) { mount = link.bone; break; }
                }
                steps ??= FallenCloth.FindSteps(gameObject.scene.GetPhysicsScene(), planted, Terrain);
                CreateGarment(skin, preview ? null : mount, steps);
                skin.forceRenderingOff = true;
                hidden.Add(skin);
            }
        }

        void CreateGarment(SkinnedMeshRenderer skin, Transform mount, List<Bounds> steps)
        {
            var mesh = new Mesh { name = "Loose " + skin.name };
            owned.Add(mesh);
            skin.BakeMesh(mesh);
            if (mesh.vertexCount == 0) return;
            var vertices = mesh.vertices;
            var matrix = skin.localToWorldMatrix;
            for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            var piece = new GameObject(mesh.name) { layer = LayerMask.NameToLayer("Ignore Raycast") };
            piece.transform.SetParent(transform, false);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = piece.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = skin.sharedMaterials;
            var properties = new MaterialPropertyBlock();
            properties.SetFloat("_LooseFabric", 1f);
            renderer.SetPropertyBlock(properties);
            support ??= new ClothSupport(planted, puppet);
            fabric.Add(new FallenCloth(mesh, gameObject.scene.GetPhysicsScene(), Terrain, mount, walls, steps));
        }

        System.Collections.IEnumerator Drape()
        {
            while (fabric.Count > 0)
            {
                yield return null;
                StepFabric(Time.deltaTime);
            }
        }

        public void StepFabric(float delta, bool final = false)
        {
            if (fabric.Count == 0) return;
            fabricTime += delta;
            support.Refresh();
            for (int i = fabric.Count - 1; i >= 0; i--)
                fabric[i].Advance(delta, support);
            if (final || fabricTime >= DriftLimit)
            {
                fabric.Clear();
                support = null;
            }
        }

        void Scatter()
        {
            enabled = false;
            var islands = new List<Island>();
            var sample = new Mesh();
            foreach (var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || skin.forceRenderingOff || !skin.sharedMesh) continue;
                Split(skin, sample, islands);
                hidden.Add(skin);
            }
            Destroy(sample);
            if (islands.Count == 0) return;
            islands.Sort((a, b) => b.Size.CompareTo(a.Size));
            // Small fittings and teeth travel with the nearest large piece.
            int count = Mathf.Min(MaxBodies, islands.Count);
            var groups = new List<Island>[count];
            var center = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                groups[i] = new List<Island> { islands[i] };
                center += islands[i].bounds.center;
            }
            center /= count;
            for (int i = count; i < islands.Count; i++)
            {
                float best = float.MaxValue;
                int closest = 0;
                for (int k = 0; k < count; k++)
                {
                    float d = (islands[i].bounds.center - islands[k].bounds.center).sqrMagnitude;
                    if (d < best) { closest = k; best = d; }
                }
                groups[closest].Add(islands[i]);
            }
            surface = new PhysicsMaterial("Bone and iron")
            {
                bounciness = .34f, bounceCombine = PhysicsMaterialCombine.Maximum,
                staticFriction = .52f, dynamicFriction = .38f
            };
            for (int i = 0; i < count; i++) Drop(groups[i], i, center);
            foreach (var renderer in hidden) renderer.forceRenderingOff = true;
        }

        void Drop(List<Island> parts, int number, Vector3 center)
        {
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector4>();
            var uv = new List<Vector2>();
            var colors = new List<Color32>();
            var materials = new List<Material>();
            var triangles = new List<List<int>>();
            var remap = new Dictionary<(Skin, int), int>();
            foreach (var part in parts)
            {
                Skin s = part.skin;
                foreach (var (sub, faceStart) in part.faces)
                {
                    var mat = s.materials[Mathf.Min(sub, s.materials.Length - 1)];
                    int slot = materials.IndexOf(mat);
                    if (slot < 0)
                    {
                        slot = materials.Count;
                        materials.Add(mat);
                        triangles.Add(new List<int>());
                    }
                    for (int j = 0; j < 3; j++)
                    {
                        int id = s.indices[sub][faceStart + j];
                        if (!remap.TryGetValue((s, id), out int index))
                        {
                            index = points.Count;
                            remap.Add((s, id), index);
                            points.Add(s.position[id]);
                            normals.Add(s.normal.Length > id ? s.normal[id] : Vector3.up);
                            tangents.Add(s.tangent.Length > id ? s.tangent[id] : new Vector4(1, 0, 0, 1));
                            uv.Add(s.uv.Length > id ? s.uv[id] : Vector2.zero);
                            colors.Add(s.color.Length > id ? s.color[id] : (Color32)Color.white);
                        }
                        triangles[slot].Add(index);
                    }
                }
            }

            // Orient the box along the bone so a diagonal femur gets a narrow contact footprint.
            Vector3 Farthest(Vector3 origin)
            {
                var far = origin;
                foreach (var point in points)
                    if ((point - origin).sqrMagnitude > (far - origin).sqrMagnitude) far = point;
                return far;
            }
            Vector3 start = Farthest(points[0]), axis = Farthest(start) - start;
            var rotation = axis.sqrMagnitude > 1e-8f ? Quaternion.FromToRotation(Vector3.right, axis) : Quaternion.identity;
            var inverse = Quaternion.Inverse(rotation);
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            for (int k = 0; k < points.Count; k++)
            {
                points[k] = inverse * (points[k] - start);
                bounds.Encapsulate(points[k]);
                normals[k] = inverse * normals[k];
                Vector3 t = inverse * (Vector3)tangents[k];
                tangents[k] = new Vector4(t.x, t.y, t.z, tangents[k].w);
            }
            for (int k = 0; k < points.Count; k++) points[k] -= bounds.center;
            var mesh = new Mesh { name = "Detached bone", subMeshCount = materials.Count };
            owned.Add(mesh);
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uv);
            mesh.SetColors(colors);
            for (int i = 0; i < triangles.Count; i++) mesh.SetTriangles(triangles[i], i);
            var piece = new GameObject("Fragment " + number) { layer = LayerMask.NameToLayer("Ignore Raycast") };
            Vector3 pos = start + rotation * bounds.center;
            Vector3 size = Vector3.Max(bounds.size * .81f, Vector3.one * .035f);
            // Death poses may put a hand or bell below the supporting step.
            // Probe each piece in its own physics scene, never clamp a whole
            // staircase to one global Y or let PhysX eject a buried body down.
            var world = gameObject.scene.GetPhysicsScene();
            // The death animation can extend beyond a thin divider. Sweep from
            // the actor side so a piece cannot start on the opposite face.
            Vector3 across = Vector3.ProjectOnPlane(pos - planted, Vector3.up);
            var from = planted;
            from.y = Mathf.Max(planted.y + .16f, pos.y);
            if (across.sqrMagnitude > .0001f &&
                world.Raycast(from, across.normalized, out var side, across.magnitude + .25f,
                    Terrain, QueryTriggerInteraction.Ignore) && Mathf.Abs(side.normal.y) < .15f)
            {
                Vector3 normal = Vector3.ProjectOnPlane(side.normal, Vector3.up).normalized;
                Vector3 local = inverse * normal;
                float reach = .5f * (Mathf.Abs(local.x) * size.x + Mathf.Abs(local.y) * size.y + Mathf.Abs(local.z) * size.z);
                float gap = Vector3.Dot(normal, pos - side.point);
                if (gap < reach + .005f) pos += normal * (reach + .005f - gap);
            }
            if (world.Raycast(pos + Vector3.up * .65f, Vector3.down, out var hit, 1.25f, Terrain, QueryTriggerInteraction.Ignore))
            {
                Vector3 up = inverse * Vector3.up;
                float extent = .5f * (Mathf.Abs(up.x) * size.x + Mathf.Abs(up.y) * size.y + Mathf.Abs(up.z) * size.z);
                pos.y = Mathf.Max(pos.y, hit.point.y + Mathf.Min(.105f, extent) + .002f);
            }
            piece.transform.SetParent(transform, false);
            piece.transform.SetPositionAndRotation(pos, rotation);
            piece.AddComponent<MeshFilter>().sharedMesh = mesh;
            piece.AddComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
            var box = piece.AddComponent<BoxCollider>();
            box.size = size;
            box.sharedMaterial = surface;
            var body = piece.AddComponent<Rigidbody>();
            support?.Add(piece.transform, points, triangles);
            body.excludeLayers = ~Terrain;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.mass = Mathf.Clamp(bounds.size.magnitude * 2f, .12f, 3f);
            body.linearDamping = .28f;
            body.angularDamping = .84f;
            body.maxDepenetrationVelocity = 1.8f;
            float angle = number * 2.399963f;
            var offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            var radial = Vector3.ProjectOnPlane(pos - center, Vector3.up).normalized;
            float light = Mathf.InverseLerp(1.05f, .14f, bounds.size.x);
            body.linearVelocity = momentum * .42f + (radial + .95f * offset).normalized * (.58f + 1.48f * light)
                + Vector3.up * (.65f + light * (1.35f + .56f * offset.z));
            // A covered piece loses part of its kick to the cloth. Limbs
            // outside the hem keep their full scatter and wall rebounds.
            foreach (var panel in fabric)
            {
                if (!panel.Covers(pos)) continue;
                var v = body.linearVelocity;
                body.linearVelocity = new Vector3(v.x * .8f, v.y * .28f, v.z * .8f);
                break;
            }
            body.angularVelocity = (offset + Vector3.up * offset.x) * (2f + light * 5f);
        }
    }
}
