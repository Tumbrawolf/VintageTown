using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>
/// The town's animal pen (decision 623): a deep old dig pit, or else a fenced yard. Once it can hold them, young animals are now and
/// then found and brought in; the town feeds them, gathers eggs and milk, and butchers the ones over what it keeps. The game's own
/// breeding and despawning want a player near, so the town keeps the herd itself.
/// </summary>
public static class PenWork
{
    public const string Tag = "vintagetownsPen";
    private const int YardSide = 7, YardAfterDays = 8;
    private const double MilkSatiety = 200, EggChance = 0.7;
    private static readonly Dictionary<string, long> sought = new();

    /// <summary>Penned animals stay as the town keeps them: none of them leaves, grows or breeds on the game's terms.</summary>
    public static void Keep(Entity e)
    {
        if (!e.WatchedAttributes.GetBool(Tag)) return;
        foreach (var name in new[] { "despawn", "grow", "multiply", "multiplybase" })
            if (e.GetBehavior(name) is { } behaviour) e.RemoveBehavior(behaviour);
    }

    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (town.Layout is not { Valid: true }) return;
        if (town.Pen is not { } pen) { Claim(api, mod, town); return; }
        var ba = api.World.BlockAccessor;
        foreach (var (x, z) in new[] { (pen.MinX, pen.MinZ), (pen.MaxX, pen.MinZ), (pen.MinX, pen.MaxZ), (pen.MaxX, pen.MaxZ) })
            if (ba.GetChunkAtBlockPos(new BlockPos(x, pen.FloorY, z)) == null) return;
        if (!Ready(ba, town)) return;
        int today = (int)api.World.Calendar.TotalDays;
        if (town.PenDay == today) return;
        town.PenDay = today;
        See(api, mod, town, today);
    }

    /// <summary>A pit holds them by its sides; a yard only once its whole fence and gate stand.</summary>
    private static bool Ready(IBlockAccessor ba, TownData town)
    {
        var p = town.Pen!;
        return p.InPit || !PitFence.Missing(ba, town).Any(post =>
            post.Ground.X >= p.MinX - 1 && post.Ground.X <= p.MaxX + 1 && post.Ground.Z >= p.MinZ - 1 && post.Ground.Z <= p.MaxZ + 1);
    }

    /// <summary>A town with no pit deep enough sets aside level ground for a yard, once it is settled and has a farmer.</summary>
    private static void Claim(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, bool atOnce = false)
    {
        if (mod.Areas == null || !atOnce && (town.Npcs.All(n => n.Job != Jobs.Farmer) || api.World.Calendar.TotalDays - town.FoundedTotalDays < YardAfterDays)) return;
        long now = api.World.ElapsedMilliseconds;
        if (!atOnce && sought.TryGetValue(town.Id, out long at) && now - at < 300_000) return;
        sought[town.Id] = now;
        var ba = api.World.BlockAccessor;
        mod.Areas.CellarPatch(town, (patch, _) =>
        {
            var heights = new List<int>();
            for (int x = patch.X - 1; x <= patch.MaxX + 1; x++)
                for (int z = patch.Z - 1; z <= patch.MaxZ + 1; z++)
                {
                    if (PitWork.GroundAt(ba, x, z) is not { } y || ba.GetBlock(new BlockPos(x, y + 1, z), BlockLayersAccess.Fluid).Id != 0) return false;
                    heights.Add(y);
                }
            if (heights.Max() - heights.Min() > 1) return false;
            town.Pen = new PenData { MinX = patch.X, MinZ = patch.Z, MaxX = patch.MaxX, MaxZ = patch.MaxZ, FloorY = heights.Min() };
            TownRegistry.Record(town, api.World.Calendar.TotalDays, "The town set aside a yard for animals.");
            api.Logger.Notification("[VintageTowns] {0} set aside an animal yard at {1}, {2}, {3}", town.Name, patch.X, town.Pen.FloorY, patch.Z);
            return true;
        }, YardSide);
    }

    /// <summary>For testing: a yard at once if there is no pen, and so many young animals put in it.</summary>
    public static void TryOut(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, int young)
    {
        if (town.Pen == null) Claim(api, mod, town, atOnce: true);
        if (town.Pen == null) return;
        for (int i = 0; i < young; i++)
            if (Husbandry.Wanted(town.Herd, 10) is { } want) Add(api, town, want.kind, want.female, (int)api.World.Calendar.TotalDays);
    }

    private static void See(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, int today)
    {
        var world = api.World;
        int lost = town.Herd.RemoveAll(a => world.GetEntityById(a.EntityId) is not { Alive: true });
        if (lost > 0) api.Logger.Notification("[VintageTowns] {0} has lost {1} of its animals", town.Name, lost);

        foreach (var a in town.Herd.Where(a => Husbandry.Grown(a, today)).ToList())
            if (world.GetEntityById(a.EntityId) is { } young && young.Code.Path != Husbandry.Creature(a.Kind, a.Female, true))
            {
                world.DespawnEntity(young, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
                if (!Put(api, town, a, grown: true)) town.Herd.Remove(a);
            }

        int need = Husbandry.Feed(town.Herd);
        int eaten = Eat(world, town, need);
        bool fed = eaten >= need;
        int eggs = 0, milked = 0, born = 0;
        if (fed)
        {
            foreach (var a in town.Herd.Where(a => a.Female && Husbandry.Grown(a, today)))
            {
                if (a.Kind == Husbandry.Chicken) { if (world.Rand.NextDouble() < EggChance) eggs++; }
                else if (a.Kind is Husbandry.Sheep or Husbandry.Goat && Milk(world, mod, town)) milked++;
            }
            if (eggs > 0) Store(world, town, "game:egg-chicken-raw", eggs);
            foreach (var kind in Husbandry.Kinds)
            {
                if (!Husbandry.Due(town.Herd, kind, today, town.Births.GetValueOrDefault(kind.Name))) continue;
                if (Add(api, town, kind.Name, world.Rand.Next(2) == 0, today)) { town.Births[kind.Name] = today; born++; }
            }
            var centre = new BlockPos(town.Center.X, town.Center.Y, town.Center.Z);
            double mean = world.BlockAccessor.GetClimateAt(centre, EnumGetClimateMode.WorldGenValues)?.Temperature ?? 10;
            if (Husbandry.Wanted(town.Herd, mean) is { } want && world.Rand.NextDouble() < Husbandry.FindChance && Add(api, town, want.kind, want.female, today))
            {
                TownRegistry.Record(town, today, $"A young {want.kind} was found and brought to the pen.");
                api.Logger.Notification("[VintageTowns] {0} brought a young {1} ({2}) to the pen", town.Name, want.kind, want.female ? "female" : "male");
            }
        }

        foreach (var a in Husbandry.Cull(town.Herd, today))
        {
            if (world.GetEntityById(a.EntityId) is { } beast) world.DespawnEntity(beast, new EntityDespawnData { Reason = EnumDespawnReason.Removed });
            town.Herd.Remove(a);
            foreach (var (code, count) in Husbandry.Butchered(a.Kind)) Store(world, town, code, count);
            api.Logger.Notification("[VintageTowns] {0} butchered a {1}", town.Name, a.Kind);
        }
        if (town.Herd.Count > 0 || need > 0)
            api.Logger.Notification("[VintageTowns] {0}'s pen: {1}; ate {2} of {3}; {4} eggs, {5} milkings, {6} born", town.Name,
                town.Herd.Count == 0 ? "empty" : string.Join(", ", town.Herd.GroupBy(a => a.Kind).Select(g => $"{g.Count()} {g.Key}")), eaten, need, eggs, milked, born);
    }

    private static bool Add(ICoreServerAPI api, TownData town, string kind, bool female, int today)
    {
        var animal = new HerdAnimal { Kind = kind, Female = female, Born = today };
        if (!Put(api, town, animal, grown: false)) return false;
        town.Herd.Add(animal);
        return true;
    }

    /// <summary>Puts one of the herd into the pen.</summary>
    private static bool Put(ICoreServerAPI api, TownData town, HerdAnimal a, bool grown)
    {
        var world = api.World;
        var code = new AssetLocation("game", Husbandry.Creature(a.Kind, a.Female, grown));
        if (world.GetEntityType(code) is not { } type) { api.Logger.Warning("[VintageTowns] No creature {0} for the pen", code); return false; }
        var pen = town.Pen!;
        int x = pen.MinX + world.Rand.Next(pen.MaxX - pen.MinX + 1), z = pen.MinZ + world.Rand.Next(pen.MaxZ - pen.MinZ + 1);
        if (PitWork.GroundAt(world.BlockAccessor, x, z) is not { } y) return false;
        var beast = world.ClassRegistry.CreateEntity(type);
        beast.Pos.SetPos(x + 0.5, y + 1, z + 0.5);
        beast.WatchedAttributes.SetBool(Tag, true);
        // A creature many generations bred is tame: it neither bolts from people nor goes for them, and hunters leave it be
        beast.WatchedAttributes.SetInt("generation", 10);
        world.SpawnEntity(beast);
        Keep(beast);
        a.EntityId = beast.EntityId;
        return true;
    }

    /// <summary>Takes hay, else grain, from store; returns how much was had.</summary>
    private static int Eat(IWorldAccessor world, TownData town, int need)
    {
        int had = 0;
        foreach (var match in new System.Func<string, bool>[] { p => p == "drygrass", p => p.StartsWith("grain-") })
            foreach (var at in town.Holdings)
            {
                if (TownStorage.Inventory(world, at) is not { } inv) continue;
                foreach (var slot in inv)
                {
                    if (had >= need) return had;
                    if (slot.Itemstack?.Collectible?.Code?.Path is not { } path || !match(path)) continue;
                    int n = Math.Min(slot.StackSize, need - had);
                    slot.TakeOut(n);
                    slot.MarkDirty();
                    had += n;
                }
            }
        return had;
    }

    /// <summary>Milk is drunk fresh by whoever is hungriest; false when nobody wants it.</summary>
    private static bool Milk(IWorldAccessor world, VintageTownsModSystem mod, TownData town)
    {
        double now = world.Calendar.TotalHours;
        var thirsty = town.Npcs.OrderByDescending(n => Needs.Hunger(n, now)).FirstOrDefault();
        if (thirsty == null || Needs.Hunger(thirsty, now) < 0.15) return false;
        Needs.Eat(thirsty, MilkSatiety, mod.Config.SatietyPerDay, now);
        return true;
    }

    private static void Store(IWorldAccessor world, TownData town, string code, int count)
    {
        CollectibleObject? thing = world.GetItem(new AssetLocation(code));
        thing ??= world.GetBlock(new AssetLocation(code));
        if (thing == null) { world.Logger.Warning("[VintageTowns] No item {0} for the pen", code); return; }
        var from = new DummySlot(new ItemStack(thing, count));
        var centre = new Vec3d(town.Center.X, town.Center.Y, town.Center.Z);
        while (!from.Empty && TownStorage.FindNearestWithRoomFor(world, town, centre, from) is { } chest)
            if (TownStorage.DepositSlot(world, chest, from) == 0) break;
    }
}
