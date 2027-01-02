using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// Family houses (decision 640, docs/FAMILIES.md step 2). A couple is given a hut of its own, standing or staked, and nobody else
/// sleeps in it. Pure rules.
/// </summary>
public static class Households
{
    private static IEnumerable<RectData> Huts(TownData town) =>
        town.Built.Append(town.Site).Where(b => b?.Building == Design.Hut.Key).Select(b => b!.Area);

    private static BlockCoord Corner(RectData hut) => new(hut.X, 0, hut.Z);

    private static bool Within(RectData a, BlockCoord bed) => bed.X >= a.X && bed.X < a.X + a.Width && bed.Z >= a.Z && bed.Z < a.Z + a.Depth;

    /// <summary>Whether this bed is in somebody's family house.</summary>
    public static bool Reserved(TownData town, BlockCoord bed) =>
        Membership.InLot(town, bed.X, bed.Z) || Huts(town).Any(h => Within(h, bed) && town.Npcs.Any(n => n.HasHome && n.Home.Equals(Corner(h))));

    /// <summary>Whether this person may sleep in this bed: it is in nobody's family house, or in their own.</summary>
    public static bool MaySleep(TownData town, NpcData npc, BlockCoord bed) => OwnBed(town, npc, bed) || !Reserved(town, bed);

    /// <summary>Whether this bed is in this person's family house.</summary>
    public static bool OwnBed(TownData town, NpcData npc, BlockCoord bed) =>
        npc.HasHome && Huts(town).Any(h => Corner(h).Equals(npc.Home) && Within(h, bed));

    /// <summary>Whether a grown child is still living under a parent's roof.</summary>
    public static bool LivesWithParents(TownData town, NpcData n) =>
        !n.Child && n.HasHome && town.Npcs.Any(p => n.Parents.Contains(p.Id) && p.HasHome && p.Home.Equals(n.Home));

    /// <summary>
    /// Grown children move out (decision 643): one with a partner at once, to set up with them; a single one as soon as there is
    /// a bed elsewhere to go to, so nobody is turned out with nowhere to sleep.
    /// </summary>
    private static void MoveOut(TownData town)
    {
        int open = town.Beds.Count(bed => !Reserved(town, bed) && TownRegistry.LodgersAt(town, bed) == ""
                && !town.Npcs.Any(n => n.HasBed && n.Bed.Equals(bed)))
            - town.Npcs.Count(n => !n.HasBed && !n.HasHome);
        foreach (var grown in town.Npcs.Where(n => LivesWithParents(town, n)).ToList())
        {
            if (grown.PartnerId != "") grown.HasHome = false;
            else if (open > 0) { grown.HasHome = false; open--; }
        }
    }

    /// <summary>
    /// Gives couples their houses, the longest paired first. A partner moves into a house the other already has; otherwise the
    /// couple takes a hut nobody owns, an empty one before one with lodgers, and that only if the lodgers have beds to go to.
    /// </summary>
    public static void Assign(TownData town)
    {
        var huts = Huts(town).ToList();
        foreach (var npc in town.Npcs)
            if (npc.HasHome && !huts.Any(h => Corner(h).Equals(npc.Home))) npc.HasHome = false;
        MoveOut(town);

        foreach (var a in town.Npcs.Where(n => n.PartnerId != "" && n.Guest == "").OrderBy(n => n.PairedDay).ThenBy(n => n.Id, System.StringComparer.Ordinal).ToList())
        {
            if (Couples.PartnerOf(town, a) is not { Guest: "" } b) continue;
            if (a.HasHome) { b.Home = a.Home; b.HasHome = true; continue; }
            if (b.HasHome) { a.Home = b.Home; a.HasHome = true; continue; }
            if (Free(town, huts, a, b) is not { } hut) continue;
            a.Home = b.Home = Corner(hut);
            a.HasHome = b.HasHome = true;
        }

        // Children live where a parent does
        foreach (var child in town.Npcs.Where(n => n.Child))
            if (town.Npcs.FirstOrDefault(p => p.HasHome && child.Parents.Contains(p.Id)) is { } parent)
            {
                child.Home = parent.Home;
                child.HasHome = true;
            }
    }

    private static RectData? Free(TownData town, List<RectData> huts, NpcData a, NpcData b)
    {
        var unowned = huts.Where(h => !town.Npcs.Any(n => n.HasHome && n.Home.Equals(Corner(h)))).ToList();
        int Lodgers(RectData h) => town.Npcs.Count(n => n != a && n != b && n.HasBed && Within(h, n.Bed));
        foreach (var hut in unowned.OrderBy(Lodgers))
        {
            int moved = Lodgers(hut);
            if (moved == 0) return hut;
            int elsewhere = town.Beds.Count(bed => !Within(hut, bed) && !Reserved(town, bed) && TownRegistry.LodgersAt(town, bed) == ""
                && !town.Npcs.Any(n => n != a && n != b && n.HasBed && n.Bed.Equals(bed)));
            if (elsewhere >= moved) return hut;
        }
        return null;
    }
}
