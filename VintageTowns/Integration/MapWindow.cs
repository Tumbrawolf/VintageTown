using System.Collections.Generic;
using System.Linq;
using Cairo;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>The scouts' map as sent to a player: the spots, how far the map reaches, and the list to read beside it.</summary>
[ProtoContract]
public class MapWindowPacket
{
    [ProtoMember(1)] public string Title { get; set; } = "";
    [ProtoMember(2)] public int Reach { get; set; }
    [ProtoMember(3)] public List<int> Dx { get; set; } = new();
    [ProtoMember(4)] public List<int> Dz { get; set; } = new();
    [ProtoMember(5)] public List<int> Group { get; set; } = new();
    [ProtoMember(6)] public string Text { get; set; } = "";
    /// <summary>How far the planned town stretches, drawn as a square.</summary>
    [ProtoMember(7)] public int Edge { get; set; }
}

public static class MapWindow
{
    /// <summary>Sends the map to a player. False when the caller has no window.</summary>
    public static bool Show(ICoreServerAPI api, IPlayer? player, TownData town)
    {
        if (player is not IServerPlayer sp) return false;
        var spots = ScoutMap.Spots(town);
        api.Network.GetChannel(TownWindow.Channel).SendPacket(new MapWindowPacket
        {
            Title = $"{town.Name}: the scouts' map", Reach = ScoutMap.Reach(spots), Edge = SupplyLog.Edge(town),
            Dx = spots.Select(s => s.Dx).ToList(), Dz = spots.Select(s => s.Dz).ToList(), Group = spots.Select(s => s.Group).ToList(),
            Text = Exploration.Describe(town, api.World.Calendar.TotalDays),
        }, sp);
        return true;
    }
}

/// <summary>A drawn map with north up, and the list of what was found beside it (decision 626).</summary>
public class GuiDialogMap : GuiDialog
{
    private const double Side = 420, ListWidth = 330;
    private MapWindowPacket data = new();

    private static readonly double[][] Colours =
    {
        new[] { 0.95, 0.35, 0.45 }, new[] { 0.45, 0.75, 0.30 }, new[] { 0.72, 0.72, 0.72 }, new[] { 0.95, 0.70, 0.20 },
        new[] { 0.35, 0.80, 0.80 }, new[] { 1.00, 0.15, 0.10 }, new[] { 0.75, 0.55, 0.90 },
    };

    public GuiDialogMap(ICoreClientAPI capi) : base(capi) { }

    public override string? ToggleKeyCombinationCode => null;

    public void Show(MapWindowPacket packet)
    {
        data = packet;
        Compose();
        TryOpen();
    }

    private void Compose()
    {
        var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;
        double top = GuiStyle.TitleBarHeight;
        var map = ElementBounds.Fixed(0, top, Side, Side);
        var clip = ElementBounds.Fixed(Side + 16, top, ListWidth, Side + 130);
        var textBounds = clip.ForkContainingChild(0, 0, 0, 0);
        var scrollbar = ElementStdBounds.VerticalScrollbar(clip);
        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("vintagetowns-map", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(data.Title, () => TryClose())
            .BeginChildElements(background)
                .AddStaticCustomDraw(map, Draw);
        // The key under the map
        for (int g = 0; g < ScoutMap.Groups.Length; g++)
        {
            var colour = Colours[g];
            composer.AddStaticText(ScoutMap.Groups[g], CairoFont.WhiteSmallText().WithColor(new[] { colour[0], colour[1], colour[2], 1.0 }),
                ElementBounds.Fixed(g % 2 * 210, top + Side + 8 + g / 2 * 22, 205, 20));
        }
        composer.AddStaticText($"North is up. Edge of the map: {data.Reach} blocks.", CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, top + Side + 100, Side, 18));
        SingleComposer = composer
                .BeginClip(clip)
                    .AddRichtext(GuiDialogTownText.Escape(data.Text), CairoFont.WhiteSmallText(), textBounds, "text")
                .EndClip()
                .AddVerticalScrollbar(OnScroll, scrollbar, "scrollbar")
            .EndChildElements()
            .Compose();
        var rich = SingleComposer.GetRichtext("text");
        rich.CalcHeightAndPositions();
        SingleComposer.GetScrollbar("scrollbar").SetHeights((float)(Side + 130), (float)(rich.TotalHeight / Vintagestory.API.Config.RuntimeEnv.GUIScale));
    }

    private void Draw(Context ctx, ImageSurface surface, ElementBounds bounds)
    {
        double w = bounds.InnerWidth, h = bounds.InnerHeight, x0 = bounds.drawX, y0 = bounds.drawY;
        double mid = w / 2, per = w / 2 / System.Math.Max(1, data.Reach);
        ctx.SetSourceRGBA(0.16, 0.13, 0.09, 1);
        ctx.Rectangle(x0, y0, w, h);
        ctx.Fill();
        // Rings at quarters of the way out
        ctx.SetSourceRGBA(1, 1, 1, 0.12);
        ctx.LineWidth = 1;
        for (int i = 1; i <= 4; i++)
        {
            ctx.NewPath();
            ctx.Arc(x0 + mid, y0 + mid, mid * i / 4, 0, 2 * System.Math.PI);
            ctx.Stroke();
        }
        double half = System.Math.Max(3, data.Edge * per);
        ctx.SetSourceRGBA(1, 1, 1, 0.35);
        ctx.Rectangle(x0 + mid - half, y0 + mid - half, half * 2, half * 2);
        ctx.Stroke();
        // protobuf leaves an empty list null on arrival
        List<int> east = data.Dx ?? new(), south = data.Dz ?? new(), group = data.Group ?? new();
        for (int i = 0; i < east.Count; i++)
        {
            var c = Colours[System.Math.Clamp(group[i], 0, Colours.Length - 1)];
            ctx.SetSourceRGBA(c[0], c[1], c[2], 0.95);
            ctx.NewPath();
            ctx.Arc(x0 + mid + east[i] * per, y0 + mid + south[i] * per, GuiElement.scaled(group[i] == ScoutMap.Danger ? 4 : 3), 0, 2 * System.Math.PI);
            ctx.Fill();
        }
    }

    private void OnScroll(float value)
    {
        var bounds = SingleComposer.GetRichtext("text").Bounds;
        bounds.fixedY = -value;
        bounds.CalcWorldBounds();
    }
}
