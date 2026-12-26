using System;
using System.Collections.Generic;
using DakaDaka.CryptDemo;
using UnityEngine;

namespace Emberdelve.Level
{
    /// <summary>
    /// The crypt mini-map's modules as the network raid's rooms (owner, 2 Dec 2026: "replace the raid's rooms with the
    /// mini-map's modules"). A floor catalog whose module prefabs carry <see cref="MiniMapModuleData"/> is planned by
    /// <see cref="MiniMapPlanner"/> (no dead ends, start and exit in opposite corners), and the result travels in the
    /// raid's own <see cref="DungeonModulePlan"/>: 3 x 3 placements with module index, quarter turns, the sides that link
    /// to a neighbour, role and spawn slot. The doorway fills (door, archway, rubble, wall) are not sent: every process
    /// re-plans from the seed with the same rules and must reproduce the placements exactly (<see cref="TryReplan"/>),
    /// and the fills come from the same random stream.
    /// </summary>
    public static class MiniMapRaidPlan
    {
        /// <summary>The raid's rules: as the offline map, with the start and the exit fixed to cells 0 and 8.</summary>
        public static MiniMapRules Rules => new MiniMapRules { fixedCorners = true, noDeadEnds = true, reservePassage = true };

        public static bool IsMiniMapCatalog(IReadOnlyList<DungeonModuleDefinition> modules)
        {
            if (modules == null || modules.Count == 0) return false;
            foreach (DungeonModuleDefinition m in modules)
                if (m == null || m.GetComponent<MiniMapModuleData>() == null) return false;
            return true;
        }

        public static List<MiniModuleSpec> Specs(IReadOnlyList<DungeonModuleDefinition> modules)
        {
            var specs = new List<MiniModuleSpec>(modules.Count);
            foreach (DungeonModuleDefinition m in modules)
            {
                MiniMapModuleData d = m.GetComponent<MiniMapModuleData>();
                specs.Add(new MiniModuleSpec { id = d.moduleId, role = d.role, usableSockets = d.usableSockets });
            }
            return specs;
        }

        public static bool TryCreate(int seed, IReadOnlyList<DungeonModuleDefinition> modules, out DungeonModulePlan plan, out string reason)
        {
            plan = null;
            if (!MiniMapPlanner.TryCreate(seed, Specs(modules), Rules, out MiniMapPlan mini, out reason)) return false;
            if (mini.width != DungeonModulePlan.Width || mini.height != DungeonModulePlan.Height)
            { reason = "the mini-map plan is not 3 x 3"; return false; }
            var placements = new DungeonModulePlacement[mini.cellModule.Length];
            for (int c = 0; c < placements.Length; c++)
            {
                placements[c] = new DungeonModulePlacement
                {
                    X = c % mini.width,
                    Y = c / mini.width,
                    ModuleIndex = mini.cellModule[c],
                    QuarterTurnsClockwise = (byte)(mini.cellTurns[c] & 3),
                    OpenSockets = LinkedSides(mini, c),
                    Role = c == mini.startCell ? DungeonModuleRole.Start : c == mini.exitCell ? DungeonModuleRole.Extraction : DungeonModuleRole.Combat,
                    PlayerSpawnSlot = (byte)c
                };
            }
            plan = new DungeonModulePlan { Seed = seed, Placements = placements, CatalogHash = DungeonModulePlanner.ComputeCatalogHash(modules) };
            plan.LayoutHash = DungeonModulePlanner.ComputeHashForWire(plan);
            if (!plan.Validate(out reason)) { plan = null; return false; }
            return true;
        }

        /// <summary>Re-plans <paramref name="plan"/>'s seed and checks that it gives the same modules, turns and links.</summary>
        public static bool TryReplan(DungeonModulePlan plan, IReadOnlyList<DungeonModuleDefinition> modules, out MiniMapPlan mini, out string reason)
        {
            mini = null;
            if (!TryCreate(plan.Seed, modules, out DungeonModulePlan again, out reason)) return false;
            for (int i = 0; i < plan.Placements.Length; i++)
            {
                DungeonModulePlacement a = plan.Placements[i], b = again.Placements[i];
                if (a.ModuleIndex != b.ModuleIndex || a.QuarterTurnsClockwise != b.QuarterTurnsClockwise || a.OpenSockets != b.OpenSockets || a.Role != b.Role)
                { reason = "this process plans a different map from the same seed (cell " + i + ")"; return false; }
            }
            return MiniMapPlanner.TryCreate(plan.Seed, Specs(modules), Rules, out mini, out reason);
        }

        private static DungeonModuleSockets LinkedSides(MiniMapPlan mini, int cell)
        {
            DungeonModuleSockets s = DungeonModuleSockets.None;
            foreach (Vector2Int l in mini.links)
            {
                if (l.x != cell && l.y != cell) continue;
                int other = l.x == cell ? l.y : l.x;
                int d = other - cell;
                if (d == 1) s |= DungeonModuleSockets.East;
                else if (d == -1) s |= DungeonModuleSockets.West;
                else if (d == mini.width) s |= DungeonModuleSockets.North;
                else if (d == -mini.width) s |= DungeonModuleSockets.South;
            }
            return s;
        }
    }
}
