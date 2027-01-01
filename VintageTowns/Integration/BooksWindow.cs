using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Client;

namespace VintageTowns.Integration;

/// <summary>What a town's leader offers: every book on its shelf, each free to copy.</summary>
[ProtoContract]
public class BooksPacket
{
    [ProtoMember(1)] public string Title { get; set; } = "";
    [ProtoMember(2)] public string TownId { get; set; } = "";
    [ProtoMember(3)] public List<string> Books { get; set; } = new();
    [ProtoMember(4)] public List<string> Authors { get; set; } = new();
    [ProtoMember(5)] public List<bool> Had { get; set; } = new();
    [ProtoMember(6)] public string Said { get; set; } = "";
}

/// <summary>A player asking for a copy of one book.</summary>
[ProtoContract]
public class TakeBookPacket
{
    [ProtoMember(1)] public string TownId { get; set; } = "";
    [ProtoMember(2)] public string Book { get; set; } = "";
}

/// <summary>Laid out like the market, with nothing to pay.</summary>
public class GuiDialogBooks : GuiDialog
{
    private const double Width = 620, Row = 26;
    private const int PerPage = 10;
    private BooksPacket data = new();
    private int page;

    public GuiDialogBooks(ICoreClientAPI capi) : base(capi) { }

    public override string? ToggleKeyCombinationCode => null;

    public void Show(BooksPacket packet)
    {
        if (packet.TownId != data.TownId) page = 0;
        data = packet;
        Compose();
        TryOpen();
    }

    private bool Take(string book)
    {
        capi.Network.GetChannel(TownWindow.Channel).SendPacket(new TakeBookPacket { TownId = data.TownId, Book = book });
        return true;
    }

    private void Compose()
    {
        // protobuf leaves an empty list null on arrival
        var books = data.Books ?? new List<string>();
        int pages = System.Math.Max(1, (books.Count + PerPage - 1) / PerPage);
        page = System.Math.Clamp(page, 0, pages - 1);
        var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle);
        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;
        SingleComposer?.Dispose();
        double y = GuiStyle.TitleBarHeight;
        var composer = capi.Gui.CreateCompo("vintagetowns-books", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(data.Title, () => TryClose())
            .BeginChildElements(background)
                .AddStaticText(books.Count == 0 ? "We have nothing written yet." : "Copies of anything on our shelf, free for the asking.",
                    CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, Width, Row));
        y += Row + 6;
        for (int i = page * PerPage; i < System.Math.Min(books.Count, (page + 1) * PerPage); i++)
        {
            var book = books[i];
            string had = data.Had != null && i < data.Had.Count && data.Had[i] ? " (you have had one)" : "";
            composer.AddStaticText($"{book}, by {data.Authors[i]}{had}", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y + 3, Width - 130, Row))
                .AddSmallButton("Take a copy", () => Take(book), ElementBounds.Fixed(Width - 120, y, 110, 22), EnumButtonStyle.Small, "take" + i);
            y += Row;
        }
        if (pages > 1)
        {
            composer.AddSmallButton("Earlier", () => { page--; capi.Event.EnqueueMainThreadTask(Compose, "vt-books"); return true; }, ElementBounds.Fixed(0, y, 80, 22))
                .AddSmallButton("More", () => { page++; capi.Event.EnqueueMainThreadTask(Compose, "vt-books"); return true; }, ElementBounds.Fixed(90, y, 80, 22))
                .AddStaticText($"Page {page + 1} of {pages}", CairoFont.WhiteDetailText(), ElementBounds.Fixed(180, y + 4, 200, Row));
            y += Row + 4;
        }
        if (!string.IsNullOrEmpty(data.Said))
            composer.AddStaticText(data.Said, CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y + 8, Width, Row));
        SingleComposer = composer.EndChildElements().Compose();
    }
}
