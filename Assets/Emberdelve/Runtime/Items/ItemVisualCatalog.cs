using System;
using UnityEngine;

namespace Emberdelve.Items
{
    /// <summary>Authored cosmetic representations. Item identity and equipment rules remain in the item catalog.</summary>
    [CreateAssetMenu(menuName = "Emberdelve/Item visual catalog")]
    public sealed class ItemVisualCatalog : ScriptableObject
    {
        public const string ResourcePath = "Emberdelve/ItemVisualCatalog";
        [Serializable] public sealed class Entry
        {
            public string itemId;
            public GameObject worldPrefab;
            public Sprite icon;
            public WearPart[] worn = Array.Empty<WearPart>();
            public WearSkin skin;
            public WearCloth cloth;
        }
        [Serializable] public sealed class WearPart
        {
            public HumanBodyBones bone;
            public Mesh mesh;
            public Material[] materials = Array.Empty<Material>();
            public Vector3 localPosition;
            public Vector3 localEuler;
            public Vector3 localScale = Vector3.one;
        }
        /// <summary>A garment in the source body renderer's local space, preserving its skin weights and bind poses.</summary>
        [Serializable] public sealed class WearSkin
        {
            public string rendererName;
            public Mesh mesh;
            public string[] boneNames = Array.Empty<string>();
            public Material[] materials = Array.Empty<Material>();
            public Vector3 localPosition;
            public Vector3 localEuler;
            public Vector3 localScale = Vector3.one;
        }
        /// <summary>
        /// A free-hanging sheet (cloak) skinned to a grid of simulated points; presentation only, see WornClothSimulation.
        /// Mesh vertices and <see cref="rest"/> are in the anchor bone's local space. Mesh bone 0 is the anchor itself (rigid
        /// parts such as a clasp), bones 1.. are the grid points row by row; row 0 is pinned to the anchor.
        /// </summary>
        [Serializable] public sealed class WearCloth
        {
            public string anchorBone;
            public Mesh mesh;
            public Material[] materials = Array.Empty<Material>();
            public int columns, rows;
            public Vector3[] rest = Array.Empty<Vector3>();
            /// <summary>Anchor-local direction pointing away from the wearer's back; the sheet is kept on that side.</summary>
            public Vector3 back = Vector3.back;
            /// <summary>Clearance of a point from a collider surface, per row (covers the modelled fold depth).</summary>
            public float[] rowClearance = Array.Empty<float>();
            public ClothCapsule[] colliders = Array.Empty<ClothCapsule>();
        }
        /// <summary>Body capsule between two rig bones; each end is stored in its own bone's local space.</summary>
        [Serializable] public struct ClothCapsule
        {
            public string boneA, boneB;
            public Vector3 localA, localB;
            public float radius;
        }
        public Entry[] entries = Array.Empty<Entry>();
        private static ItemVisualCatalog _loaded;
        public static ItemVisualCatalog Load()
        {
            if (_loaded == null) _loaded = Resources.Load<ItemVisualCatalog>(ResourcePath);
            return _loaded;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() { _loaded = null; }
        public bool TryGet(string itemId, out Entry entry)
        {
            if (!string.IsNullOrEmpty(itemId) && entries != null)
                foreach (var candidate in entries)
                    if (candidate != null && string.Equals(candidate.itemId, itemId, StringComparison.Ordinal))
                    { entry = candidate; return true; }
            entry = null; return false;
        }
    }
}
