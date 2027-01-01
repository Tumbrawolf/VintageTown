using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>A block the miner is to take next, and where to stand to take it.</summary>
public record MineTarget(BlockCoord Block, BlockCoord Stand, bool Ore, int Column);

/// <summary>The mine in the world (decision 577): finding ore, laying a safe cutting to it, and saying what to dig next.</summary>
public static class MineWork
{
    private static string Path(Block b) => b.Code is { Domain: "game" } c ? c.Path : "";

    public static bool IsOre(Block b) => MetalOf(b, "ore-") != null;
    public static bool IsLoose(Block b) => MetalOf(b, "looseores-") != null;

    /// <summary>The metal in a block of ore, or in loose pieces; null for anything else.</summary>
    private static string? MetalOf(Block b, string start) => Path(b) is var p && p.StartsWith(start) ? Metals.Of(p) : null;

    internal static bool Ground(string p) => p.StartsWith("rock-") || p.StartsWith("soil-") || p.StartsWith("sand-") || p.StartsWith("gravel-")
        || p.StartsWith("ore-") || p.StartsWith("rawclay-") || p.StartsWith("peat-") || p.StartsWith("crackedrock-") || p.StartsWith("regolith-")
        || p.StartsWith("forestfloor") || p.StartsWith("bonysoil") || p.StartsWith("muddygravel") || p.StartsWith("sludgygravel") || p.StartsWith("snow");

    /// <summary>Something that stands in the way of walking and so has to be dug out.</summary>
    internal static bool Fills(Block b) => b.Id != 0 && b.CollisionBoxes is { Length: > 0 };

    private static BlockPos At(BlockCoord c) => new(c.X, c.Y, c.Z);
    private static BlockCoord Of(BlockPos p) => new(p.X, p.Y, p.Z);

    private static int? SurfaceY(IBlockAccessor ba, int x, int z) =>
        ba.GetChunkAtBlockPos(new BlockPos(x, 1, z)) == null ? null : ba.GetTerrainMapheightAt(new BlockPos(x, 1, z));

    /// <summary>
    /// The vein an ore block belongs to, tracing it the first time any of it is met. More of a known vein, met as more land is
    /// loaded, is added to it.
    /// </summary>
    public static VeinData VeinOf(IBlockAccessor ba, TownData town, BlockCoord ore, ILogger log)
    {
        foreach (var vein in town.Veins)
            if (vein.Cells.Contains(ore)) return vein;
        string? metal = MetalOf(ba.GetBlock(At(ore)), "ore-");
        var cells = Mining.Vein(ore, c => c.Y >= 2 && metal != null && MetalOf(ba.GetBlock(At(c)), "ore-") == metal);
        var all = cells.ToHashSet();
        var known = town.Veins.FirstOrDefault(v => v.Cells.Any(all.Contains));
        if (known == null) town.Veins.Add(known = new VeinData());
        known.Cells.AddRange(cells.Except(known.Cells).ToList());
        log.Notification("[VintageTowns] {0}: a {4} vein of {1} at {2}, {3} of it for the town", town.Name, known.Cells.Count, ore, known.Left, metal ?? "lost");
        return known;
    }

    private const int Cube = 32;
    private static readonly List<int> kinds = new();

    /// <summary>
    /// Every ore block in a box. The game keeps a list of what each 32 block cube holds, so a cube with no ore in it is passed
    /// over without reading it (decision 588).
    /// </summary>
    public static void OresIn(IBlockAccessor ba, BlockPos min, BlockPos max, Action<Block, int, int, int> found)
    {
        var p = new BlockPos(0, 0, 0);
        for (int cx = min.X / Cube; cx <= max.X / Cube; cx++)
            for (int cy = min.Y / Cube; cy <= max.Y / Cube; cy++)
                for (int cz = min.Z / Cube; cz <= max.Z / Cube; cz++)
                {
                    if (ba.GetChunk(cx, cy, cz) is not { } chunk) continue;
                    chunk.Unpack_ReadOnly();
                    kinds.Clear();
                    chunk.Data.FuzzyListBlockIds(kinds);
                    if (!kinds.Any(id => Path(ba.GetBlock(id)).StartsWith("ore-"))) continue;
                    for (int x = Math.Max(min.X, cx * Cube); x <= Math.Min(max.X, cx * Cube + Cube - 1); x++)
                        for (int y = Math.Max(min.Y, cy * Cube); y <= Math.Min(max.Y, cy * Cube + Cube - 1); y++)
                            for (int z = Math.Max(min.Z, cz * Cube); z <= Math.Min(max.Z, cz * Cube + Cube - 1); z++)
                            {
                                var block = ba.GetBlock(p.Set(x, y, z));
                                if (Path(block).StartsWith("ore-")) found(block, x, y, z);
                            }
                }
    }

    /// <summary>
    /// The shallowest copper ore under the land around a place, no further down than asked; null when there is none, or the land
    /// is not loaded.
    /// </summary>
    public static BlockCoord? FindOre(IBlockAccessor ba, int cx, int cz, int radius, int depth, System.Func<BlockCoord, bool> skip, ICollection<string> metals)
    {
        BlockCoord? best = null;
        int bestScore = int.MaxValue;
        var tops = new Dictionary<(int, int), int>();
        for (int x = cx - radius; x <= cx + radius; x++)
            for (int z = cz - radius; z <= cz + radius; z++)
                if (SurfaceY(ba, x, z) is { } top) tops[(x, z)] = top;
        if (tops.Count == 0) return null;
        var min = new BlockPos(cx - radius, Math.Max(2, tops.Values.Min() - depth), cz - radius);
        var max = new BlockPos(cx + radius, tops.Values.Max(), cz + radius);
        OresIn(ba, min, max, (block, x, y, z) =>
        {
            if (MetalOf(block, "ore-") is not { } metal || !metals.Contains(metal) || !tops.TryGetValue((x, z), out int top)) return;
            int down = top - y;
            if (down < 0 || down > depth) return;
            var at = new BlockCoord(x, y, z);
            int score = down * 4 + Math.Abs(x - cx) + Math.Abs(z - cz);
            if (score < bestScore && !skip(at)) (best, bestScore) = (at, score);
        });
        return best;
    }

    /// <summary>The loose copper lying on the land around a place.</summary>
    public static List<BlockCoord> FindLoose(IBlockAccessor ba, int cx, int cz, int radius)
    {
        var found = new List<BlockCoord>();
        var p = new BlockPos(0, 0, 0);
        for (int x = cx - radius; x <= cx + radius; x++)
            for (int z = cz - radius; z <= cz + radius; z++)
            {
                if (SurfaceY(ba, x, z) is not { } top) continue;
                for (int y = top; y <= top + 2; y++)
                {
                    p.Set(x, y, z);
                    if (IsLoose(ba.GetBlock(p))) { found.Add(Of(p)); break; }
                }
            }
        return found;
    }

    private static HashSet<BlockCoord> Planned(MineData mine)
    {
        var cells = new HashSet<BlockCoord>(mine.Taken);
        for (int i = 1; i <= mine.Run; i++) cells.UnionWith(Mining.CellsAt(mine, i, Mining.Feet(mine, i), i <= mine.Depth));
        foreach (var feet in mine.Side) cells.UnionWith(Mining.Cells(feet, false));
        return cells;
    }

    /// <summary>
    /// The blocks people stand on in the mine, and those a shaft's ladders hang on. Nothing takes these, or a step would become a
    /// drop.
    /// </summary>
    private static HashSet<BlockCoord> Floors(MineData mine) => Columns(mine)
        .Select(c => Mining.Rung(mine, c.column) ? Mining.Behind(mine, c.feet) : new BlockCoord(c.feet.X, c.feet.Y - 1, c.feet.Z))
        .ToHashSet();

    /// <summary>Why a block must not be taken, or null when it is safe: water, a hollow, loose ground overhead or something built.</summary>
    private static string? Unsafe(IBlockAccessor ba, BlockPos p, HashSet<BlockCoord> planned, bool floor, bool top)
    {
        var block = ba.GetBlock(p);
        if (block.BlockMaterial == EnumBlockMaterial.Wood || Fills(block) && !Ground(Path(block))) return "something built or growing is in the way";
        foreach (var face in BlockFacing.ALLFACES)
        {
            var next = p.AddCopy(face);
            if (ba.GetBlock(next, BlockLayersAccess.Fluid).Id != 0) return "there is water or lava beside it";
            // Open air under the old surface that the mine did not make is a cave
            if (face != BlockFacing.DOWN && ba.GetBlock(next).Id == 0 && !planned.Contains(Of(next)) && next.Y < ba.GetTerrainMapheightAt(next) - 1)
                return "it breaks into a hollow";
        }
        if (floor && !ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) return "there is no floor under it";
        if (top && Path(ba.GetBlock(p.UpCopy())) is var above && (above.StartsWith("sand-") || above.StartsWith("gravel-"))) return "loose ground would fall in from above";
        return null;
    }

    /// <summary>A cutting to the ore that is safe the whole way, coming from the town's side if it can.</summary>
    public static MineData? Lay(IBlockAccessor ba, TownData town, BlockCoord ore)
    {
        var sides = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }
            .OrderByDescending(d => d.Item1 * (ore.X - town.Center.X) + d.Item2 * (ore.Z - town.Center.Z));
        foreach (var (dx, dz) in sides)
        {
            if (Mining.Plan(ore, dx, dz, (x, z) => SurfaceY(ba, x, z)) is { } mine && Sound(ba, mine)) return mine;
        }
        // Too deep or too awkward for a straight cutting: sink a shaft to it
        return Mining.Shafts(ore, (x, z) => SurfaceY(ba, x, z)).FirstOrDefault(m => Sound(ba, m));
    }

    private static bool LadderWall(IBlockAccessor ba, MineData mine, BlockCoord rung)
    {
        var wall = At(Mining.Behind(mine, rung));
        var back = BlockFacing.HORIZONTALS.First(f => f.Normali.X == mine.Dx && f.Normali.Z == mine.Dz);
        return ba.GetBlock(wall).SideSolid[back.Index];
    }

    private static bool Sound(IBlockAccessor ba, MineData mine)
    {
        var planned = Planned(mine);
        planned.Add(mine.Ore);
        for (int i = 1; i <= mine.Run; i++)
        {
            var cells = Mining.CellsAt(mine, i, Mining.Feet(mine, i), i <= mine.Depth).ToList();
            // A ladder needs its wall, and another working may have taken it
            if (Mining.Rung(mine, i) && !LadderWall(ba, mine, cells[0])) return false;
            foreach (var cell in cells)
                // Under the mouth of a shaft what is over a rung is the rung before, gone by then
                if (Unsafe(ba, At(cell), planned, cell.Equals(cells[^1]), cell.Equals(cells[0]) && !(Mining.Rung(mine, i) && i > 1)) != null) return false;
        }
        return true;
    }

    /// <summary>The standing place a side column is reached from: an earlier one beside it on the same level.</summary>
    private static BlockCoord Before(MineData mine, int index)
    {
        var feet = mine.Side[index];
        bool Beside(BlockCoord o) => o.Y == feet.Y && Math.Abs(o.X - feet.X) + Math.Abs(o.Z - feet.Z) == 1;
        for (int i = index - 1; i >= 0; i--) if (Beside(mine.Side[i])) return mine.Side[i];
        for (int i = mine.Run; i >= 1; i--) if (Beside(Mining.Feet(mine, i))) return Mining.Feet(mine, i);
        return Mining.Feet(mine, mine.Run);
    }

    /// <summary>Every standing place in order, with the one it is reached from and whether it is a step.</summary>
    private static IEnumerable<(BlockCoord feet, BlockCoord from, bool step, int column)> Columns(MineData mine)
    {
        for (int i = 1; i <= mine.Run; i++) yield return (Mining.Feet(mine, i), Mining.Feet(mine, i - 1), i <= mine.Depth, i);
        for (int s = 0; s < mine.Side.Count; s++) yield return (mine.Side[s], Before(mine, s), false, mine.Run + 1 + s);
    }

    /// <summary>
    /// The blocks the miner would take from here on, in order, as far as the mine is laid out and stays safe (decision 666): the
    /// plan a column at a time, then the ore in its walls and roof. Nothing is dug.
    /// </summary>
    public static List<MineTarget> Ahead(IBlockAccessor ba, MineData mine, int most, System.Func<BlockCoord, bool> wanted, out string? stopped)
    {
        stopped = null;
        var list = new List<MineTarget>();
        var listed = new HashSet<BlockCoord>();
        var planned = Planned(mine);
        var floors = Floors(mine);
        foreach (var (feet, from, step, column) in Columns(mine))
        {
            var cells = Mining.CellsAt(mine, column, feet, step).ToList();
            foreach (var cell in cells)
            {
                var there = ba.GetBlock(At(cell));
                if (DigFinder.IsLadderBlock(there)) continue;
                if (Mining.Rung(mine, column) && !LadderWall(ba, mine, cell)) { stopped = "there is no wall to hang the ladder on"; return list; }
                if (!Fills(there) || !listed.Add(cell)) continue;
                if (!IsOre(there) && (stopped = Unsafe(ba, At(cell), planned, cell.Equals(cells[^1]), cell.Equals(cells[0]))) != null) return list;
                list.Add(new MineTarget(cell, from, IsOre(there), column));
                if (list.Count >= most) { stopped = "that is enough"; return list; }
            }
            foreach (var cell in cells)
                foreach (var face in BlockFacing.ALLFACES)
                {
                    if (face == BlockFacing.DOWN) continue;
                    var at = At(cell).AddCopy(face);
                    if (!IsOre(ba.GetBlock(at)) || floors.Contains(Of(at)) || listed.Contains(Of(at)) || !wanted(Of(at))) continue;
                    if (Unsafe(ba, at, planned, false, false) is { } why && why != "something built or growing is in the way") continue;
                    listed.Add(Of(at));
                    list.Add(new MineTarget(Of(at), feet, true, column));
                    if (list.Count >= most) { stopped = "that is enough"; return list; }
                }
        }
        return list;
    }

    /// <summary>
    /// What to dig next: ore showing beside the tunnel first, then the next block of the plan. Null when the plan is dug out, with
    /// <paramref name="danger"/> set when it is instead no longer safe to go on.
    /// </summary>
    public static MineTarget? Next(IBlockAccessor ba, MineData mine, System.Func<BlockCoord, bool> wanted, out string? danger)
    {
        danger = null;
        var planned = Planned(mine);
        var floors = Floors(mine);
        foreach (var (feet, from, step, column) in Columns(mine))
        {
            var cells = Mining.CellsAt(mine, column, feet, step).ToList();
            foreach (var cell in cells)
            {
                var there = ba.GetBlock(At(cell));
                if (DigFinder.IsLadderBlock(there)) continue;
                if (Mining.Rung(mine, column) && !LadderWall(ba, mine, cell)) { danger = "there is no wall to hang the ladder on"; return null; }
                // A rung dug and left bare still wants its ladder
                if (there.Id == 0 && Mining.Rung(mine, column)) return new MineTarget(cell, from, false, column);
                if (!Fills(there)) continue;
                if (IsOre(ba.GetBlock(At(cell)))) return new MineTarget(cell, from, true, column);
                danger = Unsafe(ba, At(cell), planned, cell.Equals(cells[^1]), cell.Equals(cells[0]));
                return danger != null ? null : new MineTarget(cell, from, false, column);
            }
            // This column is clear: take any ore in its walls or roof
            foreach (var cell in cells.Concat(Holes(mine, cells)).ToList())
                foreach (var face in BlockFacing.ALLFACES)
                {
                    if (face == BlockFacing.DOWN) continue;
                    var at = At(cell).AddCopy(face);
                    if (!IsOre(ba.GetBlock(at)) || floors.Contains(Of(at)) || !wanted(Of(at))) continue;
                    if (Unsafe(ba, at, planned, false, false) is { } why && why != "something built or growing is in the way") continue;
                    return new MineTarget(Of(at), feet, true, column);
                }
        }
        return null;
    }

    /// <summary>
    /// Drives another tunnel off the mine's level: to more ore, or now and then nowhere in particular, so it looks like a mine
    /// somebody felt their way through (decision 587). False when there is no more to drive.
    /// </summary>
    public static bool Branch(IBlockAccessor ba, MineData mine, System.Func<BlockCoord, bool> skip, Random rand)
    {
        if (mine.Depth < Mining.BranchDepth || mine.Side.Count >= Mining.MostBranch) return false;
        int level = mine.Entry.Y - mine.Depth;
        var columns = Columns(mine).Select(c => c.feet).Where(f => f.Y == level).ToList();
        if (columns.Count == 0) return false;
        // A dead end can break off anywhere along the mine, whatever its depth
        var anywhere = Columns(mine).Select(c => c.feet).ToList();
        bool more = mine.DeadEnds < Mining.DeadEndsFor(mine.Depth), wanderFirst = more && rand.Next(2) == 0;
        if (wanderFirst && Wander(ba, mine, anywhere, rand)) return true;
        if (ToOre(ba, mine, columns, level, skip)) return true;
        return !wanderFirst && more && Wander(ba, mine, anywhere, rand);
    }

    /// <summary>A tunnel to the nearest ore on the mine's level.</summary>
    private static bool ToOre(IBlockAccessor ba, MineData mine, List<BlockCoord> columns, int level, System.Func<BlockCoord, bool> skip)
    {
        var p = new BlockPos(0, 0, 0);
        var ores = new List<BlockCoord>();
        var end = Mining.Feet(mine, mine.Run);
        for (int x = end.X - 8; x <= end.X + 8; x++)
            for (int z = end.Z - 8; z <= end.Z + 8; z++)
                for (int y = level; y <= level + 1; y++)
                {
                    p.Set(x, y, z);
                    if (IsOre(ba.GetBlock(p)) && !skip(new BlockCoord(x, y, z))) ores.Add(new BlockCoord(x, y, z));
                }
        // Never under or through where someone stands to use the rest of the mine
        var floors = Floors(mine);
        foreach (var ore in ores.OrderBy(o => columns.Min(c => Math.Abs(c.X - o.X) + Math.Abs(c.Z - o.Z))))
        {
            var from = columns.OrderBy(c => Math.Abs(c.X - ore.X) + Math.Abs(c.Z - ore.Z)).First();
            var path = Mining.ToOre(from, ore).Where(f => !columns.Contains(f)).ToList();
            if (path.Count == 0 || mine.Side.Count + path.Count > Mining.MostBranch) continue;
            var planned = Planned(mine);
            planned.Add(ore);
            foreach (var feet in path) planned.UnionWith(Mining.Cells(feet, false));
            if (path.Any(feet => Mining.Cells(feet, false).Any(floors.Contains))) continue;
            if (path.Any(feet => Mining.Cells(feet, false).Any(c => Unsafe(ba, At(c), planned, c.Equals(feet), !c.Equals(feet)) != null))) continue;
            mine.Side.AddRange(path);
            return true;
        }
        return false;
    }

    /// <summary>A dead end: a few blocks off any way at all.</summary>
    private static bool Wander(IBlockAccessor ba, MineData mine, List<BlockCoord> starts, Random rand)
    {
        var standing = Columns(mine).Select(c => c.feet).ToHashSet();
        var floors = Floors(mine);
        var ways = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        for (int attempt = 0; attempt < 40; attempt++)
        {
            var from = starts[rand.Next(starts.Count)];
            var (dx, dz) = ways[rand.Next(ways.Length)];
            int length = Math.Min(Mining.GalleryLeast + rand.Next(Mining.GalleryMost - Mining.GalleryLeast + 1), Mining.MostBranch - mine.Side.Count);
            if (Mining.Gallery(from, dx, dz, length, standing) is not { } path) continue;
            var planned = Planned(mine);
            foreach (var feet in path) planned.UnionWith(Mining.Cells(feet, false));
            // It ends where the ground turns bad, or where too little of it is left overhead
            var sound = path.TakeWhile(feet => ba.GetTerrainMapheightAt(At(feet)) >= feet.Y + 3
                && !planned.Contains(new BlockCoord(feet.X, feet.Y - 1, feet.Z))
                && !Mining.Cells(feet, false).Any(c => floors.Contains(c) || !IsOre(ba.GetBlock(At(c)))
                    && Unsafe(ba, At(c), planned, c.Equals(feet), !c.Equals(feet)) != null)).ToList();
            if (sound.Count < 2) continue;
            mine.Side.AddRange(sound);
            mine.Wandered.AddRange(sound);
            mine.DeadEnds++;
            return true;
        }
        return false;
    }

    /// <summary>
    /// The holes a seam can be followed into from a stretch of tunnel: ore already taken out of its walls. No further than that,
    /// so nobody works a block they could not have seen or reached.
    /// </summary>
    private static IEnumerable<BlockCoord> Holes(MineData mine, List<BlockCoord> cells) =>
        mine.Taken.Where(t => cells.Any(c => Math.Abs(c.X - t.X) + Math.Abs(c.Y - t.Y) + Math.Abs(c.Z - t.Z) == 1));

    /// <summary>
    /// What taking a block gives: ore as the game's own chunk, rock as a few stones, the rest as itself. A block of the town's
    /// share of a vein gives several times over (decision 583).
    /// </summary>
    public static List<ItemStack> Drops(IWorldAccessor world, Block block, bool share)
    {
        var drops = new List<ItemStack>();
        string path = Path(block);
        var code = block.Code;
        // Quartz is dug for its clear crystals, which the game gives only now and then; the town's share of a vein gives one a block
        if (path.StartsWith("ore-quartz-") && world.GetItem(new AssetLocation("game:clearquartz")) is { } crystal)
        {
            if (share || world.Rand.NextDouble() < 0.2) drops.Add(new ItemStack(crystal));
        }
        else if (path.StartsWith("ore-") && world.GetItem(code) is { } chunk) drops.Add(new ItemStack(chunk, (world.Rand.NextDouble() < 0.25 ? 2 : 1)
            * (share ? Mining.ReturnLeast + world.Rand.Next(2) : 1)));
        else if (path.StartsWith("rock-") && world.GetItem(new AssetLocation("game:stone-" + block.Variant["rock"])) is { } stone)
            drops.Add(new ItemStack(stone, 2 + world.Rand.Next(2)));
        else drops.Add(new ItemStack(block));
        return drops;
    }
}
