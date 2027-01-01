using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Sleep;

namespace VintageTowns.Integration;

/// <summary>
/// A sleeping town's roads, new building sites and scouting (decisions 670 to 672). Roads are listed as it falls asleep; a new
/// site needs the land, so the town's own is loaded for a while to set out what has been done and stake the next; scouts load the
/// land along their way a column at a time.
/// </summary>
public sealed partial class SleepWork
{
    private const long StakeWaitMs = 20_000, StakeGiveUpMs = 3 * 60_000;
    /// <summary>Columns a sleeping town's scouts have still to look over.</summary>
    private readonly Dictionary<string, Queue<(int x, int z, bool prospecting)>> ahead = new();
    private readonly HashSet<string> looking = new();
    private readonly Dictionary<string, long> stakingSince = new();

    // ---- roads ----

    private void CaptureRoads(TownData town, SleepState state)
    {
        if (state.Diggers == 0 || mod.Roads is not { } roads) return;
        var ba = api.World.BlockAccessor;
        foreach (var (cell, kind, need) in roads.SleepCells(town))
        {
            var piece = new SleepPiece { Kind = kind, X = cell.X, Y = cell.Y, Z = cell.Z, Earth = need, Ground = roads.TargetOf(cell) };
            if (kind == "road" && mod.Digging is { } digging)
                for (int y = cell.Y; y > piece.Ground; y--)
                    foreach (var drop in digging.DropsOf(new BlockPos(cell.X, y, cell.Z))) Count(piece.Yield, drop.Collectible.Code.ToString(), drop.StackSize);
            state.Roads.Add(piece);
        }
    }

    private void Paved(TownData town, SleepState sleep)
    {
        if (mod.Roads is not { } roads) return;
        var done = sleep.Roads.Where(p => p.Done).ToList();
        if (done.Count == 0) return;
        var left = roads.PaveAsleep(town, done.Select(p => (new BlockPos(p.X, p.Y, p.Z), p.Used == "" ? null : Stack(p.Used, p.Amount))).ToList(),
            p => mod.Digging?.DropsOf(p) ?? Array.Empty<ItemStack>()).Select(c => (c.X, c.Y, c.Z)).ToHashSet();
        foreach (var piece in done.Where(p => left.Contains((p.X, p.Y, p.Z)) && p.Used != ""))
            if (Stack(piece.Used, piece.Amount) is { } back) Stow(town, new DummySlot(back));
        api.Logger.Notification("[VintageTowns] {0}: {1} road cell(s) done, {2} would not be", town.Name, done.Count - left.Count, left.Count);
    }

    // ---- the next building ----

    /// <summary>Whether the builders have nothing listed left, and it is worth loading the town to see to the next.</summary>
    private bool TimeToStake(SleepState sleep, int today) =>
        mod.Config.AutoBuild && sleep.Builders > 0 && today >= sleep.StakeAfter && sleep.Pieces.All(p => p.Done);

    /// <summary>
    /// With the town's land in: sets out what has been built, paved and dug, stakes the next building as an awake town would, and
    /// lists the work afresh. False while the land is still coming in.
    /// </summary>
    private bool Stake(TownData town, SleepState sleep)
    {
        long now = api.World.ElapsedMilliseconds;
        if (!stakingSince.TryGetValue(town.Id, out long since)) stakingSince[town.Id] = since = now;
        bool ready = now - since >= StakeWaitMs && town.Holdings.All(Loaded) && sleep.Pieces.Concat(sleep.Cellar).Concat(sleep.Roads).All(p => Loaded(new BlockCoord(p.X, p.Y, p.Z)));
        if (!ready && now - since < StakeGiveUpMs) return false;
        stakingSince.Remove(town.Id);
        if (!ready) { sleep.StakeAfter = sleep.Day + 7; return true; }

        Cellars(town, sleep);
        Built(town, sleep);
        Paved(town, sleep);
        sleep.Cellar.Clear();
        sleep.Pieces.Clear();
        sleep.Roads.Clear();
        var site = town.Site;
        var cellar = town.Cellar;
        mod.Builds?.Run(town);
        bool staked = town.Site != site || town.Cellar != null && cellar == null;
        CaptureBuilding(town, sleep);
        CaptureCellars(town, sleep);
        CaptureRoads(town, sleep);
        // With nothing to stake or build, not loaded again for a while
        sleep.StakeAfter = sleep.Day + (staked || sleep.Pieces.Count > 0 ? 1 : 7);
        api.Logger.Notification("[VintageTowns] {0} saw to its sites while asleep: {1}; {2} to build, {3} cellar step(s), {4} road cell(s)",
            town.Name, staked ? "staked " + (town.Site != site ? town.Site!.Building : "a cellar") : "nothing new staked", sleep.Pieces.Count, sleep.Cellar.Count, sleep.Roads.Count);
        return true;
    }

    // ---- scouting ----

    private void Scouting(TownData town, SleepState sleep)
    {
        if (mod.Gathering is not { } finder) return;
        if (!ahead.TryGetValue(town.Id, out var queue)) ahead[town.Id] = queue = new();
        // Out every few days, as far as food for three takes them
        if (queue.Count == 0 && sleep.Day >= sleep.NextTrip && sleep.Scouts + sleep.Prospectors > 0)
        {
            sleep.NextTrip = sleep.Day + Exploration.TripDays;
            for (int i = 0; i < sleep.Scouts + sleep.Prospectors; i++)
            {
                bool prospecting = i >= sleep.Scouts;
                var aim = prospecting ? Exploration.NextTrace(town.Finds, town.Center, Exploration.Reach(Exploration.TripDays)) : null;
                var route = aim != null ? Exploration.RouteTo(town.Center.X, town.Center.Z, aim.Pos.X, aim.Pos.Z)
                    : Exploration.Route(town.Center.X, town.Center.Z, town.Trips++, Exploration.TripDays);
                if (aim != null) aim.Checked = true;
                foreach (var (x, z) in route.Select(p => (p.x / SupplyLog.Column, p.z / SupplyLog.Column)).Distinct())
                    queue.Enqueue((x, z, prospecting));
            }
        }
        if (queue.Count == 0 || !looking.Add(town.Id)) return;
        var (cx, cz, pro) = queue.Dequeue();
        finder.Scout(town, cx, cz, pro, sleep.Account().Has("game:pickaxe-*"), (seen, fresh) =>
        {
            looking.Remove(town.Id);
            if (fresh > 0) api.Logger.Notification("[VintageTowns] {0}: a {1} out while the town slept noted {2} new place(s): {3}", town.Name,
                pro ? "prospector" : "scout", fresh, string.Join(", ", seen.Select(f => f.Kind).Distinct()));
        });
    }
}
