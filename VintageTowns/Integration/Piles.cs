using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// The building pile in the game (decisions 402 to 404): sets up the chest and ground-stack cells, counts what the pile holds, works out
/// with <see cref="Stockpile"/> what still has to be carried over, and keeps track of goods already on their way so nothing is asked
/// for twice. Goods the game stacks on the ground lie in the cells; everything else waits in the pile chest. The pile chest is not
/// ordinary storage: nobody fetches from it or puts away into it except the hauling.
/// </summary>
public class Piles
{
    public const int WantedCells = 6;
    private const long ClaimMs = 5 * 60_000;
    private const int HaulMax = 64;

    private readonly ICoreServerAPI api;
    private readonly Dictionary<string, List<(string code, int count, long until)>> claims = new();

    public Piles(ICoreServerAPI api) => this.api = api;

    private long Now => api.World.ElapsedMilliseconds;
    private static BlockPos Pos(BlockCoord c) => new(c.X, c.Y, c.Z);

    // ---- setting up -------------------------------------------------------------------------------------------------------------

    /// <summary>The parts of whatever is staked (decision 374).</summary>
    public IReadOnlyList<Part> PartsOf(TownData town)
    {
        if (town.Site == null) return System.Array.Empty<Part>();   // nothing staked, nothing collected (decision 469)
        var parts = Stockpile.For(Design.Of(town.Site?.Building ?? ""), WallsArePlanks(town));
        // A staked site also needs packed earth for its floor, and needs it first (decision 409)
        var work = api.ModLoader.GetModSystem<VintageTownsModSystem>().SiteWork;
        int floor = work?.EarthNeeded(town) ?? 0;
        if (town.Site != null && work != null)
        {
            // Walls and doors already standing are no longer asked for
            var (walls, doors, built, _) = work.Shell(town);
            if (walls.Count + built > 0)
                parts = parts.Select(p => p.Code == "game:rammed-light-plain" ? p with { Count = walls.Count }
                    : p.Code == "game:plank-*" ? p with { Count = walls.Count * WallPlan.PlanksPerBlock }
                    : p.Code == "game:door-crude" ? p with { Count = doors.Count } : p).Where(p => p.Count > 0).ToList();
            var (roof, beds) = work.Top(town);
            if (built > 0)
                parts = parts.Select(p => p.Code.StartsWith("game:slantedroofing-") ? p with { Count = roof.Count(r => !r.cell.Ridge) }
                    : p.Code.StartsWith("game:slantedroofingridge-") ? p with { Count = roof.Count(r => r.cell.Ridge) }
                    : p.Code.StartsWith("game:bed-") ? p with { Count = beds.Count } : p).Where(p => p.Count > 0).ToList();
        }
        return floor > 0 ? parts.Prepend(new Part("game:packeddirt", floor, false)).ToList() : parts;
    }

    private static bool IsPlank(string code) => code.StartsWith("game:plank-", StringComparison.Ordinal);

    /// <summary>Whether a saw is in the town's chests or someone's bag (tools are held and worn, not used up).</summary>
    private bool HasSaw(TownData town)
    {
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(api.World, storage) is { } inv && inv.Any(s => s.Itemstack?.Collectible?.Tool == EnumTool.Saw)) return true;
        return api.World.LoadedEntities.Values.OfType<EntityTownsperson>().Any(tp =>
            tp.Carry != null && tp.Carry.Any(s => s.Itemstack?.Collectible?.Tool == EnumTool.Saw) || tp.RightHandItemSlot?.Itemstack?.Collectible?.Tool == EnumTool.Saw);
    }

    /// <summary>Planks for the walls when the town holds a saw or planks (in the pile or the chests); rammed earth before that (decision 406).</summary>
    private bool WallsArePlanks(TownData town) =>
        Held(town).Keys.Any(IsPlank) || Stored(town).Keys.Any(IsPlank) || HasSaw(town);

    /// <summary>Starts the pile: beside the staked site, else beside the civic site, or beside <paramref name="near"/>.</summary>
    public string Start(TownData town, BlockPos near, bool here)
    {
        if (town.Pile != null) return $"{town.Name} already has a pile (chest at {town.Pile.Chest}). Remove it first to move it.";
        var ba = api.World.BlockAccessor;
        (BlockPos chest, List<BlockCoord> cells)? spot = null;
        if (!here && town.Site != null) spot = BySite(town, 2);
        else if (!here && town.Layout is { Valid: true } ld && TownLayout.FromData(ld).Civic is { } civic)
            spot = RoadSpot(town, civic.MidX, civic.MidZ, 2) ?? Lay(new BlockPos(civic.X - 3, 0, civic.Z + 1), 0, 1, new(), 2);
        else spot = Lay(new BlockPos(near.X + 2, 0, near.Z), 1, 0, new(), 2);
        if (spot is not { } found) return "There is no free, flat ground there for the pile chest and two stacks.";
        if (api.World.GetBlock(new AssetLocation("game:chest-east")) is not { } chestBlock) return "No chest block in this game.";

        ba.SetBlock(chestBlock.BlockId, found.chest);
        town.Pile = new PileData { Chest = new BlockCoord(found.chest.X, found.chest.Y, found.chest.Z), Cells = found.cells };
        Note(town);
        planCache.Clear();
        return $"Pile started: chest at {town.Pile.Chest}, {found.cells.Count} stack cell(s). "
            + (town.Site == null ? "Nothing is staked, so nothing is collected until something is." : $"It is collecting for the {town.Pile.Building}.");
    }

    private void Note(TownData town)
    {
        if (town.Pile == null || town.Site == null) return;
        town.Pile.Building = town.Site.Building;
        town.Pile.SiteX = town.Site.Area.X;
        town.Pile.SiteZ = town.Site.Area.Z;
    }

    /// <summary>A chest and at least <paramref name="need"/> stack cells in a line from <paramref name="origin"/>, off the keep-off ground.</summary>
    private (BlockPos chest, List<BlockCoord> cells)? Lay(BlockPos origin, int dx, int dz, List<Rect> keepOff, int need, bool offPaths = false)
    {
        var ba = api.World.BlockAccessor;
        if (ba.GetChunkAtBlockPos(origin) == null || keepOff.Any(r => r.Contains(origin.X, origin.Z))) return null;
        origin.Y = ba.GetTerrainMapheightAt(origin) + 1;
        if (offPaths && Paved(ba, origin.DownCopy())) return null;
        if (!Clear(ba, origin) || !ba.GetBlock(origin.DownCopy()).SideSolid[BlockFacing.UP.Index]) return null;
        var cells = new List<BlockCoord>();
        for (int i = 2; i <= 14 && cells.Count < WantedCells; i++)
        {
            var p = new BlockPos(origin.X + dx * i, 0, origin.Z + dz * i);
            if (ba.GetChunkAtBlockPos(p) == null) break;
            if (keepOff.Any(r => r.Contains(p.X, p.Z))) continue;
            p.Y = ba.GetTerrainMapheightAt(p) + 1;
            if (Math.Abs(p.Y - origin.Y) > 1 || !Clear(ba, p)) continue;
            if (!ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] || offPaths && Paved(ba, p.DownCopy())) continue;
            cells.Add(new BlockCoord(p.X, p.Y, p.Z));
        }
        return cells.Count < need ? null : (origin, cells);
    }

    private static bool Paved(IBlockAccessor ba, BlockPos p) =>
        ba.GetBlock(p).Code?.Path is { } path && (path == "packeddirt" || path.StartsWith("stonepath"));

    /// <summary>Ground the pile stays off: buildings, the site, the cellar and the square.</summary>
    private static List<Rect> KeepOff(TownData town)
    {
        var keepOff = town.Built.Append(town.Site!).Where(b => b != null).Select(b => new Rect(b.Area.X, b.Area.Z, b.Area.Width, b.Area.Depth)).ToList();
        if (town.Cellar is { } k) keepOff.Add(new Rect(k.X - 1, k.Z - 1, Core.Building.Cellar.Outline, Core.Building.Cellar.Outline));
        if (town.Layout is { Valid: true } data) keepOff.Add(TownLayout.FromData(data).Square);
        return keepOff;
    }

    /// <summary>
    /// A place on the road's outer verge, as near (<paramref name="x"/>, <paramref name="z"/>) as there is one (decision 470). The
    /// verges are never built on, so there is nearly always room; the outer row keeps off the paving and the torches.
    /// </summary>
    private (BlockPos chest, List<BlockCoord> cells)? RoadSpot(TownData town, int x, int z, int need)
    {
        if (town.Layout is not { Valid: true } data) return null;
        var keepOff = KeepOff(town);
        var starts = new List<(int x, int z, int dx, int dz)>();
        foreach (var arm in TownLayout.FromData(data).RoadArms)
        {
            bool along = arm.Width >= arm.Depth;
            if (along)
                for (int a = arm.X; a <= arm.MaxX - 3; a++) { starts.Add((a, arm.Z, 1, 0)); starts.Add((a, arm.MaxZ, 1, 0)); }
            else
                for (int a = arm.Z; a <= arm.MaxZ - 3; a++) { starts.Add((arm.X, a, 0, 1)); starts.Add((arm.MaxX, a, 0, 1)); }
        }
        foreach (var s in starts.OrderBy(s => Math.Abs(s.x - x) + Math.Abs(s.z - z)))
            if (Lay(new BlockPos(s.x, 0, s.z), s.dx, s.dz, keepOff, need, true) is { } found) return found;
        return null;
    }

    /// <summary>The road first; along a side of the staked site where there is no road to use.</summary>
    private (BlockPos chest, List<BlockCoord> cells)? BySite(TownData town, int need)
    {
        var a = town.Site!.Area;
        return RoadSpot(town, a.X + a.Width / 2, a.Z + a.Depth / 2, need) ?? BesideSite(town, need);
    }

    /// <summary>A place for the pile along one side of the staked site: west first, then east, north and south.</summary>
    private (BlockPos chest, List<BlockCoord> cells)? BesideSite(TownData town, int need)
    {
        var a = town.Site!.Area;
        var keepOff = KeepOff(town);
        if (town.Layout is { Valid: true } data) keepOff.AddRange(TownLayout.FromData(data).RoadArms);
        foreach (int out_ in new[] { 3, 4, 5 })
            foreach (var (x, z, dx, dz) in new[]
            {
                (a.X - out_, a.Z, 0, 1), (a.X + a.Width - 1 + out_, a.Z, 0, 1),
                (a.X, a.Z - out_, 1, 0), (a.X, a.Z + a.Depth - 1 + out_, 1, 0),
            })
                if (Lay(new BlockPos(x, 0, z), dx, dz, keepOff, need) is { } found) return found;
        return null;
    }

    private string complained = "";

    /// <summary>
    /// Moves the pile, goods and all, to a newly staked site (decision 469). It waits where it is until there is a place with room
    /// for every stack, so nothing is left behind.
    /// </summary>
    public void Follow(TownData town)
    {
        if (town.Pile is not { } pile || town.Site is not { } site) return;
        if (pile.SiteX == site.Area.X && pile.SiteZ == site.Area.Z) return;
        var ba = api.World.BlockAccessor;
        if (ba.GetChunkAtBlockPos(Pos(pile.Chest)) == null || ba.GetChunkAtBlockPos(new BlockPos(site.Area.X, pile.Chest.Y, site.Area.Z)) == null) return;

        var full = pile.Cells.Where(c => GroundStacks.Slot(ba, Pos(c)) != null).ToList();
        if (BySite(town, Math.Max(2, full.Count)) is not { } spot
            || api.World.GetBlock(new AssetLocation("game:chest-east")) is not { } chestBlock)
        {
            string key = town.Id + site.Area.X + "," + site.Area.Z;
            if (complained != key) api.Logger.Notification("[VintageTowns] {0}: no room beside the {1} for the building pile; it stays put", town.Name, site.Building);
            complained = key;
            return;
        }
        // Not worth moving for a few blocks
        int Away(int x, int z) => Math.Abs(x - (site.Area.X + site.Area.Width / 2)) + Math.Abs(z - (site.Area.Z + site.Area.Depth / 2));
        if (Away(pile.Chest.X, pile.Chest.Z) <= Away(spot.chest.X, spot.chest.Z) + 8) { Note(town); planCache.Clear(); return; }

        ba.SetBlock(chestBlock.BlockId, spot.chest);
        var moved = new BlockCoord(spot.chest.X, spot.chest.Y, spot.chest.Z);
        if (TownStorage.Inventory(api.World, pile.Chest) is { } old && TownStorage.Inventory(api.World, moved) is { } inv)
        {
            for (int i = 0; i < old.Count && i < inv.Count; i++)
                if (old[i] is { Empty: false } from && inv[i] is { } into) { from.TryPutInto(api.World, into, from.StackSize); from.MarkDirty(); into.MarkDirty(); }
            if (old.All(s => s.Empty)) ba.SetBlock(0, Pos(pile.Chest));
        }
        int cell = 0;
        foreach (var from in full)
        {
            if (GroundStacks.Take(api.World, Pos(from), 999) is not { } goods) continue;
            var to = spot.cells[cell++];
            int laid = GroundStacks.Add(api.World, Pos(to), goods.Clone(), out _);
            goods.StackSize -= laid;
            if (goods.StackSize <= 0) continue;
            var rest = new DummySlot(goods);
            TownStorage.DepositSlot(api.World, moved, rest);
            if (!rest.Empty) api.World.SpawnItemEntity(rest.Itemstack, spot.chest.ToVec3d().Add(0.5, 1, 0.5));
        }
        pile.Chest = moved;
        pile.Cells = spot.cells;
        Note(town);
        planCache.Clear();
        api.Logger.Notification("[VintageTowns] {0}: the building pile moved to {1}, beside the {2}", town.Name, moved, pile.Building);
    }

    /// <summary>Whether a cell can take a block: empty air, or a plant that is cleared away first.</summary>
    private static bool Clear(IBlockAccessor ba, BlockPos p)
    {
        var b = ba.GetBlock(p);
        if (b.Id == 0) return !ba.GetBlock(p, BlockLayersAccess.Fluid).IsLiquid();
        if (b.Replaceable < 6000 || b.IsLiquid()) return false;
        ba.SetBlock(0, p);
        return true;
    }

    /// <summary>Takes the pile away: ground stacks are picked up and dropped where they lay, the chest's goods likewise.</summary>
    public string Remove(TownData town)
    {
        if (town.Pile == null) return $"{town.Name} has no pile.";
        var ba = api.World.BlockAccessor;
        foreach (var cell in town.Pile.Cells)
            if (GroundStacks.Take(api.World, Pos(cell), 999) is { } got) api.World.SpawnItemEntity(got, Pos(cell).ToVec3d().Add(0.5, 0.2, 0.5));
        if (TownStorage.Inventory(api.World, town.Pile.Chest) is { } inv)
            foreach (var slot in inv.Where(s => !s.Empty).ToList()) api.World.SpawnItemEntity(slot.TakeOutWhole(), Pos(town.Pile.Chest).ToVec3d().Add(0.5, 0.5, 0.5));
        ba.SetBlock(0, Pos(town.Pile.Chest));
        town.Pile = null;
        planCache.Clear();
        claims.Clear();
        return "Pile removed; its goods were dropped on the ground.";
    }

    // ---- counting ---------------------------------------------------------------------------------------------------------------

    /// <summary>What lies in the pile (chest and ground stacks), by code.</summary>
    public Dictionary<string, int> Held(TownData town)
    {
        var held = new Dictionary<string, int>();
        if (town.Pile == null) return held;
        void Count(ItemStack? s) { if (s != null) held[s.Collectible.Code.ToString()] = held.GetValueOrDefault(s.Collectible.Code.ToString()) + s.StackSize; }
        if (TownStorage.Inventory(api.World, town.Pile.Chest) is { } inv) foreach (var slot in inv) Count(slot.Itemstack);
        foreach (var cell in town.Pile.Cells) Count(GroundStacks.Slot(api.World.BlockAccessor, Pos(cell))?.Itemstack);
        return held;
    }

    /// <summary>What the ordinary chests hold, by code.</summary>
    private Dictionary<string, int> Stored(TownData town)
    {
        var held = new Dictionary<string, int>();
        foreach (var storage in town.Holdings)
            if (TownStorage.Inventory(api.World, storage) is { } inv)
                foreach (var slot in inv)
                    if (!slot.Empty) { string c = slot.Itemstack.Collectible.Code.ToString(); held[c] = held.GetValueOrDefault(c) + slot.StackSize; }
        return held;
    }

    /// <summary>Goods people have been sent to carry to the pile and not yet put down. Counted once (decision 402).</summary>
    private Dictionary<string, int> OnTheWay()
    {
        long now = Now;
        var way = new Dictionary<string, int>();
        foreach (var list in claims.Values)
        {
            list.RemoveAll(c => c.until < now);
            foreach (var (code, count, _) in list) way[code] = way.GetValueOrDefault(code) + count;
        }
        return way;
    }

    /// <summary>Whether there are goods in the chests that the plan wants carried to the pile and nobody is already fetching.</summary>
    /// <summary>Whether the pile still needs raw goods nobody holds or is bringing, of this kind (a code prefix such as "game:soil"): they have to be dug, cut or felled.</summary>
    public bool WantsRaw(TownData town, string codePrefix) =>
        town.Pile != null && Plan(town)!.Gather.Any(g => g.pattern.StartsWith(codePrefix, StringComparison.Ordinal));

    public bool HasHaul(TownData town) => town.Pile != null && Plan(town)!.Haul.Count > 0;

    private readonly Dictionary<string, (long at, StockPlan plan)> planCache = new();

    /// <summary>The plan, worked out at most every 3 seconds per town (it counts every chest) and again at once when a load is claimed.</summary>
    public StockPlan? Plan(TownData town)
    {
        if (town.Pile == null) return null;
        if (planCache.TryGetValue(town.Id, out var c) && Now - c.at < 3000) return c.plan;
        var plan = Stockpile.Plan(PartsOf(town), Held(town), OnTheWay(), Stored(town), HasSaw(town) ? new HashSet<string> { "saw" } : null);
        planCache[town.Id] = (Now, plan);
        return plan;
    }

    public string Describe(TownData town)
    {
        if (town.Pile == null) return "";
        var plan = Plan(town)!;
        var held = Held(town);
        var sb = new System.Text.StringBuilder();
        int need = PartsOf(town).Sum(p => p.Count), have = PartsOf(town).Sum(p => Math.Min(p.Count, held.GetValueOrDefault(p.Code)));
        sb.AppendLine(town.Site == null
            ? $"Pile at {town.Pile.Chest}: nothing is staked, so nothing is being collected. {held.Values.Sum()} goods held"
            : $"Pile for the {town.Site.Building} at {town.Pile.Chest}: {have} of {need} parts in place, {held.Values.Sum()} goods held in all");
        foreach (var kv in held.OrderBy(k => k.Key, StringComparer.Ordinal)) sb.AppendLine($"  holds {kv.Value} {kv.Key}");
        foreach (var (code, n) in plan.Haul) sb.AppendLine($"  to carry over from the chests: {n} {code}");
        foreach (var (id, batches) in plan.Make) sb.AppendLine($"  to make on site: {batches} batch(es) of {id}");
        foreach (var (pat, n) in plan.Gather) sb.AppendLine($"  still to gather: {n} {pat}");
        var way = OnTheWay();
        foreach (var kv in way) sb.AppendLine($"  on the way: {kv.Value} {kv.Key}");
        if (plan.Done) sb.AppendLine("  nothing more is needed");
        return sb.ToString().TrimEnd();
    }

    // ---- hauling ----------------------------------------------------------------------------------------------------------------

    /// <summary>The next load to carry to the pile: the nearest chest holding goods the plan wants moved. The load is claimed so nobody else fetches it too.</summary>
    public (BlockCoord chest, string code, int count)? NextHaul(TownData town, string npcId, Vec3d from)
    {
        if (town.Pile == null) return null;
        var plan = Plan(town)!;
        (BlockCoord, string, int)? best = null;
        double bestDist = double.MaxValue;
        foreach (var (code, n) in plan.Haul)
        {
            var found = TownStorage.FindNearest(api.World, town, from, s => s.Collectible.Code.ToString() == code);
            if (found == null) continue;
            double d = found.Value.storage.DistanceSq(from.X, from.Y, from.Z);
            if (d < bestDist) { bestDist = d; best = (found.Value.storage, code, Math.Min(n, HaulMax)); }
        }
        if (best is not { } b) return null;
        Claim(npcId, b.Item2, b.Item3);
        return b;
    }

    /// <summary>Whether this person has a load for the pile to fetch or put down.</summary>
    public bool HasClaim(string npcId) => claims.TryGetValue(npcId, out var list) && list.Any(c => c.until >= Now);

    private void Claim(string npcId, string code, int count)
    {
        // One load at a time per person: a new claim replaces an old one that was never picked up
        claims[npcId] = new() { (code, count, Now + ClaimMs) };
        planCache.Clear();
    }

    public void Unclaim(string npcId) { claims.Remove(npcId); planCache.Clear(); }

    /// <summary>The load was fetched: the claim shrinks to what was really taken (the chest held less than asked), 0 drops it.</summary>
    public void Took(string npcId, int got)
    {
        if (got <= 0 || !claims.TryGetValue(npcId, out var list) || list.Count == 0) { claims.Remove(npcId); planCache.Clear(); return; }
        var (code, _, until) = list[0];
        claims[npcId] = new() { (code, got, until) };
        planCache.Clear();
    }

    /// <summary>Whether this person was sent to carry something to the pile and still has it in the bag.</summary>
    public bool Carrying(string npcId, EntityTownsperson tp)
    {
        if (!claims.TryGetValue(npcId, out var list)) return false;
        list.RemoveAll(c => c.until < Now);
        return tp.Carry != null && tp.Carry.Any(s => !s.Empty && list.Any(c => c.code == s.Itemstack.Collectible.Code.ToString()));
    }

    /// <summary>Puts what the person carries for the pile into it: ground stacks for goods the game stacks, the chest for the rest. Returns how many.</summary>
    public int Receive(TownData town, EntityTownsperson tp, string npcId)
    {
        if (town.Pile == null || !claims.TryGetValue(npcId, out var list)) return 0;
        var codes = list.Select(c => c.code).ToHashSet();
        int moved = 0;
        foreach (var slot in tp.Carry!.Where(s => !s.Empty && codes.Contains(s.Itemstack.Collectible.Code.ToString())).ToList())
        {
            moved += PutOnStacks(town.Pile, slot);
            if (!slot.Empty) moved += TownStorage.DepositSlot(api.World, town.Pile.Chest, slot);
            slot.MarkDirty();
        }
        claims.Remove(npcId); planCache.Clear();
        return moved;
    }

    private int PutOnStacks(PileData pile, ItemSlot source)
    {
        var ba = api.World.BlockAccessor;
        int moved = 0;
        // Cells already holding this kind first, then empty ones
        foreach (var cell in pile.Cells.OrderBy(c => GroundStacks.Slot(ba, Pos(c)) == null ? 1 : 0))
        {
            if (source.Empty) break;
            var there = GroundStacks.Slot(ba, Pos(cell));
            if (there != null && there.Itemstack!.Collectible.Code != source.Itemstack!.Collectible.Code) continue;
            int n = GroundStacks.Add(api.World, Pos(cell), source.Itemstack.Clone(), out string why);
            if (n > 0) { source.TakeOut(n); moved += n; }
            else if (why.Contains("cannot lie")) break;     // not a ground-stack good: the chest takes it
        }
        return moved;
    }
}
