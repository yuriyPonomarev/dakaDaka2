using System;
using UnityEngine;

namespace Emberdelve.Interaction
{
    public interface ISceneLight { bool IsLit { get; } }
    public interface ISceneDoor { bool IsSecret { get; } }
    public interface ILootOutlineTarget { Transform LootVisual { get; } }
    public interface ILootFocus { Transform TargetFor(Transform camera); }

    // Scene fixtures ask for geometry only. Raid interaction and damage are resolved by ECS.
    internal interface ISceneContacts
    {
        void DisableShapes(Component owner);
        void AddSwitchTrigger(GameObject proxy, float radius);
        Vector3 ClosestPoint(Component target, Vector3 origin);
        bool LevelBlocks(Vector3 origin, Vector3 direction, float distance, int mask);
        bool TryGroundStep(Vector3 from, Vector3 direction, float distance, float probeRadius,
            float probeLength, int mask, out Vector3 next);
        bool IsEnabled(Component shape);
        void SetEnabled(Component shape, bool enabled);
        bool IsTrigger(Component shape, bool expected);
        bool TryBox(Component volume, out Vector3 center, out Vector3 size);
    }

    // Persistent state and camera callbacks need immediate binding even during scene construction.
    // These local notifications carry no ownership, damage, loot or network authority.
    public static class SceneState
    {
        internal static ISceneContacts Contacts { get; set; }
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
