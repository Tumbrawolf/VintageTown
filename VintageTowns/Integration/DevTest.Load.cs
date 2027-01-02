using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// VINTAGETOWNS_DEVTEST=load: the many-towns load test (decision 269). Founds towns of 25 people, awake with nobody near, and at
/// 1, 2 and 4 towns writes down what the server's main thread spends on a tick. Then lets them all sleep and times the
/// days they live through. Run with tools/townrun.ps1 -Mode load on a fresh name.
/// </summary>
public static partial class DevTest
{
    private const int LoadPeople = 25, LoadApart = 640, SettleSeconds = 60, MeasureSeconds = 120, SleptDays = 10;
    private static readonly int[] LoadSteps = { 0, 1, 2, 4 };   // 8 and 16 once four keeps up
    /// <summary>VINTAGETOWNS_DEVTEST=profile: one town, with every tick's breakdown written to the log while it is measured.</summary>
    private static readonly int[] ProfileSteps = { 1 };

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    private static TimeSpan MainThreadTime(uint id)
    {
        using var process = Process.GetCurrentProcess();
        return process.Threads.Cast<ProcessThread>().FirstOrDefault(t => t.Id == id)?.TotalProcessorTime ?? TimeSpan.Zero;
    }

    private static void StartLoad(ICoreServerAPI api, VintageTownsModSystem mod, bool profile)
    {
        var steps = profile ? ProfileSteps : LoadSteps;
        mod.Config.SleepDistance = 0;
        // Where the time goes in a stalled tick. Switched on before the first tick: switching it mid-tick crashes the game.
        api.World.FrameProfiler.PrintSlowTicksThreshold = 200;
        api.World.FrameProfiler.Enabled = api.World.FrameProfiler.PrintSlowTicks = true;
        mod.DebugAi = false;
        if (mod.Walkers != null) mod.Walkers.Debug = false;
        SleepDecline.StayShare = 1;   // twenty-five on a five-person larder: nobody walks out in the middle of a measurement
        var spawn = api.World.DefaultSpawnPosition.AsBlockPos;
        var towns = new List<TownData>();
        var intervals = new List<double>();
        var clock = Stopwatch.StartNew();
        uint main = 0;
        double last = 0, since = 0, cpuFrom = 0, mainFrom = 0;
        int step = 0, founding = 0, sleptFrom = 0;
        string phase = "found";

        void Found()
        {
            int i = towns.Count;
            var at = new BlockPos(spawn.X + (i % 4) * LoadApart, spawn.Y, spawn.Z + (i / 4) * LoadApart);
            int reach = Core.Layout.TownSite.Reach + Core.Layout.TownSite.Timber;
            founding = 1;
            api.WorldManager.LoadChunkColumnPriority((at.X - reach) / 32, (at.Z - reach) / 32, (at.X + reach) / 32, (at.Z + reach) / 32, new ChunkLoadOptions
            {
                KeepLoaded = true,
                OnLoaded = () =>
                {
                    var near = new BlockPos(at.X, api.World.BlockAccessor.GetRainMapHeightAt(at.X, at.Z) + 1, at.Z);
                    void Done(TownData? town, string note)
                    {
                        if (town == null) { api.Logger.Notification(Soak + "LOAD no town: {0}", note); founding = 0; return; }
                        var rng = new Random(towns.Count);
                        while (town.Npcs.Count < LoadPeople && mod.Spawner is { } spawner)
                        {
                            string gender = spawner.RandomGender();
                            var npc = mod.Towns.AddNpc(town, spawner.RandomName(town, gender), gender, api.World.Calendar.TotalHours);
                            var ground = new BlockPos(town.Center.X + rng.Next(-6, 7), town.Center.Y, town.Center.Z + rng.Next(-6, 7));
                            spawner.Spawn(town, npc, new Vec3d(ground.X + 0.5, api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1, ground.Z + 0.5));
                        }
                        foreach (var at_ in town.Storage.Take(4))
                        {
                            if (TownStorage.Inventory(api.World, at_) is not { } chest) continue;
                            foreach (var slot in chest.Where(s => s.Empty).Take(6))
                            {
                                if (api.World.GetItem(new AssetLocation("game:redmeat-cured")) is { } meat) slot.Itemstack = new ItemStack(meat, 64);
                                slot.MarkDirty();
                            }
                        }
                        towns.Add(town);
                        api.Logger.Notification(Soak + "LOAD town {0} founded at {1} with {2} people", towns.Count, town.Center, town.Npcs.Count);
                        founding = 0;
                    }
                    if (mod.Founding!.Found("Load" + (towns.Count + 1), near, Done) is { } now) Done(now.town, now.note);
                },
            });
        }

        api.Event.RegisterGameTickListener(_ =>
        {
            double now = clock.Elapsed.TotalSeconds;
            if (main == 0) main = GetCurrentThreadId();
            if (phase == "measure") intervals.Add((now - last) * 1000);
            last = now;
        }, 1);

        api.Event.RegisterGameTickListener(_ =>
        {
            double now = clock.Elapsed.TotalSeconds;
            using var process = Process.GetCurrentProcess();
            if (System.IO.File.Exists(System.IO.Path.Combine(Vintagestory.API.Config.GamePaths.DataPath, "stop"))) { api.Server.ShutDown(); return; }
            switch (phase)
            {
                case "found":
                    if (towns.Count < steps[step]) { if (founding == 0) Found(); return; }
                    phase = "settle"; since = now;
                    return;
                case "settle":
                    if (now - since < SettleSeconds) return;
                    phase = "measure"; since = now; intervals.Clear();
                    if (profile) api.World.FrameProfiler.PrintSlowTicksThreshold = 1;
                    cpuFrom = process.TotalProcessorTime.TotalMilliseconds; mainFrom = MainThreadTime(main).TotalMilliseconds;
                    return;
                case "measure":
                    if (now - since < MeasureSeconds || intervals.Count < 2) return;
                    double wall = (now - since) * 1000, busy = MainThreadTime(main).TotalMilliseconds - mainFrom;
                    var sorted = intervals.OrderBy(v => v).ToList();
                    int bodies = api.World.LoadedEntities.Values.Count(e => e is EntityTownsperson);
                    api.Logger.Notification(Soak + "LOAD awake: {0} towns, {1} bodies | main thread {2:0.0} ms of each tick, busy {3:0}% | tick every {4:0.0} ms, 95th {5:0.0}, worst {6:0} | {7:0.00} cores | {8} MB",
                        towns.Count, bodies, busy / intervals.Count, busy / wall * 100, sorted.Average(), sorted[(int)(sorted.Count * 0.95)], sorted[^1],
                        (process.TotalProcessorTime.TotalMilliseconds - cpuFrom) / wall, process.WorkingSet64 / (1024 * 1024));
                    api.World.FrameProfiler.PrintSlowTicksThreshold = 200;
                    if (++step < steps.Length) { phase = "found"; return; }
                    mod.Config.SleepDistance = 200;
                    phase = "falling"; since = now;
                    return;
                case "falling":
                    if (towns.Any(t => t.Sleep == null) && now - since < 300) return;
                    SleepWork.SpentMs = 0; SleepWork.DaysLived = 0;
                    sleptFrom = (int)api.World.Calendar.TotalDays;
                    api.World.Calendar.Add(SleptDays * api.World.Calendar.HoursPerDay);
                    phase = "sleeping"; since = now;
                    return;
                case "sleeping":
                    if (towns.Any(t => t.Sleep != null && t.Sleep.Day < sleptFrom + SleptDays) && now - since < 300) return;
                    api.Logger.Notification(Soak + "LOAD asleep: {0} of {1} towns slept; {2} town-days lived in {3:0} ms, {4:0.00} ms each, caught up in {5:0.0} s",
                        towns.Count(t => t.Sleep != null), towns.Count, SleepWork.DaysLived, SleepWork.SpentMs, SleepWork.SpentMs / Math.Max(1, SleepWork.DaysLived), now - since);
                    api.Logger.Notification(Soak + "Done after {0:0} minutes; shutting down.", now / 60);
                    phase = "done";
                    api.Server.ShutDown();
                    return;
            }
        }, 1000);
    }
}
