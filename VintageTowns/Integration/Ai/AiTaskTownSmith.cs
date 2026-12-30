using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The smith's day (decision 578): take the cast head from the mould, pour what has melted, haft heads into tools, crush ore, load
/// the forge for the next tool the town lacks, and keep it in charcoal.
/// </summary>
public class AiTaskTownSmith : AiTaskTownBase
{
    public const string Code = "vintagetowns-smith";

    private enum Step { Deliver, Fetch, BuildForge, SetMould, LiftMould, Load, Stoke, Pour, TakeHead, Make, Crush, LoadPit, OpenPit }

    private readonly double bedtimeHour, wakeHour;
    private readonly float workSeconds;
    private readonly string workAnimation;
    private bool WindingDown => !KeepsOvernight && Needs.IsSleepTime((world.Calendar.HourOfDay + 0.5) % 24.0, bedtimeHour, wakeHour);

    private Step step;
    private BlockCoord target;
    private System.Func<ItemStack, bool> wanted = _ => false;
    private int wantedCount;
    private Recipe? making;
    private string mouldKind = "";
    private bool working;
    private float workTime;
    private long siteAfterMs, pitAfterMs, saidForgeMs;
    private List<string> workAnims = new();

    public AiTaskTownSmith(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        workSeconds = taskConfig["workSeconds"].AsFloat(4f);
        workAnimation = taskConfig["workAnimation"].AsString("hit");
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    private bool Go(Step next, BlockCoord to, string activity)
    {
        step = next;
        target = to;
        return Doing(activity, true);
    }

    private BlockCoord Here() => new((int)Math.Floor(entity.Pos.X), (int)Math.Floor(entity.Pos.Y), (int)Math.Floor(entity.Pos.Z));

    private static int Held(IInventory bag, System.Func<ItemStack, bool> match) => bag.Where(s => !s.Empty && match(s.Itemstack!)).Sum(s => s.StackSize);

    /// <summary>Whether the bag holds enough; if not and storage has some, the walk to fetch it.</summary>
    private (bool have, bool going) Get(TownData town, IInventory bag, System.Func<ItemStack, bool> match, int count, string what)
    {
        if (Held(bag, match) >= count) return (true, false);
        // Only fetch when there is enough to make up the whole amount, or it is carried back and fetched again for ever
        if (Held(bag, match) + HunterWork.Stored(world, town, s => s != null && match(s)) < count) return (false, false);
        if (!bag.Any(s => s.Empty) || TownStorage.FindNearest(world, town, entity.Pos.XYZ, s => match(s)) is not { } found) return (false, false);
        wanted = match;
        wantedCount = count;
        return (false, Go(Step.Fetch, found.storage, $"fetching {what} from storage"));
    }

    private bool? Deliver(TownData town, IInventory bag)
    {
        var from = entity.Pos.XYZ;
        var first = TownStorage.FirstWithPlace(world, town, from, bag.Where(s => !s.Empty).ToList());
        if (first == null || TownStorage.FindNearestWithRoomFor(world, town, from, first) is not { } shelf) return null;
        return Go(Step.Deliver, shelf, $"bringing what it has to storage at {shelf}");
    }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Smith) return Why("not a smith");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        if (Person is not { Carry: { } bag } tp) return Why("not ready");
        pace = PaceOf(npc);
        if (WindingDown) return Deliver(town, bag) ?? Doing("done working for the day", false);

        // The mould: a cooled head comes out
        var mould = SmithWork.Mould(world, town);
        if (town.Mould != null && mould == null && world.BlockAccessor.GetChunkAtBlockPos(new BlockPos(town.Mould.Value.X, town.Mould.Value.Y, town.Mould.Value.Z)) != null) town.Mould = null;
        if (mould is { MetalContent: not null, IsHardened: true } && bag.Any(s => s.Empty)) return Go(Step.TakeHead, town.Mould!.Value, "going to empty the mould");

        var fire = SmithWork.Forge(world, town);
        if (fire != null && (!fire.inputSlot.Empty || !fire.outputSlot.Empty) && world.ElapsedMilliseconds >= saidForgeMs)
        {
            saidForgeMs = world.ElapsedMilliseconds + 60_000;
            entity.Api.Logger.Notification("[VintageTowns] {0}: forge {1}", town.Name, SmithWork.Describe(fire));
        }
        if (fire != null && fire.outputSlot.Itemstack?.Block is Vintagestory.GameContent.BlockSmeltedContainer && mould is { MetalContent: null })
            return Go(Step.Pour, town.Forge!.Value, "going to pour the metal");

        // Heads become tools
        foreach (var kind in Smithing.Kinds)
        {
            if (Recipes.Find("copper-" + kind) is not { } haft || !SmithWork.Has(world, town, p => p == kind + "head-copper")) continue;
            if (TownCrafting.Ready(tp, haft)) { making = haft; return Go(Step.Make, Here(), "hafting a " + haft.Name.ToLowerInvariant()); }
            if (TownCrafting.NextFetch(world, town, tp, haft) is { } part)
            {
                var need = Recipes.Missing(haft, TownCrafting.InBag(tp))[0];
                wanted = s => need.need.Matches(TownCrafting.CodeOf(s));
                wantedCount = need.missing + Held(bag, wanted);
                return Go(Step.Fetch, part, $"fetching what a {haft.Name.ToLowerInvariant()} is made of");
            }
        }

        // The next tool: the forge, its mould, then a crucible of nuggets over charcoal
        string? next = SmithWork.NextTool(world, town);
        int nuggets = SmithWork.Count(world, town, Smithing.IsNugget);
        if (next != null && nuggets < Smithing.Nuggets && SmithWork.Has(world, town, p => p.StartsWith("ore-") && Mining.IsCopper(p))
            && SmithWork.Has(world, town, p => p.StartsWith("hammer-")))
        {
            if (Held(bag, SmithWork.IsChunk) > 0)
            {
                if (TownCrafting.IsTool(tp.RightHandItemSlot?.Itemstack, "hammer") || Held(bag, s => TownCrafting.IsTool(s, "hammer")) > 0) return Go(Step.Crush, Here(), "crushing ore");
                if (Get(town, bag, s => TownCrafting.IsTool(s, "hammer"), 1, "a hammer").going) return true;
            }
            else if (Get(town, bag, SmithWork.IsChunk, 1, "ore").going) return true;
        }
        bool molten = fire != null && !fire.inputSlot.Empty;
        if (molten && !fire!.IsBurning && fire.fuelSlot.Empty)
        {
            var (have, going) = Get(town, bag, s => SmithWork.Path(s) == "charcoal", Smithing.FuelLeast, "charcoal");
            if (have) return Go(Step.Stoke, town.Forge!.Value, "going to feed the forge");
            if (going) return true;
        }
        // The smith stays by a melt: called away, the metal cools in the crucible before it is poured
        if (molten && fire!.IsBurning) return Doing("watching the forge", false);
        bool crucible = SmithWork.Has(world, town, p => p.StartsWith("crucible-") && p.EndsWith("-fired"));
        int charcoal = SmithWork.Count(world, town, p => p == "charcoal");
        if (next != null && !molten && fire?.outputSlot.Empty != false && crucible && nuggets >= Smithing.Nuggets && charcoal >= Smithing.FuelLeast
            && (SmithWork.MouldKind(world, town) == next || SmithWork.Has(world, town, p => p.StartsWith("toolmold-") && p.Contains("-fired-") && p.EndsWith("-" + next))))
        {
            if (fire == null)
            {
                if (world.ElapsedMilliseconds >= siteAfterMs)
                {
                    siteAfterMs = world.ElapsedMilliseconds + 60_000;
                    if (ChestMaker.Spot(world, town) is { } spot) return Go(Step.BuildForge, spot, "going to set up a forge");
                }
            }
            else if (town.Mould != null && SmithWork.MouldKind(world, town) != next)
            {
                if (mould is { MetalContent: null } && bag.Any(s => s.Empty)) return Go(Step.LiftMould, town.Mould.Value, "going to take up the mould");
            }
            else if (town.Mould == null)
            {
                mouldKind = next;
                var (have, going) = Get(town, bag, s => SmithWork.IsMould(s, next), 1, "the mould");
                if (have) return Go(Step.SetMould, town.Forge!.Value, "going to set out the mould");
                if (going) return true;
            }
            else
            {
                var (haveC, goingC) = Get(town, bag, SmithWork.IsCrucible, 1, "the crucible");
                if (goingC) return true;
                var (haveN, goingN) = Get(town, bag, s => Smithing.IsNugget(SmithWork.Path(s)), Smithing.Nuggets, "copper nuggets");
                if (goingN) return true;
                var (haveF, goingF) = Get(town, bag, s => SmithWork.Path(s) == "charcoal", Smithing.FuelLeast, "charcoal");
                if (goingF) return true;
                if (haveC && haveN && haveF) return Go(Step.Load, town.Forge!.Value, $"going to melt copper for a {next}");
            }
        }

        // Charcoal, while there is anything left to cast
        if (next != null && charcoal < Smithing.CharcoalWanted)
        {
            if (town.CharPit is { } pit && SmithWork.PitReady(world, town) && bag.Any(s => s.Empty)) return Go(Step.OpenPit, pit, "going to open the charcoal pit");
            // The ground first: firewood is only fetched once there is somewhere to burn it
            if (!SmithWork.PitLit(town) && town.CharPit == null && world.ElapsedMilliseconds >= pitAfterMs)
            {
                pitAfterMs = world.ElapsedMilliseconds + 60_000;
                town.CharPit = KilnWork.Site(world, town, p => SmithWork.FitsPit(world, p));
                if (town.CharPit == null) entity.Api.Logger.Notification("[VintageTowns] {0}: no ground by the kilns deep enough for a charcoal pit", town.Name);
            }
            if (!SmithWork.PitLit(town) && town.CharPit is { } site)
            {
                var (haveGrass, goingGrass) = Get(town, bag, s => SmithWork.Path(s) == "drygrass", 1, "dry grass");
                if (goingGrass) return true;
                var (have, going) = Get(town, bag, s => SmithWork.Path(s) == "firewood", Smithing.PitFirewood, "firewood");
                if (going) return true;
                if (have && haveGrass) return Go(Step.LoadPit, site, "going to fill a charcoal pit");
                else if (!have && Recipes.Find("firewood") is { } split && TownCrafting.Doable(world, town, tp, split) is { } doable)
                {
                    if (TownCrafting.Ready(tp, doable)) { making = doable; return Go(Step.Make, Here(), "splitting firewood"); }
                    if (bag.Any(s => s.Empty) && TownCrafting.NextFetch(world, town, tp, doable) is { } wood)
                    {
                        var need = Recipes.Missing(doable, TownCrafting.InBag(tp));
                        wanted = need.Count > 0 ? s => need[0].need.Matches(TownCrafting.CodeOf(s)) : s => TownCrafting.IsTool(s, doable.Tool!);
                        wantedCount = need.Count > 0 ? Held(bag, wanted) + Math.Max(need[0].missing, 8) : 1;
                        return Go(Step.Fetch, wood, "fetching logs to split");
                    }
                }
            }
        }

        if (Deliver(town, bag) is { } put) return put;
        return Doing(NoWork(next == null ? "the town has its copper tools" : !crucible ? "waiting for a fired crucible" : nuggets < Smithing.Nuggets ? "waiting for copper"
            : SmithWork.PitLit(town) ? "waiting on the charcoal pit" : "waiting for charcoal or the mould", Jobs.Smith), false);
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        WalkTo(target, 1.6f);
    }

    private bool Arrived(double within) => reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        var tp = Person;
        if (failed || tp?.Carry == null || Membership()?.town is not { } town) return false;
        var bag = tp.Carry;
        var feet = entity.Pos.XYZ;
        if (!working)
        {
            if (!Arrived(2.6)) return true;
            pathTraverser.Stop();
            if (step is Step.Deliver)
            {
                int moved = TownStorage.DepositWhereItBelongs(world, town, target, bag.Where(s => !s.Empty).ToList(), feet);
                tp.SaveCarry();
                if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                Doing($"delivered {moved} item(s) to storage", false);
                return false;
            }
            if (step is Step.Fetch)
            {
                int got = TownStorage.Take(world, target, bag, s => wanted(s), Math.Max(0, wantedCount - Held(bag, wanted)));
                tp.SaveCarry();
                if (got == 0) retryAfterMs = world.ElapsedMilliseconds + 10_000;
                Doing($"took {got} item(s) from storage", false);
                return false;
            }
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            workAnims = AnimationUtil.Start(entity, workAnimation);
            working = true;
            entity.Pos.Yaw = (float)Math.Atan2(target.X + 0.5 - entity.Pos.X, target.Z + 0.5 - entity.Pos.Z);
        }
        workTime += dt * pace;
        if (workTime < workSeconds) return true;

        string done;
        switch (step)
        {
            case Step.BuildForge: done = SmithWork.PlaceForge(world, town) ? "set up a forge" : "found nowhere for a forge"; break;
            case Step.SetMould: done = SmithWork.PlaceMould(world, town, bag, mouldKind) ? $"set out a {mouldKind} mould" : "found nowhere for the mould"; break;
            case Step.LiftMould: SmithWork.LiftMould(world, town, bag, feet); done = "took up the mould"; break;
            case Step.Load: done = SmithWork.LoadForge(world, town, bag) ? "put copper on to melt" : "could not load the forge"; break;
            case Step.Stoke: done = SmithWork.Stoke(world, town, bag) ? "fed the forge" : "had no charcoal for the forge"; break;
            case Step.Pour: done = SmithWork.Pour(world, town, bag, feet); break;
            case Step.TakeHead: done = SmithWork.TakeHead(world, town, bag, feet); break;
            case Step.Make: done = making != null ? TownCrafting.Craft(world, tp, making).message : "had nothing to make"; break;
            case Step.Crush: done = SmithWork.Crush(world, bag, feet); break;
            case Step.LoadPit: done = SmithWork.LoadPit(world, town, bag) ? "lit a charcoal pit" : "could not fill the pit"; break;
            default: done = SmithWork.OpenPit(world, town, bag, feet); break;
        }
        // A step that came to nothing is not walked back to at once
        if (done.StartsWith("could not") || done.StartsWith("found nowhere") || done.StartsWith("had no") || done.EndsWith("yet"))
            retryAfterMs = world.ElapsedMilliseconds + 30_000;
        if (step == Step.LoadPit && done.StartsWith("could not")) town.CharPit = null;
        tp.SaveCarry();
        entity.Api.Logger.Notification("[VintageTowns] {0}: {1}", entity.GetName(), done);
        Doing(done, false);
        return false;
    }

    public override void FinishExecute(bool cancelled)
    {
        base.FinishExecute(cancelled);
        AnimationUtil.Stop(entity, workAnims);
    }
}
