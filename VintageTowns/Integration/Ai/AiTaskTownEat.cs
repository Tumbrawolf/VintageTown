using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using VintageTowns.Core;
using VintageTowns.Core.Data;

using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// When hungry, walk to the nearest town storage that has food and eat a meal from it.
/// </summary>
public class AiTaskTownEat : AiTaskTownBase
{
    public const string Code = "vintagetowns-eat";

    private readonly double hungerThreshold;
    private BlockCoord target;

    public AiTaskTownEat(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        hungerThreshold = taskConfig["hungerThreshold"].AsDouble(0.6);
    }

    protected override bool Urgent => true;

    protected override bool OnTheRoad => true;

    protected override bool Wants()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        var m = Membership();
        if (m == null) return Why("not linked to a town");
        var (town, npc) = m.Value;

        if (npc.Away && System.Math.Abs(entity.Pos.X - town.Center.X) + System.Math.Abs(entity.Pos.Z - town.Center.Z) > 48) return Why("away from town: eating from the pack");
        if (Mod?.AwaitingCatchUp(town) == true) return Why("waiting for the town to settle time away");
        if (Needs.Hunger(npc, world.Calendar.TotalHours) < hungerThreshold) return Why("not hungry");

        if (EatFromBag(town, npc)) return Why("ate from their bag");

        var pos = entity.Pos;
        // Where the food that most wants eating is (decision 564); among stores much alike in that, the nearest
        (int group, double days, double dist) best = (int.MaxValue, 0, 0);
        bool found = false;
        foreach (var storage in town.Storage)
        {
            if (Soonest(storage) is not { } food) continue;
            var key = (food.group, System.Math.Floor(System.Math.Min(food.hoursLeft, 24 * 1000) / 48), storage.DistanceSq(pos.X, pos.Y, pos.Z));
            if (key.CompareTo(best) >= 0) continue;
            best = key;
            target = storage;
            found = true;
        }
        return found ? Why("hungry, food at " + target, true) : Why($"hungry but no food in {town.Storage.Count} storage(s)");
    }

    public override void StartExecute()
    {
        base.StartExecute();
        WalkTo(target, 1.8f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (failed) return false;
        if (!reached && target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 2.5 * 2.5)
        {
            return true;
        }

        TryEat();
        return false;
    }

    private void TryEat()
    {
        var m = Membership();
        var config = Mod?.Config;
        if (m == null || config == null) return;
        if (Mod?.AwaitingCatchUp(m.Value.town) == true) return;   // the clock jumped while walking over
        if (TownFood.EatMeal(world, target, m.Value.npc, entity, config.SatietyPerDay * Births.Appetite(m.Value.npc))) TakeBowl(m.Value.town, m.Value.npc);
    }

    /// <summary>Anyone without a bowl takes one of the town's for their own the next time they eat at the stores.</summary>
    private void TakeBowl(TownData town, NpcData npc)
    {
        if (npc.HasBowl) return;
        foreach (var at in town.Storage)
        {
            if (TownStorage.Inventory(world, at)?.FirstOrDefault(s => s.Itemstack?.Collectible.Code.Path is { } p && p.StartsWith("bowl-") && p.EndsWith("-fired")) is not { } bowl) continue;
            bowl.TakeOut(1);
            bowl.MarkDirty();
            npc.HasBowl = true;
            entity.Api.Logger.Notification("[VintageTowns] {0} took a bowl of their own", entity.GetName());
            return;
        }
    }

    /// <summary>What is on them is eaten where they stand (decision 560). A cook leaves the makings of the next meal alone,
    /// and a hunter leaves raw meat for the fire.</summary>
    private bool EatFromBag(TownData town, NpcData npc)
    {
        if (entity is not EntityTownsperson { Carry: { } bag } tp || Mod?.Config is not { } config) return false;
        string job = JobToday(npc);
        bool cooks = Cooking.Cook(town)?.Id == npc.Id;
        bool mine(ItemStack stack) => TownFood.Satiety(world, stack, entity) > 0
            && !(cooks && stack.Collectible.Code.Path.StartsWith("grain-"))
            && !(job == Jobs.Hunter && (stack.Collectible.Code.Path.EndsWith("-raw") || stack.Collectible.Code.Path == "fat"));
        if (!TownFood.EatMeal(world, bag, npc, entity, config.SatietyPerDay * Births.Appetite(npc), mine)) return false;
        tp.SaveCarry();
        return true;
    }

    /// <summary>The food in a store that should be eaten first; null when it holds none.</summary>
    private (int group, double hoursLeft)? Soonest(BlockCoord storage) =>
        TownStorage.Inventory(world, storage)?.Where(slot => TownFood.Satiety(world, slot.Itemstack, entity) > 0)
            .Select(slot => ((int group, double hoursLeft)?)TownFood.Urgency(world, slot)).OrderBy(u => u).FirstOrDefault();
}
