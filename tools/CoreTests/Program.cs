using System;
using System.Linq;
using System.Reflection;
using ProtoBuf;
using VintageTowns.Core;
using VintageTowns.Core.Data;
using VintageTowns.Core.Persistence;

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

Console.WriteLine(failed == 0 ? "\nAll passed." : $"\n{failed} failed.");
return failed == 0 ? 0 : 1;
