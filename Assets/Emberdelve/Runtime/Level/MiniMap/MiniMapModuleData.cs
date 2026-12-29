using System;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>
    /// The passport of one baked crypt mini-map module (32 x 32 m, local frame at its centre on the entry plane, +Z
    /// north). Written by the builder, read by <see cref="MiniMapAssembler"/> when it places the module on the random
    /// grid. All positions are module-local; the assembler turns them with the module.
    /// </summary>
    public sealed class MiniMapModuleData : MonoBehaviour, Emberdelve.Interaction.IRoomGeometry
    {
        float Emberdelve.Interaction.IRoomGeometry.WallHeight => wallHeight;

        public enum Role { Normal, Start, Exit }

        [Serializable]
        public struct Post
        {
            public Vector3 position;
            public float yaw;
            public string name;
            public bool boss;
        }

        public string moduleId;
        public Role role;
        [Tooltip("Bit side*2+k: side 0 S, 1 E, 2 N, 3 W; k 0 at -8 m along the side, 1 at +8 m. A set bit is a doorway " +
                 "the builder proved usable: walkable landing joined to the room's main floor and a clear opening.")]
        public int usableSockets;
        public float wallHeight = 6f;
        public CryptLightingData.Lamp[] lamps = new CryptLightingData.Lamp[0];
        public CryptLightingData.Pool[] pools = new CryptLightingData.Pool[0];
        public CryptLightingData.Shaft[] shafts = new CryptLightingData.Shaft[0];
        public Post[] posts = new Post[0];
        public Vector3[] chests = new Vector3[0];
        public bool hasStart;
        public Vector3 start;
        public bool hasExit;
        public Vector3 exit;
        public float exitYaw;

        public bool IsUsable(int side, int k) => (usableSockets & (1 << (side * 2 + k))) != 0;
    }
}
