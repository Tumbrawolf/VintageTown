using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// A fallen town, whenever its land is in: worn as far as the years say, and settled again when its day comes, unless a player has
/// made it theirs (decision 710).
/// </summary>
public static class RuinWork
{
    private const int Tall = 9;

    public static void Run(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (town.Fallen == 0) return;
        var ba = api.World.BlockAccessor;
        int today = (int)api.World.Calendar.TotalDays, year = Math.Max(1, api.World.Calendar.DaysPerYear);
        var buildings = town.Built.Append(town.Site).Where(b => b is { Level: > 0 }).Select(b => b!).ToList();
        if (ba.GetChunkAtBlockPos(new BlockPos(town.Center.X, town.Center.Y, town.Center.Z)) == null
            || buildings.Any(b => ba.GetChunkAtBlockPos(new BlockPos(b.Area.X, b.Level, b.Area.Z)) == null
                || ba.GetChunkAtBlockPos(new BlockPos(b.Area.X + b.Area.Width - 1, b.Level, b.Area.Z + b.Area.Depth - 1)) == null))
            return;

        int stage = Ruins.Stage(town.Fallen, today, year);
        if (stage > town.RuinStage)
        {
            if (town.RuinStage == 0) Empty(api, town);
            Wear(api, town, buildings, stage);
            town.RuinStage = stage;
            api.Logger.Notification("[VintageTowns] {0}: a ruin, worn {1} time(s) over", town.Name, stage);
        }
        if (town.ResettleDay == 0)
            town.ResettleDay = Ruins.GoodSite(WaterNear(ba, town), WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas.Any(),
                town.Mine != null || town.Finds.Any(f => f.Kind.EndsWith(" ore", StringComparison.Ordinal) || f.Kind.Contains("copper") || f.Kind.Contains("tin")))
                ? Ruins.ResettleDay(Math.Max(town.Fallen, today - year), year, api.World.Rand) : -1;   // one long fallen is not filled at once
        if (town.ResettleDay > 0 && today >= town.ResettleDay && mod.Towns.Towns.Count(t => t.Npcs.Count > 0) < mod.Config.TownLimit && !PlayerUses(ba, town, buildings)) Settle(api, mod, town);
    }

    /// <summary>Most of what was stored has gone; a little is left to be found.</summary>
    private static void Empty(ICoreServerAPI api, TownData town)
    {
        foreach (var at in town.Holdings.Distinct())
        {
            if (TownStorage.Inventory(api.World, at) is not { } inventory) continue;
            int n = 0;
            foreach (var slot in inventory)
            {
                n++;
                if (slot.Empty || !Ruins.Gone(at.X, at.Y + n, at.Z, 1, 1 - Ruins.Kept)) continue;
                slot.Itemstack = null;
                slot.MarkDirty();
            }
        }
    }

    private static void Wear(ICoreServerAPI api, TownData town, List<BuildSiteData> buildings, int stage)
    {
        var ba = api.World.BlockAccessor;
        var grass = api.World.GetBlock(new AssetLocation("game:tallgrass-medium-free"));
        foreach (var b in buildings)
            for (int x = b.Area.X - 1; x <= b.Area.X + b.Area.Width; x++)
                for (int z = b.Area.Z - 1; z <= b.Area.Z + b.Area.Depth; z++)
                {
                    for (int y = b.Level + Tall; y > b.Level; y--)
                    {
                        var pos = new BlockPos(x, y, z);
                        string path = ba.GetBlock(pos).Code?.Path ?? "";
                        double chance = path.StartsWith("slantedroofing") || path.StartsWith("thatch") || path.StartsWith("hay-") ? Ruins.Roof
                            : path.StartsWith("planks-") || path.StartsWith("rammed") || path.StartsWith("cobblestone-") ? Ruins.Wall
                            : path.StartsWith("door-") ? Ruins.Door
                            : path.StartsWith("torch") || path.StartsWith("lantern") ? 1 : 0;
                        if (chance > 0 && Ruins.Gone(x, y, z, stage, chance)) ba.SetBlock(0, pos);
                    }
                    // Grass comes up through the floors from the second year
                    var over = new BlockPos(x, b.Level + 1, z);
                    if (stage > 1 && grass != null && ba.GetBlock(over).Id == 0 && ba.GetBlock(over.DownCopy()).SideSolid[BlockFacing.UP.Index]
                        && Ruins.Gone(x, 1, z, stage - 1, Ruins.Overgrowth)) ba.SetBlock(grass.BlockId, over);
                }
        // And from the second year young trees take root in and around the buildings (decision 691)
        if (stage > 1)
            foreach (var b in buildings)
                for (int x = b.Area.X - 3; x <= b.Area.X + b.Area.Width + 2; x++)
                    for (int z = b.Area.Z - 3; z <= b.Area.Z + b.Area.Depth + 2; z++)
                    {
                        if (!Ruins.Gone(x, 3, z, stage - 1, Ruins.Trees)) continue;
                        var wood = (((x * 31 + z) % 3 + 3) % 3) switch { 0 => "oak", 1 => "birch", _ => "pine" };
                        if (api.World.GetBlock(new AssetLocation("game", $"sapling-{wood}-free")) is not { } sapling) continue;
                        for (int y = b.Level + 2; y >= b.Level - 2; y--)
                        {
                            var ground = new BlockPos(x, y, z);
                            if (ba.GetBlock(ground).Code?.Path is not { } under || !(under.StartsWith("soil-") || under.StartsWith("forestfloor"))) continue;
                            var over = ground.UpCopy();
                            if (ba.GetBlock(over).Id == 0 || ba.GetBlock(over).Code?.Path.StartsWith("tallgrass") == true) ba.SetBlock(sapling.BlockId, over);
                            break;
                        }
                    }
        // The fields run wild
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Farm).areas)
            for (int x = area.MinX; x <= area.MaxX; x++)
                for (int z = area.MinZ; z <= area.MaxZ; z++)
                {
                    var over = new BlockPos(x, FieldPlanner.SurfaceY(area) + 1, z);
                    if (ba.GetChunkAtBlockPos(over) == null || ba.GetBlock(over) is not Vintagestory.GameContent.BlockCrop) continue;
                    ba.SetBlock(grass != null && Ruins.Gone(x, 2, z, stage, 0.6) ? grass.BlockId : 0, over);
                }
    }

    private static bool WaterNear(IBlockAccessor ba, TownData town)
    {
        var p = new BlockPos(0, 0, 0);
        for (int x = town.Center.X - 64; x <= town.Center.X + 64; x += 3)
            for (int z = town.Center.Z - 64; z <= town.Center.Z + 64; z += 3)
            {
                if (ba.GetChunkAtBlockPos(p.Set(x, 1, z)) == null) continue;
                if (ba.GetBlock(p.Set(x, ba.GetRainMapHeightAt(x, z), z), BlockLayersAccess.Fluid).Code?.Path.StartsWith("water-") == true) return true;
            }
        return false;
    }

    /// <summary>A bed or a container in one of its buildings that is not the town's own: someone has moved in.</summary>
    private static bool PlayerUses(IBlockAccessor ba, TownData town, List<BuildSiteData> buildings)
    {
        foreach (var b in buildings)
            for (int x = b.Area.X; x < b.Area.X + b.Area.Width; x++)
                for (int z = b.Area.Z; z < b.Area.Z + b.Area.Depth; z++)
                    for (int y = b.Level + 1; y <= b.Level + 3; y++)
                    {
                        var path = ba.GetBlock(new BlockPos(x, y, z)).Code?.Path;
                        if (path == null || !(path.StartsWith("bed-") && path.Contains("-head-") || path.StartsWith("chest-") || path.StartsWith("storagevessel-"))) continue;
                        if (!town.Owned.Contains(new BlockCoord(x, y, z))) return true;
                    }
        return false;
    }

    /// <summary>One to five people move in, mostly strangers, with a new town's supplies (decisions 684, 690, 706).</summary>
    private static void Settle(ICoreServerAPI api, VintageTownsModSystem mod, TownData town)
    {
        if (mod.Spawner is not { } spawner) return;
        var rand = api.World.Rand;
        var ground = new BlockPos(town.Center.X, town.Center.Y, town.Center.Z);
        var at = new Vec3d(ground.X + 0.5, api.World.BlockAccessor.GetTerrainMapheightAt(ground) + 1, ground.Z + 0.5);
        town.Fallen = town.RuinStage = town.ResettleDay = 0;
        town.FoundingOwed = true;
        int count = 1 + rand.Next(Ruins.MostSettlers);
        for (int i = 0; i < count; i++)
        {
            var (npc, _) = spawner.CreateAndSpawn(town, at);
            // Now and then it is someone who lived here before, come back
            if (town.Camped.Count > 0 && rand.NextDouble() < Ruins.Returning)
            {
                var old = town.Camped[rand.Next(town.Camped.Count)];
                town.Camped.Remove(old);
                var parts = old.Split(' ', 2);
                npc.Name = parts[0];
                if (parts.Length > 1) npc.Family = parts[1];
                TownRegistry.Record(town, api.World.Calendar.TotalDays, $"{old} came back to {town.Name}.", lasting: true);
            }
        }
        TownRegistry.Record(town, api.World.Calendar.TotalDays, $"{count} settler(s) moved into the ruins of {town.Name}.", lasting: true);
        api.Logger.Notification("[VintageTowns] {0}: {1} settler(s) moved into the ruins", town.Name, count);
    }
}
