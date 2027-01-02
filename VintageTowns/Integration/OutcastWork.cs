using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Peaceful outcast camps (decision 629): each new town may have one far off, and those who leave a town live at one (687, 719 to 723). It is set up when somebody first brings that land
/// into being: three lean-tos of hay round a fire, a buried storage vessel, a few turnip plots and the people of it.
/// </summary>
public static class OutcastWork
{
    public const string Kind = "outcast camp";

    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        var world = api.World;
        if (!town.OutcastsRolled && mod.Config.OutcastCamps)
        {
            town.OutcastsRolled = true;
            var rand = world.Rand;
            if (OutcastCamps.Place(town.Center.X, town.Center.Z, rand.NextDouble(), rand.NextDouble(), rand.NextDouble()) is { } at
                && mod.Towns.Towns.All(t => System.Math.Abs(t.Center.X - at.x) > 300 || System.Math.Abs(t.Center.Z - at.z) > 300))
            {
                town.Outcasts = new OutcastCampData { X = at.x, Z = at.z };
                api.Logger.Notification("[VintageTowns] {0} has an outcast camp far off, about {1}, {2}", town.Name, at.x, at.z);
            }
        }
        if (town.Outcasts is not { Built: false } camp) return;
        var ba = world.BlockAccessor;
        // Only once the land is there: nothing is loaded for the sake of it
        foreach (int dx in new[] { -6, 6 })
            foreach (int dz in new[] { -6, 6 })
                if (ba.GetChunkAtBlockPos(new BlockPos(camp.X + dx, 1, camp.Z + dz)) == null) return;
        Build(api, mod, town, camp);
    }

    private static void Build(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, OutcastCampData camp)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        // Level dry ground, the planned spot or the nearest to it
        for (int ring = 0; ring <= 8; ring++)
            foreach (var (ox, oz) in new[] { (0, 0), (8, 0), (-8, 0), (0, 8), (0, -8), (8, 8), (-8, -8), (8, -8), (-8, 8) })
            {
                int x = camp.X + ox * ring, z = camp.Z + oz * ring;
                if (PitWork.GroundAt(ba, x, z) is not { } y || !Level(ba, x, y, z)) continue;
                camp.X = x; camp.Y = y + 1; camp.Z = z;
                // Each thing stands on its own ground: the land need only be near enough level
                int Top(int px, int pz) => (PitWork.GroundAt(ba, px, pz) ?? y) + 1;
                Set(world, "game:firepit-extinct", x, y + 1, z);
                // A hay bed under each lean-to; the code names the way from its head to its foot
                foreach (var (hx, hz, fx, fz, side) in new[] { (-3, -1, -3, 0, "south"), (3, -1, 3, 0, "south"), (-1, -3, 0, -3, "east") })
                {
                    int level = Top(x + hx, z + hz);
                    if (Top(x + fx, z + fz) != level) continue;   // a bed cannot lie over a step
                    Set(world, "game:bed-hay-feet-" + side, x + fx, level, z + fz);
                    Set(world, "game:bed-hay-head-" + side, x + hx, level, z + hz);
                }
                // Three lean-tos, open to the fire
                foreach (var (sx, sz, ax, az) in new[] { (-4, 0, 0, 1), (4, 0, 0, 1), (0, -4, 1, 0) })
                    for (int i = -1; i <= 1; i++) Set(world, "game:hay-normal-ud", x + sx + ax * i, Top(x + sx + ax * i, z + sz + az * i), z + sz + az * i);
                int stood = Top(x + 2, z + 2);
                // A camp nobody has left for has a couple of outcasts of its own
                if (camp.People.Count == 0 && mod.Spawner is { } spawner)
                    foreach (var gender in new[] { "male", "female" })
                        Leavers.Join(town, new NpcData { Id = System.Guid.NewGuid().ToString("N"), Name = spawner.RandomName(town, gender), Gender = gender }, outsider: true);
                camp.Built = true;
                api.Logger.Notification("[VintageTowns] An outcast camp stands at {0}, {1}, {2}", x, y + 1, z);
                return;
            }
        api.Logger.Notification("[VintageTowns] No ground for an outcast camp near {0}, {1}", camp.X, camp.Z);
        camp.Built = true;   // not looked for again
        camp.Y = 0;
    }

    private const string Sit = "balanced-sitfloor";
    private static readonly (int dx, int dz)[] Seats = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) };
    private static readonly System.Collections.Generic.Dictionary<string, int> looked = new();

    /// <summary>
    /// A town's leavers at their camp: pitched when its land happens to be loaded, with them sitting round the fire.
    /// </summary>
    public static void Gather(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (town.Outcasts is not { } camp) return;
        Leavers.Sync(town);
        var ba = api.World.BlockAccessor;
        int now = (int)api.World.Calendar.TotalDays;
        bool newDay = camp.Day < now;
        var season = api.World.Calendar.GetSeason(new BlockPos(camp.X, town.Center.Y, camp.Z));
        var vessel = Vessel(api, camp);
        if (vessel != null) Count(camp, vessel);
        CampLife.Live(camp, now, Near(api, mod, camp), season == EnumSeason.Winter, mod.Config.SatietyPerDay);
        if (newDay) Seasons(api, mod, town, camp, season);
        if (ba.GetChunkAtBlockPos(new BlockPos(camp.X, 1, camp.Z)) == null) return;
        var bodies = api.World.LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == Leavers.Prefix + town.Id).ToList();
        foreach (var gone in bodies.Where(b => camp.People.All(p => p.Id != b.NpcId)))
            api.World.DespawnEntity(gone, new Vintagestory.API.Common.Entities.EntityDespawnData { Reason = EnumDespawnReason.Removed });
        if (camp.People.Count == 0) return;

        if (!camp.Built || camp.Y == 0)
        {
            // No ground where it was first meant: another way out is tried each day
            int today = (int)api.World.Calendar.TotalDays;
            if (looked.TryGetValue(town.Id, out int day) && day == today) return;
            looked[town.Id] = today;
            if (camp.Built) (camp.X, camp.Z) = Leavers.Spot(town, 1 + today % 6);
            camp.Built = false;
            foreach (int dx in new[] { -6, 6 })
                foreach (int dz in new[] { -6, 6 })
                    if (ba.GetChunkAtBlockPos(new BlockPos(camp.X + dx, 1, camp.Z + dz)) == null) { looked.Remove(town.Id); return; }
            Build(api, mod, town, camp);
            if (camp.Y == 0) return;
        }
        if (camp.Vessel == null) Furnish(api, camp);
        Tend(api, camp, season == EnumSeason.Winter);
        if (Vessel(api, camp) is { } store) Stock(api, camp, store);

        for (int i = 0; i < camp.People.Count; i++)
        {
            var camper = camp.People[i];
            var body = bodies.FirstOrDefault(b => b.NpcId == camper.Id);
            if (body == null)
            {
                if (camper.Bodied || mod.Spawner is not { } spawner) continue;
                var (dx, dz) = Seats[i % Seats.Length];
                var stand = new TownData { Id = Leavers.Prefix + town.Id };
                var npc = new NpcData { Id = camper.Id, Name = camper.Name, Gender = camper.Gender, Child = camper.Child };
                if (spawner.Spawn(stand, npc, new Vec3d(camp.X + dx + 0.5, (PitWork.GroundAt(ba, camp.X + dx, camp.Z + dz) ?? camp.Y - 1) + 1, camp.Z + dz + 0.5)) is not { } made) continue;
                camper.Bodied = true;
                made.Pos.Yaw = (float)System.Math.Atan2(-dx, -dz);
                continue;
            }
            body.GetBehavior<Vintagestory.GameContent.EntityBehaviorNameTag>()?.SetName(camper.Rough ? camper.Name + " (rough)" : camper.Name);
            if (body.Alive && !body.AnimManager.IsAnimationActive(Sit)) Ai.AnimationUtil.Start(body, Sit);
        }
    }

    /// <summary>Whether a player is close enough for the camp to be lived through in full.</summary>
    private static bool Near(ICoreServerAPI api, VintageTownsModSystem mod, OutcastCampData camp)
    {
        double range = mod.Config.SleepDistance;
        return range <= 0 || api.World.AllOnlinePlayers.Any(p => p.Entity is { } e
            && System.Math.Abs(e.Pos.X - camp.X) <= range && System.Math.Abs(e.Pos.Z - camp.Z) <= range);
    }

    /// <summary>Coming into winter the campers are taken into towns with room for them; in spring they come back.</summary>
    private static void Seasons(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, OutcastCampData camp, EnumSeason season)
    {
        double today = api.World.Calendar.TotalDays;
        if (season is EnumSeason.Fall or EnumSeason.Winter)
        {
            double walk = mod.Config.LeaverWalk;
            var cal = api.World.Calendar;
            double winter = CampLife.WinterDays(cal.TotalDays % cal.DaysPerYear, cal.DaysPerMonth, cal.GetHemisphere(new BlockPos(camp.X, town.Center.Y, camp.Z)) == EnumHemisphere.South);
            double Away(TownData t) => System.Math.Sqrt(System.Math.Pow(t.Center.X - camp.X, 2) + System.Math.Pow(t.Center.Z - camp.Z, 2));
            foreach (var camper in camp.People.ToList())
            {
                if (mod.Towns.Towns.Where(t => CampLife.CanShelter(t, winter) && Away(t) <= walk).OrderBy(Away).FirstOrDefault() is not { } host) break;
                var npc = CampLife.Shelter(host, town, camper);
                npc.LastFedTotalHours = api.World.Calendar.TotalHours;
                TownRegistry.Record(host, today, $"{npc.Name} came in from a camp to winter here.", lasting: true);
                api.Logger.Notification("[VintageTowns] {0} takes in {1} from the camp for the winter", host.Name, Couples.FullName(npc));
                if (host.Sleep is { } asleep) asleep.Joined.Add(npc.Id);
                else if (mod.Spawner is { } spawner)
                {
                    var ground = new BlockPos(host.Center.X, host.Center.Y, host.Center.Z);
                    var at = npc.HasBed ? new Vec3d(npc.Bed.X + 0.5, npc.Bed.Y + 1, npc.Bed.Z + 0.5)
                        : new Vec3d(ground.X + 0.5, api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1, ground.Z + 0.5);
                    spawner.Spawn(host, npc, at);
                }
            }
            return;
        }
        foreach (var host in mod.Towns.Towns.ToList())
            foreach (var guest in host.Npcs.Where(n => n.Guest == town.Id).ToList())
            {
                CampLife.Return(host, town, guest);
                mod.Reservations.ReleaseAll(guest.Id);
                foreach (var body in api.World.LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == host.Id && e.NpcId == guest.Id).ToList())
                    api.World.DespawnEntity(body, new Vintagestory.API.Common.Entities.EntityDespawnData { Reason = EnumDespawnReason.Removed });
                api.Logger.Notification("[VintageTowns] {0} goes back to the camp for the spring from {1}", Couples.FullName(guest), host.Name);
            }
    }

    private static IInventory? Vessel(ICoreServerAPI api, OutcastCampData camp) =>
        camp.Vessel is { } at && api.World.BlockAccessor.GetChunkAtBlockPos(new BlockPos(at.X, at.Y, at.Z)) != null ? TownStorage.Inventory(api.World, at) : null;

    private static int Have(IInventory inv, string code) =>
        inv.Where(s => !s.Empty && s.Itemstack!.Collectible.Code.ToString() == code).Sum(s => s.StackSize);

    private static void Count(OutcastCampData camp, IInventory inv)
    {
        foreach (var (code, _) in CampLife.Foods) CampLife.Counted(camp, code, Have(inv, code));
    }

    /// <summary>Makes the vessel hold what the camp has, and throws out the rot.</summary>
    private static void Stock(ICoreServerAPI api, OutcastCampData camp, IInventory inv)
    {
        foreach (var slot in inv.Where(s => !s.Empty && s.Itemstack!.Collectible.Code.Path == "rot")) { slot.Itemstack = null; slot.MarkDirty(); }
        foreach (var (code, _) in CampLife.Foods)
        {
            int want = camp.Stores.TryGetValue(code, out int n) ? n : 0, have = Have(inv, code);
            if (want > have && api.World.GetItem(new AssetLocation(code)) is { } item) Put(api.World, inv, new ItemStack(item, want - have));
            foreach (var slot in inv.Where(s => !s.Empty && s.Itemstack!.Collectible.Code.ToString() == code).ToList())
            {
                int over = Have(inv, code) - want;
                if (over <= 0) break;
                slot.TakeOut(System.Math.Min(over, slot.StackSize));
                slot.MarkDirty();
            }
            camp.Shown[code] = Have(inv, code);
        }
    }

    private static void Put(IWorldAccessor world, IInventory inv, ItemStack stack)
    {
        var from = new DummySlot(stack);
        foreach (var slot in inv)
        {
            if (from.Empty) return;
            if (from.TryPutInto(world, slot, from.StackSize) > 0) slot.MarkDirty();
        }
    }

    /// <summary>
    /// A camp's storage vessel, buried in soft ground with hay over it, or else set away from the fire; and a loose few turnip
    /// plots to one side, on the ground as it lies.
    /// </summary>
    private static void Furnish(ICoreServerAPI api, OutcastCampData camp)
    {
        var world = api.World;
        var ba = world.BlockAccessor;
        if (world.GetBlock(new AssetLocation("game", Bootstrap.FoundingContainer)) is not { } vessel) return;
        int y = camp.Y - 1;
        bool Free(BlockPos p) => ba.GetBlock(p).Replaceable >= 5500 && ba.GetBlock(p, BlockLayersAccess.Fluid).Id == 0;
        bool Place(int dx, int dz, bool buried)
        {
            if (PitWork.GroundAt(ba, camp.X + dx, camp.Z + dz) is not { } ground || System.Math.Abs(ground - y) > 1) return false;
            var at = new BlockPos(camp.X + dx, buried ? ground : ground + 1, camp.Z + dz);
            var soil = ba.GetBlock(new BlockPos(at.X, ground, at.Z)).BlockMaterial;
            if (!Free(new BlockPos(at.X, ground + 1, at.Z)) || buried && soil is not (EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand)) return false;
            ba.SetBlock(vessel.BlockId, at, new ItemStack(vessel));
            if (ba.GetBlockEntity(at) is not IBlockEntityContainer container) return false;
            if (buried) Set(world, "game:hay-normal-ud", at.X, at.Y + 1, at.Z);
            camp.Vessel = new BlockCoord(at.X, at.Y, at.Z);
            Fill(world, container.Inventory, ("game:drygrass", 24), ("game:stick", 16), ("game:flint", 6), ("game:cattailtops", 12), (CampLife.Turnips, 8));
            Count(camp, container.Inventory);
            return true;
        }
        var near = new[] { (2, 2), (-2, 2), (2, -2), (3, 3), (-3, 3), (3, -3) };
        var far = new[] { (6, 5), (-6, 5), (6, -5), (-6, -5), (5, 6), (-5, -6) };
        if (!near.Any(s => Place(s.Item1, s.Item2, true)) && !far.Any(s => Place(s.Item1, s.Item2, false))) return;

        if (camp.Plots.Count > 0 || world.GetBlock(new AssetLocation("game:crop-turnip-1")) is not { } crop) return;
        foreach (var (cx, cz) in new[] { (9, 0), (0, 9), (-9, 0), (0, -9) })
        {
            var soil = (from dx in Enumerable.Range(-2, 5)
                        from dz in Enumerable.Range(-2, 5)
                        let ground = PitWork.GroundAt(ba, camp.X + cx + dx, camp.Z + cz + dz)
                        where ground != null
                        let p = new BlockPos(camp.X + cx + dx, ground.Value, camp.Z + cz + dz)
                        where ba.GetBlock(p).Code.Path.StartsWith("soil-") && Free(p.UpCopy())
                        orderby (p.X * 73856093 ^ p.Z * 19349663) & 1023
                        select p).Take(6).ToList();
            if (soil.Count < 4) continue;
            foreach (var p in soil)
            {
                var block = ba.GetBlock(p);
                if (world.GetBlock(new AssetLocation("game", "farmland-dry-" + block.Variant["fertility"])) is not { } farmland) continue;
                ba.SetBlock(farmland.BlockId, p);
                (ba.GetBlockEntity(p) as Vintagestory.GameContent.BlockEntityFarmland)?.OnCreatedFromSoil(block, null);
                ba.SetBlock(crop.BlockId, p.UpCopy());
                camp.Plots.Add(new BlockCoord(p.X, p.Y, p.Z));
            }
            return;
        }
    }

    /// <summary>Waters the plots, takes what is ripe and sows again outside winter.</summary>
    private static void Tend(ICoreServerAPI api, OutcastCampData camp, bool winter)
    {
        var ba = api.World.BlockAccessor;
        if (api.World.GetBlock(new AssetLocation("game:crop-turnip-1")) is not { } seedling) return;
        foreach (var plot in camp.Plots)
        {
            var at = new BlockPos(plot.X, plot.Y, plot.Z);
            if (ba.GetBlockEntity(at) is not Vintagestory.GameContent.BlockEntityFarmland farmland) continue;
            farmland.WaterFarmland(2f, false);
            var above = ba.GetBlock(at.UpCopy());
            var path = above.Code.Path;
            bool ripe = path.StartsWith("crop-turnip-") && above.CropProps is { } props && path == "crop-turnip-" + props.GrowthStages;
            if (ripe) camp.Stores[CampLife.Turnips] = (camp.Stores.TryGetValue(CampLife.Turnips, out int n) ? n : 0) + 3;
            if (!winter && (ripe || above.Id == 0 || path.StartsWith("deadcrop"))) ba.SetBlock(seedling.BlockId, at.UpCopy());
        }
    }

    /// <summary>The town and camper an entity at a camp stands for.</summary>
    private static (TownData town, CamperData camper)? Find(VintageTownsModSystem mod, EntityTownsperson who)
    {
        if (!who.TownId.StartsWith(Leavers.Prefix)) return null;
        var town = mod.Towns.Towns.FirstOrDefault(t => t.Id == who.TownId.Substring(Leavers.Prefix.Length));
        var camper = town?.Outcasts?.People.FirstOrDefault(p => p.Id == who.NpcId);
        return camper == null ? null : (town!, camper);
    }

    public static void Talk(VintageTownsModSystem mod, IServerPlayer player, EntityTownsperson who)
    {
        if (Find(mod, who) is not { } found) return;
        player.SendMessage(Vintagestory.API.Config.GlobalConstants.GeneralChatGroup, $"{found.camper.Name}: {Leavers.Says(found.camper, found.town.Name)}",
            EnumChatType.Notification);
    }

    public static void Died(VintageTownsModSystem mod, EntityTownsperson who)
    {
        if (Find(mod, who) is not { } found) return;
        found.town.Camped.Remove(found.camper.Name);
        found.town.Outcasts!.People.Remove(found.camper);
    }

    private static bool Level(IBlockAccessor ba, int x, int y, int z)
    {
        for (int dx = -5; dx <= 5; dx++)
            for (int dz = -5; dz <= 5; dz++)
                if (PitWork.GroundAt(ba, x + dx, z + dz) is not { } h || System.Math.Abs(h - y) > 1
                    || ba.GetBlock(new BlockPos(x + dx, h + 1, z + dz), BlockLayersAccess.Fluid).Id != 0) return false;
        return true;
    }

    private static void Set(IWorldAccessor world, string code, int x, int y, int z)
    {
        var p = new BlockPos(x, y, z);
        if (world.GetBlock(new AssetLocation(code)) is not { } block) { world.Logger.Warning("[VintageTowns] No block {0} for a camp", code); return; }
        world.BlockAccessor.SetBlock(block.BlockId, p);
    }

    private static void Fill(IWorldAccessor world, IInventory inv, params (string code, int count)[] goods)
    {
        int at = 0;
        foreach (var (code, count) in goods)
        {
            CollectibleObject? thing = world.GetItem(new AssetLocation(code));
            thing ??= world.GetBlock(new AssetLocation(code));
            if (thing == null || at >= inv.Count) continue;
            if (inv[at++] is not { } slot) continue;
            slot.Itemstack = new ItemStack(thing, count);
            slot.MarkDirty();
        }
    }
}
