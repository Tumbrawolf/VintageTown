using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Reads the land from the loaded chunks, a column at a time: where the ground is, what it is, what stands on it.</summary>
public class GameLandSource : ILandSource
{
    private const int MaxScan = 90;
    private readonly IBlockAccessor blocks;
    private readonly BlockPos pos = new(0, 0, 0);

    public GameLandSource(IBlockAccessor blocks) => this.blocks = blocks;

    public Column Sample(int x, int z)
    {
        pos.Set(x, 1, z);
        if (blocks.GetChunkAtBlockPos(pos) == null) return default;

        int top = System.Math.Min(blocks.GetRainMapHeightAt(x, z) + 1, blocks.MapSizeY - 1);
        var col = new Column { Known = true, Ground = Ground.Other };
        for (int y = top, scanned = 0; y > 0 && scanned < MaxScan; y--, scanned++)
        {
            pos.Set(x, y, z);
            var block = blocks.GetBlock(pos);
            if (block == null || block.Id == 0) continue;
            string path = block.Code?.Path ?? "";

            if (block.IsLiquid())
            {
                if (path.Contains("lava")) { col.WaterDepth = 99; col.Cover |= Cover.Built; }   // never built on
                else col.WaterDepth++;
                continue;
            }
            if (block.BlockMaterial == EnumBlockMaterial.Leaves || path.StartsWith("leaves")) { col.Cover |= Cover.Tree; continue; }
            if (path.StartsWith("log-grown") || path.StartsWith("log-resin") || path.StartsWith("logsection-grown")) { col.Cover |= Cover.Tree; continue; }
            if (path.StartsWith("loose")) { col.Cover |= Cover.Rubble; continue; }
            // Snow lies on the land and is not part of it; grass under snow is still grass (decision 646)
            if (path.StartsWith("snowlayer") || path.StartsWith("snowblock")) continue;
            if (block.BlockMaterial == EnumBlockMaterial.Plant || block is Vintagestory.GameContent.BlockPlant || path.StartsWith("tallgrass"))
            { col.Cover |= Cover.Plant; continue; }

            var boxes = block.GetCollisionBoxes(blocks, pos);
            if (boxes == null || boxes.Length == 0) continue;     // flowers, torches, open doors: nothing to stand on

            col.Height = y;
            col.Ground = GroundOf(block, path);
            if (path.Contains("ruin")) col.Cover |= Cover.Ruin;
            else if (IsBuilt(block, path)) col.Cover |= Cover.Built;
            // How deep a shovel would get, for plots with a mound to take off
            for (var under = block; col.SoilDepth < 10 && (RoadWork.Paveable(under) || under.Code?.Path == "packeddirt"); col.SoilDepth++)
            {
                pos.Set(x, y - col.SoilDepth - 1, z);
                under = blocks.GetBlock(pos);
            }
            return col;
        }
        col.Known = false;   // nothing solid found in range
        return col;
    }

    private static Ground GroundOf(Block block, string path)
    {
        if (path.StartsWith("soil") || path.StartsWith("forestfloor") || path.StartsWith("peat") || path.StartsWith("packeddirt") || path.StartsWith("drypackeddirt")) return Ground.Soil;
        if (path.StartsWith("sand") || path.StartsWith("rockyplain")) return Ground.Sand;
        if (path.StartsWith("gravel") || path.StartsWith("muddygravel") || path.StartsWith("sludgygravel")) return Ground.Gravel;
        if (path.StartsWith("rawclay") || path.StartsWith("clay")) return Ground.Clay;
        if (path.StartsWith("snow") || path.StartsWith("glacierice") || path.StartsWith("lakeice")) return Ground.Snow;
        if (path.StartsWith("rock-") || path.StartsWith("cobblestone") || block.BlockMaterial == EnumBlockMaterial.Stone) return Ground.Stone;
        return Ground.Other;
    }

    /// <summary>Blocks that are not the land: planks, bricks, glass, metal, placed logs, walls and the like. Roads (packed earth) are land.</summary>
    private static bool IsBuilt(Block block, string path)
    {
        if (path.StartsWith("rammed") || path.StartsWith("daub") || path.StartsWith("mudbrick") || path.StartsWith("cob")) return true;
        if (path.StartsWith("log-placed") || path.StartsWith("planks") || path.StartsWith("brick") || path.StartsWith("claybrick")) return true;
        return block.BlockMaterial is EnumBlockMaterial.Wood or EnumBlockMaterial.Brick or EnumBlockMaterial.Ceramic or EnumBlockMaterial.Metal
            or EnumBlockMaterial.Glass or EnumBlockMaterial.Cloth or EnumBlockMaterial.Mantle && !path.StartsWith("rock-");
    }
}
