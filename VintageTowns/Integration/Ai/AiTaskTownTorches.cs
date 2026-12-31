using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>In the afternoon and evening a gatherer takes torches from storage and relights the town's dark spots (decision 446).</summary>
public class AiTaskTownTorches : AiTaskTownBase
{
    public const string Code = "vintagetowns-torches";
    private const double FromHour = 12, ToHour = 20;
    private const int Load = 16;

    private bool fetching;

    private bool lamp;
    private BlockCoord target;
    private BlockPos? spot;

    public AiTaskTownTorches(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

    private EntityTownsperson? Person => entity as EntityTownsperson;

    public override bool ShouldExecute()
    {
        if (WaitingToRetry || Membership() is not { } m || Person?.Carry is not { } bag) return false;
        var (town, npc) = m;
        double hour = world.Calendar.HourOfDay;
        if (hour < FromHour || hour >= ToHour || town.Rallying) return false;
        if (JobToday(npc) != Jobs.Gatherer) return false;

        long now = world.ElapsedMilliseconds;
        var dark = TorchWork.Dark(world, town).OrderBy(p => entity.Pos.SquareDistanceTo(p.X, p.Y, p.Z)).ToList();
        lamp = false;
        if (dark.Count == 0)
        {
            // With the torches all burning, the homes get their lamps
            dark = TorchWork.LampSpots(world, town).OrderBy(p => entity.Pos.SquareDistanceTo(p.X, p.Y, p.Z)).ToList();
            if (dark.Count == 0 || !bag.Any(s => TorchWork.IsLamp(s.Itemstack)) && TownStorage.FindNearest(world, town, entity.Pos.XYZ, TorchWork.IsLamp) == null) return false;
            lamp = true;
        }
        System.Func<ItemStack, bool> wanted = lamp ? TorchWork.IsLamp : TorchWork.IsTorch;
        fetching = !bag.Any(s => wanted(s.Itemstack!));
        if (fetching)
        {
            if (TownStorage.FindNearest(world, town, entity.Pos.XYZ, wanted) is not { } found) return Why("dark spots, but no torches in storage");
            target = found.storage;
            return Why($"fetching torches from {target}", true);
        }
        spot = dark.FirstOrDefault(p => !(noWay.TryGetValue(p, out long until) && now < until) && Mod!.Reservations.TryReserve($"torch:{p.X},{p.Z}", npc.Id, now, 60_000));
        if (spot == null) return false;
        target = new BlockCoord(spot.X, spot.Y, spot.Z);
        return Why($"going to put a torch at {target}", true);
    }

    private static readonly System.Collections.Generic.Dictionary<Vintagestory.API.MathTools.BlockPos, long> noWay = new();

    public override void StartExecute()
    {
        base.StartExecute();
        WalkTo(target, 1.8f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (Membership() is not { } m || Person?.Carry is not { } bag) return false;
        if (failed)
        {
            if (!fetching && spot != null) noWay[spot] = world.ElapsedMilliseconds + 600_000;
            retryAfterMs = world.ElapsedMilliseconds + 60_000;
            return false;
        }
        if (!reached && target.DistanceSq(entity.Pos.X, entity.Pos.Y, entity.Pos.Z) > 3 * 3) return true;
        if (fetching)
        {
            int want = lamp ? 1 : System.Math.Min(Load, TorchWork.Dark(world, m.town).Count);
            if (TownStorage.Take(world, target, bag, lamp ? TorchWork.IsLamp : TorchWork.IsTorch, want) == 0) retryAfterMs = world.ElapsedMilliseconds + 60_000;
        }
        else if (spot != null && !(lamp ? TorchWork.PlaceLamp(world, spot, bag) : TorchWork.Place(world, m.town, spot, bag))) retryAfterMs = world.ElapsedMilliseconds + 10_000;
        Person.SaveCarry();
        return false;
    }
}
