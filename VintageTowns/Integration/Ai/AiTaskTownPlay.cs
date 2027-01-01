using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration.Ai;

/// <summary>
/// A child at play (decision 648): off to a spot near home or on the square, or over to another child, running or skipping,
/// then a game there for a few seconds.
/// </summary>
public class AiTaskTownPlay : AiTaskTownBase
{
    public const string Code = "vintagetowns-play";
    private const int Reach = 7, Tries = 8, MaxSteps = 30, GiveUpMs = 25_000, Friends = 20;
    private static readonly string[] Ways = { "run", "skip", "prance", "horsey-run" };
    private static readonly string[] Games = { "2feethop", "1foothop", "jump", "squattinker", "sitfloor" };

    private long nextMs, startedMs, playUntilMs;
    private BlockCoord target;
    private string friend = "";
    private List<string> anims = new();

    public AiTaskTownPlay(EntityAgent entity, JsonObject taskConfig, JsonObject aiConfig)
        : base(entity, taskConfig, aiConfig) { }

    public override bool ShouldExecute()
    {
        long now = world.ElapsedMilliseconds;
        if (now < nextMs) return false;
        nextMs = now + 2000 + world.Rand.Next(5000);
        if (!Childhood.PlayHours(world.Calendar.HourOfDay)) return false;
        if (Mod?.Config.OwnPathfinder != true || Mod.Walkers is not { } walkers || Membership() is not { } m || !m.npc.Child) return false;
        if (walkers.StartOf(entity) is not { } from) return false;

        var home = m.npc.HasBed ? m.npc.Bed : m.town.Center;
        var other = world.Rand.Next(2) == 0 ? Playmate(m.town) : null;
        friend = other?.name ?? "";
        var anchor = other?.at ?? (world.Rand.Next(3) == 0 ? m.town.Center : home);
        for (int i = 0; i < Tries; i++)
        {
            int reach = other != null ? 2 : Reach;
            var to = new BlockCoord(anchor.X + world.Rand.Next(-reach, reach + 1), from.Y, anchor.Z + world.Rand.Next(-reach, reach + 1));
            if (Math.Abs(to.X - from.X) + Math.Abs(to.Z - from.Z) < 2) continue;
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

    /// <summary>Another child out and about close by, and where they are.</summary>
    private (string name, BlockCoord at)? Playmate(TownData town)
    {
        var loaded = ((IServerWorldAccessor)world).LoadedEntities;
        var near = new List<(string, BlockCoord)>();
        foreach (var n in town.Npcs.Where(n => n.Child))
            if (loaded.TryGetValue(n.EntityId, out var e) && e != entity && e.Alive && e.Pos.DistanceTo(entity.Pos.XYZ) <= Friends)
                near.Add((n.Name, new BlockCoord((int)Math.Floor(e.Pos.X), (int)Math.Floor(e.Pos.Y), (int)Math.Floor(e.Pos.Z))));
        return near.Count == 0 ? null : near[world.Rand.Next(near.Count)];
    }

    public override void StartExecute()
    {
        base.StartExecute();
        startedMs = world.ElapsedMilliseconds;
        playUntilMs = 0;
        if (entity is EntityTownsperson tp) tp.Activity = friend.Length > 0 ? "playing with " + friend : "playing";
        Show(Ways[world.Rand.Next(Ways.Length)]);
        WalkTo(target, 0.4f);
    }

    public override bool ContinueExecute(float dt)
    {
        if (failed) return false;
        long now = world.ElapsedMilliseconds;
        if (playUntilMs > 0) return now < playUntilMs;
        if (!reached) return now - startedMs < GiveUpMs;
        playUntilMs = now + 3000 + world.Rand.Next(5000);
        Show(Games[world.Rand.Next(Games.Length)]);
        return true;
    }

    private void Show(string code)
    {
        AnimationUtil.Stop(entity, anims);
        anims = AnimationUtil.Start(entity, code);
    }

    // A game that cannot be got to is nothing to wait over
    public override void FinishExecute(bool cancelled)
    {
        AnimationUtil.Stop(entity, anims);
        anims = new();
        failed = false;
        base.FinishExecute(cancelled);
    }
}
