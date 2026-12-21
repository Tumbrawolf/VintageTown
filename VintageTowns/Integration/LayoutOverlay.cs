using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core.Layout;

namespace VintageTowns.Integration;

/// <summary>
/// Draws a planned layout as coloured boxes on one player's screen (decision 366): the square, the road, the civic site and
/// the lots. Nothing is placed in the world; hiding clears the boxes. Uses the game's block highlight.
/// </summary>
public class LayoutOverlay
{
    private const int FirstSlot = 4800, MaxBoxes = 40;
    private readonly ICoreServerAPI api;
    private readonly Dictionary<string, int> shown = new();

    public LayoutOverlay(ICoreServerAPI api) => this.api = api;

    public static readonly string Legend = "Gold: the square. Grey: the main road. Blue: the civic site (longhouse). Green, teal, orange: small, medium and large lots.";

    private static int Color(int r, int g, int b, int a) => ColorUtil.ColorFromRgba(r, g, b, a);

    public void Show(IServerPlayer player, TownLayout layout)
    {
        Hide(player);
        if (!layout.Valid) return;
        var boxes = new List<(BlockPos min, BlockPos max, int color)>();
        int L = layout.SquareLevel;
        boxes.Add((Pos(layout.Square.X, L + 1, layout.Square.Z), Pos(layout.Square.MaxX + 1, L + 2, layout.Square.MaxZ + 1), Color(230, 200, 40, 90)));
        for (int i = 0; i < layout.RoadArms.Count; i++)
        {
            var a = layout.RoadArms[i];
            int lo = i < layout.ArmLow.Count ? layout.ArmLow[i] : L, hi = i < layout.ArmHigh.Count ? layout.ArmHigh[i] : L;
            boxes.Add((Pos(a.X, lo + 1, a.Z), Pos(a.MaxX + 1, hi + 2, a.MaxZ + 1), Color(150, 150, 150, 90)));
        }
        if (layout.Civic is { } c)
            boxes.Add((Pos(c.X, layout.CivicLevel + 1, c.Z), Pos(c.MaxX + 1, layout.CivicLevel + 3, c.MaxZ + 1), Color(70, 110, 230, 90)));
        foreach (var lot in layout.Lots)
        {
            int color = lot.Size == LotSize.Small ? Color(60, 190, 60, 80) : lot.Size == LotSize.Medium ? Color(40, 190, 190, 80) : Color(230, 130, 40, 80);
            boxes.Add((Pos(lot.Area.X, lot.Level + 1, lot.Area.Z), Pos(lot.Area.MaxX + 1, lot.Level + 3, lot.Area.MaxZ + 1), color));
        }

        int n = System.Math.Min(boxes.Count, MaxBoxes);
        for (int i = 0; i < n; i++)
            api.World.HighlightBlocks(player, FirstSlot + i, new List<BlockPos> { boxes[i].min, boxes[i].max }, new List<int> { boxes[i].color },
                Vintagestory.API.Client.EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cube, 1f);
        shown[player.PlayerUID] = n;
    }

    public void Hide(IServerPlayer player)
    {
        if (!shown.Remove(player.PlayerUID, out int n)) return;
        for (int i = 0; i < n; i++)
            api.World.HighlightBlocks(player, FirstSlot + i, new List<BlockPos>(), Vintagestory.API.Client.EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Cube);
    }

    private static BlockPos Pos(int x, int y, int z) => new(x, y, z);
}
