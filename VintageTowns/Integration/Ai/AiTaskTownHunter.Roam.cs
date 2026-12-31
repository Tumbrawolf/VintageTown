using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration.Ai;

/// <summary>Leaving town for game, and getting back (decision 572).</summary>
public partial class AiTaskTownHunter
{
    private int groundTried, legMisses;

    /// <summary>
    /// How far out they are. The town holds the land they are on while that is far, so they are not lost when it is loaded again.
    /// </summary>
    private double Whereabouts(TownData town, NpcData npc)
    {
        double dx = entity.Pos.X - town.Center.X - 0.5, dz = entity.Pos.Z - town.Center.Z - 0.5, away = Math.Sqrt(dx * dx + dz * dz);
        bool far = away > Hunting.FarFromHome;
        npc.OutX = far ? (int)entity.Pos.X : 0;
        npc.OutZ = far ? (int)entity.Pos.Z : 0;
        return away;
    }

    private bool HeadHome(TownData town, NpcData npc, string why) => Leg(town, npc, town.Center.X, town.Center.Z, $"heading back to town {why}");

    /// <summary>Out to the next ground; one that had nothing is not tried again straight away.</summary>
    private bool GoOut(TownData town, NpcData npc)
    {
        var hunters = town.Npcs.Where(n => n.Job == Jobs.Hunter).Select(n => n.Id).ToList();
        int who = Math.Max(0, hunters.IndexOf(npc.Id));
        var (x, z) = Hunting.Ground(town.Center.X, town.Center.Z, who, hunters.Count, groundTried);
        if (Math.Abs(entity.Pos.X - x) + Math.Abs(entity.Pos.Z - z) < 32)
        {
            entity.Api.Logger.Notification("[VintageTowns] {0} found nothing to take {1} of town; animals about: {2}", entity.GetName(),
                Exploration.Heading(x - town.Center.X, z - town.Center.Z), HunterWork.About(world, entity.Pos.XYZ, Hunting.Range));
            ComeByMeat(npc);
            (x, z) = Hunting.Ground(town.Center.X, town.Center.Z, who, hunters.Count, ++groundTried);
        }
        return Leg(town, npc, x, z, $"going out {Exploration.Heading(x - town.Center.X, z - town.Center.Z)} after game");
    }

    /// <summary>
    /// Land nobody has been near often holds no animals, so a ground with nothing to take may still give a stack of meat
    /// (decision 573). It goes in their bag and is carried home like any catch.
    /// </summary>
    private void ComeByMeat(NpcData npc)
    {
        if (Person is not { Carry: { } bag } tp || world.GetItem(new AssetLocation("game:redmeat-raw")) is not { } meat) return;
        if (!bag.Any(s => s.Empty || s.Itemstack!.Collectible == meat && s.StackSize + Hunting.EmptyGroundMost <= meat.MaxStackSize)) return;
        int pieces = Hunting.EmptyGroundMeat(npc, (int)world.Calendar.TotalDays, world.Rand.NextDouble(), world.Rand.NextDouble());
        if (pieces == 0) return;
        Tally.Gained(world, "forage-meat", bag, () => TownStorage.GiveOrDrop(world, bag, new ItemStack(meat, pieces), entity.Pos.XYZ));
        if (world.GetItem(new AssetLocation("game:fat")) is { } fat)
            Tally.Gained(world, "forage-meat", bag, () => TownStorage.GiveOrDrop(world, bag, new ItemStack(fat, Hunting.FatWith(pieces)), entity.Pos.XYZ));
        tp.SaveCarry();
        entity.Api.Logger.Notification("[VintageTowns] {0} came by {1} raw meat and the fat with it", entity.GetName(), pieces);
    }

    /// <summary>One leg of a walk too long to make at once. The land at the far end is asked for as they go.</summary>
    private bool Leg(TownData town, NpcData npc, int toX, int toZ, string what)
    {
        double dx = toX - entity.Pos.X, dz = toZ - entity.Pos.Z, length = Math.Sqrt(dx * dx + dz * dz);
        double stride = Math.Min(1, Exploration.LegLength / Math.Max(1, length));
        int x = (int)(entity.Pos.X + dx * stride), z = (int)(entity.Pos.Z + dz * stride);
        (x, z) = Exploration.Detour((int)entity.Pos.X, (int)entity.Pos.Z, x, z, legMisses);
        Mod?.Gathering?.Bound(town, npc.Id, new BlockPos(toX, town.Center.Y, toZ));
        if (Ground(x, z) is not { } spot)
        {
            // Either the land is still coming in, or there is nowhere to stand that way
            if (world.BlockAccessor.GetChunkAtBlockPos(new BlockPos(x, town.Center.Y, z)) != null) LegMissed();
            retryAfterMs = world.ElapsedMilliseconds + 5_000;
            return Why("looking for a way through");
        }
        step = Step.Travel;
        target = spot;
        return Doing(what, true);
    }

    private void LegMissed()
    {
        if (++legMisses < 6) return;
        legMisses = 0;
        groundTried++;
    }
}
