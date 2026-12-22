using System.Linq;
using System.Text;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Integration.Crafting;

public static class CraftingText
{
    private static string Name(Ingredient i)
    {
        string first = i.Patterns[0].Replace("game:", "");
        return $"{i.Quantity} x {first}{(i.Patterns.Length > 1 ? " (or similar)" : "")}";
    }

    public static string RecipeList()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Name (to order) - makes - from:");
        foreach (var r in Recipes.All)
            sb.AppendLine($"{r.Id} - {r.Quantity} x {r.Name} - {string.Join(", ", r.Inputs.Select(Name))}{(r.Tool != null ? $"; needs an {r.Tool}" : "")}");
        sb.AppendLine("Anyone can make these (decision 385); metal goods wait for a blacksmith.");
        return sb.ToString();
    }
}
