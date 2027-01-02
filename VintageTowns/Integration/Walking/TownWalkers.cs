using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Data;
using VintageTowns.Core.Walking;
using VintageTowns.Integration.Ai;

namespace VintageTowns.Integration.Walking;

/// <summary>
/// Our own walker (decisions 313 to 325). Plans a route with <see cref="Pathfinder"/> over the real blocks, then drives the
/// townsperson along it: the game's own traverser for ground steps (so gait, jumps and animations are the game's),
/// our own movement for ladders, and doors opened ahead and closed behind. A stuck person retries, reroutes, then is rescued.
/// </summary>
public class TownWalkers
{
    private const int TickMs = 50, TrappedBelow = 60;
    private const double ArriveXz = 0.6, ArriveY = 0.9, LadderArriveY = 0.2;
    private const double ClimbPerTick = 0.11;
    private const int StuckMs = 3500, MaxReplans = 2, HopAfterMs = 1000;
    // Traffic (decision 319)
    private const int SidestepAfterMs = 1200, PushOnAfterMs = 4000, MaxQueueMs = 12000, MaxSidesteps = 3;
    /// <summary>On a one-wide way townspeople do not block each other (they may overlap for a moment). Players and animals still do.</summary>
    private const bool TownspeoplePassOnNarrow = true;
    private const int MaxLaneWaitMs = 60000;
    private const int YieldAfterMs = 1500, NarrowPushOnMs = 20000, RetreatPauseMs = 3500, MaxRetreats = 3;

    private readonly ICoreServerAPI api;
    private readonly GameWalkWorld world;
    private readonly Dictionary<long, Walk> active = new();
    private readonly WalkProfile profile = new();
    /// <summary>For routes round people: never drop off an edge to get past someone.</summary>
    private readonly WalkProfile sidestepProfile = new() { MaxDrop = 0 };
    /// <summary>Ladders and doors in use: ('L' or 'D', x, z) to the entity that has it. One at a time; the rest queue.</summary>
    private readonly Dictionary<(char, int, int), long> claims = new();
    /// <summary>Times each person has given way since they last got where they were going. More gives way less, so nobody always loses.</summary>
    private readonly Dictionary<long, int> gaveWay = new();
    /// <summary>When each standing person was last asked to step aside, so we don't keep asking.</summary>
    private readonly Dictionary<long, long> askedToMove = new();
    /// <summary>Narrow stretches (a beam) in use, with who is on them and which way they go: the same way may follow, the other way waits.</summary>
    private readonly Dictionary<BlockCoord, List<(long Id, int Dx, int Dz)>> lanes = new();

    /// <summary>Log each plan, replan and rescue to the server log.</summary>
    public bool Debug = true;
    public int Active => active.Count;

    /// <summary>Told of anyone a walk found no way for.</summary>
    public Action<Entities.EntityTownsperson>? NoWay;

    private class Walk
    {
        public EntityAgent Entity = null!;
        public BlockCoord Goal; public int Reach; public float Speed;
        public WalkPath Path = new(); public int Index = 1;
        public int Replans; public Action? OnReached, OnFailed;
        public Vec3d LastPos = new(); public long LastMoveMs;
        public HashSet<BlockCoord> Avoid = new();
        public int IssuedFor = -1; public long Started;
        public List<BlockPos> OpenedDoors = new();
        public List<string>? WalkAnims;
        public long AnimShownMs;
        public HashSet<(char, int, int)> Claimed = new();
        public long WaitStart, BlockedSince, PauseUntil; public int Sidesteps, Retreats;
        public BlockCoord? RetreatCell; public bool ResumePending;
        public HashSet<BlockCoord> LaneCells = new(); public long LaneWaitStart;
        public long LastIssueMs;
        public WalkPath? NarrowFor; public bool[] Narrow = Array.Empty<bool>();
        public AiTaskManager? Held; public ActionBoolReturn<IAiTask>? Veto;
    }

    public TownWalkers(ICoreServerAPI api, GameIds ids)
    {
        this.api = api;
        world = new GameWalkWorld(api.World.BlockAccessor, ids);
        api.Event.RegisterGameTickListener(Tick, TickMs);
    }

    /// <summary>Plans a route for a test or for a task without walking it.</summary>
    public WalkPath Plan(BlockCoord from, BlockCoord goal, int reach = 0, ISet<BlockCoord>? avoid = null)
    {
        world.Clear();
        api.World.FrameProfiler.Mark("town-before-plan");   // so a profile run shows route finding on its own
        var path = Pathfinder.Find(world, from, goal, profile, reach, avoid);
        api.World.FrameProfiler.Mark(path.Found ? "town-plan" : "town-plan-failed");
        return path;
    }

    public bool Standable(int x, int y, int z) { world.Clear(); return Pathfinder.Standable(world, x, y, z, profile); }

    public bool IsWalking(Entity e) => active.ContainsKey(e.EntityId);

    /// <summary>One line on what a person's walk is doing, for the log.</summary>
    public string Describe(Entity e)
    {
        if (!active.TryGetValue(e.EntityId, out var w)) return "not walking";
        if (w.Index >= w.Path.Steps.Count) return "walk at its end";
        var step = w.Path.Steps[w.Index];
        var prev = w.Index > 0 ? w.Path.Steps[w.Index - 1] : step;
        return $"walking to {w.Goal}: step {w.Index}/{w.Path.Steps.Count - 1} {step.Move} to {step.Pos}, came from {prev.Pos} ({prev.Move})";
    }

    public BlockCoord? StartOf(Entity e)
    {
        var p = e.Pos;
        int x = (int)Math.Floor(p.X), z = (int)Math.Floor(p.Z), y = (int)Math.Floor(p.Y + 0.05);
        world.Clear();
        foreach (int dy in new[] { 0, -1, 1 })
            if (Pathfinder.Standable(world, x, y + dy, z, profile)) return new BlockCoord(x, y + dy, z);
        return null;
    }

    /// <summary>
    /// Someone wedged where no route can start (in terrain, or in a block put where they stood) is moved to the nearest place to
    /// stand, and what was round them is written down. Without this they stay there for good.
    /// </summary>
    private BlockCoord? Free(EntityAgent e)
    {
        var p = e.Pos;
        int x = (int)Math.Floor(p.X), y = (int)Math.Floor(p.Y + 0.05), z = (int)Math.Floor(p.Z);
        world.Clear();
        // Someone out in deep water has a long way to the shore (decision 505)
        bool swimming = (world.At(x, y, z) & Cell.Water) != 0;
        int far = swimming ? 32 : 4;
        var heights = swimming ? new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, -1 } : new[] { 0, -1, -2, 1, 2, 3 };
        for (int r = 0; r <= far; r++)
            foreach (int dy in heights)
                for (int ox = -r; ox <= r; ox++)
                    for (int oz = -r; oz <= r; oz++)
                    {
                        if (Math.Max(Math.Abs(ox), Math.Abs(oz)) != r || !Pathfinder.Standable(world, x + ox, y + dy, z + oz, profile)) continue;
                        var spot = new BlockCoord(x + ox, y + dy, z + oz);
                        api.Logger.Notification("[VintageTowns] {0} was wedged at {1:0.00}, {2:0.00}, {3:0.00} ({4}) and was moved to {5}",
                            e.GetName(), p.X, p.Y, p.Z, Surroundings(x, z, y), spot);
                        e.TeleportToDouble(spot.X + 0.5, spot.Y, spot.Z + 0.5);
                        return spot;
                    }
        return null;
    }

    private readonly Dictionary<long, (BlockCoord at, long until)> frights = new();
    private const long FrightMs = 10 * 60_000;

    /// <summary>Notes that someone fled something, so their next walks go round where it was (decision 590).</summary>
    public void Fright(Entity e, BlockCoord at) => frights[e.EntityId] = (at, api.World.ElapsedMilliseconds + FrightMs);

    /// <summary>Begins a walk. Returns false (and calls nothing) if no route exists at all.</summary>
    public bool Start(EntityAgent entity, BlockCoord goal, int reach, float speed, Action? reached, Action? failed, out string why, bool exclusive = false)
    {
        Cancel(entity);
        why = "";
        Unbury.Lift(api.World, entity);
        var start = StartOf(entity) ?? Free(entity);
        if (start == null) { why = "not standing anywhere a route can start from"; return false; }
        // Round whatever frightened them if there is a way, and by it if there is none
        var shy = frights.TryGetValue(entity.EntityId, out var fright) && api.World.ElapsedMilliseconds < fright.until
            ? Pathfinder.Shy(fright.at, start.Value) : null;
        var path = shy == null ? Plan(start.Value, goal, reach) : Plan(start.Value, goal, reach, shy);
        if (!path.Found && shy != null) { shy = null; path = Plan(start.Value, goal, reach); }
        if (!path.Found)
        {
            why = path.Why;
            Log($"#{entity.EntityId} no route to {goal}: {path.Why}");
            // The search ran out of places after only a few: they are shut in (a hole, say), and it should be seen
            if (path.Why == "no way there" && path.Expanded < TrappedBelow && entity is Entities.EntityTownsperson shut)
            {
                if (!shut.Trapped) api.Logger.Notification("[VintageTowns] {0} is stuck: only {1} spot(s) can be reached from {2}", shut.GetName(), path.Expanded, start.Value);
                shut.TrappedUntilMs = api.World.ElapsedMilliseconds + 90_000;
            }
            // Whether they can still get home at all is looked into (decision 592)
            if (path.Why == "no way there" && entity is Entities.EntityTownsperson lost) NoWay?.Invoke(lost);
            return false;
        }
        if (entity is Entities.EntityTownsperson free) free.TrappedUntilMs = 0;
        var walk = new Walk
        {
            Entity = entity, Goal = goal, Reach = reach, Speed = speed, Path = path, OnReached = reached, OnFailed = failed,
            LastPos = entity.Pos.XYZ.Clone(), LastMoveMs = api.World.ElapsedMilliseconds, Started = api.World.ElapsedMilliseconds,
        };
        if (shy != null) walk.Avoid.UnionWith(shy);
        // Take over before registering the walk: stopping their running task calls Cancel for this person, which would end the walk
        if (exclusive) Hold(walk);
        active[entity.EntityId] = walk;
        Log($"#{entity.EntityId} route to {goal}: {path.Steps.Count} steps, cost {path.Cost:0.#}, {Summary(path)}");
        return true;
    }

    public void Cancel(Entity? entity)
    {
        if (entity == null || !active.Remove(entity.EntityId, out var w)) return;
        Release(w);
        Halt(w.Entity);
        CloseDoors(w);
    }

    private static void StartWalkAnim(Walk w)
    {
        if (w.WalkAnims != null)
        {
            // Sent again now and then, and restarted if something dropped it: a player coming up mid-walk saw no gait (decision 458)
            long now = w.Entity.World.ElapsedMilliseconds;
            if (now - w.AnimShownMs < 2000 || w.Entity.AnimManager is not { } manager) return;
            w.AnimShownMs = now;
            if (w.WalkAnims.Any(manager.ActiveAnimationsByAnimCode.ContainsKey)) { manager.AnimationsDirty = true; return; }
            w.WalkAnims = null;
        }
        try { w.WalkAnims = VintageTowns.Integration.Ai.AnimationUtil.Start(w.Entity, "walk"); } catch { w.WalkAnims = new List<string>(); }
    }

    private static void StopWalkAnim(Walk w)
    {
        if (w.WalkAnims == null) return;
        try { VintageTowns.Integration.Ai.AnimationUtil.Stop(w.Entity, w.WalkAnims); } catch { }
        w.WalkAnims = null;
    }

    /// <summary>Takes the person's other AI tasks out of the way, so nothing else gives the game's traverser orders mid-walk.</summary>
    private void Hold(Walk w)
    {
        var tm = w.Entity.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
        if (tm == null) return;
        w.Held = tm;
        w.Veto = _ => false;
        tm.OnShouldExecuteTask += w.Veto;
        tm.StopTasks();
    }

    private void Release(Walk w)
    {
        StopWalkAnim(w);
        DropClaims(w);
        if (w.Held != null && w.Veto != null) w.Held.OnShouldExecuteTask -= w.Veto;
        w.Held = null; w.Veto = null;
    }

    public void CancelAll() { foreach (var w in active.Values.ToList()) Cancel(w.Entity); }

    public static string Summary(WalkPath p) =>
        string.Join(", ", p.Steps.Where(s => s.Move != Move.Start).GroupBy(s => s.Move).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}"));

    private void Log(string text) { if (Debug) api.Logger.Notification("[VintageTowns walk] {0}", text); }

    private static void Halt(EntityAgent e)
    {
        try { e.GetBehavior<EntityBehaviorTaskAI>()?.PathTraverser?.Stop(); } catch { /* the entity is going away */ }
        try { e.Controls.IsClimbing = false; e.Controls.Forward = false; } catch { }
    }

    // ---- The tick

    private void Tick(float dt)
    {
        if (active.Count == 0) return;
        foreach (var w in active.Values.ToList())
        {
            if (!w.Entity.Alive || w.Entity.World == null) { Release(w); active.Remove(w.Entity.EntityId); continue; }
            try { Step(w); }
            catch (Exception e)
            {
                api.Logger.Warning("[VintageTowns walk] #{0} stopped: {1}", w.Entity.EntityId, e.Message);
                Finish(w, false);
            }
        }
    }

    private void Finish(Walk w, bool ok)
    {
        active.Remove(w.Entity.EntityId);
        Release(w);
        Halt(w.Entity);
        CloseDoors(w);
        if (ok) gaveWay.Remove(w.Entity.EntityId);
        if (ok) w.OnReached?.Invoke(); else w.OnFailed?.Invoke();
    }

    private void Step(Walk w)
    {
        var e = w.Entity;
        var pos = e.Pos;
        long now = api.World.ElapsedMilliseconds;

        if (w.ResumePending)
        {
            if (now < w.PauseUntil) { HoldStill(w, now); return; }
            w.ResumePending = false;
            var back = StartOf(e);
            var again = back == null ? null : (WalkPath?)Plan(back.Value, w.Goal, w.Reach, w.Avoid);
            if (again is { Found: true }) { Log($"#{e.EntityId} sets off again after making way"); w.Path = again; w.Index = 1; w.IssuedFor = -1; w.LastMoveMs = now; }
            else Finish(w, false);
            return;
        }

        if (w.Index >= w.Path.Steps.Count) { Reached(w, now); return; }
        var step = w.Path.Steps[w.Index];
        double tx = step.Pos.X + 0.5, tz = step.Pos.Z + 0.5, ty = step.Pos.Y;
        double dx = tx - pos.X, dz = tz - pos.Z, dy = ty - pos.Y;
        double flat = Math.Sqrt(dx * dx + dz * dz);

        // Fell off something: well below the step we are heading for, and not on a ladder or a planned drop
        var prev = w.Index > 0 ? w.Path.Steps[w.Index - 1] : step;
        if (step.Move != Move.Climb && step.Move != Move.Drop && prev.Move != Move.Climb && Footing.Fell(step.Pos.Y, prev.Pos.Y, pos.Y))
        {
            // Still on the way down (sand giving way under them, say): wait for the landing before looking for a way on
            if (!e.OnGround && !e.Swimming && pos.Motion.Y < -0.04 && now - w.LastMoveMs < 3000) return;
            Log($"#{e.EntityId} FELL: at {pos.X:0.0},{pos.Y:0.0},{pos.Z:0.0}, heading for {step.Pos} ({step.Move}), came from {prev.Pos} ({prev.Move}), narrow: {(w.Index < NarrowFlags(w).Length && NarrowFlags(w)[w.Index])}");
            NoteFall(e, prev.Pos, pos, now);
            Stuck(w, step);
            return;
        }

        // Progress: moving at all?
        if (pos.XYZ.DistanceTo(w.LastPos) > 0.12) { w.LastPos = pos.XYZ.Clone(); w.LastMoveMs = now; }
        else if (now - w.LastMoveMs > (IsLowStep(w, w.Index) ? HopAfterMs : StuckMs))
        {
            if (IsLowStep(w, w.Index)) { Hop(w, step, now); return; }
            Stuck(w, step);
            return;
        }

        // Arrived at this step. On a ladder, and getting on or off one, it has to be nearly exact: counted as there while
        // still short of the top, someone steps off into the shaft and falls the whole of it
        bool last = w.Index == w.Path.Steps.Count - 1;
        bool climbing = step.Move == Move.Climb, carried = OverShaft(w, w.Index);
        double tol = climbing ? 0.35 : carried ? 0.2 : ArriveXz;
        if (flat < tol && Math.Abs(dy) < (climbing || carried ? LadderArriveY : ArriveY))
        {
            w.Index++;
            w.IssuedFor = -1;
            w.LastMoveMs = now;
            if (w.Index >= w.Path.Steps.Count) { Reached(w, now); return; }
            step = w.Path.Steps[w.Index];
            tx = step.Pos.X + 0.5; tz = step.Pos.Z + 0.5; ty = step.Pos.Y;
        }

        OpenAndCloseDoors(w);

        if (TrafficHold(w, step, tx, ty, tz, now)) return;

        if (step.Move == Move.Climb) { StopWalkAnim(w); Climb(w, tx, ty, tz); return; }
        // Up to the level first, then across: there is nothing to stand on over a shaft
        if (OverShaft(w, w.Index))
        {
            StopWalkAnim(w);
            // With nothing to hold them they sink a little each tick, so never wait for the level to be exact
            if (pos.Y < ty - 0.25) Climb(w, pos.X, ty, pos.Z); else Climb(w, tx, ty, tz);
            return;
        }
        StartWalkAnim(w);
        if (e.Controls.IsClimbing) e.Controls.IsClimbing = false;   // off the ladder: stop the climbing pose

        // On a narrow way, aim again every quarter second so a nudge sideways is corrected before it reaches the edge
        var narrowSteps = NarrowFlags(w);
        bool aimAgain = w.Index < narrowSteps.Length && narrowSteps[w.Index] && now - w.LastIssueMs > 250;
        aimAgain |= !e.Controls.Forward && now - w.LastIssueMs > 500;   // told once and stopped: tell them again
        if (w.IssuedFor != w.Index || aimAgain)
        {
            w.IssuedFor = w.Index;
            w.LastIssueMs = now;
            var traverser = e.GetBehavior<EntityBehaviorTaskAI>()?.PathTraverser;
            if (traverser == null) { Finish(w, false); return; }
            traverser.WalkTowards(new Vec3d(tx, ty, tz), w.Speed, 0.15f, () => { }, () => { }, EnumAICreatureType.Humanoid);
        }
    }

    /// <summary>
    /// Whether this step is off a ladder, onto the top of one that is to be climbed down, or into or out of a hole left open
    /// over one (a cellar hatch with its cover off): there is nothing to stand or jump from there, so we carry them.
    /// </summary>
    private bool OverShaft(Walk w, int index)
    {
        var step = w.Path.Steps[index];
        if (index == 0 || step.Move is Move.Climb or Move.Drop) return false;
        var prev = w.Path.Steps[index - 1];
        if (prev.Move == Move.Climb
            || index + 1 < w.Path.Steps.Count && w.Path.Steps[index + 1] is { Move: Move.Climb } next && next.Pos.Y < step.Pos.Y) return true;
        if (step.Pos.Y == prev.Pos.Y) return false;
        var low = step.Pos.Y < prev.Pos.Y ? step.Pos : prev.Pos;
        world.Clear();
        return (world.At(low.X, low.Y - 1, low.Z) & Cell.Ladder) != 0;
    }

    /// <summary>Climbing: we move the person up or down the ladder ourselves, a little each tick, with the game's physics held off.</summary>
    private void Climb(Walk w, double tx, double ty, double tz)
    {
        var e = w.Entity;
        Halt(e);
        var sp = e.Pos;
        double ny = sp.Y + Math.Clamp(ty - sp.Y, -ClimbPerTick, ClimbPerTick);
        double nx = sp.X + Math.Clamp(tx - sp.X, -0.08, 0.08), nz = sp.Z + Math.Clamp(tz - sp.Z, -0.08, 0.08);
        sp.SetPos(nx, ny, nz);
        sp.Motion.Set(0, 0, 0);
        e.Controls.IsClimbing = true;
        e.Controls.Forward = false;
        e.OnGround = false;
    }

    // ---- Doors: open ahead, close behind (decision 325)

    private void OpenAndCloseDoors(Walk w)
    {
        var p = w.Entity.Pos;
        // Someone standing in a doorway has the door opened round them, or it walls them in
        foreach (int dy in new[] { 0, 1 })
        {
            var here = new BlockPos((int)Math.Floor(p.X), (int)Math.Floor(p.Y + 0.05) + dy, (int)Math.Floor(p.Z));
            if (IsDoor(here) && !IsOpen(here)) { SetDoor(here, true); w.OpenedDoors.Add(here); }
        }
        // open any door within two steps ahead
        for (int i = w.Index; i < Math.Min(w.Path.Steps.Count, w.Index + 3); i++)
        {
            var s = w.Path.Steps[i];
            if (s.Move != Move.Door) continue;
            foreach (int dy in new[] { 0, 1 })
            {
                var bp = new BlockPos(s.Pos.X, s.Pos.Y + dy, s.Pos.Z);
                if (IsDoor(bp) && !IsOpen(bp) && DistSq(p, bp) < 9) { SetDoor(bp, true); w.OpenedDoors.Add(bp); }
            }
        }
        // close doors we opened once well past them
        for (int i = w.OpenedDoors.Count - 1; i >= 0; i--)
        {
            var bp = w.OpenedDoors[i];
            if (DistSq(p, bp) > 6.25 && PassedDoor(w, bp)) { SetDoor(bp, false); w.OpenedDoors.RemoveAt(i); }
        }
    }

    private static bool PassedDoor(Walk w, BlockPos bp)
    {
        for (int i = 0; i < w.Index && i < w.Path.Steps.Count; i++)
            if (w.Path.Steps[i].Pos.X == bp.X && w.Path.Steps[i].Pos.Z == bp.Z) return true;
        return false;
    }

    private void CloseDoors(Walk w)
    {
        foreach (var bp in w.OpenedDoors) SetDoor(bp, false);
        w.OpenedDoors.Clear();
    }

    private static double DistSq(EntityPos p, BlockPos b) => (p.X - b.X - 0.5) * (p.X - b.X - 0.5) + (p.Z - b.Z - 0.5) * (p.Z - b.Z - 0.5);

    private bool IsDoor(BlockPos bp)
    {
        var b = api.World.BlockAccessor.GetBlock(bp);
        string path = b?.Code?.Path ?? "";
        return b != null && (path.StartsWith("door-") || path.Contains("fencegate"));
    }

    private BEBehaviorDoor? DoorAt(BlockPos bp) => api.World.BlockAccessor.GetBlockEntity(bp)?.GetBehavior<BEBehaviorDoor>();

    private bool IsOpen(BlockPos bp)
    {
        var d = DoorAt(bp);
        if (d != null) return d.Opened;
        var b = api.World.BlockAccessor.GetBlock(bp);
        string path = b?.Code?.Path ?? "";
        if (b != null && b.Variant != null && b.Variant.TryGetValue("state", out var state)) return state == "opened" || state == "open";
        return path.Contains("opened") || path.Contains("-open");
    }

    /// <summary>What the game's own toggle does after its roll for breaking: swing the leaf, update what is round it, tell the players.</summary>
    private void SwingSafely(BEBehaviorDoor d, BlockPos bp, bool open)
    {
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var swing = typeof(BEBehaviorDoor).GetMethod("ToggleDoorWing", hidden) ?? throw new MissingMethodException("BEBehaviorDoor.ToggleDoorWing");
        swing.Invoke(d, new object[] { open });
        typeof(BEBehaviorDoor).GetMethod("UpdateNeighbors", hidden)?.Invoke(d, null);
        if ((open ? d.doorBh?.OpenSound : d.doorBh?.CloseSound) is { } sound)
            api.World.PlaySoundAt(sound, bp.X + 0.5, bp.InternalY + 0.5, bp.Z + 0.5, null, true, 32f, 1f);
        d.Blockentity.MarkDirty(true);
    }

    /// <summary>Sets a door open or shut with the door's own block-entity behaviour (the way the game does it for a player).</summary>
    private void SetDoor(BlockPos bp, bool open)
    {
        var d = DoorAt(bp);
        if (d == null) { SetGate(bp, open); return; }
        if (d.Opened == open) return;
        try
        {
            // A door that can break on use (the crude one) is swung without the game's roll: doors never break for townspeople (decision 92)
            if ((api.World.BlockAccessor.GetBlock(bp).Attributes?["breakOnTriggerChance"].AsFloat(0f) ?? 0f) > 0f) SwingSafely(d, bp, open);
            else d.ToggleDoorState(null!, open);
            Log($"door at {bp}: now {(d.Opened ? "open" : "closed")}");
        }
        catch (Exception e) { api.Logger.Warning("[VintageTowns walk] could not move door at {0}: {1}", bp, e.Message); }
    }

    /// <summary>Fence gates are not doors to the game: they are opened and shut by activating the block (decision 462).</summary>
    private void SetGate(BlockPos bp, bool open)
    {
        var block = api.World.BlockAccessor.GetBlock(bp);
        if (block?.Code?.Path.Contains("fencegate") != true) { Log($"no door or gate at {bp}"); return; }
        try
        {
            var want = new TreeAttribute();
            want.SetBool("opened", open);
            block.Activate(api.World, new Caller(), new BlockSelection { Position = bp.Copy() }, want);
            api.World.PlaySoundAt(new AssetLocation("game", "sounds/block/door"), bp.X + 0.5, bp.InternalY + 0.5, bp.Z + 0.5, null, true, 32f, 1f);
        }
        catch (Exception e) { api.Logger.Warning("[VintageTowns walk] could not move gate at {0}: {1}", bp, e.Message); }
    }

    // ---- Traffic: queue at ladders and doors, step around people (decision 319)

    private void DropClaims(Walk w)
    {
        foreach (var k in w.Claimed) if (claims.TryGetValue(k, out var o) && o == w.Entity.EntityId) claims.Remove(k);
        w.Claimed.Clear();
        foreach (var c in w.LaneCells.ToList()) ReleaseLane(w, c);
    }

    private void ReleaseLane(Walk w, BlockCoord c)
    {
        w.LaneCells.Remove(c);
        if (!lanes.TryGetValue(c, out var list)) return;
        list.RemoveAll(o => o.Id == w.Entity.EntityId);
        if (list.Count == 0) lanes.Remove(c);
    }

    private bool ClaimedByOther(Walk w, (char, int, int) k) =>
        claims.TryGetValue(k, out var owner) && owner != w.Entity.EntityId && active.ContainsKey(owner);

    /// <summary>Stops the walker for this tick (and keeps the stuck timer from firing while they wait).</summary>
    private void HoldStill(Walk w, long now)
    {
        Halt(w.Entity);
        StopWalkAnim(w);
        w.IssuedFor = -1;
        w.LastMoveMs = now;
    }

    /// <summary>True if the person should wait this tick. Ladders and doors take one person at a time; people in the way get a moment, then a sidestep.</summary>
    private bool TrafficHold(Walk w, WalkStep step, double tx, double ty, double tz, long now)
    {
        var e = w.Entity;

        // 1. Queues: the ladder or door this step or the next one uses
        var needed = new HashSet<(char, int, int)>();
        for (int i = w.Index; i < Math.Min(w.Path.Steps.Count, w.Index + 2); i++)
        {
            var s = w.Path.Steps[i];
            if (s.Move == Move.Climb) needed.Add(('L', s.Pos.X, s.Pos.Z));
            else if (s.Move == Move.Door && !TownspeoplePassOnNarrow) needed.Add(('D', s.Pos.X, s.Pos.Z));
        }
        foreach (var k in w.Claimed.Where(k => !needed.Contains(k)).ToList())
        {
            if (claims.TryGetValue(k, out var o) && o == e.EntityId) claims.Remove(k);
            w.Claimed.Remove(k);
        }
        foreach (var k in needed)
        {
            if (w.Claimed.Contains(k)) continue;
            if (ClaimedByOther(w, k))
            {
                if (w.WaitStart == 0) { w.WaitStart = now; Log($"#{e.EntityId} waits its turn at {(k.Item1 == 'L' ? "the ladder" : "the door")} {k.Item2},{k.Item3}"); }
                if (now - w.WaitStart < MaxQueueMs) { HoldStill(w, now); return true; }
                Log($"#{e.EntityId} waited too long at {k}; going anyway");
            }
            claims[k] = e.EntityId;
            w.Claimed.Add(k);
        }
        w.WaitStart = 0;

        // 1b. Narrow stretches are used one way at a time
        if (step.Move != Move.Climb && LaneHold(w, now)) return true;

        // 2. People in the way of the next step (not on a ladder, and not for the very last step: that's their destination)
        if (step.Move == Move.Climb || w.Index >= w.Path.Steps.Count - 1) { w.BlockedSince = 0; return false; }
        var blockers = Blockers(w, tx, ty, tz);
        if (TownspeoplePassOnNarrow)
        {
            var flags = NarrowFlags(w);
            bool onNarrow = (w.Index < flags.Length && flags[w.Index]) || (w.Index > 0 && w.Index - 1 < flags.Length && flags[w.Index - 1]);
            // Doorways too, and the spot either side of one, or a crowd at a door holds itself up (decision 443)
            for (int i = Math.Max(0, w.Index - 2); i < Math.Min(w.Path.Steps.Count, w.Index + 2); i++) onNarrow |= w.Path.Steps[i].Move == Move.Door;
            if (onNarrow) blockers = blockers.Where(b => b is not Entities.EntityTownsperson).ToList();
        }
        if (blockers.Count == 0) { w.BlockedSince = 0; return false; }
        if (w.BlockedSince == 0) { w.BlockedSince = now; Log($"#{e.EntityId} has {blockers.Count} in the way at {step.Pos}"); }
        long blocked = now - w.BlockedSince;
        // On a narrow way (a beam, a one-wide corridor) two people can't pass: never push, never step round
        var here = StartOf(e);
        bool narrow = IsNarrow(step.Pos) || (here != null && IsNarrow(here.Value));
        if (narrow)
        {
            // Everyone in the way is going the same way (a queue): wait behind them. No backing off, no asking, no turning back.
            bool queue = blockers.All(b => active.TryGetValue(b.EntityId, out var bw) && SameWay(w, bw));
            if (!queue)
            {
                // Someone standing still on it (they have arrived, or are working): ask them to step aside, then wait
                if (blocked > YieldAfterMs) foreach (var b in blockers.Where(b => !active.ContainsKey(b.EntityId))) AskToMove(w, b, now);
                // Someone coming the other way: the one who has given way least yields and backs off to a wide spot
                bool oncoming = blockers.Any(b => active.TryGetValue(b.EntityId, out var bw) && !SameWay(w, bw));
                if (oncoming && blocked > YieldAfterMs && w.Retreats < MaxRetreats && IsYielder(w, blockers) && Retreat(w, now))
                {
                    w.Retreats++;
                    w.BlockedSince = 0;
                    return true;
                }
            }
            if (blocked > NarrowPushOnMs) return false;   // a very long standoff: better to try than to stand for ever
            HoldStill(w, now);
            return true;
        }

        if (blocked > SidestepAfterMs && w.Sidesteps < MaxSidesteps && Sidestep(w, step, blockers))
        {
            w.Sidesteps++;
            w.BlockedSince = 0;
            return true;
        }

        if (blocked > PushOnAfterMs + (e.EntityId % 3) * 1500) return false;   // nobody gave way: carry on and let the game's physics sort it out
        HoldStill(w, now);
        return true;
    }

    /// <summary>Which way (along x or z) this walk is heading right now; (0, 0) if unknown or climbing.</summary>
    private static (int, int) Heading(Walk w)
    {
        if (w.Index < 1 || w.Index >= w.Path.Steps.Count) return (0, 0);
        var a = w.Path.Steps[w.Index - 1].Pos; var b = w.Path.Steps[w.Index].Pos;
        return (Math.Sign(b.X - a.X), Math.Sign(b.Z - a.Z));
    }

    private bool SameWay(Walk a, Walk b)
    {
        var (ax, az) = Heading(a); var (bx, bz) = Heading(b);
        return (ax, az) != (0, 0) && (ax, az) == (bx, bz);
    }

    private bool IsNarrow(BlockCoord c) { world.Clear(); return NarrowAt(c); }

    /// <summary>Asks a standing townsperson to walk to a nearby wide spot that is off this route. Only townspeople can be asked.</summary>
    private void AskToMove(Walk w, Entity blocker, long now)
    {
        if (blocker is not Entities.EntityTownsperson || blocker is not EntityAgent agent) return;
        if (askedToMove.TryGetValue(blocker.EntityId, out var last) && now - last < 8000) return;
        askedToMove[blocker.EntityId] = now;
        var route = new HashSet<BlockCoord>(w.Path.Steps.Select(st => st.Pos));
        var from = StartOf(blocker);
        if (from == null) return;
        world.Clear();
        BlockCoord? aside = null;
        for (int r = 2; r <= 5 && aside == null; r++)
            for (int ox = -r; ox <= r && aside == null; ox++)
                for (int oz = -r; oz <= r && aside == null; oz++)
                {
                    if (Math.Max(Math.Abs(ox), Math.Abs(oz)) != r) continue;
                    foreach (int dy in new[] { 0, -1, 1 })
                    {
                        var c = new BlockCoord(from.Value.X + ox, from.Value.Y + dy, from.Value.Z + oz);
                        if (!Pathfinder.Standable(world, c.X, c.Y, c.Z, profile) || NarrowAt(c)) continue;
                        if (route.Any(rc => Math.Abs(rc.X - c.X) <= 1 && Math.Abs(rc.Z - c.Z) <= 1 && Math.Abs(rc.Y - c.Y) <= 1)) continue;
                        aside = c; break;
                    }
                }
        if (aside == null) { Log($"#{blocker.EntityId} is in the way on a narrow way and there is nowhere to ask them to stand"); return; }
        Log($"#{w.Entity.EntityId} asks #{blocker.EntityId} to step aside to {aside}");
        Start(agent, aside.Value, 0, 0.02f, null, null, out _, exclusive: true);
    }

    /// <summary>Which steps of the route are on a narrow way. Worked out once per route.</summary>
    private bool[] NarrowFlags(Walk w)
    {
        if (!ReferenceEquals(w.NarrowFor, w.Path))
        {
            world.Clear();
            w.Narrow = w.Path.Steps.Select(st => st.Move != Move.Climb && st.Move != Move.Door && NarrowAt(st.Pos)).ToArray();
            w.NarrowFor = w.Path;
        }
        return w.Narrow;
    }

    /// <summary>A narrow stretch ahead is entered only if nobody is coming the other way on it; the same way may follow in.</summary>
    private bool LaneHold(Walk w, long now)
    {
        if (TownspeoplePassOnNarrow || w.RetreatCell != null) return false;
        var e = w.Entity;
        var narrow = NarrowFlags(w);
        var steps = w.Path.Steps;

        if (w.LaneCells.Count > 0)   // let go of what we have walked off
        {
            var ahead = new HashSet<BlockCoord>();
            for (int i = Math.Max(0, w.Index - 1); i < steps.Count; i++) ahead.Add(steps[i].Pos);
            foreach (var c in w.LaneCells.Where(c => !ahead.Contains(c)).ToList()) ReleaseLane(w, c);
        }

        for (int j = Math.Max(w.Index, 1); j < Math.Min(steps.Count, w.Index + 3); j++)
        {
            if (j >= narrow.Length || !narrow[j] || w.LaneCells.Contains(steps[j].Pos)) continue;
            int dx = Math.Sign(steps[j].Pos.X - steps[j - 1].Pos.X), dz = Math.Sign(steps[j].Pos.Z - steps[j - 1].Pos.Z);
            var run = new List<BlockCoord>();
            for (int k = j; k < steps.Count && k < narrow.Length && narrow[k] && run.Count < 32; k++) run.Add(steps[k].Pos);
            bool conflict = run.Any(c => lanes.TryGetValue(c, out var list) &&
                list.Any(o => o.Id != e.EntityId && active.ContainsKey(o.Id) && (o.Dx != dx || o.Dz != dz)));
            if (conflict)
            {
                if (w.LaneWaitStart == 0) { w.LaneWaitStart = now; Log($"#{e.EntityId} waits for the narrow way at {steps[j].Pos} to clear"); }
                if (now - w.LaneWaitStart < MaxLaneWaitMs) { HoldStill(w, now); return true; }
                // Never push onto a beam against traffic: give up on this walk and let the job try again
                Log($"#{e.EntityId} gave up waiting for the narrow way at {steps[j].Pos}");
                Finish(w, false);
                return true;
            }
            foreach (var c in run)
            {
                if (!lanes.TryGetValue(c, out var list)) lanes[c] = list = new();
                list.Add((e.EntityId, dx, dz));
                w.LaneCells.Add(c);
            }
            break;
        }
        w.LaneWaitStart = 0;
        return false;
    }

    private bool NarrowAt(BlockCoord c)
    {
        bool Open(int dx, int dz)
        {
            foreach (int dy in new[] { 0, -1, 1 })
                if (Pathfinder.Standable(world, c.X + dx, c.Y + dy, c.Z + dz, profile)) return true;
            return false;
        }
        bool xp = Open(1, 0), xm = Open(-1, 0), zp = Open(0, 1), zm = Open(0, -1);
        int n = (xp ? 1 : 0) + (xm ? 1 : 0) + (zp ? 1 : 0) + (zm ? 1 : 0);
        return n <= 2 && (xp || xm) != (zp || zm);   // room along one line only
    }

    /// <summary>Who gives way: the lower id backs off, and anyone who isn't a walker (a player, an animal, someone working) can't, so we do.</summary>
    private bool IsYielder(Walk w, List<Entity> blockers)
    {
        int mine = gaveWay.GetValueOrDefault(w.Entity.EntityId);
        return blockers.All(b =>
        {
            if (!active.ContainsKey(b.EntityId)) return true;
            int theirs = gaveWay.GetValueOrDefault(b.EntityId);
            return mine != theirs ? mine < theirs : w.Entity.EntityId < b.EntityId;   // fewer gives way yields; the id only breaks a tie
        });
    }

    /// <summary>Walks back to the nearest wide spot along the way we came, to let the other person through.</summary>
    private bool Retreat(Walk w, long now)
    {
        var start = StartOf(w.Entity);
        if (start == null) return false;
        BlockCoord? safe = null;
        for (int i = Math.Min(w.Index - 1, w.Path.Steps.Count - 1); i >= 0 && safe == null; i--)
        {
            var c = w.Path.Steps[i].Pos;
            if (!IsNarrow(c)) safe = c;
        }
        safe ??= w.Path.Steps[0].Pos;
        if (safe.Value.Equals(start.Value)) return false;
        world.Clear();
        var path = Pathfinder.Find(world, start.Value, safe.Value, sidestepProfile, 0, null);
        if (!path.Found) return false;
        Log($"#{w.Entity.EntityId} backs off to {safe} to let someone pass ({path.Steps.Count} steps)");
        foreach (var c in w.LaneCells.ToList()) ReleaseLane(w, c);   // backing out: the way is not ours any more
        w.Path = path; w.Index = 1; w.IssuedFor = -1; w.RetreatCell = safe;
        gaveWay[w.Entity.EntityId] = gaveWay.GetValueOrDefault(w.Entity.EntityId) + 1;
        return true;
    }

    /// <summary>A walk reached its end: the real end, or the wide spot we backed off to (then wait a moment and set off again).</summary>
    private void Reached(Walk w, long now)
    {
        if (w.RetreatCell == null) { Finish(w, true); return; }
        w.RetreatCell = null;
        w.ResumePending = true;
        w.PauseUntil = now + RetreatPauseMs;
        HoldStill(w, now);
    }

    private List<Entity> Blockers(Walk w, double tx, double ty, double tz) =>
        api.World.GetEntitiesAround(new Vec3d(tx, ty + 0.6, tz), 0.75f, 1.2f,
            o => o != w.Entity && o.Alive && o is EntityAgent).ToList();

    /// <summary>Plans again with the blocked cell (and where the blockers stand) off limits. False if there is no other way round.</summary>
    private bool Sidestep(Walk w, WalkStep step, List<Entity> blockers)
    {
        var start = StartOf(w.Entity);
        if (start == null) return false;
        var avoid = new HashSet<BlockCoord>(w.Avoid) { step.Pos };
        foreach (var b in blockers) avoid.Add(new BlockCoord((int)Math.Floor(b.Pos.X), (int)Math.Floor(b.Pos.Y + 0.05), (int)Math.Floor(b.Pos.Z)));
        avoid.Remove(start.Value);
        world.Clear();
        var path = Pathfinder.Find(world, start.Value, w.Goal, sidestepProfile, w.Reach, avoid);
        if (!path.Found) return false;
        Log($"#{w.Entity.EntityId} steps round {blockers.Count} in the way: new route of {path.Steps.Count} steps");
        w.Path = path; w.Index = 1; w.IssuedFor = -1;
        return true;
    }

    /// <summary>Told of a fall of two blocks or more: who, the place they fell from and where they land (decision 649).</summary>
    public Action<EntityAgent, BlockCoord, BlockCoord>? Fell;

    private const long SameFallMs = 30_000;
    private readonly Dictionary<long, long> fellAt = new();

    private void NoteFall(EntityAgent e, BlockCoord from, EntityPos pos, long now)
    {
        if (Fell == null || fellAt.TryGetValue(e.EntityId, out long last) && now - last < SameFallMs) return;
        int x = (int)Math.Floor(pos.X), z = (int)Math.Floor(pos.Z), y = (int)Math.Floor(pos.Y + 0.05);
        world.Clear();
        // Still on the way down perhaps: the first place to stand under them is where they end up
        for (int down = 0; down < 12 && !Pathfinder.Standable(world, x, y, z, profile); down++) y--;
        if (from.Y - y < VintageTowns.Core.Ledges.Drop || !Pathfinder.Standable(world, x, y, z, profile)) return;
        fellAt[e.EntityId] = now;
        Fell(e, from, new BlockCoord(x, y, z));
    }

    // ---- Stuck: retry, reroute, rescue (decision 315)

    /// <summary>How far something lying on the ground there (a loose boulder) stands above it; 0 when nothing low does.</summary>
    private float Clutter(BlockCoord at)
    {
        var p = new BlockPos(at.X, at.Y, at.Z);
        var ba = api.World.BlockAccessor;
        float top = 0;
        foreach (var box in ba.GetBlock(p).GetCollisionBoxes(ba, p) ?? System.Array.Empty<Cuboidf>()) top = System.Math.Max(top, box.Y2);
        return top <= 0.35f ? top : 0;
    }

    /// <summary>
    /// A step up that people do not manage: just over a block, from tilled soil (a little under full height) onto a full block
    /// or onto a block with something lying on it; or any step while the game holds them to be off the ground, when they will
    /// not jump.
    /// </summary>
    private bool IsLowStep(Walk w, int index)
    {
        if (index < 1 || index >= w.Path.Steps.Count) return false;
        var step = w.Path.Steps[index];
        if (step.Move is not (Move.Climb or Move.Drop) && Footing.TooHighToJump(step.Pos.Y, w.Entity.Pos.Y)) return true;
        // Off farmland onto full ground beside it is level going to the walker, but a sliver of a rise to the game
        if (step.Move == Move.Walk) return step.Pos.Y - w.Entity.Pos.Y is > 0.02 and < 0.2;
        if (step.Move != Move.StepUp) return false;
        if (Clutter(step.Pos) > 0) return true;
        if (!w.Entity.OnGround && step.Pos.Y == (int)Math.Floor(w.Entity.Pos.Y + 0.05) + 1) return true;
        var prev = w.Path.Steps[index - 1].Pos;
        world.Clear();
        return (world.At(prev.X, prev.Y - 1, prev.Z) & Cell.Low) != 0;
    }

    /// <summary>Helps a person over a step they cannot jump: sets them on top of the block they were heading for.</summary>
    private void Hop(Walk w, WalkStep step, long now)
    {
        var e = w.Entity;
        Log($"#{e.EntityId} helped up onto {step.Pos} (they could not jump it)");
        e.TeleportToDouble(step.Pos.X + 0.5, step.Pos.Y + Clutter(step.Pos) + 0.02, step.Pos.Z + 0.5);
        w.LastPos = e.Pos.XYZ.Clone();
        w.LastMoveMs = now;
        w.IssuedFor = -1;
    }

    /// <summary>What the walker and the game each say about the blocks round a place, for a stuck report.</summary>
    private string Surroundings(int x, int z, int y)
    {
        world.Clear();
        var ba = api.World.BlockAccessor;
        var sb = new System.Text.StringBuilder();
        for (int dy = -1; dy <= 2; dy++)
        {
            var b = ba.GetBlock(new BlockPos(x, y + dy, z));
            sb.Append($"y{y + dy}: {b?.Code?.Path ?? "air"} [{world.At(x, y + dy, z)}]; ");
        }
        return sb.ToString();
    }

    private void Stuck(Walk w, WalkStep step)
    {
        var e = w.Entity;
        if (Debug)
        {
            var p = e.Pos;
            int px = (int)Math.Floor(p.X), py = (int)Math.Floor(p.Y + 0.05), pz = (int)Math.Floor(p.Z);
            Log($"#{e.EntityId} STUCK REPORT: at {p.X:0.00},{p.Y:0.00},{p.Z:0.00} (cell {px},{py},{pz}), onGround {e.OnGround}, heading for {step.Pos} ({step.Move}), step {w.Index}/{w.Path.Steps.Count - 1}");
            Log($"   route  {string.Join(" > ", w.Path.Steps.Skip(Math.Max(0, w.Index - 3)).Take(5).Select(s => $"{s.Pos} {s.Move}"))}");
            Log($"   here  {Surroundings(px, pz, py)}");
            Log($"   target {Surroundings(step.Pos.X, step.Pos.Z, step.Pos.Y)}");
            var near = api.World.GetEntitiesAround(p.XYZ, 1.5f, 2f, o => o != e);
            Log($"   body forward {e.Controls.Forward}, motion {p.Motion.X:0.000},{p.Motion.Z:0.000}, walled {e.CollidedHorizontally}, state {e.State}, near: {string.Join(", ", near.Select(o => o.Code?.Path))}");
        }
        w.LastMoveMs = api.World.ElapsedMilliseconds;
        w.LastPos = e.Pos.XYZ.Clone();

        if (w.Replans < MaxReplans)
        {
            w.Replans++;
            if (w.Replans > 1) w.Avoid.Add(step.Pos);   // second time: route around the step that fails
            var start = StartOf(e);
            if (start != null)
            {
                var path = Plan(start.Value, w.Goal, w.Reach, w.Avoid);
                if (path.Found)
                {
                    Log($"#{e.EntityId} stuck at {step.Pos}; replanned ({w.Replans}): {path.Steps.Count} steps");
                    w.Path = path; w.Index = 1; w.IssuedFor = -1;
                    return;
                }
            }
        }

        // Rescue: the nearest safe spot, never above where they were (so never onto a roof)
        var from = StartOf(e);
        BlockCoord? safe = from;
        if (safe == null)
        {
            int cx = (int)Math.Floor(e.Pos.X), cy = (int)Math.Floor(e.Pos.Y), cz = (int)Math.Floor(e.Pos.Z);
            world.Clear();
            for (int r = 1; r <= 3 && safe == null; r++)
                for (int ox = -r; ox <= r && safe == null; ox++)
                    for (int oz = -r; oz <= r && safe == null; oz++)
                        for (int oy = 0; oy >= -2 && safe == null; oy--)
                            if (Pathfinder.Standable(world, cx + ox, cy + oy, cz + oz, profile)) safe = new BlockCoord(cx + ox, cy + oy, cz + oz);
        }
        if (safe != null)
        {
            var s = safe.Value;
            e.TeleportToDouble(s.X + 0.5, s.Y, s.Z + 0.5);
            Log($"#{e.EntityId} rescued to {s} after getting stuck going to {w.Goal}");
            api.Logger.Notification("[VintageTowns] {0} got stuck going to {1} and was moved to {2}", e.GetName(), w.Goal, s);
        }
        Finish(w, false);
    }
}
