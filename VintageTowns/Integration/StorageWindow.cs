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
}

[ProtoContract]
public class StorageAreaRow
{
    [ProtoMember(1)] public int Number { get; set; }
    [ProtoMember(2)] public string Text { get; set; } = "";
    [ProtoMember(3)] public string Goods { get; set; } = "";
    [ProtoMember(4)] public bool Removable { get; set; }
}

/// <summary>The server's side of the storage window (decision 418).</summary>
public static class StorageWindow
{
    public static StorageWindowPacket Build(IWorldAccessor world, TownData town, BlockPos at)
    {
        StorageStacks.Refresh(world, town);
        var packet = new StorageWindowPacket { Town = town.Name };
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
                Count(held, slot.Itemstack);
            }
            string here = area.Contains(at.X, at.Z) ? " (you are here)" : "";
            packet.Areas.Add(new StorageAreaRow
            {
                Number = ++number,
                Goods = goods,
                Removable = !area.Posts,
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
        double total = 26 + Math.Max(1, data.Areas.Count) * AreaHeight + 26 + chestLines * 18 + 20;
        double view = Math.Min(total, Math.Max(200, capi.Render.FrameHeight / RuntimeEnv.GUIScale - 180));
        var clip = ElementBounds.Fixed(0, GuiStyle.TitleBarHeight + 4, Width, view);
        var content = ElementBounds.Fixed(0, 0, Width, total);
        clip.WithChild(content);
        var scrollbar = ElementStdBounds.VerticalScrollbar(clip);

        SingleComposer?.Dispose();
        var composer = capi.Gui.CreateCompo("vintagetowns-storage", dialog)
            .AddShadedDialogBG(background)
            .AddDialogTitleBar(data.Town + ": storage", () => TryClose())
            .BeginChildElements(background);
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
        Heading("Storage areas", at);
        at += 26;
        if (data.Areas.Count == 0)
        {
            Body("None yet. Click two opposite corners near the town with the surveyor's stick in storage mode, then open this window again.", at, AreaHeight);
            at += AreaHeight;
        }
        var choices = StorageAreas.Kinds.Select(k => (k.Key, k.Label)).Append(("none", "Nothing")).ToList();
        double buttonWidth = (Width - choices.Count * Gap) / (choices.Count + 1);   // one more for Remove
        foreach (var area in data.Areas)
        {
            Body(area.Text, at, TextHeight);
            for (int i = 0; i < choices.Count; i++)
            {
                var (key, label) = choices[i];
                bool current = area.Goods == key || (area.Goods == "" && key == "none");
                int number = area.Number;
                composer.AddSmallButton(current ? $"[ {label} ]" : label, () =>
                {
                    capi.SendChatMessage($"/vt storage {data.Town.Replace(' ', '_')} {number} {key}");
                    return true;
                }, Inside(i * (buttonWidth + Gap), at + TextHeight, buttonWidth, ButtonHeight));
            }
            if (area.Removable)
            {
                int gone = area.Number;
                composer.AddSmallButton("Remove", () =>
                {
                    capi.SendChatMessage($"/vt storage {data.Town.Replace(' ', '_')} {gone} remove");
                    return true;
                }, Inside(choices.Count * (buttonWidth + Gap), at + TextHeight, buttonWidth, ButtonHeight));
            }
            at += AreaHeight;
        }
        Heading("Chests", at);
        at += 26;
        Body(data.Chests, at, chestLines * 18 + 20);

        composer.EndClip();
        composer.EndChildElements();
        SingleComposer = composer.Compose();
        var bar = SingleComposer.GetScrollbar("scrollbar");
        bar.SetHeights((float)view, (float)total);
        // Stay where the player was when a button redraws the window
        bar.CurrentYPosition = Math.Min(scrolled, (float)Math.Max(0, total - view));
        content.fixedY = -bar.CurrentYPosition;
        content.CalcWorldBounds();
    }
}
