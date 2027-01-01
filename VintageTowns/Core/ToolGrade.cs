using System.Linq;

namespace VintageTowns.Core;

/// <summary>What a tool is made of, as far as replacing it goes (decision 636). Pure rules.</summary>
public static class ToolGrade
{
    private static readonly string[] Stones = { "flint", "chert", "obsidian", "granite", "andesite", "basalt", "peridotite" };

    /// <summary>0 for stone, 1 copper, 2 any bronze, 3 iron, 4 steel; -1 for anything else, which is left as it is.</summary>
    public static int Of(string path)
    {
        var made = path.Substring(path.LastIndexOf('-') + 1);
        if (Stones.Contains(made)) return 0;
        if (made == "copper") return 1;
        if (Metals.Bronzes.Contains(made)) return 2;
        if (made is "iron" or "meteoriciron") return 3;
        return made is "steel" or "blistersteel" ? 4 : -1;
    }

    public static bool Stone(string path) => Of(path) == 0;
    public static bool Metal(string path) => Of(path) > 0;
}
