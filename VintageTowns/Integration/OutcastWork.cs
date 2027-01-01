using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Peaceful outcast camps (decision 629): each new town may have one far off. It is set up when somebody first brings that land
/// into being: three lean-tos of hay round a fire, a basket of what they have gathered, and a couple of outcasts.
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
        Build(api, mod, camp);
    }

    private static void Build(ICoreServerAPI api, VintageTownsModSystem mod, OutcastCampData camp)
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
                Set(world, "game:stationarybasket-east", x + 2, stood, z + 2);
                if (ba.GetBlockEntity(new BlockPos(x + 2, stood, z + 2)) is IBlockEntityContainer basket)
                    Fill(world, basket.Inventory, ("game:drygrass", 24), ("game:stick", 16), ("game:flint", 6), ("game:vegetable-turnip", 8), ("game:cattailtops", 12));
                foreach (var (px, pz, gender) in new[] { (2, -2, "male"), (-2, 2, "female") })
                {
                    if (world.GetEntityType(new AssetLocation("vintagetowns", "townsperson-" + gender)) is not { } type) continue;
                    if (world.ClassRegistry.CreateEntity(type) is not EntityTownsperson outcast) continue;
                    outcast.Pos.SetPos(x + px + 0.5, Top(x + px, z + pz), z + pz + 0.5);
                    world.SpawnEntity(outcast);
                    outcast.GetBehavior<Vintagestory.GameContent.EntityBehaviorNameTag>()?.SetName("Outcast");
                }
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
            Build(api, mod, camp);
            if (camp.Y == 0) return;
        }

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
