using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DakaDaka.CryptDemo
{
    [DefaultExecutionOrder(9000)]
    public sealed class CisternReflection : MonoBehaviour
    {
        public Camera source;
        public Transform mist;
        // Coplanar pools share a single pass. Standalone scenes use the local quad.
        internal Renderer[] pools;
        readonly Plane[] frustum = new Plane[6];
        Camera mirror;
        Vector3 lastEye;
        Quaternion lastRotation;
        double nextRefresh;
        bool captured;
        int levelMask;
        float lastFov, lastAspect;
        RenderTexture target;
        MaterialPropertyBlock block;

        void OnEnable()
        {
            captured = false;
            levelMask = LayerMask.GetMask(Emberdelve.Core.GameConfig.LevelLayerName);
            pools ??= new[] { GetComponent<Renderer>() };
            mirror = new GameObject("Cistern • reflected view", typeof(Camera)).GetComponent<Camera>();
            mirror.transform.SetParent(transform, false);
            mirror.enabled = false;
            mirror.clearFlags = CameraClearFlags.SolidColor;
            mirror.backgroundColor = source.backgroundColor;
            mirror.nearClipPlane = .03f;
            mirror.farClipPlane = source.farClipPlane;
            mirror.cullingMask = source.cullingMask & ~(1 << gameObject.layer);
            mirror.depth = source.depth - 10;
            mirror.allowMSAA = false;
            var data = mirror.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.renderShadows = true;
            target = new RenderTexture(768, 432, 24, RenderTextureFormat.ARGBHalf)
                { name = "Cistern • planar HDR", wrapMode = TextureWrapMode.Clamp };
            mirror.targetTexture = target;
            block = new MaterialPropertyBlock();
            block.SetTexture("_Mirror", target);
        }

        float reflectivity = 1;
        public void SetWater(float reflection, float rim)
        {
            reflectivity = reflection;
            block.SetFloat("_MirrorAmount", captured ? reflection : 0);
            block.SetFloat("_RimAmount", rim);
            foreach (var pool in pools) pool.SetPropertyBlock(block);
        }

        void HideReflection()
        {
            mirror.enabled = false;
            if (!captured) return;
            captured = false;
            block.SetFloat("_MirrorAmount", 0);
            foreach (var pool in pools) pool.SetPropertyBlock(block);
        }

        void LateUpdate()
        {
            if (!source || !source.isActiveAndEnabled)
            {
                HideReflection();
                return;
            }
            var t = source.transform;
            // BodyFirstPersonView hides all renderers parented to the player camera.
            mist.SetPositionAndRotation(t.position + t.forward, t.rotation);
            var p = t.position;
            float y = transform.position.y;
            if (reflectivity <= 0 || p.y <= y || !InView(p))
            {
                HideReflection();
                return;
            }

            // The shader reprojects world positions through the matrix of the last image.
            // Reuse it during small turns, but track translation, zoom and quick turns immediately.
            double now = Time.unscaledTimeAsDouble;
            if (captured && now < nextRefresh && (p-lastEye).sqrMagnitude < .075f*.075f &&
                Quaternion.Angle(t.rotation,lastRotation) < 3f && lastFov == source.fieldOfView &&
                lastAspect == source.aspect)
            {
                mirror.enabled = false;
                return;
            }
            lastEye = p;
            lastRotation = t.rotation;
            lastFov = source.fieldOfView;
            lastAspect = source.aspect;
            nextRefresh = now + 1.0/24;
            captured = mirror.enabled = true;
            p.y = 2 * y - p.y;
            // Flipping the reflected up vector keeps the camera right-handed. Reproject
            // water fragments with this camera's matrix instead of changing GL culling.
            var rot = Quaternion.LookRotation(Vector3.Reflect(t.forward, Vector3.up),
                -Vector3.Reflect(t.up, Vector3.up));
            mirror.transform.SetPositionAndRotation(p, rot);
            var view = mirror.worldToCameraMatrix;
            var normal = view.MultiplyVector(Vector3.up);
            var point = view.MultiplyPoint(transform.position);
            // Extra border for reprojection and the animated ripple offset at screen edges.
            var projection = source.projectionMatrix;
            projection.m00 *= .89f;
            projection.m11 *= .89f;
            mirror.projectionMatrix = projection;
            mirror.projectionMatrix = mirror.CalculateObliqueMatrix(
                new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, point)));
            block.SetFloat("_MirrorAmount", reflectivity);
            block.SetMatrix("_MirrorVP", mirror.projectionMatrix * view);
            foreach (var pool in pools) pool.SetPropertyBlock(block);
        }

        bool InView(Vector3 eye)
        {
            GeometryUtility.CalculateFrustumPlanes(source,frustum);
            foreach (var pool in pools)
            {
                Bounds bounds = pool.bounds;
                float distance = bounds.SqrDistance(eye);
                if (distance >= 25*25 || !GeometryUtility.TestPlanesAABB(frustum,bounds)) continue;
                // The wide frustum can see the water quad through solid bookshelves. Only
                // skip a distant pool when level geometry hides its centre and all four sides.
                // Balcony rail colliders are solid even where the player sees through the slats.
                // Only trust the level linecasts on the same storey as the water.
                if (distance < 4*4 || eye.y - bounds.center.y > 2.5f) return true;
                var c = bounds.center + .025f*Vector3.up;
                var x = Vector3.right * (bounds.extents.x*.8f);
                var z = Vector3.forward * (bounds.extents.z*.8f);
                bool Clear(Vector3 point) => !Physics.Linecast(eye,point,levelMask,QueryTriggerInteraction.Ignore);
                if (Clear(c) || Clear(c+x) || Clear(c-x) || Clear(c+z) || Clear(c-z)) return true;
            }
            return false;
        }

        void OnDisable()
        {
            if (mirror)
            {
                mirror.enabled = false;
                mirror.targetTexture = null;
                Destroy(mirror.gameObject);
            }
            if (target) { target.Release(); Destroy(target); }
        }
    }
}
