using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// Shared plumbing for town AI tasks: finding the NPC's town data and walking to a block.
/// </summary>
public abstract class AiTaskTownBase : AiTaskBase
{
    protected readonly float moveSpeed;

    protected bool reached;
    protected bool failed;

    protected AiTaskTownBase(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        moveSpeed = taskConfig["movespeed"].AsFloat(0.012f);
    }

    protected VintageTownsModSystem? Mod => entity.Api.ModLoader.GetModSystem<VintageTownsModSystem>();

    /// <summary>Logs only when AI debugging is on (VintageTownsModSystem.DebugAi).</summary>
    protected void DebugLog(string message)
    {
        if (Mod?.DebugAi == true)
        {
            entity.Api.Logger.Notification("[VintageTowns AI] {0} #{1} {2}: {3}",
                GetType().Name, entity.EntityId, entity.GetName(), message);
        }
    }

    /// <summary>The town and NPC data for this entity, or null if it isn't linked to a town.</summary>
    protected (TownData town, NpcData npc)? Membership()
    {
        if (entity is not EntityTownsperson tp || tp.TownId == "") return null;
        return Mod?.Towns.FindNpc(tp.TownId, tp.NpcId);
    }

    private string lastWhy = "";

    /// <summary>After a failed walk, don't retry until this time (ms), so a blocked NPC doesn't spin.</summary>
    protected long retryAfterMs;
    protected const int RetryDelayMs = 30_000;

    protected bool WaitingToRetry => entity.World.ElapsedMilliseconds < retryAfterMs;

    /// <summary>Returns <paramref name="result"/>, logging the reason when it changes (debug only).</summary>
    protected bool Why(string reason, bool result = false)
    {
        if (reason != lastWhy)
        {
            lastWhy = reason;
            DebugLog("should execute = " + result + ": " + reason);
        }
        return result;
    }

    protected void WalkTo(BlockCoord target, float targetDistance)
    {
        reached = false;
        failed = false;
        var targetPos = new Vec3d(target.X + 0.5, target.Y, target.Z + 0.5);
        bool started = pathTraverser.NavigateTo_Async(targetPos, moveSpeed, targetDistance,
            () => { reached = true; DebugLog("reached " + target); },
            () => { failed = true; DebugLog("stuck going to " + target); },
            () => { failed = true; DebugLog("no path to " + target); },
            999, 1, null);
        DebugLog($"walking to {target} (started={started})");
    }

    public override void FinishExecute(bool cancelled)
    {
        if (failed) retryAfterMs = entity.World.ElapsedMilliseconds + RetryDelayMs;
        pathTraverser.Stop();
        base.FinishExecute(cancelled);
    }
}
