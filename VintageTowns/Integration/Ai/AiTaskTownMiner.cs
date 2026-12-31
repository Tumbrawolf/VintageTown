using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The miner's day (decision 577). With a pick from storage they work the town's mine toward copper ore the town knows of. Without
/// one, or with no ore to mine, they pick up the loose copper lying on the land, which is what a town makes its first pick from.
/// </summary>
public class AiTaskTownMiner : AiTaskTownBase
{
    public const string Code = "vintagetowns-miner";

    private enum Step { Deliver, FetchPick, FetchTorch, FetchLadder, Dig, Quarry, Pick, Travel }

    /// <summary>How much copper, in chunks and pieces, is carried before it is taken home, and the most torches carried.</summary>
    private const int Load = 24, Torches = 8, Ladders = 16;

    private readonly double bedtimeHour, wakeHour;
    private readonly float workSeconds;
    private readonly string workAnimation;
    private bool WindingDown => !KeepsOvernight && Needs.IsSleepTime((world.Calendar.HourOfDay + 0.5) % 24.0, bedtimeHour, wakeHour);

    private Step step;
    private BlockCoord target;
    private MineTarget? digging;
    private QuarryTarget? cutting;
    private readonly Dictionary<(int, int), long> noWay = new();
    private BlockCoord loose;
    private bool working;
    private float workTime, needed;
    private int misses;
    private int unhung;
    private long lookAfterMs;
    private List<string> workAnims = new();
    private List<BlockCoord> lying = new();
    private long lyingUntilMs;

    public AiTaskTownMiner(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        workSeconds = taskConfig["workSeconds"].AsFloat(3f);
        workAnimation = taskConfig["workAnimation"].AsString("hit");
    }

    private EntityTownsperson? Person => entity as EntityTownsperson;

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    private static bool IsPick(ItemStack? s) => TownCrafting.IsTool(s, "pickaxe");
    private static bool IsOreGoods(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c
        && (c.Path.StartsWith("ore-") || c.Path.StartsWith("nugget-"));
    private static bool IsRock(ItemStack? s) => s?.Collectible?.Code is { Domain: "game" } c && c.Path.StartsWith("rock-");

    private bool Go(Step next, BlockCoord to, string activity)
    {
        step = next;
        target = to;
        return Doing(activity, true);
    }

    private bool? Deliver(TownData town, EntityTownsperson tp, Vec3d from, bool torchesToo)
    {
        var load = tp.Carry!.Where(s => !s.Empty && (torchesToo || !TorchWork.IsTorch(s.Itemstack) && !DigFinder.IsLadder(s.Itemstack)) && !IsPick(s.Itemstack)).ToList();
        var first = TownStorage.FirstWithPlace(world, town, from, load);
        if (first == null || TownStorage.FindNearestWithRoomFor(world, town, from, first) is not { } shelf) return null;
        return Go(Step.Deliver, shelf, $"bringing what it mined to storage at {shelf}");
    }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        if (Membership() is not { } m) return Why("not linked to a town");
        var (town, npc) = m;
        if (JobToday(npc) != Jobs.Miner) return Why("not a miner");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        if (Person is not { Carry: { } bag } tp || Mod is not { } mod) return Why("not ready");
        pace = PaceOf(npc);
        var from = entity.Pos.XYZ;
        var ba = world.BlockAccessor;
        digging = null;

        if (WindingDown) return Deliver(town, tp, from, true) ?? Doing("done working for the day", false);
        if (bag.All(s => !s.Empty) || bag.Where(s => IsOreGoods(s.Itemstack) || IsRock(s.Itemstack)).Sum(s => s.StackSize) >= Load)
            if (Deliver(town, tp, from, false) is { } full) return full;

        bool hasPick = IsPick(tp.RightHandItemSlot?.Itemstack) || bag.Any(s => IsPick(s.Itemstack));
        if (!hasPick && TownStorage.FindNearest(world, town, from, IsPick) is { } pick) return Go(Step.FetchPick, pick.storage, "fetching a pick from storage");

        if (hasPick && mod.Reservations.TryReserve($"mine:{town.Id}", npc.Id, world.ElapsedMilliseconds, 90_000))
        {
            if (town.Mine == null) LookForOre(town);
            if (town.Mine is { } mine)
            {
                bool Wanted(BlockCoord ore) => MineWork.VeinOf(ba, town, ore, entity.Api.Logger).Left > 0;
                var next = MineWork.Next(ba, mine, Wanted, out var danger);
                if (next == null && danger == null && !MineWork.Branch(ba, mine, o => Spent(town, o), world.Rand)) GiveUp(town, mine, "worked out");
                else if (danger != null) GiveUp(town, mine, danger);
                else
                {
                    next ??= MineWork.Next(ba, mine, Wanted, out _);
                    // A rung is not dug without a ladder to hang in it
                    if (next != null && Mining.Rung(mine, next.Column) && !bag.Any(s => DigFinder.IsLadder(s.Itemstack)))
                    {
                        if (bag.Any(s => s.Empty) && TownStorage.FindNearest(world, town, from, DigFinder.IsLadder) is { } ladders)
                            return Go(Step.FetchLadder, ladders.storage, "fetching ladders for the shaft");
                        if (mod.CraftOrders.For(town).All(o => o.RecipeId != "ladder"))
                            mod.CraftOrders.Add(town, "ladder", (Math.Min(Ladders, mine.Depth - next.Column + 1) + 2) / 3);
                        Person.Activity = "waiting for ladders for the shaft";
                        next = null;
                    }
                    if (next != null)
                    {
                        if (!bag.Any(s => TorchWork.IsTorch(s.Itemstack)) && bag.Any(s => s.Empty)
                            && TownStorage.FindNearest(world, town, from, TorchWork.IsTorch) is { } torches)
                            return Go(Step.FetchTorch, torches.storage, "fetching torches for the mine");
                        digging = next;
                        return Go(Step.Dig, next.Stand, next.Ore ? $"going to mine ore at {next.Block}" : $"going to drive the mine at {next.Block}");
                    }
                }
            }
        }

        // Loose pieces of what the town is short of, and copper while there is room for it
        if (bag.Any(s => s.Empty || IsOreGoods(s.Itemstack)) && SmithWork.Keeping(world, town).Count > 0 && LooseNear(town) is { } piece)
        {
            loose = piece;
            return Go(Step.Pick, piece, $"going to pick up ore at {piece}");
        }
        if (hasPick && bag.Any(s => s.Empty) && Cut(town, npc) is { } stone) return stone;
        if (Deliver(town, tp, from, false) is { } last) return last;
        return Doing(NoWork(hasPick ? "no ore or loose ore is known to work" : "no pick, and no loose copper about to make one from", Jobs.Miner), false);
    }

    /// <summary>The next block of the quarry, for a town that wants stone (decision 585).</summary>
    private bool? Cut(TownData town, NpcData npc)
    {
        if (QuarryWork.Active(town) is not { } quarry || Mod is not { } mod) return null;
        var held = Discards.Held(world, town);
        if (!Discards.StorehouseRoom(world, town) && Stockpile.Full(held, "rock-granite") && Stockpile.Full(held, "stone-granite")) return null;
        var ba = world.BlockAccessor;
        if (ba.GetChunkAtBlockPos(new BlockPos(quarry.MinX, quarry.Top, quarry.MinZ)) == null) return null;
        var open = QuarryWork.Candidates(ba, quarry, o => MineWork.VeinOf(ba, town, o, entity.Api.Logger).Left > 0);
        if (open.Count == 0)
        {
            quarry.Done = true;
            entity.Api.Logger.Notification("[VintageTowns] {0}: the quarry at {1}, {2} is dug as far as it goes", town.Name, quarry.MinX, quarry.MinZ);
            return null;
        }
        long now = world.ElapsedMilliseconds;
        cutting = open.FirstOrDefault(t => !(noWay.TryGetValue((t.Block.X, t.Block.Z), out long until) && now < until)
            && mod.Reservations.TryReserve($"quarry:{t.Block.X},{t.Block.Z}", npc.Id, now, 30_000));
        return cutting == null ? null : Go(Step.Quarry, cutting.Stand, $"going to quarry stone at {cutting.Block}");
    }

    /// <summary>Finds of the metals wanted that are worth a look, copper first, nearest to town first.</summary>
    private static IEnumerable<TownFind> Hints(TownData town, List<string> sought) => town.Finds
        .Where(f => !f.Kind.EndsWith(Prospecting.Reading) && Metals.Of(f.Kind) is { } metal && sought.Contains(metal)
            && f.Pos.DistanceSq(town.Center.X, f.Pos.Y, town.Center.Z) <= (double)Mining.Nearby * Mining.Nearby)
        .OrderBy(f => sought.IndexOf(Metals.Of(f.Kind)!)).ThenBy(f => f.Pos.DistanceSq(town.Center.X, f.Pos.Y, town.Center.Z));

    /// <summary>Picks ore to mine under what the town has seen, or under loose copper near home. Not looked for again at once.</summary>
    private void LookForOre(TownData town)
    {
        if (world.ElapsedMilliseconds < lookAfterMs) return;
        lookAfterMs = world.ElapsedMilliseconds + 120_000;
        var ba = world.BlockAccessor;
        // Every place is tried near the top before any is tried deep, so deep ore is only dug when nothing shallower is known
        // With copper enough, a mine is looked for under the other metals first
        var sought = SmithWork.Digging(world, town);
        if (sought.Count > 1 && !SmithWork.Short(world, town).Contains("copper")) { sought.RemoveAt(0); sought.Add("copper"); }
        var places = Hints(town, sought).Select(f => f.Pos).Concat(lying).Concat(town.PickedOver).Take(12).ToList();
        foreach (var (place, depth) in places.Select(p => (p, Mining.MostDepth)).Concat(places.Select(p => (p, Mining.MostDeep))))
        {
            if (MineWork.FindOre(ba, place.X, place.Z, 6, depth, o => Spent(town, o), sought) is not { } ore) continue;
            if (MineWork.Lay(ba, town, ore) is { } mine)
            {
                town.Mine = mine;
                entity.Api.Logger.Notification("[VintageTowns] {0}: a mine is begun at {1}, {2} down to ore at {3}", town.Name, mine.Entry, mine.Depth, ore);
                return;
            }
            town.SpentOre.Add(ore);
            entity.Api.Logger.Notification("[VintageTowns] {0}: no safe way down to the ore at {1}", town.Name, ore);
        }
    }

    /// <summary>Ore not to go after: it could not be reached, or the town has had its share of that vein.</summary>
    private bool Spent(TownData town, BlockCoord ore) => town.SpentOre.Contains(ore) || MineWork.VeinOf(world.BlockAccessor, town, ore, entity.Api.Logger).Left == 0;

    private void GiveUp(TownData town, MineData mine, string why)
    {
        town.SpentOre.Add(mine.Ore);
        town.SpentOre.AddRange(mine.Taken);
        town.Mine = null;
        entity.Api.Logger.Notification("[VintageTowns] {0}: the mine at {1} is left: {2}", town.Name, mine.Entry, why);
    }

    /// <summary>
    /// The nearest loose copper: what lies about the town and the places it was seen. A place whose land is not loaded is walked
    /// toward; one with nothing left is not visited again.
    /// </summary>
    private BlockCoord? LooseNear(TownData town)
    {
        var ba = world.BlockAccessor;
        long now = world.ElapsedMilliseconds;
        var wanted = SmithWork.Keeping(world, town);
        bool Unwanted(BlockCoord p) => ba.GetBlock(new BlockPos(p.X, p.Y, p.Z)) is var b
            && (!MineWork.IsLoose(b) || !wanted.Contains(Metals.Of(b.Code.Path)!));
        lying.RemoveAll(Unwanted);
        if (lying.Count == 0 && now >= lyingUntilMs)
        {
            lyingUntilMs = now + 5 * 60_000;
            lying = MineWork.FindLoose(ba, town.Center.X, town.Center.Z, 64);
            lying.RemoveAll(Unwanted);
            foreach (var find in Hints(town, wanted).Where(f => !town.PickedOver.Contains(f.Pos)))
            {
                if (lying.Count > 0) break;
                if (ba.GetChunkAtBlockPos(new BlockPos(find.Pos.X, find.Pos.Y, find.Pos.Z)) == null) { lyingUntilMs = 0; return Toward(town, find.Pos); }
                lying = MineWork.FindLoose(ba, find.Pos.X, find.Pos.Z, 12);
                if (lying.Count == 0) town.PickedOver.Add(find.Pos);
                lying.RemoveAll(Unwanted);
            }
        }
        if (lying.Count == 0) return null;
        var from = entity.Pos.XYZ;
        return lying.OrderBy(p => p.DistanceSq(from.X, from.Y, from.Z)).First();
    }

    /// <summary>A stretch of the way to somewhere far; the step taken is a walk rather than picking anything up.</summary>
    private BlockCoord? Toward(TownData town, BlockCoord far)
    {
        double dx = far.X - entity.Pos.X, dz = far.Z - entity.Pos.Z, length = Math.Sqrt(dx * dx + dz * dz);
        double stride = Math.Min(1, Exploration.LegLength / Math.Max(1, length));
        if (Membership()?.npc is { } npc) Mod?.Gathering?.Bound(town, npc.Id, new BlockPos(far.X, town.Center.Y, far.Z));
        return Ground((int)(entity.Pos.X + dx * stride), (int)(entity.Pos.Z + dz * stride));
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        needed = workSeconds * (step == Step.Dig && DeadEndRock() && Unwatched() ? Mining.Unwatched : 1);
        WalkTo(target, step is Step.Dig or Step.Quarry ? 0.3f : 1.6f);
    }

    private bool Arrived(double within) => reached || target.DistanceSq(entity.Pos.X - 0.5, entity.Pos.Y, entity.Pos.Z - 0.5) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        var tp = Person;
        var town = Membership()?.town;
        if (failed || tp?.Carry == null || town == null)
        {
            // A mine nobody can walk into is left after a few tries, unless it is the miner who is shut in somewhere
            if (failed && step == Step.Dig && tp?.Trapped != true && town?.Mine is { } stuck && ++misses >= 4) { misses = 0; GiveUp(town, stuck, "nobody can get down to where it is worked"); }
            if (failed && step == Step.Pick) lying.Remove(loose);
            if (failed && step == Step.Quarry && cutting != null) noWay[(cutting.Block.X, cutting.Block.Z)] = world.ElapsedMilliseconds + 600_000;
            return false;
        }
        var ba = world.BlockAccessor;

        switch (step)
        {
            case Step.Deliver:
            {
                if (!Arrived(2.5)) return true;
                var load = tp.Carry.Where(s => !s.Empty && !IsPick(s.Itemstack)).ToList();
                int moved = TownStorage.DepositWhereItBelongs(world, town, target, load, entity.Pos.XYZ);
                tp.SaveCarry();
                if (moved == 0) retryAfterMs = world.ElapsedMilliseconds + 30_000;
                Doing($"delivered {moved} item(s) to storage at {target}", false);
                return false;
            }
            case Step.FetchPick:
            {
                if (!Arrived(2.5)) return true;
                var slot = TownStorage.Inventory(world, target)?.FirstOrDefault(s => IsPick(s.Itemstack));
                var hand = tp.RightHandItemSlot;
                if (slot == null || hand == null) { retryAfterMs = world.ElapsedMilliseconds + 10_000; Doing("the pick was gone from storage", false); return false; }
                if (!hand.Empty) TownStorage.GiveOrDrop(world, tp.Carry, hand.TakeOutWhole(), entity.Pos.XYZ);
                hand.Itemstack = slot.TakeOutWhole();
                slot.MarkDirty();
                hand.MarkDirty();
                tp.SaveCarry();
                Doing("took a pick from storage", false);
                return false;
            }
            case Step.FetchTorch:
            {
                if (!Arrived(2.5)) return true;
                int got = TownStorage.Take(world, target, tp.Carry, TorchWork.IsTorch, Torches);
                tp.SaveCarry();
                if (got == 0) retryAfterMs = world.ElapsedMilliseconds + 10_000;
                Doing($"took {got} torch(es)", false);
                return false;
            }
            case Step.FetchLadder:
            {
                if (!Arrived(2.5)) return true;
                int got = TownStorage.Take(world, target, tp.Carry, DigFinder.IsLadder, Ladders);
                tp.SaveCarry();
                if (got == 0) retryAfterMs = world.ElapsedMilliseconds + 10_000;
                Doing($"took {got} ladder(s)", false);
                return false;
            }
            case Step.Travel:
                if (!Arrived(2.5)) return true;
                return false;
            case Step.Pick:
            {
                if (!Arrived(2.2)) return true;
                var at = new BlockPos(loose.X, loose.Y, loose.Z);
                var block = ba.GetBlock(at);
                lying.Remove(loose);
                // A walk toward somewhere far ends with nothing underfoot to pick up
                if (!MineWork.IsLoose(block) || world.GetItem(new AssetLocation("game:nugget-" + block.Variant["ore"])) is not { } nugget) return false;
                ba.SetBlock(0, at);
                int count = 1 + world.Rand.Next(3);
                Tally.Gained(world, "mined", tp.Carry, () => TownStorage.GiveOrDrop(world, tp.Carry, new ItemStack(nugget, count), entity.Pos.XYZ));
                town.PickedOver.Add(loose);
                if (town.PickedOver.Count > 64) town.PickedOver.RemoveAt(0);
                tp.SaveCarry();
                Doing($"picked up {count} {nugget.Code.Path}", false);
                entity.Api.Logger.Notification("[VintageTowns] {0} picked up {1} {2} at {3}", entity.GetName(), count, nugget.Code.Path, loose);
                return false;
            }
            case Step.Quarry:
            {
                if (cutting == null) return false;
                if (!Worked(dt, cutting.Block, 1.8)) return true;
                Doing(Cut(tp, town, cutting), false);
                tp.SaveCarry();
                return false;
            }
            default:
            {
                if (digging == null || town.Mine is not { } mine) return false;
                if (!Worked(dt, digging.Block, 0.9)) return true;
                Doing(Dig(tp, town, mine, digging), false);
                tp.SaveCarry();
                return false;
            }
        }
    }

    /// <summary>Whether what is about to be dug is the plain rock of a dead end.</summary>
    private bool DeadEndRock() => digging is { Ore: false } at && Membership()?.town.Mine is { } mine
        && at.Column > mine.Run && at.Column - mine.Run - 1 < mine.Side.Count && mine.Wandered.Contains(mine.Side[at.Column - mine.Run - 1]);

    private bool Unwatched() => world.AllOnlinePlayers.All(p => p.Entity == null
        || System.Math.Max(System.Math.Abs(p.Entity.Pos.X - entity.Pos.X), System.Math.Abs(p.Entity.Pos.Z - entity.Pos.Z)) > Mining.SeenWithin);

    /// <summary>Walks up to a block and swings at it; true once it has had long enough.</summary>
    private bool Worked(float dt, BlockCoord at, double within)
    {
        if (!working)
        {
            if (!Arrived(within)) return false;
            pathTraverser.Stop();
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            workAnims = AnimationUtil.Start(entity, workAnimation);
            working = true;
            entity.Pos.Yaw = (float)Math.Atan2(at.X + 0.5 - entity.Pos.X, at.Z + 0.5 - entity.Pos.Z);
        }
        workTime += dt * pace;
        return workTime >= needed;
    }

    private string Cut(EntityTownsperson tp, TownData town, QuarryTarget at)
    {
        var ba = world.BlockAccessor;
        var pos = new BlockPos(at.Block.X, at.Block.Y, at.Block.Z);
        var block = ba.GetBlock(pos);
        if (block.Id == 0) return "it was already dug";
        var held = Discards.Held(world, town);
        var vein = at.Ore ? MineWork.VeinOf(ba, town, at.Block, entity.Api.Logger) : null;
        bool keepAll = Discards.StorehouseRoom(world, town);
        string path = block.Code.Path;
        List<ItemStack> drops;
        if (at.Ore) drops = MineWork.Drops(world, block, vein is { Left: > 0 });
        else if (path.StartsWith("rock-"))
        {
            // Loose stones while the town is short of them, and whole blocks after that
            int stones = held.Where(h => h.Key.StartsWith("stone-")).Sum(h => h.Value);
            drops = stones < Quarrying.StonesWanted ? MineWork.Drops(world, block, false) : new List<ItemStack> { new ItemStack(block) };
        }
        else drops = !keepAll && held.Where(h => h.Key.StartsWith("soil-")).Sum(h => h.Value) >= Quarrying.SoilWanted
            ? new List<ItemStack>() : MineWork.Drops(world, block, false);
        ba.SetBlock(0, pos);
        // Whatever grew on it goes with it
        var above = pos.UpCopy();
        if (ba.GetBlock(above) is { Id: not 0 } over && !MineWork.Fills(over)) ba.SetBlock(0, above);
        vein?.Taken.Add(at.Block);
        foreach (var drop in drops)
        {
            if (!at.Ore && !keepAll && (Stockpile.Full(held, drop.Collectible.Code.Path) || Discards.NoUse(world, town, drop))) continue;
            Tally.Gained(world, "mined", tp.Carry!, () => TownStorage.GiveOrDrop(world, tp.Carry!, drop, entity.Pos.XYZ));
        }
        var hand = tp.RightHandItemSlot;
        if (hand?.Itemstack != null) { hand.Itemstack.Collectible.DamageItem(world, entity, hand, 1, true); hand.MarkDirty(); }
        if (at.Ore) entity.Api.Logger.Notification("[VintageTowns] {0} mined copper ore in the quarry at {1}", entity.GetName(), at.Block);
        return $"quarried {path} at {at.Block}";
    }

    private string Dig(EntityTownsperson tp, TownData town, MineData mine, MineTarget at)
    {
        misses = 0;
        var ba = world.BlockAccessor;
        var pos = new BlockPos(at.Block.X, at.Block.Y, at.Block.Z);
        var block = ba.GetBlock(pos);
        bool rung = Mining.Rung(mine, at.Column);
        if (block.Id == 0) return rung ? Hang(tp, mine, pos) : "it was already dug";
        // Ore in the way has to come out even past the town's share; it then gives only what it would anyone
        var vein = at.Ore ? MineWork.VeinOf(ba, town, at.Block, entity.Api.Logger) : null;
        var drops = MineWork.Drops(world, block, vein is { Left: > 0 });
        ba.SetBlock(0, pos);
        if (vein != null) { mine.Taken.Add(at.Block); vein.Taken.Add(at.Block); }
        var held = Discards.Held(world, town);
        int ore = 0;
        foreach (var drop in drops)
        {
            if (at.Ore) ore += drop.StackSize;
            if (at.Ore) Tally.Gained(world, "mined", tp.Carry!, () => TownStorage.GiveOrDrop(world, tp.Carry!, drop, entity.Pos.XYZ));
            else TownStorage.GiveOrDrop(world, tp.Carry!, drop, entity.Pos.XYZ);
        }
        var hand = tp.RightHandItemSlot;
        if (hand?.Itemstack != null) { hand.Itemstack.Collectible.DamageItem(world, entity, hand, 1, true); hand.MarkDirty(); }
        if (rung)
        {
            Hang(tp, mine, pos);
            if (at.Column % Mining.NicheEvery == 0) Niche(tp, town, mine, pos);
        }
        else if (!at.Ore && at.Column % Mining.TorchEvery == 0)
        {
            var feet = at.Column <= mine.Run ? Mining.Feet(mine, at.Column) : mine.Side[at.Column - mine.Run - 1];
            if (feet.Equals(at.Block)) TorchWork.Place(world, town, new BlockPos(feet.X, feet.Y, feet.Z), tp.Carry!);
        }
        if (at.Ore) entity.Api.Logger.Notification("[VintageTowns] {0} mined {1} copper ore at {2}", entity.GetName(), ore, at.Block);
        return at.Ore ? $"mined copper at {at.Block}" : $"drove the mine on at {at.Block}";
    }

    private string Hang(EntityTownsperson tp, MineData mine, BlockPos at)
    {
        var slot = tp.Carry!.FirstOrDefault(s => DigFinder.IsLadder(s.Itemstack));
        if (slot == null || Mod?.Digging is not { } digging) return "had no ladder for the shaft";
        if (!digging.PlaceLadder(at, Mining.LadderSide(mine), slot.Itemstack!, out string why))
        {
            entity.Api.Logger.Warning("[VintageTowns] {0} could not hang a ladder at {1}: {2}", entity.GetName(), at, why);
            // A working that will not take its ladder is left, or it is tried without end
            if (Membership()?.town is { } town && ++unhung >= 3) { unhung = 0; GiveUp(town, mine, $"a ladder cannot be hung in it: {why}"); }
            return $"could not hang a ladder: {why}";
        }
        unhung = 0;
        slot.TakeOut(1);
        slot.MarkDirty();
        return $"hung a ladder at {at.X}, {at.Y}, {at.Z}";
    }

    /// <summary>A torch cannot share a block with a ladder, so now and then one is set in a hole cut beside the shaft.</summary>
    private void Niche(EntityTownsperson tp, TownData town, MineData mine, BlockPos rung)
    {
        if (!tp.Carry!.Any(s => TorchWork.IsTorch(s.Itemstack))) return;
        var at = rung.AddCopy(mine.Dx, 0, mine.Dz);
        var ba = world.BlockAccessor;
        var block = ba.GetBlock(at);
        if (block.Id == 0 || block.Code is not { Domain: "game" } code || !MineWork.Ground(code.Path) || MineWork.IsOre(block)) return;
        if (!ba.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index]) return;
        if (BlockFacing.ALLFACES.Any(f => ba.GetBlock(at.AddCopy(f), BlockLayersAccess.Fluid).Id != 0)) return;
        ba.SetBlock(0, at);
        mine.Taken.Add(new BlockCoord(at.X, at.Y, at.Z));
        TorchWork.Place(world, town, at, tp.Carry!);
    }

    public override void FinishExecute(bool cancelled)
    {
        base.FinishExecute(cancelled);
        AnimationUtil.Stop(entity, workAnims);
    }
}
