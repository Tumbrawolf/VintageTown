using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// A few idle steps (decision 414), in place of the game's wander, which accepts drops of up to 4 blocks. The route comes from our own
/// pathfinder, never drops more than 1, and ends no more than 1 block above or below the start, so a stroll can always be walked back.
/// </summary>
public class AiTaskTownStroll : AiTaskTownBase
{
    public const string Code = "vintagetowns-stroll";
    private const int Reach = 6, FromCentre = 24, Tries = 6, MaxSteps = 14, GiveUpMs = 20_000;

    private long nextMs, startedMs;
    private BlockCoord target;

    public AiTaskTownStroll(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

    public override bool ShouldExecute()
    {
        long now = world.ElapsedMilliseconds;
        if (now < nextMs) return false;
        nextMs = now + 6000 + world.Rand.Next(14000);
        if (Mod?.Config.OwnPathfinder != true || Mod.Walkers is not { } walkers || Membership() is not { } m) return false;
        if (m.npc.Away) return false;   // a stroll heads back to town: not on a trip (decision 457)
        if (walkers.StartOf(entity) is not { } from) return false;

        var centre = m.town.Center;
        for (int i = 0; i < Tries; i++)
        {
            var to = new BlockCoord(from.X + world.Rand.Next(-Reach, Reach + 1), from.Y, from.Z + world.Rand.Next(-Reach, Reach + 1));
            if (System.Math.Abs(to.X - from.X) + System.Math.Abs(to.Z - from.Z) < 2) continue;
            // Stay around the town; from further out, only head back towards it
            int far = System.Math.Abs(to.X - centre.X) + System.Math.Abs(to.Z - centre.Z);
            if (far > FromCentre && far >= System.Math.Abs(from.X - centre.X) + System.Math.Abs(from.Z - centre.Z)) continue;
            foreach (int dy in new[] { 0, 1, -1 })
            {
                var spot = new BlockCoord(to.X, from.Y + dy, to.Z);
                if (!walkers.Standable(spot.X, spot.Y, spot.Z)) continue;
                var path = walkers.Plan(from, spot);
                if (!path.Found || path.Steps.Count > MaxSteps) continue;
                target = spot;
                return true;
            }
        }
        return false;
    }

    public override void StartExecute()
    {
        base.StartExecute();
        startedMs = world.ElapsedMilliseconds;
        WalkTo(target, 0.4f);
    }

    public override bool ContinueExecute(float dt) => !reached && !failed && world.ElapsedMilliseconds - startedMs < GiveUpMs;

    // A stroll that fails is nothing to wait over
    public override void FinishExecute(bool cancelled)
    {
        failed = false;
        base.FinishExecute(cancelled);
    }
}
