using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Crafting;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>Who guards a town, what is coming at it, and when a guard holds their ground (decision 608).</summary>
public static class GuardWork
{
    private const long SeenMs = 1000;
    private static readonly Dictionary<string, (long at, List<EntityTownsperson> who)> guards = new();
    private static readonly Dictionary<string, (long at, Entity? beast)> intruders = new();
    private static readonly Dictionary<string, long> givenUp = new();

    public static string? NameOf(Entity e) => e.Alive && e.Code?.Path is { } path ? Threats.NameOf(path) : null;

    public static bool Blade(ItemStack? s) => s?.Collectible?.Tool is EnumTool.Spear or EnumTool.Sword;

    /// <summary>A falx before a copper spear, and that before a stone one.</summary>
    public static int Worth(ItemStack? s) => !Blade(s) ? 0 : s!.Collectible.Tool == EnumTool.Sword ? 3 : s.Collectible.Code.Path.EndsWith("-copper") ? 2 : 1;

    public static bool Fit(EntityTownsperson e) =>
        e.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>() is not { } health || health.Health >= health.MaxHealth * 0.5f;

    public static bool Armed(EntityTownsperson e) => Blade(e.RightHandItemSlot?.Itemstack);

    /// <summary>The town's guards who are about and fit to fight, armed or not.</summary>
    public static List<EntityTownsperson> Guards(IWorldAccessor world, TownData town)
    {
        long now = world.ElapsedMilliseconds;
        if (guards.TryGetValue(town.Id, out var seen) && now - seen.at < SeenMs && now >= seen.at) return seen.who;
        var who = new List<EntityTownsperson>();
        foreach (var npc in town.Npcs.Where(n => n.Job == Jobs.Guard && !n.Away).OrderBy(n => n.Id, StringComparer.Ordinal))
            if (((IServerWorldAccessor)world).LoadedEntities.TryGetValue(npc.EntityId, out var e) && e is EntityTownsperson { Alive: true } tp && Fit(tp) && !Wounds.Laid(npc, world.Calendar.TotalDays))
                who.Add(tp);
        guards[town.Id] = (now, who);
        return who;
    }

    public static Entity[] Hostiles(IWorldAccessor world, Vec3d at, float range) =>
        world.GetEntitiesAround(at, range, 12, e => NameOf(e) != null);

    /// <summary>How much of a fight there is at this creature: it and whatever is beside it.</summary>
    public static int Against(IWorldAccessor world, Entity beast) =>
        Hostiles(world, beast.Pos.XYZ, 16).Sum(e => Guarding.Strength(NameOf(e)!));

    /// <summary>The nearest dangerous creature within the town's grounds, or null.</summary>
    public static Entity? Intruder(IWorldAccessor world, TownData town)
    {
        long now = world.ElapsedMilliseconds;
        if (intruders.TryGetValue(town.Id, out var seen) && now - seen.at < SeenMs && now >= seen.at && seen.beast?.Alive != false) return seen.beast;
        var centre = new Vec3d(town.Center.X + 0.5, town.Center.Y, town.Center.Z + 0.5);
        var beast = Hostiles(world, centre, SupplyLog.Edge(town) + Guarding.PastEdge)
            .OrderBy(e => e.Pos.SquareDistanceTo(centre.X, centre.Y, centre.Z)).FirstOrDefault();
        intruders[town.Id] = (now, beast);
        return beast;
    }

    /// <summary>Whether this guard is to be up now: it is their turn on watch, or something is in the town.</summary>
    public static bool Up(IWorldAccessor world, TownData town, NpcData npc)
    {
        if (npc.Job != Jobs.Guard) return false;
        var fit = Guards(world, town);
        if (!fit.Any(g => g.NpcId == npc.Id)) return false;
        return Guarding.OnWatch(fit.Select(g => g.NpcId), Guarding.Night(world.Calendar.TotalDays)) == npc.Id
            || Intruder(world, town) is { } beast && Guarding.CanTake(fit.Count(Armed), Against(world, beast));
    }

    /// <summary>Whether this is an armed, fit guard with no more in front of them than they and those beside them can take.</summary>
    public static bool Stands(IWorldAccessor world, TownData town, EntityTownsperson tp)
    {
        if (town.Npcs.FirstOrDefault(n => n.Id == tp.NpcId) is not { Job: Jobs.Guard } || !Fit(tp) || !Armed(tp)) return false;
        var beast = Hostiles(world, tp.Pos.XYZ, 18).OrderBy(e => e.Pos.SquareDistanceTo(tp.Pos.X, tp.Pos.Y, tp.Pos.Z)).FirstOrDefault();
        if (beast == null) return false;
        int beside = Guards(world, town).Count(g => Armed(g) && g.Pos.DistanceTo(beast.Pos.XYZ) <= 24);
        return Guarding.CanTake(Math.Max(1, beside), Against(world, beast));
    }

    private static string Key(TownData town, TownFind danger) => $"{town.Id}:{danger.Kind}:{danger.Pos.X},{danger.Pos.Z}";

    public static void GiveUp(IWorldAccessor world, TownData town, TownFind danger, long ms) =>
        givenUp[Key(town, danger)] = world.ElapsedMilliseconds + ms;

    public static TownFind? Marked(IWorldAccessor world, TownData town) => Guarding.Danger(town, world.Calendar.TotalDays,
        Guards(world, town).Count(Armed), t => givenUp.TryGetValue(Key(town, t), out long until) && until > world.ElapsedMilliseconds);

    /// <summary>A guard with nothing to fight with has a spear made.</summary>
    public static void EnsureOrder(IWorldAccessor world, TownData town, CraftOrders orders)
    {
        if (!Guards(world, town).Any(g => !Armed(g)) || HunterWork.Stored(world, town, Blade) > 0) return;
        if (!orders.For(town).Any(o => o.RecipeId == "spear")) orders.Add(town, "spear", 1);
    }
}
