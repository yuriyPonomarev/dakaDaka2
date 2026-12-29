using System.Collections.Generic;
using UnityEngine;

namespace DakaDaka.CryptDemo
{
    /// <summary>What fills one doorway socket of the random crypt mini-map.</summary>
    public enum SocketFill : byte { Wall, Rubble, Door, Open }

    /// <summary>One planned doorway socket in map space (cell x, y has its centre at (32x, 0, 32y)).</summary>
    public struct PlannedSocket
    {
        public Vector3 position;   // on the boundary between the cells, entry plane
        public Vector3 intoA;      // horizontal unit vector from the boundary into cell A
        public int cellA, cellB;   // cellB = -1: no partner, A's half is filled alone
        public SocketFill fill;
    }

    public sealed class MiniMapPlan
    {
        public const float ModuleSize = 32f;
        public int seed, width, height, startCell, exitCell, startExitSteps;
        public int[] cellModule, cellTurns;
        public int passage = -1;
        public readonly List<PlannedSocket> sockets = new List<PlannedSocket>();
        public readonly List<Vector2Int> links = new List<Vector2Int>();

        public Vector3 CellCentre(int cell) => new Vector3(cell % width * ModuleSize, 0f, cell / width * ModuleSize);
    }
}

namespace Emberdelve.Level
{
    public static class DungeonCompass
    {
        private static readonly string[] Headings = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        public static string Heading(float yaw) => Headings[Mathf.FloorToInt((Mathf.Repeat(yaw, 360f) + 22.5f) / 45f) % 8];
    }
}
