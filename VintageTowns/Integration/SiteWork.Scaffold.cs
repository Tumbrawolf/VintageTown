using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core.Building;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>Putting up and taking down the roof scaffolding (decision 455). What stands is read from the world, not saved.</summary>
public partial class SiteWork
{
    public static bool IsScaffold(Block b) => b.Code is { Domain: "vintagetowns", Path: "scaffold" };

    /// <summary>Every place the site's scaffolding goes, from the stair end along, bottom up. Doorways are left open below the walkway.</summary>
    private IEnumerable<(BlockPos pos, int along)> ScaffoldPlaces(TownData town)
    {
        if (town.Site is not { } site || LevelOf(site) is not (var level and not 0)) yield break;
        var ba = api.World.BlockAccessor;
        var area = AreaOf(site);
        var doors = WallPlan.DoorsOf(area, (Facing)site.Faces)[..Design.Of(site.Building).Doors];
        foreach (var c in ScaffoldPlan.Columns(area, (Facing)site.Faces))
        {
            if (ba.GetChunkAtBlockPos(new BlockPos(c.X, level, c.Z)) == null) continue;
            int top = level + c.Height, ground = GroundAt(c.X, c.Z, site.Level) ?? site.Level;
            // GroundAt sees our own blocks as ground, so go down past them
            while (IsScaffold(ba.GetBlock(new BlockPos(c.X, ground, c.Z)))) ground--;
            bool doorway = doors.Any(d => System.Math.Abs(d.x - c.X) + System.Math.Abs(d.z - c.Z) == 1);
            for (int y = doorway ? top : System.Math.Min(ground + 1, level + 1); y <= top; y++)
            {
                if (doorway && c.Height < ScaffoldPlan.Walkway) break;
                yield return (new BlockPos(c.X, y, c.Z), c.Along);
            }
        }
        // Where the ground drops away at the stair end the first step is too high to climb: more steps lead up to it
        bool alongX = (Facing)site.Faces is Facing.North or Facing.South;
        foreach (var foot in ScaffoldPlan.Columns(area, (Facing)site.Faces).Where(c => c.Along == 0))
        {
            int top = level + foot.Height;
            for (int k = 1; k <= 3; k++)
            {
                int x = foot.X - (alongX ? k : 0), z = foot.Z - (alongX ? 0 : k);
                if (ba.GetChunkAtBlockPos(new BlockPos(x, level, z)) == null) break;
                int ground = GroundAt(x, z, site.Level) ?? site.Level;
                while (IsScaffold(ba.GetBlock(new BlockPos(x, ground, z)))) ground--;
                if (top - ground < 2) break;
                top--;
                for (int y = ground + 1; y <= top; y++) yield return (new BlockPos(x, y, z), -k);
            }
        }
    }

    /// <summary>Scaffolding still to go up, while there is roof to lay.</summary>
    public List<BlockPos> ScaffoldMissing(TownData town)
    {
        var ba = api.World.BlockAccessor;
        if (Top(town).roof.Count == 0) return new();
        return ScaffoldPlaces(town).Where(c => ba.GetBlock(c.pos) is var b && !IsScaffold(b) && RoadWork.Clearable(b)
            && ba.GetBlock(c.pos, BlockLayersAccess.Fluid).Id == 0).OrderBy(c => c.along).ThenBy(c => c.pos.Y).Select(c => c.pos).ToList();
    }

    /// <summary>Scaffolding to take down once the roof is on: the far end first, from the top.</summary>
    public List<BlockPos> ScaffoldStanding(TownData town)
    {
        var ba = api.World.BlockAccessor;
        if (Top(town).roof.Count > 0) return new();
        return ScaffoldPlaces(town).Where(c => IsScaffold(ba.GetBlock(c.pos))).OrderByDescending(c => c.along).ThenByDescending(c => c.pos.Y).Select(c => c.pos).ToList();
    }

    /// <summary>The next column block for this builder. Each claims a column, so two do not go for the same one (decision 475).</summary>
    public BlockPos? NextScaffold(List<BlockPos> from, string owner)
    {
        long now = api.World.ElapsedMilliseconds;
        static string Column(BlockPos p) => $"scaffold:{p.X},{p.Z}";
        var next = from.FirstOrDefault(p => !Skipped(p, now) && !reservations.IsTakenByOther(Column(p), owner, now));
        if (next != null) reservations.TryReserve(Column(next), owner, now, ReserveMs);
        return next;
    }

    /// <summary>The ground one step further out than a scaffold column, to build it or take it down from.</summary>
    public BlockPos ScaffoldBeside(TownData town, BlockPos at)
    {
        var area = AreaOf(town.Site!);
        int x = at.X < area.X ? at.X - 1 : at.X > area.MaxX ? at.X + 1 : at.X, z = at.Z < area.Z ? at.Z - 1 : at.Z > area.MaxZ ? at.Z + 1 : at.Z;
        return new BlockPos(x, (GroundAt(x, z, town.Site!.Level) ?? town.Site!.Level) + 1, z);
    }

    /// <summary>Where to stand on the walkway beside a roof block, or null when there is no walkway there.</summary>
    public BlockPos? ScaffoldStand(TownData town, BlockPos at)
    {
        if (town.Site is not { } site || LevelOf(site) is not (var level and not 0)) return null;
        var area = AreaOf(site);
        if (!RoofedAt(site, at.X, at.Z).Equals(area)) return null;   // no walkway round a covered yard: worked from the ground
        var faces = (Facing)site.Faces;
        var (x, z) = RoofPlan.StandOutside(area, faces, at.X, at.Z);
        if (faces is Facing.North or Facing.South) x = System.Math.Max(x, area.X + 2); else z = System.Math.Max(z, area.Z + 2);
        var deck = new BlockPos(x, level + ScaffoldPlan.Walkway, z);
        return IsScaffold(api.World.BlockAccessor.GetBlock(deck)) ? deck.UpCopy() : null;
    }

    public bool PlaceScaffold(BlockPos p)
    {
        var ba = api.World.BlockAccessor;
        if (api.World.GetBlock(new AssetLocation("vintagetowns:scaffold")) is not { } block || Occupied(p) || !RoadWork.Clearable(ba.GetBlock(p))) return false;
        ba.SetBlock(block.BlockId, p);
        return true;
    }

    public bool RemoveScaffold(BlockPos p)
    {
        var ba = api.World.BlockAccessor;
        if (!IsScaffold(ba.GetBlock(p))) return false;
        ba.SetBlock(0, p);
        return true;
    }
}
