# Knowledge and Metal

> Status: **draft for review (2026-12-19).** For release 0.6. **[Jess]** marks decided lines; all
> other numbers are proposals. Builds on "Technology and knowledge" in [DESIGN.md](DESIGN.md).

## 1. The climb

**[Jess] About 3 in-game years from stone to iron for a lucky, undisturbed town,** and towns can go all
the way to **steel and machines, such as windmills.**

| Step | Steady work | Adults | Needs | Opens |
|---|---|---|---|---|
| **Copper** | 0.7 years | 5 | Copper, clay for moulds, charcoal | Metal tools, saws and so planks, solid doors, chests |
| **Bronze** | 1 year | 6 | Copper plus tin or another alloy metal | Better tools, bronze anvil, armour |
| **Iron** | 1.3 years | 7 | Iron ore, bronze tools, a bloomery | Iron tools and gear, nails, strong gates |
| **Steel and machines** | 3 years | 10 | All of the above, good fuel, many hands | Steel; windmills turning querns and hammers |

- Progress only counts while food is secure, so a hungry town stands still.
- **Ore can come from the land or from a trading partner** who already works it.
- **A trading partner who's ahead** speeds learning by half. **The town's own book** on it triples it.
- Better tools last longer; that's most of what metal does for a town.

## 2. Who knows what

- A craft lives in **people**: a step is kept only while a living adult knows it.
- **Skill** grows with practice (decision 32). Better smiths waste less and make better things.
- **Apprentices:** with 7 or more adults, a smith takes one on, usually their own grown child. The town
  picks someone young.
- **Losing it:** if the last one dies, leaves or is taken, the town drops back. Its tools still work
  until they break, and it can learn again.

**[Jess] Choices on learning** (decisions 330 to 333):
- **The planner picks the next step** by need and land: the one the town has the ores and people for, weighted by the leader's
  priorities.
- **Books slow the loss:** a written book keeps a craft for a while after its last holder is gone, so relearning is quick.
- **Anyone can learn from anyone:** workers pick up skills from those they work beside, slowly. Apprenticeship is the fast way.
  **People go to the library to learn from books** that hold things they don't know.
- **Shown in the UI** (decision 317): a **tech tree window** (the climb, what the town knows, what it is working on, who holds each
  craft, what is missing), a short line on the town screen (age, current goal, crafts known), and the real books on the library
  shelf, readable in a window.

### Bringing knowledge to a town

**[Jess] Players teach a town in two ways:**

- **Bring a finished example to study.** Give a copper axe to a stone-age town with the right ores. It
  gets used up, taken apart and puzzled over, and counts as about a quarter of the step. Each kind of
  item helps once.
- **Bring a skilled person from another town.** The fast way. Someone who knows the craft, isn't
  needed at home and likes you can be asked to move, or to teach for a season. Both towns must agree,
  you have to get them there alive, and taking a town's only smith costs you standing.

Rescued captives and outcasts may know crafts too, so saving people also saves knowledge.

## 3. Books

- **Written** by someone who knows the subject, with 9 or more adults and time to spare. Paper, ink and
  a season's evenings.
- **Kinds:** a craft, a map or survey, a town's history, stories.
- **Kept** on a shelf in the longhouse, later in a library. They can burn, be stolen, be traded or be
  copied by a librarian.

**[Jess] What players get from reading or being taught:**

| From | Gain |
|---|---|
| **Craft books, lessons** (Trusted) | A small lasting bonus in that craft: up to 10% less waste or faster work |
| **Maps and surveys** | Clues to ores, ruins, camps and towns, marked on your map as rough areas |
| **Histories and stories** | No bonus, just the world: real events from the simulated past, names on graves, why a ruin fell |

- Each craft bonus has 3 levels, each needing a better book or teacher. It belongs to the player, not
  the town, and is lost only if the server says so.
- Towns don't teach recipes players can't find elsewhere; that wasn't chosen.
- **Histories are never made up.** They're written from the town history log.

## 4. Finding ore

- **Prospectors** search outward from town and **must get home to report** (decision 55). A report is a
  rough area and a guess at how rich it is.
- They can be wrong about richness, never about whether ore is there at all.
- Surveys can be written down, sold or stolen. A player can bring one, or simply bring ore and say
  where it was.
- With no miner, the prospector digs a little themselves (decision 97).

## 5. Mines

**[Jess] A real mine, with shafts and props, that players can enter.**

- **Where:** at real ore found by a prospector, within about 200 blocks of town. Farther ones wait for
  roads and a camp at the mine.
- **Shape:** an entrance hut, a stepped shaft down, then galleries 2 wide and 3 high following the ore,
  with a prop every 4 blocks, torches, and a ladder or stairs the whole way.
- **Dug for real** when someone's near; applied as finished stretches when not, like any other work.
- **Runs out:** when the ore's gone, the mine is closed, its entrance boarded, and left as a place to
  explore.
- **Dangers:** falls, the dark, creatures from caves broken into, and cave-ins where the server has
  them on. Miners stop at unsafe rock, water or a cave, and report it.
- **Players may mine there too.** Members' ore counts as give and take; anyone else taking it is
  stealing.

## 6. What the simulation says

640 towns in 40 regions, with trade and raids on. Towns living, by highest step:

| After | Stone | Copper | Bronze | Iron | Steel |
|---|---|---|---|---|---|
| 3 years | 35% | 47% | 19% | 0% | 0% |
| 8 years | 26% | 40% | 13% | 14% | 7% |
| **20 years,** as players find them | **18%** | **34%** | **16%** | **17%** | **15%** |

- **Towns stay varied** even after 20 simulated years, so decision 13 holds. The fastest reached iron at
  3.0 years, half of those that ever did by 5.6, and two thirds never did.
- **Ore decides it, and trade shares ore.** Without ore from trading partners only 5% ever reached
  iron, against 34%. So opening a trade route can lift a town an age.
- **Apprentices matter most for keeping a craft.** Without them, towns lost a craft about 2½ times as
  often.
- **Books made no clear difference to towns** in this model. Their worth is mostly to players, and for
  carrying a craft to another town. If towns should depend on libraries more, make apprentices rarer.

Ore chances are guesses: copper 45%, an alloy metal 25%, iron 40%, good fuel 40% of towns.

## 7. What the game already gives us (1.22.7 source)

- **Smithing** is a mini-game built around a player. Townspeople skip it: real metal, heat, tools and
  time, then the finished item (see TECHNICAL-FOUNDATIONS.md).
- **Machines** run by themselves once placed, so a windmill only needs building and loading.
- **Books, journals, locator maps and the prospecting pick** exist to build on.
- **Cave-ins and support** are in the game (`BlockBehaviorUnstableRock`), behind a world setting, so
  props can do real work where it's on.

## 8. Build order for 0.6

| # | Step | Done when |
|---|---|---|
| 1 | Crafts, apprentices and losing them, as sums | The table in section 6 still holds |
| 2 | Copper: moulds, casting, metal tools | A town makes its own copper axe |
| 3 | Prospectors and reports | A town digs where it was told, not where it peeked |
| 4 | Mines | A miner never gets stuck, and you can walk the whole mine |
| 5 | Bronze and iron: anvil, bloomery, smith | A town makes iron without help |
| 6 | Teaching by example and by moving people | Bringing a smith visibly changes a town |
| 7 | Books, library, player bonuses, maps | A map leads to a real place |
| 8 | Better buildings: planks, brick, tiles | You can tell a town's age from a distance |
| 9 | Steel, windmills, machines | A windmill grinds the town's grain |
