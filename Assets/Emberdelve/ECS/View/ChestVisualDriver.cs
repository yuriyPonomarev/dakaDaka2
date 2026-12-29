#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using UnityEngine;
using Emberdelve.Player;
using Emberdelve.Interaction;

namespace Emberdelve.Level
{
    /// <summary>
    /// V2 presentation only: swings the model's lid open when the chest reports Opened. It reads
    /// <see cref="Player.IPreviewChest.Opened"/> and never writes chest state. The lid is re-parented under a hinge pivot at its
    /// rear-bottom edge (found from the lid's own bounds), because the model's pivot is not the hinge. Same speed and sign as
    /// the blockout lid (ChestLidMotion: a latch hitch, an eased swing with a small settle; rotating about X so the front edge rises).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ChestVisualDriver : MonoBehaviour
    {
        [SerializeField] private Component chest;
        private Player.IPreviewChest State => chest != null ? chest as Player.IPreviewChest : null;
        [SerializeField] private Transform hinge;
        [SerializeField] private float openAngle = 60f;

        private float _angle;
        private float _seconds;
        private bool _preview;
        private readonly List<Renderer> _lining = new List<Renderer>();

        public Component Chest => chest;
        public Transform Hinge => hinge;
        public float CurrentAngle => _angle;
        public bool HasLid => hinge != null;

        public void Configure(Player.IPreviewChest owner, Transform lid, float frontSign, float angle, bool pivotIsHinge = false)
        {
            chest = owner?.Actor();
            openAngle = Mathf.Max(0f, angle);
            hinge = null;
            if (lid == null) return;

            Renderer[] renderers = lid.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

            // Rear edge: opposite of the front (local +Z * frontSign), at the bottom of the lid.
            Vector3 front = transform.forward * Mathf.Sign(frontSign == 0f ? 1f : frontSign);
            float depth = Mathf.Abs(Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(front.x), 0f, Mathf.Abs(front.z))));
            Vector3 point = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) - front * depth;
            if (pivotIsHinge) point = lid.position;   // the model puts the lid's origin on the hinge line

            GameObject pivot = new GameObject("LidHinge");
            pivot.transform.SetParent(transform, true);
            pivot.transform.SetPositionAndRotation(point, Quaternion.LookRotation(front, Vector3.up));
            lid.SetParent(pivot.transform, true);
            hinge = pivot.transform;
            // six boards line the box; under a closed lid nobody can see them
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
                if (renderer.enabled && renderer.name.StartsWith("Inside_")) { renderer.enabled = false; _lining.Add(renderer); }
        }

        private void Update()
        {
            if (hinge == null) return;

            bool open = _preview || (State?.Opened == true);
            if (!open || _seconds >= ChestLidMotion.Seconds) return;
            foreach (Renderer renderer in _lining) if (renderer != null) renderer.enabled = true;
            _lining.Clear();

            // Eased like the blockout lid (ChestLidMotion); a chest that was already open when this replica saw it is shown open.
            _seconds = State?.OpenedWithoutAnimation == true && !_preview ? ChestLidMotion.Seconds : _seconds + Time.deltaTime;
            _angle = ChestLidMotion.Angle(_seconds, openAngle);
            hinge.localRotation = Quaternion.Euler(-_angle, 0f, 0f);
        }

        /// <summary>Opens the lid without touching the chest (graphical review).</summary>
        public void PreviewOpen()
        {
            _preview = true;
        }
    }
}
#endif
