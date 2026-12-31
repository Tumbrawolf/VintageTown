using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Vintagestory.API.Common.Entities;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Walking;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;
using VintageTowns.Integration.Walking;

namespace VintageTowns.Integration;

/// <summary>
/// Gets back someone who cannot walk home (decision 592): they dig their own way out; failing that they build one from the
/// cheap blocks they carry; failing that they are set on the nearest surface; and last of all sent home, which is logged.
/// </summary>
public class RescueWork
{
    private const int LookEveryMs = 30_000, TickMs = 500, DigSoftMs = 1500, DigHardMs = 3000, MostMs = 600_000, AgainMs = 900_000;
    private const int SurfaceRadius = 48;

    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    private readonly WalkProfile profile = new();

    /// <summary>People a walk found no way for, and how many looks running they could not get home.</summary>
    private readonly Dictionary<long, (EntityTownsperson person, int looks)> suspects = new();
    private readonly Dictionary<long, Rescue> under = new();
    private readonly Dictionary<long, long> rescuedAt = new();

    private class Rescue
    {
        public EntityTownsperson Person = null!;
        public TownData Town = null!;
        public List<OutStep> Steps = new();
        public int Index;
        public bool Building, Replanned;
        public long NextMs, StartedMs;
        public bool Waited;
        public AiTaskManager? Tasks;
        public Vintagestory.API.Common.ActionBoolReturn<IAiTask>? Veto;
    }

    private sealed class Ground : IDigWorld
    {
        private readonly GameWalkWorld walk;
        private readonly IBlockAccessor ba;
        private readonly bool pick;
        /// <summary>Set when a search ran into land that is not loaded, so what it found proves nothing.</summary>
        public bool Unseen;

        public Ground(ICoreServerAPI api, GameIds ids, bool pick)
        {
            ba = api.World.BlockAccessor;
            walk = new GameWalkWorld(ba, ids);
            this.pick = pick;
        }

        public Cell At(int x, int y, int z)
        {
            var c = walk.At(x, y, z);
            if ((c & Cell.Unloaded) != 0) Unseen = true;
            return c;
        }

        public void Changed() => walk.Clear();

        public bool CanDig(int x, int y, int z)
        {
            var pos = new BlockPos(x, y, z);
            var block = ba.GetBlock(pos);
            string path = block.Code?.Path ?? "";
            // Natural ground only, rock and ore only with a pick, and nothing built resting on it
            if (!(MineWork.Ground(path) || path.StartsWith("leaves"))) return false;
            if (!pick && (path.StartsWith("rock-") || path.StartsWith("ore-") || path.StartsWith("crackedrock-"))) return false;
            if (ba.GetBlock(pos.UpCopy()).EntityClass != null) return false;
            foreach (var face in BlockFacing.ALLFACES)
                if (ba.GetBlock(pos.AddCopy(face), BlockLayersAccess.Fluid).Id != 0) return false;
            return true;
        }

        public bool CanPlace(int x, int y, int z)
        {
            var pos = new BlockPos(x, y, z);
            return ba.GetBlock(pos).Replaceable >= 6000 && ba.GetBlock(pos, BlockLayersAccess.Fluid).Id == 0;
        }
    }

    public RescueWork(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        this.api = api;
        this.mod = mod;
        api.Event.RegisterGameTickListener(_ => Look(), LookEveryMs);
        api.Event.RegisterGameTickListener(_ => Tick(), TickMs);
    }

    /// <summary>A walk found no way there at all: worth seeing whether they can still get home.</summary>
    public void Suspect(EntityTownsperson person)
    {
        if (!suspects.ContainsKey(person.EntityId) && !under.ContainsKey(person.EntityId)) suspects[person.EntityId] = (person, 0);
    }

    private static bool IsPick(ItemStack? s) => TownCrafting.IsTool(s, "pickaxe");

    /// <summary>Cheap enough to leave in the ground: earth first, then gravel and stone.</summary>
    private static int BuildRank(ItemStack? stack)
    {
        if (stack?.Block?.Code?.Path is not { } path) return -1;
        return path.StartsWith("soil-") ? 0 : path.StartsWith("packeddirt") ? 1 : path.StartsWith("cobblestone-") ? 2
            : path.StartsWith("rock-") ? 3 : path.StartsWith("gravel-") ? 4 : -1;
    }

    private static int Blocks(EntityTownsperson who) => who.Carry?.Where(s => BuildRank(s.Itemstack) >= 0).Sum(s => s.StackSize) ?? 0;

    private bool Pick(EntityTownsperson who) => who.Carry?.Any(s => IsPick(s.Itemstack)) == true || IsPick(who.RightHandItemSlot?.Itemstack);

    private TownData? TownOf(EntityTownsperson who) => mod.Towns?.Towns.FirstOrDefault(t => t.Id == who.TownId);

    /// <summary>Somewhere to stand by the town square; with <paramref name="linked"/>, one the stores can be walked to from.</summary>
    private BlockCoord? Home(TownData town, Ground ground, bool linked = false)
    {
        var c = town.Center;
        for (int r = 0; r <= 10; r++)
            for (int x = -r; x <= r; x++)
                for (int z = -r; z <= r; z++)
                    if (System.Math.Max(System.Math.Abs(x), System.Math.Abs(z)) == r)
                        foreach (int dy in new[] { 0, 1, -1, 2, -2, 3, -3, 4, -4 })
                        {
                            var spot = new BlockCoord(c.X + x, c.Y + dy, c.Z + z);
                            if (!Pathfinder.Standable(ground, spot.X, spot.Y, spot.Z, profile)) continue;
                            if (linked && town.Storage.Count > 0 && !town.Storage.Take(3).Any(s => Pathfinder.Find(ground, spot, s, profile, 2).Found)) continue;
                            return spot;
                        }
        return null;
    }

    /// <summary>True or false when it can be told whether there is a walk from here to the town; null when it cannot.</summary>
    private bool? CanGetHome(TownData town, BlockCoord from, Ground ground)
    {
        ground.Unseen = false;
        if (Home(town, ground) is not { } home) return null;
        var goals = new List<(BlockCoord at, int reach)> { (home, 3) };
        goals.AddRange(town.Storage.OrderBy(s => s.DistanceSq(from.X, from.Y, from.Z)).Take(2).Select(s => (s, 2)));
        foreach (var (at, reach) in goals)
        {
            var path = Pathfinder.Find(ground, from, at, profile, reach);
            if (path.Found) return true;
            if (path.Why != "no way there") return null;
        }
        return ground.Unseen ? null : false;
    }

    private void Look()
    {
        foreach (var (id, (who, looks)) in suspects.ToList())
        {
            if (!who.Alive || who.MountedOn != null || TownOf(who) is not { } town || mod.Walkers?.StartOf(who) is not { } at) { suspects.Remove(id); continue; }
            var ground = new Ground(api, mod.GameIds!, Pick(who));
            var home = CanGetHome(town, at, ground);
            if (home != false) { suspects.Remove(id); continue; }
            if (looks == 0) { suspects[id] = (who, 1); continue; }   // a moment may be all it was
            suspects.Remove(id);
            Begin(who, town, at);
        }
    }

    private void Begin(EntityTownsperson who, TownData town, BlockCoord at)
    {
        long now = api.World.ElapsedMilliseconds;
        var rescue = new Rescue { Person = who, Town = town, StartedMs = now };
        // Stuck again not long after the last time: digging did not serve them
        bool again = rescuedAt.TryGetValue(who.EntityId, out long then) && now - then < AgainMs;
        rescuedAt[who.EntityId] = now;
        api.Logger.Notification("[VintageTowns] {0} is shut in at {1} and cannot get home", who.GetName(), at);
        if (again) { SendHome(rescue, "stuck again soon after a rescue"); return; }
        if (!Plan(rescue, at)) { Surface(rescue); return; }
        Hold(rescue);
        under[who.EntityId] = rescue;
    }

    /// <summary>A way out by digging alone, or else with what they can build from.</summary>
    private bool Plan(Rescue r, BlockCoord from)
    {
        var who = r.Person;
        var ground = new Ground(api, mod.GameIds!, Pick(who));
        bool Out(BlockCoord c) => CanGetHome(r.Town, c, ground) == true;
        int level = api.World.BlockAccessor.GetTerrainMapheightAt(new BlockPos(from.X, from.Y, from.Z)) + 1;
        var steps = WayOut.Plan(ground, from, 0, Out, level, profile);
        r.Building = steps == null;
        if (steps == null && Blocks(who) > 0) steps = WayOut.Plan(ground, from, Blocks(who), Out, level, profile);
        if (steps == null) return false;
        r.Steps = steps;
        r.Index = 0;
        api.Logger.Notification("[VintageTowns] {0} will {1} a way out: {2} step(s), {3} block(s) to break, {4} to place",
            who.GetName(), r.Building ? "build" : "dig", steps.Count, steps.Sum(s => s.Dig.Count), steps.Count(s => s.Place != null));
        return true;
    }

    private void Hold(Rescue r)
    {
        mod.Walkers?.Cancel(r.Person);
        var tasks = r.Person.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager;
        if (tasks == null) return;
        r.Tasks = tasks;
        r.Veto = _ => false;
        tasks.OnShouldExecuteTask += r.Veto;
        tasks.StopTasks();
    }

    private void Release(Rescue r)
    {
        if (r.Tasks != null && r.Veto != null) r.Tasks.OnShouldExecuteTask -= r.Veto;
        under.Remove(r.Person.EntityId);
    }

    private void Tick()
    {
        if (under.Count == 0) return;
        foreach (var r in under.Values.ToList())
        {
            var who = r.Person;
            if (!who.Alive) { Release(r); continue; }
            long now = api.World.ElapsedMilliseconds;
            if (now < r.NextMs) continue;
            try { Advance(r, now); }
            catch (System.Exception e)
            {
                api.Logger.Warning("[VintageTowns] rescuing {0} failed: {1}", who.GetName(), e.Message);
                Release(r);
                Surface(r);
            }
        }
    }

    private void Advance(Rescue r, long now)
    {
        var who = r.Person;
        var ba = api.World.BlockAccessor;
        if (now - r.StartedMs > MostMs) { Release(r); Surface(r); return; }
        if (r.Index >= r.Steps.Count)
        {
            Release(r);
            api.Logger.Notification("[VintageTowns] {0} {1} their way out", who.GetName(), r.Building ? "built" : "dug");
            TownRegistry.Record(r.Town, api.World.Calendar.TotalDays, $"{who.GetName()} was shut in and {(r.Building ? "built" : "dug")} a way out.");
            return;
        }
        var step = r.Steps[r.Index];
        var ground = new Ground(api, mod.GameIds!, Pick(who));

        foreach (var cell in step.Dig)
        {
            var pos = new BlockPos(cell.X, cell.Y, cell.Z);
            var block = ba.GetBlock(pos);
            if (block.Id == 0 || block.CollisionBoxes is not { Length: > 0 }) continue;
            if (!ground.CanDig(cell.X, cell.Y, cell.Z)) { Again(r); return; }
            // The time it takes comes first, then the block
            if (!r.Waited) { r.Waited = true; r.NextMs = now + (block.BlockMaterial == EnumBlockMaterial.Stone ? DigHardMs : DigSoftMs); who.Activity = "digging a way out"; return; }
            r.Waited = false;
            var drops = block.GetDrops(api.World, pos, null) ?? System.Array.Empty<ItemStack>();
            ba.SetBlock(0, pos);
            if (who.Carry != null) foreach (var drop in drops) TownStorage.GiveOrDrop(api.World, who.Carry, drop, who.Pos.XYZ);
            who.SaveCarry();
            r.NextMs = now + TickMs;
            return;
        }

        if (step.Place is { } put)
        {
            var pos = new BlockPos(put.X, put.Y, put.Z);
            if (ground.CanPlace(put.X, put.Y, put.Z))
            {
                var slot = who.Carry?.Where(s => BuildRank(s.Itemstack) >= 0).OrderBy(s => BuildRank(s.Itemstack)).FirstOrDefault();
                if (slot == null) { Again(r); return; }
                ba.SetBlock(slot.Itemstack!.Block.BlockId, pos);
                slot.TakeOut(1);
                slot.MarkDirty();
                who.SaveCarry();
                who.Activity = "building a way out";
            }
        }

        who.TeleportToDouble(step.Pos.X + 0.5, step.Pos.Y, step.Pos.Z + 0.5);
        who.Pos.Motion.Set(0, 0, 0);
        r.Index++;
        r.NextMs = now + 2 * TickMs;
    }

    /// <summary>The ground was not as planned: look again from where they are, once, then give up on digging.</summary>
    private void Again(Rescue r)
    {
        if (!r.Replanned && mod.Walkers?.StartOf(r.Person) is { } at && Plan(r, at)) { r.Replanned = true; r.Waited = false; return; }
        Release(r);
        Surface(r);
    }

    /// <summary>Set on the nearest ground open to the sky that the town can be walked to from.</summary>
    private void Surface(Rescue r)
    {
        var who = r.Person;
        var ba = api.World.BlockAccessor;
        var ground = new Ground(api, mod.GameIds!, Pick(who));
        int cx = (int)System.Math.Floor(who.Pos.X), cz = (int)System.Math.Floor(who.Pos.Z), tried = 0;
        for (int d = 0; d <= SurfaceRadius && tried < 24; d += 2)
            for (int x = -d; x <= d && tried < 24; x += 2)
                for (int z = -d; z <= d && tried < 24; z += 2)
                {
                    if (System.Math.Max(System.Math.Abs(x), System.Math.Abs(z)) != d) continue;
                    var column = new BlockPos(cx + x, 1, cz + z);
                    if (ba.GetChunkAtBlockPos(column) == null) continue;
                    var spot = new BlockCoord(cx + x, ba.GetRainMapHeightAt(column) + 1, cz + z);
                    if (!Pathfinder.Standable(ground, spot.X, spot.Y, spot.Z, profile)) continue;
                    tried++;
                    if (CanGetHome(r.Town, spot, ground) != true) continue;
                    who.TeleportToDouble(spot.X + 0.5, spot.Y, spot.Z + 0.5);
                    api.Logger.Notification("[VintageTowns] {0} could not get out and was set on the surface at {1}", who.GetName(), spot);
                    TownRegistry.Record(r.Town, api.World.Calendar.TotalDays, $"{who.GetName()} could not get out and was brought up to the surface.");
                    return;
                }
        SendHome(r, "no surface nearby leads home");
    }

    private void SendHome(Rescue r, string why)
    {
        var who = r.Person;
        var from = who.Pos.AsBlockPos;
        var ground = new Ground(api, mod.GameIds!, false);
        if ((Home(r.Town, ground, true) ?? Home(r.Town, ground)) is not { } home)
        {
            api.Logger.Warning("[VintageTowns] {0} is shut in at {1} and there is nowhere at home to send them ({2})", who.GetName(), from, why);
            return;
        }
        who.TeleportToDouble(home.X + 0.5, home.Y, home.Z + 0.5);
        api.Logger.Warning("[VintageTowns] {0} was sent home from {1}: {2}", who.GetName(), from, why);
        TownRegistry.Record(r.Town, api.World.Calendar.TotalDays, $"{who.GetName()} was stuck at {from} and had to be sent home: {why}.");
    }
}
