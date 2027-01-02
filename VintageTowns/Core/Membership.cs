using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Core;

/// <summary>A player who has asked to belong to a town, or does (docs/STANDING.md section 4).</summary>
[ProtoContract]
public sealed class Member
{
    [ProtoMember(1)] public string Player { get; set; } = "";
    [ProtoMember(2)] public string Name { get; set; } = "";
    [ProtoMember(3)] public bool Joined { get; set; }
    /// <summary>The day (and time of it) the town talks it over; 0 = nothing is being asked.</summary>
    [ProtoMember(4)] public double VoteDay { get; set; }
    /// <summary>The day they may ask again after being refused.</summary>
    [ProtoMember(5)] public double AskAgainDay { get; set; }
    /// <summary>What was decided, until someone has told them.</summary>
    [ProtoMember(6)] public string Answer { get; set; } = "";
    [ProtoMember(7)] public List<PlayerLot> Lots { get; set; } = new();
}

/// <summary>A lot a member bought (decisions 757 to 760).</summary>
[ProtoContract]
public sealed class PlayerLot
{
    [ProtoMember(1)] public RectData Area { get; set; } = new();
    [ProtoMember(2)] public int Size { get; set; }
    [ProtoMember(3)] public int Faces { get; set; }
    /// <summary>The town is to build a hut on it, or has.</summary>
    [ProtoMember(4)] public bool Hut { get; set; }
}

/// <summary>Asking to join, the vote, and the lots members buy. Pure rules.</summary>
public static class Membership
{
    public const int VoteHour = 19, RetryDays = 5;

    public static Member? Of(TownData town, string player) => town.Members.FirstOrDefault(m => m.Player == player);

    public static bool Belongs(TownData town, string player) => Of(town, player)?.Joined == true;

    private static int Needed(TownData town)
    {
        double first = Standing.Welcome(town.Id);
        return first > 0 ? 25 : first < 0 ? 45 : 35;
    }

    /// <summary>Why this player may not ask just now, or null when they may.</summary>
    public static string? MayNotAsk(TownData town, string player, double day, int limit, int townsElsewhere, int townsAllowed)
    {
        var held = Of(town, player);
        if (held?.Joined == true) return "You are one of us already.";
        if (held is { VoteDay: > 0 }) return "It is to be talked over this evening. Have patience.";
        if (held != null && day < held.AskAgainDay) return $"We gave our answer. Ask again in {Math.Ceiling(held.AskAgainDay - day):0} days.";
        if (townsElsewhere >= townsAllowed) return "You belong somewhere else already. Nobody sits at two fires here.";
        if (town.Members.Count(m => m.Joined) >= limit) return "We have taken in as many as we can.";
        if (Standing.Rank(Standing.Word(Standing.Of(town, player))) < Standing.Rank("Liked"))
            return "Not yet. Too few of us know you well enough. Come back when you are better liked.";
        return null;
    }

    /// <summary>That evening, or the next if this one has already begun.</summary>
    public static double VoteTime(double day)
    {
        double evening = Math.Floor(day) + VoteHour / 24.0;
        return day < evening ? evening : evening + 1;
    }

    public static void Ask(TownData town, string player, string name, double day)
    {
        var held = Of(town, player);
        if (held == null) town.Members.Add(held = new Member { Player = player });
        held.Name = name;
        held.VoteDay = VoteTime(day);
        held.Answer = "";
    }

    /// <summary>
    /// Every grown townsperson votes by their own opinion (yes at 35; 25 in a welcoming town, 45 in an insular one). More than
    /// half must say yes, and two thirds in an insular town. A refusal comes with a real reason.
    /// </summary>
    public static (bool yes, string said) Vote(TownData town, Member who, double day)
    {
        var adults = town.Npcs.Where(n => !n.Child && n.Guest == "").ToList();
        int needed = Needed(town);
        int yes = adults.Count(n => Standing.Opinion(town, n, who.Player) >= needed);
        bool passed = adults.Count > 0 && (needed == 45 ? yes * 3 >= adults.Count * 2 : yes * 2 > adults.Count);
        who.VoteDay = 0;
        if (passed)
        {
            who.Joined = true;
            who.Answer = $"It was talked over, and {yes} of {adults.Count} said yes. You are one of us.";
            return (true, who.Answer);
        }
        who.AskAgainDay = day + RetryDays;
        who.Answer = $"It was talked over, and only {yes} of {adults.Count} said yes. {Reason(town, who.Player, adults, day)}";
        return (false, who.Answer);
    }

    private static string Reason(TownData town, string player, List<NpcData> adults, double day)
    {
        if (adults.Count == 0) return "";
        if (adults.FirstOrDefault(n => n.Grudges.Contains(player)) is { } kin) return $"{kin.Name} has not forgiven you for their own.";
        if (town.Mourning.TryGetValue(player, out var until) && day < until) return "It is too soon after the burying.";
        var against = adults.OrderBy(n => Standing.Opinion(town, n, player)).First();
        var wrong = town.Wrongs.Where(w => !w.Given && w.Judged && w.Player == player).OrderByDescending(w => w.Hours).FirstOrDefault();
        if (wrong != null) return $"{against.Name} has not forgiven {(wrong.Block ? "what you broke" : "what went missing")}.";
        return $"{against.Name} says we do not know you well enough yet.";
    }

    public static (int width, int depth) SizeOf(LotSize size) => size switch { LotSize.Small => (8, 10), LotSize.Medium => (12, 14), _ => (16, 20) };

    /// <summary>In gears, or goods worth as much; bare land costs about half (decision 757).</summary>
    public static int Price(LotSize size, bool hut) => size switch { LotSize.Small => hut ? 10 : 5, LotSize.Medium => hut ? 15 : 8, _ => hut ? 25 : 12 };

    public static bool Holds(Member who, LotSize size) => who.Lots.Any(l => l.Size == (int)size);

    public static Rect RectOf(PlayerLot lot) => new(lot.Area.X, lot.Area.Z, lot.Area.Width, lot.Area.Depth);

    public static List<Rect> Lots(TownData town) => town.Members.SelectMany(m => m.Lots).Select(RectOf).ToList();

    /// <summary>Whether this ground is a player's: the town takes nothing from it, builds nothing on it and leaves their things.</summary>
    public static bool InLot(TownData town, int x, int z)
    {
        foreach (var member in town.Members)
            foreach (var lot in member.Lots)
                if (x >= lot.Area.X && x < lot.Area.X + lot.Area.Width && z >= lot.Area.Z && z < lot.Area.Z + lot.Area.Depth) return true;
        return false;
    }

    /// <summary>A lot bought with a hut that nothing stands on yet.</summary>
    public static PlayerLot? AwaitingHut(TownData town)
    {
        var standing = town.Built.Append(town.Site).Where(b => b != null).Select(b => new Rect(b!.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth)).ToList();
        return town.Members.SelectMany(m => m.Lots).FirstOrDefault(l => l.Hut && !standing.Any(s => s.Overlaps(RectOf(l))));
    }

    /// <summary>Which way a lot's front looks: toward the square.</summary>
    public static Facing Toward(Rect lot, Rect square)
    {
        int dx = square.MidX - lot.MidX, dz = square.MidZ - lot.MidZ;
        if (Math.Abs(dx) > Math.Abs(dz)) return dx > 0 ? Facing.East : Facing.West;
        return dz > 0 ? Facing.South : Facing.North;
    }

    /// <summary>
    /// Places for a lot in the gaps the town has no use for, nearest the square first and well apart. Rough ground will do
    /// (decision 758); <paramref name="usable"/> says which ground will not.
    /// </summary>
    public static List<Rect> Gaps(Rect square, IReadOnlyList<Rect> taken, LotSize size, Func<Rect, bool> usable, int reach, int count = 3)
    {
        var (w, d) = SizeOf(size);
        var all = new List<Rect>();
        for (int z = square.MidZ - reach; z + d <= square.MidZ + reach; z += 2)
            for (int x = square.MidX - reach; x + w <= square.MidX + reach; x += 2)
            {
                // The long side runs away from the square
                bool sideways = Math.Abs(x - square.MidX) > Math.Abs(z - square.MidZ);
                all.Add(sideways ? new Rect(x, z, d, w) : new Rect(x, z, w, d));
            }
        var found = new List<Rect>();
        foreach (var r in all.OrderBy(r => (long)(r.MidX - square.MidX) * (r.MidX - square.MidX) + (long)(r.MidZ - square.MidZ) * (r.MidZ - square.MidZ)))
        {
            if (taken.Any(t => t.Overlaps(r, 1)) || found.Any(f => f.Overlaps(r, 8)) || !usable(r)) continue;
            found.Add(r);
            if (found.Count == count) break;
        }
        return found;
    }
}
