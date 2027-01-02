using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VintageTowns.Integration;

/// <summary>What the notice board shows a player.</summary>
[ProtoContract]
public class NoticePacket
{
    [ProtoMember(1)] public string Title { get; set; } = "";
    [ProtoMember(2)] public int X { get; set; }
    [ProtoMember(3)] public int Y { get; set; }
    [ProtoMember(4)] public int Z { get; set; }
    [ProtoMember(5)] public List<string> Kinds { get; set; } = new();
    [ProtoMember(6)] public List<string> Lines { get; set; } = new();
    [ProtoMember(7)] public string About { get; set; } = "";
    [ProtoMember(8)] public string Stores { get; set; } = "";
    [ProtoMember(9)] public string History { get; set; } = "";
    [ProtoMember(10)] public string Said { get; set; } = "";
    [ProtoMember(11)] public string You { get; set; } = "";
}

/// <summary>A player handing the town what a request asks for.</summary>
[ProtoContract]
public class BringPacket
{
    [ProtoMember(1)] public int X { get; set; }
    [ProtoMember(2)] public int Y { get; set; }
    [ProtoMember(3)] public int Z { get; set; }
    [ProtoMember(4)] public string Kind { get; set; } = "";
}

/// <summary>The notice board's window: what is wanted, with a button to give each, and the town's news, stores and history.</summary>
public class GuiDialogNotice : GuiDialog
{
    private const double Width = 620, Height = 360, Row = 28;
    private static readonly string[] Names = { "Wanted", "The town", "Stores", "History" };
    private NoticePacket data = new();
    private int open;

    public GuiDialogNotice(ICoreClientAPI capi) : base(capi) { }

    public override string? ToggleKeyCombinationCode => null;

    public void Show(NoticePacket packet)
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
        double top = GuiStyle.TitleBarHeight + 32;

        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("vintagetowns-notice", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(data.Title, () => TryClose())
            .BeginChildElements(background);
        Tabs.Add(composer, Names, ElementBounds.Fixed(0, GuiStyle.TitleBarHeight, Width, 25), i =>
        {
            open = i;
            capi.Event.EnqueueMainThreadTask(Compose, "vt-notice");
        });

        if (open == 0)
        {
            // protobuf leaves an empty list null on arrival
            var kinds = data.Kinds ?? new List<string>();
            double y = top;
            composer.AddStaticText($"To this town you are: {data.You}.", CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y, Width, Row));
            y += Row;
            composer.AddStaticText(kinds.Count == 0 ? "The town wants for nothing just now." : data.Said.Length > 0 ? data.Said : "The town would be glad of:",
                CairoFont.WhiteSmallishText(), ElementBounds.Fixed(0, y, Width, Row));
            y += Row + 6;
            for (int i = 0; i < kinds.Count; i++)
            {
                var kind = kinds[i];
                composer.AddStaticText(data.Lines[i], CairoFont.WhiteSmallText(), ElementBounds.Fixed(0, y + 3, Width - 100, Row))
                    .AddSmallButton("Give", () => Send(kind), ElementBounds.Fixed(Width - 90, y, 80, 22), EnumButtonStyle.Small, "give" + i);
                y += Row;
            }
            SingleComposer = composer.EndChildElements().Compose();
        }
        else
        {
            var clip = ElementBounds.Fixed(0, top, Width, Height);
            var textBounds = clip.ForkContainingChild(0, 0, 0, 0);
            string text = open == 1 ? data.About : open == 2 ? data.Stores : data.History;
            SingleComposer = composer
                    .BeginClip(clip)
                        .AddRichtext(GuiDialogTownText.Escape(text), CairoFont.WhiteSmallText(), textBounds, "text")
                    .EndClip()
                    .AddVerticalScrollbar(OnScroll, ElementStdBounds.VerticalScrollbar(clip), "scrollbar")
                .EndChildElements()
                .Compose();
            var rich = SingleComposer.GetRichtext("text");
            rich.CalcHeightAndPositions();
            SingleComposer.GetScrollbar("scrollbar").SetHeights((float)Height, (float)(rich.TotalHeight / RuntimeEnv.GUIScale));
        }
        Tabs.Select(SingleComposer, open, Names.Length);
    }

    private bool Send(string kind)
    {
        capi.Network.GetChannel(TownWindow.Channel).SendPacket(new BringPacket { X = data.X, Y = data.Y, Z = data.Z, Kind = kind });
        return true;
    }

    private void OnScroll(float value)
    {
        var bounds = SingleComposer.GetRichtext("text").Bounds;
        bounds.fixedY = -value;
        bounds.CalcWorldBounds();
    }
}
