using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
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

    /// <summary>What the set-down mould casts, from its block.</summary>
    public static string? MouldKind(IWorldAccessor world, TownData town) =>
        town.Mould is { } c && world.BlockAccessor.GetBlock(At(c)).Code?.Path is { } p ? KindOf(p) : null;

    /// <summary>What a mould block of this code casts; "toolmold-blue-fired-blade-falx" casts a "blade-falx".</summary>
    private static string? KindOf(string path) => path.StartsWith("ingotmold-") ? "ingot"
        : path.StartsWith("toolmold-") && path.IndexOf("-fired-", StringComparison.Ordinal) is var i and >= 0 ? path.Substring(i + 7) : null;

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

    private static Dictionary<string, int> Tallied(IWorldAccessor world, TownData town)
    {
        var have = new Dictionary<string, int>();
        foreach (var stack in All(world, town)) have[Path(stack)] = have.GetValueOrDefault(Path(stack)) + stack.StackSize;
        return have;
    }

    /// <summary>Nuggets a chunk of ore breaks into.</summary>
    private static int NuggetsIn(ItemStack chunk) => Math.Max(1, (chunk.ItemAttributes?["metalUnits"].AsInt(10) ?? 10) / 5);

    /// <summary>The nuggets of a metal the town has, counting what its ore would break into.</summary>
    public static int MetalHeld(IWorldAccessor world, TownData town, string metal) =>
        All(world, town).Sum(s => Smithing.IsNugget(Path(s), metal) ? s.StackSize : IsChunk(s, metal) ? s.StackSize * NuggetsIn(s) : 0);

    /// <summary>The metals the town's miners should be going after (decision 611); copper alone without a smith to use more.</summary>
    public static List<string> Sought(IWorldAccessor world, TownData town) =>
        !town.Npcs.Any(n => n.Job == Jobs.Smith) ? new List<string> { "copper" }
        : Metals.Sought(metal => town.Finds.Any(f => !f.Kind.EndsWith(Prospecting.Reading) && Metals.Of(f.Kind) == metal),
            metal => MetalHeld(world, town, metal));

    public static bool LanternWanted(IWorldAccessor world, TownData town, System.Func<string, int> count) =>
        Lanterns.Wanted(TorchWork.LanternSpots(world, town).Count, count);

    /// <summary>What the miners dig for: the metals sought, and clear quartz while a lantern wants its glass (decision 614).</summary>
    public static List<string> Digging(IWorldAccessor world, TownData town)
    {
        var sought = Sought(world, town);
        var held = Discards.Held(world, town);
        if (held.GetValueOrDefault("clearquartz") < Lanterns.Quartz && LanternWanted(world, town, path => held.GetValueOrDefault(path))) sought.Add(Metals.Quartz);
        return sought;
    }

    /// <summary>The metals the town is short of: those sought, less copper once there is plenty of it.</summary>
    public static List<string> Short(IWorldAccessor world, TownData town)
    {
        var sought = Sought(world, town);
        if (MetalHeld(world, town, "copper") >= Smithing.CopperPlenty) sought.Remove("copper");
        return sought;
    }

    /// <summary>What is worth picking up: what the town is short of, and copper for as long as there is room, to sell some day.</summary>
    public static List<string> Keeping(IWorldAccessor world, TownData town)
    {
        var wanted = Short(world, town);
        if (!wanted.Contains("copper") && Room(world, town)) wanted.Add("copper");
        return wanted;
    }

    // The same spare places that surplus is cleared to keep free
    private static bool Room(IWorldAccessor world, TownData town) => Discards.StorehouseRoom(world, town)
        || town.Storage.Sum(at => TownStorage.Inventory(world, at)?.Count(s => s.Empty) ?? 0) > Bootstrap.SlotsForFood + 2;

    private static bool Bows(Dictionary<string, int> have) => have.Keys.Any(k => k.StartsWith("bow-"));
    private static int Hunters(TownData town) => town.Npcs.Count(n => n.Job == Jobs.Hunter);

    /// <summary>How many people use a kind of tool (decision 637): those whose work takes it, or those holding one if more.</summary>
    public static int Users(IWorldAccessor world, TownData town, string kind)
    {
        var (tool, job) = kind switch
        {
            "pickaxe" => (EnumTool.Pickaxe, Jobs.Miner),
            "hammer" => (EnumTool.Hammer, Jobs.Smith),
            "axe" => (EnumTool.Axe, Jobs.Woodcutter),
            "shovel" => (EnumTool.Shovel, Jobs.Digger),
            "hoe" => (EnumTool.Hoe, Jobs.Farmer),
            "knife" => (EnumTool.Knife, Jobs.Gatherer),
            _ => (EnumTool.Shears, Jobs.Woodcutter),
        };
        int holding = ((IServerWorldAccessor)world).LoadedEntities.Values.OfType<EntityTownsperson>().Count(e => e.TownId == town.Id && e.Alive
            && (e.RightHandItemSlot?.Itemstack?.Collectible.Tool == tool || e.Carry?.Any(s => s.Itemstack?.Collectible.Tool == tool) == true));
        return Math.Max(1, Math.Max(holding, town.Npcs.Count(n => n.Job == job)));
    }

    public static Smithing.Cast? NextCast(IWorldAccessor world, TownData town)
    {
        var have = Tallied(world, town);
        // What is cooling in the mould counts as cast
        if (Mould(world, town) is { MetalContent: { } cooling } && MouldKind(world, town) is { } kind)
        {
            var product = Smithing.Product(kind, cooling.Collectible.Code.Path.Split('-')[^1]);
            have[product] = have.GetValueOrDefault(product) + 1;
        }
        // The anvil set down is still the town's anvil
        if (town.Anvil != null) have["anvil-copper"] = have.GetValueOrDefault("anvil-copper") + 1;
        return Smithing.NextCast(path => have.GetValueOrDefault(path), metal => MetalHeld(world, town, metal), Hunters(town), Bows(have), kind => Users(world, town, kind));
    }

    public static Smithing.Forged? NextWork(IWorldAccessor world, TownData town)
    {
        var have = Tallied(world, town);
        System.Func<string, int> count = path => have.GetValueOrDefault(path);
        // Bronze ingots are worked first, into whatever the town has no bronze one of
        foreach (var bronze in Metals.Bronzes)
            if (count("ingot-" + bronze) > 0 && Smithing.NextWork(count, Hunters(town), Bows(have), bronze, users: kind => Users(world, town, kind)) is { } better) return better;
        return Smithing.NextWork(count, Hunters(town), Bows(have), lantern: LanternWanted(world, town, count), users: kind => Users(world, town, kind));
    }

    public static bool IsTongs(ItemStack? s) => Path(s) is var p && (p == "tongs" || p.StartsWith("tongsmetal-"));

    public static bool IsAnvil(ItemStack? s) => Path(s) == "anvil-copper";

    /// <summary>Sets the anvil from the bag down by the town's chests.</summary>
    public static bool PlaceAnvil(IWorldAccessor world, TownData town, IInventory bag)
    {
        var slot = bag.FirstOrDefault(s => IsAnvil(s.Itemstack));
        if (slot?.Itemstack?.Block is not { } block || (YardWork.Spot(world, town, Core.Building.Design.Smithy) ?? ChestMaker.Spot(world, town)) is not { } spot) return false;
        world.BlockAccessor.SetBlock(block.BlockId, At(spot));
        if (world.BlockAccessor.GetBlockEntity(At(spot)) is not BlockEntityAnvil) { world.BlockAccessor.SetBlock(0, At(spot)); return false; }
        slot.TakeOut(1);
        slot.MarkDirty();
        town.Anvil = spot;
        return true;
    }

    /// <summary>
    /// Works metal at the anvil. The game's own smithing is voxel by voxel under a player's hammer, so the ingots and the
    /// charcoal that heats them are spent from the bag and the piece put in it.
    /// </summary>
    public static string WorkAnvil(IWorldAccessor world, TownData town, IInventory bag, Smithing.Forged work, Vec3d feet)
    {
        if (world.GetItem(new AssetLocation("game:" + work.Product)) is not { } product) return "could not tell what to work";
        string ingot = "ingot-" + work.Metal;
        if (bag.Where(s => Path(s.Itemstack) == ingot).Sum(s => s.StackSize) < work.Ingots || !bag.Any(s => Path(s.Itemstack) == "charcoal"))
            return "had no metal or charcoal for the anvil";
        TakeOne(bag, s => Path(s) == ingot, work.Ingots);
        TakeOne(bag, s => Path(s) == "charcoal", 1);
        Tally.Gained(world, "smith", bag, () => TownStorage.GiveOrDrop(world, bag, new ItemStack(product, work.Yield), feet));
        world.PlaySoundAt(new AssetLocation("game:sounds/effect/anvilhit1"), feet.X, feet.Y, feet.Z, null, true, 24, 1f);
        return $"worked {work.Yield} {work.Product} at the anvil";
    }

    /// <summary>What the smith is waiting on the potter for: a crucible, and the mould for the next tool.</summary>
    public static IEnumerable<string> PotterWants(IWorldAccessor world, TownData town)
    {
        if (!town.Npcs.Any(n => n.Job == Jobs.Smith)) yield break;
        var clays = new[] { "blue", "red", "fire" };
        if (!Has(world, town, p => p.StartsWith("crucible-"))) foreach (var c in clays) yield return "crucible-" + c;
        if (NextCast(world, town)?.Kind is { } kind && MouldKind(world, town) != kind
            && !Has(world, town, p => kind == "ingot" ? p.StartsWith("ingotmold-") : p.StartsWith("toolmold-") && p.EndsWith("-" + kind)))
            foreach (var c in clays) yield return kind == "ingot" ? "ingotmold-" + c : $"mould-{kind}-{c}";
    }

    /// <summary>Sets the forge's firepit down by the town's chests.</summary>
    public static bool PlaceForge(IWorldAccessor world, TownData town)
    {
        if (world.GetBlock(new AssetLocation("game:firepit-extinct")) is not { } block || (YardWork.Spot(world, town, Core.Building.Design.Smithy) ?? ChestMaker.Spot(world, town)) is not { } spot) return false;
        world.BlockAccessor.SetBlock(block.BlockId, At(spot));
        town.Forge = spot;
        return true;
    }

    /// <summary>Stands a fired mould from the bag by the forge.</summary>
    public static bool PlaceMould(IWorldAccessor world, TownData town, IInventory bag, string kind)
    {
        var slot = bag.FirstOrDefault(s => IsMould(s.Itemstack, kind));
        if (slot?.Itemstack?.Block is not { } block || (YardWork.Spot(world, town, Core.Building.Design.Smithy) ?? ChestMaker.Spot(world, town)) is not { } spot) return false;
        world.BlockAccessor.SetBlock(block.BlockId, At(spot));
        if (world.BlockAccessor.GetBlockEntity(At(spot)) is not (BlockEntityToolMold or BlockEntityIngotMold)) { world.BlockAccessor.SetBlock(0, At(spot)); return false; }
        slot.TakeOut(1);
        slot.MarkDirty();
        town.Mould = spot;
        return true;
    }

    public static bool IsMould(ItemStack? s, string kind) => Path(s) is var p && (kind == "ingot" ? p.StartsWith("ingotmold-") && p.EndsWith("-fired")
        : p.StartsWith("toolmold-") && p.Contains("-fired-") && p.EndsWith("-" + kind));
    public static bool IsCrucible(ItemStack? s) => Path(s) is var p && p.StartsWith("crucible-") && p.EndsWith("-fired");

    /// <summary>Takes an empty mould up into the bag, to set another down.</summary>
    public static void LiftMould(IWorldAccessor world, TownData town, IInventory bag, Vec3d feet)
    {
        if (town.Mould is not { } c) return;
        var block = world.BlockAccessor.GetBlock(At(c));
        if (block.Code?.Path is { } placed && KindOf(placed) != null)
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

    /// <summary>Puts a crucible of nuggets over charcoal and lights it: one metal, or a bronze's metals in proportion.</summary>
    public static bool LoadForge(IWorldAccessor world, TownData town, IInventory bag, List<(string metal, int nuggets)> parts)
    {
        if (Forge(world, town) is not { } fire || !fire.inputSlot.Empty || !fire.outputSlot.Empty) return false;
        if (parts.Any(p => bag.Where(s => Smithing.IsNugget(Path(s.Itemstack), p.metal)).Sum(s => s.StackSize) < p.nuggets)) return false;
        if (TakeOne(bag, IsCrucible, 1) is not { } crucible) return false;
        fire.inputSlot.Itemstack = crucible;
        fire.inputSlot.MarkDirty();
        var slots = new Queue<ItemSlot>(fire.otherCookingSlots.Where(s => s.Empty));
        foreach (var (metal, wanted) in parts)
            for (int left = wanted; left > 0 && slots.Count > 0;)
            {
                // A slot holds no more than a stack of one kind, and an anvil's metal is more than that
                if (TakeOne(bag, s => Smithing.IsNugget(Path(s), metal), Math.Min(left, 128)) is not { } nuggets) break;
                var slot = slots.Dequeue();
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
        var mould = Mould(world, town);
        bool ingots = MouldKind(world, town) == "ingot";
        if (Forge(world, town) is not { } fire || mould == null && !ingots) return "the forge or the mould was gone";
        var stack = fire.outputSlot.Itemstack;
        if (stack?.Block is not BlockSmeltedContainer crucible) return "there was nothing melted to pour";
        var (metal, units) = crucible.GetContents(world, stack);
        if (metal == null || mould != null && !mould.CanReceive(metal)) return "the mould would not take it";
        int left = units;
        if (mould != null)
        {
            mould.ReceiveLiquidMetal(metal, ref left, metal.Collectible.GetTemperature(world, metal));
            mould.MarkDirty(true);
        }
        else if (world.GetItem(new AssetLocation("game:ingot-" + metal.Collectible.Code.Path.Split('-')[^1])) is { } ingot && units >= 100)
        {
            // The ingot mould's own filling needs a player: the ingots are turned out into the bag
            Tally.Gained(world, "smith", bag, () => TownStorage.GiveOrDrop(world, bag, new ItemStack(ingot, units / 100), feet));
            left = units % 100;
        }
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

    /// <summary>
    /// Whether a charcoal pit can be dug here: the piles go below ground and the pit block level with it, so every side of them
    /// has to be solid ground that will not burn. The game converts the wood only when no face of it is open.
    /// </summary>
    public static bool FitsPit(IWorldAccessor world, BlockPos top)
    {
        var ba = world.BlockAccessor;
        bool Seals(BlockPos p, BlockFacing side) => ba.GetBlock(p) is var b && b.SideSolid[side.Opposite.Index]
            && b.CombustibleProps is not { BurnDuration: > 0 } && ba.GetBlock(p, BlockLayersAccess.Fluid).Id == 0;
        for (int down = 0; down <= Smithing.PitPiles; down++)
        {
            var cell = top.DownCopy(down);
            var here = ba.GetBlock(cell);
            // Soil over rock is the usual ground, so rock is dug too
            if (ba.GetBlock(cell, BlockLayersAccess.Fluid).Id != 0 || here is BlockFarmland || ba.GetBlockEntity(cell) != null
                || !(FieldPlanner.IsDiggable(here) || here.Code?.Path.StartsWith("rock-") == true)) return false;
            if (BlockFacing.HORIZONTALS.Any(f => !Seals(cell.AddCopy(f), f))) return false;
        }
        return Seals(top.DownCopy(Smithing.PitPiles + 1), BlockFacing.DOWN);
    }

    /// <summary>Ground for the pit: in the kiln yard if it will take one, else the nearest open ground that will, off the roads, square and lots.</summary>
    public static BlockCoord? PitSite(IWorldAccessor world, TownData town)
    {
        // The lumberyard's yard first (decision 615)
        if (YardWork.Of(town, Core.Building.Design.Lumberyard) is var (lumber, level))
            for (int z = lumber.Z + 2; z < lumber.Z + lumber.Depth - 2; z++)
                for (int x = lumber.X + 2; x < lumber.X + lumber.Width - 2; x++)
                {
                    var ground = new BlockPos(x, 0, z);
                    if (world.BlockAccessor.GetChunkAtBlockPos(ground) == null) continue;
                    ground.Y = world.BlockAccessor.GetRainMapHeightAt(x, z);
                    if (Math.Abs(ground.Y - level) <= 2 && FitsPit(world, ground)) return new BlockCoord(x, ground.Y, z);
                }
        if (KilnWork.Site(world, town, p => FitsPit(world, p)) is { } yard) return yard;
        if (town.Layout is not { Valid: true } data) return null;
        var layout = TownLayout.FromData(data);
        var keepOff = new List<Rect>(layout.RoadArms) { layout.Square };
        keepOff.AddRange(layout.Lots.Select(l => l.Area));
        keepOff.AddRange(Membership.Lots(town));
        foreach (var b in town.Built.Append(town.Site))
            if (b != null) keepOff.Add(new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth));
        var ba = world.BlockAccessor;
        var probe = new BlockPos(0, 0, 0);
        for (int r = 10; r <= 40; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    int x = town.Center.X + dx, z = town.Center.Z + dz;
                    if (ba.GetChunkAtBlockPos(probe.Set(x, 0, z)) == null || keepOff.Any(k => k.Contains(x, z))
                        || town.Kilns.Any(k => Math.Abs(k.X - x) <= 3 && Math.Abs(k.Z - z) <= 3)) continue;
                    var top = new BlockPos(x, ba.GetRainMapHeightAt(x, z), z);
                    if (Math.Abs(top.Y - town.Center.Y) <= 4 && FitsPit(world, top)) return new BlockCoord(x, top.Y, z);
                }
        return null;
    }

    /// <summary>
    /// Digs the pit, lays the firewood in it, builds the game's charcoal pit on top from the bag as a firepit is built (dry grass
    /// and four firewood), lights it and seals it with soil.
    /// </summary>
    public static bool LoadPit(IWorldAccessor world, TownData town, IInventory bag)
    {
        if (town.CharPit is not { } at) return false;
        var ba = world.BlockAccessor;
        var top = At(at);
        var pit = world.GetBlock(new AssetLocation("game:charcoalpit"));
        var cover = world.GetBlock(new AssetLocation("game:soil-low-none"));
        if (pit == null || cover == null) return false;
        if (bag.Where(s => Path(s.Itemstack) == "firewood").Sum(s => s.StackSize) < Smithing.PitFirewood
            || !bag.Any(s => Path(s.Itemstack) == "drygrass")) return false;

        for (int down = Smithing.PitPiles; down >= 0; down--) ba.SetBlock(0, top.DownCopy(down));
        ba.SetBlock(0, top.UpCopy());
        for (int down = Smithing.PitPiles; down >= 1; down--)
        {
            var wood = TakeOne(bag, s => Path(s) == "firewood", Smithing.PileFirewood)!;
            int put = GroundStacks.Add(world, top.DownCopy(down), wood, out var why);
            if (put >= wood.StackSize) continue;
            wood.StackSize -= put;
            TownStorage.GiveOrDrop(world, bag, wood, top.ToVec3d().Add(0.5, 1, 0.5));
            world.Logger.Notification("[VintageTowns] {0}: the firewood would not lie in the pit at {1}: {2}", town.Name, at, why);
            FillPit(world, at, bag);
            return false;
        }
        ba.SetBlock(pit.BlockId, top);
        if (ba.GetBlockEntity(top) is not BlockEntityCharcoalPit lit)
        {
            FillPit(world, at, bag);
            return false;
        }
        TakeOne(bag, s => Path(s) == "drygrass", 1);
        TakeOne(bag, s => Path(s) == "firewood", Smithing.PitTopFirewood);
        ba.SetBlock(cover.BlockId, top.UpCopy());
        lit.Init(null);
        lit.IgniteNow();
        town.CharLitDay = world.Calendar.TotalDays;
        world.Logger.Notification("[VintageTowns] {0}: lit a charcoal pit at {1}", town.Name, at);
        return true;
    }

    /// <summary>Takes up anything left in the pit and puts the ground back, so no hole is left to fall into.</summary>
    private static void FillPit(IWorldAccessor world, BlockCoord at, IInventory bag)
    {
        var ba = world.BlockAccessor;
        var top = At(at);
        var soil = world.GetBlock(new AssetLocation("game:soil-low-none"));
        for (int down = Smithing.PitPiles; down >= 0; down--)
        {
            var cell = top.DownCopy(down);
            if (GroundStacks.Slot(ba, cell) is { Empty: false } slot)
                TownStorage.GiveOrDrop(world, bag, slot.TakeOutWhole(), top.ToVec3d().Add(0.5, 1, 0.5));
            if (soil != null) ba.SetBlock(soil.BlockId, cell);
        }
        if (ba.GetBlock(top.UpCopy()).Code?.Path == "soil-low-none") ba.SetBlock(0, top.UpCopy());
    }

    public static bool PitLit(TownData town) => town.CharLitDay > 0;

    /// <summary>The game has turned the pit's wood to charcoal (its pit block is gone), or it has burned far too long.</summary>
    public static bool PitReady(IWorldAccessor world, TownData town) =>
        PitLit(town) && town.CharPit is { } at && world.BlockAccessor.GetChunkAtBlockPos(At(at)) != null
        && (world.BlockAccessor.GetBlockEntity(At(at)) is not BlockEntityCharcoalPit
            || world.Calendar.TotalDays - town.CharLitDay >= Smithing.PitGiveUpHours / (double)world.Calendar.HoursPerDay);

    /// <summary>Uncovers the pit, takes the charcoal the game made and fills the ground back in; the same spot serves next time.</summary>
    public static string OpenPit(IWorldAccessor world, TownData town, IInventory bag, Vec3d feet)
    {
        if (town.CharPit is not { } at) return "there was no pit";
        var ba = world.BlockAccessor;
        var top = At(at);
        int charcoal = 0;
        for (int down = Smithing.PitPiles; down >= -1; down--)
        {
            var cell = top.DownCopy(down);
            if (ba.GetBlock(cell).Code?.Path is { } path && path.StartsWith("charcoalpile-") && int.TryParse(path.Split('-')[1], out int layers))
            {
                charcoal += layers;
                ba.SetBlock(0, cell);
            }
        }
        FillPit(world, at, bag);
        town.CharLitDay = 0;
        if (charcoal == 0)
        {
            // Something was wrong with the ground here: try another spot next time
            town.CharPit = null;
            world.Logger.Notification("[VintageTowns] {0}: the charcoal pit at {1} made nothing", town.Name, at);
            return "could not get charcoal from the pit";
        }
        if (world.GetItem(new AssetLocation("game:charcoal")) is { } item)
            Tally.Gained(world, "smith", bag, () => TownStorage.GiveOrDrop(world, bag, new ItemStack(item, charcoal), feet));
        world.Logger.Notification("[VintageTowns] {0}: {1} charcoal from the pit", town.Name, charcoal);
        return $"took {charcoal} charcoal from the pit";
    }

    /// <summary>Breaks one ore chunk of a metal in the bag into nuggets with a hammer, as many as its metal makes.</summary>
    public static string Crush(IWorldAccessor world, IInventory bag, Vec3d feet, string metal)
    {
        var slot = bag.FirstOrDefault(s => IsChunk(s.Itemstack, metal));
        if (slot == null) return "had no ore to crush";
        string mineral = Metals.Mineral(Path(slot.Itemstack));
        if (world.GetItem(new AssetLocation("game:nugget-" + Metals.NuggetOf(mineral))) is not { } nugget) return "could not crush this ore: it makes no nuggets";
        int count = NuggetsIn(slot.Itemstack!);
        slot.TakeOut(1);
        slot.MarkDirty();
        Tally.Gained(world, "smith", bag, () => TownStorage.GiveOrDrop(world, bag, new ItemStack(nugget, count), feet));
        return $"crushed ore into {count} {metal} nuggets";
    }

    /// <summary>A chunk of ore of a metal the town works, or of the one asked for.</summary>
    public static bool IsChunk(ItemStack? s, string? metal = null) =>
        Path(s) is var p && p.StartsWith("ore-") && Metals.Of(p) is { } of && (metal == null || of == metal);
}
