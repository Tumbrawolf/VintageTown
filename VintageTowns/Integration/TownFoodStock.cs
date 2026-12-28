using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Planning;

namespace VintageTowns.Integration;

/// <summary>
/// What the town holds of each food, and whether it wants more of it (decision 388). Read from the chests at most every
/// 20 seconds per town, since gatherers ask often.
/// </summary>
public class TownFoodStock
{
    private readonly IWorldAccessor world;
    private readonly TownBooks books;
    private readonly TownsConfig config;
    private readonly Dictionary<string, (long atMs, Dictionary<string, double> satiety)> cache = new();
    private readonly Dictionary<string, double> freshDays = new();
    private const long RereadMs = 20_000;

    public TownFoodStock(IWorldAccessor world, TownBooks books, TownsConfig config)
    {
        this.world = world;
        this.books = books;
        this.config = config;
    }

    /// <summary>Days an item stays fresh, or 0 if it doesn't spoil (or we can't tell).</summary>
    public double FreshDays(string code)
    {
        if (freshDays.TryGetValue(code, out var known)) return known;
        double days = 0;
        var loc = new AssetLocation(code);
        var item = world.GetItem(loc);
        ItemStack? stack = item != null ? new ItemStack(item) : world.GetBlock(loc) is { BlockId: > 0 } b ? new ItemStack(b) : null;
        var perish = stack?.Collectible.GetTransitionableProperties(world, stack, null)?.FirstOrDefault(t => t.Type == EnumTransitionType.Perish);
        if (perish != null) days = perish.FreshHours.avg / System.Math.Max(1, world.Calendar.HoursPerDay);
        freshDays[code] = days;
        return days;
    }

    private Dictionary<string, double> Stored(TownData town)
    {
        long now = world.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && now - c.atMs < RereadMs) return c.satiety;
        var map = new Dictionary<string, double>();
        foreach (var pos in town.Storage)
            if (TownStorage.Inventory(world, pos) is { } inv)
                foreach (var slot in inv)
                {
                    double s = TownFood.Satiety(world, slot.Itemstack, null);
                    if (s <= 0) continue;
                    string code = slot.Itemstack!.Collectible.Code.ToString();
                    map[code] = map.GetValueOrDefault(code) + s * slot.StackSize;
                }
        cache[town.Id] = (now, map);
        return map;
    }

    /// <summary>The item a gatherable food target yields, by code, or null if unknown.</summary>
    public static string? ItemOf(Block block, GatherKind kind)
    {
        if (kind == GatherKind.Berries) return block.Variant?["type"] is { } type ? "game:fruit-" + type : null;
        if (kind == GatherKind.Mushroom) return block.Drops?.FirstOrDefault()?.ResolvedItemstack?.Collectible?.Code?.ToString();
        return null;
    }

    /// <summary>Whether to gather more of this food, and how it ranks (0 keeps best). Unknown foods are always wanted.</summary>
    public (bool wanted, int tier) Rule(TownData town, string? code)
    {
        if (code == null) return (true, 1);
        double fresh = FreshDays(code);
        int people = town.Npcs.Count;
        double wantedDays = books.SeasonAt(town).FoodDaysWanted();
        double have = Stored(town).GetValueOrDefault(code);
        return (FoodTargets.Wanted(have, fresh, wantedDays, people, config.SatietyPerDay), FoodTargets.Tier(fresh));
    }

    /// <summary>One line per food in store, for the info command: what, how much, and its target.</summary>
    public IEnumerable<string> Describe(TownData town)
    {
        double wantedDays = books.SeasonAt(town).FoodDaysWanted();
        foreach (var (code, have) in Stored(town).OrderByDescending(kv => kv.Value))
        {
            double fresh = FreshDays(code);
            double target = FoodTargets.TargetSatiety(fresh, wantedDays, town.Npcs.Count, config.SatietyPerDay);
            yield return $"{code.Replace("game:", "")}: {have / System.Math.Max(1, town.Npcs.Count * config.SatietyPerDay):0.#} of {target / System.Math.Max(1, town.Npcs.Count * config.SatietyPerDay):0.#} days ({(fresh <= 0 ? "keeps" : $"fresh {fresh:0.#} days")})";
        }
    }
}
