using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;
using VintageTowns.Core.Sleep;

namespace VintageTowns.Integration;

/// <summary>What is still to be built on a town's staked site, listed as it fell asleep, and put up on waking (decision 667).</summary>
public sealed partial class SleepWork
{
    private void CaptureBuilding(TownData town, SleepState state)
    {
        state.Builders = town.Npcs.Count(n => n.Job == Jobs.Builder);
        state.FreeMortar = mod.Config.FreeMortar;
        if (state.Builders == 0 || mod.SiteWork is not { } site || town.Site == null) return;
        site.Invalidate(town);
        var ba = api.World.BlockAccessor;
        // Trees on the site are felled first
        var felling = new HashSet<BlockPos>();
        foreach (var at in site.TreesInTheWay(town))
        {
            if (felling.Contains(at) || mod.Trees is not { } trees || !SiteWork.IsTrunk(ba.GetBlock(at)) || trees.GetTree(town, at, false, out _) is not { } parts) continue;
            var tree = new SleepPiece { Kind = "tree", X = at.X, Y = at.Y, Z = at.Z, Block = ba.GetBlock(at).Code.ToString() };
            foreach (var part in parts)
                if (felling.Add(part) && mod.Digging is { } cutting)
                    foreach (var drop in cutting.DropsOf(part)) Count(tree.Yield, drop.Collectible.Code.ToString(), drop.StackSize);
            state.Pieces.Add(tree);
        }
        var floor = site.Remaining(town).cells;
        foreach (var cell in floor.OrderBy(c => (c.Pos.X - town.Center.X) * (c.Pos.X - town.Center.X) + (c.Pos.Z - town.Center.Z) * (c.Pos.Z - town.Center.Z)))
        {
            var piece = new SleepPiece { Kind = "floor", X = cell.Pos.X, Y = cell.Pos.Y, Z = cell.Pos.Z, Earth = cell.Earth, Ground = cell.Ground };
            for (int y = cell.Ground; y > cell.Pos.Y && mod.Digging is { } digging; y--)
                foreach (var drop in digging.DropsOf(new BlockPos(cell.Pos.X, y, cell.Pos.Z)))
                    Count(piece.Yield, drop.Collectible.Code.ToString(), drop.StackSize);
            state.Pieces.Add(piece);
        }
        var (walls, doors, roof, beds) = site.Unbuilt(town);
        void Add(string kind, BlockPos p, int side = 0, int up = 0) => state.Pieces.Add(new SleepPiece { Kind = kind, X = p.X, Y = p.Y, Z = p.Z, Side = side, Up = up });
        foreach (var p in walls) Add("wall", p);
        foreach (var (p, outward) in doors) Add("door", p, (int)outward);
        foreach (var (p, cell) in roof.OrderBy(r => r.cell.Ridge)) Add(cell.Ridge ? "ridge" : "roof", p, (int)cell.High, cell.Up);
        foreach (var (p, bed) in beds) Add("bed", p, (int)bed.Foot);
    }

    /// <summary>Puts up what was built while asleep; what will not go in has its materials put back.</summary>
    private void Built(TownData town, SleepState sleep)
    {
        if (mod.SiteWork is not { } site || town.Site == null) return;
        int up = 0, not = 0;
        foreach (var piece in sleep.Pieces.Where(p => p.Done))
        {
            site.Invalidate(town);
            if (Put(town, site, piece)) { up++; continue; }
            not++;
            if (piece.Used == "" || Stack(piece.Used, piece.Amount) is not { } back) continue;
            var slot = new DummySlot(back);
            Stow(town, slot);
        }
        site.Invalidate(town);
        if (up + not > 0) api.Logger.Notification("[VintageTowns] {0}: {1} piece(s) of the {2} built, {3} would not go in", town.Name, up, town.Site.Building, not);
    }

    private bool Put(TownData town, SiteWork site, SleepPiece piece)
    {
        var world = api.World;
        var p = new BlockPos(piece.X, piece.Y, piece.Z);
        var side = (Facing)piece.Side;
        switch (piece.Kind)
        {
            case "tree":
            {
                if (world.BlockAccessor.GetBlock(p).Code.ToString() != piece.Block || mod.Trees is not { } trees || trees.GetTree(town, p, false, out _) is not { } parts) return false;
                foreach (var part in parts) world.BlockAccessor.SetBlock(0, part);
                trees.Invalidate(town);
                return true;
            }
            case "floor":
            {
                var earth = new List<ItemSlot>();
                if (piece.Earth > 0 && Stack("game:packeddirt", piece.Earth) is { } packed) earth.Add(new DummySlot(packed));
                // What the cut gave is in the chests already
                return mod.Digging is { } digging && site.Lay(town, new FloorCell(p, piece.Ground, piece.Earth), earth, new List<ItemStack>(), digging.DropsOf);
            }
            case "wall":
            {
                string code = piece.Used.StartsWith("game:plank-") ? "game:planks-" + piece.Used.Substring("game:plank-".Length) + "-ud" : piece.Used;
                return world.GetBlock(new AssetLocation(code)) is { } block && site.PlaceWall(town, p, block);
            }
            case "door":
                return Stack("game:door-crude", 1) is { } door && site.PlaceDoor(town, p, side, door);
            case "roof":
            case "ridge":
                return site.PlaceRoof(town, p, new RoofCell(piece.X, piece.Up, piece.Z, piece.Kind == "ridge", side));
            case "bed":
                return site.PlaceBed(town, p, new BedSpot(piece.X, piece.Z, side, piece.X, piece.Z));
            default:
                return false;
        }
    }
}
