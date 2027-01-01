using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;

namespace VintageTowns.Integration;

/// <summary>What a town's gatherers and hunters had to work with as it fell asleep, and what is gone from it on waking (decision 665).</summary>
public sealed partial class SleepWork
{
    private const int SpotsKept = 600, PatchesKept = 120, BerriesABush = 4, BushDays = 8, MushroomDays = 10;

    private void CaptureForage(TownData town, SleepState state, Dictionary<string, ItemStack> seen)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        state.Gatherers = town.Npcs.Count(n => n.Job == Jobs.Gatherer);
        state.Hunters = town.Npcs.Count(n => n.Job == Jobs.Hunter);
        state.Helpers = town.Npcs.Count(n => n.Job == Jobs.Builder || n.Job == Jobs.Digger);
        state.Seed = town.Center.X * 31 + town.Center.Z;
        state.Traps = town.Traps.Count;

        if (mod.Gathering is { } finder)
        {
            double Far(BlockPos p) => (double)(p.X - town.Center.X) * (p.X - town.Center.X) + (double)(p.Z - town.Center.Z) * (p.Z - town.Center.Z);
            bool roofing = state.Pieces.Any(p => p.Kind is "roof" or "ridge" or "bed"), thatched = state.Pieces.Any(p => p.Kind is "roof" or "ridge");
            int stands = 0;   // of tule
            var counted = new HashSet<BlockPos>();   // patches overlap: no tuft is counted twice
            int patches = 0;
            foreach (var (kind, pos) in finder.Known(town).OrderBy(s => Far(s.pos)))
            {
                if (kind == GatherKind.Grass)
                {
                    if (!roofing || patches >= PatchesKept || ba.GetChunkAtBlockPos(pos) == null) continue;
                    int dry = (int)Math.Round(GatherFinder.Patch(world, ba, pos, counted, false));
                    if (dry == 0) continue;
                    state.Spots.Add(new SleepSpot { X = pos.X, Y = pos.Y, Z = pos.Z, Kind = "grass", Item = "game:drygrass", Amount = dry });
                    patches++;
                }
                else if (kind == GatherKind.Tule)
                {
                    if (thatched && stands < PatchesKept && ba.GetChunkAtBlockPos(pos) != null && Thatch(pos) is { } tule) { state.Spots.Add(tule); stands++; }
                }
                else if (state.Spots.Count - patches - stands < SpotsKept && Spot(kind, pos) is { } spot) state.Spots.Add(spot);
            }
        }

        if (state.Traps > 0 && world.EntityTypes.FirstOrDefault(t => t.Code.Domain == "game" && t.Code.Path.StartsWith("hare-") && !Hunting.IsYoung(t.Code.Path)) is { } hare)
        {
            foreach (var stack in HunterWork.Drops(world, hare, 1f)) Count(state.TrapCatch, stack.Collectible.Code.ToString(), stack.StackSize);
            Count(state.TrapCatch, "game:fat", 1);
        }
        state.Bait = seen.Where(s => HunterWork.IsBait(world, s.Value)).Select(s => s.Key).ToList();

        // What each thing they may bring in is worth to eat
        var brought = state.Spots.SelectMany(s => new[] { s.Item, s.Also }).Concat(state.TrapCatch.Keys)
            .Concat(new[] { "game:redmeat-raw", "game:redmeat-cooked", "game:poultry-cooked", "game:bushmeat-cooked" });
        foreach (var code in brought.Where(c => c != "").Distinct().ToList())
        {
            if (state.FoodDays.ContainsKey(code) || Stack(code, 1) is not { } stack) continue;
            double satiety = TownFood.Satiety(world, stack, null);
            if (satiety > 0) state.FoodDays[code] = satiety / Math.Max(1, mod.Config.SatietyPerDay);
        }
    }

    /// <summary>A stand of tule and the thatch a knife gets from it.</summary>
    private SleepSpot? Thatch(BlockPos pos)
    {
        var drop = api.World.BlockAccessor.GetBlock(pos).Drops?.FirstOrDefault(d => d.ResolvedItemstack?.Collectible.Code.ToString() == "game:thatch");
        return drop == null ? null : new SleepSpot { X = pos.X, Y = pos.Y, Z = pos.Z, Kind = "tule", Item = "game:thatch", Amount = Math.Max(1, (int)Math.Round(drop.Quantity.avg)) };
    }

    private SleepSpot? Spot(GatherKind kind, BlockPos pos)
    {
        var ba = api.World.BlockAccessor;
        var block = ba.GetBlock(pos);
        var spot = new SleepSpot { X = pos.X, Y = pos.Y, Z = pos.Z };
        if (kind == GatherKind.Berries)
        {
            if (TownFoodStock.ItemOf(block, kind) is not { } fruit || ba.GetBlockEntity(pos)?.GetBehavior<BEBehaviorFruitingBush>() == null) return null;
            spot.Kind = "berries";
            spot.Item = fruit;
            spot.Amount = BerriesABush;
            spot.Regrow = BushDays;
            if (!GatherFinder.BushIsRipe(ba, pos)) spot.DaysLeft = BushDays / 2;
            return spot;
        }
        if (kind is not (GatherKind.Mushroom or GatherKind.Loose or GatherKind.WildCrop)) return null;
        var drops = (block.Drops ?? Array.Empty<BlockDropItemStack>()).Where(d => d.ResolvedItemstack != null).ToList();
        var main = drops.FirstOrDefault(d => !d.ResolvedItemstack!.Collectible.Code.Path.StartsWith("seeds-")) ?? drops.FirstOrDefault();
        if (main == null) return null;
        static int Of(BlockDropItemStack d) => Math.Max(1, (int)Math.Round(d.Quantity.avg));
        spot.Kind = kind == GatherKind.Mushroom ? "mushroom" : kind == GatherKind.Loose ? "loose" : "crop";
        spot.Item = main.ResolvedItemstack!.Collectible.Code.ToString();
        spot.Amount = Of(main);
        if (kind == GatherKind.Mushroom) spot.Regrow = MushroomDays;
        if (drops.FirstOrDefault(d => d != main && d.ResolvedItemstack!.Collectible.Code.Path.StartsWith("seeds-")) is { } seed)
        {
            spot.Also = seed.ResolvedItemstack!.Collectible.Code.ToString();
            spot.AlsoAmount = Of(seed);
        }
        return spot;
    }

    /// <summary>What was taken and has not grown again is taken from the land, where the land is loaded.</summary>
    private void Forage(TownData town, SleepState sleep)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        int taken = 0;
        foreach (var spot in sleep.Spots.Where(s => s.Picked && (s.Regrow == 0 || s.DaysLeft > 0)))
        {
            var pos = new BlockPos(spot.X, spot.Y, spot.Z);
            if (ba.GetChunkAtBlockPos(pos) == null) continue;
            if (spot.Kind == "berries")
            {
                if (!GatherFinder.BushIsRipe(ba, pos)) continue;
                GatherFinder.PickBerries(world, ba, pos);   // the fruit is in the chests already
            }
            else if (spot.Kind == "grass") { if (GatherFinder.Patch(world, ba, pos, null, true) == 0) continue; }
            else if (spot.Kind == "tule")
            {
                // Cut with a knife the roots stay
                var plant = ba.GetBlock(pos);
                if (plant.Code?.Path.StartsWith("tallplant-tule-land-normal") != true || world.GetBlock(plant.CodeWithVariant("state", "harvested")) is not { } stubble) continue;
                ba.SetBlock(stubble.BlockId, pos);
            }
            else if (ba.GetBlock(pos).Drops?.Any(d => d.ResolvedItemstack?.Collectible.Code.ToString() == spot.Item) == true) ba.SetBlock(0, pos);
            else continue;
            taken++;
        }
        // Today's hunt and today's traps have had their turn
        int today = (int)world.Calendar.TotalDays + 1;
        foreach (var npc in town.Npcs) npc.ForagedOnDayPlusOne = today;
        town.TrapRollDay = today;
        if (taken > 0) api.Logger.Notification("[VintageTowns] {0}: {1} gathering spot(s) picked over", town.Name, taken);
    }
}
