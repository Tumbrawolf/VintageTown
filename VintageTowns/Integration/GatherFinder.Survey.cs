using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// What there is to gather round a town. The land is looked over a chunk column at a time, a few each half second: near ground
/// often, far ground now and then. A town that is short of food, sticks or room looks much further out (decision 538).
/// </summary>
public partial class GatherFinder
{
    private const int Chunk = 32, PerColumn = 8, ColumnsATime = 6;
    private const long NearAgainMs = 2 * 60_000, FarAgainMs = 10 * 60_000, FarHeldMs = 30 * 60_000, RoundAgainMs = 20_000;

    private sealed record Column(long AtMs, List<(GatherKind kind, BlockPos pos)> Spots, List<BlockPos> Reeds);
    private sealed record Round(long AtMs, int Reach, List<(GatherKind, BlockPos)> Spots, List<BlockPos> Reeds);

    private readonly Dictionary<(int x, int z), Column> columns = new();
    private readonly Dictionary<string, Round> rounds = new();
    private readonly Dictionary<string, long> farUntil = new();
    private readonly Dictionary<int, GatherKind?> kinds = new();   // asked once a block type: the land is large

    /// <summary>How far the town looks just now. Once it has been short it keeps looking far for a while.</summary>
    public void SetReach(TownData town, int far)
    {
        long now = api.World.ElapsedMilliseconds;
        if (town.Rallying || SticksHeld(town) < Bootstrap.SticksWanted || ChestMaker.StoreShort(api.World, town)) farUntil[town.Id] = now + FarHeldMs;
        town.SupplyReach = farUntil.TryGetValue(town.Id, out var until) && until > now ? Math.Max(Bootstrap.Ring, far) : Bootstrap.Ring;
    }

    /// <summary>Looks over a few more columns of the town's land, the nearest that are due.</summary>
    public void Survey(TownData town)
    {
        if (town.Npcs.Count == 0) return;
        long now = api.World.ElapsedMilliseconds;
        int done = 0;
        foreach (var (x, z) in ColumnsWithin(town))
        {
            bool near = Math.Max(Math.Abs(x * Chunk + 16 - town.Center.X), Math.Abs(z * Chunk + 16 - town.Center.Z)) <= Bootstrap.Ring + 16;
            if (columns.TryGetValue((x, z), out var old) && now - old.AtMs < (near ? NearAgainMs : FarAgainMs)) continue;
            if (Look(x, z, town.Center.Y, now) is not { } column) continue;   // not loaded yet
            columns[(x, z)] = column;
            if (++done >= ColumnsATime) return;
        }
    }

    private IEnumerable<(int x, int z)> ColumnsWithin(TownData town)
    {
        var at = town.Center;
        int reach = town.SupplyReach;
        var all = new List<(int x, int z)>();
        for (int x = Math.Max(0, (at.X - reach) / Chunk); x <= (at.X + reach) / Chunk; x++)
            for (int z = Math.Max(0, (at.Z - reach) / Chunk); z <= (at.Z + reach) / Chunk; z++)
                all.Add((x, z));
        return all.OrderBy(c => Math.Abs(c.x * Chunk + 16 - at.X) + Math.Abs(c.z * Chunk + 16 - at.Z));
    }

    private Column? Look(int cx, int cz, int townY, long now)
    {
        var ba = api.World.BlockAccessor;
        int x0 = cx * Chunk, z0 = cz * Chunk;
        if (ba.GetChunkAtBlockPos(new BlockPos(x0 + 16, townY, z0 + 16)) == null) return null;

        int low = int.MaxValue, high = 0;
        for (int x = x0; x < x0 + Chunk; x += 4)
            for (int z = z0; z < z0 + Chunk; z += 4)
            {
                int h = ba.GetTerrainMapheightAt(new BlockPos(x, townY, z));
                low = Math.Min(low, h);
                high = Math.Max(high, h);
            }

        var spots = new List<(GatherKind, BlockPos)>();
        var reeds = new List<BlockPos>();
        var count = new Dictionary<GatherKind, int>();
        var branches = new HashSet<(int, int)>();
        ba.WalkBlocks(new BlockPos(x0, Math.Max(1, low - 6), z0), new BlockPos(x0 + Chunk - 1, high + 24, z0 + Chunk - 1),
            (block, x, y, z) =>
            {
                if (block.Id == 0) return;
                if (!kinds.TryGetValue(block.Id, out var kind)) kinds[block.Id] = kind = Kind(block);
                if (kind is not { } k) return;
                var path = block.Code.Path;
                if (k == GatherKind.Reeds && reeds.Count < PerColumn && (path.StartsWith("tallplant-coopersreed-") || path.StartsWith("tallplant-papyrus-")))
                    reeds.Add(new BlockPos(x, y, z));
                if (count.GetValueOrDefault(k) >= PerColumn) return;
                var pos = new BlockPos(x, y, z);
                // Crops on farmland are somebody's field; a branch only counts if it can be reached from the ground
                if (k == GatherKind.WildCrop && ba.GetBlock(pos.DownCopy()) is BlockFarmland) return;
                if (k == GatherKind.Branch && (branches.Contains((x, z)) || StandUnder(ba, pos) == null || !branches.Add((x, z)))) return;
                count[k] = count.GetValueOrDefault(k) + 1;
                spots.Add((k, pos));
            });
        return new Column(now, spots, reeds);
    }

    /// <summary>Everything found within the town's reach, off all it has planned or built.</summary>
    private Round Around(TownData town)
    {
        long now = api.World.ElapsedMilliseconds;
        if (rounds.TryGetValue(town.Id, out var c) && now - c.AtMs < RoundAgainMs && c.Reach == town.SupplyReach) return c;
        var keepOff = town.Built.Append(town.Site).Where(b => b != null).Select(b => new Core.Layout.Rect(b!.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth)).ToList();
        foreach (var job in new[] { WorkAreas.Farm, WorkAreas.Digging, WorkAreas.Storage })
            keepOff.AddRange(WorkAreas.Pair(town.Markers, job).areas.Select(a => new Core.Layout.Rect(a.MinX, a.MinZ, a.Width, a.Depth)));
        keepOff.AddRange(town.PitStores.Concat(town.PitFields).Concat(town.PitReeds).Select(p => new Core.Layout.Rect(p.MinX, p.MinZ, p.MaxX - p.MinX + 1, p.MaxZ - p.MinZ + 1)));
        if (town.Layout is { Valid: true } data)
        {
            var layout = Core.Layout.TownLayout.FromData(data);
            keepOff.Add(layout.Square);
            keepOff.AddRange(layout.RoadArms);
        }
        bool Within(BlockPos p) => Math.Max(Math.Abs(p.X - town.Center.X), Math.Abs(p.Z - town.Center.Z)) <= town.SupplyReach;
        var surveyed = ColumnsWithin(town).Where(columns.ContainsKey).Select(k => columns[k]).ToList();
        var round = new Round(now, town.SupplyReach,
            surveyed.SelectMany(s => s.Spots).Where(s => Within(s.pos) && !keepOff.Any(r => r.Contains(s.pos.X, s.pos.Z))).Select(s => (s.kind, s.pos)).ToList(),
            surveyed.SelectMany(s => s.Reeds).Where(Within).ToList());
        rounds[town.Id] = round;
        return round;
    }

    private List<(GatherKind, BlockPos)> RingSpots(TownData town) => Around(town).Spots;

    /// <summary>Cattails and papyrus within the town's reach.</summary>
    public List<BlockPos> ReedsNear(TownData town) => Around(town).Reeds;

    /// <summary>Sticks the town has, stored or in someone's bag.</summary>
    private int SticksHeld(TownData town)
    {
        static bool Stick(ItemStack? s) => s?.Collectible?.Code?.Path == "stick";
        int held = 0;
        foreach (var at in town.Holdings)
            if (TownStorage.Inventory(api.World, at) is { } inv)
                held += inv.Where(s => Stick(s.Itemstack)).Sum(s => s.StackSize);
        return held + api.World.LoadedEntities.Values.OfType<EntityTownsperson>()
            .Where(e => e.TownId == town.Id && e.Alive && e.Carry != null)
            .Sum(e => e.Carry!.Where(s => Stick(s.Itemstack)).Sum(s => s.StackSize));
    }

    /// <summary>Sticks on the ground within reach; those caught up in leaves are out of it.</summary>
    private IEnumerable<EntityItem> LyingSticks(TownData town) =>
        api.World.GetEntitiesAround(new Vec3d(town.Center.X, town.Center.Y, town.Center.Z), town.SupplyReach, 40,
                e => e is EntityItem { Alive: true } i && i.Itemstack?.Collectible?.Code?.Path == "stick")
            .OfType<EntityItem>()
            .Where(e => api.World.BlockAccessor.GetBlock(e.Pos.AsBlockPos.DownCopy()).BlockMaterial != EnumBlockMaterial.Leaves);

    /// <summary>What there is within reach of the town, for the log.</summary>
    public string Describe(TownData town)
    {
        var spots = RingSpots(town).GroupBy(s => s.Item1).OrderBy(g => g.Key).Select(g => $"{g.Count()} {g.Key}");
        return $"within {town.SupplyReach}: {string.Join(", ", spots)}; {ReedsNear(town).Count} reeds; {LyingSticks(town).Count()} stick pile(s) lying";
    }
}
