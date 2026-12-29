using System;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration.Ai;

/// <summary>On a trip, a danger seen in time is noted and stepped round (decision 498).</summary>
public partial class AiTaskTownExplorer
{
    /// <summary>Marks a sighting among the things seen, until the town hears of it.</summary>
    private const string Met = "threat: ";
    private const int MostDodges = 3;
    private BlockPos? danger;
    private int dodges;
    private long nextLook;

    /// <summary>Looks about once a second. True when something dangerous is near; it is noted for the town.</summary>
    private bool Spot()
    {
        long now = world.ElapsedMilliseconds;
        if (now < nextLook) return false;
        nextLook = now + 1000;
        var found = world.GetNearestEntity(entity.Pos.XYZ, Threats.Sight, 8, e => e.Alive && e.Code?.Path is { } p && Threats.NameOf(p) != null);
        if (found?.Code?.Path is not { } path || Threats.NameOf(path) is not { } name) return false;
        danger = found.Pos.AsBlockPos;
        Threats.Mark(seen, new TownFind { Kind = Met + name, Pos = new BlockCoord(danger.X, danger.Y, danger.Z), Count = 1, Day = world.Calendar.TotalDays }, world.Calendar.TotalDays);
        return true;
    }

    /// <summary>Picks somewhere out of its way. After a few goes it gives that stretch up, so nobody circles one animal all day.</summary>
    private bool Dodge(TownData town, NpcData npc, BlockPos from)
    {
        danger = null;
        nextLook = world.ElapsedMilliseconds + 8_000;
        if (++dodges > MostDodges)
        {
            dodges = 0;
            if (homeward) leg--;
            else if (campKind.Length > 0)
            {
                Camp(town).QuietUntil = world.Calendar.TotalDays + 1;
                TurnBack();
            }
            else leg++;
            return false;
        }
        var goal = homeward ? (x: town.Center.X, z: town.Center.Z) : campKind.Length > 0 ? (x: campAt.X, z: campAt.Z)
            : leg < route.Count ? route[leg] : (x: (int)entity.Pos.X, z: (int)entity.Pos.Z);
        var (x, z) = Threats.StepRound((int)entity.Pos.X, (int)entity.Pos.Z, from.X, from.Z, goal.x, goal.z);
        if (Ground(x, z) is not { } spot) return false;
        target = spot;
        errand = Errand.Dodge;
        return true;
    }
}
