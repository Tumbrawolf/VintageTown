using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Finding townspeople (decision 397): a tall coloured column over a person that follows them, shown to the player who asked, for
/// a few minutes. Several people can be shown at once, in the colour of their job.
/// </summary>
public class NpcBeacons
{
    private const int FirstSlot = 4900, MaxBeacons = 24, Height = 70;
    private const long ShowForMs = 3 * 60_000;

    private readonly ICoreServerAPI api;
    private readonly Dictionary<string, (HashSet<string> npcIds, long untilMs, int shown)> byPlayer = new();

    /// <summary>A colour for each job (decision 440), matching the work area colours where there is one.</summary>
    private static (string name, int color) Look(string job)
    {
        var (name, r, g, b) = job switch
        {
            Jobs.Farmer => ("yellow", 230, 200, 40),
            Jobs.Gatherer => ("purple", 170, 90, 220),
            Jobs.Woodcutter => ("green", 60, 190, 60),
            Jobs.Builder => ("orange", 250, 130, 20),
            Jobs.Digger => ("brown", 130, 80, 40),
            Jobs.Prospector => ("red", 230, 50, 50),
            Jobs.Scout => ("blue", 60, 130, 220),
            Jobs.Hunter => ("pink", 240, 110, 170),
            Jobs.Potter => ("teal", 40, 180, 170),
            Jobs.Cook => ("cyan", 90, 220, 240),
            Jobs.Crafter => ("grey", 140, 140, 150),
            Jobs.Miner => ("maroon", 150, 40, 70),
            Jobs.Smith => ("black", 40, 40, 40),
            Jobs.Tailor => ("lime", 160, 240, 60),
            Jobs.Guard => ("navy", 40, 50, 150),
            _ => ("white", 230, 230, 230),
        };
        return (name, ColorUtil.ColorFromRgba(r, g, b, 200));
    }

    public NpcBeacons(ICoreServerAPI api) => this.api = api;

    public void Show(IServerPlayer player, IEnumerable<NpcData> people)
    {
        byPlayer[player.PlayerUID] = (people.Select(p => p.Id).ToHashSet(), api.World.ElapsedMilliseconds + ShowForMs, byPlayer.TryGetValue(player.PlayerUID, out var b) ? b.shown : 0);
        Tick();
    }

    public void Stop(IServerPlayer player)
    {
        if (!byPlayer.TryGetValue(player.PlayerUID, out var b)) return;
        Clear(player, b.shown, 0);
        byPlayer.Remove(player.PlayerUID);
    }

    private void Clear(IServerPlayer player, int from, int to)
    {
        for (int i = to; i < from; i++)
            api.World.HighlightBlocks(player, FirstSlot + i, new List<BlockPos>(), Vintagestory.API.Client.EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cube);
    }

    public void Tick()
    {
        long now = api.World.ElapsedMilliseconds;
        foreach (var uid in byPlayer.Keys.ToList())
        {
            var (ids, until, shown) = byPlayer[uid];
            var player = api.World.AllOnlinePlayers.OfType<IServerPlayer>().FirstOrDefault(p => p.PlayerUID == uid);
            if (player == null) { byPlayer.Remove(uid); continue; }
            if (now > until) { Clear(player, shown, 0); byPlayer.Remove(uid); continue; }

            int n = 0;
            var mod = api.ModLoader.GetModSystem<VintageTownsModSystem>();
            foreach (var tp in api.World.LoadedEntities.Values.OfType<EntityTownsperson>())
            {
                if (!ids.Contains(tp.NpcId) || n >= MaxBeacons) continue;
                var p = tp.Pos.AsBlockPos;
                api.World.HighlightBlocks(player, FirstSlot + n,
                    new List<BlockPos> { new BlockPos(p.X, p.Y, p.Z), new BlockPos(p.X + 1, p.Y + Height, p.Z + 1) },
                    new List<int> { Look(mod.Towns.FindNpc(tp.TownId, tp.NpcId)?.npc.Job ?? "").color }, Vintagestory.API.Client.EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cube, 1f);
                n++;
            }
            Clear(player, shown, n);
            byPlayer[uid] = (ids, until, n);
        }
    }

    private static string Label(NpcData npc) => $"{Core.Couples.FullName(npc)} ({Jobs.Describe(npc.Job)}, {Look(npc.Job).name})";

    /// <summary>Where each of these people is, for the player: spawn-relative coordinates (as on the map), how far, which way, and what they are doing.</summary>
    public string Describe(IServerPlayer player, IEnumerable<NpcData> people)
    {
        var loaded = api.World.LoadedEntities.Values.OfType<EntityTownsperson>().ToDictionary(e => e.NpcId, e => e, StringComparer.Ordinal);
        var lines = new List<string>();
        var me = player.Entity.Pos;
        foreach (var npc in people)
        {
            if (!loaded.TryGetValue(npc.Id, out var tp)) { lines.Add($"{Label(npc)}: not in loaded land (too far away to see)"); continue; }
            var at = tp.Pos.AsBlockPos;
            double dx = tp.Pos.X - me.X, dz = tp.Pos.Z - me.Z;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            string[] points = { "east", "south-east", "south", "south-west", "west", "north-west", "north", "north-east" };
            string way = points[(int)Math.Round(Math.Atan2(dz, dx) / (Math.PI / 4) + 8) % 8];
            lines.Add($"{Label(npc)}: {new BlockCoord(at.X, at.Y, at.Z)}, {dist:0} blocks {way}; {tp.Status}");
        }
        return string.Join("\n", lines);
    }
}
