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

    public override bool ShouldExecute()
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
        double best = double.MaxValue;
        bool found = false;
        foreach (var storage in town.Storage)
        {
            double d = storage.DistanceSq(pos.X, pos.Y, pos.Z);
            if (d < best && HasFood(storage))
            {
                best = d;
                target = storage;
                found = true;
            }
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
        TownFood.EatMeal(world, target, m.Value.npc, entity, config.SatietyPerDay);
    }

    /// <summary>What is on them is eaten where they stand (decision 560). A cook leaves the makings of the next meal alone,
    /// and a hunter leaves raw meat for the fire.</summary>
    private bool EatFromBag(TownData town, NpcData npc)
    {
        if (entity is not EntityTownsperson { Carry: { } bag } tp || Mod?.Config is not { } config) return false;
        string job = JobToday(npc);
        bool mine(ItemStack stack) => TownFood.Satiety(world, stack, entity) > 0
            && !(job == Jobs.Cook && stack.Collectible.Code.Path.StartsWith("grain-"))
            && !(job == Jobs.Hunter && stack.Collectible.Code.Path.EndsWith("-raw"));
        if (!TownFood.EatMeal(world, bag, npc, entity, config.SatietyPerDay, mine)) return false;
        tp.SaveCarry();
        return true;
    }

    private bool HasFood(BlockCoord storage) =>
        TownStorage.Inventory(world, storage)?.Any(slot => TownFood.Satiety(world, slot.Itemstack, entity) > 0) == true;
}
