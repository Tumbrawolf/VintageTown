using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// VINTAGETOWNS_DEVTEST=town (decision 534): founds one new town at the world spawn the way a player's command does, then leaves it
/// alone with nobody near and writes down what it is doing, so a stall in a town's first days shows in the log. Nothing is built,
/// given or moved for it. Runs VINTAGETOWNS_DEVTEST_MINUTES (default 90) real minutes and shuts the server down.
/// The server needs PassTimeWhenEmpty on, or the calendar stands still. A world that already has the town carries on with it, and a
/// file named "stop" in the data folder shuts the server down, saving as it goes (tools/townrun.ps1 uses both).
/// </summary>
public static partial class DevTest
{
    private const string Soak = "[VintageTowns Soak] ";
    private const int SnapshotSeconds = 60;

    private static void StartSoak(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        api.Logger.Notification(Soak + "World seed {0}", api.WorldManager.Seed);   // to replay a town that failed
        // Nobody is ever near, and it is the awake town that is being watched: a file named "sleep" in the data folder lets it sleep
        if (!File.Exists(Path.Combine(GamePaths.DataPath, "sleep"))) mod.Config.SleepDistance = 0;
        // A world from an earlier run: nothing is loaded for it, so the town has to fetch its own land again
        if (mod.Towns.Towns.FirstOrDefault(t => t.Name == "Soak") is { } kept)
        {
            api.Logger.Notification(Soak + "Carrying on with the town at {0}, day {1:0.00}", kept.Center, api.World.Calendar.TotalDays - kept.FoundedTotalDays);
            Watch(api, mod, kept);
            return;
        }

        var spawn = api.World.DefaultSpawnPosition.AsBlockPos;
        int reach = Core.Layout.TownSite.Reach + Core.Layout.TownSite.Timber;
        int x1 = (spawn.X - reach) / 32, x2 = (spawn.X + reach) / 32, z1 = (spawn.Z - reach) / 32, z2 = (spawn.Z + reach) / 32;
        api.Logger.Notification(Soak + "Loading the land round spawn {0}", spawn);
        api.WorldManager.LoadChunkColumnPriority(x1, z1, x2, z2, new ChunkLoadOptions
        {
            KeepLoaded = true,
            OnLoaded = () =>
            {
                try { RunSoak(api, mod, spawn, x1, z1, x2, z2); }
                catch (Exception e) { api.Logger.Error(Soak + "Failed: {0}", e); api.Server.ShutDown(); }
            },
        });
    }

    private static void RunSoak(ICoreServerAPI api, VintageTownsModSystem mod, BlockPos spawn, int x1, int z1, int x2, int z2)
    {
        var ba = api.World.BlockAccessor;
        var near = new BlockPos(spawn.X, ba.GetRainMapHeightAt(spawn.X, spawn.Z) + 1, spawn.Z);

        float hour = api.World.Calendar.HourOfDay;
        api.World.Calendar.Add(((6 - hour) % 24 + 24) % 24);

        void Founded(TownData? town, string note)
        {
            if (town == null) { api.Logger.Notification(Soak + "Not founded. {0}", note); return; }
            api.Logger.Notification(Soak + "Founded at {0}.{1}", town.Center, note);

            // From here only the town itself keeps its land loaded, as when a player walks away
            var release = api.World.GetType().GetMethod("RemoveChunkColumnFromForceLoadedList");
            for (int x = x1; x <= x2; x++)
                for (int z = z1; z <= z2; z++)
                    release?.Invoke(api.World, new object[] { api.WorldManager.MapChunkIndex2D(x, z) });

            Watch(api, mod, town);
        }
        if (mod.Founding!.Found("Soak", near, Founded) is { } now) Founded(now.town, now.note);
    }

    private static void Watch(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        int minutes = int.TryParse(Environment.GetEnvironmentVariable("VINTAGETOWNS_DEVTEST_MINUTES"), out var m) && m > 0 ? m : 90;
        string stop = Path.Combine(GamePaths.DataPath, "stop");
        var started = DateTime.UtcNow;
        // Nights are jumped over (decision 536): people sleep from 20:00 to 6:00, and the days are what is being watched
        long nights = 0;
        if (Environment.GetEnvironmentVariable("VINTAGETOWNS_DEVTEST_SKIPNIGHTS") != "0")
            nights = api.Event.RegisterGameTickListener(_ =>
            {
                float now = api.World.Calendar.HourOfDay;
                if (now < 21 && now >= 5) return;
                api.World.Calendar.Add((float)((5.25 - now + 24) % 24));
                api.Logger.Notification(Soak + "skipped the night, from hour {0:0.0}", now);
            }, 5000);
        var was = new Dictionary<string, (double x, double z, int still)>();
        // What an earlier run already wrote down isn't written again
        var logged = town.History.Select(h => (h.TotalDays, h.Text)).ToHashSet();
        if (logged.Count <= 6) logged.Clear();
        long listener = 0;
        int tallied = -1;
        bool rehearsed = false;
        listener = api.Event.RegisterGameTickListener(_ =>
        {
            double ran = (DateTime.UtcNow - started).TotalMinutes;
            int today = (int)api.World.Calendar.TotalDays;
            if (today != tallied) { tallied = today; Stores(api, town, today); }
            try
            {
                Give(api, mod, town); Snapshot(api, mod, town, ran, was, logged);
                if (!rehearsed && ran > 2)
                {
                    rehearsed = mod.Talks?.Rehearse(town) == true;
                    if (rehearsed && File.Exists(Path.Combine(GamePaths.DataPath, "rehearse-join"))) MemberWork.Rehearse(api, mod, town);
                }
            }
            catch (Exception e) { api.Logger.Error(Soak + "Snapshot failed: {0}", e); }
            if (ran < minutes && !File.Exists(stop)) return;
            api.Event.UnregisterGameTickListener(listener);
            if (nights != 0) api.Event.UnregisterGameTickListener(nights);
            api.Logger.Notification(Soak + "Done after {0:0} minutes; shutting down.", ran);
            api.Server.ShutDown();
        }, SnapshotSeconds * 1000);
    }

    /// <summary>
    /// Everything the town holds, once a game day, so an awake run and a sleeping run of the same town can be set side by side
    /// (the sleeping town's own account while it sleeps).
    /// </summary>
    private static void Stores(ICoreServerAPI api, TownData town, int day)
    {
        var held = new SortedDictionary<string, int>(StringComparer.Ordinal);
        void Add(ItemSlot slot)
        {
            if (slot.Itemstack is not { } stack) return;
            bool meal = KitchenWork.HasMeal(api.World, stack);
            string code = meal ? "meal" : stack.Collectible.Code.Path;
            held[code] = held.GetValueOrDefault(code) + (meal ? (int)KitchenWork.Servings(api.World, stack) : stack.StackSize);
        }
        if (town.Sleep is { } sleep)
            foreach (var (code, n) in sleep.Account().Stock.Where(e => e.Value > 0)) held[code.Replace("game:", "")] = n;
        else
        {
            foreach (var at in town.Holdings.Distinct())
                if (TownStorage.Inventory(api.World, at) is { } inventory)
                    foreach (var slot in inventory) Add(slot);
            foreach (var person in api.World.LoadedEntities.Values.OfType<EntityTownsperson>().Where(e => e.TownId == town.Id))
                if (person.Carry != null)
                    foreach (var slot in person.Carry) Add(slot);
        }
        api.Logger.Notification(Soak + "stores day {0} {1}, {2} people: {3}", day, town.Sleep == null ? "awake" : "asleep", town.Npcs.Count,
            string.Join(" ", held.Select(h => h.Key + "=" + h.Value)));
    }

    /// <summary>Digs and fits whichever cellar is next, all at once.</summary>
    private static void DigCellars(ICoreServerAPI api, TownData town)
    {
        var ba = api.World.BlockAccessor;
        Block Of(string code) => api.World.GetBlock(new AssetLocation(code))!;
        for (int i = 0, idle = 0; i < 4000 && town.Cellar != null; i++)
        {
            var (stage, pos, hatch) = CellarWork.Job(api, town);
            if (i == 3999) api.Logger.Notification(Soak + "cellar digging ends at step {0}: {1} at {2}, block there {3}, hatch {4}", i, stage, pos, ba.GetBlock(pos).Code, hatch);
            if (hatch == null)
            {
                if (++idle <= 3) continue;   // a turn or two for the next cellar to be picked
                api.Logger.Notification(Soak + "cellar digging stops at step {0}: staked {1}, small cellars wait on {2}", i, town.Site?.Building ?? "nothing",
                    string.Join(", ", CellarWork.Waiting(ba, town).Select(s => s + (CellarWork.Supplied(api, town, s) ? "" : " (not supplied)"))));
                if (town.Layout is { } l && town.Built.FirstOrDefault(b => b.Building == Core.Building.Design.Longhouse.Key) is { } h)
                    api.Logger.Notification(Soak + "great cellar: chosen {0}, plan {1}, square {2}, longhouse {3} {4}x{5} at {6}, {7} facing {8}, level {9}", town.GreatCellar,
                        CellarWork.Great(town) != null, Core.Layout.TownLayout.FromData(l).Square, h.Building, h.Area.Width, h.Area.Depth, h.Area.X, h.Area.Z, (Core.Layout.Facing)h.Faces, h.Level);
                break;
            }
            idle = 0;
            if (stage == CellarWork.Stage.Dig) ba.SetBlock(0, pos);
            else if (stage == CellarWork.Stage.Ladder) ba.SetBlock(api.World.SearchBlocks(new AssetLocation("game:ladder-*-north"))[0].BlockId, pos);
            else if (stage == CellarWork.Stage.Trapdoor) ba.SetBlock(Of("game:hay-normal-ud").BlockId, pos);
            else if (stage == CellarWork.Stage.Container) ba.SetBlock(Of("game:stationarybasket-east").BlockId, pos);
            else if (stage == CellarWork.Stage.Door)
                CellarWork.Work(api, stage, pos, new ItemSlot[] { new DummySlot(new ItemStack(Of("game:door-crude"))) }, new List<ItemStack>(), _ => System.Array.Empty<ItemStack>());
            else if (hatch != null) break;
        }
    }

    /// <summary>
    /// For trying out what the town would take weeks to get to: a file <c>give.txt</c> in the run's data folder, a line of
    /// <c>code=count</c> for each, is put into the town's storage and then removed.
    /// </summary>
    private static void Raise(ICoreServerAPI api, TownData town)
    {
        var mod = api.ModLoader.GetModSystem<VintageTownsModSystem>();
        if (mod.Builds is not { } builds || mod.SiteWork is not { } work) return;
        var ba = api.World.BlockAccessor;
        builds.Run(town);
        // A cellar just chosen is dug out whole
        DigCellars(api, town);
        if (town.Site is not { } site || FoundingHouse.PutUp(api, mod, town) is not { } left) return;
        api.Logger.Notification(Soak + "Put up the {0} at {1}, {2} at once to try things out; work left: {3}", site.Building, site.Area.X - 512000, site.Area.Z - 512000, left);
        if (left)
            api.Logger.Notification(Soak + "left undone: {0} trees, {1} floor ({2} blocked), {3} walls, {4} doors, {5} roof, {6} beds", work.TreesInTheWay(town).Count,
                work.Remaining(town).cells.Count, work.Remaining(town).blocked, work.Shell(town).walls.Count, work.Shell(town).doors.Count, work.Top(town).roof.Count, work.Top(town).beds.Count);
        foreach (var p in work.Shell(town).walls.Take(4))
            api.Logger.Notification(Soak + "wall not up at {0}, {1}, {2}: there is {3}, level {4}, occupied by {5}", p.X - 512000, p.Y, p.Z - 512000, ba.GetBlock(p).Code, site.Level,
                string.Join(" ", api.World.GetEntitiesAround(p.ToVec3d().Add(0.5, 0.5, 0.5), 1f, 1f).Select(e => e.Code.Path)));
        // Whatever could not be done is left, so that the next building can be tried
        if (left) { town.Built.Add(site); town.Site = null; work.Invalidate(town); }
    }

    private static void Give(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        string file = Path.Combine(GamePaths.DataPath, "give.txt");
        if (!File.Exists(file) || town.Storage.Count == 0 || TownStorage.Inventory(api.World, town.Storage[0]) == null) return;
        foreach (var line in File.ReadAllLines(file).Select(l => l.Split('=')).Where(l => l.Length == 2))
        {
            if (line[0].Trim() == "oven")
            {
                if (ChestMaker.Spot(api.World, town) is { } spot && BakeWork.Place(api.World, town, spot)) api.Logger.Notification(Soak + "Built an oven at {0} to try things out", spot);
                continue;
            }
            // raise=3 stakes and puts up the town's next three buildings at once, to see what happens in them
            if (line[0].Trim() == "raise" && int.TryParse(line[1], out int raise))
            {
                for (int i = 0; i < raise; i++) Raise(api, town);
                var staked = town.Site;
                town.Site = null;   // the small and great cellars wait while anything is staked
                DigCellars(api, town);
                town.Site ??= staked;
                api.Logger.Notification(Soak + "cellars after raising: staked {0}, work left {1}, small cellars {2}, great {3}", town.Site?.Building ?? "nothing",
                    mod.SiteWork?.HasWork(town), town.HomeCellars.Count, town.GreatCellar);
                continue;
            }
            // chest=2 sets down that many more chests to put things in
            if (line[0].Trim() == "chest" && int.TryParse(line[1], out int chests))
            {
                for (int i = 0; i < chests; i++)
                    if (api.World.GetBlock(new AssetLocation("game:chest-east")) is { } box && ChestMaker.Spot(api.World, town) is { } put)
                    {
                        api.World.BlockAccessor.SetBlock(box.BlockId, new BlockPos(put.X, put.Y, put.Z));
                        town.Storage.Add(put);
                        town.Owned.Add(put);
                    }
                api.Logger.Notification(Soak + "Set down chests to try things out; the town has {0}", town.Storage.Count);
                continue;
            }
            // plot=1 raises a soil plot, as on rocky ground
            if (line[0].Trim() == "plot") { mod.Areas?.TryPlot(town); continue; }
            // pen=N claims an animal yard at once, if there is no pen, and puts N young animals in it
            if (line[0].Trim() == "pen" && int.TryParse(line[1], out int young)) { PenWork.TryOut(api, mod, town, young); continue; }
            // camp=N puts the town's outcast camp N blocks east, to see it set up
            if (line[0].Trim() == "camp" && int.TryParse(line[1], out int off))
            {
                town.OutcastsRolled = true;
                town.Outcasts = new OutcastCampData { X = town.Center.X + off, Z = town.Center.Z };
                continue;
            }
            // spawn:wolf-eurasian-adult-male=1 lets that creature loose 24 blocks east of the town's middle
            if (line[0].Trim().StartsWith("spawn:") && int.TryParse(line[1], out int wild) && api.World.GetEntityType(new AssetLocation("game", line[0].Trim()[6..])) is { } type)
            {
                for (int i = 0; i < wild; i++)
                {
                    var beast = api.World.ClassRegistry.CreateEntity(type);
                    int x = town.Center.X + 24 + i, z = town.Center.Z;
                    beast.Pos.SetPos(x + 0.5, api.World.BlockAccessor.GetTerrainMapheightAt(new BlockPos(x, town.Center.Y, z)) + 1, z + 0.5);
                    api.World.SpawnEntity(beast);
                    api.Logger.Notification(Soak + "Let a {0} loose at {1}, {2}", type.Code.Path, x, z);
                }
                continue;
            }
            // water=30 digs a water source that many blocks west, for work that needs filling a bucket
            if (line[0].Trim() == "water" && int.TryParse(line[1], out int west) && api.World.GetBlock(new AssetLocation("game:water-still-7")) is { } still)
            {
                var ba = api.World.BlockAccessor;
                int x = town.Center.X - west, z = town.Center.Z + 20, y = ba.GetTerrainMapheightAt(new BlockPos(x, town.Center.Y, z));
                ba.SetBlock(0, new BlockPos(x, y, z));
                ba.SetBlock(still.BlockId, new BlockPos(x, y, z), BlockLayersAccess.Fluid);
                api.Logger.Notification(Soak + "Made a water source at {0}, {1}, {2} to try things out", x, y, z);
                continue;
            }
            // threat=60 lets a wolf loose that many blocks east and marks it, to see a guard go after it
            if (line[0].Trim() == "threat" && int.TryParse(line[1], out int away) && api.World.GetEntityType(new AssetLocation("game:wolf-eurasian-adult-male")) is { } wolf)
            {
                var beast = api.World.ClassRegistry.CreateEntity(wolf);
                int x = town.Center.X + away, z = town.Center.Z, y = api.World.BlockAccessor.GetTerrainMapheightAt(new BlockPos(x, town.Center.Y, z)) + 1;
                beast.Pos.SetPos(x + 0.5, y, z + 0.5);
                api.World.SpawnEntity(beast);
                Core.Threats.Mark(town.Threats, new TownFind { Kind = "wolf", Pos = new BlockCoord(x, y, z), Count = 1, Day = api.World.Calendar.TotalDays }, api.World.Calendar.TotalDays);
                api.Logger.Notification(Soak + "Marked a wolf at {0}, {1} to try things out", x, z);
                continue;
            }
            // wildbees=60 hangs a wild hive that many blocks east of the town's middle, seen by the town
            if (line[0].Trim() == "wildbees" && int.TryParse(line[1], out int east) && api.World.GetBlock(new AssetLocation("game:wildbeehive-medium")) is { } nest)
            {
                var ba = api.World.BlockAccessor;
                int x = town.Center.X + east, z = town.Center.Z, ground = ba.GetRainMapHeightAt(x, z);
                ba.SetBlock(nest.BlockId, new BlockPos(x, ground + 2, z));
                town.Finds.Add(new TownFind { Kind = Core.Exploration.WildBees, Pos = new BlockCoord(x, ground + 2, z), Count = 1, Day = api.World.Calendar.TotalDays });
                api.Logger.Notification(Soak + "Hung a wild hive at {0}, {1}, {2} to try things out", x, ground + 2, z);
                continue;
            }
            // swarm=1 fills an empty skep in the apiary, and ripen=1 makes the full ones ready, without the game's days of waiting
            if (line[0].Trim() is "swarm" or "ripen" && town.Apiary is { } apiary && BeeWork.Look(api.World.BlockAccessor, apiary) is { } places)
            {
                var ba = api.World.BlockAccessor;
                if (line[0].Trim() == "swarm" && places.empty.Count > 0
                    && api.World.GetBlock(ba.GetBlock(places.empty[0]).CodeWithVariant("type", "populated")) is { } filled)
                    ba.SetBlock(filled.BlockId, places.empty[0]);
                if (line[0].Trim() == "ripen")
                    foreach (var at in places.full)
                        if (ba.GetBlockEntity(at) is Vintagestory.GameContent.BlockEntityBeehive hiveEntity) hiveEntity.Harvestable = true;
                api.Logger.Notification(Soak + "{0}: {1} full, {2} empty, {3} bare before it", line[0].Trim(), places.full.Count, places.empty.Count, places.bare.Count);
                continue;
            }
            // noquern=1 takes the town's quern away, to see it made again
            if (line[0].Trim() == "noquern" && town.Quern is { } quern)
            {
                api.World.BlockAccessor.SetBlock(0, new BlockPos(quern.X, quern.Y, quern.Z));
                api.Logger.Notification(Soak + "Took the quern away to try things out");
                continue;
            }
            // hour=22 moves the clock on to that hour
            if (line[0].Trim() == "hour" && double.TryParse(line[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double to))
            {
                api.World.Calendar.Add((float)((to - api.World.Calendar.HourOfDay + 24) % 24));
                api.Logger.Notification(Soak + "Moved the clock on to hour {0}", to);
                continue;
            }
            // hurt=2 knocks that many people down, to try rescue
            if (line[0].Trim() == "hurt" && int.TryParse(line[1], out int fall))
            {
                foreach (var npc in town.Npcs.Take(fall).ToList())
                    if (((IServerWorldAccessor)api.World).LoadedEntities.TryGetValue(npc.EntityId, out var e) && e is EntityTownsperson down)
                        down.Die();
                continue;
            }
            // job:smith=1 brings in that many more people, fixed in that job
            if (line[0].Trim().StartsWith("job:") && int.TryParse(line[1], out int more) && Jobs.Parse(line[0].Trim()[4..]) is { Length: > 0 } job)
            {
                var system = api.ModLoader.GetModSystem<VintageTownsModSystem>();
                for (int i = 0; i < more; i++)
                {
                    var (npc, _) = system.Spawner!.CreateAndSpawn(town, new Vec3d(town.Center.X + 0.5 + town.Npcs.Count % 7 - 3, town.Center.Y + 1, town.Center.Z + 2.5 + town.Npcs.Count / 7));
                    npc.Job = job;
                    npc.JobPinned = true;
                    api.Logger.Notification(Soak + "{0} joins as a {1} to try things out", npc.Name, job);
                }
                continue;
            }
            if (line[0].Trim() == "hunters" && int.TryParse(line[1], out int extra))
            {
                for (int i = 0; i < extra; i++)
                {
                    var (npc, spawned) = mod.Spawner!.CreateAndSpawn(town, new Vec3d(town.Center.X + 0.5 + i, town.Center.Y + 1, town.Center.Z + 1.5));
                    // Gear in hand and bag: a spear for one, a bow and arrows for the next, a basket trap each
                    if (spawned is EntityTownsperson { Carry: { } bag, RightHandItemSlot: { } hand } tp)
                    {
                        ItemStack? Of(string path, int n)
                        {
                            var code = new AssetLocation("game", path);
                            if (api.World.GetItem(code) is { } made) return new ItemStack(made, n);
                            return api.World.GetBlock(code) is { Id: > 0 } block ? new ItemStack(block, n) : null;
                        }
                        hand.Itemstack = Of(i % 2 == 0 ? "spear-generic-flint" : "bow-crude", 1);
                        hand.MarkDirty();
                        if (i % 2 == 1 && Of("arrow-flint", 32) is { } arrows) TownStorage.GiveOrDrop(api.World, bag, arrows, spawned.Pos.XYZ);
                        if (Of("baskettrap-reed", 1) is { } trap) TownStorage.GiveOrDrop(api.World, bag, trap, spawned.Pos.XYZ);
                        tp.SaveCarry();
                        api.Logger.Notification(Soak + "{0} carries {1}, {2}", npc.Name, hand.Itemstack?.Collectible.Code.Path ?? "no weapon",
                            string.Join(", ", bag.Where(s => !s.Empty).Select(s => $"{s.StackSize} {s.Itemstack!.Collectible.Code.Path}")));
                    }
                    npc.Job = Jobs.Hunter;
                    npc.JobPinned = true;
                    npc.OnTrial = true;
                    npc.JobSetDay = api.World.Calendar.TotalDays;
                    api.Logger.Notification(Soak + "Added {0}, on trial as a hunter: hunts only and eats nothing", npc.Name);
                }
                continue;
            }
            var code = new AssetLocation("game", line[0].Trim());
            var item = (CollectibleObject?)api.World.GetItem(code) ?? api.World.GetBlock(code);
            // Into the store nearest the square: the first on the books may be a chest nobody can walk to
            var slot = town.Storage.OrderBy(c => c.DistanceSq(town.Center.X, town.Center.Y, town.Center.Z)).Select(c => TownStorage.Inventory(api.World, c)).Where(i => i != null).SelectMany(i => i!).FirstOrDefault(s => s.Empty);
            if (item == null || item.Id == 0 || slot == null || !int.TryParse(line[1], out int count)) continue;
            slot.Itemstack = new ItemStack(item, Math.Min(count, item.MaxStackSize));
            slot.MarkDirty();
            api.Logger.Notification(Soak + "Gave the town {0} {1} to try things out", slot.StackSize, code.Path);
        }
        File.Delete(file);
    }

    private static int figuresDay = -1;

    /// <summary>Once a game day: what is in the fields, what food there is and where, and how hungry people are (decision 563).</summary>
    private static void Figures(ICoreServerAPI api, TownData town, double perDay, int day)
    {
        var ba = api.World.BlockAccessor;
        var plots = new SortedDictionary<string, int>();
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas)
            for (int x = area.MinX; x < area.MinX + area.Width; x++)
                for (int z = area.MinZ; z < area.MinZ + area.Depth; z++)
                {
                    // The ground is at or a little below the marker posts
                    string what = "not tilled";
                    for (int y = area.CornerA.Y + 1; y >= area.CornerA.Y - 4; y--)
                    {
                        if (ba.GetBlockEntity(new BlockPos(x, y, z)) is not BlockEntityFarmland land) continue;
                        var above = ba.GetBlock(new BlockPos(x, y + 1, z));
                        what = above.Code?.Path.StartsWith("deadcrop") == true ? "dead" : land.GetCrop() is BlockCrop crop
                            ? crop.Variant["type"] + (land.HasRipeCrop() ? " ripe" : " growing") : "bare";
                        break;
                    }
                    plots[what] = plots.GetValueOrDefault(what) + 1;
                }
        api.Logger.Notification(Soak + "fields day {0}: {1}", day, plots.Count == 0 ? "none" : string.Join(", ", plots.Select(p => p.Value + " " + p.Key)));

        double Worth(IEnumerable<ItemSlot> slots) => slots.Where(s => !s.Empty).Sum(s => TownFood.Satiety(api.World, s.Itemstack, null) * s.StackSize) / perDay;
        var stores = town.Holdings.Select(at => TownStorage.Inventory(api.World, at)).Where(i => i != null).SelectMany(i => i!).ToList();
        var kinds = stores.Where(s => !s.Empty && TownFood.Satiety(api.World, s.Itemstack, null) > 0).GroupBy(s => s.Itemstack!.Collectible.Code.Path)
            .Select(g => (g.Key, days: Worth(g))).OrderByDescending(k => k.days);
        var people = town.Npcs.Select(n => api.World.GetEntityById(n.EntityId) as EntityTownsperson).Where(e => e != null).ToList();
        double bags = people.Sum(e => e!.Carry == null ? 0 : Worth(e.Carry));
        double beds = Worth(town.Npcs.Where(n => n.HasOwnChest).Select(n => TownStorage.Inventory(api.World, n.OwnChest)).Where(i => i != null).SelectMany(i => i!));
        var hunger = town.Npcs.Select(n => Needs.Hunger(n, api.World.Calendar.TotalHours)).DefaultIfEmpty(0).ToList();
        var temperature = ba.GetClimateAt(new BlockPos(town.Center.X, town.Center.Y, town.Center.Z), EnumGetClimateMode.NowValues)?.Temperature ?? 0f;
        api.Logger.Notification(Soak + "larder day {0}: {1:0.0} days for one person stored ({2}), {3:0.0} in bags, {4:0.0} in bed chests; hunger average {5:0.00}, worst {6:0.00}, {7} hungry; {8:0.0} degrees",
            day, Worth(stores), string.Join(", ", kinds.Take(10).Select(k => $"{k.Key} {k.days:0.0}")), bags, beds, hunger.Average(), hunger.Max(), hunger.Count(h => h >= 0.6), temperature);

        // What there is to hunt: without a player the game may put no animals out at all
        api.Logger.Notification(Soak + "animals day {0}: {1}", day, HunterWork.About(api.World, new Vec3d(town.Center.X, town.Center.Y, town.Center.Z), Core.Hunting.Range));
    }

    private static void Snapshot(ICoreServerAPI api, VintageTownsModSystem mod, TownData town, double ran,
        Dictionary<string, (double x, double z, int still)> was, HashSet<(double, string)> logged)
    {
        var cal = api.World.Calendar;
        api.Logger.Notification(Soak + "---- {0:0} min, day {1:0.00}, hour {2:0.0}: {3} people, {4:0.#} days of food, {5} buildings done, {6} storage, {7} stacks, {8}",
            ran, cal.TotalDays - town.FoundedTotalDays, cal.HourOfDay, town.Npcs.Count,
            town.FoodDaysNow > 999 ? -1 : town.FoodDaysNow, town.Built.Count, town.Storage.Count, town.Stacks.Count, cal.PrettyDate());

        double perDay = mod.Config.SatietyPerDay;
        string ledger = Tally.Take(perDay);
        if (ledger != "") api.Logger.Notification(Soak + "ledger day {0}: {1}", (int)(cal.TotalDays - town.FoundedTotalDays), ledger);
        int day = (int)(cal.TotalDays - town.FoundedTotalDays);
        if (day != figuresDay) { figuresDay = day; Figures(api, town, perDay, day); }

        foreach (var npc in town.Npcs)
        {
            var who = api.World.GetEntityById(npc.EntityId) as EntityTownsperson;
            if (who == null) { api.Logger.Notification(Soak + "who {0} [{1}] NOT LOADED", npc.Name, npc.Job); continue; }
            var pos = who.Pos;
            was.TryGetValue(npc.Id, out var last);
            int still = was.ContainsKey(npc.Id) && Math.Abs(pos.X - last.x) < 1.5 && Math.Abs(pos.Z - last.z) < 1.5 ? last.still + 1 : 0;
            was[npc.Id] = (pos.X, pos.Z, still);
            string carry = string.Join(", ", (who.Carry?.Where(s => !s.Empty) ?? Enumerable.Empty<ItemSlot>())
                .Select(s => $"{s.StackSize} {s.Itemstack!.Collectible.Code.Path}"));
            api.Logger.Notification(Soak + "who {0} [{1}] at {2:0},{3:0},{4:0} still {5} hunger {6:0.00}{7}: {8}{9}",
                npc.Name, npc.Job, pos.X - town.Center.X, pos.Y - town.Center.Y, pos.Z - town.Center.Z, still,
                Needs.Hunger(npc, cal.TotalHours), who.Alive ? "" : " DEAD", who.Status, carry == "" ? "" : " | carrying " + carry);
        }

        var held = new SortedDictionary<string, int>();
        foreach (var at in town.Holdings)
        {
            if (api.World.BlockAccessor.GetBlockEntity(new BlockPos(at.X, at.Y, at.Z)) is not IBlockEntityContainer box) continue;
            foreach (var slot in box.Inventory.Where(s => !s.Empty))
            {
                var code = slot.Itemstack!.Collectible.Code.Path;
                held[code] = held.GetValueOrDefault(code) + slot.StackSize;
            }
        }
        if (mod.Gathering != null) api.Logger.Notification(Soak + "around: {0}", mod.Gathering.Describe(town));
        var orders = mod.CraftOrders.For(town).Select(o => o.RecipeId).ToList();
        if (orders.Count > 0) api.Logger.Notification(Soak + "orders: {0}", string.Join(", ", orders));
        if (town.Yards.Count > 0) api.Logger.Notification(Soak + "spoil: {0}", SpoilWork.State(api.World, town));
        if (town.Finds.Count > 0)
            api.Logger.Notification(Soak + "finds: {0}", string.Join(", ", town.Finds.GroupBy(f => f.Kind).OrderBy(g => g.Key)
                .Select(g => $"{g.Key} x{g.Count()} (nearest {g.Min(f => System.Math.Abs(f.Pos.X - town.Center.X) + System.Math.Abs(f.Pos.Z - town.Center.Z))})")));
        if (town.Npcs.Any(n => n.Job == Jobs.Tailor))
        {
            var barrels = TanningWork.Read(api.World, town);
            var stock = TanningWork.Stock(api.World, town, new Vintagestory.API.Common.InventoryGeneric(1, "soak", null, api));
            var next = Core.Tanning.Next(barrels, stock, town.Quern != null);
            api.Logger.Notification(Soak + "tanning: barrels {0} ({1}); next {2}; water at {3}",
                town.Barrels.Count, string.Join(", ", barrels.Select(b => $"{b.Key}: {b.Value}")), next?.ToString() ?? "nothing", WaterWork.Source(api.World, town)?.ToString() ?? "none");
        }
        api.Logger.Notification(Soak + "held: {0}", held.Count == 0 ? "nothing" : string.Join(", ", held.Select(h => $"{h.Value} {h.Key}")));
        if (mod.Piles != null && town.Pile != null) api.Logger.Notification(Soak + "pile: {0}", mod.Piles.Describe(town).Replace("\n", " / "));
        foreach (var house in town.Npcs.Where(n => n.HasHome).GroupBy(n => n.Home))
            api.Logger.Notification(Soak + "family house at {0}, {1}: {2}; others sleeping there: {3}", house.Key.X, house.Key.Z,
                string.Join(", ", house.Select(n => $"{n.Name} {(n.HasBed && Core.Households.OwnBed(town, n, n.Bed) ? "in it" : "not in it")}")),
                town.Npcs.Count(n => n.HasBed && !(n.HasHome && n.Home.Equals(house.Key)) && Core.Households.Reserved(town, n.Bed)));
        if (mod.SiteWork != null && town.Site != null) api.Logger.Notification(Soak + "site: {0}", mod.SiteWork.Describe(town).Replace("\n", " / "));
        if (town.Cellar is { } hatch && mod.Roads != null && CellarWork.Next(api.World.BlockAccessor, town) is var step && step.stage != CellarWork.Stage.Done)
            api.Logger.Notification(Soak + "cellar: {0} at {1} (hatch {2}), supplied {3}; road cells {4}, tidy {5}", step.stage, step.pos, hatch,
                CellarWork.Supplied(api, town, step.stage), mod.Roads.Remaining(town).cells.Count, mod.Roads.HasTidy(town));
        foreach (var entry in town.History)
            if (logged.Add((entry.TotalDays, entry.Text))) api.Logger.Notification(Soak + "history: {0}", entry.Text);
    }
}
