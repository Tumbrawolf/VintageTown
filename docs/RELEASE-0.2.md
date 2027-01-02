# Release 0.2: many towns, living without you

The detailed plan, as agreed with Jess on 2027-01-02. **Numbers marked (pick) are mine** and can be changed; everything else is
your choice or already built. Decision numbers are in [DESIGN.md](DESIGN.md); the background is in [SIMULATION.md](SIMULATION.md).

## 1. Towns that keep working while you are away (built)

- A town sleeps when no player is within the server's distance, and is lived through a day at a time, job by job (661 to 669).
- Asleep it also stakes new buildings, paves roads and sends out scouts and prospectors (670 to 672).
- Couples, children and newcomers carry on (673).
- Still to do: **compare asleep with awake** (676). The same town is run both ways for the same game days with a tally of its
  stores each day; the daily work figures are corrected until the two are within about 15%.

## 2. Decline

Only hunger and cold bring a known town down. Fires, storms and sickness wait for 0.4 (705). A town you have helped is not
protected until 0.3 brings joining and the messenger (709).

- Food goes first to those who never leave, then children, then those who bring food in, then the rest (685).
- **Leaving:** each person decides alone, so families can split (683). After 2 days unfed, a 1 in 5 chance a day (pick).
- A leaver takes about 3 days of food, if there is any, and their bed chest (688).
- They join the nearest living town within 3,000 blocks (pick) that has a free bed and food. Failing that they feed the camps:
  harmless for now, some marked as rough folk (687, 692).
- **Stayers:** about 1 in 4 never leave (686). After 14 days unfed (pick) they may die, 1 in 20 a day (pick), and get a grave.
- A town with nobody left has **fallen**.

**Camps** (719 to 723): a fire, hay lean-tos, a buried storage vessel and a few turnip plots, 150 to 300 blocks out. Food from
hunting and foraging simply arrives. No children and no growth. With nobody near, a camp rests once it has 5 days' food. In
autumn it asks a town with spare longhouse beds to take its people in until spring. The other two kinds of camp (724) wait
for danger in 0.4.

## 3. Ruins

- A fallen town looks worn and broken: roofs part gone, some walls missing, doors off, fields run wild, a little left in the
  chests (680). Books and graves stay.
- It gets worse each year it stands empty: more roof and wall falls, trees and grass take over (691).

## 4. Resettling

- Only good sites come back, judged by water, soil and ore (707); the rest stay ruins.
- Not before a year or two (689): 1 to 3 years, by chance (pick).
- 1 to 5 settlers (706), mostly strangers, now and then someone who lived there before (684).
- They bring a new town's food and tools on top of what is left, and repair what stands (690).
- They stay away while a player is using the ruin, with a bed or chests there (710).

## 5. Many towns

- A town starts living day by day once a player has first come near it (677).
- Server limit on living towns: 300. If the server is slowed, the longest unvisited catch up weekly instead of daily (704).
- Their days are worked a few towns at a time rather than all at midnight (pick).
- A window lists the towns you have found: name, direction and distance, and how it was when you last saw it (703).
- A load test with many towns sets the figures: run 2027-01-02 (729). Four awake towns of 25 take about 30 ms of each 50 ms tick, and a sleeping town about 5 ms for each day. `tools/townrun.ps1 -Name load -Mode load` repeats it; `-Mode profile` records where each tick goes.

## 6. Simulated pasts

- When a town is first seen its past is run: 1 to 5 years near spawn, up to 20 far off (675, 693).
- In those years: hunger and hard winters, fires and storms, sickness, newcomers, couples and children (694).
- A town found is a ruin about 1 time in 6, from the simulation, with a server setting (695).
- Older, successful towns have built more, including a library; young ones a longhouse and a few plots (696).
- What it leaves: people and family lines, graves, history books, worn or added buildings.

## 7. Leader, history books and graves

- A leader is elected every game year from any grown adult; the long-standing and content are more likely (681, 701).
- The leader writes that year's history book. Mostly true but coloured: numbers stretched, credit taken, bad years left out.
  Each leader is more or less honest, and you learn who by comparing with the graves (698).
- Other books on the shelf: folk tales, practical notes, travellers' accounts and personal diaries (699).
- The shelf starts in the longhouse and moves to the **library**, its own small building with shelves and a table (697, 708).
- Partly and fully built towns start with a bookshelf (679).
- Books cannot be taken; **ask the leader** for a copy (682, 702).
- **Graveyard:** a small fenced plot at the edge of town, growing as needed, each grave with a sign of name and year (700).

## 8. Server settings to add

How likely a town found is a ruin; living town limit (300); how far leavers will walk; how many are stayers.

## 9. Build order

| # | Step | Done when |
|---|---|---|
| 1 | Asleep matched to awake | The same town ends within about 15% either way |
| 2 | Decline: hunger, leaving, dying, fallen | A starved test town empties, its holdouts stay |
| 3 | Graveyard and signs | The dead have marked graves |
| 4 | Ruins and resettling | A fallen town can be explored, and one on good land is lived in again |
| 5 | Many towns, the towns window, load test | Many towns keep living without slowing the server |
| 6 | Leader, books, library | A town has a readable shelf and a leader who gives copies |
| 7 | Simulated pasts | A newly found town has people, graves, books and buildings that match its years |
