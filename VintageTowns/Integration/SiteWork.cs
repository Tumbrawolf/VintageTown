using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>One column still to be levelled and floored: the floor block's position, the ground there now, and the packed earth it takes.</summary>
public record FloorCell(BlockPos Pos, int Ground, int Earth);

/// <summary>
/// The work on a staked site (decision 409): which columns still have to be levelled and floored, who the town's builder is, and doing one
/// column. Progress is never counted: the real blocks are compared with the floor each time, so damage and reloads sort themselves out.
/// </summary>
public class SiteWork
{
    private const int Clear = 3, Search = 6;
    private const long RescanMs = 5_000, ReserveMs = 30_000;

    private readonly ICoreServerAPI api;
    private readonly Reservations reservations;
    private readonly Dictionary<string, (long at, List<FloorCell> cells, int blocked, int total)> cache = new();

    public SiteWork(ICoreServerAPI api, Reservations reservations)
    {
        this.api = api;
        this.reservations = reservations;
    }

    private static string KeyOf(BlockPos p) => $"site:{p.X},{p.Z}";
    public void Invalidate(TownData town) => cache.Remove(town.Id);

    private static bool IsStake(Block b) => b.Code is { Domain: "vintagetowns", Path: "workmarker-building" };
    private static bool IsFloor(Block b) => b.Code is { Domain: "game", Path: "packeddirt" };
    private static bool Soil(Block b) => RoadWork.Paveable(b) || IsFloor(b);

    private static Rect AreaOf(BuildSiteData s) => new(s.Area.X, s.Area.Z, s.Area.Width, s.Area.Depth);

    /// <summary>The top block of the ground in a column: the first one from above that is not air, a plant or a stake.</summary>
    private int? GroundAt(int x, int z, int near)
    {
        var ba = api.World.BlockAccessor;
        var p = new BlockPos(x, near, z);
        if (ba.GetChunkAtBlockPos(p) == null) return null;
        for (int y = near + Search; y >= near - Search; y--)
        {
            p.Y = y;
            var b = ba.GetBlock(p);
            if (!RoadWork.Clearable(b) && !IsStake(b)) return y;
        }
        return null;
    }

    /// <summary>The floor's height, fixed the first time it is needed.</summary>
    private int LevelOf(BuildSiteData site)
    {
        if (site.Level != 0) return site.Level;
        if (site.Stakes.Count == 0) return 0;
        int near = site.Stakes.Min(s => s.Y) - 1;
        var ground = FloorPlan.Cells(AreaOf(site)).Select(c => GroundAt(c.x, c.z, near)).ToList();
        if (ground.Any(g => g == null)) return 0;          // part of the site isn't loaded: decide later
        return site.Level = FloorPlan.Level(ground.Select(g => g!.Value).ToList());
    }

    /// <summary>What it takes to floor one column, or null when it can't be done (wet, built on, too high or low, rock).</summary>
    private FloorCell? Plan(int x, int z, int level, out bool done)
    {
        done = false;
        var ba = api.World.BlockAccessor;
        if (GroundAt(x, z, level) is not { } ground || Math.Abs(ground - level) > FloorPlan.MaxLevelling) return null;
        var p = new BlockPos(x, ground, z);
        for (int y = Math.Min(ground, level); y <= ground; y++)    // the ground, and everything to be cut, must be soil and dry
        {
            p.Y = y;
            if (!Soil(ba.GetBlock(p)) || ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0) return null;
        }
        p.Y = ground + 1;
        if (ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0) return null;

        var floor = new BlockPos(x, level, z);
        bool floored = ground >= level && IsFloor(ba.GetBlock(floor));
        bool clear = true;
        for (int i = 1; i <= Clear; i++)
        {
            var b = ba.GetBlock(floor.UpCopy(i));
            if (b.Id != 0 && !IsStake(b)) clear = false;
        }
        done = floored && ground == level && clear;
        return new FloorCell(floor, ground, FloorPlan.Earth(ground, level, floored));
    }

    public (List<FloorCell> cells, int blocked, int total) Remaining(TownData town)
    {
        if (town.Site is not { } site) return (new(), 0, 0);
        long now = api.World.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && now - c.at < RescanMs) return (c.cells, c.blocked, c.total);
        var cells = new List<FloorCell>();
        int blocked = 0, total = 0, level = LevelOf(site);
        if (level != 0)
            foreach (var (x, z) in FloorPlan.Cells(AreaOf(site)))
            {
                total++;
                var cell = Plan(x, z, level, out bool done);
                if (cell == null) blocked++;
                else if (!done) cells.Add(cell);
            }
        cache[town.Id] = (now, cells, blocked, total);
        return (cells, blocked, total);
    }

    public bool HasWork(TownData town) => town.Site != null && Remaining(town).cells.Count > 0;

    /// <summary>Packed earth the floor still takes.</summary>
    public int EarthNeeded(TownData town) => Remaining(town).cells.Sum(c => c.Earth);

    /// <summary>
    /// Whether this person is the town's builder now. While the site has work one person is appointed: somebody whose job the player has not
    /// pinned, a digger first, then a woodcutter, a gatherer and a farmer.
    /// </summary>
    public bool IsBuilder(TownData town, NpcData npc)
    {
        if (town.Site is not { } site || !HasWork(town)) return false;
        if (!town.Npcs.Any(n => n.Id == site.BuilderId))
            site.BuilderId = town.Npcs.OrderBy(n => n.JobPinned ? 1 : 0)
                .ThenBy(n => n.Job == Jobs.Digger ? 0 : n.Job == Jobs.Woodcutter ? 1 : n.Job == Jobs.Gatherer ? 2 : 3)
                .FirstOrDefault()?.Id ?? "";
        return site.BuilderId == npc.Id;
    }

    /// <summary>The nearest free column that takes no more earth than given, reserved for this builder.</summary>
    public FloorCell? Next(TownData town, string owner, Vec3d from, int earthHave)
    {
        long now = api.World.ElapsedMilliseconds;
        var cell = Remaining(town).cells
            .Where(c => c.Earth <= earthHave && !reservations.IsTakenByOther(KeyOf(c.Pos), owner, now))
            .OrderBy(c => from.SquareDistanceTo(c.Pos.X + 0.5, c.Pos.Y, c.Pos.Z + 0.5))
            .FirstOrDefault();
        if (cell != null) reservations.TryReserve(KeyOf(cell.Pos), owner, now, ReserveMs);
        return cell;
    }

    public void Release(FloorCell cell, string owner) => reservations.Release(KeyOf(cell.Pos), owner);

    /// <summary>Cuts or fills one column to the floor's height, lays packed earth and clears what stands on it. False when it can't be done now.</summary>
    public bool Lay(TownData town, FloorCell wanted, IReadOnlyList<ItemSlot> earth, List<ItemStack> dug, System.Func<BlockPos, ItemStack[]> dropsOf)
    {
        if (town.Site is not { } site) return false;
        var ba = api.World.BlockAccessor;
        var cell = Plan(wanted.Pos.X, wanted.Pos.Z, wanted.Pos.Y, out bool done);   // look again: the ground may have changed
        Invalidate(town);
        if (cell == null || done) return false;
        if (earth.Sum(s => s.Empty ? 0 : s.StackSize) < cell.Earth) return false;
        var packed = api.World.GetBlock(new AssetLocation("game:packeddirt"));
        if (packed == null) return false;
        int level = cell.Pos.Y;

        var p = cell.Pos.Copy();
        for (int y = cell.Ground; y > level; y--)          // cut
        {
            p.Y = y;
            dug.AddRange(dropsOf(p));
            ba.SetBlock(0, p);
        }
        if (cell.Earth > 0)
            for (int y = Math.Min(cell.Ground + 1, level); y <= level; y++)
            {
                p.Y = y;
                if (ba.GetBlock(p).Id != 0 && !RoadWork.Clearable(ba.GetBlock(p))) dug.AddRange(dropsOf(p));
                ba.SetBlock(packed.BlockId, p);
            }

        int stake = site.Stakes.FindIndex(s => s.X == cell.Pos.X && s.Z == cell.Pos.Z);
        for (int i = 1; i <= Clear; i++)
        {
            p.Y = level + i;
            if (ba.GetBlock(p).Id != 0) ba.SetBlock(0, p);
        }
        if (stake >= 0 && api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-building")) is { } marker)
        {
            // A corner stake stays, standing on the new floor
            var old = site.Stakes[stake];
            var was = new BlockPos(old.X, old.Y, old.Z);
            if (old.Y != level + 1 && IsStake(ba.GetBlock(was))) ba.SetBlock(0, was);
            p.Y = level + 1;
            ba.SetBlock(marker.BlockId, p);
            site.Stakes[stake] = new BlockCoord(p.X, p.Y, p.Z);
        }

        int left = cell.Earth;
        foreach (var slot in earth)
        {
            if (left == 0) break;
            if (slot.Empty) continue;
            int take = Math.Min(left, slot.StackSize);
            slot.TakeOut(take);
            slot.MarkDirty();
            left -= take;
        }
        return true;
    }

    public string Describe(TownData town)
    {
        if (town.Site is not { } site) return "";
        var (cells, blocked, total) = Remaining(town);
        string who = town.Npcs.FirstOrDefault(n => n.Id == site.BuilderId)?.Name ?? "nobody yet";
        return $"Floor: {total - cells.Count - blocked} of {total} columns done, {cells.Count} to do ({cells.Sum(c => c.Earth)} packed earth), "
            + $"{blocked} left alone (rock, water, a trunk or too steep). Builder: {(cells.Count > 0 ? who : "not needed")}.";
    }
}
