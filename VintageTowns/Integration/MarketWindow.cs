using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace VintageTowns.Integration;

/// <summary>What the stall shows a player: what the town will sell and at what price, and what it wants.</summary>
[ProtoContract]
public class MarketPacket
{
    [ProtoMember(1)] public string Title { get; set; } = "";
    [ProtoMember(2)] public int X { get; set; }
    [ProtoMember(3)] public int Y { get; set; }
    [ProtoMember(4)] public int Z { get; set; }
    [ProtoMember(5)] public int Purse { get; set; }
    [ProtoMember(6)] public int Gears { get; set; }
    [ProtoMember(7)] public List<string> Codes { get; set; } = new();
    [ProtoMember(8)] public List<int> Lots { get; set; } = new();
    [ProtoMember(9)] public List<int> Prices { get; set; } = new();
    [ProtoMember(10)] public string Wants { get; set; } = "";
    [ProtoMember(11)] public string Said { get; set; } = "";
}

/// <summary>A player's trade: a lot of Code bought from the town, or with no Code, what is in their hand sold to it.</summary>
[ProtoContract]
public class TradePacket
{
    [ProtoMember(1)] public int X { get; set; }
    [ProtoMember(2)] public int Y { get; set; }
    [ProtoMember(3)] public int Z { get; set; }
    [ProtoMember(4)] public string Code { get; set; } = "";
}

/// <summary>The trading window: the town's goods with a button to buy each, and a button to sell what is held.</summary>
public class GuiDialogMarket : GuiDialog
{
    private const double Width = 620, Row = 26;
    private const int PerPage = 10;
    private MarketPacket data = new();
    private int page;

    public GuiDialogMarket(ICoreClientAPI capi) : base(capi) { }

    public override string? ToggleKeyCombinationCode => null;

    public void Show(MarketPacket packet)
    {
        data = packet;
        Compose();
        TryOpen();
    }

    private string NameOf(string path)
    {
        var code = new AssetLocation("game", path);
        CollectibleObject? thing = capi.World.GetItem(code);
        thing ??= capi.World.GetBlock(code);
        return thing == null ? path : new ItemStack(thing).GetName();
    }

    private bool Send(string code)
    {
        capi.Network.GetChannel(TownWindow.Channel).SendPacket(new TradePacket { X = data.X, Y = data.Y, Z = data.Z, Code = code });
        return true;
    }

    private void Compose()
    {
        // protobuf leaves an empty list null on arrival
        var codes = data.Codes ?? new List<string>();
        int pages = System.Math.Max(1, (codes.Count + PerPage - 1) / PerPage);
        page = System.Math.Clamp(page, 0, pages - 1);
        var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;
        SingleComposer?.Dispose();
        double y = GuiStyle.TitleBarHeight;
        var composer = capi.Gui.CreateCompo("vintagetowns-market", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(data.Title, () => TryClose())
            .BeginChildElements(background)
                .AddStaticText($"You have {data.Gears} rusty gears; the town has {data.Purse}. {data.Said}", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, Width, Row));
        y += Row + 6;
        composer.AddStaticText(codes.Count == 0 ? "The town has nothing to spare just now." : "For sale:", CairoFont.WhiteSmallishText(), ElementBounds.Fixed(0, y, Width, Row));
        y += Row + 4;
        for (int i = page * PerPage; i < System.Math.Min(codes.Count, (page + 1) * PerPage); i++)
        {
            var code = codes[i];
            composer.AddStaticText($"{data.Lots[i]} x {NameOf(code)}: {data.Prices[i]} gear{(data.Prices[i] == 1 ? "" : "s")}", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y + 3, Width - 90, Row))
                .AddSmallButton("Buy", () => Send(code), ElementBounds.Fixed(Width - 80, y, 70, 22), EnumButtonStyle.Small, "buy" + i);
            y += Row;
        }
        if (pages > 1)
        {
            composer.AddSmallButton("Earlier", () => { page--; capi.Event.EnqueueMainThreadTask(Compose, "vt-market"); return true; }, ElementBounds.Fixed(0, y, 80, 22))
                .AddSmallButton("More", () => { page++; capi.Event.EnqueueMainThreadTask(Compose, "vt-market"); return true; }, ElementBounds.Fixed(90, y, 80, 22))
                .AddStaticText($"Page {page + 1} of {pages}", CairoFont.WhiteDetailText(), ElementBounds.Fixed(180, y + 4, 200, Row));
            y += Row + 4;
        }
        var wants = string.IsNullOrEmpty(data.Wants) ? new[] { "Nothing just now." } : data.Wants.Split('\n');
        y += 8;
        composer.AddStaticText("The town wants:", CairoFont.WhiteSmallishText(), ElementBounds.Fixed(0, y, Width, Row));
        y += Row + 2;
        for (int i = 0; i < wants.Length && i < 24; i++)
            composer.AddStaticText(wants[i], CairoFont.WhiteDetailText(), ElementBounds.Fixed(i % 2 * (Width / 2), y + i / 2 * 18, Width / 2 - 8, 18));
        y += (System.Math.Min(wants.Length, 24) + 1) / 2 * 18 + 10;
        composer.AddSmallButton("Sell what I am holding", () => Send(""), ElementBounds.Fixed(0, y, 220, 24));
        SingleComposer = composer.EndChildElements().Compose();
    }
}
