#if UNITY_EDITOR
using System.IO;
using DakaDaka.CryptDemo;
using Emberdelve.AI;
using Emberdelve.Components;
using Emberdelve.Core;
using Emberdelve.Level;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Emberdelve.EditorTools
{
    internal sealed partial class LegacyTableImporter
    {
        private void RoomGrid(ref RoomNavigationBlob d, DungeonModuleDefinition module)
        {
            Reference(ref d.Room, module);
            Reference(ref d.Grid.ContentId, module);
            string path = AssetDatabase.GetAssetPath(module);
            var contents = PrefabUtility.LoadPrefabContents(path);
            var grid = ScriptableObject.CreateInstance<NavGridData>();
            try
            {
                if (contents.scene.GetPhysicsScene() == Physics.defaultPhysicsScene)
                    throw new InvalidDataException("Expected an isolated physics scene for " + path);
                bool mini = contents.GetComponent<MiniMapModuleData>() != null;
                grid.cellSize = mini ? 1f : One<DungeonLayoutData>().CellSize;
                grid.width = mini ? Mathf.RoundToInt(MiniMapPlanner.ModuleSize) : module.WidthCells;
                grid.height = mini ? Mathf.RoundToInt(MiniMapPlanner.ModuleSize) : module.HeightCells;
                // A module is baked about its own centre before rotation and placement. Cross-room
                // links and closed doorways are decided by the floor assembler, not by this grid.
                contents.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                grid.origin = new Vector3(-grid.width, 0, -grid.height) * (.5f * grid.cellSize);
                var mask = new char[grid.width * grid.height];
                for (int y = 0; y < grid.height; y++)
                    for (int x = 0; x < grid.width; x++)
                        mask[y * grid.width + x] = mini || (x > 0 && y > 0 && x < grid.width - 1 && y < grid.height - 1)
                            ? '.' : '#';
                grid.mask = new string(mask);
                Physics.SyncTransforms();
                int layers = One<GameConfig>().levelMask.value;
                NavGridSurface.Bake(grid, contents.transform,
                    mini && layers != 0 ? layers : LayerMask.GetMask(GameConfig.LevelLayerName));
                if (!grid.mask.Contains(".") || !grid.HasSurfaceLinks || !grid.HasSurfaceHeights)
                    throw new InvalidDataException("No walkable surface in " + path);
                Grid(ref d.Grid, grid);
            }
            finally
            {
                Object.DestroyImmediate(grid);
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }
}
#endif
