using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// When hungry, walk to the nearest town storage that has food and eat one item from it.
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

        if (Needs.Hunger(npc, world.Calendar.TotalHours) < hungerThreshold) return Why("not hungry");

        var pos = entity.Pos;
        double best = double.MaxValue;
        bool found = false;
        foreach (var storage in town.Storage)
        {
            double d = storage.DistanceSq(pos.X, pos.Y, pos.Z);
            if (d < best && FindFoodSlot(storage) != null)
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
        var slot = FindFoodSlot(target);
        if (m == null || slot == null) return;

        slot.TakeOut(1);
        slot.MarkDirty();
        Needs.Eat(m.Value.npc, world.Calendar.TotalHours);
    }

    private ItemSlot? FindFoodSlot(BlockCoord storage)
    {
        if (world.BlockAccessor.GetBlockEntity(new BlockPos(storage.X, storage.Y, storage.Z))
            is not IBlockEntityContainer container)
        {
            return null;
        }

        foreach (var slot in container.Inventory)
        {
            var stack = slot.Itemstack;
            if (stack != null && stack.Collectible.GetNutritionProperties(world, stack, entity) != null)
            {
                return slot;
            }
        }
        return null;
    }
}
