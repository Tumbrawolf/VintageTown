using System;
using VintageTowns.Core.Data;

namespace VintageTowns.Core;

/// <summary>
/// What a townsperson wants for themselves (docs/STANDING.md section 6): flowers for a grave, a metal tool for their work, or
/// something they like to eat. One at a time. Pure rules.
/// </summary>
public static class Wants
{
    /// <summary>Days a want is held before another takes its place, and days after one is met with none.</summary>
    public const int Lasts = 20, Rest = 5;

    public const string Flowers = "flowers", ToolPrefix = "tool:", FoodPrefix = "food:";

    /// <summary>The tool someone's work is done with, if any.</summary>
    public static string? ToolOf(string job) => job switch
    {
        Jobs.Woodcutter => "axe",
        Jobs.Digger => "shovel",
        Jobs.Farmer => "hoe",
        Jobs.Miner => "pickaxe",
        Jobs.Hunter or Jobs.Guard => "spear",
        _ => null,
    };

    private static uint Fnv(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) h = unchecked((h ^ c) * 16777619);
        return h;
    }

    public static string Choose(NpcData who, bool mourning, Func<string, bool> hasMetal, int day)
    {
        if (mourning) return Flowers;
        uint turn = unchecked(Fnv(who.Id) + (uint)(day / Lasts));
        if (ToolOf(who.Job) is { } tool && turn % 2 == 0 && !hasMetal(tool)) return ToolPrefix + tool;
        var liked = Tastes.Of(who.Id);
        return FoodPrefix + liked[(int)(turn % (uint)liked.Count)];
    }

    /// <summary>The want they have today, chosen now if it is time for one; "" while they want nothing.</summary>
    public static string Current(NpcData who, bool mourning, Func<string, bool> hasMetal, int day)
    {
        if (who.Want != "" && day - who.WantDay < Lasts)
        {
            // A tool that has turned up since is wanted no longer
            if (!who.Want.StartsWith(ToolPrefix) || !hasMetal(who.Want.Substring(ToolPrefix.Length))) return who.Want;
        }
        else if (who.Want == "" && who.WantDay > 0 && day - who.WantDay < Rest) return "";
        who.Want = Choose(who, mourning, hasMetal, day);
        who.WantDay = day;
        return who.Want;
    }

    public static void Met(NpcData who, int day)
    {
        who.Want = "";
        who.WantDay = Math.Max(1, day);
    }

    public static int Amount(string want) => want.StartsWith(FoodPrefix) ? 3 : 1;

    /// <summary>Whether a thing, by its code path, is what is wanted. A tool is also checked by the game for what kind it is.</summary>
    public static bool Accepts(string want, string path)
    {
        if (want == Flowers) return path.StartsWith("flower-");
        if (want.StartsWith(ToolPrefix)) return ToolGrade.Metal(path);
        return want.StartsWith(FoodPrefix) && Tastes.Ingredient(path) == want.Substring(FoodPrefix.Length);
    }

    public static string Words(string want)
    {
        if (want == Flowers) return "flowers for a grave";
        if (want.StartsWith(ToolPrefix))
        {
            var tool = want.Substring(ToolPrefix.Length);
            return $"{(tool == "axe" ? "an" : "a")} {tool} of metal";
        }
        if (!want.StartsWith(FoodPrefix)) return "";
        var food = want.Substring(FoodPrefix.Length);
        return "some " + (food == "redmeat" ? "red meat" : food);
    }
}
