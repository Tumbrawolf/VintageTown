using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>The town's apiary: where it stands, what is in it, and the wild hive its first bees come from (decision 613).</summary>
public static class BeeWork
{
    private const int Near = 16, Far = 96, Choice = 30;
    private static readonly Dictionary<string, long> looked = new();

    /// <summary>Who looks after the bees: a farmer, or a gatherer where there is none.</summary>
    public static NpcData? Keeper(TownData town) =>
        town.Npcs.FirstOrDefault(n => n.Job == Jobs.Farmer) ?? town.Npcs.FirstOrDefault(n => n.Job == Jobs.Gatherer);

    /// <summary>The places for skeps, the first one filled first.</summary>
    public static BlockPos[] Places(BlockCoord a) => new[] { new BlockPos(a.X, a.Y, a.Z), new BlockPos(a.X + 2, a.Y, a.Z), new BlockPos(a.X - 2, a.Y, a.Z) };

    public static bool IsEmptySkep(ItemStack? s) =>
        s?.Collectible?.Code is { Domain: "game" } code && code.Path.StartsWith("skep-") && code.Path.Contains("-empty-");

    private static double Away(TownData town, BlockCoord at) =>
        Math.Sqrt(Math.Pow(at.X - town.Center.X, 2) + Math.Pow(at.Z - town.Center.Z, 2));

    /// <summary>The nearest wild hive seen that has not already been looked for in vain.</summary>
    public static TownFind? WildHive(TownData town) => town.Finds
        .Where(f => f.Kind == Exploration.WildBees && !town.PickedOver.Contains(f.Pos) && Away(town, f.Pos) <= Bees.Furthest
            // Not while a danger is marked beside it
            && !town.Threats.Any(t => t.Pos.DistanceSq(f.Pos.X, t.Pos.Y, f.Pos.Z) <= 40 * 40))
        .OrderBy(f => Away(town, f.Pos)).FirstOrDefault();

    public static bool IsBeeFlower(Block block) => block.Id != 0 && block.Code?.Path.StartsWith("flower-") == true && block.Attributes?.IsTrue("beeFeed") == true;

    /// <summary>Flowers every place in the apiary has within the game's reach.</summary>
    public static int Flowers(IBlockAccessor ba, BlockCoord a)
    {
        int count = 0;
        ba.WalkBlocks(new BlockPos(a.X - 6, a.Y - 3, a.Z - 7), new BlockPos(a.X + 5, a.Y + 3, a.Z + 6), (block, x, y, z) =>
        {
            if (block.Id != 0 && block.Attributes?.IsTrue("beeFeed") == true) count++;
        });
        return count;
    }

    /// <summary>The apiary's places as they stand; null while the ground is not loaded.</summary>
    public static (List<BlockPos> full, List<BlockPos> ripe, List<BlockPos> empty, List<BlockPos> bare)? Look(IBlockAccessor ba, BlockCoord a)
    {
        var (full, ripe, empty, bare) = (new List<BlockPos>(), new List<BlockPos>(), new List<BlockPos>(), new List<BlockPos>());
        foreach (var at in Places(a))
        {
            if (ba.GetChunkAtBlockPos(at) == null) return null;
            var block = ba.GetBlock(at);
            if (block is BlockSkep skep)
            {
                if (skep.IsEmpty()) empty.Add(at);
                else
                {
                    full.Add(at);
                    if (ba.GetBlockEntity(at) is BlockEntityBeehive { Harvestable: true }) ripe.Add(at);
                }
            }
            else if (block.Id == 0 || block.Replaceable >= 6000 && !block.IsLiquid()) bare.Add(at);
        }
        return (full, ripe, empty, bare);
    }

    /// <summary>Chooses ground for the apiary once there are wild bees to start it from: level, clear of the plan, by the most flowers.</summary>
    public static void Plan(IWorldAccessor world, TownData town, List<Rect> taken)
    {
        // The farmhouse's yard is the bee plot (decision 615): taken up as soon as it stands, unless skeps are already out elsewhere
        if (YardWork.Of(town, Core.Building.Design.Farmhouse) is var (yard, level)
            && (town.Apiary is not { } old || !YardWork.In(yard, old) && Look(world.BlockAccessor, old) is { full.Count: 0, empty.Count: 0 }))
        {
            var middle = new BlockPos(yard.X + yard.Width / 2, level + 2, yard.Z + 2);
            if (world.BlockAccessor.GetChunkAtBlockPos(middle) == null) return;
            while (middle.Y > level - 3 && !world.BlockAccessor.GetBlock(middle).SideSolid[BlockFacing.UP.Index]) middle.Y--;
            town.Apiary = new BlockCoord(middle.X, middle.Y + 1, middle.Z);
            world.Logger.Notification("[VintageTowns] {0} will keep bees in the farmhouse yard at {1}", town.Name, town.Apiary);
            return;
        }
        if (town.Apiary != null || town.Layout is not { Valid: true } || Keeper(town) == null || WildHive(town) == null) return;
        long now = world.ElapsedMilliseconds;
        if (looked.TryGetValue(town.Id, out var last) && now - last < 300_000) return;
        looked[town.Id] = now;
        var ba = world.BlockAccessor;
        var p = new BlockPos(0, 0, 0);
        BlockCoord? best = null;
        int most = -1, seen = 0;
        var spots = from x in Enumerable.Range(-Far / 4, Far / 2 + 1)
                    from z in Enumerable.Range(-Far / 4, Far / 2 + 1)
                    where Math.Max(Math.Abs(x), Math.Abs(z)) * 4 >= Near
                    orderby x * x + z * z
                    select (x: town.Center.X + x * 4, z: town.Center.Z + z * 4);
        foreach (var (x, z) in spots)
        {
            if (seen >= Choice) break;
            if (taken.Any(r => x - 3 < r.X + r.Width && x + 4 > r.X && z - 2 < r.Z + r.Depth && z + 3 > r.Z)) continue;
            if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) continue;
            int ground = ba.GetRainMapHeightAt(x, z);
            bool fine = Math.Abs(ground - town.Center.Y) <= 8;
            // The three places and somewhere to stand beside them, all on the level
            for (int ox = -2; ox <= 2 && fine; ox++)
                for (int oz = 0; oz <= 1 && fine; oz++)
                {
                    p.Set(x + ox, ground, z + oz);
                    fine = ba.GetChunkAtBlockPos(p) != null && ba.GetRainMapHeightAt(p.X, p.Z) == ground && MineWork.Ground(ba.GetBlock(p).Code?.Path ?? "")
                        && ba.GetBlock(p.UpCopy(), BlockLayersAccess.Fluid).Id == 0;
                }
            if (!fine) continue;
            seen++;
            var at = new BlockCoord(x, ground + 1, z);
            int flowers = Flowers(ba, at);
            if (flowers > most) (best, most) = (at, flowers);
        }
        if (best == null)
        {
            world.Logger.Notification("[VintageTowns] {0} found no level, open ground for bees yet", town.Name);
            return;
        }
        town.Apiary = best;
        TownRegistry.Record(town, world.Calendar.TotalDays, "The town chose ground to keep bees on.");
        world.Logger.Notification("[VintageTowns] {0} will keep bees at {1}, with {2} flowers about", town.Name, best, most);
    }
}
