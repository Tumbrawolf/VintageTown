using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Planning;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>Reads the world into what the planner needs: the ledger, the season, and the town at a glance.</summary>
public class TownBooks
{
    public const string GoodsAsset = "vintagetowns:config/goods.json";

    private record Category(string Code, string Name, AssetLocation[] Match);

    /// <summary>Tools the town keeps count of, and what to call them.</summary>
    private static readonly Dictionary<EnumTool, string> Tools = new()
    {
        [EnumTool.Axe] = "axe", [EnumTool.Hoe] = "hoe", [EnumTool.Shovel] = "shovel", [EnumTool.Knife] = "knife",
        [EnumTool.Pickaxe] = "pickaxe", [EnumTool.Hammer] = "hammer", [EnumTool.Saw] = "saw",
    };

    private readonly ICoreServerAPI api;
    private readonly TownsConfig config;
    private readonly List<Category> categories = new();
    private readonly Dictionary<AssetLocation, string?> categoryOf = new();
    private readonly Dictionary<string, (int day, Season season)> seasons = new();

    /// <summary>Whether a town has digging to do; set once the pile and road work exist.</summary>
    public System.Func<TownData, bool>? DigWork { get; set; }

    /// <summary>Whether a building site is waiting on earth.</summary>
    public System.Func<TownData, bool>? EarthWanted { get; set; }

    public TownBooks(ICoreServerAPI api, TownsConfig config)
    {
        this.api = api;
        this.config = config;
        var asset = api.Assets.TryGet(new AssetLocation(GoodsAsset));
        if (asset == null)
        {
            api.Logger.Warning("[VintageTowns] Missing {0}; the ledger only knows food and tools.", GoodsAsset);
            return;
        }
        foreach (var prop in JObject.Parse(asset.ToText()).Properties())
        {
            if (prop.Value is not JObject o || o["match"] is not JArray match) continue;
            categories.Add(new Category(prop.Name, o["name"]?.ToString() ?? prop.Name, match.Select(m => new AssetLocation(m.ToString())).ToArray()));
        }
    }

    /// <summary>One self-check per category, so renamed items show up by name after a game update.</summary>
    public void AddChecks(SelfCheck checks)
    {
        foreach (var cat in categories)
        {
            checks.Add("goods:" + cat.Code, $"Goods '{cat.Name}'", () =>
            {
                var missing = cat.Match.Where(p => api.World.SearchBlocks(p).Length == 0 && api.World.SearchItems(p).Length == 0).ToList();
                return missing.Count == 0 ? null : "No block or item matches: " + string.Join(", ", missing);
            });
        }
    }

    public string NameOf(string code) =>
        code == Ledger.Food ? "Food" : code.StartsWith("tool:") ? char.ToUpper(code[5]) + code[6..] + "s" : categories.FirstOrDefault(c => c.Code == code)?.Name ?? code;

    /// <summary>Counts the town's stores, or null if some storage isn't loaded: a guess would read as a shortage.</summary>
    public Ledger? Read(TownData town)
    {
        var ledger = new Ledger();
        foreach (var pos in town.Holdings)
        {
            if (api.World.BlockAccessor.GetChunkAtBlockPos(pos.X, pos.Y, pos.Z) == null) return null;
            var inventory = TownStorage.Inventory(api.World, pos);
            if (inventory == null) continue;
            foreach (var slot in inventory)
            {
                if (!SpoilWork.IsCrate(pos)) ledger.Slots++;   // a crate takes only its own kind
                if (slot.Empty) { ledger.FreeSlots++; continue; }
                var stack = slot.Itemstack;
                double satiety = TownFood.Satiety(api.World, stack, null);
                if (satiety > 0)
                {
                    // Porridge, in its pot or put up in a crock, counts as grain: a filled crock has no food values of its own
                    var own = KitchenWork.HasMeal(api.World, stack) ? null : stack.Collectible.GetNutritionProperties(api.World, stack, null);
                    string kind = own?.FoodCategory.ToString().ToLowerInvariant() ?? "grain";
                    ledger.AddFood(kind, satiety * stack.StackSize);
                }
                else if (ToolCode(stack) is { } tool) ledger.Add(tool, stack.StackSize);
                else if (CategoryOf(stack.Collectible.Code) is { } code) ledger.Add(code, stack.StackSize);
            }
        }
        return ledger;
    }

    private static string? ToolCode(ItemStack? stack) =>
        stack?.Collectible.Tool is { } tool && Tools.TryGetValue(tool, out var name) ? "tool:" + name : null;

    private string? CategoryOf(AssetLocation code)
    {
        if (!categoryOf.TryGetValue(code, out var found))
        {
            found = categories.FirstOrDefault(c => c.Match.Any(p => WildcardUtil.Match(p, code)))?.Code;
            categoryOf[code] = found;
        }
        return found;
    }

    /// <summary>The growing year at the town's center. Worked out once a day.</summary>
    public Season SeasonAt(TownData town)
    {
        var calendar = api.World.Calendar;
        int today = (int)calendar.TotalDays;
        if (seasons.TryGetValue(town.Id, out var known) && known.day == today) return known.season;

        var pos = new BlockPos(town.Center.X, town.Center.Y, town.Center.Z);
        double Temperature(double when) =>
            api.World.BlockAccessor.GetClimateAt(pos, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, when)?.Temperature ?? 10;
        // Coldest around 4 in the morning, warmest around 4 in the afternoon
        var means = Enumerable.Range(0, Math.Max(1, calendar.DaysPerYear))
            .Select(d => (Temperature(today + d + 4 / 24.0) + Temperature(today + d + 16 / 24.0)) / 2).ToList();
        var season = Season.From(means);
        seasons[town.Id] = (today, season);
        return season;
    }

    /// <summary>Everything the planner looks at, or null if the stores can't be read just now.</summary>
    public TownView? View(TownData town)
    {
        if (Read(town) is not { } ledger) return null;
        var held = new Dictionary<string, int>();
        foreach (var npc in town.Npcs)
        {
            if (api.World.GetEntityById(npc.EntityId) is EntityTownsperson tp && ToolCode(tp.RightHandItemSlot?.Itemstack) is { } tool)
                held[tool] = held.GetValueOrDefault(tool) + 1;
        }
        return new TownView
        {
            People = town.Npcs.Where(n => !n.OnTrial && !n.Child).ToList(),
            Stores = ledger,
            Season = SeasonAt(town),
            SatietyPerDay = config.SatietyPerDay,
            UsableBeds = town.Beds.Count - (town.Npcs.Count - town.Mouths),
            StorageCount = town.Storage.Count,
            FieldPlots = WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas.Sum(a => a.Width * a.Depth),
            HasGatheringArea = WorkAreas.Pair(town.Markers, WorkAreas.Gathering).areas.Count > 0,
            HeldTools = held,
            Today = api.World.Calendar.TotalDays,
            LastLossDay = town.LastLossDay,
            DigWork = DigWork?.Invoke(town) == true,
            SiteNeedsEarth = EarthWanted?.Invoke(town) == true,
        };
    }

    /// <summary>Saves today's stores and settles which need comes first. Called while the town is awake.</summary>
    public void Update(TownData town)
    {
        if (View(town) is not { } view) return;
        LedgerHistory.Snapshot(town, view.Stores, (int)api.World.Calendar.TotalDays);
        var (large, small) = Helping.Slots(Adviser.Needs(view), town.PlanNeed, town.SmallPlanNeed);
        town.PlanNeed = large?.Code ?? "";
        town.SmallPlanNeed = small?.Code ?? "";
    }
}
