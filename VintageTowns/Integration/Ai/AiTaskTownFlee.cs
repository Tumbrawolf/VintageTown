using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>The game's running from animals, except for two hunters standing together against one (decision 513).</summary>
public class AiTaskTownFlee : AiTaskFleeEntity
{
    public const string Code = "vintagetowns-flee";

    public AiTaskTownFlee(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

    public override bool ShouldExecute() => entity is not EntityTownsperson { StandingGround: true } && base.ShouldExecute();
}
