using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>Warm clothes (decision 579): who still wants a coat, and what being without one costs in winter. Pure rules.</summary>
public static class Tailoring
{
    /// <summary>The coats a tailor can make, leather first since hides are no use for anything else.</summary>
    public static readonly string[] Coats = { "leather", "linen" };

    /// <summary>Work done in winter without a warm coat.</summary>
    public const float ColdPace = 0.9f;

    /// <summary>Leather kept in store once everyone has a coat.</summary>
    public const int LeatherWanted = 8;

    public static IEnumerable<NpcData> Coatless(TownData town) => town.Npcs.Where(n => n.Coat == "" && !n.Child);

    public static float Pace(bool winter, NpcData npc) => winter && npc.Coat == "" ? ColdPace : 1f;
}
