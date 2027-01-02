using VintageTowns.Core.Crafting;
using VintageTowns.Core.Layout;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ProtoBuf;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Persistence;
using VintageTowns.Core.Planning;
using VintageTowns.Core.Walking;

int failed = 0;
void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {what}"); if (!ok) failed++; }
bool Near(double a, double b) => Math.Abs(a - b) < 1e-6;
const double PerDay = 500;

// ---- Hunger
var p = new NpcData { LastFedTotalHours = 0 };
Check("a day without food is hunger 1", Near(Needs.Hunger(p, 24), 1));
Check("hunger stops at 2 however long it's been", Near(Needs.Hunger(p, 24 * 365), 2));
int berries = 0; while (Needs.Hunger(p, 24 * 30) > Needs.FullEnough) { Needs.Eat(p, 80, PerDay, 24 * 30); berries++; }
Check($"after 30 days a person eats {berries} berries (80 each), not about 59 of anything", berries is > 0 and <= 13);
var a = new NpcData(); var b = new NpcData();
Needs.Eat(a, 80, PerDay, 24); Needs.Eat(b, 300, PerDay, 24);
Check("a loaf fills more than a berry", Needs.Hunger(b, 24) < Needs.Hunger(a, 24) - 0.4);
Needs.Eat(b, 5000, PerDay, 24);
Check("eating a lot doesn't store up more than full", Near(Needs.Hunger(b, 24), 0));

// ---- Time away
Check("5 people away 10 days eat 10 days' food", Near(Needs.FoodEatenWhileAway(5, 10, 100_000, PerDay, 3), 25_000));
Check("but leave 3 days' food", Near(Needs.FoodEatenWhileAway(5, 100, 20_000, PerDay, 3), 12_500));
Check("and nothing when there's less than that", Near(Needs.FoodEatenWhileAway(5, 10, 5_000, PerDay, 3), 0));
Check("well-stocked towns wake up nearly full", Needs.HungerAfterAway(25_000, 5, 10, PerDay) <= 0.25 + 1e-9);
Check("empty towns wake up one day hungry, no worse", Near(Needs.HungerAfterAway(0, 5, 100, PerDay), 1));
Check("an empty town doesn't divide by zero", !double.IsNaN(Needs.HungerAfterAway(0, 0, 0, PerDay)));

// ---- Deaths and beds
var reg = new TownRegistry();
var town = reg.CreateTown("Test", new BlockCoord(0, 0, 0), 5);
town.Beds.Add(new BlockCoord(1, 0, 0));
var first = reg.AddNpc(town, "Marta", "female", 0); var second = reg.AddNpc(town, "Olek", "male", 0);
Check("one bed goes to one person", first.HasBed && !second.HasBed);
Check("a death takes them off the list", TownRegistry.RemoveDead(town, first, 9) && town.Npcs.Count == 1);
Check("and their bed goes to someone without one", second.HasBed && second.Bed.Equals(new BlockCoord(1, 0, 0)));
Check("a second report of the same death does nothing", !TownRegistry.RemoveDead(town, first, 9) && town.History.Count == 2);

// ---- History
for (int i = 0; i < 250; i++) TownRegistry.Record(town, i, "event " + i);
Check("history keeps the latest 100 events", town.History.Count(h => !h.Lasting) == 100 && town.History[^1].Text == "event 249");
Check("and never drops the founding or a death", town.History.Any(h => h.Text == "Founded") && town.History.Any(h => h.Text == "Marta died"));

// ---- Seasons
double[] Year(double mean, int from) => Enumerable.Range(0, 108).Select(d => mean + 13 * Math.Sin(2 * Math.PI * (d + from) / 108)).ToArray();
var spring = Season.From(Year(9, 5)); var autumn = Season.From(Year(9, 50)); var winter = Season.From(Year(9, 75)); var tropics = Season.From(Year(25, 0));
Check($"spring wants 10 days of food ({spring.FoodDaysWanted():0})", Near(spring.FoodDaysWanted(), 10));
Check($"autumn wants most of a winter's food ({autumn.Describe()}: {autumn.FoodDaysWanted():0})", autumn.FoodDaysWanted() > 10 + autumn.WinterLength * 0.6);
Check($"winter wants what's left of it ({winter.Describe()}: {winter.FoodDaysWanted():0})", winter.IsWinter && Near(winter.FoodDaysWanted(), 10 + winter.WinterLeft) && winter.WinterLeft < winter.WinterLength);
Check("a place with no winter just wants 10", Near(tropics.FoodDaysWanted(), 10) && !tropics.IsWinter);
Check("a place that never thaws doesn't hang", Season.From(Enumerable.Repeat(-5.0, 108).ToArray()).WinterLeft == 108);

// ---- Ledger
var books = new TownData();
var shelf = new Ledger(); shelf.AddFood("grain", 4000); shelf.AddFood("fruit", 1000); shelf.Add("logs", 10); shelf.Add("logs", 5);
Check("food days count how filling it is", Near(shelf.FoodDays(5, 500), 2) && shelf["logs"] == 15 && shelf["nothing"] == 0);
Check("no change known on the first day", LedgerHistory.Snapshot(books, shelf, 10) && LedgerHistory.ChangePerDay(books, "logs", 15, 10.5) == null);
Check("one snapshot a day", !LedgerHistory.Snapshot(books, shelf, 10));
Check("change per day", Near(LedgerHistory.ChangePerDay(books, "logs", 35, 14)!.Value, 5));
Check("new goods count from nothing", Near(LedgerHistory.ChangePerDay(books, "clay", 8, 14)!.Value, 2));
for (int d = 11; d < 40; d++) LedgerHistory.Snapshot(books, shelf, d);
Check("keeps 8 days", books.LedgerDays.Count == LedgerHistory.DaysKept && books.LedgerDays[^1].Day == 39);

// ---- Planner
NpcData Person(string name, string job = "") => new() { Id = name, Name = name, Job = job };
TownView Town(double foodDays, string[] jobs, int beds = 5, Season? season = null, int plots = 175, Action<Ledger>? more = null)
{
    var l = new Ledger { Slots = 32, FreeSlots = 16 };
    l.AddFood("grain", foodDays * jobs.Length * 500); l.Add("tool:axe", 3); l.Add("tool:hoe", 4); l.Add("seeds", 20); more?.Invoke(l);
    return new TownView { People = jobs.Select((j, i) => Person("P" + i, j)).ToList(), Stores = l, Season = season ?? spring, UsableBeds = beds, StorageCount = 2, FieldPlots = plots, HasGatheringArea = true };
}
string[] five = { "farmer", "gatherer", "woodcutter", "farmer", "gatherer" };
string[] roles = { "farmer", "gatherer", "woodcutter", "builder", "digger", "cook", "hunter", "crafter" };
string Top(TownView v) => Adviser.Needs(v).First().Code;
Check("a healthy town thinks about growing", Top(Town(30, five)) == "growth");
Check("2 days of food is an emergency", Adviser.Needs(Town(2, five)).First() is { Code: "food", Urgency: 1 });
Check("30 days is plenty in spring but not in autumn", Top(Town(30, five)) != "food" && Top(Town(30, five, season: autumn)) == "food");
Check("nobody freezes while there's some food", Top(Town(60, five, beds: 4, season: winter)) == "shelter");
Check("starving comes before beds, even in winter", Top(Town(1, five, beds: 0, season: winter)) == "food");
Check("a woodcutter without an axe needs one", Adviser.Needs(Town(30, five, more: l => l.Add("tool:axe", -3))).First() is { Code: "tool:axe", Project: "Make an axe" });
Check("full chests are noticed", Adviser.Needs(new TownView { People = { Person("A") }, UsableBeds = 1, StorageCount = 1, Stores = FullShelf() }).Any(n => n.Code == "storage"));
Ledger FullShelf() { var l = new Ledger { Slots = 16 }; l.AddFood("grain", 20_000); return l; }
Check("an empty town has no needs and doesn't crash", Adviser.Needs(new TownView()).Count == 0 && Adviser.Choose(Adviser.Needs(new TownView()), "food") == null);
Check("a town with too small a field enlarges it", Adviser.Needs(Town(5, five, plots: 40)).First().Project.StartsWith("Enlarge"));
Check("but not in winter", !Adviser.Needs(Town(5, five, plots: 40, season: winter)).First().Project.StartsWith("Enlarge"));

Need N(string code, double u) => new(code, code, u, "", "");
Check("plans hold while needs are close", Adviser.Choose(new[] { N("food", 0.6), N("shelter", 0.5) }, "shelter")!.Code == "shelter");
Check("and change when something is clearly worse", Adviser.Choose(new[] { N("food", 0.75), N("shelter", 0.5) }, "shelter")!.Code == "food");
Check("and at once when food runs out", Adviser.Choose(new[] { N("food", 1), N("shelter", 0.95) }, "shelter")!.Code == "food");
Check("and when the old need is met", Adviser.Choose(new[] { N("food", 0.3) }, "shelter")!.Code == "food");

Check("a town with every role filled keeps its jobs", Adviser.JobChanges(Town(30, roles)).Count == 0);
Check("doubled jobs give up people to empty roles at once", Adviser.JobChanges(Town(30, five)).Select(c => c.Job).ToHashSet().SetEquals(new[] { "builder", "digger" }));
Check("eight idle people take eight roles", Adviser.JobChanges(Town(30, new[] { "", "", "", "", "", "", "", "" })).Select(c => c.Job).ToHashSet().SetEquals(roles));
var idle = Adviser.JobChanges(Town(30, new[] { "", "", "" }));
Check("three idle people cover three jobs", idle.Select(c => c.Job).ToHashSet().SetEquals(new[] { "farmer", "gatherer", "woodcutter" }));
var doubled = Adviser.JobChanges(Town(30, new[] { "farmer", "farmer", "farmer", "farmer" }));
Check("too many farmers: three move, one stays", doubled.Count == 3 && doubled.Select(c => c.Person.Id).Distinct().Count() == 3 && doubled.Select(c => c.Job).ToHashSet().SetEquals(new[] { "gatherer", "woodcutter", "builder" }));

// ---- Moods
double Settle(double nature, double life, double company = 50, double steady = 1, double from = 50, int days = 200)
{ double m = from; for (int i = 0; i < days; i++) m = Moods.NextDay(m, nature, life, company, steady); return m; }
double good = Moods.Food(0, 3) + 1;
Check($"an ordinary life settles as steady ({Settle(0, good):0})", Moods.Word(Settle(0, good)) == "steady");
Check("a gloomy person sits lower than a cheerful one", Settle(-15, good) < Settle(15, good) - 25);
Check("long hunger makes anyone low or worse", Settle(15, Moods.Food(8, 1)) < 35);
Check("steady people take bad news less hard", Settle(0, -20, steady: 1.4) > Settle(0, -20, steady: 0.6) + 10);
Check("moods stay between 0 and 100", Settle(-20, -500) == 0 && Settle(20, 500) == 100);
Check("people recover", Settle(0, good, from: 0, days: 30) > 45);
Check("one gloomy person among happy ones is lifted, a little", Settle(-15, good, company: 75) - Settle(-15, good, company: 50) is > 2 and < 6);
Check("nobody skips work or refuses help in an emergency", Moods.SkipChance(5, true) == 0 && Moods.Helps(5, true) && !Moods.Helps(5, false));
Check("variety helps, but only up to four kinds", Moods.Food(0, 1) < Moods.Food(0, 4) && Moods.Food(0, 4) == Moods.Food(0, 5));

// ---- Handing out jobs
{
    TownView Jobbed(string[] jobs, double today = 1000, double lastLoss = 0, Action<List<NpcData>>? tweak = null)
    {
        var v = Town(30, jobs);
        tweak?.Invoke(v.People);
        return new TownView { People = v.People, Stores = v.Stores, Season = v.Season, UsableBeds = 4, StorageCount = 2, FieldPlots = 0, Today = today, LastLossDay = lastLoss };
    }
    var pinnedIdle = Jobbed(new[] { "", "", "" }, tweak: ps => ps[0].JobPinned = true);
    var moved = Adviser.JobChanges(pinnedIdle);
    Check("a pinned person is left alone, even with no job", moved.Count == 2 && moved.All(c => c.Person != pinnedIdle.People[0]));
    var pinnedFarmers = Jobbed(new[] { "farmer", "farmer", "farmer", "farmer" }, tweak: ps => { ps[2].JobPinned = true; ps[3].JobPinned = true; });
    var byPin = Adviser.JobChanges(pinnedFarmers);
    Check("pinned farmers stay farmers; the others move", byPin.Count == 2 && byPin.All(c => !c.Person.JobPinned));
    var pinnedAll = Jobbed(new[] { "farmer", "farmer", "farmer", "farmer" }, tweak: ps => ps.ForEach(x => x.JobPinned = true));
    Check("nobody moves when everyone is pinned", Adviser.JobChanges(pinnedAll).Count == 0);

    var recent = Jobbed(new[] { "farmer", "farmer", "farmer", "farmer" }, today: 100, tweak: ps => ps.ForEach(x => x.JobSetDay = 95));
    Check("a job set 5 days ago is still changed to fill an empty role", Adviser.JobChanges(recent).Count == 3);
    foreach (var c in Adviser.JobChanges(recent)) { c.Person.Job = c.Job; c.Person.JobSetDay = 100; }
    Check("and then they stay put", Adviser.JobChanges(recent).Count == 0);
    var aSeason = Jobbed(new[] { "farmer", "farmer", "farmer", "farmer" }, today: 100, tweak: ps => ps.ForEach(x => x.JobSetDay = 100 - Adviser.JobLockDays));
    Check("a season later it can be", Adviser.JobChanges(aSeason).Count == 3);
    var afterLoss = Jobbed(new[] { "farmer", "farmer", "farmer", "farmer" }, today: 100, lastLoss: 98, tweak: ps => ps.ForEach(x => x.JobSetDay = 95));
    Check("a death since it was set frees it to fill the gap", Adviser.JobChanges(afterLoss).Count == 3);
    var idleRecent = Jobbed(new[] { "", "" }, today: 100, tweak: ps => ps.ForEach(x => x.JobSetDay = 99));
    Check("someone with no job is never held back", Adviser.JobChanges(idleRecent).Count == 2);
    Check("a quarter of a 108-day year", Near(Adviser.JobLockDays, 27));
}

// ---- Morale in a town
{
    var rng = new Random(7);
    TownData Make(int people)
    {
        var tn = new TownData { Name = "M" };
        for (int i = 0; i < people; i++) tn.Npcs.Add(new NpcData { Id = "m" + i, Name = "M" + i, HasBed = true });
        return tn;
    }
    var tn = Make(6);
    Morale.UpTo(tn, 100, _ => 0.2, rng);
    Check("everyone gets a nature and steadiness once", tn.Npcs.All(x => x.Steadiness is >= 0.6 and <= 1.4 && x.Nature is >= -20 and <= 20));
    double natureBefore = tn.Npcs[0].Nature;
    Morale.UpTo(tn, 101, _ => 0.2, rng);
    Check("which never change", tn.Npcs[0].Nature == natureBefore);
    Check("a well-fed, housed town is steady", tn.Npcs.All(x => Moods.Word(x.Mood) == "steady") && tn.Npcs.Average(x => x.Mood) is > 45 and < 60);
    int before = tn.MoodDay;
    Morale.UpTo(tn, 101, _ => 0.2, rng);
    Check("working out the same day twice does nothing", tn.MoodDay == before && tn.Npcs.All(x => x.DaysShort == 0));

    var hungry = Make(6); Morale.UpTo(hungry, 100, _ => 1.5, rng);
    Morale.UpTo(hungry, 110, _ => 1.5, rng);
    Check("hunger days add up and bring spirits down", hungry.Npcs.All(x => x.DaysShort >= 10) && hungry.Npcs.Average(x => x.Mood) < 35);
    Morale.UpTo(hungry, 160, _ => 0.2, rng);
    Check("and people recover once fed", hungry.Npcs.All(x => x.DaysShort == 0) && hungry.Npcs.Average(x => x.Mood) > 45);

    var mourn = Make(5); Morale.UpTo(mourn, 100, _ => 0.2, rng);
    mourn.Npcs.RemoveAt(4); Morale.Grieve(mourn, "Old Ada", 100);
    Check("a death in a town of 5 is -20 each at first", mourn.Npcs.All(x => Near(x.Memories.Single().Effect, -20)));
    Check("it halves in two weeks", Near(Morale.Faded(mourn.Npcs[0].Memories[0], 114), -10));
    double calm = mourn.Npcs.Average(x => x.Mood);
    Morale.UpTo(mourn, 103, _ => 0.2, rng);
    Check("and lowers spirits for a while", mourn.Npcs.Average(x => x.Mood) < calm - 3);
    Morale.UpTo(mourn, 200, _ => 0.2, rng);
    Check("then it's forgotten, and each settles where their own nature puts them",
        mourn.Npcs.All(x => x.Memories.Count == 0 && Math.Abs(x.Mood - (Moods.Plain + x.Nature + 5 / x.Steadiness)) < 4));

    var away = Make(3); Morale.UpTo(away, 100, _ => 0.2, rng);
    Morale.UpTo(away, 100_000, _ => 0.2, rng);
    Check("a very long absence doesn't take forever to work through", away.MoodDay == 100_000);

    var low = new NpcData { Mood = 10, Steadiness = 1 };
    int off = 0; var tl = new TownData(); tl.Npcs.Add(low);
    for (int d = 1; d <= 600; d++) { Morale.OneDay(tl, d, _ => 0.2, rng); low.Mood = 10; if (Morale.IsOff(low, d, false)) off++; }
    Check($"a miserable person skips about a third of days ({off} of 600)", off is > 150 and < 250);
    Check("but not when food is short", Enumerable.Range(1, 100).All(d => !Morale.IsOff(new NpcData { Mood = 5, OffOnDayPlusOne = d + 1 }, d, true)));
    Check("and someone with no mood yet works at normal speed", Near(Moods.WorkSpeed(new NpcData().Mood), 0.8) && new NpcData().Steadiness == 0);
}

// ---- Old saves
var old = new WorldTownsData { SchemaVersion = 1 };
var t = new TownData { Name = "Old" }; t.Beds.Add(new BlockCoord(1, 2, 3)); t.Storage.Add(new BlockCoord(4, 5, 6)); old.Towns.Add(t);
Migrations.Upgrade(old);
Check("old towns keep the beds and storage they were using", old.SchemaVersion == Migrations.CurrentSchemaVersion && t.Owned.Count == 2);
Check("upgrading again changes nothing", Migrations.Upgrade(old).Count == 0 && t.Owned.Count == 2);
foreach (var type in typeof(TownData).Assembly.GetTypes().Where(x => x.GetCustomAttribute<ProtoContractAttribute>() != null))
{
    var tags = type.GetProperties().Select(x => x.GetCustomAttribute<ProtoMemberAttribute>()?.Tag ?? 0).Where(x => x > 0).ToList();
    Check($"{type.Name}: every saved field has its own number", tags.Distinct().Count() == tags.Count);
}

// ---- Two projects and helping
{
    Need Nd(string code, double u) => new(code, code, u, "", "");
    DayPlan PlanOf(string[] jobs, Need[] needs, Action<List<NpcData>>? tweak = null)
    {
        var v = Town(30, jobs); tweak?.Invoke(v.People);
        return Helping.Plan(v, needs, null, null);
    }
    Duty Of(DayPlan d, int i) => d.Duties[i];
    string[] mix = { "farmer", "gatherer", "woodcutter", "farmer", "gatherer" };

    var calm = PlanOf(mix, new[] { Nd("food", 0.5), Nd("shelter", 0.45), Nd("storage", 0.3) });
    Check("one large and one small project run together", calm.Large?.Code == "food" && calm.Small?.Code == "storage");
    Check("a farmer and gatherer work on food", Of(calm, 0).Need == "food" && Of(calm, 1).Need == "food" && Of(calm, 0).Job == "farmer");
    Check("a woodcutter skips food and takes the next need his work answers (the small project, storage)", Of(calm, 2).Need == "storage" && Of(calm, 2).Job == "woodcutter");
    var noSmall = PlanOf(mix, new[] { Nd("food", 0.5), Nd("shelter", 0.45) });
    Check("with no small project he goes down the list to shelter", Of(noSmall, 2).Need == "shelter");
    Check("nobody is pulled off their work when nothing is urgent", calm.Duties.All(d => !d.Helping && d.Job == d.Person.Job));

    var noWood = PlanOf(mix, new[] { Nd("food", 0.5), Nd("tool:hoe", 0.4) });
    Check("a woodcutter with nothing his work answers carries on as usual", Of(noWood, 2).Need == "" && Of(noWood, 2).Job == "woodcutter" && !Of(noWood, 2).Helping);
    Check("tools go to the gatherers when food is not first", PlanOf(mix, new[] { Nd("tool:hoe", 0.6), Nd("food", 0.3) }, null).Duties[1].Need == "tool:hoe");

    var urgent = PlanOf(new[] { "farmer", "woodcutter", "woodcutter", "woodcutter", "woodcutter" }, new[] { Nd("food", 0.85), Nd("shelter", 0.5) });
    Check("an urgent need pulls extra people, up to half the town", urgent.Duties.Count(d => d.Need == "food") == 3);
    Check("pulled people gather, and are marked as helping", urgent.Duties.Where(d => d.Helping).All(d => d.Job == "gatherer"));

    var emergency = PlanOf(mix, new[] { Nd("food", 1), Nd("shelter", 0.9) });
    Check("an emergency puts everyone on food", emergency.Duties.All(d => d.Need == "food"));
    Check("including the woodcutter, who gathers", Of(emergency, 2).Job == "gatherer" && Of(emergency, 2).Helping);

    var protectedPlan = PlanOf(new[] { "farmer", "woodcutter", "woodcutter" }, new[] { Nd("food", 0.9), Nd("shelter", 0.9) });
    Check("nobody is pulled from the only worker on another urgent need", protectedPlan.Duties.Count(d => d.Need == "shelter") >= 1 && protectedPlan.Duties.Any(d => d.Need == "food"));

    var pinned = PlanOf(mix, new[] { Nd("food", 1) }, ps => ps[2].JobPinned = true);
    Check("pinned people aren't pulled away", Of(pinned, 2).Job == "woodcutter" && !Of(pinned, 2).Helping);

    Check("a lone person doesn't crash the plan", Helping.Plan(Town(30, new[] { "farmer" }), new[] { Nd("food", 1) }, null, null).Duties.Count == 1);
    Check("no needs, no duties beyond their own work", PlanOf(mix, Array.Empty<Need>()).Duties.All(d => d.Need == ""));
    var held = new NpcData { Job = "farmer", DutyJob = "gatherer", DutyDay = 40 };
    Check("a duty lasts the day it was given, then lapses", Helping.JobToday(held, 40) == "gatherer" && Helping.JobToday(held, 41) == "farmer");
    Check("with no duty a person does their own job", Helping.JobToday(new NpcData { Job = "farmer" }, 5) == "farmer");
}

// ---- Walking (0.1b step 1)
{
    BlockCoord C(int x, int y, int z) => new(x, y, z);
    Grid Flat(int w = 11, int d = 11) { var g = new Grid(); g.Fill(0, -1, 0, w, -1, d, Cell.Solid); return g; }   // ground is y = -1; feet at y = 0
    WalkPath Go(Grid g, BlockCoord a, BlockCoord b, WalkProfile? pr = null, int reach = 0) => Pathfinder.Find(g, a, b, pr, reach);
    bool Has(WalkPath pth, Move m) => pth.Steps.Any(s => s.Move == m);
    bool NoFall(Grid g, WalkPath pth) => pth.Steps.All(s => Pathfinder.Standable(g, s.Pos.X, s.Pos.Y, s.Pos.Z, new WalkProfile()));

    var flat = Flat();
    var straight = Go(flat, C(0, 0, 0), C(5, 0, 3));
    Check("flat ground: a route of the right length", straight.Found && straight.Steps.Count == 9);
    Check("a place you're standing on is a route of one", Go(flat, C(2, 0, 2), C(2, 0, 2)).Steps.Count == 1);
    Check("starting inside a wall fails with a reason", !Go(flat, C(0, -1, 0), C(3, 0, 3)).Found && Go(flat, C(0, -1, 0), C(3, 0, 3)).Why != "");

    var wall = Flat(); for (int z = 0; z <= 11; z++) { wall.Set(4, 0, z, Cell.Solid); wall.Set(4, 1, z, Cell.Solid); wall.Set(4, 2, z, Cell.Solid); }
    Check("a full wall (3 high) with no gap cannot be passed", !Go(wall, C(0, 0, 5), C(8, 0, 5)).Found);
    wall.Set(4, 0, 6, Cell.Air); wall.Set(4, 1, 6, Cell.Air);
    var gap = Go(wall, C(0, 0, 5), C(8, 0, 5));
    Check("a gap in the wall is found and used", gap.Found && gap.Steps.Any(s => s.Pos.X == 4 && s.Pos.Z == 6));

    // step up and down
    var rise = Flat(); rise.Fill(5, 0, 0, 11, 0, 11, Cell.Solid);   // a one-block ledge from x = 5
    var up1 = Go(rise, C(0, 0, 3), C(8, 1, 3));
    Check("a one-block rise is stepped up", up1.Found && Has(up1, Move.StepUp));
    var down1 = Go(rise, C(8, 1, 3), C(0, 0, 3));
    Check("and stepped down again, with no drop move for one block", down1.Found && !Has(down1, Move.Drop) && NoFall(rise, down1));
    var tilled = Flat(); tilled.Fill(0, -1, 0, 4, -1, 11, Cell.Solid | Cell.Low); tilled.Fill(5, 0, 0, 11, 0, 11, Cell.Solid);
    var lowUp = Go(tilled, C(0, 0, 3), C(8, 1, 3));
    Check("tilled soil to a full block is still a way up, marked as a step up for the walker to help", lowUp.Found && Has(lowUp, Move.StepUp));
    var tilledFlat = Flat(); tilledFlat.Fill(0, -1, 0, 10, -1, 10, Cell.Solid | Cell.Low);
    Check("walking across tilled soil is fine", Go(tilledFlat, C(0, 0, 3), C(9, 0, 3)).Found);
    var cliff = Flat(); cliff.Fill(5, 0, 0, 11, 1, 11, Cell.Solid);   // two blocks high: too high to step
    Check("a two-block rise with no way up cannot be climbed", !Go(cliff, C(0, 0, 3), C(8, 2, 3)).Found);
    var drop2 = Go(cliff, C(8, 2, 3), C(0, 0, 3), new WalkProfile { MaxDrop = 2 });
    Check("a two-block drop is a planned drop", drop2.Found && Has(drop2, Move.Drop));
    Check("by default no drop of two blocks is planned (they hurt)", !Go(cliff, C(8, 2, 3), C(0, 0, 3)).Found);
    var tall = Flat(); tall.Fill(5, 0, 0, 11, 4, 11, Cell.Solid);
    Check("a five-block drop is never planned", !Go(tall, C(8, 5, 3), C(0, 0, 3)).Found);
    var noDrop = new WalkProfile { MaxDrop = 1 };
    Check("when drops are off, an edge is not walked off", !Go(cliff, C(8, 2, 3), C(0, 0, 3), noDrop).Found);

    // stairs
    var stairs = Flat(); stairs.Set(4, 0, 3, Cell.Step); stairs.Set(5, 0, 3, Cell.Solid); stairs.Set(5, 1, 3, Cell.Step); stairs.Set(6, 0, 3, Cell.Solid); stairs.Set(6, 1, 3, Cell.Solid);
    var stairsUp = Go(stairs, C(3, 0, 3), C(6, 2, 3));
    Check("stairs go up with no jump", stairsUp.Found && !Has(stairsUp, Move.StepUp));

    // ladders and scaffolding
    var ladder = Flat(); ladder.Fill(6, 0, 0, 9, 3, 11, Cell.Solid); ladder.Fill(6, 4, 0, 9, 4, 11, Cell.Solid);   // tall block, top at y = 4
    for (int y = 0; y <= 4; y++) ladder.Set(5, y, 3, Cell.Ladder);
    var climb = Go(ladder, C(3, 0, 3), C(7, 5, 3));
    Check("a ladder up a wall reaches the top", climb.Found && Has(climb, Move.Climb));
    Check("and down again", Go(ladder, C(7, 5, 3), C(3, 0, 3)).Found);
    Check("with climbing off there is no way up", !Go(ladder, C(3, 0, 3), C(7, 5, 3), new WalkProfile { CanClimb = false }).Found);
    Check("every step of a climb is somewhere a person can stand", NoFall(ladder, climb));

    // doors
    var room = Flat(); for (int x = 3; x <= 7; x++) for (int z = 3; z <= 7; z++) { if (x is 3 or 7 || z is 3 or 7) for (int y = 0; y <= 2; y++) room.Set(x, y, z, Cell.Solid); }
    for (int x = 3; x <= 7; x++) for (int z = 3; z <= 7; z++) room.Set(x, 3, z, Cell.Solid);
    Check("a sealed room can't be left", !Go(room, C(5, 0, 5), C(0, 0, 0)).Found);
    room.Set(5, 0, 3, Cell.Door); room.Set(5, 1, 3, Cell.Door);
    var out1 = Go(room, C(5, 0, 5), C(0, 0, 0));
    Check("a door lets people out, and the route says so", out1.Found && Has(out1, Move.Door));
    Check("people who can't open doors stay in", !Go(room, C(5, 0, 5), C(0, 0, 0), new WalkProfile { OpensDoors = false }).Found);

    // water
    var pond = Flat(); pond.Fill(4, 0, 0, 7, 0, 11, Cell.Water);   // a shallow wading strip
    var wade = Go(pond, C(2, 0, 4), C(10, 0, 4));
    Check("shallow water is waded", wade.Found && Has(wade, Move.Wade));
    var smallPond = Flat(); smallPond.Fill(4, 0, 3, 7, 0, 5, Cell.Water);   // three wide: a short way round
    var aroundPond = Go(smallPond, C(2, 0, 4), C(10, 0, 4));
    Check("a small pond is walked around, not waded", aroundPond.Found && !Has(aroundPond, Move.Wade));
    var deep = Flat(); deep.Fill(4, -1, 0, 7, -1, 11, Cell.Water); deep.Fill(4, 0, 0, 7, 0, 11, Cell.Water);
    Check("deep water is never entered", !Go(deep, C(2, 0, 4), C(10, 0, 4)).Found);
    var bed = Flat(); bed.Fill(4, -2, 0, 7, -2, 11, Cell.Solid); bed.Fill(4, -1, 0, 7, -1, 11, Cell.Water); bed.Fill(4, 0, 0, 7, 0, 11, Cell.Water);
    Check("a bed two blocks under water is not walked along", !Go(bed, C(2, 0, 4), C(10, 0, 4)).Found);
    Check("somebody already out of their depth can walk out", Go(bed, C(5, -1, 4), C(2, 0, 4)).Found);
    var lava = Flat(); lava.Fill(4, 0, 0, 7, 0, 11, Cell.Hazard);
    Check("lava and fire are never walked through", !Go(lava, C(2, 0, 4), C(10, 0, 4)).Found);
    var lavaBelow = Flat(); lavaBelow.Fill(4, -1, 0, 7, -1, 11, Cell.Hazard);
    Check("a hazard under the feet is not somewhere to stand", !Go(lavaBelow, C(2, 0, 4), C(10, 0, 4)).Found);

    // pits and narrow walkways
    var pit = Flat(); for (int x = 4; x <= 7; x++) for (int z = 0; z <= 11; z++) { pit.Set(x, -1, z, Cell.Air); }
    Check("a wide pit across the way is not crossed", !Go(pit, C(2, 0, 4), C(10, 0, 4), new WalkProfile { MaxDrop = 1 }).Found);
    var beam = Flat(); for (int x = 4; x <= 7; x++) for (int z = 0; z <= 11; z++) if (z != 4) beam.Set(x, -1, z, Cell.Air);
    var across = Go(beam, C(2, 0, 4), C(10, 0, 4), new WalkProfile { MaxDrop = 1 });
    Check("a one-wide beam over the pit is crossed", across.Found && across.Steps.All(s => s.Pos.Z == 4));
    Check("and every step stays on the beam", across.Steps.All(s => beam.At(s.Pos.X, s.Pos.Y - 1, s.Pos.Z) == Cell.Solid));

    // roads
    var roads = Flat(); for (int x = 0; x <= 11; x++) roads.Set(x, -1, 5, Cell.Solid | Cell.Road);
    var viaRoad = Go(roads, C(0, 0, 4), C(11, 0, 4));
    Check("a road beside the way is taken, even though it is longer", viaRoad.Steps.Count(s => s.Pos.Z == 5) >= 10);
    var noRoad = Go(roads, C(0, 0, 4), C(11, 0, 4), new WalkProfile { RoadFactor = 1 });
    Check("with roads equal to open ground the short way is taken", noRoad.Steps.Count < viaRoad.Steps.Count);

    // goals, reach, avoidance, limits
    var chest = Go(flat, C(0, 0, 0), C(6, 0, 6), null, 1);
    Check("a goal with reach stops next to it, not on it", chest.Found && chest.Steps.Last().Pos.X + chest.Steps.Last().Pos.Z == 11);
    var avoid = new HashSet<BlockCoord> { C(1, 0, 0) };
    var around = Pathfinder.Find(flat, C(0, 0, 0), C(2, 0, 0), null, 0, avoid);
    Check("cells to avoid are routed around", around.Found && around.Steps.All(s => !avoid.Contains(s.Pos)));
    var unloaded = Flat(); unloaded.Fill(4, 0, 0, 4, 1, 11, Cell.Unloaded);
    Check("unloaded land is never planned through", !Go(unloaded, C(0, 0, 4), C(8, 0, 4)).Found);
    var limited = Go(Flat(40, 40), C(0, 0, 0), C(35, 0, 35), new WalkProfile { MaxNodes = 50 });
    Check("a huge search gives up instead of hanging", !limited.Found && limited.Why.StartsWith("gave up"));
    var cheap = Go(flat, C(0, 0, 0), C(3, 0, 0));
    Check("the route cost grows with its length", cheap.Cost > 2.9 && cheap.Cost < 3.1);
}

// ---- land map (0.1c-1 step 2) ----
{
    Console.WriteLine("\nLand map");
    var land = new TestLand();
    // 41 by 41 land, flat at 100, with a hill, a lake, a wood, a building and an unloaded corner
    for (int x = 0; x < 41; x++) for (int z = 0; z < 41; z++) land.Set(x, z, 100);
    for (int x = 0; x < 10; x++) for (int z = 0; z < 10; z++) land.Set(x, z, 100 + (x + z)); // hill rising to 118: steep at the edge? (1 per step)
    for (int x = 30; x < 41; x++) for (int z = 0; z < 8; z++) land.SetWater(x, z, 99, 3);
    for (int x = 0; x < 6; x++) for (int z = 30; z < 41; z++) land.SetCover(x, z, VintageTowns.Core.Layout.Cover.Tree);
    land.SetCover(20, 20, VintageTowns.Core.Layout.Cover.Built);
    land.Unload(40, 40);
    var map = new VintageTowns.Core.Layout.LandMap(20, 20, 20);
    map.Build(land);

    Check("the map covers the radius round the centre", map.MinX == 0 && map.MaxX == 40 && map.Size == 41);
    Check("a flat place has no slope", map.Slope(15, 15) == 0);
    Check("a hillside has a slope", map.Slope(5, 5) == 1);
    Check("an unloaded column is unknown and has no slope", !map.At(40, 40).Known && map.Slope(40, 40) == 0);
    Check("water is read with its depth", map.At(35, 3).WaterDepth == 3 && map.At(35, 3).Wet);

    var flat = map.Fit(12, 12, 8, 8);
    Check("flat dry ground is usable and costs nothing to level", flat.Usable(1) && flat.LevelCost == 0 && flat.Level == 100);
    var hill = map.Fit(0, 0, 8, 8);
    Check("a hillside needs levelling and is too uneven for a tight limit", hill.LevelCost > 0 && !hill.Usable(3));
    Check("a lake is not usable", !map.Fit(32, 2, 5, 5).Usable(10));
    Check("a wood is usable but needs clearing", map.Fit(0, 31, 5, 5).Usable(2) && map.Fit(0, 31, 5, 5).Clearing == 25);
    Check("another person's building is left alone", !map.Fit(18, 18, 5, 5).Usable(10));
    Check("an unloaded corner is not usable", !map.Fit(36, 36, 5, 5).Usable(10));

    var best = map.BestSite(10, 10, 1);
    Check("the best site is flat, dry and clear of trees and the building", best is { } bs && bs.LevelCost == 0 && bs.Clearing == 0 && bs.Built == 0);
    Check("nothing fits when the site is too big for the flat land", map.BestSite(41, 41, 1) == null);

    var stats = map.Stats();
    Check("the summary counts water, trees and the unloaded column", stats.Wet == 88 && stats.Trees == 66 && stats.Known == 41 * 41 - 1);
    Check("the picture has a row per step and marks water, trees and the building", map.Picture(1).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 41 && map.Picture(1).Contains('~') && map.Picture(1).Contains('T') && map.Picture(1).Contains('#'));
}

// ---- layout planner (0.1c-1 step 3) ----
{
    Console.WriteLine("\nLayout planner");
    static LandMap Flat(Action<TestLand>? shape = null, int radius = 70)
    {
        var l = new TestLand();
        for (int x = -radius; x <= radius; x++) for (int z = -radius; z <= radius; z++) l.Set(x, z, 100);
        shape?.Invoke(l);
        var m = new LandMap(0, 0, radius); m.Build(l); return m;
    }
    static bool NoOverlap(TownLayout t)
    {
        if (t.RoadArms.Any(a => a.Overlaps(t.Square) || t.Lots.Any(l => l.Area.Overlaps(a)) || t.Civic is { } k && k.Overlaps(a))) return false;   // streets may cross each other
        var all = new List<Rect> { t.Square }; if (t.Civic is { } c) all.Add(c); all.AddRange(t.Lots.Select(l => l.Area));
        for (int i = 0; i < all.Count; i++) for (int j = i + 1; j < all.Count; j++) if (all[i].Overlaps(all[j])) return false;
        return true;
    }

    var flatMap = Flat();
    var plan = LayoutPlanner.Plan(flatMap, 0, 0);
    Check("flat land: a layout is planned", plan.Valid);
    Check("the square is 25 by 25 and centred on the town", plan.Square.Width == 25 && plan.Square.Depth == 25 && Math.Abs(plan.Square.MidX) <= 2 && Math.Abs(plan.Square.MidZ) <= 2 && plan.SquareClean);
    Check("the main road runs east to west with two arms", plan.RoadAlongX && plan.RoadArms.Count(a => a.Depth == 7 && (a.X == plan.Square.MaxX + 1 || a.MaxX == plan.Square.X - 1)) == 2);
    Check("streets leave the square the other two ways too", plan.RoadArms.Any(a => a.Width == 7 && a.MaxZ == plan.Square.Z - 1) || plan.RoadArms.Any(a => a.Width == 7 && a.Z == plan.Square.MaxZ + 1));
    Check("streets fork off the main road", plan.RoadArms.Count >= 5);
    Check("each street is 7 wide and long enough", plan.RoadArms.All(a => Math.Min(a.Width, a.Depth) == 7 && Math.Max(a.Width, a.Depth) >= 18));
    Check("the arms meet the square's sides", plan.RoadArms.Any(a => a.X == plan.Square.MaxX + 1) && plan.RoadArms.Any(a => a.MaxX == plan.Square.X - 1));
    Check("there is a civic site beside the square, not in it", plan.Civic is { } cv && !cv.Overlaps(plan.Square) && cv.Width == 20 && cv.Depth == 24);
    Check("lots are planned on both sides of the road", plan.Lots.Count >= 8 && plan.Lots.Any(l => l.Faces == Facing.South) && plan.Lots.Any(l => l.Faces == Facing.North));
    var realYards = VintageTowns.Core.Layout.Districts.For(plan);
    Check("on a planned town there is room for every field and pit, off the streets and lots", realYards[VintageTowns.Core.WorkAreas.Farm].Count >= 6 && realYards[VintageTowns.Core.WorkAreas.Digging].Count >= 3
        && realYards[VintageTowns.Core.WorkAreas.Farm].Concat(realYards[VintageTowns.Core.WorkAreas.Digging]).Append(VintageTowns.Core.Layout.Districts.KilnYard(plan)).All(r => !plan.RoadArms.Any(a => a.Overlaps(r)) && !plan.Lots.Any(x => x.Area.Overlaps(r))));
    Check("all three lot sizes are used", plan.Lots.Select(l => l.Size).Distinct().Count() == 3);
    Check("nothing overlaps: square, road, civic site, lots", NoOverlap(plan));
    Check("every lot faces a street right beside it", plan.Lots.All(l => plan.RoadArms.Any(a => l.Faces switch
    {
        Facing.South => a.Z - l.Area.MaxZ is > 0 and <= 3 && a.X <= l.Area.MaxX && a.MaxX >= l.Area.X,
        Facing.North => l.Area.Z - a.MaxZ is > 0 and <= 3 && a.X <= l.Area.MaxX && a.MaxX >= l.Area.X,
        Facing.East => a.X - l.Area.MaxX is > 0 and <= 3 && a.Z <= l.Area.MaxZ && a.MaxZ >= l.Area.Z,
        _ => l.Area.X - a.MaxX is > 0 and <= 3 && a.Z <= l.Area.MaxZ && a.MaxZ >= l.Area.Z,
    })));
    Check("lot sizes are the decided ones", plan.Lots.All(l => (Math.Min(l.Area.Width, l.Area.Depth), Math.Max(l.Area.Width, l.Area.Depth)) == l.Size switch { LotSize.Small => (8, 10), LotSize.Medium => (12, 14), _ => (16, 20) }));

    // saved with the town and read back whole
    var loaded = new TownData { Id = "t", Layout = plan.ToData(12.5) };
    var again = TownLayout.FromData(loaded.Layout!);
    Check("a saved layout comes back the same", again.Valid && again.Square == plan.Square && again.RoadArms.SequenceEqual(plan.RoadArms) && again.Civic == plan.Civic
        && again.Lots.Count == plan.Lots.Count && again.Lots.Zip(plan.Lots).All(p => p.First.Area == p.Second.Area && p.First.Size == p.Second.Size && p.First.Faces == p.Second.Faces)
        && again.CivicFaces == plan.CivicFaces && again.ArmHigh.SequenceEqual(plan.ArmHigh));
    Check("a town starts with no layout", new TownData().Layout == null);

    // ponds: a small shallow one is filled, a big or deep one is not
    var pondMap = Flat(l =>
    {
        for (int x = -6; x <= -1; x++) for (int z = -6; z <= -1; z++) l.SetWater(x, z, 98, 2);        // 36 columns, 2 deep, small
        for (int x = 30; x <= 41; x++) for (int z = 30; z <= 41; z++) l.SetWater(x, z, 98, 2);        // 144 columns: too big
        for (int x = -40; x <= -36; x++) for (int z = 30; z <= 34; z++) l.SetWater(x, z, 97, 3);      // 3 deep: too deep
    });
    Check("a small shallow pond is filled, not avoided", pondMap.Fillable(-3, -3) && !pondMap.Fit(-8, -8, 10, 10).Usable(1) == false);
    var pondFit = pondMap.Fit(-8, -8, 10, 10);
    Check("filling a pond is counted as levelling and the columns are reported", pondFit.Filled == 36 && pondFit.FillBlocks == 72 && pondFit.LevelCost >= 72 && pondFit.Wet == 0);
    Check("a big pond is not filled", !pondMap.Fillable(35, 35) && !pondMap.Fit(31, 31, 5, 5).Usable(5));
    Check("a deep pond is not filled", !pondMap.Fillable(-38, 32));
    Check("the surface of a filled pond is where people would stand", pondMap.SurfaceHeight(-3, -3) == 100 && pondMap.SurfaceHeight(0, 0) == 100);
    var dotted = Flat(l => { for (int x = -60; x <= 60; x += 6) for (int z = -60; z <= 60; z += 6) { l.SetWater(x, z, 99, 1); l.SetWater(x + 1, z, 99, 1); } });
    var pondPlan = LayoutPlanner.Plan(dotted, 0, 0);
    Check("a layout may cross a small pond and says it fills it", pondPlan.Valid && pondPlan.Notes.Any(n => n.Contains("filled")) && NoOverlap(pondPlan));
    var edgePond = Flat(l => { for (int x = -70; x <= -60; x++) for (int z = 0; z <= 3; z++) l.SetWater(x, z, 98, 1); });
    Check("water running off the edge of the map might be a lake: not filled", !edgePond.Fillable(-70, 1));

    var lakeMap = Flat(l => { for (int x = 25; x <= 50; x++) for (int z = -30; z <= 30; z++) l.SetWater(x, z, 97, 3); });
    var lake = LayoutPlanner.Plan(lakeMap, 0, 0);
    Check("a lake across the road stops that arm short of the water", lake.Valid && !lake.RoadArms.Any(a => a.Overlaps(new Rect(25, -30, 26, 61))) && NoOverlap(lake));
    Check("no lot is planned in the water", !lake.Lots.Any(l => l.Area.Overlaps(new Rect(25, -30, 26, 61))));

    var hillMap = Flat(l => { for (int x = 20; x <= 60; x++) for (int z = -20; z <= 20; z++) l.Set(x, z, 100 + Math.Min(6, (x - 18) / 3)); });
    var hill = LayoutPlanner.Plan(hillMap, 0, 0);
    Check("on a gentle slope the civic site is on higher ground than the square", hill.Valid && hill.Civic is { } && hill.CivicLevel >= hill.SquareLevel);

    var allWater = Flat(l => { for (int x = -70; x <= 70; x++) for (int z = -70; z <= 70; z++) l.SetWater(x, z, 90, 5); });
    var sea = LayoutPlanner.Plan(allWater, 0, 0);
    Check("in the sea the least-bad square is still chosen but called poor, with no lots", sea.Valid && !sea.SquareClean && sea.Lots.Count == 0 && sea.Notes.Count > 0);

    var built = Flat(l => { for (int x = -70; x <= 70; x++) for (int z = -70; z <= 70; z++) l.SetCover(x, z, Cover.Built); });
    Check("when other people's blocks are everywhere nothing is planned", !LayoutPlanner.Plan(built, 0, 0).Valid);

    var wood = Flat(l => { for (int x = -10; x <= 10; x++) for (int z = -10; z <= 10; z++) l.SetCover(x, z, Cover.Tree); });
    var woodPlan = LayoutPlanner.Plan(wood, 0, 0);
    Check("a wood is no bar: the square goes up and the clearing is counted", woodPlan.Valid && woodPlan.SquareClean);
}

// ---- crafting recipes (0.1c-1 step 6) ----
{
    Console.WriteLine("\nCrafting");
    Check("a wildcard matches any run of characters", Recipes.Match("game:log-placed-*-ud", "game:log-placed-oak-ud") && !Recipes.Match("game:log-placed-*-ud", "game:log-grown-oak-ud") && Recipes.Match("game:soil-*", "game:soil-low-none"));
    Check("a plain code matches only itself", Recipes.Match("game:stick", "game:stick") && !Recipes.Match("game:stick", "game:sticks"));
    Check("every recipe has an id, inputs and a product", Recipes.All.All(r => r.Id.Length > 0 && r.Inputs.Length > 0 && r.Quantity > 0 && (r.Output.StartsWith("item:") || r.Output.StartsWith("block:"))));
    Check("recipe ids are unique", Recipes.All.Select(r => r.Id).Distinct().Count() == Recipes.All.Count);
    Check("the planner's tool needs find their recipes", Recipes.ForTool("tool:axe")?.Id == "axe" && Recipes.ForTool("tool:hoe")?.Id == "hoe" && Recipes.ForTool("tool:zeppelin") == null && Recipes.ForTool("food") == null);

    var flintAndSticks = new Dictionary<string, int> { ["game:flint"] = 2, ["game:stick"] = 5, ["game:stone-granite"] = 9 };
    Check("a stone axe can be made from flint and a stick", Recipes.Missing(Recipes.Find("axe")!, flintAndSticks).Count == 0);
    var noFlint = new Dictionary<string, int> { ["game:stick"] = 5 };
    var gap = Recipes.Missing(Recipes.Find("axe")!, noFlint);
    Check("without flint it says flint is missing", gap.Count == 1 && gap[0].missing == 1 && gap[0].need.Matches("game:flint"));
    var someSoil = new Dictionary<string, int> { ["game:soil-low-none"] = 4, ["game:soil-verylow-none"] = 2 };
    Check("soil of the allowed kinds adds up for packed earth", Recipes.Missing(Recipes.Find("packeddirt")!, someSoil).Count == 0);
    Check("rich soil is not packed earth", Recipes.Missing(Recipes.Find("packeddirt")!, new Dictionary<string, int> { ["game:soil-high-none"] = 20 }).Count == 1);
    var logs = new Dictionary<string, int> { ["game:log-placed-oak-ud"] = 1, ["game:log-placed-pine-ud"] = 1, ["game:stick"] = 3 };
    Check("logs of different woods add up for a door", Recipes.Missing(Recipes.Find("door")!, logs).Count == 0 && Recipes.Find("door")!.Tool == "axe");
    Check("a roof is made from hay, and hay from dry grass", Recipes.MadeFrom(Recipes.Find("roof")!).Any(r => r.Id == "hay") && Recipes.MadeFrom(Recipes.Find("hay")!).All(r => r.Id != "roof"));
    Check("everything is basic except sawing, which needs a metal saw, wooden chests, which need nails, copper tools and barrels, which need planks", Recipes.All.All(r => r.Tier == Tier.Basic || r.Tool == "saw" || r.Id is "chest" or "barrel" || r.Id.StartsWith("copper-") || r.Id.StartsWith("quern-") || Metals.Bronzes.Any(m => r.Id.StartsWith(m + "-"))));
}

// ---- food targets (decision 388) ----
{
    Console.WriteLine("\nFood targets");
    Check("food that never spoils is stocked for the whole wanted time", FoodTargets.TargetDays(0, 25) == 25);
    Check("fast-spoiling food is stocked for half its fresh life", FoodTargets.TargetDays(8, 25) == 4);
    Check("very fast-spoiling food still gets a day", FoodTargets.TargetDays(0.5, 25) == 1);
    Check("long-keeping food is capped at the wanted time", FoodTargets.TargetDays(200, 25) == 25);
    Check("a stock at target is no longer wanted", !FoodTargets.Wanted(4 * 10 * 500, 8, 25, 10, 500) && FoodTargets.Wanted(4 * 10 * 500 - 1, 8, 25, 10, 500));
    Check("longer-lasting food ranks first", FoodTargets.Tier(0) == 0 && FoodTargets.Tier(30) == 0 && FoodTargets.Tier(10) == 1 && FoodTargets.Tier(3) == 2);
    Check("the target scales with the number of people", FoodTargets.TargetSatiety(8, 25, 20, 500) == 2 * FoodTargets.TargetSatiety(8, 25, 10, 500));
}

// ---- digging (0.1c-1 step 7) ----
{
    Console.WriteLine("\nDigging");
    var cols = new List<DigColumn> { new(0, 0, 10), new(1, 0, 10), new(2, 0, 9), new(5, 5, 10) };
    Check("the highest layer is dug first, even if a lower block is nearer", Digging.Next(cols, 7, 4.5, 0.5) is { TopY: 10, X: 1 });
    Check("the nearest of the top layer is chosen", Digging.Next(cols, 7, 6.5, 6.5) is { X: 5, Z: 5 });
    Check("nothing is dug under the digger's feet", Digging.Next(new[] { new DigColumn(3, 3, 10) }, 7, 3.5, 3.5) == null);
    Check("taken blocks are skipped", Digging.Next(cols, 7, 0.5, 3.5, c => c.X == 0 || c.X == 1) is { X: 5 });
    Check("nothing is dug below the floor", Digging.Next(new[] { new DigColumn(0, 0, 6) }, 7, 9, 9) == null && Digging.Next(new[] { new DigColumn(0, 0, 7) }, 7, 9, 9) != null);
    Check("with no ladder a pit goes one deep", Digging.FloorY(70, null) == 69);
    Check("a pit goes one below its lowest ladder, however deep that is", Digging.FloorY(70, 69) == 68 && Digging.FloorY(70, 50) == 49);
    Check("a short edge gets one ladder in the middle", Digging.LadderOffsets(5).SequenceEqual(new[] { 2 }) && Digging.LadderOffsets(3).SequenceEqual(new[] { 1 }));
    Check("a longer edge gets two ladders, a long one three, with space between", Digging.LadderOffsets(6).Length == 2 && Digging.LadderOffsets(10).Length == 3
        && new[] { 4, 6, 8, 10, 14, 20 }.All(n => Digging.LadderOffsets(n).Zip(Digging.LadderOffsets(n).Skip(1), (a, b) => b - a).All(g => g >= 2)));
    Check("ladders are inside the edge", new[] { 1, 3, 6, 10, 20 }.All(n => Digging.LadderOffsets(n).All(o => o >= 0 && o < n)));
    var site = new List<DigColumn> { new(0, 0, 10), new(1, 0, 10) };
    int dug = 0;
    for (int guard = 0; guard < 20; guard++)
    {
        var next = Digging.Next(site, 8, 5.5, 5.5);
        if (next == null) break;
        site.Remove(next); site.Add(next with { TopY = next.TopY - 1 }); dug++;
    }
    Check("a site is dug layer by layer down to the floor and then stops", dug == 6 && site.All(c => c.TopY == 7));
}

// ---- walking pace (decision 396) ----
{
    Console.WriteLine("\nWalking pace");
    var paces = Enumerable.Range(0, 200).Select(i => Needs.WalkPace("npc-" + i, 0.15)).ToList();
    Check("everyone's pace is within the variety", paces.All(x => x >= 0.85 && x <= 1.15));
    Check("people differ", paces.Distinct().Count() > 100 && paces.Max() - paces.Min() > 0.2);
    Check("a person's pace never changes", Needs.WalkPace("npc-7", 0.15) == Needs.WalkPace("npc-7", 0.15));
    Check("no variety means everyone alike", Needs.WalkPace("npc-7", 0) == 1 && Needs.WalkPace("npc-8", 0) == 1);
}

// ---- road plan (0.1c-1 step 8) ----
{
    Console.WriteLine("\nRoad plan");
    var lay = new TownLayout { Valid = true, Square = new Rect(100, 100, 25, 25), RoadAlongX = true };
    lay.RoadArms.Add(new Rect(60, 109, 40, 7));     // west arm, ends at the square
    lay.RoadArms.Add(new Rect(125, 109, 30, 7));    // east arm
    var cells = RoadPlan.Cells(lay);
    Check("each arm is paved three wide down its middle", cells.Count == (40 + 30) * 3 && cells.All(c => c.z >= 111 && c.z <= 113));
    Check("nothing is paved inside the square", cells.All(c => !lay.Square.Contains(c.x, c.z)));
    Check("the road grows outward from the square, one arm after the other", cells.Take(3).All(c => c.x == 99) && cells.Skip(3).Take(3).All(c => c.x == 98) && cells.Take(120).All(c => c.x < 100) && cells.Skip(120).All(c => c.x > 124));
    Check("cells are unique", cells.Distinct().Count() == cells.Count);
    var prof = RoadPlan.Profile(new double[] { 10, 10.4, 13, 13, 12, 9 }, new bool[6]);
    Check("the road height moves at most one block per row", prof.SequenceEqual(new[] { 10, 10, 11, 12, 12, 11 }));
    var prof2 = RoadPlan.Profile(new double[] { 10, 15, 11 }, new[] { false, true, false });
    Check("a paved row keeps its height", prof2[1] == 15 && prof2[2] == 14);
    Check("rows come in order outward", RoadPlan.Rows(lay).Take(2).All(r => r.Arm == 0) && RoadPlan.Rows(lay).First().FromSquare == 1);
    var vert = new TownLayout { Valid = true, Square = new Rect(100, 100, 25, 25), RoadAlongX = false };
    vert.RoadArms.Add(new Rect(109, 60, 7, 40));
    var vc = RoadPlan.Cells(vert);
    Check("a road running along Z is paved down its middle too", vc.Count == 40 * 3 && vc.All(c => c.x >= 111 && c.x <= 113));
}

// ---- staking out (0.1c-2 step 11) ----
{
    Console.WriteLine("\nFootprint");
    var site = new VintageTowns.Core.Layout.Rect(100, 200, 20, 24);
    var south = VintageTowns.Core.Building.Footprint.Longhouse(site, VintageTowns.Core.Layout.Facing.South);
    var west = VintageTowns.Core.Building.Footprint.Longhouse(site, VintageTowns.Core.Layout.Facing.West);
    Check("the long side faces the way the site does", south.Width == 13 && south.Depth == 7 && west.Width == 7 && west.Depth == 13);
    Check("the stakes stand outside the footprint", VintageTowns.Core.Building.Footprint.StakeSpots(south).All(c => !south.Contains(c.x, c.z)));
    Check("the longhouse stands inside the civic site", VintageTowns.Core.Building.Footprint.Corners(south).Concat(VintageTowns.Core.Building.Footprint.Corners(west)).All(c => site.Contains(c.x, c.z)));
}

// ---- levelling and floor (0.1c-2) ----
{
    Console.WriteLine("\nFloor");
    Check("the floor runs at the average ground height", VintageTowns.Core.Building.FloorPlan.Level(new[] { 110, 111, 111, 112 }) == 111);
    Check("earth: one per block raised, one to top level or high ground, none when floored",
        VintageTowns.Core.Building.FloorPlan.Earth(108, 111, false) == 3 && VintageTowns.Core.Building.FloorPlan.Earth(111, 111, false) == 1
        && VintageTowns.Core.Building.FloorPlan.Earth(112, 111, false) == 1 && VintageTowns.Core.Building.FloorPlan.Earth(111, 111, true) == 0);
    Check("every column of the footprint is floored", VintageTowns.Core.Building.FloorPlan.Cells(new VintageTowns.Core.Layout.Rect(0, 0, 7, 13)).Count() == 91);
}

// ---- walls and doors (0.1c-2) ----
{
    Console.WriteLine("\nWalls");
    var r = new VintageTowns.Core.Layout.Rect(0, 0, 13, 7);
    var walls = VintageTowns.Core.Building.WallPlan.Walls(r, VintageTowns.Core.Layout.Facing.South).ToList();
    var doors = VintageTowns.Core.Building.WallPlan.DoorsOf(r, VintageTowns.Core.Layout.Facing.South);
    Check("walls are three high round the outline, less two doorways, plus the gable ends", walls.Count == 122 && walls.Count == VintageTowns.Core.Building.WallPlan.LonghouseBlocks);
    Check("a door in the middle of each long side, the front one on the facing side", doors.Length == 2 && doors[0].x == 6 && doors[0].z == 6 && doors[1].z == 0);
    Check("the lowest layer comes first", walls.First().up == 1 && walls.Last().up == 6);
    Check("nothing is put in a doorway below its top", !walls.Any(w => w.up <= 2 && doors.Any(d => d.x == w.x && d.z == w.z)));
}

{
    Console.WriteLine("\nRoof and beds");
    var south = VintageTowns.Core.Layout.Facing.South;
    var r = new VintageTowns.Core.Layout.Rect(0, 0, 13, 7);
    var roof = VintageTowns.Core.Building.RoofPlan.Roof(r, south).ToList();
    var walls = VintageTowns.Core.Building.WallPlan.Walls(r, south).ToList();
    var beds = VintageTowns.Core.Building.RoofPlan.BedsIn(r, south).ToList();
    Check("the roof is two slopes and a ridge", roof.Count(c => !c.Ridge) == VintageTowns.Core.Building.RoofPlan.Slopes && roof.Count(c => c.Ridge) == VintageTowns.Core.Building.RoofPlan.Ridges);
    Check("the ridge goes on last, down the middle", roof.Last().Ridge && roof.Last().Up == 7 && roof.Where(c => c.Ridge).All(c => c.Z == 3));
    Check("each slope rises towards the ridge", roof.Where(c => !c.Ridge).All(c => c.High == (c.Z < 3 ? south : VintageTowns.Core.Layout.Facing.North)));
    Check("no roof block shares a place with a wall", !roof.Any(c => walls.Any(w => w.x == c.X && w.up == c.Up && w.z == c.Z)));
    Check("each end is closed up to the roof", new[] { 0, 12 }.All(x => Enumerable.Range(4, 3).All(up => Enumerable.Range(0, 7).All(z =>
        walls.Contains((x, up, z)) || roof.Any(c => c.X == x && c.Up == up && c.Z == z) || z < up - 3 || z > 9 - up))));
    Check("eight beds, inside, clear of the middle row", beds.Count == VintageTowns.Core.Building.RoofPlan.Beds && beds.All(b => b.X > 0 && b.X < 12 && (b.Z == 1 || b.Z == 5) && b.StandZ == 3));
}

{
    Console.WriteLine("\nTwo builders");
    var south = VintageTowns.Core.Layout.Facing.South;
    var west = VintageTowns.Core.Layout.Facing.West;
    foreach (var (r, faces) in new[] { (new VintageTowns.Core.Layout.Rect(0, 0, 13, 7), south), (new VintageTowns.Core.Layout.Rect(0, 0, 7, 13), west) })
    {
        int Half(int x, int z) => VintageTowns.Core.Building.Halves.Of(r, faces, x, z);
        var walls = VintageTowns.Core.Building.WallPlan.Walls(r, faces).ToList();
        var doors = VintageTowns.Core.Building.WallPlan.DoorsOf(r, faces);
        var beds = VintageTowns.Core.Building.RoofPlan.BedsIn(r, faces).ToList();
        Check($"facing {faces}: the walls split evenly between two builders", walls.Count(w => Half(w.x, w.z) == 0) == walls.Count(w => Half(w.x, w.z) == 1));
        Check($"facing {faces}: a door and four beds each", Half(doors[0].x, doors[0].z) != Half(doors[1].x, doors[1].z) && beds.Count(b => Half(b.X, b.Z) == 0) == 4);
    }
}

// ---- stockpile (0.1c-1 step 9) ----
{
    Console.WriteLine("\nStockpile");
    var none = new Dictionary<string, int>();
    var parts = new List<VintageTowns.Core.Building.Part> { new("game:bed-hay-head-north", 2, false), new("game:rammed-light-plain", 6, true) };
    var empty = VintageTowns.Core.Building.Stockpile.Plan(parts, none, none, none);
    Check("with nothing anywhere, raw goods are asked for: dry grass for beds, soil for rammed earth",
        empty.Gather.Any(g => g.pattern == "game:drygrass" && g.count == 48) && empty.Gather.Any(g => g.pattern.StartsWith("game:soil") && g.count == 6));
    Check("beds and rammed earth are made on site", empty.Make.Any(m => m.recipe == "bed" && m.batches == 2) && empty.Make.Any(m => m.recipe == "rammed" && m.batches == 1));

    var stocked = VintageTowns.Core.Building.Stockpile.Plan(parts, new Dictionary<string, int> { ["game:bed-hay-head-north"] = 2, ["game:rammed-light-plain"] = 6 }, none, none);
    Check("a full pile asks for nothing", stocked.Done);

    var onWay = VintageTowns.Core.Building.Stockpile.Plan(parts, none, new Dictionary<string, int> { ["game:bed-hay-head-north"] = 2, ["game:packeddirt"] = 6 }, none);
    Check("goods on the way are not asked for again", !onWay.Gather.Any(g => g.pattern == "game:drygrass") && onWay.Gather.Count == 0);

    var walls = VintageTowns.Core.Building.Stockpile.LonghouseFor(true);
    Check("with a saw or planks the walls are planks, otherwise rammed earth",
        walls.Any(w => w.Code == "game:plank-*" && w.Count == 488) && !walls.Any(w => w.Code == "game:rammed-light-plain")
        && VintageTowns.Core.Building.Stockpile.LonghouseFor(false).Any(w => w.Code == "game:rammed-light-plain"));
    var plankParts = new List<VintageTowns.Core.Building.Part> { new("game:plank-*", 24, false) };
    var noSaw = VintageTowns.Core.Building.Stockpile.Plan(plankParts, none, none, new Dictionary<string, int> { ["game:log-placed-oak-ud"] = 5 });
    Check("without a saw planks are not made: they are asked for", noSaw.Make.Count == 0 && noSaw.Gather.Any(g => g.pattern == "game:plank-*"));
    var sawed = VintageTowns.Core.Building.Stockpile.Plan(plankParts, none, none, new Dictionary<string, int> { ["game:log-placed-oak-ud"] = 5 }, new HashSet<string> { "saw" });
    Check("with a saw, two logs are sawn into 24 planks and the logs come from the chests",
        sawed.Make.Any(m => m.recipe == "planks-oak" && m.batches == 2) && sawed.Haul.Any(h => h.code == "game:log-placed-oak-ud" && h.count == 2) && sawed.Gather.Count == 0);

    var chest = VintageTowns.Core.Building.Stockpile.Plan(parts, none, none, new Dictionary<string, int> { ["game:hay-normal-ud"] = 6, ["game:drygrass"] = 100 });
    Check("hay in the chests is carried over, and only the rest is made from dry grass",
        chest.Haul.Any(h => h.code == "game:hay-normal-ud" && h.count == 6) && !chest.Gather.Any(g => g.pattern == "game:drygrass"));

    var inputs = VintageTowns.Core.Building.Stockpile.Plan(parts, new Dictionary<string, int> { ["game:hay-normal-ud"] = 6 }, none, none);
    Check("hay already in the pile means beds are made there, not hay asked for", !inputs.Gather.Any(g => g.pattern == "game:drygrass") && inputs.Make.Any(m => m.recipe == "bed"));
}

{
    var area = new VintageTowns.Core.WorkArea("storage", 0, 0, 3, 3, new VintageTowns.Core.Data.BlockCoord(0, 5, 0), new VintageTowns.Core.Data.BlockCoord(3, 5, 3));
    var cells = VintageTowns.Core.StorageAreas.Cells(area).ToList();
    Check("storage stacks take every other row, not the corner markers", cells.Count == 7 && cells.All(c => c.z % 2 == 0) && !cells.Contains((0, 0)));
    Check("a storage area takes only its own goods", VintageTowns.Core.StorageAreas.Accepts("sticks", "game:stick") && VintageTowns.Core.StorageAreas.Accepts("planks", "game:plank-oak")
        && !VintageTowns.Core.StorageAreas.Accepts("sticks", "game:stickyrice") && !VintageTowns.Core.StorageAreas.Accepts("", "game:stick"));
}

{
    VintageTowns.Core.Data.WorkMarker Corner(int x, int z, int area) => new() { Job = "storage", Pos = new VintageTowns.Core.Data.BlockCoord(x, 5, z), Area = area };
    var (made, loose) = VintageTowns.Core.WorkAreas.Pair(new[] { Corner(0, 0, 1), Corner(10, 10, 1), Corner(1, 1, 2), Corner(11, 11, 2) }, "storage");
    Check("the stick's corners pair by their number, however near another area's corner is", made.Count == 2 && loose.Count == 0 && made.All(a => a.Width == 11 && !a.Posts));
    Check("a stick-made storage area uses its corner places too", VintageTowns.Core.StorageAreas.Cells(made[0]).Contains((made[0].MinX, made[0].MinZ)));
}

{
    // A room 3 x 3 x 2 inside a shell; a hole in the wall lets the air out
    bool Inside(VintageTowns.Core.Data.BlockCoord c) => c.X >= 0 && c.X < 3 && c.Y >= 0 && c.Y < 2 && c.Z >= 0 && c.Z < 3;
    var bedAt = new VintageTowns.Core.Data.BlockCoord(1, 0, 1);
    Check("a closed room counts", VintageTowns.Core.Building.RoomCheck.Check(bedAt, (a, b) => !Inside(b)).enclosed == true);
    Check("a room with a hole does not", VintageTowns.Core.Building.RoomCheck.Check(bedAt, (a, b) => !Inside(b) && !(b.X >= 3 && b.Y == 0 && b.Z == 1)).enclosed == false);
    Check("a room partly not loaded cannot be told", VintageTowns.Core.Building.RoomCheck.Check(bedAt, (a, b) => b.X >= 3 ? null : !Inside(b)).enclosed == null);
}

{
    var hut = VintageTowns.Core.Building.Design.Hut;
    var lh = VintageTowns.Core.Building.Design.Longhouse;
    var face = VintageTowns.Core.Layout.Facing.North;
    var area = VintageTowns.Core.Building.Footprint.Place(hut, new VintageTowns.Core.Layout.Rect(0, 0, 8, 10), face);
    var walls = VintageTowns.Core.Building.WallPlan.Walls(area, face, hut.Doors).ToList();
    var roof = VintageTowns.Core.Building.RoofPlan.Roof(area, face).ToList();
    var beds = VintageTowns.Core.Building.RoofPlan.BedsIn(area, face, hut).ToList();
    Check("a hut's counts are its plan's", walls.Count == hut.WallBlocks && walls.Distinct().Count() == walls.Count && roof.Count(r => !r.Ridge) == hut.Slopes && roof.Count(r => r.Ridge) == hut.Ridges && beds.Count == hut.Beds);
    Check("a hut's beds are inside and apart", beds.All(b => b.X > area.X && b.X < area.MaxX && b.Z > area.Z && b.Z < area.MaxZ) && beds.Select(b => (b.X, b.Z)).Distinct().Count() == 4);
    Check("the longhouse design matches its old counts", lh.WallBlocks == VintageTowns.Core.Building.WallPlan.LonghouseBlocks && lh.Slopes == VintageTowns.Core.Building.RoofPlan.Slopes && lh.Ridges == VintageTowns.Core.Building.RoofPlan.Ridges && lh.Beds == VintageTowns.Core.Building.RoofPlan.Beds);
}

{
    var r = new VintageTowns.Core.Layout.Rect(0, 0, 7, 7);
    var yard = VintageTowns.Core.Building.Grounds.Yard(r).ToList();
    Check("a yard is two blocks wide round the walls", yard.Count == 11 * 11 - 7 * 7 && yard.All(c => !r.Contains(c.x, c.z) && c.ring is 1 or 2));
    var path = VintageTowns.Core.Building.Grounds.Path((3, -1), (x, z) => z == -6, (x, z) => !r.Contains(x, z) && !(z == -3 && x >= 0 && x <= 6));
    Check("a path goes round what is in the way to the road", path != null && path[0] == (3, -1) && path[^1].z == -6 && path.All(p => !(p.z == -3 && p.x >= 0 && p.x <= 6)));
    var h = VintageTowns.Core.Building.Grounds.Heights(new[] { 10, 10, 14, 14, 14, 11 }, 12, 11);
    Check("a path starts at the floor, ends at the road and steps one block at most", h[0] == 12 && h[1] == 12 && h[^1] == 11 && Enumerable.Range(1, h.Length - 1).All(i => Math.Abs(h[i] - h[i - 1]) <= 1));
}

{
    var G = (int floor, int ground, int ring) => VintageTowns.Core.Building.Grounds.Column(floor, ground, ring);
    var wall = VintageTowns.Core.Building.Grounds.Work.Wall;
    var pave = VintageTowns.Core.Building.Grounds.Work.Pave;
    Check("a drop beside the yard is held by a wall", G(20, 15, 2) == (wall, 20) && G(20, 15, 1) == (pave, 20));
    Check("high ground beyond the yard is faced, level ground there is left", G(20, 25, 3) == (wall, 20) && G(20, 20, 3).Item1 == VintageTowns.Core.Building.Grounds.Work.None && G(20, 25, 2) == (pave, 20));
    Check("a one-block difference is a step, not a wall", G(20, 19, 2) == (pave, 19) && G(20, 21, 3).Item1 == VintageTowns.Core.Building.Grounds.Work.None);
}

{
    var h = VintageTowns.Core.Building.Grounds.Heights(new[] { 15, 15, 15, 15 }, 21, 15);
    var rungs = VintageTowns.Core.Building.Grounds.Ladder(h).ToList();
    Check("a way too short to step down gets one ladder at the yard's edge", h[0] == 21 && h[1] == 21 && h[2] == 15 && rungs.Count == 1 && rungs[0] == (2, 1, 15, 21));
    Check("a gentle way needs no ladder", !VintageTowns.Core.Building.Grounds.Ladder(VintageTowns.Core.Building.Grounds.Heights(new[] { 12, 12, 11, 10, 10 }, 12, 10)).Any());
}

{
    var room = VintageTowns.Core.Building.Cellar.Room(10, 100, 20).ToList();
    var spots = VintageTowns.Core.Building.Cellar.Spots(10, 100, 20).ToList();
    Check("the cellar is 5 by 5 by 2 under one block of ground", room.Count + 2 == 50 && room.All(c => VintageTowns.Core.Building.Cellar.Inside(10, 100, 20, c.x, c.y, c.z)) && !room.Any(c => c.y >= 100));
    Check("containers stand round the walls, not under the hatch", spots.Count >= VintageTowns.Core.Building.Cellar.Containers - 1 && !spots.Contains((10, 98, 20)) && spots.All(room.Contains));
}

{
    var land = new TestLand();
    for (int x = -60; x <= 60; x++)
        for (int z = -60; z <= 60; z++)
        {
            land.Set(x, z, 100);
            if (x > 30 && x % 3 == 0 && z % 3 == 0) land.SetCover(x, z, VintageTowns.Core.Layout.Cover.Tree);
        }
    var map = new VintageTowns.Core.Layout.LandMap(0, 0, 60);
    map.Build(land);
    var square = new VintageTowns.Core.Layout.Rect(-12, -12, 25, 25);
    var none = new Dictionary<string, int>();
    var picked = VintageTowns.Core.Layout.AreaPlanner.Plan(map, (0, 0), new[] { square }, none, 8);
    Check("a town of 8 plans three fields, a digging area and a forestry area", picked.Count(a => a.Job == "farm") == 3 && picked.Count(a => a.Job == "digging") == 1 && picked.Count(a => a.Job == "forestry") == 1);
    Check("planned areas keep off the square and each other", picked.All(a => !a.Area.Overlaps(square) && picked.All(b => ReferenceEquals(a, b) || !a.Area.Overlaps(b.Area))));
    Check("planned areas lie close against the plan", picked.All(a => VintageTowns.Core.Layout.AreaPlanner.Gap(a.Area, new[] { square }) <= VintageTowns.Core.Layout.AreaPlanner.MaxGap));
    var full = new Dictionary<string, int> { ["farm"] = 3, ["digging"] = 1, ["forestry"] = 1 };
    Check("a full quota plans nothing more, and a bigger town wants more", VintageTowns.Core.Layout.AreaPlanner.Plan(map, (0, 0), new[] { square }, full, 8).Count == 0
        && VintageTowns.Core.Layout.AreaPlanner.Plan(map, (0, 0), new[] { square }, full, 20).Count > 0);
}

{
    var food = VintageTowns.Core.Building.Design.Food;
    Check("the food building fits over the cellar, with a door and no beds", VintageTowns.Core.Building.Design.Of("food") == food && food.Across == VintageTowns.Core.Building.Cellar.Outline && food.Beds == 0 && food.Doors == 1);
}

{
    VintageTowns.Core.ChestSlot S(int chest, int slot, string code, int n) => new(chest, slot, code, n, n == 0 ? 0 : 64);
    var slots = new[] { S(0, 0, "stick", 10), S(0, 1, "", 0), S(1, 0, "stick", 40), S(1, 1, "", 0), S(1, 2, "flint", 5), S(0, 2, "flint", 2) };
    var moves = VintageTowns.Core.ChestTidy.Plan(slots);
    Check("part stacks are merged into the chest that holds most", moves.Any(m => m.From == 0 && m.To == 2 && m.Count == 10) && moves.Any(m => m.From == 5 && m.To == 4 && m.Count == 2) && moves.Count == 2);
    var sorted = new[] { S(0, 0, "", 0), S(1, 0, "stick", 50), S(1, 1, "flint", 7), S(0, 1, "", 0) };
    Check("chests already in order are left alone", VintageTowns.Core.ChestTidy.Plan(sorted).Count == 0);
}

{
    var basket = VintageTowns.Core.Crafting.Recipes.Find("basket")!;
    Check("a reed chest takes 24 cattail tops and no tool", basket.Inputs[0].Quantity == 24 && basket.Tool == null && basket.Type == "reed");
}

{
    bool Covers(int w, int d)
    {
        var holes = VintageTowns.Core.Layout.Irrigation.Holes(0, 0, w, d);
        return Enumerable.Range(0, w).All(x => Enumerable.Range(0, d).All(z => holes.Any(h => Math.Abs(h.x - x) <= 4 && Math.Abs(h.z - z) <= 4)));
    }
    Check("one watering hole in the middle serves a 9 by 9 field", VintageTowns.Core.Layout.Irrigation.Holes(10, 20, 9, 9) is [(14, 24)]);
    Check("watering holes reach every block of bigger fields", Covers(3, 3) && Covers(10, 9) && Covers(20, 31));
}

{
    var moveTown = new TownData();
    moveTown.Built.Add(new BuildSiteData { Building = "longhouse", Area = new RectData { X = 0, Z = 0, Width = 7, Depth = 13 } });
    var longBed = new BlockCoord(2, 5, 2);
    moveTown.Beds.Add(longBed);
    moveTown.Npcs.Add(new NpcData { Id = "a" });
    TownRegistry.AssignBeds(moveTown);
    bool inLong = moveTown.Npcs[0].HasBed && moveTown.Npcs[0].Bed.Equals(longBed);
    var hut = new BlockCoord(40, 5, 40);
    moveTown.Beds.Add(hut);
    TownRegistry.AssignBeds(moveTown);
    Check("people move out of the longhouse when a bed elsewhere is free", inLong && moveTown.Npcs[0].Bed.Equals(hut));
}

{
    var shed = VintageTowns.Core.Building.Design.Shed;
    Check("the storage shed is a small building with a door and no beds", VintageTowns.Core.Building.Design.Of("shed") == shed && shed.Beds == 0 && shed.Doors == 1);
}

{
    var route = Exploration.Route(0, 0, 0);
    Check("the first trip walks north in legs of 24", route.Count == 11 && route[0] == (0, -24) && route[^1] == (0, -264) && Exploration.Route(0, 0, 2)[0] == (24, 0));
    Check("headings are named", Exploration.Heading(0, -10) == "north" && Exploration.Heading(10, 0) == "east" && Exploration.Heading(-7, 7) == "south-west");
    Check("ore is noted from rock and from nuggets", Exploration.ProspectorNotes("ore-poor-nativecopper-granite") == "nativecopper ore" && Exploration.ProspectorNotes("ore-lignite-sandstone") == "lignite ore" && Exploration.ProspectorNotes("looseores-cassiterite-granite-free") == "cassiterite traces" && Exploration.ProspectorNotes("soil-low-none") == null);
    var known = new System.Collections.Generic.List<TownFind>();
    bool firstSight = Exploration.Learn(known, new TownFind { Kind = "clay", Pos = new BlockCoord(0, 0, 0), Count = 3 });
    bool secondSight = Exploration.Learn(known, new TownFind { Kind = "clay", Pos = new BlockCoord(10, 0, 5), Count = 8 });
    Check("a find close to one already known is the same place", firstSight && !secondSight && known.Count == 1 && known[0].Count == 8);
}

{
    var far = Exploration.Route(0, 0, 0, 3);
    Check("with food for three days they go much further", far[^1] == (0, -648) && Exploration.Route(0, 0, 16, 3)[^1].z >= -Exploration.FurthestOut);
    var away = new NpcData { Away = true, PackedDays = 3 };
    Check("only a long trip is camped", away.Camping && !new NpcData { Away = true, PackedDays = 1 }.Camping);
}

{
    var order = (from x in Enumerable.Range(0, 25) from z in Enumerable.Range(0, 25) select (x, z))
        .OrderBy(c => VintageTowns.Core.Layout.Patches.Order(c.x, c.z)).ToList();
    var early = order.Take(125).ToHashSet();
    int Part(int x, int z) => early.Count(c => c.x * 3 / 25 == x && c.z * 3 / 25 == z);
    Check("the first stones are spread over the whole square", Enumerable.Range(0, 9).All(i => Part(i % 3, i / 3) >= 3));
    double touching = early.Average(c => new[] { (c.x + 1, c.z), (c.x - 1, c.z), (c.x, c.z + 1), (c.x, c.z - 1) }.Count(early.Contains));
    Check($"and in clumps, not single specks ({touching:0.0} stone neighbours)", touching > 1.2);
}

{
    var map = new VintageTowns.Core.Layout.TownLayout { Valid = true, Square = new(0, 0, 25, 25) };
    map.RoadArms.Add(new(25, 9, 24, 7));
    var spots = VintageTowns.Core.Layout.TorchPlan.Streets(map).ToList();
    Check("torches round the square but not in its middle", spots.Count(s => s.x <= 24) == 8 && !spots.Contains((12, 12)));
    Check("and on alternate road verges", spots.Where(s => s.x > 24).Select(s => s.z).SequenceEqual(new[] { 10, 14, 10 }));
}

{
    Check("a big soil pit becomes a field", PitPlan.Choose(10, 10, 0.9, false) == PitUse.Farm);
    Check("a small or rocky one, or a town out of room, a store", PitPlan.Choose(5, 10, 0.9, false) == PitUse.Store && PitPlan.Choose(10, 10, 0.3, false) == PitUse.Store && PitPlan.Choose(10, 10, 0.9, true) == PitUse.Store);
    var cover = PitPlan.CoverOrder(0, 0, 4, 4).ToList();
    Check("a pit is covered from the edge inward", cover.Count == 25 && cover[^1] == (2, 2) && cover[0].x == 0);
}

{
    var centre = new BlockCoord(0, 0, 0);
    TownFind near = new() { Kind = "nativecopper traces", Pos = new BlockCoord(100, 0, 0) }, far = new() { Kind = "galena traces", Pos = new BlockCoord(500, 0, 0) };
    Check("a scout notes loose nuggets as traces", Exploration.ScoutNotes("looseores-nativecopper-granite-free") == "nativecopper traces");
    Check("a prospector goes to the nearest unchecked trace in reach", Exploration.NextTrace(new[] { far, near }, centre, 360) == near && Exploration.NextTrace(new[] { far }, centre, 360) == null);
    Check("ore in the rock near it confirms a trace", Exploration.Confirms(near, new[] { new TownFind { Kind = "nativecopper ore", Pos = new BlockCoord(110, 0, 5) } }) && !Exploration.Confirms(near, new[] { new TownFind { Kind = "galena ore", Pos = near.Pos } }));
    var to = Exploration.RouteTo(0, 0, 100, 0);
    Check("the way to a trace ends on it", to.Count == 5 && to[^1] == (100, 0));
}

{
    var frame = VintageTowns.Core.Building.ScaffoldPlan.Columns(new Rect(0, 0, 7, 13), Facing.East).ToList();
    Check("scaffolding runs along both long walls", frame.Count == 26 && frame.Count(c => c.X == -1) == 13 && frame.Count(c => c.X == 7) == 13);
    Check("two steps up, then a walkway at wall height", frame.Where(c => c.X == -1).Take(4).Select(c => c.Height).SequenceEqual(new[] { 1, 2, 3, 3 }));
}

{
    var (sx, sz, ox, oz) = VintageTowns.Core.Building.SignPlan.Spot(new Rect(0, 0, 7, 13), Facing.East);
    Check("a sign stands outside the front door, beside the way in", (sx, sz, ox, oz) == (7, 7, 1, 0));
}

        {
            Check("no detour before a miss", VintageTowns.Core.Exploration.Detour(0, 0, 100, 0, 0) == (100, 0));
            Check("first detour is to one side", VintageTowns.Core.Exploration.Detour(0, 0, 100, 0, 1) == (100, 12));
            Check("second detour is to the other", VintageTowns.Core.Exploration.Detour(0, 0, 100, 0, 2) == (100, -12));
        }
{
    var ring = VintageTowns.Core.PitPlan.Fence(0, 0, 4, 4, 100, 2);
    Check("one gate, on the side facing town", ring.Count(p => p.gate) == 1 && ring[0] == (6, 2, "w", true));
    Check("the fence goes all the way round", ring.Count == 32);
    Check("corners join their two sides", ring.Contains((-2, -2, "es", false)) && ring.Contains((6, 6, "nw", false)));
    Check("the rim is the middle height round the pit", VintageTowns.Core.PitPlan.Rim(new[] { 108, 111, 111, 111, 112 }) == 111);
}
{
    var field = VintageTowns.Core.PitPlan.Fence(0, 0, 4, 4, 100, 2, 1);
    Check("a field's fence stands one out, with its gate to town", field.Count == 24 && field[0] == (5, 2, "w", true) && field.Contains((-1, -1, "es", false)));
}
    var shedChests = Enum.GetValues<Facing>().Select(f => (f, list: VintageTowns.Core.Building.ShedPlan.ChestSpots(f).ToList())).ToList();
    Check("shed chests are inside, clear of the middle run and the stack rows", shedChests.All(s => s.list.All(c => c.x is 1 or 2 or 4 or 5 && c.z is >= 2 and <= 4)));
    Check("a shed holds nine or ten chests, none twice", shedChests.All(s => s.list.Distinct().Count() == s.list.Count && s.list.Count == (s.f is Facing.East or Facing.West ? 9 : 10)));
    Check("chests rank reed, then vessel, then wood", StorageTiers.Of("stationarybasket-east") == 1 && StorageTiers.Of("storagevessel-oxblood") == 2 && StorageTiers.Of("chest-east") == 3 && StorageTiers.Of("labeledchest-east") == 3);
    Check("trunks and unfired vessels are not on the ladder", StorageTiers.Of("trunk-east") == 0 && StorageTiers.Of("storagevessel-loam-raw") == 0);
    Check("a town grows sixteen plots a person", AreaPlanner.PlotsWanted(10) == 160);
    Check("fields a player marked count towards what the town needs", AreaPlanner.Quota(WorkAreas.Farm, 10) == 3 && AreaPlanner.Quota(WorkAreas.Farm, 10, 81) == 2 && AreaPlanner.Quota(WorkAreas.Farm, 10, 243) == 0);
    Check("fields: the food ground alone holds what everyone needs", Enumerable.Range(1, 30).All(n => AreaPlanner.Quota(WorkAreas.Farm, n) * AreaPlanner.FoodPlots(AreaPlanner.FarmSide, AreaPlanner.FarmSide) >= AreaPlanner.PlotsWanted(n)));
    var trunks = Enumerable.Range(0, 25).Select(i => new BlockCoord(200 + i % 5, 100, i / 5)).ToList();
    var few = trunks.Take(7).ToList();
    var sites = Exploration.CampSites(trunks, few, new BlockCoord(0, 100, 0));
    Check("enough trunks far out make a timber camp site, and too few plants make none", sites.Count == 1 && sites[0].kind == Exploration.TimberSite && sites[0].count == 25 && sites[0].pos.X == 202);
    Check("no camp is put forward beside the town", Exploration.CampSites(trunks, few, new BlockCoord(180, 100, 0)).Count == 0);
    var centre2 = new BlockCoord(0, 100, 0);
    var siteFinds = new[] { new TownFind { Kind = Exploration.TimberSite, Pos = new BlockCoord(300, 100, 0) }, new TownFind { Kind = Exploration.TimberSite, Pos = new BlockCoord(150, 100, 0) } };
    var resting = new[] { new CampData { Kind = Exploration.TimberSite, At = new BlockCoord(150, 100, 0), QuietUntil = 20 } };
    Check("a woodcutter camps at the nearest timber site", Camps.SiteFor(Jobs.Woodcutter) == Exploration.TimberSite && Camps.Pick(siteFinds, System.Array.Empty<CampData>(), centre2, Exploration.TimberSite, 5)!.Pos.X == 150);
    Check("a camp with nothing left is passed over until it has rested", Camps.Pick(siteFinds, resting, centre2, Exploration.TimberSite, 5)!.Pos.X == 300 && Camps.Pick(siteFinds, resting, centre2, Exploration.TimberSite, 25)!.Pos.X == 150);
    Check("diggers camp at clay, farmers nowhere", Camps.SiteFor(Jobs.Digger) == Exploration.ClaySite && Camps.SiteFor(Jobs.Farmer) == null);
    var dangers = new System.Collections.Generic.List<TownFind>();
    bool firstWolf = Threats.Mark(dangers, new TownFind { Kind = "wolf", Pos = new BlockCoord(0, 0, 0), Day = 1 }, 1);
    bool wolfAgain = Threats.Mark(dangers, new TownFind { Kind = "wolf", Pos = new BlockCoord(20, 0, 0), Day = 2 }, 2);
    Check("a danger seen again moves its mark instead of adding one", firstWolf && !wolfAgain && dangers.Count == 1 && dangers[0].Pos.X == 20);
    Threats.Mark(dangers, new TownFind { Kind = "bear", Pos = new BlockCoord(300, 0, 0), Day = 30 }, 30);
    Check("a danger long unseen is forgotten", dangers.Count == 1 && dangers[0].Kind == "bear");
    Check("boars and wolves are dangers, sheep and hacked locusts are not", Threats.NameOf("pig-wild-male") == "wild boar" && Threats.NameOf("wolf-eurasian-adult-male") == "wolf" && Threats.NameOf("sheep-bighorn-male") == null && Threats.NameOf("locust-hacked") == null);
    var (stepX, stepZ) = Threats.StepRound(0, 0, 10, 0, 100, 30);
    Check("they step away from a danger and toward the side they were heading", stepX < 0 && stepZ > 0);
    var knows = new TownData { Name = "T", Center = new BlockCoord(0, 100, 0) };
    Check("a town that knows nothing has one tab saying so", Exploration.Tabs(knows).Count == 1);
    knows.Finds.Add(new TownFind { Kind = "clay", Pos = new BlockCoord(50, 100, 0), Count = 2 });
    knows.Finds.Add(new TownFind { Kind = "galena ore", Pos = new BlockCoord(60, 100, 0), Count = 1 });
    knows.Finds.Add(new TownFind { Kind = Exploration.TimberSite, Pos = new BlockCoord(200, 100, 0), Count = 30 });
    var tabs = Exploration.Tabs(knows);
    Check("what is known is sorted into tabs", tabs.Count == 5 && tabs[0].Text.Contains("Clay") && !tabs[0].Text.Contains("Galena")
        && tabs[1].Text.Contains("Galena") && tabs[2].Text.Contains("timber camp") && tabs[3].Text == "No dangers marked.");
    var plans = new TownData { Name = "T" };
    for (int i = 0; i < 6; i++) plans.Npcs.Add(new NpcData { Name = "n" + i });
    var wantedFirst = VintageTowns.Core.Building.BuildOrder.Wanted(plans, false);
    Check("a new town wants its buildings in order", string.Join(",", wantedFirst) == "longhouse,cellar,shed,farmhouse,hut,lumberyard,crafthouse,smithy,guardhouse");
    plans.Cellar = new BlockCoord(0, 100, 0);
    plans.Built.Add(new BuildSiteData { Building = "longhouse", Area = new RectData { X = 0, Z = 0, Width = 9, Depth = 15 } });
    plans.Built.Add(new BuildSiteData { Building = "shed", Area = new RectData() });
    Check("the food building waits for the cellar to be dug", !VintageTowns.Core.Building.BuildOrder.Wanted(plans, false).Contains("food") && VintageTowns.Core.Building.BuildOrder.Wanted(plans, true)[0] == "food");
    plans.Built.Add(new BuildSiteData { Building = "hut", Area = new RectData() });
    plans.Built.Add(new BuildSiteData { Building = "hut", Area = new RectData() });
    Check("no more huts than would house everyone", !VintageTowns.Core.Building.BuildOrder.Wanted(plans, true).Contains("hut"));
    var comers = new TownData { Name = "T" };
    Check("the first look only sets when the next is due", !Newcomers.Arrive(comers, 10, 72, 0.5) && comers.NextNewcomerDay == 82);
    Check("nobody comes without a free bed", !Newcomers.Arrive(comers, 90, 72, 0.5) && comers.NextNewcomerDay == 82);
    comers.Beds.Add(new BlockCoord(1, 2, 3));
    comers.FoodDaysNow = 1;
    Check("nobody comes while food is short", !Newcomers.Arrive(comers, 90, 72, 0.5));
    comers.FoodDaysNow = 20;
    Check("the one due comes once there is a bed and food, and the next is set", Newcomers.Arrive(comers, 90, 72, 0.5) && comers.NextNewcomerDay == 162);
    var byKind = new TownData { Name = "T", Center = new BlockCoord(0, 100, 0) };
    byKind.Finds.Add(new TownFind { Kind = "clay", Pos = new BlockCoord(90, 100, 0), Count = 2 });
    byKind.Finds.Add(new TownFind { Kind = "reeds", Pos = new BlockCoord(40, 100, 0), Count = 3 });
    byKind.Finds.Add(new TownFind { Kind = "clay", Pos = new BlockCoord(70, 100, 0), Count = 9 });
    var landLines = Exploration.Tabs(byKind)[0].Text.Split('\n');
    Check("finds are grouped by kind, nearest first", landLines.Length == 5 && landLines[0] == "Reeds (1)" && landLines[2] == "Clay (2)" && landLines[3].StartsWith("  9 at") && landLines[4].StartsWith("  2 at"));
    var mourned = new TownData { Name = "T" };
    var owner = new NpcData { Name = "A", HasOwnChest = true, OwnChest = new BlockCoord(4, 5, 6) };
    mourned.Npcs.Add(owner);
    TownRegistry.RemoveDead(mourned, owner, 1);
    Check("a dead person's chest goes to the town", mourned.Storage.Contains(new BlockCoord(4, 5, 6)) && mourned.Owned.Contains(new BlockCoord(4, 5, 6)));
    var lid = new PitStoreData();
    VintageTowns.Core.PitPlan.Idle(lid, false, false, 10);
    bool lidTooSoon = lid.Capped;
    VintageTowns.Core.PitPlan.Idle(lid, false, false, 12);
    Check("an old pit unused for two days is lidded", !lidTooSoon && lid.Capped);
    VintageTowns.Core.PitPlan.Idle(lid, false, true, 13);
    Check("it is opened again when wanted", !lid.Capped && lid.IdleSince == 0);
    var roomy = new TownData { Name = "T", Cellar = new BlockCoord(0, 100, 0) };
    for (int i = 0; i < 10; i++) roomy.Npcs.Add(new NpcData { Name = "r" + i });
    roomy.Built.Add(new BuildSiteData { Building = "hut", Area = new RectData { X = 40, Z = 40, Width = 7, Depth = 7 } });
    bool heldBack = !VintageTowns.Core.Building.BuildOrder.Wanted(roomy, false).Contains("hut");
    roomy.Npcs[0].HasBed = true; roomy.Npcs[0].Bed = new BlockCoord(42, 100, 42);
    Check("no new house while one stands empty, and one again once it is lived in", heldBack && VintageTowns.Core.Building.BuildOrder.Wanted(roomy, false).Contains("hut"));
    Check("the hunter takes game, not young, dangers or livestock", Hunting.IsPrey("hare-european-adult-male") && Hunting.IsPrey("deer-chital-adult-female")
        && !Hunting.IsPrey("deer-moose-adult-male") && !Hunting.IsPrey("wolf-eurasian-adult-male") && !Hunting.IsPrey("pig-wild-adult-male")
        && !Hunting.IsPrey("elk-tamed-male") && Hunting.IsYoung("hare-european-baby-male") && !Hunting.IsYoung("hare-european-adult-male"));
    Check("a pair of each kind is left", Hunting.LeavesAPair(new[] { "hare-a-adult-male", "hare-a-adult-female" })
        && !Hunting.LeavesAPair(new[] { "hare-a-adult-male", "hare-a-adult-male" }) && !Hunting.LeavesAPair(System.Array.Empty<string>())
        && Hunting.Sex("chicken-jungle-hen") == "female");
    Check("a closer shot is likelier to hit, and even a long one mostly does", Hunting.HitChance(2, 12) > Hunting.HitChance(8, 12) && Hunting.HitChance(8, 12) > Hunting.HitChance(12, 12) && Hunting.HitChance(20, 20) >= 0.75);
    var wild = new TownData { Name = "T", Center = new BlockCoord(0, 100, 0) };
    for (int i = 0; i < 6; i++) wild.Npcs.Add(new NpcData { Id = "w" + i, Name = "w" + i, Job = i == 0 ? Jobs.Hunter : i == 1 ? Jobs.Gatherer : Jobs.Builder });
    wild.Threats.Add(new TownFind { Kind = "bear", Pos = new BlockCoord(10, 100, 0), Day = 5 });
    wild.Threats.Add(new TownFind { Kind = "wolf", Pos = new BlockCoord(80, 100, 0), Day = 5 });
    wild.Threats.Add(new TownFind { Kind = "wolf", Pos = new BlockCoord(300, 100, 0), Day = 5 });
    Check("the nearest danger two can take is chosen", Hunting.Danger(wild, 6, _ => false)!.Pos.X == 80 && Hunting.Danger(wild, 40, _ => false) == null);
    var pair = Hunting.Party(wild, _ => true);
    Check("a lone hunter takes a gatherer along, and leads", pair.Count == 2 && pair[0].Id == "w0" && pair[1].Id == "w1");
    Check("nobody goes alone", Hunting.Party(wild, n => n.Id == "w0").Count == 0);
    var clayers = new TownData { Name = "T" };
    clayers.Npcs.Add(new NpcData { Id = "d1", Name = "a", Job = Jobs.Digger });
    clayers.Npcs.Add(new NpcData { Id = "d2", Name = "b", Job = Jobs.Digger });
    Check("the second digger puts clay first, the first does not", Pottery.PutsClayFirst(clayers, clayers.Npcs[1]) && !Pottery.PutsClayFirst(clayers, clayers.Npcs[0]));
    Check("a kiln of jugs waits until it is full", Pottery.NextLoad(0, 2, 6, 0, true) == null && Pottery.NextLoad(0, 4, 6, 0, true)!.Inputs[0].Quantity == 4);
    Check("a part load is fired when no more jugs can be shaped", Pottery.NextLoad(0, 2, 6, 0, false)!.Inputs[0].Quantity == 2);
    Check("a kiln takes one vessel and more firewood", Pottery.NextLoad(8, 0, 0, 1, false) is { } pot && pot.Inputs[0].Quantity == 1 && pot.Inputs[3].Quantity == Pottery.VesselFirewood);
    var planned = new VintageTowns.Core.Layout.TownLayout { Valid = true, Square = new VintageTowns.Core.Layout.Rect(0, 0, 25, 25), RoadAlongX = true, Civic = new VintageTowns.Core.Layout.Rect(0, 30, 20, 24) };
    var yards = VintageTowns.Core.Layout.Districts.For(planned);
    var kilnYard = VintageTowns.Core.Layout.Districts.KilnYard(planned);
    Check("pits and kilns lie across the road from the longhouse, fields on its side", kilnYard.MaxZ < 12 && yards[WorkAreas.Digging].All(r => r.MaxZ < 12) && yards[WorkAreas.Farm].All(r => r.Z > 12));
    var every = yards[WorkAreas.Farm].Concat(yards[WorkAreas.Digging]).Append(kilnYard).ToList();
    Check("no two yards overlap", !every.Where((a, i) => every.Skip(i + 1).Any(b => a.Overlaps(b))).Any());
    Check("no field lies on the longhouse site", !yards[WorkAreas.Farm].Any(r => r.Overlaps(planned.Civic!.Value)));
    var flintAxe = VintageTowns.Core.Crafting.Recipes.Find("axe")!;
    var stoneAxes = Bootstrap.InStone(flintAxe).ToList();
    Check("with no flint a tool is made in stone", stoneAxes.Any(r => r.Id == "axe" && r.Output == "item:game:axe-granite" && r.Inputs.Any(i => i.Matches("game:stone-granite")) && !r.Inputs.Any(i => i.Matches("game:flint"))));
    Check("only tools are made in stone", !Bootstrap.InStone(VintageTowns.Core.Crafting.Recipes.Find("arrows")!).Any());
    Check("the square's patch is not a kind a player picks", StorageAreas.Kind(StorageAreas.Laid) == null && StorageAreas.Label(StorageAreas.Laid) != null);
    var steep = VintageTowns.Core.Layout.RoadPlan.Profile(new double[] { 92, 90, 88, 86, 84 }, new bool[5], 100);
    Check("a road leaving the square starts at its height and falls a block a step", steep[0] == 99 && steep[1] == 98 && steep[4] == 95);
    var rough = new TestLand();
    for (int x = -130; x <= 130; x++) for (int z = -130; z <= 130; z++) rough.Set(x, z, x < 20 ? 100 + Math.Abs(x * 7 + z * 3) % 9 : 100);
    var roughMap = new LandMap(0, 0, VintageTowns.Core.Layout.TownSite.Reach + VintageTowns.Core.Layout.TownSite.Around); roughMap.Build(rough);
    var chosenSite = VintageTowns.Core.Layout.TownSite.Best(roughMap, 0, 0);
    Check("a new town goes to the flat ground nearby", chosenSite is { } cs && cs.x >= 40);
    var nothing = new LandMap(0, 0, 128); nothing.Build(new TestLand());
    Check("with no land loaded no site is picked", VintageTowns.Core.Layout.TownSite.Best(nothing, 0, 0) == null);
    var groves = new TestLand();
    for (int x = -200; x <= 200; x++) for (int z = -200; z <= 200; z++) { groves.Set(x, z, 100); if (x > 110 && x < 160) groves.SetCover(x, z, Cover.Tree); }
    var groveMap = new LandMap(0, 0, 192); groveMap.Build(groves);
    var woodSite = VintageTowns.Core.Layout.TownSite.Best(groveMap, 0, 0);
    Check("on open ground a new town sits where trees are in reach", woodSite is { } ws && ws.x >= 16 && ws.x <= 80);
Check("goods in use: flint, stone and reed tops are kept", GoodsInUse.HasUse("flint", false) && GoodsInUse.HasUse("stone-bauxite", false) && GoodsInUse.HasUse("cattailtops", false));
Check("goods in use: flowers are not, and feathers are kept for arrows", !GoodsInUse.HasUse("flower-woad-free", false) && GoodsInUse.HasUse("feather", false));
Check("goods in use: roots only when there is water to plant", !GoodsInUse.HasUse("cattailroot", false) && GoodsInUse.HasUse("cattailroot", true));
Check("goods in use: raw meat is kept for cooking", GoodsInUse.HasUse("redmeat-raw", false));
Check("brick walls: lime, then quicklime, then mortar, then brickwork",
    Brickwork.NextOrder(new Dictionary<string, int> { ["stone-chalk"] = 6 }, 40, true) == "lime"
    && Brickwork.NextOrder(new Dictionary<string, int> { ["lime"] = 4, ["firewood"] = 2 }, 40, true) == "quicklime"
    && Brickwork.NextOrder(new Dictionary<string, int> { ["quicklime"] = 1, ["sand-granite"] = 1 }, 40, true) == "mortar"
    && Brickwork.NextOrder(new Dictionary<string, int> { ["burnedbrick-gray"] = 8, ["mortar"] = 1 }, 40, true) == "brickwork-gray");
Check("brick walls: without a quern lime comes only from shells", Brickwork.NextOrder(new Dictionary<string, int> { ["stone-chalk"] = 6 }, 40, false) == null
    && Brickwork.NextOrder(new Dictionary<string, int> { ["seashell-scallop-latte"] = 2 }, 40, false) == "lime-shells");
Check("brick walls: every kind of order has a recipe", new[] { "lime", "lime-shells", "quicklime", "mortar", "brickwork-gray", "brickwork-red", "brickwork-fire", "brick-blue", "brick-red", "brick-fire" }.All(id => Recipes.Find(id) != null));
var openLand = new TestLand();
var openMap = new LandMap(0, 0, 70);
for (int x = -70; x <= 70; x++) for (int z = -70; z <= 70; z++) openLand.Set(x, z, 100); openMap.Build(openLand);
Check("rocky ground: a plot goes on flat ground at one block of soil a column",
    SoilPlots.Spot(openMap, 0, 0, new List<Rect>()) is { soil: SoilPlots.Side * SoilPlots.Side, level: var plotLevel } && plotLevel == openMap.At(0, 0).Height);
Check("rocky ground: flat soil counts toward founding, and enough of it", SoilPlots.SoilColumns(openMap, 0, 0, 40) >= SoilPlots.FewestSoil);
Check("bags: leather to spare makes a backpack, else flax to spare a linen sack",
    Bags.Upgrade(3, 16, 0, false) == "backpack" && Bags.Upgrade(3, 15, 32, false) == "linensack" && Bags.Upgrade(3, 15, 31, false) == null);
Check("bags: coats come first, and nobody trades a backpack for a sack", Bags.Upgrade(0, 99, 99, true) == null && Bags.Upgrade(6, 99, 99, false) == null && Bags.Upgrade(5, 0, 99, false) == null);
Check("tool racks: one on each end wall of the shed, none across the door",
    VintageTowns.Core.Building.ShedPlan.RackSpots(Facing.West).Count() == 2 && VintageTowns.Core.Building.ShedPlan.RackSpots(Facing.North).Single().wall == "south" && VintageTowns.Core.Building.ShedPlan.RackSpots(Facing.South).Single().wall == "north");
Check("tool racks: on the end walls, which the door's side decides",
    VintageTowns.Core.Building.RackPlan.Ends(new Rect(0, 0, 13, 7), Facing.South).SequenceEqual(new[] { (1, 3, "west"), (11, 3, "east") })
    && VintageTowns.Core.Building.RackPlan.Ends(new Rect(0, 0, 7, 9), Facing.East).SequenceEqual(new[] { (3, 1, "north"), (3, 7, "south") }));
Check("tool racks: a work building hangs its own tools, the longhouse what has no home",
    WorkStores.Hangs("minershut", "pickaxe-copper", _ => true) && !WorkStores.Hangs("minershut", "shovel-flint", _ => true)
    && WorkStores.Hangs("longhouse", "shovel-flint", _ => true) && !WorkStores.Hangs("longhouse", "axe-flint", _ => true)
    && WorkStores.Hangs("longhouse", "axe-flint", _ => false) && WorkStores.Hangs("shed", "axe-flint", _ => true));
Check("tool grades: flint is stone, metals rank above it, and the rest are left alone",
    ToolGrade.Stone("axe-flint") && ToolGrade.Stone("spear-generic-chert") && ToolGrade.Of("knife-generic-copper") == 1 && ToolGrade.Of("axe-felling-tinbronze") == 2
    && ToolGrade.Of("shovel-iron") == 3 && !ToolGrade.Metal("bow-crude") && !ToolGrade.Stone("bow-crude"));
Check("tool quota: one of each is not enough for two who use a shovel", Smithing.Lacking(p => p.EndsWith("-copper") && !p.Contains("head") && !p.Contains("felling") ? 1 : 0, k => k == "shovel" ? 2 : 1) == "shovel");
Check("tool quota: heads and felling axes count, and enough is enough", Smithing.Lacking(p => p == "axe-felling-copper" || p == "axehead-copper" ? 1 : p.StartsWith("axe") ? 0 : 5, k => 2) == null);
var wellSpots = VintageTowns.Core.Layout.WellPlan.Spots(new Rect(-12, -12, 25, 25), new List<Rect> { new Rect(-2, -40, 5, 80) }).ToList();
Check("well: inside the square, off the road, and not on the very middle", wellSpots.Count > 0 && wellSpots.All(s => Math.Abs(s.x) > 4 && Math.Abs(s.x) <= 10 && Math.Abs(s.z) <= 10));
var wellBlocks = VintageTowns.Core.Layout.WellPlan.Blocks().ToList();
Check("well: a ring of eight walls round the water, and nothing set where the water goes",
    wellBlocks.Count(b => b.code.StartsWith("drystonefence-")) == 8 && !wellBlocks.Any(b => b.dx == 0 && b.dz == 0 && b.dy is >= 0 and <= 3));
Check("stone walls: cobblestone is made of the rock there is most of, and only with enough",
    Masonry.RockFor(new Dictionary<string, int> { ["game:stone-granite"] = 12, ["game:stone-basalt"] = 40 }) == "basalt" && Masonry.RockFor(new Dictionary<string, int> { ["game:stone-granite"] = 7 }) == null);
Check("goods in use: a poisonous mushroom has no use and may leave a full chest", !GoodsInUse.HasUse("mushroom-deathcap-normal", false) && GoodsInUse.IsLitter("mushroom-deathcap-normal"));
Check("goods in use: a player's goods are not litter", !GoodsInUse.IsLitter("gear-rusty") && GoodsInUse.IsLitter("flower-woad-free"));

var supplyTown = new TownData { Center = new BlockCoord(1000, 110, 1000) };
SupplyLog.Record(supplyTown, 31, 31, new[] { (SupplyKind.Berries, 995, 996), (SupplyKind.Berries, 997, 996), (SupplyKind.Stones, 1000, 1000) }, 1);
SupplyLog.Record(supplyTown, 37, 31, new[] { (SupplyKind.Berries, 1200, 1000) }, 1);
Check("supplies: one note a kind in a column, with how many", supplyTown.Supplies.Count == 3 && supplyTown.Supplies.Single(n => n.Kind == SupplyKind.Berries && n.X == 995).Count == 2);
Check("supplies: the nearest within reach", SupplyLog.Nearest(supplyTown, 256, k => k == SupplyKind.Berries, 1, 1000, 1000)?.X == 995);
Check("supplies: nothing beyond reach", SupplyLog.Nearest(supplyTown, 2, k => k == SupplyKind.Berries, 1, 1000, 1000) == null);
SupplyLog.Nearest(supplyTown, 256, k => k == SupplyKind.Berries, 1, 1000, 1000)!.SkipUntil = 2;
Check("supplies: a spot that gave nothing is left till later", SupplyLog.Nearest(supplyTown, 256, k => k == SupplyKind.Berries, 1.5, 1000, 1000)?.X == 1200);
SupplyLog.Record(supplyTown, 31, 31, new[] { (SupplyKind.Berries, 995, 996) }, 2);
Check("supplies: looking again replaces the column's notes", supplyTown.Supplies.Count == 2 && supplyTown.Surveyed[SupplyLog.Key(31, 31)] == 2);

var earthView = new TownView { SiteNeedsEarth = true };
var earthLess = new TownView();
foreach (var (id, job) in new[] { ("a", Jobs.Digger), ("b", Jobs.Farmer), ("c", Jobs.Gatherer), ("d", Jobs.Woodcutter), ("e", Jobs.Builder) })
{ earthView.People.Add(new NpcData { Id = id, Job = job }); earthLess.People.Add(new NpcData { Id = id, Job = job }); }
var shelterOnly = new List<Need> { new("shelter", "Shelter", 0.8, "", "") };
Check("duties: the digger keeps digging while a floor waits on earth", Helping.Plan(earthView, shelterOnly, null, null).Duties.First(d => d.Person.Id == "a").Job == Jobs.Digger);
Check("duties: otherwise the digger helps fell for shelter", Helping.Plan(earthLess, shelterOnly, null, null).Duties.First(d => d.Person.Id == "a").Job == Jobs.Woodcutter);

{
    var needs = new List<Need> { new("shelter", "Shelter", 0.9, "", ""), new("storage", "Storage", 0.9, "", "") };
    string FarmerDoes(double days) => Helping.Plan(Town(days, new[] { "farmer", "gatherer", "gatherer" }), needs, null, null).Duties.First(d => d.Person.Id == "P0").Job;
    Check("the only farmer stays on the fields while food is short", FarmerDoes(2) == "farmer");
    Check("with food in store they can be pulled like anyone", FarmerDoes(30) == "woodcutter");
}
Check("hunters take raccoons, foxes and mouflon too", Hunting.IsPrey("raccoon-common-adult-male") && Hunting.IsPrey("fox-red-adult-female") && Hunting.IsPrey("sheep-mouflon-adult-male"));
{
    var fed = new NpcData { LastFedTotalHours = 0 };
    var trial = new NpcData { LastFedTotalHours = 0, OnTrial = true };
    var two = new TownData { Npcs = { fed, trial } };
    Check("somebody on trial needs no food and is not a mouth to feed", Needs.Hunger(trial, 240) == 0 && Needs.Hunger(fed, 240) > 1 && two.Mouths == 1);
}
{
    double Out((int x, int z) g) => Math.Sqrt(g.x * (double)g.x + g.z * (double)g.z);
    var oneSide = Hunting.Ground(0, 0, 0, 2, 0); var otherSide = Hunting.Ground(0, 0, 1, 2, 0);
    Check("hunting grounds are out of town and within reach", Enumerable.Range(0, 24).All(t => Out(Hunting.Ground(0, 0, 0, 2, t)) is >= 127 and <= 225));
    Check("two hunters make for opposite sides", Math.Abs(oneSide.x + otherSide.x) <= 1 && Math.Abs(oneSide.z + otherSide.z) <= 1);
}
{
    var hungry = new NpcData();
    int least = Hunting.EmptyGroundMeat(hungry, 4, 0, 0), again = Hunting.EmptyGroundMeat(hungry, 4, 0, 0.5);
    Check("an empty ground gives one stack a day at most", least == Hunting.EmptyGroundLeast && again == 0);
    Check("some days give nothing", Hunting.EmptyGroundMeat(hungry, 5, 0.9, 0.5) == 0 && Hunting.EmptyGroundMeat(hungry, 5, 0, 0.5) == 0);
    Check("the stack is never more than the most", Hunting.EmptyGroundMeat(hungry, 6, 0, 1) == Hunting.EmptyGroundMost);
}
{
    var store = new Dictionary<string, int> { ["stone-granite"] = 40, ["stone-andesite"] = 40, ["log-placed-oak-ud"] = 100, ["seeds-rye"] = 500 };
    Check("all rocks count together as stone", Stockpile.Over(store, "stone-chert") == 16 && Stockpile.Full(store, "stone-granite"));
    Check("there is still room for logs", !Stockpile.Full(store, "log-placed-pine-ud"));
    Check("seed and food have no limit", !Stockpile.Full(store, "seeds-rye") && !Stockpile.Full(store, "grain-rye"));
}
{
    var made = new Dictionary<string, int> { ["door-crude"] = 1, ["slantedroofing-thatch-east-free"] = 9, ["plank-oak"] = 8, ["rammed-light-plain"] = 1 };
    var parts = PartOrders.For(2, 30, 6, 4, 20, made);
    Check("a crafter makes what the building still lacks, in batches", parts["door"] == 1 && parts["roof"] == 6 && parts["ridge"] == 2 && parts["bed"] == 4 && parts["rammed"] == 3);
    Check("nothing is ordered for a finished building", PartOrders.For(0, 0, 0, 0, 0, made).Values.All(n => n == 0));
    Check("crafter is a job a player can give", Jobs.Parse("Crafter") == Jobs.Crafter);
}
{
    Check("copper is known by block and by what was seen", Mining.IsCopper("ore-poor-nativecopper-granite") && Mining.IsCopper("looseores-malachite-shale-free")
        && Mining.IsCopper("nativecopper traces") && Mining.IsCopper("malachite ore") && !Mining.IsCopper("ore-poor-cassiterite-granite") && !Mining.IsCopper("flint"));
    var ore = new BlockCoord(20, 100, 0);
    var mine = Mining.Plan(ore, 1, 0, (x, z) => 110)!;
    Check("a mine goes down a step for every block and ends beside the ore", mine.Depth == 11 && mine.Run == 11 && Mining.Feet(mine, mine.Run).Y == 100
        && Mining.Feet(mine, mine.Run).X == ore.X - 1 && Mining.Feet(mine, 1).Y == mine.Entry.Y - 1);
    var shallow = Mining.Plan(ore, 1, 0, (x, z) => 102)!;
    Check("shallow ore takes a short cutting", shallow.Depth == 3 && shallow.Run == 3 && shallow.Entry.Y == 103);
    Check("ore too deep for a mine is left", Mining.Plan(ore, 1, 0, (x, z) => 140) == null);
    Check("three high on the steps and two on the level", Mining.Cells(ore, true).Count() == 3 && Mining.Cells(ore, false).Count() == 2);
}
{
    Check("a town casts its pick first", Smithing.NextTool(_ => false) == "pickaxe");
    Check("then the hammer, counting a head already cast", Smithing.NextTool(p => p == "pickaxehead-copper") == "hammer");
    Check("with one of each nothing more is cast", Smithing.NextTool(p => p.EndsWith("-copper")) == null);
    Check("the potter fires a smith's mould on its own", Pottery.SmithLoad("toolmold-blue-raw-pickaxe").Inputs[0].Matches("game:toolmold-blue-raw-pickaxe"));
}
{
    var bare = new NpcData();
    Check("winter slows only those with no coat", Tailoring.Pace(true, bare) < 1f && Tailoring.Pace(false, bare) == 1f && Tailoring.Pace(true, new NpcData { Coat = "linen" }) == 1f);
    Check("linen is made from twine, and twine from flax", Recipes.MadeFrom(Recipes.Find("coat-linen")!).Any(r => r.Id == "linen")
        && Recipes.MadeFrom(Recipes.Find("linen")!).Any(r => r.Id == "twine"));
    Check("hides are kept for the tailor", GoodsInUse.HasUse("hide-raw-medium", false) && GoodsInUse.HasUse("leather-normal-plain", false));
}
{
    var lode = new HashSet<BlockCoord>();
    for (int i = 0; i < 9; i++) lode.Add(new BlockCoord(i, 50 + i % 2, i));
    lode.Add(new BlockCoord(20, 50, 20));
    var traced = Mining.Vein(new BlockCoord(0, 50, 0), lode.Contains);
    Check("a vein is every ore block joined to it, corners included", traced.Count == 9);
    var vein = new VeinData { Cells = traced };
    Check("a town takes a quarter of a vein", vein.Left == 2);
    vein.Taken.Add(traced[0]);
    vein.Taken.Add(traced[1]);
    vein.Taken.Add(traced[2]);
    Check("and nothing more once it has had it", vein.Left == 0);
    Check("a vein too small to give a quarter is left whole", new VeinData { Cells = traced.Take(3).ToList() }.Left == 0);
}
var thatched = new Dictionary<string, int> { ["game:thatch"] = 20 };
var roofWay = Recipes.Way(Recipes.Find("roof")!, thatched);
Check("alternatives: tule thatch makes roofing when there is no hay", roofWay.Inputs[0].Matches("game:thatch") && Recipes.Missing(roofWay, thatched).Count == 0);
Check("alternatives: hay is still used first", Recipes.Way(Recipes.Find("roof")!, new Dictionary<string, int> { ["game:hay-normal-ud"] = 2, ["game:thatch"] = 20 }).Inputs[0].Matches("game:hay-normal-ud"));
Check("alternatives: a cattail torch", Recipes.Way(Recipes.Find("torch")!, new Dictionary<string, int> { ["game:cattailtops"] = 1, ["game:stick"] = 1 }).Inputs[0].Matches("game:cattailtops"));
Check("alternatives: a stone axe", Recipes.Way(Recipes.Find("axe")!, new Dictionary<string, int> { ["game:stone-chert"] = 1, ["game:stick"] = 1 }).Output.EndsWith("axe-chert"));

var moundLand = new TestLand();
for (int x = -40; x <= 40; x++) for (int z = -40; z <= 40; z++) moundLand.Set(x, z, 100);
for (int x = 3; x <= 7; x++) for (int z = 3; z <= 7; z++) moundLand.Raise(x, z, 105, 10);
var moundMap = new LandMap(0, 0, 32); moundMap.Build(moundLand);
Check("mound: a dirt mound inside the plot is cut to the ground round it", moundMap.Mound(0, 0, 11, 11) is { Level: 100, LevelCost: 125 });
Check("mound: one running out past the plot is left alone", moundMap.Mound(0, 0, 6, 11) == null);
for (int x = 3; x <= 7; x++) moundLand.Raise(x, 5, 105, 2);
moundMap.Build(moundLand);
Check("mound: rock in the part to be cut rules it out", moundMap.Mound(0, 0, 11, 11) == null);

var stalls = new StallWatch();
bool told = false;
for (double h = 0; h < 3.9; h += 0.5) told |= stalls.Report("t", "Marek", "builder", "waiting for thatch at 1, 2, 3; helping as gatherer", h);
Check("stall: a short wait is not a stall", !told);
Check("stall: kept up for hours it is told once", stalls.Report("t", "Marek", "builder", "waiting for thatch", 4.5) && !stalls.Report("t", "Marek", "builder", "waiting for thatch", 5));
Check("stall: it is listed while it lasts and clears after a day of silence", stalls.Current("t", 6).Count() == 1 && !stalls.Current("t", 40).Any());
Check("stall: a building that does not move for a day is told", !stalls.Progress("t", "hut", "a", 0) && !stalls.Progress("t", "hut", "b", 10) && !stalls.Progress("t", "hut", "b", 30) && stalls.Progress("t", "hut", "b", 35));
Check("stall: only complaints count", StallWatch.Worth("no digging area: mark one") && !StallWatch.Worth("going to gather a low branch"));

var slope = new TestLand();
for (int x = -60; x <= 60; x++) for (int z = -60; z <= 60; z++) slope.Raise(x, z, 100 + Math.Clamp(x, 0, 12) / 2, 10);
var slopeMap = new LandMap(0, 0, 56); slopeMap.Build(slope);
Check("terrace: a gentle slope of earth is terraced", slopeMap.Terrace(0, 0, 11, 11) is { } ter && ter.Level >= 101 && ter.Level <= 103);
var sheerLand = new TestLand();
for (int x = -30; x <= 30; x++) for (int z = -30; z <= 30; z++) sheerLand.Raise(x, z, 100 + Math.Clamp(x, 0, 16) / 2, 12);
var sheerMap = new LandMap(0, 0, 24); sheerMap.Build(sheerLand);
Check("terrace: a rise of more than six is not", sheerMap.Terrace(0, 0, 17, 4) == null);
var rocky = new TestLand();
for (int x = -30; x <= 30; x++) for (int z = -30; z <= 30; z++) rocky.Raise(x, z, 100 + Math.Clamp(x, 0, 12) / 2, 1);
var rockyMap = new LandMap(0, 0, 24); rockyMap.Build(rocky);
Check("terrace: a slope of rock is left", rockyMap.Terrace(0, 0, 11, 11) == null);
var wide = new TestLand();
for (int x = -100; x <= 100; x++) for (int z = -100; z <= 100; z++) wide.Set(x, z, 100);
var wideMap = new LandMap(0, 0, 96); wideMap.Build(wide);
var bigger = LayoutPlanner.Plan(wideMap, 0, 0);
int hadLots = bigger.Lots.Count;
int more = LayoutPlanner.GrowLots(wideMap, bigger, System.Array.Empty<Rect>());
Check("growth: a town that has run out gets more lots", more > 0 && bigger.Lots.Count == hadLots + more);
Check("growth: the new lots overlap nothing", !bigger.Lots.Any(l => l.Area.Overlaps(bigger.Square) || bigger.RoadArms.Any(r => r.Overlaps(l.Area)) || bigger.Lots.Any(o => o != l && o.Area.Overlaps(l.Area))));

var river = new TestLand();
for (int x = -100; x <= 100; x++) for (int z = -100; z <= 100; z++) river.Set(x, z, 100);
for (int x = 24; x <= 31; x++) for (int z = -100; z <= 100; z++) { river.Set(x, z, 98); river.SetWater(x, z, 97, 3); }
var riverMap = new LandMap(0, 0, 96); riverMap.Build(river);
var bridged = LayoutPlanner.Plan(riverMap, 0, 0);
Check("bridge: a road carries on across narrow water", bridged.RoadArms.Any(a => a.Overlaps(new Rect(24, a.Z, 8, a.Depth)) && a.MaxX >= 35 && a.X < 24));
Check("bridge: no lot is planned in the river", !bridged.Lots.Any(l => l.Area.Overlaps(new Rect(24, -100, 8, 201))));
var farLot = bridged.Lots.FirstOrDefault(l => l.Area.X > 31);
Check("bridge: the way to a lot beyond the river crosses it", farLot != null && RoadPlan.Way(bridged, farLot).Any(c => c.x >= 24 && c.x <= 31));
var nearLot = bridged.Lots.First(l => l.Area.MaxX < 24);
Check("bridge: the way to a lot on this side does not", !RoadPlan.Way(bridged, nearLot).Any(c => c.x >= 24 && c.x <= 31));

Check("roofing: the builder thatches while there is food enough", VintageTowns.Core.Planning.Helping.KeepThatching(2.3, true));
Check("roofing: food comes first when it is short", !VintageTowns.Core.Planning.Helping.KeepThatching(1.9, true) && !VintageTowns.Core.Planning.Helping.KeepThatching(9, false));

Check("roofing: out of makings the builder goes to cut, and cuts a load before coming back", VintageTowns.Core.Planning.Helping.CutForRoof(false, 10, 196, 16) && VintageTowns.Core.Planning.Helping.CutForRoof(true, 40, 196, 16) && !VintageTowns.Core.Planning.Helping.CutForRoof(true, 64, 196, 16) && !VintageTowns.Core.Planning.Helping.CutForRoof(false, 20, 196, 16));
Check("roofing: the last few pieces need no more than they take", !VintageTowns.Core.Planning.Helping.CutForRoof(true, 8, 8, 16));

Check("stall: the pause after a failed walk is no complaint", !StallWatch.Worth("waiting to retry after a failed walk"));

Check("crops: of two that suit the soil as well, the one that feeds more is sown", VintageTowns.Core.Farming.ChooseCrop(new float[] { 80, 80, 80 }, null, -1, new[] { new VintageTowns.Core.Farming.CropOption("rye", 1, 50, 185), new VintageTowns.Core.Farming.CropOption("turnip", 1, 3, 875) }) == "turnip");
Check("fields: the last two rows of nine are kept for other crops", VintageTowns.Core.Farming.IsOtherPlot(7, 8, 9) && VintageTowns.Core.Farming.IsOtherPlot(8, 8, 9) && !VintageTowns.Core.Farming.IsOtherPlot(6, 8, 9) && VintageTowns.Core.Farming.OtherRows(4) == 0);

Check("goods in use: flax fibre is kept for later", GoodsInUse.HasUse("flaxfibers", false));

var rye = new Dictionary<string, int> { ["game:grain-rye"] = 20, ["game:grain-spelt"] = 9 };
var none9 = new Dictionary<string, int>();
var pot1 = VintageTowns.Core.Cooking.Porridge(rye, none9, new Dictionary<string, int> { ["game:fruit-cranberry"] = 12 }, 0, 8)!;
Check("cooking: a full pot takes two lots of grain and a fruit", VintageTowns.Core.Cooking.ServingsOf(pot1) == 6 && pot1.Inputs.Length == 5 && pot1.Inputs[2].Quantity == 6 && pot1.Inputs[3].Quantity == 6);
var pot2 = VintageTowns.Core.Cooking.Porridge(new Dictionary<string, int> { ["game:grain-rye"] = 9 }, none9, none9, 0, 8)!;
Check("cooking: one kind of grain fills both lots", VintageTowns.Core.Cooking.ServingsOf(pot2) == 4 && pot2.Inputs.Length == 3 && pot2.Inputs[2].Quantity == 8);
Check("cooking: no more than a serving a head is kept", VintageTowns.Core.Cooking.Porridge(rye, none9, none9, 7, 8) == null && VintageTowns.Core.Cooking.ServingsOf(VintageTowns.Core.Cooking.Porridge(rye, none9, none9, 2.5, 8)!) == 5);
{
    var honeyed = VintageTowns.Core.Cooking.Porridge(rye, none9, none9, 0, 8, 12)!;
    var thin = VintageTowns.Core.Cooking.Porridge(rye, none9, none9, 0, 8, 2)!;
    Check("honey: comb goes in the pot when there is one a serving", honeyed.Inputs.Any(i => i.Patterns[0] == "game:honeycomb")
        && thin.Inputs.All(i => i.Patterns[0] != "game:honeycomb") && VintageTowns.Core.Cooking.ServingsOf(honeyed) == 6);
    var had = new Dictionary<string, int> { ["beeswax"] = 3, ["flaxfibers"] = 1 };
    int Has(string p) => had.GetValueOrDefault(p);
    Check("lanterns: a candle first", VintageTowns.Core.Lanterns.Next(1, Has) == "candle");
    had["candle"] = 1;
    Check("lanterns: waits for plate, nails and quartz", VintageTowns.Core.Lanterns.Next(1, Has) == null);
    had["clearquartz"] = 4; had["metalplate-copper"] = 1; had["metalnailsandstrips-copper"] = 8;
    Check("lanterns: then the lantern", VintageTowns.Core.Lanterns.Next(1, Has) == "lantern-copper");
    Check("lanterns: none when every home has one", VintageTowns.Core.Lanterns.Next(0, Has) == null);
}
Check("cooking: two grains are not cooked for one serving", VintageTowns.Core.Cooking.Porridge(new Dictionary<string, int> { ["game:grain-rye"] = 3 }, none9, none9, 0, 8) == null);
Check("pottery: a cooking pot is fired before jugs", VintageTowns.Core.Pottery.Wanted(0, 0, 0).First() == "pot-blue" && VintageTowns.Core.Pottery.NextLoad(0, 4, 0, 0, true, 0, VintageTowns.Core.Cooking.PotsWanted, true)!.Inputs[0].Patterns[0] == "game:claypot-*-raw");

Check("bread: dough is baked before anything more is ground", VintageTowns.Core.Cooking.Bread(40, 8, 3, 0, 9) == (VintageTowns.Core.Cooking.BreadStep.Bake, 3) && VintageTowns.Core.Cooking.Bread(40, 8, 0, 0, 9) == (VintageTowns.Core.Cooking.BreadStep.Knead, 4));
Check("bread: grain is ground for what is short, up to four loaves", VintageTowns.Core.Cooking.Bread(40, 0, 0, 6, 9) == (VintageTowns.Core.Cooking.BreadStep.Grind, 3) && VintageTowns.Core.Cooking.Bread(40, 0, 0, 0, 9) == (VintageTowns.Core.Cooking.BreadStep.Grind, 4));
Check("bread: nothing is ground with a loaf a head in store", VintageTowns.Core.Cooking.Bread(40, 0, 0, 9, 9).step == VintageTowns.Core.Cooking.BreadStep.None && VintageTowns.Core.Cooking.Bread(1, 0, 0, 0, 9).step == VintageTowns.Core.Cooking.BreadStep.None);

{
    var land = new TestLand();
    for (int x = -60; x <= 60; x++)
        for (int z = -60; z <= 60; z++) land.Set(x, z, 100);
    var map = new VintageTowns.Core.Layout.LandMap(0, 0, 60);
    map.Build(land);
    var square = new VintageTowns.Core.Layout.Rect(-12, -12, 25, 25);
    var noYards = new Dictionary<string, IReadOnlyList<VintageTowns.Core.Layout.Rect>>
    {
        ["farm"] = Array.Empty<VintageTowns.Core.Layout.Rect>(), ["digging"] = Array.Empty<VintageTowns.Core.Layout.Rect>(), ["forestry"] = Array.Empty<VintageTowns.Core.Layout.Rect>(),
    };
    var areas = VintageTowns.Core.Layout.AreaPlanner.Plan(map, (0, 0), new[] { square }, new Dictionary<string, int>(), 8, slots: noYards);
    Check("with no yard fit for a field, fields still go on good ground by the plan", areas.Count(a => a.Job == "farm") == 3);
    // Rough ground everywhere but one small level patch well out: the town still gets somewhere to dig
    var crags = new TestLand();
    for (int x = -60; x <= 60; x++)
        for (int z = -60; z <= 60; z++) crags.Set(x, z, 100 + ((x + 60) % 3) * 8);
    for (int x = 40; x <= 47; x++)
        for (int z = -4; z <= 3; z++) crags.Set(x, z, 100);
    var cragMap = new VintageTowns.Core.Layout.LandMap(0, 0, 60);
    cragMap.Build(crags);
    var small = VintageTowns.Core.Layout.AreaPlanner.Plan(cragMap, (0, 0), new[] { square }, new Dictionary<string, int>(), 8, slots: noYards).Where(a => a.Job == "digging").ToList();
    Check("on rough land a small pit farther out is taken", small.Count == 1 && small[0].Area.Width == VintageTowns.Core.Layout.AreaPlanner.SmallDigSide);
    Check("so does a digging area, or the town has no soil to build with", areas.Count(a => a.Job == "digging") == 1 && areas.All(a => a.Job != "forestry"));
}
Check("everything a new town is given fits in its first chest, with room left for food",
    Cooking.StarterPots + Bootstrap.StarterTools.Length + Bootstrap.StarterCrops.Length + Bootstrap.SlotsForFood <= Bootstrap.FoundingSlots);
{
    var from = new BlockCoord(0, 40, 0);
    var tunnel = new HashSet<BlockCoord> { new BlockCoord(-1, 40, 0), from };
    var side = Mining.Gallery(from, 0, 1, 6, tunnel);
    Check("a blind tunnel runs straight and level from the mine", side != null && side.Count == 6 && side[5].Equals(new BlockCoord(0, 40, 6)));
    tunnel.Add(new BlockCoord(1, 40, 5));
    Check("and stops short of running alongside another", Mining.Gallery(from, 0, 1, 6, tunnel)!.Count == 3);
    Check("and is not driven back along the tunnel it leaves", Mining.Gallery(from, -1, 0, 6, tunnel) == null);
}
{
    var q = new QuarryData { MinX = 0, MinZ = 0, Size = 10, Top = 100, Depth = 8 };
    Check("a quarry is left a stair, one step down at a time",
        Enumerable.Range(0, 10).All(z => Quarrying.Floor(q, 0, z) == 100 - Math.Min(z, 8)));
    Check("and is dug to its depth everywhere else", Quarrying.Floor(q, 1, 0) == 92 && Quarrying.Floor(q, 9, 9) == 92);
    Check("a small town marks out the small quarry", Quarrying.SizeFor(9) == 10 && Quarrying.SizeFor(20) == 20);
    Check("a town keeps the rock it quarries, to a limit", GoodsInUse.HasUse("rock-granite", false) && Stockpile.Kind("rock-granite") == "rock-");
}
{
    var mine = new MineData { Entry = new BlockCoord(0, 100, 0), Dx = 1, Dz = 0, Depth = 40, Run = 43, Shaft = true };
    Check("a shaft goes straight down a block in from its mouth", Enumerable.Range(1, 40).All(i => Mining.Feet(mine, i).Equals(new BlockCoord(1, 100 - i, 0))));
    Check("with one block to a rung", Mining.CellsAt(mine, 12, Mining.Feet(mine, 12), true).Count() == 1 && Mining.Rung(mine, 40) && !Mining.Rung(mine, 41));
    Check("and a level running on from its foot", Mining.Feet(mine, 43).Equals(new BlockCoord(4, 60, 0)));
    Check("whose ladders hang on the side of the mouth", Mining.Behind(mine, Mining.Feet(mine, 5)).X == 0 && Mining.LadderSide(mine) == 3);
    var ore = new BlockCoord(50, 60, 50);
    var found = Mining.Shafts(ore, (x, z) => 110).ToList();
    Check("a shaft can be sunk to ore far under the land", found.Count > 0 && found.All(m =>
    {
        var end = Mining.Feet(m, m.Run);
        return m.Depth == 51 && end.Y == 60 && Math.Abs(end.X - ore.X) + Math.Abs(end.Z - ore.Z) == 1;
    }));
    Check("a faint reading is only a trace", Prospecting.Level(0.01) == 0 && Prospecting.Level(0.3) > 1);
    var toOre = Mining.ToOre(new BlockCoord(0, 90, 0), new BlockCoord(3, 90, 2));
    Check("a side tunnel stops beside its ore", toOre.Count == 4 && toOre[^1].Equals(new BlockCoord(3, 90, 1)));
}
{
    var bottom = new BlockCoord(10, 3, 10);
    Check("a shaft reaches ore at the bottom of the world", Mining.Shafts(bottom, (x, z) => 110).Any(m => m.Depth == 108));
    var stair = new HashSet<BlockCoord> { new BlockCoord(0, 40, 0), new BlockCoord(1, 39, 4) };
    Check("a dead end stops short of stairs a step below it", Mining.Gallery(new BlockCoord(0, 40, 0), 0, 1, 6, stair)!.Count == 2);
    Check("a deeper mine has more dead ends", Mining.DeadEndsFor(8) == 4 && Mining.DeadEndsFor(64) == 8);
}
{
    var danger = new BlockCoord(0, 100, 0);
    var far = VintageTowns.Core.Walking.Pathfinder.Shy(danger, new BlockCoord(40, 100, 0));
    Check("a walk keeps well clear of where its walker was frightened", far.Contains(new BlockCoord(20, 100, 0)) && !far.Contains(new BlockCoord(21, 100, 0)));
    var near = VintageTowns.Core.Walking.Pathfinder.Shy(danger, new BlockCoord(10, 100, 0));
    Check("but never shuts them in where they stand", !near.Contains(new BlockCoord(10, 100, 0)) && near.Contains(new BlockCoord(9, 100, 0)));
}
{
    var far = new ShaftLand(200, 200, 60);
    var down = VintageTowns.Core.Walking.Pathfinder.Find(far, new BlockCoord(30, 0, 200), new BlockCoord(200, -60, 200));
    Check("a long walk ends down a deep ladder shaft", down.Found);
    Check("and the way back up is found", VintageTowns.Core.Walking.Pathfinder.Find(far, new BlockCoord(200, -60, 200), new BlockCoord(30, 0, 200)).Found);
}
{
    var short_ = new Grid();
    short_.Fill(0, -1, 0, 8, -1, 8, VintageTowns.Core.Walking.Cell.Solid);
    for (int y = 0; y <= 6; y++) short_.Set(3, y, 4, VintageTowns.Core.Walking.Cell.Solid);
    for (int y = 1; y <= 6; y++) short_.Set(4, y, 4, VintageTowns.Core.Walking.Cell.Ladder);
    var up = VintageTowns.Core.Walking.Pathfinder.Find(short_, new BlockCoord(1, 0, 1), new BlockCoord(3, 7, 4));
    Check("a ladder that starts at head height can still be climbed", up.Found);
}
{
    var again = new StallWatch();
    bool said = false; int nth = 0;
    for (int i = 1; i <= 12 && !said; i++) { said = again.Repeating("a", "could not hang a ladder", i * 3); nth = i; }
    Check("the same failure over and over is said", said && nth == StallWatch.Tries);
    Check("and only once while it goes on", !again.Repeating("a", "could not hang a ladder", 40));
    bool slow = false;
    for (int i = 0; i < 20; i++) slow |= again.Repeating("b", "cannot walk to 1, 2, 3", i * 200);
    Check("failures far apart are not one loop", !slow);
}
{
    // Solid ground with a pit in it: one wide, six deep
    DigGrid Pit(bool soft)
    {
        var g = new DigGrid { Soft = soft };
        g.Fill(-12, -8, -12, 12, -1, 12, VintageTowns.Core.Walking.Cell.Solid);
        for (int y = -6; y <= -1; y++) g.Set(0, y, 0, VintageTowns.Core.Walking.Cell.Air);
        return g;
    }
    var bottom = new BlockCoord(0, -6, 0);
    var home = new BlockCoord(8, 0, 8);
    bool Home(VintageTowns.Core.Walking.IWalkWorld w, BlockCoord c) => VintageTowns.Core.Walking.Pathfinder.Find(w, c, home).Found;
    var soft = Pit(true);
    var dug = VintageTowns.Core.Walking.WayOut.Plan(soft, bottom, 0, c => Home(soft, c), 0);
    Check("someone in a pit in soft ground digs a stair out", dug != null && dug.Count > 0 && dug.Sum(s => s.Dig.Count) > 0 && dug.All(s => s.Place == null) && dug[^1].Pos.Y == 0);
    var hard = Pit(false);
    Check("where nothing can be dug and there is nothing to build with, there is no way out", VintageTowns.Core.Walking.WayOut.Plan(hard, bottom, 0, c => Home(hard, c), 0) == null);
    var built = VintageTowns.Core.Walking.WayOut.Plan(hard, bottom, 20, c => Home(hard, c), 0);
    Check("with blocks they build their way out", built != null && built.Any(s => s.Place != null) && built.All(s => s.Dig.Count == 0) && built[^1].Pos.Y == 0);
    var deep = new DigGrid { Soft = true };
    deep.Fill(-20, -30, -20, 20, -1, 20, VintageTowns.Core.Walking.Cell.Solid);
    for (int y = -26; y <= -1; y++) deep.Set(0, y, 0, VintageTowns.Core.Walking.Cell.Air);
    var long_ = VintageTowns.Core.Walking.WayOut.Plan(deep, new BlockCoord(0, -26, 0), 0, c => Home(deep, c), 0);
    Check("a way out is found from twenty six down", long_ != null && long_[^1].Pos.Y == 0);
    Check("two blocks are not enough for a pit that deep", VintageTowns.Core.Walking.WayOut.Plan(hard, bottom, 2, c => Home(hard, c), 0) == null);
}
{
    var places = Spoil.CratePlaces(new SpoilYard { MinX = 100, MinZ = 200, Y = 10 }).ToList();
    Check("a spoil yard has two rows of crate places with a way between", places.Count == 18 && places.All(c => c.Y == 11 && c.Z is 200 or 202));
    Check("what is dug is kept", Spoil.Dug("soil-low-none") && Spoil.Dug("stone-granite") && Spoil.Dug("gravel-chalk") && !Spoil.Dug("flower-daisy"));
    Check("and only whole blocks are crated", Spoil.Block("rock-granite") && !Spoil.Block("stone-granite"));
}
{
    var oak = Recipes.Find("crate-oak")!;
    Check("a crate takes sixteen planks and a saw", oak.Inputs[0].Quantity == 16 && oak.Tool == "saw" && oak.Type == "wood-oak" && Recipes.Find("crate-aged") == null);
}
{
    Check("clay is taken only from ground no lower than what is round it", Pottery.Diggable(10, 10, 10, 9, 10) && !Pottery.Diggable(10, 10, 11, 10, 10));
}
{
    var had = new Dictionary<string, int>();
    Func<string, int> count = p => had.GetValueOrDefault(p);
    foreach (var cast in Smithing.Kinds) had[cast + "-copper"] = 1;
    Check("after the tools comes the prospecting pick", Smithing.NextCast(count)?.Kind == "prospectingpick");
    had["prospectingpick-copper"] = 1;
    Check("then ingots, before there is an anvil", Smithing.NextCast(count)?.Kind == "ingot");
    had["ingot-copper"] = Smithing.IngotsFirst;
    Check("then the anvil, which takes nine ingots' metal", Smithing.NextCast(count)?.Kind == "anvil" && Smithing.NuggetsFor("anvil") == 9 * Smithing.Nuggets);
    had["anvil-copper"] = 1; had["ingot-copper"] = Smithing.IngotsKept;
    Check("and with an anvil, weapons and armour plates", Smithing.NextCast(count)?.Kind == "blade-falx");
    had["blade-falx-copper"] = Smithing.FalxKept; had["metallamellae-copper"] = Smithing.LamellaeKept;
    Check("until nothing is wanted", Smithing.NextCast(count) == null);
    Check("there are recipes for the new moulds and wares", new[] { "bowl-blue", "crock-red", "can-fire", "lamp-blue", "ingotmold-red", "mould-anvil-fire", "mould-blade-falx-blue" }.All(id => Recipes.Find(id) != null));
}
{
    Check("fat comes with the meat", Hunting.FatWith(0) == 0 && Hunting.FatWith(2) == 1 && Hunting.FatWith(8) == 2);
    var render = Cooking.Render(6, 0);
    Check("up to four pieces of fat are rendered at a time", render != null && render.Inputs.Length == 2 && render.Inputs[1].Quantity == 4);
    Check("no fat is rendered once there is enough", Cooking.Render(6, Cooking.RenderedKept) == null && Cooking.Render(0, 0) == null);
    Check("fat is held back for the pot", Cooking.KeptForCooking("fat") && Cooking.KeptForCooking("fat-rendered"));
    Check("there are recipes for filled lamps", new[] { "lit-lamp-blue", "lit-lamp-fire", "lit-lamp-earthyorange" }.All(id => Recipes.Find(id) != null));
}
{
    var had = new Dictionary<string, int>();
    Func<string, int> count = p => had.GetValueOrDefault(p);
    Check("the saw is the anvil's first work", Smithing.NextWork(count, 2, false)?.Product == "sawblade-copper");
    had["saw-copper"] = 1;
    Check("then a spear for each hunter", Smithing.NextWork(count, 2, false)?.Product == "spearhead-copper");
    had["spear-generic-copper"] = 2;
    Check("then arrowheads by the nine, where there are bows", Smithing.NextWork(count, 2, true) is { Product: "arrowhead-copper", Yield: 9 });
    foreach (var tool in new[] { "knife-generic-copper", "scythe-copper", "shears-copper", "chisel-copper", "cleaver-copper", "tongsmetal-standard-copper" }) had[tool] = 1;
    had["metalnailsandstrips-copper"] = Smithing.NailsKept;
    Check("armour metal waits for spare ingots", Smithing.NextWork(count, 2, false) == null);
    had["ingot-copper"] = Smithing.IngotsKept;
    Check("and then chain, two ingots a length", Smithing.NextWork(count, 2, false) is { Product: "metalchain-copper", Ingots: 2 });
    Check("armour takes the edge off a hurt", Armour.Factor(Array.Empty<string>()) == 1f && Armour.Factor(new[] { "armor-body-lamellar-copper" }) == 0.75f
        && Armour.Factor(new[] { "armor-head-plate-copper", "armor-body-lamellar-copper" }) < 0.65f);
    Check("hunters and explorers wear it", Armour.Wears(Jobs.Hunter) && Armour.Wears(Jobs.Scout) && !Armour.Wears(Jobs.Farmer));
    Check("there are recipes for the anvil's work", new[] { "copper-saw", "copper-spear", "copper-arrow", "lamellar-body", "plate-head", "pelt-small" }.All(id => Recipes.Find(id) != null));
}
{
    var bed = new VeinData { Cells = Enumerable.Range(0, 20).Select(i => new BlockCoord(i, 60, 0)).ToList() };
    Check("of a clay deposit the town has a quarter", bed.Left == 5);
    bed.Taken.AddRange(bed.Cells.Take(5));
    Check("and no more once it has had it", bed.Left == 0);
}
{
    Dictionary<string, int> Stock(params (string, int)[] items) => items.ToDictionary(i => i.Item1, i => i.Item2);
    var empty = new Tanning.Barrel("", 0, "", false);
    var hides = Stock(("hide-raw-small", 7), ("lime", 16), ("woodbucket", 1), ("log-placed-oak-ud", 3));
    var lime = Tanning.At(Tanning.Lime, empty, hides);
    Check("an empty lime barrel is filled with lime water", lime is { Kind: Tanning.Kind.Work, Liquid: "limewater", Litres: 10, ReagentCount: 10, Seal: false });
    var soak = Tanning.At(Tanning.Lime, new Tanning.Barrel("limewater", 10, "", false), hides);
    Check("ten litres soak five small hides", soak is { Solid: "hide-raw-small", SolidCount: 5, Seal: true });
    Check("a sealed barrel is left alone", Tanning.At(Tanning.Lime, new Tanning.Barrel("limewater", 10, "hide-raw-small", true), hides) == null);
    Check("soaked hides are taken out", Tanning.At(Tanning.Lime, new Tanning.Barrel("limewater", 0, "hide-soaked-small", false), hides)?.Kind == Tanning.Kind.TakeOut);
    var weak = Tanning.At(Tanning.Weak, empty, hides);
    Check("weak tannin is water and an oak log, sealed", weak is { Liquid: "water", Litres: 10, Solid: "log-placed-oak-ud", Seal: true });
    Check("strong tannin is a second log in weak tannin", Tanning.At(Tanning.Strong, new Tanning.Barrel("weaktannin", 10, "", false), hides) is { Solid: "log-placed-oak-ud", Litres: 0, Seal: true });
    Check("no tannin without oak or acacia", Tanning.At(Tanning.Weak, empty, Stock(("hide-raw-small", 2), ("log-placed-pine-ud", 9), ("woodbucket", 1))) == null);
    Check("no water without a bucket or four jugs", Tanning.At(Tanning.Weak, empty, Stock(("hide-raw-small", 2), ("log-placed-oak-ud", 1), ("jug-blue-fired", 3))) == null);
    Check("four jugs carry it", Tanning.At(Tanning.Weak, empty, Stock(("hide-raw-small", 2), ("log-placed-oak-ud", 1), ("jug-blue-fired", 4))) != null);
    var prepared = Stock(("hide-prepared-small", 2));
    Check("strong tannin takes prepared hides", Tanning.At(Tanning.Strong, new Tanning.Barrel("strongtannin", 10, "", false), prepared) is { SolidCount: 2, Seal: true });
    var all = new Dictionary<int, Tanning.Barrel> { [0] = empty, [1] = empty, [2] = empty };
    var stones = Stock(("hide-raw-small", 4), ("stone-limestone", 30), ("woodbucket", 1));
    Check("limestone is ground for lime when there is none", Tanning.Next(all, stones, true) is { Kind: Tanning.Kind.Grind, Reagent: "stone-limestone", ReagentCount: 10 });
    Check("and not without a quern", Tanning.Next(all, stones, false) == null);
    Check("nothing is made for a town with no hides", Tanning.Next(all, Stock(("lime", 9), ("log-placed-oak-ud", 9), ("woodbucket", 1)), true) == null);
}
{
    // The game's saving cannot write a bare place as a lookup's value: it would stop every town from being saved
    var bare = typeof(TownData).Assembly.GetTypes().Where(y => y.GetCustomAttribute<ProtoContractAttribute>() != null)
        .SelectMany(y => y.GetProperties().Where(p => p.GetCustomAttribute<ProtoMemberAttribute>() != null && p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(Dictionary<,>)
            && p.PropertyType.GetGenericArguments()[1] is { IsValueType: true, IsPrimitive: false, IsEnum: false }).Select(p => y.Name + "." + p.Name)).ToList();
    Check("no saved lookup holds bare places: " + string.Join(", ", bare), bare.Count == 0);
}
{
    Check("a scout notes loose limestone, chalk and marble for lime", new[] { "loosestones-limestone-free", "looseboulders-chalk-free", "loosestones-whitemarble-free" }.All(p => Exploration.ScoutNotes(p) == Exploration.LimeStone));
    Check("and not loose granite", Exploration.ScoutNotes("loosestones-granite-free") == null);
    Check("a scout notes shells, borax, oak, acacia and tule", Exploration.ScoutNotes("seashell-scallop-grey") == Exploration.Shells
        && Exploration.ScoutNotes("looseores-borax-chalk-free") == Exploration.Borax && Exploration.ScoutNotes("log-grown-oak-ud") == Exploration.Oak
        && Exploration.ScoutNotes("log-grown-acacia-ud") == Exploration.Acacia && Exploration.ScoutNotes("tallplant-tule-land-normal-free") == "tule");
    var short_ = new Dictionary<string, int> { ["hide-raw-small"] = 3 };
    Check("with hides and nothing to soak them in, a gatherer goes out for it", Tanning.Errands(Jobs.Gatherer, short_).Contains(Exploration.LimeStone));
    Check("and a woodcutter for oak", Tanning.Errands(Jobs.Woodcutter, short_).Contains(Exploration.Oak));
    Check("but not with limestone and oak logs in store", Tanning.Errands(Jobs.Gatherer, new Dictionary<string, int> { ["hide-raw-small"] = 3, ["stone-limestone"] = 4 }).Length == 0
        && Tanning.Errands(Jobs.Woodcutter, new Dictionary<string, int> { ["hide-raw-small"] = 3, ["log-placed-oak-ud"] = 1 }).Length == 0);
    var finds = new List<TownFind>();
    Exploration.Learn(finds, new TownFind { Kind = Exploration.Oak, Pos = new BlockCoord(0, 60, 0), Count = 9 });
    Check("a wood of oaks is noted once, not every few steps", !Exploration.Learn(finds, new TownFind { Kind = Exploration.Oak, Pos = new BlockCoord(100, 60, 0), Count = 4 }) && finds.Count == 1);
}
Console.WriteLine("-- founding survey --");
{
    var known = new List<TownFind>();
    var centre = new BlockCoord(0, 100, 0);
    foreach (var x in new[] { 400, 320, 40, 480, 200, 120, 80, 440 })
        Exploration.LearnSurveyed(known, new TownFind { Kind = "clay", Pos = new BlockCoord(x, 100, 0), Count = 1 }, centre);
    Check("survey: only the nearest few places of a kind are kept", known.Count == Exploration.SurveyPerKind && known.Max(k => k.Pos.X) == 400 && known.Min(k => k.Pos.X) == 40);
    Exploration.LearnSurveyed(known, new TownFind { Kind = "reeds", Pos = new BlockCoord(480, 100, 0), Count = 1 }, centre);
    Check("survey: each kind has its own few", known.Count(k => k.Kind == "reeds") == 1);
}
Console.WriteLine("-- guards --");
{
    Check("guards: none in a small town, one at eight, then one for every six more",
        Guarding.Wanted(7) == 0 && Guarding.Wanted(8) == 1 && Guarding.Wanted(13) == 1 && Guarding.Wanted(14) == 2 && Guarding.Wanted(20) == 3);
    Check("guards: one takes a lone creature, two take three", Guarding.CanTake(1, 1) && !Guarding.CanTake(1, 2) && Guarding.CanTake(2, 3) && !Guarding.CanTake(2, 4) && !Guarding.CanTake(0, 1));
    Check("guards: two or more take turns on watch, a lone one sleeps",
        Guarding.OnWatch(new[] { "a" }, 3) == null && Guarding.OnWatch(new[] { "b", "a" }, 0) == "a" && Guarding.OnWatch(new[] { "b", "a" }, 1) == "b");
    Check("guards: a night runs from dawn to dawn", Guarding.Night(3.9) == 3 && Guarding.Night(4.1) == 3 && Guarding.Night(4.3) == 4);

    var watched = new TownData { Center = new BlockCoord(0, 100, 0) };
    watched.Threats.Add(new TownFind { Kind = "bear", Pos = new BlockCoord(30, 100, 0), Count = 1, Day = 5 });
    watched.Threats.Add(new TownFind { Kind = "wolf", Pos = new BlockCoord(60, 100, 0), Count = 1, Day = 5 });
    watched.Threats.Add(new TownFind { Kind = "wolf", Pos = new BlockCoord(400, 100, 0), Count = 1, Day = 5 });
    Check("guards: one goes after the lone wolf, not the nearer bear", Guarding.Danger(watched, 6, 1, _ => false)?.Pos.X == 60);
    Check("guards: two go after the bear", Guarding.Danger(watched, 6, 2, _ => false)?.Kind == "bear");
    Check("guards: nothing too far off or long gone", Guarding.Danger(watched, 6, 1, f => f.Pos.X == 60) == null && Guarding.Danger(watched, 40, 2, _ => false) == null);
    Check("guards: a town of nine keeps one", Adviser.JobChanges(Town(30, new[] { "", "", "", "", "", "", "", "", "" })).Count(c => c.Job == Jobs.Guard) == 1);
    Check("guards: a town of eight keeps none yet but its essentials", Adviser.JobChanges(Town(30, new[] { "", "", "", "", "", "", "", "" })).All(c => c.Job != Jobs.Guard));
}
Console.WriteLine("-- going down --");
{
    var hurt = new NpcData();
    Wounds.Fall(hurt, 100);
    Check("wounds: down, with two hours", Wounds.IsDown(hurt) && !Wounds.Lost(hurt, 101.9) && Wounds.Lost(hurt, 102));
    Check("wounds: the time left is said", Wounds.State(hurt, 100.5, 4) == "badly hurt, 1h 30m left");
    Wounds.Hit(hurt);
    Check("wounds: a further hit leaves less time", Wounds.Lost(hurt, 101.75) && !Wounds.Lost(hurt, 101.7));
    Wounds.Tend(hurt, 4);
    Check("wounds: once tended, abed for three days", !Wounds.IsDown(hurt) && !Wounds.Lost(hurt, 200) && Wounds.Recovering(hurt, 6.9) && !Wounds.Recovering(hurt, 7) && Wounds.Laid(hurt, 5));
}
Console.WriteLine("-- metals and bronze --");
{
    Check("metals: ores, loose pieces, nuggets and notes are all told apart",
        Metals.Of("ore-rich-cassiterite-granite") == "tin" && Metals.Of("looseores-sphalerite-chalk-free") == "zinc" && Metals.Of("nugget-nativegold") == "gold"
        && Metals.Of("ore-medium-quartz_nativesilver-andesite") == "silver" && Metals.Of("ore-poor-galena-limestone") == "lead"
        && Metals.Of("bismuthinite traces") == "bismuth" && Metals.Of("malachite ore") == "copper" && Metals.Of("ore-lignite-shale") == null && Metals.Of("nativecopper reading") == null);
    Check("metals: gold and silver break out of their stone", Metals.NuggetOf("quartz_nativegold") == "nativegold" && Metals.NuggetOf("galena_nativesilver") == "nativesilver" && Metals.NuggetOf("cassiterite") == "cassiterite");
    Check("metals: a town that has seen no tin goes after copper only", Metals.Sought(_ => false, _ => 0).SequenceEqual(new[] { "copper" }));
    Check("metals: having seen tin it goes after that too", Metals.Sought(m => m == "tin", _ => 0).SequenceEqual(new[] { "copper", "tin" }));
    Check("metals: and stops once it has enough", Metals.Sought(m => m == "tin", m => m == "tin" ? 12 : 0).SequenceEqual(new[] { "copper" }));
    Check("metals: zinc is only worth it with bismuth", Metals.Sought(m => m == "zinc", _ => 0).Count == 1 && Metals.Sought(m => m is "zinc" or "bismuth", _ => 0).Count == 3);
    var melt = Smithing.Melt("tinbronze", Smithing.NuggetsFor("pickaxe"));
    Check("bronze: a tool's melt is eighteen copper to two tin", melt.SequenceEqual(new[] { ("copper", 18), ("tin", 2) }));
    Check("bronze: every alloy's parts make one head", Metals.Alloys.All(a => a.Parts.Sum(p => p.Nuggets) == Smithing.Nuggets));
    var had = new Dictionary<string, int> { ["prospectingpick-copper"] = 1, ["anvil-copper"] = 1 };
    foreach (var kind in Smithing.Kinds) had[kind + "-copper"] = 1;
    Func<string, int> count = p => had.GetValueOrDefault(p);
    Check("bronze: no tin, so copper ingots", Smithing.NextCast(count, m => m == "copper" ? 100 : 0) == new Smithing.Cast("ingot"));
    Check("bronze: with tin, the pick again in bronze", Smithing.NextCast(count, m => 100) == new Smithing.Cast("pickaxe", "tinbronze"));
    foreach (var kind in Smithing.Kinds) had[kind + "-tinbronze"] = 1;
    had["blade-falx-tinbronze"] = Smithing.FalxKept;
    Check("bronze: then ingots to work", Smithing.NextCast(count, m => 100) == new Smithing.Cast("ingot", "tinbronze"));
    had["ingot-tinbronze"] = 1;
    Check("bronze: worked into a saw first", Smithing.NextWork(count, 1, false, "tinbronze") is { Product: "sawblade-tinbronze", Metal: "tinbronze" });
    Check("bronze: a bronze saw stands for a copper one", Smithing.NextWork(p => p == "saw-tinbronze" ? 1 : 0, 0, false)?.Product != "sawblade-copper");
    Check("bronze: hafted as copper is", Recipes.Find("tinbronze-pickaxe") is { } pick && pick.Output == "item:game:pickaxe-tinbronze" && pick.Inputs[0].Matches("game:pickaxehead-tinbronze")
        && Recipes.Find("blackbronze-spear") != null && Recipes.Find("bismuthbronze-axe")!.Output == "item:game:axe-felling-bismuthbronze");
    Check("bronze: no wrenches or crowbars are made", !Enumerable.Range(0, 1).Any(_ => Smithing.NextWork(p => p is "wrench-copper" or "crowbar-copper" ? 0 : 99, 0, false) != null));
    var ores = new Dictionary<string, int> { ["ore-rich-nativecopper-granite"] = 128 };
    Check("metals: plenty of copper leaves room for tin", Stockpile.Full(ores, "ore-rich-nativecopper-granite") && !Stockpile.Full(ores, "ore-rich-cassiterite-granite"));
}
Console.WriteLine("-- bees --");
{
    Check("bees: the only full skep is never harvested", Bees.Next(1, 1, 0, 2, false, true, true, 20, true) != Bees.Task.Harvest);
    Check("bees: with another left, a ripe one is", Bees.Next(2, 1, 1, 0, false, true, true, 20, true) == Bees.Task.Harvest);
    Check("bees: none yet and a skep to hand: to the wild hive", Bees.Next(0, 0, 0, 3, false, true, true, 0, true) == Bees.Task.GoToWildHive);
    Check("bees: no skep or no wild bees, nothing to do", Bees.Next(0, 0, 0, 3, false, false, true, 0, true) == Bees.Task.None
        && Bees.Next(0, 0, 0, 3, false, true, false, 0, true) == Bees.Task.None);
    Check("bees: a colony carried home is set down first", Bees.Next(0, 0, 0, 3, true, true, true, 0, true) == Bees.Task.SetColony);
    Check("bees: then flowers, while there are some to be had", Bees.Next(1, 0, 0, 2, false, true, false, 3, true) == Bees.Task.PlantFlower
        && Bees.Next(1, 0, 0, 2, false, true, false, 3, false) == Bees.Task.SetEmpty);
    Check("bees: then empty skeps beside it", Bees.Next(1, 0, 0, 2, false, true, false, Bees.FlowersWanted, true) == Bees.Task.SetEmpty);
    Check("bees: enough flowers for the third skep to fill", Bees.FlowersWanted == 10 && Bees.FlowersFor(1) == 7);
    Check("bees: scouts note flowers and wild hives", Exploration.ScoutNotes("flower-wilddaisy-free") == "flowers" && Exploration.ScoutNotes("wildbeehive-medium") == "wild bees");
}
// ---- plots for work buildings (decision 615) ----
{
    var open = new TestLand();
    for (int x = -40; x <= 40; x++) for (int z = -40; z <= 40; z++) open.Set(x, z, 100);
    var land = new LandMap(0, 0, 40); land.Build(open);
    var road = new Rect(-40, -2, 81, 5);
    var taken = new List<Rect> { road, new Rect(10, 8, 9, 9) };
    var farm = WorkPlots.Find(land, VintageTowns.Core.Building.Design.Farmhouse, (14, 12), (0, 0), taken, (x, z) => road.Contains(x, z));
    Check("work plot: found beside its work, clear of what is there", farm != null && farm.Yard is { } y && !taken.Any(t => t.Overlaps(farm.Building, 2) || t.Overlaps(y, 2))
        && !farm.Building.Overlaps(y) && System.Math.Abs(farm.Building.MidX - 14) < 25 && System.Math.Abs(farm.Building.MidZ - 12) < 25);
    Check("work plot: a yard only where the design has one", WorkPlots.Find(land, VintageTowns.Core.Building.Design.Guardhouse, (0, 14), (0, 0), taken, (x, z) => road.Contains(x, z)) is { Yard: null });
    for (int x = -40; x <= 40; x++) for (int z = -40; z <= 40; z++) open.SetWater(x, z, 100, 1);
    var drowned = new LandMap(0, 0, 40); drowned.Build(open);
    Check("work plot: none on water", WorkPlots.Find(drowned, VintageTowns.Core.Building.Design.Smithy, (0, 14), (0, 0), taken, (x, z) => road.Contains(x, z)) == null);
}
// ---- beds in work houses (decision 615) ----
{
    var lodge = new TownData();
    lodge.Built.Add(new BuildSiteData { Building = "longhouse", Area = new RectData { X = 0, Z = 0, Width = 7, Depth = 13 } });
    lodge.Built.Add(new BuildSiteData { Building = "farmhouse", Area = new RectData { X = 20, Z = 0, Width = 11, Depth = 7 } });
    BlockCoord common = new(1, 100, 1), farm = new(21, 100, 1);
    lodge.Beds.Add(common); lodge.Beds.Add(farm);
    var smith = new NpcData { Name = "s", Job = "smith", Bed = farm, HasBed = true };
    var farmer = new NpcData { Name = "f", Job = "farmer", Bed = common, HasBed = true };
    lodge.Npcs.Add(smith); lodge.Npcs.Add(farmer);
    TownRegistry.AssignBeds(lodge);
    Check("beds: the farmer takes the farmhouse bed, the borrower moves", farmer.Bed.Equals(farm) && smith.HasBed && smith.Bed.Equals(common));
    lodge.Npcs.Remove(farmer);
    smith.HasBed = false;
    TownRegistry.AssignBeds(lodge);
    Check("beds: others still use the longhouse before a work house", smith.Bed.Equals(common));
}
// ---- the smithy's covered yard (decision 615) ----
{
    var smithy = VintageTowns.Core.Building.Design.Smithy;
    var plain = smithy with { Covered = false };
    var yard = new Rect(0, 0, smithy.Yard, smithy.Yard);
    Check("covered yard: the posts and roof are counted in the parts", smithy.WallBlocks - plain.WallBlocks == VintageTowns.Core.Building.WallPlan.Posts(yard).Count()
        && smithy.Slopes + smithy.Ridges - plain.Slopes - plain.Ridges == VintageTowns.Core.Building.RoofPlan.Roof(yard, Facing.South).Count());
}
// ---- work building stores (decision 615) ----
Check("work stores: each kind of goods has its building", VintageTowns.Core.WorkStores.BuildingFor("seeds-flax") == "farmhouse" && VintageTowns.Core.WorkStores.BuildingFor("pickaxe-copper") == "minershut"
    && VintageTowns.Core.WorkStores.BuildingFor("spear-generic-flint") == "guardhouse" && VintageTowns.Core.WorkStores.BuildingFor("ingot-copper") == "smithy" && VintageTowns.Core.WorkStores.BuildingFor("vegetable-turnip") == "");
// ---- one kind of goods to a shed chest (decision 417) ----
Check("shed sort: goods are told apart by kind", VintageTowns.Core.GoodsKind.Of("seeds-flax") == "seeds" && VintageTowns.Core.GoodsKind.Of("vegetable-turnip") == "food"
    && VintageTowns.Core.GoodsKind.Of("plank-oak") == "building" && VintageTowns.Core.GoodsKind.Of("storagevessel-red-fired") == "clay" && VintageTowns.Core.GoodsKind.Of("axe-flint", true) == "tools");
Check("shed sort: a label's word gives a chest its kind", VintageTowns.Core.GoodsKind.Labelled("Food store") == "food" && VintageTowns.Core.GoodsKind.Labelled("Mine") == "");
{
    var sortSlots = new List<VintageTowns.Core.ChestSlot> { new(0, 0, "bread", 2, 8), new(0, 1, "bread2", 2, 8), new(0, 2, "plank", 5, 32), new(1, 0, "plank", 3, 32), new(1, 1, "", 0, 0) };
    var chestKinds = new Dictionary<int, string> { [0] = "food", [1] = "building" };
    string KindOfCode(string c) => c.StartsWith("bread") ? "food" : "building";
    var sorted = VintageTowns.Core.ChestTidy.Plan(sortSlots, chestKinds, KindOfCode);
    Check("shed sort: a stray plank leaves the food chest", sorted.Any(m => m.From == 2) && sorted.All(m => m.To >= 3));
}
// ---- favourite foods (decision 625) ----
Check("tastes: a person likes the same three things every time", VintageTowns.Core.Tastes.Of("a1").Distinct().Count() == 3 && VintageTowns.Core.Tastes.Of("a1").SequenceEqual(VintageTowns.Core.Tastes.Of("a1")));
Check("tastes: each favourite in a dish adds to it", VintageTowns.Core.Tastes.Bonus(new[] { "spelt", "turnip", "honey" }, new[] { "grain-spelt", "grain-spelt", "vegetable-turnip" }) is > 1.29 and < 1.31
    && VintageTowns.Core.Tastes.Bonus(new[] { "rye" }, new[] { "bread-spelt-perfect" }) == 1);
// ---- the scouts' map (decision 626) ----
Check("scout map: finds are told apart by colour", VintageTowns.Core.ScoutMap.GroupOf("copper trace") == VintageTowns.Core.ScoutMap.Ore && VintageTowns.Core.ScoutMap.GroupOf("limestone") == VintageTowns.Core.ScoutMap.Stone
    && VintageTowns.Core.ScoutMap.GroupOf("timber site") == VintageTowns.Core.ScoutMap.Wood && VintageTowns.Core.ScoutMap.GroupOf("forage site") == VintageTowns.Core.ScoutMap.Food);
Check("scout map: the map reaches far enough for every spot", VintageTowns.Core.ScoutMap.Reach(new[] { new VintageTowns.Core.ScoutMap.Spot(10, -300, 0) }) == 512);
// ---- animal pens (decision 623) ----
{
    var H = VintageTowns.Core.Husbandry.Chicken;
    var herd = new List<VintageTowns.Core.Data.HerdAnimal> { new() { Kind = H, Female = true, Born = 0 } };
    Check("pens: a pair is made up before anything else", VintageTowns.Core.Husbandry.Wanted(herd, 10) is { } w1 && w1.kind != H);
    Check("pens: a cold land keeps no chickens", VintageTowns.Core.Husbandry.Wanted(new List<VintageTowns.Core.Data.HerdAnimal>(), -12) is { } w2 && w2.kind == "goat");
    for (int i = 0; i < 6; i++) herd.Add(new() { Kind = H, Female = i % 2 == 0, Born = i + 1 });
    var culled = VintageTowns.Core.Husbandry.Cull(herd, 40);
    Check("pens: the extra grown are culled, a pair always left", culled.Count == 2 && culled.All(a => !a.Female)
        && VintageTowns.Core.Husbandry.Cull(new List<VintageTowns.Core.Data.HerdAnimal> { herd[0], herd[2] }, 40).Count == 0);
}
// ---- the market stall (decision 624) ----
{
    var held = new Dictionary<string, int> { ["log-oak-ud"] = 60, ["log-pine-ud"] = 40, ["vegetable-turnip"] = 100, ["flint"] = 4 };
    Check("market: the town sells only what it has over its keep", VintageTowns.Core.Market.Price(held, "log-oak-ud", false) == 1 && VintageTowns.Core.Market.Price(held, "flint", false) == null);
    Check("market: no food is sold while food is short", VintageTowns.Core.Market.Price(held, "vegetable-turnip", true) == null && VintageTowns.Core.Market.Price(held, "vegetable-turnip", false) == 1);
    Check("market: it pays for what it lacks, double when it has none", VintageTowns.Core.Market.Pays(held, "flint") == 1 && VintageTowns.Core.Market.Pays(held, "clay-blue") == 2 && VintageTowns.Core.Market.Pays(held, "log-oak-ud") == null);
    Check("market: nothing can be bought and sold straight back", VintageTowns.Core.Market.Goods.All(g => g.Lot >= 1 && g.Keep >= g.Lot));
}
// ---- cellars under houses (decision 627) ----
{
    var small = VintageTowns.Core.Building.Cellar.Spots(10, 100, 20, 3).ToList();
    Check("house cellar: 3 by 3 with four places, none under the hatch", VintageTowns.Core.Building.Cellar.Room(10, 100, 20, 3).Count() == 16 && small.Count == 4 && !small.Any(s => s.x == 10 && s.z == 20));
}
// ---- the great cellar (decision 627) ----
{
    var house = new VintageTowns.Core.Layout.Rect(100, 200, 13, 7);
    var square = new VintageTowns.Core.Layout.Rect(94, 172, 25, 25);
    var great = VintageTowns.Core.Building.GreatCellar.For(house, VintageTowns.Core.Layout.Facing.North, square, 110);
    Check("great cellar: found when the square lies in front", great != null && VintageTowns.Core.Building.GreatCellar.For(house, VintageTowns.Core.Layout.Facing.South, square, 110) == null);
    var beds = VintageTowns.Core.Building.RoofPlan.BedsIn(house, VintageTowns.Core.Layout.Facing.North).ToList();
    Check("great cellar: the stairs are two wide, inside the longhouse and clear of the beds", great != null && great.Stairwell.Count == 4
        && great.Stairwell.All(s => house.Contains(s.x, s.z) && !beds.Any(b => s.x == b.X && Math.Abs(s.z - b.Z) <= 1)));
    Check("great cellar: everything but the stairs lies two blocks and more under the ground", great != null
        && great.Dig.Where(d => !great.Stairwell.Contains((d.x, d.z))).All(d => d.y <= 110 - 1 || (d.x >= house.X && d.x <= house.MaxX && d.z >= house.Z && d.z <= house.MaxZ) == false));
    var underSquare = great!.Dig.Where(d => square.Contains(d.x, d.z) && d.z <= house.Z - 4).ToList();
    Check("great cellar: the room is under the square, below the other cellars", underSquare.Count >= 243 && underSquare.All(d => d.y <= 110 - 4) && great.Spots.Count >= 8 && great.Doors.Count >= 2);
}
// The longhouse off one corner of the square: the passage turns to reach under it
{
    var house = new VintageTowns.Core.Layout.Rect(100, 200, 13, 7);
    bool Reaches(VintageTowns.Core.Layout.Rect square)
    {
        if (VintageTowns.Core.Building.GreatCellar.For(house, VintageTowns.Core.Layout.Facing.North, square, 110) is not { } plan) return false;
        var open = plan.Dig.ToHashSet();
        var seen = new HashSet<(int x, int y, int z)> { plan.Dig[0] };
        var next = new Queue<(int x, int y, int z)>(seen);
        while (next.TryDequeue(out var c))
            foreach (var n in new[] { (c.x + 1, c.y, c.z), (c.x - 1, c.y, c.z), (c.x, c.y + 1, c.z), (c.x, c.y - 1, c.z), (c.x, c.y, c.z + 1), (c.x, c.y, c.z - 1) })
                if (open.Contains(n) && seen.Add(n)) next.Enqueue(n);
        var room = plan.Spots.ToList();
        return seen.Count == open.Count && room.Count >= 6 && room.All(s => square.Contains(s.x, s.z) && open.Contains(s));
    }
    Check("great cellar: the passage turns to a square off to either side", Reaches(new VintageTowns.Core.Layout.Rect(112, 172, 25, 25))
        && Reaches(new VintageTowns.Core.Layout.Rect(70, 172, 25, 25)) && Reaches(new VintageTowns.Core.Layout.Rect(94, 172, 25, 25))
        && !Reaches(new VintageTowns.Core.Layout.Rect(94, 230, 25, 25)));
}
// ---- tiled roofs (decision 628) ----
Check("tiles: a tile takes the place of the same piece of thatch", VintageTowns.Core.Tiles.Instead("slantedroofing-thatch-north-free", "slantedroofing-redclay-east-free") == "slantedroofing-redclay-north-free"
    && VintageTowns.Core.Tiles.Instead("slantedroofingridge-thatch-we-free", "slantedroofing-redclay-east-free") == null
    && VintageTowns.Core.Tiles.Instead("slantedroofingridge-thatch-we-free", "slantedroofingridge-blackclay-ns-free") == "slantedroofingridge-blackclay-we-free");
// ---- outcast camps (decision 629) ----
{
    var near = VintageTowns.Core.OutcastCamps.Place(0, 0, 0.9, 0, 0);
    var far = VintageTowns.Core.OutcastCamps.Place(0, 0, 0.9, 1, 0.25);
    Check("camps: three towns in ten have none, the rest one 600 to 4500 off", VintageTowns.Core.OutcastCamps.Place(0, 0, 0.29, 0.5, 0.5) == null && near == (600, 0) && far is { } f && f.x == 0 && f.z == 4500);
}
var kin = new TownData();
foreach (var id in new[] { "a", "b", "c" }) kin.Npcs.Add(new NpcData { Id = id, Name = id });
VintageTowns.Core.Couples.NameFamilies(kin, new[] { "Dale", "Reed", "Moss", "Vale" }, _ => 0);
Check("families: everyone gets a family name, no two alike while names last", kin.Npcs.Select(n => n.Family).Distinct().Count() == 3 && kin.Npcs.All(n => n.Family != ""));
Check("families: nobody pairs without the chance coming up", VintageTowns.Core.Couples.Pair(kin, 1, 0.15, () => 0.9, _ => 0) == null);
var firstPair = VintageTowns.Core.Couples.Pair(kin, 2, 0.15, () => 0.0, _ => 0);
Check("families: two singles pair, share a name, and know each other",
    firstPair is { } fp && fp.a.PartnerId == fp.b.Id && fp.b.PartnerId == fp.a.Id && fp.a.Family == fp.b.Family);
Check("families: only once a day, and the one left over stays single", VintageTowns.Core.Couples.Pair(kin, 2, 1, () => 0.0, _ => 0) == null
    && VintageTowns.Core.Couples.Pair(kin, 3, 1, () => 0.0, _ => 0) == null && kin.Npcs.Count(n => n.PartnerId == "") == 1);
kin.Npcs.RemoveAll(n => n.Id == firstPair!.Value.a.Id);
VintageTowns.Core.Couples.Pair(kin, 4, 0, () => 0.0, _ => 0);
Check("families: someone whose partner is gone is single again", kin.Npcs.All(n => n.PartnerId == ""));

var hearth = new TownData();
foreach (var id in new[] { "a", "b", "c", "d" }) hearth.Npcs.Add(new NpcData { Id = id, Name = id, Family = id });
for (int i = 0; i < 8; i++) hearth.Beds.Add(new BlockCoord(100 + i % 4, 1, 100 + i / 4));
hearth.Built.Add(new BuildSiteData { Building = "longhouse", Area = new RectData { X = 100, Z = 100, Width = 7, Depth = 13 } });
TownRegistry.AssignBeds(hearth);
hearth.Npcs[0].PartnerId = "b"; hearth.Npcs[1].PartnerId = "a";
TownRegistry.AssignBeds(hearth);
Check("family house: a couple with no hut has none, and the town wants one", !hearth.Npcs[0].HasHome
    && VintageTowns.Core.Building.BuildOrder.Wanted(hearth, false).Contains("hut"));
hearth.Site = new BuildSiteData { Building = "hut", Area = new RectData { X = 200, Z = 200, Width = 7, Depth = 7 } };
TownRegistry.AssignBeds(hearth);
Check("family house: a hut just staked is already theirs, so they ask only once", hearth.Npcs[0].HasHome && hearth.Npcs[1].HasHome);
hearth.Built.Add(hearth.Site);
hearth.Site = null;
for (int i = 0; i < 4; i++) hearth.Beds.Add(new BlockCoord(201 + i % 2, 1, 201 + i / 2));
TownRegistry.AssignBeds(hearth);
bool InHut(NpcData n) => n.HasBed && n.Bed.X >= 200;
Check("family house: the couple moves out of the longhouse into the hut", InHut(hearth.Npcs[0]) && InHut(hearth.Npcs[1]));
Check("family house: nobody else is given a bed in it", !InHut(hearth.Npcs[2]) && !InHut(hearth.Npcs[3]) && hearth.Npcs[2].HasBed && hearth.Npcs[3].HasBed);
hearth.Npcs.Add(new NpcData { Id = "e", Name = "e", Job = "farmer" });
for (int i = hearth.Beds.Count - 1; i >= 0; i--) if (hearth.Beds[i].X < 200) hearth.Beds.RemoveAt(i);
TownRegistry.AssignBeds(hearth);
Check("family house: someone with nowhere else still doesn't get the spare family bed", !InHut(hearth.Npcs[4]) && !hearth.Npcs[4].HasBed);
hearth.Npcs.RemoveAt(1);
hearth.Npcs[0].PartnerId = "";
TownRegistry.AssignBeds(hearth);
Check("family house: the one left keeps the house", hearth.Npcs[0].HasHome && InHut(hearth.Npcs[0]));

var brood = new TownData();
foreach (var id in new[] { "a", "b" }) brood.Npcs.Add(new NpcData { Id = id, Name = id, Family = "Dale", Gender = "male" });
brood.Npcs[0].PartnerId = "b"; brood.Npcs[1].PartnerId = "a";
brood.Built.Add(new BuildSiteData { Building = "hut", Area = new RectData { X = 200, Z = 200, Width = 7, Depth = 7 } });
for (int i = 0; i < 4; i++) brood.Beds.Add(new BlockCoord(201 + i % 2, 1, 201 + i / 2));
TownRegistry.AssignBeds(brood);
Check("births: none while the stores are low", Births.Due(brood, 1, 1, 100, 2, () => 0.0, _ => 0) == null);
var due = Births.Due(brood, 2, 1, 100, 20, () => 0.0, _ => 0);
Check("births: a housed couple in a fed town has a child, whoever they are", due != null);
brood.Npcs.Add(new NpcData { Id = "c", Name = "c" });
Births.Adopt(brood.Npcs[2], brood.Npcs[0], brood.Npcs[1], 2);
TownRegistry.AssignBeds(brood);
Check("births: the child takes the family name and a bed at home", brood.Npcs[2].Family == "Dale" && brood.Npcs[2].HasBed && brood.Npcs[2].Bed.X >= 200);
Check("births: no second child while the first is small", Births.Due(brood, 3, 1, 100, 20, () => 0.0, _ => 0) == null);
Check("births: another once the first is past half way", Births.Due(brood, 60, 1, 100, 20, () => 0.0, _ => 0) != null);
Check("births: a child never pairs, and family never pairs", !Couples.Ready(brood.Npcs[2]) && Couples.Related(brood.Npcs[2], brood.Npcs[0]));
Check("births: a child needs half the food", Births.Appetite(brood.Npcs[2]) == 0.5 && Births.Appetite(brood.Npcs[0]) == 1);

var heir = brood.Npcs[2];
Check("growing up: of age only once the time has passed", !Births.OfAge(heir, 20, 27) && Births.OfAge(heir, 29, 27));
for (int i = 0; i < 2; i++) brood.Beds.Add(new BlockCoord(100 + i, 1, 100));
brood.Built.Add(new BuildSiteData { Building = "longhouse", Area = new RectData { X = 100, Z = 100, Width = 7, Depth = 13 } });
heir.Child = false;
TownRegistry.AssignBeds(brood);
Check("growing up: a grown child moves out to the longhouse", !heir.HasHome && heir.HasBed && heir.Bed.X < 200 && brood.Npcs[0].Bed.X >= 200);
heir.HasHome = true; heir.Home = brood.Npcs[0].Home; brood.Beds.RemoveAll(b => b.X < 200);
TownRegistry.AssignBeds(brood);
Check("growing up: with nowhere to go they stay at home, and the town wants a hut", heir.HasHome && heir.HasBed
    && VintageTowns.Core.Building.BuildOrder.Wanted(brood, false).Contains("hut"));
var crew = new List<NpcData> { new() { Id = "lad", Name = "lad", Parents = new() { "dad" } },
    new() { Id = "dad", Name = "dad", Job = Jobs.Gatherer, JobPinned = true } };
for (int i = 0; i < 18; i++) crew.Add(new NpcData { Id = "n" + i, Name = "n" + i });
var crafts = VintageTowns.Core.Planning.Adviser.JobChanges(new VintageTowns.Core.Planning.TownView { People = crew, Today = 100 });
Check("growing up: a grown child's first job leans to a parent's craft", crafts.First(c => c.Person.Id == "lad").Job == Jobs.Gatherer
    && crafts.First(c => c.Person.Id == "n0").Job != Jobs.Gatherer);

Check("stone walls: with no clay the stones alone make the same blocks, and nobody else is offered it",
    VintageTowns.Core.Crafting.Recipes.DryCobble("granite").Inputs.Length == 1 && VintageTowns.Core.Crafting.Recipes.Find("drycobble-granite") == null
    && VintageTowns.Core.Crafting.Recipes.DryCobble("granite").Code == VintageTowns.Core.Crafting.Recipes.Find("cobble-granite")!.Code);

var tame = new TestLand(); var crag = new TestLand();
for (int x = -110; x <= 110; x++) for (int z = -110; z <= 110; z++) { tame.Raise(x, z, 100, 4); crag.Raise(x, z, 100 + Math.Abs(x * 7 + z * 11) % 9, 4); }
Check("founding: flat soil has somewhere to farm and dig", VintageTowns.Core.Layout.TownSite.Viable(tame, 0, 0, 5, out var tameWhy) && tameWhy.Contains("field at"));
Check("founding: broken ground will not do, and says why", !VintageTowns.Core.Layout.TownSite.Viable(crag, 0, 0, 5, out var cragWhy) && cragWhy != "");
var stretches = VintageTowns.Core.Layout.TownSite.Stretches(0, 0, 576);
Check("founding: land is looked over nearest first, out to the furthest", stretches[0] == (0, 0) && Math.Abs(stretches[1].x) + Math.Abs(stretches[1].z) == 192
    && stretches.All(s => (long)s.x * s.x + (long)s.z * s.z <= 576L * 576L) && stretches.Count > 20);

Check("pits: rock with low spots but nothing dug is not a hollow to use", PitPlan.Barely(30, 36, 1) && !PitPlan.Barely(30, 36, 40)
    && !PitPlan.Barely(30, 36, null) && PitPlan.Barely(10, 36, null));

{
    var kid = new NpcData { Child = true, BornDay = 10 };
    Check("childhood: small children are not put to work, half grown ones are, adults are not children",
        !Childhood.Helps(kid, 20, 27) && Childhood.Helps(kid, 24, 27) && !Childhood.Helps(new NpcData { BornDay = 0 }, 50, 27));
    Check("childhood: chores by day only, and close to town", Childhood.WorkHours(10) && !Childhood.WorkHours(16) && Childhood.PlayHours(16)
        && !Childhood.PlayHours(21) && Childhood.Near(new BlockCoord(0, 100, 0), 40, -40) && !Childhood.Near(new BlockCoord(0, 100, 0), 41, 0));
}

{
    var falls = new System.Collections.Generic.Dictionary<string, int>();
    string ledge = Ledges.Key(new BlockCoord(5, 112, 5), new BlockCoord(4, 110, 5));
    bool one = Ledges.Count(falls, ledge), two = Ledges.Count(falls, ledge), three = Ledges.Count(falls, ledge);
    Ledges.Done(falls, ledge);
    Check("ledges: the third fall at a place is acted on, and only once", !one && !two && three && !Ledges.Count(falls, ledge));
    Check("ledges: a ladder hangs on the side they fell from", Ledges.Sides(new BlockCoord(4, 110, 5), new BlockCoord(5, 112, 5)).SequenceEqual(new[] { 1 })
        && Ledges.Sides(new BlockCoord(0, 0, 0), new BlockCoord(-1, 2, 2)).SequenceEqual(new[] { 2, 3 }));
}

{
    var main = new Rect(-48, -3, 97, 7);
    var street = new Rect(20, 1, 7, 30);
    var crossing = WellPlan.Junctions(new[] { main, street }).ToList();
    var beside = WellPlan.Beside((23, 0), new[] { main, street }, new[] { new Rect(25, 2, 12, 12) }).First();
    Check("wells: a street off the main road makes one junction", crossing.Count == 1 && crossing[0] == (23, 0));
    Check("wells: a junction's well stands off the paving and off lots", Math.Abs(beside.x - 23) >= 4 && Math.Abs(beside.z) >= 4
        && !(beside.x + WellPlan.Keep >= 25 && beside.x - WellPlan.Keep <= 36 && beside.z + WellPlan.Keep >= 2 && beside.z - WellPlan.Keep <= 13));
}

{
    var none = new Dictionary<string, int>();
    var meat = new Dictionary<string, int> { ["game:redmeat-raw"] = 20 };
    var veg = new Dictionary<string, int> { ["game:vegetable-carrot"] = 20, ["game:vegetable-cattailroot"] = 40 };
    var oats = new Dictionary<string, int> { ["game:grain-rye"] = 30 };
    var currants = new Dictionary<string, int> { ["game:fruit-redcurrant"] = 14 };
    var meaty = VintageTowns.Core.Cooking.Meal(oats, veg, none, meat, 0, 8, 0, true, 3)!;
    Check("cooking: raw meat is stewed first, two to a serving", meaty.Id == "meatystew" && meaty.Servings == 6 && meaty.Inputs[2].Quantity == 12);
    var days = Enumerable.Range(0, 3).Select(d => VintageTowns.Core.Cooking.Meal(oats, veg, none, none, 0, 8, 0, true, d)!).ToList();
    Check("cooking: porridge, stew and soup take turns", days.Select(d => d.Id).Distinct().Count() == 3);
    Check("cooking: only vegetables the game stews go in the pot", days.Where(d => d.Id != "porridge").All(d => d.Inputs.All(i => i.Patterns[0] != "game:vegetable-cattailroot")));
    Check("cooking: soup wants a jug and water", Enumerable.Range(0, 3).All(d => VintageTowns.Core.Cooking.Meal(oats, veg, none, none, 0, 8, 0, false, d)!.Id != "soup"));
    var jam = VintageTowns.Core.Cooking.Jam(currants, 9)!;
    Check("cooking: jam takes two fruit and two combs a serving", jam.Servings == 4 && jam.Inputs[2].Quantity == 8 && jam.Inputs[3].Quantity == 8 && VintageTowns.Core.Cooking.Jam(currants, 3) == null);
    Check("cooking: a pie takes fruit before meat, eight of it", VintageTowns.Core.Cooking.PieFill(currants, meat) == "game:fruit-redcurrant" && VintageTowns.Core.Cooking.PieFill(none, meat) == "game:redmeat-raw"
        && VintageTowns.Core.Cooking.PieFill(new Dictionary<string, int> { ["game:fruit-redcurrant"] = 7 }, none) == null);
}

{
    var towns = VintageTowns.Core.WorldTownPlan.Plan(1000, 2000, 42, true, 4, 2500);
    var again = VintageTowns.Core.WorldTownPlan.Plan(1000, 2000, 42, true, 4, 2500);
    Check("new world: one town by spawn and the rest well out", towns.Count == 5 && towns[0].X == 1080 && towns.All(a => towns.All(b => a == b || VintageTowns.Core.WorldTownPlan.Apart(a.X, a.Z, b.X, b.Z) >= 2500)));
    Check("new world: each town has its own name, the same every time", towns.Select(t => t.Name).Distinct().Count() == 5 && towns.SequenceEqual(again));
    Check("new world: no towns when none are wanted", VintageTowns.Core.WorldTownPlan.Plan(0, 0, 1, false, 0, 2500).Count == 0);
}

{
    var near = VintageTowns.Core.WorldTownPlan.Level(900, 1, 8000, 0, 0);
    var far = VintageTowns.Core.WorldTownPlan.Level(9000, 0.9, 8000, 0.5, 0.2);
    var half = VintageTowns.Core.WorldTownPlan.Level(4500, 0.9, 8000, 0.3, 0.9);
    Check("new world: towns by spawn start new, far ones may start built", near == 0 && far == 2 && half == 1 && VintageTowns.Core.WorldTownPlan.Level(9000, 0, 8000, 0, 0) == 0);
    var alder = new VintageTowns.Core.Data.TownData { Name = "A" };
    var brack = new VintageTowns.Core.Data.TownData { Name = "B" };
    VintageTowns.Core.Neighbours.Share(new[] { alder, brack });
    Check("towns: each knows where the others are", alder.Neighbours.Count == 1 && alder.Neighbours[0].Name == "B" && brack.Neighbours[0].Name == "A");
}

{
    var spot = new VintageTowns.Core.WorldTownPlan.Spot("Marlpit", 0, 4000);
    var next = VintageTowns.Core.WorldTownPlan.Again(spot, 0, 0, new[] { (0, 0) }, 2500);
    Check("new world: a town with no land is tried further out", next.Tries == 1 && next.Name == "Marlpit" && VintageTowns.Core.WorldTownPlan.Apart(0, 0, next.X, next.Z) > 4700);
}

{
    var (posts, beam) = VintageTowns.Core.ShelterPlan.Cells(true);
    Check("fire cover: posts on two opposite sides only", posts.Count == 4 && posts.All(c => System.Math.Abs(c.x) == 1 && c.z == 0));
    Check("fire cover: the beam lies over the fire and both posts", beam.Count == 3 && beam.Contains((0, 2, 0)) && beam.All(c => c.y == 2));
}

{
    var some = new Dictionary<string, int> { ["game:redmeat-raw"] = 10 };
    var veg = new Dictionary<string, int> { ["game:vegetable-carrot"] = 48 };
    var big = VintageTowns.Core.Cooking.Meal(new Dictionary<string, int>(), veg, new Dictionary<string, int>(), some, 0, 8, 0, false, 0);
    Check("cooking: a big stew takes wood enough to finish", big != null && big.Inputs[1].Quantity * VintageTowns.Core.Cooking.FirewoodSeconds >= 150 + VintageTowns.Core.Cooking.HeatingSeconds);
    Check("cooking: a small pot takes less", VintageTowns.Core.Cooking.WoodFor(40) < VintageTowns.Core.Cooking.WoodFor(150));
}

{
    var sleepStock = new Dictionary<string, int> { ["game:log-placed-oak-ud"] = 20, ["game:axe-flint"] = 1, ["game:claypot-blue-fired"] = 1, ["game:redmeat-raw"] = 40,
        ["game:vegetable-carrot"] = 60, ["game:flint"] = 8, ["game:stick"] = 8 };
    var sleepLedger = new VintageTowns.Core.Sleep.Ledger(sleepStock);
    var sleepTown = new VintageTowns.Core.Sleep.SleepTown { Mouths = 5, FoodDays = c => c == VintageTowns.Core.Sleep.SleepDay.Meal ? 1 : c == "game:vegetable-carrot" ? 0.2 : 0 };
    sleepTown.Orders.Add(new VintageTowns.Core.Sleep.SleepOrder { Recipe = "spear", Left = 3 });
    var firstDay = VintageTowns.Core.Sleep.SleepDay.Run(sleepLedger, sleepTown, 0);
    Check("sleep: a pot is cooked and everyone eats", firstDay.Cooked >= 5 && firstDay.Hungry == 0);
    Check("sleep: logs are split for the fire", sleepLedger.Used.GetValueOrDefault("game:log-placed-oak-ud") > 0);
    Check("sleep: the pot is not used up", sleepLedger.Stock["game:claypot-blue-fired"] == 1);
    Check("sleep: an order is made with its recipe", firstDay.Crafted == 3 && sleepLedger.Stock["game:spear-generic-flint"] == 3 && sleepLedger.Stock["game:flint"] == 5 && sleepTown.Orders.Count == 0);
    var lastDay = firstDay;
    for (int day = 1; day < 50; day++) lastDay = VintageTowns.Core.Sleep.SleepDay.Run(sleepLedger, sleepTown, day);
    Check("sleep: goods balance after fifty days", sleepLedger.Balances());
    Check("sleep: a sleepTown with its stores gone goes hungry", lastDay.Hungry > 0.9);
    Check("sleep: what changed is what the chests are to be made to match", sleepLedger.Changes()["game:redmeat-raw"] < 0 && sleepLedger.Changes()["game:spear-generic-flint"] == 3);
}

{
    var seedStock = new Dictionary<string, int> { ["game:seeds-spelt"] = 4, ["game:seeds-turnip"] = 4, ["game:axe-flint"] = 1, ["game:compost"] = 5 };
    var fieldLedger = new VintageTowns.Core.Sleep.Ledger(seedStock);
    var fieldTown = new VintageTowns.Core.Sleep.SleepTown { Mouths = 0, Farmers = 1, Woodcutters = 1, TreesAWoodcutterADay = 2, TreeGrowDays = 5, SeedsPerTree = 2,
        Crops = new() { ["spelt"] = new("spelt", 6, "game:grain-spelt", 6, "game:seeds-spelt", 2, -5, 0, 30), ["turnip"] = new("turnip", 4, "game:vegetable-turnip", 2, "game:seeds-turnip", 2, -5, 1, 30) } };
    for (int i = 0; i < 4; i++) fieldTown.Plots.Add(new VintageTowns.Core.Sleep.SleepPlot());
    fieldTown.Woodland.Standing["oak"] = 3;
    var day0 = VintageTowns.Core.Sleep.SleepDay.Run(fieldLedger, fieldTown, 0);
    Check("sleep fields: bare plots are sown, each taking a seed", day0.Sown == 4 && fieldLedger.Used.Where(u => u.Key.StartsWith("game:seeds-")).Sum(u => u.Value) == 4);
    Check("sleep woodland: trees are felled for logs and sticks", day0.Felled == 2 && fieldLedger.Stock["game:log-placed-oak-ud"] == 12 && fieldLedger.Stock["game:stick"] == 8);
    Check("sleep woodland: each felled tree is replanted", fieldTown.Woodland.Saplings.Count >= 2 && fieldTown.Woodland.Standing["oak"] == 1);
    int harvests = 0;
    for (int day = 1; day <= 12; day++) harvests += VintageTowns.Core.Sleep.SleepDay.Run(fieldLedger, fieldTown, day).Harvested;
    Check("sleep fields: ripe crops are harvested", harvests >= 4 && fieldLedger.Made.GetValueOrDefault("game:grain-spelt") + fieldLedger.Made.GetValueOrDefault("game:vegetable-turnip") > 0);
    Check("sleep woodland: saplings grow up to be felled again", fieldLedger.Made["game:log-placed-oak-ud"] > 18);
    Check("sleep fields: goods balance", fieldLedger.Balances());

    var cold = new VintageTowns.Core.Sleep.SleepTown { Farmers = 1, Crops = fieldTown.Crops, NightLow = d => d < 3 ? 10 : -10 };
    cold.Plots.Add(new VintageTowns.Core.Sleep.SleepPlot());
    var coldLedger = new VintageTowns.Core.Sleep.Ledger(seedStock);
    Check("sleep fields: nothing is sown with frost coming", VintageTowns.Core.Sleep.SleepDay.Run(coldLedger, cold, 0).Sown == 0);
    cold.Plots[0].Crop = "spelt"; cold.Plots[0].DaysLeft = 4;
    VintageTowns.Core.Sleep.SleepDay.Run(coldLedger, cold, 3);
    Check("sleep fields: frost kills what is growing", cold.Plots[0].Crop == null && coldLedger.Made.GetValueOrDefault("game:grain-spelt") == 0);

    var tired = new VintageTowns.Core.Sleep.SleepTown { Farmers = 1, Crops = fieldTown.Crops };
    tired.Plots.Add(new VintageTowns.Core.Sleep.SleepPlot { LastCrop = "spelt", Nutrients = new float[] { 10, 60, 50 } });
    VintageTowns.Core.Sleep.SleepDay.Run(new VintageTowns.Core.Sleep.Ledger(seedStock), tired, 0);
    Check("sleep fields: a tired plot gets the other crop", tired.Plots[0].Crop == "turnip");

    var full = new VintageTowns.Core.Sleep.SleepTown { Woodcutters = 1 };
    full.Woodland.Standing["oak"] = 5;
    Check("sleep woodland: no felling once there are logs enough", VintageTowns.Core.Sleep.SleepDay.Run(
        new VintageTowns.Core.Sleep.Ledger(new Dictionary<string, int> { ["game:axe-flint"] = 1, ["game:log-placed-oak-ud"] = 200 }), full, 0).Felled == 0);
    Check("sleep woodland: no felling without an axe", VintageTowns.Core.Sleep.SleepDay.Run(new VintageTowns.Core.Sleep.Ledger(new Dictionary<string, int>()), full, 0).Felled == 0);
}

{
    var state = new VintageTowns.Core.Sleep.SleepState { Day = 10, Mouths = 2, Farmers = 1, Woodcutters = 1,
        Start = new() { ["game:axe-flint"] = 1, ["game:seeds-spelt"] = 2, ["game:vegetable-carrot"] = 30 }, FoodDays = new() { ["game:vegetable-carrot"] = 0.5 } };
    state.Crops.Add(new VintageTowns.Core.Sleep.CropFacts("spelt", 3, "game:grain-spelt", 5, "game:seeds-spelt", 2, -5, 0, 20));
    state.Plots.Add(new VintageTowns.Core.Sleep.SleepPlot { X = 4, Y = 5, Z = 6 });
    state.Woodland.Standing["oak"] = 2;
    Check("sleep state: days are lived up to today", state.Advance(14) == 4 && state.Day == 14 && state.Advance(14) == 0);
    state.Advance(20);
    Check("sleep state: carries on from what it kept", state.Account().Balances() && state.Harvested >= 1 && state.Felled >= 2);
}

{
    var capped = new VintageTowns.Core.Sleep.SleepTown { Farmers = 2, FoodWanted = 3, OtherWanted = 1, NightLow = _ => 10, Winter = _ => false, FoodDays = _ => 0.5 };
    capped.Crops["spelt"] = new VintageTowns.Core.Sleep.CropFacts("spelt", 5, "game:grain-spelt", 5, "game:seeds-spelt", 2, -5, 0, 20);
    capped.Crops["flax"] = new VintageTowns.Core.Sleep.CropFacts("flax", 5, "game:flaxfibers", 3, "game:seeds-flax", 2, -5, 0, 20) { Other = true };
    for (int i = 0; i < 10; i++) capped.Plots.Add(new VintageTowns.Core.Sleep.SleepPlot { X = i, Spare = i >= 7 });
    var seeds = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int> { ["game:seeds-spelt"] = 20, ["game:seeds-flax"] = 20 });
    VintageTowns.Core.Sleep.SleepFields.Run(seeds, capped, 1);
    VintageTowns.Core.Sleep.SleepFields.Run(seeds, capped, 2);
    Check("sleeping fields sow only what is wanted", capped.Plots.Count(p => p.Crop == "spelt") == 3 && capped.Plots.Count(p => p.Crop == "flax") == 1);
    Check("sleeping fields keep other crops to their rows", capped.Plots.Where(p => p.Crop == "flax").All(p => p.Spare) && capped.Plots.Where(p => p.Crop == "spelt").All(p => !p.Spare));
}

{
    var foraging = new VintageTowns.Core.Sleep.SleepTown { Mouths = 3, Gatherers = 1, Hunters = 1, Traps = 2, Seed = 5, Winter = d => d >= 100,
        FoodDays = c => c is "game:fruit-blueberry" or "game:redmeat-cooked" ? 0.2 : 0 };
    for (int i = 0; i < VintageTowns.Core.Sleep.SleepForage.PicksAGathererADay + 4; i++) foraging.Spots.Add(new VintageTowns.Core.Sleep.SleepSpot { X = i, Kind = "berries", Item = "game:fruit-blueberry", Amount = 4, Regrow = 3 });
    foraging.Spots.Add(new VintageTowns.Core.Sleep.SleepSpot { Kind = "loose", Item = "game:stick", Amount = 1 });
    foraging.TrapCatch["game:redmeat-raw"] = 2;
    foraging.Bait.Add("game:fruit-blueberry");
    var basket = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int> { ["game:spear-generic-flint"] = 1 });
    int picks1 = VintageTowns.Core.Sleep.SleepForage.Gather(basket, foraging, 1);
    Check("sleeping gatherers pick so many spots a day, food first", picks1 == VintageTowns.Core.Sleep.SleepForage.PicksAGathererADay
        && basket.Stock["game:fruit-blueberry"] == 4 * picks1 && basket.Stock.GetValueOrDefault("game:stick") == 0);
    int picks2 = VintageTowns.Core.Sleep.SleepForage.Gather(basket, foraging, 2);
    Check("sleeping gatherers leave a picked bush to bear again", picks2 == 5 && basket.Stock["game:stick"] == 1);
    Check("sleeping gatherers find nothing growing in winter", VintageTowns.Core.Sleep.SleepForage.Gather(basket, foraging, 100) == 0);
    int caught = 0;
    for (int d = 1; d <= 10; d++) caught += VintageTowns.Core.Sleep.SleepForage.Hunt(basket, foraging, d);
    Check("sleeping hunters and traps bring in meat", caught > 10 && basket.Stock["game:redmeat-raw"] == caught);
    basket.Add("game:stick", 100);
    VintageTowns.Core.Sleep.SleepForage.Roast(basket, foraging);
    Check("sleeping hunters cook what will not keep", basket.Stock.GetValueOrDefault("game:redmeat-cooked") == 20 && basket.Balances());
}

{
    var pit = new VintageTowns.Core.Sleep.SleepTown { Mouths = 2, Diggers = 1, Miners = 1, FoodDays = c => c == "game:fruit-blueberry" ? 1 : 0 };
    for (int i = 0; i < 70; i++) pit.Digs.Add(new VintageTowns.Core.Sleep.SleepDig { X = i, Item = "game:soil-low-none", Amount = 1 });
    pit.Mines.Add(new VintageTowns.Core.Sleep.SleepDig { Item = "game:stone-granite", Amount = 40, Whole = "game:rock-granite" });
    pit.Mines.Add(new VintageTowns.Core.Sleep.SleepDig { Item = "game:stone-granite", Amount = 2, Whole = "game:rock-granite" });
    pit.Mines.Add(new VintageTowns.Core.Sleep.SleepDig { Item = "game:nugget-nativecopper", Amount = 6, Ore = true, Ladder = true, Deep = true });
    var shed = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int> { ["game:shovel-flint"] = 1, ["game:pickaxe-copper"] = 1, ["game:fruit-blueberry"] = 100 });
    var day1 = VintageTowns.Core.Sleep.SleepDigging.Run(shed, pit, 1);
    Check("sleeping diggers clear so many blocks a day", day1.dug == VintageTowns.Core.Sleep.SleepDigging.BlocksADiggerADay && shed.Stock["game:soil-low-none"] == day1.dug);
    Check("sleeping miners take whole rock once stones are enough", day1.mined == 2 && shed.Stock["game:stone-granite"] == 40 && shed.Stock["game:rock-granite"] == 1);
    Check("sleeping miners go no deeper without a ladder", !pit.Mines[2].Done);
    shed.Add("game:ladder-wood-north", 1);
    shed.Add("game:torch-basic-extinct-up", 2);
    pit.Mines[2].Torch = true;
    var day2 = VintageTowns.Core.Sleep.SleepDigging.Run(shed, pit, 2);
    Check("sleeping miners hang a ladder and reach the ore", day2.mined == 1 && day2.dug == 20 && pit.Mines[2].Hung == "game:ladder-wood-north" && pit.Mines[2].Lit == "game:torch-basic-extinct-up" && shed.Stock["game:torch-basic-extinct-up"] == 1 && shed.Stock["game:nugget-nativecopper"] == 6 && shed.Balances());
}

{
    var yard = new VintageTowns.Core.Sleep.SleepTown { Mouths = 1, Miners = 1, FoodDays = c => 0 };
    yard.Mines.Add(new VintageTowns.Core.Sleep.SleepDig { Item = "game:stone-granite", Amount = 2, Ladder = true, Deep = true });
    yard.Mines.Add(new VintageTowns.Core.Sleep.SleepDig { Item = "game:stone-granite", Amount = 2, Quarry = true });
    var cart = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int> { ["game:pickaxe-copper"] = 1 });
    Check("sleeping miners quarry when the mine wants a ladder", VintageTowns.Core.Sleep.SleepDigging.Run(cart, yard, 1).mined == 1 && yard.Mines[1].Done && !yard.Mines[0].Done);
    yard.Mines.Add(new VintageTowns.Core.Sleep.SleepDig { Item = "game:stone-granite", Amount = 2, Quarry = true });
    cart.Add("game:stone-granite", 5000);
    cart.Add("game:rock-granite", 5000);
    Check("sleeping miners leave the quarry once stone is full", VintageTowns.Core.Sleep.SleepDigging.Run(cart, yard, 2).mined == 0 && !yard.Mines[2].Done);
}

{
    var lot = new VintageTowns.Core.Sleep.SleepTown { Mouths = 1, Builders = 1, FoodDays = c => c == "game:fruit-blueberry" ? 1 : 0 };
    void Want(string kind, int earth = 0) => lot.Pieces.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = kind, Earth = earth });
    Want("floor", 2); Want("wall"); Want("door"); Want("roof"); Want("bed");
    var yardStock = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int>
    {
        ["game:soil-low-none"] = 12, ["game:plank-oak"] = 4, ["game:log-placed-maple-ud"] = 2, ["game:stick"] = 3, ["game:axe-flint"] = 1, ["game:drygrass"] = 40, ["game:fruit-blueberry"] = 100,
    });
    Check("a sleeping town knows the grass its roof and beds want", VintageTowns.Core.Sleep.SleepBuilding.GrassFor(yardStock, lot) == 40);
    Check("sleeping builders floor, wall, hang a door, thatch and make a bed", VintageTowns.Core.Sleep.SleepBuilding.Run(yardStock, lot) == 5 && yardStock.Balances());
    var reedy = new VintageTowns.Core.Sleep.SleepTown { Mouths = 1, Builders = 1, FoodDays = c => c == "game:fruit-blueberry" ? 1 : 0 };
    reedy.Pieces.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "roof" });
    reedy.Pieces.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "bed" });
    var rushes = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int> { ["game:thatch"] = 16, ["game:drygrass"] = 24, ["game:fruit-blueberry"] = 100 });
    Check("sleeping builders roof with thatch and keep the grass for beds", VintageTowns.Core.Sleep.SleepBuilding.GrassFor(rushes, reedy) == 24
        && VintageTowns.Core.Sleep.SleepBuilding.Run(rushes, reedy) == 2 && rushes.Stock["game:thatch"] == 0 && rushes.Stock["game:drygrass"] == 0);
    Check("sleeping builders use what the piece takes", lot.Pieces[1].Used == "game:plank-oak" && lot.Pieces[1].Amount == 4 && yardStock.Stock["game:drygrass"] == 0 && yardStock.Stock["game:packeddirt"] == 4);
    lot.Pieces.Clear();
    Want("wall"); Want("wall"); Want("wall"); Want("bed");
    var stones = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int>
    { ["game:stone-granite"] = 8, ["game:clay-blue"] = 1, ["game:fruit-blueberry"] = 100 });
    Check("sleeping builders wait on the walls before the beds", VintageTowns.Core.Sleep.SleepBuilding.Run(stones, lot) == 2 && stones.Stock["game:cobblestone-granite"] == 0 && !lot.Pieces[3].Done);
}
{
    var field = new VintageTowns.Core.Sleep.SleepTown { Mouths = 1, Gatherers = 1, FoodDays = c => c == "game:fruit-blueberry" ? 1 : 0 };
    for (int i = 0; i < 4; i++) field.Pieces.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "bed" });
    for (int i = 0; i < 12; i++) field.Spots.Add(new VintageTowns.Core.Sleep.SleepSpot { Kind = "grass", Item = "game:drygrass", Amount = 10 });
    var blade = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int> { ["game:knife-generic-flint"] = 1, ["game:fruit-blueberry"] = 100 });
    Check("sleeping gatherers cut only the grass the building wants", VintageTowns.Core.Sleep.SleepForage.Gather(blade, field, 1) == VintageTowns.Core.Sleep.SleepForage.PicksAGathererADay
        && blade.Stock["game:drygrass"] == 10 * VintageTowns.Core.Sleep.SleepForage.PicksAGathererADay);
}

{
    // Sleeping cellars and trades
    var dict = (System.Collections.Generic.Dictionary<string, int> d) => new VintageTowns.Core.Sleep.Ledger(d);
    var works = new VintageTowns.Core.Sleep.SleepTown { Mouths = 4, Diggers = 1, Potters = 1, Smiths = 1, Tailors = 1, Beekeeper = true, Kilns = 2, Forge = true, Water = true };
    works.Cellar.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "dig", Yield = new() { ["game:soil-low-none"] = 1 } });
    works.Cellar.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "ladder" });
    works.Cellar.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "hatch" });
    works.Cellar.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "container" });
    var under = dict(new() { ["game:ladder-stick-north"] = 2, ["game:drygrass"] = 8, ["game:chest-east"] = 1 });
    Check("sleeping diggers dig a cellar, hang its ladder, make hay for the hatch and set a chest", VintageTowns.Core.Sleep.SleepCellar.Run(under, works, 50) == 4
        && under.Stock["game:soil-low-none"] == 1 && under.Stock["game:ladder-stick-north"] == 1 && under.Stock["game:drygrass"] == 0 && works.Cellar[2].Used == "game:hay-normal-ud" && under.Stock["game:chest-east"] == 0);

    var clay = dict(new() { ["game:clay-blue"] = 200, ["game:drygrass"] = 40, ["game:stick"] = 40, ["game:firewood"] = 40 });
    VintageTowns.Core.Sleep.SleepTrades.Potter(clay, works);
    Check("a sleeping potter shapes pots before anything else", clay.Stock.GetValueOrDefault("game:claypot-blue-raw") > 0);
    VintageTowns.Core.Sleep.SleepTrades.Potter(clay, works);
    Check("a sleeping potter fires the smith's crucible first", clay.Stock.GetValueOrDefault("game:crucible-blue-fired") == 1);
    VintageTowns.Core.Sleep.SleepTrades.Potter(clay, works);
    VintageTowns.Core.Sleep.SleepTrades.Potter(clay, works);
    Check("a sleeping potter fires what was shaped", clay.Stock.Any(e => e.Key.StartsWith("game:claypot-") && e.Key.EndsWith("-fired") && e.Value > 0));

    var forge = dict(new() { ["game:ore-poor-nativecopper-granite"] = 10, ["game:hammer-flint"] = 1, ["game:crucible-blue-fired"] = 1, ["game:toolmold-blue-fired-pickaxe"] = 1, ["game:firewood"] = 80 });
    works.Chunks["game:ore-poor-nativecopper-granite"] = 5;
    VintageTowns.Core.Sleep.SleepTrades.Smith(forge, works);
    Check("a sleeping smith burns charcoal, crushes ore and casts a pickaxe head", forge.Stock.GetValueOrDefault("game:pickaxehead-copper") == 1
        && forge.Stock.GetValueOrDefault("game:ore-poor-nativecopper-granite") < 10 && forge.Stock.GetValueOrDefault("game:charcoal") == 15 - 8);
    forge.Add("game:stick", 4);
    VintageTowns.Core.Sleep.SleepTrades.Smith(forge, works);
    Check("a sleeping smith hafts the head", forge.Stock.GetValueOrDefault("game:pickaxe-copper") == 1);

    var anvil = dict(new() { ["game:ingot-copper"] = 1, ["game:charcoal"] = 1, ["game:hammer-flint"] = 1, ["game:anvil-copper"] = 1, ["game:tongsmetal-standard-copper"] = 1 });
    VintageTowns.Core.Sleep.SleepTrades.Smith(anvil, works);
    Check("a sleeping smith works an ingot at the anvil, a saw before anything", anvil.Stock.GetValueOrDefault("game:sawblade-copper") == 1 && anvil.Stock["game:ingot-copper"] == 0 && anvil.Stock["game:charcoal"] == 0);
    works.Barrels.Add(new VintageTowns.Core.Sleep.SleepBarrel { Use = VintageTowns.Core.Tanning.Lime });
    var hides = dict(new() { ["game:hide-raw-small"] = 1, ["game:lime"] = 10, ["game:woodbucket"] = 1, ["game:knife-generic-flint"] = 1 });
    VintageTowns.Core.Sleep.SleepTrades.Tailor(hides, works);
    Check("a sleeping tailor puts hides to soak", works.Barrels[0].Sealed && works.Barrels[0].Solid == "hide-raw-small" && hides.Stock["game:hide-raw-small"] == 0);
    VintageTowns.Core.Sleep.SleepTrades.Tailor(hides, works);
    Check("soaked hides are taken out and scraped", hides.Stock.GetValueOrDefault("game:hide-scraped-small") == 1);

    works.Coatless.Add("a");
    var flax = dict(new() { ["game:flaxfibers"] = 36 });
    Check("a sleeping tailor makes linen from flax for a coat", VintageTowns.Core.Sleep.SleepTrades.Tailor(flax, works) == 1 && works.Coats["a"] == "linen" && works.Coatless.Count == 0);

    works.Hives.Add(new VintageTowns.Core.Sleep.SleepHive { DaysLeft = 0 });
    works.Hives.Add(new VintageTowns.Core.Sleep.SleepHive { DaysLeft = 0 });
    var bees = dict(new() { ["game:skep-reed-empty-east"] = 2 });
    Check("honey is taken from every skep but one, and not again for a while", VintageTowns.Core.Sleep.SleepTrades.Bees(bees, works) == 3
        && VintageTowns.Core.Sleep.SleepTrades.Bees(bees, works) == 0 && bees.Stock["game:skep-reed-empty-east"] == 1 && !works.Hives[0].Taken);
}

{
    // Sleeping roads and felling on a site
    var lanes = new VintageTowns.Core.Sleep.SleepTown { Mouths = 1, Diggers = 1, Builders = 1, FoodDays = c => c == "game:fruit-blueberry" ? 1 : 0 };
    lanes.Roads.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "road-stone" });
    lanes.Roads.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "road", Earth = 1 });
    lanes.Roads.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "tidy" });
    var goods = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int> { ["game:packeddirt"] = 2, ["game:fruit-blueberry"] = 100, ["game:axe-flint"] = 1 });
    Check("sleeping diggers pave and clear, passing over what they lack the goods for", VintageTowns.Core.Sleep.SleepRoads.Run(goods, lanes, 50) == 2
        && !lanes.Roads[0].Done && lanes.Roads[1].Used == "game:packeddirt" && goods.Stock["game:packeddirt"] == 1);
    lanes.Pieces.Add(new VintageTowns.Core.Sleep.SleepPiece { Kind = "tree", Yield = new() { ["game:log-placed-oak-ud"] = 5 } });
    Check("sleeping builders fell a tree on the site and keep the logs", VintageTowns.Core.Sleep.SleepBuilding.Run(goods, lanes) == 1 && goods.Stock["game:log-placed-oak-ud"] == 5);
}

{
    // Sleeping people
    var home = new VintageTowns.Core.Data.TownData { Name = "Hollow" };
    home.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "a", Name = "Ann", Gender = "female" });
    home.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "b", Name = "Bo", Gender = "male", DaysShort = 3 });
    for (int i = 0; i < 3; i++) home.Beds.Add(new VintageTowns.Core.Data.BlockCoord(i, 0, 0));
    var rules = new VintageTowns.Core.Sleep.PeopleRules(true, 1, 1, 30, 10, 0);
    int made = 0;
    VintageTowns.Core.Data.NpcData Add() { var n = new VintageTowns.Core.Data.NpcData { Id = "n" + ++made, Name = "New" + made, Gender = "male" }; home.Npcs.Add(n); VintageTowns.Core.TownRegistry.AssignBeds(home); return n; }
    var dice = new System.Random(1);
    VintageTowns.Core.Sleep.SleepPeople.Day(home, 1, 9, 0, rules, dice, Add);
    Check("a sleeping town that ate its fill pairs its people", home.Npcs[0].PartnerId == "b" && home.Npcs[1].DaysShort == 0);
    for (int day = 2; day <= 30; day++) VintageTowns.Core.Sleep.SleepPeople.Day(home, day, 9, 0, rules, dice, Add);
    Check("newcomers come to a sleeping town while there are beds for them", made == 1 && home.Npcs.Count == 3 && home.History.Any(h => h.Text.Contains("came to Hollow")));
    var bare = new VintageTowns.Core.Data.TownData();
    bare.Beds.Add(new VintageTowns.Core.Data.BlockCoord(0, 0, 0));
    for (int day = 1; day <= 30; day++) VintageTowns.Core.Sleep.SleepPeople.Day(bare, day, 1, 0.5, rules, dice, Add);
    Check("no newcomers come where food is short", bare.Npcs.Count == 0);
}

{
    // Decline
    var thin = new VintageTowns.Core.Data.TownData { Name = "Thin" };
    for (int i = 0; i < 24; i++) thin.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "p" + i, Name = "P" + i });
    int stayers = thin.Npcs.Count(VintageTowns.Core.Sleep.SleepDecline.Stays);
    VintageTowns.Core.Sleep.SleepDecline.Feed(thin, 0.5);
    Check("food goes first to those who stay", stayers > 0 && stayers < 12 && thin.Npcs.Count(n => n.DaysShort == 0) == 12
        && thin.Npcs.Where(VintageTowns.Core.Sleep.SleepDecline.Stays).All(n => n.DaysShort == 0));
    var dice = new System.Random(3);
    int gone = 0, dead = 0;
    for (int day = 1; day <= 200; day++)
    {
        VintageTowns.Core.Sleep.SleepDecline.Feed(thin, 1);
        var (left, died) = VintageTowns.Core.Sleep.SleepDecline.Run(thin, day, dice);
        gone += left.Count; dead += died.Count;
    }
    Check("a starved town empties: the many leave, the stayers die and get graves", thin.Npcs.Count == 0 && gone == 24 - stayers && dead == stayers && thin.Graves.Count == stayers && thin.Fallen > 0);
    var family = new VintageTowns.Core.Data.TownData();
    var parent = new VintageTowns.Core.Data.NpcData { Id = "q", DaysShort = 99 };
    for (int i = 0; VintageTowns.Core.Sleep.SleepDecline.Stays(parent); i++) parent.Id = "q" + i;
    family.Npcs.Add(parent);
    family.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "kid", Child = true, Parents = new() { parent.Id } });
    for (int day = 1; day <= 100 && family.Npcs.Contains(parent); day++) VintageTowns.Core.Sleep.SleepDecline.Run(family, day, dice);
    Check("a child goes with their parent", family.Npcs.Count == 0);
    var stock = new VintageTowns.Core.Sleep.Ledger(new System.Collections.Generic.Dictionary<string, int> { ["game:fruit-blueberry"] = 100 });
    VintageTowns.Core.Sleep.SleepDecline.TakeFood(stock, c => 0.1, 3);
    Check("someone leaving takes three days' food", stock.Stock["game:fruit-blueberry"] == 70);
}

{
    var posts = VintageTowns.Core.Graveyard.Fence(VintageTowns.Core.Graveyard.Depth(2)).ToList();
    Check("a graveyard is fenced all round with one gate, and grows a row at a time",
        VintageTowns.Core.Graveyard.Depth(2) == 7 && VintageTowns.Core.Graveyard.Depth(10) == 9 && VintageTowns.Core.Graveyard.Depth(99) == VintageTowns.Core.Graveyard.MostDepth
        && posts.Count == 24 && posts.Count(p => p.gate) == 1 && VintageTowns.Core.Graveyard.Spot(4) == (3, 3));
    var yardTown = new VintageTowns.Core.Data.TownData();
    var late = new VintageTowns.Core.Data.NpcData { Id = "z", Name = "Ada" };
    yardTown.Npcs.Add(late);
    VintageTowns.Core.TownRegistry.RemoveDead(yardTown, late, 12, "hunger");
    Check("the dead are written down for the graveyard", yardTown.Graves.Count == 1 && yardTown.Graves[0].Cause == "hunger" && !yardTown.Graves[0].Marked);
}

{
    Check("a ruin wears once as it falls and again each year", VintageTowns.Core.Ruins.Stage(0, 500, 100) == 0 && VintageTowns.Core.Ruins.Stage(10, 10, 100) == 1
        && VintageTowns.Core.Ruins.Stage(10, 215, 100) == 3 && VintageTowns.Core.Ruins.Stage(10, 9999, 100) == VintageTowns.Core.Ruins.MostStages);
    int early = 0, late = 0, back = 0;
    for (int x = 0; x < 1000; x++)
    {
        bool one = VintageTowns.Core.Ruins.Gone(x, 110, 7, 1, 0.4), three = VintageTowns.Core.Ruins.Gone(x, 110, 7, 3, 0.4);
        if (one) early++;
        if (three) late++;
        if (one && !three) back++;
    }
    Check("more of a ruin goes each year and nothing comes back", early > 300 && early < 500 && late > 700 && back == 0);
    var dice = new System.Random(5);
    Check("settlers wait one to three years, and only good land draws them",
        Enumerable.Range(0, 50).Select(_ => VintageTowns.Core.Ruins.ResettleDay(10, 100, dice)).All(d => d >= 110 && d <= 310)
        && VintageTowns.Core.Ruins.GoodSite(true, true, false) && !VintageTowns.Core.Ruins.GoodSite(false, true, false));
}

{
    var far = new VintageTowns.Core.Data.TownData { Name = "Oak", Center = new VintageTowns.Core.Data.BlockCoord(1000, 100, 0) };
    far.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "1" });
    VintageTowns.Core.Sightings.Note(far, "me", 5);
    VintageTowns.Core.Sightings.Note(far, "me", 7);
    far.Npcs.Clear();
    var list = VintageTowns.Core.Sightings.List(new[] { far }, "me", 0, 0, 9);
    Check("a found town is listed as it was when last seen", far.Seen.Count == 1 && list.Contains("Oak: 1000 blocks east") && list.Contains("2 days ago: 1 person")
        && VintageTowns.Core.Sightings.List(new[] { far }, "you", 0, 0, 9).StartsWith("You have not") && VintageTowns.Core.Sightings.Heading(0, -5) == "north");
}

{
    var quill = new VintageTowns.Core.Data.TownData { Name = "Quill" };
    var honest = new VintageTowns.Core.Data.NpcData { Id = "h0", Name = "Ash" };
    for (int i = 0; VintageTowns.Core.Chronicle.Honesty(honest.Id) != 2; i++) honest.Id = "h" + i;
    var vain = new VintageTowns.Core.Data.NpcData { Id = "v0", Name = "Bram" };
    for (int i = 0; VintageTowns.Core.Chronicle.Honesty(vain.Id) != 0; i++) vain.Id = "v" + i;
    TownRegistry.Record(quill, 3, "Ash had 2 children.");
    TownRegistry.Record(quill, 4, "Cory died", lasting: true);
    var plain = VintageTowns.Core.Chronicle.Year(quill, honest, 0, 100);
    var boast = VintageTowns.Core.Chronicle.Year(quill, vain, 0, 100);
    Check("an honest leader writes what happened and a boastful one does not", plain.Text.Contains("Cory died") && plain.Text.Contains("2 children")
        && !boast.Text.Contains("Cory") && boast.Text.Contains("6 children") && boast.Text.Contains("By my counsel"));
    quill.Npcs.Add(honest);
    var dice = new System.Random(2);
    Check("the first vote writes no book", VintageTowns.Core.Chronicle.Turn(quill, 10, 100, dice) == null && quill.LeaderId == honest.Id);
    var book = VintageTowns.Core.Chronicle.Turn(quill, 110, 100, dice);
    Check("each year's end is written by its leader, once", book is { Year: 0 } && quill.Books.Count == 1 && VintageTowns.Core.Chronicle.Turn(quill, 111, 100, dice) == null);
    VintageTowns.Core.Chronicle.Stock(quill, dice, 3);
    Check("other books join it on the shelf, none twice", quill.Books.Count == 4 && quill.Books.Select(b => b.Title).Distinct().Count() == 4);
}

{
    var waiting = new[] { (id: "a", behind: 1, away: 2.0), (id: "b", behind: 3, away: 30.0), (id: "c", behind: 9, away: 30.0), (id: "d", behind: 0, away: 0.0) };
    string Order(bool slow) => string.Join("", VintageTowns.Core.Sleep.SleepQueue.Due(waiting, t => t.behind, t => t.away, slow).Select(t => t.id));
    Check("far towns are caught up furthest behind first, and weekly when the server is slowed", Order(false) == "cba" && Order(true) == "ca");
}

{
    var sprawl = new VintageTowns.Core.Data.TownData { Center = new VintageTowns.Core.Data.BlockCoord(5000, 100, 5000) };
    for (int i = 0; i < 400; i++) sprawl.Supplies.Add(new VintageTowns.Core.SupplyNote { X = 5000 + i, Z = 5000, Kind = VintageTowns.Core.SupplyKind.Reeds });
    sprawl.Supplies.Add(new VintageTowns.Core.SupplyNote { X = 5300, Z = 5000, Kind = VintageTowns.Core.SupplyKind.Flint });
    sprawl.Supplies.Add(new VintageTowns.Core.SupplyNote { X = 5000, Z = 5600, Kind = VintageTowns.Core.SupplyKind.Flint });
    VintageTowns.Core.SupplyLog.Trim(sprawl);
    Check("a town forgets supplies it would never walk to", sprawl.Supplies.Count == VintageTowns.Core.SupplyLog.Remembered + 1
        && sprawl.Supplies.Where(n => n.Kind == VintageTowns.Core.SupplyKind.Reeds).Max(n => n.X) == 5149);
}

{
    int made = 0;
    VintageTowns.Core.Data.TownData Founded()
    {
        var t = new VintageTowns.Core.Data.TownData { Name = "Elder", Id = "e" };
        t.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "f" + made++, Name = "Ada" });
        t.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "f" + made++, Name = "Bo" });
        TownRegistry.Record(t, 5000, "Founded", lasting: true);
        return t;
    }
    var elder = Founded();
    VintageTowns.Core.Data.NpcData MakePast()
    {
        var n = new VintageTowns.Core.Data.NpcData { Id = "n" + made++, Name = "P" + made };
        elder.Npcs.Add(n);
        return n;
    }
    int fell = VintageTowns.Core.Past.Run(elder, 5000, 100, 12, false, 12, new System.Random(3), MakePast);
    var histories = elder.Books.Where(b => b.Kind == "history").ToList();
    Check("a past leaves people, a dated history and a book for each finished year", fell == 0 && elder.FoundedTotalDays == 3800
        && elder.Npcs.Count is >= 3 and <= 12 && histories.Count == 12 && histories[0].Title == "Elder, year 1" && histories[11].Title == "Elder, year 12"
        && elder.History.First().Text == "Founded" && elder.History.Zip(elder.History.Skip(1)).All(p => p.First.TotalDays <= p.Second.TotalDays)
        && elder.History.All(h => h.TotalDays >= 3800 && h.TotalDays < 5000));
    Check("a past carries on into the present with no book written twice", VintageTowns.Core.Chronicle.Turn(elder, 5001, 100, new System.Random(1)) == null
        && elder.Books.Count(b => b.Kind == "history") == 12 && elder.Books.Count == 15);
    elder = Founded();
    fell = VintageTowns.Core.Past.Run(elder, 5000, 100, 8, true, 12, new System.Random(4), MakePast);
    int alive = elder.Npcs.Count;
    VintageTowns.Core.Past.Fall(elder, fell, new System.Random(4));
    Check("a ruin's past ends with its people buried or gone", fell > 4200 + 300 && fell < 5000 && alive >= 3 && elder.Npcs.Count == 0
        && elder.Fallen == fell && elder.Graves.Count + elder.Camped.Count >= alive);
    var dice = new System.Random(9);
    Check("towns near spawn are young and far ones may be old",
        Enumerable.Range(0, 200).All(_ => VintageTowns.Core.Past.Years(500, 8000, dice) is >= 1 and <= 5)
        && Enumerable.Range(0, 200).Max(_ => VintageTowns.Core.Past.Years(9000, 8000, dice)) > 15);
}

{
    var poor = new VintageTowns.Core.Data.TownData { Id = "poor", Name = "Poor", Center = new VintageTowns.Core.Data.BlockCoord(1000, 100, 1000) };
    var at = VintageTowns.Core.Leavers.Spot(poor);
    double away = System.Math.Sqrt(System.Math.Pow(at.x - 1000, 2) + System.Math.Pow(at.z - 1000, 2));
    for (int i = 0; i < 10; i++) VintageTowns.Core.Leavers.Join(poor, new VintageTowns.Core.Data.NpcData { Id = "c" + i, Name = "Dee" + i, Child = i == 0 });
    Check("leavers with nowhere to go make a camp out from the town, with room for some", away is >= 149 and <= 301 && poor.Camped.Count == 10
        && poor.Outcasts!.People.Count == VintageTowns.Core.Leavers.Most && VintageTowns.Core.Leavers.Spot(poor).Equals(at));
    Check("about one in four there are rough folk, never a child", !poor.Outcasts!.People[0].Rough
        && System.Linq.Enumerable.Range(0, 400).Count(i => VintageTowns.Core.Leavers.Rough("r" + i)) is > 60 and < 140);
    poor.Camped.Remove("Dee3");
    VintageTowns.Core.Leavers.Sync(poor);
    Check("someone who goes back to settle leaves the camp", poor.Outcasts.People.Count == 7 && poor.Outcasts.People.All(p => p.Name != "Dee3")
        && VintageTowns.Core.Leavers.Says(poor.Outcasts.People[0], "Poor").Length > 0);
}

{
    var camp = new VintageTowns.Core.Data.OutcastCampData();
    for (int i = 0; i < 4; i++) camp.People.Add(new VintageTowns.Core.Data.CamperData { Id = "k" + i, Name = "Kit" + i });
    VintageTowns.Core.CampLife.Live(camp, 100, false, false, 500);
    Check("a new camp lives its first day", camp.Lived == 1 && camp.Day == 100 && camp.Stores.Count > 0);
    VintageTowns.Core.CampLife.Live(camp, 140, false, false, 500);
    int lived = camp.Lived;
    Check("with nobody near, a camp rests once it has a few days' food", VintageTowns.Core.CampLife.Settled(camp, 500) && lived is > 2 and < 30);
    VintageTowns.Core.CampLife.Live(camp, 150, true, false, 500);
    Check("with someone near it goes on, and keeps no more than it can", camp.Lived == lived + 10 && VintageTowns.Core.CampLife.FoodDays(camp, 500) <= VintageTowns.Core.CampLife.MostDays + 1);
    double full = VintageTowns.Core.CampLife.FoodDays(camp, 500);
    VintageTowns.Core.CampLife.Live(camp, 156, true, true, 500);
    Check("on half rations winter hunting only holds the stores where they are", VintageTowns.Core.CampLife.FoodDays(camp, 500) <= full + 0.01);

    var meat = VintageTowns.Core.CampLife.Meat;
    camp.Stores[meat] = 10; camp.Shown[meat] = 10;
    VintageTowns.Core.CampLife.Counted(camp, meat, 4);
    bool taken = camp.Stores[meat] == 4;
    VintageTowns.Core.CampLife.Counted(camp, meat, 9);
    Check("what is taken from the vessel is gone and what is put in is theirs", taken && camp.Stores[meat] == 9);

    var home = new VintageTowns.Core.Data.TownData { Id = "home", Name = "Home" };
    var host = new VintageTowns.Core.Data.TownData { Id = "host", Name = "Host", FoodDaysNow = 60 };
    host.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "h1", Name = "Hal" });
    host.Beds.Add(new VintageTowns.Core.Data.BlockCoord(1, 100, 1));
    host.Beds.Add(new VintageTowns.Core.Data.BlockCoord(2, 100, 1));
    VintageTowns.Core.Leavers.Join(home, new VintageTowns.Core.Data.NpcData { Id = "w", Name = "Wen", Family = "Ash" }, foodDays: 3);
    Check("a leaver brings their food to the camp", home.Outcasts!.Stores[meat] == 6);
    Check("a town with a spare bed and a winter's food can shelter", VintageTowns.Core.CampLife.CanShelter(host, 27) && VintageTowns.Core.CampLife.FreeBeds(host) == 2);
    var guest = VintageTowns.Core.CampLife.Shelter(host, home, home.Outcasts.People[0]);
    Check("a guest is taken in until spring, with a bed and no match made", host.Npcs.Count == 2 && guest.Guest == "home" && guest.HasBed
        && !VintageTowns.Core.Couples.Ready(guest) && home.Outcasts.People.Count == 0 && home.Camped.Count == 0);
    VintageTowns.Core.CampLife.Return(host, home, guest);
    Check("and goes back to the camp", host.Npcs.Count == 1 && home.Outcasts.People.Count == 1 && home.Camped.Count == 1 && guest.Guest == ""
        && home.Outcasts.People[0].Name == "Wen Ash");
}

{
    var stand = new VintageTowns.Core.Data.TownData();
    stand.Site = new VintageTowns.Core.Data.BuildSiteData { Building = "library", Level = 100 };
    bool finished = stand.Standing().Count == 1;
    stand.Site.Stakes.Add(new VintageTowns.Core.Data.BlockCoord(0, 101, 0));
    Check("the latest building counts once its stakes are up, not before", finished && stand.Standing().Count == 0);
}

// --- feet on the slope of a roof
Check("standing low on a roof slope is not a fall", !VintageTowns.Core.Walking.Footing.Fell(118, 117, 116.56));
Check("two blocks down from the way they came is a fall", VintageTowns.Core.Walking.Footing.Fell(118, 117, 115.0));
Check("the step up off a roof slope is more than a jump", VintageTowns.Core.Walking.Footing.TooHighToJump(118, 116.56));
Check("an ordinary step up is not", !VintageTowns.Core.Walking.Footing.TooHighToJump(118, 117.0));

// --- winter shelter, rationing, and leaving a watched town
{
    var host = new VintageTowns.Core.Data.TownData { Id = "h", FoodDaysNow = 30 };
    host.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "a", Name = "A" });
    host.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "b", Name = "B" });
    host.Beds.Add(new VintageTowns.Core.Data.BlockCoord(1, 100, 1));
    host.Beds.Add(new VintageTowns.Core.Data.BlockCoord(2, 100, 1));
    host.Beds.Add(new VintageTowns.Core.Data.BlockCoord(3, 100, 1));
    Check("a town shelters only with food to see a newcomer through the winter too", !VintageTowns.Core.CampLife.CanShelter(host, 27) && VintageTowns.Core.CampLife.CanShelter(host, 20));
    Check("winter left: all of it in autumn, what remains in January, on a nine day month",
        VintageTowns.Core.CampLife.WinterDays(80, 9, false) == 27 && VintageTowns.Core.CampLife.WinterDays(4, 9, false) == 14);
    var guest = new VintageTowns.Core.Data.NpcData { Id = "g", Guest = "camp" };
    var own = new VintageTowns.Core.Data.NpcData { Id = "o" };
    VintageTowns.Core.Needs.SetHunger(guest, 1, 100); VintageTowns.Core.Needs.SetHunger(own, 1, 100);
    VintageTowns.Core.Needs.Eat(guest, 300, 1000, 100); VintageTowns.Core.Needs.Eat(own, 300, 1000, 100);
    Check("a camper's food goes twice as far", System.Math.Abs(VintageTowns.Core.Needs.Hunger(guest, 100) - 0.4) < 1e-6
        && System.Math.Abs(VintageTowns.Core.Needs.Hunger(own, 100) - 0.7) < 1e-6 && VintageTowns.Core.Births.Appetite(guest) == 0.5);

    var starving = new VintageTowns.Core.Data.TownData { Id = "s", Name = "Starve" };
    for (int i = 0; i < 40; i++) starving.Npcs.Add(new VintageTowns.Core.Data.NpcData { Id = "p" + i, Name = "P" + i, DaysShort = 3 });
    var none = VintageTowns.Core.Sleep.SleepDecline.Awake(starving, 10, new System.Random(1), 2);
    Check("with food in the stores nobody leaves a watched town, however hungry", none.left.Count == 0 && none.died.Count == 0);
    var some = VintageTowns.Core.Sleep.SleepDecline.Awake(starving, 10, new System.Random(1), 0.2);
    Check("with the stores empty the hungry give up", some.left.Count > 0 && starving.Npcs.Count == 40 - some.left.Count);
}

{
    var none = new List<string>();
    var bare = VintageTowns.Core.NoticeBoard.Requests(new Dictionary<string, int>(), true, true, none);
    Check("notice board: five requests at most", bare.Count == VintageTowns.Core.NoticeBoard.Shown);
    Check("notice board: short of food, it asks for food first, two kinds of it", VintageTowns.Core.Market.Of(bare[0].Kind)!.Food && VintageTowns.Core.Market.Of(bare[1].Kind)!.Food && bare.Count(r => VintageTowns.Core.Market.Of(r.Kind)!.Food) == 2);
    Check("notice board: then what the building wants", VintageTowns.Core.NoticeBoard.Building.Contains(bare[2].Kind));
    Check("notice board: no tools asked for unless wanted", bare.All(r => r.Kind != "axe-"));
    var axe = VintageTowns.Core.NoticeBoard.Requests(new Dictionary<string, int>(), false, false, new List<string> { "axe-" });
    Check("notice board: a wanted tool comes first, one of them", axe[0].Kind == "axe-" && axe[0].Amount == 1);
    var full = VintageTowns.Core.Market.Goods.ToDictionary(g => g.Kind + "x", g => g.Keep);
    Check("notice board: nothing asked of a town that has enough", VintageTowns.Core.NoticeBoard.Requests(full, false, true, none).Count == 0);
    Check("notice board: pays better than the stall", bare.All(r => r.Gears > r.Amount / VintageTowns.Core.Market.Of(r.Kind)!.Lot * VintageTowns.Core.Market.Pays(new Dictionary<string, int>(), r.Kind)!.Value));
    Check("notice board: stores said in words", VintageTowns.Core.NoticeBoard.Words(0, 32) == "none" && VintageTowns.Core.NoticeBoard.Words(10, 32) == "a little" && VintageTowns.Core.NoticeBoard.Words(32, 32) == "enough" && VintageTowns.Core.NoticeBoard.Words(60, 32) == "plenty");
}

{
    TownData Folk(params string[] ids) { var liked = new TownData { Id = "plain" }; foreach (var id in ids) liked.Npcs.Add(new NpcData { Id = id }); return liked; }
    var id0 = Enumerable.Range(0, 100).Select(i => "t" + i).First(i => VintageTowns.Core.Standing.Welcome(i) == 0);
    var liked = Folk("a", "b"); liked.Id = id0;
    Check("standing: a stranger in a plain town", VintageTowns.Core.Standing.Word(VintageTowns.Core.Standing.Of(liked, "p")) == "Stranger");
    Check("standing: some towns are warm and some cold", Enumerable.Range(0, 100).Select(i => VintageTowns.Core.Standing.Welcome("t" + i)).Distinct().Count() == 3);
    var got = VintageTowns.Core.Standing.Earn(liked, "p", VintageTowns.Core.Deed.Gift, 100, 3, 1);
    Check("standing: a day's gifts are capped", got == 4 && VintageTowns.Core.Standing.Earn(liked, "p", VintageTowns.Core.Deed.Gift, 100, 3, 1) == 0);
    Check("standing: and count again the next day", VintageTowns.Core.Standing.Earn(liked, "p", VintageTowns.Core.Deed.Gift, 100, 3, 2) == 4);
    for (int d = 3; d < 60; d++) { VintageTowns.Core.Standing.Earn(liked, "p", VintageTowns.Core.Deed.Gift, 100, 3, d); VintageTowns.Core.Standing.Earn(liked, "p", VintageTowns.Core.Deed.Quest, 100, 3, d); }
    double high = VintageTowns.Core.Standing.Of(liked, "p");
    Check("standing: gifts and quests reach the top slowly, never past it", high > 80 && high <= 100);
    liked.Npcs.Add(new NpcData { Id = "new" });
    Check("standing: a newcomer waters it down", VintageTowns.Core.Standing.Of(liked, "p") < high - 20);
    liked.Npcs.Add(new NpcData { Id = "kid", Parents = new List<string> { "a", "b" } });
    Check("standing: a grown child starts with half their parents' view", Math.Abs(VintageTowns.Core.Standing.Opinion(liked, liked.Npcs[^1], "p") - liked.Npcs[0].Opinions["p"] / 2) < 0.01);

    var wronged = Folk("a", "b"); wronged.Id = id0;
    var at = new BlockCoord(1, 2, 3);
    wronged.Wrongs.Add(new VintageTowns.Core.Wrong { Player = "p", Block = true, Code = "game:planks", Count = 5, At = at, Hours = 10 });
    VintageTowns.Core.Standing.Judge(wronged, 10.5, 1, _ => false);
    Check("standing: nothing is held against you for an hour", VintageTowns.Core.Standing.Of(wronged, "p") == 0);
    VintageTowns.Core.Standing.Judge(wronged, 11, 1, _ => false);
    Check("standing: then it counts", VintageTowns.Core.Standing.Of(wronged, "p") == -5);
    Check("standing: putting it back restores three quarters", VintageTowns.Core.Standing.Amend(wronged, "p", true, "game:planks", 5) == 5 && Math.Abs(VintageTowns.Core.Standing.Of(wronged, "p") + 1.25) < 0.01);
    wronged.Wrongs.Add(new VintageTowns.Core.Wrong { Player = "p", Code = "game:bread", Count = 4, Worth = 4, Hours = 20 });
    Check("standing: put back in time, it never counted", VintageTowns.Core.Standing.Amend(wronged, "p", false, "game:bread", 6) == 4 && wronged.Wrongs.Count == 0);
    wronged.Wrongs.Add(new VintageTowns.Core.Wrong { Player = "q", Code = "game:bread", Count = 4, Worth = 400, Hours = 20 });
    VintageTowns.Core.Standing.Judge(wronged, 20.1, 1, _ => true);
    Check("standing: leaving town settles it, and theft costs at most 30 a day", VintageTowns.Core.Standing.Of(wronged, "q") == -30);

    var harmed = Folk("victim", "widow", "other"); harmed.Id = id0; harmed.Npcs[0].PartnerId = "widow";
    VintageTowns.Core.Standing.Struck(harmed, "p", harmed.Npcs[0]);
    Check("standing: the one struck minds most", harmed.Npcs[0].Opinions["p"] == -30 && harmed.Npcs[2].Opinions["p"] == -10);
    var victim = harmed.Npcs[0]; harmed.Npcs.RemoveAt(0);
    VintageTowns.Core.Standing.Killed(harmed, "p", victim, 30);
    for (int d = 1; d < 29; d++) VintageTowns.Core.Standing.Earn(harmed, "p", VintageTowns.Core.Deed.Quest, 100, 3, d);
    Check("standing: no gift lifts a killer past Wary for a season", VintageTowns.Core.Standing.Of(harmed, "p") <= -5);
    for (int d = 40; d < 200; d++) VintageTowns.Core.Standing.Earn(harmed, "p", VintageTowns.Core.Deed.Quest, 100, 3, d);
    Check("standing: and the family never forgives beyond it", harmed.Npcs[0].Opinions["p"] <= -5 && harmed.Npcs[1].Opinions["p"] > 30);
}

{
    var id0 = Enumerable.Range(0, 100).Select(i => "t" + i).First(i => VintageTowns.Core.Standing.Welcome(i) == 0);
    var giving = new TownData { Id = id0 }; giving.Npcs.Add(new NpcData { Id = "a" });
    VintageTowns.Core.Standing.Give(giving, "p", "bread-spelt-perfect", 8, 3, false, 5, 1);
    double up = VintageTowns.Core.Standing.Of(giving, "p");
    Check("standing: bread given when badly needed counts", up > 3 && up <= 4);
    VintageTowns.Core.Standing.Take(giving, "p", "bread-spelt-perfect", 8, 6);
    Check("standing: taking your own gift back only undoes it", Math.Abs(VintageTowns.Core.Standing.Of(giving, "p")) < 0.01 && giving.Wrongs.Count == 0);
    VintageTowns.Core.Standing.Take(giving, "p", "bread-spelt-perfect", 1, 6);
    VintageTowns.Core.Standing.Give(giving, "p", "bread-spelt-perfect", 1, 3, false, 6.5, 1);
    VintageTowns.Core.Standing.Judge(giving, 20, 1, _ => false);
    Check("standing: a loaf taken and returned costs nothing", Math.Abs(VintageTowns.Core.Standing.Of(giving, "p")) < 0.01);
    Check("standing: worth goes by market price", VintageTowns.Core.Standing.Worth("log-placed-oak-ud", 4) == 2 && VintageTowns.Core.Standing.Worth("axe-flint", 1) == 6);
}

// ---- Talk and personal wants
{
    var root = AppContext.BaseDirectory;
    while (!System.IO.Directory.Exists(System.IO.Path.Combine(root, "VintageTowns", "assets"))) root = System.IO.Path.GetDirectoryName(root.TrimEnd('/', '\\'))!;
    var assets = System.IO.Path.Combine(root, "VintageTowns", "assets", "vintagetowns");
    var lines = System.Text.Json.JsonSerializer.Deserialize<List<TalkLine>>(System.IO.File.ReadAllText(System.IO.Path.Combine(assets, "config", "talk.json")),
        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    var words = System.IO.File.ReadAllText(System.IO.Path.Combine(assets, "lang", "en.json"));
    Check("talk: every line has words", lines.All(l => words.Contains($"\"talk-{l.Id}\"")));
    Check("talk: no two lines share an id", lines.Select(l => l.Id).Distinct().Count() == lines.Count);
    var jobNames = typeof(Jobs).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
    Check("talk: lines ask only for things that exist", lines.All(l => (l.Job == null || jobNames.Contains(l.Job))
        && (l.AtLeast == null || l.AtLeast == "Hated" || Standing.Rank(l.AtLeast) > 0) && (l.AtMost == null || l.AtMost == "Hated" || Standing.Rank(l.AtMost) > 0)));
    var plain = new TalkFacts("", "steady", 0, 10, "summer", false, false, false, false, false, false);
    string[] topics = { Talk.Greet, Talk.How, Talk.Work, Talk.Help, Talk.News, Talk.Place };
    Check("talk: there is always something to say", topics.All(t => new[] { -100.0, -40, -10, 0, 20, 40, 60, 90 }.Where(o => Talk.Open(t, o))
        .All(o => Talk.Pick(lines, t, plain with { Opinion = o }, new(), 0.5) != null)));
    Check("talk: a child always has something", Talk.Pick(lines, Talk.Greet, plain with { Child = true }, new(), 0.5) != null
        && Talk.Pick(lines, Talk.How, plain with { Child = true }, new(), 0.5) != null);
    var heard = new List<string>();
    var spoken = Enumerable.Range(0, 5).Select(_ => Talk.Pick(lines, Talk.How, plain, heard, 0.0)!.Id).ToList();
    Check("talk: lines are not repeated while there are others", spoken.Distinct().Count() == 5);
    var hungry = plain with { Hungry = true };
    Check("talk: what presses is likelier to be said", Enumerable.Range(0, 100)
        .Count(i => Talk.Pick(lines, Talk.How, hungry, new(), i / 100.0)!.Hungry == true) > 30);
    Check("talk: nothing untrue is said", Enumerable.Range(0, 100).All(i => Talk.Fits(Talk.Pick(lines, Talk.How, plain, new(), i / 100.0)!, plain)));
    Check("talk: a stranger is not told the news", Talk.Open(Talk.Work, 0) && !Talk.Open(Talk.News, 0) && Talk.Open(Talk.News, 15) && !Talk.Open(Talk.How, -90));

    var who = new NpcData { Id = "w1", Job = Jobs.Woodcutter };
    var wanted = Enumerable.Range(0, 20).Select(d => Wants.Choose(who, false, _ => false, d * Wants.Lasts)).ToList();
    Check("wants: a woodcutter wants now a metal axe, now food they like",
        wanted.Contains("tool:axe") && wanted.Any(w => w.StartsWith("food:") && Tastes.Of("w1").Contains(w.Substring(5))));
    Check("wants: no tool is wanted where the town has one", Enumerable.Range(0, 20).All(d => !Wants.Choose(who, false, _ => true, d * Wants.Lasts).StartsWith("tool:")));
    Check("wants: the bereaved want flowers", Wants.Current(who, true, _ => false, 5) == Wants.Flowers);
    Check("wants: one want is held for a while", Wants.Current(who, false, _ => false, 8) == Wants.Flowers);
    Wants.Met(who, 9);
    Check("wants: once met there is nothing for a few days", Wants.Current(who, false, _ => false, 10) == "" && Wants.Current(who, false, _ => false, 15) != "");
    Check("wants: only the right things do", Wants.Accepts("flowers", "flower-cornflower-free") && Wants.Accepts("food:rye", "bread-rye-perfect")
        && !Wants.Accepts("food:rye", "bread-spelt-perfect") && Wants.Accepts("tool:axe", "axe-felling-copper") && !Wants.Accepts("tool:axe", "axe-flint"));

    var liking = new TownData { Id = "plain-favour" };
    liking.Npcs.Add(new NpcData { Id = "a" }); liking.Npcs.Add(new NpcData { Id = "b" });
    double wasA = Standing.Opinion(liking, liking.Npcs[0], "p"), wasB = Standing.Opinion(liking, liking.Npcs[1], "p");
    Standing.Favour(liking, "p", liking.Npcs[0], 1);
    Check("wants: a favour is felt most by the one it was for",
        Standing.Opinion(liking, liking.Npcs[0], "p") - wasA > Standing.Opinion(liking, liking.Npcs[1], "p") - wasB
        && Standing.Opinion(liking, liking.Npcs[1], "p") > wasB);
    for (int i = 0; i < 5; i++) Standing.Favour(liking, "p", liking.Npcs[0], 1);
    Check("wants: favours are capped by the day", Standing.Opinion(liking, liking.Npcs[0], "p") - wasA <= 12.01);
}

// ---- Joining a town and buying lots
{
    var id0 = Enumerable.Range(0, 100).Select(i => "t" + i).First(i => Standing.Welcome(i) == 0);
    var home = new TownData { Id = id0 };
    foreach (var id in new[] { "a", "b", "c" }) home.Npcs.Add(new NpcData { Id = id, Name = id.ToUpper() });
    void Think(float a, float b, float c) { home.Npcs[0].Opinions["p"] = a; home.Npcs[1].Opinions["p"] = b; home.Npcs[2].Opinions["p"] = c; }

    Think(20, 20, 20);
    Check("join: only the well liked may ask", Membership.MayNotAsk(home, "p", 1, 4, 0, 1) != null);
    Think(40, 40, 10);
    Check("join: the liked may", Membership.MayNotAsk(home, "p", 1, 4, 0, 1) == null);
    Check("join: nobody may sit at two fires", Membership.MayNotAsk(home, "p", 1, 4, 1, 1) != null);
    Check("join: the vote is that evening", Membership.VoteTime(3.2) > 3.7 && Membership.VoteTime(3.2) < 3.9 && Membership.VoteTime(3.9) > 4.7);
    Membership.Ask(home, "p", "Pat", 1.2);
    Check("join: asking twice is no use", Membership.MayNotAsk(home, "p", 1.3, 4, 0, 1) != null);
    var (yes, _) = Membership.Vote(home, home.Members[0], 1.8);
    Check("join: two of three is enough", yes && Membership.Belongs(home, "p"));
    Check("join: a full town takes no more", Membership.MayNotAsk(home, "q", 2, 1, 0, 1) != null);

    home.Members.Clear();
    Think(70, 20, 20);
    Membership.Ask(home, "p", "Pat", 1.2);
    var (no, why) = Membership.Vote(home, home.Members[0], 1.8);
    Check("join: a refusal names who and why", !no && why.Contains("B says we do not know you"));
    Check("join: and it is some days before asking again",
        Membership.MayNotAsk(home, "p", 3, 4, 0, 1)!.Contains("Ask again") && Membership.MayNotAsk(home, "p", 7, 4, 0, 1) == null);
    home.Wrongs.Add(new Wrong { Player = "p", Block = true, Judged = true });
    Membership.Ask(home, "p", "Pat", 8);
    Check("join: a broken thing is remembered as the reason", Membership.Vote(home, home.Members[0], 8.8).said.Contains("what you broke"));

    var square = new VintageTowns.Core.Layout.Rect(-12, -12, 25, 25);
    var taken = new List<VintageTowns.Core.Layout.Rect> { square, new(-40, -40, 80, 20) };
    var gaps = Membership.Gaps(square, taken, VintageTowns.Core.Layout.LotSize.Small, _ => true, 48);
    Check("lots: places are offered clear of the town and of each other", gaps.Count == 3
        && gaps.All(g => !taken.Any(t => t.Overlaps(g, 1))) && gaps.All(g => gaps.All(o => o == g || !o.Overlaps(g, 8))));
    Check("lots: unusable ground is not offered", Membership.Gaps(square, taken, VintageTowns.Core.Layout.LotSize.Small, _ => false, 48).Count == 0);
    Check("lots: prices go by size, and bare costs less", Membership.Price(VintageTowns.Core.Layout.LotSize.Medium, true) == 15
        && Membership.Price(VintageTowns.Core.Layout.LotSize.Small, false) < Membership.Price(VintageTowns.Core.Layout.LotSize.Small, true));

    var member = Membership.Of(home, "p")!; member.Joined = true;
    member.Lots.Add(new PlayerLot { Area = new RectData { X = 20, Z = 20, Width = 12, Depth = 14 }, Size = 1, Hut = true });
    Check("lots: one of each size", Membership.Holds(member, VintageTowns.Core.Layout.LotSize.Medium) && !Membership.Holds(member, VintageTowns.Core.Layout.LotSize.Large));
    Check("lots: a paid-for hut is wanted", VintageTowns.Core.Building.BuildOrder.Wanted(home, false).Contains("memberhut"));
    home.Built.Add(new BuildSiteData { Building = "memberhut", Area = new RectData { X = 22, Z = 22, Width = 7, Depth = 7 } });
    Check("lots: and not wanted once it stands", Membership.AwaitingHut(home) == null);
    var bed = new BlockCoord(23, 100, 23);
    home.Npcs[0].HasHome = false;
    Check("lots: nobody of the town sleeps in a player's bed", !Households.MaySleep(home, home.Npcs[0], bed) && Households.MaySleep(home, home.Npcs[0], new BlockCoord(0, 100, 0)));
}

Console.WriteLine(failed == 0 ? "\nAll passed." : $"\n{failed} failed.");
return failed == 0 ? 0 : 1;

class TestLand : VintageTowns.Core.Layout.ILandSource
{
    readonly Dictionary<(int, int), VintageTowns.Core.Layout.Column> cols = new();
    public void Raise(int x, int z, int h, int soil) => cols[(x, z)] = new VintageTowns.Core.Layout.Column { Known = true, Height = h, Ground = VintageTowns.Core.Layout.Ground.Soil, SoilDepth = soil };
    public void Set(int x, int z, int h) => cols[(x, z)] = new VintageTowns.Core.Layout.Column { Known = true, Height = h, Ground = VintageTowns.Core.Layout.Ground.Soil };
    public void SetWater(int x, int z, int h, int depth) { var c = cols[(x, z)]; c.Height = h; c.WaterDepth = depth; cols[(x, z)] = c; }
    public void SetCover(int x, int z, VintageTowns.Core.Layout.Cover cover) { var c = cols[(x, z)]; c.Cover |= cover; cols[(x, z)] = c; }
    public void Unload(int x, int z) => cols[(x, z)] = default;
    public VintageTowns.Core.Layout.Column Sample(int x, int z) => cols.TryGetValue((x, z), out var c) ? c : default;
}

// Flat land with one ladder shaft in it, however far it goes
class ShaftLand : VintageTowns.Core.Walking.IWalkWorld
{
    readonly int sx, sz, depth;
    public ShaftLand(int sx, int sz, int depth) { this.sx = sx; this.sz = sz; this.depth = depth; }
    public VintageTowns.Core.Walking.Cell At(int x, int y, int z) =>
        y >= 0 ? VintageTowns.Core.Walking.Cell.Air
        : x == sx && z == sz && y >= -depth ? VintageTowns.Core.Walking.Cell.Ladder : VintageTowns.Core.Walking.Cell.Solid;
}

class DigGrid : Grid, VintageTowns.Core.Walking.IDigWorld
{
    public bool Soft;
    public bool CanDig(int x, int y, int z) => Soft && At(x, y, z) == VintageTowns.Core.Walking.Cell.Solid;
    public bool CanPlace(int x, int y, int z) => At(x, y, z) == VintageTowns.Core.Walking.Cell.Air;
}

class Grid : VintageTowns.Core.Walking.IWalkWorld
{
    readonly Dictionary<(int, int, int), VintageTowns.Core.Walking.Cell> cells = new();
    public void Set(int x, int y, int z, VintageTowns.Core.Walking.Cell c) { if (c == VintageTowns.Core.Walking.Cell.Air) cells.Remove((x, y, z)); else cells[(x, y, z)] = c; }
    public void Fill(int x0, int y0, int z0, int x1, int y1, int z1, VintageTowns.Core.Walking.Cell c)
    { for (int x = x0; x <= x1; x++) for (int y = y0; y <= y1; y++) for (int z = z0; z <= z1; z++) Set(x, y, z, c); }
    public VintageTowns.Core.Walking.Cell At(int x, int y, int z) => cells.TryGetValue((x, y, z), out var c) ? c : VintageTowns.Core.Walking.Cell.Air;
}
