using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Core.Layout;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Digging and fitting out the town's cellar (decision 427), and what is stored in it. It is all done from the hatch: townspeople
/// dig, hang the ladder, set the trapdoor and hand goods in and out from above, so nobody is ever down there to be shut in.
/// </summary>
public static class CellarWork
{
    public enum Stage { Done, Dig, Ladder, Trapdoor, Container, Door }

    public static bool IsTrapdoor(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("trapdoor-solid-");

    public static bool IsHay(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("hay-normal");

    /// <summary>What closes the hatch: a solid trapdoor if the town holds one, else a block of hay.</summary>
    public static bool IsHatch(ItemStack? s) => IsTrapdoor(s) || IsHay(s);

    private static bool IsCover(Block b) => b.Code is { } c && (c.Path.StartsWith("trapdoor-") || c.Path.StartsWith("hay-normal"));

    public static bool IsContainer(ItemStack? s) => s?.Block != null && s.Collectible.Code is { Domain: "game" } c
        && (c.Path.StartsWith("chest-") || c.Path.StartsWith("stationarybasket-") || c.Path.StartsWith("storagevessel-") && !c.Path.EndsWith("-raw"));

    /// <summary>Food and anything else that spoils: what belongs in the cellar.</summary>
    public static bool Keeps(IWorldAccessor world, ItemStack? s) =>
        s?.Collectible.GetTransitionableProperties(world, s, null)?.Any(p => p.Type == EnumTransitionType.Perish) == true;

    public static bool Inside(TownData town, BlockCoord c) =>
        town.Cellar is { } k && Cellar.Inside(k.X, k.Y, k.Z, c.X, c.Y, c.Z);

    public static BlockCoord HatchOf(TownData town) => town.Cellar!.Value;

    /// <summary>The next thing to do for the town's cellar, and where. Done when there is none, or its land is not loaded.</summary>
    public static (Stage stage, BlockPos pos) Next(IBlockAccessor ba, TownData town) =>
        town.Cellar is { } k ? Step(ba, town, k, Cellar.Size, Cellar.Containers, town.CellarOpen, prepare: true) : (Stage.Done, new BlockPos(0, 0, 0));

    private static (Stage stage, BlockPos pos) Step(IBlockAccessor ba, TownData town, BlockCoord k, int size, int containers, bool open, bool prepare)
    {
        var none = (Stage.Done, new BlockPos(0, 0, 0));
        if (ba.GetChunkAtBlockPos(new BlockPos(k.X, k.Y, k.Z)) == null) return none;
        BlockPos At((int x, int y, int z) c) => new(c.x, c.y, c.z);
        bool InTheWay(Block b) => b.Id != 0 && !DigFinder.IsLadderBlock(b) && b.EntityClass == null;

        // Before anything is dug the ground is made ready: trees felled, then the higher ground taken off from the top down (decision 618).
        // Never once the ladder is in or the food building is staked, so nothing built later is touched
        if (!DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(k.X, k.Y - Cellar.Depth, k.Z))) && FoodBuilding(town) == null && prepare)
        {
            var patch = new Rect(k.X - 1, k.Z - 1, size + 2, size + 2);
            foreach (bool trunks in new[] { true, false })
                for (int y = k.Y + PrepSpread + 2; y > k.Y; y--)
                    for (int z = patch.Z; z <= patch.MaxZ; z++)
                        for (int x = patch.X; x <= patch.MaxX; x++)
                        {
                            var p = new BlockPos(x, y, z);
                            var b = ba.GetBlock(p);
                            // A tree is felled from its foot; boughs reaching over from outside the patch are left
                            if (trunks ? SiteWork.IsTrunk(b) && Natural(ba.GetBlock(p.DownCopy())) : Natural(b)) return (Stage.Dig, p);
                        }
        }
        foreach (var c in Cellar.Hatch(k.X, k.Y, k.Z))
            if (InTheWay(ba.GetBlock(At(c))) && !(c.y == k.Y && IsCover(ba.GetBlock(At(c))))) return (Stage.Dig, At(c));
        for (int y = k.Y - Cellar.Depth; y < k.Y; y++)
            if (!DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(k.X, y, k.Z)))) return (Stage.Ladder, new BlockPos(k.X, y, k.Z));
        if (!open && !IsCover(ba.GetBlock(new BlockPos(k.X, k.Y, k.Z)))) return (Stage.Trapdoor, new BlockPos(k.X, k.Y, k.Z));
        foreach (var c in Cellar.Room(k.X, k.Y, k.Z, size))
            if (InTheWay(ba.GetBlock(At(c)))) return (Stage.Dig, At(c));
        if (Standing(ba, k, size).Count() < containers)
            foreach (var c in Cellar.Spots(k.X, k.Y, k.Z, size))
                if (ba.GetBlock(At(c)).Id == 0) return (Stage.Container, At(c));
        return none;
    }

    /// <summary>
    /// All that is left of one cellar, in the order the diggers take it; nothing while its land is not loaded or a tree stands on it,
    /// which is felled with the town awake.
    /// </summary>
    public static List<(Stage stage, BlockPos pos)> Remaining(IBlockAccessor ba, TownData town, BlockCoord k, int size, int containers, bool open, bool prepare)
    {
        var list = new List<(Stage, BlockPos)>();
        if (ba.GetChunkAtBlockPos(new BlockPos(k.X, k.Y, k.Z)) == null) return list;
        BlockPos At((int x, int y, int z) c) => new(c.x, c.y, c.z);
        bool InTheWay(Block b) => b.Id != 0 && !DigFinder.IsLadderBlock(b) && b.EntityClass == null;
        var digs = new HashSet<BlockPos>();
        void Dig(BlockPos p) { if (digs.Add(p)) list.Add((Stage.Dig, p)); }

        if (!DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(k.X, k.Y - Cellar.Depth, k.Z))) && FoodBuilding(town) == null && prepare)
        {
            var patch = new Rect(k.X - 1, k.Z - 1, size + 2, size + 2);
            for (int y = k.Y + PrepSpread + 2; y > k.Y; y--)
                for (int z = patch.Z; z <= patch.MaxZ; z++)
                    for (int x = patch.X; x <= patch.MaxX; x++)
                    {
                        var p = new BlockPos(x, y, z);
                        var b = ba.GetBlock(p);
                        if (SiteWork.IsTrunk(b) && Natural(ba.GetBlock(p.DownCopy()))) return new();
                        if (Natural(b)) Dig(p);
                    }
        }
        foreach (var c in Cellar.Hatch(k.X, k.Y, k.Z))
            if (InTheWay(ba.GetBlock(At(c))) && !(c.y == k.Y && IsCover(ba.GetBlock(At(c))))) Dig(At(c));
        for (int y = k.Y - Cellar.Depth; y < k.Y; y++)
            if (!DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(k.X, y, k.Z)))) list.Add((Stage.Ladder, new BlockPos(k.X, y, k.Z)));
        if (!open && !IsCover(ba.GetBlock(new BlockPos(k.X, k.Y, k.Z)))) list.Add((Stage.Trapdoor, new BlockPos(k.X, k.Y, k.Z)));
        foreach (var c in Cellar.Room(k.X, k.Y, k.Z, size))
            if (InTheWay(ba.GetBlock(At(c)))) Dig(At(c));
        int wanted = containers - Standing(ba, k, size).Count();
        foreach (var at in Cellar.Spots(k.X, k.Y, k.Z, size).Select(At))
        {
            if (wanted <= 0) break;
            if (ba.GetBlock(at).Id != 0 && !digs.Contains(at)) continue;
            list.Add((Stage.Container, at));
            wanted--;
        }
        return list;
    }

    /// <summary>All that is left of the great cellar, in the order the diggers take it.</summary>
    public static List<(Stage stage, BlockPos pos)> GreatRemaining(IBlockAccessor ba, GreatCellar.Plan plan)
    {
        var list = new List<(Stage, BlockPos)>();
        void Doors(IEnumerable<(int x, int y, int z)> which)
        {
            foreach (var at in which.Select(d => new BlockPos(d.x, d.y, d.z)))
                if (!IsDoorPart(ba.GetBlock(at)) && !list.Contains((Stage.Door, at))) list.Add((Stage.Door, at));
        }
        for (int i = 0; i < plan.Dig.Count; i++)
        {
            if (i == plan.ToFirstDoors) Doors(plan.Doors.Take(2).Select(d => (d.x, d.y, d.z)));
            var p = new BlockPos(plan.Dig[i].x, plan.Dig[i].y, plan.Dig[i].z);
            if (ba.GetChunkAtBlockPos(p) == null) return new();
            var b = ba.GetBlock(p);
            if (b.Id != 0 && b.EntityClass == null && !IsDoorPart(b) && !DigFinder.IsLadderBlock(b)) list.Add((Stage.Dig, p));
        }
        Doors(plan.Doors.Select(d => (d.x, d.y, d.z)));
        int wanted = Cellar.Containers - GreatContainers(ba, plan).Count();
        foreach (var s in plan.Spots)
        {
            if (wanted <= 0) break;
            var at = new BlockPos(s.x, s.y, s.z);
            if (ba.GetBlockEntity(at) is IBlockEntityContainer) continue;
            list.Add((Stage.Container, at));
            wanted--;
        }
        return list;
    }

    /// <summary>
    /// The cellar step for the diggers now, and the hatch it is done from: the town's cellar first; then, while there is nothing to
    /// build, the small cellars under houses and after those under work buildings (decision 627). No hatch when there is nothing.
    /// </summary>
    public static (Stage stage, BlockPos pos, BlockCoord? hatch) Job(ICoreServerAPI api, TownData town)
    {
        var ba = api.World.BlockAccessor;
        GiveUpUnreachable(api, town);
        var food = Next(ba, town);
        if (food.stage != Stage.Done && Supplied(api, town, food.stage)) return (food.stage, food.pos, town.Cellar);
        var none = (Stage.Done, food.pos, (BlockCoord?)null);
        if (town.Cellar == null || town.Site != null || api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.HasWork(town) == true) return none;
        bool digging = false;
        foreach (var home in town.HomeCellars)
        {
            var step = Step(ba, town, home, Cellar.HomeSize, Cellar.HomeContainers, open: false, prepare: false);
            if (step.stage == Stage.Done) continue;
            if (Supplied(api, town, step.stage)) return (step.stage, step.pos, home);
            digging |= step.stage != Stage.Container;   // one that only waits for containers holds nothing up
        }
        if (digging) return none;
        if (PickHome(api, town) is { } next) { town.HomeCellars.Add(next); return none; }
        // Every house and work building has its cellar: the great one under the square
        if (Great(town) is not { } plan) return none;
        if (!town.GreatCellar) { town.GreatCellar = ChooseGreat(api, town, plan); return none; }
        var great = GreatStep(ba, plan);
        return great.stage != Stage.Done && Supplied(api, town, great.stage) ? (great.stage, great.pos, new BlockCoord(plan.Stand.x, town.Standing().First(b => b.Building == Design.Longhouse.Key).Level, plan.Stand.z)) : none;
    }

    /// <summary>What the small cellars and the great one are each waiting to do next, so that it can be ordered.</summary>
    public static HashSet<Stage> Waiting(IBlockAccessor ba, TownData town)
    {
        var waiting = new HashSet<Stage>(town.HomeCellars.Select(h => Step(ba, town, h, Cellar.HomeSize, Cellar.HomeContainers, open: false, prepare: false).stage));
        if (town.GreatCellar && Great(town) is { } plan) waiting.Add(GreatStep(ba, plan).stage);
        waiting.Remove(Stage.Done);
        return waiting;
    }

    private static bool IsDoor(ItemStack? s) => s?.Collectible?.Code is { Domain: "game", Path: "door-crude" };

    private static bool IsDoorPart(Block b) => b.Code?.Path is { } p && (p.StartsWith("door-") || p.StartsWith("multiblock-"));

    /// <summary>Where the great cellar goes for this town; null when it has no longhouse in front of its square.</summary>
    public static GreatCellar.Plan? Great(TownData town)
    {
        if (town.Layout is not { Valid: true } data || town.Standing().FirstOrDefault(b => b.Building == Design.Longhouse.Key && b.Level != 0) is not { } house) return null;
        var area = new Rect(house.Area.X, house.Area.Z, house.Area.Width, house.Area.Depth);
        return GreatCellar.For(area, (Facing)house.Faces, TownLayout.FromData(data).Square, house.Level);
    }

    /// <summary>Whether all of it would be dug out of sound ground; rock waits for a pickaxe.</summary>
    private static bool ChooseGreat(ICoreServerAPI api, TownData town, GreatCellar.Plan plan)
    {
        var ba = api.World.BlockAccessor;
        if (noRoom.Contains((town.Id, plan.Stand.x, plan.Stand.z))) return false;
        int level = town.Standing().First(b => b.Building == Design.Longhouse.Key).Level;
        bool rock = false;
        foreach (var c in plan.Dig)
        {
            if (c.y >= level - 1) continue;   // the floor and what stands in the house
            var p = new BlockPos(c.x, c.y, c.z);
            if (ba.GetChunkAtBlockPos(p) == null) return false;
            var block = ba.GetBlock(p);
            bool wet = BlockFacing.HORIZONTALS.Any(f => ba.GetBlock(p.AddCopy(f), BlockLayersAccess.Fluid).Id != 0);
            if (block.Id == 0 || block.EntityClass != null || wet || ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0)
            {
                noRoom.Add((town.Id, plan.Stand.x, plan.Stand.z));
                api.Logger.Notification("[VintageTowns] {0}: no ground for a great cellar: {1} at {2}, {3}, {4}", town.Name, wet ? "water" : block.Code?.Path ?? "air", c.x, c.y, c.z);
                return false;
            }
            rock |= block.Code?.Path.StartsWith("rock-") == true;
        }
        if (rock && !HasPick(api, town)) return false;
        api.Logger.Notification("[VintageTowns] {0}: a great cellar under the square, stairs in the longhouse, {1} blocks to dig", town.Name, plan.Dig.Count);
        TownRegistry.Record(town, api.World.Calendar.TotalDays, "The town began a great cellar under its square.");
        return true;
    }

    /// <summary>The next of the great cellar: all the digging, then the doors, then containers round the room.</summary>
    private static (Stage stage, BlockPos pos) GreatStep(IBlockAccessor ba, GreatCellar.Plan plan)
    {
        var none = (Stage.Done, new BlockPos(0, 0, 0));
        // To the foot of the stairs, then its doors, then the rest
        for (int i = 0; i < plan.Dig.Count; i++)
        {
            if (i == plan.ToFirstDoors)
                foreach (var d in plan.Doors.Take(2))
                {
                    var at = new BlockPos(d.x, d.y, d.z);
                    if (!IsDoorPart(ba.GetBlock(at))) return (Stage.Door, at);
                }
            var c = plan.Dig[i];
            var p = new BlockPos(c.x, c.y, c.z);
            if (ba.GetChunkAtBlockPos(p) == null) return none;
            var b = ba.GetBlock(p);
            if (b.Id != 0 && b.EntityClass == null && !IsDoorPart(b) && !DigFinder.IsLadderBlock(b)) return (Stage.Dig, p);
        }
        foreach (var d in plan.Doors)
        {
            var p = new BlockPos(d.x, d.y, d.z);
            if (!IsDoorPart(ba.GetBlock(p))) return (Stage.Door, p);
        }
        if (GreatContainers(ba, plan).Count() < Cellar.Containers)
            foreach (var s in plan.Spots)
                if (ba.GetBlock(new BlockPos(s.x, s.y, s.z)).Id == 0) return (Stage.Container, new BlockPos(s.x, s.y, s.z));
        return none;
    }

    private static IEnumerable<BlockCoord> GreatContainers(IBlockAccessor ba, GreatCellar.Plan plan) =>
        plan.Spots.Where(s => ba.GetBlockEntity(new BlockPos(s.x, s.y, s.z)) is IBlockEntityContainer).Select(s => new BlockCoord(s.x, s.y, s.z));

    /// <summary>
    /// Puts something the town has no use for in the great cellar instead of dropping it (decision 627); false when there is no room.
    /// Plant litter and rot are not kept.
    /// </summary>
    public static bool StoreRare(IWorldAccessor world, TownData town, ItemSlot slot)
    {
        if (!town.GreatCellar || slot.Itemstack?.Collectible?.Code?.Path is not { } path || Core.GoodsInUse.IsLitter(path) || Great(town) is not { } plan) return false;
        foreach (var at in GreatContainers(world.BlockAccessor, plan))
        {
            TownStorage.DepositSlot(world, at, slot);
            if (slot.Empty) return true;
        }
        return false;
    }

    /// <summary>Whether somebody in the middle of town can walk to a side of this patch.</summary>
    private static bool CanWalkTo(ICoreServerAPI api, TownData town, Rect area)
    {
        if (api.ModLoader.GetModSystem<VintageTownsModSystem>().Walkers is not { } walkers) return true;
        var c = town.Center;
        BlockCoord? from = null;
        foreach (var (dx, dz) in new[] { (0, 0), (2, 0), (-2, 0), (0, 2), (0, -2), (3, 3) })
            if (walkers.Standable(c.X + dx, c.Y, c.Z + dz)) { from = new BlockCoord(c.X + dx, c.Y, c.Z + dz); break; }
        if (from is not { } start) return true;   // cannot be told from here
        foreach (var (x, z) in new[] { (area.X - 1, area.MidZ), (area.MaxX + 1, area.MidZ), (area.MidX, area.Z - 1), (area.MidX, area.MaxZ + 1) })
            if (PitWork.GroundAt(api.World.BlockAccessor, x, z) is { } y && walkers.Plan(start, new BlockCoord(x, y + 1, z), reach: 2).Found) return true;
        return false;
    }

    private static readonly Dictionary<string, long> reachTried = new();

    /// <summary>A cellar not yet begun that turns out to be out of reach is given up, and another place looked for.</summary>
    private static void GiveUpUnreachable(ICoreServerAPI api, TownData town)
    {
        if (town.Cellar is not { } k || FoodBuilding(town) != null) return;
        long now = api.World.ElapsedMilliseconds;
        if (reachTried.TryGetValue(town.Id, out long at) && now - at < 600_000) return;
        var ba = api.World.BlockAccessor;
        if (ba.GetChunkAtBlockPos(new BlockPos(k.X, k.Y, k.Z)) == null) return;   // looked at once the land is there
        reachTried[town.Id] = now;
        if (DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(k.X, k.Y - 1, k.Z)))
            || DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(k.X, k.Y - Cellar.Depth, k.Z)))) return;
        if (CanWalkTo(api, town, new Rect(k.X - 1, k.Z - 1, Cellar.Outline, Cellar.Outline))) return;
        api.Logger.Notification("[VintageTowns] {0}: gave up the cellar at {1}, which nobody can walk to", town.Name, k);
        noRoom.Add((town.Id, k.X, k.Z));
        town.Cellar = null;
    }

    /// <summary>Buildings whose ground won't take a cellar; looked at again after a restart.</summary>
    private static readonly HashSet<(string, int, int)> noRoom = new();

    private static BlockCoord? PickHome(ICoreServerAPI api, TownData town)
    {
        var ba = api.World.BlockAccessor;
        var buildings = town.Standing().Where(b => b.Level != 0 && b.Building != Design.Longhouse.Key && b.Building != Design.Food.Key)
            .OrderBy(b => b.Building == Design.Hut.Key ? 0 : 1).ToList();
        bool? pick = null;
        foreach (var b in buildings)
        {
            var hatch = new BlockCoord(b.Area.X + b.Area.Width / 2 - 1, b.Level, b.Area.Z + b.Area.Depth / 2 - 1);
            if (town.HomeCellars.Any(h => h.X == hatch.X && h.Z == hatch.Z) || noRoom.Contains((town.Id, hatch.X, hatch.Z))) continue;
            bool bad = false, rock = false, loaded = true;
            for (int x = hatch.X - 1; x <= hatch.X + Cellar.HomeSize && loaded && !bad; x++)
                for (int z = hatch.Z - 1; z <= hatch.Z + Cellar.HomeSize && loaded && !bad; z++)
                    for (int y = hatch.Y - Cellar.Depth - 1; y < hatch.Y; y++)
                    {
                        var p = new BlockPos(x, y, z);
                        if (ba.GetChunkAtBlockPos(p) == null) { loaded = false; break; }
                        var block = ba.GetBlock(p);
                        // Walls and a floor of solid ground: no water, no open hollow, nothing somebody set there
                        if (block.Id == 0 || block.IsLiquid() || block.EntityClass != null || ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0) { bad = true; break; }
                        rock |= block.Code?.Path.StartsWith("rock-") == true;
                    }
            if (!loaded) continue;
            if (bad) { noRoom.Add((town.Id, hatch.X, hatch.Z)); api.Logger.Notification("[VintageTowns] {0}: no ground for a cellar under the {1} at {2}", town.Name, b.Building, hatch); continue; }
            if (rock && !(pick ??= HasPick(api, town))) continue;   // rock waits for a pickaxe: only the first cellar is dug without (decision 620)
            api.Logger.Notification("[VintageTowns] {0}: a cellar under the {1}, hatch at {2}", town.Name, b.Building, hatch);
            return hatch;
        }
        return null;
    }

    private static bool HasPick(ICoreServerAPI api, TownData town) =>
        town.Holdings.Any(c => TownStorage.Inventory(api.World, c)?.Any(s => TownCrafting.IsTool(s.Itemstack, "pickaxe")) == true)
        || api.World.LoadedEntities.Values.OfType<EntityTownsperson>().Any(e => e.TownId == town.Id && e.Alive
            && (e.Carry?.Any(s => TownCrafting.IsTool(s.Itemstack, "pickaxe")) == true || TownCrafting.IsTool(e.RightHandItemSlot?.Itemstack, "pickaxe")));

    private static IEnumerable<BlockCoord> Standing(IBlockAccessor ba, BlockCoord k, int size)
    {
        for (int y = k.Y - Cellar.Depth; y < k.Y; y++)
            for (int z = k.Z; z < k.Z + size; z++)
                for (int x = k.X; x < k.X + size; x++)
                    if (ba.GetBlockEntity(new BlockPos(x, y, z)) is IBlockEntityContainer) yield return new BlockCoord(x, y, z);
    }

    /// <summary>The containers standing in the cellar, whoever put them there.</summary>
    public static IEnumerable<BlockCoord> Containers(IBlockAccessor ba, TownData town)
    {
        if (town.Cellar is not { } k) yield break;
        for (int y = k.Y - Cellar.Depth; y < k.Y; y++)
            for (int z = k.Z; z < k.Z + Cellar.Size; z++)
                for (int x = k.X; x < k.X + Cellar.Size; x++)
                    if (ba.GetBlockEntity(new BlockPos(x, y, z)) is IBlockEntityContainer) yield return new BlockCoord(x, y, z);
    }

    /// <summary>Whatever stands in the cellar is the town's storage.</summary>
    public static void Refresh(IWorldAccessor world, TownData town)
    {
        foreach (var c in Containers(world.BlockAccessor, town).ToList())
        {
            if (!town.Owned.Contains(c)) town.Owned.Add(c);
            if (!town.Storage.Contains(c)) town.Storage.Add(c);
        }
    }

    public static System.Func<ItemStack?, bool> Material(Stage stage) => stage switch
    {
        Stage.Ladder => DigFinder.IsLadder,
        Stage.Trapdoor => IsHatch,
        Stage.Container => IsContainer,
        Stage.Door => IsDoor,
        _ => RoadWork.IsEarth,
    };

    /// <summary>Whether the town has what the stage takes, in storage or already in someone's bag.</summary>
    public static bool Supplied(ICoreServerAPI api, TownData town, Stage stage)
    {
        if (stage is Stage.Done) return false;
        if (stage == Stage.Dig) return true;
        var match = Material(stage);
        if (town.Holdings.Where(c => !Inside(town, c)).Any(c => TownStorage.Inventory(api.World, c)?.Any(s => match(s.Itemstack)) == true)) return true;
        return api.World.LoadedEntities.Values.OfType<EntityTownsperson>()
            .Any(e => e.TownId == town.Id && e.Alive && e.Carry?.Any(s => match(s.Itemstack)) == true);
    }

    /// <summary>Does one step from the hatch. False when it could not be done.</summary>
    public static bool Work(ICoreServerAPI api, Stage stage, BlockPos pos, IReadOnlyList<ItemSlot> goods, List<ItemStack> dug,
        System.Func<BlockPos, ItemStack[]> dropsOf)
    {
        var ba = api.World.BlockAccessor;
        if (stage == Stage.Dig)
        {
            var finder = api.ModLoader.GetModSystem<VintageTownsModSystem>().Trees;
            if (SiteWork.IsTrunk(ba.GetBlock(pos)) && finder?.GetTree(null, pos, false, out _) is { } tree)
            {
                foreach (var part in tree) { dug.AddRange(dropsOf(part)); ba.SetBlock(0, part); }
                api.Logger.Notification("[VintageTowns] a tree at {0} was felled to make ground for the cellar", pos);
                return true;
            }
            dug.AddRange(dropsOf(pos));
            ba.SetBlock(0, pos);
            var above = pos.UpCopy();
            if (ba.GetBlock(above).Id != 0 && RoadWork.Clearable(ba.GetBlock(above))) ba.SetBlock(0, above);
            return true;
        }
        var slot = goods.FirstOrDefault(s => !s.Empty);
        if (slot == null) return false;
        if (stage == Stage.Door)
        {
            var mod = api.ModLoader.GetModSystem<VintageTownsModSystem>();
            if (mod.Towns.Towns.FirstOrDefault(t => Great(t) is { } g && g.Doors.Any(d => d.x == pos.X && d.y == pos.Y && d.z == pos.Z)) is not { } owner) return false;
            var door = Great(owner)!.Doors.First(d => d.x == pos.X && d.y == pos.Y && d.z == pos.Z);
            if (mod.SiteWork?.PlaceDoor(owner, pos, door.outward, slot.Itemstack!.Clone()) != true) return false;
            slot.TakeOut(1);
            slot.MarkDirty();
            return true;
        }
        if (stage == Stage.Ladder)
        {
            if (api.ModLoader.GetModSystem<VintageTownsModSystem>().Digging?.PlaceLadder(pos, 0, slot.Itemstack!) != true) return false;   // on the north wall
        }
        else
        {
            ba.SetBlock(slot.Itemstack!.Block.BlockId, pos, slot.Itemstack);
            if (stage == Stage.Trapdoor && IsTrapdoor(slot.Itemstack)) Flush(api, pos);
        }
        ba.TriggerNeighbourBlockUpdate(pos);
        slot.TakeOut(1);
        slot.MarkDirty();
        return true;
    }

    private const int OpenMs = 2500;

    private static bool Over(ICoreServerAPI api, BlockPos pos) => api.World.GetEntitiesAround(pos.ToVec3d().Add(0.5, 1, 0.5), 2, 3, e => e is EntityAgent { Alive: true })
        .Any(e => Math.Abs(e.Pos.X - pos.X - 0.5) < 0.8 && Math.Abs(e.Pos.Z - pos.Z - 0.5) < 0.8 && e.Pos.Y < pos.Y + 2);

    /// <summary>Where someone using the cellar makes for: two blocks to the side, so nobody is on the hatch when it is lifted.</summary>
    public static BlockCoord Beside(IBlockAccessor ba, TownData town)
    {
        var k = town.Cellar!.Value;
        // Once the food building is staked over it, the middle of the room: inside the walls, clear of the hatch
        if (FoodBuilding(town) != null) return new BlockCoord(k.X + 2, k.Y, k.Z + 2);
        int y = ba.GetTerrainMapheightAt(new BlockPos(k.X - 2, k.Y, k.Z));
        return new BlockCoord(k.X - 2, y, k.Z);
    }

    private static BuildSiteData? FoodBuilding(TownData town) =>
        town.Built.Append(town.Site).FirstOrDefault(b => b?.Building == Design.Food.Key);

    /// <summary>
    /// Once the food building is up, the side away from the door becomes its firewood store: a storage area the town marks itself.
    /// </summary>
    public static void Furnish(ICoreServerAPI api, TownData town)
    {
        if (FoodBuilding(town) is not { Level: not 0 } b) return;
        var r = new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth);
        var faces = (Facing)b.Faces;
        if (town.Cellar is not { } k) return;
        // Kept over the cellar, the rest of the room being the kitchen. The hatch is in its north-west corner, so the row that would
        // hold it starts one along
        int last = Cellar.Size - 1;
        var (x1, z1, x2, z2) = faces switch
        {
            Facing.South => (k.X + 1, k.Z, k.X + last, k.Z),
            Facing.North => (k.X, k.Z + last, k.X + last, k.Z + last),
            Facing.East => (k.X, k.Z + 1, k.X, k.Z + last),
            _ => (k.X + last, k.Z, k.X + last, k.Z + last),
        };
        var first = new BlockCoord(x1, b.Level + 1, z1);
        if (api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(r.MidX, b.Level, r.MidZ)) == null) return;
        if (b == town.Site && api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.HasWork(town) != false) return;
        KitchenHouse.MoveIn(api.World, town);
        if (ShedWork.MarkStore(town, first, new BlockCoord(x2, b.Level + 1, z2), "firewood"))
            TownRegistry.Record(town, api.World.Calendar.TotalDays, "The food building has its firewood store.");
    }

    /// <summary>Lifts the hay off the hatch while something is handed in or out; it goes back a moment later. A trapdoor stays shut.</summary>
    public static void Open(ICoreServerAPI api, TownData town)
    {
        if (town.Cellar is not { } k) return;
        var pos = new BlockPos(k.X, k.Y, k.Z);
        var ba = api.World.BlockAccessor;
        var hay = ba.GetBlock(pos);
        if (hay.Code?.Path.StartsWith("hay-normal") != true || Over(api, pos)) return;
        town.CellarOpen = true;
        ba.SetBlock(0, pos);
        api.World.PlaySoundAt(new AssetLocation("sounds/block/plant"), pos.X + 0.5, pos.Y + 0.5, pos.Z + 0.5);
        api.World.RegisterCallback(_ => Close(api, town), OpenMs);
    }

    /// <summary>Puts back the hay a townsperson lifted. Also run on the storage tick, so it is never left off after a restart.</summary>
    public static void Close(ICoreServerAPI api, TownData town)
    {
        if (!town.CellarOpen || town.Cellar is not { } k) return;
        var pos = new BlockPos(k.X, k.Y, k.Z);
        var ba = api.World.BlockAccessor;
        if (ba.GetChunkAtBlockPos(pos) == null || Over(api, pos)) return;   // tried again at the next tick
        if (ba.GetBlock(pos).Id == 0 && api.World.GetBlock(new AssetLocation("game:hay-normal-ud")) is { } hay)
        {
            ba.SetBlock(hay.BlockId, pos);
            ba.TriggerNeighbourBlockUpdate(pos);
        }
        town.CellarOpen = false;
    }

    /// <summary>A trapdoor set from code lies against a side: this hangs it flat at the top of its block, level with the ground.</summary>
    private static void Flush(ICoreServerAPI api, BlockPos pos)
    {
        if (api.World.BlockAccessor.GetBlockEntity(pos) is not { } be || be.GetBehavior<BEBehaviorTrapDoor>() is not { } door) return;
        var tree = new TreeAttribute();
        be.ToTreeAttributes(tree);
        tree.SetInt("attachedFace", BlockFacing.DOWN.Index);
        tree.SetInt("rotDeg", 0);
        tree.SetBool("opened", false);
        be.FromTreeAttributes(tree, api.World);
        // The server only works the collision box out when the block is first made
        typeof(BEBehaviorTrapDoor).GetMethod("UpdateHitBoxes", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(door, null);
        be.MarkDirty(true);
    }

    /// <summary>How uneven a patch may be and still be levelled for the cellar, and how long before ground is looked over again.</summary>
    private const int PrepSpread = 5;
    private const long LookAgainMs = 5 * 60_000;
    private static readonly Dictionary<string, long> foundNone = new();
    private const string NoGround = "No ground near town can be made ready for a cellar (water or sand under it, or somebody's work on it).";

    /// <summary>The top block of the ground here, under any tree, plant or snow.</summary>
    private static int Ground(IBlockAccessor ba, int x, int z)
    {
        var p = new BlockPos(x, 1, z);
        int top = ba.GetTerrainMapheightAt(p);
        for (p.Y = top + 8; p.Y > top - 12; p.Y--)
        {
            var b = ba.GetBlock(p);
            if (!RoadWork.Clearable(b) && !SiteWork.IsTrunk(b)) return p.Y;
        }
        return top;
    }

    /// <summary>Ground as the land made it, which may be taken off.</summary>
    internal static bool Natural(Block b) => RoadWork.Paveable(b) || b.Code?.Domain == "game" && (b.Code.Path.StartsWith("rock-") || b.Code.Path.StartsWith("gravel-"));

    /// <summary>
    /// Where the floor would go if the cellar were dug under this patch, and what has to come off first; null when it can't. As the land
    /// lies it must be nearly flat with no trees on it; prepared, it may be uneven and wooded (decision 618).
    /// </summary>
    private static (int level, int blocks, int trees)? Survey(ICoreServerAPI api, TownData town, Rect area, bool prepare, bool rock, Dictionary<string, int> turnedDown)
    {
        var ba = api.World.BlockAccessor;
        var finder = api.ModLoader.GetModSystem<VintageTownsModSystem>().Trees;
        (int level, int blocks, int trees)? No(string why) { if (prepare && rock) turnedDown[why] = turnedDown.GetValueOrDefault(why) + 1; return null; }
        var tops = new Dictionary<(int x, int z), int>();
        int trees = 0;
        for (int z = area.Z; z <= area.MaxZ; z++)
            for (int x = area.X; x <= area.MaxX; x++)
            {
                if (ba.GetChunkAtBlockPos(new BlockPos(x, 1, z)) == null) return No("not loaded");
                int top = Ground(ba, x, z);
                tops[(x, z)] = top;
                var foot = new BlockPos(x, top + 1, z);
                if (ba.GetBlock(foot, BlockLayersAccess.Fluid).Id != 0) return No("water on it");
                if (!SiteWork.IsTrunk(ba.GetBlock(foot))) continue;
                if (!prepare || finder?.GetTree(town, foot, false, out _) == null) return No("a tree that may not be felled");
                trees++;
            }
        int level = tops.Values.Min(), blocks = tops.Values.Sum(t => t - level);
        if (tops.Values.Max() - level > (prepare ? PrepSpread : 2)) return No("too uneven");
        for (int z = area.Z; z <= area.MaxZ; z++)
            for (int x = area.X; x <= area.MaxX; x++)
            {
                for (int y = level + 1; y <= tops[(x, z)]; y++)
                {
                    var above = ba.GetBlock(new BlockPos(x, y, z));
                    if (!Natural(above) && !RoadWork.Clearable(above)) return No("something built on it");
                }
                bool wall = x == area.X || x == area.MaxX || z == area.Z || z == area.MaxZ;
                for (int y = level - Cellar.Depth - 1; y <= level; y++)
                {
                    var p = new BlockPos(x, y, z);
                    var b = ba.GetBlock(p);
                    if (ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0 || b.Id == 0) return No("water or a hollow under it");
                    bool dug = !wall && y >= level - Cellar.Depth;   // the room, and the ground left over it
                    bool sand = b.Code.Path.StartsWith("sand-"), stone = rock && b.Code.Path.StartsWith("rock-");
                    if (dug && (sand || !(RoadWork.Paveable(b) || stone))) return No(sand ? "sand where the room goes" : "neither soil nor rock where the room goes");
                }
            }
        // As it lies, the hatch must be at the room's own ground level, or there is nowhere flush for the trapdoor
        if (!prepare && tops[(area.X + 1, area.Z + 1)] != level) return null;
        return (level, blocks, trees);
    }

    /// <summary>Whether the food building, which goes over the cellar and on past it, would have room one way or another.</summary>
    private static bool RoomBeside(IBlockAccessor ba, Rect under, int level, List<Rect> taken)
    {
        int more = Design.Food.Along - Design.Food.Across, w = Design.Food.Along, d = Design.Food.Across;
        foreach (var o in new[] { new Rect(under.X, under.Z, w, d), new Rect(under.X - more, under.Z, w, d),
                                  new Rect(under.X, under.Z, d, w), new Rect(under.X, under.Z - more, d, w) })
        {
            if (taken.Any(t => t.Overlaps(o, 1))) continue;
            bool flat = true;
            for (int z = o.Z; flat && z <= o.MaxZ; z++)
                for (int x = o.X; flat && x <= o.MaxX; x++)
                {
                    if (under.Contains(x, z)) continue;   // made ready with the cellar
                    int top = Ground(ba, x, z);
                    flat = System.Math.Abs(top - level) <= 2 && ba.GetBlock(new BlockPos(x, top + 1, z), BlockLayersAccess.Fluid).Id == 0;
                }
            if (flat) return true;
        }
        return false;
    }

    /// <summary>
    /// Chooses the ground for the cellar: a free lot, nearest the square first, with soil (or failing that rock) where the room goes and space for the food
    /// building over it. Where none will do as it lies, one is picked to be levelled and cleared, and failing that free ground outside
    /// the planned lots (decision 618).
    /// </summary>
    public static string Stake(ICoreServerAPI api, TownData town)
    {
        if (town.Cellar is { } had) return $"{town.Name} already has a cellar at {had}. {Describe(api, town)}";
        if (town.Layout is not { Valid: true } data) return $"{town.Name} has no planned layout. Plan the town layout first.";
        if (foundNone.TryGetValue(town.Id, out var last) && api.World.ElapsedMilliseconds - last < LookAgainMs) return NoGround;
        var layout = TownLayout.FromData(data);
        var ba = api.World.BlockAccessor;
        var taken = town.Built.Append(town.Site).Where(b => b != null)
            .Select(b => new Rect(b!.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth)).ToList();
        taken.AddRange(layout.RoadArms);
        taken.Add(layout.Square);

        var turnedDown = new Dictionary<string, int>();
        string? Take(Rect area, bool prepare, bool rock, List<Rect> keepOff)
        {
            if (noRoom.Contains((town.Id, area.X + 1, area.Z + 1)) || Survey(api, town, area, prepare, rock, turnedDown) is not { } found) return null;
            if (!CanWalkTo(api, town, area))
            {
                if (prepare && rock) turnedDown["nobody can walk there"] = turnedDown.GetValueOrDefault("nobody can walk there") + 1;
                return null;
            }
            if (!RoomBeside(ba, area, found.level, keepOff))
            {
                if (prepare && rock) turnedDown["no room for the food building"] = turnedDown.GetValueOrDefault("no room for the food building") + 1;
                return null;
            }
            town.Cellar = new BlockCoord(area.X + 1, found.level, area.Z + 1);
            foundNone.Remove(town.Id);
            api.Logger.Notification("[VintageTowns] {0}: cellar chosen with its hatch at {1}", town.Name, town.Cellar);
            string first = found.blocks + found.trees == 0 ? "" : $" First they clear {found.trees} tree trunk(s) and take off {found.blocks} block(s) of ground.";
            if (first != "") api.Logger.Notification("[VintageTowns] {0}: making ground ready for the cellar at {1}: {2} tree trunk(s), {3} block(s) of ground", town.Name, town.Cellar, found.trees, found.blocks);
            return $"{town.Name} will dig its cellar under {area}, hatch at {town.Cellar}.{first} Diggers do the work: they need 2 ladders and a hay block in storage (or sticks and dry grass to make them).";
        }

        var lots = layout.Lots.OrderBy(l => Math.Abs(l.Area.MidX - layout.Square.MidX) + Math.Abs(l.Area.MidZ - layout.Square.MidZ))
            .Where(l => l.Area.Width >= Cellar.Outline && l.Area.Depth >= Cellar.Outline)
            .Select(l => new Rect(l.Area.MidX - Cellar.Outline / 2, l.Area.MidZ - Cellar.Outline / 2, Cellar.Outline, Cellar.Outline))
            .Where(a => !taken.Concat(Membership.Lots(town)).Any(t => t.Overlaps(a, 1))).ToList();
        // Soil wherever there is any; only then into rock, which the town digs out with no pick (decision 620)
        foreach (bool rock in new[] { false, true })
        {
            foreach (bool prepare in new[] { false, true })
                foreach (var area in lots)
                    if (Take(area, prepare, rock, taken) is { } said) return said;

            if (api.ModLoader.GetModSystem<VintageTownsModSystem>().Areas is { } areas)
            {
                string? said = null;
                areas.CellarPatch(town, (area, keepOff) => (said = Take(area, true, rock, keepOff)) != null);
                if (said != null) return said;
            }
        }
        foundNone[town.Id] = api.World.ElapsedMilliseconds;
        api.Logger.Notification("[VintageTowns] {0}: no cellar ground; patches turned down for: {1}", town.Name,
            string.Join(", ", turnedDown.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value}")));
        return NoGround;
    }

    public static string Describe(ICoreServerAPI api, TownData town)
    {
        if (town.Cellar == null) return "No cellar.";
        var (stage, pos) = Next(api.World.BlockAccessor, town);
        var room = api.ModLoader.GetModSystem<RoomRegistry>().GetRoomForPosition(new BlockPos(town.Cellar.Value.X + 2, town.Cellar.Value.Y - 1, town.Cellar.Value.Z + 2));
        int stored = Containers(api.World.BlockAccessor, town).Count();
        return $"Cellar at {town.Cellar}: " + (stage == Stage.Done ? "finished" : stage == Stage.Dig ? "being dug"
            : !Supplied(api, town, stage) ? $"waiting for {(stage == Stage.Ladder ? "ladders" : stage == Stage.Trapdoor ? "a hay block" : "a chest, basket or fired storage vessel")}" : "being fitted out")
            + $", {stored} container(s), " + (room is { ExitCount: 0, IsSmallRoom: true } ? "sealed and cool." : "not sealed yet.");
    }
}
