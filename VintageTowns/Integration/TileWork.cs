using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Thatch roofs give way to fired tiles, a piece a minute, as the town has them (decision 628). The potter shapes and fires the
/// shingles, a crafter makes roof pieces of them, and the old thatch is taken off.
/// </summary>
public static class TileWork
{
    private static readonly Dictionary<string, bool> wanted = new();
    private static readonly HashSet<string> thatched = new();

    /// <summary>Whether the town still has thatch that tiles could take the place of: its walls wait for its roofs (decision 632).</summary>
    public static bool Thatched(TownData town) => thatched.Contains(town.Id);

    /// <summary>Whether the town has thatch to replace and not yet enough tiles for it.</summary>
    public static bool Wanted(TownData town) => wanted.GetValueOrDefault(town.Id);

    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        if (town.Standing().Count == 0) { wanted[town.Id] = false; return; }
        thatched.Remove(town.Id);
        var slots = town.Holdings.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null).SelectMany(i => i!).Where(s => !s.Empty).ToList();
        var tiles = slots.Where(s => s.Itemstack?.Collectible?.Code is { Domain: "game" } c && Tiles.IsTile(c.Path)).ToList();
        bool? needRidge = null;
        foreach (var b in town.Standing().Where(b => b.Level != 0))
            for (int x = b.Area.X - 1; x <= b.Area.X + b.Area.Width; x++)
                for (int z = b.Area.Z - 1; z <= b.Area.Z + b.Area.Depth; z++)
                {
                    if (ba.GetChunkAtBlockPos(new BlockPos(x, b.Level, z)) == null) continue;
                    for (int y = b.Level + 1; y <= b.Level + 9; y++)
                    {
                        var p = new BlockPos(x, y, z);
                        if (ba.GetBlock(p).Code is not { Domain: "game" } code || !Tiles.IsThatch(code.Path)) continue;
                        foreach (var slot in tiles)
                        {
                            if (Tiles.Instead(code.Path, slot.Itemstack!.Collectible.Code.Path) is not { } path
                                || world.GetBlock(new AssetLocation("game", path)) is not { } block) continue;
                            ba.SetBlock(block.BlockId, p);
                            ba.MarkBlockDirty(p);
                            slot.TakeOut(1);
                            slot.MarkDirty();
                            api.Logger.Notification("[VintageTowns] {0}: a tile laid on the {1} at {2}", town.Name, b.Building, p);
                            wanted[town.Id] = true;
                            thatched.Add(town.Id);
                            return;
                        }
                        needRidge ??= Tiles.IsRidge(code.Path);
                        thatched.Add(town.Id);
                    }
                }
        // Nothing to lay: ask for pieces to be made of whatever shingles are fired. Laying needs no potter, making does
        if (town.Npcs.All(n => n.Job != Jobs.Potter)) { wanted[town.Id] = false; return; }
        int held = tiles.Sum(s => s.StackSize);
        wanted[town.Id] = needRidge != null && held < Tiles.Enough;
        if (needRidge is not { } ridge) return;
        foreach (var colour in Tiles.Colours)
        {
            if (slots.Where(s => s.Itemstack?.Collectible?.Code?.Path == "shingle-burned-" + colour).Sum(s => s.StackSize) < 3) continue;
            var recipe = (ridge ? "tileridge-" : "tile-") + colour;
            if (!mod.CraftOrders.For(town).Any(o => o.RecipeId == recipe)) mod.CraftOrders.Add(town, recipe, 6);
            return;
        }
    }
}
