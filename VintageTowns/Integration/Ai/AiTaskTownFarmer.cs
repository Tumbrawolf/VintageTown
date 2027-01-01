using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// The farmer's day, one step per run: bring produce to storage, fetch what the next job needs
/// (a hoe, seeds, soil), or do the next field job the <see cref="FieldPlanner"/> picks:
/// harvest, plant (with crop rotation, only what ripens before frost), till, level the field,
/// or lay better soil. Keeps one stack of seeds per crop and some soil in its bag.
/// </summary>
public class AiTaskTownFarmer : AiTaskTownBase
{
    public const string Code = "vintagetowns-farmer";

    private enum Step { Deliver, FetchHoe, FetchSeeds, FetchSoil, FetchCan, Refill, FetchFertiliser, Work, FetchBucket, FillBucket, PourBucket }

    private readonly double bedtimeHour, wakeHour;
    /// <summary>The last hour before bed, and the night itself: time to put the bag away (decision 387).</summary>
    private bool WindingDown => !KeepsOvernight && Needs.IsSleepTime((world.Calendar.HourOfDay + 0.5) % 24.0, bedtimeHour, wakeHour);
    private readonly float workSeconds;
    private readonly int seedsToCarry, soilToCarry;
    private readonly string workAnimation;

    private Step step;
    private BlockCoord target;
    private FieldJob? job;
    private string? fetchCrop;
    private string? fetchFertiliser;
    private readonly float waterSeconds;
    private bool working;
    private float workTime;
    private List<string> workAnims = new();

    private static readonly AssetLocation[] DirtSounds =
    {
        new("game:sounds/block/dirt1"), new("game:sounds/block/dirt2"), new("game:sounds/block/dirt3"), new("game:sounds/block/dirt4"),
    };

    public AiTaskTownFarmer(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig)
    {
        bedtimeHour = taskConfig["bedtimeHour"].AsDouble(20);
        wakeHour = taskConfig["wakeHour"].AsDouble(6);
        workSeconds = taskConfig["workSeconds"].AsFloat(1.5f);
        seedsToCarry = taskConfig["seedsToCarry"].AsInt(32);
        soilToCarry = taskConfig["soilToCarry"].AsInt(16);
        workAnimation = taskConfig["workAnimation"].AsString("hit");
        waterSeconds = taskConfig["waterSeconds"].AsFloat(3f);
    }

    private static bool IsCan(ItemStack? s) => s?.Block is BlockWateringCan;

    private static float[]? FertiliserNpk(ItemStack? s)
    {
        var props = s?.Collectible.Attributes?["fertilizerProps"];
        if (props == null || !props.Exists) return null;
        return new[] { props["n"].AsFloat(0), props["p"].AsFloat(0), props["k"].AsFloat(0) };
    }

    private ItemSlot? CanSlot(EntityTownsperson tp) => tp.Carry!.FirstOrDefault(s => IsCan(s.Itemstack));

    private static float CanWater(ItemSlot slot) =>
        slot.Itemstack?.Block is BlockWateringCan can ? can.GetRemainingWateringSeconds(slot.Itemstack) : 0;

    private EntityTownsperson? Person => entity as EntityTownsperson;
    private ItemSlot? Hand => Person?.RightHandItemSlot;

    private static bool IsHoe(ItemStack? s) => s?.Collectible.Tool == EnumTool.Hoe;
    private static string? SeedType(ItemStack? s) =>
        s?.Collectible.Code.Domain == "game" && s.Collectible.Code.Path.StartsWith("seeds-") ? s.Collectible.Code.Path.Substring(6) : null;
    private static int SoilRank(ItemStack? s) =>
        s?.Block is { } b && b.Code.Path.StartsWith("soil-") ? Farming.FertilityRank(b.Variant["fertility"]) : -1;

    private bool Doing(string activity, bool result)
    {
        if (Person != null) Person.Activity = activity;
        return Why(activity, result);
    }

    public override bool ShouldExecute()
    {
        if (WaitingToRetry) return Why("waiting to retry after a failed walk");
        if (!PreconditionsSatisfied()) return Why("preconditions not met");
        var m = Membership();
        if (m == null) return Why("not linked to a town");
        var (town, npc) = m.Value;
        if (npc.Child) return FieldChores(town, npc);
        if (JobToday(npc) != Jobs.Farmer) return Why("not a farmer");
        if (TakingDayOff(town, npc)) return Doing("taking the day off (low spirits)", false);
        pace = PaceOf(npc);

        var mod = Mod;
        var tp = Person;
        if (mod?.Fields == null || tp?.Carry == null) return Why("not ready");
        if (!mod.SelfCheck.IsAvailable("farmer")) return Doing("can't work: farming is disabled (see /vt selfcheck)", false);
        if (WindingDown)
        {
            var leftover = TownStorage.FirstWithPlace(world, town, entity.Pos.XYZ, Deliverable(tp));
            if (leftover != null && TownStorage.FindNearestWithRoomFor(world, town, entity.Pos.XYZ, leftover) is { } shelf)
            {
                step = Step.Deliver;
                target = shelf;
                return Doing($"emptying its bag for the night at {target}", true);
            }
            return Doing("done working for the day", false);
        }

        var from = entity.Pos.XYZ;
        if (PlanWater(town, npc.Id, tp, from) is { } watering) return watering;
        var supplies = Supplies(town, tp);
        job = mod.Fields.FindWork(town, npc.Id, from, supplies, out string reason);

        // 1. Bring produce home: when the bag is full, or there's no field work right now.
        // An axe left over from a day's felling goes back at once: it was kept while a woodcutter went without
        var axe = TownStorage.FirstWithPlace(world, town, from, tp.Carry.Where(s => s.Itemstack?.Collectible.Tool == EnumTool.Axe));
        var deliverable = axe ?? TownStorage.FirstWithPlace(world, town, from, Deliverable(tp));
        if (deliverable != null && (axe != null || job == null || tp.Carry.All(s => !s.Empty)))
        {
            var dest = TownStorage.FindNearestWithRoomFor(world, town, from, deliverable);
            if (dest != null)
            {
                step = Step.Deliver;
                target = dest.Value;
                return Doing($"bringing produce to storage at {target}", true);
            }
            if (job == null) return Doing("carrying produce, but town storage is full", false);
        }
        if (job == null) return Doing(NoWork(reason, Jobs.Farmer), false);

        // 2. Get what the job needs.
        if (job.Task == FieldTask.Till && !IsHoe(Hand?.Itemstack))
            return Fetch(town, from, Step.FetchHoe, IsHoe, "a hoe");
        if (job.Task == FieldTask.Plant && !tp.Carry.Any(s => SeedType(s.Itemstack) == job.Crop))
        {
            fetchCrop = job.Crop;
            return Fetch(town, from, Step.FetchSeeds, s => SeedType(s) == job.Crop, $"{job.Crop} seeds");
        }
        bool freeFill = mod.Fields.FreeFill != null && supplies.BestSoilRank < NeededSoilRank(job);
        if (job.Task is FieldTask.Fill or FieldTask.Upgrade && !freeFill && BestCarriedSoil(tp) < NeededSoilRank(job))
        {
            int best = supplies.BestSoilRank;
            return Fetch(town, from, Step.FetchSoil, s => SoilRank(s) == best, "soil");
        }

        if (job.Task == FieldTask.Water)
        {
            var can = CanSlot(tp);
            if (can == null) return Fetch(town, from, Step.FetchCan, IsCan, "a watering can");
            if (CanWater(can) < waterSeconds)
            {
                // Fields away from water are what the can is for: it is filled by the town when there is none near (decision 595)
                var water = FindWater(job.Pos) ?? WaterWork.Source(world, town);
                if (water == null) return Doing(NoWork("needs water near the field or the town to fill the watering can", Jobs.Farmer), false);
                step = Step.Refill;
                target = new BlockCoord(water.X, water.Y, water.Z);
                return Doing($"filling the watering can at {target}", true);
            }
        }
        if (job.Task == FieldTask.Fertilise && !tp.Carry.Any(s => s.Itemstack?.Collectible.Code.ToShortString() == job.Crop))
        {
            fetchFertiliser = job.Crop;
            return Fetch(town, from, Step.FetchFertiliser, s => s.Collectible.Code.ToShortString() == job.Crop, job.Crop ?? "fertiliser");
        }

        // 3. Do it.
        step = Step.Work;
        target = new BlockCoord(job.Pos.X, job.Pos.Y, job.Pos.Z);
        return Doing("going to " + job, true);
    }

    /// <summary>
    /// A half grown child's turn in the fields (decision 651): ripe crops picked and plots weeded, close to town. What they
    /// pick is taken to storage with the rest of their chores.
    /// </summary>
    private bool FieldChores(TownData town, NpcData npc)
    {
        var mod = Mod;
        var tp = Person;
        if (!Childhood.Helps(npc, (int)world.Calendar.TotalDays, (mod?.Config.ChildGrowsUpInYears ?? 0) * world.Calendar.DaysPerYear))
            return Why("too small for chores");
        if (mod?.Fields == null || tp?.Carry == null) return Why("not ready");
        if (WindingDown || !Childhood.WorkHours(world.Calendar.HourOfDay)) return Why("not working hours");
        if (tp.Carry.Sum(s => s.StackSize) >= Childhood.ArmLoad || !tp.Carry.Any(s => s.Empty)) return Why("arms full");
        pace = Childhood.Pace;
        job = mod.Fields.FindWork(town, npc.Id, entity.Pos.XYZ, Supplies(town, tp), out _,
            j => j.Task is FieldTask.Harvest or FieldTask.Weed && Childhood.Near(town.Center, j.Pos.X, j.Pos.Z));
        if (job == null) return Why("nothing to pick or weed just now");
        step = Step.Work;
        target = new BlockCoord(job.Pos.X, job.Pos.Y, job.Pos.Z);
        return Doing("helping: going to " + job, true);
    }

    private BlockCoord pourAt;

    /// <summary>Water to be carried (decision 433): fetch a bucket, fill it at a natural source, pour it where it is wanted.</summary>
    private bool? PlanWater(TownData town, string npcId, EntityTownsperson tp, Vec3d from)
    {
        if (WaterWork.Next(world.BlockAccessor, town) is not { } spot) return null;
        bool carried = WaterWork.Enough(tp.Carry!);
        (BlockCoord storage, ItemSlot slot)? stored = null;
        if (!carried)
        {
            // A bucket if there is one, otherwise jugs until four are in the bag
            if (!tp.Carry!.Any(s => s.Empty) || !WaterWork.HasVessels(world, town, tp.Carry)) return null;   // too few: get on with the field
            stored = TownStorage.FindNearest(world, town, from, WaterWork.IsBucket) ?? TownStorage.FindNearest(world, town, from, WaterWork.IsJug);
            if (stored == null) return null;
        }
        if (WaterWork.Source(world, town) is not { } source) return null;
        // Claimed before a bucket is fetched, or a second farmer takes one out only to put it back, over and over
        if (Mod?.Reservations.TryReserve($"water:{spot.X},{spot.Z}", npcId, world.ElapsedMilliseconds, 2 * 60_000) != true) return null;
        if (stored != null)
        {
            step = Step.FetchBucket;
            target = stored.Value.storage;
            return Doing($"fetching something to carry water in from storage at {target}", true);
        }
        pourAt = spot;
        step = Step.FillBucket;
        target = new BlockCoord(source.X, source.Y, source.Z);
        return Doing($"filling up with water at {target}", true);
    }

    private bool Fetch(TownData town, Vec3d from, Step fetchStep, System.Func<ItemStack, bool> match, string what)
    {
        var found = TownStorage.FindNearest(world, town, from, match);
        if (found == null) return Doing(NoWork($"needs {what} from storage, but there is none", Jobs.Farmer), false);
        step = fetchStep;
        target = found.Value.storage;
        return Doing($"fetching {what} from storage at {target}", true);
    }

    /// <summary>Soil quality an Upgrade/Fill job needs: better than what's there (Upgrade), any (Fill).</summary>
    private int NeededSoilRank(FieldJob j)
    {
        if (j.Task == FieldTask.Fill) return 0;
        var b = world.BlockAccessor.GetBlock(j.Pos);
        return b.Code.Path.StartsWith("soil-") || b is BlockFarmland ? Farming.FertilityRank(b.Variant["fertility"]) + 1 : 0;
    }

    private int BestCarriedSoil(EntityTownsperson tp) => tp.Carry!.Select(s => SoilRank(s.Itemstack)).DefaultIfEmpty(-1).Max();

    /// <summary>Hoe, seeds and soil the town has (bag + storage).</summary>
    private FarmSupplies Supplies(TownData town, EntityTownsperson tp)
    {
        var supplies = new FarmSupplies { HasHoe = IsHoe(Hand?.Itemstack) };
        void Count(ItemStack? s)
        {
            if (s == null) return;
            if (IsHoe(s)) supplies.HasHoe = true;
            var seed = SeedType(s);
            if (seed != null) supplies.Seeds[seed] = supplies.Seeds.GetValueOrDefault(seed) + s.StackSize;
            supplies.BestSoilRank = Math.Max(supplies.BestSoilRank, SoilRank(s));
            if (IsCan(s)) supplies.HasWateringCan = true;
            var npk = FertiliserNpk(s);
            if (npk != null) supplies.Fertilisers[s.Collectible.Code.ToShortString()] = npk;
        }
        foreach (var slot in tp.Carry!) Count(slot.Itemstack);
        foreach (var storage in town.Storage)
        {
            var inv = TownStorage.Inventory(world, storage);
            if (inv == null) continue;
            foreach (var slot in inv) Count(slot.Itemstack);
        }
        return supplies;
    }

    /// <summary>Bag slots to take to storage: everything except one stack of seeds per crop, one of soil, one of each fertiliser, and the watering can.</summary>
    private IEnumerable<ItemSlot> Deliverable(EntityTownsperson tp)
    {
        var keptSeeds = new HashSet<string>();
        var keptFertiliser = new HashSet<string>();
        bool keptSoil = false;
        foreach (var slot in tp.Carry!)
        {
            if (slot.Empty) continue;
            if (tp.KeptForKitchen(slot.Itemstack!)) continue;   // the cook is often a farmer too
            var seed = SeedType(slot.Itemstack);
            if (seed != null && keptSeeds.Add(seed)) continue;
            if (SoilRank(slot.Itemstack) >= 0 && !keptSoil) { keptSoil = true; continue; }
            if (IsCan(slot.Itemstack)) continue;
            if (FertiliserNpk(slot.Itemstack) != null && keptFertiliser.Add(slot.Itemstack!.Collectible.Code.ToShortString())) continue;
            yield return slot;
        }
    }

    public override void StartExecute()
    {
        base.StartExecute();
        working = false;
        workTime = 0;
        WalkTo(target, 1.8f);
    }

    private bool Arrived(double within) =>
        reached || target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) <= within * within;

    public override bool ContinueExecute(float dt)
    {
        if (failed)
        {
            if (job != null && Membership() is { } m) Mod?.Fields?.Release(job.Pos, m.npc.Id);
            return false;
        }

        var tp = Person;
        if (tp?.Carry == null) return false;

        switch (step)
        {
            case Step.Deliver:
                if (!Arrived(2.5)) return true;
                int moved = Membership()?.town is { } own
                    ? TownStorage.DepositWhereItBelongs(world, own, target, Deliverable(tp).ToList(), entity.Pos.XYZ)
                    : Deliverable(tp).ToList().Sum(s => TownStorage.DepositSlot(world, target, s));
                tp.SaveCarry();
                Doing($"delivered {moved} item(s) to storage at {target}", false);
                return false;

            case Step.FetchHoe:
                if (!Arrived(2.5)) return true;
                TakeHoe(tp);
                return false;

            case Step.FetchSeeds:
                if (!Arrived(2.5)) return true;
                int seeds = TownStorage.Take(world, target, tp.Carry, s => SeedType(s) == fetchCrop, seedsToCarry);
                tp.SaveCarry();
                Doing($"took {seeds} {fetchCrop} seeds from storage", false);
                return false;

            case Step.FetchSoil:
                if (!Arrived(2.5)) return true;
                int best = tp.Carry.Select(s => SoilRank(s.Itemstack)).DefaultIfEmpty(-1).Max();
                var inv = TownStorage.Inventory(world, target);
                int bestThere = inv?.Select(s => SoilRank(s.Itemstack)).DefaultIfEmpty(-1).Max() ?? -1;
                int soil = TownStorage.Take(world, target, tp.Carry, s => SoilRank(s) == bestThere, soilToCarry);
                tp.SaveCarry();
                Doing($"took {soil} soil from storage", false);
                return false;

            case Step.FetchCan:
                if (!Arrived(2.5)) return true;
                int cans = TownStorage.Take(world, target, tp.Carry, IsCan, 1);
                tp.SaveCarry();
                Doing(cans > 0 ? "took a watering can from storage" : "the watering can was gone", false);
                return false;

            case Step.FetchFertiliser:
                if (!Arrived(2.5)) return true;
                int fert = TownStorage.Take(world, target, tp.Carry, s => s.Collectible.Code.ToShortString() == fetchFertiliser, 16);
                tp.SaveCarry();
                Doing($"took {fert} {fetchFertiliser} from storage", false);
                return false;

            case Step.FetchBucket:
                if (!Arrived(2.5)) return true;
                if (TownStorage.Take(world, target, tp.Carry, s => WaterWork.IsBucket(s), 1) == 0)
                    TownStorage.Take(world, target, tp.Carry, s => WaterWork.IsJug(s), WaterWork.JugsForASource - WaterWork.Jugs(tp.Carry));
                tp.SaveCarry();
                Doing("took something to carry water in from storage", false);
                return false;

            case Step.FillBucket:
                if (!Arrived(3.0)) return true;
                step = Step.PourBucket;
                target = pourAt;
                WalkTo(target, 2.0f);
                Doing($"carrying water to {target}", true);
                return true;

            case Step.PourBucket:
                if (!Arrived(3.0)) return true;
                Doing(WaterWork.Pour(world, new BlockPos(target.X, target.Y, target.Z)) ? $"poured water at {target}" : $"could not pour water at {target}", false);
                return false;

            case Step.Refill:
                if (!Arrived(3.0)) return true;
                var canSlot = CanSlot(tp);
                if (canSlot?.Itemstack?.Block is BlockWateringCan wcan)
                {
                    wcan.SetRemainingWateringSeconds(canSlot.Itemstack, wcan.CapacitySeconds);
                    canSlot.MarkDirty();
                    tp.SaveCarry();
                    Doing("filled the watering can", false);
                }
                return false;

            default:
                return ContinueWork(dt, tp);
        }
    }

    private bool ContinueWork(float dt, EntityTownsperson tp)
    {
        if (job == null) return false;
        if (!working)
        {
            if (!Arrived(2.5)) return true;
            pathTraverser.Stop();
            if (animMeta != null) entity.AnimManager.StopAnimation(animMeta.Code);
            workAnims = AnimationUtil.Start(entity, workAnimation);
            working = true;
            double dx = job.Pos.X + 0.5 - entity.Pos.X, dz = job.Pos.Z + 0.5 - entity.Pos.Z;
            entity.Pos.Yaw = (float)Math.Atan2(dx, dz);
        }

        workTime += dt * pace;
        if (workTime < workSeconds) return true;

        var m = Membership();
        if (m != null)
        {
            string result = DoJob(m.Value.town, tp, job);
            Doing(result, false);
            Mod?.Fields?.Release(job.Pos, m.Value.npc.Id);
        }
        tp.SaveCarry();
        return false;
    }

    private string DoJob(TownData town, EntityTownsperson tp, FieldJob j)
    {
        var ba = world.BlockAccessor;
        var pos = j.Pos;
        var up = pos.UpCopy();
        long since = world.ElapsedMilliseconds;
        var around = new Vec3d(pos.X + 0.5, pos.Y + 1, pos.Z + 0.5);

        switch (j.Task)
        {
            case FieldTask.Harvest:
            {
                var crop = ba.GetBlock(up);
                string? type = crop is BlockCrop ? crop.Variant["type"] : null;
                if (ba.GetBlockEntity(up) is BlockEntityDeadCrop dead)   // why it died, to check the frost rule against
                    world.Logger.Notification("[VintageTowns] Dead crop at {0}: {1}, {2}; now {3:0.0} degrees", up, dead.Inventory?[0]?.Itemstack?.Collectible?.Code?.Path ?? "unknown",
                        dead.deathReason, ba.GetClimateAt(up, EnumGetClimateMode.NowValues)?.Temperature ?? 0f);
                ba.BreakBlock(up, null, 1f);
                Tally.Gained(world, "harvest", tp.Carry!, () => TownStorage.PickUp(world, tp.Carry!, around, 3, 3, since));
                if (type != null) town.PlotCrops[Farming.PlotKey(pos.X, pos.Y, pos.Z)] = type;
                return type != null ? $"harvested {type} at {pos}" : $"cleared a dead crop at {pos}";
            }

            case FieldTask.Weed:
                ClearPlant(up, tp, since, around);
                return $"weeded the plot at {pos}";

            case FieldTask.Plant:
            {
                if (ba.GetBlockEntity(pos) is not BlockEntityFarmland farmland || j.Crop == null) return "plot changed; skipped";
                var cropBlock = Mod?.Fields?.CropBlock(j.Crop);
                var seedSlot = tp.Carry!.FirstOrDefault(s => SeedType(s.Itemstack) == j.Crop);
                if (cropBlock == null || seedSlot == null) return $"no {j.Crop} seeds; skipped";
                ClearPlant(up, tp, since, around);
                int before = seedSlot.StackSize;
                bool planted = farmland.TryPlant(cropBlock, seedSlot, entity, new BlockSelection { Position = pos.Copy(), Face = BlockFacing.UP });
                if (!planted) return $"couldn't plant {j.Crop} at {pos}";
                if (seedSlot.StackSize == before) seedSlot.TakeOut(1);
                seedSlot.MarkDirty();
                return $"planted {j.Crop} at {pos}";
            }

            case FieldTask.Till:
            {
                var soil = ba.GetBlock(pos);
                var farmlandBlock = world.GetBlock(new AssetLocation("game", $"farmland-dry-{soil.Variant["fertility"]}"));
                if (farmlandBlock == null || !IsHoe(Hand?.Itemstack)) return "can't till here; skipped";
                ClearPlant(up, tp, since, around);
                ba.SetBlock(farmlandBlock.BlockId, pos);
                (ba.GetBlockEntity(pos) as BlockEntityFarmland)?.OnCreatedFromSoil(soil, null);
                PlayDirt(pos);
                var hoe = Hand!;
                hoe.Itemstack?.Collectible.DamageItem(world, entity, hoe, 1, true);
                hoe.MarkDirty();
                return $"tilled {pos}";
            }

            case FieldTask.Water:
            {
                var can = CanSlot(tp);
                if (ba.GetBlockEntity(pos) is not BlockEntityFarmland farmland || can?.Itemstack?.Block is not BlockWateringCan wcan)
                    return "can't water here; skipped";
                float left = wcan.GetRemainingWateringSeconds(can.Itemstack);
                if (left <= 0) return "the watering can is empty";
                float use = Math.Min(left, waterSeconds);
                farmland.WaterFarmland(use, true);
                wcan.SetRemainingWateringSeconds(can.Itemstack, left - use);
                can.MarkDirty();
                world.PlaySoundAt(new AssetLocation("game:sounds/environment/largesplash1"), pos.X + 0.5, pos.Y + 1, pos.Z + 0.5, null, true, 12, 0.5f);
                return $"watered {pos} (moisture now {farmland.MoistureLevel:0.00})";
            }

            case FieldTask.Fertilise:
            {
                var slot = tp.Carry!.FirstOrDefault(s => s.Itemstack?.Collectible.Code.ToShortString() == j.Crop);
                var npk = FertiliserNpk(slot?.Itemstack);
                if (ba.GetBlockEntity(pos) is not BlockEntityFarmland farmland || slot == null || npk == null)
                    return "no fertiliser; skipped";
                var n = farmland.Nutrients;
                for (int i = 0; i < 3 && i < n.Length; i++) n[i] = Math.Min(100f, n[i] + npk[i]);
                farmland.MarkDirty(true);
                slot.TakeOut(1);
                slot.MarkDirty();
                PlayDirt(pos);
                return $"fertilised {pos} with {j.Crop} (N {n[0]:0}, P {n[1]:0}, K {n[2]:0})";
            }

            case FieldTask.Dig:
                ba.BreakBlock(pos, null, 1f);
                TownStorage.PickUp(world, tp.Carry!, new Vec3d(pos.X + 0.5, pos.Y, pos.Z + 0.5), 3, 3, since);
                return $"levelled a bump at {pos}";

            case FieldTask.Fill:
            case FieldTask.Upgrade:
            {
                int need = NeededSoilRank(j);
                var soilSlot = tp.Carry!.Where(s => SoilRank(s.Itemstack) >= need).OrderByDescending(s => SoilRank(s.Itemstack)).FirstOrDefault();
                var soilBlock = soilSlot?.Itemstack?.Block;
                var free = Mod?.Fields?.FreeFill;
                if (soilBlock == null && free != null && (j.Task == FieldTask.Fill || Farming.FertilityRank(free.Variant["fertility"]) >= need))
                {
                    soilBlock = free; // free low-quality fill (server setting)
                }
                if (soilBlock == null) return "no suitable soil; skipped";
                var current = ba.GetBlock(pos);
                if (j.Task == FieldTask.Upgrade || !FieldPlanner.IsClear(current) || current.BlockMaterial == EnumBlockMaterial.Plant)
                {
                    if (current.Id != 0 && current.BlockMaterial != EnumBlockMaterial.Water) ba.BreakBlock(pos, null, 1f);
                }
                ba.SetBlock(0, pos, BlockLayersAccess.Fluid);
                ba.SetBlock(soilBlock.BlockId, pos);
                if (soilSlot != null && soilSlot.Itemstack?.Block == soilBlock)
                {
                    soilSlot.TakeOut(1);
                    soilSlot.MarkDirty();
                }
                TownStorage.PickUp(world, tp.Carry!, around, 3, 3, since);
                PlayDirt(pos);
                return j.Task == FieldTask.Fill ? $"filled a dip at {pos}" : $"laid better soil at {pos}";
            }
        }
        return "";
    }

    private readonly Dictionary<(int, int, int), (long atMs, BlockPos? water)> waterCache = new();

    /// <summary>The nearest still or flowing water within 24 blocks (horizontally) of a plot; remembered for 5 minutes.</summary>
    private BlockPos? FindWater(BlockPos near)
    {
        var key = (near.X >> 4, near.Y >> 4, near.Z >> 4);
        long now = world.ElapsedMilliseconds;
        if (waterCache.TryGetValue(key, out var c) && now - c.atMs < 5 * 60_000) return c.water;

        var ba = world.BlockAccessor;
        BlockPos? best = null;
        double bestDist = double.MaxValue;
        var p = new BlockPos(0, 0, 0);
        for (int dx = -24; dx <= 24; dx++)
            for (int dz = -24; dz <= 24; dz++)
                for (int dy = -4; dy <= 4; dy++)
                {
                    p.Set(near.X + dx, near.Y + dy, near.Z + dz);
                    var fluid = ba.GetBlock(p, BlockLayersAccess.Fluid);
                    if (fluid.Id == 0 || fluid.LiquidCode != "water") continue;
                    double d = dx * dx + dz * dz + dy * dy;
                    if (d < bestDist) { bestDist = d; best = p.Copy(); }
                }
        waterCache[key] = (now, best);
        return best;
    }

    /// <summary>Breaks grass or flowers on a plot (keeping what drops).</summary>
    private void ClearPlant(BlockPos up, EntityTownsperson tp, long since, Vec3d around)
    {
        var b = world.BlockAccessor.GetBlock(up);
        if (b.Id == 0 || b is BlockCrop) return;
        world.BlockAccessor.BreakBlock(up, null, 1f);
        TownStorage.PickUp(world, tp.Carry!, around, 3, 3, since);
    }

    private void PlayDirt(BlockPos pos) =>
        world.PlaySoundAt(DirtSounds[world.Rand.Next(DirtSounds.Length)], pos.X + 0.5, pos.Y + 1, pos.Z + 0.5, null, true, 16, 1);

    private void TakeHoe(EntityTownsperson tp)
    {
        var hand = Hand;
        var inv = TownStorage.Inventory(world, target);
        if (hand == null || inv == null || IsHoe(hand.Itemstack)) return;
        var hoeSlot = inv.FirstOrDefault(s => IsHoe(s.Itemstack));
        if (hoeSlot == null) return;
        if (!hand.Empty)
        {
            TownStorage.GiveOrDrop(world, tp.Carry!, hand.TakeOutWhole(), entity.Pos.XYZ);
        }
        hand.Itemstack = hoeSlot.TakeOutWhole();
        hoeSlot.MarkDirty();
        hand.MarkDirty();
        tp.SaveCarry();
        Doing("took a hoe from storage", false);
    }

    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, workAnims);
        workAnims.Clear();
        working = false;
        base.FinishExecute(cancelled);
    }
}
