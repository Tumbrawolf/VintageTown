using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// A town a new world gives already built, in part or in full (decision 657): more people, its buildings put up one at a time,
/// its roads laid and its stores filled. What each stage comes with is still rough.
/// </summary>
public static class BuiltUp
{
    private const int Tries = 10, PartlyBuildings = 3;
    private static readonly Dictionary<string, int> tries = new();
    private static readonly HashSet<string> skipped = new();

    private static readonly (string code, int count, int slots)[] Stores =
    {
        ("grain-rye", 64, 2), ("grain-spelt", 64, 1), ("vegetable-turnip", 32, 1), ("vegetable-carrot", 32, 1), ("redmeat-cured", 32, 1),
        ("firewood", 32, 1), ("log-placed-oak-ud", 64, 1), ("plank-oak", 64, 1), ("stick", 64, 1), ("stone-granite", 64, 1), ("drygrass", 64, 1),
    };

    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (town.BuildUp == 0 && town.PastFall != 0) { PastWork.Fall(api, town); return; }
        if (town.BuildUp == 0 || town.LonghouseOwed || town.FoundingOwed || mod.Stakes is not { } stakes || mod.SiteWork is not { } work) return;
        if (town.Layout is not { Valid: true }) { town.BuildUp = 0; return; }
        if (api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(town.Center.X, town.Center.Y, town.Center.Z)) == null) return;
        bool whole = town.BuildUp == WorldTownPlan.Full;
        if (town.PastYears == 0) Settle(api, mod, town, whole ? 12 : 8);   // a past says who lives there

        // A finished building stays on as the site until the next is staked
        var site = town.Site;
        if (site != null && (site.Level == 0 || work.HasWork(town)))
        {
            if (FoundingHouse.PutUp(api, mod, town) is not { } left) return;   // its land is not all loaded yet
            if (!left) { tries.Remove(town.Id); return; }
            if ((tries[town.Id] = tries.GetValueOrDefault(town.Id) + 1) < Tries) return;
            api.Logger.Notification("[VintageTowns] {0}: the {1} is left to the builders", town.Name, site.Building);
        }
        else if (whole || town.Built.Count + (site != null ? 1 : 0) < PartlyBuildings)
        {
            // The cellar and the food building over it are the town's own to dig
            foreach (var key in BuildOrder.Wanted(town, false).Where(k => k != BuildOrder.Cellar && !skipped.Contains(town.Id + k)))
            {
                string said = stakes.Set(town, Design.Of(key));
                if (town.Site != site) return;
                skipped.Add(town.Id + key);
                api.Logger.Notification("[VintageTowns] {0} starts without a {1}: {2}", town.Name, key, said);
            }
        }

        int paved = Pave(api, mod, town), stacks = Stock(api, town, whole);
        town.BuildUp = 0;
        if (town.PastYears == 0)
            TownRegistry.Record(town, api.World.Calendar.TotalDays, whole ? "The town starts fully built." : "The town starts partly built.");
        api.Logger.Notification("[VintageTowns] {0} is built up: {1} buildings, {2} people, {3} road cells laid, {4} stacks stocked", town.Name, town.Built.Count + (town.Site != null ? 1 : 0),
            town.Npcs.Count, paved, stacks);
    }

    /// <summary>Brings the town up to so many people.</summary>
    private static void Settle(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, int people)
    {
        if (mod.Config.MaxTownPopulation > 0) people = Math.Min(people, mod.Config.MaxTownPopulation);
        if (mod.Spawner is not { } spawner || mod.Walkers is not { } walkers) return;
        for (int r = 2; r <= 10 && town.Npcs.Count < people; r++)
            for (int dx = -r; dx <= r && town.Npcs.Count < people; dx += 2)
                for (int up = -1; up <= 2; up++)
                    if (walkers.Standable(town.Center.X + dx, town.Center.Y + up, town.Center.Z + r))
                    {
                        spawner.CreateAndSpawn(town, new Vec3d(town.Center.X + dx + 0.5, town.Center.Y + up, town.Center.Z + r + 0.5));
                        break;
                    }
    }

    /// <summary>Lays the square and roads at once, as far as plain earth does it.</summary>
    private static int Pave(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (mod.Roads is not { } roads || api.World.GetBlock(new AssetLocation("game:packeddirt")) is not { } earth) return 0;
        int all = 0;
        var slot = new DummySlot();
        var earthSlots = new ItemSlot[] { slot };
        for (int pass = 0; pass < 3; pass++)   // a cell can wait on its neighbour
        {
            roads.Invalidate(town);
            int laid = 0;
            foreach (var cell in roads.Remaining(town).cells.ToList())
            {
                slot.Itemstack = new ItemStack(earth, 999);
                if (roads.Pave(town, cell, earthSlots, new List<ItemStack>(), _ => Array.Empty<ItemStack>())) laid++;
            }
            all += laid;
            if (laid == 0) break;
        }
        return all;
    }

    /// <summary>A lived-in town has chests and something in them.</summary>
    private static int Stock(ICoreServerAPI api, TownData town, bool whole)
    {
        var world = api.World;
        if (world.GetBlock(new AssetLocation("game:chest-east")) is { } chest)
            for (int i = 0; i < (whole ? 8 : 4) && ChestMaker.Spot(world, town) is { } at; i++)
            {
                var stack = new ItemStack(chest);
                stack.Attributes.SetString("type", "normal-generic");
                if (!ChestMaker.Place(api, town, new DummySlot(stack), at)) break;
            }

        var free = new Queue<ItemSlot>(town.Storage.Select(at => TownStorage.Inventory(world, at)).Where(i => i != null).SelectMany(i => i!).Where(s => s.Empty));
        int put = 0;
        void Put(CollectibleObject? thing, int count)
        {
            if (thing == null || free.Count == 0) return;
            var slot = free.Dequeue();
            slot.Itemstack = new ItemStack(thing, Math.Min(count, thing.MaxStackSize));
            slot.MarkDirty();
            put++;
        }
        foreach (var (code, count, slots) in Stores)
        {
            var at = new AssetLocation("game", code);
            for (int i = 0; i < slots * (whole ? 2 : 1); i++) Put((CollectibleObject?)world.GetItem(at) ?? world.GetBlock(at), count);
        }
        foreach (var code in Bootstrap.StarterTools) Put(world.GetItem(new AssetLocation("game", code)), 1);   // and a spare of each tool
        return put;
    }
}
