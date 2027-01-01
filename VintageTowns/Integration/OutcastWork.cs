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
                Set(world, "game:firepit-extinct", x, y + 1, z);
                // Three lean-tos, open to the fire
                foreach (var (sx, sz, ax, az) in new[] { (-4, 0, 0, 1), (4, 0, 0, 1), (0, -4, 1, 0) })
                    for (int i = -1; i <= 1; i++) Set(world, "game:hay-normal-ud", x + sx + ax * i, y + 1, z + sz + az * i);
                Set(world, "game:stationarybasket-east", x + 2, y + 1, z + 2);
                if (ba.GetBlockEntity(new BlockPos(x + 2, y + 1, z + 2)) is IBlockEntityContainer basket)
                    Fill(world, basket.Inventory, ("game:drygrass", 24), ("game:stick", 16), ("game:flint", 6), ("game:vegetable-turnip", 8), ("game:cattailtops", 12));
                foreach (var (px, pz, gender) in new[] { (2, -2, "male"), (-2, 2, "female") })
                {
                    if (world.GetEntityType(new AssetLocation("vintagetowns", "townsperson-" + gender)) is not { } type) continue;
                    if (world.ClassRegistry.CreateEntity(type) is not EntityTownsperson outcast) continue;
                    outcast.Pos.SetPos(x + px + 0.5, y + 1, z + pz + 0.5);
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

    private static bool Level(IBlockAccessor ba, int x, int y, int z)
    {
        for (int dx = -5; dx <= 5; dx++)
            for (int dz = -5; dz <= 5; dz++)
                if (PitWork.GroundAt(ba, x + dx, z + dz) is not { } h || System.Math.Abs(h - y) > 0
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
