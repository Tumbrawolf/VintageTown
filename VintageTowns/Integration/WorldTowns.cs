using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using VintageTowns.Core;

namespace VintageTowns.Integration;

/// <summary>
/// The towns a new world starts with (decision 655): founded one at a time with nobody needed near, and remembered in the save
/// so that a restart carries on and a town is never founded twice.
/// </summary>
public class WorldTowns
{
    private const string Key = "vintagetowns:worldtowns";
    private readonly ICoreServerAPI api;
    private readonly VintageTownsModSystem mod;
    private List<WorldTownPlan.Spot>? waiting;
    private bool busy;

    public WorldTowns(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        this.api = api;
        this.mod = mod;
        if (Environment.GetEnvironmentVariable("VINTAGETOWNS_DEVTEST") is { Length: > 0 }) return;   // a test run founds its own
        api.Event.RegisterGameTickListener(_ => Run(), 10_000);
    }

    private void Save() => api.WorldManager.SaveGame.StoreData(Key, SerializerUtil.Serialize(string.Join(";", waiting!.Select(s => $"{s.Name},{s.X},{s.Z},{s.Built},{s.Tries}"))));

    private List<WorldTownPlan.Spot> Load()
    {
        if (api.WorldManager.SaveGame.GetData(Key) is { } saved)
            return SerializerUtil.Deserialize<string>(saved).Split(';', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Split(',')).Select(p => new WorldTownPlan.Spot(p[0], int.Parse(p[1]), int.Parse(p[2]), p.Length > 3 ? int.Parse(p[3]) : 0, p.Length > 4 ? int.Parse(p[4]) : 0)).ToList();
        // Only a world just made: one that has been played in already is left as it is
        if (!api.WorldManager.SaveGame.IsNew) return new();
        var spawn = api.World.DefaultSpawnPosition.AsBlockPos;
        return WorldTownPlan.Plan(spawn.X, spawn.Z, api.World.Seed, mod.Config.SpawnTown, mod.Config.ScatteredTowns, mod.Config.TownSpacing,
            mod.Config.BuiltTownChance, mod.Config.BuiltTownDistance);
    }

    private void Run()
    {
        if (busy || mod.Founding == null) return;
        if (waiting == null) { waiting = Load(); Save(); }
        if (waiting.Count == 0) return;
        var spot = waiting[0];
        if (mod.Towns.FindByName(spot.Name) != null) { Done(spot); return; }
        busy = true;
        var near = new BlockPos(spot.X, api.World.BlockAccessor.GetRainMapHeightAt(spot.X, spot.Z) + 1, spot.Z);
        api.Logger.Notification("[VintageTowns] A new world: founding {0}", spot.Name);
        void Ended(Core.Data.TownData? town, string note)
        {
            if (town == null) api.Logger.Warning("[VintageTowns] {0} was not founded: {1}", spot.Name, note);
            else
            {
                town.BuildUp = spot.Built;
                town.Unseen = true;
                // The town by spawn is the player's to watch grow; the scattered ones have years behind them (decision 693)
                var from = api.World.DefaultSpawnPosition.AsBlockPos;
                if (mod.Config.SimulatedPasts && WorldTownPlan.Apart(from.X, from.Z, spot.X, spot.Z) > WorldTownPlan.FromSpawn + 1)
                    PastWork.Give(api, mod, town, WorldTownPlan.Apart(from.X, from.Z, town.Center.X, town.Center.Z), api.World.Rand.NextDouble() < mod.Config.RuinChance);
                api.Logger.Notification("[VintageTowns] {0} founded at {1}, to start {2}.{3}", spot.Name, town.Center,
                    spot.Built == WorldTownPlan.Full ? "fully built" : spot.Built == WorldTownPlan.Partly ? "partly built" : "new", note);
            }
            busy = false;
            if (town == null && spot.Tries < WorldTownPlan.MostTries) Elsewhere(spot);
            else Done(spot);
        }
        // Enough towns are living already
        if (mod.Towns.Towns.Count(t => t.Npcs.Count > 0) >= mod.Config.TownLimit) { busy = false; return; }
        // Land away from spawn is not loaded, so there is always a search, which loads it
        bool FarEnough(int x, int z) => mod.Towns.Towns.All(t => WorldTownPlan.Apart(t.Center.X, t.Center.Z, x, z) >= mod.Config.TownSpacing);
        if (mod.Founding.Found(spot.Name, near, Ended, WorldSearch, FarEnough) is { } now) Ended(now.town, now.note);
    }

    private const int WorldSearch = 576;

    /// <summary>Puts a town that found no land further out, to be tried in its turn.</summary>
    private void Elsewhere(WorldTownPlan.Spot spot)
    {
        var spawn = api.World.DefaultSpawnPosition.AsBlockPos;
        waiting!.Remove(spot);
        var others = mod.Towns.Towns.Select(t => (t.Center.X, t.Center.Z)).Concat(waiting.Select(s => (s.X, s.Z))).ToList();
        waiting.Add(WorldTownPlan.Again(spot, spawn.X, spawn.Z, others, mod.Config.TownSpacing));
        Save();
    }

    private void Done(WorldTownPlan.Spot spot)
    {
        waiting!.Remove(spot);
        Save();
    }
}
