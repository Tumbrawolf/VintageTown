using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>Days abed after being tended (decision 609). Meals still come first, and the night is the sleep task's.</summary>
public class AiTaskTownRecover : AiTaskTownBase
{
    public const string Code = "vintagetowns-recover";

    private BlockCoord bed;
    private bool lying;
    private List<string> anims = new();

    public AiTaskTownRecover(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

    protected override bool Urgent => true;

    protected override bool OnTheRoad => true;

    protected override bool Wants()
    {
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m || !Wounds.Recovering(m.npc, world.Calendar.TotalDays)) return Why("not recovering");
        bed = m.npc.HasBed ? m.npc.Bed : m.town.Center;
        if (entity is EntityTownsperson tp) tp.Activity = "recovering";
        return Why("recovering, abed", true);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        lying = false;
        WalkTo(bed, 1.5f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (Membership() is not { } m || !Wounds.Recovering(m.npc, world.Calendar.TotalDays)) return false;
        if (lying) return true;
        if (!reached && !failed && bed.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 2 * 2) return true;
        // At the bed, or as near as they can get
        Mod?.Walkers?.Cancel(entity);
        pathTraverser.Stop();
        if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
        anims = AnimationUtil.Start(entity, "sleep");
        lying = true;
        return true;
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, anims);
        anims.Clear();
        lying = false;
        base.FinishExecute(cancelled);
    }
}
