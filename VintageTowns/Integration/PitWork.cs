using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// Puts a used-up dig pit to use (decision 449). A pit is used up when nothing more can be dug from it (soil gone, or rock or water). Its
/// digging markers come up, so the town picks a new place to dig, and the bottom becomes a field or a store.
/// </summary>
public static class PitWork
{
    private const long LookMs = 60_000;

    /// <summary>As far down as a pit is looked through; soil does not go this far.</summary>
    private const int Deepest = 48;
    private static readonly Dictionary<string, long> looked = new();

    public static void Run(IWorldAccessor world, TownData town, DigFinder digging, FieldPlanner? fields = null)
    {
        long now = world.ElapsedMilliseconds;
        if (looked.TryGetValue(town.Id, out long last) && now - last < LookMs) return;
        looked[town.Id] = now;
        var ba = world.BlockAccessor;
        Repair(world, town);
        TakeUpLadders(world, town);
        Remember(world, town);
        Rest(world, town, fields);
        Reeds(world, town);
        Restore(world, town);
        TrimFences(world, town);
        List<(DigColumn col, int floorY)>? left = null;

        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Digging).areas)
        {
            // The ground before digging. Markers can end up down in the hole, so the land round the pit has a say (decision 461)
            int surface = Math.Max(Math.Min(area.CornerA.Y, area.CornerB.Y) - 1,
                Rim(ba, area.MinX, area.MinZ, area.MaxX, area.MaxZ) ?? 0);
            var floors = new List<BlockPos>();
            int dug = 0, columns = 0;
            bool loaded = true;
            for (int x = area.MinX; x <= area.MaxX && loaded; x++)
                for (int z = area.MinZ; z <= area.MaxZ && loaded; z++)
                {
                    if (ba.GetChunkAtBlockPos(new BlockPos(x, surface, z)) == null) { loaded = false; break; }
                    var p = new BlockPos(x, surface + 1, z);
                    while (p.Y > surface - Deepest && !Ground(ba.GetBlock(p))) p.Y--;
                    floors.Add(p);
                    columns++;
                    if (p.Y < surface) dug++;
                }
            if (!loaded) continue;
            left ??= digging.Columns(town, true);
            if (left.Any(c => area.Contains(c.col.X, c.col.Z))) continue;
            if (PitPlan.Barely(dug, columns, town.PitDigs.TryGetValue(PitPlan.Key(area.MinX, area.MinZ), out int digs) ? digs : null))
            {
                // Barely started, so there is nothing to reuse. The planner's own pit is given up, so that it looks for other ground;
                // one a player marked is theirs to move.
                if (!area.Planned || area.Posts) continue;
                world.Logger.Notification("[VintageTowns] {0}: the dig pit at {1} cannot be dug ({2}); looking for other ground", town.Name, area, digging.WhyNot(area));
                town.Refused.Add(area.CornerA);
                RemovePit(ba, town, area);
                TownRegistry.Record(town, world.Calendar.TotalDays, "The dig pit cannot be dug any further; the town is looking for other ground.");
                continue;
            }

            int floor = floors.GroupBy(p => p.Y).OrderByDescending(g => g.Count()).First().Key;
            double soil = floors.Count(p => ba.GetBlock(p).Code?.Path.StartsWith("soil-") == true) / (double)columns;
            var use = PitPlan.Choose(area.Width, area.Depth, soil, StorageShort(world, town) && town.PitStores.Count == 0);
            RemovePit(ba, town, area);

            // A deep enough pit pens the town's animals, before anything else (decision 623)
            if (town.Pen == null && area.Width >= Husbandry.PenSide && area.Depth >= Husbandry.PenSide && floors.Max(p => p.Y) <= surface - Husbandry.PitDeep
                && !(StorageShort(world, town) && town.PitStores.Count == 0))
            {
                town.Pen = new PenData { MinX = area.MinX, MinZ = area.MinZ, MaxX = area.MaxX, MaxZ = area.MaxZ, FloorY = floor, InPit = true };
                world.Logger.Notification("[VintageTowns] {0} will pen animals in the old pit at {1}, {2}, {3}", town.Name, area.MinX, floor, area.MinZ);
            }
            else if (use == PitUse.Farm)
            {
                town.PitFields.Add(new PitStoreData { MinX = area.MinX, MinZ = area.MinZ, MaxX = area.MaxX, MaxZ = area.MaxZ, RimY = surface, FloorY = floor });
                int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
                town.Markers.Add(new WorkMarker { Job = WorkAreas.Farm, Pos = new BlockCoord(area.MinX, floor + 1, area.MinZ), Area = id });
                town.Markers.Add(new WorkMarker { Job = WorkAreas.Farm, Pos = new BlockCoord(area.MaxX, floor + 1, area.MaxZ), Area = id });
            }
            else
            {
                town.PitStores.Add(new PitStoreData { MinX = area.MinX, MinZ = area.MinZ, MaxX = area.MaxX, MaxZ = area.MaxZ, RimY = surface, FloorY = floor });
                MarkQuarters(town, town.PitStores[^1]);
            }
            string what = use == PitUse.Farm ? "a field in the bottom" : "a store, to be roofed over";
            TownRegistry.Record(town, world.Calendar.TotalDays, $"The dig pit is worked out and is now {what}.");
            world.Logger.Notification("[VintageTowns] {0}: the dig pit at {1} is used up; made into {2} ({3})", town.Name, area, what, digging.WhyNot(area));
        }
    }

    /// <summary>Takes a digging area off the town, with any marker posts it has.</summary>
    private static void RemovePit(IBlockAccessor ba, TownData town, WorkArea area)
    {
        foreach (var corner in new[] { area.CornerA, area.CornerB })
        {
            var at = new BlockPos(corner.X, corner.Y, corner.Z);
            if (ba.GetBlock(at).Code?.Path == "workmarker-digging") ba.SetBlock(0, at);
        }
        town.Markers.RemoveAll(m => m.Job == WorkAreas.Digging && (m.Pos.Equals(area.CornerA) || m.Pos.Equals(area.CornerB)));
        town.PitDigs.Remove(PitPlan.Key(area.MinX, area.MinZ));
    }

    /// <summary>The store's four areas, a quarter each, a block in from the sides so the ladders stay clear.</summary>
    private static void MarkQuarters(TownData town, PitStoreData pit)
    {
        int midX = (pit.MinX + pit.MaxX) / 2, midZ = (pit.MinZ + pit.MaxZ) / 2, y = pit.FloorY + 1;
        foreach (var (goods, x1, z1, x2, z2) in new[]
        {
            ("firewood", pit.MinX + 1, pit.MinZ + 1, midX, midZ), ("sticks", midX + 1, pit.MinZ + 1, pit.MaxX - 1, midZ),
            ("stones", pit.MinX + 1, midZ + 1, midX, pit.MaxZ - 1), ("planks", midX + 1, midZ + 1, pit.MaxX - 1, pit.MaxZ - 1),
        })
        {
            if (x2 < x1 || z2 < z1) continue;
            // An area already on this ground, the town's or a player's, stands
            if (WorkAreas.Pair(town.Markers, WorkAreas.Storage).areas.Any(a => a.MinX <= x2 && a.MaxX >= x1 && a.MinZ <= z2 && a.MaxZ >= z1)) continue;
            var first = new BlockCoord(x1, y, z1);
            town.Refused.Remove(first);
            ShedWork.MarkStore(town, first, new BlockCoord(x2, y, z2), goods);
        }
    }

    /// <summary>An old pit stays in use (decision 490): a field or store area taken off one is marked again.</summary>
    public static void Restore(IWorldAccessor world, TownData town)
    {
        foreach (var pit in town.PitStores)
            if (!pit.Capped && !UnderLid(world.BlockAccessor, pit)) MarkQuarters(town, pit);
        foreach (var pit in town.PitFields)
        {
            // Nothing is marked under a lid: nobody could get to it
            if (pit.Capped || UnderLid(world.BlockAccessor, pit)) continue;
            if (WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas.Any(a => a.MinX <= pit.MaxX && a.MaxX >= pit.MinX && a.MinZ <= pit.MaxZ && a.MaxZ >= pit.MinZ)) continue;
            int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
            var near = new BlockCoord(pit.MinX, pit.FloorY + 1, pit.MinZ);
            var far = new BlockCoord(pit.MaxX, pit.FloorY + 1, pit.MaxZ);
            town.Refused.Remove(near);
            town.Markers.Add(new WorkMarker { Job = WorkAreas.Farm, Pos = near, Area = id });
            town.Markers.Add(new WorkMarker { Job = WorkAreas.Farm, Pos = far, Area = id });
        }
    }

    /// <summary>
    /// One old pit is made a cattail bed (decision 518) once the town can carry water: one that stands as a store with nothing in
    /// it, or a field with nothing growing. Its floor inside a walkway is then filled a source at a time by the farmers.
    /// </summary>
    private static void Reeds(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        if (town.PitReeds.Count == 0 && WaterWork.HasVessels(world, town) && WaterWork.Source(world, town) != null)
        {
            bool Wide(PitStoreData p) => p.MaxX - p.MinX + 1 >= ReedFarm.MinSide && p.MaxZ - p.MinZ + 1 >= ReedFarm.MinSide && !p.Lidded
                // Open to the sky: nothing grows under a store's hay roof
                && LidPlaces(p).All(c => ba.GetChunkAtBlockPos(c) != null && !RoadWork.IsHay(new ItemStack(ba.GetBlock(c))));
            bool Inside(PitStoreData p, BlockCoord c) => c.X >= p.MinX && c.X <= p.MaxX && c.Z >= p.MinZ && c.Z <= p.MaxZ && c.Y < p.RimY;
            var spare = town.PitStores.FirstOrDefault(p => Wide(p) && !town.Storage.Any(c => Inside(p, c)) && !town.Stacks.Any(c => Inside(p, c)))
                ?? town.PitFields.FirstOrDefault(p => Wide(p) && !LidPlaces(p).Any(c => ba.GetBlockEntity(new BlockPos(c.X, p.FloorY, c.Z)) is Vintagestory.GameContent.BlockEntityFarmland f && f.GetCrop() != null));
            if (spare != null)
            {
                town.PitStores.Remove(spare);
                town.PitFields.Remove(spare);
                spare.Capped = false;
                spare.IdleSince = 0;
                town.PitReeds.Add(spare);
                foreach (var job in new[] { WorkAreas.Farm, WorkAreas.Storage })
                    foreach (var a in WorkAreas.Pair(town.Markers, job).areas.Where(a => a.MinX <= spare.MaxX && a.MaxX >= spare.MinX && a.MinZ <= spare.MaxZ && a.MaxZ >= spare.MinZ).ToList())
                        town.Markers.RemoveAll(m => m.Job == job && (m.Pos.Equals(a.CornerA) || m.Pos.Equals(a.CornerB)));
                // Gatherers cut there like anywhere else they are sent
                int id = town.Markers.Count == 0 ? 1 : town.Markers.Max(m => m.Area) + 1;
                town.Markers.Add(new WorkMarker { Job = WorkAreas.Gathering, Pos = new BlockCoord(spare.MinX, spare.FloorY + 1, spare.MinZ), Area = id });
                town.Markers.Add(new WorkMarker { Job = WorkAreas.Gathering, Pos = new BlockCoord(spare.MaxX, spare.FloorY + 1, spare.MaxZ), Area = id });
                TownRegistry.Record(town, world.Calendar.TotalDays, "An old dig pit is being flooded to grow cattails.");
                world.Logger.Notification("[VintageTowns] {0}: a cattail bed in the old pit at {1}, {2} to {3}, {4}", town.Name, spare.MinX, spare.MinZ, spare.MaxX, spare.MaxZ);
            }
        }
        // Water still to be poured goes on the list the farmers work through
        foreach (var pit in town.PitReeds)
            foreach (var (x, z) in ReedFarm.Cells(pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ))
            {
                var at = new BlockPos(x, pit.FloorY, z);
                if (ba.GetChunkAtBlockPos(at) == null || !WaterWork.CanPour(ba, at)) continue;
                var spot = new BlockCoord(x, pit.FloorY, z);
                if (!town.WaterSpots.Contains(spot) && ba.GetBlock(at, BlockLayersAccess.Solid) is var b && b.BlockMaterial != EnumBlockMaterial.Plant) town.WaterSpots.Add(spot);
            }
    }

    private static IEnumerable<BlockPos> LidPlaces(PitStoreData pit)
    {
        for (int x = pit.MinX; x <= pit.MaxX; x++)
            for (int z = pit.MinZ; z <= pit.MaxZ; z++) yield return new BlockPos(x, pit.RimY, z);
    }

    private static bool UnderLid(IBlockAccessor ba, PitStoreData pit) => pit.Lidded && LidPlaces(pit).Any(p => RoadWork.IsLid(ba.GetBlock(p)));

    /// <summary>
    /// Which old pits stand unused and are to be lidded, and which are wanted again (decision 510). A pit about to be lidded loses
    /// its field or store marks, so nobody is sent to work under the dirt.
    /// </summary>
    private static void Rest(IWorldAccessor world, TownData town, FieldPlanner? fields)
    {
        var ba = world.BlockAccessor;
        if (town.PitStores.Count + town.PitFields.Count == 0) return;
        double today = world.Calendar.TotalDays;
        int slots = 0, free = 0;
        foreach (var at in town.Storage)
            if (TownStorage.Inventory(world, at) is { } inv)
                foreach (var s in inv) { slots++; if (s.Empty) free++; }
        bool Inside(PitStoreData p, BlockCoord c) => c.X >= p.MinX && c.X <= p.MaxX && c.Z >= p.MinZ && c.Z <= p.MaxZ && c.Y < p.RimY;

        foreach (var pit in town.PitStores)
        {
            if (LidPlaces(pit).Any(p => ba.GetChunkAtBlockPos(p) == null)) continue;
            // In use: any chest down there, or anything stacked there
            bool used = town.Storage.Any(c => Inside(pit, c)) || town.Stacks.Any(c => Inside(pit, c));
            // Wanted again when the stores run short; only lidded while they have plenty of room
            bool needed = slots > 0 && free * 5 < slots * (pit.Capped ? 1 : 2);
            PitPlan.Idle(pit, used, needed, today);
        }

        int growing = 0, wanted = Core.Layout.AreaPlanner.PlotsWanted(town.Mouths);
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas)
            for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                    if (ba.GetBlockEntity(new BlockPos(x, FieldPlanner.SurfaceY(area), z)) is Vintagestory.GameContent.BlockEntityFarmland f && f.GetCrop() is { } standing
                        && fields?.IsOther(standing.Variant["type"]) != true) growing++;
        bool winter = world.Calendar.GetSeason(new BlockPos(town.Center.X, town.Center.Y, town.Center.Z)) == EnumSeason.Winter;
        foreach (var pit in town.PitFields)
        {
            if (LidPlaces(pit).Any(p => ba.GetChunkAtBlockPos(p) == null)) continue;
            bool used = LidPlaces(pit).Any(p => ba.GetBlockEntity(new BlockPos(p.X, pit.FloorY, p.Z)) is Vintagestory.GameContent.BlockEntityFarmland f && f.GetCrop() != null);
            // In winter no field is wanted; otherwise open again only when well short, so the lid does not come and go
            bool needed = !winter && growing < (pit.Capped ? wanted * 3 / 4 : wanted);
            PitPlan.Idle(pit, used, needed, today);
        }

        foreach (var (pit, job) in town.PitStores.Select(p => (p, WorkAreas.Storage)).Concat(town.PitFields.Select(p => (p, WorkAreas.Farm))))
        {
            if (pit.Lidded && !LidPlaces(pit).Any(p => ba.GetChunkAtBlockPos(p) == null || RoadWork.IsLid(ba.GetBlock(p)))) pit.Lidded = false;
            if (!pit.Capped) continue;
            foreach (var a in WorkAreas.Pair(town.Markers, job).areas.Where(a => a.MinX <= pit.MaxX && a.MaxX >= pit.MinX && a.MinZ <= pit.MaxZ && a.MaxZ >= pit.MinZ).ToList())
                town.Markers.RemoveAll(m => m.Job == job && (m.Pos.Equals(a.CornerA) || m.Pos.Equals(a.CornerB)));
        }
    }

    /// <summary>Someone is down in the pit, so it is not closed over them.</summary>
    public static bool Occupied(IWorldAccessor world, PitStoreData pit) => world.GetEntitiesAround(
        new Vec3d((pit.MinX + pit.MaxX + 1) / 2.0, pit.RimY, (pit.MinZ + pit.MaxZ + 1) / 2.0),
        Math.Max(pit.MaxX - pit.MinX, pit.MaxZ - pit.MinZ) + 2, Deepest, e => e is EntityAgent { Alive: true })
        .Any(e => e.Pos.X >= pit.MinX && e.Pos.X <= pit.MaxX + 1 && e.Pos.Z >= pit.MinZ && e.Pos.Z <= pit.MaxZ + 1 && e.Pos.Y < pit.RimY);

    /// <summary>Fields down in a hole that have no record yet are pits made before records were kept, or dug by hand.</summary>
    private static void Remember(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        foreach (var a in WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas)
        {
            if (town.PitFields.Any(p => p.MinX == a.MinX && p.MinZ == a.MinZ && p.MaxX == a.MaxX && p.MaxZ == a.MaxZ)) continue;
            int floor = Math.Min(a.CornerA.Y, a.CornerB.Y) - 1;
            if (Rim(ba, a.MinX, a.MinZ, a.MaxX, a.MaxZ) is { } rim && rim >= floor + 2)
                town.PitFields.Add(new PitStoreData { MinX = a.MinX, MinZ = a.MinZ, MaxX = a.MaxX, MaxZ = a.MaxZ, RimY = rim, FloorY = floor });
        }
    }

    /// <summary>The ground level just outside an area; null when any of it is not loaded.</summary>
    public static int? Rim(IBlockAccessor ba, int minX, int minZ, int maxX, int maxZ)
    {
        var around = new List<int>();
        // Right beside the area only: a pit's fence stands further out and its ground may be built up
        for (int x = minX - 1; x <= maxX + 1; x++)
            for (int z = minZ - 1; z <= maxZ + 1; z++)
            {
                if (x >= minX && x <= maxX && z >= minZ && z <= maxZ) continue;
                if (GroundAt(ba, x, z) is not { } y) return null;
                around.Add(y);
            }
        return PitPlan.Rim(around);
    }

    /// <summary>The top of the ground in a column, under any fence, torch or plant.</summary>
    public static int? GroundAt(IBlockAccessor ba, int x, int z)
    {
        var p = new BlockPos(x, 1, z);
        if (ba.GetChunkAtBlockPos(p) == null) return null;
        p.Y = ba.GetTerrainMapheightAt(p);
        while (p.Y > 1 && !Ground(ba.GetBlock(p))) p.Y--;
        return Top(ba, p);
    }

    /// <summary>A store whose cover height was taken from markers down in the hole: the hay comes up off its floor.</summary>
    private static void Repair(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        foreach (var pit in town.PitStores)
        {
            if (Rim(ba, pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ) is not { } rim || rim < pit.RimY + 2) continue;
            int taken = 0;
            for (int x = pit.MinX; x <= pit.MaxX; x++)
                for (int z = pit.MinZ; z <= pit.MaxZ; z++)
                {
                    var p = new BlockPos(x, pit.RimY, z);
                    var block = ba.GetBlock(p);
                    if (block.Id == 0 || !RoadWork.IsHay(new ItemStack(block))) continue;
                    var goods = new DummySlot(new ItemStack(block));
                    foreach (var at in town.Holdings)
                    {
                        if (TownStorage.Inventory(world, at) is not { } inv) continue;
                        foreach (var slot in inv)
                            if (!goods.Empty && goods.TryPutInto(world, slot, 1) > 0) slot.MarkDirty();
                        if (goods.Empty) break;
                    }
                    if (!goods.Empty) continue;   // no room anywhere: it stays where it is
                    ba.SetBlock(0, p);
                    taken++;
                }
            world.Logger.Notification("[VintageTowns] {0}: a pit cover was at {1}, the ground round it is {2}; {3} hay block(s) taken back", town.Name, pit.RimY, rim, taken);
            pit.RimY = rim;
        }
    }

    /// <summary>
    /// The diggers' ladders left under a pit's cover come out (decision 478) and go back to storage, so the cover can close. A
    /// room two or more deep keeps one, the middle one, or whatever is stored down there could not be reached.
    /// </summary>
    private static void TakeUpLadders(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        foreach (var pit in town.PitStores.Concat(town.PitFields.Where(p => p.Capped)))
        {
            if (pit.Capped && Occupied(world, pit)) continue;   // whoever is down there needs the way up
            var shafts = new List<(int x, int z, int bottom)>();
            for (int x = pit.MinX; x <= pit.MaxX; x++)
                for (int z = pit.MinZ; z <= pit.MaxZ; z++)
                {
                    if (ba.GetChunkAtBlockPos(new BlockPos(x, pit.RimY, z)) == null) continue;
                    for (int y = pit.RimY - Deepest; y <= pit.RimY; y++)
                        if (DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(x, y, z)))) { shafts.Add((x, z, y)); break; }
                }
            // The one kept is the one that reaches lowest
            if (pit.RimY - pit.FloorY >= 2 && shafts.Count > 0) shafts.Remove(shafts.OrderBy(s => s.bottom).First());
            int taken = 0;
            foreach (var (x, z, bottom) in shafts)
                for (int y = bottom; y <= pit.RimY; y++)
                {
                    var p = new BlockPos(x, y, z);
                    var block = ba.GetBlock(p);
                    if (!DigFinder.IsLadderBlock(block)) continue;
                    var drop = block.GetDrops(world, p, null)?.FirstOrDefault();
                    if (drop == null || !PutAway(world, town, drop)) continue;   // no room anywhere: it stays up
                    ba.SetBlock(0, p);
                    taken++;
                }
            if (taken > 0) world.Logger.Notification("[VintageTowns] {0}: took up {1} ladder(s) from under a pit cover", town.Name, taken);
        }
    }

    /// <summary>
    /// Fences standing where earth has to go, or higher than two, come down and go back to storage (decision 492).
    /// </summary>
    private static void TrimFences(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        int taken = 0;
        var lines = PitFence.Lines(ba, town);
        // The inner ring some pit fields were given by mistake comes down (decision 503)
        var wanted = lines.SelectMany(l => l).Select(c => (c.Ground.X, c.Ground.Z)).ToHashSet();
        foreach (var pit in town.PitFields)
            foreach (var (x, z, _, _) in PitPlan.Fence(pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ, town.Center.X, town.Center.Z, 1))
            {
                if (wanted.Contains((x, z)) || GroundAt(ba, x, z) is not { } ground) continue;
                for (int y = ground + 1; y <= ground + 3; y++)
                {
                    var p = new BlockPos(x, y, z);
                    var block = ba.GetBlock(p);
                    if (block.Code?.Path.StartsWith("roughhewnfence") != true) continue;
                    if (block.GetDrops(world, p, null)?.FirstOrDefault() is not { } drop || !PutAway(world, town, drop)) continue;
                    ba.SetBlock(0, p);
                    taken++;
                }
            }
        foreach (var line in lines)
            foreach (var c in line)
                // At a door only an old gate comes out of the doorway, and anything above the fence over it
                for (int up = c.Door ? 1 : c.Fill > 0 ? 1 : c.Gate ? 2 : 3; up <= 10; up++)
                {
                    var p = c.Ground.UpCopy(up);
                    var block = ba.GetBlock(p);
                    if (block.Code?.Path.StartsWith("roughhewnfence") != true) continue;
                    if (c.Door && !block.Code.Path.StartsWith("roughhewnfencegate") && p.Y <= c.Level + 2) continue;
                    if (block.GetDrops(world, p, null)?.FirstOrDefault() is not { } drop || !PutAway(world, town, drop)) continue;
                    ba.SetBlock(0, p);
                    taken++;
                }
        if (taken > 0) world.Logger.Notification("[VintageTowns] {0}: took down {1} fence piece(s) to level the line", town.Name, taken);
    }

    private static bool PutAway(IWorldAccessor world, TownData town, ItemStack stack)
    {
        var goods = new DummySlot(stack);
        foreach (var at in town.Holdings)
        {
            if (TownStorage.Inventory(world, at) is not { } inv) continue;
            foreach (var slot in inv)
                if (!goods.Empty && goods.TryPutInto(world, slot, goods.StackSize) > 0) slot.MarkDirty();
            if (goods.Empty) break;
        }
        return goods.Empty;
    }

    /// <summary>
    /// Up through anything heaped on the ground since the land was made: the game's terrain height does not move when a block is
    /// placed, so without this the town cannot see its own banks.
    /// </summary>
    public static int Top(IBlockAccessor ba, BlockPos from)
    {
        var p = from.Copy();
        for (p.Y++; Ground(ba.GetBlock(p)); p.Y++) { }
        return p.Y - 1;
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
