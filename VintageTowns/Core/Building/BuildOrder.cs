using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Data;

namespace VintageTowns.Core.Building;

/// <summary>What a town puts up next when it stakes its own buildings (decision 502). Pure rules.</summary>
public static class BuildOrder
{
    public const string Cellar = "cellar";
    /// <summary>How long the town leaves building alone after a player takes its stakes up.</summary>
    public const double HoldDays = 3;
    private const int HutBeds = 4;

    /// <summary>
    /// What is wanted, first first: the longhouse, the cellar, the food building once the cellar is dug, the storage shed, the
    /// farmhouse, huts while people have no home of their own, then the other work buildings (decision 615). One that cannot be placed
    /// does not hold up the next.
    /// </summary>
    public static List<string> Wanted(TownData town, bool cellarDug)
    {
        var sites = town.Built.Append(town.Site).Where(b => b != null).Select(b => b!.Building).ToList();
        var wanted = new List<string>();
        if (!sites.Contains(Design.Longhouse.Key)) wanted.Add(Design.Longhouse.Key);
        if (town.Cellar == null) wanted.Add(Cellar);
        else if (cellarDug && !sites.Contains(Design.Food.Key)) wanted.Add(Design.Food.Key);
        if (!sites.Contains(Design.Shed.Key)) wanted.Add(Design.Shed.Key);
        // A member has paid for theirs
        if (Membership.AwaitingHut(town) != null) wanted.Add(Design.MemberHut.Key);
        // The work buildings in their order (decision 615), filled job or not; homes come between while people lack beds
        void Want(Design d) { if (!sites.Contains(d.Key)) wanted.Add(d.Key); }
        Want(Design.Farmhouse);
        if (NeedsHut(town, sites.Count(s => s == Design.Hut.Key))) wanted.Add(Design.Hut.Key);
        Want(Design.Lumberyard);
        Want(Design.CraftHouse);
        Want(Design.Smithy);
        if (town.Quarries.Count > 0) Want(Design.MinersHut);   // it stands beside the quarry
        if (town.Npcs.Any(n => n.Job == Jobs.Potter)) Want(Design.Workshop);
        Want(Design.Guardhouse);
        if (town.Books.Any(b => b.Kind == Chronicle.History)) Want(Design.Library);   // once there is a history to keep
        return wanted;
    }

    /// <summary>
    /// A couple without a house (decision 640), or more people without a bed of their own than free beds for them. For the latter,
    /// never more huts than would house them all, and none while a house still stands empty (decision 511).
    /// </summary>
    private static bool NeedsHut(TownData town, int huts)
    {
        if (town.Npcs.Any(n => n.PartnerId != "" && !n.HasHome)) return true;
        bool Owned(RectData a) => town.Npcs.Any(n => n.HasHome && n.Home.X == a.X && n.Home.Z == a.Z);
        bool Lived(RectData a) => Owned(a) || town.Npcs.Any(n => n.HasBed && n.Bed.X >= a.X && n.Bed.X < a.X + a.Width && n.Bed.Z >= a.Z && n.Bed.Z < a.Z + a.Depth);
        if (town.Built.Append(town.Site).Any(b => b?.Building == Design.Hut.Key && !Lived(b.Area))) return false;
        var longhouses = town.Built.Append(town.Site).Where(b => b?.Building == Design.Longhouse.Key).Select(b => b!.Area).ToList();
        bool Shared(BlockCoord bed) => longhouses.Any(a => bed.X >= a.X && bed.X < a.X + a.Width && bed.Z >= a.Z && bed.Z < a.Z + a.Depth);
        // A bed in a work house is only a home to those it is for (decision 615)
        bool Homeless(NpcData n) => !n.HasBed || Shared(n.Bed) || TownRegistry.LodgersAt(town, n.Bed) is { Length: > 0 } job && job != n.Job;
        // A grown child still at home wants a place of their own too
        bool AtParents(NpcData n) => Households.LivesWithParents(town, n);
        int without = town.Npcs.Count(n => AtParents(n) || !n.HasHome && Homeless(n));
        int free = town.Beds.Count(b => !Shared(b) && !Households.Reserved(town, b) && TownRegistry.LodgersAt(town, b) == ""
            && !town.Npcs.Any(n => n.HasBed && n.Bed.Equals(b)));
        int families = town.Npcs.Where(n => n.HasHome).Select(n => n.Home).Distinct().Count();
        int singles = town.Npcs.Count(n => !n.HasHome || AtParents(n));
        return without > free && huts - families < (singles + HutBeds - 1) / HutBeds;
    }
}
