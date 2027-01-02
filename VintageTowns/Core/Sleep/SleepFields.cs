using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Sleep;

/// <summary>What the game says of a crop, taken from it as the town falls asleep.</summary>
[ProtoContract]
public sealed class CropFacts
{
    [ProtoMember(1)] public string Type { get; set; } = "";
    [ProtoMember(2)] public int GrowDays { get; set; }
    [ProtoMember(3)] public string Produce { get; set; } = "";
    [ProtoMember(4)] public int ProduceCount { get; set; }
    [ProtoMember(5)] public string Seed { get; set; } = "";
    [ProtoMember(6)] public int SeedCount { get; set; }
    [ProtoMember(7)] public float ColdLimit { get; set; }
    [ProtoMember(8)] public int Nutrient { get; set; }
    [ProtoMember(9)] public float Uses { get; set; }
    /// <summary>A second thing the ripe crop gives, as flax gives grain with its fibre.</summary>
    [ProtoMember(10)] public string Also { get; set; } = "";
    [ProtoMember(11)] public int AlsoCount { get; set; }
    /// <summary>Also gives something not eaten, so it is grown on the plots kept for other crops.</summary>
    [ProtoMember(12)] public bool Other { get; set; }

    public CropFacts() { }

    public CropFacts(string type, int growDays, string produce, int produceCount, string seed, int seedCount, float coldLimit, int nutrient, float uses,
        string also = "", int alsoCount = 0)
    {
        Type = type; GrowDays = growDays; Produce = produce; ProduceCount = produceCount; Seed = seed; SeedCount = seedCount;
        ColdLimit = coldLimit; Nutrient = nutrient; Uses = uses; Also = also; AlsoCount = alsoCount;
    }
}

/// <summary>One plot of a sleeping town's fields.</summary>
[ProtoContract]
public sealed class SleepPlot
{
    /// <summary>Where the farmland is, so the crop can be set in the world on waking.</summary>
    [ProtoMember(1)] public int X;
    [ProtoMember(2)] public int Y;
    [ProtoMember(3)] public int Z;
    [ProtoMember(4)] public string? Crop;
    [ProtoMember(5)] public int DaysLeft;
    [ProtoMember(6)] public string? LastCrop;
    [ProtoMember(7)] public float[] Nutrients = { 50, 50, 50 };
    /// <summary>In the rows kept for crops that are not food.</summary>
    [ProtoMember(8)] public bool Spare;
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
            if (crop.Also != "") ledger.Add(crop.Also, crop.AlsoCount);
            ledger.Add(crop.Seed, crop.SeedCount);
            plot.Nutrients[crop.Nutrient] = Math.Max(0, plot.Nutrients[crop.Nutrient] - crop.Uses);
            plot.LastCrop = crop.Type;
            plot.Crop = null;
            harvested++;
            work--;
        }
        // No more is sown than the town's people need, food and other crops counted apart, as when awake
        int food = town.Plots.Count(p => p.Crop != null && !IsOther(town, p.Crop)), other = town.Plots.Count(p => p.Crop != null && IsOther(town, p.Crop));
        foreach (var plot in town.Plots.Where(p => p.Crop == null))
        {
            if (work <= 0) break;
            if (plot.Spare ? other >= town.OtherWanted : food >= town.FoodWanted) continue;
            if (Choose(ledger, town, plot, day) is not { } crop) continue;
            if (plot.Nutrients[crop.Nutrient] < FertiliseBelow && ledger.Take(Ingredient.Of(1, Compost)))
                plot.Nutrients[crop.Nutrient] = Math.Min(100, plot.Nutrients[crop.Nutrient] + CompostGives);
            if (!ledger.Take(Ingredient.Of(1, crop.Seed))) continue;
            plot.Crop = crop.Type;
            plot.DaysLeft = (int)Math.Ceiling(crop.GrowDays * town.Slowness - 0.001f);
            if (crop.Other) other++; else food++;
            sown++;
            work--;
        }
        return (harvested, sown);
    }

    private static bool IsOther(SleepTown town, string crop) => town.Crops.TryGetValue(crop, out var facts) && facts.Other;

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
        var options = town.Crops.Values.Where(c => c.Other == plot.Spare && ledger.Stock.GetValueOrDefault(c.Seed) > 0 && CanRipen(town, c, day))
            .Select(c => new Farming.CropOption(c.Type, c.Nutrient, ledger.Stock[c.Seed], c.ProduceCount * town.FoodDays(c.Produce))).ToList();
        int lastNutrient = plot.LastCrop != null && town.Crops.TryGetValue(plot.LastCrop, out var last) ? last.Nutrient : -1;
        return Farming.ChooseCrop(plot.Nutrients, plot.LastCrop, lastNutrient, options) is { } type ? town.Crops[type] : null;
    }
}
