using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Puts a used-up dig pit to use (decision 449). A pit is used up when nothing more can be dug from it down to the depth limit. Its
/// digging markers come up, so the town picks a new place to dig, and the bottom becomes a field or a store.
/// </summary>
public static class PitWork
{
    private const long LookMs = 60_000;
    private static readonly Dictionary<string, long> looked = new();

    public static void Run(IWorldAccessor world, TownData town, DigFinder digging)
    {
        long now = world.ElapsedMilliseconds;
        if (looked.TryGetValue(town.Id, out long last) && now - last < LookMs) return;
        looked[town.Id] = now;
        var ba = world.BlockAccessor;
        List<(DigColumn col, int floorY)>? left = null;

        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas)
        {
            int surface = Math.Min(area.CornerA.Y, area.CornerB.Y) - 1;   // the ground before digging; markers stand on it
            var floors = new List<BlockPos>();
            int dug = 0, columns = 0;
            bool loaded = true;
            for (int x = area.MinX; x <= area.MaxX && loaded; x++)
                for (int z = area.MinZ; z <= area.MaxZ && loaded; z++)
                {
                    if (ba.GetChunkAtBlockPos(new BlockPos(x, surface, z)) == null) { loaded = false; break; }
                    var p = new BlockPos(x, surface + 1, z);
                    while (p.Y > surface - Digging.MaxDepth && !Ground(ba.GetBlock(p))) p.Y--;
                    floors.Add(p);
                    columns++;
                    if (p.Y < surface) dug++;
                }
            if (!loaded || dug * 2 < columns) continue;   // barely started: nothing to reuse yet
            left ??= digging.Columns(town, true);
            if (left.Any(c => area.Contains(c.col.X, c.col.Z))) continue;

            int floor = floors.GroupBy(p => p.Y).OrderByDescending(g => g.Count()).First().Key;
            double soil = floors.Count(p => ba.GetBlock(p).Code?.Path.StartsWith("soil-") == true) / (double)columns;
            var use = PitPlan.Choose(area.Width, area.Depth, soil, StorageShort(world, town) && town.PitStores.Count == 0);
            foreach (var corner in new[] { area.CornerA, area.CornerB })
            {
                var at = new BlockPos(corner.X, corner.Y, corner.Z);
                if (ba.GetBlock(at).Code?.Path == "workmarker-digging") ba.SetBlock(0, at);
            }
            town.Markers.RemoveAll(m => m.Job == WorkAreas.Digging && (m.Pos.Equals(area.CornerA) || m.Pos.Equals(area.CornerB)));

            if (use == PitUse.Farm)
            {
                int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
                town.Markers.Add(new WorkMarker { Job = WorkAreas.Farm, Pos = new BlockCoord(area.MinX, floor + 1, area.MinZ), Area = id });
                town.Markers.Add(new WorkMarker { Job = WorkAreas.Farm, Pos = new BlockCoord(area.MaxX, floor + 1, area.MaxZ), Area = id });
            }
            else
            {
                town.PitStores.Add(new PitStoreData { MinX = area.MinX, MinZ = area.MinZ, MaxX = area.MaxX, MaxZ = area.MaxZ, RimY = surface, FloorY = floor });
                int midX = (area.MinX + area.MaxX) / 2, midZ = (area.MinZ + area.MaxZ) / 2, y = floor + 1;
                // A quarter each, a block in from the sides so the ladders stay clear
                foreach (var (goods, x1, z1, x2, z2) in new[]
                {
                    ("firewood", area.MinX + 1, area.MinZ + 1, midX, midZ), ("sticks", midX + 1, area.MinZ + 1, area.MaxX - 1, midZ),
                    ("stones", area.MinX + 1, midZ + 1, midX, area.MaxZ - 1), ("planks", midX + 1, midZ + 1, area.MaxX - 1, area.MaxZ - 1),
                })
                    if (x2 >= x1 && z2 >= z1) ShedWork.MarkStore(town, new BlockCoord(x1, y, z1), new BlockCoord(x2, y, z2), goods);
            }
            string what = use == PitUse.Farm ? "a field in the bottom" : "a store, to be roofed over";
            TownRegistry.Record(town, world.Calendar.TotalDays, $"The dig pit is worked out and is now {what}.");
            world.Logger.Notification("[VintageTowns] {0}: the dig pit at {1} is used up; made into {2}", town.Name, area, what);
        }
    }

    private static bool Ground(Block b) => b.Id != 0 && b.BlockMaterial is EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel
        or EnumBlockMaterial.Sand or EnumBlockMaterial.Stone or EnumBlockMaterial.Ore;

    /// <summary>Fewer than one chest slot in five is free.</summary>
    private static bool StorageShort(IWorldAccessor world, TownData town)
    {
        int slots = 0, free = 0;
        foreach (var at in town.Storage)
            if (TownStorage.Inventory(world, at) is { } inv)
                foreach (var s in inv) { slots++; if (s.Empty) free++; }
        return slots > 0 && free * 5 < slots;
    }
}
