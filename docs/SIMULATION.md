# Towns While You're Away

> Status: **draft for review (2026-12-19).** For release 0.2; the agreed plan is [RELEASE-0.2.md](RELEASE-0.2.md). **[Jess]** marks decided lines; the
> rest, including all numbers, is proposed. ⚠ = check before relying on it.

## 1. Asleep and awake

| | Awake | Asleep |
|---|---|---|
| When | A player is close enough for townspeople to move | Everything else |
| Who does the work | Real townspeople | Sums on the town's saved data |
| What's true | The world: chests, blocks, people | The ledger |
| Planner | The same one | The same one |

Using one planner for both is the key choice. A town shouldn't change character because you left.

**Handover, the part that must not go wrong**
- **Falling asleep:** count the chests into the ledger, finish or cancel trips, put carried goods in
  storage, note the time.
- **Waking:** catch up to now, then make the world match the ledger (section 4).
- Wait a minute or so before switching, so walking along the edge doesn't flip a town back and
  forth. Nothing may be gained or lost by leaving and returning.

## 2. One simulated day

Sleeping towns advance one in-game day at a time:

1. **Work:** each person adds hours × output per hour. Outputs are measured from the same job while
   awake, then saved, so sleeping towns aren't luckier than awake ones.
2. **Land limits:** forests, dig sites and fields have a limited yield. Crops follow season and frost.
3. **Use:** food, firewood, tool wear, spoilage.
4. **Projects** gain work; finished ones are added to a "to build" list.
5. **People:** hunger, morale, couples, births, growing up, newcomers, leaving, deaths.
6. **Events:** storms, and later raids and caravans, as short rolls against the town's state.
7. **Plan** again and write anything notable to the town history.

Each town's day uses a fixed random seed, so a reload gives the same result. Towns take turns
across ticks rather than all updating at midnight.

**[Jess] Towns follow the game's own clock.** If a server's time stops while nobody is online, towns
stop too. If its time keeps running, they keep living. Days are counted from the in-game calendar, never
from real time.

**[Jess] Every job is followed step by step** (decision 662): the same recipes and materials as awake, not
an average of them. How much work fits in a day is still measured from awake towns.

## 3. Which towns are simulated

**A default world is far too big to simulate in full.** At about 1 million blocks across, with a town
every 3,000, it could hold around 100,000 towns. So towns go in three rings:

| Ring | Distance from any player so far | What happens |
|---|---|---|
| **Unknown** | Beyond about 15,000 blocks | Nothing. Sites can be worked out from the world seed |
| **Living** | Within it | Simulated daily, for good once started |
| **Awake** | Close by | Real people and blocks |

**[Jess] A town is awake only while a player is near it** (decision 661), at a distance set on the server.

One player's living ring holds roughly 60 to 80 towns at that spacing. Once a town is living it stays
living, so a server needs a limit (**[Jess] a server setting, default 300**), after which the longest-unvisited towns update
weekly.

**[Jess] Towns get their past by simulating years.** When a town's region first becomes living, the
same simulation runs from about 20 years earlier up to today. Real founders, deaths, failed towns and
ruins come out of it.

- Region by region, not for the whole world at once, for the reason above.
- It runs spread out in the background, well before a player could arrive.
- Neighbouring towns in a region run together, so later releases can give them shared grudges.
- **Before the land exists,** only climate and rough terrain can be known. So the simulated past
  records "a hut", "a field", and positions are chosen when the land generates.

## 4. Making it real

When a town's land loads:

1. **Wait for the whole town area** to load. Never build half a town.
2. **First visit:** choose the centre, roads and sites on the real terrain, then place everything in
   the order it was built, so old parts sit nearest the centre.
3. **Later visits:** apply only the "to build" list: finished buildings, part-built ones up to their
   progress, felled trees, dug layers, graves, repairs or damage.
4. **Chests** get the ledger's goods. Perishables get a matching age.
5. **People** appear where their day would have them: asleep, at work, by the fire.

**Rules**
- **Nothing changes while a player can see it.** Land stays loaded further out than townspeople
  move, so a visible sleeping town keeps its changes queued ⚠ (exact distances).
- **Player things are never touched.** If a site is now blocked, choose another.
- **Goods must balance:** stock before + made − used = stock after. The automated test checks this.
- If building fails, keep the list and retry. Log it; never lose it.

## 5. Falling while you're away

Towns can decline, be abandoned, fall into ruin, be resettled or be taken over (decisions 14, 19).

**[Jess] A town you belong to can fall too, but a messenger warns you first.**

- **The warning comes early:** at about 10 days of trouble, not on the last day.
- **A messenger** walks up to the player, says what's wrong and what would help, and asks for an
  answer. If the player is offline, they come at the next login.
- **The town can't finally fall until the message is delivered,** plus time to respond (**[Jess] 10
  in-game days**). Until then losses slow down and stop short of collapse.
- **Players who never return:** that protection ends after a server-set time (**[Jess] a server setting, default one in-game
  year**), so abandoned members don't freeze a town forever.
- With several members, each gets a messenger; the first delivery starts the clock.
- Other towns get no protection. You hear about them by rumour, or find the ruins.

## 6. Size

**[Jess] A large town holds about 25 people by default** (server setting). Most stay well below, as
decided earlier. Land, food and water set each town's own limit under the cap. If several towns are
awake at once, people farthest from players think less often.

## 7. Build order for 0.2

| # | Step | Done when |
|---|---|---|
| 1 | Run the daily simulation outside the game, on saved data only | 100 towns over 20 years give varied, believable histories |
| 2 | Compare asleep with awake | The same town ends a season within about 15% either way |
| 3 | Sleeping and waking one existing town | Goods balance after 50 cycles |
| 4 | Building what happened while away | Leaving for a season shows new, sound buildings |
| 5 | Many towns, rings, simulated pasts | A new world starts without noticeable delay |
| 6 | Decline, ruins, resettling | A fallen town can be explored and later reoccupied |

**Step 1 needs no game at all.** `Core/` never calls the game, so the planner and simulation can be
written, run and balanced on any machine.

**Progress:** step 1 is built (2026-12-19) in `Core/Simulation/`, with a runner in `tools/TownSim`.
Started (2027-01-01): `Core/Sleep/` keeps a sleeping town's goods and works its woodland, fields, kitchen, meals
and workshop orders, and (decision 663) a real town falls asleep with no player near and its chests, crops, trees and
orders are made to match on waking. Gathering, hunting and traps are lived through too (decision 665), and the pits, the mine and the quarry (666),
building (667), cellars (668), pottery, smithing, tailoring, tanning and bees (669), staking new buildings (670), roads (671), scouting (672) and births and newcomers (673).
Decline, ruins and resettling are built (711-714). Many towns at once and simulated pasts are built. Still to come: measuring asleep against awake.
A farmer's 20 plots a day, a woodcutter's 2 trees and 60 days for a sapling are guesses until measured.

Messengers need standing and membership, so section 5's member rules arrive with 0.3.

## 8. First results (1,000 towns, 20 years each)

Run with `dotnet run -c Release -- 1000 all` in `tools/TownSim`. No game needed.

**These compare rules; they don't predict the game.** Yields, work speeds, land and danger are
guesses until measured from awake towns. The order of the results should hold better than the exact
percentages.

| Rules | Towns alive after 20 years | Middle town size |
|---|---|---|
| As first written in PLANNER.md | 9% | 8 |
| + looks ahead to the next harvest | 9% | 8 |
| + rations in winter | about 16% | 8 |
| + **knows what its land can feed** | **91%** | 4 |
| As first written, three times the farmland | 39% | 12 |
| Only the land rule, three times the farmland | 100% | 9 |

**What went wrong:** towns grew whenever they had 15 days of food, even with every field already in
use. They outgrew the land, then one winter emptied them.

**Rules**
1. **[Jess] A town grows only if its land could feed one more adult for a year,** counting children as the
   adults they'll become.
2. **[Jess] How careful it is varies by town and leader.** This "spare food" margin is the strongest control found:

| Margin | Alive after 20 years | Middle size |
|---|---|---|
| 1.25, cautious | 99% | 9 |
| 1.0 | 92% | 10 |
| 0.8, optimistic | 70% | 11 |
| 0.7, reckless | 55% | 12 |

   (With harvests that vary more from year to year, and three times the first guess at farmland.)
   It's a natural place for **leaders and traits** to act: a reckless leader lowers the margin, and a
   bad harvest does the rest, which is decision 69.
3. **[Jess] At most one household leaves per day by default (a server setting).** Spacing them 5 days apart made people starve in turn
   instead of leaving.
4. **[Jess] Recent starvation makes others more likely to leave.** When people in a town have lately starved (a death
   from hunger, or someone gone a day or more without food), everyone else's chance of leaving rises, and it fades
   back over the following weeks as the town eats well again. Seeing it happen is what tips the doubtful.
5. **[Jess] Everyone has a background trait for how likely they are to tough it out** (call it *resolve*): set once
   when a person is created or born, from low (leaves at the first bad winter) to high (stays until the end). It sets
   how much hardship, including recent starvation, it takes to make that person want to leave. It is separate from
   steadiness (how hard bad news hits their mood, MORALE.md): a person can be shaken and still stay.
6. **[Jess] Families try to stick together in choices.** A household decides as a group: they leave together or stay
   together, and the household's choice follows its most resolute adult, pulled by the rest (a very low-resolve member can
   still tip it). Children go with their parents. Single people decide on their own. The one-household-a-day limit
   (rule 3) counts a family as one household.
7. *(To check)* None of rules 4 to 6 was in the simulation that produced the survival numbers above (`tools/TownSim`),
   so re-run it with them before trusting those numbers; expect a little more leaving in bad years and less of it in
   families.

**Other findings**
- **The starting field matters.** Without it, 14% of towns fail in year one and about 40% by year three.
- **Families hardly change survival** but decide size. Newcomers help small towns recover.
- **Starting with 3 people** works about as well as 5, only slower.

### A full century (200 towns, recommended settings)

| | Alive after 20 / 50 / 100 years |
|---|---|
| Nobody dies of old age | 70% / 53% / 45% |
| Lifespan 20 to 100, all equally likely | 67% / 55% / 52% |
| **[Jess] Lifespan 20 to 100, mostly shorter** | **68% / 58% / 54%** |
| The same, but no newcomers | 73% / 30% / 0% |
| The same, cautious margin of 1.0 | 90% / 79% / 77% |

- **Old age doesn't endanger towns.** About 1 person in 3 dies of it. With 200 towns, differences
  under about 10 points are noise.
- **Newcomers keep towns alive in the long run.** With families alone, towns run out of unrelated
  couples.
- **Players will see it now and then.** A year is about 86 hours of play at default settings, and a town
  loses someone to age about once every 4 to 5 years. It mostly shapes simulated pasts: elders, graves,
  family lines. The range should be a server setting.

**Not modelled yet:** exile, storms,
raids, trade, ore, morale beyond simple effects.

