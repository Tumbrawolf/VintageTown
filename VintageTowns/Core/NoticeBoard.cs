using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>
/// What a town's notice board asks for (decisions 741, 748, 753): the goods it is really short of, food first when food is short,
/// then what the building in hand wants, and what it pays for them. Pure rules.
/// </summary>
public static class NoticeBoard
{
    /// <summary>So many of one kind of goods wanted, by the market's name for it, and the gears paid for the lot.</summary>
    public record Request(string Kind, string Name, int Amount, int Gears);

    /// <summary>Requests on the board at once, how many of them may be food, and how many market lots one asks for at most.</summary>
    public const int Shown = 5, FoodShown = 2, MostLots = 3;

    // Asked of anyone passing. Tools and the like are asked for only when someone in town is without
    private static readonly string[] Everyday = { "log-", "plank-", "firewood", "stick", "stone-", "flint", "clay-", "drygrass", "cattailtops", "flaxfibers" };

    /// <summary>What a building under way is made of.</summary>
    public static readonly string[] Building = { "log-", "plank-", "stick", "stone-", "clay-", "drygrass" };

    public static int Held(IReadOnlyDictionary<string, int> held, Market.Good good) => held.Where(h => Market.Of(h.Key) == good).Sum(h => h.Value);

    public static List<Request> Requests(IReadOnlyDictionary<string, int> held, bool foodShort, bool building, IReadOnlyCollection<string> tools)
    {
        var wanted = new List<(Request request, int rank, double have)>();
        foreach (var good in Market.Goods)
        {
            if (!good.Food && !Everyday.Contains(good.Kind) && !tools.Contains(good.Kind)) continue;
            int have = Held(held, good), lots = Math.Min(MostLots, (good.Keep - have) / good.Lot);
            if (tools.Contains(good.Kind)) lots = 1;
            if (lots < 1) continue;
            // Better than the stall, which pays double for what the town has none of
            int gears = (have == 0 ? 2 : 1) * good.Gears * lots + 1;
            int rank = tools.Contains(good.Kind) || good.Food && foodShort ? 0 : building && Building.Contains(good.Kind) ? 1 : 2;
            wanted.Add((new Request(good.Kind, good.Name, good.Lot * lots, gears), rank, have / (double)good.Keep));
        }
        var board = new List<Request>();
        int food = 0;
        foreach (var (request, _, _) in wanted.OrderBy(w => w.rank).ThenBy(w => w.have))
        {
            bool isFood = Market.Of(request.Kind)!.Food;
            if (isFood && food >= FoodShown) continue;
            board.Add(request);
            if (isFood) food++;
            if (board.Count == Shown) break;
        }
        return board;
    }

    /// <summary>How much of something there is, said as a townsperson would.</summary>
    public static string Words(int have, int keep) => have <= 0 ? "none" : have < keep / 2 ? "a little" : have < keep * 3 / 2 ? "enough" : "plenty";
}
