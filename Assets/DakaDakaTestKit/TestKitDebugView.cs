#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Emberdelve.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DakaDaka.TestKit
{
    public enum TestKitRender { Normal, Wireframe, ShadedWireframe, Untextured, LightingOnly, Overdraw }
    public enum TestKitColliders { Off, Level, Bodies, Triggers, All }

    /// <summary>
    /// Debug mode: how the frame is drawn and where the colliders are. Wireframe, lighting-only and overdraw go
    /// through the render pipeline's own runtime debugger; the untextured view swaps every material for one plain
    /// grey, because the project's own shaders do not take part in the pipeline's material debug views. Colliders
    /// are drawn as wire shapes and can be switched off one by one under the crosshair.
    /// </summary>
    public sealed class TestKitDebugView
    {
        public bool Active { get; private set; }
        public TestKitRender Render { get; private set; }
        public TestKitColliders Colliders { get; private set; }
        public bool SeeThrough { get; private set; }
        public string Target { get; private set; } = "";
        public int DisabledCount => disabled.Count;

        private readonly Dictionary<Renderer, Material[]> swapped = new Dictionary<Renderer, Material[]>();
        private Material clay;
        private float swapRefreshAt, scanAt, targetAt;
        private readonly Collider[] buffer = new Collider[2048];
        private int found;
        private readonly List<Collider> disabled = new List<Collider>();

        public void SetActive(bool on)
        {
            Active = on;
            if (on) return;
            SetRender(TestKitRender.Normal);
            Colliders = TestKitColliders.Off;
            RestoreColliders();
            Target = "";
        }

        public string CycleRender()
        {
            int count = Enum.GetValues(typeof(TestKitRender)).Length;
            return SetRender((TestKitRender)(((int)Render + 1) % count));
        }

        public string SetRender(TestKitRender mode)
        {
            // back to a clean state first
            RestoreMaterials();
            UniversalRenderPipelineDebugDisplaySettings settings = null;
            try { settings = UniversalRenderPipelineDebugDisplaySettings.Instance; } catch (Exception) { }
            if (settings != null)
            {
                settings.renderingSettings.wireframeMode = DebugWireframeMode.None;
                settings.renderingSettings.overdrawMode = default;
                settings.lightingSettings.lightingDebugMode = default;
            }
            Render = mode;
            switch (mode)
            {
                case TestKitRender.Wireframe:
                    if (settings == null) { Render = TestKitRender.Normal; return "Отладчик рендера недоступен в этой сборке"; }
                    settings.renderingSettings.wireframeMode = DebugWireframeMode.Wireframe;
                    return "Рендер: только каркас";
                case TestKitRender.ShadedWireframe:
                    if (settings == null) { Render = TestKitRender.Normal; return "Отладчик рендера недоступен в этой сборке"; }
                    settings.renderingSettings.wireframeMode = DebugWireframeMode.ShadedWireframe;
                    return "Рендер: каркас поверх картинки";
                case TestKitRender.Untextured:
                    swapRefreshAt = 0f;
                    return "Рендер: без текстур (один серый материал)";
                case TestKitRender.LightingOnly:
                    if (settings == null || !Enum.TryParse("LightingWithoutNormalMaps", out DebugLightingMode lighting)) { Render = TestKitRender.Normal; return "Режим «только свет» недоступен"; }
                    settings.lightingSettings.lightingDebugMode = lighting;
                    return "Рендер: только свет (работает на материалах URP)";
                case TestKitRender.Overdraw:
                    if (settings == null || !Enum.TryParse("All", out DebugOverdrawMode overdraw)) { Render = TestKitRender.Normal; return "Режим перерисовки недоступен"; }
                    settings.renderingSettings.overdrawMode = overdraw;
                    return "Рендер: перерисовка";
                default:
                    return "Рендер: обычный";
            }
        }

        public string CycleColliders()
        {
            int count = Enum.GetValues(typeof(TestKitColliders)).Length;
            Colliders = (TestKitColliders)(((int)Colliders + 1) % count);
            scanAt = 0f;
            switch (Colliders)
            {
                case TestKitColliders.Level: return "Коллайдеры: уровень";
                case TestKitColliders.Bodies: return "Коллайдеры: игроки, монстры, зоны попадания";
                case TestKitColliders.Triggers: return "Коллайдеры: триггеры и интерактив";
                case TestKitColliders.All: return "Коллайдеры: все";
                default: return "Коллайдеры: скрыты";
            }
        }

        public string ToggleSeeThrough() { SeeThrough = !SeeThrough; return SeeThrough ? "Коллайдеры видны сквозь стены" : "Коллайдеры скрываются за стенами"; }

        /// <summary>Switches the collider under the crosshair off (or back on if it was switched off here).</summary>
        public string ToggleTargetCollider(Camera view)
        {
            if (Emberdelve.App.SliceLauncher.Presented)
                return "В рейде доступен просмотр физических тел без изменения коллайдеров";
            if (view == null) return "Нет камеры";
            Ray ray = new Ray(view.transform.position, view.transform.forward);
            if (!Physics.Raycast(ray, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Collide)) return "Под прицелом нет коллайдера";
            hit.collider.enabled = false;
            disabled.Add(hit.collider);
            return "Коллайдер выключен: " + hit.collider.name + " (Shift+F11 — вернуть все)";
        }

        public string RestoreColliders()
        {
            int n = 0;
            foreach (Collider c in disabled) if (c != null) { c.enabled = true; n++; }
            disabled.Clear();
            return "Коллайдеры возвращены: " + n;
        }

        private void RestoreMaterials()
        {
            foreach (KeyValuePair<Renderer, Material[]> kv in swapped)
                if (kv.Key != null) kv.Key.sharedMaterials = kv.Value;
            swapped.Clear();
        }

        private void SwapMaterials()
        {
            if (clay == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null) return;
                clay = new Material(lit) { name = "TestKit clay", hideFlags = HideFlags.HideAndDontSave };
                clay.SetColor("_BaseColor", new Color(0.62f, 0.62f, 0.6f));
                clay.SetFloat("_Smoothness", 0.1f);
            }
            foreach (Renderer r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer || swapped.ContainsKey(r)) continue;
                Material[] original = r.sharedMaterials;
                if (original == null || original.Length == 0) continue;
                var plain = new Material[original.Length];
                for (int i = 0; i < plain.Length; i++) plain[i] = clay;
                swapped[r] = original;
                r.sharedMaterials = plain;
            }
        }

        private static Color ColourOf(Collider c, int level, int player, int enemy)
        {
            if (c.isTrigger) return new Color(1f, 0.9f, 0.2f, 0.9f);
            int layer = c.gameObject.layer;
            if (layer == level) return new Color(0.3f, 1f, 0.45f, 0.75f);
            if (layer == player) return new Color(0.3f, 0.85f, 1f, 0.95f);
            if (layer == enemy) return new Color(1f, 0.35f, 0.3f, 0.95f);
            return new Color(1f, 1f, 1f, 0.8f);
        }

        public void Tick(Camera view)
        {
            if (!Active) return;
            float now = Time.unscaledTime;
            if (Render == TestKitRender.Untextured && now >= swapRefreshAt)
            {
                swapRefreshAt = now + 1f;   // objects spawned later are picked up too
                SwapMaterials();
            }
            if (view == null) return;

            var client = Emberdelve.App.SliceLauncher.Presented?.PresentedClient;
            if (client != null)
            {
                if (Colliders == TestKitColliders.Off && now < targetAt) return;
                var em = client.EntityManager;
                using var query = em.CreateEntityQuery(typeof(Unity.Physics.PhysicsWorldSingleton));
                if (!query.TryGetSingleton<Unity.Physics.PhysicsWorldSingleton>(out var physics)) return;
                var world = physics.CollisionWorld;
                var eye = view.transform.position;
                if (now >= targetAt)
                {
                    targetAt = now + .2f;
                    Target = world.CastRay(new Unity.Physics.RaycastInput { Start = eye,
                        End = eye + view.transform.forward * 200, Filter = Unity.Physics.CollisionFilter.Default },
                        out Unity.Physics.RaycastHit target) ? $"{target.Entity}  {target.Fraction * 200:F1} м" : "";
                }
                if (Colliders == TestKitColliders.Off) return;
                foreach (var body in world.Bodies)
                {
                    if (!body.Collider.IsCreated) continue;
                    var bounds = body.CalculateAabb();
                    if (((Vector3)bounds.Center - eye).sqrMagnitude > 1225) continue;
                    var layers = (Emberdelve.Components.CollisionLayers)body.Collider.Value.GetCollisionFilter().BelongsTo;
                    bool actor = (layers & (Emberdelve.Components.CollisionLayers.Body | Emberdelve.Components.CollisionLayers.Hitbox)) != 0;
                    bool trigger = (layers & Emberdelve.Components.CollisionLayers.Interact) != 0;
                    if ((Colliders == TestKitColliders.Level && (actor || trigger)) ||
                        (Colliders == TestKitColliders.Bodies && !actor) ||
                        (Colliders == TestKitColliders.Triggers && !trigger)) continue;
                    TestKitDraw.Box(Matrix4x4.identity,bounds.Center,bounds.Extents,
                        actor ? Color.cyan : trigger ? Color.yellow : Color.green,SeeThrough);
                }
                return;
            }
            if (now >= targetAt)
            {
                targetAt = now + 0.2f;
                Target = Physics.Raycast(view.transform.position, view.transform.forward, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Collide)
                    ? hit.collider.name + "  [" + hit.collider.GetType().Name.Replace("Collider", "") + (hit.collider.isTrigger ? ", триггер" : "") + ", слой "
                      + LayerMask.LayerToName(hit.collider.gameObject.layer) + "]  " + hit.distance.ToString("F1") + " м"
                    : "";
            }

            foreach (Collider c in disabled)
                if (c != null) TestKitDraw.Box(Matrix4x4.identity, c.bounds.center, c.bounds.size, new Color(1f, 0.2f, 1f, 0.9f), true);

            if (Colliders == TestKitColliders.Off) return;
            int level = LayerMask.NameToLayer(GameConfig.LevelLayerName), player = LayerMask.NameToLayer(GameConfig.PlayerLayerName), enemy = LayerMask.NameToLayer(GameConfig.EnemyLayerName);
            if (now >= scanAt)
            {
                scanAt = now + 0.4f;
                found = Physics.OverlapSphereNonAlloc(view.transform.position, 35f, buffer, ~0, QueryTriggerInteraction.Collide);
            }
            for (int i = 0; i < found; i++)
            {
                Collider c = buffer[i];
                if (c == null || !c.enabled || !c.gameObject.activeInHierarchy) continue;
                int layer = c.gameObject.layer;
                bool body = layer == player || layer == enemy || c is CharacterController;
                bool show = Colliders == TestKitColliders.All
                    || (Colliders == TestKitColliders.Level && layer == level && !c.isTrigger)
                    || (Colliders == TestKitColliders.Bodies && body && !c.isTrigger)
                    || (Colliders == TestKitColliders.Triggers && (c.isTrigger || (!body && layer != level)));
                if (!show) continue;
                Color colour = ColourOf(c, level, player, enemy);
                Transform t = c.transform;
                if (c is BoxCollider box) TestKitDraw.Box(t.localToWorldMatrix, box.center, box.size, colour, SeeThrough);
                else if (c is SphereCollider sphere)
                {
                    Vector3 s = t.lossyScale;
                    TestKitDraw.Sphere(t.TransformPoint(sphere.center), sphere.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z))), colour, SeeThrough);
                }
                else if (c is CapsuleCollider capsule)
                {
                    Vector3 s = t.lossyScale;
                    Vector3 axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
                    float along = Mathf.Abs(capsule.direction == 0 ? s.x : capsule.direction == 1 ? s.y : s.z);
                    float across = capsule.direction == 0 ? Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)) : capsule.direction == 1 ? Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z)) : Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
                    float radius = capsule.radius * across;
                    float half = Mathf.Max(0f, capsule.height * along * 0.5f - radius);
                    Vector3 centre = t.TransformPoint(capsule.center), dir = t.TransformDirection(axis);
                    TestKitDraw.Capsule(centre - dir * half, centre + dir * half, radius, colour, SeeThrough);
                }
                else if (c is CharacterController controller)
                {
                    Vector3 centre = t.TransformPoint(controller.center);
                    float half = Mathf.Max(0f, controller.height * 0.5f - controller.radius);
                    TestKitDraw.Capsule(centre - Vector3.up * half, centre + Vector3.up * half, controller.radius, colour, SeeThrough);
                }
                else
                {
                    // mesh and terrain colliders: their bounds, dimmer, so a solid level does not become a cage of lines
                    colour.a *= 0.5f;
                    TestKitDraw.Box(Matrix4x4.identity, c.bounds.center, c.bounds.size, colour, SeeThrough);
                }
            }
        }
    }
}
#endif
