using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>Farming decisions that don't need the game: soil quality order, crop rotation, frost risk.</summary>
public static class Farming
{
    /// <summary>Soil fertility levels, worst to best (the game's "fertility" variants).</summary>
    public static readonly string[] FertilityOrder = { "verylow", "low", "medium", "compost", "high" };

    /// <summary>-1 if unknown.</summary>
    public static int FertilityRank(string? fertility) => fertility == null ? -1 : Array.IndexOf(FertilityOrder, fertility);

    /// <param name="Type">Crop type, e.g. "spelt".</param>
    /// <param name="Nutrient">Nutrient it feeds on: 0 = N, 1 = P, 2 = K.</param>
    /// <param name="Seeds">Seeds the town can get for it.</param>
    /// <param name="Food">Food a plot of it gives for each month it grows (satiety).</param>
    public record CropOption(string Type, int Nutrient, int Seeds, double Food = 0);

    /// <summary>Whether a crop is worth a plot: at least a fifth of the food of the best there are seeds for (decision 552).</summary>
    public static bool Worthwhile(double food, double best) => food >= best / 5;

    /// <summary>
    /// Crop rotation: plant the crop that feeds on the nutrient this plot has most of, so the
    /// others recover. The crop grown here last time, and others using the same nutrient, are
    /// avoided unless the soil clearly favours them. Null if there's nothing to plant.
    /// </summary>
    public static string? ChooseCrop(float[] nutrients, string? lastCrop, int lastNutrient, IEnumerable<CropOption> options)
    {
        var sown = options.Where(o => o.Seeds > 0 && o.Nutrient >= 0 && o.Nutrient < nutrients.Length).ToList();
        double best = sown.Count == 0 ? 0 : sown.Max(o => o.Food);
        return sown.Where(o => Worthwhile(o.Food, best))   // flax only when there is nothing better
            .OrderByDescending(o => nutrients[o.Nutrient]
                - (o.Type == lastCrop ? 15 : 0)
                - (o.Nutrient == lastNutrient ? 10 : 0))
            .ThenByDescending(o => o.Seeds)
            .ThenBy(o => o.Type, StringComparer.Ordinal)
            .Select(o => o.Type)
            .FirstOrDefault();
    }

    /// <summary>Whether a crop survives a forecast: every expected low stays above the temperature that damages it.</summary>
    public static bool SurvivesForecast(IEnumerable<float> dailyLows, float coldDamageBelow) =>
        dailyLows.All(t => t > coldDamageBelow);

    public static string PlotKey(int x, int y, int z) => $"{x},{y},{z}";
}
