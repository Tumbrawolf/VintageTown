using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;

namespace VintageTowns.Integration;

/// <summary>What a town's diggers and miners would take next, listed as it fell asleep, and cleared on waking (decision 666).</summary>
public sealed partial class SleepWork
{
    private void CaptureDigging(TownData town, SleepState state)
    {
        state.Diggers = town.Npcs.Count(n => n.Job == Jobs.Digger);
        state.Miners = town.Npcs.Count(n => n.Job == Jobs.Miner);
        if (state.Diggers > 0)
        {
            ListClay(town, state);
            ListPits(town, state);
        }
        if (state.Miners == 0) return;
        var shares = new Dictionary<VeinData, int>();
        if (town.Mine is { } mine) ListMine(town, state, mine, shares);
        ListQuarry(town, state, shares);
    }

    /// <summary>Clay first while the potter is short of it, then down the digging areas a layer at a time.</summary>
    private void ListClay(TownData town, SleepState state)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        int held = state.Start.Where(e => e.Key.StartsWith("game:clay-")).Sum(e => e.Value);
        if (mod.Areas is not { } areas || !ClayDig.Wanted(world, town, held)) return;
        var spent = ClayDig.Spent(town);
        foreach (var p in ClayDig.Known(world, areas, town))
        {
            if (held >= Pottery.ClayWanted) break;
            if (!ClayDig.StillGood(ba, p) || !ClayDig.ForTown(world, town, p, spent) || DigSpot(p) is not { } dig) continue;
            dig.Amount *= Mining.ReturnLeast;
            held += dig.Amount;
            state.Digs.Add(dig);
        }
    }

    private void ListPits(TownData town, SleepState state)
    {
        if (mod.Digging is not { } digging) return;
        var ba = api.World.BlockAccessor;
        var columns = digging.Columns(town, true);
        if (columns.Count == 0) return;
        var stopped = new HashSet<(int, int)>();
        var listed = state.Digs.Select(d => (d.X, d.Y, d.Z)).ToHashSet();
        for (int y = columns.Max(c => c.col.TopY); y > 1 && state.Digs.Count < SleepDigging.Listed && stopped.Count < columns.Count; y--)
            foreach (var (col, floor) in columns.OrderByDescending(c => c.col.Ladder))
            {
                if (col.TopY < y || stopped.Contains((col.X, col.Z))) continue;
                var pos = new BlockPos(col.X, y, col.Z);
                bool deep = y < floor;
                // Rock or anything else ends a column; so does a ladder column with no wall to hang one on, below the floor
                if (!DigFinder.IsSoil(ba.GetBlock(pos)) || col.Ladder && deep && !digging.WallHolds(pos, col.Wall) || y == col.TopY && !digging.CanDig(pos))
                {
                    stopped.Add((col.X, col.Z));
                    continue;
                }
                if (listed.Contains((col.X, y, col.Z)) || DigSpot(pos) is not { } dig) continue;
                dig.Deep = deep;
                if (col.Ladder) { dig.Ladder = true; dig.Wall = col.Wall; }
                state.Digs.Add(dig);
                if (state.Digs.Count >= SleepDigging.Listed) break;
            }
    }

    private SleepDig? DigSpot(BlockPos pos)
    {
        if (mod.Digging is not { } digging) return null;
        var block = api.World.BlockAccessor.GetBlock(pos);
        var drop = digging.DropsOf(pos).FirstOrDefault();
        return new SleepDig
        {
            X = pos.X, Y = pos.Y, Z = pos.Z, Block = block.Code.ToString(), Item = drop?.Collectible.Code.ToString() ?? "", Amount = drop?.StackSize ?? 0,
        };
    }

    private void ListMine(TownData town, SleepState state, MineData mine, Dictionary<VeinData, int> shares)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        VeinData Vein(BlockCoord at) => MineWork.VeinOf(ba, town, at, api.Logger);
        int Left(VeinData v) => v.Left - shares.GetValueOrDefault(v);
        bool Wanted(BlockCoord o) => Left(Vein(o)) > 0;
        var ahead = MineWork.Ahead(ba, mine, SleepDigging.Listed, Wanted, out var stopped);
        // Where the plan runs out with nothing in the way, more side tunnels are laid out, as a miner would on reaching the end
        for (int more = 0; stopped == null && more < 16 && MineWork.Branch(ba, mine, o => town.SpentOre.Contains(o) || !Wanted(o), world.Rand); more++)
            ahead = MineWork.Ahead(ba, mine, SleepDigging.Listed, Wanted, out stopped);
        api.Logger.Notification("[VintageTowns] {0}: {1} block(s) of the mine lie ahead{2}", town.Name, ahead.Count, stopped == null ? "" : ", as far as it goes: " + stopped);
        foreach (var target in ahead)
        {
            var dig = MineSpot(town, target.Block, target.Ore, shares);
            if (Mining.Rung(mine, target.Column)) { dig.Ladder = true; dig.Deep = true; dig.Wall = Mining.LadderSide(mine); }
            // Torches go where an awake miner stands them; the holes cut beside a shaft for them are not made asleep
            else if (!target.Ore && target.Column % Mining.TorchEvery == 0)
                dig.Torch = target.Block.Equals(target.Column <= mine.Run ? Mining.Feet(mine, target.Column) : mine.Side[target.Column - mine.Run - 1]);
            state.Mines.Add(dig);
        }
    }

    /// <summary>One block of rock or ore, with what taking it gives: ore of the town's share of a vein gives more.</summary>
    private SleepDig MineSpot(TownData town, BlockCoord at, bool ore, Dictionary<VeinData, int> shares)
    {
        var world = api.World;
        var block = world.BlockAccessor.GetBlock(new BlockPos(at.X, at.Y, at.Z));
        var dig = new SleepDig { X = at.X, Y = at.Y, Z = at.Z, Block = block.Code.ToString(), Ore = ore };
        bool share = false;
        if (ore)
        {
            var vein = MineWork.VeinOf(world.BlockAccessor, town, at, api.Logger);
            if (vein.Left > shares.GetValueOrDefault(vein))
            {
                shares[vein] = shares.GetValueOrDefault(vein) + 1;
                share = true;
            }
        }
        var drop = MineWork.Drops(world, block, share).FirstOrDefault();
        dig.Item = drop?.Collectible.Code.ToString() ?? "";
        dig.Amount = drop?.StackSize ?? 0;
        if (!ore && block.Code.Path.StartsWith("rock-")) dig.Whole = dig.Block;
        return dig;
    }

    /// <summary>The quarry's open blocks and what lies under each, the top layer first.</summary>
    private void ListQuarry(TownData town, SleepState state, Dictionary<VeinData, int> shares)
    {
        if (QuarryWork.Active(town) is not { } quarry) return;
        var ba = api.World.BlockAccessor;
        if (ba.GetChunkAtBlockPos(new BlockPos(quarry.MinX, quarry.Top, quarry.MinZ)) == null) return;
        bool Wanted(BlockCoord o) => MineWork.VeinOf(ba, town, o, api.Logger) is var v && v.Left > shares.GetValueOrDefault(v);
        var listed = state.Mines.Select(d => new BlockCoord(d.X, d.Y, d.Z)).ToHashSet();
        var found = new List<(BlockCoord at, bool ore)>();
        foreach (var top in QuarryWork.Candidates(ba, quarry, Wanted))
        {
            found.Add((top.Block, top.Ore));
            var p = new BlockPos(top.Block.X, top.Block.Y - 1, top.Block.Z);
            for (; p.Y > Quarrying.Floor(quarry, p.X, p.Z); p.Y--)
            {
                var block = ba.GetBlock(p);
                // The same rules as for the top block: ground only, dry, and never the roof of a cave
                if (!MineWork.Fills(block) || !MineWork.Ground(block.Code.Path) || !ba.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index]) break;
                if (BlockFacing.ALLFACES.Any(f => ba.GetBlock(p.AddCopy(f), BlockLayersAccess.Fluid).Id != 0)) break;
                var at = new BlockCoord(p.X, p.Y, p.Z);
                bool ore = MineWork.IsOre(block);
                if (ore && !Wanted(at)) break;
                found.Add((at, ore));
            }
        }
        foreach (var (at, ore) in found.OrderByDescending(f => f.at.Y))
        {
            if (state.Mines.Count >= SleepDigging.Listed) break;
            if (!listed.Add(at)) continue;
            var dig = MineSpot(town, at, ore, shares);
            dig.Quarry = true;
            state.Mines.Add(dig);
        }
    }

    /// <summary>Clears what was dug, where it still stands, and hangs the ladders taken for it.</summary>
    private void Dug(TownData town, SleepState sleep)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        int cleared = 0, hung = 0;
        foreach (var dig in sleep.Digs.Concat(sleep.Mines).Where(d => d.Done))
        {
            var pos = new BlockPos(dig.X, dig.Y, dig.Z);
            var block = ba.GetBlock(pos);
            if (block.Code.ToString() == dig.Block)
            {
                if (dig.Ore) MineWork.VeinOf(ba, town, new BlockCoord(dig.X, dig.Y, dig.Z), api.Logger).Taken.Add(new BlockCoord(dig.X, dig.Y, dig.Z));
                ba.SetBlock(0, pos);
                // Whatever grew on it goes with it
                var above = pos.UpCopy();
                if (ba.GetBlock(above) is { Id: not 0, Replaceable: >= 5000 }) ba.SetBlock(0, above);
                cleared++;
            }
            if (dig.Hung != "" && ba.GetBlock(pos).Id == 0 && Stack(dig.Hung, 1) is { } ladder && mod.Digging?.PlaceLadder(pos, dig.Wall, ladder) == true) hung++;
        }
        // Torches go in once everything is clear
        int stood = 0;
        foreach (var dig in sleep.Mines.Where(d => d.Lit != ""))
        {
            if (Stack(dig.Lit, 1) is not { } torch) continue;
            var bag = new DummyInventory(api, 1);
            bag[0].Itemstack = torch;
            if (TorchWork.Place(world, town, new BlockPos(dig.X, dig.Y, dig.Z), bag)) stood++;
        }
        if (cleared > 0) api.Logger.Notification("[VintageTowns] {0}: {1} block(s) dug out, {2} ladder(s) hung and {3} torch(es) stood", town.Name, cleared, hung, stood);
    }
}
