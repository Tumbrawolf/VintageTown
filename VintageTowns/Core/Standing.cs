using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>Something a player did to a town that is not yet settled: it can still be put right (decision 736).</summary>
[ProtoContract]
public sealed class Wrong
{
    [ProtoMember(1)] public string Player = "";
    /// <summary>A block broken, or else goods taken out of storage.</summary>
    [ProtoMember(2)] public bool Block;
    [ProtoMember(3)] public string Code = "";
    [ProtoMember(4)] public int Count;
    [ProtoMember(5)] public BlockCoord At;
    [ProtoMember(6)] public double Hours;
    /// <summary>What the goods were worth, in days of food.</summary>
    [ProtoMember(7)] public double Worth;
    /// <summary>Set once it has been held against them, with what it cost.</summary>
    [ProtoMember(8)] public bool Judged;
    [ProtoMember(9)] public double Cost;
    /// <summary>Not a wrong but something given: taking it back only undoes the gift.</summary>
    [ProtoMember(10)] public bool Given;
}

public enum Deed { Trade, Gift, Emergency, Quest }

/// <summary>
/// What a town thinks of each player (docs/STANDING.md): every grown townsperson's own opinion, and the town's standing their
/// average. Opinions do not fade (decision 737). Pure rules.
/// </summary>
public static class Standing
{
    public const double Most = 100, Least = -100;

    /// <summary>The words players see, and the least average each is given for (above the one before it).</summary>
    private static readonly (double over, string word)[] Words =
    {
        (80, "Honoured"), (55, "Trusted"), (30, "Liked"), (10, "Known"), (-5, "Stranger"), (-20, "Wary"), (-60, "Distrusted"),
    };

    /// <summary>Where a word stands among the words, from 0 for Hated to 7 for Honoured.</summary>
    public static int Rank(string word)
    {
        for (int i = 0; i < Words.Length; i++) if (Words[i].word == word) return Words.Length - i;
        return 0;
    }

    public static string Word(double opinion)
    {
        foreach (var (over, word) in Words) if (opinion >= over) return word;
        return "Hated";
    }

    /// <summary>The market is closed below this (Distrusted and Hated).</summary>
    public const double MarketClosedBelow = -20;

    /// <summary>What a stranger finds: most towns neutral, some warm, some cold (decision 750).</summary>
    public static double Welcome(string townId)
    {
        int roll = (int)(Fnv(townId) % 10);
        return roll < 2 ? 10 : roll < 4 ? -15 : 0;
    }

    private static uint Fnv(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) h = (h ^ c) * 16777619;
        return h;
    }

    /// <summary>One person's opinion. A child grown up starts with half their parents' average.</summary>
    public static double Opinion(TownData town, NpcData who, string player)
    {
        if (who.Opinions.TryGetValue(player, out var held)) return held;
        var parents = town.Npcs.Where(n => who.Parents.Contains(n.Id) && n.Opinions.ContainsKey(player)).Select(n => (double)n.Opinions[player]).ToList();
        return parents.Count > 0 ? parents.Average() / 2 : Welcome(town.Id);
    }

    private static List<NpcData> Adults(TownData town) => town.Npcs.Where(n => !n.Child).ToList();

    public static double Of(TownData town, string player)
    {
        var adults = Adults(town);
        return adults.Count == 0 ? Welcome(town.Id) : adults.Average(n => Opinion(town, n, player));
    }

    /// <summary>How badly the town wants something: 0.5 when it has plenty, 3 when it is desperate.</summary>
    public static double Need(int have, int keep, bool food, bool foodShort) =>
        food && foodShort || have <= 0 ? 3 : have < keep / 2 ? 2 : have < keep ? 1 : 0.5;

    /// <summary>What a deed is worth and the most one player can earn by it in a day. Worth is in days of food for one person.</summary>
    private static (double gain, double cap) Of(Deed deed, double worth, double need) => deed switch
    {
        Deed.Trade => (0.5 * Math.Sqrt(Math.Max(0, worth * need)), 2),
        Deed.Gift => (Math.Sqrt(Math.Max(0, worth * need)), 4),
        Deed.Emergency => (Math.Sqrt(Math.Max(0, worth * 3)), 8),
        _ => (2 + Math.Sqrt(Math.Max(0, worth * need)), 8),
    };

    /// <summary>The highest a person will come to think of someone who has their grudge: Wary.</summary>
    public const double GrudgeCap = -6;

    /// <summary>
    /// A good turn done. Each adult thinks better of the player, less so the better they already do, and no more than the day's
    /// limit for that kind of deed. Returns what was counted towards the limit.
    /// </summary>
    public static double Earn(TownData town, string player, Deed deed, double worth, double need, double day, double speed = 1)
    {
        var (gain, cap) = Of(deed, worth, need);
        double counted = Allow(town, player, deed.ToString(), gain * speed, cap * speed, day);
        if (counted <= 0) return 0;
        bool mourning = town.Mourning.TryGetValue(player, out var until) && day < until;
        foreach (var who in Adults(town))
        {
            double was = Opinion(town, who, player), to = was + counted * Math.Max(0.05, 1 - Math.Max(0, was) / Most);
            if (who.Grudges.Contains(player) || mourning) to = Math.Min(to, Math.Max(was, GrudgeCap));
            who.Opinions[player] = (float)Math.Min(Most, to);
        }
        return counted;
    }

    /// <summary>
    /// Something a player did for one person: they think much better of them, their family better, and the others a little
    /// (decision 735). At most twice that in a day for any one player.
    /// </summary>
    public static void Favour(TownData town, string player, NpcData who, double day, double speed = 1)
    {
        double gain = Allow(town, player, "favour", 6 * speed, 12 * speed, day);
        if (gain <= 0) return;
        bool mourning = town.Mourning.TryGetValue(player, out var until) && day < until;
        foreach (var other in Adults(town))
        {
            bool kin = other.Id == who.PartnerId || who.Parents.Contains(other.Id);
            double share = other.Id == who.Id ? gain : kin ? gain / 2 : gain / 6;
            double was = Opinion(town, other, player), to = was + share * Math.Max(0.05, 1 - Math.Max(0, was) / Most);
            if (other.Grudges.Contains(player) || mourning) to = Math.Min(to, Math.Max(was, GrudgeCap));
            other.Opinions[player] = (float)Math.Min(Most, to);
        }
    }

    private static double Allow(TownData town, string player, string kind, double amount, double cap, double day)
    {
        string today = "|" + (int)day;
        foreach (var old in town.DayTallies.Keys.Where(k => !k.EndsWith(today)).ToList()) town.DayTallies.Remove(old);
        string key = player + "|" + kind + today;
        double used = town.DayTallies.GetValueOrDefault(key), allowed = Math.Max(0, Math.Min(amount, cap - used));
        town.DayTallies[key] = used + allowed;
        return allowed;
    }

    private static void Shift(TownData town, string player, double by)
    {
        foreach (var who in Adults(town)) who.Opinions[player] = (float)Math.Clamp(Opinion(town, who, player) + by, Least, Most);
    }

    /// <summary>What goods are worth, in days of food for one person, going by the market's prices (2 days to the gear).</summary>
    public static double Worth(string path, int count) => Market.Of(path) is { } good ? count / (double)good.Lot * good.Gears * 2 : count * 0.05;

    /// <summary>
    /// Goods put into the town's storage: first they put right what was taken; the rest is a gift, and remembered so that taking
    /// it back is no theft.
    /// </summary>
    public static void Give(TownData town, string player, string code, int count, double need, bool emergency, double hours, double day, double speed = 1)
    {
        int left = count - Amend(town, player, false, code, count);
        if (left <= 0) return;
        double before = Of(town, player);
        Earn(town, player, emergency ? Deed.Emergency : Deed.Gift, Worth(code, left), need, day, speed);
        town.Wrongs.Add(new Wrong { Player = player, Code = code, Count = left, Hours = hours, Cost = Of(town, player) - before, Given = true, Judged = true });
    }

    /// <summary>Goods taken out of the town's storage: what they gave comes back freely; the rest is held against them in time.</summary>
    public static void Take(TownData town, string player, string code, int count, double hours)
    {
        foreach (var gift in town.Wrongs.Where(w => w.Given && w.Player == player && w.Code == code).ToList())
        {
            if (count <= 0) return;
            int back = Math.Min(count, gift.Count);
            double share = back / (double)gift.Count;
            Shift(town, player, -gift.Cost * share);
            gift.Cost -= gift.Cost * share;
            gift.Count -= back;
            count -= back;
            if (gift.Count <= 0) town.Wrongs.Remove(gift);
        }
        if (count > 0) town.Wrongs.Add(new Wrong { Player = player, Code = code, Count = count, Hours = hours, Worth = Worth(code, count) });
    }

    /// <summary>Taking what is the town's, or breaking what it built: at most 30 a day for each. Returns what it cost.</summary>
    public static double Resent(TownData town, string player, bool block, double worth, int count, double day)
    {
        double cost = block ? Allow(town, player, "broke", count, 30, day) : Allow(town, player, "took", 3 * Math.Sqrt(Math.Max(0, worth)), 30, day);
        if (cost > 0) Shift(town, player, -cost);
        return cost;
    }

    /// <summary>Most of a loss is forgiven when what was taken or broken is put back (three quarters).</summary>
    public static void Forgive(TownData town, string player, double cost) => Shift(town, player, 0.75 * cost);

    /// <summary>Someone struck: everyone minds, and the one struck much more.</summary>
    public static void Struck(TownData town, string player, NpcData victim)
    {
        Shift(town, player, -10);
        victim.Opinions[player] = (float)Math.Clamp(Opinion(town, victim, player) - 20, Least, Most);
    }

    /// <summary>Someone killed: everyone thinks far worse, the family never forgives, and no gift lifts the town past Wary for a season.</summary>
    public static void Killed(TownData town, string player, NpcData victim, double untilDay)
    {
        Shift(town, player, -40);
        foreach (var kin in town.Npcs.Where(n => n.Id != victim.Id && (n.Id == victim.PartnerId || n.Parents.Contains(victim.Id) || victim.Parents.Contains(n.Id))))
        {
            if (!kin.Grudges.Contains(player)) kin.Grudges.Add(player);
            kin.Opinions[player] = (float)Math.Min(GrudgeCap, Opinion(town, kin, player));
        }
        town.Mourning[player] = untilDay;
    }

    /// <summary>How long before a wrong is judged, and how long it can still be put right, in game hours.</summary>
    public const double JudgedAfterHours = 1, AmendHours = 72;

    /// <summary>
    /// Holds against players what has stood long enough, or whose doer has gone, and drops what is past putting right.
    /// </summary>
    public static List<Wrong> Judge(TownData town, double hours, double day, Func<string, bool> gone)
    {
        var judged = town.Wrongs.Where(w => !w.Judged && (hours - w.Hours >= JudgedAfterHours || gone(w.Player))).ToList();
        foreach (var wrong in judged)
        {
            wrong.Cost = Resent(town, wrong.Player, wrong.Block, wrong.Worth, wrong.Count, day);
            wrong.Judged = true;
        }
        town.Wrongs.RemoveAll(w => hours - w.Hours > AmendHours);
        return judged;
    }

    /// <summary>
    /// Puts right so many of something taken or broken by this player. Returns how many of those offered were used up in it; the
    /// rest are a fresh deed of their own.
    /// </summary>
    public static int Amend(TownData town, string player, bool block, string code, int count, BlockCoord? at = null)
    {
        int used = 0;
        foreach (var wrong in town.Wrongs.Where(w => !w.Given && w.Player == player && w.Block == block && w.Code == code && (at == null || w.At.Equals(at.Value))).ToList())
        {
            if (used >= count) break;
            int back = Math.Min(count - used, wrong.Count);
            double share = back / (double)wrong.Count;
            if (wrong.Judged) Forgive(town, player, wrong.Cost * share);
            wrong.Cost -= wrong.Cost * share;
            wrong.Worth -= wrong.Worth * share;
            wrong.Count -= back;
            used += back;
            if (wrong.Count <= 0) town.Wrongs.Remove(wrong);
        }
        return used;
    }
}
