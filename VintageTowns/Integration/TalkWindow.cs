using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.Client;

namespace VintageTowns.Integration;

/// <summary>What the talk window shows: who it is, what they think of you, what they just said, and what you can ask.</summary>
[ProtoContract]
public class TalkPacket
{
    [ProtoMember(1)] public long EntityId { get; set; }
    [ProtoMember(2)] public string Title { get; set; } = "";
    [ProtoMember(3)] public string You { get; set; } = "";
    [ProtoMember(4)] public string Said { get; set; } = "";
    [ProtoMember(5)] public List<string> Keys { get; set; } = new();
    [ProtoMember(6)] public List<string> Labels { get; set; } = new();
}

/// <summary>A player asking something of the townsperson in front of them.</summary>
[ProtoContract]
public class AskPacket
{
    [ProtoMember(1)] public long EntityId { get; set; }
    [ProtoMember(2)] public string Topic { get; set; } = "";
}

/// <summary>Talking with a townsperson (decision 756).</summary>
public class GuiDialogTalk : GuiDialog
{
    private const double Width = 480, Words = 130, Row = 30;
    private TalkPacket data = new();

    public GuiDialogTalk(ICoreClientAPI capi) : base(capi) { }

    public override string? ToggleKeyCombinationCode => null;

    public void Show(TalkPacket packet)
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
        double y = GuiStyle.TitleBarHeight + 6;

        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("vintagetowns-talk", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(data.Title, () => TryClose())
            .BeginChildElements(background);
        composer.AddStaticText(data.You, CairoFont.WhiteDetailText(), ElementBounds.Fixed(0, y, Width, 22));
        y += 28;
        composer.AddRichtext(GuiDialogTownText.Escape(data.Said), CairoFont.WhiteSmallishText(), ElementBounds.Fixed(0, y, Width, Words), "said");
        y += Words + 8;
        // protobuf leaves an empty list null on arrival
        var keys = data.Keys ?? new List<string>();
        for (int i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            composer.AddSmallButton(data.Labels[i], () => Ask(key), ElementBounds.Fixed(0, y, Width, 24), EnumButtonStyle.Small, "ask" + i);
            y += Row;
        }
        SingleComposer = composer.EndChildElements().Compose();
    }

    private bool Ask(string topic)
    {
        Send(topic);
        return true;
    }

    private void Send(string topic) => capi.Network.GetChannel(TownWindow.Channel).SendPacket(new AskPacket { EntityId = data.EntityId, Topic = topic });

    public override void OnGuiClosed()
    {
        base.OnGuiClosed();
        Send("bye");
    }
}
