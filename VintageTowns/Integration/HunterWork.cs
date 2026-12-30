using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Finding game and taking what a carcass gives (decision 512). The game only butchers for a player, so the drops are read from the
/// animal's own definition.
/// </summary>
public static class HunterWork
{
    private static readonly Dictionary<string, long> givenUp = new();
    private static readonly Dictionary<string, (long at, List<NpcData> who)> parties = new();

    private static string Key(TownData town, TownFind danger) => $"{town.Id}:{danger.Kind}:{danger.Pos.X},{danger.Pos.Z}";

    public static void GiveUp(IWorldAccessor world, TownData town, TownFind danger, long ms)
    {
        givenUp[Key(town, danger)] = world.ElapsedMilliseconds + ms;
        parties.Remove(town.Id);
    }

    public static TownFind? Danger(IWorldAccessor world, TownData town) => Hunting.Danger(town, world.Calendar.TotalDays,
        t => givenUp.TryGetValue(Key(town, t), out long until) && until > world.ElapsedMilliseconds);

    public static EntityTownsperson? Person(IWorldAccessor world, TownData town, string npcId) =>
        ((Vintagestory.API.Server.IServerWorldAccessor)world).LoadedEntities.Values.OfType<EntityTownsperson>().FirstOrDefault(e => e.TownId == town.Id && e.NpcId == npcId && e.Alive);

    /// <summary>
    /// Who is out after a danger now; empty when there is none to deal with. Someone hurt, away or without a spear to be had is
    /// not fit to go, so a party that is losing breaks up and runs.
    /// </summary>
    public static List<NpcData> Party(IWorldAccessor world, TownData town)
    {
        long now = world.ElapsedMilliseconds;
        if (parties.TryGetValue(town.Id, out var seen) && now - seen.at < 1000 && now >= seen.at) return seen.who;
        var who = new List<NpcData>();
        double hour = world.Calendar.HourOfDay;
        if (hour >= Hunting.FromHour && hour < Hunting.ToHour && Danger(world, town) != null)
        {
            who = Hunting.Party(town, n => !n.Away && !Morale.IsOff(n, (int)world.Calendar.TotalDays, town.Rallying)
               
                && Person(world, town, n.Id) is { } e && Healthy(e));
            // A spear for each of them, in hand or in storage
            int lacking = who.Count(n => Person(world, town, n.Id) is { } e && !TownCrafting.IsTool(e.RightHandItemSlot?.Itemstack, "spear"));
            int stored = town.Storage.Sum(at => TownStorage.Inventory(world, at)?.Count(s => TownCrafting.IsTool(s.Itemstack, "spear")) ?? 0);
            if (lacking > stored) who = new List<NpcData>();
        }
        parties[town.Id] = (now, who);
        return who;
    }

    private static bool Healthy(EntityTownsperson e) =>
        e.GetBehavior<EntityBehaviorHealth>() is not { } health || health.Health >= health.MaxHealth * 0.6f;

    private static bool Harvested(Entity e) => e.WatchedAttributes.GetBool("harvested", false);

    /// <summary>A carcass near this spot that nobody has butchered.</summary>
    public static Entity? Carcass(IWorldAccessor world, Vec3d from, System.Func<Entity, bool> allowed) =>
        world.GetEntitiesAround(from, 48, 12, e => !e.Alive && e.Code?.Path is { } p && (Hunting.IsPrey(p) || Hunting.PairCanTake(Threats.NameOf(p))) && !Harvested(e))
            .Where(allowed).OrderBy(e => e.Pos.SquareDistanceTo(from.X, from.Y, from.Z)).FirstOrDefault();

    /// <summary>The nearest animal the town may take: wild, grown, not on claimed land, and not the last pair of its kind.</summary>
    public static Entity? Prey(IWorldAccessor world, TownData town, Vec3d from, System.Func<Entity, bool> allowed)
    {
        var centre = new Vec3d(town.Center.X + 0.5, town.Center.Y, town.Center.Z + 0.5);
        var about = world.GetEntitiesAround(centre, Hunting.Range + Hunting.PairRange, 40,
            e => e.Alive && e.Code?.Path is { } p && Hunting.IsPrey(p) && !Hunting.IsYoung(p));
        return about
            .Where(e => e.WatchedAttributes.GetInt("generation", 0) == 0 && e.Pos.HorDistanceTo(centre) <= Hunting.Range && allowed(e))
            .Where(e => world.Claims.Get(e.Pos.AsBlockPos)?.Length is not > 0)
            .Where(e => Hunting.LeavesAPair(about.Where(o => o != e && Hunting.Kind(o.Code.Path) == Hunting.Kind(e.Code.Path)
                && o.Pos.HorDistanceTo(e.Pos.XYZ) <= Hunting.PairRange).Select(o => o.Code.Path)))
            .OrderBy(e => e.Pos.SquareDistanceTo(from.X, from.Y, from.Z)).FirstOrDefault();
    }

    /// <summary>Nothing solid between the two, so a spear would get there.</summary>
    public static bool InSight(IBlockAccessor ba, Vec3d from, Vec3d to)
    {
        double length = from.DistanceTo(to);
        var p = new BlockPos(0, 0, 0);
        for (double d = 0.5; d < length; d += 0.5)
        {
            double t = d / length;
            p.Set((int)Math.Floor(from.X + (to.X - from.X) * t), (int)Math.Floor(from.Y + (to.Y - from.Y) * t), (int)Math.Floor(from.Z + (to.Z - from.Z) * t));
            var b = ba.GetBlock(p);
            if (b.CollisionBoxes is { Length: > 0 } && b.BlockMaterial is not (EnumBlockMaterial.Plant or EnumBlockMaterial.Leaves) && b.Replaceable < 6000) return false;
        }
        return true;
    }

    /// <summary>Everything the carcass gives, and it is then spent.</summary>
    public static List<ItemStack> Butcher(IWorldAccessor world, Entity carcass)
    {
        var got = new List<ItemStack>();
        var harvest = carcass.Properties.Server?.BehaviorsAsJsonObj?.FirstOrDefault(b => b["code"].AsString("") == "harvestable");
        var drops = harvest?["drops"].AsObject<BlockDropItemStack[]>(null!, carcass.Code.Domain);
        float weight = carcass.WatchedAttributes.GetFloat("animalWeight", 1f);
        foreach (var drop in drops ?? Array.Empty<BlockDropItemStack>())
        {
            if (drop.Tool != null || !drop.Resolve(world, "VintageTowns hunter", carcass.Code)) continue;
            if (drop.GetNextItemStack(weight) is { StackSize: > 0 } stack) got.Add(stack);
            if (drop.LastDrop) break;
        }
        carcass.WatchedAttributes.SetBool("harvested", true);
        carcass.WatchedAttributes.SetBool("dropsgenerated", true);
        carcass.GetBehavior<EntityBehaviorDeadDecay>()?.DecayNow();
        return got;
    }
}
