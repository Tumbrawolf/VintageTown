using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>The game's running from animals, except for two hunters standing together against one (decision 513) and a guard who can take what is there (608).</summary>
public class AiTaskTownFlee : AiTaskFleeEntity
{
    public const string Code = "vintagetowns-flee";

    public AiTaskTownFlee(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

    public override bool ShouldExecute() => entity is not EntityTownsperson { StandingGround: true } && !Guards() && base.ShouldExecute();

    private bool Guards()
    {
        if (entity is not EntityTownsperson tp || entity.Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Towns.Data.Towns.FirstOrDefault(t => t.Id == tp.TownId) is not { } town
            || !GuardWork.Stands(entity.World, town, tp)) return false;
        tp.StandingGroundUntilMs = entity.World.ElapsedMilliseconds + 2_000;
        return true;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        if (targetEntity?.Pos.AsBlockPos is { } from)
            entity.Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.Walkers?.Fright(entity, new Core.Data.BlockCoord(from.X, from.Y, from.Z));
        // Said in the log: a flight that keeps happening on the way somewhere otherwise looks like someone stuck for no reason
        if (entity.Api.ModLoader.GetModSystem<VintageTownsModSystem>()?.DebugAi == true)
            entity.Api.Logger.Notification("[VintageTowns AI] {0} flees {1} at {2}", entity.GetName(), targetEntity?.Code?.Path, targetEntity?.Pos.AsBlockPos);
    }
}
