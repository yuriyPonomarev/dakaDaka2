#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Emberdelve.Core;
using Emberdelve.Data;
using Emberdelve.Items;
using Emberdelve.Level;
using UnityEditor;
using UnityEngine;

namespace Emberdelve.EditorTools
{
    // An explicit capture, never an update of the accepted fixtures or of saved player data.
    public static class EmberdelveEcsBaselineGate
    {
        public static void Run()
        {
            int checks = 0;
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-emberOut");
                if (!Application.isBatchMode || index < 0 || index + 1 >= args.Length)
                    throw new InvalidOperationException("Run through Run-All -Set EcsBaseline.");
                string output = args[index + 1];
                var catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>(EmberdelveAssetLibrary.ItemCatalogPath);
                if (catalog == null || catalog.IsTestCatalog) throw new InvalidDataException("Missing production item catalog");
                var tables = AssetDatabase.FindAssets("t:LootTable", new[] { "Assets/Emberdelve/Data" })
                    .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, StringComparer.Ordinal)
                    .Select(p => AssetDatabase.LoadAssetAtPath<LootTable>(p)).ToArray();
                if (tables.Length == 0 || tables.Select(t => t.tableId).Distinct().Count() != tables.Length)
                    throw new InvalidDataException("Empty or ambiguous loot table set");
                checks += Capture(output, "loot.tsv", Loot(catalog, tables), Loot(catalog, tables), 1000 * tables.Length);
                checks += Capture(output, "floors.tsv", Floors(), Floors(), 300);
                Debug.Log($"[Emberdelve][EcsBaseline] PASS checks={checks} failures=0");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.LogError($"[Emberdelve][EcsBaseline] FAIL checks={checks} failures=1");
                EmberdelveGateExit.Exit(1);
                return;
            }
            EmberdelveGateExit.Exit(0);
        }

        private static int Capture(string folder, string file, IEnumerable<string> first, IEnumerable<string> repeat, int expected)
        {
            var rows = first.ToArray();
            if (rows.Length != expected + 1 || !rows.SequenceEqual(repeat, StringComparer.Ordinal))
                throw new InvalidDataException(file + " incomplete or changed on replay");
            File.WriteAllLines(Path.Combine(folder, file), rows, new UTF8Encoding(false));
            string baseline = Path.Combine("Docs", "ecs-migration", file + ".gz");
            using var stream = new GZipStream(File.OpenRead(baseline), CompressionMode.Decompress);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            for (int i = 0; i < rows.Length; i++)
            {
                string saved = reader.ReadLine();
                if (saved != rows[i])
                    throw new InvalidDataException($"{file} row {i + 1} differs from baseline.\nExpected: {saved}\nActual: {rows[i]}");
            }
            if (reader.ReadLine() != null) throw new InvalidDataException(file + " missing trailing baseline rows");
            return expected;
        }

        private static IEnumerable<string> Loot(ItemCatalog catalog, LootTable[] tables)
        {
            yield return "seed\ttable\tminted\tcount\tdrops";
            for (ulong seed = 1; seed <= 1000; seed++)
            {
                // One deterministic identity stream per simulated raid, in asset path order.
                var issuer = ItemIdentityIssuer.CreateSeeded(new DeterministicRng(seed ^ 0x0123456789ABCDEFUL));
                var drops = new List<LootDrop>();
                foreach (var table in tables)
                {
                    drops.Clear();
                    int before = issuer.MintedCount;
                    if (!table.TryRollSeeded(seed, drops, catalog, issuer, out string reason))
                        throw new InvalidDataException($"{table.tableId} seed={seed} {reason}");
                    var items = drops.Select((drop, i) => EmberdelveLootGoldenCaptureGate.FormatDrop(i, drop));
                    yield return $"{seed}\t{table.tableId}\t{issuer.MintedCount - before}\t{drops.Count}\t{string.Join(" | ", items)}";
                }
            }
        }

        private static IEnumerable<string> Floors()
        {
            yield return "seed\tfloor\tcatalog\tlayout\trooms(x,y,module,index,turns,sockets,role,spawn)";
            for (int floor = 1; floor <= 3; floor++)
            {
                if (!RoyaleFloorCatalogs.TryLoad(floor, out var catalog, out string reason))
                    throw new InvalidDataException(reason);
                var modules = catalog.Modules;
                for (int seed = 1; seed <= 100; seed++)
                {
                    if (!DungeonModulePlanner.TryCreate(seed, modules, out var plan, out reason) || !plan.Validate(out reason))
                        throw new InvalidDataException($"floor={floor} seed={seed} {reason}");
                    var rooms = plan.Placements.Select(p =>
                        $"{p.X},{p.Y},{modules[p.ModuleIndex].ModuleId},{p.ModuleIndex},{p.QuarterTurnsClockwise},{(int)p.OpenSockets},{p.Role},{p.PlayerSpawnSlot}");
                    yield return $"{seed}\t{floor}\t{plan.CatalogHash}\t{plan.LayoutHash}\t{string.Join(" | ", rooms)}";
                }
            }
        }
    }
}
#endif
