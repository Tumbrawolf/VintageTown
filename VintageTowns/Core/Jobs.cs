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
    /// <summary>Takes wild game near the town and cooks it (decision 512); one in towns of six or more.</summary>
    public const string Hunter = "hunter";
    /// <summary>Makes jugs and storage vessels from clay (decision 515); one in towns of nine or more.</summary>
    public const string Potter = "potter";
    public const string Digger = "digger";
    /// <summary>Makes the town's tools, baskets, chests and building parts (decision 576); one in towns of seven or more.</summary>
    public const string Crafter = "crafter";
    /// <summary>Works the town's mine and picks up loose ore (decision 577); one in towns of eight or more.</summary>
    public const string Miner = "miner";
    /// <summary>Burns charcoal, melts copper and makes the town's metal tools (decision 578); one in towns of ten or more.</summary>
    public const string Smith = "smith";
    /// <summary>Tans hides, spins flax and clothes the town (decision 579); one in towns of twelve or more.</summary>
    public const string Tailor = "tailor";
    /// <summary>Keeps dangerous creatures off the town (decisions 112 and 608); one in towns of eight or more, then one for every six.</summary>
    public const string Guard = "guard";
    /// <summary>Cooks the town's grain (decision 556); one in towns of eight or more, and before that the farmer does it.</summary>
    public const string Cook = "cook";
    /// <summary>
    /// A job a player can give. With nobody given it, the town borrows someone while a site has work (decisions 409, 438).
    /// </summary>
    public const string Builder = "builder";

    /// <summary>Both set out from the town and report what they saw when they return (decision 55).</summary>
    public const string Scout = "scout";
    public const string Prospector = "prospector";

    public static bool Explores(string job) => job == Scout || job == Prospector;

    /// <summary>Jobs that can be assigned right now.</summary>
    public static readonly string[] Available = { Woodcutter, Farmer, Gatherer, Cook, Hunter, Crafter, Miner, Potter, Smith, Tailor, Guard, Digger, Builder, Scout, Prospector };

    public static string? Parse(string text)
    {
        if (string.Equals(text, "none", StringComparison.OrdinalIgnoreCase)) return None;
        return Available.FirstOrDefault(j => string.Equals(j, text, StringComparison.OrdinalIgnoreCase));
    }

    public static string Describe(string job) => job == None ? "no job" : job;
}
