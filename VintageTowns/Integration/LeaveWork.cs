using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// People giving up on a starving town while it is awake (decision 725): they take a few days' food and what is by their bed,
/// and are seen to walk out, toward a town that will have them or a camp.
/// </summary>
public class LeaveWork
{
    private const int Gone = 64, LongestMs = 3 * 60_000, Told = 120;
    private const float Pace = 0.012f;

    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    private readonly Random rng = new();
    private readonly Dictionary<long, (EntityTownsperson who, TownData town, long since)> walking = new();

    public LeaveWork(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        this.api = api;
        this.mod = mod;
        api.Event.RegisterGameTickListener(_ => Tick(), 2_000);
    }

    /// <summary>Their body is still on the way out, though the town no longer counts them.</summary>
    public bool Walking(long entityId) => walking.ContainsKey(entityId);

    /// <summary>Once a morning, for a town that is awake.</summary>
    public void Morning(TownData town, int day)
    {
        var (left, died) = SleepDecline.Awake(town, day, rng, town.FoodDaysNow);
        foreach (var dead in died)
        {
            api.Logger.Notification("[VintageTowns] {0}: {1} died of hunger", town.Name, Couples.FullName(dead));
            mod.Reservations.ReleaseAll(dead.Id);
            if (mod.Config.PlannerAssignsJobs) Morale.Grieve(town, dead.Name, api.World.Calendar.TotalDays);
            if (Body(town, dead) is { } body) { body.PastHelp = true; body.Die(); }
        }
        foreach (var gone in left) Depart(town, gone);
    }

    private EntityTownsperson? Body(TownData town, NpcData npc) =>
        api.World.LoadedEntities.Values.OfType<EntityTownsperson>().FirstOrDefault(e => e.Alive && e.TownId == town.Id && e.NpcId == npc.Id);

    /// <summary>The nearest town within a walk that has a spare bed and food to spare.</summary>
    public static TownData? Nearby(VintageTownsModSystem mod, TownData from)
    {
        long walk = mod.Config.LeaverWalk;
        long Away(TownData t) => (long)(t.Center.X - from.Center.X) * (t.Center.X - from.Center.X) + (long)(t.Center.Z - from.Center.Z) * (t.Center.Z - from.Center.Z);
        return mod.Towns.Towns.Where(t => t != from && t.Fallen == 0 && t.Npcs.Count > 0 && Away(t) <= walk * walk && t.FoodDaysNow >= Births.FoodDaysWanted
                && t.Beds.Any(b => !Households.Reserved(t, b) && !t.Npcs.Any(n => n.HasBed && n.Bed.Equals(b))))
            .OrderBy(Away).FirstOrDefault();
    }

    private void Depart(TownData town, NpcData npc)
    {
        var body = Body(town, npc);
        double today = api.World.Calendar.TotalDays;
        mod.Reservations.ReleaseAll(npc.Id);
        foreach (var player in api.World.AllOnlinePlayers.OfType<IServerPlayer>())
            if (player.Entity?.Pos is { } p && Math.Abs(p.X - town.Center.X) < Told && Math.Abs(p.Z - town.Center.Z) < Told)
                player.SendMessage(GlobalConstants.GeneralChatGroup, $"{Couples.FullName(npc)} has given up on {town.Name} and is leaving.", EnumChatType.Notification);

        // A guest goes back to the camp they came from
        if (npc.Guest != "" && mod.Towns.Towns.FirstOrDefault(t => t.Id == npc.Guest) is { Outcasts: { } own } home)
        {
            CampLife.Return(town, home, npc);
            api.Logger.Notification("[VintageTowns] {0}: {1} went back to the camp", town.Name, Couples.FullName(npc));
            WalkOut(town, body, own.X, own.Z);
            return;
        }

        double carried = TownFood.TakeFor(api.World, town, 3 * mod.Config.SatietyPerDay) / Math.Max(1, mod.Config.SatietyPerDay);
        if (npc.HasOwnChest)
        {
            Empty(npc.OwnChest, body);
            if (!town.Owned.Contains(npc.OwnChest)) town.Owned.Add(npc.OwnChest);
            if (!town.Storage.Contains(npc.OwnChest)) town.Storage.Add(npc.OwnChest);
        }
        npc.HasOwnChest = npc.HasBed = npc.HasHome = false;

        if (Nearby(mod, town) is not { } to)
        {
            Leavers.Join(town, npc, foodDays: carried);
            api.Logger.Notification("[VintageTowns] {0}: {1} left, with nowhere near to go", town.Name, Couples.FullName(npc));
            if (town.Outcasts is { } camp) WalkOut(town, body, camp.X, camp.Z);
            return;
        }
        npc.PartnerId = to.Npcs.Any(n => n.Id == npc.PartnerId) ? npc.PartnerId : "";
        npc.Job = Jobs.None;
        npc.DaysShort = 0;
        to.Npcs.Add(npc);
        TownRegistry.AssignBeds(to);
        TownRegistry.Record(to, today, $"{npc.Name} came from {town.Name} and stayed.", lasting: true);
        api.Logger.Notification("[VintageTowns] {0}: {1} left for {2}", town.Name, Couples.FullName(npc), to.Name);
        WalkOut(town, body, to.Center.X, to.Center.Z);
        if (to.Sleep is { } there) there.Joined.Add(npc.Id);
        else if (mod.Spawner is { } spawner)
        {
            var ground = new BlockPos(to.Center.X, to.Center.Y, to.Center.Z);
            var at = npc.HasBed ? new Vec3d(npc.Bed.X + 0.5, npc.Bed.Y + 1, npc.Bed.Z + 0.5)
                : new Vec3d(ground.X + 0.5, api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1, ground.Z + 0.5);
            spawner.Spawn(to, npc, at);
        }
    }

    /// <summary>What was in the chest by their bed goes with them, as far as they can carry it.</summary>
    private void Empty(BlockCoord chest, EntityTownsperson? body)
    {
        if (body?.Carry == null || TownStorage.Inventory(api.World, chest) is not { } inventory) return;
        foreach (var slot in inventory.Where(s => !s.Empty))
            if (body.Carry.FirstOrDefault(s => s.Empty) is { } hand && slot.TryPutInto(api.World, hand, slot.StackSize) > 0) slot.MarkDirty();
        body.SaveCarry();
    }

    /// <summary>Sends the body off toward where they are going; it is taken away once well out of town.</summary>
    private void WalkOut(TownData town, EntityTownsperson? body, int toX, int toZ)
    {
        if (body == null) return;
        double dx = toX - town.Center.X, dz = toZ - town.Center.Z, far = Math.Max(1, Math.Sqrt(dx * dx + dz * dz));
        body.Activity = "leaving for good";
        walking[body.EntityId] = (body, town, api.World.ElapsedMilliseconds);
        foreach (int out_ in new[] { 80, 56, 32 })
        {
            var ground = new BlockPos((int)(town.Center.X + dx / far * out_), town.Center.Y, (int)(town.Center.Z + dz / far * out_));
            var goal = new BlockCoord(ground.X, api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1, ground.Z);
            long id = body.EntityId;
            if (mod.Walkers?.Start(body, goal, 4, (float)(Pace * mod.Config.WalkSpeedFactor), () => Take(id), () => Take(id), out _, exclusive: true) == true) return;
        }
        Take(body.EntityId);
    }

    private void Take(long id)
    {
        if (!walking.Remove(id, out var leaver)) return;
        mod.Walkers?.Cancel(leaver.who);
        api.World.DespawnEntity(leaver.who, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
    }

    private void Tick()
    {
        foreach (var (id, (who, town, since)) in walking.ToList())
        {
            if (!who.Alive) { walking.Remove(id); continue; }
            double dx = who.Pos.X - town.Center.X, dz = who.Pos.Z - town.Center.Z;
            if (dx * dx + dz * dz > Gone * Gone || api.World.ElapsedMilliseconds - since > LongestMs) Take(id);
        }
    }
}
