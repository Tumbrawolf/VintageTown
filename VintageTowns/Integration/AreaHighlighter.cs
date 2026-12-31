using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Integration.Blocks;

namespace VintageTowns.Integration;

/// <summary>
/// While a player holds a work marker, outlines that job's areas near them (and markers still
/// missing a partner, in red). Uses the game's block highlight, sent from the server; nothing
/// is drawn for other players.
/// </summary>
public class AreaHighlighter
{
    private const int FirstSlot = 4710, MaxBoxes = 24, MaxBoxesAll = 80, ShowWithin = 160;
    private readonly HashSet<string> showAll = new();

    /// <summary>Shows or hides every job's areas for this player, whatever they hold (the menu's zone buttons).</summary>
    public void SetShowAll(IServerPlayer player, bool on)
    {
        if (on) showAll.Add(player.PlayerUID); else showAll.Remove(player.PlayerUID);
        Tick();
    }

    public bool ShowsAll(IServerPlayer player) => showAll.Contains(player.PlayerUID);

    private readonly ICoreServerAPI api;
    private readonly TownRegistry towns;
    private readonly Dictionary<string, (string signature, int boxes)> shown = new();

    public AreaHighlighter(ICoreServerAPI api, TownRegistry towns)
    {
        this.api = api;
        this.towns = towns;
    }

    public void Tick()
    {
        foreach (var player in api.World.AllOnlinePlayers.OfType<IServerPlayer>())
        {
            var stack = player.InventoryManager?.ActiveHotbarSlot?.Itemstack;
            string? job = (stack?.Block as BlockWorkMarker)?.Job ?? (stack?.Item is Items.ItemSurveyStick ? Items.ItemSurveyStick.JobOf(stack) : null);
            bool all = showAll.Contains(player.PlayerUID) || job == Items.ItemSurveyStick.Manage;   // managing shows every kind
            var boxes = all ? WorkAreas.AllJobs.SelectMany(j => Boxes(j, player)).Take(MaxBoxesAll).ToList()
                : job == null ? new List<(BlockPos min, BlockPos max, int color)>() : Boxes(job, player);
            // The stick's first corner shows in red until the second is set
            if (job != null && stack?.Item is Items.ItemSurveyStick && api.ModLoader.GetModSystem<VintageTownsModSystem>().Markers?.PendingCorner(player.PlayerUID, job) is { } first)
                boxes.Add((new BlockPos(first.X, first.Y, first.Z), new BlockPos(first.X + 1, first.Y + 2, first.Z + 1), Unpaired));
            string signature = (all ? "all:" : job == null ? "" : job + ":") + string.Join(";", boxes.Select(b => $"{b.min}-{b.max}"));
            shown.TryGetValue(player.PlayerUID, out var before);
            if (before.signature == signature) continue;

            for (int i = 0; i < boxes.Count; i++)
            {
                api.World.HighlightBlocks(player, FirstSlot + i, new List<BlockPos> { boxes[i].min, boxes[i].max },
                    new List<int> { boxes[i].color }, Vintagestory.API.Client.EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cube, 1f);
            }
            for (int i = boxes.Count; i < before.boxes; i++)
            {
                api.World.HighlightBlocks(player, FirstSlot + i, new List<BlockPos>(), Vintagestory.API.Client.EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cube);
            }
            shown[player.PlayerUID] = (signature, boxes.Count);
        }
    }

    private static int ColorFor(string job) => job switch
    {
        WorkAreas.Forestry => ColorUtil.ColorFromRgba(60, 190, 60, 70),
        WorkAreas.Farm => ColorUtil.ColorFromRgba(230, 200, 40, 70),
        WorkAreas.Gathering => ColorUtil.ColorFromRgba(170, 90, 220, 70),
        WorkAreas.Digging => ColorUtil.ColorFromRgba(200, 120, 50, 70),
        WorkAreas.Storage => ColorUtil.ColorFromRgba(60, 130, 220, 70),
        _ => ColorUtil.ColorFromRgba(200, 200, 200, 70),
    };

    private static readonly int Unpaired = ColorUtil.ColorFromRgba(230, 50, 50, 140);

    private List<(BlockPos min, BlockPos max, int color)> Boxes(string job, IServerPlayer player)
    {
        var at = player.Entity.Pos;
        var result = new List<(BlockPos, BlockPos, int)>();
        foreach (var town in towns.Towns)
        {
            double dx = town.Center.X - at.X, dz = town.Center.Z - at.Z;
            if (dx * dx + dz * dz > (double)ShowWithin * ShowWithin) continue;

            if (Items.ItemSurveyStick.IsPit(job))
            {
                bool field = job == Items.ItemSurveyStick.PitField;
                foreach (var p in field ? town.PitFields : town.PitStores)
                    result.Add((new BlockPos(p.MinX, p.FloorY, p.MinZ), new BlockPos(p.MaxX + 1, p.RimY + 2, p.MaxZ + 1), ColorFor(field ? WorkAreas.Farm : WorkAreas.Storage)));
                continue;
            }

            // The quarry shows with the digging areas
            if (job == WorkAreas.Digging)
                foreach (var q in town.Quarries)
                    result.Add((new BlockPos(q.MinX, q.Top - q.Depth, q.MinZ), new BlockPos(q.MaxX + 1, q.Top + 2, q.MaxZ + 1), ColorFor(job)));

            var (areas, unpaired) = WorkAreas.Pair(town.Markers, job);
            foreach (var a in areas)
            {
                int low = System.Math.Min(a.CornerA.Y, a.CornerB.Y), high = System.Math.Max(a.CornerA.Y, a.CornerB.Y);
                // Height shown: the field layer for farms, the searched range for the others.
                (int y0, int y1) = job == WorkAreas.Farm ? (low - 1, low + 1) : job == WorkAreas.Forestry ? (low - 12, high + 24) : (low - 8, high + 16);
                result.Add((new BlockPos(a.MinX, y0, a.MinZ), new BlockPos(a.MaxX + 1, y1 + 1, a.MaxZ + 1), ColorFor(job)));
            }
            foreach (var m in unpaired)
            {
                result.Add((new BlockPos(m.Pos.X, m.Pos.Y, m.Pos.Z), new BlockPos(m.Pos.X + 1, m.Pos.Y + 2, m.Pos.Z + 1), Unpaired));
            }
        }
        return result.Take(MaxBoxes).ToList();
    }
}
