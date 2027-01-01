using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// Laying the town's main road (decision 398) and then paving the square (decision 424: packed earth first, stone path over it once the
/// town has the stone), with a path to each door and a level yard round each building (decision 425): the planned road's cells (see <see cref="RoadPlan"/>) that are not yet packed earth, in
/// order from the square outward. A cell is done when its top block is a road block (read from the world, so nothing is saved), and is
/// left alone if it is wet, built on, or has a tree on it. Read at most every 30 seconds per town.
/// </summary>
public class RoadWork
{
    private readonly ICoreServerAPI api;
    private readonly GameIds ids;
    private readonly Reservations reservations;
    private readonly Dictionary<string, (long atMs, List<BlockPos> cells, int blocked, int total)> cache = new();
    /// <summary>The height each pending cell is levelled to (decision 399), by cell key.</summary>
    private readonly Dictionary<string, int> targets = new();
    /// <summary>Paved cells that still have plants, bushes or stones standing on them: only the clearing is left to do.</summary>
    private readonly HashSet<string> tidy = new();
    /// <summary>Square cells already in packed earth that are waiting for stone path.</summary>
    private readonly HashSet<string> stone = new();
    private readonly HashSet<string> covering = new();
    private readonly HashSet<string> lidding = new(), uncovering = new();
    private readonly Dictionary<string, FencePost> fences = new();
    private readonly HashSet<string> banked = new();
    private readonly HashSet<string> thresholds = new();
    /// <summary>Cells that could not be laid: left for a while, so nobody stands there trying over and over.</summary>
    private readonly Dictionary<string, long> aside = new();
    private const long AsideMs = 2 * 60_000;

    /// <summary>Only so many lay at once; the rest keep to their own work (decision 499).</summary>
    public const int Crew = 3;
    private const long CrewMs = 60_000;
    private readonly Dictionary<string, (string town, long until)> crew = new();

    /// <summary>Whether this person is, or can now be, one of the town's laying crew.</summary>
    public bool Join(TownData town, string owner)
    {
        long now = api.World.ElapsedMilliseconds;
        foreach (var gone in crew.Where(c => c.Value.until <= now).Select(c => c.Key).ToList()) crew.Remove(gone);
        if (!crew.ContainsKey(owner) && crew.Values.Count(c => c.town == town.Id) >= Crew) return false;
        crew[owner] = (town.Id, now + CrewMs);
        return true;
    }

    public void SetAside(BlockPos cell) => aside[KeyOf(cell)] = api.World.ElapsedMilliseconds + AsideMs;
    /// <summary>When gates and fences were last seen in store, so a worker carrying them all off does not drop the job.</summary>
    private readonly Dictionary<(string town, int kind), long> fenceSeen = new();
    /// <summary>Cells round buildings (they may be raised or cut further than a road), and those that are retaining wall.</summary>
    private readonly HashSet<string> deep = new(), walling = new(), wallPhase = new();
    /// <summary>Ladders still to hang on steep paths, by the key of the ground they stand on: top rung and the side they hang on.</summary>
    private readonly Dictionary<string, (int top, int side)> ladders = new();
    /// <summary>The towns whose next job is the cellar: its step, keyed by town.</summary>
    private readonly Dictionary<string, (CellarWork.Stage stage, BlockPos pos, string key)> cellars = new();
    /// <summary>Stone path laid today, by town. Not saved: a restart starts the day's share again.</summary>
    private readonly Dictionary<string, (int day, int laid)> stoned = new();

    /// <summary>How much stone path the town may still lay today: none while a building or the cellar is being made.</summary>
    private int StoneLeft(TownData town)
    {
        var mod = api.ModLoader.GetModSystem<VintageTownsModSystem>();
        if (mod.SiteWork?.HasWork(town) == true) return 0;
        if (CellarWork.Next(api.World.BlockAccessor, town).stage is not (CellarWork.Stage.Done or CellarWork.Stage.Container)) return 0;
        int laid = stoned.TryGetValue(town.Id, out var s) && s.day == (int)api.World.Calendar.TotalDays ? s.laid : 0;
        return System.Math.Max(0, mod.Config.SquareStonePerDay - laid);
    }

    private const long RescanMs = 30_000, ReserveMs = 30_000;

    public RoadWork(ICoreServerAPI api, GameIds ids, Reservations reservations)
    {
        this.api = api;
        this.ids = ids;
        this.reservations = reservations;
    }

    public static string KeyOf(BlockPos p) => $"road:{p.X},{p.Y},{p.Z}";

    /// <summary>The woodcutting side, for the trees that stand where a road is to go.</summary>
    public TreeFinder? Trees { get; set; }
    private readonly Dictionary<string, (long atMs, List<BlockPos> bases)> roadTrees = new();

    /// <summary>Grown trees standing on the planned paving, by the foot of the trunk: the woodcutters fell these first (decision 531).</summary>
    public List<BlockPos> TreesInTheWay(TownData town)
    {
        if (town.Layout is not { Valid: true } data || Trees == null) return new();
        long now = api.World.ElapsedMilliseconds;
        if (!roadTrees.TryGetValue(town.Id, out var c) || now - c.atMs > 60_000)
        {
            var ba = api.World.BlockAccessor;
            var found = new List<BlockPos>();
            var plan = TownLayout.FromData(data);
            var square = from x in Enumerable.Range(plan.Square.X, plan.Square.Width)
                         from z in Enumerable.Range(plan.Square.Z, plan.Square.Depth)
                         select (x, z);
            foreach (var (x, z) in RoadPlan.Cells(plan).Concat(square))
            {
                var p = new BlockPos(x, 1, z);
                if (ba.GetChunkAtBlockPos(p) == null) continue;
                int top = ba.GetTerrainMapheightAt(p) + 1;
                for (p.Y = top; p.Y > 1 && p.Y > top - 30; p.Y--)
                {
                    var b = ba.GetBlock(p);
                    if (SiteWork.IsTrunk(b) && RoadGround(ba.GetBlock(p.DownCopy())))
                    {
                        if (Trees.GetTree(town, p, false, out _) != null) found.Add(p.Copy());
                        break;
                    }
                    if (RoadGround(b)) break;   // bare ground: no tree here
                }
            }
            roadTrees[town.Id] = c = (now, found);
        }
        var ground = api.World.BlockAccessor;
        return c.bases.Where(b => SiteWork.IsTrunk(ground.GetBlock(b)) && !Trees.Shunned(b) && !Trees.OutOfReach(b)).ToList();
    }

    public void Invalidate(TownData town) => cache.Remove(town.Id);

    internal static bool Paveable(Block b) =>
        b.Code?.Domain == "game" && (b.Code.Path.StartsWith("soil-") || b.Code.Path.StartsWith("forestfloor-") || b.Code.Path.StartsWith("sand-") || b.Code.Path.StartsWith("peat"));

    /// <summary>Ground a road is cut through and laid on: what a shovel takes, and on a slope gravel and bare rock too (decision 531).</summary>
    private static bool RoadGround(Block b) => Paveable(b) || b.Code?.Domain == "game" && (b.Code.Path.StartsWith("rock-") || b.Code.Path.StartsWith("gravel-"));

    /// <summary>Paving the town has laid itself, as against gravel and stone that was always there.</summary>
    private static bool TownLaid(Block b) => b.Code is { Domain: "game" } c && (c.Path.StartsWith("packeddirt") || c.Path.StartsWith("stonepath-"));

    /// <summary>Whether the cell can be paved now: ground that takes a road, with nothing but plants over it and no water.</summary>
    public bool CanPave(BlockPos surface)
    {
        var ba = api.World.BlockAccessor;
        if (ba.GetChunkAtBlockPos(surface) == null) return false;
        if (!RoadGround(ba.GetBlock(surface))) return false;
        if (ba.GetBlock(surface, BlockLayersAccess.Fluid).Id != 0 || ba.GetBlock(surface.UpCopy(), BlockLayersAccess.Fluid).Id != 0) return false;
        var p = surface.UpCopy();
        for (int i = 0; i < ClearHeight; i++, p.Y++)
            if (!Clearable(ba.GetBlock(p)) && !IsStake(ba.GetBlock(p))) return false;   // a tree trunk, a wall: the cell is left alone
        return true;
    }

    /// <summary>How many blocks above the road are cleared of plants (tall grass, flowers and bushes can be two or three high).</summary>
    private const int ClearHeight = 3;

    /// <summary>What is cleared off the road by hand (decision 400): air, plants of every size, bushes, leaves and loose stones.</summary>
    internal static bool Clearable(Block b) =>
        b.Code?.Path != "groundstorage" && (b.Id == 0 || b.Replaceable >= 6000 || b.BlockMaterial is EnumBlockMaterial.Plant or EnumBlockMaterial.Leaves
        || (b.Code?.Domain == "game" && (b.Code.Path.StartsWith("loose") || b.Code.Path.Contains("bush") || b.Code.Path.StartsWith("tallgrass") || b.Code.Path.StartsWith("flower"))));   // goods stacked on the ground stay

    /// <summary>The road cells still to pave, nearest the square first, with how many are left alone and how many the road has.</summary>
    public (List<BlockPos> cells, int blocked, int total) Remaining(TownData town)
    {
        long now = api.World.ElapsedMilliseconds;
        if (cache.TryGetValue(town.Id, out var c) && now - c.atMs < RescanMs) return (c.cells, c.blocked, c.total);
        var cells = new List<BlockPos>();
        int blocked = 0, total = 0;
        var decks = new List<(BlockPos at, bool alongX)>();
        if (town.Layout is { Valid: true } data)
        {
            var ba = api.World.BlockAccessor;
            var seen = new HashSet<(int, int)>();
            var toStone = new List<BlockPos>();
            var walls = new List<(BlockPos cell, int height)>();
            var rungs = new List<(BlockPos foot, int top, int side)>();
            var planned = TownLayout.FromData(data);
            var given = new Dictionary<(int, int), int>();   // the height each road cell so far is to have
            var water = new Dictionary<(int, int), (int top, bool decked, bool alongX)>();
            foreach (var arm in RoadPlan.Rows(planned).GroupBy(r => r.Arm))
            {
                var rows = arm.ToList();
                // Each row's ground, and whether it is all paved already; then the height the road runs at along the arm
                var grounds = new List<double>();
                var paved = new List<bool>();
                var surfaces = new List<List<BlockPos?>>();
                foreach (var row in rows)
                {
                    var line = new List<BlockPos?>();
                    foreach (var (x, z) in row.Cells)
                    {
                        var probe = new BlockPos(x, 1, z);
                        if (ba.GetChunkAtBlockPos(probe) != null && OverWater(ba, x, z) is { } wet)
                        {
                            water[(x, z)] = (wet.top, wet.deck != null, planned.RoadArms[arm.Key].Width >= planned.RoadArms[arm.Key].Depth);
                            line.Add(new BlockPos(x, wet.deck ?? wet.top, z));
                        }
                        else
                            line.Add(ba.GetChunkAtBlockPos(probe) == null ? null : new BlockPos(x, PitWork.Top(ba, new BlockPos(x, ba.GetTerrainMapheightAt(probe), z)), z));
                    }
                    var known = line.Where(p => p != null).ToList();
                    var laid = known.Where(p => TownLaid(ba.GetBlock(p!))).ToList();
                    grounds.Add(laid.Count > 0 ? laid.Average(p => p!.Y) : known.Count == 0 ? (grounds.Count > 0 ? grounds[^1] : 0) : known.Average(p => p!.Y));
                    paved.Add(laid.Count > 0 || row.Cells.All(c => water.TryGetValue(c, out var w) && w.decked));
                    surfaces.Add(line);
                }
                // Where the arm leaves from: the square, or a road already worked out
                int? start = null;
                foreach (var (x, z) in rows[0].Cells)
                    foreach (var (nx, nz) in new[] { (x + 1, z), (x - 1, z), (x, z + 1), (x, z - 1) })
                        if (given.TryGetValue((nx, nz), out int beside)) start = beside;
                        else if (start == null && planned.Square.Contains(nx, nz)) start = planned.SquareLevel;
                var height = RoadPlan.Profile(grounds, paved, start);
                for (int r = 0; r < rows.Count; r++)
                    foreach (var cell in rows[r].Cells) given[cell] = height[r];
                int deckRow = -1;   // a bridge is built out a row at a time, so there is always somewhere to stand
                for (int r = 0; r < rows.Count; r++)
                    for (int ci = 0; ci < rows[r].Cells.Count; ci++)
                    {
                        var surface = surfaces[r][ci];
                        if (surface == null || !seen.Add((surface.X, surface.Z))) continue;   // not loaded: not counted either way
                        total++;
                        if (water.TryGetValue((surface.X, surface.Z), out var over))
                        {
                            if (over.decked) continue;
                            if (deckRow < 0) deckRow = r;
                            if (r == deckRow) decks.Add((new BlockPos(surface.X, System.Math.Max(height[r], over.top), surface.Z), over.alongX));
                            continue;
                        }
                        var there = ba.GetBlock(surface);
                        if (ids.IsBlockIn("roadBlocks", there) && (TownLaid(there) || surface.Y == height[r] || !RoadGround(there)))
                        {
                            if (!Cluttered(surface)) { tidy.Remove(KeyOf(surface)); continue; }
                            cells.Add(surface); targets[KeyOf(surface)] = surface.Y; tidy.Add(KeyOf(surface));
                            continue;
                        }
                        if (Plan(surface, height[r]) != null) { cells.Add(surface); targets[KeyOf(surface)] = height[r]; }
                        else blocked++;
                    }
            }

            var layout = TownLayout.FromData(data);
            var square = layout.Square;

            // One column to be brought to a height and surfaced, unless it already is
            void Want(int x, int z, int height, bool wall = false)
            {
                var probe = new BlockPos(x, 1, z);
                if (ba.GetChunkAtBlockPos(probe) == null || !seen.Add((x, z))) return;
                if (town.Wells().Any(well => WellPlan.Covers(well.X, well.Z, x, z))) return;   // wells are left as they are
                var surface = new BlockPos(x, GroundY(x, z)!.Value, z);
                total++;
                string key = KeyOf(surface);
                deep.Add(key);
                walling.Remove(key);
                if (IsRammedBlock(ba.GetBlock(surface))) return;   // retaining wall already up
                if (wall)
                {
                    bool can = System.Math.Abs(height - surface.Y) <= Grounds.Foundation && (height > surface.Y ? CanPave(surface) : Paveable(ba.GetBlock(surface)));
                    if (can) { walls.Add((surface, height)); walling.Add(key); } else blocked++;
                    return;
                }
                if (ids.IsBlockIn("roadBlocks", ba.GetBlock(surface)))
                {
                    if (!Cluttered(surface)) { tidy.Remove(KeyOf(surface)); return; }
                    cells.Add(surface); targets[KeyOf(surface)] = surface.Y; tidy.Add(KeyOf(surface));
                }
                else if (Plan(surface, height, Grounds.Foundation) != null) { cells.Add(surface); targets[KeyOf(surface)] = height; }
                else blocked++;
            }

            // A path from each door to the road or the square, then the yards (decision 425)
            var buildings = town.Built.Append(town.Site).Where(b => b is { Level: not 0 }).Select(b => (site: b!, area: new Rect(b!.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth))).ToList();
            bool Indoors(int x, int z) => buildings.Any(b => b.area.Contains(x, z));
            bool OnStreet(int x, int z) => square.Contains(x, z) || layout.RoadArms.Any(a => a.Contains(x, z));
            var paving = new HashSet<(int, int)>(RoadPlan.Cells(layout));
            bool OnRoad(int x, int z) => square.Contains(x, z) || paving.Contains((x, z));   // the paved strip, not the road's verges
            int? GroundY(int x, int z)
            {
                var probe = new BlockPos(x, 1, z);
                if (ba.GetChunkAtBlockPos(probe) == null) return null;
                var p = new BlockPos(x, ba.GetTerrainMapheightAt(probe), z);
                while (p.Y > 1 && DigFinder.IsLadderBlock(ba.GetBlock(p))) p.Y--;   // the ground, not a ladder we hung over it
                return PitWork.Top(ba, p);   // and any wall already raised on it
            }
            bool Open(int x, int z) => !Indoors(x, z) && GroundY(x, z) is { } y
                && (CanPave(new BlockPos(x, y, z)) || ids.IsBlockIn("roadBlocks", ba.GetBlock(new BlockPos(x, y, z))));

            foreach (var (site, area) in buildings)
                foreach (var (dx, dz, outward) in WallPlan.DoorsOf(area, (Facing)site.Faces)[..Design.Of(site.Building).Doors])
                {
                    var (sx, sz) = WallPlan.Outward(area, dx, dz);
                    var start = (x: dx + sx, z: dz + sz);
                    if (Grounds.Path(start, OnRoad, Open) is not { Count: > 1 } path) continue;
                    var end = path[^1];
                    var grounds = path.Select(p => GroundY(p.x, p.z) ?? site.Level).ToList();
                    // The road's height where the path meets it: what it is being brought to, if it is not there yet
                    int road = targets.TryGetValue(KeyOf(new BlockPos(end.x, grounds[^1], end.z)), out int to) ? to : grounds[^1];
                    var heights = Grounds.Heights(grounds, site.Level, road);
                    for (int i = 0; i < path.Count - 1; i++) Want(path[i].x, path[i].z, heights[i]);   // the last column is the street's own
                    foreach (var (at, against, low, high) in Grounds.Ladder(heights))
                    {
                        int side = path[against].x > path[at].x ? 1 : path[against].x < path[at].x ? 3 : path[against].z > path[at].z ? 2 : 0;
                        var foot = new BlockPos(path[at].x, low, path[at].z);
                        if (ba.GetChunkAtBlockPos(foot) == null) continue;
                        if (Enumerable.Range(low + 1, high - low).Any(y => !DigFinder.IsLadderBlock(ba.GetBlock(new BlockPos(foot.X, y, foot.Z)))))
                            rungs.Add((foot, high, side));
                    }
                }
            foreach (var (site, area) in buildings)
                foreach (var (x, z, ring) in Grounds.Yard(area, Grounds.YardWidth + 1))
                    if (!Indoors(x, z) && !OnStreet(x, z) && GroundY(x, z) is { } ground)
                    {
                        var (work, height) = Grounds.Column(site.Level, ground, ring);
                        if (work != Grounds.Work.None) Want(x, z, height, work == Grounds.Work.Wall);
                    }

            // The square, from the middle outward
            var columns = from x in Enumerable.Range(square.X, square.Width)
                          from z in Enumerable.Range(square.Z, square.Depth)
                          orderby System.Math.Max(System.Math.Abs(x - square.MidX), System.Math.Abs(z - square.MidZ)), z, x
                          select (x, z);
            foreach (var (x, z) in columns)
            {
                var probe = new BlockPos(x, 1, z);
                if (ba.GetChunkAtBlockPos(probe) == null || !seen.Add((x, z))) continue;
                if (town.Wells().Any(well => WellPlan.Covers(well.X, well.Z, x, z))) continue;
                var surface = new BlockPos(x, PitWork.Top(ba, new BlockPos(x, ba.GetTerrainMapheightAt(probe), z)), z);
                total++;
                stone.Remove(KeyOf(surface));
                var top = ba.GetBlock(surface);
                if (IsFloorBlock(top)) { if (Clearable(ba.GetBlock(surface.UpCopy()))) toStone.Add(surface); else blocked++; }
                else if (ids.IsBlockIn("roadBlocks", top))
                {
                    if (!Cluttered(surface)) { tidy.Remove(KeyOf(surface)); continue; }
                    cells.Add(surface); targets[KeyOf(surface)] = surface.Y; tidy.Add(KeyOf(surface));
                }
                else if (Plan(surface, data.SquareLevel) != null) { cells.Add(surface); targets[KeyOf(surface)] = data.SquareLevel; }
                else blocked++;
            }
            // Retaining walls follow the earth, and stone path follows both, so each load is one kind
            wallPhase.Clear();
            if (cells.Count == 0)
                foreach (var (p, height) in walls) { cells.Add(p); targets[KeyOf(p)] = height; wallPhase.Add(KeyOf(p)); }
            // Ladders once the faces they hang on are up
            ladders.Clear();
            if (cells.Count == 0)
                foreach (var (foot, top, side) in rungs) { cells.Add(foot); ladders[KeyOf(foot)] = (top, side); total++; }
            // Fences and gates round the pits, once the town has some (decision 463)
            fences.Clear(); banked.Clear(); thresholds.Clear();
            if (cells.Count == 0)
            {
                var posts = PitFence.Missing(ba, town);
                // Low ground on a fence line is made up with packed earth first (decision 492)
                foreach (var post in posts.Where(p => p.Fill > 0))
                {
                    if (DigFinder.IsLadderBlock(ba.GetBlock(post.Ground.UpCopy()))) continue;
                    string key = KeyOf(post.Ground); cells.Add(post.Ground); targets[key] = post.Ground.Y + post.Fill; banked.Add(key); tidy.Remove(key); total++;
                }
                foreach (var post in posts.Where(p => p.Step != null))
                {
                    string key = KeyOf(post.Ground);
                    if (cells.Any(c => KeyOf(c) == key)) continue;
                    cells.Add(post.Ground); targets[key] = post.Step!.Value; thresholds.Add(key); banked.Remove(key); tidy.Remove(key); total++;
                }
                foreach (int kind in new[] { 0, 1, 2 })   // doors, then gates, then fences
                {
                    if (cells.Count > 0) break;
                    bool Of(FencePost p) => p.Count > 0 && (kind == 0 ? p.Door : kind == 1 ? p.Gate && !p.Door : !p.Gate);
                    if (!posts.Any(Of)) continue;
                    if (Stored(town, kind == 0 ? PitFence.IsDoor : kind == 1 ? PitFence.IsGate : PitFence.IsFence) > 0) fenceSeen[(town.Id, kind)] = now;
                    if (!fenceSeen.TryGetValue((town.Id, kind), out long at) || now - at > 10 * 60_000) continue;
                    foreach (var post in posts.Where(Of)) { string key = KeyOf(post.Ground); cells.Add(post.Ground); fences[key] = post; targets.Remove(key); tidy.Remove(key); total++; }
                    break;   // one kind of load at a time: gates first
                }
            }
            // Then a cover over any pit that is now a store (decision 449)
            covering.Clear();
            lidding.Clear();
            uncovering.Clear();
            // An old pit wanted again has its dirt lid dug off first (decision 510)
            foreach (var pit in town.PitStores.Concat(town.PitFields).Where(p => p.Lidded && !p.Capped))
                foreach (var (x, z) in VintageTowns.Core.PitPlan.CoverOrder(pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ))
                {
                    var at = new BlockPos(x, pit.RimY, z);
                    if (ba.GetChunkAtBlockPos(at) == null || !IsLid(ba.GetBlock(at))) continue;
                    cells.Add(at); uncovering.Add(KeyOf(at)); tidy.Add(KeyOf(at)); total++;
                }
            if (cells.Count == 0)
                foreach (var pit in town.PitStores.Where(p => !p.Capped))
                    foreach (var (x, z) in VintageTowns.Core.PitPlan.CoverOrder(pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ))
                    {
                        var at = new BlockPos(x, pit.RimY, z);
                        if (ba.GetChunkAtBlockPos(at) == null || !Clearable(ba.GetBlock(at)) || DigFinder.IsLadderBlock(ba.GetBlock(at))) continue;
                        if (DigFinder.IsLadderBlock(ba.GetBlock(at.DownCopy()))) continue;   // the way down stays open
                        cells.Add(at); covering.Add(KeyOf(at)); total++;
                    }
            // Unused pits get a lid of poor dirt, when nobody is down in them
            // Only while there is poor dirt to do it with, or the job would sit there holding up what comes after
            if (cells.Count == 0 && (Stored(town, IsLidSoil) > 0 || api.World.LoadedEntities.Values.OfType<Entities.EntityTownsperson>()
                    .Any(e => e.TownId == town.Id && e.Alive && e.Carry?.Any(s => IsLidSoil(s.Itemstack)) == true)))
                foreach (var pit in town.PitStores.Concat(town.PitFields).Where(p => p.Capped))
                {
                    if (PitWork.Occupied(api.World, pit)) continue;
                    foreach (var (x, z) in VintageTowns.Core.PitPlan.CoverOrder(pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ))
                    {
                        var at = new BlockPos(x, pit.RimY, z);
                        if (ba.GetChunkAtBlockPos(at) == null || !Clearable(ba.GetBlock(at)) || DigFinder.IsLadderBlock(ba.GetBlock(at))) continue;
                        cells.Add(at); lidding.Add(KeyOf(at)); covering.Add(KeyOf(at)); total++;
                    }
                }
            if (cells.Count == 0)
                foreach (var p in toStone.OrderBy(p => VintageTowns.Core.Layout.Patches.Order(p.X, p.Z)).Take(StoneLeft(town))) {   // a few a day, when there is nothing else (user choice)
                    cells.Add(p); targets[KeyOf(p)] = p.Y; stone.Add(KeyOf(p)); }
        }
        // A cover already begun is finished before paving and fences, while there is hay or grass for it (decision 477)
        var half = new List<BlockPos>();
        var bulk = api.World.BlockAccessor;
        foreach (var pit in town.PitStores.Where(p => !p.Capped))
        {
            var whole = VintageTowns.Core.PitPlan.CoverOrder(pit.MinX, pit.MinZ, pit.MaxX, pit.MaxZ).Select(c => new BlockPos(c.x, pit.RimY, c.z))
                .Where(p => bulk.GetChunkAtBlockPos(p) != null).ToList();
            if (!whole.Any(p => IsHay(new ItemStack(bulk.GetBlock(p))))) continue;
            half.AddRange(whole.Where(p => !IsHay(new ItemStack(bulk.GetBlock(p))) && Clearable(bulk.GetBlock(p))
                && !DigFinder.IsLadderBlock(bulk.GetBlock(p)) && !DigFinder.IsLadderBlock(bulk.GetBlock(p.DownCopy()))));
        }
        if (half.Count > 0 && (Stored(town, IsHay) > 0 || Stored(town, s => s?.Collectible?.Code?.Path == "drygrass") >= 8
            || api.World.LoadedEntities.Values.OfType<Entities.EntityTownsperson>().Any(e => e.TownId == town.Id && e.Alive && e.Carry?.Any(s => IsHay(s.Itemstack)) == true)))
        {
            cells = half;
            fences.Clear();
            covering.Clear();
            foreach (var p in half) { covering.Add(KeyOf(p)); targets.Remove(KeyOf(p)); tidy.Remove(KeyOf(p)); }
        }
        // The cellar goes first while the town has what its next step takes: one job, done from the hatch (decision 427)
        cellars.Remove(town.Id);
        var (stage, spot, door) = noCellar ? default : CellarWork.Job(api, town);
        if (door is { } hatch)
        {
            // While ground above the hatch is still being cleared, the hatch itself is buried: the digger goes to the block being dug
            var cell = stage == CellarWork.Stage.Dig && spot.Y > hatch.Y ? spot.Copy() : new BlockPos(hatch.X, hatch.Y, hatch.Z);
            cellars[town.Id] = (stage, spot, KeyOf(cell));
            if (stage == CellarWork.Stage.Dig) tidy.Add(KeyOf(cell)); else tidy.Remove(KeyOf(cell));
            cells = new List<BlockPos> { cell };
            total++;
        }
        // Bridges first, once there is timber for them: what lies beyond waits on them
        if (decks.Count > 0)
        {
            if (Had(town, IsDeckLog) > 0)
            {
                cells.Clear();
                foreach (var (at, alongX) in decks) { cells.Add(at); targets[KeyOf(at)] = at.Y; bridges[KeyOf(at)] = alongX; tidy.Remove(KeyOf(at)); }
            }
            else blocked += decks.Count;
        }
        cache[town.Id] = (now, cells, blocked, total);
        return (cells, blocked, total);
    }

    private static bool IsFloorBlock(Block b) => b.Code is { Domain: "game", Path: "packeddirt" };

    private static bool IsRammedBlock(Block b) => b.Code is { Domain: "game" } c && c.Path.StartsWith("rammed-");

    private bool noCellar;   // the cellar is listed apart for a sleeping town

    /// <summary>
    /// The road cells a sleeping town can have done (decision 671): paving, clearing, stone and bridges, with what each takes. Walls,
    /// fences, ladders and covering over pits wait for the town to wake.
    /// </summary>
    public List<(BlockPos cell, string kind, int need)> SleepCells(TownData town)
    {
        noCellar = true;
        Invalidate(town);
        var list = new List<(BlockPos, string, int)>();
        foreach (var c in Remaining(town).cells)
        {
            string key = KeyOf(c);
            if (wallPhase.Contains(key) || ladders.ContainsKey(key) || fences.ContainsKey(key) || covering.Contains(key) || lidding.Contains(key)
                || uncovering.Contains(key) || banked.Contains(key) || thresholds.Contains(key)) continue;
            string kind = bridges.ContainsKey(key) ? "bridge" : tidy.Contains(key) ? "tidy" : stone.Contains(key) ? "road-stone" : "road";
            list.Add((c.Copy(), kind, kind == "tidy" ? 0 : NeedOf(c)));
        }
        noCellar = false;
        Invalidate(town);
        return list;
    }

    /// <summary>Does the listed cells a sleeping town got to, as far as they are still wanted. Returns those that would not be done.</summary>
    public List<BlockPos> PaveAsleep(TownData town, IReadOnlyList<(BlockPos cell, ItemStack? goods)> cells, System.Func<BlockPos, ItemStack[]> dropsOf)
    {
        var left = cells.ToDictionary(c => KeyOf(c.cell), c => c);
        noCellar = true;
        // Twice over: stone goes down only once the plain paving is all done
        for (int pass = 0; pass < 2 && left.Count > 0; pass++)
        {
            Invalidate(town);
            foreach (var c in Remaining(town).cells.ToList())
            {
                if (!left.TryGetValue(KeyOf(c), out var wanted)) continue;
                var slot = new DummySlot(wanted.goods?.Clone());
                if (Pave(town, c, new ItemSlot[] { slot }, new List<ItemStack>(), dropsOf)) left.Remove(KeyOf(c));
            }
        }
        noCellar = false;
        Invalidate(town);
        return left.Values.Select(c => c.cell).ToList();
    }

    public static bool IsRammed(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("rammed-");

    /// <summary>Whether the cells left are retaining wall.</summary>
    public bool Walling(TownData town) => Remaining(town).cells.Any(c => wallPhase.Contains(KeyOf(c)));

    // ---- bridges (decision 550) ----

    /// <summary>Road cells over water to be decked, and whether the road there runs along X.</summary>
    private readonly Dictionary<string, bool> bridges = new();

    public static bool IsDeckLog(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("log-placed-");

    /// <summary>For a column over water: the water's top and the height of the log deck across it, if one is laid. Null on land.</summary>
    internal static (int top, int? deck)? OverWater(IBlockAccessor ba, int x, int z)
    {
        var p = new BlockPos(x, 1, z);
        if (ba.GetChunkAtBlockPos(p) == null) return null;
        int? deck = null;
        p.Y = ba.GetRainMapHeightAt(x, z) + 1;
        for (int i = 0; i < 10 && p.Y > 1; i++, p.Y--)
        {
            var block = ba.GetBlock(p);
            bool log = block.Code?.Path.StartsWith("log-placed-") == true;
            if (log) deck ??= p.Y;
            if (ba.GetBlock(p, BlockLayersAccess.Fluid) is { Id: not 0 } fluid && fluid.IsLiquid())
                return fluid.Code?.Path.Contains("lava") == true ? null : (p.Y, deck);
            if (!log && block.Id != 0 && block.SideSolid[BlockFacing.UP.Index]) return null;
        }
        return null;
    }

    public bool Bridging(TownData town) => Remaining(town).cells.Any(c => bridges.ContainsKey(KeyOf(c)));

    private bool Deck(TownData town, BlockPos at, bool alongX, IReadOnlyList<ItemSlot> goods)
    {
        var ba = api.World.BlockAccessor;
        var slot = goods.FirstOrDefault(s => !s.Empty && IsDeckLog(s.Itemstack));
        if (slot?.Itemstack?.Block is not { } held) return false;
        var across = api.World.GetBlock(held.CodeWithVariant("rotation", alongX ? "ns" : "we")) ?? held;   // laid across the way
        ba.SetBlock(0, at, BlockLayersAccess.Fluid);
        ba.SetBlock(across.BlockId, at);
        slot.TakeOut(1);
        slot.MarkDirty();
        bridges.Remove(KeyOf(at));
        cache.Remove(town.Id);
        return true;
    }

    /// <summary>What the town holds of something, in its stores and in people's bags.</summary>
    private int Had(TownData town, System.Func<ItemStack?, bool> match) => Stored(town, match) + api.World.LoadedEntities.Values.OfType<Entities.EntityTownsperson>()
        .Where(e => e.TownId == town.Id && e.Alive && e.Carry != null).Sum(e => e.Carry!.Where(s => match(s.Itemstack)).Sum(s => s.StackSize));

    /// <summary>Whether the cells left are ladders to hang.</summary>
    public bool Laddering(TownData town) => Remaining(town).cells.Any(c => ladders.ContainsKey(KeyOf(c)));

    public static bool IsStonePath(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("stonepath-");

    /// <summary>Whether the cells left are waiting for stone path rather than packed earth.</summary>
    public bool Stoning(TownData town) => Remaining(town).cells.Any(c => stone.Contains(KeyOf(c)));

    /// <summary>What a road worker carries for the work there is now.</summary>
    public System.Func<ItemStack?, bool> Material(TownData town) => Bridging(town) ? IsDeckLog : Remaining(town).cells.Count > 0 && cellars.TryGetValue(town.Id, out var k) ? CellarWork.Material(k.stage) : Walling(town) ? IsRammed : Laddering(town) ? DigFinder.IsLadder : Hanging(town) ? PitFence.IsDoor : Fencing(town) is { } gate ? (gate ? PitFence.IsGate : PitFence.IsFence) : Lidding(town) ? IsLidSoil : Covering(town) ? IsHay : Stoning(town) ? IsStonePath : IsEarth;

    /// <summary>
    /// What it takes to bring this cell to the road's height: the packed earth it needs (a cut needs one, a fill one per block raised),
    /// or null when it can't be done (wet, built on, too steep, or rock in the way of a cut).
    /// </summary>
    private int? Plan(BlockPos surface, int target, int most = RoadPlan.MaxLevelling)
    {
        var ba = api.World.BlockAccessor;
        int delta = target - surface.Y;
        if (System.Math.Abs(delta) > most) return null;
        if (delta >= 0)
        {
            var above = surface.Copy();
            for (above.Y++; above.Y <= target; above.Y++) if (!Clearable(ba.GetBlock(above))) return null;   // nothing is filled over
            return CanPave(surface) ? System.Math.Max(1, delta) : null;
        }
        // A cut: every block from the surface down to the road's height must be soil that a shovel takes
        var p = surface.Copy();
        for (int y = surface.Y; y >= target; y--)
        {
            p.Y = y;
            if (!RoadGround(ba.GetBlock(p)) || ba.GetBlock(p, BlockLayersAccess.Fluid).Id != 0) return null;
        }
        return CanPave(surface) ? 1 : null;
    }

    /// <summary>Packed earth this cell takes; 1 when unknown.</summary>
    public int NeedOf(BlockPos surface) => bridges.ContainsKey(KeyOf(surface)) ? 1 : cellars.Values.Any(k => k.key == KeyOf(surface)) ? (tidy.Contains(KeyOf(surface)) ? 0 : 1) : ladders.TryGetValue(KeyOf(surface), out var l) ? System.Math.Max(1, l.top - surface.Y) : tidy.Contains(KeyOf(surface)) ? 0 : wallPhase.Contains(KeyOf(surface)) ? System.Math.Max(1, System.Math.Abs(TargetOf(surface) - surface.Y)) : targets.TryGetValue(KeyOf(surface), out var t) ? System.Math.Max(1, t - surface.Y) : 1;   // a fill puts one per block raised

    public int TargetOf(BlockPos surface) => targets.TryGetValue(KeyOf(surface), out var t) ? t : surface.Y;

    /// <summary>Whether something that can be cleared off stands over the cell.</summary>
    private bool Cluttered(BlockPos surface)
    {
        var ba = api.World.BlockAccessor;
        var p = surface.UpCopy();
        for (int i = 0; i < ClearHeight; i++, p.Y++)
            if (ba.GetBlock(p).Id != 0 && Clearable(ba.GetBlock(p))) return true;
        return false;
    }

    /// <summary>Whether a paved cell is waiting only to be cleared.</summary>
    public bool HasTidy(TownData town) => Remaining(town).cells.Any(c => tidy.Contains(KeyOf(c)));

    public bool HasWork(TownData town) => Remaining(town).cells.Count > 0;

    /// <summary>Whether a cell is still to be done: someone else may have done it while this one walked there (decision 650).</summary>
    public bool StillWanted(TownData town, BlockPos cell) => Remaining(town).cells.Any(c => c.X == cell.X && c.Y == cell.Y && c.Z == cell.Z);

    /// <summary>Keeps a cell this person's while they are still walking to it.</summary>
    public void Hold(BlockPos cell, string owner)
    {
        long now = api.World.ElapsedMilliseconds;
        if (reservations.TryReserve(KeyOf(cell), owner, now, ReserveMs)) claimed[owner] = (cell, now + ReserveMs);
    }

    /// <summary>Null when no fencing is queued; true while it is gates, false for fence posts.</summary>
    /// <summary>Whether the cells left want a door through a tall bank.</summary>
    private bool Hanging(TownData town) => Remaining(town).cells.Any(c => fences.TryGetValue(KeyOf(c), out var post) && post.Door);

    private bool? Fencing(TownData town)
    {
        foreach (var c in Remaining(town).cells)
            if (fences.TryGetValue(KeyOf(c), out var post)) return post.Gate;
        return null;
    }

    private int Stored(TownData town, System.Func<ItemStack?, bool> match) =>
        town.Holdings.Select(at => TownStorage.Inventory(api.World, at)).Where(i => i != null)
            .Sum(i => i!.Where(s => match(s.Itemstack)).Sum(s => s.StackSize));

    /// <summary>Has gates and fences made, from whichever wood there is most of, while nothing is being built.</summary>
    private void EnsureFenceOrder(TownData town, Crafting.CraftOrders orders)
    {
        if (api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.HasWork(town) == true) return;
        if (PitFence.Missing(api.World.BlockAccessor, town).Any(p => p.Door) && Stored(town, PitFence.IsDoor) == 0
            && orders.For(town).All(o => o.RecipeId != "door")) orders.Add(town, "door", 1);
        if (orders.For(town).Any(o => o.RecipeId.StartsWith("gate-") || o.RecipeId.StartsWith("fence-"))) return;
        var posts = PitFence.Missing(api.World.BlockAccessor, town);
        if (posts.Count == 0) return;
        // Those just made are still in someone's bag
        int Had(System.Func<ItemStack?, bool> match) => this.Had(town, match);
        bool gate = posts.Any(p => p.Gate && !p.Door) && Had(PitFence.IsGate) < posts.Count(p => p.Gate && !p.Door);
        int lacking = gate ? 1 : (posts.Where(p => !p.Gate).Sum(p => p.Count) - Had(PitFence.IsFence) + 7) / 8;
        if (lacking <= 0) return;
        var (wood, logs) = new[] { "oak", "birch", "pine", "maple", "acacia", "walnut" }
            .Select(w => (w, Stored(town, s => s?.Collectible?.Code?.ToString() == "game:log-placed-" + w + "-ud")))
            .OrderByDescending(x => x.Item2).First();
        int crafts = System.Math.Min(System.Math.Min(lacking, 5), logs / (gate ? 4 : 2));
        if (crafts > 0) orders.Add(town, (gate ? "gate-" : "fence-") + wood, crafts);
    }

    /// <summary>Puts up one post or gate of the wood in hand.</summary>
    private bool PutUp(TownData town, FencePost post, IReadOnlyList<ItemSlot> goods)
    {
        var ba = api.World.BlockAccessor;
        if (post.Door)
        {
            var door = goods.FirstOrDefault(s => !s.Empty && PitFence.IsDoor(s.Itemstack));
            if (door == null || api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork?.PlaceDoor(town, post.Ground.UpCopy(), post.Outward, door.Itemstack!) != true) return false;
            door.TakeOut(1);
            door.MarkDirty();
            fences.Remove(KeyOf(post.Ground));
            cache.Remove(town.Id);
            return true;
        }
        int left = post.Count;
        // The whole column in one go, from the ground up, as far as what is in hand lasts
        bool placed = false;
        for (int up = 1; up <= 8; up++)
        {
            var at = post.Ground.UpCopy(up);
            var there = ba.GetBlock(at);
            if (there.Code?.Path.StartsWith("roughhewnfence") == true) continue;
            var slot = goods.FirstOrDefault(s => !s.Empty && (post.Gate ? PitFence.IsGate(s.Itemstack) : PitFence.IsFence(s.Itemstack)));
            if (slot?.Itemstack?.Block?.Variant["wood"] is not { } wood || !Clearable(there) || Buried(post.Ground, at.Y)) break;
            string code = post.Gate ? $"roughhewnfencegate-{wood}-{post.Shape}-closed-free" : $"roughhewnfence-{wood}-{post.Shape}-free";
            if (api.World.GetBlock(new AssetLocation("game", code)) is not { } block)
            {
                api.Logger.Warning("[VintageTowns] The game has no block {0}", code);
                return false;
            }
            ba.SetBlock(block.BlockId, at);
            slot.TakeOut(1);
            slot.MarkDirty();
            placed = true;
            if (--left == 0) break;
        }
        if (!placed) return false;
        fences.Remove(KeyOf(post.Ground));
        cache.Remove(town.Id);
        return true;
    }

    /// <summary>Whether the cells left are the cover of a pit store.</summary>
    public bool Covering(TownData town) => Remaining(town).cells.Any(c => covering.Contains(KeyOf(c)));

    /// <summary>Whether the cells left are a dirt lid going on an unused pit.</summary>
    public bool Lidding(TownData town) => Remaining(town).cells.Any(c => lidding.Contains(KeyOf(c)));

    /// <summary>The poor dirt a lid is made of, whatever has grown on it since.</summary>
    public static bool IsLid(Block? b) => b?.Code is { Domain: "game" } c && (c.Path.StartsWith("soil-low-") || c.Path.StartsWith("soil-verylow-"));

    public static bool IsLidSoil(ItemStack? s) => s?.Block != null && IsLid(s.Block);

    public static bool IsHay(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("hay-");

    /// <summary>The next cell to pave, reserved for <paramref name="owner"/>: the first one outward from the square that nobody else has.</summary>
    public BlockPos? Next(TownData town, string owner, Vec3d from, int earthHave)
    {
        // The cells come arm by arm, outward from the square. Of the first few free ones, take the nearest to the worker, so a section
        // is finished in one go and nobody crosses the town between cells.
        long now = api.World.ElapsedMilliseconds;
        var open = Remaining(town).cells.Where(c => !reservations.IsTakenByOther(KeyOf(c), owner, now) && !(aside.TryGetValue(KeyOf(c), out long until) && until > now) && NeedOf(c) <= earthHave).ToList();
        // Nobody works at another's elbow while there is room elsewhere
        var others = claimed.Where(c => c.Key != owner && c.Value.until > now).Select(c => c.Value.cell).ToList();
        var apart = open.Where(c => !others.Any(o => System.Math.Abs(o.X - c.X) <= Elbow && System.Math.Abs(o.Z - c.Z) <= Elbow)).ToList();
        var free = (apart.Count > 0 ? apart : open).Take(Frontier).ToList();
        var cell = free.OrderBy(c => from.SquareDistanceTo(c.X + 0.5, c.Y, c.Z + 0.5)).FirstOrDefault();
        if (cell != null) { reservations.TryReserve(KeyOf(cell), owner, now, ReserveMs); claimed[owner] = (cell, now + ReserveMs); }
        return cell;
    }

    /// <summary>How many of the next free cells a worker chooses between: three rows of the strip.</summary>
    private const int Frontier = 9;

    /// <summary>How far apart two people laying keep, where they can.</summary>
    private const int Elbow = 3;
    private readonly Dictionary<string, (BlockPos cell, long until)> claimed = new();

    public void Release(BlockPos cell, string owner)
    {
        reservations.Release(KeyOf(cell), owner);
        claimed.Remove(owner);
    }

    /// <summary>
    /// Brings the cell to the road's height and lays packed earth on it (decision 399): a high cell is cut down (the soil comes back as
    /// <paramref name="dug"/>), a low one is filled with packed earth. The earth slots give up what is laid; false when it can't be done.
    /// </summary>
    public bool Pave(TownData town, BlockPos surface, IReadOnlyList<ItemSlot> earth, List<ItemStack> dug, System.Func<BlockPos, ItemStack[]> dropsOf)
    {
        var ba = api.World.BlockAccessor;
        // A stake in this column comes out of the way and goes back on top of the new ground (decision 445)
        BlockPos? stake = null;
        for (int i = 1; i <= ClearHeight && stake == null; i++)
            if (IsStake(ba.GetBlock(surface.UpCopy(i)))) stake = surface.UpCopy(i);
        int top = TargetOf(surface);
        bool wall = wallPhase.Contains(KeyOf(surface));
        if (!PaveColumn(town, surface, earth, dug, dropsOf)) return false;
        if (stake != null) Restake(town, stake, wall ? System.Math.Max(top, surface.Y) : top);
        Lift(surface, System.Math.Max(top, surface.Y));
        if (top < surface.Y - 2) Lower(surface, top);
        return true;
    }

    /// <summary>Stands anyone the new earth went in under on top of it.</summary>
    private void Lift(BlockPos surface, int top)
    {
        foreach (var e in api.World.GetEntitiesAround(surface.ToVec3d().Add(0.5, 1, 0.5), 1.5f, 3, x => x is Entities.EntityTownsperson { Alive: true }))
            if ((int)System.Math.Floor(e.Pos.X) == surface.X && (int)System.Math.Floor(e.Pos.Z) == surface.Z && e.Pos.Y < top + 0.9 && e.Pos.Y > surface.Y - 0.5
                && api.World.BlockAccessor.GetBlock(new BlockPos(surface.X, top, surface.Z)).SideSolid[BlockFacing.UP.Index])
                e.TeleportToDouble(e.Pos.X, top + 1, e.Pos.Z);
    }

    /// <summary>Stands anyone who was on a column that has been cut deep on its new top, so nobody is hurt falling.</summary>
    private void Lower(BlockPos surface, int top)
    {
        foreach (var e in api.World.GetEntitiesAround(surface.ToVec3d().Add(0.5, 1, 0.5), 1.5f, 3, x => x is Entities.EntityTownsperson { Alive: true }))
            if ((int)System.Math.Floor(e.Pos.X) == surface.X && (int)System.Math.Floor(e.Pos.Z) == surface.Z && e.Pos.Y > top + 1.5)
                e.TeleportToDouble(e.Pos.X, top + 1, e.Pos.Z);
    }

    private static bool IsStake(Block b) => b.Code is { Domain: "vintagetowns", Path: "workmarker-building" };

    private void Restake(TownData town, BlockPos was, int ground)
    {
        var ba = api.World.BlockAccessor;
        var to = new BlockPos(was.X, ground + 1, was.Z);
        if (api.World.GetBlock(new AssetLocation("vintagetowns:workmarker-building")) is not { } block) return;
        if (IsStake(ba.GetBlock(was))) ba.SetBlock(0, was);
        ba.SetBlock(block.BlockId, to);
        foreach (var site in town.Built.Append(town.Site).Where(s => s != null))
            for (int i = 0; i < site!.Stakes.Count; i++)
                if (site.Stakes[i].X == was.X && site.Stakes[i].Z == was.Z) site.Stakes[i] = new BlockCoord(to.X, to.Y, to.Z);
    }

    private bool PaveColumn(TownData town, BlockPos surface, IReadOnlyList<ItemSlot> earth, List<ItemStack> dug, System.Func<BlockPos, ItemStack[]> dropsOf)
    {
        var ba = api.World.BlockAccessor;
        if (cellars.TryGetValue(town.Id, out var k) && k.key == KeyOf(surface))
        {
            var (stage, at, _) = CellarWork.Job(api, town);   // look again: it may have moved on
            cache.Remove(town.Id);
            bool worked = stage == k.stage && CellarWork.Work(api, stage, at, earth, dug, dropsOf);
            if (worked) api.Logger.Notification("[VintageTowns] {0}: cellar {1} at {2}", town.Name, stage, at);
            return worked;
        }
        if (bridges.TryGetValue(KeyOf(surface), out bool alongX)) return Deck(town, surface, alongX, earth);
        if (ladders.TryGetValue(KeyOf(surface), out var rung)) return Hang(town, surface, rung.top, rung.side, earth);
        int target = TargetOf(surface), need = NeedOf(surface);
        if (uncovering.Remove(KeyOf(surface)))
        {
            tidy.Remove(KeyOf(surface));
            if (!IsLid(ba.GetBlock(surface))) return false;
            dug.AddRange(dropsOf(surface));
            ba.SetBlock(0, surface);
            if (cache.TryGetValue(town.Id, out var opened)) opened.cells.RemoveAll(q => q.X == surface.X && q.Z == surface.Z);
            return true;
        }
        if (tidy.Remove(KeyOf(surface)))   // already paved: just clear what stands on it
        {
            var q = surface.Copy();
            for (int i = 0; i < ClearHeight; i++)
            {
                q.Y = surface.Y + 1 + i;
                if (ba.GetBlock(q).Id != 0 && Clearable(ba.GetBlock(q))) ba.SetBlock(0, q);
            }
            if (cache.TryGetValue(town.Id, out var done)) done.cells.RemoveAll(z => z.X == surface.X && z.Z == surface.Z);
            targets.Remove(KeyOf(surface));
            return true;
        }
        if (earth.Sum(s => s.Empty ? 0 : s.StackSize) < need) return false;
        if (fences.TryGetValue(KeyOf(surface), out var post)) return PutUp(town, post, earth);
        var block = earth.First(s => !s.Empty).Itemstack!.Block;
        bool stoning = stone.Contains(KeyOf(surface));
        if (block == null) return false;
        if (covering.Contains(KeyOf(surface)))
        {
            if (!Clearable(ba.GetBlock(surface)) || Buried(surface.DownCopy(), surface.Y)) return false;   // not through someone
            ba.SetBlock(block.BlockId, surface);
            Spend(earth, need);
            covering.Remove(KeyOf(surface));
            if (lidding.Remove(KeyOf(surface)))
                foreach (var pit in town.PitStores.Concat(town.PitFields))
                    if (surface.X >= pit.MinX && surface.X <= pit.MaxX && surface.Z >= pit.MinZ && surface.Z <= pit.MaxZ) pit.Lidded = true;
            if (cache.TryGetValue(town.Id, out var covered)) covered.cells.RemoveAll(q => q.X == surface.X && q.Z == surface.Z);
            return true;
        }
        if (target > surface.Y && Buried(surface, target)) return false;   // nobody is built into the fill
        if (wallPhase.Contains(KeyOf(surface)))
        {
            // A fill stands on the ground up to the height; a cut face turns the soil above the height into wall
            int low = System.Math.Min(surface.Y, target) + 1, high = System.Math.Max(surface.Y, target);
            var w = surface.Copy();
            for (w.Y = low; w.Y <= high; w.Y++)
            {
                if (target < surface.Y) dug.AddRange(dropsOf(w));
                ba.SetBlock(block.BlockId, w);
            }
            Spend(earth, need);
            if (cache.TryGetValue(town.Id, out var built)) built.cells.RemoveAll(q => q.X == surface.X && q.Z == surface.Z);
            targets.Remove(KeyOf(surface));
            wallPhase.Remove(KeyOf(surface));
            return true;
        }
        // The step each side of a door: cut or filled to the door's foot and cleared above it
        if (thresholds.Contains(KeyOf(surface)))
        {
            var q = surface.Copy();
            int high = System.Math.Max(surface.Y, target + 2);
            bool Cuttable(Block b) => Clearable(b) || Paveable(b) || IsFloorBlock(b);
            for (q.Y = target + 1; q.Y <= high; q.Y++) if (!Cuttable(ba.GetBlock(q))) return false;
            for (q.Y = high; q.Y > target; q.Y--)
                if (ba.GetBlock(q).Id != 0)
                {
                    if (q.Y <= surface.Y) dug.AddRange(dropsOf(q));
                    ba.SetBlock(0, q);
                }
            if (target > surface.Y)
            {
                for (q.Y = surface.Y + 1; q.Y <= target; q.Y++) ba.SetBlock(block.BlockId, q);
                Spend(earth, target - surface.Y);
            }
            if (cache.TryGetValue(town.Id, out var stepped)) stepped.cells.RemoveAll(c => c.X == surface.X && c.Z == surface.Z);
            targets.Remove(KeyOf(surface));
            thresholds.Remove(KeyOf(surface));
            return true;
        }
        // A bank under a fence, or over a door, is heaped on whatever is there: packed earth, gravel, the door itself (decision 493)
        if (banked.Contains(KeyOf(surface)) && target > surface.Y)
        {
            var over = surface.Copy();
            for (over.Y = surface.Y + 1; over.Y <= target; over.Y++) if (!Clearable(ba.GetBlock(over))) return false;
            for (over.Y = surface.Y + 1; over.Y <= target; over.Y++) ba.SetBlock(block.BlockId, over);
            Spend(earth, need);
            if (cache.TryGetValue(town.Id, out var heaped)) heaped.cells.RemoveAll(q => q.X == surface.X && q.Z == surface.Z);
            targets.Remove(KeyOf(surface));
            banked.Remove(KeyOf(surface));
            return true;
        }
        if (stoning ? !IsFloorBlock(ba.GetBlock(surface)) : Plan(surface, target, deep.Contains(KeyOf(surface)) ? Grounds.Foundation : RoadPlan.MaxLevelling) == null) return false;

        var p = surface.Copy();
        if (target < surface.Y)
            for (int y = surface.Y; y >= target; y--)
            {
                p.Y = y;
                dug.AddRange(dropsOf(p));
                ba.SetBlock(0, p);
            }
        // Earth goes on at the road's height; a low cell is filled up to it, a level one has its top block replaced
        for (int y = target > surface.Y ? surface.Y + 1 : target; y <= target; y++)
        {
            p.Y = y;
            ba.SetBlock(block.BlockId, p);
        }
        for (int i = 0; i < ClearHeight; i++)   // plants, bushes and loose stones over the road
        {
            p.Y = target + 1 + i;
            if (ba.GetBlock(p).Id != 0 && Clearable(ba.GetBlock(p))) ba.SetBlock(0, p);
        }
        Spend(earth, need);
        if (cache.TryGetValue(town.Id, out var c)) c.cells.RemoveAll(q => q.X == surface.X && q.Z == surface.Z);
        targets.Remove(KeyOf(surface));
        if (stone.Remove(KeyOf(surface)))
        {
            int day = (int)api.World.Calendar.TotalDays;
            stoned[town.Id] = (day, (stoned.TryGetValue(town.Id, out var s) && s.day == day ? s.laid : 0) + 1);
            cache.Remove(town.Id);
        }
        return true;
    }

    /// <summary>Hangs ladders up a path's face, from just above the foot to the top, as far as the ladders in hand go.</summary>
    private bool Hang(TownData town, BlockPos foot, int top, int side, IReadOnlyList<ItemSlot> goods)
    {
        var digging = api.ModLoader.GetModSystem<VintageTownsModSystem>().Digging;
        var ba = api.World.BlockAccessor;
        var p = foot.Copy();
        for (p.Y = foot.Y + 1; p.Y <= top; p.Y++)
        {
            if (DigFinder.IsLadderBlock(ba.GetBlock(p))) continue;
            var slot = goods.FirstOrDefault(s => !s.Empty);
            if (slot == null) return false;
            if (ba.GetBlock(p).Id != 0 && Clearable(ba.GetBlock(p))) ba.SetBlock(0, p);
            if (digging?.PlaceLadder(p, side, slot.Itemstack!) != true)
            {
                api.Logger.Notification("[VintageTowns] No ladder could be hung at {0} (side {1})", new BlockCoord(p.X, p.Y, p.Z), side);
                return false;
            }
            slot.TakeOut(1);
            slot.MarkDirty();
        }
        if (cache.TryGetValue(town.Id, out var c)) c.cells.RemoveAll(q => q.X == foot.X && q.Z == foot.Z);
        ladders.Remove(KeyOf(foot));
        return true;
    }

    private static void Spend(IReadOnlyList<ItemSlot> goods, int count)
    {
        foreach (var slot in goods)
        {
            if (count == 0) break;
            if (slot.Empty) continue;
            int take = System.Math.Min(count, slot.StackSize);
            slot.TakeOut(take);
            slot.MarkDirty();
            count -= take;
        }
    }

    private bool Buried(BlockPos surface, int top) => api.World.GetEntitiesAround(surface.ToVec3d().Add(0.5, 1, 0.5), 2, Grounds.Foundation + 1,
            e => e is EntityAgent { Alive: true } && !(e is Entities.EntityTownsperson && top - surface.Y <= 1))
        .Any(e => System.Math.Abs(e.Pos.X - surface.X - 0.5) < 0.8 && System.Math.Abs(e.Pos.Z - surface.Z - 0.5) < 0.8 && e.Pos.Y < top + 1 && e.Pos.Y + e.SelectionBox.Height > surface.Y + 1);

    /// <summary>
    /// Keeps packed earth coming for the road (decision 398): if road is left to pave and the chests hold soil that can be packed, order
    /// enough crafts to cover what is missing, a few at a time. Does nothing while an earth order stands.
    /// </summary>
    public void EnsureEarthOrder(TownData town, Crafting.CraftOrders orders)
    {
        var (cells, _, _) = Remaining(town);
        EnsureCellarOrder(town, orders);
        EnsureFenceOrder(town, orders);
        if (cellars.ContainsKey(town.Id) || Fencing(town) != null) return;
        if (Lidding(town)) return;   // the dirt comes from what has been dug
        // Soil is wanted for the raised plots before the road takes it (decision 633)
        if (town.SoilPlots.Count > 0 && SoilPlotWork.Missing(api.World, town).Any()) return;
        if (Covering(town))
        {
            int hay = 0, grass = 0;
            foreach (var storage in town.Holdings)
                if (TownStorage.Inventory(api.World, storage) is { } held)
                    foreach (var s in held)
                    {
                        if (IsHay(s.Itemstack)) hay += s.StackSize;
                        else if (s.Itemstack?.Collectible.Code.Path == "drygrass") grass += s.StackSize;
                    }
            int make = System.Math.Min(System.Math.Min(cells.Count - hay, grass / 8), 10);
            if (make > 0 && !orders.For(town).Any(o => o.RecipeId == "hay")) orders.Add(town, "hay", make);
            return;
        }
        if (Stoning(town)) { EnsureStoneOrder(town, cells.Count, orders); return; }
        if (Laddering(town))
        {
            // Seven sticks make three; the town's sticks allow or not when someone comes to make them
            int held = town.Holdings.Select(s => TownStorage.Inventory(api.World, s)).Where(i => i != null)
                .Sum(i => i!.Where(s => DigFinder.IsLadder(s.Itemstack)).Sum(s => s.StackSize));
            int short_ = cells.Sum(NeedOf) - held;
            if (short_ > 0 && !orders.For(town).Any(o => o.RecipeId == "ladder")) orders.Add(town, "ladder", (short_ + 2) / 3);
            return;
        }
        if (Walling(town) && EnsureWallOrder(town, cells.Sum(NeedOf), orders)) return;
        if (cells.Count == 0 || orders.For(town).Any(o => o.RecipeId == "packeddirt")) return;
        var soilRule = Core.Crafting.Recipes.Find("packeddirt")!.Inputs[0];
        int packed = 0, soil = 0;
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(api.World, storage) is { } inv)
                foreach (var slot in inv)
                {
                    if (slot.Empty) continue;
                    string code = slot.Itemstack.Collectible.Code.ToString();
                    if (code == "game:packeddirt") packed += slot.StackSize;
                    else if (soilRule.Matches(code)) soil += slot.StackSize;
                }
        int need = cells.Sum(NeedOf) - packed;
        int crafts = System.Math.Min(System.Math.Min((need + 5) / 6, soil / 6), 10);
        if (need <= 0 || crafts <= 0) return;
        orders.Add(town, "packeddirt", crafts);
        api.Logger.Notification("[VintageTowns] Road: {0} cells to pave, {1} packed earth and {2} soil in store: ordered {3} batches of packed earth", cells.Count, packed, soil, crafts);
    }

    /// <summary>Ladders and a hay block for the cellar, ordered when it is waiting for them.</summary>
    private void EnsureCellarOrder(TownData town, Crafting.CraftOrders orders)
    {
        var (stage, _) = CellarWork.Next(api.World.BlockAccessor, town);
        if (stage is CellarWork.Stage.Done)
        {
            // The small cellars and the great one: only what one of them is waiting for
            var waiting = CellarWork.Waiting(api.World.BlockAccessor, town);
            void Order(CellarWork.Stage step, string recipe, int runs)
            {
                if (waiting.Contains(step) && !CellarWork.Supplied(api, town, step) && !orders.For(town).Any(o => o.RecipeId.StartsWith(recipe))) orders.Add(town, recipe, runs);
            }
            Order(CellarWork.Stage.Ladder, "ladder", 1);
            Order(CellarWork.Stage.Trapdoor, "hay", 1);
            Order(CellarWork.Stage.Container, "basket-sticks", 1);
            Order(CellarWork.Stage.Door, "door", 2);
            return;
        }
        if (stage is CellarWork.Stage.Container || CellarWork.Supplied(api, town, stage) && stage != CellarWork.Stage.Dig) return;
        if (!CellarWork.Supplied(api, town, CellarWork.Stage.Ladder) && !orders.For(town).Any(o => o.RecipeId == "ladder")) orders.Add(town, "ladder", 1);
        if (!CellarWork.Supplied(api, town, CellarWork.Stage.Trapdoor) && !orders.For(town).Any(o => o.RecipeId == "hay")) orders.Add(town, "hay", 1);
    }

    /// <summary>Rammed earth for retaining walls. False when there is too little packed earth for it, so that gets ordered first.</summary>
    private bool EnsureWallOrder(TownData town, int need, Crafting.CraftOrders orders)
    {
        if (orders.For(town).Any(o => o.RecipeId == "rammed")) return true;
        int made = 0, packed = 0;
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(api.World, storage) is { } inv)
                foreach (var slot in inv)
                    if (!slot.Empty) { if (IsRammed(slot.Itemstack)) made += slot.StackSize; else if (IsEarth(slot.Itemstack)) packed += slot.StackSize; }
        if (need <= made) return true;
        int crafts = System.Math.Min(System.Math.Min((need - made + 5) / 6, packed / 6), 10);
        if (crafts <= 0) return false;
        orders.Add(town, "rammed", crafts);
        return true;
    }

    /// <summary>Stone path for the square: four stones and a block of soil each, a few at a time as the stone comes in.</summary>
    private void EnsureStoneOrder(TownData town, int cells, Crafting.CraftOrders orders)
    {
        if (orders.For(town).Any(o => o.RecipeId == "stonepath")) return;
        int made = 0, stones = 0, soil = 0;
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(api.World, storage) is { } inv)
                foreach (var slot in inv)
                {
                    if (slot.Empty) continue;
                    if (IsStonePath(slot.Itemstack)) made += slot.StackSize;
                    else if (slot.Itemstack.Collectible.Code is { Domain: "game" } c)
                    {
                        if (c.Path.StartsWith("stone-")) stones += slot.StackSize;
                        else if (c.Path.StartsWith("soil-")) soil += slot.StackSize;
                    }
                }
        int crafts = System.Math.Min(System.Math.Min(cells - made, System.Math.Min(stones / 4, soil)), 10);
        if (crafts <= 0) return;
        orders.Add(town, "stonepath", crafts);
        api.Logger.Notification("[VintageTowns] Square: {0} cells to stone, {1} stones and {2} soil in store: ordered {3} stone path", cells, stones, soil, crafts);
    }

    public static bool IsEarth(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path == "packeddirt";
}
