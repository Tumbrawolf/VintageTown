using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Puts a town to sleep when no player is near and wakes it when one comes (decision 663). Falling asleep, its stores, fields and
/// trees are noted; asleep, it is lived through a day at a time; waking, the chests, crops and trees are made to match.
/// </summary>
public sealed partial class SleepWork
{
    /// <summary>A town falls asleep only once it has been left this long, and this much further off than where it wakes.</summary>
    private const long LeftForMs = 60_000;
    private const int Further = 64, TreeReach = 96;

    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    private readonly Dictionary<string, long> leftSince = new();

    public SleepWork(ICoreServerAPI api, VintageTownsModSystem mod) { this.api = api; this.mod = mod; }

    /// <summary>The most time one pass spends living through the days of far towns, in milliseconds.</summary>
    private const double Budget = 20;
    /// <summary>Past this many sleeping towns their daily lines go to the debug log only.</summary>
    private const int Chatty = 10;
    private readonly Dictionary<string, int> livedNow = new();
    private double slowedUntil;
    /// <summary>What living through sleeping days has cost since last zeroed, for the load test.</summary>
    public static double SpentMs;
    public static int DaysLived;

    /// <summary>Lives through days for the towns nobody is near, as many as fit in the budget.</summary>
    private void LiveDays(int today)
    {
        livedNow.Clear();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var calendar = api.World.Calendar;
        var due = SleepQueue.Due(mod.Towns.Towns.Where(t => t.Sleep != null && !t.Unseen), t => today - t.Sleep!.Day,
            t => (calendar.TotalHours - t.LastAwakeTotalHours) / calendar.HoursPerDay, calendar.TotalDays < slowedUntil);
        int done = 0;
        foreach (var town in due)
        {
            if (done > 0 && clock.Elapsed.TotalMilliseconds > Budget) break;
            livedNow[town.Id] = town.Sleep!.Advance(today, People(town, town.Sleep));
            DaysLived += livedNow[town.Id];
            done++;
        }
        if (done > 0) SpentMs += clock.Elapsed.TotalMilliseconds;
        if (done < due.Count) slowedUntil = calendar.TotalDays + 1;
    }

    private bool PlayerWithin(TownData town, double range) => api.World.AllOnlinePlayers.Any(p => p.Entity?.Pos is { } at
        && (at.X - town.Center.X) * (at.X - town.Center.X) + (at.Z - town.Center.Z) * (at.Z - town.Center.Z) <= range * range);

    private bool Loaded(BlockCoord c) => api.World.BlockAccessor.GetChunkAtBlockPos(c.X, c.Y, c.Z) != null;

    public void Run()
    {
        int distance = mod.Config.SleepDistance, today = (int)api.World.Calendar.TotalDays;
        LiveDays(today);
        Strays();
        bool chatty = mod.Towns.Towns.Count(t => t.Sleep != null) <= Chatty;
        System.Action<string, object[]> log = chatty ? api.Logger.Notification : api.Logger.Debug;
        foreach (var town in mod.Towns.Towns)
        {
            bool wanted = distance > 0 && !PlayerWithin(town, town.Sleep == null ? distance + Further : distance);
            if (!wanted) town.Unseen = false;
            if (town.Sleep is not { } sleep)
            {
                // A town still being founded or built up is left to finish
                if (!wanted || town.Npcs.Count == 0 || town.LonghouseOwed || town.FoundingOwed || town.BuildUp != 0) { leftSince.Remove(town.Id); continue; }
                long now = api.World.ElapsedMilliseconds;
                if (!leftSince.TryGetValue(town.Id, out long since)) leftSince[town.Id] = now;
                else if (now - since >= LeftForMs && Capture(town) is { } state)
                {
                    town.Sleep = state;
                    leftSince.Remove(town.Id);
                    api.Logger.Notification("[VintageTowns] {0}: asleep with {1} cellar step(s), {2} kiln(s), {3} barrel(s), {4} skep(s) and {5} without a coat",
                        town.Name, state.Cellar.Count, state.Kilns, state.Barrels.Count, state.Hives.Count, state.Coatless.Count);
                    api.Logger.Notification("[VintageTowns] {0} falls asleep: {1} kinds of goods, {2} plots, {3} trees, {4} gathering spots, {5} traps, {6} to dig, {7} to mine, {8} to build", town.Name,
                        state.Start.Count, state.Plots.Count, state.Trees.Count, state.Spots.Count, state.Traps, state.Digs.Count, state.Mines.Count, state.Pieces.Count);
                }
                continue;
            }
            if (town.Unseen) { sleep.Day = today; continue; }
            // A town someone is coming to is caught up at once
            int lived = livedNow.GetValueOrDefault(town.Id);
            if (!wanted && today > sleep.Day) lived += sleep.Advance(today, People(town, sleep));
            if (lived > 0)
                log("[VintageTowns] {0} sleeps on: {1} day(s), so far {2} harvested, {3} felled, {4} gathered, {5} raw meat, {6} dug, {7} mined and {8} built; {9:0}% unfed",
                    new object[] { town.Name, lived, sleep.Harvested, sleep.Felled, sleep.Picked, sleep.Meat, sleep.Dug, sleep.Mined, sleep.Built, sleep.Hungry * 100 });
            if (lived > 0)
                log("[VintageTowns] {0}: so far {1} pot(s) and brick(s) worked, {2} piece(s) of metalwork, {3} coat(s) and {4} honeycomb",
                    new object[] { town.Name, sleep.Potted, sleep.Smithed, sleep.Coats.Count, sleep.Comb });
            if (lived > 0 && sleep.Paved > 0) log("[VintageTowns] {0}: so far {1} road cell(s)", new object[] { town.Name, sleep.Paved });
            if (wanted)
            {
                sleep.Waking = false;
                Scouting(town, sleep);
                if (sleep.Staking) sleep.Staking = !Stake(town, sleep);
                else if (lived > 0) sleep.Staking = TimeToStake(sleep, today);
                continue;
            }
            sleep.Staking = false;
            stakingSince.Remove(town.Id);
            ahead.Remove(town.Id);
            looking.Remove(town.Id);
            if (!sleep.Waking)
            {
                sleep.Waking = true;
                // Set before the townspeople are back, or they would eat for the days already lived through
                double hours = api.World.Calendar.TotalHours;
                foreach (var npc in town.Npcs) Needs.SetHunger(npc, 0.25 + 0.75 * sleep.Hungry, hours);
                town.LastAwakeTotalHours = hours;
            }
            if (Match(town, sleep))
            {
                town.Sleep = null;
                api.Logger.Notification("[VintageTowns] {0} wakes", town.Name);
            }
        }
    }

    // ---- falling asleep ----

    private SleepState? Capture(TownData town)
    {
        var world = api.World;
        var farms = WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas;
        // Never count half a town
        if (!town.Holdings.All(Loaded) || farms.Any(a => !Loaded(new BlockCoord(a.MinX, FieldPlanner.SurfaceY(a), a.MinZ)) || !Loaded(new BlockCoord(a.MaxX, FieldPlanner.SurfaceY(a), a.MaxZ))))
            return null;

        var state = new SleepState
        {
            Day = (int)world.Calendar.TotalDays, Mouths = town.Mouths, SeedsPerTree = mod.Config.SeedsPerTree,
            FoodWanted = Core.Layout.AreaPlanner.PlotsWanted(town.Mouths), OtherWanted = Core.Layout.AreaPlanner.OtherPlotsWanted(town.Mouths),
        };
        CountHands(town, state);
        SupplyLog.Trim(town);
        var ba = world.BlockAccessor;
        var seen = new Dictionary<string, ItemStack>();
        // What people are carrying is put away first; whatever there is no room for stays with them and is counted all the same
        foreach (var person in api.World.LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id).ToList())
        {
            var held = person.Carry?.ToList() ?? new List<ItemSlot>();
            if (person.RightHandItemSlot is { } right) held.Add(right);
            if (person.LeftHandItemSlot is { } left) held.Add(left);
            foreach (var slot in held)
            {
                if (slot.Empty) continue;
                Stow(town, slot);
                slot.MarkDirty();
                if (slot.Itemstack is not { } kept || KitchenWork.HasMeal(world, kept)) continue;
                Count(state.Start, kept.Collectible.Code.ToString(), kept.StackSize);
                seen[kept.Collectible.Code.ToString()] = kept;
            }
            person.SaveCarry();
        }
        foreach (var at in town.Holdings.Distinct())
        {
            if (TownStorage.Inventory(world, at) is not { } inventory) continue;
            foreach (var slot in inventory)
            {
                if (slot.Itemstack is not { } stack) continue;
                if (KitchenWork.HasMeal(world, stack)) { Count(state.Start, SleepDay.Meal, (int)KitchenWork.Servings(world, stack)); continue; }
                string code = stack.Collectible.Code.ToString();
                Count(state.Start, code, stack.StackSize);
                seen[code] = stack;
            }
        }
        state.FoodDays[SleepDay.Meal] = 1;

        var types = new HashSet<string>(state.Start.Keys.Where(k => k.StartsWith("game:seeds-")).Select(k => k.Substring("game:seeds-".Length)));
        double nominal = 0, actual = 0;   // days the planted crops should take, and what their soil makes of it
        foreach (var area in farms)
            for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                {
                    var pos = new BlockPos(x, FieldPlanner.SurfaceY(area), z);
                    if (ba.GetBlockEntity(pos) is not BlockEntityFarmland farm) continue;
                    var plot = new SleepPlot { X = x, Y = pos.Y, Z = z, Spare = Farming.IsOtherPlot(z, area.MaxZ, area.Depth) };
                    if (town.PlotCrops.TryGetValue(Farming.PlotKey(x, pos.Y, z), out string? last)) plot.LastCrop = last;
                    if (farm.Nutrients is { Length: >= 3 } has) plot.Nutrients = new[] { has[0], has[1], has[2] };
                    if (ba.GetBlock(pos.UpCopy()) is BlockCrop crop && crop.Variant["type"] is { } type && int.TryParse(crop.Variant["stage"], out int stage)
                        && crop.CropProps is { } props)
                    {
                        plot.Crop = type;
                        // Poor soil is slow: the game's own time for this plot, not the crop's best. Water is not counted: a sleeping
                        // town's fields are taken as fully watered (decision 740)
                        double perStage = farm.GetHoursForNextStage(), perDay = world.Calendar.HoursPerDay;
                        var growing = new TreeAttribute();
                        farm.ToTreeAttributes(growing);
                        double toNext = Math.Clamp(growing.GetDouble("totalHoursForNextStage") - world.Calendar.TotalHours, 0, perStage);
                        int stagesLeft = Math.Max(0, props.GrowthStages - stage);
                        plot.DaysLeft = stagesLeft == 0 ? 0 : (int)Math.Ceiling((toNext + (stagesLeft - 1) * perStage) / perDay);
                        nominal += GrowDays(props);
                        actual += perStage * props.GrowthStages / perDay;
                        types.Add(type);
                    }
                    state.Plots.Add(plot);
                }
        foreach (var type in types)
            if (Facts(type) is { } facts) state.Crops.Add(facts);
        if (nominal > 0) state.Slowness = (float)Math.Clamp(actual / nominal, 1, 5);
        state.Storehouse = Discards.StorehouseRoom(world, town);
        api.Logger.Notification("[VintageTowns] {0}: crops grow {1:0.0} times as long as at their best", town.Name, state.Slowness);

        foreach (var code in state.Start.Keys.Concat(state.Crops.SelectMany(c => new[] { c.Produce, c.Also })).Distinct().ToList())
        {
            if (code is "" or SleepDay.Meal) continue;
            var stack = seen.GetValueOrDefault(code) ?? Stack(code, 1);
            double satiety = stack == null ? 0 : TownFood.Satiety(world, stack, null);
            if (satiety > 0) state.FoodDays[code] = satiety / Math.Max(1, mod.Config.SatietyPerDay);
        }

        if (state.Woodcutters > 0 && mod.Trees is { } trees)
        {
            foreach (var at in trees.Candidates(town, TreeReach))
            {
                if (ba.GetBlock(at).Variant["wood"] is not { } wood) continue;
                state.Trees.Add(new SleepTree { X = at.X, Y = at.Y, Z = at.Z, Wood = wood });
                state.Woodland.Standing[wood] = state.Woodland.Standing.GetValueOrDefault(wood) + 1;
            }
            // Woods differ: a few of the town's own trees say what one is worth here
            var sizes = state.Trees.Take(12).Select(t => trees.GetTree(town, new BlockPos(t.X, t.Y, t.Z), false, out _, true))
                .Where(parts => parts != null).Select(parts => parts!.Count(p => trees.IsLog(ba.GetBlock(p)))).Where(n => n > 0).ToList();
            if (sizes.Count > 0) state.Woodland.LogsEach = (int)Math.Round(sizes.Average());
            api.Logger.Notification("[VintageTowns] {0}: a tree here gives about {1} logs, by {2} looked at", town.Name, state.Woodland.LogsEach, sizes.Count);
        }

        CaptureBuilding(town, state);   // first: the gatherers cut grass only if the site wants it
        CaptureForage(town, state, seen);
        CaptureDigging(town, state);
        CaptureCellars(town, state);
        CaptureRoads(town, state);
        state.NextTrip = state.Day + 1;
        CaptureTrades(town, state, seen);
        foreach (var order in mod.CraftOrders.For(town)) state.Orders.Add(new SleepOrder { Recipe = order.RecipeId, Left = order.Remaining });
        Climate(town, state);
        return state;
    }

    private static void Count(Dictionary<string, int> into, string code, int n) => into[code] = into.GetValueOrDefault(code) + n;

    /// <summary>Puts a stack into the town's storage, where that kind of thing belongs.</summary>
    private void Stow(TownData town, ItemSlot from)
    {
        var near = new Vec3d(town.Center.X, town.Center.Y, town.Center.Z);
        for (int tries = 0; tries < 20 && !from.Empty; tries++)
            if (TownStorage.FindNearestWithRoomFor(api.World, town, near, from) is not { } best || TownStorage.DepositSlot(api.World, best, from) == 0) break;
    }

    private ItemStack? Stack(string code, int count)
    {
        var at = new AssetLocation(code);
        return api.World.GetItem(at) is { } item ? new ItemStack(item, count) : api.World.GetBlock(at) is { } block ? new ItemStack(block, count) : null;
    }

    private int GrowDays(BlockCropProperties props) => Math.Max(1, (int)Math.Ceiling(
        props.TotalGrowthDays > 0 ? props.TotalGrowthDays / 12.0 * api.World.Calendar.DaysPerMonth : props.TotalGrowthMonths * api.World.Calendar.DaysPerMonth));

    /// <summary>What the game's own crop blocks say of a crop: how long, what comes of it, and what harms it.</summary>
    private CropFacts? Facts(string type)
    {
        if (api.World.GetBlock(new AssetLocation("game", $"crop-{type}-1")) is not BlockCrop { CropProps: { } props }
            || api.World.GetBlock(new AssetLocation("game", $"crop-{type}-{props.GrowthStages}")) is not { } ripe) return null;
        var drops = (ripe.Drops ?? Array.Empty<BlockDropItemStack>()).Where(d => d.ResolvedItemstack != null).ToList();
        var yields = drops.Where(d => !d.ResolvedItemstack!.Collectible.Code.Path.StartsWith("seeds-")).OrderByDescending(d => d.Quantity.avg).ToList();
        var seeds = drops.FirstOrDefault(d => d.ResolvedItemstack!.Collectible.Code.Path.StartsWith("seeds-"));
        if (yields.Count == 0) return null;
        static int Of(BlockDropItemStack d) => Math.Max(1, (int)Math.Round(d.Quantity.avg));
        return new CropFacts(type, GrowDays(props), yields[0].ResolvedItemstack!.Collectible.Code.ToString(), Of(yields[0]), "game:seeds-" + type, seeds == null ? 1 : Of(seeds),
            props.ColdDamageBelow, Math.Max(0, (int)props.RequiredNutrient), props.NutrientConsumption,
            yields.Count > 1 ? yields[1].ResolvedItemstack!.Collectible.Code.ToString() : "", yields.Count > 1 ? Of(yields[1]) : 0)
        { Other = drops.Any(d => !d.ResolvedItemstack!.Collectible.Code.Path.StartsWith("seeds-") && TownFood.Satiety(api.World, d.ResolvedItemstack!, null) <= 0) };
    }

    /// <summary>The year ahead as the game has it for the town: the cold of each night and which days are winter.</summary>
    private void Climate(TownData town, SleepState state)
    {
        var calendar = api.World.Calendar;
        int year = Math.Max(1, calendar.DaysPerYear), today = (int)calendar.TotalDays;
        var at = new BlockPos(town.Center.X, town.Center.Y, town.Center.Z);
        state.NightLow = new float[year];
        state.Winter = new bool[year];
        for (int d = today; d < today + year; d++)
        {
            var climate = api.World.BlockAccessor.GetClimateAt(at, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, d + 4.0 / calendar.HoursPerDay);
            state.NightLow[d % year] = climate?.Temperature ?? 10;
        }
        // Winter is taken as the coldest quarter of the year
        var coldest = state.NightLow.OrderBy(t => t).ElementAt(year / 4);
        for (int i = 0; i < year; i++) state.Winter[i] = state.NightLow[i] <= coldest;
    }

    // ---- waking ----

    /// <summary>Makes chests, fields and trees match what happened. False until all the land it needs has loaded.</summary>
    private bool Match(TownData town, SleepState sleep)
    {
        if (!town.Holdings.All(Loaded) || sleep.Digs.Concat(sleep.Mines).Any(d => d.Done && !Loaded(new BlockCoord(d.X, d.Y, d.Z)))
            || sleep.Pieces.Concat(sleep.Cellar).Any(p => p.Done && !Loaded(new BlockCoord(p.X, p.Y, p.Z)))
            || town.Npcs.Any(n => sleep.Joined.Contains(n.Id) && n.HasBed && !Loaded(n.Bed))
            || sleep.Roads.Any(p => p.Done && !Loaded(new BlockCoord(p.X, p.Y, p.Z)))
            || sleep.Barrels.Any(b => b.Changed && !Loaded(new BlockCoord(b.X, b.Y, b.Z))) || sleep.Hives.Any(h => h.Taken && !Loaded(new BlockCoord(h.X, h.Y, h.Z))) || sleep.Plots.Any(p => !Loaded(new BlockCoord(p.X, p.Y, p.Z))) || sleep.Trees.Any(t => !Loaded(new BlockCoord(t.X, t.Y, t.Z))))
            return false;
        Chests(town, sleep);
        Fields(town, sleep);
        Woods(town, sleep);
        Forage(town, sleep);
        Dug(town, sleep);
        Cellars(town, sleep);
        Built(town, sleep);
        Paved(town, sleep);
        Crafts(town, sleep);
        Orders(town, sleep);
        Departures(town, sleep);
        Arrivals(town, sleep);
        return true;
    }

    private void Chests(TownData town, SleepState sleep)
    {
        var world = api.World;
        var stores = town.Holdings.Distinct().Select(h => TownStorage.Inventory(world, h)).Where(i => i != null).Select(i => i!).ToList();
        int taken = 0, added = 0, lost = 0;
        foreach (var (code, change) in sleep.Account().Changes())
        {
            if (change < 0)
            {
                int left = -change;
                foreach (var slot in stores.SelectMany(s => s))
                {
                    if (left <= 0) break;
                    if (slot.Itemstack is not { } stack) continue;
                    if (code == SleepDay.Meal)
                    {
                        if (!KitchenWork.HasMeal(world, stack) || KitchenWork.EmptyPot(world, stack) is not { } pot) continue;
                        left -= (int)Math.Max(1, KitchenWork.Servings(world, stack));
                        slot.Itemstack = pot;
                    }
                    else
                    {
                        if (stack.Collectible.Code.ToString() != code || KitchenWork.HasMeal(world, stack)) continue;
                        int n = Math.Min(left, slot.StackSize);
                        slot.TakeOut(n);
                        left -= n;
                        taken += n;
                    }
                    slot.MarkDirty();
                }
                if (left > 0 && code != SleepDay.Meal) lost += left;   // it had spoiled
            }
            else if (code != SleepDay.Meal && Stack(code, 1) is { } one)   // cooked food made and not eaten has gone off
            {
                for (int left = change; left > 0;)
                {
                    var stack = one.Clone();
                    stack.StackSize = Math.Min(left, Math.Max(1, stack.Collectible.MaxStackSize));
                    left -= stack.StackSize;
                    added += stack.StackSize;
                    var source = new DummySlot(stack);
                    Stow(town, source);
                    // With no room it is set down by the first store, for someone to carry in
                    if (!source.Empty && town.Holdings.FirstOrDefault() is { } by) world.SpawnItemEntity(source.Itemstack, new Vec3d(by.X + 0.5, by.Y + 1, by.Z + 0.5));
                }
            }
        }
        api.Logger.Notification("[VintageTowns] {0}: {1} goods taken from the chests and {2} put in{3}", town.Name, taken, added, lost > 0 ? $", {lost} had already gone" : "");
    }

    private void Fields(TownData town, SleepState sleep)
    {
        var ba = api.World.BlockAccessor;
        var facts = sleep.Crops.ToDictionary(c => c.Type);
        foreach (var plot in sleep.Plots)
        {
            var farm = new BlockPos(plot.X, plot.Y, plot.Z);
            var over = farm.UpCopy();
            var there = ba.GetBlock(over);
            if (plot.LastCrop != null) town.PlotCrops[Farming.PlotKey(plot.X, plot.Y, plot.Z)] = plot.LastCrop;
            // Only a crop or open air is changed: whatever else has been put there is left
            if (ba.GetBlockEntity(farm) is not BlockEntityFarmland land || there is not BlockCrop && there.Replaceable < 6000 && there.Code.Path != "deadcrop") continue;
            if (plot.Crop == null)
            {
                if (there is BlockCrop) ba.SetBlock(0, over);
                Settle(land, null);
                continue;
            }
            if (!facts.TryGetValue(plot.Crop, out var crop) || api.World.GetBlock(new AssetLocation("game", $"crop-{plot.Crop}-1")) is not BlockCrop { CropProps: { } props }) continue;
            int stage = Math.Clamp(props.GrowthStages - (int)Math.Ceiling(plot.DaysLeft / (double)Math.Max(1f, crop.GrowDays * sleep.Slowness) * props.GrowthStages), 1, props.GrowthStages);
            if (api.World.GetBlock(new AssetLocation("game", $"crop-{plot.Crop}-{stage}")) is { } block && there.BlockId != block.BlockId) ba.SetBlock(block.BlockId, over);
            Settle(land, props);
        }
    }

    /// <summary>
    /// Farmland makes up for the time it was not looked at by growing its crop all at once. The days have been lived through here
    /// already, so it is told it is up to date.
    /// </summary>
    private void Settle(BlockEntityFarmland land, BlockCropProperties? crop)
    {
        var tree = new TreeAttribute();
        land.ToTreeAttributes(tree);
        double now = api.World.Calendar.TotalHours;
        tree.SetDouble("totalHoursFertilityCheck", now);
        if (crop != null)
        {
            tree.SetDouble("totalHoursForNextStage", now + GrowDays(crop) * api.World.Calendar.HoursPerDay / (double)Math.Max(1, crop.GrowthStages));
            foreach (var harm in new[] { "ripeCropExposedToFrost", "unripeCropExposedToFrost", "unripeHeatDamaged" }) tree.SetBool(harm, false);
        }
        land.FromTreeAttributes(tree, api.World);
        land.MarkDirty(true);
    }

    /// <summary>As many of the noted trees are taken down as were felled, and those still young are stood as saplings where they were.</summary>
    private void Woods(TownData town, SleepState sleep)
    {
        if (mod.Trees is not { } trees || sleep.Felled == 0) return;
        var ba = api.World.BlockAccessor;
        int left = sleep.Felled, young = sleep.Woodland.Saplings.Count, felled = 0, planted = 0;
        foreach (var tree in sleep.Trees)
        {
            if (left <= 0) break;
            var at = new BlockPos(tree.X, tree.Y, tree.Z);
            if (trees.GetTree(town, at, false, out _, trimToThisTree: true) is not { } blocks) continue;
            foreach (var b in blocks) ba.SetBlock(0, b);
            left--;
            felled++;
            if (young > 0 && api.World.GetBlock(new AssetLocation("game", $"sapling-{tree.Wood}-free")) is { } sapling)
            {
                ba.SetBlock(sapling.BlockId, at);
                young--;
                planted++;
            }
        }
        trees.Invalidate(town);
        api.Logger.Notification("[VintageTowns] {0}: {1} tree(s) down and {2} sapling(s) in", town.Name, felled, planted);
    }

    private void Orders(TownData town, SleepState sleep)
    {
        foreach (var order in mod.CraftOrders.For(town).ToList())
        {
            var left = sleep.Orders.FirstOrDefault(o => o.Recipe == order.RecipeId);
            if (left == null) mod.CraftOrders.Remove(town, order.RecipeId);
            else order.Remaining = left.Left;
        }
    }
}
