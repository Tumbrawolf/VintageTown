using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Townspeople drop what the town has no use for (decision 535), and a full chest is cleared of plant litter. With a storehouse
/// that has room, everything is kept instead.
/// </summary>
public static class Discards
{
    private const int StorehouseSpare = 6;

    /// <summary>Whether the town can do nothing with this.</summary>
    public static bool NoUse(IWorldAccessor world, TownData town, ItemStack? stack)
    {
        if (stack?.Collectible?.Code is not { Domain: "game" } code) return false;   // another mod's goods are left alone
        if (stack.Collectible.Tool != null || TownFood.Satiety(world, stack, null) > 0) return false;
        return !GoodsInUse.HasUse(code.Path, town.PitReeds.Count > 0);
    }

    /// <summary>Whether a built storehouse has free slots to keep odds and ends in.</summary>
    public static bool StorehouseRoom(IWorldAccessor world, TownData town)
    {
        if (town.Standing().FirstOrDefault(s => s.Building == Core.Building.Design.Shed.Key) is not { } shed) return false;
        var area = shed.Area;
        return town.Storage.Where(c => c.X >= area.X && c.X < area.X + area.Width && c.Z >= area.Z && c.Z < area.Z + area.Depth)
            .Sum(c => TownStorage.Inventory(world, c)?.Count(s => s.Empty) ?? 0) >= StorehouseSpare;
    }

    /// <summary>What the town's chests and stacks hold, by code path.</summary>
    public static Dictionary<string, int> Held(IWorldAccessor world, TownData town)
    {
        var held = new Dictionary<string, int>();
        foreach (var at in town.Holdings)
            if (TownStorage.Inventory(world, at) is { } inv)
                foreach (var s in inv)
                    if (s.Itemstack?.Collectible?.Code is { Domain: "game" } code) held[code.Path] = held.GetValueOrDefault(code.Path) + s.StackSize;
        return held;
    }

    /// <summary>Clears what is beyond the town's limits out of its chests once they are nearly full (decision 575).</summary>
    private static void ClearSurplus(ICoreServerAPI api, TownData town)
    {
        var world = api.World;
        var chests = town.Storage.Where(c => !CellarWork.Inside(town, c)).Select(c => (at: c, inv: TownStorage.Inventory(world, c))).ToList();
        if (chests.Any(c => c.inv == null) || chests.Sum(c => c.inv!.Count(s => s.Empty)) > Bootstrap.SlotsForFood + 2) return;
        var held = Held(world, town);
        foreach (var (at, inv) in chests)
            foreach (var slot in inv!.Where(s => !s.Empty).ToList())
            {
                // What was dug is kept however much there is (decision 593)
                if (slot.Itemstack!.Collectible.Code is not { Domain: "game" } code || Core.Spoil.Dug(code.Path)) continue;
                int over = Math.Min(Stockpile.Over(held, code.Path), slot.StackSize);
                if (over <= 0) continue;
                var stack = slot.TakeOut(over);
                slot.MarkDirty();
                held[code.Path] -= over;
                api.Logger.Notification("[VintageTowns] {0}: cleared {1} {2} out of a nearly full store, having enough", town.Name, over, code.Path);
                world.SpawnItemEntity(stack, new Vec3d(at.X + 0.5, at.Y + 1.1, at.Z + 0.5));
            }
    }

    public static void Run(ICoreServerAPI api, TownData town)
    {
        var world = api.World;
        if (StorehouseRoom(world, town)) return;

        foreach (var who in world.LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id && e.Alive && e.Carry != null).ToList())
        {
            bool dropped = false;
            foreach (var slot in who.Carry!.Where(s => !s.Empty).ToList())
            {
                if (!NoUse(world, town, slot.Itemstack)) continue;
                if (CellarWork.StoreRare(world, town, slot)) { slot.MarkDirty(); dropped = true; continue; }   // kept below (decision 627)
                var stack = slot.TakeOutWhole();
                slot.MarkDirty();
                api.Logger.Notification("[VintageTowns] {0} dropped {1} {2}: the town has no use for it", who.GetName(), stack.StackSize, stack.Collectible.Code.Path);
                world.SpawnItemEntity(stack, who.Pos.XYZ);
                dropped = true;
            }
            if (dropped) who.SaveCarry();
        }

        ClearSurplus(api, town);
        if (!ChestMaker.StoreShort(world, town)) return;
        foreach (var at in town.Storage.ToList())
        {
            if (TownStorage.Inventory(world, at) is not { } inv) continue;
            foreach (var slot in inv.Where(s => !s.Empty).ToList())
            {
                if (slot.Itemstack!.Collectible.Code is not { Domain: "game" } code || !GoodsInUse.IsLitter(code.Path) || !NoUse(world, town, slot.Itemstack)) continue;
                var stack = slot.TakeOutWhole();
                slot.MarkDirty();
                api.Logger.Notification("[VintageTowns] {0}: threw {1} {2} out of a full chest", town.Name, stack.StackSize, code.Path);
                world.SpawnItemEntity(stack, new Vec3d(at.X + 0.5, at.Y + 1.1, at.Z + 0.5));
            }
        }
    }
}
