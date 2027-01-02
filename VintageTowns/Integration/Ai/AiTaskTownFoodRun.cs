using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// Food does the town no good in one person's bag (decision 560): once somebody carries a day's worth of it, whatever their
/// work, they take it to storage.
/// </summary>
public class AiTaskTownFoodRun : AiTaskTownBase
{
    public const string Code = "vintagetowns-foodrun";

    private BlockCoord target;

    public AiTaskTownFoodRun(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
    }

    private bool IsSpareFood(ItemStack stack, string job, bool cooks)
    {
        string path = stack.Collectible.Code.Path;
        // The cook's grain, flour and dough are for the pot and the oven; raw meat is for the hunter's fire first
        // (the cook is often a farmer by job, so the job alone does not say who cooks)
        if (cooks && (path.StartsWith("grain-") || path.StartsWith("flour-") || path.StartsWith("dough-"))) return false;
        if (job == Jobs.Hunter && path.EndsWith("-raw")) return false;
        return TownFood.Satiety(world, stack, entity) > 0;
    }

    protected override bool Urgent => true;

    protected override bool Wants()
    {
        if (WaitingToRetry || !PreconditionsSatisfied()) return false;
        var m = Membership();
        if (m == null || entity is not EntityTownsperson { Carry: { } bag } || Mod?.Config is not { } config) return false;
        var (town, npc) = m.Value;
        if (npc.Away || Mod.AwaitingCatchUp(town)) return false;
        string job = JobToday(npc);
        bool cooks = Cooking.Cook(town)?.Id == npc.Id;
        var self = (EntityTownsperson)entity;
        // Porridge meant for the crocks stays with the cook until it is in them (decision 595)
        var food = bag.Where(s => !s.Empty && IsSpareFood(s.Itemstack!, job, cooks) && !self.KeptForKitchen(s.Itemstack!)
            && !(cooks && town.PotForCrocks && KitchenWork.IsMeal(s.Itemstack))).ToList();
        if (food.Sum(s => TownFood.Satiety(world, s.Itemstack, entity) * s.StackSize) < config.SatietyPerDay) return false;
        if (TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, food[0]) is not { } shelf) return false;
        target = shelf;
        if (entity is EntityTownsperson tp) tp.Activity = $"taking food to storage at {target}";
        return Why($"taking food to storage at {target}", true);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        WalkTo(target, 1.8f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (failed) return false;
        if (!reached && target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 2.5 * 2.5) return true;
        var m = Membership();
        if (m == null || entity is not EntityTownsperson { Carry: { } bag } tp) return false;
        string job = JobToday(m.Value.npc);
        bool cooks = Cooking.Cook(m.Value.town)?.Id == m.Value.npc.Id;
        int moved = TownStorage.DepositWhereItBelongs(world, m.Value.town, target,
            bag.Where(s => !s.Empty && IsSpareFood(s.Itemstack!, job, cooks) && !tp.KeptForKitchen(s.Itemstack!)).ToList(), entity.Pos.XYZ);
        tp.SaveCarry();
        if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
        return false;
    }
}
