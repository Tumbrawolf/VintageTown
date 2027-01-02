using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

public enum GatherKind { Berries, Reeds, Mushroom, Loose, Item, Grass, WildCrop, Branch, Tule }

/// <summary>Something to gather: a block at <see cref="Pos"/>, or (Item) an item entity lying there.</summary>
public record GatherTarget(GatherKind Kind, BlockPos Pos, long EntityId = 0)
{
    public override string ToString() => Kind switch
    {
        GatherKind.Berries => $"ripe berries at {Pos}",
        GatherKind.Reeds => $"reeds at {Pos}",
        GatherKind.Mushroom => $"a mushroom at {Pos}",
        GatherKind.Loose => $"loose sticks/stones at {Pos}",
        GatherKind.Grass => $"tall grass at {Pos}",
        GatherKind.Branch => $"a low branch at {Pos}",
        GatherKind.Tule => $"tule at {Pos}",
        GatherKind.WildCrop => $"a wild crop at {Pos}",
        _ => $"an item lying at {Pos}",
    };
}

/// <summary>
/// Finds things to gather inside a town's gathering areas: ripe berry bushes (the bush stays),
/// reeds (cut, the root stays and regrows), mushrooms, loose sticks/stones/flint, and items
/// lying on the ground. Block positions are rescanned every 20 seconds; ripeness is checked fresh.
/// </summary>
public partial class GatherFinder
{
    private const long RescanAfterMs = 20_000, ReserveMs = 60_000;
    private const int Below = 8, Above = 16;

    private readonly ICoreServerAPI api;
    private readonly GameIds ids;
    private readonly Reservations reservations;
    private readonly Dictionary<string, (long atMs, List<(GatherKind kind, BlockPos pos)> spots)> cache = new();

    public GatherFinder(ICoreServerAPI api, GameIds ids, Reservations reservations)
    {
        this.api = api;
        this.ids = ids;
        this.reservations = reservations;
    }

    public static string KeyOf(GatherTarget t) => t.Kind == GatherKind.Item ? $"gather:item:{t.EntityId}" : $"gather:{t.Pos.X},{t.Pos.Y},{t.Pos.Z}";

    public void Release(GatherTarget t, string owner) => reservations.Release(KeyOf(t), owner);

    /// <summary>Leaves a target alone for a while (something we cannot pick up, say), so gatherers don't keep going back to it.</summary>
    public void Shun(GatherTarget t, long forMs) => reservations.Force(KeyOf(t), "shunned", api.World.ElapsedMilliseconds, forMs);

    /// <summary>Patches somebody could not walk to: what lies beside one is out of reach too, so it is all left together.</summary>
    private readonly List<(int x, int z, int reach, long until)> unreachable = new();
    private const int PatchReach = 24, BedReach = 64, ThreatDays = 2;

    public void ShunPatch(GatherTarget t, long forMs)
    {
        Shun(t, forMs);
        long now = api.World.ElapsedMilliseconds;
        unreachable.RemoveAll(u => u.until <= now);
        // A second failure close by means the whole stretch is cut off (a long reed bed over the water), not one patch of it
        bool again = unreachable.Any(u => System.Math.Abs(u.x - t.Pos.X) <= BedReach && System.Math.Abs(u.z - t.Pos.Z) <= BedReach);
        unreachable.Add((t.Pos.X, t.Pos.Z, again ? BedReach : PatchReach, now + forMs));
    }

    public void Invalidate(TownData town) => cache.Remove(town.Id);

    /// <summary>The harvestable part of a block (berry bushes), if any.</summary>
    public static IHarvestable? Harvestable(IBlockAccessor ba, BlockPos pos)
    {
        var be = ba.GetBlockEntity(pos);
        if (be == null) return null;
        return be as IHarvestable ?? be.Behaviors?.OfType<IHarvestable>().FirstOrDefault();
    }

    /// <summary>
    /// Whether a berry bush has ripe fruit, read from its growth state (decision 464). The game's <c>IsHarvestable</c> is about taking
    /// a cutting with a knife: it said yes to anyone holding one, and the same bush was picked over and over.
    /// </summary>
    public static bool BushIsRipe(IBlockAccessor ba, BlockPos pos) =>
        ba.GetBlockEntity(pos)?.GetBehavior<BEBehaviorFruitingBush>()?.BState?.Growthstate == EnumFruitingBushGrowthState.Ripe;

    /// <summary>
    /// Picks a bush ourselves: the game's own harvest call crashes for wild bushes when no player is involved.
    /// The ripe drops land at the bush, and the bush goes back to its unripe state so it regrows.
    /// </summary>
    public static void HarvestBerries(IWorldAccessor world, IBlockAccessor ba, BlockPos pos)
    {
        var at = new Vec3d(pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5);
        foreach (var stack in PickBerries(world, ba, pos)) world.SpawnItemEntity(stack, at);
    }

    /// <summary>The same, handing over the fruit instead of dropping it.</summary>
    public static ItemStack[] PickBerries(IWorldAccessor world, IBlockAccessor ba, BlockPos pos)
    {
        var be = ba.GetBlockEntity(pos);
        var bh = be?.GetBehavior<BEBehaviorFruitingBush>() ?? throw new InvalidOperationException("no fruiting bush here");
        if (!BushIsRipe(ba, pos)) return Array.Empty<ItemStack>();
        ItemStack[]? drops = null;
        try { drops = bh.GetRipeDrops(null!); } catch { /* fall back below */ }
        if (drops == null || drops.Length == 0)
        {
            string type = ba.GetBlock(pos).Variant?["type"] ?? bh.Type ?? "blueberry";
            var fruit = world.GetItem(new AssetLocation("game:fruit-" + type));
            if (fruit != null) drops = new[] { new ItemStack(fruit, 3) };
        }
        typeof(BEBehaviorFruitingBush).GetMethod("setGrowthState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            ?.Invoke(bh, new object[] { EnumFruitingBushGrowthState.Mature });
        be!.MarkDirty(true);
        return drops ?? Array.Empty<ItemStack>();
    }

    /// <summary>Whether the target is still worth going for (ripe, not yet taken).</summary>
    public bool IsStillThere(GatherTarget t, Entity gatherer, ItemSlot hand)
    {
        var ba = api.World.BlockAccessor;
        switch (t.Kind)
        {
            case GatherKind.Item:
                return api.World.GetEntityById(t.EntityId) is EntityItem { Alive: true };
            case GatherKind.Berries:
                return BushIsRipe(ba, t.Pos);
            default:
                return Kind(ba.GetBlock(t.Pos)) == t.Kind;
        }
    }

    private GatherKind? Kind(Block b)
    {
        if (b is BlockCrop) return GatherKind.WildCrop;
        if (b.Code?.Path.StartsWith("leavesbranchy-grown") == true) return GatherKind.Branch;
        if (ids.IsBlockIn("fruitingBushes", b)) return GatherKind.Berries;
        if (ids.IsBlockIn("gatherReeds", b))
        {
            // Only cattails and papyrus make chests. Tule on land gives thatch, and brown sedge dry grass (decision 544)
            var path = b.Code?.Path ?? "";
            if (path.StartsWith("tallplant-coopersreed-") || path.StartsWith("tallplant-papyrus-")) return GatherKind.Reeds;
            if (path.StartsWith("tallplant-tule-land-normal")) return GatherKind.Tule;
            return path.StartsWith("tallplant-brownsedge-land-normal") ? GatherKind.Grass : null;
        }
        // Only ones townspeople will eat: a poisonous one would just take up a place in a chest
        if (ids.IsBlockIn("gatherMushrooms", b)) return TownFood.Satiety(api.World, new ItemStack(b), null) > 0 ? GatherKind.Mushroom : null;
        if (ids.IsBlockIn("gatherLoose", b)) return GatherKind.Loose;
        if (ids.IsBlockIn("gatherGrass", b) && IsCuttableGrass(b)) return GatherKind.Grass;
        return null;
    }

    /// <summary>Grass worth cutting is at least medium high: the game gives dry grass for medium, tall and very tall.</summary>
    public static bool IsCuttableGrass(Block b)
    {
        var parts = (b.Code?.Path ?? "").Split('-');
        return parts.Length >= 3 && parts[0] == "tallgrass" && parts[1] is "medium" or "tall" or "verytall";
    }

    /// <summary>The game's chance of dry grass from a cut, by how tall it is (worldproperties/block/tallgrass.json).</summary>
    private static double DryGrassChance(string height) => height switch { "verytall" => 1.0, "tall" => 0.8, "medium" => 0.4, _ => 0.2 };

    public static bool IsCutter(ItemStack? s) => s?.Collectible?.Tool is EnumTool.Knife or EnumTool.Scythe;

    /// <summary>Don't cut more once the town has this much dry grass in store: it keeps for building, but there is no use in a flood.</summary>
    public const int DryGrassCap = 400;
    /// <summary>Tule is cut while the town holds less thatch than this.</summary>
    public const int ThatchCap = 96;

    /// <summary>
    /// Cuts the grass ourselves (the game's cut needs a player). The grass is cut right down and grows back; the dry grass lands
    /// at the plant. Returns whether any dry grass came.
    /// </summary>
    public static bool CutGrass(IWorldAccessor world, IBlockAccessor ba, BlockPos pos)
    {
        var block = ba.GetBlock(pos);
        if (!IsCuttableGrass(block)) return false;
        string height = block.Code.Path.Split('-')[1];
        var short1 = world.GetBlock(new AssetLocation("game:tallgrass-veryshort-free"));
        if (short1 != null) ba.SetBlock(short1.BlockId, pos);
        else ba.BreakBlock(pos, null, 0f);
        if (world.Rand.NextDouble() > DryGrassChance(height)) return false;
        var dry = world.GetItem(new AssetLocation("game:drygrass"));
        if (dry == null) return false;
        world.SpawnItemEntity(new ItemStack(dry, 1 + (height == "verytall" ? world.Rand.Next(2) : 0)), new Vec3d(pos.X + 0.5, pos.Y + 0.3, pos.Z + 0.5));
        return true;
    }

    /// <summary>
    /// Cuts the whole patch round a tuft in one stop, not the one plant: roofs and beds take hundreds of dry grass, and a walk for
    /// each tuft took days. How many plants were cut.
    /// </summary>
    public static int CutPatch(IWorldAccessor world, IBlockAccessor ba, BlockPos centre)
    {
        int cut = 0;
        for (int dx = -2; dx <= 2; dx++)
            for (int dz = -2; dz <= 2; dz++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dz) > 3) continue;
                    var at = centre.AddCopy(dx, dy, dz);
                    if (!IsCuttableGrass(ba.GetBlock(at))) continue;
                    CutGrass(world, ba, at);
                    cut++;
                }
        return cut;
    }

    /// <summary>
    /// The dry grass a patch is likely to give, counting no tuft already in <paramref name="counted"/>, and with
    /// <paramref name="trim"/> cut short with nothing dropped: for a sleeping town, whose grass is in the chests already.
    /// </summary>
    public static double Patch(IWorldAccessor world, IBlockAccessor ba, BlockPos centre, HashSet<BlockPos>? counted, bool trim)
    {
        double dry = 0;
        var short1 = world.GetBlock(new AssetLocation("game:tallgrass-veryshort-free"));
        for (int dx = -2; dx <= 2; dx++)
            for (int dz = -2; dz <= 2; dz++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (Math.Abs(dx) + Math.Abs(dz) > 3) continue;
                    var at = centre.AddCopy(dx, dy, dz);
                    var block = ba.GetBlock(at);
                    if (!IsCuttableGrass(block) || counted?.Add(at) == false) continue;
                    string height = block.Code.Path.Split('-')[1];
                    dry += DryGrassChance(height) * (height == "verytall" ? 1.5 : 1);
                    if (trim && short1 != null) ba.SetBlock(short1.BlockId, at);
                }
        return dry;
    }

    private long lastDiagnosed;

    /// <summary>Why a berry bush was passed over (logged at most every 10 seconds, so the log stays readable).</summary>
    private void Diagnose(GatherTarget t, Entity gatherer, ItemSlot hand)
    {
        long now = api.World.ElapsedMilliseconds;
        if (now - lastDiagnosed < 10_000) return;
        lastDiagnosed = now;
        var ba = api.World.BlockAccessor;
        var be = ba.GetBlockEntity(t.Pos);
        string behaviours = be?.Behaviors == null ? "none" : string.Join(",", be.Behaviors.Select(b => b.GetType().Name));
        var harv = Harvestable(ba, t.Pos);
        string answer;
        try { answer = harv == null ? "no harvest behaviour" : harv.IsHarvestable(hand, gatherer).ToString(); }
        catch (Exception e) { answer = "threw " + e.Message; }
        string growth = "?";
        try { growth = be?.GetBehavior<BEBehaviorFruitingBush>()?.BState?.Growthstate.ToString() ?? "no state"; } catch (Exception e) { growth = "threw " + e.Message; }
        api.Logger.Notification("[VintageTowns] Berry bush at {0} passed over: block {1}, growth {5}, behaviours [{3}], IsHarvestable: {4}",
            t.Pos, ba.GetBlock(t.Pos).Code, be?.GetType().Name ?? "none", behaviours, answer, growth);
    }

    /// <summary>The nearest thing to gather, reserved for <paramref name="owner"/>.</summary>
    public GatherTarget? Find(TownData town, string owner, Entity gatherer, ItemSlot hand, out string reason, bool foodOnly = false, Func<bool>? allowGrass = null, TownFoodStock? stock = null, bool wantReeds = false, System.Func<GatherTarget, bool>? first = null, System.Func<GatherTarget, bool>? only = null)
    {
        var areas = WorkAreas.Pair(town.Markers, WorkAreas.Gathering).areas;
        long now = api.World.ElapsedMilliseconds;
        var from = gatherer.Pos.XYZ;
        var candidates = new List<GatherTarget>();

        // With no area marked the town gathers in a ring round itself (decision 525)
        foreach (var (kind, pos) in areas.Count > 0 ? Spots(town, areas) : RingSpots(town))
        {
            candidates.Add(new GatherTarget(kind, pos));
        }
        // Reeds for a chest the town wants are fetched from wherever they grow nearby, area or not (decision 432)
        var forChest = new HashSet<BlockPos>();
        if (wantReeds)
            foreach (var pos in ReedsNear(town))
            {
                forChest.Add(pos);
                candidates.Add(new GatherTarget(GatherKind.Reeds, pos));
            }
        foreach (var area in areas)
        {
            int low = Math.Min(area.CornerA.Y, area.CornerB.Y), high = Math.Max(area.CornerA.Y, area.CornerB.Y);
            var mid = new Vec3d((area.MinX + area.MaxX + 1) / 2.0, (low + high) / 2.0, (area.MinZ + area.MaxZ + 1) / 2.0);
            float hor = Math.Max(area.Width, area.Depth) / 2f + 1, vert = (high - low) / 2f + Above;
            foreach (var e in api.World.GetEntitiesAround(mid, hor, vert, e => e is EntityItem { Alive: true }))
            {
                var p = e.Pos.AsBlockPos;
                if (area.Contains(p.X, p.Z) && !(Discards.NoUse(api.World, town, ((EntityItem)e).Itemstack) && !Discards.StorehouseRoom(api.World, town)))
                    candidates.Add(new GatherTarget(GatherKind.Item, p, e.EntityId));
            }
        }

        // With no area marked, sticks lying about are picked up too: what felling and decay shake loose (decision 537)
        if (areas.Count == 0)
            foreach (var e in LyingSticks(town))
                candidates.Add(new GatherTarget(GatherKind.Item, e.Pos.AsBlockPos, e.EntityId));

        // Food is gathered by what the town wants (decision 388): not once it holds enough of that food, and the foods that keep best first
        // Nothing is gathered beside a beast somebody has lately seen (decision 664): they fled it and walked straight back
        double today = api.World.Calendar.TotalDays;
        candidates.RemoveAll(c => town.Threats.Any(t => today - t.Day < ThreatDays
            && (double)(t.Pos.X - c.Pos.X) * (t.Pos.X - c.Pos.X) + (double)(t.Pos.Z - c.Pos.Z) * (t.Pos.Z - c.Pos.Z) <= PatchReach * PatchReach));

        var foodRule = new Dictionary<string, (bool wanted, int tier)>();
        (bool wanted, int tier) RuleFor(GatherTarget t)
        {
            if (stock == null || t.Kind is not (GatherKind.Berries or GatherKind.Mushroom)) return (true, 0);
            string? code = TownFoodStock.ItemOf(api.World.BlockAccessor.GetBlock(t.Pos), t.Kind);
            string key = code ?? "";
            if (!foodRule.TryGetValue(key, out var r)) foodRule[key] = r = stock.Rule(town, code);
            return r;
        }
        int skippedFull = 0;
        bool? grassOk = null;   // asked once, and only if grass is the next best thing to do
        bool? knifeOk = null;
        var held = new Dictionary<string, int>();
        foreach (var at in town.Holdings)
            if (TownStorage.Inventory(api.World, at) is { } inv)
                foreach (var s in inv)
                    if (s.Itemstack?.Collectible?.Code?.Path is { } path) held[path] = held.GetValueOrDefault(path) + s.StackSize;
        // Branches are only broken while sticks are short, what people carry counted with what is stored (decision 537)
        bool sticksShort = SticksHeld(town) < Bootstrap.SticksWanted;
        // Nothing more of what the town already has its fill of, unless a storehouse has room for it (decision 575)
        bool keepAll = Discards.StorehouseRoom(api.World, town);
        bool Enough(GatherTarget t)
        {
            if (!keepAll && t.Kind == GatherKind.Item && api.World.GetEntityById(t.EntityId) is EntityItem { Itemstack.Collectible.Code: { } lying }
                && Stockpile.Full(held, lying.Path)) return true;
            if (!keepAll && t.Kind == GatherKind.Loose && api.World.BlockAccessor.GetBlock(t.Pos).Code?.Path.Split('-') is { } bits)
            {
                string piece = bits[0] == "loosestick" ? "stick" : bits[0] == "looseflints" ? "flint" : bits.Length > 1 ? "stone-" + bits[1] : "";
                if (piece.Length > 0 && Stockpile.Full(held, piece)) return true;
            }
            if (t.Kind == GatherKind.Branch) return !sticksShort || StandUnder(api.World.BlockAccessor, t.Pos) == null;
            var block = api.World.BlockAccessor.GetBlock(t.Pos);
            if (t.Kind == GatherKind.Tule) return held.GetValueOrDefault("thatch") >= ThatchCap;
            // A ripe one is food and always worth picking; a young one only gives seeds (decision 559)
            if (t.Kind == GatherKind.WildCrop)
                return !(block is BlockCrop { CropProps: { } grown } && int.TryParse(block.Code.Path.Split('-').Last(), out int stage) && stage >= grown.GrowthStages)
                    && held.GetValueOrDefault("seeds-" + block.Variant?["type"]) >= Bootstrap.SeedsWanted;
            if (t.Kind != GatherKind.Loose || areas.Count > 0) return false;
            var parts = (block.Code?.Path ?? "").Split('-');
            string item = parts[0] == "loosestick" ? "stick" : parts[0] == "looseflints" ? "flint" : parts.Length > 1 ? "stone-" + parts[1] : "";
            return held.GetValueOrDefault(item) >= Bootstrap.LooseWanted;
        }
        bool Ripe(GatherTarget t) => t.Kind == GatherKind.WildCrop && api.World.BlockAccessor.GetBlock(t.Pos) is var b && b is BlockCrop { CropProps: { } crop }
            && int.TryParse(b.Code.Path.Split('-').Last(), out int stage) && stage >= crop.GrowthStages;
        bool Edible(GatherTarget t) => t.Kind is GatherKind.Berries or GatherKind.Mushroom || Ripe(t);
        bool hungry = town.FoodDaysNow < Bootstrap.LowFoodDays;
        // An errand comes first; then, while stores are low, anything to eat; grass last
        candidates.RemoveAll(t => Membership.InLot(town, t.Pos.X, t.Pos.Z));
        foreach (var t in candidates.OrderBy(t => forChest.Contains(t.Pos) && t.Kind == GatherKind.Reeds || first != null && first(t) ? -2 : hungry && Edible(t) ? -1 : t.Kind is GatherKind.Grass or GatherKind.Tule ? 1 : 0).ThenBy(t => RuleFor(t).tier).ThenBy(t => from.SquareDistanceTo(t.Pos.X + 0.5, t.Pos.Y, t.Pos.Z + 0.5)))
        {
            if (t.Kind is GatherKind.Berries or GatherKind.Mushroom && !RuleFor(t).wanted) { skippedFull++; continue; }
            if (only != null && !only(t)) continue;
            if (Enough(t)) continue;
            if (t.Kind == GatherKind.Grass)
            {
                grassOk ??= allowGrass?.Invoke() ?? false;
                if (grassOk != true) continue;
            }
            if (t.Kind == GatherKind.Tule)
            {
                knifeOk ??= IsCutter(hand.Itemstack) || town.Holdings.Any(at => TownStorage.Inventory(api.World, at) is { } inv && inv.Any(s => IsCutter(s.Itemstack)));
                if (knifeOk != true) continue;
            }
            if (foodOnly && !Edible(t)) continue;   // a food emergency: no sticks and stones
            if (t.Kind == GatherKind.Reeds && !wantReeds) continue;   // only chests are made of them: none are cut for stock (decision 479)
            if (reservations.IsTakenByOther(KeyOf(t), owner, now)) continue;
            if (unreachable.Any(u => u.until > now && System.Math.Abs(u.x - t.Pos.X) <= u.reach && System.Math.Abs(u.z - t.Pos.Z) <= u.reach)) continue;
            if (!IsStillThere(t, gatherer, hand)) { if (t.Kind == GatherKind.Berries) Diagnose(t, gatherer, hand); continue; }
            reservations.TryReserve(KeyOf(t), owner, now, ReserveMs);
            reason = "";
            return t;
        }
        string where = areas.Count > 0 ? "in the gathering area" : "round the town";
        reason = foodOnly ? $"no ripe berries or mushrooms {where} (food comes first)" : $"nothing ripe or lying around {where}";
        if (skippedFull > 0) reason += $" ({skippedFull} food spot(s) left alone: the town already holds enough of that food)";
        return null;
    }

    private const int BranchReach = 4;

    /// <summary>Where someone stands to break the branch at <paramref name="branch"/>: open ground no further than they can reach below it.</summary>
    public static BlockPos? StandUnder(IBlockAccessor ba, BlockPos branch)
    {
        bool Open(BlockPos p) => ba.GetBlock(p).GetCollisionBoxes(ba, p) is not { Length: > 0 };
        for (int dy = 1; dy <= BranchReach; dy++)
        {
            var at = branch.DownCopy(dy);
            var block = ba.GetBlock(at);
            if (Open(at) || block.BlockMaterial == EnumBlockMaterial.Leaves) continue;
            var stand = at.UpCopy();
            return block.BlockMaterial != EnumBlockMaterial.Wood && Open(stand) && Open(stand.UpCopy()) ? stand : null;
        }
        return null;
    }



    private const int ReedRadius = 64;

    /// <summary>Everything the town knows can be gathered: in its gathering areas, or in the ring round it.</summary>
    public IReadOnlyList<(GatherKind kind, BlockPos pos)> Known(TownData town)
    {
        var areas = WorkAreas.Pair(town.Markers, WorkAreas.Gathering).areas;
        return areas.Count > 0 ? Spots(town, areas) : RingSpots(town);
    }

    private List<(GatherKind, BlockPos)> Spots(TownData town, List<WorkArea> areas)
    {
        long now = api.World.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && now - c.atMs < RescanAfterMs) return c.spots;

        var ba = api.World.BlockAccessor;
        var found = new List<(GatherKind, BlockPos)>();
        foreach (var area in areas)
        {
            int low = Math.Min(area.CornerA.Y, area.CornerB.Y), high = Math.Max(area.CornerA.Y, area.CornerB.Y);
            ba.WalkBlocks(new BlockPos(area.MinX, Math.Max(1, low - Below), area.MinZ), new BlockPos(area.MaxX, high + Above, area.MaxZ),
                (block, x, y, z) =>
                {
                    var kind = Kind(block);
                    if (kind == GatherKind.WildCrop && ba.GetBlock(new BlockPos(x, y - 1, z)) is BlockFarmland) return;
                    if (kind != null) found.Add((kind.Value, new BlockPos(x, y, z)));
                });
        }
        cache[town.Id] = (now, found);
        return found;
    }
}
