using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core.Walking;

namespace VintageTowns.Integration.Walking;

/// <summary>Turns the real blocks into cells the route-finder understands. Cached per search; call <see cref="Clear"/> between searches.</summary>
public class GameWalkWorld : IWalkWorld
{
    private readonly IBlockAccessor blocks;
    private readonly GameIds ids;
    private readonly BlockPos pos = new(0, 0, 0);
    private readonly Dictionary<(int, int, int), Cell> cache = new();

    public GameWalkWorld(IBlockAccessor blocks, GameIds ids) { this.blocks = blocks; this.ids = ids; }

    public void Clear() => cache.Clear();

    public Cell At(int x, int y, int z)
    {
        var key = (x, y, z);
        if (cache.TryGetValue(key, out var known)) return known;
        var c = Classify(x, y, z);
        if (cache.Count > 200_000) cache.Clear();
        cache[key] = c;
        return c;
    }

    private Cell Classify(int x, int y, int z)
    {
        if (y < 0 || y >= blocks.MapSizeY) return Cell.Unloaded;
        pos.Set(x, y, z);
        if (blocks.GetChunkAtBlockPos(pos) == null) return Cell.Unloaded;
        var block = blocks.GetBlock(pos);
        // Water sits in a layer of its own: a lake plant in it must not make the lake bed look like dry ground (decision 505)
        var fluid = blocks.GetBlock(pos, BlockLayersAccess.Fluid);
        if (fluid != null && fluid.Id != 0 && fluid.IsLiquid() && (block == null || block.GetCollisionBoxes(blocks, pos) is not { Length: > 0 }))
            return fluid.Code?.Path.Contains("lava") == true ? Cell.Hazard : Cell.Water;
        if (block == null || block.Id == 0) return Cell.Air;

        var kind = KindOf(block);
        if (kind.Named is { } named) return named;

        // The upper half of a door is a separate multiblock part: it is the door if a door block sits next to it
        if (kind.Multiblock)
        {
            foreach (var (dx, dy, dz) in new[] { (0, -1, 0), (0, 1, 0), (1, 0, 0), (-1, 0, 0), (0, 0, 1), (0, 0, -1), (0, -2, 0) })
            {
                var near = blocks.GetBlock(new BlockPos(x + dx, y + dy, z + dz));
                string np = near?.Code?.Path ?? "";
                if (np.StartsWith("door-") || np.Contains("fencegate")) return Cell.Door;
            }
        }

        var boxes = block.GetCollisionBoxes(blocks, pos);
        if (boxes == null || boxes.Length == 0) return Cell.Air;   // grass, flowers, an open door, torches
        float top = 0;
        foreach (var b in boxes) if (b.Y2 > top) top = b.Y2;
        if (top > 1.05f) return Cell.Blocked;                      // fences and walls: not stood on, not walked through
        if (top > 0.1f && kind.Stacks) return Cell.Blocked;   // stacks too: they lie in rows with a way between
        // Something lying low on the ground (a loose boulder, a skin of snow) is walked over. Counted as a step it looked a block
        // high, and the climb planned from it was nearly two (decision 565). Not with rock close overhead: getting up onto it
        // lifts the head into that, so it is left as a step, which the route then goes round.
        if (top <= 0.35f && blocks.GetBlock(pos.DownCopy()) is { } under && under.SideSolid[BlockFacing.UP.Index]
            && blocks.GetBlock(pos.UpCopy(2)).GetCollisionBoxes(blocks, pos.UpCopy(2)) is not { Length: > 0 }) return Cell.Air;
        Cell cell = top >= 0.95f ? Cell.Solid : top >= 0.9f ? Cell.Solid | Cell.Low : top > 0.1f ? Cell.Step : Cell.Air;
        if (cell != Cell.Air && kind.Road) cell |= Cell.Road;
        return cell;
    }

    /// <summary>
    /// What a block's name alone says about walking on it, worked out once for each kind of block: a long route looks at tens of
    /// thousands of squares, and comparing names for each was much of what it cost.
    /// </summary>
    private readonly record struct Kind(Cell? Named, bool Multiblock, bool Stacks, bool Road);
    private readonly Dictionary<int, Kind> kinds = new();

    private Kind KindOf(Block block)
    {
        if (kinds.TryGetValue(block.Id, out var known)) return known;
        string path = block.Code?.Path ?? "";
        return kinds[block.Id] = new Kind(NamedCell(block, path), path.StartsWith("multiblock"), path == "groundstorage", ids.IsBlockIn("roadBlocks", block));
    }

    private static Cell? NamedCell(Block block, string path)
    {
        // Liquids: water can be waded, anything else (lava) hurts
        if (block.IsLiquid())
            return path.Contains("lava") ? Cell.Hazard : Cell.Water;
        if (path.Contains("fire") || path.Contains("lava") || path == "pitkiln") return Cell.Hazard;

        if (block.Climbable) return Cell.Ladder;

        // Chests and baskets are gone round: they are low enough to look like a step, and a person sticks on them (decision 542)
        if (path.StartsWith("stationarybasket") || path.StartsWith("chest-") || path.StartsWith("labeledchest") || path.StartsWith("storagevessel")
            || path.StartsWith("trunk-") || path.StartsWith("crate") || path.StartsWith("barrel"))
            return Cell.Blocked;
        if (path.StartsWith("firepit")) return Cell.Blocked;   // never walked through, lit or not
        if (path.StartsWith("quern-")) return Cell.Blocked;   // gone round, not stood on
        if (path.StartsWith("baskettrap")) return Cell.Blocked;   // half a block high: a person walks into one and stays there
        if (path.StartsWith("workmarker")) return Cell.Blocked;   // a thin post: gone round, or a person ends up perched on it

        // Doors and gates, crude ones included: townspeople move them without the game's roll for breaking (decisions 92 and 411)
        if (path.StartsWith("door-") || path.StartsWith("door") && block.Class.Contains("Door") || path.Contains("fencegate") || path.Contains("gate-"))
            return Cell.Door;
        if (path.Contains("trapdoor")) return Cell.Blocked;

        return null;
    }
}
