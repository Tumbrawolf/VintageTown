using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// The town making its own reed chests (decision 432): when storage is nearly full, or the cellar's are full,
/// it orders one, gathers the reeds, weaves it and sets it down: in the storage shed, or until there is one, in the town square,
/// from where it is carried in once the shed is up (decision 484).
/// </summary>
public static class ChestMaker
{
    private const int FreeWanted = 6, MostChests = 16;

    public static bool IsBasket(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("stationarybasket-");

    /// <summary>Whether the cellar has room for another chest and hardly any free slot in the ones it has (decision 467).</summary>
    private static bool CellarShort(IWorldAccessor world, TownData town)
    {
        if (town.Cellar == null) return false;
        var down = CellarWork.Containers(world.BlockAccessor, town).ToList();
        return down.Count < Core.Building.Cellar.Containers
            && down.Sum(c => TownStorage.Inventory(world, c)?.Count(s => s.Empty) ?? 0) < FreeWanted;
    }

    /// <summary>Whether a chest should be set down among the others (the cellar fills itself from storage).</summary>
    public static bool StoreShort(IWorldAccessor world, TownData town)
    {
        var above = town.Storage.Where(c => !CellarWork.Inside(town, c) && HouseStores.HouseOf(town, c) == "").ToList();
        if (above.Count >= MostChests) return false;
        int free = 0;
        foreach (var c in above)
            if (TownStorage.Inventory(world, c) is { } inv) free += inv.Count(s => s.Empty);
            else return false;   // not loaded: don't judge
        return free < FreeWanted;
    }

    /// <summary>Whether not one slot is free above ground.</summary>
    public static bool NoRoom(IWorldAccessor world, TownData town) =>
        town.Storage.Where(c => !CellarWork.Inside(town, c) && HouseStores.HouseOf(town, c) == "").All(c => TownStorage.Inventory(world, c) is { } inv && inv.All(s => !s.Empty));

    /// <summary>A place for a chest in the storage shed that has none yet.</summary>
    public static BlockCoord? ShedSpot(IWorldAccessor world, TownData town)
    {
        if (world.Api is not ICoreServerAPI api) return null;
        foreach (var c in ShedWork.ChestSpots(api, town))
        {
            var p = new BlockPos(c.X, c.Y, c.Z);
            if (world.BlockAccessor.GetChunkAtBlockPos(p) == null) continue;
            var here = world.BlockAccessor.GetBlock(p);
            if (here.Id == 0 || here.Replaceable >= 6000) return c;
        }
        return null;
    }

    /// <summary>A shed just put up gets a couple of chests of its own; after that they come as they are needed.</summary>
    private const int ShedStarts = 2;

    public static bool ShedWantsChest(IWorldAccessor world, TownData town)
    {
        if (world.Api is not ICoreServerAPI api || ShedSpot(world, town) == null) return false;
        return ShedWork.ChestSpots(api, town).Count(c => town.Storage.Contains(c)) < ShedStarts;
    }

    /// <summary>Where a container stands on the ladder; 0 for a trunk, which takes two blocks, or anything else.</summary>
    public static int TierOf(Block? b) => b?.Code is { Domain: "game" } c ? StorageTiers.Of(c.Path) : 0;

    public static int TierOf(ItemStack? s) => s?.Block == null ? 0 : TierOf(s.Block);

    private static bool IsChest(Block b) => TierOf(b) > 0;

    /// <summary>The worst container the town has standing that is below this tier.</summary>
    public static BlockCoord? UpgradeDue(IWorldAccessor world, TownData town, int tier)
    {
        BlockCoord? worst = null;
        int low = tier;
        foreach (var c in town.Storage)
        {
            var p = new BlockPos(c.X, c.Y, c.Z);
            if (world.BlockAccessor.GetChunkAtBlockPos(p) == null) continue;
            int has = TierOf(world.BlockAccessor.GetBlock(p));
            if (has > 0 && has < low) { low = has; worst = c; }
        }
        return worst;
    }

    /// <summary>
    /// Stands a better container where a worse one is, with the same goods in it. Returns the old one, empty, or null when
    /// nothing was changed.
    /// </summary>
    public static ItemStack? Upgrade(ICoreServerAPI api, ItemSlot better, BlockCoord at)
    {
        var ba = api.World.BlockAccessor;
        var pos = new BlockPos(at.X, at.Y, at.Z);
        var was = ba.GetBlock(pos);
        if (TierOf(was) == 0 || TierOf(better.Itemstack) <= TierOf(was)) return null;
        if (ba.GetBlockEntity(pos) is not { } old || old is not IBlockEntityContainer held) return null;
        var tree = new TreeAttribute();
        old.ToTreeAttributes(tree);
        var empty = was.OnPickBlock(api.World, pos);
        var goods = held.Inventory!.Where(s => !s.Empty).Select(s => s.Itemstack!.Clone()).ToList();

        ba.SetBlock(0, pos);
        ba.SetBlock(better.Itemstack!.Block.BlockId, pos, better.Itemstack);
        var fresh = ba.GetBlockEntity(pos) as IBlockEntityContainer;
        bool all = fresh != null;
        foreach (var stack in goods)
        {
            if (!all) break;
            var from = new DummySlot(stack.Clone());
            foreach (var into in fresh!.Inventory!)
                if (!from.Empty && from.TryPutInto(api.World, into, from.StackSize) > 0) into.MarkDirty();
            all = from.Empty;
        }
        if (!all)
        {
            // It does not all fit: the old one goes back as it was
            ba.SetBlock(0, pos);
            ba.SetBlock(was.BlockId, pos, empty);
            if (ba.GetBlockEntity(pos) is { } back) { back.FromTreeAttributes(tree, api.World); back.MarkDirty(true); }
            return null;
        }
        ba.GetBlockEntity(pos)!.MarkDirty(true);
        ba.TriggerNeighbourBlockUpdate(pos);
        better.TakeOut(1);
        better.MarkDirty();
        return empty;
    }

    /// <summary>A chest standing outdoors and the place in the shed it should go to; null when there is nothing to move.</summary>
    public static (BlockCoord from, BlockCoord to)? MoveDue(IWorldAccessor world, TownData town)
    {
        if (ShedSpot(world, town) is not { } to) return null;
        if (world.Api.ModLoader.GetModSystem<VintageTownsModSystem>().Scanner is not { } scanner) return null;
        // A chest in a house or any other building belongs there: only loose ones are carried off (user choice)
        bool Loose(BlockCoord c) => !CellarWork.Inside(town, c)
            && !town.Built.Append(town.Site).Any(b => b != null && new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth).Contains(c.X, c.Z));
        foreach (var c in town.Storage)
            if (Loose(c) && IsChest(world.BlockAccessor.GetBlock(new BlockPos(c.X, c.Y, c.Z))) && scanner.Indoors(c) == false)
                return (c, to);
        return null;
    }

    /// <summary>Carries a chest, goods and all, to its new place. Nothing moves unless everything can.</summary>
    public static bool Move(ICoreServerAPI api, TownData town, BlockCoord from, BlockCoord to)
    {
        var ba = api.World.BlockAccessor;
        BlockPos a = new(from.X, from.Y, from.Z), b = new(to.X, to.Y, to.Z);
        var chest = ba.GetBlock(a);
        var there = ba.GetBlock(b);
        if (ba.GetBlockEntity(a) is not { } old || old is not IBlockEntityContainer held || there.Id != 0 && there.Replaceable < 6000) return false;
        // Everything the chest knows goes with it: goods, type, the way it faces and any label
        var tree = new TreeAttribute();
        old.ToTreeAttributes(tree);
        tree.SetInt("posx", b.X);
        tree.SetInt("posy", b.Y);
        tree.SetInt("posz", b.Z);
        ba.SetBlock(chest.BlockId, b, chest.OnPickBlock(api.World, a));
        if (ba.GetBlockEntity(b) is not { } put || put is not IBlockEntityContainer fresh) { ba.SetBlock(0, b); return false; }
        put.FromTreeAttributes(tree, api.World);
        put.MarkDirty(true);
        int Goods(IBlockEntityContainer c) => c.Inventory!.Sum(slot => slot.StackSize);
        if (Goods(fresh) != Goods(held)) { ba.SetBlock(0, b); return false; }   // the old one keeps them
        foreach (var slot in held.Inventory!) slot.Itemstack = null;
        ba.SetBlock(0, a);
        ba.TriggerNeighbourBlockUpdate(a);
        ba.TriggerNeighbourBlockUpdate(b);
        town.Owned.Remove(from);
        town.Storage.Remove(from);
        if (!town.Owned.Contains(to)) town.Owned.Add(to);
        if (!town.Storage.Contains(to)) town.Storage.Add(to);
        return true;
    }

    /// <summary>A chest already on its way to where it goes: another is not made until it is down.</summary>
    private static bool InSomebodysBag(IWorldAccessor world, TownData town) =>
        town.Npcs.Select(n => (((IServerWorldAccessor)world).LoadedEntities.GetValueOrDefault(n.EntityId) as Entities.EntityTownsperson)?.Carry)
            .Where(bag => bag != null).SelectMany(bag => bag!).Any(s => TierOf(s.Itemstack) > 0);

    /// <summary>Whether one more reed chest is wanted and none is already made and waiting.</summary>
    public static bool Wanted(IWorldAccessor world, TownData town) =>
        (StoreShort(world, town) || BedChests.Wanted(world, town) || CellarShort(world, town) || ShedWantsChest(world, town) && MoveDue(world, town) == null
            || HouseStores.Spot(world, town) != null)
        && !InSomebodysBag(world, town)
        && TownStorage.FindNearest(world, town, new Vec3d(town.Center.X, town.Center.Y, town.Center.Z), s => TierOf(s) > 0) == null;

    public static void EnsureOrder(IWorldAccessor world, TownData town, EntityTownsperson tp, CraftOrders orders, bool noReeds = false)
    {
        bool wanted = Wanted(world, town) && !tp.Carry!.Any(s => IsBasket(s.Itemstack));
        var held = TownCrafting.Held(world, town, tp);
        // A wooden chest to replace a worse one, once there are nails for it (decision 485)
        bool wood = UpgradeDue(world, town, StorageTiers.Wood) != null && !held.Keys.Any(k => StorageTiers.Of(k.Replace("game:", "")) == StorageTiers.Wood)
            && held.Keys.Any(k => k.StartsWith("game:metalnailsandstrips-"));
        if (!wood) orders.Remove(town, "chest");
        else if (orders.For(town).All(o => o.RecipeId != "chest")) orders.Add(town, "chest", 1);
        string id = held.GetValueOrDefault("game:papyrustops") > held.GetValueOrDefault("game:cattailtops") ? "basket-papyrus" : "basket";
        // With none to be had near and none in hand, sticks and grass do (decision 528)
        if (noReeds && held.GetValueOrDefault("game:cattailtops") < 24 && held.GetValueOrDefault("game:papyrustops") < 24) id = "basket-sticks";
        foreach (var other in new[] { "basket", "basket-papyrus", "basket-sticks" })
            if (other != id) orders.Remove(town, other);
        if (!wanted) orders.Remove(town, id);
        else if (orders.For(town).All(o => o.RecipeId != id)) orders.Add(town, id, 1);
    }

    /// <summary>Whether reeds should be cut for a chest the town wants.</summary>
    public static bool NeedsReeds(IWorldAccessor world, TownData town, EntityTownsperson tp)
    {
        if (!Wanted(world, town) || tp.Carry!.Any(s => IsBasket(s.Itemstack))) return false;
        var held = TownCrafting.Held(world, town, tp);
        int need = Recipes.Find("basket")!.Inputs[0].Quantity;
        // What others have cut and not yet brought in counts too, or everyone goes cutting
        int Carried(string code) => (world as IServerWorldAccessor)?.LoadedEntities.Values.OfType<EntityTownsperson>()
            .Where(e => e != tp && e.TownId == town.Id && e.Alive && e.Carry != null)
            .Sum(e => e.Carry!.Where(s => s.Itemstack?.Collectible.Code.ToString() == code).Sum(s => s.StackSize)) ?? 0;
        return held.GetValueOrDefault("game:cattailtops") + Carried("game:cattailtops") < need
            && held.GetValueOrDefault("game:papyrustops") + Carried("game:papyrustops") < need;
    }

    /// <summary>
    /// What a town with nothing gets: a patch of the square to heap what stacks until the shed stores it (decision 529), and at its
    /// founding its storage vessels, the first with its seeds, tools and food in it (decisions 526, 529 and 606).
    /// </summary>
    public static void Founding(ICoreServerAPI api, TownData town)
    {
        var world = api.World;
        StorageStacks.Retire(world, town);
        if (!town.SquareLevelled) town.SquareLevelled = LevelSquare(world, town);
        if (town.Layout is { Valid: true } data && !StorageStacks.ShedStores(world, town) && !town.Markers.Any(m => m.Job == WorkAreas.Storage && m.Goods == StorageAreas.Laid))
        {
            var square = TownLayout.FromData(data).Square;
            var at = new BlockPos(square.X + 2, 0, square.Z + 2);
            if (world.BlockAccessor.GetChunkAtBlockPos(at) == null) return;
            at.Y = world.BlockAccessor.GetTerrainMapheightAt(at) + 1;
            ShedWork.MarkStore(town, new BlockCoord(at.X, at.Y, at.Z), new BlockCoord(at.X + 8, at.Y, at.Z + 8), StorageAreas.Laid);
        }
        if (!town.FoundingOwed) { SetQuern(api, town); return; }
        if (Spot(world, town) is not { } spot) return;
        if (world.GetBlock(new AssetLocation("game", Bootstrap.FoundingContainer)) is not { } vessel) return;
        var chest = new DummySlot(new ItemStack(vessel));
        if (!Place(api, town, chest, spot)) return;
        town.FoundingOwed = false;   // given once; the seeds go in the first as it is set down
        int vessels = 1;
        while (vessels < Bootstrap.FoundingVessels && Spot(world, town) is { } more && Place(api, town, new DummySlot(new ItemStack(vessel)), more)) vessels++;
        api.Logger.Notification("[VintageTowns] The town starts with {0} of {1} storage vessels", vessels, Bootstrap.FoundingVessels);
        if (TownStorage.Inventory(world, spot) is not { } inv) return;
        // And pots to cook in, until a potter can make more (decision 556)
        for (int i = 0; i < Core.Cooking.StarterPots; i++)
            if (world.GetBlock(new AssetLocation("game:claypot-blue-fired")) is { } pot && inv.FirstOrDefault(s => s.Empty) is { } shelf)
            {
                shelf.Itemstack = new ItemStack(pot);
                shelf.MarkDirty();
            }
        // A tool for each kind of work, so none of it waits on finding flint (decision 562)
        foreach (var code in Bootstrap.StarterTools)
            if (world.GetItem(new AssetLocation("game", code)) is { } tool && inv.FirstOrDefault(s => s.Empty) is { } rack)
            {
                rack.Itemstack = new ItemStack(tool);
                rack.MarkDirty();
            }
        foreach (var crop in Bootstrap.StarterCrops)
        {
            if (world.GetItem(new AssetLocation("game", "seeds-" + crop)) is not { } seed) continue;
            if (inv.FirstOrDefault(s => s.Empty) is not { } slot)
            {
                api.Logger.Warning("[VintageTowns] No room in the founding chest for the town's {0} seed ({1} slots)", crop, inv.Count);
                continue;
            }
            slot.Itemstack = new ItemStack(seed, seed.Code.Path.EndsWith("-turnip") ? Bootstrap.StarterTurnipSeeds : Bootstrap.StarterSeeds);
            slot.MarkDirty();
        }
        // Food last: seed is what the town cannot find again if it has no room
        foreach (var (code, count) in Bootstrap.StarterFood)
        {
            if (world.GetItem(new AssetLocation("game", code)) is not { } food) continue;
            if (inv.FirstOrDefault(s => s.Empty) is not { } slot)
            {
                api.Logger.Warning("[VintageTowns] No room in the founding chest for the town's {0} ({1} slots)", code, inv.Count);
                continue;
            }
            slot.Itemstack = new ItemStack(food, Math.Min(count, food.MaxStackSize));
            slot.MarkDirty();
        }
    }

    /// <summary>A new town is given a quern, set down by its first chest: a chisel to make one needs metal (decision 555).</summary>
    private static void SetQuern(ICoreServerAPI api, TownData town)
    {
        var world = api.World;
        if (!town.QuernOwed || world.GetBlock(new AssetLocation("game:quern-granite")) is not { } quern || Spot(world, town) is not { } spot) return;
        world.BlockAccessor.SetBlock(quern.BlockId, new BlockPos(spot.X, spot.Y, spot.Z));
        town.Quern = spot;
        town.QuernOwed = false;   // one quern, once
        api.Logger.Notification("[VintageTowns] The town's quern is set down at {0}", spot);
    }

    /// <summary>A free place for a new chest: beside one the town has, else near the centre.</summary>
    public static BlockCoord? Spot(IWorldAccessor world, TownData town, bool indoors = true)
    {
        if (indoors && ShedSpot(world, town) is { } inShed) return inShed;   // chests go indoors first
        var ba = world.BlockAccessor;
        var keepOff = new List<Rect>();
        foreach (var b in town.Built.Append(town.Site))
            if (b != null) keepOff.Add(new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth));
        if (town.Pen is { } pen) keepOff.Add(new Rect(pen.MinX - 1, pen.MinZ - 1, pen.MaxX - pen.MinX + 3, pen.MaxZ - pen.MinZ + 3));
        if (town.Cellar is { } k) keepOff.Add(new Rect(k.X - 1, k.Z - 1, Core.Building.Cellar.Outline, Core.Building.Cellar.Outline));
        if (town.Layout is { Valid: true } data) keepOff.AddRange(TownLayout.FromData(data).RoadArms);
        foreach (var well in town.Wells()) keepOff.Add(new Rect(well.X - Core.Layout.WellPlan.Keep, well.Z - Core.Layout.WellPlan.Keep, 2 * Core.Layout.WellPlan.Keep + 1, 2 * Core.Layout.WellPlan.Keep + 1));
        var stored = StorageStacks.Cells(world, town).Select(c => (c.cell.X, c.cell.Z)).ToHashSet();

        bool Open(BlockPos p)
        {
            var here = ba.GetBlock(p);
            return (here.Id == 0 || here.Replaceable >= 6000 && !here.IsLiquid()) && ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index];
        }
        // Level with the town: a chest down in a hollow can be one nobody can walk to
        bool Good(BlockPos p) => ba.GetChunkAtBlockPos(p) != null && Math.Abs(p.Y - town.Center.Y) <= 2 && Open(p) && !stored.Contains((p.X, p.Z))
            && !keepOff.Any(r => r.Contains(p.X, p.Z))
            && BlockFacing.HORIZONTALS.Count(f => Open(p.AddCopy(f))) >= 3   // never wall anyone or any chest in
            && !Stood(p);
        bool Stood(BlockPos p) => world.GetEntitiesAround(p.ToVec3d().Add(0.5, 0.5, 0.5), 1f, 1.5f, e => e is EntityAgent { Alive: true })
            .Any(e => Math.Abs(e.Pos.X - p.X - 0.5) < 0.8 && Math.Abs(e.Pos.Z - p.Z - 0.5) < 0.8);

        BlockCoord? Standing(int x, int z)
        {
            foreach (int rise in new[] { 0, -1, 1, -2, 2 })
            {
                var p = new BlockPos(x, town.Center.Y + rise, z);
                if (Good(p)) return new BlockCoord(p.X, p.Y, p.Z);
            }
            return null;
        }

        if (town.Layout is not { Valid: true })
            foreach (var c in town.Storage.Where(c => !CellarWork.Inside(town, c)))
            for (int step = 1; step <= 3; step++)
                foreach (var f in BlockFacing.HORIZONTALS)
                {
                    var p = new BlockPos(c.X + f.Normali.X * step, c.Y, c.Z + f.Normali.Z * step);
                    if (Good(p)) return new BlockCoord(p.X, p.Y, p.Z);
                }
        // No shed yet: they wait together in the town square
        if (town.Layout is { Valid: true } plan)
        {
            var square = TownLayout.FromData(plan).Square;
            double midX = square.X + square.Width / 2.0, midZ = square.Z + square.Depth / 2.0;
            var cells = from x in Enumerable.Range(square.X, square.Width)
                        from z in Enumerable.Range(square.Z, square.Depth)
                        orderby (x + 0.5 - midX) * (x + 0.5 - midX) + (z + 0.5 - midZ) * (z + 0.5 - midZ)
                        select (x, z);
            foreach (var (x, z) in cells)
            {
                if (Standing(x, z) is { } found) return found;
            }
        }

        for (int r = 3; r <= 10; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                    if (Standing(town.Center.X + dx, town.Center.Z + dz) is { } found) return found;
                }
        return null;
    }

    /// <summary>Humps and hollows up to this far from the town's level are cut or filled.</summary>
    private const int MostLevelled = 6;

    /// <summary>
    /// Levels the town square, where chests wait until there is a shed (decision 581): hollows filled with packed dirt and humps
    /// cut away, so no chest, fire or oven is set down where it cannot be walked to. Only natural ground is touched. False while
    /// some of it could not be done yet: land not loaded, or somebody standing there.
    /// </summary>
    private static bool LevelSquare(IWorldAccessor world, TownData town)
    {
        if (town.Layout is not { Valid: true } data || world.GetBlock(new AssetLocation("game:packeddirt")) is not { } dirt) return false;
        var ba = world.BlockAccessor;
        var square = TownLayout.FromData(data).Square;
        int ground = town.Center.Y - 1, done = 0;
        bool all = true;
        bool Natural(Block b) => RoadWork.Clearable(b) || FieldPlanner.IsDiggable(b) && b is not Vintagestory.GameContent.BlockFarmland || b.Code?.Path.StartsWith("rock-") == true;
        var p = new BlockPos(0, 0, 0);
        for (int x = square.X; x < square.X + square.Width; x++)
            for (int z = square.Z; z < square.Z + square.Depth; z++)
            {
                if (ba.GetChunkAtBlockPos(p.Set(x, ground, z)) == null) { all = false; continue; }
                // The highest thing that is not plants or loose bits
                int top = ground + MostLevelled + 1;
                while (top > ground - MostLevelled - 1 && RoadWork.Clearable(ba.GetBlock(p.Set(x, top, z)))) top--;
                if (top == ground || Math.Abs(top - ground) > MostLevelled) continue;
                bool fine = true;
                for (int y = Math.Min(top, ground); y <= Math.Max(top, ground) + 1 && fine; y++)
                    fine = ba.GetBlock(p.Set(x, y, z), BlockLayersAccess.Fluid).Id == 0 && ba.GetBlockEntity(p) == null && Natural(ba.GetBlock(p));
                if (!fine) continue;   // water, or something built: leave it
                if (world.GetEntitiesAround(new Vec3d(x + 0.5, ground + 1, z + 0.5), 1.2f, MostLevelled + 1, e => e.Alive && e is EntityAgent).Length > 0) { all = false; continue; }
                if (top < ground)
                    for (int y = top + 1; y <= ground; y++) ba.SetBlock(dirt.BlockId, p.Set(x, y, z));
                else
                {
                    for (int y = top + 3; y > ground; y--)
                        if (ba.GetBlock(p.Set(x, y, z)) is var b && b.Id != 0 && Natural(b)) ba.SetBlock(0, p);
                    if (!ba.GetBlock(p.Set(x, ground, z)).SideSolid[BlockFacing.UP.Index]) ba.SetBlock(dirt.BlockId, p);
                }
                done++;
            }
        if (done > 0) world.Logger.Notification("[VintageTowns] {0}: levelled {1} column(s) of the square", town.Name, done);
        return all;
    }

    /// <summary>Sets the chest down from the bag and makes it town storage. False when it could not go there.</summary>
    public static bool Place(ICoreServerAPI api, TownData town, ItemSlot slot, BlockCoord at)
    {
        if (TierOf(slot.Itemstack) == 0) return false;
        var ba = api.World.BlockAccessor;
        var pos = new BlockPos(at.X, at.Y, at.Z);
        var here = ba.GetBlock(pos);
        if (here.Id != 0 && here.Replaceable < 6000) return false;
        ba.SetBlock(slot.Itemstack!.Block.BlockId, pos, slot.Itemstack);
        if (ba.GetBlockEntity(pos) is not IBlockEntityContainer) return false;
        ba.TriggerNeighbourBlockUpdate(pos);
        slot.TakeOut(1);
        slot.MarkDirty();
        if (!town.Owned.Contains(at)) town.Owned.Add(at);
        if (!town.Storage.Contains(at)) town.Storage.Add(at);
        TownRegistry.Record(town, api.World.Calendar.TotalDays, "A new chest was set down.");
        return true;
    }
}
