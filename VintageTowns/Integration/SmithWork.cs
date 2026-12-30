using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// The game's own copper work driven by hand (decision 578): a crucible of nuggets over charcoal in a firepit, poured into a fired
/// tool mould, and firewood burned to charcoal in a covered pit.
/// </summary>
public static class SmithWork
{
    private static BlockPos At(BlockCoord c) => new(c.X, c.Y, c.Z);
    public static string Path(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c ? c.Path : "";

    public static BlockEntityFirepit? Forge(IWorldAccessor world, TownData town) =>
        town.Forge is { } c ? world.BlockAccessor.GetBlockEntity(At(c)) as BlockEntityFirepit : null;

    public static BlockEntityToolMold? Mould(IWorldAccessor world, TownData town) =>
        town.Mould is { } c ? world.BlockAccessor.GetBlockEntity(At(c)) as BlockEntityToolMold : null;

    /// <summary>The kind of tool the set-down mould casts, from its block.</summary>
    public static string? MouldKind(IWorldAccessor world, TownData town) =>
        town.Mould is { } c && world.BlockAccessor.GetBlock(At(c)).Code?.Path is { } p && p.StartsWith("toolmold-") ? p.Split('-')[^1] : null;

    /// <summary>Everything the town has: stored, in hands and bags, over the forge and in the kilns.</summary>
    private static IEnumerable<ItemStack> All(IWorldAccessor world, TownData town)
    {
        foreach (var at in town.Holdings)
            if (TownStorage.Inventory(world, at) is { } inv)
                foreach (var s in inv) if (s.Itemstack != null) yield return s.Itemstack;
        foreach (var who in ((IServerWorldAccessor)world).LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id && e.Alive))
        {
            if (who.RightHandItemSlot?.Itemstack is { } held) yield return held;
            if (who.Carry != null) foreach (var s in who.Carry) if (s.Itemstack != null) yield return s.Itemstack;
        }
        foreach (var kiln in town.Kilns)
            if (world.BlockAccessor.GetBlockEntity(At(kiln)) is BlockEntityContainer box)
                foreach (var s in box.Inventory) if (s.Itemstack != null) yield return s.Itemstack;
        if (Forge(world, town) is { } fire)
            foreach (var s in new[] { fire.inputSlot, fire.outputSlot }) if (s.Itemstack != null) yield return s.Itemstack;
    }

    public static bool Has(IWorldAccessor world, TownData town, System.Func<string, bool> path) => All(world, town).Any(s => path(Path(s)));

    public static int Count(IWorldAccessor world, TownData town, System.Func<string, bool> path) => All(world, town).Where(s => path(Path(s))).Sum(s => s.StackSize);

    public static string? NextTool(IWorldAccessor world, TownData town)
    {
        var have = All(world, town).Select(Path).ToHashSet();
        // A head cooling in the mould counts as cast
        if (Mould(world, town) is { MetalContent: not null } && MouldKind(world, town) is { } cooling) have.Add(cooling + "head-copper");
        return Smithing.NextTool(kind => have.Any(p => p == kind || p == "axe-felling-copper" && kind == "axe-copper"));
    }

    /// <summary>What the smith is waiting on the potter for: a crucible, and the mould for the next tool.</summary>
    public static IEnumerable<string> PotterWants(IWorldAccessor world, TownData town)
    {
        if (!town.Npcs.Any(n => n.Job == Jobs.Smith)) yield break;
        var clays = new[] { "blue", "red", "fire" };
        if (!Has(world, town, p => p.StartsWith("crucible-"))) foreach (var c in clays) yield return "crucible-" + c;
        if (NextTool(world, town) is { } kind && MouldKind(world, town) != kind && !Has(world, town, p => p.StartsWith("toolmold-") && p.EndsWith("-" + kind)))
            foreach (var c in clays) yield return $"mould-{kind}-{c}";
    }

    /// <summary>Sets the forge's firepit down by the town's chests.</summary>
    public static bool PlaceForge(IWorldAccessor world, TownData town)
    {
        if (world.GetBlock(new AssetLocation("game:firepit-extinct")) is not { } block || ChestMaker.Spot(world, town) is not { } spot) return false;
        world.BlockAccessor.SetBlock(block.BlockId, At(spot));
        town.Forge = spot;
        return true;
    }

    /// <summary>Stands a fired mould from the bag by the forge.</summary>
    public static bool PlaceMould(IWorldAccessor world, TownData town, IInventory bag, string kind)
    {
        var slot = bag.FirstOrDefault(s => IsMould(s.Itemstack, kind));
        if (slot?.Itemstack?.Block is not { } block || ChestMaker.Spot(world, town) is not { } spot) return false;
        world.BlockAccessor.SetBlock(block.BlockId, At(spot));
        if (world.BlockAccessor.GetBlockEntity(At(spot)) is not BlockEntityToolMold) { world.BlockAccessor.SetBlock(0, At(spot)); return false; }
        slot.TakeOut(1);
        slot.MarkDirty();
        town.Mould = spot;
        return true;
    }

    public static bool IsMould(ItemStack? s, string kind) => Path(s) is var p && p.StartsWith("toolmold-") && p.Contains("-fired-") && p.EndsWith("-" + kind);
    public static bool IsCrucible(ItemStack? s) => Path(s) is var p && p.StartsWith("crucible-") && p.EndsWith("-fired");

    /// <summary>Takes an empty mould up into the bag, to set another down.</summary>
    public static void LiftMould(IWorldAccessor world, TownData town, IInventory bag, Vec3d feet)
    {
        if (town.Mould is not { } c) return;
        var block = world.BlockAccessor.GetBlock(At(c));
        if (block.Code?.Path.StartsWith("toolmold-") == true)
        {
            world.BlockAccessor.SetBlock(0, At(c));
            TownStorage.GiveOrDrop(world, bag, new ItemStack(block), feet);
        }
        town.Mould = null;
    }

    private static ItemStack? TakeOne(IInventory bag, System.Func<ItemStack, bool> match, int count)
    {
        ItemStack? got = null;
        foreach (var slot in bag)
        {
            if (slot.Empty || !match(slot.Itemstack!) || got != null && !got.Collectible.Code.Equals(slot.Itemstack.Collectible.Code)) continue;
            var part = slot.TakeOut(Math.Min(count - (got?.StackSize ?? 0), slot.StackSize));
            slot.MarkDirty();
            if (got == null) got = part; else got.StackSize += part.StackSize;
            if (got.StackSize >= count) break;
        }
        return got;
    }

    /// <summary>What the forge holds and how hot it is, for the log.</summary>
    public static string Describe(BlockEntityFirepit fire)
    {
        static string Of(ItemSlot s) => s.Empty ? "empty" : $"{s.StackSize} {s.Itemstack!.Collectible.Code.Path}";
        return $"burning={fire.IsBurning} heat={fire.furnaceTemperature:0} fuel={Of(fire.fuelSlot)} in={Of(fire.inputSlot)} out={Of(fire.outputSlot)} " +
            $"slots=[{string.Join(", ", fire.otherCookingSlots.Select(Of))}]";
    }

    /// <summary>Puts a crucible of nuggets over charcoal and lights it.</summary>
    public static bool LoadForge(IWorldAccessor world, TownData town, IInventory bag)
    {
        if (Forge(world, town) is not { } fire || !fire.inputSlot.Empty || !fire.outputSlot.Empty) return false;
        if (bag.Where(s => Smithing.IsNugget(Path(s.Itemstack))).Sum(s => s.StackSize) < Smithing.Nuggets) return false;
        if (TakeOne(bag, IsCrucible, 1) is not { } crucible) return false;
        fire.inputSlot.Itemstack = crucible;
        fire.inputSlot.MarkDirty();
        int left = Smithing.Nuggets;
        foreach (var slot in fire.otherCookingSlots)
        {
            if (left <= 0) break;
            if (!slot.Empty) continue;
            if (TakeOne(bag, s => Smithing.IsNugget(Path(s)), left) is not { } nuggets) break;
            slot.Itemstack = nuggets;
            slot.MarkDirty();
            left -= nuggets.StackSize;
        }
        Stoke(world, town, bag);
        return true;
    }

    /// <summary>Puts charcoal on and lights the forge.</summary>
    public static bool Stoke(IWorldAccessor world, TownData town, IInventory bag)
    {
        if (Forge(world, town) is not { } fire) return false;
        if (fire.fuelSlot.Empty)
        {
            if (TakeOne(bag, s => Path(s) == "charcoal", Smithing.FuelPerMelt) is not { } fuel) return false;
            fire.fuelSlot.Itemstack = fuel;
            fire.fuelSlot.MarkDirty();
        }
        fire.igniteFuel();
        fire.canIgniteFuel = true;
        fire.MarkDirty(true);
        return true;
    }

    /// <summary>Pours the melted crucible off the forge into the mould; the emptied crucible goes in the bag.</summary>
    public static string Pour(IWorldAccessor world, TownData town, IInventory bag, Vec3d feet)
    {
        if (Forge(world, town) is not { } fire || Mould(world, town) is not { } mould) return "the forge or the mould was gone";
        var stack = fire.outputSlot.Itemstack;
        if (stack?.Block is not BlockSmeltedContainer crucible) return "there was nothing melted to pour";
        var (metal, units) = crucible.GetContents(world, stack);
        if (metal == null || !mould.CanReceive(metal)) return "the mould would not take it";
        int left = units;
        mould.ReceiveLiquidMetal(metal, ref left, metal.Collectible.GetTemperature(world, metal));
        mould.MarkDirty(true);
        if (world.GetBlock(crucible.CodeWithVariant("type", "fired")) is { } empty)
        {
            fire.outputSlot.Itemstack = null;
            fire.outputSlot.MarkDirty();
            TownStorage.GiveOrDrop(world, bag, new ItemStack(empty), feet);
        }
        fire.canIgniteFuel = false;
        fire.MarkDirty(true);
        return $"poured {units - left} units of {metal.Collectible.Code.Path} into the mould";
    }

    /// <summary>Knocks the cooled head out of the mould and takes the mould up.</summary>
    public static string TakeHead(IWorldAccessor world, TownData town, IInventory bag, Vec3d feet)
    {
        if (Mould(world, town) is not { } mould) { town.Mould = null; return "the mould was gone"; }
        var cast = mould.GetStateAwareMoldedStacks();
        if (cast == null || cast.Length == 0) return "it was not cool enough yet";
        foreach (var head in cast) Tally.Gained(world, "smith", bag, () => TownStorage.GiveOrDrop(world, bag, head, feet));
        var names = string.Join(", ", cast.Select(h => h.Collectible.Code.Path));
        mould.MetalContent = null;
        mould.FillLevel = 0;
        mould.MarkDirty(true);
        LiftMould(world, town, bag, feet);
        world.Logger.Notification("[VintageTowns] {0}: cast {1}", town.Name, names);
        return "cast " + names;
    }

    /// <summary>Fills a charcoal pit with firewood from the bag, lights it and covers it over.</summary>
    public static bool LoadPit(IWorldAccessor world, TownData town, IInventory bag)
    {
        if (town.CharPit is not { } at || world.GetItem(new AssetLocation("game:firewood")) == null) return false;
        var ba = world.BlockAccessor;
        var p = At(at);
        if (bag.Where(s => Path(s.Itemstack) == "firewood").Sum(s => s.StackSize) < Smithing.PitFirewood) return false;
        if (ba.GetBlock(p).Id != 0) ba.SetBlock(0, p);
        if (ba.GetBlock(p.UpCopy()).Id != 0) ba.SetBlock(0, p.UpCopy());
        if (TakeOne(bag, s => Path(s) == "firewood", Smithing.PitFirewood) is not { } wood) return false;
        if (GroundStacks.Add(world, p, wood, out var why) is var put && put < wood.StackSize)
        {
            wood.StackSize -= put;
            TownStorage.GiveOrDrop(world, bag, wood, p.ToVec3d().Add(0.5, 1, 0.5));
            if (put == 0) { world.Logger.Notification("[VintageTowns] {0}: the firewood would not lie in the pit at {1}: {2}", town.Name, at, why); return false; }
        }
        (ba.GetBlockEntity(p) as BlockEntityGroundStorage)?.TryIgnite();
        if (world.GetBlock(new AssetLocation("game:soil-low-none")) is { } cover) ba.SetBlock(cover.BlockId, p.UpCopy());
        town.CharLitDay = world.Calendar.TotalDays;
        return true;
    }

    public static bool PitLit(TownData town) => town.CharLitDay > 0;

    public static bool PitReady(IWorldAccessor world, TownData town) =>
        PitLit(town) && world.Calendar.TotalDays - town.CharLitDay >= Smithing.PitHours / (double)world.Calendar.HoursPerDay;

    /// <summary>Uncovers the pit and takes the charcoal. Where the game's pit did not turn the wood, it is taken as burned at a quarter.</summary>
    public static string OpenPit(IWorldAccessor world, TownData town, IInventory bag, Vec3d feet)
    {
        if (town.CharPit is not { } at) return "there was no pit";
        var ba = world.BlockAccessor;
        var p = At(at);
        int charcoal = 0;
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var near = p.AddCopy(dx, dy, dz);
                    if (ba.GetBlock(near).Code?.Path is { } path && path.StartsWith("charcoalpile-") && int.TryParse(path.Split('-')[1], out int layers))
                    {
                        charcoal += layers;
                        ba.SetBlock(0, near);
                    }
                }
        if (charcoal == 0)
        {
            var left = GroundStacks.Slot(ba, p)?.StackSize ?? Smithing.PitFirewood;
            charcoal = Math.Max(1, left / 4);
            world.Logger.Notification("[VintageTowns] {0}: the pit at {1} made no charcoal of the game's own ({2}); taken as burned", town.Name, at, ba.GetBlock(p).Code?.Path);
        }
        ba.SetBlock(0, p);
        if (ba.GetBlock(p.UpCopy()).Code?.Path.StartsWith("soil-") == true) ba.SetBlock(0, p.UpCopy());
        if (world.GetItem(new AssetLocation("game:charcoal")) is { } item)
            Tally.Gained(world, "smith", bag, () => TownStorage.GiveOrDrop(world, bag, new ItemStack(item, charcoal), feet));
        town.CharLitDay = 0;
        town.CharPit = null;
        world.Logger.Notification("[VintageTowns] {0}: {1} charcoal from the pit", town.Name, charcoal);
        return $"took {charcoal} charcoal from the pit";
    }

    /// <summary>Breaks one ore chunk in the bag into nuggets with a hammer, as many as its metal makes.</summary>
    public static string Crush(IWorldAccessor world, IInventory bag, Vec3d feet)
    {
        var slot = bag.FirstOrDefault(s => IsChunk(s.Itemstack));
        if (slot == null) return "had no ore to crush";
        var parts = Path(slot.Itemstack).Split('-');   // ore-{grade}-{metal}-{rock}
        int units = slot.Itemstack!.ItemAttributes?["metalUnits"].AsInt(10) ?? 10;
        if (world.GetItem(new AssetLocation("game:nugget-" + parts[2])) is not { } nugget) return "this ore makes no nuggets";
        slot.TakeOut(1);
        slot.MarkDirty();
        int count = Math.Max(1, units / 5);
        Tally.Gained(world, "smith", bag, () => TownStorage.GiveOrDrop(world, bag, new ItemStack(nugget, count), feet));
        return $"crushed ore into {count} nuggets";
    }

    public static bool IsChunk(ItemStack? s) => Path(s) is var p && p.StartsWith("ore-") && Mining.IsCopper(p);
}
