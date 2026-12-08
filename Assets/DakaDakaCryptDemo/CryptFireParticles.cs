using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// Low-poly fire and light particles for the crypt demo scenes. The builders already author every flame as faceted
    /// tongues (vertex kind 4 in the Faceted Surface); this finds those flames in the scene's meshes and gives each one
    /// rising flame shards, ember cubes and (larger fires) dithered smoke puffs, and hangs lit dust motes around the
    /// camera that show only in the lamp pools, the held torch's light and the cool light shafts.
    /// Structure follows the reference torch (flame sprites, smoke, velocity-aligned sparks) and floating dust
    /// (cm-sized motes, 7-10 s life, +-3 cm/s drift around the viewer); the look is our own faceted low-poly style.
    /// Added at runtime to any scene with <see cref="CryptDemoLamps"/>; nothing is saved into the scenes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CryptFireParticles : MonoBehaviour
    {
        public const string MaterialFolder = "CryptParticles/";
        const byte FlameKind = 102; // kind 4 * 25.5

        public enum FireKind { Candle, Torch, Brazier }

        public struct Flame
        {
            public Transform owner;
            public Vector3 localBase;
            public float height, radius;
            public bool cold, held;
            public FireKind kind;
        }

        public readonly List<Flame> flames = new List<Flame>();
        public ParticleSystem dust;
        static Mesh _shard, _cube, _puff;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            for (int i = 0; i < SceneManager.sceneCount; i++) OnLoaded(SceneManager.GetSceneAt(i), LoadSceneMode.Additive);
        }

        static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!scene.isLoaded || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var lamps in root.GetComponentsInChildren<CryptDemoLamps>(true))
                    if (lamps.GetComponent<CryptFireParticles>() == null) lamps.gameObject.AddComponent<CryptFireParticles>();
        }

        void Start() { Build(); }

        /// <summary>Finds the scene's flames and builds their emitters and the dust volume (also used by the review).</summary>
        public void Build()
        {
            var mFlame = Resources.Load<Material>(MaterialFolder + "Flame");
            var mEmber = Resources.Load<Material>(MaterialFolder + "Ember");
            var mSmoke = Resources.Load<Material>(MaterialFolder + "Smoke");
            var mDust = Resources.Load<Material>(MaterialFolder + "Dust");
            if (mFlame == null || mDust == null) { Debug.LogWarning("[CryptFireParticles] particle materials missing"); return; }
            FindFlames(gameObject.scene, flames);
            int seed = 7;
            // Candles keep their authored still flames: hundreds of them stand in groups and are too small for sparks.
            foreach (var f in flames) if (f.kind != FireKind.Candle) _roots.Add(Emit(f, mFlame, mEmber, mSmoke, seed++));
            Debug.Log("[CryptFireParticles] " + flames.Count + " flames, " + _roots.Count + " with particles, held " + flames.Count(f => f.held));
            dust = Dust(mDust);
        }

        readonly List<GameObject> _roots = new List<GameObject>();
        float _nextCull;
        public const float ActiveDistance = 30f;

        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            if (dust != null) dust.transform.position = cam.transform.position;
            // Fires out of reach stop simulating; the map has well over a hundred of them.
            if (Time.unscaledTime < _nextCull) return;
            _nextCull = Time.unscaledTime + .25f;
            Vector3 eye = cam.transform.position;
            foreach (var root in _roots)
                if (root != null)
                {
                    bool near = (root.transform.position - eye).sqrMagnitude < ActiveDistance * ActiveDistance;
                    if (root.activeSelf != near) root.SetActive(near);
                }
        }

        // ------------------------------------------------------------------ flame discovery

        /// <summary>Groups the flame vertices of every readable crypt-shader mesh into separate fires.</summary>
        public static void FindFlames(Scene scene, List<Flame> into)
        {
            into.Clear();
            foreach (var root in scene.GetRootGameObjects())
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var material = renderer.sharedMaterial;
                    if (material == null || material.shader == null || !material.shader.name.StartsWith("DakaDaka/Crypt")) continue;
                    var filter = renderer.GetComponent<MeshFilter>();
                    var mesh = filter != null ? filter.sharedMesh : null;
                    if (mesh == null || !mesh.isReadable) continue;
                    Cluster(renderer.transform, mesh, into);
                }
        }

        // Each tongue is a connected strip of flame triangles (vertices welded by position); tongues whose roots
        // stand together form one fire. Neighbouring candles stay separate fires.
        static void Cluster(Transform owner, Mesh mesh, List<Flame> into)
        {
            var colors = mesh.colors32;
            if (colors.Length == 0) return;
            var vertices = mesh.vertices;
            var triangles = mesh.triangles;
            var parent = new Dictionary<Vector3Int, Vector3Int>();
            Vector3Int Key(int i) => Vector3Int.RoundToInt(vertices[i] * 1000f);
            Vector3Int Find(Vector3Int k) { while (parent[k] != k) k = parent[k] = parent[parent[k]]; return k; }
            for (int t = 0; t < triangles.Length; t += 3)
            {
                int i0 = triangles[t], i1 = triangles[t + 1], i2 = triangles[t + 2];
                if (!IsFlame(colors[i0]) || !IsFlame(colors[i1]) || !IsFlame(colors[i2])) continue;
                var k0 = Key(i0); var k1 = Key(i1); var k2 = Key(i2);
                foreach (var k in new[] { k0, k1, k2 }) if (!parent.ContainsKey(k)) parent[k] = k;
                parent[Find(k1)] = Find(k0); parent[Find(k2)] = Find(k0);
            }
            if (parent.Count == 0) return;
            var tongues = new Dictionary<Vector3Int, (Bounds bounds, int cold, int count)>();
            for (int i = 0; i < vertices.Length; i++)
            {
                if (!IsFlame(colors[i])) continue;
                var k = Key(i);
                if (!parent.ContainsKey(k)) continue;
                var root = Find(k);
                if (!tongues.TryGetValue(root, out var tongue)) tongue = (new Bounds(vertices[i], Vector3.zero), 0, 0);
                tongue.bounds.Encapsulate(vertices[i]);
                tongue.cold += colors[i].b > colors[i].r ? 1 : 0; tongue.count++;
                tongues[root] = tongue;
            }
            Vector3 scale = owner.lossyScale;
            float unit = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z), 1e-4f);
            var fires = new List<(Bounds bounds, int cold, int count)>();
            foreach (var tongue in tongues.Values.OrderByDescending(x => x.bounds.size.y))
            {
                Vector3 root = new Vector3(tongue.bounds.center.x, tongue.bounds.min.y, tongue.bounds.center.z);
                int match = -1;
                for (int f = 0; f < fires.Count && match < 0; f++)
                {
                    var fb = fires[f].bounds;
                    Vector3 fireRoot = new Vector3(fb.center.x, fb.min.y, fb.center.z);
                    Vector2 d = new Vector2(root.x - fireRoot.x, root.z - fireRoot.z);
                    float reach = .03f / unit + .7f * fb.extents.x;
                    if (d.magnitude < reach && Mathf.Abs(root.y - fireRoot.y) < Mathf.Max(.04f / unit, fb.size.y * .3f)) match = f;
                }
                if (match < 0) fires.Add(tongue);
                else { var fire = fires[match]; fire.bounds.Encapsulate(tongue.bounds); fire.cold += tongue.cold; fire.count += tongue.count; fires[match] = fire; }
            }
            foreach (var fire in fires)
            {
                float height = fire.bounds.size.y * Mathf.Abs(scale.y);
                float radius = Mathf.Max(fire.bounds.size.x * Mathf.Abs(scale.x), fire.bounds.size.z * Mathf.Abs(scale.z)) * .5f;
                if (height < .02f) continue;
                into.Add(new Flame
                {
                    owner = owner,
                    localBase = new Vector3(fire.bounds.center.x, fire.bounds.min.y, fire.bounds.center.z),
                    height = height,
                    radius = radius,
                    cold = fire.cold * 2 > fire.count,
                    held = owner.GetComponentInParent<Camera>() != null,
                    kind = owner.GetComponentInParent<Camera>() != null ? FireKind.Torch : height < .12f ? FireKind.Candle : height < .55f && radius < .13f ? FireKind.Torch : FireKind.Brazier,
                });
            }
        }

        static bool IsFlame(Color32 c) => c.a >= FlameKind - 4 && c.a <= FlameKind + 4;

        // ------------------------------------------------------------------ emitters

        GameObject Emit(Flame f, Material mFlame, Material mEmber, Material mSmoke, int seed)
        {
            var root = new GameObject("Fire_" + f.kind + (f.cold ? "_Cold" : ""));
            root.transform.SetParent(f.owner, false);
            root.transform.localPosition = f.localBase;
            root.transform.rotation = Quaternion.identity;
            Vector3 s = f.owner.lossyScale;
            root.transform.localScale = new Vector3(1f / Mathf.Max(Mathf.Abs(s.x), 1e-4f), 1f / Mathf.Max(Mathf.Abs(s.y), 1e-4f), 1f / Mathf.Max(Mathf.Abs(s.z), 1e-4f));

            Color core = f.cold ? new Color(.82f, .93f, 1f) : new Color(1f, .9f, .49f);
            Color mid = f.cold ? new Color(.47f, .75f, 1f) : new Color(1f, .58f, .13f);
            Color edge = f.cold ? new Color(.2f, .42f, .9f) : new Color(.86f, .27f, .06f);
            float h = f.height, r = Mathf.Max(f.radius, .01f);
            bool candle = f.kind == FireKind.Candle, brazier = f.kind == FireKind.Brazier, held = f.held;
            // The held torch's flame is small and moves with the view: size and speed from a torch-sized flame, a
            // little more of them, so they read at arm's length before the walk carries the eye past them.
            if (held) h = Mathf.Max(h, .3f);

            // Flame shards: faceted flakes that break off the upper tongues, rise, tumble and shrink to nothing,
            // stepping white-gold -> orange -> ember red (fixed-colour gradient: no soft blends).
            var shards = System(root.transform, "Flame_Shards", mFlame, Shard, seed, held);
            // Born at the root of the fire (owner, 30 Nov): they rise slowly through and out of the tongues.
            shards.transform.localPosition = Vector3.up * h * .08f;
            var main = shards.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(candle ? .25f : .9f, candle ? .4f : 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(h * .55f, h * 1.05f);
            main.startSize = new ParticleSystem.MinMaxCurve(Mathf.Clamp(h * .1f, .006f, .07f), Mathf.Clamp(h * .18f, .01f, .11f));
            main.startRotation3D = true;
            main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.maxParticles = 40;
            var emission = shards.emission; emission.rateOverTime = candle ? 2.5f : brazier ? 8f : held ? 5f : 3.5f;
            Cone(shards, r * .85f, 16f);
            Steps(shards, new[] { (core, 0f), (mid, .3f), (edge, .7f) });
            Shrink(shards, 1f, .75f, 0f);
            var spin = shards.rotationOverLifetime; spin.enabled = true; spin.separateAxes = true;
            spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
            var noise = shards.noise; noise.enabled = true; noise.strength = h * .12f; noise.frequency = 1.4f; noise.scrollSpeed = .6f; noise.octaveCount = 1;

            if (!candle)
            {
                // Ember cubes: a few pixels of hot iron that drift high above the fire on the draught.
                var embers = System(root.transform, "Flame_Embers", mEmber, Cube, seed + 100, held);
                embers.transform.localPosition = Vector3.up * h * .08f;
                main = embers.main;
                main.startLifetime = held ? new ParticleSystem.MinMaxCurve(.8f, 1.4f) : new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(.18f, brazier ? .45f : .35f);
                main.startSize = new ParticleSystem.MinMaxCurve(.009f, .017f);
                main.gravityModifier = -.05f;
                main.startRotation3D = true;
                main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                main.maxParticles = 40;
                emission = embers.emission; emission.rateOverTime = brazier ? 1.6f : held ? 1.4f : .7f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(.5f, (short)1, (short)(brazier ? 3 : 2), 1, brazier ? 1.8f : 3f) });
                Cone(embers, r * .8f, 18f);
                Steps(embers, new[] { (core, 0f), (mid, .15f), (edge, .55f) });
                Shrink(embers, 1f, .9f, 0f);
                spin = embers.rotationOverLifetime; spin.enabled = true; spin.separateAxes = true;
                spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
                noise = embers.noise; noise.enabled = true; noise.strength = .22f; noise.frequency = .7f; noise.scrollSpeed = .25f; noise.octaveCount = 1;
            }

            if (!candle && !held && mSmoke != null)
            {
                // Smoke: dark faceted puffs that swell, turn and dither away above the flame.
                var smoke = System(root.transform, "Flame_Smoke", mSmoke, Puff, seed + 200, false);
                smoke.transform.localPosition = Vector3.up * h * 1.05f;
                main = smoke.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.2f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(.22f, .38f);
                main.startSize = new ParticleSystem.MinMaxCurve(brazier ? .06f : .04f, brazier ? .1f : .06f);
                main.startRotation3D = true;
                main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                main.startColor = new Color(.62f, .6f, .57f, 1f);
                main.maxParticles = 16;
                emission = smoke.emission; emission.rateOverTime = brazier ? 2.2f : .9f;
                Cone(smoke, r * .3f, 6f);
                var fade = smoke.colorOverLifetime; fade.enabled = true;
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(.75f, .75f, .8f), 1) },
                    new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.4f, .15f), new GradientAlphaKey(.2f, .55f), new GradientAlphaKey(0, 1) });
                fade.color = g;
                var size = smoke.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, .5f, 1, 2.8f));
                spin = smoke.rotationOverLifetime; spin.enabled = true; spin.separateAxes = true;
                spin.x = spin.y = spin.z = new ParticleSystem.MinMaxCurve(-.6f, .6f);
                noise = smoke.noise; noise.enabled = true; noise.strength = .14f; noise.frequency = .5f; noise.scrollSpeed = .25f; noise.octaveCount = 1;
            }
            return root;
        }

        ParticleSystem Dust(Material material)
        {
            var go = new GameObject("Crypt_DustMotes");
            go.transform.SetParent(transform, false);
            var cam = Camera.main;
            if (cam != null) go.transform.position = cam.transform.position;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.duration = 5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(7f, 10f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(.009f, .015f);
            main.maxParticles = 1800;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = ps.emission; emission.rateOverTime = 150f; // owner: 480 was too much dust
            var shape = ps.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(12f, 5f, 12f); shape.position = new Vector3(0, .8f, 0);
            var velocity = ps.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = velocity.y = velocity.z = new ParticleSystem.MinMaxCurve(-.03f, .03f);
            var noise = ps.noise; noise.enabled = true; noise.strength = .03f; noise.frequency = .35f; noise.scrollSpeed = .05f; noise.octaveCount = 1;
            var fade = ps.colorOverLifetime; fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .27f), new GradientAlphaKey(1, .75f), new GradientAlphaKey(0, 1) });
            fade.color = g;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.minParticleSize = .0012f; renderer.maxParticleSize = .0055f;
            ps.Play();
            return ps;
        }

        static ParticleSystem System(Transform parent, string name, Material material, Mesh mesh, int seed, bool attached)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false; ps.randomSeed = (uint)seed;
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.duration = 1f;
            // Room fires simulate in the world; the held torch keeps its sparks with it, otherwise every step and
            // every bob of the hand leaves them behind the camera.
            main.simulationSpace = attached ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            main.cullingMode = ParticleSystemCullingMode.PauseAndCatchup;
            main.startColor = Color.white;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = mesh;
            renderer.enableGPUInstancing = false; // the shader has no particle instancing setup
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ps.Play();
            return ps;
        }

        static void Cone(ParticleSystem ps, float radius, float angle)
        {
            var shape = ps.shape; shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.radius = Mathf.Max(radius, .002f); shape.angle = angle;
            shape.rotation = new Vector3(-90, 0, 0); // cone axis up
        }

        static void Steps(ParticleSystem ps, (Color colour, float time)[] steps)
        {
            var g = new Gradient { mode = GradientMode.Fixed };
            var keys = new GradientColorKey[steps.Length];
            for (int i = 0; i < steps.Length; i++) keys[i] = new GradientColorKey(steps[i].colour, i + 1 < steps.Length ? steps[i + 1].time : 1f);
            g.SetKeys(keys, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            var col = ps.colorOverLifetime; col.enabled = true; col.color = g;
        }

        static void Shrink(ParticleSystem ps, float a, float b, float c)
        {
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, a), new Keyframe(.5f, b), new Keyframe(1, c)));
        }

        // ------------------------------------------------------------------ faceted meshes (split vertices, flat normals)

        static Mesh Shard => _shard != null ? _shard : _shard = Faceted("CryptShard", new[]
        {
            new Vector3(0, .5f, 0), new Vector3(.22f, 0, 0), new Vector3(0, 0, .16f), new Vector3(-.2f, 0, 0), new Vector3(0, 0, -.18f), new Vector3(0, -.32f, 0)
        }, new[] { 0,2,1, 0,3,2, 0,4,3, 0,1,4, 5,1,2, 5,2,3, 5,3,4, 5,4,1 });

        static Mesh Cube => _cube != null ? _cube : _cube = Faceted("CryptCube", new[]
        {
            new Vector3(-.5f,-.5f,-.5f), new Vector3(.5f,-.5f,-.5f), new Vector3(.5f,.5f,-.5f), new Vector3(-.5f,.5f,-.5f),
            new Vector3(-.5f,-.5f,.5f), new Vector3(.5f,-.5f,.5f), new Vector3(.5f,.5f,.5f), new Vector3(-.5f,.5f,.5f)
        }, new[] { 0,2,1, 0,3,2, 4,5,6, 4,6,7, 0,1,5, 0,5,4, 3,6,2, 3,7,6, 0,4,7, 0,7,3, 1,2,6, 1,6,5 });

        static Mesh Puff
        {
            get
            {
                if (_puff != null) return _puff;
                float t = (1f + Mathf.Sqrt(5f)) / 2f;
                var v = new[]
                {
                    new Vector3(-1,t,0), new Vector3(1,t,0), new Vector3(-1,-t,0), new Vector3(1,-t,0),
                    new Vector3(0,-1,t), new Vector3(0,1,t), new Vector3(0,-1,-t), new Vector3(0,1,-t),
                    new Vector3(t,0,-1), new Vector3(t,0,1), new Vector3(-t,0,-1), new Vector3(-t,0,1)
                };
                for (int i = 0; i < v.Length; i++) v[i] = v[i].normalized * .5f;
                return _puff = Faceted("CryptPuff", v, new[]
                {
                    0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                    3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
                });
            }
        }

        static Mesh Faceted(string name, Vector3[] points, int[] triangles)
        {
            var vertices = new Vector3[triangles.Length];
            var normals = new Vector3[triangles.Length];
            var indices = new int[triangles.Length];
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = points[triangles[i]], b = points[triangles[i + 1]], c = points[triangles[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                // Wind every face outward from the centre so Cull Back keeps the outside.
                if (Vector3.Dot(n, (a + b + c) / 3f) < 0) { var tmp = b; b = c; c = tmp; n = -n; }
                vertices[i] = a; vertices[i + 1] = b; vertices[i + 2] = c;
                normals[i] = normals[i + 1] = normals[i + 2] = n;
                indices[i] = i; indices[i + 1] = i + 1; indices[i + 2] = i + 2;
            }
            var mesh = new Mesh { name = name, vertices = vertices, normals = normals, triangles = indices };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
