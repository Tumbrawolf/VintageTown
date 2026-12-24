using System;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>The jobs a townsperson can have. Empty string = no job.</summary>
public static class Jobs
{
    public const string None = "";
    public const string Woodcutter = "woodcutter";
    public const string Farmer = "farmer";
    public const string Gatherer = "gatherer";
    public const string Digger = "digger";
    /// <summary>Not assigned by the planner or the player: one person takes it on while a staked site has work (decision 409).</summary>
    public const string Builder = "builder";

    /// <summary>Jobs that can be assigned right now.</summary>
    public static readonly string[] Available = { Woodcutter, Farmer, Gatherer, Digger };

    public static string? Parse(string text)
    {
        if (string.Equals(text, "none", StringComparison.OrdinalIgnoreCase)) return None;
        return Available.FirstOrDefault(j => string.Equals(j, text, StringComparison.OrdinalIgnoreCase));
    }

    public static string Describe(string job) => job == None ? "no job" : job;
}
