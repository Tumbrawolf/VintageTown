using System.Linq;
using System.Collections.Generic;
using System.Text;
using Vintagestory.API.MathTools;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Planning;
using VintageTowns.Integration.Entities;

namespace VintageTowns.Integration;

/// <summary>
/// Admin/debug commands under /vt. Town creation here is a stand-in until world generation
/// places towns.
/// </summary>
public static class Commands
{
    private const string NotLoaded = "Some of the town's storage isn't loaded; go nearer and try again.";

    /// <summary>
    /// Long answers open in a window on the player's screen instead of crowding the chat. The console, which has no
    /// screen, gets the text as before.
    /// </summary>
    private static TextCommandResult Present(ICoreServerAPI api, TextCommandCallingArgs args, string title, string text) =>
        TownWindow.Show(api, args.Caller.Player, title, text)
            ? TextCommandResult.Success($"{title}: shown in a window.")
            : TextCommandResult.Success(text);

    private static TextCommandResult Present(ICoreServerAPI api, TextCommandCallingArgs args, string title, IReadOnlyList<Page> pages) =>
        TownWindow.Show(api, args.Caller.Player, title, pages)
            ? TextCommandResult.Success($"{title}: shown in a window.")
            : TextCommandResult.Success(Pages.Flat(pages));

    private static TextCommandResult ReadLand(ICoreServerAPI api, TextCommandCallingArgs args, int radius)
    {
        radius = System.Math.Clamp(radius, 8, 96);
        var at = args.Caller.Player.Entity.Pos;
        var map = new VintageTowns.Core.Layout.LandMap((int)at.X, (int)at.Z, radius);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        map.Build(new GameLandSource(api.World.BlockAccessor));
        watch.Stop();

        var sb = new StringBuilder();
        sb.AppendLine($"Land within {radius} blocks of {(int)at.X - VintageTowns.Core.Data.BlockCoord.MapOffsetX}, {(int)at.Z - VintageTowns.Core.Data.BlockCoord.MapOffsetZ} (read in {watch.ElapsedMilliseconds} ms):");
        sb.Append(map.Stats().Describe());
        foreach (var (w, d, label) in new[] { (25, 25, "the town square (25 by 25)"), (8, 10, "a small lot (8 by 10)"), (12, 14, "a medium lot (12 by 14)"), (16, 20, "a large lot (16 by 20)") })
        {
            var best = map.BestSite(w, d, maxRange: 3);
            sb.AppendLine(best is { } b
                ? $"Best place for {label}: {b.X - VintageTowns.Core.Data.BlockCoord.MapOffsetX}, {b.Z - VintageTowns.Core.Data.BlockCoord.MapOffsetZ}; height {b.MinHeight} to {b.MaxHeight}, levelling {b.LevelCost} blocks, clearing {b.Trees} trees, {b.Plants} grass and plants, {b.Rubble} loose stones."
                : $"No place for {label} (needs dry, free ground within 3 blocks of height).");
        }
        api.Logger.Notification("[VintageTowns] Land map round {0}, {1}:\n{2}\nKey: {3}", (int)at.X, (int)at.Z, map.Picture(2), VintageTowns.Core.Layout.LandMap.Key);
        return Present(api, args, "Land map", sb.ToString());
    }

    /// <summary>Plans a layout round a place on the real land. Nothing is built.</summary>
    internal static (VintageTowns.Core.Layout.TownLayout layout, VintageTowns.Core.Layout.LandMap map, long ms) PlanAt(ICoreServerAPI api, int cx, int cz)
    {
        var map = new VintageTowns.Core.Layout.LandMap(cx, cz, 64);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        map.Build(new GameLandSource(api.World.BlockAccessor));
        var layout = VintageTowns.Core.Layout.LayoutPlanner.Plan(map, cx, cz);
        watch.Stop();
        return (layout, map, watch.ElapsedMilliseconds);
    }

    /// <summary>
    /// A new town on the best ground near <paramref name="near"/> (decision 532): its layout planned there and its first people
    /// standing in the square (decision 530).
    /// </summary>
    internal static (TownData? town, string note) Found(ICoreServerAPI api, VintageTownsModSystem mod, Core.TownRegistry towns, string name, BlockPos near,
        (int x, int z)? chosen = null)
    {
        var centre = new BlockCoord(near.X, near.Y, near.Z);
        Core.Layout.TownLayout? layout = null;
        Core.Layout.LandMap? map = null;
        try
        {
            var wide = new Core.Layout.LandMap(near.X, near.Z, Core.Layout.TownSite.Reach + Core.Layout.TownSite.Timber);
            wide.Build(new GameLandSource(api.World.BlockAccessor));
            var spot = chosen ?? Core.Layout.TownSite.Best(wide, near.X, near.Z) ?? (near.X, near.Z);
            // Too little soil even for raised plots: no town (decision 633)
            int soil = Core.Layout.SoilPlots.SoilColumns(wide, spot.x, spot.z);
            if (soil < Core.Layout.SoilPlots.FewestSoil)
                return (null, $"There is too little soil near here for a town to feed itself ({soil} blocks of ground); try somewhere else.");
            var planned = PlanAt(api, spot.x, spot.z);
            if (planned.layout.Valid)
            {
                (layout, map) = (planned.layout, planned.map);
                var square = layout.Square;
                centre = new BlockCoord(square.MidX, layout.SquareLevel + 1, square.MidZ);
            }
        }
        catch (System.Exception e) { api.Logger.Warning("[VintageTowns] Planning the layout of {0} failed: {1}", name, e.Message); }

        var town = towns.CreateTown(name, centre, api.World.Calendar.TotalDays);
        if (layout != null) town.Layout = layout.ToData(api.World.Calendar.TotalDays);
        // Beds only: a chest already standing may be one nobody can walk to, so a new town uses only its own (decision 621)
        mod.Scanner?.Adopt(town, chests: false);
        town.FoundingOwed = true;
        town.FarSurveyOwed = true;
        town.QuernOwed = true;
        town.LonghouseOwed = layout != null;

        // The first people stand on open, dry ground by the middle of the square
        var places = new System.Collections.Generic.List<Vec3d>();
        int wanted = System.Math.Clamp(mod.Config.Founders, 1, 12);
        if (map != null)
            for (int r = 1; r <= 10 && places.Count < wanted; r++)
                for (int dx = -r; dx <= r && places.Count < wanted; dx += 2)
                    foreach (int dz in new[] { -r, r })
                    {
                        var col = map.At(centre.X + dx, centre.Z + dz);
                        if (places.Count < wanted && col.Known && !col.Wet && (col.Cover & (Core.Layout.Cover.Tree | Core.Layout.Cover.Built)) == 0)
                            places.Add(new Vec3d(centre.X + dx + 0.5, col.Height + 1, centre.Z + dz + 0.5));
                    }
        int founders = 0;
        for (int i = 0; i < wanted && mod.Spawner != null; i++)
            if (mod.Spawner.CreateAndSpawn(town, i < places.Count ? places[i] : near.ToVec3d().Add(0.5, 0, 0.5)).Item2 != null) founders++;

        string note = layout == null ? " No ground near was fit to plan on, so it stands where you are."
            : $" Square at {new BlockCoord(layout.Square.MidX, centre.Y, layout.Square.MidZ)}, {layout.Lots.Count} lots.";
        note += founders == wanted ? $" {founders} people came with it." : $" Only {founders} of {wanted} people could be spawned; see the server log.";
        return (town, note);
    }

    private static TextCommandResult PlanLayout(ICoreServerAPI api, VintageTownsModSystem mod, TextCommandCallingArgs args, TownData? save)
    {
        var at = args.Caller.Player.Entity.Pos;
        int cx = (int)at.X, cz = (int)at.Z;
        var (layout, map, ms) = PlanAt(api, cx, cz);
        if (save != null && layout.Valid)
        {
            save.Layout = layout.ToData(api.World.Calendar.TotalDays);
            TownRegistry.Record(save, api.World.Calendar.TotalDays, "The town's layout was planned: a square, a main road and lots.");
        }
        var text = $"Layout round {cx - VintageTowns.Core.Data.BlockCoord.MapOffsetX}, {cz - VintageTowns.Core.Data.BlockCoord.MapOffsetZ} (planned in {ms} ms){(save != null ? $" and saved for {save.Name}" : ", not saved")}:\n" + layout.Describe()
                   + (layout.Valid ? "\n" + LayoutOverlay.Legend : "");
        api.Logger.Notification("[VintageTowns] {0}\n{1}\nKey: {2}; {3}", text, layout.Picture(map, 2), VintageTowns.Core.Layout.TownLayout.Key, VintageTowns.Core.Layout.LandMap.Key);
        if (args.Caller.Player is IServerPlayer p) mod.Overlay?.Show(p, layout);
        return Present(api, args, "Town layout", text);
    }

    private static TextCommandResult ShowLedger(ICoreServerAPI api, TextCommandCallingArgs args, VintageTownsModSystem mod, TownData town)
    {
        if (mod.Books?.Read(town) is not { } ledger) return TextCommandResult.Error(NotLoaded);
        double today = api.World.Calendar.TotalDays;
        string Trend(string code, double now, double per = 1) =>
            LedgerHistory.ChangePerDay(town, code, now, today) is { } c && System.Math.Abs(c / per) >= 0.05 ? $" ({c / per:+0.#;-0.#} a day)" : "";

        var sb = new StringBuilder();
        var building = new StringBuilder();
        var goods = new StringBuilder();
        double perDay = System.Math.Max(1, town.Npcs.Count * mod.Config.SatietyPerDay);
        goods.AppendLine($"{town.Storage.Count} storage container(s), {ledger.FreeSlots} of {ledger.Slots} slots free");
        sb.AppendLine($"Food: {ledger.FoodDays(town.Npcs.Count, mod.Config.SatietyPerDay):0.#} days for {town.Npcs.Count} people");
        if (mod.FoodStock != null) foreach (var line in mod.FoodStock.Describe(town)) sb.AppendLine("  " + line);
        if (town.Layout is { Valid: true } && mod.Roads != null)
        {
            var (left, blocked, total) = mod.Roads.Remaining(town);
            building.AppendLine($"Road: {total - left.Count - blocked} of {total} cells paved, {left.Count} to pave, {blocked} left alone (wet, built on or treed)");
        }
        if (town.Site != null && mod.SiteWork != null) building.AppendLine(mod.SiteWork.Describe(town));
        if (town.Site != null && town.Rallying)
            building.AppendLine($"BUILDING IS ON HOLD: food is short. The town last counted {town.FoodDaysNow:0.#} days and builds again at {TownData.RallyBelowFoodDays:0}. Its builders are out after food and other work.");
        if (town.Pile != null && mod.Piles != null) building.AppendLine(mod.Piles.Describe(town));
        double? change = LedgerHistory.ChangePerDay(town, Ledger.Food, ledger.TotalFood, today);
        if (change is { } f) sb.AppendLine($"  stores changing by {f / perDay:+0.##;-0.##;0} days' food each day");
        foreach (var (kind, satiety) in ledger.FoodKinds.OrderByDescending(k => k.Value)) sb.AppendLine($"  {kind}: {satiety / perDay:0.#} days");
        foreach (var (code, n) in ledger.Goods.OrderBy(g => g.Key.StartsWith("tool:")).ThenBy(g => g.Key)) goods.AppendLine($"{mod.Books.NameOf(code)}: {n:0}{Trend(code, n)}");
        return Present(api, args, $"{town.Name}: what's in store", new[]
        {
            Pages.Of("Food", new[] { sb.ToString() }, "No food in store."),
            Pages.Of("Goods", new[] { goods.ToString() }, "Nothing in store."),
            Pages.Of("Building", new[] { building.ToString() }, "Nothing being built."),
        });
    }

    private static TextCommandResult ShowPlan(ICoreServerAPI api, TextCommandCallingArgs args, VintageTownsModSystem mod, TownData town)
    {
        if (mod.Books?.View(town) is not { } view) return TextCommandResult.Error(NotLoaded);
        var needs = Adviser.Needs(view);
        var day = Helping.Plan(view, needs, town.PlanNeed, town.SmallPlanNeed);
        var sb = new StringBuilder();
        var who = new StringBuilder();
        if (needs.Count == 0) sb.AppendLine($"{town.Name} has nobody to plan for, or nothing it needs.");
        else
        {
            sb.AppendLine($"{town.Name} works on two things at once:");
            sb.AppendLine($"  Large project: {(day.Large == null ? "none" : day.Large.Project)}");
            sb.AppendLine($"  Small project: {(day.Small == null ? "none" : day.Small.Project)}");
        }
        // Chat is drawn as VTML: a bare < or > is a markup error and the whole message silently vanishes
        foreach (var n in needs) sb.AppendLine($"{(n == day.Large || n == day.Small ? "*" : "-")} {n.Name} {n.Urgency * 100:0}%: {n.Reason}{(n == day.Large || n == day.Small ? "" : $". {n.Project}")}");
        if (mod.Config.PlannerAssignsJobs)
        {
            who.AppendLine("Who would work on what:");
            foreach (var d in day.Duties)
                who.AppendLine($"  {d.Person.Name} ({Jobs.Describe(d.Person.Job)}): {(d.Need == "" ? "own work" : $"{d.Job}, for {d.Need}")}{(d.Helping ? ", helping" : "")}");
        }
        foreach (var j in Adviser.JobChanges(view)) who.AppendLine($"Job: {j.Person.Name}, now {Jobs.Describe(j.Person.Job)}, would become {j.Job} ({j.Reason})");
        sb.AppendLine("Advice only; nothing is changed.");
        return Present(api, args, $"{town.Name}: the plan", new[]
        {
            Pages.Of("Needs", new[] { sb.ToString() }, "Nothing needed."),
            Pages.Of("Who does what", new[] { who.ToString() }, "Nobody is assigned work."),
        });
    }

    public static void Register(ICoreServerAPI api, VintageTownsModSystem mod)
    {
        var parsers = api.ChatCommands.Parsers;
        var towns = mod.Towns;

        TextCommandResult WithTown(TextCommandCallingArgs args, System.Func<TownData, TextCommandResult> action)
        {
            var town = towns.FindByName((string)args[0]);
            if (town != null) return action(town);

            string existing = towns.Towns.Count == 0
                ? "There are no towns yet."
                : "Existing towns: " + string.Join(", ", towns.Towns.Select(t => t.Name)) + ".";
            return TextCommandResult.Error(
                $"No town named '{args[0]}'. Create it first with /vt town create {args[0]}. {existing}");
        }

        // For any player, not only whoever runs the server
        api.ChatCommands.Create("towns")
            .WithDescription("The towns you have found, as you last saw them")
            .RequiresPrivilege(Privilege.chat)
            .RequiresPlayer()
            .HandleWith(args =>
            {
                var at = args.Caller.Player.Entity.Pos;
                return Present(api, args, "Towns you have found", Core.Sightings.List(mod.Towns.Towns, args.Caller.Player.PlayerUID,
                    (int)at.X, (int)at.Z, (int)api.World.Calendar.TotalDays));
            });

        api.ChatCommands.Create("vt")
            .WithDescription("Vintage Towns admin and debug commands")
            .RequiresPrivilege(Privilege.controlserver)

            .BeginSubCommand("selfcheck")
                .WithDescription("Check the mod's assumptions about the game")
                .HandleWith(args =>
                {
                    var results = mod.SelfCheck.Run(api.Logger);
                    var sb = new StringBuilder();
                    sb.AppendLine($"Self-check: {results.Count(r => r.Ok)}/{results.Count} passed");
                    foreach (var r in results)
                    {
                        sb.AppendLine($"{(r.Ok ? "OK  " : "FAIL")} {r.Name}{(r.Ok ? "" : ": " + r.Detail)}");
                    }
                    return Present(api, args, "Self-check", sb.ToString());
                })
            .EndSubCommand()

            .BeginSubCommand("debug")
                .WithDescription("Debug switches")
                .BeginSubCommand("ai")
                    .WithDescription("Toggle logging of town AI decisions to the server log")
                    .HandleWith(_ =>
                    {
                        mod.DebugAi = !mod.DebugAi;
                        return TextCommandResult.Success("AI debug logging " + (mod.DebugAi ? "on" : "off") + ".");
                    })
                .EndSubCommand()
            .EndSubCommand()

            .BeginSubCommand("town")
                .WithDescription("Manage towns")

                .BeginSubCommand("create")
                    .WithDescription("Create a test town centered on your position")
                    .RequiresPlayer()
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args =>
                    {
                        string name = (string)args[0];
                        if (towns.FindByName(name) != null || mod.Founding?.Looking(name) == true)
                        {
                            return TextCommandResult.Error($"A town named '{name}' already exists.");
                        }
                        string Created(TownData town, string note) => $"Created town '{town.Name}' at {town.Center}. Found {town.Beds.Count} bed(s) " +
                            $"in enclosed rooms and {town.Storage.Count} storage container(s)." + note;
                        var player = args.Caller.Player as IServerPlayer;
                        var now = mod.Founding!.Found(name, args.Caller.Entity.Pos.AsBlockPos, (town, note) =>
                            player?.SendMessage(Vintagestory.API.Config.GlobalConstants.GeneralChatGroup,
                                town == null ? note : Created(town, note), EnumChatType.Notification));
                        if (now is not { } founded)
                            return TextCommandResult.Success($"The ground here could not feed a town. Looking for better ground up to "
                                + $"{mod.Config.FoundingSearch} blocks away; this can take a few minutes. You will be told when it is founded.");
                        return founded.town == null ? TextCommandResult.Error(founded.note) : TextCommandResult.Success(Created(founded.town, founded.note));
                    })
                .EndSubCommand()

                .BeginSubCommand("list")
                    .WithDescription("List all towns")
                    .HandleWith(_ =>
                    {
                        if (towns.Towns.Count == 0) return TextCommandResult.Success("No towns.");
                        var lines = towns.Towns.Select(t =>
                            $"{t.Name} at {t.Center}, {t.Npcs.Count} NPC(s), founded day {t.FoundedTotalDays:0}");
                        return TextCommandResult.Success(string.Join("\n", lines));
                    })
                .EndSubCommand()

                .BeginSubCommand("info")
                    .WithDescription("Show a town's beds, storage and people")
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        double now = api.World.Calendar.TotalHours;
                        var sb = new StringBuilder();
                        var people = new StringBuilder();
                        sb.AppendLine($"{town.Name} at {town.Center}, radius {town.Radius}");
                        sb.AppendLine($"Beds in enclosed rooms: {town.Beds.Count}, storage: {town.Storage.Count}");
                        foreach (var areaJob in WorkAreas.AllJobs)
                        {
                            string label = MarkerService.JobName(areaJob);
                            var (areas, unpaired) = WorkAreas.Pair(town.Markers, areaJob);
                            if (areas.Count == 0 && unpaired.Count == 0)
                            {
                                sb.AppendLine(areaJob == WorkAreas.Forestry
                                    ? "Forestry: no area marked; woodcutters cut outside the town"
                                    : $"{label}: no area marked");
                            }
                            foreach (var area in areas)
                            {
                                string extra = areaJob == WorkAreas.Farm ? $", field level y={FieldPlanner.SurfaceY(area)}" : "";
                                sb.AppendLine($"{label} area: {area}{extra}");
                            }
                            foreach (var m in unpaired) sb.AppendLine($"{label} marker at {m.Pos} has no partner (opposite corner within {WorkAreas.MaxSide} blocks)");
                        }
                        float hour = api.World.Calendar.HourOfDay;
                        sb.AppendLine($"Time now {(int)hour:00}:{(int)(hour % 1 * 60):00}; townspeople sleep 20:00-06:00");
                        foreach (var npc in town.Npcs)
                        {
                            var e = api.World.GetEntityById(npc.EntityId);
                            string where = e == null ? "not loaded" : $"at {e.Pos.AsBlockPos}, {e.State}";
                            string bed = npc.HasBed ? $"bed at {npc.Bed}" : "no bed";
                            string pinned = npc.JobPinned ? ", pinned" : "";
                            people.AppendLine($"- {Core.Couples.FullName(npc)} ({npc.Gender}, {(npc.Child ? "child" : Jobs.Describe(npc.Job))}{pinned}): hunger {Needs.Hunger(npc, now):0.00}, {bed}, {where}");
                            if (Core.Couples.PartnerOf(town, npc) is { } partner) people.AppendLine($"    partner: {Core.Couples.FullName(partner)}{(npc.HasHome ? ", in the family's hut" : ", no house yet")}");
                            people.AppendLine($"    likes: {string.Join(", ", Core.Tastes.Of(npc.Id))}");
                            if (mod.Config.PlannerAssignsJobs)
                            {
                                if (npc.DutyDay == (int)api.World.Calendar.TotalDays && npc.DutyNeed != "")
                                    people.AppendLine($"    today: {npc.DutyJob}, for {npc.DutyNeed}{(npc.DutyJob != npc.Job ? " (helping)" : "")}");
                                bool off = Morale.IsOff(npc, (int)api.World.Calendar.TotalDays, town.Rallying);
                                people.AppendLine($"    mood: {Morale.Describe(npc)}{(off ? ", taking the day off" : "")}");
                            }
                            if (e is EntityTownsperson tp)
                            {
                                var held = tp.RightHandItemSlot?.Itemstack;
                                var carried = tp.Carry?.Where(s => !s.Empty)
                                    .GroupBy(s => s.Itemstack!.GetName())
                                    .Select(g => $"{g.Sum(s => s.StackSize)} {g.Key}").ToList();
                                string heldText = held == null ? "nothing" : $"{held.GetName()} ({held.Collectible.GetRemainingDurability(held)} durability)";
                                string carriedText = carried == null || carried.Count == 0 ? "nothing" : string.Join(", ", carried);
                                people.AppendLine($"    holding {heldText}; carrying {carriedText}");
                                if (tp.Status != "") people.AppendLine($"    {tp.Status}");
                            }
                        }
                        return Present(api, args, town.Name, new[]
                        {
                            Pages.Of("Town", new[] { sb.ToString() }, ""),
                            Pages.Of("People", new[] { people.ToString() }, "Nobody lives here yet."),
                            Pages.Of("Stalled", mod.Stalls.Current(town.Id, api.World.Calendar.TotalHours), "Nothing is holding the town up."),
                            Pages.Of("History", town.History.TakeLast(30).Reverse().Select(h => $"Day {h.TotalDays:0}: {h.Text}"), "Nothing has happened yet."),
                        });
                    }))
                .EndSubCommand()

                .BeginSubCommand("ledger")
                    .WithDescription("Show what a town has in store")
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args => WithTown(args, town => ShowLedger(api, args, mod, town)))
                .EndSubCommand()

                .BeginSubCommand("map")
                    .WithDescription("The scouts' map: what the town knows of the land round it, drawn")
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args => WithTown(args, town => MapWindow.Show(api, args.Caller.Player, town)
                        ? TextCommandResult.Success($"{town.Name}: the map is shown in a window.")
                        : TextCommandResult.Success(Exploration.Describe(town, api.World.Calendar.TotalDays))))
                .EndSubCommand()

                .BeginSubCommand("plan")
                    .WithDescription("Show what a town would do next, and why (advice only)")
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args => WithTown(args, town => ShowPlan(api, args, mod, town)))
                .EndSubCommand()

                .BeginSubCommand("scan")
                    .WithDescription("Recheck a town's own beds and storage")
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        if (mod.Scanner == null || !mod.Scanner.Scan(town))
                        {
                            return TextCommandResult.Error("The town's area isn't loaded.");
                        }
                        mod.Markers?.Validate(town);
                        mod.Trees?.Invalidate(town);
                        return TextCommandResult.Success(
                            $"{town.Name}: {town.Beds.Count} bed(s) in enclosed rooms, {town.Storage.Count} storage container(s).");
                    }))
                .EndSubCommand()

                .BeginSubCommand("give")
                    .WithDescription("Give a town the bed or storage container you're looking at")
                    .RequiresPlayer()
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        var at = args.Caller.Player?.CurrentBlockSelection?.Position;
                        string? what = at == null ? null : mod.Scanner?.Give(town, at);
                        return what == null
                            ? TextCommandResult.Error("Look at a bed or a storage container first.")
                            : TextCommandResult.Success($"{town.Name} now owns this {what}. It has {town.Beds.Count} usable bed(s) and {town.Storage.Count} storage container(s).");
                    }))
                .EndSubCommand()

                .BeginSubCommand("adopt")
                    .WithDescription("Give a town every enclosed bed and storage container around it")
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        if (mod.Scanner == null || !mod.Scanner.Adopt(town)) return TextCommandResult.Error("The town's area isn't loaded.");
                        return TextCommandResult.Success($"{town.Name} now has {town.Beds.Count} usable bed(s) and {town.Storage.Count} storage container(s).");
                    }))
                .EndSubCommand()

                .BeginSubCommand("remove")
                    .WithDescription("Remove a town (its people stay in the world, unlinked)")
                    .WithArgs(parsers.Word("name"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        towns.Remove(town);
                        return TextCommandResult.Success($"Removed town '{town.Name}'.");
                    }))
                .EndSubCommand()

            .EndSubCommand()

            .BeginSubCommand("npc")
                .WithDescription("Manage townspeople")

                .BeginSubCommand("spawn")
                    .WithDescription("Add a new person to a town, spawned at your position")
                    .RequiresPlayer()
                    .WithArgs(parsers.Word("town"), parsers.OptionalWordRange("gender", "male", "female"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        if (mod.Spawner == null) return TextCommandResult.Error("Not ready yet.");
                        string? gender = args.Parsers[1].IsMissing ? null : (string)args[1];
                        var (npc, entity) = mod.Spawner.CreateAndSpawn(town, args.Caller.Entity.Pos.XYZ, gender);
                        if (entity == null) return TextCommandResult.Error("Couldn't spawn the entity; see the server log.");
                        string bed = npc.HasBed ? $"Assigned bed at {npc.Bed}." : "No free bed in an enclosed room.";
                        return TextCommandResult.Success($"{npc.Name} joined {town.Name}. {bed}");
                    }))
                .EndSubCommand()

                .BeginSubCommand("sendout")
                    .WithDescription("Send a scout or prospector out now; person 'all' for every one of them")
                    .WithArgs(parsers.Word("town"), parsers.Word("person"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        string name = (string)args[1];
                        bool all = string.Equals(name, "all", System.StringComparison.OrdinalIgnoreCase);
                        var told = town.Npcs.Where(n => Jobs.Explores(n.Job) && !n.Away && (all || string.Equals(n.Name, name, System.StringComparison.OrdinalIgnoreCase))).ToList();
                        if (told.Count == 0) return TextCommandResult.Error($"No scout or prospector at home to send{(all ? "" : $" called '{name}'")}.");
                        foreach (var n in told) n.SendOut = true;
                        double hour = api.World.Calendar.HourOfDay;
                        return TextCommandResult.Success($"{string.Join(", ", told.Select(n => n.Name))}: setting out once they finish what they are doing."
                            + (hour >= 20 || hour < 6 ? " It is night, so they leave when they wake." : hour >= 16 ? " It is late, so a trip with no food to camp on turns back quickly." : ""));
                    }))
                .EndSubCommand()

                .BeginSubCommand("job")
                    .WithDescription("Give a townsperson a job (" + string.Join(", ", Jobs.Available) + ", or none)")
                    .WithArgs(parsers.Word("town"), parsers.Word("person"), parsers.Word("job"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        string name = (string)args[1];
                        if (string.Equals(name, "all", System.StringComparison.OrdinalIgnoreCase)
                            && string.Equals((string)args[2], "auto", System.StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (var p in town.Npcs)
                            {
                                p.JobPinned = false;
                                p.JobSetDay = api.World.Calendar.TotalDays - Adviser.JobLockDays;   // free to change now
                            }
                            town.DutyDay = -1;   // and today's duties are handed out again
                            mod.Planner?.Run(town);
                            return TextCommandResult.Success((mod.Planner?.Enabled == true ? "The town has decided everyone's job: " : "Nobody is pinned now, but the planner is turned off: ")
                                + string.Join(", ", town.Npcs.Select(p => $"{p.Name} ({Jobs.Describe(p.Job)})")) + ".");
                        }
                        var npc = town.Npcs.FirstOrDefault(n => string.Equals(n.Name, name, System.StringComparison.OrdinalIgnoreCase));
                        if (npc == null)
                        {
                            return TextCommandResult.Error($"Nobody named '{name}' in {town.Name}. People: " +
                                string.Join(", ", town.Npcs.Select(n => n.Name)) + ".");
                        }
                        if (npc.Child) return TextCommandResult.Error($"{npc.Name} is a child and has no job yet.");
                        if (string.Equals((string)args[2], "auto", System.StringComparison.OrdinalIgnoreCase))
                        {
                            npc.JobPinned = false;
                            return TextCommandResult.Success($"{npc.Name}'s job is the planner's to decide again (now {Jobs.Describe(npc.Job)}).");
                        }
                        string? job = Jobs.Parse((string)args[2]);
                        if (job == null)
                        {
                            return TextCommandResult.Error($"Unknown job '{args[2]}'. Jobs: {string.Join(", ", Jobs.Available)}, none, or auto to hand it back to the planner.");
                        }
                        npc.Job = job;
                        npc.JobPinned = true;
                        npc.JobSetDay = api.World.Calendar.TotalDays;
                        if (job != Jobs.Woodcutter) mod.Reservations.ReleaseAll(npc.Id);
                        return TextCommandResult.Success($"{npc.Name} is now {(job == Jobs.None ? "without a job" : "a " + job)}, pinned: the planner won't change it. Use 'auto' to undo that.");
                    }))
                .EndSubCommand()

                .BeginSubCommand("mood")
                    .WithDescription("Test aid: set a person's mood (0 to 100) and hold it there; person 'all' for the whole town; value 'free' lets it drift again")
                    .WithArgs(parsers.Word("town"), parsers.Word("person"), parsers.Word("value"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        string who = (string)args[1], value = (string)args[2];
                        var people = string.Equals(who, "all", System.StringComparison.OrdinalIgnoreCase)
                            ? town.Npcs.ToList()
                            : town.Npcs.Where(n => string.Equals(n.Name, who, System.StringComparison.OrdinalIgnoreCase)).ToList();
                        if (people.Count == 0) return TextCommandResult.Error($"Nobody named '{who}' in {town.Name}. People: " + string.Join(", ", town.Npcs.Select(n => n.Name)) + ", or all.");
                        bool free = string.Equals(value, "free", System.StringComparison.OrdinalIgnoreCase);
                        double mood = 0;
                        if (!free && !double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out mood))
                            return TextCommandResult.Error($"'{value}' is not a mood: give 0 to 100, or free.");
                        foreach (var p in people)
                        {
                            if (free) { p.MoodPinned = false; continue; }
                            if (p.Steadiness <= 0) p.Steadiness = 1;
                            p.Mood = System.Math.Clamp(mood, 0, 100);
                            p.MoodPinned = true;
                        }
                        return TextCommandResult.Success(free
                            ? $"{(people.Count == 1 ? people[0].Name : town.Name)}: mood drifts again."
                            : $"{(people.Count == 1 ? people[0].Name : "Everyone in " + town.Name)}: mood set to {System.Math.Clamp(mood, 0, 100):0} ({Moods.Word(mood)}) and held there. Use free to release it.");
                    }))
                .EndSubCommand()

                .BeginSubCommand("hungry")
                    .WithDescription("Debug: make everyone in a town hungry")
                    .WithArgs(parsers.Word("town"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        double now = api.World.Calendar.TotalHours;
                        foreach (var npc in town.Npcs) npc.LastFedTotalHours = now - Needs.HoursUntilHungry;
                        return TextCommandResult.Success($"Everyone in {town.Name} is now hungry.");
                    }))
                .EndSubCommand()

            .EndSubCommand()

            .BeginSubCommand("land")
                .WithDescription("Read the land round you (height, slope, water, trees, ground) and report where a 25 by 25 square would fit")
                .RequiresPlayer()
                .WithArgs(parsers.OptionalInt("radius", 48))
                .HandleWith(args => ReadLand(api, args, (int)args[0]))
            .EndSubCommand()

            .BeginSubCommand("craft")
                .WithDescription("Crafting by townspeople: what can be made, and standing orders (docs/BUILD-0.1C.md step 6)")

                .BeginSubCommand("list")
                    .WithDescription("List what the town can make, and from what")
                    .HandleWith(args => Present(api, args, "What can be made", VintageTowns.Integration.Crafting.CraftingText.RecipeList()))
                .EndSubCommand()

                .BeginSubCommand("order")
                    .WithDescription("Order a town to make some of something (see /vt craft list for the names)")
                    .WithArgs(parsers.Word("town"), parsers.Word("recipe"), parsers.OptionalInt("count", 1))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        string id = (string)args[1];
                        if (VintageTowns.Core.Crafting.Recipes.Find(id) is not { } recipe) return TextCommandResult.Error($"No recipe '{id}'. Names: {string.Join(", ", VintageTowns.Core.Crafting.Recipes.All.Select(r => r.Id))}.");
                        int count = System.Math.Clamp((int)args[2], 1, 50);
                        mod.CraftOrders.Add(town, id, count);
                        return TextCommandResult.Success($"{town.Name} is ordered to make {count} x {recipe.Name}. A gatherer does it when the goods are in storage.");
                    }))
                .EndSubCommand()

                .BeginSubCommand("orders")
                    .WithDescription("Show a town's standing orders")
                    .WithArgs(parsers.Word("town"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        var orders = mod.CraftOrders.For(town);
                        return TextCommandResult.Success(orders.Count == 0 ? $"{town.Name} has no orders."
                            : string.Join("\n", orders.Select(o => $"{o.Remaining} x {VintageTowns.Core.Crafting.Recipes.Find(o.RecipeId)?.Name ?? o.RecipeId}")));
                    }))
                .EndSubCommand()

                .BeginSubCommand("clear")
                    .WithDescription("Cancel a town's standing orders")
                    .WithArgs(parsers.Word("town"))
                    .HandleWith(args => WithTown(args, town => { mod.CraftOrders.Clear(town); return TextCommandResult.Success("Orders cleared."); }))
                .EndSubCommand()

            .EndSubCommand()

            .BeginSubCommand("layout")
                .WithDescription("Town layouts (square, main road, civic site, lots): planned on paper and shown as coloured boxes; nothing is built")

                .BeginSubCommand("try")
                    .WithDescription("Plan a layout round where you stand and show it, without saving it")
                    .RequiresPlayer()
                    .HandleWith(args => PlanLayout(api, mod, args, null))
                .EndSubCommand()

                .BeginSubCommand("plan")
                    .WithDescription("Plan a layout for a town round where you stand (re-plans it), save it and show it")
                    .RequiresPlayer()
                    .WithArgs(parsers.Word("town"))
                    .HandleWith(args => WithTown(args, town => PlanLayout(api, mod, args, town)))
                .EndSubCommand()

                .BeginSubCommand("show")
                    .WithDescription("Show a town's saved layout as coloured boxes")
                    .RequiresPlayer()
                    .WithArgs(parsers.Word("town"))
                    .HandleWith(args => WithTown(args, town =>
                    {
                        if (town.Layout == null || !town.Layout.Valid) return TextCommandResult.Error($"{town.Name} has no layout yet. Use Plan layout here.");
                        var layout = VintageTowns.Core.Layout.TownLayout.FromData(town.Layout);
                        mod.Overlay?.Show((IServerPlayer)args.Caller.Player, layout);
                        return TextCommandResult.Success(LayoutOverlay.Legend);
                    }))
                .EndSubCommand()

                .BeginSubCommand("hide")
                    .WithDescription("Clear the layout boxes from your screen")
                    .RequiresPlayer()
                    .HandleWith(args => { mod.Overlay?.Hide((IServerPlayer)args.Caller.Player); return TextCommandResult.Success("Layout boxes cleared."); })
                .EndSubCommand()

            .EndSubCommand()

            .BeginSubCommand("find")
                .WithDescription("Find townspeople: a coloured beacon over each, and where they are. Person 'all' for everyone in the town; 'stop' clears the beacons")
                .RequiresPlayer()
                .WithArgs(parsers.Word("town"), parsers.OptionalWord("person"))
                .HandleWith(args =>
                {
                    var player = (IServerPlayer)args.Caller.Player;
                    string who = args.Parsers[1].IsMissing ? "all" : (string)args[1];
                    if (string.Equals((string)args[0], "stop", System.StringComparison.OrdinalIgnoreCase)) { mod.Beacons?.Stop(player); return TextCommandResult.Success("Beacons cleared."); }
                    return WithTown(args, town =>
                    {
                        if (string.Equals(who, "stop", System.StringComparison.OrdinalIgnoreCase)) { mod.Beacons?.Stop(player); return TextCommandResult.Success("Beacons cleared."); }
                        var people = string.Equals(who, "all", System.StringComparison.OrdinalIgnoreCase)
                            ? town.Npcs.ToList()
                            : town.Npcs.Where(n => string.Equals(n.Name, who, System.StringComparison.OrdinalIgnoreCase)).ToList();
                        if (people.Count == 0) return TextCommandResult.Error($"Nobody named '{who}' in {town.Name}. People: " + string.Join(", ", town.Npcs.Select(n => n.Name)) + ", or all.");
                        mod.Beacons?.Show(player, people);
                        return Present(api, args, "Find people", "Beacons on for 3 minutes (a tall coloured column over each person).\n" + mod.Beacons?.Describe(player, people));
                    });
                })
            .EndSubCommand()

            .BeginSubCommand("stake")
                .WithDescription("Staking out a building: 'set' stakes the longhouse on the civic site, 'hut' a hut on a free lot, 'cellar' the town cellar, 'food' the food building over it, 'shed' the storage shed, 'workshop' the potter's workshop, 'finds' what scouts and prospectors have learned, 'water' to fill the block you look at (nowater clears), 'info' says where, 'remove' takes them up")
                .WithArgs(parsers.Word("town"), parsers.Word("what"))
                .HandleWith(args => WithTown(args, town =>
                {
                    if (mod.Stakes == null) return TextCommandResult.Error("Not ready.");
                    if (((string)args[1]).ToLowerInvariant() == "finds") return Present(mod.ServerApi!, args, $"{town.Name}: what is known", Exploration.Tabs(town, mod.ServerApi!.World.Calendar.TotalDays));
                    return TextCommandResult.Success(((string)args[1]).ToLowerInvariant() switch
                    {
                        "set" => mod.Stakes.Set(town, VintageTowns.Core.Building.Design.Longhouse),
                        "hut" => mod.Stakes.Set(town, VintageTowns.Core.Building.Design.Hut),
                        "shed" => mod.Stakes.Set(town, VintageTowns.Core.Building.Design.Shed),
                        "food" => mod.Stakes.Set(town, VintageTowns.Core.Building.Design.Food),
                        "workshop" => mod.Stakes.Set(town, VintageTowns.Core.Building.Design.Workshop),
                        "library" => mod.Stakes.Set(town, VintageTowns.Core.Building.Design.Library),
                        "repair" => mod.SiteWork?.CheckRepairs(town, now: true) ?? "Not ready.",
                        "tidy" => $"Tidied {town.Name}'s chests: {ChestSorter.SortAll(mod.ServerApi!.World, town)} item(s) moved.",
                        "water" or "nowater" => WaterWork.Pick(mod.ServerApi!.World.BlockAccessor, town, args.Caller.Player?.CurrentBlockSelection?.Position,
                            ((string)args[1]).ToLowerInvariant() == "nowater"),
                        "cellar" => CellarWork.Stake(mod.ServerApi!, town),
                        "remove" => mod.Stakes.Remove(town),
                        _ => mod.Stakes.Describe(town) + "\n" + mod.SiteWork?.Describe(town) + "\n" + CellarWork.Describe(mod.ServerApi!, town),
                    });
                }))
            .EndSubCommand()

            .BeginSubCommand("storage")
                .WithDescription("Opens the storage window; with an area number and goods (firewood, sticks, stones, planks, none) sets what that area holds, or remove takes it away")
                .RequiresPlayer()
                .WithArgs(parsers.Word("town"), parsers.OptionalInt("area"), parsers.OptionalWord("goods"))
                .HandleWith(args => WithTown(args, town =>
                {
                    var player = (IServerPlayer)args.Caller.Player;
                    if (args.Parsers[2].IsMissing == false)
                    {
                        string what = ((string)args[2]).ToLowerInvariant();
                        if (what == "remove")
                        {
                            var areas = WorkAreas.Pair(town.Markers, WorkAreas.Storage).areas;
                            int n = (int)args[1];
                            if (n < 1 || n > areas.Count) return TextCommandResult.Error("No such storage area.");
                            mod.Markers?.RemoveArea(town, areas[n - 1]);
                        }
                        else if (!StorageWindow.SetGoods(town, (int)args[1], what))
                            return TextCommandResult.Error("No such storage area, or not a kind of goods it can hold.");
                    }
                    api.Network.GetChannel(TownWindow.Channel).SendPacket(StorageWindow.Build(api.World, town, player.Entity.Pos.AsBlockPos), player);
                    return TextCommandResult.Success($"{town.Name}: storage shown in a window.");
                }))
            .EndSubCommand()

            .BeginSubCommand("zone")
                .WithDescription("A button of the surveyor's stick's manage window: change or remove one area")
                .RequiresPlayer()
                .WithArgs(parsers.Word("town"), parsers.Word("job"), parsers.Int("cornerx"), parsers.Int("cornerz"), parsers.Int("x"), parsers.Int("z"), parsers.Word("what"))
                .HandleWith(args => WithTown(args, town =>
                {
                    var player = (IServerPlayer)args.Caller.Player;
                    if (mod.Markers == null || !StorageWindow.Change(mod.Markers, town, (string)args[1], (int)args[2], (int)args[3], ((string)args[6]).ToLowerInvariant()))
                        return TextCommandResult.Error("That area can't be changed that way.");
                    api.Network.GetChannel(TownWindow.Channel).SendPacket(StorageWindow.Zones(api.World, mod.Towns.Towns, (int)args[4], (int)args[5]), player);
                    return TextCommandResult.Success("Area changed.");
                }))
            .EndSubCommand()

            .BeginSubCommand("stock")
                .WithDescription("The town's building pile: 'start' sets it up (beside the civic site, or 'here' beside you), 'info' says what it holds and needs, 'remove' takes it away")
                .RequiresPlayer()
                .WithArgs(parsers.Word("town"), parsers.Word("what"))
                .HandleWith(args => WithTown(args, town =>
                {
                    var player = (IServerPlayer)args.Caller.Player;
                    string what = ((string)args[1]).ToLowerInvariant();
                    if (mod.Piles == null) return TextCommandResult.Error("Not ready.");
                    return what switch
                    {
                        "start" or "here" => TextCommandResult.Success(mod.Piles.Start(town, player.Entity.Pos.AsBlockPos, what == "here")),
                        "remove" => TextCommandResult.Success(mod.Piles.Remove(town)),
                        _ => town.Pile == null ? TextCommandResult.Success($"{town.Name} has no pile. Use start.") : Present(api, args, $"{town.Name}: the building pile", mod.Piles.Describe(town)),
                    };
                }))
            .EndSubCommand()

            .BeginSubCommand("pile")
                .WithDescription("Test aid: 'pile test' lays a ground stack of sticks, planks and firewood beside you; 'pile clear' takes them away again")
                .RequiresPlayer()
                .WithArgs(parsers.Word("what"))
                .HandleWith(args =>
                {
                    var player = (IServerPlayer)args.Caller.Player;
                    var world = player.Entity.World;
                    var at = player.Entity.Pos.AsBlockPos;
                    var codes = new[] { "game:stick", "game:plank-oak", "game:firewood" };
                    var sb = new System.Text.StringBuilder();
                    for (int i = 0; i < codes.Length; i++)
                    {
                        var cell = new Vintagestory.API.MathTools.BlockPos(at.X + 2 + i, at.Y, at.Z, at.dimension);
                        if (string.Equals((string)args[0], "clear", System.StringComparison.OrdinalIgnoreCase))
                        {
                            var got = GroundStacks.Take(world, cell, 99);
                            sb.AppendLine(got == null ? $"nothing at {new BlockCoord(cell.X, cell.Y, cell.Z)}" : $"took {got.StackSize} {codes[i]} from {new BlockCoord(cell.X, cell.Y, cell.Z)}");
                            continue;
                        }
                        var item = world.GetItem(new AssetLocation(codes[i]));
                        if (item == null) { sb.AppendLine($"{codes[i]}: no such item"); continue; }
                        int n = GroundStacks.Add(world, cell, new ItemStack(item, 20), out string why);
                        sb.AppendLine(n > 0 ? $"laid {n} {codes[i]} at {new BlockCoord(cell.X, cell.Y, cell.Z)}" : $"{codes[i]}: {why}");
                    }
                    return TextCommandResult.Success(sb.ToString());
                })
            .EndSubCommand()

            .BeginSubCommand("zones")
                .WithDescription("Show or hide every work area (forestry, farm, gathering, digging) near you, without holding a marker")

                .BeginSubCommand("show")
                    .WithDescription("Outline all work areas near you")
                    .RequiresPlayer()
                    .HandleWith(args => { mod.Highlighter?.SetShowAll((IServerPlayer)args.Caller.Player, true); return TextCommandResult.Success("Showing all zones. Forestry green, farm yellow, gathering purple, digging orange; a red box is a marker with no partner."); })
                .EndSubCommand()

                .BeginSubCommand("hide")
                    .WithDescription("Stop outlining all work areas (holding a marker still shows that job's)")
                    .RequiresPlayer()
                    .HandleWith(args => { mod.Highlighter?.SetShowAll((IServerPlayer)args.Caller.Player, false); return TextCommandResult.Success("Zones hidden."); })
                .EndSubCommand()

            .EndSubCommand()

            .BeginSubCommand("walk")
                .WithDescription("Pathfinder tests (docs/PATHFINDER.md)")

                .BeginSubCommand("to")
                    .WithDescription("Send a person to the block you are looking at, and show the route")
                    .RequiresPlayer()
                    .WithArgs(parsers.Word("town"), parsers.Word("person"))
                    .HandleWith(args => WithTown(args, town => VintageTowns.Integration.Walking.WalkTests.WalkTo(api, mod, args, town, (string)args[1])))
                .EndSubCommand()

                .BeginSubCommand("all")
                    .WithDescription("Send everyone in the town to the block you are looking at, all at once (a crowd test)")
                    .RequiresPlayer()
                    .WithArgs(parsers.Word("town"))
                    .HandleWith(args => WithTown(args, town => VintageTowns.Integration.Walking.WalkTests.WalkAll(api, mod, args, town)))
                .EndSubCommand()

                .BeginSubCommand("course")
                    .WithDescription("Build the obstacle course at your feet, running east")
                    .RequiresPlayer()
                    .HandleWith(args => VintageTowns.Integration.Walking.WalkTests.BuildCourse(api, mod, args))
                .EndSubCommand()

                .BeginSubCommand("own")
                    .WithDescription("Switch townspeople between our pathfinder and the game's, for this session")
                    .HandleWith(_ => VintageTowns.Integration.Walking.WalkTests.ToggleOwn(mod))
                .EndSubCommand()

                .BeginSubCommand("debug")
                    .WithDescription("Toggle logging of routes, replans and rescues")
                    .HandleWith(_ => VintageTowns.Integration.Walking.WalkTests.ToggleDebug(mod))
                .EndSubCommand()

                .BeginSubCommand("clear")
                    .WithDescription("Remove the path marks")
                    .RequiresPlayer()
                    .HandleWith(args => VintageTowns.Integration.Walking.WalkTests.ClearPath(api, args))
                .EndSubCommand()

            .EndSubCommand();
    }
}
