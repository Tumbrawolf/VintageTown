# Town Life: Roads, Digging, Warmth, Food and Danger

> Status: **draft for review (2026-12-19).** Lines marked **[Jess]** are decided. Other choices
> and all numbers are proposals. ⚠ = check in game before relying on it.

Covers release 0.1. See [PLANNER.md](PLANNER.md) for how towns decide and
[BUILDER.md](BUILDER.md) for buildings.

## 1. Roads

**[Jess] The town plans and builds its roads.** They don't wear in from walking.

- **Main roads:** 2 or 3 leave the centre in roughly cardinal directions and bend around hills,
  water and big trees, as in DESIGN.md.
- **Planned once, built in stretches.** The route is chosen when the town is founded, but only
  about 10–15 blocks are laid at a time, when a building or work area needs them. A town of five
  shouldn't have 60 blocks of road leading nowhere.
- **Side paths** link a finished building or work area to the nearest road, as a small project.
- **Size:** main roads 3 wide, side paths 1–2 wide, packed dirt, at most one step up at a time.
- **Work:** the digger and helpers. Dug soil goes to storage, so a road partly pays for the walls.
- **Saved route:** kept as a list of points. Building sites are chosen along it, and it can later
  guide walking over longer distances, where the game's own pathfinding is weak.

## 2. Dig site

**[Jess] One terraced pit that grows over time.**

- **Place:** at the town's edge, where soil is deep or clay or stone shows. At least 12 blocks from
  buildings, fields and roads, and away from water.
- **Shape:** starts about 6 × 6. Each layer is one block deep and set in one block from the layer
  above, so every step can be walked up.
- **Order:** finish a layer before starting the next. Widen the pit once it's 6 deep.
- **Access:** one side is always a walkable ramp. Nobody digs the block they stand on, or the last
  way out.
- **Stop** at water, ore the town can't use yet, or anything built.
- **Fence** round the edge when materials allow (decision 65).
- **Only dig on demand:** the planner sets how much is needed. A pit shouldn't grow because someone
  has nothing to do.

## 3. Warmth

**[Jess] The longhouse has a central firepit that someone tends, so firewood is a real winter need.**

- **Tending** is a short chore, not a job: whoever is nearest and free adds firewood. One person
  wakes to feed it on cold nights.
- **Firewood** is split from logs with an axe and gets its own line in the ledger. Days wanted rise
  through autumn, as with food.
- **Huts** get a small firepit too, tended by the couple.
- **Cold rule:** sleeping or resting in a cold room below freezing counts as a cold night. One
  night lowers morale; three in a row slow work by 25%. Cold doesn't kill in 0.1. It makes a
  hungry winter worse.
- **Fire safety:** the 1.22.7 firepit code has nothing that starts fires around it, so thatch above
  one should be safe.

## 4. Food

**[Jess] People cook simple food at the firepit.**

- **Who:** whoever tends the fire, in the evening. A cook role comes later.
- **What:** single foods that roast directly over a fire, mainly cattail roots and meat.
  Cooked food goes to storage and is counted in satiety.
- **Eating order:** food about to spoil first, then cooked, then raw. Seeds last.

**Grain can be eaten raw,** at about 60 satiety each (wiki), so a full harvest does feed a town.
Porridge is better but needs a cooking pot. **[Jess] No pot in the starting chest** (decision 254): the town makes its first
pot (the potter, or whoever forms clay until there is one), and until then everyone eats food raw or roasted. Porridge is a
bonus, not something survival depends on.

**Poisonous mushrooms.** The gatherer picks every `mushroom-*`, and the eat task takes anything with
a nutrition value, so people would eat poisonous ones. Skip food that costs health.

**Where meat comes from:** hunting (decision 156, [ANIMALS.md](ANIMALS.md)) and what players give. Food is
still mainly crops, berries, mushrooms and roots.

## 5. Danger

**[Jess] People run indoors when drifters or wolves come, and can still die.**

Today they only run *away* from a threat within 8 blocks, which can lead them out into the wild.
Needed:

1. **Alarm:** someone who sees a threat warns everyone within about 30 blocks.
2. **Run to the nearest enclosed town building,** not simply away. If the threat stands between,
   pick another building or run from it as now.
3. **Shut the door** behind the last one in, and stay until it's been clear for a while.
4. **Drop nothing:** carried goods stay in the bag, and work resumes afterwards.

- **Storms:** everyone goes indoors when a storm is close, and stays until it passes. The game exposes
  this: `SystemTemporalStability.StormData` has `nextStormTotalDays` and `nowStormActive`.
- **Healing:** resting indoors while fed slowly restores health. There's no doctor yet.
- **Fairness:** as with hunger, nobody is hurt while no player is near.
- **Sites stay close:** 0.1 work areas stay near enough to run home from, about 40 blocks.

### Doors (checked in the 1.22.7 source)

- **The game's pathfinder knows nothing about doors.** A closed door is just a wall, so townspeople
  can't get through one. No creature code opens doors either, so a shut door also keeps
  drifters and wolves out.
- **An open door still counts as sealing a room** by default, which is probably why sleeping in
  enclosed rooms already works.
- **We can open and close doors ourselves:** `Block.Activate` with `opened: true/false` works for a
  non-player. The vanilla villager activity system does the same.

**Approach:** every town building records its door. A trip through it is split into legs: walk to
the door, open it, step through, close it, walk on. This needs no change to the game's pathfinder.

- **[Jess] Doors never break for townspeople.** The 8% chance is rolled inside the game's own toggle
  code, so we need to avoid that roll rather than call it as is. Fallback: rehang a fallen door at once.

## 6. A day in a 0.1 town

| Time | What people do |
|---|---|
| 06:00 | Wake, eat; planner posts the day's help slots |
| 07:00–18:00 | Work |
| 18:00–20:00 | Deliver goods, cook, eat, sit by the fire |
| 20:00–06:00 | Sleep; someone feeds the fire if it's freezing |

**[Jess] Work stops at 18:00** (decision 255). Today the code still runs work until 20:00 (`bedtimeHour` in the work
tasks' config); changing it is not built yet. Stopping at 18:00 gives time for cooking, and gives players a moment
when the whole town is together. It shortens the day to 11 working hours, so one hut a day
means a block about every 7 seconds.

## 7. Still to check in game

None of these blocks planning.

1. Door legs: does stepping through look natural, and do two people meeting in a doorway cope?
2. Do drifters or wolves attack a shut door, or just wait outside?
