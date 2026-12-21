# Town Planner

> Status: **draft for review (2026-12-19).** Lines marked **[Jess]** are decided.
> Everything else, including every number, is a proposal to tune in play.
> Buildings and how they go up are in [BUILDER.md](BUILDER.md);
> roads, digging, warmth, food and danger are in [TOWN-LIFE.md](TOWN-LIFE.md).

The planner is how a town decides for itself. It turns what the town has into what the town
does, with no player assigning jobs or zones:

```
LEDGER ──▶ NEEDS ──▶ PROJECTS ──▶ JOBS ──▶ townspeople work
what we     what's     what we'll    who does
have/use    short      do about it   what today
   ▲                                          │
   └──────────── stock changes ◀──────────────┘
```

**Rules it must follow**
- Lives in `Core/` and never calls the game. It reads saved data and writes decisions, so the
  same planner can later run unloaded towns.
- Every decision has a reason a player can read ("building a hut: 5 people, 3 beds").
- It never freezes silently. A stuck project says what it's waiting for.

## 1. Ledger

One entry per category of goods: stock, reserved, used per day, produced per day.

- **Categories are data:** food, seeds, logs, sticks, fibre, stone, soil, clay, axes, hoes,
  shovels and so on, matched by item-code patterns in JSON like `gameids.json`.
- **Food is counted in satiety, not items,** so a loaf is worth more than a berry.
- **Reserved goods** belong to a project (hut logs) or a purpose (next season's seeds) and don't
  count as spare. Seeds are eaten only when people are starving.
- **Rates** are averages over the last few days. Stock a player adds or takes is tracked
  separately, so a gift doesn't look like production. Later it can feed standing.
- **Days left** = spare stock ÷ use per day. Needs mostly run on this number.
- Storage in unloaded chunks keeps its last known count; it must not read as empty.

## 2. Needs

Checked once an in-game hour. Each need gets an urgency from 0 to 1:

```
urgency = shortfall × trait weight × leader weight      (clamped to 0–1)
shortfall = 1 − (days left ÷ days wanted)
```

| Need | Measured by | Wanted |
|---|---|---|
| **Food** | Days of food left | 10 days in spring and summer, rising through autumn to the length of winter + 10 |
| **Firewood** | Days of firewood left | 5 days normally, rising through autumn to the length of winter |
| **Shelter** | Beds in enclosed rooms vs. people | One each, plus one spare once food is secure |
| **Tools** | Working tools per active job | One in use, one spare |
| **Materials** | What active projects still lack | All of it |
| **Storage** | Free slots | 20% free |
| **Growth** | All of the above met | Only then: spare housing, roads, upgrades |

- **Emergencies** (food under 3 days, or someone without a bed in winter) interrupt current work.
- **No dithering:** otherwise a new need must beat the current one by 0.2 before plans change.
- Safety, morale and trade join later as new rows.
- **[Jess] Growth also needs land that can feed one more adult for a year.** How much spare food a
  town insists on varies by town and leader. Without this rule most
  simulated towns outgrew their land and collapsed; see SIMULATION.md section 8.

## 3. Projects

The top need picks a project from a JSON list of what can answer it:

| Need | Possible projects |
|---|---|
| Food | Gather more · enlarge the field · new field |
| Firewood | Split logs · cut more wood |
| Shelter | Longhouse · hut for a couple |
| Tools | Craft a tool · gather its materials |
| Materials | New forestry area · new dig site |
| Storage | Add a chest · build a shed |
| Growth | Extend a road · spare hut |

**States:** proposed → sited → supplying → working → checking → done, or *blocked* / *abandoned*.

- **One large and one small project at a time** for a town of 3–5 people.
- **Shortages become needs.** A hut short of 40 logs raises Materials, which puts people on
  woodcutting.
- **Blocked** projects keep a reason and retry daily. After 5 days the town tries another option
  for the same need.
- **Checking** uses the mod's own room check (BUILDER.md): a hut is done when its bed counts as
  enclosed.
- **There must always be a way up from nothing.** With no axe, people gather sticks and stone and
  make a stone one. Without this a town stalls for good the first time its last axe breaks.

## 4. Jobs

**[Jess] Everyone has a main job and helps elsewhere when needed.**

- **Main job:** set by shortage, then skill. Changes at most once a season, except to replace
  someone who died or left.
- **[Jess] The planner can work on more than one thing at a time** (one large, one small project). **A worker whose
  job can't help with the top project goes for the next item on the list it can contribute to,** unless the planner
  decides a task needs more people dragged in (decisions 177 to 179).
- **Helping:** each morning the planner offers help slots for the most urgent work. People whose
  main job can best spare them take a slot for the day, then return to their own work.
- **Never borrowed:** a farmer with ripe crops, or the last person bringing in food.
- **Anyone can:** haul, gather, dig and fetch. Felling, farming and building go slower for helpers.
- `/vt npc job` stays as an admin override that pins a job.
- **[Jess] Work-area markers are for admins and testing only** once towns place their own areas.

**[Jess] A generated town starts with 5 people, one per job.** If it shrinks, the builder also
digs, then the gatherer also cuts wood.

## 5. Hunger and starvation

**[Jess] Running short slows work, lowers morale, drives people away and can finally kill, but
death takes a long time, so there's time to respond.**

| Days without enough food | What happens | What a player sees |
|---|---|---|
| 1 | Works 25% slower | Complains of hunger |
| 3 | Works 50% slower; morale falls daily | Slumped idle; talk of empty stores |
| 7 | May leave, or be exiled | Says they're thinking of going |
| 14 | Weak: stops working | Stays near bed, asks for help |
| 20+ | Small daily chance of death, slowly rising | Town history and a grave |

- **Any food helps:** a meal moves a person back down the table over a few days.
- **Order of loss:** people leave before anyone dies, which also leaves more food for the rest.
- **At most one death every 2 days** in a town, so it can't be wiped out overnight.
- **The clock runs only while the town has no food.** Someone who can't *reach* food goes hungry
  and logs a warning, but a pathfinding fault must never kill.

**Time away (until the abstract simulation exists).** On return, the town eats from storage for
the days missed, down to a floor of 3 days' food, and hunger is capped at day 1. Nobody leaves or
dies while no player is near.

### Taste

- **[Jess] Variety lifts morale a little.** Nobody gets sick without it. Counted as how many of the game's
  food kinds (fruit, vegetable, protein, grain, dairy) the town ate lately.
- **[Jess] Each person has favourite and disliked foods.** They choose a favourite when there is one, and
  eat a disliked food only when there's nothing else. A favourite is a better gift; a disliked one a worse.
- To build with morale ([MORALE.md](MORALE.md)), after the planner starts giving out jobs.

## 6. Leaders and failing towns

**[Jess] Outside pressure and bad leadership can both sink a town. Bad planning can't.**

- The planner itself always plays sensibly for what it knows. A town shouldn't die looking stupid.
- **Leaders act through weights:** each need is multiplied by 0.5–2.0 according to the leader's
  priorities. A glory-seeker builds a hall while the granary runs low.
- **Emergencies ignore the leader.** Bad leadership removes the town's *margin*; winter or a raid
  then does the damage.
- **It must be visible first:** grumbling, notice-board complaints and falling opinion come well
  before collapse, so players can advise, help or replace the leader.
- **In 0.1 there are no leaders:** all weights are 1.0, but the hook exists.

## 7. Families (simple version)

**[Jess] In 0.1 towns gain people through simple families, and through outcasts and survivors who
join.**

- **Pairing:** two unrelated adults in good standing with the town form a couple over time.
- **[Jess] Forming a couple starts a hut project.** Single people share the longhouse.
- **A child is possible when** the hut is finished, food is secure, there's a spare bed, and no one has gone hungry
  lately. At most one child per couple at a time, and a long gap between births.
- **Children** need a bed and half the food. They don't work until halfway grown, then gather and
  haul. Adults take the main job the town lacks most, leaning towards a parent's craft.
- **[Jess] Growing up** takes 2 in-game years by default, a server setting. Age comes from the birth date, so it
  stays right while the town is unloaded.
- **Hunger never kills children.** The family leaves the town instead.
- **[Jess] Old age:** each person's lifespan is rolled at birth, 20 to 100 in-game years, weighted
  towards shorter lives: half die by 30, about 1 in 5 pass 60, about 1 in 10 pass 80. Founders and
  newcomers arrive part-way through theirs.
- **Left for later:** inherited traits, detailed relationships.
- **To check:** how to show a child (a scaled-down townsperson, or its own model).

**Newcomers.** Families alone can't keep a town of five going: children take years, and founders run
out of unrelated couples. So now and then an outcast or survivor arrives at the edge of town and
asks to stay. In 0.1 they're accepted if there's a spare bed and spare food. Vouching by players and
town traits (decision 39) come with the standing system.

## 8. What belongs to the town

**[Jess] A town uses a player's hut only if the player donates it.**

- The town keeps a list of what it owns: things it was generated with, built itself, or was given.
- Only owned beds and storage count. This applies to chests as well as huts.
- **[Jess] Donating:** a cheap "deed" item used on the hut's door or bed. It names the building,
  asks for confirmation, and goes in the town history.
- Donated buildings can't be taken back by the player, but can be reclaimed if the town falls.

## 9. Town history

A short dated log of notable events: founded, first hut, hungry winter, someone left, someone died.
It costs almost nothing and later feeds dialogue, graves, library books and ruins. Kept to the
latest 100 entries, with founding and deaths never dropped.

## 10. Release 0.1

**[Jess] Scope:** planner, builder with two simple designs (longhouse and hut), digger and dig sites, roads and organic
layout, world-generated town, simple families.

**[Jess] Also in 0.1:** wells, clay and kilns, and outcasts and survivors joining.

**Moved later:** module-built huts, leaders, abstract simulation.

Each step can be played and tested before the next:

| # | Step | Done when |
|---|---|---|
| 1 | **Groundwork:** fix the faults in section 11, saved-data migration | Returning after 30 days causes no eating spree; a dead person frees their bed; a player's chest is left alone |
| 2 | **Ledger** and `/vt town ledger` | Numbers match the chests |
| 3 | **Needs and projects, advice only,** with `/vt town plan` | The town's reasoning makes sense over a full in-game year |
| 4 | **Job assignment** and helping | A town with no commands given feeds itself |
| 4b | **Pathfinder rework** (own test build, 0.1b): climbing ladders and scaffolding, descending, never walling in | People climb a scaffold, work on it, and come down safely |
| 5 | **Raw materials and crafting** (now in 0.1c-1, see [BUILD-0.1C.md](BUILD-0.1C.md): layout first): grass cutting, digger and dig sites, stone tools, building parts | A town with no tools makes an axe, then every part of a hut |
| 6 | **Builder** and one hut, at a site picked by a command | The hut's bed counts as enclosed |
| 7 | **Longhouse together with the basic layout** (square, one main road, lots, land map), the move, dismantling shelters, repairs and deeds | Nobody loses a bed during the move |
| 8 | **Fire, cooking and danger:** firepit, firewood, simple cooking, running indoors | People stay warm through a winter and get behind a shut door when wolves come |
| 9 | **Layout, the rest:** more roads, back roads, districts, walls, building sites and work areas | A command-made town grows without any markers placed by a player |
| 10 | **Families** | A child is born in a town doing well, grows up and takes a job |
| 11 | **World generation:** a 5-person camp near water | Found by exploring; survives its first winter most of the time |

**Progress (2026-12-19):** steps 1, 2 and 3 are written and pass their tests without the game. Not in
the advice yet: firewood, materials for projects, and separating what players give from what the town makes.

**First in-game test (2026-12-20, TEST-CHECKLIST parts 1 to 5):** step 1 passes after two fixes (townspeople
couldn't die; a meal before the time-away catch-up ate 2 extra days), and going away, coming back and reloading
kept everything. Step 2 passes: ledger counts matched the chests. Step 3: **[Jess] the advice looks fine,**
checked in late autumn, in winter with and without food, and in April, but not yet followed through a whole
year. Seen and accepted as they are: in winter it still suggests a farmer and gathering, and it calls food
"secure" for growth at 15 days even when short of the winter target.

**Step 4, main jobs (2026-12-20, branch `0.1a-jobs`):** written, **not yet tried in game** (TEST-CHECKLIST part 7).
Behind the setting `PlannerAssignsJobs`, on by default. People with no job, or doubled up, take the jobs the town
lacks (`Adviser.JobChanges`, applied hourly by `TownPlanner`); pinned jobs never move; a main job changes at most
once per 27 days unless someone was lost since (decisions 174 to 176); `/vt npc job` pins and `auto` unpins. Moods
(MORALE.md step 1) set work speed and days off.

**Two projects and helping (2026-12-21, `Core/Planning/Helping.cs`, written, not yet tried in game):**
- The town works on **one large and one small project at a time** (large: food, shelter, growth; small: tools, seeds,
  storage). Each keeps to what it was doing unless something is clearly more urgent (`Adviser.Choose`).
- **Everyone goes to the first need on the list their own job can answer** (`Helping.RoleJobs`): farmers and gatherers
  to food, gatherers to seeds and tool materials, woodcutters to shelter and storage, farmers to growth. The two
  projects come first, the more urgent of them first, then the rest of the list by urgency. A woodcutter whose town
  only needs food skips it and takes the next need his work answers; with nothing, he carries on with his own work.
- **Dragging people in:** only when a need is urgent. From 80% urgency the planner pulls people up to half the town onto
  it; in an emergency (100%, under 3 days of food) everyone. Helpers do the work anyone can (`Helping.HelperWork`:
  gathering, or felling for shelter and storage), at 70% speed except gathering. The first pulled are those on the
  least urgent work. Never pulled: pinned people, and the only worker on a need just as urgent.
- **When:** `TownPlanner.HandOutDuties`, each game day, and again the moment a need becomes an emergency. A duty
  (`NpcData.DutyJob`, `DutyDay`, `DutyNeed`) lasts that day; the three work tasks read `JobToday`. Helping is logged to
  the town's history and the server log. `/vt town plan` shows both projects and who would do what.
- **Not done yet:** builder and crafting jobs (so shelter, tools and storage have only supply work), and the
  "never borrow a farmer with ripe crops" rule, which needs game state.

Step 3 before step 4 is the important one: the planner can be judged by reading it before it
controls anyone. World generation is last because a generated town has nobody to rescue it.

**0.1 is finished when** a town found in a new world feeds itself, houses everyone and survives one
winter with no commands and no player help.

### Added steps: wells, clay and newcomers

| Step | Goes after | Done when |
|---|---|---|
| **Clay and kilns:** dig clay, form pots, bowls, storage vessels and bricks, fire them in a pit kiln | 8 | A town with no pot makes one and cooks porridge |
| **Wells:** a lined shaft with a water source, dug when no water is near | Clay and kilns | Farmers and cooks use the well; nobody falls in |
| **Hunting:** a hunter, or the gatherer in small towns | 4 | Meat reaches storage and the young are left alone |
| **Newcomers** | 10 | A town that lost someone can recover |

**Kilns must stand well away from thatch.** Unlike firepits, pit kilns use the game's real fire code,
which can spread flames.

## 11. Faults to fix first

**Fixed in code on 2026-12-19** (branch `0.1a-fixes`), type-checked against the game's 1.22.7 source and
covered by `tools/CoreTests` where they don't need the game. **Not yet tried in game.**

| Where | Problem | Fix |
|---|---|---|
| `Core/Needs.cs` | Hunger grows without limit while away and each item removes 0.5, so after 30 days each person eats about 59 items in a row | Section 5, "Time away" |
| `AiTaskTownEat` | Any food item counts the same, including poisonous mushrooms | Use satiety; skip food that costs health |
| `EntityTownsperson.Die` | Nothing tells the town. The dead stay on its list and keep their bed | Report the death to the registry, free the bed, add to history |
| `TownScanner.Scan` | Clears beds and storage but only checks that the *centre* chunk is loaded, so a partly loaded town can forget chests and beds | Check the whole area, or keep old entries in unloaded chunks |
| `TownScanner.Scan` | Adopts every enclosed bed and every storage container within 24 blocks, so townspeople can eat from a player's chest | Use the owned list in section 8 |

## 12. Saved data to add

Schema goes from 1 to 2. New fields only.

- **Town** (next free number 13): ledger, projects, history, roads, sites, owned buildings and
  storage.
- **Person** (next free number 10): morale, skills by job, days short of food, pinned job, today's
  help slot, birth date, parents, partner, day they
  will die of old age (hidden from players).


Decisions are logged in [DESIGN.md](DESIGN.md), numbers 69 onward.
