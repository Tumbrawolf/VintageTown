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
/// The hunter's day (decisions 512, 514): cook what meat is waiting, see to the traps, then hunt with a bow or a spear, follow what
/// is wounded, butcher what falls and carry it home. Nothing is seen in flight: each shot is rolled at the range it is made from.
/// </summary>
public partial class AiTaskTownHunter : AiTaskTownBase
{
    public const string Code = "vintagetowns-hunter";

    private enum Step { Deliver, FetchWeapon, Stalk, Butcher, FetchInputs, Cook, Join, Track, FetchTrapKit, SetTrap, SeeTrap, Travel }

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
    // The animal it has wounded and is after, and when it last hit it
    private long woundedId, hitAtMs;
    private BlockPos? trapAt;
    private long trapsLookedMs, noSpotUntilMs;
    private const int ArrowsCarried = 16;
    // A trap or bait has been fetched and not yet used, so it is not to be put straight back
    private bool carryingKit;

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
        if (npc.OutX != 0 || npc.OutZ != 0) Whereabouts(town, npc);   // cleared once home, whatever they do now
        if (JobToday(npc) != Jobs.Hunter) return Why("not a hunter");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        if (Person is not { Carry: { } bag } tp) return Why("not ready");
        pace = PaceOf(npc);
        double hour = world.Calendar.HourOfDay;
        if (Needs.IsSleepTime(hour, bedtimeHour, wakeHour)) return Why("asleep hours");

        var from = entity.Pos.XYZ;
        hurry = 1f;
        mateId = "";
        danger = null;
        bool far = Whereabouts(town, npc) > Hunting.FarFromHome, late = hour >= Hunting.HomeHour;
        if (carryingKit)
        {
            trapsLookedMs = 0;
            if (PlanTraps(town, npc, tp) is { } onward) return onward;
            carryingKit = false;
        }
        // Meat does not keep, so it is cooked before anything else; this comes before emptying the bag, or what was fetched for
        // cooking would be taken straight back
        if (!far && bag.Any(s => s.Empty) && PlanCooking(town, tp) is { } cook) return cook;
        // Then the catch and the cooked food go home; arrows stay with them. Out of town they hunt on until the bag is full or
        // the day is getting on, not a long walk back for each hare
        if ((!far || late || !bag.Any(s => s.Empty))
            && TownStorage.FirstWithPlace(world, town, from, Load(tp)) is { } load && TownStorage.FindNearestWithRoomFor(world, town, from, load) is { } shelf)
        {
            if (far) return HeadHome(town, npc, "with the catch");
            step = Step.Deliver;
            target = shelf;
            return Doing($"bringing the catch to storage at {target}", true);
        }
        if (hour < Hunting.FromHour || hour >= Hunting.ToHour) return far ? HeadHome(town, npc, "for the evening") : Doing("home for the evening", false);
        if (entity.GetBehavior<EntityBehaviorHealth>() is { } health && health.Health < health.MaxHealth * 0.6f) return far ? HeadHome(town, npc, "hurt") : Doing("hurt: not hunting today", false);
        if (woundedId != 0 && (world.GetEntityById(woundedId) is not { Alive: true } || world.ElapsedMilliseconds - hitAtMs > Hunting.WoundedMs)) woundedId = 0;
        var party = HunterWork.Party(world, town);
        bool paired = party.Any(n => n.Id == npc.Id);
        if (!far && !paired && woundedId == 0 && PlanTraps(town, npc, tp) is { } trapping) return trapping;
        if (!paired && woundedId == 0 && town.FoodDaysNow >= Hunting.PlentyDays)
            return far ? HeadHome(town, npc, "with food enough in store") : Doing(NoWork("plenty of food in store, so no hunting", Jobs.Hunter), false);

        // A bow when there is one and arrows for it, a spear otherwise
        var held = tp.RightHandItemSlot?.Itemstack;
        bool bow = TownCrafting.IsTool(held, "bow"), arrows = bag.Any(s => HunterWork.IsArrow(s.Itemstack));
        BlockCoord? rack = null;
        if (bow && !arrows) rack = TownStorage.FindNearest(world, town, from, HunterWork.IsArrow)?.storage
                                   ?? TownStorage.FindNearest(world, town, from, s => TownCrafting.IsTool(s, "spear"))?.storage;
        else if (!bow && woundedId == 0 && HunterWork.Stored(world, town, HunterWork.IsArrow) > 0)
            rack = TownStorage.FindNearest(world, town, from, s => TownCrafting.IsTool(s, "bow"))?.storage;
        if (rack == null && !TownCrafting.IsTool(held, "weapon"))
            rack = TownStorage.FindNearest(world, town, from, s => TownCrafting.IsTool(s, "spear"))?.storage;
        // A copper spear in store is taken in place of a stone one (decision 600)
        if (rack == null && !far && woundedId == 0 && TownCrafting.IsTool(held, "spear") && !held!.Collectible.Code.Path.EndsWith("-copper"))
            rack = TownStorage.FindNearest(world, town, from, s => TownCrafting.IsTool(s, "spear") && s.Collectible.Code.Path.EndsWith("-copper"))?.storage;
        if (rack is { } weapons)
        {
            if (far) return HeadHome(town, npc, "for what they hunt with");
            step = Step.FetchWeapon;
            target = weapons;
            return Doing($"fetching what they hunt with from storage at {target}", true);
        }
        if (!TownCrafting.IsTool(held, "weapon") || bow && !arrows)
            return far ? HeadHome(town, npc, "for what they hunt with") : Doing(NoWork("needs a spear, or a bow and arrows, from storage", Jobs.Hunter), false);

        if (paired) return PlanDanger(town, npc, tp, party);

        long now = world.ElapsedMilliseconds;
        if (HunterWork.Carcass(world, from, e => Allowed(e, npc.Id)) is { } dead)
        {
            step = Step.Butcher;
            quarry = dead;
        }
        else
        {
            // What is already wounded comes first, however far it has run within reason
            var game = woundedId == 0 ? null : world.GetEntityById(woundedId);
            if (game != null && game.Pos.HorDistanceTo(new Vec3d(town.Center.X, town.Center.Y, town.Center.Z)) > Hunting.ChaseRange)
            {
                woundedId = 0;
                game = null;
            }
            game ??= HunterWork.Prey(world, town, from, e => Allowed(e, npc.Id));
            if (game == null)
            {
                if (!late) return GoOut(town, npc);
                return far ? HeadHome(town, npc, "as the day is getting on") : Doing(NoWork("too late in the day to go out after game", Jobs.Hunter), false);
            }
            if (!chasing.TryGetValue(game.EntityId, out long since) || now - since > ChaseMs * 2) chasing[game.EntityId] = since = now;
            if (game.EntityId != woundedId && now - since > ChaseMs)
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
        if (step == Step.Stalk) hurry = 1.8f;
        return Doing(step == Step.Butcher ? $"going to butcher a {Hunting.Kind(quarry.Code.Path)}"
            : $"{(quarry.EntityId == woundedId ? "following a wounded" : "stalking a")} {Hunting.Kind(quarry.Code.Path)} at {target}", true);
    }

    /// <summary>What goes back to storage: everything but the arrows they hunt with.</summary>
    private static IEnumerable<ItemSlot> Load(EntityTownsperson tp) =>
        tp.Carry!.Where(s => !s.Empty && !HunterWork.IsArrow(s.Itemstack));

    /// <summary>
    /// The traps (decision 514): take what one has caught, bait one that stands empty, or set out another. Null when there is
    /// nothing to do with them.
    /// </summary>
    private bool? PlanTraps(TownData town, NpcData npc, EntityTownsperson tp)
    {
        var ba = world.BlockAccessor;
        long now = world.ElapsedMilliseconds;
        HunterWork.RollTraps(world, town);
        if (now - trapsLookedMs < 15_000) return null;
        trapsLookedMs = now;
        var bag = tp.Carry!;
        bool baitHeld = bag.Any(s => HunterWork.IsBait(world, s.Itemstack));
        BlockCoord? baitAt = baitHeld ? null : TownStorage.FindNearest(world, town, entity.Pos.XYZ, s => HunterWork.IsBait(world, s))?.storage;
        bool hungry = town.FoodDaysNow < Hunting.PlentyDays;

        foreach (var at in town.Traps.ToList())
        {
            var pos = new BlockPos(at.X, at.Y, at.Z);
            if (ba.GetChunkAtBlockPos(pos) == null) continue;
            if (ba.GetBlockEntity(pos) is not BlockEntityAnimalTrap trap) { town.Traps.Remove(at); continue; }   // gone, or taken by a player
            bool wants = trap.TrapState is EnumTrapState.Trapped or EnumTrapState.Destroyed
                || trap.TrapState == EnumTrapState.Empty && hungry && (baitHeld || baitAt != null);
            if (!wants) continue;
            if (Mod?.Reservations.TryReserve($"trap:{at.X},{at.Z}", npc.Id, now, 60_000) != true) continue;
            if (trap.TrapState == EnumTrapState.Empty && !baitHeld) return FetchKit(baitAt!.Value, "bait for a trap");
            step = Step.SeeTrap;
            trapAt = pos;
            target = at;
            return Doing($"going to see to a trap at {target}", true);
        }

        if (!hungry || town.Traps.Count >= Hunting.Traps || now < noSpotUntilMs || !baitHeld && baitAt == null) return null;
        // Somewhere to put it is looked for before anything is fetched, or trap and bait go out of storage and straight back
        if (HunterWork.TrapSpot(world, town) is not { } spot) { noSpotUntilMs = now + LeftMs; return null; }
        if (!bag.Any(s => HunterWork.IsTrap(s.Itemstack)))
            return TownStorage.FindNearest(world, town, entity.Pos.XYZ, HunterWork.IsTrap) is { } shelf ? FetchKit(shelf.storage, "a basket trap") : null;
        if (!baitHeld) return FetchKit(baitAt!.Value, "bait for a trap");
        step = Step.SetTrap;
        trapAt = spot;
        target = new BlockCoord(spot.X, spot.Y, spot.Z);
        return Doing($"going to set a trap at {target}", true);
    }

    private bool FetchKit(BlockCoord from, string what)
    {
        step = Step.FetchTrapKit;
        target = from;
        return Doing($"fetching {what} from storage at {target}", true);
    }

    private void DoTrap(TownData town, EntityTownsperson tp)
    {
        var bag = tp.Carry!;
        var ba = world.BlockAccessor;
        carryingKit = false;
        if (trapAt is not { } pos) return;
        if (step == Step.SetTrap)
        {
            var slot = bag.FirstOrDefault(s => HunterWork.IsTrap(s.Itemstack));
            if (slot?.Itemstack?.Block is not { } block || ba.GetBlock(pos).Id != 0 && ba.GetBlock(pos).Replaceable < 6000) return;
            ba.SetBlock(block.BlockId, pos, slot.Itemstack);
            if (ba.GetBlockEntity(pos) is not BlockEntityAnimalTrap placed) return;
            slot.TakeOut(1);
            slot.MarkDirty();
            town.Traps.Add(new BlockCoord(pos.X, pos.Y, pos.Z));
            HunterWork.Bait(world, placed, bag);
            Doing("set a trap", false);
            return;
        }
        if (ba.GetBlockEntity(pos) is not BlockEntityAnimalTrap trap) return;
        if (trap.TrapState == EnumTrapState.Destroyed)
        {
            ba.SetBlock(0, pos);
            town.Traps.RemoveAll(t => t.X == pos.X && t.Y == pos.Y && t.Z == pos.Z);
            if (world.GetItem(new AssetLocation("game:cattailtops")) is { } tops) TownStorage.GiveOrDrop(world, bag, new ItemStack(tops, 6), entity.Pos.XYZ);
            Doing("cleared away a broken trap", false);
        }
        else if (trap.TrapState == EnumTrapState.Trapped)
        {
            var got = HunterWork.EmptyTrap(world, trap);
            string caught = string.Join(", ", got.Select(s => $"{s.StackSize}x {s.Collectible.Code.Path}"));   // read before storing empties the stacks
            Tally.Gained(world, "trap", bag, () => { foreach (var stack in got) TownStorage.GiveOrDrop(world, bag, stack, entity.Pos.XYZ); });
            if (got.Count > 0) entity.Api.Logger.Notification("[VintageTowns] {0} took {1} from a trap", entity.GetName(), caught);
            HunterWork.Bait(world, trap, bag);
            Doing(got.Count > 0 ? "took the catch from a trap" : "reset a trap that had shut on nothing", false);
        }
        else if (HunterWork.Bait(world, trap, bag)) Doing("baited a trap", false);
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
        // Looked at again sooner while closing on an animal, which will not wait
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
            // A trap that cannot be got to is forgotten; a wounded animal is tried for again
            if (step == Step.SeeTrap && Membership()?.town is { } t) t.Traps.RemoveAll(x => x.Equals(target));
            if (step == Step.Travel) LegMissed();
            if (step == Step.SetTrap) noSpotUntilMs = world.ElapsedMilliseconds + LeftMs;
            if (step is Step.Stalk or Step.Butcher && quarry != null && quarry.EntityId != woundedId) leftAlone[quarry.EntityId] = world.ElapsedMilliseconds + LeftMs;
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
                if (distance <= Range(tp) && HunterWork.InSight(world.BlockAccessor, entity.Pos.XYZ.Add(0, 1.5, 0), quarry.Pos.XYZ.Add(0, 0.4, 0)))
                    StopAndWork("hit");
                // It has moved on: look where it is now
                else return !reached && world.ElapsedMilliseconds - stalkedAtMs < (quarry.EntityId == woundedId ? RepathMs / 3 : RepathMs);
            }
            Face(quarry.Pos.XYZ);
            workTime += dt * pace;
            if (workTime < 1f) return true;
            Shoot(tp, distance);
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
            Tally.Gained(world, "butcher", bag, () => { foreach (var stack in got) TownStorage.GiveOrDrop(world, bag, stack, entity.Pos.XYZ); });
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

        if (step is Step.SetTrap or Step.SeeTrap)
        {
            if (!working)
            {
                if (!Arrived(2.5)) return true;
                StopAndWork("hit");
            }
            workTime += dt * pace;
            if (workTime < 2f) return true;
            if (Membership()?.town is { } keeper) DoTrap(keeper, tp);
            tp.SaveCarry();
            return false;
        }

        if (!Arrived(2.5)) return true;
        if (step == Step.Travel) { legMisses = 0; return false; }
        if (step == Step.FetchTrapKit)
        {
            if (!bag.Any(s => HunterWork.IsTrap(s.Itemstack))) TownStorage.Take(world, target, bag, HunterWork.IsTrap, 1);
            if (!bag.Any(s => HunterWork.IsBait(world, s.Itemstack))) TownStorage.Take(world, target, bag, s => HunterWork.IsBait(world, s), 4);
            tp.SaveCarry();
            carryingKit = true;
            return false;
        }
        if (step == Step.FetchInputs)
        {
            int moved = cooking == null ? 0 : TownCrafting.FetchInto(world, target, tp, cooking);
            tp.SaveCarry();
            if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
            return false;
        }
        if (step == Step.FetchWeapon)
        {
            var hand = tp.RightHandItemSlot;
            var store = TownStorage.Inventory(world, target);
            if (hand == null || store == null) return false;
            bool bowHeld = TownCrafting.IsTool(hand.Itemstack, "bow"), arrowsHeld = bag.Any(s => HunterWork.IsArrow(s.Itemstack));
            if (bowHeld && !arrowsHeld && TownStorage.Take(world, target, bag, HunterWork.IsArrow, ArrowsCarried) > 0) { tp.SaveCarry(); Doing("took arrows", false); return false; }
            // A bow where there are arrows for one, else a spear
            var slot = (HunterWork.Stored(world, Membership()!.Value.town, HunterWork.IsArrow) > 0 || arrowsHeld && !bowHeld
                           ? store.FirstOrDefault(s => TownCrafting.IsTool(s.Itemstack, "bow")) : null)
                       ?? store.Where(s => TownCrafting.IsTool(s.Itemstack, "spear"))
                           .OrderByDescending(s => s.Itemstack!.Collectible.Code.Path.EndsWith("-copper")).FirstOrDefault();
            if (slot == null) { retryAfterMs = world.ElapsedMilliseconds + 30_000; return false; }
            if (!hand.Empty) TownStorage.GiveOrDrop(world, bag, hand.TakeOutWhole(), entity.Pos.XYZ);
            hand.Itemstack = slot.TakeOutWhole();
            slot.MarkDirty();
            hand.MarkDirty();
            if (TownCrafting.IsTool(hand.Itemstack, "bow")) TownStorage.Take(world, target, bag, HunterWork.IsArrow, ArrowsCarried);
            tp.SaveCarry();
            Doing("took up a weapon from storage", false);
            return false;
        }
        if (step == Step.Deliver)
        {
            int moved = Membership()?.town is { } own
                ? TownStorage.DepositWhereItBelongs(world, own, target, Load(tp).ToList(), entity.Pos.XYZ)
                : TownStorage.Deposit(world, target, bag);
            tp.SaveCarry();
            if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 10_000;
            Doing($"delivered {moved} item(s) to storage at {target}", false);
        }
        return false;
    }

    private static double Range(EntityTownsperson tp) =>
        TownCrafting.IsTool(tp.RightHandItemSlot?.Itemstack, "bow") ? Hunting.BowRange : Hunting.ThrowRange;

    private void Shoot(EntityTownsperson tp, double distance)
    {
        var hand = tp.RightHandItemSlot;
        if (quarry == null || hand?.Itemstack is not { } weapon) return;
        bool bow = TownCrafting.IsTool(weapon, "bow");
        var arrow = bow ? tp.Carry!.FirstOrDefault(s => HunterWork.IsArrow(s.Itemstack)) : null;
        if (bow && arrow == null) return;
        bool hit = world.Rand.NextDouble() < Hunting.HitChance(distance, Range(tp));
        if (hit)
        {
            if (Hunting.IsPrey(quarry.Code.Path)) woundedId = quarry.EntityId;   // a wounded wolf is for the pair, not one alone
            hitAtMs = world.ElapsedMilliseconds;
            quarry.ReceiveDamage(new DamageSource { Source = EnumDamageSource.Entity, SourceEntity = entity, CauseEntity = entity, Type = EnumDamageType.PiercingAttack },
                bow ? 7f : Math.Max(8f, weapon.Collectible.GetAttackPower(weapon) * 2f));
        }
        // Most arrows are picked up again; one in four is lost or broken
        if (arrow != null && world.Rand.NextDouble() < 0.25)
        {
            arrow.TakeOut(1);
            arrow.MarkDirty();
            tp.SaveCarry();
        }
        weapon.Collectible.DamageItem(world, entity, hand, 1, true);
        hand.MarkDirty();
        if (!quarry.Alive)
        {
            woundedId = 0;
            entity.Api.Logger.Notification("[VintageTowns] {0} brought down a {1}", entity.GetName(), quarry.Code.Path);
        }
        Doing(!quarry.Alive ? "brought it down" : hit ? "wounded it, and is after it" : "missed", false);
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
