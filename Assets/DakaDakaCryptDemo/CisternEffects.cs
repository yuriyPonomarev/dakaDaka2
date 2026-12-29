using Emberdelve.Core;
using Emberdelve.Flow;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace DakaDaka.CryptDemo
{
    // One instance per effects scene. Run before the HUD so Escape and Inventory go to one owner.
    [DefaultExecutionOrder(-200)]
    public sealed class CisternEffects : MonoBehaviour
    {
        public Renderer masonry;
        public Renderer[] candles;
        public CisternReflection water;
        public Volume grading;
        public Light moon;
        public Shader toneShader;

        public enum Effect { Noise, Normals, Roughness, AO, Shadows, Scatter, Reflection, Caustics, Fresnel, Fog, Bloom, ACES, Contrast, Brightness, WorldStone }

        MaterialPropertyBlock block;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal RunDirector director;
#endif
        internal (Renderer mesh, Vector4 room, Material floor)[] rooms;
        internal Material classicFloor;
        Texture raidDetail;
        bool usingClassicFloor;
        internal Renderer mist;
        CisternPanel panel;
        Bloom bloom;
        Tonemapping tonemap;
        ColorAdjustments colors;
        TonePass tone;
        float fullBloom, fullShadow;
        bool open;
        internal Camera clientCamera;
        CursorLockMode previousLock;
        bool previousCursor, closeRequested;

        internal void SetRooms((Renderer mesh, Vector4 room, Material floor)[] surfaces, Renderer[] wax)
        {
            rooms = surfaces;
            candles = wax;
            if (panel == null) return;
            // A room may be created after the player has selected classic paving.
            usingClassicFloor = !panel.ClassicFloor;
            Apply();
        }

        internal bool ClientMenu(bool available, bool toggle, bool dismiss)
        {
            if (panel == null || !panel.Canvas) return false;
            panel.SetAvailable(available);
            if (closeRequested || !available || dismiss || (toggle && open))
            {
                closeRequested = false;
                Close();
            }
            else if (toggle)
            {
                previousLock = Cursor.lockState;
                previousCursor = Cursor.visible;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                open = true;
                panel.Show(true);
            }
            return open;
        }

        void HideButton()
        {
            if (clientCamera) closeRequested = true;
            else Close();
        }

        void Start()
        {
            block = new MaterialPropertyBlock();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!clientCamera && !director) director = GetComponent<RunDirector>();
#endif
            grading.profile.TryGet(out bloom);
            grading.profile.TryGet(out tonemap);
            if (!grading.profile.TryGet(out colors)) colors = grading.profile.Add<ColorAdjustments>();
            fullBloom = bloom.intensity.value;
            fullShadow = moon.shadowStrength;
            tone = new TonePass(toneShader);
            if (water) mist = water.mist.GetComponent<Renderer>();
            if (classicFloor) raidDetail = classicFloor.GetTexture("_Relief");
            panel = new CisternPanel(transform, Apply, HideButton, water != null, rooms != null);
            if (clientCamera && (Application.isBatchMode || clientCamera.targetTexture))
            {
                panel.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                panel.Canvas.worldCamera = clientCamera;
                panel.Canvas.planeDistance = clientCamera.nearClipPlane+.06f;
            }
            if (clientCamera) panel.Canvas.enabled = false;
            Apply();
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += BeforeCamera;

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            Close();
            panel?.Save();
            if (panel != null && panel.Canvas) panel.Canvas.enabled = false;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) panel?.Save();
        }

        void OnDestroy()
        {
            if (tone != null) CoreUtils.Destroy(tone.material);
        }

        void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            if (tone != null && tone.amount > 0 && tone.amount < 1 && camera == (water ? water.source : clientCamera ? clientCamera : Camera.main))
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(tone);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        void Update()
        {
            if (panel == null || !director) return;
            var keys = Keyboard.current;
            bool toggle = keys != null && keys.jKey.wasPressedThisFrame;
            bool running = director.Player && director.Player.Input && director.State == RunState.Running && director.LocalPlayerState == RunState.Running;
            if (open)
            {
                if (!running || !director.InventoryOpen || toggle || director.Player.Input.PausePressed || director.Player.Input.InventoryPressed)
                    Close();
                return;
            }
            bool available = running && !director.InventoryOpen && !InventoryInputFocus.OwnsEscape
                && director.Player != null && director.Player.Input.GameplayInputEnabled;
            panel.SetAvailable(available);
            if (!available || !toggle) return;
            open = true;
            InventoryInputFocus.Open(this);
            director.SetInventoryOpen(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            panel.Show(true);
        }
#endif

        void Close()
        {
            if (!open) return;
            open = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (director)
            {
                InventoryInputFocus.Close(this);
                if (director.InventoryOpen) director.SetInventoryOpen(false);
            }
            else
#endif
            {
                Cursor.lockState = previousLock;
                Cursor.visible = previousCursor;
            }
            if (panel.Canvas) panel.Show(false);
        }

        void Apply()
        {
            float Level(Effect effect) => panel.Value(effect) / 100f;
            // Keep the underlying scene grade untouched at neutral and when switched off.
            colors.contrast.value = panel.Value(Effect.Contrast);
            colors.contrast.overrideState = colors.contrast.value != 0f;
            // URP exposure uses stops. 100% is the original light level, 50% is one stop down.
            colors.postExposure.Override(Mathf.Log(Level(Effect.Brightness), 2f));
            block.Clear();
            block.SetFloat("_NoiseAmount",Level(Effect.Noise));
            block.SetFloat("_NormalAmount",Level(Effect.Normals));
            block.SetFloat("_RoughnessAmount",Level(Effect.Roughness));
            block.SetFloat("_AOAmount",Level(Effect.AO));
            block.SetFloat("_CausticAmount",Level(Effect.Caustics));
            if (rooms == null) masonry.SetPropertyBlock(block);
            else
            {
                float worldStone = Level(Effect.WorldStone);
                block.SetFloat("_WorldStone",worldStone);
                block.SetTexture("_RaidDetail",raidDetail);
                bool classic = panel.ClassicFloor;
                // Negative radii disable both the demo puddle and its caustics.
                if (classic) block.SetVector("_Spill",new Vector4(0,0,-1,-1));
                foreach (var (mesh, room, floor) in rooms)
                {
                    if (classic != usingClassicFloor)
                    {
                        var slots = mesh.sharedMaterials;
                        slots[1] = classic ? classicFloor : floor;
                        mesh.sharedMaterials = slots;
                    }
                    block.SetVector("_Room",room);
                    // The raid baker uses the same three maps as World_Stone, but boosts
                    // their normal strength. Restore the source scales (1.3 wall, 1 otherwise).
                    // Indexed blocks replace the entire renderer block, including J settings.
                    block.SetFloat("_WorldBumpScale",1f);
                    block.SetFloat("_StoneDetail",1f);
                    mesh.SetPropertyBlock(block); // ceiling
                    block.SetFloat("_StoneDetail",Mathf.Lerp(.5f,1f,worldStone));
                    mesh.SetPropertyBlock(block,1); // floor
                    block.SetFloat("_WorldBumpScale",1.3f);
                    mesh.SetPropertyBlock(block,0); // wall
                }
                usingClassicFloor = classic;
            }
            block.Clear();
            block.SetFloat("_ScatterAmount",Level(Effect.Scatter));
            block.SetFloat("_RimAmount",Level(Effect.Fresnel));
            foreach (var wax in candles) wax.SetPropertyBlock(block);
            if (water) water.SetWater(Level(Effect.Reflection),Level(Effect.Fresnel));
            block.Clear();
            block.SetFloat("_AOAmount",Level(Effect.AO));
            block.SetFloat("_FogAmount",Level(Effect.Fog));
            if (mist) mist.SetPropertyBlock(block);
            moon.shadowStrength = fullShadow * Level(Effect.Shadows);
            moon.shadows = moon.shadowStrength > 0 ? LightShadows.Soft : LightShadows.None;
            bloom.intensity.value = fullBloom * Level(Effect.Bloom);
            tone.amount = Level(Effect.ACES);
            bool hdr = UniversalRenderPipeline.asset.colorGradingMode == ColorGradingMode.HighDynamicRange;
            tonemap.mode.value = tone.amount == 1 || hdr && tone.amount > 0
                ? TonemappingMode.ACES : TonemappingMode.None;
        }

        // TonemappingMode is discrete. Blend the actual URP LUT for intermediate weights,
        // keeping bloom upstream of tone mapping and leaving the renderer asset untouched.
        sealed class TonePass : ScriptableRenderPass
        {
            public readonly Material material;
            public float amount;
            public TonePass(Shader shader)
            {
                material = CoreUtils.CreateEngineMaterial(shader);
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer data)
            {
                var resources = data.Get<UniversalResourceData>();
                var post = data.Get<UniversalPostProcessingData>();
                bool hdr = post.gradingMode == ColorGradingMode.HighDynamicRange;
                var src = hdr ? resources.internalColorLut : resources.cameraColor;
                if (!src.IsValid()) return;
                var desc = graph.GetTextureDesc(src);
                desc.name = "Cistern ACES mix";
                desc.clearBuffer = false;
                var dst = graph.CreateTexture(desc);
                material.SetFloat("_Amount",amount);
                material.SetFloat("_LutSize",hdr ? post.lutSize : 0);
                graph.AddBlitPass(new RenderGraphUtils.BlitMaterialParameters(src,dst,material,0),passName:desc.name);
                if (hdr) resources.internalColorLut = dst;
                else resources.cameraColor = dst;
            }
        }
    }
}
