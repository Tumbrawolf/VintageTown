using System;
using System.Collections.Generic;
using System.Linq;
using VintageTowns.Core.Crafting;

namespace VintageTowns.Core.Building;

/// <summary>One line of a building's parts list: what it needs, how many, and where it waits on site (a ground stack, or the pile chest).</summary>
public record Part(string Code, int Count, bool Stacks);

/// <summary>What still has to happen to fill a pile, with nothing counted twice (decision 402).</summary>
public class StockPlan
{
    /// <summary>Goods the chests already hold that should be carried to the pile: (concrete code, count).</summary>
    public List<(string code, int count)> Haul { get; } = new();
    /// <summary>Things the builders make on site from what is in the pile, as they go: (recipe id, batches).</summary>
    public List<(string recipe, int batches)> Make { get; } = new();
    /// <summary>Raw goods nobody holds or has on the way, that gatherers and woodcutters should bring: (pattern, count).</summary>
    public List<(string pattern, int count)> Gather { get; } = new();
    public bool Done => Haul.Count == 0 && Make.Count == 0 && Gather.Count == 0;
}

/// <summary>
/// The pile for a building (decisions 402 to 404): worked out from the parts list, what the pile holds, what is already on its way
/// (carried, or ordered to be crafted) and what the chests hold. Anything that can be made from what is on hand is made on site, so
/// its inputs are asked for instead of the finished part. Pure rules: nothing here knows about the game.
/// </summary>
public static class Stockpile
{
    /// <summary>
    /// The first longhouse's parts list. Provisional: it is replaced by the real design's list once the design is written and built
    /// (decision 374). Blocks that are laid in the world stack on the ground; doors and beds wait in the chest.
    /// </summary>
    public static readonly IReadOnlyList<Part> Longhouse = new List<Part>
    {
        new("game:rammed-light-plain", WallPlan.LonghouseBlocks, false),     // walls (whether a part lies in a ground stack is read from the game, not set here)
        new("game:slantedroofing-thatch-east-free", RoofPlan.Slopes, false),
        new("game:slantedroofingridge-thatch-ns-free", RoofPlan.Ridges, false),
        new("game:door-crude", 2, false),
        new("game:bed-hay-head-north", RoofPlan.Beds, false),
    };

    /// <summary>
    /// The longhouse with the walls the town can make (decision 406): planks when it holds a saw or planks (they lie in ground stacks),
    /// rammed earth otherwise (made from soil with no metal; it waits in the pile chest).
    /// </summary>
    public static IReadOnlyList<Part> LonghouseFor(bool planks) =>
        planks ? Longhouse.Select(p => p.Code == "game:rammed-light-plain" ? new Part("game:plank-*", p.Count * WallPlan.PlanksPerBlock, false) : p).ToList() : Longhouse;

    /// <summary>The parts of any design, with plank or rammed earth walls.</summary>
    public static IReadOnlyList<Part> For(Design design, bool planks) => LonghouseFor(planks).Select(p => p with
    {
        Count = p.Code == "game:rammed-light-plain" ? design.WallBlocks
            : p.Code == "game:plank-*" ? design.WallBlocks * WallPlan.PlanksPerBlock
            : p.Code.StartsWith("game:slantedroofing-") ? design.Slopes
            : p.Code.StartsWith("game:slantedroofingridge-") ? design.Ridges
            : p.Code == "game:door-crude" ? design.Doors
            : p.Code.StartsWith("game:bed-") ? design.Beds : p.Count,
    }).ToList();

    public static StockPlan Plan(IReadOnlyList<Part> parts, IReadOnlyDictionary<string, int> pile,
        IReadOnlyDictionary<string, int> onTheWay, IReadOnlyDictionary<string, int> store, ISet<string>? tools = null)
    {
        var plan = new StockPlan();
        var have = new Dictionary<string, int>(pile);                       // pile plus what is already on its way
        foreach (var kv in onTheWay) have[kv.Key] = have.GetValueOrDefault(kv.Key) + kv.Value;
        var chests = new Dictionary<string, int>(store);

        foreach (var part in parts) Need(plan, have, chests, new[] { part.Code }, part.Count, 0, tools);
        return plan;
    }

    private static int Take(Dictionary<string, int> from, string[] patterns, int qty, List<(string, int)>? taken)
    {
        int got = 0;
        foreach (var code in from.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList())
        {
            if (got >= qty) break;
            if (!patterns.Any(p => Recipes.Match(p, code)) || from[code] <= 0) continue;
            int n = Math.Min(qty - got, from[code]);
            from[code] -= n;
            got += n;
            taken?.Add((code, n));
        }
        return got;
    }

    private static void Need(StockPlan plan, Dictionary<string, int> have, Dictionary<string, int> chests, string[] patterns, int qty, int depth, ISet<string>? tools)
    {
        qty -= Take(have, patterns, qty, null);              // already in the pile or on its way
        if (qty <= 0) return;

        var fromChests = new List<(string, int)>();
        qty -= Take(chests, patterns, qty, fromChests);     // in the chests: carry it over
        foreach (var (code, n) in fromChests) Add(plan.Haul, code, n);
        if (qty <= 0) return;

        var recipe = Recipes.All.FirstOrDefault(r => (r.Tier == Tier.Basic || (r.Tool != null && tools?.Contains(r.Tool) == true)) && patterns.Any(p => Recipes.Match(p, r.Code)));
        if (recipe != null && depth < 4)                     // made on site from its inputs
        {
            int batches = (qty + recipe.Quantity - 1) / recipe.Quantity;
            AddMake(plan.Make, recipe.Id, batches);
            foreach (var ing in recipe.Inputs) Need(plan, have, chests, ing.Patterns, ing.Quantity * batches, depth + 1, tools);
            return;
        }
        Add(plan.Gather, patterns[0], qty);                  // raw: has to be brought in
    }

    private static void Add(List<(string, int)> list, string code, int n)
    {
        int i = list.FindIndex(x => x.Item1 == code);
        if (i < 0) list.Add((code, n)); else list[i] = (code, list[i].Item2 + n);
    }

    private static void AddMake(List<(string, int)> list, string id, int batches) => Add(list, id, batches);
}
