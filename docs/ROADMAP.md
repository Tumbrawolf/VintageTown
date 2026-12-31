# Roadmap

> Status: **draft for review (2026-12-19).** **[Jess]** marks decided lines; the rest is proposed.
> Everything here comes from DESIGN.md. This file only adds the order.

**[Jess] Danger is built last** (decision 610, 2026-12-31): what is left of 0.4 moves to the end, and the parts of other releases that lean on it (robbing and ambushes in 0.5, fighting in 0.8) go with it.

**Rule for the order:** each release is worth playing by itself, and nothing is built before what it
depends on.

## 0.1 One living town

The full step list is in [PLANNER.md](PLANNER.md), section 10. With wells, clay and newcomers back
in, that's 15 steps with hunting, so it's split into four test builds:

| Build | Contains | You can see |
|---|---|---|
| **0.1a Thinks** | Fault fixes, ledger, needs, projects, job assignment | A town that feeds itself with no commands |
| **0.1b Climbs** | **[Jess] The pathfinder rework, its own test build** ([PATHFINDER.md](PATHFINDER.md), decisions 250 and 309): climbing ladders and scaffolding, getting down again, never walling in | People climb a scaffold, work on it, and come down safely |
| **0.1c Builds** | In two test halves ([BUILD-0.1C.md](BUILD-0.1C.md), decisions 362 to 371): **0.1c-1** the layout (land map, square, main road, lots) plus grass, digger, crafting, a laid road and stockpiled materials; **0.1c-2** the builder, the longhouse, the move, repairs and deeds | 0.1c-1: a sensible layout on real land, a road laid, materials stockpiled. 0.1c-2: a longhouse going up block by block, on a lot beside a road |
| **0.1d Lives** | Fire, cooking, danger, clay and kilns, wells, the rest of the layout (more roads, back roads, districts, walls), and pillared decks on larger shallow water (decisions 381 and 383, after the builder is proven) | A village surviving a winter |
| **0.1e Lasts** | Families, newcomers, world generation (kept last, decision 312) | A town found in the wild |

**[Jess] Each build is tested as a whole** (decision 311): build everything in a release, then one longer test session.

## After 0.1

| Release | Theme | Main contents | Needs |
|---|---|---|---|
| **0.2** **[Jess]** | **Many towns, living without you** | Simulation while away, towns across the world, simulated pasts, decline, ruins, resettling | 0.1 planner |
| **[0.3](STANDING.md)** | **You and the town** | Standing, gifts and requests, market, notice board, town screen, membership, plot and home, messengers | 0.2, so there's more than one town to choose |
| **[0.4](DANGER.md)** | **Danger** | Guards, walls, full storm effects, doctor, outcast and bandit camps, exile, joining bandits | 0.3 standing, so deeds have consequences |
| **[0.5](TRADE.md)** | **Trade** | Roads between towns, caravans, prices from supply, traders, scouts, robbing and escorting, camps ambushing known routes | 0.2 towns, 0.4 bandits and guards |
| **[0.6](KNOWLEDGE.md)** | **Knowledge and metal** | Teaching, books, librarian, prospector, miner, blacksmith, copper to steel, machines, better buildings | 0.5, as many towns must trade for ore |
| **[0.7](LEADERS.md)** | **Leaders and politics** | Leaders, priorities, taxes, unrest, rebellion, splits | 0.3 standing, 0.6 something worth taxing |
| **[0.8](WAR.md)** | **Rivalry and war** | Land tension, raids between towns, knights, diplomat, treaties, mercenaries | 0.4 combat, 0.7 leaders |
| **[0.9](DEPTH.md)** | **Depth** | Cults, adventurers, cook, clothier, tinker, architect, full town traits | Most of the above |
| **1.0** | **Finish** | Balance, performance, settings, translations, compatibility | |
| **After 1.0** | | Buildings assembled from modules (decision 61), central hall or castle | |

**Spread across releases:** [morale](MORALE.md), [animals](ANIMALS.md), [talk](TALK.md), [first hours](FIRST-HOURS.md),
[remembrance](REMEMBRANCE.md) and [several players](SERVERS.md) arrive a piece at a time; each has its
own order.

**Pulled forward in small form:** town history (0.1) feeds ruins, graves and books. Trait weights are
in the planner from the start, so traits can be added one at a time.

**Largest risks**
1. **0.2, turning simulated change into real blocks.** The hardest part of the mod. See
   [SIMULATION.md](SIMULATION.md).
2. **0.1 size.** If it drags, release 0.1d publicly with command-made towns and follow with 0.1e.
3. **Game updates.** 1.23 will likely arrive during 0.1. Move between builds, not in the middle of one.
