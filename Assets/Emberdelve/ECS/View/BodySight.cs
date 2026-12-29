using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberdelve.Player
{
    /// <summary>
    /// Whether anything that draws the world can see a body: every camera that rendered in the last frames, a review's own camera
    /// included. A raid poses fifteen rivals of whom at most two or three are in the player's sight; the rest stand behind walls
    /// (22 Dec 2026: 0-2 of 15 seen at the four measured places). <see cref="RemoteWeaponPresentation"/> poses those less often.
    /// Errs towards "seen": without a camera or a graphics device, through anything thinner than <see cref="Solid"/> (bars, a
    /// grate, a door leaf) and through everything outside the level's own layer.
    /// </summary>
    public static class BodySight
    {
        /// <summary>Off: every body is posed every frame (reviews that read the bones of a body no camera shows).</summary>
        public static bool Enabled = true;
        /// <summary>Radius round the middle of a body that holds its weapon and the camera's own step since its last frame, m.</summary>
        public const float Reach = 2f;
        /// <summary>Stone this thick along the line of sight hides what is behind it, m.</summary>
        public const float Solid = .3f;
        private const int Layers = 4;

        private sealed class Viewer
        {
            public Camera Camera;
            public int Drew, Ready = -1;
            public Vector3 Eye;
            public readonly Plane[] Planes = new Plane[6];
        }

        private static readonly List<Viewer> Viewers = new List<Viewer>();
        private static int _mask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Watch()
        {
            Viewers.Clear();
            _mask = 0;
            RenderPipelineManager.beginCameraRendering -= Drew;
            RenderPipelineManager.beginCameraRendering += Drew;
        }

        // A return to a UI-only lobby may never render another world camera.
        // Remove this client's viewer without disturbing another local client.
        internal static void Release(Camera camera)
        {
            for (int i = Viewers.Count - 1; i >= 0; --i)
                if (ReferenceEquals(Viewers[i].Camera, camera) || Viewers[i].Camera == null)
                    Viewers.RemoveAt(i);
        }

        private static void Drew(ScriptableRenderContext context, Camera camera)
        {
            // ECS raids and the lobby can render without ever calling Knows.
            // Retire old cameras independently of the classic body's queries.
            int frame = Time.frameCount;
            bool known = false;
            for (int i = Viewers.Count - 1; i >= 0; --i)
            {
                var viewer = Viewers[i];
                if (viewer.Camera == camera) { viewer.Drew = frame; known = true; }
                else if (viewer.Camera == null || frame-viewer.Drew > 2) Viewers.RemoveAt(i);
            }
            if (!known) Viewers.Add(new Viewer { Camera = camera, Drew = frame });
        }

        /// <summary>True while cameras draw, so that <see cref="InView"/> can tell a body nobody sees.</summary>
        public static bool Knows
        {
            get
            {
                if (!Enabled || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return false;
                for (int i = Viewers.Count - 1; i >= 0; i--)
                    if (Viewers[i].Camera == null || Time.frameCount - Viewers[i].Drew > 2) Viewers.RemoveAt(i);
                return Viewers.Count > 0;
            }
        }

        /// <summary>A body standing at <paramref name="feet"/> is inside some camera's view, walls ignored; how far the nearest camera is.</summary>
        public static bool InView(Vector3 feet, out float distance)
        {
            bool inside = false;
            distance = float.PositiveInfinity;
            foreach (Viewer viewer in Viewers)
            {
                Prepare(viewer);
                Vector3 middle = feet + Vector3.up;
                distance = Mathf.Min(distance, Vector3.Distance(viewer.Eye, middle));
                inside |= Holds(viewer, middle);
            }
            return inside;
        }

        /// <summary>Some camera whose view holds the body has a clear line to a part of it.</summary>
        public static bool Clear(Vector3 feet)
        {
            foreach (Viewer viewer in Viewers)
            {
                Prepare(viewer);
                if (!Holds(viewer, feet + Vector3.up)) continue;
                Vector3 side = Vector3.Cross(Vector3.up, feet - viewer.Eye).normalized * .45f;
                if (!Hidden(viewer.Eye, feet + Vector3.up * 1.2f) || !Hidden(viewer.Eye, feet + Vector3.up * 1.7f)
                    || !Hidden(viewer.Eye, feet + Vector3.up * 1.2f + side) || !Hidden(viewer.Eye, feet + Vector3.up * 1.2f - side)
                    || !Hidden(viewer.Eye, feet + Vector3.up * .7f) || !Hidden(viewer.Eye, feet + Vector3.up * .2f)) return true;
            }
            return false;
        }

        // The look has already turned the camera this frame (PlayerLook runs before the bodies); its eye is a frame old, which
        // Reach covers.
        private static void Prepare(Viewer viewer)
        {
            if (viewer.Ready == Time.frameCount) return;
            viewer.Ready = Time.frameCount;
            viewer.Eye = viewer.Camera.transform.position;
            GeometryUtility.CalculateFrustumPlanes(viewer.Camera, viewer.Planes);
        }

        private static bool Holds(Viewer viewer, Vector3 middle)
        {
            if ((middle - viewer.Eye).sqrMagnitude < 4f * Reach * Reach) return true;
            foreach (Plane plane in viewer.Planes) if (plane.GetDistanceToPoint(middle) < -Reach) return false;
            return true;
        }

        // Level geometry of Solid metres in all lies between the eye and the point. A line that starts inside a collider does not
        // hit it, so looking back from Solid behind a face finds nothing in a thick wall and the far side of a thin part.
        private static bool Hidden(Vector3 eye, Vector3 point)
        {
            if (_mask == 0) _mask = LayerMask.GetMask(Emberdelve.Components.LegacyLayers.Level);
            Vector3 line = point - eye;
            float left = line.magnitude, solid = 0f;
            if (left < .01f) return false;
            Vector3 along = line / left;
            for (int i = 0; i < Layers; i++)
            {
                if (!Physics.Raycast(eye, along, out RaycastHit face, left, _mask, QueryTriggerInteraction.Ignore)) return false;
                float behind = face.distance + Solid;
                if (behind >= left) return false;
                Vector3 inside = eye + along * behind;
                if (!Physics.Raycast(inside, -along, out RaycastHit back, Solid - .005f, _mask, QueryTriggerInteraction.Ignore)) return true;
                solid += Solid - back.distance;
                if (solid >= Solid) return true;
                eye = inside; left -= behind;
            }
            return false;
        }
    }
}
