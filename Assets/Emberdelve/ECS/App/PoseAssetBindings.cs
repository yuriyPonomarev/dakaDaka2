using Emberdelve.Core;
using Emberdelve.View;
using Emberdelve.Data;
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
            PoseAssets.EnterFloor = PlayerView.Enter;
            PoseAssets.LeaveFloor = PlayerView.Leave;
            PoseAssets.LoadedWeapons = Resources.FindObjectsOfTypeAll<WeaponData>;
            PoseAssets.LoadedItems = Resources.FindObjectsOfTypeAll<ItemData>;
        }
    }
}
