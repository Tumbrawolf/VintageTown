using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The cook's work (decision 556): fetch a clay pot, grain and firewood, fill the pot over the town's fire, and take the porridge to
/// storage when it is done. Cooking goes on by itself, so they are free to do other things meanwhile.
/// </summary>
public class AiTaskTownCook : AiTaskTownBase
{
    public const string Code = "vintagetowns-cook";

    private enum Step { Deliver, Fetch, Make, Load, Light, Collect, Swap }

    private readonly double bedtimeHour, wakeHour;
    private Step step;
    private BlockCoord target;
    private Recipe? making;
    private float workTime, workNeeded;
    private bool working;
    private List<string> workAnims = new();
    private long lookAfterMs;
    private int relights;

    public AiTaskTownCook(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
    }

    private bool Doing(string activity, bool result)
    {
        if (entity is EntityTownsperson p) p.Activity = activity;
        return Why(activity, result);
    }

    /// <summary>Nothing to cook: a cook is free for other work, and a farmer standing in goes back to the field.</summary>
    private bool Idle(NpcData npc, string why) => npc.Job == Jobs.Cook ? Doing(NoWork(why, Jobs.Cook), false) : Why(why);

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (Cooking.Cook(town)?.Id != npc.Id) return Why("not the cook");
        if (npc.Away) return Why("away from town");
        if (TakingDayOff(town, npc)) return Why("taking the day off");
        if (entity is not EntityTownsperson { Carry: { } bag } tp || Mod == null) return Why("not ready");
        if (Needs.IsSleepTime(world.Calendar.HourOfDay, bedtimeHour, wakeHour)) return Why("asleep hours");
        pace = PaceOf(npc);

        if (bag.Any(s => KitchenWork.IsMeal(s.Itemstack)))
        {
            if (Deliver(town, bag, s => KitchenWork.IsMeal(s.Itemstack), "taking the porridge to storage") is { } put) return put;
            // Full stores: food goes in all the same, and something that keeps comes out (decision 557)
            if (town.Storage.Where(c => TownStorage.Inventory(world, c)?.Any(s => Spare(s.Itemstack)) == true)
                    .OrderBy(c => entity.Pos.SquareDistanceTo(c.X + 0.5, c.Y, c.Z + 0.5)).Cast<BlockCoord?>().FirstOrDefault() is { } full)
            {
                step = Step.Swap;
                target = full;
                return Doing($"making room for the porridge at {target}", true);
            }
        }

        switch (KitchenWork.Of(world, town.Firepit))
        {
            case KitchenWork.State.Unloaded: return Why("the fire is not loaded");
            case KitchenWork.State.Cooking: return Idle(npc, "the porridge is on the fire");
            case KitchenWork.State.Done:
                if (bag.Any(s => s.Empty)) return GoToFire(town, Step.Collect, "going to take the porridge off the fire");
                return Deliver(town, bag, s => !s.Empty, "making room in their bag") ?? Idle(npc, "no room to take the porridge off");
            case KitchenWork.State.Stalled:
                // Rain can put a fire out; after three goes the pot comes off instead
                if (relights >= 3) return GoToFire(town, Step.Collect, "taking the pot off a fire that will not stay lit");
                if (bag.Any(s => s.Itemstack?.Collectible.Code.Path == "firewood")) return GoToFire(town, Step.Light, "going to light the fire again");
                return Fetch(town, tp, bag, new Recipe("relight", "fire", "item:game:firewood", 1, new[] { Ingredient.Of(2, "game:firewood") }))
                    ?? Idle(npc, "no firewood to light the fire again");
        }

        // Looking over every store is not for every moment
        if (world.ElapsedMilliseconds < lookAfterMs) return false;
        relights = 0;
        KitchenWork.Rinse(world, town);

        var grain = new Dictionary<string, int>();
        var vegetables = new Dictionary<string, int>();
        var fruit = new Dictionary<string, int>();
        double meals = 0;
        foreach (var stack in Held(town, bag))
        {
            string path = stack.Collectible.Code.Path, code = stack.Collectible.Code.ToString();
            if (KitchenWork.IsMeal(stack)) meals += KitchenWork.Servings(world, stack);
            else if (path.StartsWith("grain-")) Add(grain, code, stack.StackSize);
            else if ((path.StartsWith("vegetable-") || path.StartsWith("mushroom-")) && TownFood.Satiety(world, stack, null) > 0) Add(vegetables, code, stack.StackSize);
            else if (path.StartsWith("fruit-") && TownFood.Satiety(world, stack, null) > 0) Add(fruit, code, stack.StackSize);
        }
        if (Cooking.Porridge(grain, vegetables, fruit, meals, town.Npcs.Count) is not { } porridge)
        {
            lookAfterMs = world.ElapsedMilliseconds + 60_000;
            return Idle(npc, meals >= town.Npcs.Count - 1 ? "there is cooked food enough" : "not enough grain to cook");
        }

        var missing = Recipes.Missing(porridge, TownCrafting.Held(world, town, tp));
        if (missing.Count > 0)
        {
            // Firewood is split from logs when that is all that is short
            if (missing.All(x => x.need.Matches("game:firewood")) && Recipes.Find("firewood") is { } split
                && TownCrafting.Doable(world, town, tp, split) is { } doable && doable.Id == split.Id)
            {
                if (TownCrafting.Ready(tp, doable)) { making = doable; step = Step.Make; target = Here(); return Doing("splitting firewood for the fire", true); }
                if (Fetch(town, tp, bag, doable) is { } forWood) return forWood;
            }
            lookAfterMs = world.ElapsedMilliseconds + 60_000;
            string what = missing.Any(x => x.need.Matches("game:firewood")) ? "firewood" : missing.Any(x => x.need.Patterns[0].Contains("claypot")) ? "a clay pot" : "what the pot takes";
            return Idle(npc, "cooking needs " + what);
        }

        if (KitchenWork.Of(world, town.Firepit) == KitchenWork.State.None && !KitchenWork.Place(world, town))
        {
            lookAfterMs = world.ElapsedMilliseconds + 5 * 60_000;
            return Idle(npc, "nowhere to set down a cooking fire");
        }
        making = porridge;
        if (TownCrafting.Ready(tp, porridge)) return GoToFire(town, Step.Load, "going to put porridge on");
        if (Fetch(town, tp, bag, porridge) is { } fetch) return fetch;
        lookAfterMs = world.ElapsedMilliseconds + 60_000;
        return Idle(npc, "cannot fetch what the pot takes");
    }

    /// <summary>Something that can wait in a bag while food takes its place.</summary>
    private bool Spare(ItemStack? s) => s?.Collectible is { Tool: null } c && c.Code.Path is var path && !path.StartsWith("claypot-") && !path.StartsWith("seeds-")
        && !path.StartsWith("grain-") && TownFood.Satiety(world, s, null) <= 0;

    private static void Add(Dictionary<string, int> into, string code, int n) => into[code] = into.GetValueOrDefault(code) + n;

    private IEnumerable<ItemStack> Held(TownData town, IInventory bag)
    {
        foreach (var at in town.Storage)
            if (TownStorage.Inventory(world, at) is { } inventory)
                foreach (var slot in inventory)
                    if (!slot.Empty) yield return slot.Itemstack!;
        foreach (var slot in bag)
            if (!slot.Empty) yield return slot.Itemstack!;
    }

    private BlockCoord Here() => new((int)System.Math.Floor(entity.Pos.X), (int)System.Math.Floor(entity.Pos.Y), (int)System.Math.Floor(entity.Pos.Z));

    private bool? Fetch(TownData town, EntityTownsperson tp, IInventory bag, Recipe recipe)
    {
        if (TownCrafting.NextFetch(world, town, tp, recipe) is not { } from) return null;
        if (!bag.Any(s => s.Empty)) return Deliver(town, bag, s => !s.Empty && !recipe.Inputs.Any(i => i.Matches(s.Itemstack!.Collectible.Code.ToString())), "making room in their bag");
        making = recipe;
        step = Step.Fetch;
        target = from;
        return Doing($"fetching for the pot from storage at {target}", true);
    }

    private bool? Deliver(TownData town, IInventory bag, System.Func<ItemSlot, bool> which, string what)
    {
        if (bag.FirstOrDefault(s => !s.Empty && which(s)) is not { } load || TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, load) is not { } shelf) return null;
        step = Step.Deliver;
        target = shelf;
        return Doing($"{what} at {target}", true);
    }

    /// <summary>The fire is tended from beside it.</summary>
    private bool GoToFire(TownData town, Step what, string doing)
    {
        if (town.Firepit is not { } at) return Why("no fire");
        step = what;
        for (int up = 0; up <= 1; up++)
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
                if (Mod?.Walkers?.Standable(at.X + dx, at.Y + up, at.Z + dz) == true)
                {
                    target = new BlockCoord(at.X + dx, at.Y + up, at.Z + dz);
                    return Doing($"{doing} at {at}", true);
                }
        retryAfterMs = world.ElapsedMilliseconds + 60_000;
        return Doing($"cannot get beside the fire at {at}", false);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        workNeeded = step is Step.Make ? 8 : step is Step.Load ? 8 : 3;
        WalkTo(target, 1.6f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (failed || entity is not EntityTownsperson { Carry: { } bag } tp || Membership()?.town is not { } town) return false;
        if (!reached && target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 6.25) return true;
        if (step is Step.Make or Step.Load or Step.Light or Step.Collect)
        {
            if (!working)
            {
                pathTraverser.Stop();
                if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
                workAnims = AnimationUtil.Start(entity, "hit");
                working = true;
            }
            workTime += dt * pace;
            if (workTime < workNeeded) return true;
        }

        var log = entity.Api.Logger;
        switch (step)
        {
            case Step.Make when making != null:
                var (ok, message) = TownCrafting.Craft(world, tp, making);
                if (!ok) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                Doing(message, false);
                break;
            case Step.Load when making != null && town.Firepit is { } fire:
                if (!KitchenWork.Load(world, fire, bag, making, entity.Pos.XYZ)) retryAfterMs = world.ElapsedMilliseconds + 5 * 60_000;
                else log.Notification("[VintageTowns] {0} put a {1} on the fire at {2}", entity.GetName(), making.Name, fire);
                break;
            case Step.Light when town.Firepit is { } fire:
                relights++;
                if (!KitchenWork.Light(world, fire, bag)) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                break;
            case Step.Collect when town.Firepit is { } fire:
                int taken = KitchenWork.Unload(world, fire, bag, entity.Pos.XYZ);
                if (taken == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                else log.Notification("[VintageTowns] {0} took {1} thing(s) off the fire", entity.GetName(), taken);
                break;
            case Step.Fetch:
                if (making == null || TownCrafting.FetchInto(world, target, tp, making) == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                break;
            case Step.Swap:
                var pot = bag.FirstOrDefault(s => KitchenWork.IsMeal(s.Itemstack));
                var out_ = TownStorage.Inventory(world, target)?.Where(s => Spare(s.Itemstack)).OrderBy(s => s.StackSize).FirstOrDefault();
                if (pot == null || out_ == null) { retryAfterMs = world.ElapsedMilliseconds + 30_000; break; }
                (out_.Itemstack, pot.Itemstack) = (pot.Itemstack, out_.Itemstack);
                out_.MarkDirty();
                pot.MarkDirty();
                log.Notification("[VintageTowns] {0} put the porridge in a full store at {1}, taking out {2}", entity.GetName(), target, pot.Itemstack!.Collectible.Code.Path);
                break;
            default:
                int moved = TownStorage.DepositWhereItBelongs(world, town, target, bag, entity.Pos.XYZ);
                if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                Doing($"delivered {moved} item(s) to storage at {target}", false);
                break;
        }
        tp.SaveCarry();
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
