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
            int lacking = who.Count(n => Person(world, town, n.Id) is { } e && !TownCrafting.IsTool(e.RightHandItemSlot?.Itemstack, "weapon"));
            int stored = town.Storage.Sum(at => TownStorage.Inventory(world, at)?.Count(s => TownCrafting.IsTool(s.Itemstack, "weapon")) ?? 0);
            if (lacking > stored) who = new List<NpcData>();
        }
        parties[town.Id] = (now, who);
        return who;
    }

    private static bool Healthy(EntityTownsperson e) =>
        e.GetBehavior<EntityBehaviorHealth>() is not { } health || health.Health >= health.MaxHealth * 0.6f;

    private static bool Harvested(Entity e) => e.WatchedAttributes.GetBool("harvested", false);

    public static bool IsArrow(ItemStack? s) => s?.Collectible?.Code?.Path.StartsWith("arrow-") == true;

    public static bool IsTrap(ItemStack? s) => s?.Collectible?.Code?.Path.StartsWith("baskettrap-") == true && s.Attributes?.GetBool("destroyed") != true;

    public static int Stored(IWorldAccessor world, TownData town, System.Func<ItemStack?, bool> match) =>
        town.Holdings.Sum(at => TownStorage.Inventory(world, at)?.Where(s => match(s.Itemstack)).Sum(s => s.StackSize) ?? 0);

    /// <summary>Arrows while there is a bow, and traps until there are enough (decision 514).</summary>
    public static void EnsureOrder(IWorldAccessor world, TownData town, CraftOrders orders)
    {
        if (!town.Npcs.Any(n => n.Job == Jobs.Hunter)) return;
        bool Ordered(string id) => orders.For(town).Any(o => o.RecipeId == id);
        bool bow = Stored(world, town, s => TownCrafting.IsTool(s, "bow")) > 0
            || ((Vintagestory.API.Server.IServerWorldAccessor)world).LoadedEntities.Values.OfType<EntityTownsperson>()
                .Any(e => e.TownId == town.Id && TownCrafting.IsTool(e.RightHandItemSlot?.Itemstack, "bow"));
        if (bow && Stored(world, town, IsArrow) < 12 && !Ordered("arrows")) orders.Add(town, "arrows", 3);
        if (town.Traps.Count + Stored(world, town, IsTrap) < Hunting.Traps && !Ordered("trap")) orders.Add(town, "trap", 1);
    }

    /// <summary>Small game about: what a basket trap can take.</summary>
    public static Entity[] SmallGame(IWorldAccessor world, Vec3d at, float radius) =>
        world.GetEntitiesAround(at, radius, 12, e => e.Alive && e.Code?.Path is { } p && (p.StartsWith("hare-") || p.StartsWith("chicken-")));

    /// <summary>A place to set a trap: near small game, on solid ground, away from the middle of town and off claimed land.</summary>
    public static BlockPos? TrapSpot(IWorldAccessor world, TownData town)
    {
        var ba = world.BlockAccessor;
        var centre = new Vec3d(town.Center.X + 0.5, town.Center.Y, town.Center.Z + 0.5);
        foreach (var game in SmallGame(world, centre, Hunting.TrapFar).Where(g => g.Pos.HorDistanceTo(centre) >= Hunting.TrapNear)
            .OrderBy(g => g.Pos.HorDistanceTo(centre)))
        {
            var p = game.Pos.AsBlockPos;
            for (int i = 0; i < 16; i++)
            {
                var spot = p.AddCopy(world.Rand.Next(-4, 5), 0, world.Rand.Next(-4, 5));
                if (ba.GetBlock(spot).Id != 0 && ba.GetBlock(spot).Replaceable < 6000 || ba.GetBlock(spot, BlockLayersAccess.Fluid).Id != 0) continue;
                if (!ba.GetBlock(spot.DownCopy()).SideSolid[BlockFacing.UP.Index]) continue;
                if (world.Claims.Get(spot)?.Length > 0 || town.Traps.Any(t => Math.Abs(t.X - spot.X) + Math.Abs(t.Z - spot.Z) < 10)) continue;
                return spot;
            }
        }
        return null;
    }

    /// <summary>Whether food will tempt the trap's game.</summary>
    public static bool IsBait(IWorldAccessor world, ItemStack? s) =>
        s != null && world.GetBlock(new AssetLocation("game:baskettrap-reed")) is BlockAnimalTrap trap
        && trap.IsAppetizingBait(world.Api, s) && trap.CanFitBait(world.Api, s);

    public static bool Bait(IWorldAccessor world, BlockEntityAnimalTrap trap, IInventory bag)
    {
        var food = bag.FirstOrDefault(s => IsBait(world, s.Itemstack));
        if (food == null) return false;
        trap.Inventory[0].Itemstack = food.TakeOut(1);
        food.MarkDirty();
        trap.TrapState = EnumTrapState.Ready;
        trap.MarkDirty(true);
        return true;
    }

    private static readonly Dictionary<string, double> triedCatch = new();

    /// <summary>
    /// The game's animals stand still with no player near, so none would ever walk into a trap: then a catch is rolled now and
    /// then for small game close by.
    /// </summary>
    public static void CatchUnwatched(IWorldAccessor world, TownData town)
    {
        double now = world.Calendar.TotalHours;
        foreach (var at in town.Traps)
        {
            var pos = new BlockPos(at.X, at.Y, at.Z);
            if (world.BlockAccessor.GetBlockEntity(pos) is not BlockEntityAnimalTrap { TrapState: EnumTrapState.Ready } trap) continue;
            string key = $"{town.Id}:{at.X},{at.Z}";
            if (triedCatch.TryGetValue(key, out double last) && now - last < 3 && now >= last) continue;
            triedCatch[key] = now;
            var middle = pos.ToVec3d().Add(0.5, 0, 0.5);
            if (world.AllOnlinePlayers.Any(p => p.Entity != null && p.Entity.Pos.HorDistanceTo(middle) < 128)) continue;
            if (world.Rand.NextDouble() > 0.3 || SmallGame(world, middle, 16) is not { Length: > 0 } game) continue;
            if (trap.Block.Attributes?["creatureContainer"].AsObject<JsonItemStack>(null!) is not { } holder || !holder.Resolve(world, "VintageTowns trap")) continue;
            trap.Inventory[0].Itemstack = holder.ResolvedItemstack!.Clone();
            BlockBehaviorCreatureContainer.CatchCreature(trap.Inventory[0], game[0]);
            trap.TrapState = EnumTrapState.Trapped;
            trap.MarkDirty(true);
        }
    }

    /// <summary>What is in a sprung trap, as meat and hides; empty when it shut on nothing.</summary>
    public static List<ItemStack> EmptyTrap(IWorldAccessor world, BlockEntityAnimalTrap trap)
    {
        var got = new List<ItemStack>();
        var held = trap.Inventory[0].Itemstack;
        if (held?.Attributes?.GetString("creaturecode") is { } code && world.GetEntityType(new AssetLocation(code)) is { } type)
            got = Drops(world, type, 1f);
        trap.Inventory[0].Itemstack = null;
        trap.TrapState = EnumTrapState.Empty;
        trap.MarkDirty(true);
        return got;
    }

    private static List<ItemStack> Drops(IWorldAccessor world, EntityProperties type, float weight)
    {
        var got = new List<ItemStack>();
        var harvest = type.Server?.BehaviorsAsJsonObj?.FirstOrDefault(b => b["code"].AsString("") == "harvestable");
        var drops = harvest?["drops"].AsObject<BlockDropItemStack[]>(null!, type.Code.Domain);
        foreach (var drop in drops ?? Array.Empty<BlockDropItemStack>())
        {
            if (drop.Tool != null || !drop.Resolve(world, "VintageTowns hunter", type.Code)) continue;
            if (drop.GetNextItemStack(weight) is { StackSize: > 0 } stack) got.Add(stack);
            if (drop.LastDrop) break;
        }
        return got;
    }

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
        var got = Drops(world, carcass.Properties, carcass.WatchedAttributes.GetFloat("animalWeight", 1f));
        carcass.WatchedAttributes.SetBool("harvested", true);
        carcass.WatchedAttributes.SetBool("dropsgenerated", true);
        carcass.GetBehavior<EntityBehaviorDeadDecay>()?.DecayNow();
        return got;
    }
}
