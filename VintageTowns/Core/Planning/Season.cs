using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core.Planning;

/// <summary>Where a town stands in its growing year, worked out from the climate at its own spot.</summary>
/// <param name="WinterIn">Days until nothing grows; 0 = now; -1 = this place has no winter.</param>
/// <param name="WinterLength">Days a year when nothing grows.</param>
/// <param name="WinterLeft">Days until things grow again, if it's winter now.</param>
public record Season(int YearLength, int WinterIn, int WinterLength, int WinterLeft)
{
    /// <summary>Crops and wild plants hardly grow below this average temperature.</summary>
    public const double GrowsAbove = 5;

    public bool IsWinter => WinterIn == 0;

    /// <param name="dailyMeans">Expected average temperature for each day of a year, starting today.</param>
    public static Season From(IReadOnlyList<double> dailyMeans)
    {
        int year = dailyMeans.Count, length = dailyMeans.Count(t => t <= GrowsAbove);
        if (length == 0) return new Season(year, -1, 0, 0);
        int winterIn = 0;
        while (winterIn < year && dailyMeans[winterIn] > GrowsAbove) winterIn++;
        int left = 0;
        if (winterIn == 0) while (left < year && dailyMeans[left] <= GrowsAbove) left++;
        return new Season(year, winterIn, length, left);
    }

    /// <summary>
    /// Days of food to hold: 10 in spring and summer, rising through autumn to the whole winter plus 10,
    /// then falling as winter passes.
    /// </summary>
    public double FoodDaysWanted()
    {
        if (WinterLength == 0) return 10;
        if (IsWinter) return 10 + WinterLeft;
        double rise = Math.Clamp(1 - WinterIn / (YearLength * 0.4), 0, 1);
        return 10 + WinterLength * rise;
    }

    public string Describe() => WinterLength == 0 ? "no winter here"
        : IsWinter ? $"winter, {WinterLeft} days left"
        : $"winter in {WinterIn} days, lasting about {WinterLength}";
}
