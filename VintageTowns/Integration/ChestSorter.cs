using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Townspeople tidying the town's chests (decision 430). One person at one chest sorts every town chest within a few blocks of
/// it. The cellar's containers are a group of their own, so nothing moves between below ground and above.
/// </summary>
public static class ChestSorter
{
    private const int Across = 6, UpDown = 3;
    /// <summary>Places where nothing could be moved after all are left alone for a while.</summary>
    private static readonly Dictionary<BlockCoord, long> shunned = new();

    /// <summary>The day each chest was last gone through.</summary>
    private static readonly Dictionary<BlockCoord, int> tidied = new();

    /// <summary>
    /// A townsperson has just put goods in a chest: once a day, the chests round it are sorted while the lid is open.
    /// </summary>
    public static void OnDelivery(IWorldAccessor world, TownData town, BlockCoord chest)
    {
        if (ShedSort.InShed(town, chest)) RackWork.Hang(world, town, chest);   // spare tools go on the racks (decision 635)
        int today = (int)world.Calendar.TotalDays;
        if (tidied.TryGetValue(chest, out int day) && day == today) return;
        foreach (var c in Around(town, chest)) tidied[c] = today;
        Report(world, town, Sort(world, town, chest));
    }

    /// <summary>Sorts every town chest at once (the menu button).</summary>
    public static int SortAll(IWorldAccessor world, TownData town)
    {
        int moved = 0;
        foreach (var chest in town.Storage.ToList()) moved += Sort(world, town, chest);
        Report(world, town, moved);
        return moved;
    }

    private static void Report(IWorldAccessor world, TownData town, int moved)
    {
        if (moved > 0) world.Logger.Notification("[VintageTowns] Chests of {0} tidied: {1} item(s) moved.", town.Name, moved);
    }

    private static List<BlockCoord> Around(TownData town, BlockCoord at)
    {
        bool below = CellarWork.Inside(town, at);
        string house = HouseStores.HouseOf(town, at);   // a work building's chest is tidied apart from the rest
        return town.Storage.Where(c => CellarWork.Inside(town, c) == below && HouseStores.HouseOf(town, c) == house && Math.Abs(c.X - at.X) <= Across && Math.Abs(c.Z - at.Z) <= Across
            && Math.Abs(c.Y - at.Y) <= UpDown).ToList();
    }

    private static (List<ChestSlot> slots, List<ItemSlot> real) Read(IWorldAccessor world, List<BlockCoord> chests)
    {
        var slots = new List<ChestSlot>();
        var real = new List<ItemSlot>();
        for (int c = 0; c < chests.Count; c++)
        {
            if (TownStorage.Inventory(world, chests[c]) is not { } inv) continue;
            int n = 0;
            foreach (var slot in inv)
            {
                var stack = slot.Itemstack;
                slots.Add(new ChestSlot(c, n++, stack?.Collectible.Code.ToString() ?? "", stack?.StackSize ?? 0, stack?.Collectible.MaxStackSize ?? 0));
                real.Add(slot);
            }
        }
        return (slots, real);
    }

    /// <summary>The tidying to be done among these chests, with the shed's chests kept to their kinds (decision 417).</summary>
    private static List<ChestMove> Moves(IWorldAccessor world, TownData town, List<BlockCoord> chests, List<ChestSlot> slots, List<ItemSlot> real)
    {
        var kinds = new Dictionary<int, string>();
        for (int c = 0; c < chests.Count; c++)
            if (ShedSort.InShed(town, chests[c]) && TownStorage.Inventory(world, chests[c]) is { } inv)
                kinds[c] = ShedSort.ChestKind(world, chests[c], inv);
        var byCode = new Dictionary<string, string>();
        for (int i = 0; i < slots.Count; i++)
            if (real[i].Itemstack is { } s) byCode[slots[i].Code] = ShedSort.KindOf(s);
        return ChestTidy.Plan(slots, kinds, code => byCode.GetValueOrDefault(code, GoodsKind.Other));
    }

    /// <summary>A chest to stand at where there is tidying to do, the nearest first; null when the chests are in order.</summary>
    public static BlockCoord? Next(IWorldAccessor world, TownData town, Vec3d from)
    {
        foreach (var chest in town.Storage.OrderBy(c => c.DistanceSq(from.X, from.Y, from.Z)))
        {
            if (shunned.TryGetValue(chest, out long until) && until > world.ElapsedMilliseconds) continue;
            var around = Around(town, chest);
            var (slots, real) = Read(world, around);
            // Only worth the walk if the game will let at least one of the moves happen
            if (Moves(world, town, around, slots, real).Any(m => !real[m.From].Empty && real[m.To].CanTakeFrom(real[m.From]))) return chest;
        }
        return null;
    }

    /// <summary>Sorts the chests round this one. Returns how many items moved.</summary>
    public static int Sort(IWorldAccessor world, TownData town, BlockCoord at)
    {
        var chests = Around(town, at);
        var (slots, real) = Read(world, chests);
        int moved = 0;
        foreach (var move in Moves(world, town, chests, slots, real))
        {
            var source = real[move.From];
            var target = real[move.To];
            if (source.Empty) continue;
            int n = source.TryPutInto(world, target, Math.Min(move.Count, source.StackSize));
            if (n <= 0) continue;
            moved += n;
            source.MarkDirty();
            target.MarkDirty();
        }
        if (moved == 0)
            foreach (var c in chests) shunned[c] = world.ElapsedMilliseconds + 10 * 60_000;   // the whole group, or the next chest along is tried
        return moved;
    }
}
