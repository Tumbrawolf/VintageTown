using System;
using System.Linq;
using System.Collections.Generic;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace VintageTowns.Integration;

/// <summary>
/// A menu of buttons for testing, opened with Ctrl+Shift+T or the client command .vtmenu. Each button just sends
/// the matching /vt command as the player, so it works the same as typing it and needs the same privileges.
/// </summary>
public class GuiDialogTownMenu : GuiDialog
{
    private const string OpenKey = "vintagetowns-menu";
    private const double ButtonWidth = 150, ButtonHeight = 28, Gap = 8, Columns = 3;

    private string town = "Test", person = "", job = "";
    private int tab;

    /// <summary>The menu's tabs, and which sections of buttons each one shows.</summary>
    private static readonly (string Name, string[] Sections)[] Groups =
    {
        ("Town", new[] { "Town", "Building sites", "Building pile" }),
        ("People", new[] { "People", "Find people", "Walking" }),
        ("Planning", new[] { "Layout", "Zones", "Crafting" }),
        ("Testing", new[] { "Time", "Mood (test aid: held until freed)", "Ground stacks (test aid)", "Checks" }),
    };

    /// <summary>Label, command. {town}, {person} and {job} are filled from the fields; blank when a field is empty.</summary>
    private static readonly (string Section, (string Label, string Command)[] Buttons)[] Sections =
    {
        ("Town", new[]
        {
            ("Create town here", "/vt town create {town}"),
            ("Town info", "/vt town info {town}"),
            ("Ledger", "/vt town ledger {town}"),
            ("Plan", "/vt town plan {town}"),
            ("Rescan", "/vt town scan {town}"),
            ("Adopt beds/chests", "/vt town adopt {town}"),
            ("Give looked-at", "/vt town give {town}"),
            ("Storage window", "/vt storage {town}"),
            ("Scouts map", "/vt town map {town}"),
            ("What the town knows of the land", "/vt stake {town} finds"),
            ("List towns", "/vt town list"),
            ("Towns you have found", "/towns"),
            ("Remove town", "/vt town remove {town}"),
        }),
        ("People", new[]
        {
            ("Spawn person", "/vt npc spawn {town}"),
            ("Make hungry", "/vt npc hungry {town}"),
            ("Set job (pin)", "/vt npc job {town} {person} {job}"),
            ("Job: auto", "/vt npc job {town} {person} auto"),
            ("Let the town decide everyone's job", "/vt npc job {town} all auto"),
            ("Send this explorer out now", "/vt npc sendout {town} {person}"),
            ("Send all explorers out now", "/vt npc sendout {town} all"),
        }),
        ("Time", new[]
        {
            ("+1 hour", "/time add 1 hours"),
            ("+1 day", "/time add 1 days"),
            ("+10 days", "/time add 10 days"),
            ("+20 days", "/time add 20 days"),
        }),
        ("Walking", new[]
        {
            ("Walk person to looked-at", "/vt walk to {town} {person}"),
            ("Send everyone to looked-at", "/vt walk all {town}"),
            ("Build obstacle course", "/vt walk course"),
            ("Our pathfinder on/off", "/vt walk own"),
            ("Walk log on/off", "/vt walk debug"),
            ("Clear path marks", "/vt walk clear"),
        }),
        ("Mood (test aid: held until freed)", new[]
        {
            ("Person: miserable (10)", "/vt npc mood {town} {person} 10"),
            ("Person: low (30)", "/vt npc mood {town} {person} 30"),
            ("Person: steady (50)", "/vt npc mood {town} {person} 50"),
            ("Person: cheerful (70)", "/vt npc mood {town} {person} 70"),
            ("Person: joyful (90)", "/vt npc mood {town} {person} 90"),
            ("Person: free", "/vt npc mood {town} {person} free"),
            ("Town: miserable (10)", "/vt npc mood {town} all 10"),
            ("Town: low (30)", "/vt npc mood {town} all 30"),
            ("Town: steady (50)", "/vt npc mood {town} all 50"),
            ("Town: cheerful (70)", "/vt npc mood {town} all 70"),
            ("Town: joyful (90)", "/vt npc mood {town} all 90"),
            ("Town: free", "/vt npc mood {town} all free"),
        }),
        ("Find people", new[]
        {
            ("Find person (beacon)", "/vt find {town} {person}"),
            ("Find everyone (beacons)", "/vt find {town} all"),
            ("Clear beacons", "/vt find stop"),
        }),
        ("Building sites", new[]
        {
            ("Stake out the longhouse", "/vt stake {town} set"),
            ("Stake out a hut", "/vt stake {town} hut"),
            ("Stake out the storage shed", "/vt stake {town} shed"),
            ("Stake out the potter's workshop", "/vt stake {town} workshop"),
            ("Stake out the library", "/vt stake {town} library"),
            ("Dig the town cellar", "/vt stake {town} cellar"),
            ("Stake out the food building", "/vt stake {town} food"),
            ("Tidy the chests now", "/vt stake {town} tidy"),
            ("Check buildings for damage now", "/vt stake {town} repair"),
            ("Fill the block I'm looking at with water", "/vt stake {town} water"),
            ("Where the stakes are", "/vt stake {town} info"),
            ("Take the stakes up", "/vt stake {town} remove"),
        }),
        ("Building pile", new[]
        {
            ("Start pile at the building site", "/vt stock {town} start"),
            ("Start pile beside me", "/vt stock {town} here"),
            ("What the pile holds and needs", "/vt stock {town} info"),
            ("Remove the pile", "/vt stock {town} remove"),
        }),
        ("Ground stacks (test aid)", new[]
        {
            ("Lay test stacks beside me", "/vt pile test"),
            ("Take the test stacks away", "/vt pile clear"),
        }),
        ("Zones", new[]
        {
            ("Show all zones", "/vt zones show"),
            ("Hide all zones", "/vt zones hide"),
        }),
        ("Layout", new[]
        {
            ("Read the land here", "/vt land"),
            ("Try layout here", "/vt layout try"),
            ("Plan town layout here", "/vt layout plan {town}"),
            ("Show town layout", "/vt layout show {town}"),
            ("Hide layout", "/vt layout hide"),
        }),
        ("Crafting", new[]
        {
            ("What can be made", "/vt craft list"),
            ("Order craft (job field)", "/vt craft order {town} {job} 1"),
            ("Show orders", "/vt craft orders {town}"),
            ("Clear orders", "/vt craft clear {town}"),
        }),
        ("Checks", new[]
        {
            ("Self-check", "/vt selfcheck"),
        }),
    };

    public GuiDialogTownMenu(ICoreClientAPI capi) : base(capi)
    {
        capi.Input.RegisterHotKey(OpenKey, "Vintage Towns menu", GlKeys.T, HotkeyType.GUIOrOtherControls, false, true, true);
        capi.Input.SetHotKeyHandler(OpenKey, _ => { Toggle(); return true; });
        capi.ChatCommands.Create("vtmenu")
            .WithDescription("Open the Vintage Towns test menu")
            .HandleWith(_ => { capi.Event.EnqueueMainThreadTask(Toggle, "vtmenu"); return Vintagestory.API.Common.TextCommandResult.Success(); });
    }

    private new void Toggle()
    {
        if (IsOpened()) TryClose(); else TryOpen();
    }

    public override string? ToggleKeyCombinationCode => null;

    public override bool TryOpen()
    {
        Compose();
        return base.TryOpen();
    }

    private string Fill(string command)
    {
        string Value(string v) => v.Trim().Replace(' ', '_');
        return command.Replace("{town}", Value(town)).Replace("{person}", Value(person)).Replace("{job}", Value(job));
    }

    private void Compose()
    {
        var dialog = ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.RightMiddle)
            .WithFixedAlignmentOffset(-20, 0);
        var background = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
        background.BothSizing = ElementSizing.FitToChildren;

        double fullWidth = Columns * ButtonWidth + (Columns - 1) * Gap;
        double y = GuiStyle.TitleBarHeight + 4;
        var label = CairoFont.WhiteSmallText();

        var composer = capi.Gui.CreateCompo("vintagetowns-menu", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar("Vintage Towns", () => TryClose())
            .BeginChildElements(background);

        // Fields: town, person and job, side by side
        double fieldWidth = (fullWidth - 2 * Gap) / 3;
        void Field(int i, string text, string key, string value, Action<string> changed)
        {
            double x = i * (fieldWidth + Gap);
            composer.AddStaticText(text, label, ElementBounds.Fixed(x, y, fieldWidth, 20));
            composer.AddTextInput(ElementBounds.Fixed(x, y + 22, fieldWidth, 28), changed, CairoFont.TextInput(), key);
        }
        Field(0, "Town", "town", town, v => town = v);
        Field(1, "Person", "person", person, v => person = v);
        Field(2, "Job", "job", job, v => job = v);
        y += 60;

        Tabs.Add(composer, Groups.Select(g => g.Name).ToList(), ElementBounds.Fixed(0, y, fullWidth, 25), i =>
        {
            tab = i;
            capi.Event.EnqueueMainThreadTask(Compose, "vt-tabs");
        });
        y += 32;
        var shown = Groups[tab].Sections.Select(name => Sections.First(s => s.Section == name)).ToList();

        // The buttons are longer than a screen: they sit in a clipped area with a scrollbar (the fields above stay put)
        double RowsHeight(int count) => ((count - 1) / (int)Columns + 1) * (ButtonHeight + Gap) + 6;
        double total = shown.Sum(s => 26 + RowsHeight(s.Buttons.Length)) + 40;
        double room = capi.Render.FrameHeight / RuntimeEnv.GUIScale - y - 140;
        double view = Math.Min(total, Math.Max(200, room));

        var clip = ElementBounds.Fixed(0, y, fullWidth, view);
        var content = ElementBounds.Fixed(0, 0, fullWidth, total);
        clip.WithChild(content);
        var scrollbar = ElementStdBounds.VerticalScrollbar(clip);
        composer.AddVerticalScrollbar(value =>
        {
            content.fixedY = -value;
            content.CalcWorldBounds();
        }, scrollbar, "scrollbar");
        composer.BeginClip(clip);

        double at = 0;
        foreach (var (section, buttons) in shown)
        {
            // Dynamic text, not static: static text is painted into the background and would not move with the scrolling
            composer.AddDynamicText(section, CairoFont.WhiteSmallishText(), Inside(0, at, fullWidth, 22));
            at += 26;
            for (int i = 0; i < buttons.Length; i++)
            {
                var (text, command) = buttons[i];
                double x = i % (int)Columns * (ButtonWidth + Gap);
                double row = i / (int)Columns * (ButtonHeight + Gap);
                composer.AddSmallButton(text, () => { Run(command); return true; }, Inside(x, at + row, ButtonWidth, ButtonHeight));
            }
            at += RowsHeight(buttons.Length);
        }
        composer.AddDynamicText("Ctrl+Shift+T opens this menu. Results of info, ledger and plan open in a window.",
            CairoFont.WhiteDetailText(), Inside(0, at, fullWidth, 36));

        composer.EndClip();
        composer.EndChildElements();

        ElementBounds Inside(double x, double top, double width, double height)
        {
            var bounds = ElementBounds.Fixed(x, top, width, height);
            content.WithChild(bounds);
            return bounds;
        }

        SingleComposer?.Dispose();
        SingleComposer = composer.Compose();
        Tabs.Select(SingleComposer, tab, Groups.Length);
        SingleComposer.GetScrollbar("scrollbar").SetHeights((float)view, (float)total);
        SingleComposer.GetTextInput("town").SetValue(town);
        SingleComposer.GetTextInput("person").SetValue(person);
        SingleComposer.GetTextInput("job").SetValue(job);
    }

    private void Run(string command)
    {
        string line = Fill(command);
        if (line.Contains("{") || line.Contains("  "))
        {
            capi.ShowChatMessage("Vintage Towns menu: fill in the Town, Person and Job fields this button needs.");
            return;
        }
        capi.SendChatMessage(line);
    }
}
