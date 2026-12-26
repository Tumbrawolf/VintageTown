# Build order: 0.1c Builds

> Planned with Jess on 2026-12-22 (decisions 362 to 371). 0.1c is tested in two halves, each as a whole, as 0.1b was.
> It replaces the order in PLANNER.md section 10 steps 5 to 7 and BUILDER.md section 9; those two now point here.

## 1. Shape of it

- **Layout first** (decision 362), then materials, then the builder. Every building then goes on a planned lot.
- **Two test halves** (363): **0.1c-1** and **0.1c-2**.
- **Real materials from the start** (364): no free-materials hut. The first thing built is the **longhouse** (367), and the hut follows it in 0.1c-2.
- **Item and recipe codes** are checked with self-check lines (365), first, so a wrong name shows in one run.
- The layout is seen with a **coloured overlay** and **roads really laid** (366). It is planned **automatically for a new
  town and by a menu button** (368).

## 2. 0.1c-1: layout and materials

| # | Step | Done when |
|---|---|---|
| 1 | **(Done and tested 2026-12-22)** **Codes in self-check:** every item, block and recipe 0.1c needs (BUILDER section 2 warnings), in `/vt selfcheck` | The self-check passes, or lists each wrong name |
| 2 | **(Done and tested 2026-12-22)** **Land map** (370): slope and height, water and shore, trees and plants, ground type, read from the real world around the town | A map of the land round a town, checked on flat, hilly, shore and wooded ground |
| 3 | **(Done and tested 2026-12-22)** **Layout planner** (DESIGN.md decisions 287 to 308): the 25 by 25 square, one main road (7 to 10 wide), lots along it, the civic site for the longhouse on higher ground | A plan that respects the land: no lots in water or on cliffs, the civic site on higher ground nearby |
| 4 | **(Done and tested 2026-12-22)** **Overlay and menu** (366, 368): a button shows lots, roads and the square as coloured boxes and clears again; a layout is planned automatically for a new town, and by a button | The overlay matches the plan on varied land |
| 5 | **(Done and tested 2026-12-22)** **Grass cutting** | Dry grass reaches storage |
| 6 | **(Done and tested 2026-12-23)** **Simple crafting (before the digger):** stone tools, packed earth, thatch, door, beds | A design's full parts list can be made from raw goods |
| 7 | **Digger and dig sites** (decisions 389, 395: soil, layers, ladders; done and tested 2026-12-23) | Soil reaches storage |
| 8 | **Road laying** (369, 398, 399, 400; done and tested 2026-12-23): diggers and helpers dig soil and place packed-earth blocks along the planned road, using the pathfinder's road costs | A road appears along the plan, built by workers |
| 9 | **Stockpile (decisions 402 to 405; Core plan tested, ground stacks tested; pile site and hauling tested in game 2026-12-24):** materials for the longhouse are gathered ahead into a pile at the civic site | The pile fills toward the longhouse's parts list |
| 10 | **One in-game test** of the half, with a checklist part | Done when (371): a sensible layout on real land, a road laid by workers, materials stockpiled, the overlay looks right |

## 3. 0.1c-2: builder and longhouse

| # | Step | Done when |
|---|---|---|
| 11 | **Stake out** the longhouse footprint on its lot (built, untested; decision 408) | The stakes show the footprint before work starts |
| 12 | **Builder** (levelling and floor tested in game; walls, doors, roof and beds: the longhouse was completed in game 2026-12-26; decisions 409, 410) (BUILDER section 4): layer by layer, head builder plus apprentices, material pile, haulers, scaffolding from the game's ladders (pathfinder step 7) | The longhouse goes up block by block from real materials, nobody walled in |
| 13 | **The room check:** our own enclosed-room check for beds (done and tested 2026-12-27) | The longhouse's beds count as enclosed |
| 14 | **The move and dismantling shelters** | Nobody loses a bed during the move |
| 15 | **The hut** as the second design (built 2026-12-27, untested; staked from the menu) | A hut goes up on a lot with the same builder |
| 16 | **Repairs and deeds** | A broken wall is fixed the next day; a player's donated hut joins the town |
| 17 | **One in-game test** of the half | The longhouse going up block by block on a lot beside a road |

## 4. Still open

**Settled 2026-12-22 (decisions 372 to 376):**
- **Stakes:** real stake blocks at the corners, removed when the building is done.
- **Building parts:** the builder makes them when idle; no crafter jobs in 0.1 (specialists later).
- **The longhouse design:** written by hand as data (JSON with material roles), then adjusted after you see it built.
- **Players' own designs:** players can add designs as data files; the town builds only designs that pass the mod's checks.
- **Lots:** small (about 8 by 10) for huts, medium (about 12 by 14) for houses and workshops, large (about 16 by 20) for
  farms and halls; a back road after every 2 or 3 buildings.

**Settled 2026-12-22 (decisions 377 to 380):**
- **Adding designs:** a designs folder of data files **and** a tool that saves a design built in the game (decision 61's blueprint tool). Only admins add designs.
- **Checks:** a design needs a door and a bed (the room check passes) and must fit one of the three lot sizes. No size limit or safe-blocks list was chosen. Custom lot sizes come later.
- **Stakes:** markers the town owns, the same kind as the farm and gathering markers.

**Ponds and deeper water (decisions 381 to 384):** in 0.1c the planner fills small shallow ponds (up to 2 deep, 60 columns, not touching the map's edge or unloaded land) and counts the soil as levelling. Larger shallow water gets a pillared deck later (0.1d): pillars at the corners, every 4 blocks along the edges and one in the middle of a big deck, the rest hollow; the planner chooses fill or deck by cost. Decks work in water up to 5 to 6 deep (cost grows with depth); deeper than 6, or moving water, stays off-limits.

**Still open:**
1. How the blueprint tool works for 0.1c: which blocks it reads, how it maps blocks to material roles (wall, roof, door), and where it saves.
2. How the stake markers differ from the farm and gathering ones (a colour or a code), and who removes them.
3. Exact lot dimensions once the layout is tried on real land.
4. What happens to a saved design that no longer passes the checks (a changed door or bed rule).
