using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Field jobs, most urgent first.</summary>
public enum FieldTask { Harvest, Water, Fertilise, Plant, Till, Dig, Fill, Upgrade, Weed }

/// <summary>One piece of field work. <see cref="Pos"/> is the block to work on (for Dig: the block to remove).</summary>
public record FieldJob(FieldTask Task, BlockPos Pos, string? Crop = null)
{
    public override string ToString() => Task switch
    {
        FieldTask.Harvest => $"harvest at {Pos}",
        FieldTask.Plant => $"plant {Crop} at {Pos}",
        FieldTask.Till => $"till at {Pos}",
        FieldTask.Weed => $"weed the plot at {Pos}",
        FieldTask.Dig => $"level a bump at {Pos}",
        FieldTask.Fill => $"fill a dip at {Pos}",
        FieldTask.Water => $"water the plot at {Pos}",
        FieldTask.Fertilise => $"fertilise the plot at {Pos} ({Crop})",
        _ => $"lay better soil at {Pos}",
    };
}

/// <summary>What a farmer has to work with right now (in the bag and in town storage).</summary>
public class FarmSupplies
{
    public bool HasHoe;
    /// <summary>Crop type -> seeds available.</summary>
    public Dictionary<string, int> Seeds = new();
    /// <summary>Best soil fertility available (Farming.FertilityRank), -1 if no soil.</summary>
    public int BestSoilRank = -1;
    public bool HasWateringCan;
    /// <summary>Fertilisers available: N, P, K each adds (by item code).</summary>
    public Dictionary<string, float[]> Fertilisers = new();
}

/// <summary>
/// Looks over a town's farm areas and picks the next job for a farmer. The field surface is
/// the level of the block under the lower corner marker; bumps above it are dug away and
/// dips filled with soil, so the field ends up flat.
/// </summary>
public class FieldPlanner
{
    private const int MaxBump = 4;

    /// <summary>Water plots with a crop when their moisture (0-1) drops below this.</summary>
    public const float WaterBelow = 0.35f;

    /// <summary>Fertilise when the nutrient a crop needs (0-100) drops below this.</summary>
    public const float FertiliseBelow = 30f;
    private const long ReserveMs = 2 * 60_000;

    private readonly ICoreServerAPI api;
    private readonly Reservations reservations;
    private readonly HashSet<string> excludedCrops;
    private readonly Dictionary<(string crop, long day), bool> forecastCache = new();

    /// <summary>Set when the server allows free low-quality fill soil (TownsConfig.FreeFillDirt).</summary>
    public Block? FreeFill { get; set; }

    public FieldPlanner(ICoreServerAPI api, Reservations reservations, IEnumerable<string> excludedCrops)
    {
        this.api = api;
        this.reservations = reservations;
        this.excludedCrops = new HashSet<string>(excludedCrops);
    }

    public bool IsExcluded(string cropType) => excludedCrops.Contains(cropType);

    public static string KeyOf(BlockPos p) => $"farm:{p.X},{p.Z}";

    public static int SurfaceY(WorkArea area) => Math.Min(area.CornerA.Y, area.CornerB.Y) - 1;

    public void Release(BlockPos pos, string owner) => reservations.Release(KeyOf(pos), owner);

    /// <summary>The most urgent job nearest to <paramref name="from"/>, reserved for <paramref name="owner"/>.</summary>
    public FieldJob? FindWork(TownData town, string owner, Vec3d from, FarmSupplies supplies, out string reason, System.Func<FieldJob, bool>? only = null)
    {
        var areas = WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas;
        if (areas.Count == 0)
        {
            reason = "no farm area: mark one with two farm markers";
            return null;
        }

        long now = api.World.ElapsedMilliseconds;
        FieldJob? best = null;
        double bestDist = double.MaxValue;
        int obstacles = 0, unloaded = 0;
        inTheWay.Clear();
        var blocked = new HashSet<FieldTask>();

        // Where a watering hole is to go is left unfarmed, once there is a bucket to fill it with (decision 433)
        var holes = WaterWork.HasVessels(api.World, town) ? WaterWork.FarmHoles(town).Select(c => (c.X, c.Z)).ToHashSet() : new HashSet<(int, int)>();

        // No more is sown than the town's people need (decision 489): food and other crops are counted apart (decision 553)
        int food = 0, other = 0;
        foreach (var area in areas)
            for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                    if (api.World.BlockAccessor.GetBlockEntity(new BlockPos(x, SurfaceY(area), z)) is BlockEntityFarmland f && f.GetCrop() is { } standing)
                    {
                        if (IsOther(standing.Variant["type"])) other++; else food++;
                    }
        bool enough = food >= AreaPlanner.PlotsWanted(town.Mouths), enoughOther = other >= AreaPlanner.OtherPlotsWanted(town.Mouths);
        bool bestSpare = false;

        foreach (var area in areas)
        {
            int y = SurfaceY(area);
            for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                {
                    var pos = new BlockPos(x, y, z);
                    if (api.World.BlockAccessor.GetChunkAtBlockPos(pos) == null) { unloaded++; continue; }
                    if (reservations.IsTakenByOther(KeyOf(pos), owner, now)) continue;
                    if (holes.Contains((x, z)) || api.World.BlockAccessor.GetBlock(pos, BlockLayersAccess.Fluid).LiquidCode == "water") continue;
                    bool spare = Farming.IsOtherPlot(z, area.MaxZ, area.Depth);
                    var job = ColumnJob(town, pos, spare, supplies, blocked, ref obstacles);
                    if (job == null) continue;
                    if (only != null && !only(job)) continue;
                    // With enough growing, nothing more is sown; holes are still filled and ground tilled, so the field stays whole (decision 490)
                    if (job.Task == FieldTask.Plant && (spare ? enoughOther : enough)) continue;
                    double d = from.SquareDistanceTo(job.Pos.X + 0.5, job.Pos.Y, job.Pos.Z + 0.5);
                    if (best == null || job.Task < best.Task || job.Task == best.Task && (bestSpare && !spare || bestSpare == spare && d < bestDist))
                    {
                        best = job;
                        bestDist = d;
                        bestSpare = spare;
                    }
                }
        }

        if (best != null)
        {
            reservations.TryReserve(KeyOf(best.Pos), owner, now, ReserveMs);
            reason = "";
            return best;
        }

        var notes = new List<string>();
        if (blocked.Contains(FieldTask.Till)) notes.Add("needs a hoe in storage to till");
        if (blocked.Contains(FieldTask.Plant)) notes.Add("needs seeds that can ripen before frost (none are sown in winter)");
        if (blocked.Contains(FieldTask.Fill)) notes.Add("needs soil in storage to fill dips");
        if (blocked.Contains(FieldTask.Water)) notes.Add("dry plots: needs a watering can in storage");
        if (blocked.Contains(FieldTask.Fertilise)) notes.Add("poor plots: needs compost or other fertiliser in storage");
        if (enough) notes.Add($"{food} plots of food are growing, enough for {town.Mouths} people");
        if (obstacles > 0) notes.Add($"{obstacles} plot(s) blocked by things it can't dig ({string.Join(", ", inTheWay.Take(4))})");
        if (unloaded > 0) notes.Add($"{unloaded} plot(s) in unloaded land");
        reason = "nothing to do in the farm" + (notes.Count > 0 ? ": " + string.Join("; ", notes) : "");
        return null;
    }

    private FieldJob? ColumnJob(TownData town, BlockPos pos, bool spare, FarmSupplies supplies, HashSet<FieldTask> blocked, ref int obstacles)
    {
        var ba = api.World.BlockAccessor;

        // Bumps: dig the highest diggable block above the field first; anything else solid blocks the plot.
        for (int h = MaxBump; h >= 1; h--)
        {
            var p = pos.UpCopy(h);
            var b = ba.GetBlock(p);
            if (IsClear(b)) continue;
            if (IsDiggable(b) || b.Code?.Path.StartsWith("loose") == true) return new FieldJob(FieldTask.Dig, p);
            inTheWay.Add(b.Code?.Path ?? "?");
            obstacles++;
            return null;
        }

        var surf = ba.GetBlock(pos);
        var up = ba.GetBlock(pos.UpCopy());

        if (surf is BlockFarmland)
        {
            if (ba.GetBlockEntity(pos) is not BlockEntityFarmland farmland) return null;
            if (up.Code?.Path.StartsWith("deadcrop") == true || farmland.HasRipeCrop())
                return new FieldJob(FieldTask.Harvest, pos);
            var crop = farmland.GetCrop();
            if (crop != null && farmland.MoistureLevel < WaterBelow)
            {
                if (supplies.HasWateringCan) return new FieldJob(FieldTask.Water, pos);
                blocked.Add(FieldTask.Water);
            }

            // Fertilise: a growing crop short of its nutrient, or an empty plot short of everything.
            var nutrients = farmland.Nutrients;
            int needed = crop?.CropProps != null ? (int)crop.CropProps.RequiredNutrient : -1;
            bool low = needed >= 0 ? nutrients[needed] < FertiliseBelow : nutrients.Max() < FertiliseBelow;
            if (low)
            {
                string? fert = BestFertiliser(supplies, needed);
                if (fert != null) return new FieldJob(FieldTask.Fertilise, pos, fert);
                blocked.Add(FieldTask.Fertilise);
            }
            if (crop != null) return null;

            if (supplies.BestSoilRank > Farming.FertilityRank(surf.Variant["fertility"]))
                return new FieldJob(FieldTask.Upgrade, pos);

            string? toPlant = ChooseCrop(town, pos, spare, farmland, supplies);
            if (toPlant != null) return new FieldJob(FieldTask.Plant, pos, toPlant);
            if (!spare) blocked.Add(FieldTask.Plant);   // no flax seeds is no trouble
            // Nothing to sow: keep the grass off it all the same, when there is nothing better to do (decision 448)
            return up.BlockMaterial == EnumBlockMaterial.Plant && up is not BlockCrop ? new FieldJob(FieldTask.Weed, pos) : null;
        }

        if (surf.Code?.Path.StartsWith("soil-") == true)
        {
            if (supplies.BestSoilRank > Farming.FertilityRank(surf.Variant["fertility"]))
                return new FieldJob(FieldTask.Upgrade, pos);
            if (supplies.HasHoe) return new FieldJob(FieldTask.Till, pos);
            blocked.Add(FieldTask.Till);
            return null;
        }

        if (IsClear(surf))
        {
            if (supplies.BestSoilRank >= 0 || FreeFill != null) return new FieldJob(FieldTask.Fill, pos);
            blocked.Add(FieldTask.Fill);
            return null;
        }

        // Sand, gravel, clay and the like at field level: replace with soil.
        if (IsDiggable(surf))
        {
            if (supplies.BestSoilRank >= 0 || FreeFill != null) return new FieldJob(FieldTask.Upgrade, pos);
            blocked.Add(FieldTask.Fill);
            return null;
        }

        inTheWay.Add(surf.Code?.Path ?? "?");
        obstacles++;
        return null;
    }

    /// <summary>The fertiliser giving most of <paramref name="nutrient"/> (or most in total if -1).</summary>
    public static string? BestFertiliser(FarmSupplies supplies, int nutrient) =>
        supplies.Fertilisers
            .Where(f => nutrient < 0 ? f.Value.Sum() > 0 : f.Value[nutrient] > 0)
            .OrderByDescending(f => nutrient < 0 ? f.Value.Sum() : f.Value[nutrient])
            .Select(f => f.Key)
            .FirstOrDefault();

    /// <summary>Air, water, snow layers and small plants: nothing to dig.</summary>
    public static bool IsClear(Block b) =>
        b.Id == 0
        || b.BlockMaterial is EnumBlockMaterial.Plant or EnumBlockMaterial.Water or EnumBlockMaterial.Snow or EnumBlockMaterial.Air
        || b.Replaceable >= 5000;

    /// <summary>Loose ground a farmer may dig by hand: soil, gravel, sand (not stone, wood or buildings).</summary>
    public static bool IsDiggable(Block b) =>
        b.BlockMaterial is EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand;

    public BlockCrop? CropBlock(string type) =>
        api.World.GetBlock(new AssetLocation("game", $"crop-{type}-1")) as BlockCrop;

    private readonly Dictionary<string, (double food, bool other)> cropUses = new();
    private readonly HashSet<string> inTheWay = new();

    /// <summary>
    /// What one plot of a crop is for, from the game's own ripe drops: the food it gives for each month it grows, and whether it
    /// also gives something that is not eaten (flax fibres), which puts it on the ground kept for other crops.
    /// </summary>
    private (double food, bool other) UseOf(string type)
    {
        if (cropUses.TryGetValue(type, out var known)) return known;
        double food = 0;
        bool other = false;
        if (CropBlock(type)?.CropProps is { } props
            && api.World.GetBlock(new AssetLocation("game", $"crop-{type}-{props.GrowthStages}")) is { } ripe)
        {
            foreach (var drop in ripe.Drops ?? Array.Empty<BlockDropItemStack>())
            {
                if (drop.ResolvedItemstack is not { } stack || stack.Collectible.Code.Path.StartsWith("seeds-")) continue;
                double satiety = TownFood.Satiety(api.World, stack, null);
                food += drop.Quantity.avg * satiety;
                other |= satiety <= 0;
            }
            double months = props.TotalGrowthDays > 0 ? props.TotalGrowthDays / 12.0 : props.TotalGrowthMonths;
            food /= Math.Max(0.1, months);
        }
        api.Logger.Notification("[VintageTowns] A plot of {0} gives {1:0} food for each month it grows{2}", type, food, other ? ", and is grown with the other crops" : "");
        return cropUses[type] = (food, other);
    }

    public bool IsOther(string? type) => type != null && UseOf(type).other;

    /// <summary>Crop rotation for one plot, among crops with seeds that can ripen before frost.</summary>
    private string? ChooseCrop(TownData town, BlockPos pos, bool spare, BlockEntityFarmland farmland, FarmSupplies supplies)
    {
        town.PlotCrops.TryGetValue(Farming.PlotKey(pos.X, pos.Y, pos.Z), out string? last);
        int lastNutrient = last != null && CropBlock(last)?.CropProps is { } lp ? (int)lp.RequiredNutrient : -1;

        var options = new List<Farming.CropOption>();
        foreach (var (type, seeds) in supplies.Seeds)
        {
            if (seeds <= 0 || excludedCrops.Contains(type) || IsOther(type) != spare) continue;
            var props = CropBlock(type)?.CropProps;
            if (props == null || !CanRipen(type, props, pos)) continue;
            options.Add(new Farming.CropOption(type, (int)props.RequiredNutrient, seeds, UseOf(type).food));
        }
        return Farming.ChooseCrop(farmland.Nutrients, last, lastNutrient, options);
    }

    /// <summary>Degrees kept between the coldest night forecast and what damages a crop: real nights run colder than the forecast.</summary>
    private const float ColdMargin = 3f;

    /// <summary>
    /// Whether the crop would ripen before cold damages it. Nothing is sown in winter; otherwise every night until it would be ripe
    /// (with half as long again for poor soil and dry days) has to stay clear of its limit.
    /// </summary>
    public bool CanRipen(string type, BlockCropProperties props, BlockPos pos)
    {
        var calendar = api.World.Calendar;
        long today = (long)calendar.TotalDays;
        if (forecastCache.TryGetValue((type, today), out bool ok)) return ok;
        if (forecastCache.Count > 500) forecastCache.Clear();

        if (calendar.GetSeason(pos) == EnumSeason.Winter)
        {
            api.Logger.Notification("[VintageTowns] Not sowing {0}: it is winter.", type);
            return forecastCache[(type, today)] = false;
        }

        // The game's own growing time, counted the way its farmland counts it
        double days = props.TotalGrowthDays > 0 ? props.TotalGrowthDays / 12.0 * calendar.DaysPerMonth : props.TotalGrowthMonths * calendar.DaysPerMonth;
        int horizon = (int)Math.Ceiling(days * 1.5) + 2;
        var lows = new List<float>();
        for (int d = 0; d <= horizon; d++)
        {
            // Around 4 in the morning, the coldest time of day.
            var climate = api.World.BlockAccessor.GetClimateAt(pos, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly,
                today + d + 4.0 / calendar.HoursPerDay);
            if (climate != null) lows.Add(climate.Temperature);
        }
        ok = lows.Count > 0 && Farming.SurvivesForecast(lows, props.ColdDamageBelow + ColdMargin);
        if (!ok && lows.Count > 0)
            api.Logger.Notification("[VintageTowns] Not sowing {0}: coldest night in the next {1} days is {2:0.0}, it is damaged below {3}.", type, horizon, lows.Min(), props.ColdDamageBelow);
        return forecastCache[(type, today)] = ok;
    }
}
