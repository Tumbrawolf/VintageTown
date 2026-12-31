using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using VintageTowns.Integration.Crafting;

namespace VintageTowns.Integration;

/// <summary>
/// The spoil yard and its crates (decisions 593, 594). Nothing is set down loose as a block: earth and rock wait in the chests,
/// and once a town has a saw it makes crates for them.
/// </summary>
public static class SpoilWork
{
    private static readonly HashSet<BlockCoord> crates = new();
    /// <summary>How many of a kind are in the chests before a crate is made for it.</summary>
    private const int CrateFrom = 32;
    private const int Reach = 144;

    private static BlockPos Pos(BlockCoord c) => new(c.X, c.Y, c.Z);

    public static bool IsCrate(BlockCoord c) => crates.Contains(c);

    private static bool Crated(IBlockAccessor ba, BlockCoord c) => ba.GetBlock(Pos(c)).Code?.Path == "crate";

    private static bool Wants(ItemStack? s) => s is { Class: EnumItemClass.Block } && Spoil.Block(s.Collectible.Code.Path);

    /// <summary>What a crate holds, or null while it holds nothing.</summary>
    private static string? KindIn(IWorldAccessor world, BlockCoord c) =>
        TownStorage.Inventory(world, c)?.FirstOrDefault(s => !s.Empty)?.Itemstack!.Collectible.Code.Path;

    private static bool RoomFor(IWorldAccessor world, BlockCoord c, ItemStack stack) =>
        TownStorage.Inventory(world, c) is { } inv && (KindIn(world, c) is not { } held || held == stack.Collectible.Code.Path)
        && inv.Any(s => s.Empty || s.StackSize < s.Itemstack!.Collectible.MaxStackSize);

    /// <summary>A crate takes one kind of dug block and nothing else.</summary>
    public static bool CrateTakes(IWorldAccessor world, BlockCoord c, ItemSlot source) =>
        source.Itemstack is { } stack && Wants(stack) && RoomFor(world, c, stack);

    /// <summary>The crate for these: one that holds the same already, else an empty one; nearest of each.</summary>
    public static BlockCoord? CrateFor(IWorldAccessor world, TownData town, Vec3d from, ItemStack stack) =>
        // One that lately took none is left out, or goods go from chest to crate and back without end
        !Wants(stack) ? null : town.Crates.Where(c => RoomFor(world, c, stack) && !TownStorage.LatelyRefused(world, c, stack))
            .OrderBy(c => KindIn(world, c) == null ? 1 : 0).ThenBy(c => c.DistanceSq(from.X, from.Y, from.Z)).Cast<BlockCoord?>().FirstOrDefault();

    /// <summary>The dug blocks lying in the chests.</summary>
    private static IEnumerable<(BlockCoord chest, ItemStack stack)> InChests(IWorldAccessor world, TownData town) =>
        town.Storage.SelectMany(c => (TownStorage.Inventory(world, c)?.Where(s => Wants(s.Itemstack)) ?? Enumerable.Empty<ItemSlot>())
            .Select(s => (c, s.Itemstack!)));

    /// <summary>Whether a kind is piling up in the chests that no crate has room for.</summary>
    public static bool CrateDue(IWorldAccessor world, TownData town) =>
        InChests(world, town).GroupBy(g => g.stack.Collectible.Code.Path)
            .Any(g => g.Sum(x => x.stack.StackSize) >= CrateFrom && CrateFor(world, town, Vec3d.Zero, g.First().stack) == null);

    /// <summary>Dug blocks in a chest that a crate has room for: where to take them from, and what they are.</summary>
    public static (BlockCoord from, string code)? NextToCrate(IWorldAccessor world, TownData town, Vec3d from)
    {
        if (town.Crates.Count == 0) return null;
        foreach (var (chest, stack) in InChests(world, town).OrderBy(g => g.chest.DistanceSq(from.X, from.Y, from.Z)))
            if (CrateFor(world, town, from, stack) != null) return (chest, stack.Collectible.Code.ToString());
        return null;
    }

    /// <summary>Empty, with something to rest on and nothing over it: a crate has to open.</summary>
    private static bool Open(IBlockAccessor ba, BlockCoord c)
    {
        var p = Pos(c);
        if (ba.GetChunkAtBlockPos(p) == null) return false;
        var b = ba.GetBlock(p);
        return (b.Id == 0 || b.Replaceable >= 6000) && !ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid()
            && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] && ba.GetBlock(p.UpCopy()).Id == 0;
    }

    /// <summary>An open place for a crate in one of the yards.</summary>
    public static BlockCoord? CrateSpot(IWorldAccessor world, TownData town)
    {
        foreach (var yard in town.Yards)
            foreach (var cell in Spoil.CratePlaces(yard))
                if (Open(world.BlockAccessor, cell)) return cell;
        return null;
    }

    /// <summary>Sets a crate down from the bag. False when it could not go there.</summary>
    public static bool PlaceCrate(IWorldAccessor world, TownData town, ItemSlot slot, BlockCoord at)
    {
        var ba = world.BlockAccessor;
        if (slot.Itemstack?.Block?.Code?.Path != "crate" || !Open(ba, at)) return false;
        ba.SetBlock(slot.Itemstack.Block.BlockId, Pos(at), slot.Itemstack);
        if (ba.GetBlockEntity(Pos(at)) is not IBlockEntityContainer) return false;
        slot.TakeOut(1);
        slot.MarkDirty();
        if (!town.Crates.Contains(at)) town.Crates.Add(at);
        if (!town.Owned.Contains(at)) town.Owned.Add(at);
        crates.Add(at);
        TownRegistry.Record(town, world.Calendar.TotalDays, "A crate was set down in the spoil yard.");
        return true;
    }

    /// <summary>Orders a crate, and the planks for it, when a kind is piling up and the town has a saw.</summary>
    public static void EnsureCrateOrder(IWorldAccessor world, TownData town, Entities.EntityTownsperson tp, CraftOrders orders)
    {
        var woods = Core.Crafting.Recipes.Woods.Where(w => w != "aged").ToList();
        var held = TownCrafting.Held(world, town, tp);
        bool wanted = held.Keys.Any(k => k.StartsWith("game:saw-")) && !held.ContainsKey("game:crate") && CrateDue(world, town);
        string wood = woods.OrderByDescending(w => held.GetValueOrDefault("game:plank-" + w))
            .ThenByDescending(w => held.GetValueOrDefault("game:log-placed-" + w + "-ud")).First();
        foreach (var w in woods) if (!wanted || w != wood) orders.Remove(town, "crate-" + w);
        if (!wanted) return;
        if (orders.For(town).All(o => o.RecipeId != "crate-" + wood)) orders.Add(town, "crate-" + wood, 1);
        if (held.GetValueOrDefault("game:plank-" + wood) < 16 && orders.For(town).All(o => o.RecipeId != "planks-" + wood)) orders.Add(town, "planks-" + wood, 2);
    }

    /// <summary>Notes which crates still stand.</summary>
    public static void Refresh(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        town.Crates.RemoveAll(c => ba.GetChunkAtBlockPos(Pos(c)) != null && !Crated(ba, c));
        foreach (var crate in town.Crates) crates.Add(crate);
    }

    /// <summary>What state the yards are in, for the log.</summary>
    public static string State(IWorldAccessor world, TownData town)
    {
        int free = town.Yards.SelectMany(Spoil.CratePlaces).Count(c => Open(world.BlockAccessor, c));
        int waiting = InChests(world, town).Sum(g => g.stack.StackSize);
        return $"{town.Yards.Count} yard(s), {town.Crates.Count} crate(s), {free} free crate place(s), {waiting} dug block(s) in chests";
    }

    /// <summary>Level open ground near home for a yard, clear of what is planned or built.</summary>
    public static SpoilYard? FindSite(IBlockAccessor ba, TownData town, List<Rect> taken, out string why)
    {
        int built = 0, unloaded = 0, rough = 0, water = 0, unnatural = 0, slope = 0;
        var p = new BlockPos(0, 0, 0);
        int cx = town.Center.X, cz = town.Center.Z;
        // Nearest first, well out if it must: a grown town has planned all the ground close in
        var spots = from x in Enumerable.Range(-Reach / 4, Reach / 2 + 1)
                    from z in Enumerable.Range(-Reach / 4, Reach / 2 + 1)
                    orderby x * x + z * z
                    select (x: cx + x * 4, z: cz + z * 4);
        foreach (var (x, z) in spots)
        {
            int minX = x - Spoil.Width / 2, minZ = z - Spoil.YardDeep / 2;
            if (taken.Any(r => minX - 2 < r.X + r.Width && minX + Spoil.Width + 2 > r.X && minZ - 2 < r.Z + r.Depth && minZ + Spoil.YardDeep + 2 > r.Z)) { built++; continue; }
            if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) { unloaded++; continue; }
            int ground = ba.GetRainMapHeightAt(x, z), level = 0;
            bool fine = true;
            for (int ox = 0; ox < Spoil.Width && fine; ox++)
                for (int oz = 0; oz < Spoil.YardDeep && fine; oz++)
                {
                    if (ba.GetChunkAtBlockPos(p.Set(minX + ox, 1, minZ + oz)) == null) { unloaded++; fine = false; break; }
                    int top = ba.GetRainMapHeightAt(minX + ox, minZ + oz);
                    p.Set(minX + ox, top, minZ + oz);
                    if (System.Math.Abs(top - ground) > 1) { rough++; fine = false; }
                    else if (!MineWork.Ground(ba.GetBlock(p).Code?.Path ?? "")) { unnatural++; fine = false; }
                    else if (ba.GetBlock(p.UpCopy(), BlockLayersAccess.Fluid).Id != 0) { water++; fine = false; }
                    else if (top == ground) level++;
                }
            // Level enough that most of it can be used
            if (!fine) continue;
            if (level < Spoil.Width * Spoil.YardDeep * 7 / 10) { slope++; continue; }
            why = "";
            return new SpoilYard { MinX = minX, MinZ = minZ, Y = ground };
        }
        why = $"{built} places planned or built on, {rough} uneven, {slope} sloping, {unnatural} not bare ground, {water} wet, {unloaded} not loaded";
        return null;
    }
}
