using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Crafting;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The hunter's day (decision 512): cook what meat is waiting, then stalk game near the town with a spear, butcher what falls and
/// carry it home. There is no spear in flight: the throw is rolled at the range it is made from.
/// </summary>
public class AiTaskTownHunter : AiTaskTownBase
{
    public const string Code = "vintagetowns-hunter";

    private enum Step { Deliver, FetchSpear, Stalk, Butcher, FetchInputs, Cook, Join, Track }

    private readonly double bedtimeHour, wakeHour;
    private Step step;
    private BlockCoord target;
    private Entity? quarry;
    private Recipe? cooking;
    private float workTime;
    private bool working;
    private long stalkedAtMs;
    private List<string> workAnims = new();
    // How long each animal has been chased, and those given up on for now
    private readonly Dictionary<long, long> chasing = new(), leftAlone = new();
    private const long ChaseMs = 90_000, LeftMs = 300_000, RepathMs = 4_000, WaitMs = 120_000, FightMs = 180_000;
    // Set while after a danger: who goes along, the mark, and since when it has been waited for or fought
    private string mateId = "";
    private TownFind? danger;
    private long waitingSince, fightingSince;

    public AiTaskTownHunter(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    private bool Allowed(Entity e, string npc) =>
        !(leftAlone.TryGetValue(e.EntityId, out long until) && until > world.ElapsedMilliseconds)
        && Mod?.Reservations.IsTakenByOther($"prey:{e.EntityId}", npc, world.ElapsedMilliseconds) != true;

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Hunter) return Why("not a hunter");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        if (Person is not { Carry: { } bag } tp) return Why("not ready");
        pace = PaceOf(npc);
        double hour = world.Calendar.HourOfDay;
        if (Needs.IsSleepTime(hour, bedtimeHour, wakeHour)) return Why("asleep hours");

        var from = entity.Pos.XYZ;
        mateId = "";
        danger = null;
        // Meat does not keep, so it is cooked before anything else; this comes before emptying the bag, or what was fetched for
        // cooking would be taken straight back
        if (bag.Any(s => s.Empty) && PlanCooking(town, tp) is { } cook) return cook;
        // Then the catch and the cooked food go home
        if (bag.FirstOrDefault(s => !s.Empty) is { } load && TownStorage.FindNearestWithRoomFor(world, town, from, load) is { } shelf)
        {
            step = Step.Deliver;
            target = shelf;
            return Doing($"bringing the catch to storage at {target}", true);
        }
        if (hour < Hunting.FromHour || hour >= Hunting.ToHour) return Doing("home for the evening", false);
        if (entity.GetBehavior<EntityBehaviorHealth>() is { } health && health.Health < health.MaxHealth * 0.6f) return Doing("hurt: not hunting today", false);
        var party = HunterWork.Party(world, town);
        bool paired = party.Any(n => n.Id == npc.Id);
        if (!paired && town.FoodDaysNow >= Hunting.PlentyDays) return Doing(NoWork("plenty of food in store, so no hunting", Jobs.Hunter), false);

        if (!TownCrafting.IsTool(tp.RightHandItemSlot?.Itemstack, "spear"))
        {
            if (TownStorage.FindNearest(world, town, from, s => TownCrafting.IsTool(s, "spear")) is not { } rack)
                return Doing(NoWork("needs a spear from storage, and there is none", Jobs.Hunter), false);
            step = Step.FetchSpear;
            target = rack.storage;
            return Doing($"fetching a spear from storage at {target}", true);
        }

        if (paired) return PlanDanger(town, npc, tp, party);

        long now = world.ElapsedMilliseconds;
        if (HunterWork.Carcass(world, from, e => Allowed(e, npc.Id)) is { } dead)
        {
            step = Step.Butcher;
            quarry = dead;
        }
        else
        {
            if (HunterWork.Prey(world, town, from, e => Allowed(e, npc.Id)) is not { } game)
                return Doing(NoWork("no game to be had near the town", Jobs.Hunter), false);
            if (!chasing.TryGetValue(game.EntityId, out long since) || now - since > ChaseMs * 2) chasing[game.EntityId] = since = now;
            if (now - since > ChaseMs)
            {
                leftAlone[game.EntityId] = now + LeftMs;
                chasing.Remove(game.EntityId);
                return Doing($"gave up on a {Hunting.Kind(game.Code.Path)}", false);
            }
            step = Step.Stalk;
            quarry = game;
        }
        Mod?.Reservations.TryReserve($"prey:{quarry.EntityId}", npc.Id, now, 30_000);
        var at = quarry.Pos.AsBlockPos;
        target = new BlockCoord(at.X, at.Y, at.Z);
        return Doing(step == Step.Butcher ? $"going to butcher a {Hunting.Kind(quarry.Code.Path)}" : $"stalking a {Hunting.Kind(quarry.Code.Path)} at {target}", true);
    }

    /// <summary>Raw meat in storage and sticks to roast it on: the first move towards cooking it, or null.</summary>
    private bool? PlanCooking(TownData town, EntityTownsperson tp)
    {
        foreach (var id in new[] { "cook-redmeat", "cook-poultry", "cook-bushmeat" })
        {
            if (Recipes.Find(id) is not { } recipe || TownCrafting.Doable(world, town, tp, recipe) is not { } doable) continue;
            cooking = doable;
            if (TownCrafting.Ready(tp, doable))
            {
                step = Step.Cook;
                return Doing($"making {doable.Name}", true);
            }
            if (TownCrafting.NextFetch(world, town, tp, doable) is not { } fetch) continue;
            step = Step.FetchInputs;
            target = fetch;
            return Doing($"fetching what it needs for {doable.Name} from storage at {target}", true);
        }
        return null;
    }

    /// <summary>
    /// The next move against a marked danger (decision 513): the second joins the first, the first waits for them, and only
    /// together do they close on it.
    /// </summary>
    private bool PlanDanger(TownData town, NpcData npc, EntityTownsperson tp, List<NpcData> party)
    {
        bool leads = party[0].Id == npc.Id;
        var other = party.First(n => n.Id != npc.Id);
        if (HunterWork.Danger(world, town) is not { } mark || HunterWork.Person(world, town, other.Id) is not { } mate)
            return Why("no danger to go after");
        long now = world.ElapsedMilliseconds;
        mateId = other.Id;
        danger = mark;

        if (HunterWork.Carcass(world, entity.Pos.XYZ, e => Allowed(e, npc.Id)) is { } dead)
        {
            step = Step.Butcher;
            quarry = dead;
            Mod?.Reservations.TryReserve($"prey:{dead.EntityId}", npc.Id, now, 30_000);
            var at = dead.Pos.AsBlockPos;
            target = new BlockCoord(at.X, at.Y, at.Z);
            return Doing($"going to butcher a {Hunting.Kind(dead.Code.Path)}", true);
        }
        if (entity.Pos.DistanceTo(mate.Pos.XYZ) > Hunting.Together - 4)
        {
            if (!leads)
            {
                step = Step.Join;
                var at = mate.Pos.AsBlockPos;
                target = new BlockCoord(at.X, at.Y, at.Z);
                return Doing($"going to join {other.Name} to hunt the {mark.Kind}", true);
            }
            if (waitingSince == 0 || now - waitingSince > WaitMs * 2) waitingSince = now;
            if (now - waitingSince > WaitMs)
            {
                waitingSince = 0;
                HunterWork.GiveUp(world, town, mark, LeftMs);
                return Doing($"{other.Name} did not come, so the {mark.Kind} is left for now", false);
            }
            return Doing($"waiting for {other.Name} before going after the {mark.Kind}", false);
        }
        waitingSince = 0;

        var spot = new Vec3d(mark.Pos.X + 0.5, mark.Pos.Y, mark.Pos.Z + 0.5);
        var near = world.GetEntitiesAround(spot, 32, 12, e => e.Alive && e.Code?.Path is { } p && Threats.NameOf(p) == mark.Kind);
        if (near.Length == 0)
        {
            if (world.BlockAccessor.GetChunkAtBlockPos(mark.Pos.X, mark.Pos.Y, mark.Pos.Z) == null)
            {
                HunterWork.GiveUp(world, town, mark, LeftMs * 6);
                return Doing($"the {mark.Kind} was marked too far off to look for", false);
            }
            if (entity.Pos.HorDistanceTo(spot) <= 16)
            {
                town.Threats.Remove(mark);
                TownRegistry.Record(town, world.Calendar.TotalDays, $"{entity.GetName()} and {other.Name} found no {mark.Kind} where one was marked.");
                return Doing($"no {mark.Kind} here any more", false);
            }
            step = Step.Track;
            target = mark.Pos;
            return Doing($"going with {other.Name} to where a {mark.Kind} was marked", true);
        }
        var beast = near.OrderBy(e => e.Pos.SquareDistanceTo(entity.Pos.X, entity.Pos.Y, entity.Pos.Z)).First();
        if (near.Count(e => e.Pos.DistanceTo(beast.Pos.XYZ) <= 16) >= Hunting.PackTooBig)
        {
            HunterWork.GiveUp(world, town, mark, LeftMs);
            return Doing($"too many of the {mark.Kind} for two", false);
        }
        if (fightingSince == 0 || now - fightingSince > FightMs * 2) fightingSince = now;
        if (now - fightingSince > FightMs)
        {
            fightingSince = 0;
            HunterWork.GiveUp(world, town, mark, LeftMs);
            return Doing($"could not get the {mark.Kind}", false);
        }
        step = Step.Stalk;
        quarry = beast;
        var its = beast.Pos.AsBlockPos;
        target = new BlockCoord(its.X, its.Y, its.Z);
        StandGround(tp, mate, beast);
        return Doing($"hunting the {mark.Kind} with {other.Name}", true);
    }

    /// <summary>No running while their partner is at their side and there is nothing about that is too much for them.</summary>
    private void StandGround(EntityTownsperson tp, EntityTownsperson mate, Entity beast)
    {
        if (entity.Pos.DistanceTo(mate.Pos.XYZ) > Hunting.Together || entity.Pos.DistanceTo(beast.Pos.XYZ) > 24) return;
        if (world.GetNearestEntity(entity.Pos.XYZ, 16, 8, e => e.Alive && e.Code?.Path is { } p && Threats.NameOf(p) is { } n && !Hunting.PairCanTake(n)) != null) return;
        tp.StandingGroundUntilMs = world.ElapsedMilliseconds + 4_000;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        stalkedAtMs = world.ElapsedMilliseconds;
        if (step == Step.Cook) { reached = true; failed = false; return; }
        WalkTo(target, 1.6f);
    }

    private bool Arrived(double within) =>
        reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    private void StopAndWork(string animation)
    {
        Mod?.Walkers?.Cancel(entity);
        pathTraverser.Stop();
        if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
        workAnims = AnimationUtil.Start(entity, animation);
        working = true;
    }

    private void Face(Vec3d at) => entity.Pos.Yaw = (float)Math.Atan2(at.X - entity.Pos.X, at.Z - entity.Pos.Z);

    public override bool ContinueExecute(float dt)
    {
        if (Person is not { Carry: { } bag } tp) return false;
        EntityTownsperson? mate = null;
        if (mateId != "" && Membership()?.town is { } ours)
        {
            // The party has broken up (someone hurt, or night): stop, and the flight from the animal takes over
            var party = HunterWork.Party(world, ours);
            if (!party.Any(n => n.Id == mateId) && step is Step.Stalk or Step.Join or Step.Track)
            {
                // Not straight back once healed, or it would be hurt, run and return all day
                if (danger != null) HunterWork.GiveUp(world, ours, danger, LeftMs);
                return false;
            }
            mate = HunterWork.Person(world, ours, mateId);
        }
        if (failed)
        {
            if (mate != null && danger != null && step is Step.Stalk or Step.Track && Membership()?.town is { } town) HunterWork.GiveUp(world, town, danger, LeftMs);
            if (step is Step.Stalk or Step.Butcher && quarry != null) leftAlone[quarry.EntityId] = world.ElapsedMilliseconds + LeftMs;
            return false;
        }

        if (step is Step.Join or Step.Track)
        {
            if (mate == null) return false;
            // The first stops if the second falls behind; the second looks again where the first has got to
            if (step == Step.Track && entity.Pos.DistanceTo(mate.Pos.XYZ) > Hunting.Together) return false;
            if (step == Step.Join && entity.Pos.DistanceTo(mate.Pos.XYZ) <= 4) return false;
            return !reached && world.ElapsedMilliseconds - stalkedAtMs < RepathMs;
        }

        if (step == Step.Stalk)
        {
            if (quarry is not { Alive: true }) return false;
            if (mate != null) StandGround(tp, mate, quarry);
            double distance = entity.Pos.DistanceTo(quarry.Pos.XYZ);
            if (!working)
            {
                if (distance <= Hunting.ThrowRange && HunterWork.InSight(world.BlockAccessor, entity.Pos.XYZ.Add(0, 1.5, 0), quarry.Pos.XYZ.Add(0, 0.4, 0)))
                    StopAndWork("hit");
                // It has moved on: look where it is now
                else return !reached && world.ElapsedMilliseconds - stalkedAtMs < RepathMs;
            }
            Face(quarry.Pos.XYZ);
            workTime += dt * pace;
            if (workTime < 1.5f) return true;
            Throw(tp, distance);
            return false;
        }

        if (step == Step.Butcher)
        {
            if (quarry == null || quarry.Alive) return false;
            if (!working)
            {
                if (entity.Pos.DistanceTo(quarry.Pos.XYZ) > 3.5)
                {
                    // As near as the walk gets and still out of reach: left for now, or it would be walked to for ever
                    if (reached) leftAlone[quarry.EntityId] = world.ElapsedMilliseconds + LeftMs;
                    return !reached;
                }
                StopAndWork("hit");
                Face(quarry.Pos.XYZ);
            }
            workTime += dt * pace;
            if (workTime < 4f) return true;
            var got = HunterWork.Butcher(world, quarry);
            string what = string.Join(", ", got.Select(s => $"{s.StackSize}x {s.Collectible.Code.Path}"));
            foreach (var stack in got) TownStorage.GiveOrDrop(world, bag, stack, entity.Pos.XYZ);
            tp.SaveCarry();
            entity.Api.Logger.Notification("[VintageTowns] {0} butchered a {1}: {2}", entity.GetName(), quarry.Code.Path, what.Length == 0 ? "nothing" : what);
            Doing("butchered the catch", false);
            return false;
        }

        if (step == Step.Cook)
        {
            if (cooking == null) return false;
            if (!working) StopAndWork("hit");
            workTime += dt * pace;
            if (workTime < 4f) return true;
            var (ok, message) = TownCrafting.Craft(world, tp, cooking);
            if (!ok) { retryAfterMs = world.ElapsedMilliseconds + 30_000; entity.Api.Logger.Notification("[VintageTowns] {0}: {1}", entity.GetName(), message); }
            tp.SaveCarry();
            Doing(message, false);
            return false;
        }

        if (!Arrived(2.5)) return true;
        if (step == Step.FetchInputs)
        {
            int moved = cooking == null ? 0 : TownCrafting.FetchInto(world, target, tp, cooking);
            tp.SaveCarry();
            if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
            return false;
        }
        if (step == Step.FetchSpear)
        {
            var hand = tp.RightHandItemSlot;
            var slot = TownStorage.Inventory(world, target)?.FirstOrDefault(s => TownCrafting.IsTool(s.Itemstack, "spear"));
            if (hand == null || slot == null) return false;
            if (!hand.Empty) TownStorage.GiveOrDrop(world, bag, hand.TakeOutWhole(), entity.Pos.XYZ);
            hand.Itemstack = slot.TakeOutWhole();
            slot.MarkDirty();
            hand.MarkDirty();
            tp.SaveCarry();
            Doing("took a spear from storage", false);
            return false;
        }
        if (step == Step.Deliver)
        {
            int moved = Membership()?.town is { } own
                ? TownStorage.DepositWhereItBelongs(world, own, target, bag, entity.Pos.XYZ)
                : TownStorage.Deposit(world, target, bag);
            tp.SaveCarry();
            if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 10_000;
            Doing($"delivered {moved} item(s) to storage at {target}", false);
        }
        return false;
    }

    private void Throw(EntityTownsperson tp, double distance)
    {
        var hand = tp.RightHandItemSlot;
        if (quarry == null || hand?.Itemstack is not { } spear) return;
        bool hit = world.Rand.NextDouble() < Hunting.HitChance(distance);
        if (hit)
            quarry.ReceiveDamage(new DamageSource { Source = EnumDamageSource.Entity, SourceEntity = entity, CauseEntity = entity, Type = EnumDamageType.PiercingAttack },
                Math.Max(4f, spear.Collectible.GetAttackPower(spear) * 1.5f));
        spear.Collectible.DamageItem(world, entity, hand, 1, true);
        hand.MarkDirty();
        if (!quarry.Alive) entity.Api.Logger.Notification("[VintageTowns] {0} brought down a {1}", entity.GetName(), quarry.Code.Path);
        Doing(!quarry.Alive ? "brought it down" : hit ? "wounded it" : "missed", false);
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
