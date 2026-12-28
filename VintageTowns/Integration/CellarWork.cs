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
using VintageTowns.Core.Layout;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Digging and fitting out the town's cellar (decision 427), and what is stored in it. It is all done from the hatch: townspeople
/// dig, hang the ladder, set the trapdoor and hand goods in and out from above, so nobody is ever down there to be shut in.
/// </summary>
public static class CellarWork
{
    public enum Stage { Done, Dig, Ladder, Trapdoor, Container }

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

    /// <summary>The next thing to do, and where. Done when there is no cellar, or its land is not loaded.</summary>
    public static (Stage stage, BlockPos pos) Next(IBlockAccessor ba, TownData town)
    {
        var none = (Stage.Done, new BlockPos(0, 0, 0));
        if (town.Cellar is not { } k || ba.GetChunkAtBlockPos(new BlockPos(k.X, k.Y, k.Z)) == null) return none;
        BlockPos At((int x, int y, int z) c) => new(c.x, c.y, c.z);
        bool InTheWay(Block b) => b.Id != 0 && !DigFinder.IsLadderBlock(b) && b.EntityClass == null;

        foreach (var c in Cellar.Hatch(k.X, k.Y, k.Z))
            if (InTheWay(ba.GetBlock(At(c))) && !(c.y == k.Y && IsCover(ba.GetBlock(At(c))))) return (Stage.Dig, At(c));
        for (int y = k.Y - Cellar.Depth; y < k.Y; y++)
            if (!DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(k.X, y, k.Z)))) return (Stage.Ladder, new BlockPos(k.X, y, k.Z));
        if (!town.CellarOpen && !IsCover(ba.GetBlock(new BlockPos(k.X, k.Y, k.Z)))) return (Stage.Trapdoor, new BlockPos(k.X, k.Y, k.Z));
        foreach (var c in Cellar.Room(k.X, k.Y, k.Z))
            if (InTheWay(ba.GetBlock(At(c)))) return (Stage.Dig, At(c));
        if (Containers(ba, town).Count() < Cellar.Containers)
            foreach (var c in Cellar.Spots(k.X, k.Y, k.Z))
                if (ba.GetBlock(At(c)).Id == 0) return (Stage.Container, At(c));
        return none;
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
            dug.AddRange(dropsOf(pos));
            ba.SetBlock(0, pos);
            var above = pos.UpCopy();
            if (ba.GetBlock(above).Id != 0 && RoadWork.Clearable(ba.GetBlock(above))) ba.SetBlock(0, above);
            return true;
        }
        var slot = goods.FirstOrDefault(s => !s.Empty);
        if (slot == null) return false;
        if (stage == Stage.Ladder)
        {
            if (api.ModLoader.GetModSystem<VintageTownsModSystem>().Digging?.PlaceLadder(pos, 0, slot.Itemstack) != true) return false;   // on the north wall
        }
        else
        {
            ba.SetBlock(slot.Itemstack.Block.BlockId, pos, slot.Itemstack);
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
        // The hatch is in the north-west corner of the room, so the row that would hold it starts one along
        var (x1, z1, x2, z2) = faces switch
        {
            Facing.South => (r.X + 2, r.Z + 1, r.MaxX - 1, r.Z + 1),
            Facing.North => (r.X + 1, r.MaxZ - 1, r.MaxX - 1, r.MaxZ - 1),
            Facing.East => (r.X + 1, r.Z + 2, r.X + 1, r.MaxZ - 1),
            _ => (r.MaxX - 1, r.Z + 1, r.MaxX - 1, r.MaxZ - 1),
        };
        var first = new BlockCoord(x1, b.Level + 1, z1);
        if (town.Refused.Contains(first) || town.Markers.Any(m => m.Job == WorkAreas.Storage && m.Pos.Equals(first))) return;
        if (api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(r.MidX, b.Level, r.MidZ)) == null) return;
        if (b == town.Site && api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.HasWork(town) != false) return;
        int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
        town.Markers.Add(new WorkMarker { Job = WorkAreas.Storage, Pos = first, Area = id, Planned = true, Goods = "firewood" });
        town.Markers.Add(new WorkMarker { Job = WorkAreas.Storage, Pos = new BlockCoord(x2, b.Level + 1, z2), Area = id, Planned = true, Goods = "firewood" });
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

    /// <summary>
    /// Chooses the ground for the cellar: the free lot nearest the square with soil all the way down, nothing wet and a whole block
    /// of ground over the room.
    /// </summary>
    public static string Stake(ICoreServerAPI api, TownData town)
    {
        if (town.Cellar is { } had) return $"{town.Name} already has a cellar at {had}. {Describe(api, town)}";
        if (town.Layout is not { Valid: true } data) return $"{town.Name} has no planned layout. Plan the town layout first.";
        var layout = TownLayout.FromData(data);
        var ba = api.World.BlockAccessor;
        var taken = town.Built.Append(town.Site).Where(b => b != null)
            .Select(b => new Rect(b!.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth)).ToList();
        foreach (var lot in layout.Lots.OrderBy(l => Math.Abs(l.Area.MidX - layout.Square.MidX) + Math.Abs(l.Area.MidZ - layout.Square.MidZ)))
        {
            if (lot.Area.Width < Cellar.Outline || lot.Area.Depth < Cellar.Outline) continue;
            var area = new Rect(lot.Area.MidX - Cellar.Outline / 2, lot.Area.MidZ - Cellar.Outline / 2, Cellar.Outline, Cellar.Outline);
            if (taken.Any(t => t.Overlaps(area, 1))) continue;
            if (Fits(ba, area) is not { } level) continue;
            town.Cellar = new BlockCoord(area.X + 1, level, area.Z + 1);
            return $"{town.Name} will dig its cellar under {area}, hatch at {town.Cellar}. Diggers do the work: they need 2 ladders and a hay block in storage (or sticks and dry grass to make them).";
        }
        return "No free lot has the ground for a cellar (dry soil, fairly level, no trees).";
    }

    private static int? Fits(IBlockAccessor ba, Rect area)
    {
        var tops = new List<int>();
        for (int z = area.Z; z <= area.MaxZ; z++)
            for (int x = area.X; x <= area.MaxX; x++)
            {
                var p = new BlockPos(x, 1, z);
                if (ba.GetChunkAtBlockPos(p) == null) return null;
                p.Y = ba.GetTerrainMapheightAt(p);
                if (ba.GetBlock(p).Code?.Path.StartsWith("log") == true) return null;
                tops.Add(p.Y);
            }
        int level = tops.Min();
        if (tops.Max() - level > 2) return null;
        bool Soil(Block b) => RoadWork.Paveable(b) && !b.Code.Path.StartsWith("sand-");
        for (int z = area.Z; z <= area.MaxZ; z++)
            for (int x = area.X; x <= area.MaxX; x++)
                for (int y = level - Cellar.Depth - 1; y <= level; y++)
                {
                    var p = new BlockPos(x, y, z);
                    var b = ba.GetBlock(p);
                    bool wall = x == area.X || x == area.MaxX || z == area.Z || z == area.MaxZ;
                    if (ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0 || b.Id == 0) return null;
                    bool dug = !wall && y >= level - Cellar.Depth;   // the room, and the ground left over it
                    if (dug && !Soil(b)) return null;
                }
        // The hatch must be at the room's own ground level, or there is nowhere flush for the trapdoor
        var hatch = new BlockPos(area.X + 1, 1, area.Z + 1);
        return ba.GetTerrainMapheightAt(hatch) == level ? level : null;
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
