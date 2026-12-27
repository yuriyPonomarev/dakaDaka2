using System;
using UnityEngine;

namespace Emberdelve.Interaction
{
    public interface ILootOutlineTarget { Transform LootVisual { get; } }
    public interface ILootFocus { Transform TargetFor(Transform camera); }

    // Persistent state and camera callbacks need immediate binding even during scene construction.
    // These local notifications carry no ownership, damage, loot or network authority.
    public static class SceneState
    {
        public static event Action<ILootFocus, bool> FocusChanged;
        public static event Action<Transform, bool> LidOpened;
        public static event Action<Light, bool> LightBound;
        public static event Action<Light, bool> LightChanged;
        public static event Action<GameObject, Material> PortalCreated;
        public static event Action<BrokenProp> PropBroken;
        public static event Func<ChestVariant, float> ChestScale;
        public static event Action<GameObject, GameObject, ChestVariant, Vector3, float, bool> ChestCreated;

        public static float Scale(ChestVariant kind) => ChestScale?.Invoke(kind) ?? 1f;
        public static void Chest(GameObject body, GameObject lid, ChestVariant kind, Vector3 size, float yaw, bool alternate) =>
            ChestCreated?.Invoke(body, lid, kind, size, yaw, alternate);


        public static void Focus(ILootFocus source, bool active) => FocusChanged?.Invoke(source, active);
        public static void Open(Transform lid, bool immediate) => LidOpened?.Invoke(lid, immediate);
        public static void Bind(Light source, bool lit) => LightBound?.Invoke(source, lit);
        public static void Switch(Light source, bool lit) => LightChanged?.Invoke(source, lit);
        public static void Portal(GameObject slot, Material material) => PortalCreated?.Invoke(slot, material);
        public static void Break(BrokenProp change) => PropBroken?.Invoke(change);

    }

    public struct BrokenProp
    {
        public GameObject Intact, Broken;
        public MonoBehaviour Batch;
        public int First, Count, Sides, Rows;
        public Vector3 Direction;
        public bool Scatter;
    }
}
