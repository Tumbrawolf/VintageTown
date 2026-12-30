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

    /// <summary>Rows at one end of a field kept for crops grown for more than food, flax for now: two in nine (decision 553).</summary>
    public static int OtherRows(int depth) => depth * 2 / 9;

    public static bool IsOtherPlot(int z, int maxZ, int depth) => z > maxZ - OtherRows(depth);

    /// <summary>
    /// Crop rotation: plant the crop that feeds on the nutrient this plot has most of, so the
    /// others recover. The crop grown here last time, and others using the same nutrient, are
    /// avoided unless the soil clearly favours them. Null if there's nothing to plant.
    /// </summary>
    public static string? ChooseCrop(float[] nutrients, string? lastCrop, int lastNutrient, IEnumerable<CropOption> options)
    {
        return options
            .Where(o => o.Seeds > 0 && o.Nutrient >= 0 && o.Nutrient < nutrients.Length)
            .OrderByDescending(o => nutrients[o.Nutrient]
                - (o.Type == lastCrop ? 15 : 0)
                - (o.Nutrient == lastNutrient ? 10 : 0))
            .ThenByDescending(o => o.Food)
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
