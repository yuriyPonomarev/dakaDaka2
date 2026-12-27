using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.Art
{
    /// <summary>Keeps a camera near a body impact clear of nested flames and oversized live coals.</summary>
    [DisallowMultipleComponent]
    public sealed class EmberKeeperImpactVisibility : MonoBehaviour
    {
        private const float OuterRadius = 1.15f; // the authored sphere is 2.3 m across
        private const float CoalRestRadius = .045f * 1.3f; // fireball.py: largest authored shard vertex
        private const float CoalNearDepth = .40f, CoalFarDepth = .60f;
        private const float CoalFadeDiameter = .10f, CoalHideDiameter = .19f; // fraction of viewport height
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Surface = Shader.PropertyToID("_Surface");
        private readonly List<Slot> slots = new();
        private readonly List<Transform> coalBones = new();
        private readonly Stack<(float flames, float coals)> cameras = new(4);
        private CoalSlot coalSlot;
        private bool saved;
        private float applied = 1f;

        private sealed class Slot
        {
            public Renderer renderer;
            public Material material;
            public int index;
            public readonly MaterialPropertyBlock original = new(), working = new();
            public Color color;

            public void Capture()
            {
                renderer.GetPropertyBlock(original, index);
                if (original.isEmpty) renderer.GetPropertyBlock(working);
                else renderer.GetPropertyBlock(working, index);
                color = working.HasColor(BaseColor) ? working.GetColor(BaseColor) : material.GetColor(BaseColor);
            }

            public void Apply(float opacity)
            {
                if (opacity == 1f)
                {
                    renderer.SetPropertyBlock(original.isEmpty ? null : original, index);
                    return;
                }
                Color tint = color;
                tint.a *= opacity;
                working.SetColor(BaseColor, tint);
                renderer.SetPropertyBlock(working, index);
            }
        }

        private sealed class CoalSlot
        {
            private readonly Slot slot;
            private readonly Material transparent;
            private readonly List<Material> materials;
            private float applied = 1f;

            public CoalSlot(Slot slot, int materialCount)
            {
                this.slot = slot;
                materials = new List<Material>(materialCount);
                transparent = new Material(slot.material) { hideFlags = HideFlags.HideAndDontSave };
                transparent.SetFloat(Surface, 1f);
                transparent.SetFloat("_Blend", 0f);
                transparent.SetFloat("_ZWrite", 0f);
                transparent.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                transparent.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                transparent.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                transparent.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                // Lit Speckle reads _Surface for its output alpha. Keep the authored
                // emissive keywords so a packaged build can use the existing variant.
                transparent.SetOverrideTag("RenderType", "Transparent");
                transparent.renderQueue = (int)RenderQueue.Transparent;
                transparent.SetShaderPassEnabled("ShadowCaster", false);
                transparent.SetShaderPassEnabled("DepthOnly", false);
                transparent.SetShaderPassEnabled("DepthNormals", false);
                transparent.SetShaderPassEnabled("MotionVectors", false);
                transparent.SetShaderPassEnabled("XRMotionVectors", false);
            }

            public void Apply(float opacity)
            {
                if (!slot.renderer || applied == opacity) return;
                if (applied == 1f || opacity == 1f)
                {
                    slot.renderer.GetSharedMaterials(materials);
                    if (applied == 1f)
                    {
                        if (slot.index >= materials.Count || materials[slot.index] != slot.material) return;
                        slot.Capture();
                    }
                    if (slot.index < materials.Count)
                    {
                        materials[slot.index] = opacity == 1f ? slot.material : transparent;
                        slot.renderer.SetSharedMaterials(materials);
                    }
                }
                slot.Apply(opacity);
                applied = opacity;
            }

            public void Release()
            {
                Apply(1f);
                if (Application.isPlaying) Destroy(transparent);
                else DestroyImmediate(transparent);
            }
        }

        private void Awake()
        {
            // Burst has already hidden the separate ground mesh on a body contact.
            foreach (var renderer in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled) continue;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var mat = materials[i];
                    if (!mat || !mat.HasProperty(Surface) || !mat.HasProperty(BaseColor)) continue;
                    if (mat.GetFloat(Surface) > .5f)
                        slots.Add(new Slot { renderer = renderer, material = mat, index = i });
                    else if (coalSlot == null && mat.name == "LiveCoal")
                    {
                        // The air mesh shares this one slot between every other Ember_ shard and the flight core.
                        // This component only runs on body impact; the sparks and ground fire have other slots.
                        coalSlot = new CoalSlot(new Slot { renderer = renderer, material = mat, index = i }, materials.Length);
                        foreach (var bone in renderer.bones)
                        {
                            if (!bone) continue;
                            string name = bone.name;
                            if (name.Length == 8 && name.StartsWith("Ember_", System.StringComparison.Ordinal)
                                && name[7] is '0' or '2' or '4' or '6' or '8') coalBones.Add(bone);
                        }
                    }
                }
            }
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            RenderPipelineManager.endCameraRendering += EndCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.endCameraRendering -= EndCamera;
            SetOpacity(1f);
            coalSlot?.Apply(1f);
            cameras.Clear();
            saved = false;
        }

        private void OnDestroy() => coalSlot?.Release();

        private void BeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!camera) return;
            Vector3 eye = camera.cameraToWorldMatrix.GetColumn(3);
            float distance = Vector3.Distance(eye, transform.position);
            float opacity = Mathf.SmoothStep(0.06f, 1f, Mathf.InverseLerp(0.5f, OuterRadius, distance));
            float coalOpacity = CoalOpacity(camera, distance);
            cameras.Push((opacity, coalOpacity));
            SetOpacity(opacity);
            coalSlot?.Apply(coalOpacity);
        }

        private void EndCamera(ScriptableRenderContext context, Camera camera)
        {
            if (cameras.Count == 0) return;
            cameras.Pop();
            var state = cameras.Count > 0 ? cameras.Peek() : (flames: 1f, coals: 1f);
            SetOpacity(state.flames);
            coalSlot?.Apply(state.coals);
            if (cameras.Count == 0) saved = false;
        }

        private float CoalOpacity(Camera camera, float bodyDistance)
        {
            if (coalSlot == null || bodyDistance >= OuterRadius || camera.orthographic
                || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.VR)) return 1f;
            Matrix4x4 view = camera.worldToCameraMatrix, projection = camera.projectionMatrix;
            float near = camera.nearClipPlane;
            float reduction = 0f;
            foreach (var coal in coalBones)
            {
                if (!coal) continue;
                Vector3 scale = coal.lossyScale;
                float radius = CoalRestRadius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                Vector3 center = view.MultiplyPoint3x4(coal.position);
                float depth = -center.z;
                if (radius < .001f || depth + radius <= near || depth - radius >= CoalFarDepth) continue;
                // Project the sphere conservatively at its near edge so clipped shards still fade.
                Vector4 screen = projection * new Vector4(center.x, center.y, center.z, 1f);
                float xExtent = radius * Mathf.Abs(projection.m00), yExtent = radius * Mathf.Abs(projection.m11);
                float front = Mathf.Max(near, depth - radius);
                float extentDepth = Mathf.Max(near, depth + radius);
                if (Mathf.Abs(screen.x) > extentDepth + xExtent || Mathf.Abs(screen.y) > extentDepth + yExtent) continue;
                float large = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CoalFadeDiameter, CoalHideDiameter, yExtent / front));
                float close = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CoalNearDepth, CoalFarDepth, depth - radius));
                reduction = Mathf.Max(reduction, large * close);
            }
            // LiveCoal is a single opaque submesh in the non-readable imported skin. Fade only its
            // local material for this camera while a near shard obscures the view.
            return 1f - reduction;
        }

        private void SetOpacity(float opacity)
        {
            if (applied == opacity) return;
            foreach (var slot in slots)
            {
                if (!slot.renderer) continue;
                if (!saved) slot.Capture();
                slot.Apply(opacity);
            }
            saved = true;
            applied = opacity;
        }
    }
}
