using Vintagestory.API.Common.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>One column still to be levelled and floored: the floor block's position, the ground there now, and the packed earth it takes.</summary>
public record FloorCell(BlockPos Pos, int Ground, int Earth);

/// <summary>
/// The work on a staked site (decision 409): which columns still have to be levelled and floored, who the town's builder is, and doing one
/// column. Progress is never counted: the real blocks are compared with the floor each time, so damage and reloads sort themselves out.
/// </summary>
public partial class SiteWork
{
    private const int Clear = 3, Search = Grounds.Foundation + 1;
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
    public void Invalidate(TownData town) { cache.Remove(town.Id); inTheWay.Remove(town.Id); shells.Remove(town.Id); tops.Remove(town.Id); }

    /// <summary>A trunk as it grew: never ground, and never built over or cleared away; it is felled first.</summary>
    internal static bool IsTrunk(Block b) => b.Code is { Domain: "game" } c
        && (c.Path.StartsWith("log-grown") || c.Path.StartsWith("log-resin") || c.Path.StartsWith("logsection-grown"));

    /// <summary>The woodcutting side, for the trees that stand where a building is to go.</summary>
    public TreeFinder? Trees { get; set; }
    private readonly Dictionary<string, (long at, List<BlockPos> bases)> inTheWay = new();

    /// <summary>
    /// The trees standing on the building's footprint or in its yard, by the foot of the trunk. Only trees the woodcutters may fell:
    /// grown ones, not on claimed land, not touching placed logs. One nobody could get to is left out for a while.
    /// </summary>
    public List<BlockPos> TreesInTheWay(TownData town)
    {
        if (town.Site is not { } site || Trees == null) return new();
        long now = api.World.ElapsedMilliseconds;
        if (inTheWay.TryGetValue(town.Id, out var c) && now - c.at < RescanMs) return c.bases;
        var found = new List<BlockPos>();
        var ba = api.World.BlockAccessor;
        int level = LevelOf(site), margin = Grounds.YardWidth + 1;
        var area = AreaOf(site);
        if (site.Cut is { } plot) area = new Rect(plot.X, plot.Z, plot.Width, plot.Depth);   // the whole of a mound plot is cleared
        if (site.Yard is { } y)   // and the yard with the building
        {
            int x = System.Math.Min(area.X, y.X), z = System.Math.Min(area.Z, y.Z);
            area = new Rect(x, z, System.Math.Max(area.MaxX, y.X + y.Width - 1) - x + 1, System.Math.Max(area.MaxZ, y.Z + y.Depth - 1) - z + 1);
        }
        if (level != 0)
            for (int z = area.Z - margin; z <= area.MaxZ + margin; z++)
                for (int x = area.X - margin; x <= area.MaxX + margin; x++)
                {
                    var p = new BlockPos(x, level, z);
                    if (ba.GetChunkAtBlockPos(p) == null) continue;
                    for (p.Y = level - Search; p.Y <= level + Search; p.Y++)
                    {
                        if (!IsTrunk(ba.GetBlock(p)) || !Soil(ba.GetBlock(p.DownCopy()))) continue;
                        if (!Trees.Shunned(p) && Trees.GetTree(town, p, false, out _) != null) found.Add(p.Copy());
                        break;
                    }
                }
        inTheWay[town.Id] = (now, found);
        return found;
    }

    private static bool IsStake(Block b) => b.Code is { Domain: "vintagetowns", Path: "workmarker-building" };
    private static bool IsFloor(Block b) => b.Code is { Domain: "game", Path: "packeddirt" };
    /// <summary>What the builder has put up: never counted as ground or cleared away.</summary>
    private static bool IsBuilt(Block b) => b.Code is { Domain: "game" } c
        && (c.Path.StartsWith("planks-") || c.Path.StartsWith("rammed-") || c.Path.StartsWith("cobblestone-") || Core.Brickwork.IsBrick(c.Path) || c.Path.StartsWith("door-") || c.Path.StartsWith("multiblock-")
            || c.Path.StartsWith("slantedroofing") || c.Path.StartsWith("bed-"));
    private static bool Stays(Block b) => IsStake(b) || IsBuilt(b);
    private static bool Soil(Block b) => RoadWork.Paveable(b) || IsFloor(b);

    private static Rect AreaOf(BuildSiteData s) => new(s.Area.X, s.Area.Z, s.Area.Width, s.Area.Depth);

    /// <summary>The yard the builders roof over, for a design that has one.</summary>
    private static Rect? CoveredYard(BuildSiteData s) =>
        Design.Of(s.Building).Covered && s.Yard is { } y ? new Rect(y.X, y.Z, y.Width, y.Depth) : null;

    /// <summary>The roofed rectangle a column belongs to: the building, or its covered yard.</summary>
    private static Rect RoofedAt(BuildSiteData s, int x, int z) => CoveredYard(s) is { } y && y.Contains(x, z) ? y : AreaOf(s);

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
            if (!RoadWork.Clearable(b) && !Stays(b) && !IsTrunk(b)) return y;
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
        if (GroundAt(x, z, level) is not { } ground || Math.Abs(ground - level) > Grounds.Foundation) return null;   // raised on a foundation, or cut in (decision 426)
        var p = new BlockPos(x, ground, z);
        for (int y = Math.Min(ground, level); y <= ground; y++)    // the ground, and everything to be cut, must be soil and dry
        {
            p.Y = y;
            if (!Soil(ba.GetBlock(p)) || ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0) return null;
        }
        p.Y = ground + 1;
        if (ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0) return null;
        for (int y = ground + 1; y <= Math.Max(ground, level) + Clear; y++)    // a trunk standing here waits for the axe
        {
            p.Y = y;
            if (IsTrunk(ba.GetBlock(p))) return null;
        }

        var floor = new BlockPos(x, level, z);
        bool floored = ground >= level && IsFloor(ba.GetBlock(floor));
        bool clear = true;
        for (int i = 1; i <= Clear; i++)
        {
            var b = ba.GetBlock(floor.UpCopy(i));
            if (b.Id != 0 && !Stays(b)) clear = false;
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
        var stairs = town.GreatCellar ? CellarWork.Great(town)?.Stairwell : null;   // left open in the longhouse floor
        if (level != 0)
            foreach (var (x, z) in FloorPlan.Cells(AreaOf(site)).Concat(CoveredYard(site) is { } covered ? FloorPlan.Cells(covered) : Enumerable.Empty<(int x, int z)>()))
            {
                if (town.Cellar is { } k && x == k.X && z == k.Z || town.HomeCellars.Any(h => h.X == x && h.Z == z)) continue;   // cellar hatches stay in the floor
                if (WaterBasins.IsBasin(town, x, level, z) || stairs?.Contains((x, z)) == true) continue;   // and the water basin, and the stairs
                total++;
                var cell = Plan(x, z, level, out bool done);
                if (cell == null) blocked++;
                else if (!done) cells.Add(cell);
            }
        // The rest of a plot with a mound on it is only cut down, no floor laid
        if (level != 0 && town.Site.Cut is { } mound)
        {
            var building = AreaOf(site);
            foreach (var (x, z) in FloorPlan.Cells(new Rect(mound.X, mound.Z, mound.Width, mound.Depth)))
            {
                if (building.Contains(x, z) || GroundAt(x, z, level) is not { } top || top <= level) continue;
                total++;
                var cell = Plan(x, z, level, out _);
                if (cell == null) blocked++;
                else cells.Add(cell with { Earth = 0 });
            }
        }
        cache[town.Id] = (now, cells, blocked, total);
        return (cells, blocked, total);
    }

    public bool HasWork(TownData town)
    {
        if (town.Site == null) return false;
        if (TreesInTheWay(town).Count > 0) return true;
        if (Remaining(town).cells.Count > 0) return true;
        var (walls, doors, built, _) = Shell(town);
        if (walls.Count > 0 || doors.Count > 0) return true;
        var (roof, beds) = Top(town);
        if (roof.Count > 0 || beds.Count > 0) return true;
        if (ScaffoldStanding(town).Count > 0) return true;
        if (built > 0) TakeUpStakes(town.Site);
        return false;
    }

    private readonly Dictionary<string, (long at, List<BlockPos> walls, List<(BlockPos pos, Facing outward)> doors, int built, int blocked)> shells = new();

    /// <summary>
    /// Everything of the site's walls, doors, roof and beds not yet standing, whether or not ground is still in the way of it: the
    /// floor takes that out first. For a town falling asleep (decision 667).
    /// </summary>
    public (List<BlockPos> walls, List<(BlockPos pos, Facing outward)> doors, List<(BlockPos pos, RoofCell cell)> roof, List<(BlockPos pos, BedSpot bed)> beds) Unbuilt(TownData town)
    {
        var walls = new List<BlockPos>();
        var doors = new List<(BlockPos, Facing)>();
        var roof = new List<(BlockPos, RoofCell)>();
        var beds = new List<(BlockPos, BedSpot)>();
        if (town.Site is not { } site || LevelOf(site) is not (var level and not 0)) return (walls, doors, roof, beds);
        var ba = api.World.BlockAccessor;
        bool Wants(BlockPos p) => ba.GetChunkAtBlockPos(p) != null && !IsBuilt(ba.GetBlock(p)) && ba.GetBlock(p, BlockLayersAccess.Fluid).Id == 0;
        var area = AreaOf(site);
        var design = Design.Of(site.Building);
        var walling = WallPlan.Walls(area, (Facing)site.Faces, design.Doors);
        if (CoveredYard(site) is { } yard) walling = walling.Concat(WallPlan.Posts(yard)).OrderBy(c => c.up);
        foreach (var (x, up, z) in walling)
            if (new BlockPos(x, level + up, z) is var p && Wants(p)) walls.Add(p);
        foreach (var (x, z, outward) in WallPlan.DoorsOf(area, (Facing)site.Faces)[..design.Doors])
            if (new BlockPos(x, level + 1, z) is var p && Wants(p)) doors.Add((p, outward));
        var roofing = RoofPlan.Roof(area, (Facing)site.Faces);
        if (CoveredYard(site) is { } under) roofing = roofing.Concat(RoofPlan.Roof(under, (Facing)site.Faces)).OrderBy(c => c.Up);
        foreach (var cell in roofing)
            if (new BlockPos(cell.X, level + cell.Up, cell.Z) is var p && Wants(p)) roof.Add((p, cell));
        foreach (var bed in RoofPlan.BedsIn(area, (Facing)site.Faces, design))
            if (new BlockPos(bed.X, level + 1, bed.Z) is var p && Wants(p)) beds.Add((p, bed));
        return (walls, doors, roof, beds);
    }

    /// <summary>The wall blocks (lowest first) and doors still to be put up, from what is really standing.</summary>
    public (List<BlockPos> walls, List<(BlockPos pos, Facing outward)> doors, int built, int blocked) Shell(TownData town)
    {
        var walls = new List<BlockPos>();
        var doors = new List<(BlockPos, Facing)>();
        if (town.Site is not { } site) return (walls, doors, 0, 0);
        long now = api.World.ElapsedMilliseconds;
        if (shells.TryGetValue(town.Id, out var c) && now - c.at < RescanMs) return (c.walls, c.doors, c.built, c.blocked);
        var ba = api.World.BlockAccessor;
        int built = 0, blocked = 0, level = LevelOf(site);
        MoveStakesOut(site);
        var area = AreaOf(site);
        if (level != 0)
        {
            var walling = WallPlan.Walls(area, (Facing)site.Faces, Design.Of(site.Building).Doors);
            if (CoveredYard(site) is { } yard) walling = walling.Concat(WallPlan.Posts(yard)).OrderBy(c => c.up);
            foreach (var (x, up, z) in walling)
            {
                var p = new BlockPos(x, level + up, z);
                if (ba.GetChunkAtBlockPos(p) == null) continue;
                var b = ba.GetBlock(p);
                if (IsBuilt(b)) built++;
                else if ((RoadWork.Clearable(b) || IsStake(b)) && ba.GetBlock(p, BlockLayersAccess.Fluid).Id == 0) walls.Add(p);
                else blocked++;
            }
            foreach (var (x, z, outward) in WallPlan.DoorsOf(area, (Facing)site.Faces)[..Design.Of(site.Building).Doors])
            {
                var p = new BlockPos(x, level + 1, z);
                if (ba.GetChunkAtBlockPos(p) == null) continue;
                var low = ba.GetBlock(p);
                if (low.Code?.Path.StartsWith("door-") == true) continue;
                if (RoadWork.Clearable(low) && RoadWork.Clearable(ba.GetBlock(p.UpCopy()))) doors.Add((p, outward));
                else blocked++;
            }
        }
        shells[town.Id] = (now, walls, doors, built, blocked);
        return (walls, doors, built, blocked);
    }

    private readonly Dictionary<string, (long at, List<(BlockPos pos, RoofCell cell)> roof, List<(BlockPos pos, BedSpot bed)> beds)> tops = new();

    /// <summary>The roof blocks (lowest first) and beds still to be put in, from what is really there.</summary>
    public (List<(BlockPos pos, RoofCell cell)> roof, List<(BlockPos pos, BedSpot bed)> beds) Top(TownData town)
    {
        var roof = new List<(BlockPos, RoofCell)>();
        var beds = new List<(BlockPos, BedSpot)>();
        if (town.Site is not { } site || LevelOf(site) is not (var level and not 0)) return (roof, beds);
        long now = api.World.ElapsedMilliseconds;
        if (tops.TryGetValue(town.Id, out var c) && now - c.at < RescanMs) return (c.roof, c.beds);
        var ba = api.World.BlockAccessor;
        bool Open(BlockPos p) => !IsBuilt(ba.GetBlock(p)) && RoadWork.Clearable(ba.GetBlock(p)) && ba.GetBlock(p, BlockLayersAccess.Fluid).Id == 0;
        var roofing = RoofPlan.Roof(AreaOf(site), (Facing)site.Faces);
        if (CoveredYard(site) is { } under) roofing = roofing.Concat(RoofPlan.Roof(under, (Facing)site.Faces)).OrderBy(c => c.Up);
        foreach (var cell in roofing)
        {
            var p = new BlockPos(cell.X, level + cell.Up, cell.Z);
            if (ba.GetChunkAtBlockPos(p) != null && Open(p)) roof.Add((p, cell));
        }
        foreach (var bed in RoofPlan.BedsIn(AreaOf(site), (Facing)site.Faces, Design.Of(site.Building)))
        {
            var p = new BlockPos(bed.X, level + 1, bed.Z);
            if (ba.GetChunkAtBlockPos(p) != null && Open(p) && Open(p.AddCopy(FacingOf(bed.Foot)))) beds.Add((p, bed));
        }
        tops[town.Id] = (now, roof, beds);
        return (roof, beds);
    }

    private static BlockFacing FacingOf(Facing f) => BlockFacing.FromCode(f.ToString().ToLowerInvariant());

    /// <summary>The next roof block of the lowest unfinished row, nearest first.</summary>
    public (BlockPos pos, RoofCell cell)? NextRoof(TownData town, string owner, Vec3d from)
    {
        var roof = Top(town).roof;
        if (roof.Count == 0) return null;
        long now = api.World.ElapsedMilliseconds;
        var slopes = roof.Where(r => !r.cell.Ridge).ToList();   // both slopes before the ridge
        var free = (slopes.Count > 0 ? slopes : roof).Where(r => !reservations.IsTakenByOther(WallKey(r.pos), owner, now)).ToList();
        var mine = Own(town, owner, free, r => r.pos);
        if (mine.Count == 0) return null;
        int layer = mine.Min(r => r.pos.Y);
        var next = mine.Where(r => r.pos.Y == layer && !Skipped(r.pos, now))
            .OrderBy(r => from.SquareDistanceTo(r.pos.X + 0.5, r.pos.Y, r.pos.Z + 0.5)).ToList();
        if (next.Count == 0) return null;
        reservations.TryReserve(WallKey(next[0].pos), owner, now, ReserveMs);
        return next[0];
    }

    /// <summary>Where to stand to work on a roof block: on the ground outside the nearer long wall.</summary>
    public BlockPos RoofStandBy(TownData town, BlockPos at)
    {
        var site = town.Site!;
        var area = RoofedAt(site, at.X, at.Z);
        var (x, z) = RoofPlan.StandOutside(area, (Facing)site.Faces, at.X, at.Z);
        var walkers = api.ModLoader.GetModSystem<VintageTownsModSystem>().Walkers;
        int dx = x < area.X ? -1 : x > area.MaxX ? 1 : 0, dz = z < area.Z ? -1 : z > area.MaxZ ? 1 : 0;
        BlockPos? first = null;
        // On the ground, never up on the scaffolding (which may be what could not be climbed), and somewhere there is room to stand:
        // further out, or a step along, where branches or the like are in the way
        for (int outward = 0; outward <= 2; outward++)
            foreach (int along in new[] { 0, -1, 1, -2, 2 })
            {
                int px = x + dx * outward + (dz != 0 ? along : 0), pz = z + dz * outward + (dx != 0 ? along : 0);
                if ((px - at.X) * (px - at.X) + (pz - at.Z) * (pz - at.Z) > 30) continue;   // out of reach of the roof from there
                int ground = GroundAt(px, pz, site.Level) ?? site.Level;
                if (IsScaffold(api.World.BlockAccessor.GetBlock(new BlockPos(px, ground, pz)))) continue;
                var stand = new BlockPos(px, ground + 1, pz);
                first ??= stand;
                if (walkers?.Standable(stand.X, stand.Y, stand.Z) != false) return stand;
            }
        return first ?? new BlockPos(x, (GroundAt(x, z, site.Level) ?? site.Level) + 1, z);
    }

    public bool PlaceRoof(TownData town, BlockPos p, RoofCell cell)
    {
        var ba = api.World.BlockAccessor;
        Invalidate(town);
        string code = cell.Ridge
            ? "game:slantedroofingridge-thatch-" + (cell.High is Facing.North or Facing.South ? "we" : "ns") + "-free"
            : "game:slantedroofing-thatch-" + cell.High.ToString().ToLowerInvariant() + "-free";
        if (Occupied(p) || IsBuilt(ba.GetBlock(p)) || !RoadWork.Clearable(ba.GetBlock(p))) return false;
        if (api.World.GetBlock(new AssetLocation(code)) is not { } block) return false;
        ba.SetBlock(block.BlockId, p);
        ba.TriggerNeighbourBlockUpdate(p);
        return true;
    }

    /// <summary>Both halves of a hay bed; the head's side is the way to the foot.</summary>
    public bool PlaceBed(TownData town, BlockPos head, BedSpot bed)
    {
        var ba = api.World.BlockAccessor;
        Invalidate(town);
        var foot = head.AddCopy(FacingOf(bed.Foot));
        string side = bed.Foot.ToString().ToLowerInvariant();
        var h = api.World.GetBlock(new AssetLocation("game:bed-hay-head-" + side));
        var f = api.World.GetBlock(new AssetLocation("game:bed-hay-feet-" + side));
        if (h == null || f == null || Occupied(head) || Occupied(foot)) return false;
        if (!RoadWork.Clearable(ba.GetBlock(head)) || !RoadWork.Clearable(ba.GetBlock(foot))) return false;
        ba.SetBlock(f.BlockId, foot);
        ba.SetBlock(h.BlockId, head);
        return true;
    }

    private const long RepairLookMs = 30_000;
    private readonly Dictionary<string, long> repairsChecked = new();

    private bool Damaged(TownData town)
    {
        var (walls, doors, _, _) = Shell(town);
        var (roof, beds) = Top(town);
        return walls.Count > 0 || doors.Count > 0 || roof.Count > 0 || beds.Count > 0;
    }

    /// <summary>
    /// The town looks over its buildings often (decisions 84, 434). A damaged one comes before new work: whatever was going up is set
    /// aside with its stakes, the builder mends the damage, then goes back to it. A finished building has no stakes left, which is how
    /// the two are told apart. The floor is left alone, as people keep things on it.
    /// </summary>
    public string CheckRepairs(TownData town, bool now = false)
    {
        long ms = api.World.ElapsedMilliseconds;
        if (!now && repairsChecked.TryGetValue(town.Id, out long last) && ms - last < RepairLookMs) return "";
        repairsChecked[town.Id] = ms;
        Invalidate(town);
        bool busy = town.Site != null && HasWork(town);
        if (busy && town.Site!.Stakes.Count == 0) return $"The builder is mending the {Design.Of(town.Site.Building).Name}.";

        // Damage first; then, with the builder free, anything that was set aside half built
        foreach (bool setAside in new[] { false, true })
        {
            if (setAside && busy) break;
            foreach (var b in town.Built.Where(x => x.Stakes.Count > 0 == setAside).ToList())
            {
                var current = town.Site;
                town.Built.Remove(b);
                if (current != null) town.Built.Add(current);
                town.Site = b;
                Invalidate(town);
                if (Damaged(town))
                {
                    string name = Design.Of(b.Building).Name;
                    TownRegistry.Record(town, api.World.Calendar.TotalDays,
                        setAside ? $"The builder is back at work on the {name}." : $"The {name} is damaged; the builder is mending it before anything else.");
                    return setAside ? $"The builder is back at work on the {name}." : $"The {name} is damaged: the builder will mend it first.";
                }
                if (current != null) town.Built.Remove(current);
                town.Built.Add(b);
                town.Site = current;
                Invalidate(town);
            }
        }
        return busy ? $"Nothing needs mending; the builder is at work on the {Design.Of(town.Site!.Building).Name}." : "Nothing needs mending.";
    }

    /// <summary>When nothing is left to do the stakes come up (decision 415). The site is kept: damage is still mended.</summary>
    private void TakeUpStakes(BuildSiteData site)
    {
        var ba = api.World.BlockAccessor;
        if (site.Stakes.Count == 0 || site.Level == 0) return;
        var area = AreaOf(site);
        foreach (var (x, z) in Footprint.Corners(area))
            if (ba.GetChunkAtBlockPos(new BlockPos(x, site.Level, z)) == null) return;   // not all loaded: nothing can be told
        foreach (var s in site.Stakes)
        {
            var p = new BlockPos(s.X, s.Y, s.Z);
            if (IsStake(ba.GetBlock(p))) ba.SetBlock(0, p);
        }
        site.Stakes.Clear();
        api.Logger.Notification("[VintageTowns] The {0} is finished: the stakes are taken up", site.Building);
    }

    /// <summary>The next wall block of the lowest unfinished layer, nearest first, reserved for this builder.</summary>
    public BlockPos? NextWall(TownData town, string owner, Vec3d from)
    {
        var walls = Shell(town).walls;
        if (walls.Count == 0) return null;
        long now = api.World.ElapsedMilliseconds;
        var mine = Own(town, owner, walls.Where(p => !reservations.IsTakenByOther(WallKey(p), owner, now)).ToList(), p => p);
        if (mine.Count == 0) return null;
        int layer = mine.Min(p => p.Y);   // each builder's part goes up a layer at a time
        var pos = mine.Where(p => p.Y == layer && !Skipped(p, now))
            .OrderBy(p => from.SquareDistanceTo(p.X + 0.5, p.Y, p.Z + 0.5)).FirstOrDefault();
        if (pos != null) reservations.TryReserve(WallKey(pos), owner, now, ReserveMs);
        return pos;
    }

    private readonly Dictionary<string, long> skipped = new();

    /// <summary>Leaves a spot alone for a while after it could not be built on, so it is not tried over and over.</summary>
    public void Skip(BlockPos p) => skipped[WallKey(p)] = api.World.ElapsedMilliseconds + 2 * 60_000;   // longer than a worker's retry wait, or the same spot came up again

    public bool IsSkipped(BlockPos p) => Skipped(p, api.World.ElapsedMilliseconds);

    private bool Skipped(BlockPos p, long now) => skipped.TryGetValue(WallKey(p), out var until) && until > now;

    private static string WallKey(BlockPos p) => $"wall:{p.X},{p.Y},{p.Z}";

    /// <summary>The ground beside a column of the outline: where the builder stands, outside, so nobody is walled in.</summary>
    public BlockPos StandBy(TownData town, BlockPos at)
    {
        var site = town.Site!;
        var (dx, dz) = WallPlan.Outward(AreaOf(site), at.X, at.Z);
        if (dx != 0) dz = 0;
        var walkers = api.ModLoader.GetModSystem<VintageTownsModSystem>().Walkers;
        long now = api.World.ElapsedMilliseconds;
        BlockPos? first = null;
        // Somewhere there is room to stand: further out, or a step along, where leaves or the like are in the way
        for (int outward = 1; outward <= 3; outward++)
            foreach (int along in new[] { 0, -1, 1, -2, 2 })
            {
                int px = at.X + dx * outward + (dz != 0 ? along : 0), pz = at.Z + dz * outward + (dx != 0 ? along : 0);
                if ((px - at.X) * (px - at.X) + (pz - at.Z) * (pz - at.Z) > 16) continue;   // out of reach of the wall from there
                var stand = new BlockPos(px, (GroundAt(px, pz, site.Level) ?? site.Level) + 1, pz);
                first ??= stand;
                if (!Skipped(stand, now) && walkers?.Standable(stand.X, stand.Y, stand.Z) != false) return stand;
            }
        // Nowhere at all: the nearest spot, with the leaves there broken away so it can be stood in
        var beside = first ?? new BlockPos(at.X + dx, site.Level + 1, at.Z + dz);
        var ba = api.World.BlockAccessor;
        foreach (var p in new[] { beside, beside.UpCopy() })
            if (ba.GetBlock(p).BlockMaterial == EnumBlockMaterial.Leaves) ba.BreakBlock(p, null, 0f);
        return beside;
    }

    /// <summary>A spot that could not be walked to: another one is tried for the next ten minutes.</summary>
    public void SkipStand(BlockPos p) => skipped[WallKey(p)] = api.World.ElapsedMilliseconds + 10 * 60_000;

    /// <summary>Whether a person or animal is where a block would go.</summary>
    public bool Occupied(BlockPos p, Entity? except = null) => api.World.GetEntitiesAround(p.ToVec3d().Add(0.5, 0.5, 0.5), 3, 3, e => e is EntityAgent { Alive: true } && e != except)
        .Any(e => Math.Abs(e.Pos.X - p.X - 0.5) < 0.8 && Math.Abs(e.Pos.Z - p.Z - 0.5) < 0.8 && e.Pos.Y < p.Y + 1 && e.Pos.Y + e.SelectionBox.Height > p.Y);

    /// <summary>Puts one wall block up. A corner stake in the way moves one block out.</summary>
    public bool PlaceWall(TownData town, BlockPos p, Block block)
    {
        if (town.Site is not { } site || Occupied(p)) return false;
        var ba = api.World.BlockAccessor;
        var there = ba.GetBlock(p);
        Invalidate(town);
        if (IsBuilt(there) || !(RoadWork.Clearable(there) || IsStake(there))) return false;
        MoveStakesOut(site);
        ba.SetBlock(block.BlockId, p);
        ba.TriggerNeighbourBlockUpdate(p);
        return true;
    }

    /// <summary>Stakes left standing on a corner of the footprint (sites staked before they stood outside it) are moved one block out.</summary>
    private void MoveStakesOut(BuildSiteData site)
    {
        if (site.Level == 0) return;
        var ba = api.World.BlockAccessor;
        var area = AreaOf(site);
        var corners = Footprint.Corners(area);
        var spots = Footprint.StakeSpots(area);
        for (int i = 0; i < site.Stakes.Count; i++)
        {
            var s = site.Stakes[i];
            int c = Array.IndexOf(corners, (s.X, s.Z));
            if (c < 0) continue;
            var was = new BlockPos(s.X, s.Y, s.Z);
            var (x, z) = spots[c];
            if (ba.GetChunkAtBlockPos(was) == null || GroundAt(x, z, site.Level) is not { } ground) continue;
            var to = new BlockPos(x, ground + 1, z);
            var stake = api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-building"));
            if (stake == null || !RoadWork.Clearable(ba.GetBlock(to))) continue;   // tried again at the next look
            if (IsStake(ba.GetBlock(was))) ba.SetBlock(0, was);
            ba.SetBlock(stake.BlockId, to);
            site.Stakes[i] = new BlockCoord(to.X, to.Y, to.Z);
        }
    }

    /// <summary>
    /// Hangs a door facing outwards. The game's own placing wants a player (it reads which way they look), so the door is set, turned and
    /// completed here the same way the game does it after that.
    /// </summary>
    public bool PlaceDoor(TownData town, BlockPos p, Facing outward, ItemStack door)
    {
        var ba = api.World.BlockAccessor;
        Invalidate(town);
        if (Occupied(p) || Occupied(p.UpCopy()) || door.Block is not { } block) return false;
        if (!RoadWork.Clearable(ba.GetBlock(p)) || !RoadWork.Clearable(ba.GetBlock(p.UpCopy()))) return false;
        ba.SetBlock(0, p.UpCopy());
        try
        {
            ba.SetBlock(block.BlockId, p, door);
            var be = ba.GetBlockEntity(p);
            var leaf = be?.GetBehavior<BEBehaviorDoor>();
            var behavior = block.GetBehavior<BlockBehaviorDoor>();
            var setup = typeof(BEBehaviorDoor).GetMethod("SetupRotationsAndColSelBoxes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (leaf == null || behavior == null || setup == null) throw new InvalidOperationException("this game's doors are not as expected");
            leaf.RotateYRad = outward switch { Facing.South => 0f, Facing.East => GameMath.PIHALF, Facing.North => GameMath.PI, _ => -GameMath.PIHALF };
            setup.Invoke(leaf, new object[] { true });
            behavior.placeMultiblockParts(api.World, p);
            be!.MarkDirty(true);
            return true;
        }
        catch (Exception e)
        {
            api.Logger.Warning("[VintageTowns] Could not hang a door at {0}: {1}", p, e.InnerException?.Message ?? e.Message);
            ba.SetBlock(0, p);
            return false;
        }
    }

    /// <summary>Packed earth the floor still takes.</summary>
    public int EarthNeeded(TownData town) => Remaining(town).cells.Sum(c => c.Earth);

    /// <summary>
    /// Whether this person is one of the town's builders now. While the site has work they are appointed: people whose job the player has
    /// not pinned, a digger first, then a woodcutter, a gatherer and a farmer. A town of 6 or more has two (decision 416).
    /// </summary>
    public bool IsBuilder(TownData town, NpcData npc)
    {
        if (town.Site is not { } site || !HasWork(town)) return false;
        // Only people who are about in the world: a job given to someone who isn't loaded is never done
        var about = api.World.LoadedEntities.Values.OfType<EntityTownsperson>()
            .Where(e => e.TownId == town.Id && e.Alive && e.State == EnumEntityState.Active).Select(e => e.NpcId).ToHashSet();
        var order = town.Npcs.Where(n => about.Contains(n.Id) && !Jobs.Explores(n.Job) && !n.Away && !n.OnTrial && !n.Child).OrderBy(n => n.Job == Jobs.Builder ? 0 : n.JobPinned ? 2 : 1)
            .ThenBy(n => n.Job == Jobs.Woodcutter ? 0 : n.Job == Jobs.Gatherer ? 1 : n.Job == Jobs.Farmer ? 2 : n.Job == Jobs.Digger ? 4 : 3).ToList();   // diggers last: the paths and yards are theirs
        string was = site.BuilderId + "," + site.SecondBuilderId;
        // Those given the job take it over from anyone borrowed for it
        bool Given(string id) => order.Any(n => n.Id == id && n.Job == Jobs.Builder);
        var given = order.Where(n => n.Job == Jobs.Builder).ToList();
        if (given.Count > 0 && !Given(site.BuilderId)) site.BuilderId = given[0].Id;
        if (given.Count > 1 && !Given(site.SecondBuilderId)) site.SecondBuilderId = given.First(n => n.Id != site.BuilderId).Id;
        if (!about.Contains(site.BuilderId)) site.BuilderId = order.FirstOrDefault()?.Id ?? "";
        if (town.Npcs.Count < Halves.PeopleForTwo) site.SecondBuilderId = "";
        else if (site.SecondBuilderId == site.BuilderId || !about.Contains(site.SecondBuilderId))
            site.SecondBuilderId = order.FirstOrDefault(n => n.Id != site.BuilderId && (!n.JobPinned || n.Job == Jobs.Builder))?.Id ?? "";
        if (was != site.BuilderId + "," + site.SecondBuilderId)
            api.Logger.Notification("[VintageTowns] {0}: builders are now {1}", town.Name,
                string.Join(" and ", town.Npcs.Where(n => n.Id == site.BuilderId || n.Id == site.SecondBuilderId).Select(n => n.Name)));
        return npc.Id == site.BuilderId || npc.Id == site.SecondBuilderId;
    }

    /// <summary>The half this builder takes first, or -1 with only one builder: everything is theirs.</summary>
    private static int HalfOf(TownData town, string owner) =>
        town.Site is not { } site || site.SecondBuilderId == "" ? -1 : owner == site.SecondBuilderId ? 1 : 0;

    /// <summary>A builder's own half while it has anything to do, after that the other's: nobody stands idle.</summary>
    private static List<T> Own<T>(TownData town, string owner, List<T> all, System.Func<T, BlockPos> at)
    {
        int half = HalfOf(town, owner);
        if (half < 0) return all;
        var area = AreaOf(town.Site!);
        var mine = all.Where(t => Halves.Of(area, (Facing)town.Site!.Faces, at(t).X, at(t).Z) == half).ToList();
        return mine.Count > 0 ? mine : all;
    }

    /// <summary>The door this builder should hang next: their own side's first, one that just failed or that another has taken aside.</summary>
    public (BlockPos pos, Facing outward)? NextDoor(TownData town, string owner)
    {
        long now = api.World.ElapsedMilliseconds;
        var free = Shell(town).doors.Where(d => !Skipped(d.pos, now) && !reservations.IsTakenByOther(WallKey(d.pos), owner, now)).ToList();
        if (free.Count == 0) return null;
        var door = Own(town, owner, free, d => d.pos)[0];
        reservations.TryReserve(WallKey(door.pos), owner, now, ReserveMs);
        return door;
    }

    /// <summary>The next bed this builder should make up.</summary>
    public (BlockPos pos, BedSpot bed)? NextBed(TownData town, string owner)
    {
        long now = api.World.ElapsedMilliseconds;
        var free = Top(town).beds.Where(b => !Skipped(b.pos, now) && !reservations.IsTakenByOther(WallKey(b.pos), owner, now)).ToList();
        if (free.Count == 0) return null;
        var bed = Own(town, owner, free, b => b.pos)[0];
        reservations.TryReserve(WallKey(bed.pos), owner, now, ReserveMs);
        return bed;
    }

    /// <summary>The nearest free column that takes no more earth than given, reserved for this builder.</summary>
    public FloorCell? Next(TownData town, string owner, Vec3d from, int earthHave)
    {
        long now = api.World.ElapsedMilliseconds;
        var free = Remaining(town).cells.Where(c => c.Earth <= earthHave && !reservations.IsTakenByOther(KeyOf(c.Pos), owner, now)).ToList();
        var cell = Own(town, owner, free, c => c.Pos)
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
        bool cutOnly = !AreaOf(site).Contains(wanted.Pos.X, wanted.Pos.Z);
        if (cutOnly && cell != null) { cell = cell with { Earth = 0 }; done = cell.Ground <= cell.Pos.Y; }
        if (cell == null || done) return false;
        if (earth.Sum(s => s.Empty ? 0 : s.StackSize) < cell.Earth) return false;
        var packed = api.World.GetBlock(new AssetLocation("game:packeddirt"));
        if (packed == null) return false;
        int level = cell.Pos.Y;
        // Nobody is built into a deep fill
        for (int y = cell.Ground + 1; y < level; y++)
            if (Occupied(new BlockPos(cell.Pos.X, y, cell.Pos.Z))) return false;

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
        if (cell.Earth > 0) Unbury.Above(api.World, new BlockPos(cell.Pos.X, level, cell.Pos.Z));   // whoever stood there steps up onto it

        for (int i = 1; i <= Clear; i++)
        {
            p.Y = level + i;
            if (ba.GetBlock(p).Id != 0 && !IsBuilt(ba.GetBlock(p))) ba.SetBlock(0, p);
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

    private string DescribeShell(TownData town)
    {
        var (walls, doors, built, blocked) = Shell(town);
        var design = Design.Of(town.Site?.Building ?? "");
        return $"Walls: {built} of {design.WallBlocks} blocks up, {walls.Count} to go, {blocked} spot(s) in the way. Doors: {design.Doors - doors.Count} of {design.Doors}. "
            + $"Roof: {design.Slopes + design.Ridges - Top(town).roof.Count} of {design.Slopes + design.Ridges}. Beds: {design.Beds - Top(town).beds.Count} of {design.Beds}.";
    }

    public string Describe(TownData town)
    {
        if (town.Site is not { } site) return "";
        var (cells, blocked, total) = Remaining(town);
        string who = string.Join(" and ", new[] { site.BuilderId, site.SecondBuilderId }
            .Select(id => town.Npcs.FirstOrDefault(n => n.Id == id)?.Name).Where(n => n != null));
        if (who == "") who = "nobody yet";
        return $"Floor: {total - cells.Count - blocked} of {total} columns done, {cells.Count} to do ({cells.Sum(c => c.Earth)} packed earth), "
            + $"{blocked} left alone (rock, water, a trunk or too steep).\n{DescribeShell(town)}\nBuilder: {(HasWork(town) ? who : "not needed")}.";
    }
}
