using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// A scout or prospector's trip (decisions 436, 437): pack food, walk out along one heading in short legs looking round at the end of
/// each, camp where night finds them, and come back the same way. The town learns what was seen only when they get home (decision 55).
/// </summary>
public partial class AiTaskTownExplorer : AiTaskTownBase
{
    public const string Code = "vintagetowns-explorer";
    private const int Look = 20, ScoutDepth = 8,  LegMs = 3 * 60_000, Unknown = 0, MostMisses = 6;

    /// <summary>Days of food the town holds before anyone takes several away with them.</summary>
    private const double FoodDaysToPack = 10;

    private enum Errand { Walk, Pack, Unpack, Forage, Build, Work, Stow, Load, Dodge }

    // Food picked on the way once the pack is empty, and the trace a prospector has gone to check (decision 451)
    private bool foraging;
    private BlockPos? bite;
    private readonly HashSet<BlockPos> passed = new();
    private TownFind? aim;

    private readonly double bedtimeHour, wakeHour;

    // The trip, kept between runs of the task: eating and sleeping interrupt it
    private List<BlockCoord> trail = new();
    private List<(int x, int z)> route = new();
    private readonly List<TownFind> seen = new();
    private int leg, misses, waits, packTries;
    private bool homeward, packing, unpack;
    private Errand errand;
    private BlockCoord target;
    private long legStarted, restUntil;

    public AiTaskTownExplorer(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsFloat(20);
        wakeHour = taskConfig["wakeHour"].AsFloat(6);
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;
    private double PerDay => Mod?.Config.SatietyPerDay ?? 1000;
    private double Packed() => Person?.Carry?.Sum(s => TownFood.Satiety(world, s.Itemstack, entity) * (s.Itemstack?.StackSize ?? 0)) ?? 0;

    protected override bool OnTheRoad => true;

    protected override bool Wants()
    {
        if (WaitingToRetry || world.ElapsedMilliseconds < restUntil) return false;
        if (Membership() is not { } m || Person?.Carry is null) return false;
        var (town, npc) = m;
        TownFind? camp = null;
        if (!npc.Away && !unpack) camp = CampFor(town, npc);
        if (!npc.Away && !unpack && camp == null && !Jobs.Explores(JobToday(npc))) return Why("not exploring");
        double hour = world.Calendar.HourOfDay;
        if (Needs.IsSleepTime(hour, bedtimeHour, wakeHour)) return Why("done for the day");

        if (npc.Away)
        {
            Where(npc);
            if (Needs.Hunger(npc, world.Calendar.TotalHours) >= 0.6 && TownFood.EatMeal(world, Person.Carry, npc, entity, PerDay)) Person.SaveCarry();
            if (trail.Count == 0 && !Restore(town, npc)) Resume(town, npc);
            if (!homeward && (campKind.Length > 0 ? CampOver(npc) : ShouldTurnBack(npc, hour))) { if (!LoadFirst(town)) TurnBack(); else return Why($"loading up at {target}", true); }
            if (danger is { } from && Dodge(town, npc, from)) return Why($"keeping clear of danger by {target}", true);
            if (Forage(npc)) return Why($"picking food at {target}", true);
        }
        else
        {
            if (unpack) return Unload(town);
            if (!packing && !npc.SendOut && (hour >= 14 || Needs.IsSleepTime((hour + 6) % 24, bedtimeHour, wakeHour))) return Why("too late in the day to set out");
            if (Pack(town, npc)) return Why($"packing food for a trip from {target}", true);
            if (camp != null && PackCamp(town, camp) is { } more) return more;
            SetOut(town, npc, camp);
        }
        if (campKind.Length > 0 && !homeward && leg >= route.Count) return CampTarget(town, npc);
        if (!NextTarget(town, npc)) return false;
        errand = Errand.Walk;
        return Why($"{(homeward ? "heading home by" : "exploring toward")} {target}", true);
    }

    /// <summary>Food for a few days, if the town can spare it and it is not winter. True while there is a chest to walk to.</summary>
    private bool Pack(TownData town, NpcData npc)
    {
        packing = true;
        var pos = entity.Pos;
        // A prospector takes a pick, if the town has one, to read the deep ores with (decision 595)
        if (packTries < 3 && JobToday(npc) == Jobs.Prospector && !HasPick && Person!.Carry!.Any(s => s.Empty)
            && TownStorage.FindNearest(world, town, pos.XYZ, IsPick) is { } tool)
        {
            target = tool.storage;
            errand = Errand.Pack;
            return true;
        }
        bool spare = town.FoodDaysNow >= FoodDaysToPack && world.Calendar.GetSeason(entity.Pos.AsBlockPos) != EnumSeason.Winter;
        if (spare && packTries < 3 && Packed() < Exploration.TripDays * PerDay && Person!.Carry!.Any(s => s.Empty)
            && TownStorage.FindNearest(world, town, pos.XYZ, s => TownFood.Satiety(world, s, entity) > 0) is { } food)
        {
            target = food.storage;
            errand = Errand.Pack;
            return true;
        }
        return false;
    }

    private void SetOut(TownData town, NpcData npc, TownFind? camp = null)
    {
        packing = false;
        packTries = 0;
        npc.PackedDays = Math.Clamp((int)(Packed() / PerDay), 1, Exploration.TripDays);
        npc.AwaySince = world.Calendar.TotalDays;
        npc.Away = true;
        npc.SendOut = false;
        route = Exploration.Route(town.Center.X, town.Center.Z, town.Trips++, npc.PackedDays);
        aim = JobToday(npc) == Jobs.Prospector ? Exploration.NextTrace(town.Finds, town.Center, Exploration.Reach(npc.PackedDays)) : null;
        if (aim != null) route = Exploration.RouteTo(town.Center.X, town.Center.Z, aim.Pos.X, aim.Pos.Z);
        campKind = camp?.Kind ?? "";
        if (camp != null)
        {
            campAt = camp.Pos;
            aim = null;
            npc.PackedDays = Exploration.TripDays;   // long enough to sleep out
            route = Exploration.RouteTo(town.Center.X, town.Center.Z, camp.Pos.X, camp.Pos.Z);
        }
        passed.Clear();
        foraging = false;
        buildTried = false;
        danger = null;
        dodges = 0;
        trail = new() { town.Center };
        seen.Clear();
        leg = misses = waits = 0;
        homeward = false;
        Where(npc);
    }

    /// <summary>Notes the trip with the townsperson, to be saved with the town.</summary>
    private void Keep(NpcData npc)
    {
        if (!npc.Away || trail.Count == 0) return;
        npc.Trip = new TripData
        {
            Trail = trail.ToList(), Route = route.Select(p => new BlockCoord(p.x, Unknown, p.z)).ToList(), Leg = leg, Homeward = homeward,
            Seen = seen.ToList(), AimKind = aim?.Kind ?? "", Aim = aim?.Pos ?? default, CampKind = campKind, CampAt = campAt,
        };
    }

    /// <summary>Takes up a saved trip where it was left; false when there is none.</summary>
    private bool Restore(TownData town, NpcData npc)
    {
        if (npc.Trip is not { Trail.Count: > 0 } trip) return false;
        trail = trip.Trail.ToList();
        route = trip.Route.Select(p => (p.X, p.Z)).ToList();
        leg = trip.Leg;
        homeward = trip.Homeward;
        seen.Clear();
        seen.AddRange(trip.Seen);
        aim = town.Finds.FirstOrDefault(f => f.Kind == trip.AimKind && f.Pos.Equals(trip.Aim));
        campKind = trip.CampKind;
        campAt = trip.CampAt;
        waits = misses = 0;
        return true;
    }

    /// <summary>A trip saved without its details: walk home in a straight line.</summary>
    private void Resume(TownData town, NpcData npc)
    {
        var c = town.Center;
        double dx = entity.Pos.X - c.X, dz = entity.Pos.Z - c.Z;
        int steps = Math.Max(1, (int)(Math.Sqrt(dx * dx + dz * dz) / Exploration.LegLength));
        trail = new() { c };
        aim = null;
        campKind = "";
        for (int i = 1; i < steps; i++) trail.Add(new BlockCoord(c.X + (int)(dx * i / steps), Unknown, c.Z + (int)(dz * i / steps)));
        trail.Add(new BlockCoord((int)entity.Pos.X, (int)entity.Pos.Y, (int)entity.Pos.Z));
        homeward = true;
        leg = trail.Count - 2;
        waits = misses = 0;
    }

    private bool ShouldTurnBack(NpcData npc, double hour)
    {
        if (!Jobs.Explores(npc.Job)) return true;   // given other work: come home
        var health = entity.WatchedAttributes.GetTreeAttribute("health");
        if (health != null && health.GetFloat("currenthealth") < 0.6f * health.GetFloat("maxhealth", 1)) return true;   // hurt
        if (!npc.Camping) return Needs.IsSleepTime((hour + 3) % 24, bedtimeHour, wakeHour);   // a day trip: home before dark
        double gone = world.Calendar.TotalDays - npc.AwaySince;
        return gone >= npc.PackedDays / 2.0 || Packed() < gone * PerDay;   // half the time gone, or only enough food to get back
    }

    private void Where(NpcData npc)
    {
        npc.AwayX = (int)entity.Pos.X;
        npc.AwayZ = (int)entity.Pos.Z;
    }

    private void TurnBack()
    {
        homeward = true;
        leg = trail.Count - 2;
        waits = 0;
    }

    /// <summary>Picks the next place to walk to, or reports in when the trip is over.</summary>
    private bool NextTarget(TownData town, NpcData npc)
    {
        if (!homeward && (leg >= route.Count && campKind.Length == 0 || misses >= MostMisses || waits > 20)) TurnBack();
        if (homeward && leg < 0) { Report(town, npc); return false; }
        Keep(npc);
        var (x, z) = homeward ? (trail[leg].X, trail[leg].Z) : route[leg];
        npc.AheadX = x;
        npc.AheadZ = z;
        if (homeward && trail[leg].Y != Unknown) { target = trail[leg]; return true; }
        if (world.BlockAccessor.GetChunkAtBlockPos(new BlockPos(x, town.Center.Y, z)) == null)
        {
            // The land ahead is still being loaded: wait for it
            waits++;
            restUntil = world.ElapsedMilliseconds + 5_000;
            return false;
        }
        if (!homeward) (x, z) = Exploration.Detour(town.Center.X, town.Center.Z, x, z, misses);   // another try goes round
        if (Ground(x, z) is not { } spot)
        {
            if (homeward) leg--;
            else Miss();
            restUntil = world.ElapsedMilliseconds + 2_000;
            return false;
        }
        waits = 0;
        target = spot;
        return true;
    }

    /// <summary>A leg that could not be walked: try either side of it, then aim for the one beyond (decision 457).</summary>
    private void Miss()
    {
        if (++misses % 3 == 0) leg++;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        legStarted = world.ElapsedMilliseconds;
        WalkTo(target, 2f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (Membership() is not { } m) return false;
        if (failed || world.ElapsedMilliseconds - legStarted > LegMs)
        {
            if (errand == Errand.Forage) { if (bite != null) passed.Add(bite); }
            else if (errand == Errand.Dodge) { }   // nowhere to step: carry on
            else if (errand is Errand.Work or Errand.Build or Errand.Stow or Errand.Load) CampFailed(m.town, m.npc);
            else if (errand == Errand.Pack) packTries++;
            else if (errand == Errand.Unpack) unpack = false;
            else if (homeward) leg--;                 // skip that point and make for the one before
            else Miss();
            return false;
        }
        // Something dangerous close by ends what they are doing, and the next thing is to get clear
        if (m.npc.Away && errand is Errand.Walk or Errand.Forage or Errand.Work or Errand.Build && Spot()) { StopWork(); return false; }
        if (!reached) return true;
        if (errand == Errand.Work && !Worked(dt)) return true;
        Arrive(m.town, m.npc);
        Keep(m.npc);
        return false;
    }

    private void Arrive(TownData town, NpcData npc)
    {
        switch (errand)
        {
            case Errand.Dodge:
                Where(npc);
                break;
            case Errand.Build:
                Build(town);
                break;
            case Errand.Work:
                Harvest();
                break;
            case Errand.Stow:
                Stow();
                break;
            case Errand.Load:
                Load();
                TurnBack();
                break;
            case Errand.Forage:
                Pick();
                break;
            case Errand.Pack:
                if (!TakeCampGoods()) Take(); else packTries++;
                break;
            case Errand.Unpack:
                Store(town);
                break;
            default:
                Where(npc);
                if (homeward) leg--;
                else
                {
                    trail.Add(target);
                    misses = 0;
                    dodges = 0;
                    leg++;
                    if (campKind.Length == 0) LookRound();
                }
                break;
        }
    }

    /// <summary>Out of food on the road: ripe berries or a mushroom that is safe to eat, close by. True while there is one to walk to.</summary>
    private bool Forage(NpcData npc)
    {
        if (Packed() <= 0 && Needs.Hunger(npc, world.Calendar.TotalHours) >= 0.6) foraging = true;
        if (!foraging) return false;
        if (Packed() >= PerDay / 2 || Person!.Carry!.All(s => !s.Empty)) return foraging = false;
        var ba = world.BlockAccessor;
        var at = entity.Pos.AsBlockPos;
        var found = new List<BlockPos>();
        ba.WalkBlocks(new BlockPos(at.X - 16, Math.Max(1, at.Y - 4), at.Z - 16), new BlockPos(at.X + 16, at.Y + 6, at.Z + 16), (block, x, y, z) =>
        {
            if (block.Id == 0 || block.Code?.Path is not { } path) return;
            if (path.StartsWith("fruitingbush") || path.StartsWith("mushroom-") && TownFood.Satiety(world, new ItemStack(block), entity) > 0)
                found.Add(new BlockPos(x, y, z));
        });
        foreach (var p in found.OrderBy(p => p.DistanceSqTo(at.X, at.Y, at.Z)))
        {
            if (passed.Contains(p) || ba.GetBlock(p).Code.Path.StartsWith("fruitingbush") && !GatherFinder.BushIsRipe(ba, p)) continue;
            if (Ground(p.X, p.Z) is not { } stand || Math.Abs(stand.Y - p.Y) > 2) { passed.Add(p); continue; }
            bite = p;
            target = stand;
            errand = Errand.Forage;
            return true;
        }
        return false;
    }

    private ItemSlot Hand => Person?.RightHandItemSlot ?? new DummySlot();

    private void Pick()
    {
        if (bite is not { } p || Person?.Carry is not { } bag) return;
        passed.Add(p);
        var ba = world.BlockAccessor;
        var block = ba.GetBlock(p);
        ItemStack[] drops = Array.Empty<ItemStack>();
        try
        {
            if (block.Code.Path.StartsWith("fruitingbush"))
            {
                if (GatherFinder.BushIsRipe(ba, p)) drops = GatherFinder.PickBerries(world, ba, p);
            }
            else if (block.Code.Path.StartsWith("mushroom-"))
            {
                drops = new[] { new ItemStack(block) };
                ba.SetBlock(0, p);
            }
        }
        catch (Exception e) { world.Logger.Warning("[VintageTowns] Foraging failed at {0}: {1}", p, e.Message); }
        foreach (var stack in drops)
        {
            var from = new DummySlot(stack);
            foreach (var slot in bag)
                if (!from.Empty) from.TryPutInto(world, slot, from.StackSize);
        }
        Person.SaveCarry();
    }

    /// <summary>Takes food from the chest until the pack holds enough.</summary>
    private void Take()
    {
        packTries++;
        if (Person?.Carry is not { } bag || TownStorage.Inventory(world, target) is not { } inv) return;
        if (Membership() is { } me && JobToday(me.npc) == Jobs.Prospector && !HasPick) TownStorage.Take(world, target, bag, IsPick, 1);
        foreach (var slot in inv)
        {
            if (KitchenWork.IsCrockMeal(world, slot.Itemstack)) continue;   // crocks stay at home
            double each = TownFood.Satiety(world, slot.Itemstack, entity), lacking = Exploration.TripDays * PerDay - Packed();
            if (each <= 0 || lacking <= 0) continue;
            string code = slot.Itemstack!.Collectible.Code.ToString();
            TownStorage.Take(world, target, bag, s => s.Collectible.Code.ToString() == code, (int)Math.Ceiling(lacking / each));
        }
        Person.SaveCarry();
    }

    private static bool IsPick(ItemStack s) => s.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("prospectingpick-");

    private bool HasPick => Person?.Carry?.Any(s => s.Itemstack != null && IsPick(s.Itemstack)) == true;

    /// <summary>What is left in the pack goes back into storage.</summary>
    private bool Unload(TownData town)
    {
        if (Person!.Carry!.FirstOrDefault(s => !s.Empty) is not { } load
            || TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, load) is not { } shelf)
        {
            unpack = false;
            return false;
        }
        target = shelf;
        errand = Errand.Unpack;
        return Why($"unpacking at {target}", true);
    }

    private void Store(TownData town)
    {
        if (Person?.Carry is not { } bag) return;
        if (TownStorage.DepositWhereItBelongs(world, town, target, bag, entity.Pos.XYZ) == 0) unpack = false;
        Person.SaveCarry();
    }

    private void LookRound()
    {
        if (Membership() is not { } m) return;
        bool prospecting = JobToday(m.npc) == Jobs.Prospector;
        var ba = world.BlockAccessor;
        var at = entity.Pos.AsBlockPos;
        var here = new Dictionary<string, (BlockCoord pos, int count)>();
        var notes = new LandNotes();
        ba.WalkBlocks(new BlockPos(at.X - Look, Math.Max(1, at.Y - ScoutDepth), at.Z - Look),
            new BlockPos(at.X + Look, at.Y + ScoutDepth, at.Z + Look),
            (block, x, y, z) =>
            {
                if (block.Id == 0 || block.Code?.Path is not { } path) return;
                if (!prospecting) { notes.See(path, x, y, z); return; }
                var kind = path.StartsWith("looseores-") ? Exploration.ProspectorNotes(path) : null;
                if (kind == null) return;
                here[kind] = here.TryGetValue(kind, out var old) ? (old.pos, old.count + 1) : (new BlockCoord(x, y, z), 1);
            });
        // A prospector finds ore in the rock all the way down, and notes where each kind comes nearest the top (decision 588)
        if (prospecting)
            MineWork.OresIn(ba, new BlockPos(at.X - Look, 1, at.Z - Look), new BlockPos(at.X + Look, at.Y + ScoutDepth, at.Z + Look), (block, x, y, z) =>
            {
                if (Exploration.ProspectorNotes(block.Code.Path) is not { } kind) return;
                var pos = new BlockCoord(x, y, z);
                here[kind] = !here.TryGetValue(kind, out var old) ? (pos, 1) : (y > old.pos.Y ? pos : old.pos, old.count + 1);
            });
        foreach (var find in notes.Finds(m.town.Center, world.Calendar.TotalDays)) Exploration.Learn(seen, find);
        // Coming on the outcasts' camp (decision 629)
        if (m.town.Outcasts is { Built: true, Y: > 0 } camp && Math.Abs(camp.X - at.X) <= 64 && Math.Abs(camp.Z - at.Z) <= 64)
            Exploration.Learn(seen, new TownFind { Kind = OutcastWork.Kind, Pos = new BlockCoord(camp.X, camp.Y, camp.Z), Count = 1, Day = world.Calendar.TotalDays });
        foreach (var (kind, found) in here)
            Exploration.Learn(seen, new TownFind { Kind = kind, Pos = found.pos, Count = found.count, Day = world.Calendar.TotalDays });
        if (prospecting) TakeReading(at);
        if (!prospecting)
            foreach (var other in Mod?.Towns.Data.Towns.Where(t => t.Id != m.town.Id && Math.Abs(t.Center.X - at.X) <= 48 && Math.Abs(t.Center.Z - at.Z) <= 48) ?? Enumerable.Empty<TownData>())
                Exploration.Learn(seen, new TownFind { Kind = "the town of " + other.Name, Pos = other.Center, Count = 1, Day = world.Calendar.TotalDays });
    }

    /// <summary>Notes what a reading of the ground here shows, with the rock it was taken on.</summary>
    private void TakeReading(BlockPos at)
    {
        if (!HasPick) return;
        var read = ProspectWork.Read(world, at);
        if (read.Count == 0) return;
        string rock = ProspectWork.Rock(world.BlockAccessor, at.X, at.Z);
        var here = new BlockCoord(at.X, at.Y, at.Z);
        foreach (var (ore, factor) in read)
            Exploration.Learn(seen, new TownFind { Kind = ore + Prospecting.Reading, Pos = here, Count = Prospecting.Level(factor), Rock = rock, Day = world.Calendar.TotalDays });
    }

    private void Report(TownData town, NpcData npc)
    {
        var met = seen.Where(f => f.Kind.StartsWith(Met)).ToList();
        foreach (var f in met)
            Threats.Mark(town.Threats, new TownFind { Kind = f.Kind.Substring(Met.Length), Pos = f.Pos, Count = f.Count, Day = f.Day }, world.Calendar.TotalDays);
        if (met.Count > 0) TownRegistry.Record(town, world.Calendar.TotalDays, $"{entity.GetName()} marked danger: {string.Join(", ", met.Select(f => f.Kind.Substring(Met.Length)).Distinct())}.");
        seen.RemoveAll(f => f.Kind.StartsWith(Met));
        int fresh = seen.Count(f => Exploration.Learn(town.Finds, f));
        // Without a pick a trace can be confirmed by what lies about, but not written off
        if (aim != null && (HasPick || Exploration.Confirms(aim, seen) || JobToday(npc) != Jobs.Prospector) && trail.Any(t => Math.Abs(t.X - aim.Pos.X) <= Look && Math.Abs(t.Z - aim.Pos.Z) <= Look))
        {
            aim.Checked = true;
            TownRegistry.Record(town, world.Calendar.TotalDays, Exploration.Confirms(aim, seen)
                ? $"{entity.GetName()} confirmed {Exploration.TraceMetal(aim.Kind)} ore under the traces."
                : $"{entity.GetName()} found no {Exploration.TraceMetal(aim.Kind)} ore under the traces.");
        }
        aim = null;
        var kinds = seen.Select(f => f.Kind).Distinct().ToList();
        if (campKind.Length > 0) RestIfNeverReached(town);
        if (campKind.Length > 0) TownRegistry.Record(town, world.Calendar.TotalDays, $"{entity.GetName()} came back from camp.");
        else TownRegistry.Record(town, world.Calendar.TotalDays,
            $"{entity.GetName()} came back: " + (kinds.Count == 0 ? "found nothing of note." : $"saw {string.Join(", ", kinds)} ({fresh} new place(s))."));
        world.Logger.Notification("[VintageTowns] {0} is back from exploring with {1} find(s), {2} new", entity.GetName(), seen.Count, fresh);
        campKind = "";
        npc.Away = false;
        npc.Trip = null;
        npc.BackOnDayPlusOne = (int)world.Calendar.TotalDays + 1;
        npc.PackedDays = 0;
        trail.Clear();
        route.Clear();
        seen.Clear();
        unpack = true;
        restUntil = world.ElapsedMilliseconds + 5_000;
    }
}
