using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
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
    private const int TickMs = 50;
    private const double ArriveXz = 0.6, ArriveY = 0.9;
    private const double ClimbPerTick = 0.11;
    private const int StuckMs = 3500, MaxReplans = 2;

    private readonly ICoreServerAPI api;
    private readonly GameWalkWorld world;
    private readonly Dictionary<long, Walk> active = new();
    private readonly WalkProfile profile = new();

    /// <summary>Log each plan, replan and rescue to the server log.</summary>
    public bool Debug;
    public int Active => active.Count;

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
        return Pathfinder.Find(world, from, goal, profile, reach, avoid);
    }

    public bool Standable(int x, int y, int z) { world.Clear(); return Pathfinder.Standable(world, x, y, z, profile); }

    public bool IsWalking(Entity e) => active.ContainsKey(e.EntityId);

    public BlockCoord? StartOf(Entity e)
    {
        var p = e.Pos;
        int x = (int)Math.Floor(p.X), z = (int)Math.Floor(p.Z), y = (int)Math.Floor(p.Y + 0.05);
        world.Clear();
        foreach (int dy in new[] { 0, -1, 1 })
            if (Pathfinder.Standable(world, x, y + dy, z, profile)) return new BlockCoord(x, y + dy, z);
        return null;
    }

    /// <summary>Begins a walk. Returns false (and calls nothing) if no route exists at all.</summary>
    public bool Start(EntityAgent entity, BlockCoord goal, int reach, float speed, Action? reached, Action? failed, out string why, bool exclusive = false)
    {
        Cancel(entity);
        why = "";
        var start = StartOf(entity);
        if (start == null) { why = "not standing anywhere a route can start from"; return false; }
        var path = Plan(start.Value, goal, reach);
        if (!path.Found) { why = path.Why; Log($"#{entity.EntityId} no route to {goal}: {path.Why}"); return false; }
        active[entity.EntityId] = new Walk
        {
            Entity = entity, Goal = goal, Reach = reach, Speed = speed, Path = path, OnReached = reached, OnFailed = failed,
            LastPos = entity.Pos.XYZ.Clone(), LastMoveMs = api.World.ElapsedMilliseconds, Started = api.World.ElapsedMilliseconds,
        };
        if (exclusive) Hold(active[entity.EntityId]);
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
        if (w.WalkAnims != null) return;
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

    private static void Release(Walk w)
    {
        StopWalkAnim(w);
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
        if (ok) w.OnReached?.Invoke(); else w.OnFailed?.Invoke();
    }

    private void Step(Walk w)
    {
        var e = w.Entity;
        var pos = e.Pos;
        long now = api.World.ElapsedMilliseconds;

        if (w.Index >= w.Path.Steps.Count) { Finish(w, true); return; }
        var step = w.Path.Steps[w.Index];
        double tx = step.Pos.X + 0.5, tz = step.Pos.Z + 0.5, ty = step.Pos.Y;
        double dx = tx - pos.X, dz = tz - pos.Z, dy = ty - pos.Y;
        double flat = Math.Sqrt(dx * dx + dz * dz);

        // Progress: moving at all?
        if (pos.XYZ.DistanceTo(w.LastPos) > 0.12) { w.LastPos = pos.XYZ.Clone(); w.LastMoveMs = now; }
        else if (now - w.LastMoveMs > StuckMs) { Stuck(w, step); return; }

        // Arrived at this step
        bool last = w.Index == w.Path.Steps.Count - 1;
        double tol = step.Move == Move.Climb ? 0.35 : ArriveXz;
        if (flat < tol && Math.Abs(dy) < ArriveY)
        {
            w.Index++;
            w.IssuedFor = -1;
            w.LastMoveMs = now;
            if (w.Index >= w.Path.Steps.Count) { Finish(w, true); return; }
            step = w.Path.Steps[w.Index];
            tx = step.Pos.X + 0.5; tz = step.Pos.Z + 0.5; ty = step.Pos.Y;
        }

        OpenAndCloseDoors(w);

        if (step.Move == Move.Climb) { StopWalkAnim(w); Climb(w, tx, ty, tz); return; }
        StartWalkAnim(w);
        if (e.Controls.IsClimbing) e.Controls.IsClimbing = false;   // off the ladder: stop the climbing pose

        if (w.IssuedFor != w.Index)
        {
            w.IssuedFor = w.Index;
            var traverser = e.GetBehavior<EntityBehaviorTaskAI>()?.PathTraverser;
            if (traverser == null) { Finish(w, false); return; }
            traverser.WalkTowards(new Vec3d(tx, ty, tz), w.Speed, 0.15f, () => { }, () => { }, EnumAICreatureType.Humanoid);
        }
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
        return b != null && (path.StartsWith("door-") || path.Contains("fencegate")) && !path.Contains("crude");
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

    /// <summary>Sets a door open or shut with the door's own block-entity behaviour (the way the game does it for a player).</summary>
    private void SetDoor(BlockPos bp, bool open)
    {
        var d = DoorAt(bp);
        if (d == null) { Log($"no door behaviour at {bp}"); return; }
        if (d.Opened == open) return;
        try { d.ToggleDoorState(null!, open); Log($"door at {bp}: now {(d.Opened ? "open" : "closed")}"); }
        catch (Exception e) { api.Logger.Warning("[VintageTowns walk] could not move door at {0}: {1}", bp, e.Message); }
    }

    // ---- Stuck: retry, reroute, rescue (decision 315)

    private void Stuck(Walk w, WalkStep step)
    {
        var e = w.Entity;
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
