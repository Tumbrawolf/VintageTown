using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using VintageTowns.Core;

namespace VintageTowns.Integration;

/// <summary>What the server sends a player to show in the town window.</summary>
[ProtoContract]
public class TownWindowPacket
{
    [ProtoMember(1)] public string Title { get; set; } = "";
    [ProtoMember(2)] public string Text { get; set; } = "";
    /// <summary>Tab names and their texts, matched by place; with none, Text is shown alone.</summary>
    [ProtoMember(3)] public List<string> Tabs { get; set; } = new();
    [ProtoMember(4)] public List<string> Texts { get; set; } = new();
}

/// <summary>
/// The window that shows /vt town info, ledger and plan, so long answers don't have to be read in chat.
/// The server sends the text; the client draws it in a scrollable window.
/// </summary>
public static class TownWindow
{
    public const string Channel = "vintagetowns";

    /// <summary>Both sides register the packet type.</summary>
    public static void Register(ICoreAPI api) =>
        api.Network.RegisterChannel(Channel).RegisterMessageType<TownWindowPacket>().RegisterMessageType<StorageWindowPacket>().RegisterMessageType<MapWindowPacket>()
            .RegisterMessageType<MarketPacket>().RegisterMessageType<TradePacket>().RegisterMessageType<BooksPacket>().RegisterMessageType<TakeBookPacket>()
            .RegisterMessageType<NoticePacket>().RegisterMessageType<BringPacket>()
            .RegisterMessageType<TalkPacket>().RegisterMessageType<AskPacket>();

    public static void StartClient(ICoreClientAPI capi)
    {
        new GuiDialogTownMenu(capi);
        var dialog = new GuiDialogTownText(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<TownWindowPacket>(p => dialog.Show(p));
        var storage = new GuiDialogStorage(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<StorageWindowPacket>(p => storage.Show(p));
        var market = new GuiDialogMarket(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<MarketPacket>(p => market.Show(p));
        var notice = new GuiDialogNotice(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<NoticePacket>(p => notice.Show(p));
        var talk = new GuiDialogTalk(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<TalkPacket>(p => talk.Show(p));
        var books = new GuiDialogBooks(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<BooksPacket>(p => books.Show(p));
        var map = new GuiDialogMap(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<MapWindowPacket>(p => map.Show(p));
    }

    /// <summary>Shows the text in the player's window. Returns false when the caller has no window (the console).</summary>
    public static bool Show(ICoreServerAPI api, IPlayer? player, string title, string text)
    {
        if (player is not IServerPlayer sp) return false;
        api.Network.GetChannel(Channel).SendPacket(new TownWindowPacket { Title = title, Text = text }, sp);
        return true;
    }

    /// <summary>Shows the window with a tab for each page.</summary>
    public static bool Show(ICoreServerAPI api, IPlayer? player, string title, IReadOnlyList<Page> pages)
    {
        if (player is not IServerPlayer sp) return false;
        var packet = new TownWindowPacket { Title = title };
        if (pages.Count == 1) packet.Text = pages[0].Text;
        else
        {
            packet.Tabs = pages.Select(p => p.Name).ToList();
            packet.Texts = pages.Select(p => p.Text).ToList();
        }
        api.Network.GetChannel(Channel).SendPacket(packet, sp);
        return true;
    }
}

/// <summary>The row of tabs the town's windows share.</summary>
internal static class Tabs
{
    private const string Key = "tabs";

    public static void Add(GuiComposer composer, IReadOnlyList<string> names, ElementBounds bounds, System.Action<int> clicked)
    {
        var tabs = names.Select((name, i) => new GuiTab { Name = name, DataInt = i }).ToArray();
        composer.AddHorizontalTabs(tabs, bounds, i => clicked(i), CairoFont.WhiteSmallText(),
            CairoFont.WhiteSmallText().WithColor(GuiStyle.ActiveButtonTextColor), Key);
    }

    /// <summary>Marks the open tab, once the window is composed.</summary>
    public static void Select(GuiComposer composed, int open, int count)
    {
        if (count > 0) composed.GetHorizontalTabs(Key).activeElement = open;
    }
}

/// <summary>A scrollable text window, with tabs where there is more than one page.</summary>
public class GuiDialogTownText : GuiDialog
{
    private const double Width = 620, Height = 440;
    private TownWindowPacket data = new();
    /// <summary>The tab last looked at: a window with a tab of that name opens on it again.</summary>
    private string tab = "";

    public GuiDialogTownText(ICoreClientAPI capi) : base(capi) { }

    public override string? ToggleKeyCombinationCode => null;

    public void Show(TownWindowPacket packet)
    {
        data = packet;
        Compose();
        TryOpen();
    }

    /// <summary>The window draws rich text, where &lt; &gt; &amp; and line breaks mean something.</summary>
    internal static string Escape(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\r", "").Replace("\n", "<br>");

    private void Compose()
    {
        var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;

        // protobuf leaves an empty list null on arrival
        var names = data.Tabs ?? new List<string>();
        int open = System.Math.Max(0, names.IndexOf(tab));
        string text = names.Count == 0 ? data.Text : data.Texts[open];
        double top = GuiStyle.TitleBarHeight + (names.Count == 0 ? 0 : 32);
        var clip = ElementBounds.Fixed(0, top, Width, Height);
        var textBounds = clip.ForkContainingChild(0, 0, 0, 0);
        var scrollbar = ElementStdBounds.VerticalScrollbar(clip);

        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("vintagetowns-text", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(data.Title, () => TryClose())
            .BeginChildElements(background);
        if (names.Count > 0)
            Tabs.Add(composer, names, ElementBounds.Fixed(0, GuiStyle.TitleBarHeight, Width, 25), i =>
            {
                tab = names[i];
                capi.Event.EnqueueMainThreadTask(Compose, "vt-tabs");
            });
        SingleComposer = composer
                .BeginClip(clip)
                    .AddRichtext(Escape(text), CairoFont.WhiteSmallText(), textBounds, "text")
                .EndClip()
                .AddVerticalScrollbar(OnScroll, scrollbar, "scrollbar")
            .EndChildElements()
            .Compose();

        Tabs.Select(SingleComposer, open, names.Count);
        var rich = SingleComposer.GetRichtext("text");
        rich.CalcHeightAndPositions();
        // TotalHeight is in screen pixels; the scrollbar works in the dialog's own units
        SingleComposer.GetScrollbar("scrollbar").SetHeights((float)Height, (float)(rich.TotalHeight / RuntimeEnv.GUIScale));
    }

    private void OnScroll(float value)
    {
        var bounds = SingleComposer.GetRichtext("text").Bounds;
        bounds.fixedY = -value;
        bounds.CalcWorldBounds();
    }
}
