#if UNITY_EDITOR || DEVELOPMENT_BUILD
using LaunchMode = Emberdelve.Components.LaunchMode;
using UnityEngine;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Player;
namespace Emberdelve.Items
{
    public static class ProjectileRecovery
    {
        // Reserve room for ordinary loot in the existing 256-entry floor snapshot.
        public const int MaxLivePickups=224;
        public static bool TrySpawn(ItemData item,Vector3 terminal,int levelMask)
        {
            if(PlayerView.SceneMode == LaunchMode.Client || item==null || !item.IsRecoveredAmmo) return false;
            if(!TryGround(terminal,levelMask,out var position)) return false;
            if(!TrainingScene.TryRecoverAmmo(item,position,MaxLivePickups)) return false;
            Debug.Log("[ProjectileRecovery] spawned item="+item.itemId+" quantity=1 at="+position);
            return true;
        }
        public static bool TryGround(Vector3 terminal,int levelMask,out Vector3 position)
            => TrainingScene.GroundAmmo(terminal, levelMask, out position);
    }
}
#endif
