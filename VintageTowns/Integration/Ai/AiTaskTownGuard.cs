using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The guard's day (decision 608): take up a weapon, meet whatever comes into the town, go after dangers that have been marked
/// near it, and otherwise walk the round of the square, stores and buildings. Nothing is chased alone that two should face.
/// </summary>
public class AiTaskTownGuard : AiTaskTownBase
{
    public const string Code = "vintagetowns-guard";

    private enum Step { FetchWeapon, Patrol, Fight, Join, Track }

    private const float Reach = 2.8f, SwingSeconds = 1.2f, LookSeconds = 6f;
    private const long RepathMs = 1_500, FightMs = 120_000, LeftMs = 300_000;

    private Step step;
    private BlockCoord target;
    private Entity? quarry;
    private int post;
    private float workTime;
    private long startedAtMs, fightingSince;
    private long foughtId;
    private bool swinging;
    private List<string> workAnims = new();

    public AiTaskTownGuard(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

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

    private static BlockCoord At(Entity e) { var p = e.Pos.AsBlockPos; return new BlockCoord(p.X, p.Y, p.Z); }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Guard) return Why("not a guard");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        if (Person is not { Carry: { } } tp) return Why("not ready");
        pace = PaceOf(npc);
        hurry = 1f;
        double hour = world.Calendar.HourOfDay;
        bool night = Needs.IsSleepTime(hour, 20, 6);
        if (night && !GuardWork.Up(world, town, npc)) return Why("asleep hours");
        if (!GuardWork.Fit(tp)) return Doing("hurt: keeping out of it", false);

        var from = entity.Pos.XYZ;
        int held = GuardWork.Worth(tp.RightHandItemSlot?.Itemstack);
        if (TownStorage.FindNearest(world, town, from, s => GuardWork.Worth(s) > held) is { } rack)
            return Go(Step.FetchWeapon, rack.storage, $"fetching a weapon from storage at {rack.storage}");
        if (held == 0) return Doing(NoWork("needs a spear from storage to stand guard", Jobs.Guard), false);

        var guards = GuardWork.Guards(world, town).Where(GuardWork.Armed).ToList();
        long now = world.ElapsedMilliseconds;
        if (GuardWork.Intruder(world, town) is { } beast)
        {
            string kind = GuardWork.NameOf(beast) ?? "creature";
            int against = GuardWork.Against(world, beast);
            if (!Guarding.CanTake(guards.Count, against)) return Doing($"too many for the guards: keeping clear of the {kind}", false);
            if (beast.EntityId != foughtId) { foughtId = beast.EntityId; fightingSince = now; }
            if (now - fightingSince <= FightMs || now - fightingSince > FightMs + LeftMs)
            {
                if (now - fightingSince > FightMs) fightingSince = now;
                // With more than one can take alone, they meet up first
                int beside = guards.Count(g => g.Pos.DistanceTo(entity.Pos.XYZ) <= 14);
                if (!Guarding.CanTake(beside, against) && guards[0].NpcId != npc.Id && entity.Pos.DistanceTo(guards[0].Pos.XYZ) > 10)
                    return Go(Step.Join, At(guards[0]), $"going to join {guards[0].GetName()} against the {kind}");
                quarry = beast;
                hurry = 1.8f;
                return Go(Step.Fight, At(beast), $"going for the {kind} at {At(beast)}");
            }
        }

        if (!night && hour >= Guarding.FromHour && hour < Guarding.ToHour && GuardWork.Marked(world, town) is { } mark)
        {
            var spot = new Vec3d(mark.Pos.X + 0.5, mark.Pos.Y, mark.Pos.Z + 0.5);
            var near = GuardWork.Hostiles(world, spot, 32).Where(e => GuardWork.NameOf(e) == mark.Kind)
                .OrderBy(e => e.Pos.SquareDistanceTo(from.X, from.Y, from.Z)).FirstOrDefault();
            bool together = Guarding.CanTake(guards.Count(g => g.Pos.DistanceTo(entity.Pos.XYZ) <= 14), Guarding.Strength(mark.Kind) * Math.Max(1, mark.Count));
            if (!together && guards[0].NpcId != npc.Id && entity.Pos.DistanceTo(guards[0].Pos.XYZ) > 10)
                return Go(Step.Join, At(guards[0]), $"going to join {guards[0].GetName()} after the {mark.Kind}");
            if (!together && guards.Skip(1).Any(g => g.Pos.DistanceTo(entity.Pos.XYZ) > 14))
                return Doing($"waiting for the others before going after the {mark.Kind}", false);
            if (near != null)
            {
                int against = GuardWork.Against(world, near);
                if (!Guarding.CanTake(guards.Count, against))
                {
                    GuardWork.GiveUp(world, town, mark, LeftMs);
                    return Doing($"too many of the {mark.Kind} for the guards", false);
                }
                quarry = near;
                hurry = 1.8f;
                return Go(Step.Fight, At(near), $"going for the {mark.Kind} at {At(near)}");
            }
            if (world.BlockAccessor.GetChunkAtBlockPos(mark.Pos.X, mark.Pos.Y, mark.Pos.Z) == null)
            {
                GuardWork.GiveUp(world, town, mark, LeftMs * 6);
                return Doing($"the {mark.Kind} was marked too far off to look for", false);
            }
            if (entity.Pos.HorDistanceTo(spot) <= 16)
            {
                town.Threats.Remove(mark);
                TownRegistry.Record(town, world.Calendar.TotalDays, $"{entity.GetName()} found no {mark.Kind} where one was marked.");
                return Doing($"no {mark.Kind} here any more", false);
            }
            return Go(Step.Track, mark.Pos, $"going to where a {mark.Kind} was marked");
        }

        var round = Posts(town);
        // Guards start at different points of the round, so they are not all in one place
        int offset = Math.Max(0, guards.FindIndex(g => g.NpcId == npc.Id)) * round.Count / Math.Max(1, guards.Count);
        var to = round[(post + offset) % round.Count];
        return Go(Step.Patrol, to, night ? $"on watch, at {to}" : $"walking the round, to {to}");
    }

    /// <summary>The round: the square, what has been built, the chests and the pits.</summary>
    private static List<BlockCoord> Posts(TownData town)
    {
        var posts = new List<BlockCoord> { town.Center };
        foreach (var b in town.Standing())
            posts.Add(new BlockCoord(b.Area.X - 2, town.Center.Y, b.Area.Z - 2));
        posts.AddRange(town.Storage);
        foreach (var p in town.PitStores.Concat(town.PitFields).Concat(town.PitReeds))
            posts.Add(new BlockCoord(p.MinX - 2, town.Center.Y, p.MinZ - 2));
        foreach (var f in town.Markers.Where(x => x.Job == WorkAreas.Farm))
            posts.Add(f.Pos);
        // Round the middle in turn, and no two posts on top of each other
        var spread = new List<BlockCoord>();
        foreach (var p in posts.OrderBy(p => Math.Atan2(p.Z - town.Center.Z, p.X - town.Center.X)))
            if (spread.All(q => Math.Abs(q.X - p.X) > 6 || Math.Abs(q.Z - p.Z) > 6)) spread.Add(p);
        return spread.Count == 0 ? new List<BlockCoord> { town.Center } : spread;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        workTime = 0;
        swinging = false;
        startedAtMs = world.ElapsedMilliseconds;
        WalkTo(target, step == Step.Fight ? 1.8f : 1.6f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (Person is not { Carry: { } bag } tp || Membership() is not { } m) return false;
        var town = m.town;

        if (step == Step.Fight)
        {
            if (quarry is not { Alive: true } || !GuardWork.Fit(tp)) return false;
            if (GuardWork.Stands(world, town, tp)) tp.StandingGroundUntilMs = world.ElapsedMilliseconds + 4_000;
            double distance = entity.Pos.DistanceTo(quarry.Pos.XYZ);
            if (distance > Reach)
            {
                // It has moved on, or they were beaten back: look again where it is now
                return !swinging && !reached && !failed && world.ElapsedMilliseconds - startedAtMs < RepathMs;
            }
            if (!swinging)
            {
                Mod?.Walkers?.Cancel(entity);
                pathTraverser.Stop();
                if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
                workAnims = AnimationUtil.Start(entity, "hit");
                swinging = true;
            }
            entity.Pos.Yaw = (float)Math.Atan2(quarry.Pos.X - entity.Pos.X, quarry.Pos.Z - entity.Pos.Z);
            workTime += dt * pace;
            if (workTime < SwingSeconds) return true;
            Strike(tp);
            return false;
        }

        if (failed)
        {
            if (step == Step.Patrol) post++;
            return false;
        }
        // Whatever comes into the town breaks off the round
        if (step is Step.Patrol or Step.Track && GuardWork.Intruder(world, town) != null) return false;
        if (step == Step.Join) return !reached && world.ElapsedMilliseconds - startedAtMs < 4_000;

        bool arrived = reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= 3 * 3;
        if (step == Step.Track)
        {
            double dx = target.X - entity.Pos.X, dz = target.Z - entity.Pos.Z;
            return !arrived && dx * dx + dz * dz > 16 * 16;
        }
        if (!arrived) return true;

        if (step == Step.FetchWeapon)
        {
            var hand = tp.RightHandItemSlot;
            var slot = TownStorage.Inventory(world, target)?.Where(s => GuardWork.Blade(s.Itemstack))
                .OrderByDescending(s => GuardWork.Worth(s.Itemstack)).FirstOrDefault();
            if (hand == null || slot == null || GuardWork.Worth(slot.Itemstack) <= GuardWork.Worth(hand.Itemstack))
            {
                retryAfterMs = world.ElapsedMilliseconds + 30_000;
                return false;
            }
            if (!hand.Empty) TownStorage.GiveOrDrop(world, bag, hand.TakeOutWhole(), entity.Pos.XYZ);
            hand.Itemstack = slot.TakeOutWhole();
            slot.MarkDirty();
            hand.MarkDirty();
            tp.SaveCarry();
            Doing("took up a weapon from storage", false);
            return false;
        }

        // At a post: a look round, then on to the next
        workTime += dt;
        if (workTime < LookSeconds) return true;
        post++;
        return false;
    }

    private void Strike(EntityTownsperson tp)
    {
        var hand = tp.RightHandItemSlot;
        if (quarry == null || hand?.Itemstack is not { } weapon) return;
        quarry.ReceiveDamage(new DamageSource { Source = EnumDamageSource.Entity, SourceEntity = entity, CauseEntity = entity, Type = EnumDamageType.PiercingAttack },
            Math.Max(6f, weapon.Collectible.GetAttackPower(weapon) * 2f));
        weapon.Collectible.DamageItem(world, entity, hand, 1, true);
        hand.MarkDirty();
        if (quarry.Alive) { Doing($"fighting a {GuardWork.NameOf(quarry)}", false); return; }
        string kind = Threats.NameOf(quarry.Code.Path) ?? "creature";
        entity.Api.Logger.Notification("[VintageTowns] {0} killed a {1} near the town", entity.GetName(), quarry.Code.Path);
        if (Membership()?.town is { } town) TownRegistry.Record(town, world.Calendar.TotalDays, $"{entity.GetName()} killed a {kind}.");
        Doing($"killed the {kind}", false);
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        swinging = false;
        base.FinishExecute(cancelled);
    }
}
