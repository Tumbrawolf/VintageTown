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
/// The cook's work (decisions 556 and 558). Porridge: fetch a clay pot, grain and firewood, fill the pot over the town's fire, and
/// take it to storage when it is done. Once there is an oven, water and a jug, bread instead: grind at the quern, knead with water,
/// heat the oven and bake. Fire and oven go on by themselves, so the cook is free to do other things meanwhile.
/// </summary>
public class AiTaskTownCook : AiTaskTownBase
{
    public const string Code = "vintagetowns-cook";

    private enum Step { Deliver, Fetch, Make, Load, Light, Collect, Swap, Grind, Knead, Heat, Fill, TakeBread, Tend, Clear, Render, Pie }
    private string pieCrust = "", pieFilling = "";

    private readonly double bedtimeHour, wakeHour;
    private Step step;
    private BlockCoord target;
    private Recipe? making;
    private float workTime, workNeeded, tendTime;
    private bool working;
    private List<string> workAnims = new();
    private long lookAfterMs;
    private int relights, ovenRelights, loaves;
    private string? kind;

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

        // Porridge cooked to be put up goes into crocks, sealed with fat (decision 595)
        if (town.PotForCrocks && bag.FirstOrDefault(s => KitchenWork.IsMeal(s.Itemstack)) is { } cooked)
        {
            town.PotForCrocks = false;
            int crocks = KitchenWork.PutUp(world, town, cooked, entity.Pos.XYZ);
            tp.SaveCarry();
            if (crocks > 0) entity.Api.Logger.Notification("[VintageTowns] {0} put a pot up in {1} crock(s)", entity.GetName(), crocks);
        }

        if (bag.Any(s => KitchenWork.IsMeal(s.Itemstack)))
        {
            if (Deliver(town, bag, s => KitchenWork.IsMeal(s.Itemstack), "taking the pot to storage") is { } put) return put;
            // Full stores: food goes in all the same, and something that keeps comes out (decision 557)
            if (town.Storage.Where(c => TownStorage.Inventory(world, c)?.Any(s => Spare(s.Itemstack)) == true)
                    .OrderBy(c => entity.Pos.SquareDistanceTo(c.X + 0.5, c.Y, c.Z + 0.5)).Cast<BlockCoord?>().FirstOrDefault() is { } full)
            {
                step = Step.Swap;
                target = full;
                return Doing($"making room for the pot at {target}", true);
            }
        }

        if (bag.Any(s => IsBread(s.Itemstack)) && Deliver(town, bag, s => IsBread(s.Itemstack), "taking the bread to storage") is { } loavesHome) return loavesHome;
        // The wax left from the comb goes to store, where candles are made from it
        bool IsWax(Vintagestory.API.Common.ItemStack? s) => s?.Collectible?.Code?.Path == "beeswax";
        if (bag.Any(s => IsWax(s.Itemstack)) && Deliver(town, bag, s => IsWax(s.Itemstack), "taking the beeswax to storage") is { } waxHome) return waxHome;

        var onFire = KitchenWork.Of(world, town.Firepit);
        switch (onFire)
        {
            case KitchenWork.State.Unloaded: return Why("the fire is not loaded");
            case KitchenWork.State.Done:
                if (bag.Any(s => s.Empty)) return GoToFire(town, Step.Collect, "going to take the pot off the fire");
                return Deliver(town, bag, s => !s.Empty, "making room in their bag") ?? Idle(npc, "no room to take the pot off");
            case KitchenWork.State.Stalled:
                // Rain can put a fire out; after three goes the pot comes off instead
                if (relights >= 3) return GoToFire(town, Step.Collect, "taking the pot off a fire that will not stay lit");
                int carried = bag.Where(s => s.Itemstack?.Collectible.Code.Path == "firewood").Sum(s => s.StackSize);
                int needed = town.Firepit is { } cold ? KitchenWork.WoodShort(world, cold) : 0;
                if (carried >= needed) return GoToFire(town, Step.Light, "going to light the fire again");
                return Fetch(town, tp, bag, new Recipe("relight", "fire", "item:game:firewood", 1, new[] { Ingredient.Of(needed, "game:firewood") }))
                    ?? (carried > 0 ? GoToFire(town, Step.Light, "going to light the fire again with what they have") : Idle(npc, "no firewood to light the fire again"));
        }

        // Looking over every store is not for every moment
        if (world.ElapsedMilliseconds < lookAfterMs) return false;
        if (CanBake(town, bag)) return Bake(town, npc, tp, bag) ?? Idle(npc, "nothing to do for the bread just now");
        if (onFire == KitchenWork.State.Cooking) return Idle(npc, "the pot is on the fire");
        relights = 0;
        KitchenWork.Rinse(world, town);

        var tastes = town.Npcs.Select(n => Tastes.Of(n.Id)).ToList();
        int Liked(string code) => tastes.Count(t => t.Contains(Tastes.Ingredient(new AssetLocation(code).Path)));
        var grain = new Dictionary<string, int>();
        var vegetables = new Dictionary<string, int>();
        var meat = new Dictionary<string, int>();
        var fruit = new Dictionary<string, int>();
        double meals = 0;
        int fat = 0, rendered = 0, emptyCrocks = 0, comb = 0;
        foreach (var stack in Held(town, bag))
        {
            if (stack.Collectible.Code.Path == "fat") fat += stack.StackSize;
            else if (stack.Collectible.Code.Path == "fat-rendered") rendered += stack.StackSize;
            else if (KitchenWork.IsEmptyCrock(world, stack)) emptyCrocks += stack.StackSize;
            else if (stack.Collectible.Code.ToString() == Cooking.Comb) comb += stack.StackSize;
            string path = stack.Collectible.Code.Path, code = stack.Collectible.Code.ToString();
            if (KitchenWork.IsMeal(stack)) meals += KitchenWork.Servings(world, stack);
            else if (path.StartsWith("grain-")) Add(grain, code, stack.StackSize);
            else if (Cooking.IsRawMeat(code)) Add(meat, code, stack.StackSize);
            else if ((path.StartsWith("vegetable-") || path.StartsWith("mushroom-")) && TownFood.Satiety(world, stack, null) > 0) Add(vegetables, code, stack.StackSize);
            else if (path.StartsWith("fruit-") && TownFood.Satiety(world, stack, null) > 0) Add(fruit, code, stack.StackSize);
        }
        // Porridge for today first; then fat to render; then porridge to put up while there is grain to spare
        // With none rendered and food in store, the fat comes first, or porridge would always be in its way
        var porridge = rendered < Cooking.RenderedShort && town.FoodDaysNow >= Cooking.FedEnoughToRender ? Cooking.Render(fat, rendered) : null;
        bool putUp = false;
        // One pot a day is put up, once there is something hot to eat now: jam where there is fruit and honey, else porridge
        if (porridge == null && emptyCrocks > 0 && rendered > 0 && meals >= 2 && town.PutUpDay != (int)world.Calendar.TotalDays)
        {
            porridge = Cooking.Jam(fruit, comb) ?? (grain.Values.Sum() >= Cooking.GrainToPreserve ? Cooking.Porridge(grain, vegetables, fruit, 0, Cooking.PotServings, comb, Liked) : null);
            putUp = porridge != null;
        }
        // What more of the town likes goes in first (decision 625)
        bool water = Held(town, bag).Any(WaterWork.IsJug) && WaterWork.Source(world, town) != null;
        porridge ??= Cooking.Meal(grain, vegetables, fruit, meat, meals, town.Mouths, comb, water, (int)world.Calendar.TotalDays, Liked) ?? Cooking.Render(fat, rendered);
        if (porridge == null)
        {
            lookAfterMs = world.ElapsedMilliseconds + 60_000;
            return Idle(npc, meals >= town.Mouths - 1 ? "there is cooked food enough" : "not enough to cook a pot with");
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

        var atFire = porridge.Id == "render" ? Step.Render : Step.Load;
        if (KitchenWork.Of(world, town.Firepit) == KitchenWork.State.None && !KitchenWork.Place(world, town))
        {
            lookAfterMs = world.ElapsedMilliseconds + 5 * 60_000;
            return Idle(npc, "nowhere to set down a cooking fire");
        }
        making = porridge;
        town.PotForCrocks = putUp;   // the town remembers, as whoever takes the pot off may not be who put it on
        tp.HoldForKitchen(porridge);
        if (TownCrafting.Ready(tp, porridge)) return GoToFire(town, atFire, atFire == Step.Render ? "going to render fat" : $"going to put {porridge.Name} on");
        if (Fetch(town, tp, bag, porridge) is { } fetch) return fetch;
        lookAfterMs = world.ElapsedMilliseconds + 60_000;
        return Idle(npc, "cannot fetch what the pot takes");
    }

    /// <summary>Something that can wait in a bag while food takes its place.</summary>
    private bool Spare(ItemStack? s) => s?.Collectible is { Tool: null } c && c.Code.Path is var path && !path.StartsWith("claypot-") && !path.StartsWith("seeds-")
        && !path.StartsWith("grain-") && TownFood.Satiety(world, s, null) <= 0;

    private static bool IsBread(ItemStack? s) => s?.Collectible?.Code.Path.StartsWith("bread-") == true;

    /// <summary>Bread takes an oven, a quern, a jug and water to fill it from; without all of them the grain goes into porridge.</summary>
    private bool CanBake(TownData town, IInventory bag) =>
        town.Quern != null && BakeWork.Of(world, town.Oven) is not (BakeWork.State.None or BakeWork.State.Unloaded)
        && Held(town, bag).Any(WaterWork.IsJug) && WaterWork.Source(world, town) != null;

    private static Recipe Want(params Ingredient[] inputs) => new("bake", "what the bread takes", "item:game:firewood", 1, inputs);

    /// <summary>The next move towards bread, or null when there is nothing to do until the oven has done its part.</summary>
    private bool? Bake(TownData town, NpcData npc, EntityTownsperson tp, IInventory bag)
    {
        var at = town.Oven!.Value;
        var oven = BakeWork.Of(world, at);
        if (oven == BakeWork.State.Ready)
            return bag.Any(s => s.Empty) ? GoBeside(at, Step.TakeBread, "going to take the bread out") : Deliver(town, bag, s => !s.Empty, "making room in their bag");

        var grain = new Dictionary<string, int>();
        var flour = new Dictionary<string, int>();
        var dough = new Dictionary<string, int>();
        var fruit = new Dictionary<string, int>();
        var meat = new Dictionary<string, int>();
        int stored = oven == BakeWork.State.Baking ? Cooking.Loaves : 0;
        foreach (var stack in Held(town, bag))
        {
            string path = stack.Collectible.Code.Path, code = stack.Collectible.Code.ToString();
            if (path.StartsWith("grain-")) Add(grain, code, stack.StackSize);
            else if (path.StartsWith("flour-")) Add(flour, code, stack.StackSize);
            else if (path.StartsWith("dough-")) Add(dough, code, stack.StackSize);
            else if (path.StartsWith("bread-")) stored += stack.StackSize;
            else if (Cooking.IsRawMeat(code)) Add(meat, code, stack.StackSize);
            else if (path.StartsWith("fruit-") && TownFood.Satiety(world, stack, null) > 0) Add(fruit, code, stack.StackSize);
        }
        // A pie a day, out of dough that is waiting anyway (decision 654)
        if (oven == BakeWork.State.Hot && town.PieDay != (int)world.Calendar.TotalDays && dough.Values.DefaultIfEmpty(0).Max() >= Cooking.PieDough
            && Cooking.PieFill(fruit, meat) is { } filling)
        {
            string crust = dough.OrderByDescending(x => x.Value).ThenBy(x => x.Key, System.StringComparer.Ordinal).First().Key;
            var pie = Want(Ingredient.Of(Cooking.PieDough, crust), Ingredient.Of(Cooking.PieFilling, filling));
            if (TownCrafting.Ready(tp, pie)) { pieCrust = crust; pieFilling = filling; return GoBeside(at, Step.Pie, "going to put a pie in the oven"); }
            if (Fetch(town, tp, bag, pie) is { } forPie) return forPie;
        }
        var (next, many) = Cooking.Bread(grain.Values.DefaultIfEmpty(0).Max(), flour.Values.Sum(), dough.Values.Sum(), stored, town.Mouths);
        bool doughInBag = bag.Any(s => s.Itemstack?.Collectible.Code.Path.StartsWith("dough-") == true);
        if (oven == BakeWork.State.Hot && doughInBag) return GoBeside(at, Step.Fill, "going to put the dough in the oven");

        static string Most(Dictionary<string, int> of) => of.OrderByDescending(x => x.Value).ThenBy(x => x.Key, System.StringComparer.Ordinal).First().Key;
        switch (next)
        {
            case Cooking.BreadStep.Bake:
                if (oven == BakeWork.State.Hot)
                {
                    string paste = Most(dough);
                    return Fetch(town, tp, bag, Want(Ingredient.Of(System.Math.Min(many, dough[paste]), paste)));
                }
                if (oven != BakeWork.State.Cool) return null;
                var wood = Want(Ingredient.Of(Cooking.OvenFirewood, "game:firewood"));
                if (ovenRelights >= 3) return GoBeside(at, Step.Clear, "taking the dough out of an oven that will not heat");
                if (TownCrafting.Ready(tp, wood)) return GoBeside(at, Step.Heat, "going to heat the oven");
                return Fetch(town, tp, bag, wood) ?? Split(town, npc, tp, bag);
            case Cooking.BreadStep.Knead:
                string meal = Most(flour);
                var mix = Want(Ingredient.Of(System.Math.Min(many, flour[meal]), meal), Ingredient.Of(1, "game:jug-*-fired"));
                if (!TownCrafting.Ready(tp, mix)) return Fetch(town, tp, bag, mix);
                if (WaterBasins.WaterFor(world, town, Core.Building.Design.Food.Key) is not { } water) return null;
                kind = meal;
                loaves = mix.Inputs[0].Quantity;
                return GoBeside(water, Step.Knead, "going to the water to knead dough");
            case Cooking.BreadStep.Grind:
                string corn = Most(grain);
                var sack = Want(Ingredient.Of(System.Math.Min(many, grain[corn]), corn));
                if (!TownCrafting.Ready(tp, sack)) return Fetch(town, tp, bag, sack);
                kind = corn;
                loaves = sack.Inputs[0].Quantity;
                return GoBeside(town.Quern!.Value, Step.Grind, "going to grind grain at the quern");
            default:
                return null;
        }
    }

    /// <summary>Firewood split from logs, when there is none to fetch.</summary>
    private bool? Split(TownData town, NpcData npc, EntityTownsperson tp, IInventory bag)
    {
        if (Recipes.Find("firewood") is not { } split || TownCrafting.Doable(world, town, tp, split) is not { } doable || doable.Id != split.Id) return null;
        if (!TownCrafting.Ready(tp, doable)) return Fetch(town, tp, bag, doable);
        making = doable;
        step = Step.Make;
        target = Here();
        return Doing("splitting firewood", true);
    }

    /// <summary>Turns so many of one thing in the bag into as many of another, as grinding and kneading do.</summary>
    private int Turn(IInventory bag, string from, string to, int many)
    {
        if (world.GetItem(new AssetLocation(to)) is not { } product) return 0;
        int done = 0;
        foreach (var slot in bag)
        {
            if (done >= many || slot.Empty || slot.Itemstack!.Collectible.Code.ToString() != from) continue;
            done += slot.TakeOut(System.Math.Min(many - done, slot.StackSize)).StackSize;
            slot.MarkDirty();
        }
        if (done > 0) TownStorage.GiveOrDrop(world, bag, new ItemStack(product, done), entity.Pos.XYZ);
        return done;
    }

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
        tp.HoldForKitchen(recipe);
        step = Step.Fetch;
        target = from;
        return Doing($"fetching for the kitchen from storage at {target}", true);
    }

    private bool? Deliver(TownData town, IInventory bag, System.Func<ItemSlot, bool> which, string what)
    {
        if (bag.FirstOrDefault(s => !s.Empty && which(s)) is not { } load || TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, load) is not { } shelf) return null;
        step = Step.Deliver;
        target = shelf;
        return Doing($"{what} at {target}", true);
    }

    /// <summary>The fire is tended from beside it.</summary>
    private bool GoToFire(TownData town, Step what, string doing) =>
        town.Firepit is { } at ? GoBeside(at, what, doing) : Why("no fire");

    /// <summary>Fire, quern, oven and water are all worked from beside them.</summary>
    private bool GoBeside(BlockCoord at, Step what, string doing)
    {
        step = what;
        for (int up = 0; up <= 1; up++)
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
                if (Mod?.Walkers?.Standable(at.X + dx, at.Y + up, at.Z + dz) == true)
                {
                    target = new BlockCoord(at.X + dx, at.Y + up, at.Z + dz);
                    return Doing($"{doing} at {at}", true);
                }
        retryAfterMs = world.ElapsedMilliseconds + 60_000;
        return Doing($"cannot get beside {at}", false);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        workNeeded = step is Step.Make or Step.Load or Step.Knead or Step.Render ? 8 : step is Step.Grind ? 4 * System.Math.Max(1, loaves) : 3;
        WalkTo(target, 1.6f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (failed || entity is not EntityTownsperson { Carry: { } bag } tp || Membership()?.town is not { } town) return false;
        if (!reached && target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 6.25) return true;
        if (step is Step.Make or Step.Load or Step.Render or Step.Light or Step.Collect or Step.Grind or Step.Knead or Step.Heat or Step.Fill or Step.TakeBread)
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
        // The cook stands by the oven and draws each loaf as it is done (decision 558)
        if (step == Step.Tend)
        {
            if (town.Oven is not { } baking) return false;
            tendTime += dt;
            if (BakeWork.Empty(world, baking, bag, entity.Pos.XYZ) > 0) tp.SaveCarry();
            return BakeWork.Holding(world, baking) && BakeWork.Heat(world, baking) >= 100 && tendTime < 300 && bag.Any(s => s.Empty);
        }
        switch (step)
        {
            case Step.Make when making != null:
                var (ok, message) = TownCrafting.Craft(world, tp, making);
                if (!ok) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                Doing(message, false);
                break;
            case Step.Load when making != null && town.Firepit is { } fire:
                if (!KitchenWork.Load(world, fire, bag, making, entity.Pos.XYZ)) retryAfterMs = world.ElapsedMilliseconds + 5 * 60_000;
                else
                {
                    // The day's putting up is spent only when its pot is on: fetching for it takes several looks
                    if (town.PotForCrocks) town.PutUpDay = (int)world.Calendar.TotalDays;
                    log.Notification("[VintageTowns] {0} put a {1} on the fire at {2}{3}", entity.GetName(), making.Name, fire, town.PotForCrocks ? ", for the crocks" : "");
                }
                break;
            case Step.Render when making != null:
                int fat = KitchenWork.RenderFat(world, bag, making, entity.Pos.XYZ);
                if (fat == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                else log.Notification("[VintageTowns] {0} rendered {1} fat", entity.GetName(), fat);
                break;
            case Step.Light when town.Firepit is { } fire:
                relights++;
                if (!KitchenWork.Light(world, fire, bag)) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                break;
            case Step.Collect when town.Firepit is { } fire:
                if (relights >= 3) lookAfterMs = world.ElapsedMilliseconds + 5 * 60_000;   // not straight back onto a fire that will not burn
                int taken = KitchenWork.Unload(world, fire, bag, entity.Pos.XYZ);
                if (taken == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                else log.Notification("[VintageTowns] {0} took {1} thing(s) off the fire", entity.GetName(), taken);
                break;
            case Step.Fetch:
                if (making == null || TownCrafting.FetchInto(world, target, tp, making) == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                break;
            case Step.Grind when kind != null:
                int ground = Turn(bag, kind, kind.Replace("grain-", "flour-"), loaves);
                if (ground == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                else log.Notification("[VintageTowns] {0} ground {1} flour at the quern", entity.GetName(), ground);
                break;
            case Step.Knead when kind != null:
                int kneaded = Turn(bag, kind, kind.Replace("flour-", "dough-"), loaves);
                if (kneaded == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                else log.Notification("[VintageTowns] {0} kneaded {1} dough", entity.GetName(), kneaded);
                break;
            case Step.Heat when town.Oven is { } stove:
                ovenRelights++;
                if (!BakeWork.Fire(world, stove, bag, Cooking.OvenFirewood)) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                else log.Notification("[VintageTowns] {0} lit the oven at {1}", entity.GetName(), stove);
                break;
            case Step.Fill when town.Oven is { } stove:
                int in_ = BakeWork.Fill(world, stove, bag);
                if (in_ == 0) { retryAfterMs = world.ElapsedMilliseconds + 60_000; break; }
                log.Notification("[VintageTowns] {0} put {1} dough in the oven at {2:0} degrees", entity.GetName(), in_, BakeWork.Heat(world, stove));
                tp.SaveCarry();
                StartTending(tp);
                return true;
            case Step.Pie when town.Oven is { } stove:
                if (!BakeWork.Pie(world, stove, bag, pieCrust, pieFilling, entity.Pos.XYZ)) { retryAfterMs = world.ElapsedMilliseconds + 60_000; break; }
                if (Membership()?.town is { } baked) baked.PieDay = (int)world.Calendar.TotalDays;
                log.Notification("[VintageTowns] {0} put a pie in the oven at {1:0} degrees", entity.GetName(), BakeWork.Heat(world, stove));
                tp.SaveCarry();
                StartTending(tp);
                return true;
            case Step.TakeBread when town.Oven is { } stove:
                ovenRelights = 0;
                if (BakeWork.Empty(world, stove, bag, entity.Pos.XYZ) == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                if (!BakeWork.Holding(world, stove)) break;
                tp.SaveCarry();
                StartTending(tp);
                return true;
            case Step.Clear when town.Oven is { } stove:
                ovenRelights = 0;
                if (BakeWork.Empty(world, stove, bag, entity.Pos.XYZ, all: true) == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
                break;
            case Step.Swap:
                var pot = bag.FirstOrDefault(s => KitchenWork.IsMeal(s.Itemstack));
                var out_ = TownStorage.Inventory(world, target)?.Where(s => Spare(s.Itemstack)).OrderBy(s => s.StackSize).FirstOrDefault();
                if (pot == null || out_ == null) { retryAfterMs = world.ElapsedMilliseconds + 30_000; break; }
                (out_.Itemstack, pot.Itemstack) = (pot.Itemstack, out_.Itemstack);
                out_.MarkDirty();
                pot.MarkDirty();
                log.Notification("[VintageTowns] {0} put the pot in a full store at {1}, taking out {2}", entity.GetName(), target, pot.Itemstack!.Collectible.Code.Path);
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

    private void StartTending(EntityTownsperson tp)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        step = Step.Tend;
        tendTime = 0;
        tp.Activity = "tending the oven";
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
