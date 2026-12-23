using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Data;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Finding townspeople (decision 397): a tall coloured column over a person that follows them, shown to the player who asked, for
/// a few minutes. Several people can be shown at once, each in their own colour.
/// </summary>
public class NpcBeacons
{
    private const int FirstSlot = 4900, MaxBeacons = 24, Height = 70;
    private const long ShowForMs = 3 * 60_000;

    private readonly ICoreServerAPI api;
    private readonly Dictionary<string, (HashSet<string> npcIds, long untilMs, int shown)> byPlayer = new();

    private static readonly int[] Colors =
    {
        unchecked((int)0xFFFFE030), unchecked((int)0xFFFF40C0), unchecked((int)0xFF40E0FF), unchecked((int)0xFFFF8030),
        unchecked((int)0xFFA0FF40), unchecked((int)0xFFB070FF),
    };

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
            foreach (var tp in api.World.LoadedEntities.Values.OfType<EntityTownsperson>())
            {
                if (!ids.Contains(tp.NpcId) || n >= MaxBeacons) continue;
                var p = tp.Pos.AsBlockPos;
                api.World.HighlightBlocks(player, FirstSlot + n,
                    new List<BlockPos> { new BlockPos(p.X, p.Y, p.Z), new BlockPos(p.X + 1, p.Y + Height, p.Z + 1) },
                    new List<int> { Colors[n % Colors.Length] }, Vintagestory.API.Client.EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cube, 1f);
                n++;
            }
            Clear(player, shown, n);
            byPlayer[uid] = (ids, until, n);
        }
    }

    /// <summary>Where each of these people is, for the player: spawn-relative coordinates (as on the map), how far, which way, and what they are doing.</summary>
    public string Describe(IServerPlayer player, IEnumerable<NpcData> people)
    {
        var loaded = api.World.LoadedEntities.Values.OfType<EntityTownsperson>().ToDictionary(e => e.NpcId, e => e, StringComparer.Ordinal);
        var lines = new List<string>();
        var me = player.Entity.Pos;
        foreach (var npc in people)
        {
            if (!loaded.TryGetValue(npc.Id, out var tp)) { lines.Add($"{npc.Name}: not in loaded land (too far away to see)"); continue; }
            var at = tp.Pos.AsBlockPos;
            double dx = tp.Pos.X - me.X, dz = tp.Pos.Z - me.Z;
            double dist = Math.Sqrt(dx * dx + dz * dz);
            string[] points = { "east", "south-east", "south", "south-west", "west", "north-west", "north", "north-east" };
            string way = points[(int)Math.Round(Math.Atan2(dz, dx) / (Math.PI / 4) + 8) % 8];
            lines.Add($"{npc.Name}: {new BlockCoord(at.X, at.Y, at.Z)}, {dist:0} blocks {way}; {tp.Activity}");
        }
        return string.Join("\n", lines);
    }
}
