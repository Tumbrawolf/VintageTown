using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Automated test for development, run on a throwaway server. Does nothing unless the
/// environment variable VINTAGETOWNS_DEVTEST=1 is set.
///
/// Every scenario is laid out side by side in one cleared 96x96 patch at the world spawn, each
/// with its own small town, and runs at the same time. Nothing can walk on a server with no
/// players, so workers are placed right next to their work. At the end it logs a PASS/FAIL
/// summary ("[VintageTowns DevTest] RESULT ...") and shuts the server down.
/// </summary>
public static partial class DevTest
{
    private const string Prefix = "[VintageTowns DevTest] ";
    private const int Y = 130, Size = 96, RunSeconds = 200;

    private static readonly List<(string name, System.Func<string?> check)> checks = new();

    public static void StartIfRequested(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        var mode = Environment.GetEnvironmentVariable("VINTAGETOWNS_DEVTEST");
        if (mode == "town") { StartSoak(api, mod); return; }
        if (mode is "load" or "profile") { StartLoad(api, mod, mode == "profile"); return; }
        if (mode != "1") return;

        var spawn = api.World.DefaultSpawnPosition.AsBlockPos;
        int cx = spawn.X / 32, cz = spawn.Z / 32, pending = 9;
        api.Logger.Notification(Prefix + "Loading the 3x3 chunk columns around spawn {0}", spawn);
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                api.WorldManager.LoadChunkColumnPriority(cx + dx, cz + dz,
                    new ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => { if (--pending == 0) Run(api, mod, new BlockPos((cx - 1) * 32, Y, (cz - 1) * 32)); } });
            }
    }

    private static void Run(ICoreServerAPI api, VintageTownsModSystem mod, BlockPos origin)
    {
        try
        {
            var ba = api.World.BlockAccessor;
            foreach (var old in mod.Towns.Towns.Where(t => t.Name.StartsWith("T-")).ToList()) mod.Towns.Remove(old);

            // A flat, cleared patch: soil at Y-1, air above.
            var soil = Block(api, "game:soil-medium-none")!;
            var p = new BlockPos(0, 0, 0);
            for (int x = 0; x < Size; x++)
                for (int z = 0; z < Size; z++)
                    for (int dy = -1; dy <= 75; dy++)
                    {
                        p.Set(origin.X + x, Y + dy, origin.Z + z);
                        ba.SetBlock(dy == -1 ? soil.BlockId : 0, p);
                        ba.SetBlock(0, p, BlockLayersAccess.Fluid);
                    }

            float hour = api.World.Calendar.HourOfDay;
            api.World.Calendar.Add(((9 - hour) % 24 + 24) % 24);

            var workers = new List<(string label, EntityTownsperson e)>();
            Basics(api, mod, origin.AddCopy(8, 0, 8), workers);
            Farm(api, mod, origin.AddCopy(8, 0, 40), workers);
            Gathering(api, mod, origin.AddCopy(8, 0, 72), workers);
            TreeZone(api, mod, "T-Oaks", origin, center: new(47, 10), tree: ("oldenglishoak", new(40, 10), 1f), other: ("englishoak", new(54, 11), 0.9f),
                corners: (new(30, 4), new(58, 22)), workers);
            TreeZone(api, mod, "T-Acacia", origin, center: new(73, 12), tree: ("acacia", new(70, 12), 1.4f), other: ("acacia", new(76, 12), 1.4f),
                corners: (new(64, 4), new(88, 22)), workers);
            TreeZone(api, mod, "T-Giant", origin, center: new(64, 64), tree: ("oldkapok", new(64, 64), 1.4f), other: null,
                corners: (new(50, 50), new(78, 78)), workers);

            int ticks = 0;
            long listener = 0;
            listener = api.Event.RegisterGameTickListener(_ =>
            {
                ticks++;
                if (ticks % 6 == 0)
                {
                    foreach (var (label, e) in workers)
                        api.Logger.Notification(Prefix + "t={0}s {1} ({2}): {3}", ticks * 5, label, e.GetName(), e.Activity);
                }
                if (ticks * 5 < RunSeconds) return;

                api.Event.UnregisterGameTickListener(listener);
                var results = mod.SelfCheck.Run(api.Logger);
                Report(api, "self-check", results.All(r => r.Ok) ? null : string.Join("; ", results.Where(r => !r.Ok).Select(r => r.Name)));
                foreach (var (name, check) in checks)
                {
                    string? problem;
                    try { problem = check(); }
                    catch (Exception ex) { problem = "check threw: " + ex.Message; }
                    Report(api, name, problem);
                }
                api.Logger.Notification(Prefix + "Done; shutting down.");
                api.Server.ShutDown();
            }, 5000);
        }
        catch (Exception e)
        {
            api.Logger.Error(Prefix + "Failed: {0}", e);
            api.Server.ShutDown();
        }
    }

    private static void Report(ICoreServerAPI api, string name, string? problem) =>
        api.Logger.Notification(Prefix + "RESULT {0} {1}{2}", problem == null ? "PASS" : "FAIL", name, problem == null ? "" : ": " + problem);

    // ---------------------------------------------------------------- scenarios

    /// <summary>Eating from a chest, and the sleep animation stopping when told to.</summary>
    private static void Basics(ICoreServerAPI api, VintageTownsModSystem mod, BlockPos c, List<(string, EntityTownsperson)> workers)
    {
        var town = NewTown(api, mod, "T-Basics", c);
        PlaceChest(api, c.AddCopy(0, 0, 1), ("game:fruit-blueberry", 16));
        mod.Scanner?.Adopt(town);
        var eater = Spawn(api, mod, town, c);
        if (eater == null) return;
        var npc = town.Npcs.Last();
        npc.LastFedTotalHours = api.World.Calendar.TotalHours - Needs.HoursUntilHungry;
        checks.Add(("basics: hungry townsperson eats from the chest",
            () => Needs.Hunger(npc, api.World.Calendar.TotalHours) < 0.9 ? null : $"hunger still {Needs.Hunger(npc, api.World.Calendar.TotalHours):0.00}"));

        var started = Ai.AnimationUtil.Start(eater, "sleep");
        bool wasOn = eater.AnimManager.ActiveAnimationsByAnimCode.Count > 0;
        Ai.AnimationUtil.Stop(eater, started);
        bool stillOn = started.Any(n => eater.AnimManager.ActiveAnimationsByAnimCode.ContainsKey(n));
        checks.Add(("basics: sleep animation stops", () => wasOn && !stillOn ? null : $"started={wasOn}, still running={stillOn}"));
        workers.Add(("eater", eater));
    }

    /// <summary>
    /// A 3x3 field (x 0..2, z -1..1 from c) with one of everything: bump, dip, grass, a ripe crop,
    /// a dry and starved growing crop, water. The chest has a hoe, seeds, better soil, a watering
    /// can and compost.
    /// </summary>
    private static void Farm(ICoreServerAPI api, VintageTownsModSystem mod, BlockPos c, List<(string, EntityTownsperson)> workers)
    {
        var ba = api.World.BlockAccessor;
        int field = c.Y - 1;
        BlockPos F(int x, int z) => new(c.X + x, field, c.Z + z);
        var plain = Block(api, "game:soil-medium-none")!;

        ba.SetBlock(plain.BlockId, F(1, -1).UpCopy());                        // bump
        ba.SetBlock(0, F(2, -1));                                             // dip
        ba.SetBlock(Block(api, "game:soil-medium-normal")!.BlockId, F(0, 0)); // grass
        ba.SetBlock(0, F(1, 1));                                              // water in the field
        ba.SetBlock(Block(api, "game:water-still-7")!.BlockId, F(1, 1), BlockLayersAccess.Fluid);
        ba.SetBlock(0, F(4, 0));                                              // a pond outside the field, to fill the can
        ba.SetBlock(Block(api, "game:water-still-7")!.BlockId, F(4, 0), BlockLayersAccess.Fluid);

        Farmland(api, F(2, 0), "game:crop-spelt-9");
        var thirsty = Farmland(api, F(1, 0), "game:crop-flax-3");
        if (thirsty != null)
        {
            typeof(BlockEntitySoilNutrition).GetField("moistureLevel", BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(thirsty, 0f);
            for (int i = 0; i < 3; i++) thirsty.Nutrients[i] = 10f;
            thirsty.MarkDirty(true);
        }

        var town = NewTown(api, mod, "T-Farm", c);
        PlaceChest(api, c.AddCopy(0, 0, 1),
            ("game:hoe-copper", 1), ("game:seeds-spelt", 16), ("game:seeds-flax", 16), ("game:soil-high-none", 3),
            ("game:soil-medium-none", 8), ("game:wateringcan-blue-fired", 1), ("game:compost", 8));
        mod.Scanner?.Adopt(town);
        PlaceMarkers(api, mod, "farm", new BlockPos(c.X, c.Y, c.Z - 1), new BlockPos(c.X + 2, c.Y, c.Z + 1));
        var farmer = Spawn(api, mod, town, c.AddCopy(1, 0, 0), Jobs.Farmer);
        if (farmer != null) workers.Add(("farmer", farmer));

        var plots = new[] { F(1, -1), F(2, -1), F(0, 0), F(1, 0), F(2, 0), F(1, 1) };
        string Plot(BlockPos pos) => $"{ba.GetBlock(pos).Code?.Path}/{ba.GetBlock(pos.UpCopy()).Code?.Path ?? "air"}";
        checks.Add(("farm: every workable plot ends tilled and planted", () =>
        {
            var bad = plots.Where(pos => ba.GetBlock(pos) is not BlockFarmland || ba.GetBlock(pos.UpCopy()) is not BlockCrop).ToList();
            return bad.Count == 0 ? null : string.Join(", ", bad.Select(Plot));
        }));
        checks.Add(("farm: the bump was levelled", () => ba.GetBlock(F(1, -1).UpCopy()) is BlockCrop or { Id: 0 } ? null : Plot(F(1, -1))));
        checks.Add(("farm: crop rotation after harvesting spelt", () =>
        {
            town.PlotCrops.TryGetValue(Farming.PlotKey(c.X + 2, field, c.Z), out var last);
            string now = ba.GetBlock(F(2, 0).UpCopy()).Variant["type"] ?? "none";
            return last == "spelt" && now != "spelt" ? null : $"last={last ?? "none"}, now={now}";
        }));
        checks.Add(("farm: better soil was laid (3 high-fertility plots)", () =>
        {
            int high = plots.Count(pos => ba.GetBlock(pos).Variant["fertility"] == "high");
            return high == 3 ? null : $"{high} high plots";
        }));
        checks.Add(("farm: the dry plot was watered", () =>
        {
            float? m = (ba.GetBlockEntity(F(1, 0)) as BlockEntityFarmland)?.MoistureLevel;
            return m >= FieldPlanner.WaterBelow ? null : $"moisture {m:0.00}";
        }));
        checks.Add(("farm: the starved plot was fertilised", () =>
        {
            var n = (ba.GetBlockEntity(F(1, 0)) as BlockEntityFarmland)?.Nutrients;
            return n != null && n.Max() > 10.5f ? null : $"nutrients {string.Join("/", n?.Select(v => v.ToString("0")) ?? Array.Empty<string>())}";
        }));
    }

    /// <summary>A gathering area around the gatherer with one of each thing to gather.</summary>
    private static void Gathering(ICoreServerAPI api, VintageTownsModSystem mod, BlockPos c, List<(string, EntityTownsperson)> workers)
    {
        var ba = api.World.BlockAccessor;
        var town = NewTown(api, mod, "T-Gather", c);
        var chest = PlaceChest(api, c.AddCopy(-1, 0, -1));

        var bushPos = c.AddCopy(1, 0, 0);
        ba.SetBlock(Block(api, "game:soil-high-normal")!.BlockId, bushPos.DownCopy());
        var bush = Block(api, "game:fruitingbush-grown-blueberry-free")!;
        ba.SetBlock(bush.BlockId, bushPos);
        if (bush.EntityClass != null && ba.GetBlockEntity(bushPos) == null) ba.SpawnBlockEntity(bush.EntityClass, bushPos);
        // The bush sets itself up a moment after it's placed; make it ripe after that.
        bool ripeAtStart = false;
        api.Event.RegisterCallback(_ =>
        {
            var bushBh = ba.GetBlockEntity(bushPos)?.GetBehavior<BEBehaviorFruitingBush>();
            typeof(BEBehaviorFruitingBush).GetMethod("setGrowthState", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.Invoke(bushBh, new object[] { EnumFruitingBushGrowthState.Ripe });
            var who = town.Npcs.Count > 0 ? api.World.GetEntityById(town.Npcs[0].EntityId) : null;
            ripeAtStart = who != null && GatherFinder.BushIsRipe(ba, bushPos);
            api.Logger.Notification(Prefix + "Berry bush ripe: {0} (behaviour found: {1})", ripeAtStart, bushBh != null);
        }, 3000);

        var reedsPos = c.AddCopy(-1, 0, 0);
        ba.SetBlock(Block(api, "game:tallplant-coopersreed-land-normal-free")!.BlockId, reedsPos);
        var mushroomPos = c.AddCopy(0, 0, 1);
        ba.SetBlock(Block(api, "game:mushroom-fieldmushroom-normal")!.BlockId, mushroomPos);
        var stickPos = c.AddCopy(0, 0, -1);
        ba.SetBlock(Block(api, "game:loosestick-free")!.BlockId, stickPos);
        var flint = api.World.GetItem(new AssetLocation("game:flint"));
        var lying = flint == null ? null : api.World.SpawnItemEntity(new ItemStack(flint, 3), new Vec3d(c.X + 1.5, c.Y + 0.2, c.Z + 1.5));

        mod.Scanner?.Adopt(town);
        PlaceMarkers(api, mod, "gathering", c.AddCopy(-2, 0, -2), c.AddCopy(2, 0, 2));
        var gatherer = Spawn(api, mod, town, c, Jobs.Gatherer);
        if (gatherer != null) workers.Add(("gatherer", gatherer));

        checks.Add(("gather: ripe berries picked, bush kept", () =>
        {
            if (!ripeAtStart) return "test couldn't make the bush ripe";
            if (ba.GetBlock(bushPos).Id != bush.BlockId) return "the bush is gone";
            return !GatherFinder.BushIsRipe(ba, bushPos) ? null : "still ripe";
        }));
        checks.Add(("gather: reeds cut, root left", () => ba.GetBlock(reedsPos).Variant["state"] == "harvested" ? null : ba.GetBlock(reedsPos).Code?.Path ?? "air"));
        checks.Add(("gather: mushroom picked", () => ba.GetBlock(mushroomPos).Id == 0 ? null : ba.GetBlock(mushroomPos).Code?.Path));
        checks.Add(("gather: loose stick picked", () => ba.GetBlock(stickPos).Id == 0 ? null : ba.GetBlock(stickPos).Code?.Path));
        checks.Add(("gather: item lying on the ground picked up", () => lying == null ? "test couldn't drop the item" : !lying.Alive ? null : "still lying there"));
        checks.Add(("gather: goods reached storage", () =>
        {
            var inv = (ba.GetBlockEntity(chest) as IBlockEntityContainer)?.Inventory;
            int held = gatherer?.Carry?.Where(s => !s.Empty).Sum(s => s.StackSize) ?? 0;
            int stored = inv?.Where(s => !s.Empty).Sum(s => s.StackSize) ?? 0;
            return stored > 0 ? null : $"storage empty (carrying {held})";
        }));
    }

    /// <summary>A tree for a woodcutter to fell (it stands next to it, axe in hand) and optionally a neighbour that must stay.</summary>
    private static void TreeZone(ICoreServerAPI api, VintageTownsModSystem mod, string name, BlockPos origin, Vec2i center,
        (string gen, Vec2i at, float size) tree, (string gen, Vec2i at, float size)? other, (Vec2i a, Vec2i b) corners,
        List<(string, EntityTownsperson)> workers)
    {
        var ba = api.World.BlockAccessor;
        BlockPos At(Vec2i v) => origin.AddCopy(v.X, 0, v.Y);
        Grow(api, tree.gen, At(tree.at), tree.size, 99);
        if (other != null) Grow(api, other.Value.gen, At(other.Value.at), other.Value.size, 7);
        var trunk = TrunkOf(api, At(tree.at));
        var otherTrunk = other == null ? null : TrunkOf(api, At(other.Value.at));

        var town = NewTown(api, mod, name, At(center));
        PlaceMarkers(api, mod, "forestry", At(corners.a), At(corners.b));

        var mine = mod.Trees?.GetTree(null, trunk, false, out _, trimToThisTree: true) ?? new();
        var theirs = otherTrunk == null ? new List<BlockPos>() : mod.Trees?.GetTree(null, otherTrunk, false, out _, trimToThisTree: true) ?? new();
        var theirSet = new HashSet<BlockPos>(theirs);
        int theirWood = theirs.Count(IsWoodAt(ba));
        api.Logger.Notification(Prefix + "{0}: {1} {2} blocks; neighbour {3} blocks ({4} wood); shared {5}",
            name, tree.gen, mine.Count, theirs.Count, theirWood, mine.Count(theirSet.Contains));

        var cutter = Spawn(api, mod, town, FreeSpotNear(api, trunk), Jobs.Woodcutter);
        if (cutter?.RightHandItemSlot != null)
        {
            cutter.RightHandItemSlot.Itemstack = new ItemStack(api.World.GetItem(new AssetLocation("game:axe-flint")));
            cutter.RightHandItemSlot.MarkDirty();
        }
        if (cutter != null) workers.Add(($"woodcutter {name}", cutter));

        // Floating wood is looked for around the felled tree only (other scenarios' trees are nearby).
        int x0 = 0, x1 = -1, z0 = 0, z1 = -1;
        if (mine.Count > 0)
        {
            x0 = mine.Min(b => b.X) - origin.X - 3; x1 = mine.Max(b => b.X) - origin.X + 3;
            z0 = mine.Min(b => b.Z) - origin.Z - 3; z1 = mine.Max(b => b.Z) - origin.Z + 3;
        }
        checks.Add(($"trees {name}: {tree.gen} felled completely", () =>
        {
            // A sapling replanted where the trunk stood doesn't count.
            int left = mine.Count(b => ba.GetBlock(b).Id != 0 && !theirSet.Contains(b) && ba.GetBlock(b).Code?.Path.StartsWith("sapling-") != true);
            return mine.Count > 0 && left == 0 ? null : $"{left} of {mine.Count} blocks left";
        }));
        checks.Add(($"trees {name}: no floating wood", () =>
        {
            int stray = 0;
            var q = new BlockPos(0, 0, 0);
            var isWood = IsWoodAt(ba);
            for (int x = Math.Max(0, x0); x <= Math.Min(Size - 1, x1); x++)
                for (int z = Math.Max(0, z0); z <= Math.Min(Size - 1, z1); z++)
                    for (int dy = 0; dy <= 75; dy++)
                    {
                        q.Set(origin.X + x, Y + dy, origin.Z + z);
                        if (isWood(q) && !theirSet.Contains(q)) stray++;
                    }
            return stray == 0 ? null : $"{stray} wood blocks left";
        }));
        if (other != null)
        {
            checks.Add(($"trees {name}: neighbouring {other.Value.gen} keeps all its wood", () =>
            {
                int now = theirs.Count(IsWoodAt(ba));
                return now == theirWood && theirWood > 0 ? null : $"{now} of {theirWood} wood left";
            }));
        }
    }

    // ---------------------------------------------------------------- helpers

    private static Block? Block(ICoreServerAPI api, string code) => api.World.GetBlock(new AssetLocation(code));

    private static System.Func<BlockPos, bool> IsWoodAt(IBlockAccessor ba) => q =>
    {
        var path = ba.GetBlock(q).Code?.Path;
        return path != null && (path.StartsWith("log-") || path.Contains("branchy"));
    };

    private static TownData NewTown(ICoreServerAPI api, VintageTownsModSystem mod, string name, BlockPos c) =>
        mod.Towns.CreateTown(name, new BlockCoord(c.X, c.Y, c.Z), api.World.Calendar.TotalDays);

    private static EntityTownsperson? Spawn(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, BlockPos at, string job = "")
    {
        var (npc, entity) = mod.Spawner!.CreateAndSpawn(town, new Vec3d(at.X + 0.5, at.Y, at.Z + 0.5), alwaysActive: true);
        npc.Job = job;
        return entity as EntityTownsperson;
    }

    private static BlockPos PlaceChest(ICoreServerAPI api, BlockPos pos, params (string code, int count)[] contents)
    {
        var ba = api.World.BlockAccessor;
        var chest = Block(api, "game:chest-east")!;
        ba.SetBlock(chest.BlockId, pos);
        ba.SpawnBlockEntity(chest.EntityClass, pos);
        var inv = (ba.GetBlockEntity(pos) as IBlockEntityContainer)?.Inventory;
        for (int i = 0; inv != null && i < contents.Length; i++)
        {
            var loc = new AssetLocation(contents[i].code);
            CollectibleObject? what = (CollectibleObject?)api.World.GetItem(loc) ?? api.World.GetBlock(loc);
            if (what == null) { api.Logger.Warning(Prefix + "No item/block {0}", loc); continue; }
            inv[i]!.Itemstack = new ItemStack(what, contents[i].count);
            inv[i]!.MarkDirty();
        }
        return pos;
    }

    private static void PlaceMarkers(ICoreServerAPI api, VintageTownsModSystem mod, string job, BlockPos a, BlockPos b)
    {
        var marker = Block(api, "vintagetowns:workmarker-" + job);
        foreach (var corner in new[] { a, b })
        {
            if (marker != null) api.World.BlockAccessor.SetBlock(marker.BlockId, corner);
            mod.Markers?.OnPlaced(corner, job, null);
        }
    }

    private static BlockEntityFarmland? Farmland(ICoreServerAPI api, BlockPos pos, string crop)
    {
        var ba = api.World.BlockAccessor;
        ba.SetBlock(Block(api, "game:farmland-dry-medium")!.BlockId, pos);
        var be = ba.GetBlockEntity(pos) as BlockEntityFarmland;
        be?.OnCreatedFromSoil(Block(api, "game:soil-medium-none")!, null);
        var cropBlock = Block(api, crop);
        if (cropBlock != null) ba.SetBlock(cropBlock.BlockId, pos.UpCopy());
        return be;
    }

    private static void Grow(ICoreServerAPI api, string generator, BlockPos at, float size, int seed)
    {
        var gen = api.World.TreeGenerators.FirstOrDefault(kv => kv.Key.Path == generator).Value;
        gen?.GrowTree(api.World.BlockAccessor, at.DownCopy(), new TreeGenParams { size = size, skipForestFloor = true }, new LCGRandom(seed));
        if (gen == null) api.Logger.Warning(Prefix + "No tree generator {0}", generator);
    }

    /// <summary>The ground-level log nearest the planting spot.</summary>
    private static BlockPos TrunkOf(ICoreServerAPI api, BlockPos at)
    {
        var ba = api.World.BlockAccessor;
        BlockPos? best = null;
        for (int dy = 0; dy <= 2 && best == null; dy++)
            for (int dx = -4; dx <= 4; dx++)
                for (int dz = -4; dz <= 4; dz++)
                {
                    var q = at.AddCopy(dx, dy, dz);
                    if (ba.GetBlock(q).Code?.Path.StartsWith("log-grown") != true) continue;
                    if (best == null || Math.Abs(dx) + Math.Abs(dz) < Math.Abs(best.X - at.X) + Math.Abs(best.Z - at.Z)) best = q;
                }
        return best ?? at;
    }

    /// <summary>An open spot (two blocks of air) next to <paramref name="pos"/>.</summary>
    private static BlockPos FreeSpotNear(ICoreServerAPI api, BlockPos pos)
    {
        var ba = api.World.BlockAccessor;
        for (int r = 1; r <= 4; r++)
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                {
                    var q = pos.AddCopy(dx, 0, dz);
                    if (ba.GetBlock(q).Id == 0 && ba.GetBlock(q.UpCopy()).Id == 0) return q;
                }
        return pos.UpCopy();
    }
}
