using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// Going for someone who is down (decision 609): walk to them, carry them to their bed and bandage them. Only once nothing
/// dangerous is beside them, or a guard is there to cover.
/// </summary>
public class AiTaskTownRescue : AiTaskTownBase
{
    public const string Code = "vintagetowns-rescue";

    private enum Step { Go, Carry, Tend }

    private const float TendSeconds = 6f;
    private const double InBed = 2.5;

    private Step step;
    private BlockCoord target;
    private string fallenId = "";
    private EntityTownsperson? fallen;
    private float workTime;
    private bool working;
    private List<string> workAnims = new();

    public AiTaskTownRescue(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

    private EntityTownsperson? Person => entity as EntityTownsperson;

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    private bool Safe(TownData town, EntityTownsperson who) =>
        GuardWork.Hostiles(world, who.Pos.XYZ, 16).Length == 0
        || GuardWork.Guards(world, town).Any(g => GuardWork.Armed(g) && g.Pos.DistanceTo(who.Pos.XYZ) <= 12);

    protected override bool Urgent => true;

    protected override bool Wants()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        double today = world.Calendar.TotalDays;
        if (!town.Npcs.Any(Wounds.IsDown)) return Why("nobody is down");
        if (Person is not { } tp || npc.Away || Wounds.Laid(npc, today) || !GuardWork.Fit(tp)) return Why("in no state to help");
        if (npc.Job == Jobs.Guard && GuardWork.Intruder(world, town) != null) return Why("guarding first");
        if (Mod?.Wounds is not { } wounds) return Why("not ready");

        var near = town.Npcs.Where(n => n.Id != npc.Id && Wounds.IsDown(n))
            .Select(n => (n, e: ((IServerWorldAccessor)world).LoadedEntities.TryGetValue(n.EntityId, out var e) ? e as EntityTownsperson : null))
            .Where(x => x.e is { Alive: true } && !wounds.CarriedByPlayer(x.e) && Safe(town, x.e))
            .OrderBy(x => x.e!.Pos.SquareDistanceTo(entity.Pos.X, entity.Pos.Y, entity.Pos.Z));
        foreach (var (hurt, who) in near)
        {
            // One helper to each
            if (!Mod.Reservations.TryReserve($"down:{hurt.Id}", npc.Id, world.ElapsedMilliseconds, 30_000)) continue;
            fallenId = hurt.Id;
            fallen = who;
            step = Step.Go;
            var at = who!.Pos.AsBlockPos;
            target = new BlockCoord(at.X, at.Y, at.Z);
            hurry = 1.6f;
            return Doing($"going to help {hurt.Name}", true);
        }
        return Why("no one to help just now");
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        WalkTo(target, 1.6f);
    }

    private bool Near(BlockCoord p, double within) => p.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        if (Membership() is not { } m || fallen is not { Alive: true } who || Mod?.Wounds is not { } wounds) return false;
        var (town, npc) = m;
        if (town.Npcs.FirstOrDefault(n => n.Id == fallenId) is not { } hurt || !Wounds.IsDown(hurt) || wounds.CarriedByPlayer(who)) return false;
        Mod.Reservations.TryReserve($"down:{hurt.Id}", npc.Id, world.ElapsedMilliseconds, 30_000);

        if (step == Step.Go)
        {
            if (entity.Pos.DistanceTo(who.Pos.XYZ) > 2.5) return !reached && !failed;
            // Abed already, or no bed to take them to: tended where they are
            if (!hurt.HasBed || who.Pos.DistanceTo(new Vec3d(hurt.Bed.X + 0.5, hurt.Bed.Y, hurt.Bed.Z + 0.5)) <= InBed) { step = Step.Tend; return true; }
            step = Step.Carry;
            target = hurt.Bed;
            reached = failed = false;
            WalkTo(target, 1.2f);
            Doing($"carrying {hurt.Name} to bed", true);
            return true;
        }
        if (step == Step.Carry)
        {
            who.Pos.SetPos(entity.Pos.X - Math.Sin(entity.Pos.Yaw) * 0.6, entity.Pos.Y + 0.3, entity.Pos.Z - Math.Cos(entity.Pos.Yaw) * 0.6);
            if (failed) { step = Step.Tend; return true; }   // no way to the bed: bandaged where they got to
            if (!reached && !Near(target, 1.8)) return true;
            who.Pos.SetPos(target.X + 0.5, target.Y + 0.2, target.Z + 0.5);
            step = Step.Tend;
            return true;
        }

        if (!working)
        {
            Mod.Walkers?.Cancel(entity);
            pathTraverser.Stop();
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            workAnims = AnimationUtil.Start(entity, "hit");
            working = true;
            Doing($"bandaging {hurt.Name}", true);
        }
        workTime += dt;
        if (workTime < TendSeconds) return true;
        wounds.Tend(town, hurt, who, entity.GetName());
        Doing($"tended {hurt.Name}", false);
        return false;
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
