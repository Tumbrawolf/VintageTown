using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;

namespace VintageTowns.Integration;

/// <summary>What the storage window shows: the town's storage areas and what its chests hold.</summary>
[ProtoContract]
public class StorageWindowPacket
{
    [ProtoMember(1)] public string Town { get; set; } = "";
    [ProtoMember(2)] public List<StorageAreaRow> Areas { get; set; } = new();
    [ProtoMember(3)] public string Chests { get; set; } = "";
    [ProtoMember(4)] public string Title { get; set; } = "";
    [ProtoMember(5)] public string Heading { get; set; } = "";
    [ProtoMember(6)] public string Empty { get; set; } = "";
}

[ProtoContract]
public class StorageAreaRow
{
    [ProtoMember(1)] public int Number { get; set; }
    [ProtoMember(2)] public string Text { get; set; } = "";
    [ProtoMember(3)] public string Goods { get; set; } = "";
    [ProtoMember(4)] public bool Removable { get; set; }
    /// <summary>The command a button sends, without its last word (the goods, or remove).</summary>
    [ProtoMember(5)] public string Command { get; set; } = "";
    [ProtoMember(6)] public bool HasGoods { get; set; }
}

/// <summary>The server's side of the storage window (decision 418).</summary>
public static class StorageWindow
{
    public static StorageWindowPacket Build(IWorldAccessor world, TownData town, BlockPos at)
    {
        StorageStacks.Refresh(world, town);
        var packet = new StorageWindowPacket
        {
            Town = town.Name, Title = town.Name + ": storage", Heading = "Storage areas",
            Empty = "None yet. Click two opposite corners near the town with the surveyor's stick in storage mode, then open this window again.",
        };
        var cells = StorageStacks.Cells(world, town).ToList();
        int number = 0;
        foreach (var area in WorkAreas.Pair(town.Markers, WorkAreas.Storage).areas)
        {
            string goods = town.Markers.FirstOrDefault(m => m.Job == WorkAreas.Storage && m.Pos.Equals(area.CornerA))?.Goods ?? "";
            var held = new Dictionary<string, int>();
            int stacks = 0, places = 0;
            foreach (var (cell, _) in cells.Where(c => area.Contains(c.cell.X, c.cell.Z)))
            {
                places++;
                if (GroundStacks.Slot(world.BlockAccessor, new BlockPos(cell.X, cell.Y, cell.Z)) is not { } slot) continue;
                stacks++;
                Count(held, slot.Itemstack!);
            }
            string here = area.Contains(at.X, at.Z) ? " (you are here)" : "";
            packet.Areas.Add(new StorageAreaRow
            {
                Number = ++number,
                Goods = goods,
                Removable = !area.Posts,
                HasGoods = true,
                Command = $"/vt storage {town.Name.Replace(' ', '_')} {number}",
                Text = $"Area {number}: {area.Width} x {area.Depth} at {area.CornerA}{here}\n" +
                       $"Holds {StorageAreas.Kind(goods)?.Label.ToLowerInvariant() ?? "nothing yet"}; {stacks} of {places} places in use\n" + List(held, 4),
            });
        }

        var chests = new Dictionary<string, int>();
        int slots = 0, free = 0;
        foreach (var c in town.Storage)
            if (TownStorage.Inventory(world, c) is { } inv)
                foreach (var slot in inv)
                {
                    slots++;
                    if (slot.Empty) free++; else Count(chests, slot.Itemstack);
                }
        packet.Chests = $"{town.Storage.Count} chest(s) and other containers, {free} of {slots} slots free\n" + List(chests, 30, "\n");
        return packet;
    }

    /// <summary>The settings of every area that covers this column (the surveyor's stick in manage mode).</summary>
    public static StorageWindowPacket Zones(IWorldAccessor world, IEnumerable<TownData> towns, int x, int z)
    {
        var packet = new StorageWindowPacket { Title = "Areas here", Heading = "Areas at this spot", Empty = "No area here. Click inside one." };
        foreach (var town in towns)
            foreach (var job in WorkAreas.AllJobs)
                foreach (var area in WorkAreas.Pair(town.Markers, job).areas.Where(a => a.Contains(x, z)))
                {
                    bool storage = job == WorkAreas.Storage;
                    string goods = storage ? town.Markers.FirstOrDefault(m => m.Job == job && m.Pos.Equals(area.CornerA))?.Goods ?? "" : "";
                    string holds = storage ? $"Holds {StorageAreas.Kind(goods)?.Label.ToLowerInvariant() ?? "nothing yet"}\n" : "";
                    packet.Areas.Add(new StorageAreaRow
                    {
                        Goods = goods,
                        HasGoods = storage,
                        Removable = !area.Posts,
                        Command = $"/vt zone {town.Name.Replace(' ', '_')} {job} {area.CornerA.X} {area.CornerA.Z} {x} {z}",
                        Text = $"{MarkerService.JobName(job)} area of {town.Name}: {area.Width} x {area.Depth} at {area.CornerA}\n" +
                               holds + (area.Posts ? "Made with markers: break one to remove it" : storage ? "" : "No other settings for this kind yet"),
                    });
                }
        return packet;
    }

    /// <summary>One button press in the zones window: set what a storage area holds, or remove an area. False when it can't be done.</summary>
    public static bool Change(MarkerService markers, TownData town, string job, int cornerX, int cornerZ, string what)
    {
        var area = WorkAreas.Pair(town.Markers, job).areas.FirstOrDefault(a => a.CornerA.X == cornerX && a.CornerA.Z == cornerZ);
        if (area == null) return false;
        if (what == "remove") { markers.RemoveArea(town, area); return !area.Posts; }
        if (job != WorkAreas.Storage || (what != "none" && StorageAreas.Kind(what) == null)) return false;
        foreach (var m in town.Markers.Where(m => m.Job == job && (m.Pos.Equals(area.CornerA) || m.Pos.Equals(area.CornerB))))
            m.Goods = what == "none" ? "" : what;
        return true;
    }

    private static void Count(Dictionary<string, int> into, ItemStack stack)
    {
        string name = stack.GetName();
        into[name] = into.GetValueOrDefault(name) + stack.StackSize;
    }

    private static string List(Dictionary<string, int> held, int most, string between = ", ")
    {
        if (held.Count == 0) return "Empty";
        var lines = held.OrderByDescending(k => k.Value).Take(most).Select(k => $"{k.Value} x {k.Key}");
        return string.Join(between, lines) + (held.Count > most ? $"{between}and {held.Count - most} more kinds" : "");
    }

    /// <summary>Picks what area number <paramref name="number"/> (as listed in the window) holds. Returns false for a bad number or kind.</summary>
    public static bool SetGoods(TownData town, int number, string goods)
    {
        var areas = WorkAreas.Pair(town.Markers, WorkAreas.Storage).areas;
        if (number < 1 || number > areas.Count || (goods != "none" && StorageAreas.Kind(goods) == null)) return false;
        var area = areas[number - 1];
        foreach (var m in town.Markers.Where(m => m.Job == WorkAreas.Storage && (m.Pos.Equals(area.CornerA) || m.Pos.Equals(area.CornerB))))
            m.Goods = goods == "none" ? "" : goods;
        return true;
    }
}

/// <summary>The storage window: each storage area with buttons for what it holds, then what the chests hold.</summary>
public class GuiDialogStorage : GuiDialog
{
    private const double Width = 560, ButtonHeight = 28, Gap = 8, TextHeight = 62, AreaHeight = TextHeight + ButtonHeight + 18;
    private StorageWindowPacket data = new();
    private float scrolled;
    private int tab;

    public GuiDialogStorage(ICoreClientAPI capi) : base(capi) { }

    public override string? ToggleKeyCombinationCode => null;

    public void Show(StorageWindowPacket packet)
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

        double chestLines = data.Chests.Count(c => c == '\n') + 1;
        bool chests = data.Chests != "";
        if (!chests) tab = 0;
        double areasHigh = 26 + Math.Max(1, data.Areas.Count) * AreaHeight;
        double total = tab == 0 ? areasHigh : 26 + chestLines * 18 + 20;
        // The window stays one size from tab to tab
        double room = Math.Max(200, capi.Render.FrameHeight / RuntimeEnv.GUIScale - 212);
        double view = Math.Min(room, Math.Max(areasHigh, chests ? 26 + chestLines * 18 + 20 : 0));
        total = Math.Max(total, view);
        var clip = ElementBounds.Fixed(0, GuiStyle.TitleBarHeight + 36, Width, view);
        var content = ElementBounds.Fixed(0, 0, Width, total);
        clip.WithChild(content);
        var scrollbar = ElementStdBounds.VerticalScrollbar(clip);

        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("vintagetowns-storage", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(data.Title, () => TryClose())
            .BeginChildElements(background);
        var names = chests ? new[] { "Areas", "Chests" } : new[] { "Areas" };
        Tabs.Add(composer, names, ElementBounds.Fixed(0, GuiStyle.TitleBarHeight, Width, 25), i =>
        {
            tab = i;
            scrolled = 0;
            capi.Event.EnqueueMainThreadTask(Compose, "vt-tabs");
        });
        composer.AddVerticalScrollbar(value =>
        {
            scrolled = value;
            content.fixedY = -value;
            content.CalcWorldBounds();
        }, scrollbar, "scrollbar");
        composer.BeginClip(clip);

        ElementBounds Inside(double x, double top, double width, double height)
        {
            var bounds = ElementBounds.Fixed(x, top, width, height);
            content.WithChild(bounds);
            return bounds;
        }
        void Heading(string text, double top) => composer.AddDynamicText(text, CairoFont.WhiteSmallishText(), Inside(0, top, Width, 22));
        void Body(string text, double top, double height) => composer.AddDynamicText(text, CairoFont.WhiteDetailText(), Inside(0, top, Width, height));

        double at = 0;
        if (tab == 1)
        {
            Heading("Chests", at);
            Body(data.Chests, at + 26, chestLines * 18 + 20);
        }
        else
        {
            Heading(data.Heading, at);
            at += 26;
            if (data.Areas.Count == 0)
            {
                Body(data.Empty, at, AreaHeight);
                at += AreaHeight;
            }
            var choices = StorageAreas.Kinds.Select(k => (k.Key, k.Label)).Append(("none", "Nothing")).ToList();
            double buttonWidth = (Width - choices.Count * Gap) / (choices.Count + 1);   // one more for Remove
            foreach (var area in data.Areas)
            {
                Body(area.Text, at, TextHeight);
                for (int i = 0; area.HasGoods && i < choices.Count; i++)
                {
                    var (key, label) = choices[i];
                    bool current = area.Goods == key || (area.Goods == "" && key == "none");
                    composer.AddSmallButton(current ? $"[ {label} ]" : label, () =>
                    {
                        capi.SendChatMessage($"{area.Command} {key}");
                        return true;
                    }, Inside(i * (buttonWidth + Gap), at + TextHeight, buttonWidth, ButtonHeight));
                }
                if (area.Removable)
                {
                    composer.AddSmallButton("Remove", () =>
                    {
                        capi.SendChatMessage($"{area.Command} remove");
                        return true;
                    }, Inside(choices.Count * (buttonWidth + Gap), at + TextHeight, buttonWidth, ButtonHeight));
                }
                at += AreaHeight;
            }
        }

        composer.EndClip();
        composer.EndChildElements();
        SingleComposer = composer.Compose();
        Tabs.Select(SingleComposer, tab, names.Length);
        var bar = SingleComposer.GetScrollbar("scrollbar");
        bar.SetHeights((float)view, (float)total);
        // Stay where the player was when a button redraws the window
        bar.CurrentYPosition = Math.Min(scrolled, (float)Math.Max(0, total - view));
        content.fixedY = -bar.CurrentYPosition;
        content.CalcWorldBounds();
    }
}
