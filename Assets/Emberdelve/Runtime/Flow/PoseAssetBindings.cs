using Emberdelve.Combat;
using Emberdelve.Core;
using Emberdelve.Player;
using Emberdelve.Data;
using Emberdelve.View;
using UnityEngine;

namespace Emberdelve.Flow
{
    internal static class PoseAssetBindings
    {
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            GameEvents.FlightStarted -= OnFlight;
            GameEvents.FlightStarted += OnFlight;
            GameEvents.UtilitySpawned -= HandheldUtilityVisual.Create;
            GameEvents.UtilitySpawned += HandheldUtilityVisual.Create;
            PoseAssets.EnterFloor = PlayerView.Enter;
            PoseAssets.LeaveFloor = PlayerView.Leave;
            PoseAssets.LoadedWeapons = Resources.FindObjectsOfTypeAll<WeaponData>;
            PoseAssets.LoadedItems = Resources.FindObjectsOfTypeAll<ItemData>;
        }

        private static void OnFlight(GameEvents.FlightTrack track, Vector3 start, Vector3 end, IWeaponPose weapon)
        {
            var arrow = ProjectileVisual.SpawnArrow(start, end, weapon, true);
            if (!arrow) return;
            track.Moved += (point, direction) => { if (arrow) arrow.MoveAuthoritative(point, direction); };
            track.Ended += (point, body, burst) => { if (arrow) arrow.FinishAuthoritative(point, body, burst); };
        }
    }
}
