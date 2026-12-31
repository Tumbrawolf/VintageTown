# Builder and First Buildings

> Status: **draft for review (2026-12-19).** Lines marked **[Jess]** are decided. Other choices
> and all numbers are proposals. ⚠ = check against the game before relying on it.

How a 0.1 town goes from a camp to a village. [PLANNER.md](PLANNER.md) decides *what* to build and
*when*; this file covers *where*, *what it looks like* and *how it goes up*.

## 1. How a town grows

**[Jess] Starting shelters → one shared longhouse → huts for couples.**

| Stage | Trigger | Result |
|---|---|---|
| **Camp** | World generation | 5 people in simple shelters with beds |
| **Longhouse** | Food and tools secure enough for a few days' work | Everyone moves in; shelters are dismantled |
| **Huts** | **[Jess]** A couple forms | The couple gets a hut; single people stay in the longhouse |
| **More beds** | Longhouse full | **[Jess]** Extend it when there is room beside it, or build a second when there isn't |

- **[Jess] Starting shelters are tiny earth huts:** about 2 × 3 inside with one or two beds, made
  from the same parts as the hut. They're placed finished, so a third design is needed but not a
  third building method.
- **[Jess] A new town already has:** shelters with beds, a chest of food and seeds, basic stone
  tools and a small planted field.
- The starting field should suit the season the world begins in, so the first crop isn't wasted.
- Couples can have children only once their hut is finished.
- **Order of the move:** longhouse finished → its beds count as enclosed → people are given those
  beds → shelters come down. Nobody is left without a bed in between.
- **[Jess] Dismantled shelters** give their materials back to storage.

## 2. The two designs

**[Jess] Packed earth walls and a thatch roof.**

| | Hut | Longhouse |
|---|---|---|
| Inside | 5 × 5, walls 3 high | 5 × 11, walls 3 high |
| Holds | A couple and 2 children | 8 beds, 5 people to start |
| Wall earth, with gable ends | about 88 blocks | about 124 blocks |
| Floor | 25 | 55 |
| Roof | about 81 | about 135 |
| **Blocks in all** | **about 195** | **about 315** |
| Time for one builder | **[Jess]** about 1 day | about 1.5 to 2 days |

- The longhouse has a **central firepit** and each hut a small one; see TOWN-LIFE.md.
- Both stay inside the game's 14-block room limit.
- At the default day length, a 14-hour working day lasts about 28 real minutes. One hut a day is
  then a block every 8 to 9 seconds, which is quick but still watchable.

**Everything must be possible with stone tools.** Planks need a metal saw, so a new town can't use
anything made from them ⚠. Proposed parts:

| Part | Use | Check |
|---|---|---|
| Walls | Rammed earth | Soil → packed dirt → rammed earth (wiki). ⚠ exact codes and yields |
| Roof | Thatch or hay roofing | Crafted from hay, or from tule cut with a knife (wiki). Sealing no longer matters; see below |
| Door | Crude door | 2 logs, 3 sticks and an axe (wiki) |
| Beds | Hay beds | 3 hay (wiki) |
| Storage | Reed baskets instead of chests | Not counted today: `gameids.json` lists only chests, trunks and storage vessels, so add the basket code ⚠ |

### Our own room check

**[Jess] The mod uses its own room check, where any door counts as a wall.** The game says crude doors
don't seal a room, so a hut with one would never be valid, and its beds would never count.

- Same method as the game: spread out from the bed until walls stop it, up to 14 blocks each way.
- **Walls are:** anything the game says seals, plus any door (open or shut), plus roofing blocks.
- Used by `TownScanner` for beds, by the builder's final check, and for donated huts.
- The game's check still decides its own things, such as cellar spoilage.

**Missing job:** nobody collects grass today. The gatherer takes berries, reeds, mushrooms, sticks,
stones, flint and dropped items. It needs to cut tall grass too, with a knife, or no roof can be
built.

## 2b. Work buildings

**[Jess]** Decision 615. Sizes are wall outlines; walls, roof and floor follow the same rules as the hut.

| Building | Outline | Beds | Inside | Outside | Stands |
|---|---|---|---|---|---|
| Kitchen and food store | 7 x 11 | 0 | cooking fire, oven, quern, stores | | over the cellar |
| Farmhouse | 7 x 11 | 4 | processing space, seed and tool chests | 7 x 7 bee and flower plot | by the fields |
| Miners' hut | 7 x 7 | 4 | tool chests | | beside the quarry |
| Guardhouse | 7 x 11 | 6 | weapons and armour | | near the square |
| Craft workshop | 7 x 11 | 0 | crafters' and tailors' space, chests | | trades row |
| Smithy | 7 x 9 | 0 | forge | 7 x 7 covered firing yard | trades row |
| Lumberyard | 7 x 9 | 0 | log working, firewood | 9 x 9 open yard with the charcoal pit | toward the woods |

**Order:** longhouse, cellar, kitchen, storage shed, farmhouse, family huts (whenever people lack beds), lumberyard, craft workshop,
smithy, miners' hut (once a quarry is marked), potter's workshop (once there is a potter), guardhouse.

**Built in stages:** (1) the outlines, plots and order; (2) the kitchen; (3) beds for farmers, miners and guards; (4) the yards: covered
firing yard, charcoal pit, bee plot; (5) what each building stores.

## 3. Choosing a site

- **[Jess] The longhouse stands on the civic site, on higher ground near the 25 by 25 central square, not in it** (decisions 288,
  289 and 292).
  The square stays open for the market, well and fire; the hall and castle later go on the civic site too.
- **Huts** go along the roads from the centre outward, facing the road, as in DESIGN.md.
- **Score for a site:** flat ground, close to the road, close to work, away from fields, dig sites
  and water's edge, with uneven gaps between neighbours.
- **Never:** on claims, on a player's blocks, on ruins, or where more than 2 blocks of levelling
  are needed.
- Small dips are filled with the free fill dirt already in the config.

## 4. Building it

1. **Stake out.** **[Jess]** A staked outline shows the footprint before work starts.
2. **Supply.** **[Jess]** Helpers visibly carry goods from storage to a **material pile** on site.
3. **Clear and level** the ground.
4. **Place blocks** from the pile: floor, walls, door, roof, then beds.
5. **Scaffolding.** **[Jess]** Goes up for anything out of reach and comes down at the end. Free,
   as the config already allows.
6. **Check** that the beds count as enclosed, with our own room check. If not, look for wrong or missing blocks and fix
   them; after 3 tries, mark the project blocked with the reason.

**[Jess] Work order, crew, speed and interruptions** (decisions 326 to 329):
- **Layer by layer:** floor, then walls from the bottom up, then roof, so the shape rises visibly.
- **One builder plus apprentices:** a head builder places the blocks; helpers who are not builders can place simple blocks
  (earth, thatch) at a slower pace, and the rest carry materials to the pile.
- **Speed is a server setting:** a build-speed multiplier, on top of the builder's skill.
- **Secure first:** at night or in danger the builder finishes the safe part (a roof over what exists, the door closed) and
  leaves; work carries on the next day.

**Rules**
- Work starts once a quarter of the materials are on site, so a site isn't left half-built for
  long.
- Progress isn't a counter. The builder compares the design with the real blocks each time, so
  interruptions, reloads and damage all repair themselves.
- Builders never place a block where a person or animal is standing.
- Townspeople need a way out. Never wall in a worker, and always leave the doorway until last.

## 5. How players can help

**[Jess] Two ways in 0.1:**
- **Put materials in the site's pile.** The pile shows what's still needed.
- **Bring better tools.** Put them in town storage; people pick the best tool for the job, and
  better tools work faster.

Placing blocks in the outline isn't a feature. If a player places the right block anyway it counts,
because the builder checks real blocks. A wrong block is removed and put on the pile.

## 6. Repair and damage

**[Jess] In 0.1 a town simply repairs what's broken or taken,** and records it in the town history.

- Finished buildings are compared with their design about once a day while loaded. Damage becomes a
  small repair project.
- Repairs use real materials, so repeated damage does cost the town.
- Thefts are noted from unexpected drops in the ledger. Nobody is blamed yet; the record is there
  for standing to use later.

## 7. Donated huts

**[Jess] A player gives a hut to a town with a deed item used on it.**

- The room must be enclosed and have a bed, within the town's reach and not on someone else's claim.
- Confirming copies the room's current blocks as its "design", so the town can repair it.
- Its beds and storage join the town's owned list.

## 8. Designs as data

**[Jess] Players can add their own designs** (decisions 375 to 380): the first longhouse is written by hand (374), then designs come from a
designs folder and from a tool that saves what an admin built in the game. Only admins add designs. A design is built only if it has a
door and a bed (the room check passes) and fits one of the three lot sizes; custom lots come later. Details open in
[BUILD-0.1C.md](BUILD-0.1C.md) section 4.

A design is a JSON file with its size, entrance side, purpose, number of beds and blocks. Blocks use
**material roles** (wall, roof, door) rather than fixed codes, so one design can later be built in
logs or stone. The blueprint tool from decision 61 can wait: two designs can be exported from the
game once and shipped.

## 9. Build order

> **Replaced (2026-12-22):** the order for 0.1c is now in [BUILD-0.1C.md](BUILD-0.1C.md) (layout first, two test halves, real materials from the start, the longhouse first). The table below is the earlier plan.

| # | Step | Done when |
|---|---|---|
| 1 | Check every ⚠ in section 2 in game | Each part has a code and a recipe |
| 2 | Grass cutting | Dry grass reaches storage |
| 3 | Digger | Soil reaches storage |
| 4 | Simple crafting: stone tools, packed earth, thatch, door, beds | A design's full parts list can be made from raw goods |
| 5 | Place a hut from a command, materials free | Room check passes every time |
| 6 | Real materials, pile, haulers, stakes, scaffolding | Built start to finish with nobody helping |
| 7 | Longhouse, the move, dismantling shelters | Nobody loses a bed during the move |
| 8 | Repairs and deeds | A broken wall is fixed the next day |

## 10. Still open

1. ~~Can a town extend a longhouse, or only build another?~~ By site (decision 253).
