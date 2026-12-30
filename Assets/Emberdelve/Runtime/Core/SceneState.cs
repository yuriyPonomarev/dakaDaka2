using System;
using DakaDaka.CryptDemo;
using Emberdelve.Core;
using Emberdelve.Components;
using UnityEngine;

namespace Emberdelve.Interaction
{
    /// <summary>
    /// Optional authority check for interaction hosts that admit actors to a live run. Test/fake hosts can
    /// omit it and retain the geometry-only behavior; production hosts reject impostors before interactables
    /// roll, open, collect, or extract.
    /// </summary>
    public interface IInteractionAdmissionSource
    {
        bool IsInteractionActorAdmitted(IInteractionActor actor, out string reason);
    }

    /// <summary>Validate the actor before querying the scene. The host checks admission again on completion.</summary>
    public static class InteractionRules
    {
        public const float DefaultReach = InteractionRange.DefaultReach;
        public static float ReachOf(object host) => InteractionRange.ReachOf(host);

        public static bool Validate(IInteractionActor actor, Component target, float reach, out string reason)
        {
            if (!InteractionRange.CanStart(actor != null, actor != null && actor.IsAlive, target != null, reach, out reason))
                return false;
            Vector3 origin = actor.InteractionOrigin;
            if (!InteractionRange.IsFinite(origin)) { reason = "Invalid interaction origin"; return false; }
            Vector3 point = SceneState.Contacts.ClosestPoint(target, origin);
            if (!InteractionRange.TryMeasure(origin, point, reach, out var distance, out reason)) return false;
            const float slack = InteractionRange.LineOfSightSlack;
            if (distance <= slack * 2f) return true;
            int mask = LayerMask.GetMask(GameConfig.LevelLayerName);
            if (mask == 0 || !SceneState.Contacts.LevelBlocks(origin, (point - origin) / distance, distance - slack, mask))
                return true;
            reason = "No line of sight";
            return false;
        }

        /// <summary>Validates host admission first when the host owns an admission boundary, then geometry.</summary>
        public static bool Validate(IInteractionActor actor, Component target, float reach, object host, out string reason)
        {
            if (host is IInteractionAdmissionSource admission
                && !admission.IsInteractionActorAdmitted(actor, out reason)) return false;
            return Validate(actor, target, reach, out reason);
        }
    }

    public static class ItemPresentation
    {
        public delegate ICharacterPortrait CreatePortrait(GameObject prefab, IArmorSource source, out RenderTexture texture);
        public static CreatePortrait Portrait { get; internal set; }
        public static Func<string, Sprite> Icon { get; internal set; }
        internal static Func<string, GameObject> Pickup { get; set; }
    }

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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static Func<CryptRoomKit, IPreviewRoomArt> RoomArt;
        internal static Action<Transform, PlannedSocket> MarkOpening;
        internal static Action<Transform, Player.IPreviewSealDoor, Player.IPreviewSealHost> InstallSeal;
        internal static Action<ScriptableObject, bool> UseChestModels;
        internal static Func<ScriptableObject, ChestVariant, float> ChestSizeScale;
        internal static Func<Level.IPreviewLayout> FindLayout;
        internal static Func<(Rules.RoyalePartyMode mode, ulong seed)> ReservePlan;
        internal static Func<Level.ITrainingBotBody, Level.ITrainingBotBody, bool> Hostile;
        internal static Func<int, int> ComboStep;
        internal static Func<Transform> FindPlayer;
        internal static Func<MonoBehaviour> FindExit;
        internal delegate bool BuildPlan(int seed, System.Collections.Generic.IReadOnlyList<Level.DungeonModuleDefinition> modules,
            out Level.DungeonModulePlan plan, out string reason);
        internal delegate bool StageMap(int floor, Level.DungeonLayoutData source, Level.DungeonModuleCatalog catalog,
            Level.DungeonModulePlan plan, Vector3 origin, MonoBehaviour host, out Level.IPreviewMap map,
            out Level.IPreviewChests chests, out Level.IPreviewPopulation population, out string reason);
        internal static BuildPlan PlanFloor;
        internal static StageMap StageFloor;
        internal static Func<Vector3, bool> LandingClear;
        internal static Action SyncScene;
        internal static Func<MonoBehaviour, Level.IPreviewArrival, int, INavigationGrid,
            System.Collections.Generic.List<Vector3>, bool> BindPatrol;
        internal static Func<Items.IPreviewPickup[]> FindPickups;
        internal static Func<GameObject, Items.IPreviewPickup> CreatePickup;
        internal static Action<GameObject> EnsureVitals;
        internal static Func<GameObject, Func<Vector2, float, float, bool>> AttachPreviewZone;
        internal static Action<Transform, MiniMapPlan, IRoomGeometry[], Transform> ShowRooms;
        internal static Action<Transform, MonoBehaviour, MonoBehaviour, CryptLightingData.Lamp[],
            CryptLightingData.Pool[], CryptLightingData.Shaft[]> LightRooms;
#endif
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

namespace DakaDaka.CryptDemo
{
    // Keep the serialized fields shared by the demo and inspector scenes in their existing order.
    [Serializable]
    public class CryptRoomKit
    {
        public GameObject books, prisoner, statue, cage, chains, skulls, bench;
        public Material iron, gold, wood;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public interface IPreviewRoomArt
    {
        void Prepare(MiniMapModuleData room);
        Transform BuildHandle(Transform lever);
        Transform BuildSeal(Transform lever, Vector3 position);
    }
#endif
}
