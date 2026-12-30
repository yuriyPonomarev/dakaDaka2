#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using DakaDaka.CryptDemo;
using Emberdelve.Core;
using Emberdelve.Components;
using UnityEngine;

namespace Emberdelve.Interaction
{
    internal static class PreviewFloor
    {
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
        internal static Action<Transform, MiniMapPlan, IRoomGeometry[], Transform> ShowRooms;
        internal static Action<Transform, MonoBehaviour, MonoBehaviour, CryptLightingData.Lamp[],
            CryptLightingData.Pool[], CryptLightingData.Shaft[]> LightRooms;
    }
}
#endif
