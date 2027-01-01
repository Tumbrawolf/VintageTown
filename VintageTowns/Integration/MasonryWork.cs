using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// Once the roofs are done, plank, earth and stone walls give way to brick, a block a minute (decision 632). The potter shapes and
/// fires the bricks; lime, mortar and brickwork are made to order; lime and sand are gone out for when there is none.
/// </summary>
public static class MasonryWork
{
    private static readonly Dictionary<string, (bool bricks, bool lime, bool sand)> wants = new();

    /// <summary>Whether the potter should be keeping fired bricks.</summary>
    public static bool Wanted(TownData town) => wants.GetValueOrDefault(town.Id).bricks;

    /// <summary>The kinds of find a gatherer would go out to for the mortar.</summary>
    public static string[] Errands(TownData town, string job)
    {
        var (_, lime, sand) = wants.GetValueOrDefault(town.Id);
        if (job != Jobs.Gatherer) return Array.Empty<string>();
        var kinds = new List<string>();
        if (lime) kinds.AddRange(new[] { Exploration.LimeStone, Exploration.Shells });
        if (sand) kinds.Add(Exploration.Sand);
        return kinds.ToArray();
    }

    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        wants[town.Id] = default;
        // Roofs first, and nothing without a potter to fire the bricks
        if (TileWork.Thatched(town) || town.Npcs.All(n => n.Job != Jobs.Potter)) return;

        BlockPos? first = null;
        string where = "";
        int left = 0;
        foreach (var b in town.Standing().Where(b => b.Level != 0))
        {
            var area = new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth);
            foreach (var (x, up, z) in WallPlan.Walls(area, (Facing)b.Faces, Design.Of(b.Building).Doors))
            {
                var p = new BlockPos(x, b.Level + up, z);
                if (ba.GetChunkAtBlockPos(p) == null || ba.GetBlock(p).Code is not { Domain: "game" } code || !Brickwork.Replaces(code.Path)) continue;
                left++;
                if (first == null) (first, where) = (p, b.Building);
            }
        }
        if (first == null) return;

        var slots = town.Holdings.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null).SelectMany(i => i!).Where(s => !s.Empty).ToList();
        if (slots.FirstOrDefault(s => s.Itemstack?.Block?.Code is { Domain: "game" } c && Brickwork.IsBrick(c.Path)) is { } brick)
        {
            ba.SetBlock(brick.Itemstack!.Block.BlockId, first);
            ba.MarkBlockDirty(first);
            brick.TakeOut(1);
            brick.MarkDirty();
            api.Logger.Notification("[VintageTowns] {0}: brickwork laid in the wall of the {1} at {2}", town.Name, where, first);
            wants[town.Id] = (left > 1, false, false);
            return;
        }

        var held = new Dictionary<string, int>();
        foreach (var s in slots)
            if (s.Itemstack?.Collectible?.Code is { Domain: "game" } c) held[c.Path] = held.GetValueOrDefault(c.Path) + s.StackSize;
        var (lime, sand) = Brickwork.Short(held);
        wants[town.Id] = (true, lime, sand);
        if (Brickwork.NextOrder(held, left, town.Quern != null) is { } recipe && !mod.CraftOrders.For(town).Any(o => o.RecipeId == recipe))
            mod.CraftOrders.Add(town, recipe, 4);
    }
}
