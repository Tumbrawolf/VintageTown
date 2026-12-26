using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace VintageTowns.Integration;

/// <summary>What the server sends a player to show in the town window.</summary>
[ProtoContract]
public class TownWindowPacket
{
    [ProtoMember(1)] public string Title { get; set; } = "";
    [ProtoMember(2)] public string Text { get; set; } = "";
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
        api.Network.RegisterChannel(Channel).RegisterMessageType<TownWindowPacket>().RegisterMessageType<StorageWindowPacket>();

    public static void StartClient(ICoreClientAPI capi)
    {
        new GuiDialogTownMenu(capi);
        var dialog = new GuiDialogTownText(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<TownWindowPacket>(p => dialog.Show(p.Title, p.Text));
        var storage = new GuiDialogStorage(capi);
        capi.Network.GetChannel(Channel).SetMessageHandler<StorageWindowPacket>(p => storage.Show(p));
    }

    /// <summary>Shows the text in the player's window. Returns false when the caller has no window (the console).</summary>
    public static bool Show(ICoreServerAPI api, IPlayer? player, string title, string text)
    {
        if (player is not IServerPlayer sp) return false;
        api.Network.GetChannel(Channel).SendPacket(new TownWindowPacket { Title = title, Text = text }, sp);
        return true;
    }
}

/// <summary>A plain scrollable text window.</summary>
public class GuiDialogTownText : GuiDialog
{
    private const double Width = 620, Height = 440;
    private string title = "", text = "";

    public GuiDialogTownText(ICoreClientAPI capi) : base(capi) { }

    public override string? ToggleKeyCombinationCode => null;

    public void Show(string title, string text)
    {
        this.title = title;
        this.text = text;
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

        var clip = ElementBounds.Fixed(0, GuiStyle.TitleBarHeight, Width, Height);
        var textBounds = clip.ForkContainingChild(0, 0, 0, 0);
        var scrollbar = ElementStdBounds.VerticalScrollbar(clip);

        SingleComposer?.Dispose();
        SingleComposer = capi.Gui.CreateCompo("vintagetowns-text", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(title, () => TryClose())
            .BeginChildElements(background)
                .BeginClip(clip)
                    .AddRichtext(Escape(text), CairoFont.WhiteSmallText(), textBounds, "text")
                .EndClip()
                .AddVerticalScrollbar(OnScroll, scrollbar, "scrollbar")
            .EndChildElements()
            .Compose();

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
