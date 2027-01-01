using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>What the game says of a crop, taken from it as the town falls asleep.</summary>
public record CropFacts(string Type, int GrowDays, string Produce, int ProduceCount, string Seed, int SeedCount, float ColdLimit, int Nutrient, float Uses);

/// <summary>One plot of a sleeping town's fields.</summary>
public sealed class SleepPlot
{
    public string? Crop;
    public int DaysLeft;
    public string? LastCrop;
    public float[] Nutrients = { 50, 50, 50 };
}

/// <summary>
/// A sleeping town's fields, a plot at a time (decision 662): crops grow a day nearer ripe or are killed by frost, and the farmers
/// harvest what is ripe and sow what is bare, with the same rotation and the same care for frost as when awake.
/// </summary>
public static class SleepFields
{
    public const string Compost = "game:compost";

    /// <summary>The same as the awake farmer's: fertilise below this, and keep this clear of a crop's limit when sowing.</summary>
    public const float FertiliseBelow = 30, ColdMargin = 3, CompostGives = 20, FallowRecovers = 1;

    /// <summary>Returns the plots harvested and sown.</summary>
    public static (int harvested, int sown) Run(Ledger ledger, SleepTown town, int day)
    {
        Grow(town, day);
        int work = town.Farmers * town.PlotsAFarmerADay, harvested = 0, sown = 0;
        foreach (var plot in town.Plots.Where(p => p.Crop != null && p.DaysLeft <= 0))
        {
            if (work <= 0) break;
            if (!town.Crops.TryGetValue(plot.Crop!, out var crop)) continue;
            ledger.Add(crop.Produce, crop.ProduceCount);
            ledger.Add(crop.Seed, crop.SeedCount);
            plot.Nutrients[crop.Nutrient] = Math.Max(0, plot.Nutrients[crop.Nutrient] - crop.Uses);
            plot.LastCrop = crop.Type;
            plot.Crop = null;
            harvested++;
            work--;
        }
        foreach (var plot in town.Plots.Where(p => p.Crop == null))
        {
            if (work <= 0) break;
            if (Choose(ledger, town, plot, day) is not { } crop) continue;
            if (plot.Nutrients[crop.Nutrient] < FertiliseBelow && ledger.Take(Ingredient.Of(1, Compost)))
                plot.Nutrients[crop.Nutrient] = Math.Min(100, plot.Nutrients[crop.Nutrient] + CompostGives);
            if (!ledger.Take(Ingredient.Of(1, crop.Seed))) continue;
            plot.Crop = crop.Type;
            plot.DaysLeft = crop.GrowDays;
            sown++;
            work--;
        }
        return (harvested, sown);
    }

    private static void Grow(SleepTown town, int day)
    {
        foreach (var plot in town.Plots)
        {
            if (plot.Crop == null)
            {
                for (int n = 0; n < plot.Nutrients.Length; n++)
                    if (plot.Nutrients[n] < 50) plot.Nutrients[n] += FallowRecovers;
                continue;
            }
            if (town.Crops.TryGetValue(plot.Crop, out var crop) && town.NightLow(day) <= crop.ColdLimit)
            {
                plot.LastCrop = plot.Crop;   // lost to the frost
                plot.Crop = null;
            }
            else if (plot.DaysLeft > 0) plot.DaysLeft--;
        }
    }

    /// <summary>Whether a crop sown today ripens before cold damages it, with half as long again to spare.</summary>
    public static bool CanRipen(SleepTown town, CropFacts crop, int day) =>
        !town.Winter(day) && Enumerable.Range(day, (int)Math.Ceiling(crop.GrowDays * 1.5) + 3).All(d => town.NightLow(d) > crop.ColdLimit + ColdMargin);

    private static CropFacts? Choose(Ledger ledger, SleepTown town, SleepPlot plot, int day)
    {
        var options = town.Crops.Values.Where(c => ledger.Stock.GetValueOrDefault(c.Seed) > 0 && CanRipen(town, c, day))
            .Select(c => new Farming.CropOption(c.Type, c.Nutrient, ledger.Stock[c.Seed], c.ProduceCount * town.FoodDays(c.Produce))).ToList();
        int lastNutrient = plot.LastCrop != null && town.Crops.TryGetValue(plot.LastCrop, out var last) ? last.Nutrient : -1;
        return Farming.ChooseCrop(plot.Nutrients, plot.LastCrop, lastNutrient, options) is { } type ? town.Crops[type] : null;
    }
}
