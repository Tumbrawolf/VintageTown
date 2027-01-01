using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>People who come to a town on their own and ask to stay (decision 504). Pure rules.</summary>
public static class Newcomers
{
    /// <summary>
    /// Whether someone arrives now, setting when the next is due. Nobody comes while food is short or there is no bed free; the one
    /// due then waits and comes as soon as there is. <paramref name="chance"/> (0 to 1) spreads arrivals round the usual gap.
    /// </summary>
    public static bool Arrive(TownData town, double today, double gapDays, double chance)
    {
        double Next() => today + gapDays * (0.5 + chance);
        if (town.NextNewcomerDay <= 0) { town.NextNewcomerDay = Next(); return false; }
        if (today < town.NextNewcomerDay || town.Rallying) return false;
        if (!town.Beds.Any(b => !Households.Reserved(town, b) && !town.Npcs.Any(n => n.HasBed && n.Bed.Equals(b)))) return false;
        town.NextNewcomerDay = Next();
        return true;
    }
}
