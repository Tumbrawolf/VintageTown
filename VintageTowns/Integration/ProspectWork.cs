using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>Reading the ground as a prospector does (decision 586).</summary>
public static class ProspectWork
{
    private static MethodInfo? probe;
    private static bool broken;

    /// <summary>
    /// What a prospecting pick's density search would tell of a place: the game's own sums, which it only runs for a player, called
    /// directly. Nothing when the game no longer has them.
    /// </summary>
    public static List<(string ore, double factor)> Read(IWorldAccessor world, BlockPos at)
    {
        var found = new List<(string, double)>();
        if (broken || world.GetItem(new AssetLocation("game:prospectingpick-copper")) is not ItemProspectingPick pick) return found;
        try
        {
            probe ??= typeof(ItemProspectingPick).GetMethod("GenProbeResults", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            var reading = probe?.Invoke(pick, new object[] { world, at.Copy() });
            if (reading == null) return found;
            var ores = (System.Collections.IDictionary)reading.GetType().GetField("OreReadings")!.GetValue(reading)!;
            foreach (System.Collections.DictionaryEntry e in ores)
            {
                double factor = (double)e.Value!.GetType().GetField("TotalFactor")!.GetValue(e.Value)!;
                if (factor >= Prospecting.Mention) found.Add(((string)e.Key, factor));
            }
        }
        catch (Exception e)
        {
            broken = true;
            world.Logger.Warning("[VintageTowns] Prospectors cannot take readings in this game version: {0}", (e.InnerException ?? e).Message);
        }
        return found;
    }

    /// <summary>The rock under the soil at a place, or nothing when none is close under it.</summary>
    public static string Rock(IBlockAccessor ba, int x, int z)
    {
        var p = new BlockPos(x, 0, z);
        int top = ba.GetRainMapHeightAt(x, z);
        for (int down = 0; down <= 12; down++)
        {
            p.Y = top - down;
            if (ba.GetBlock(p).Code?.Path is { } path && path.StartsWith("rock-")) return path.Substring(5);
        }
        return "";
    }
}
