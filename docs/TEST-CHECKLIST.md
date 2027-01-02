# Test Checklist: 0.1a

> For branch `0.1a-planner`, which includes the fixes. About 45 minutes; parts 1 to 3 take 20 and matter most.
> Note anything odd, even small. If something breaks, `server-main.log` is the most useful thing to send.

> **Test menu:** press **Ctrl+Shift+T** (or type `.vtmenu`) for buttons that run the `/vt` commands below: create town,
> info, ledger, plan, spawn, hungry, job, `+1 hour` to `+20 days`, self-check. Fill in the Town, Person and Job fields
> first. `town info`, `ledger` and `plan` open in a scrollable window instead of chat.

## Before you start

- [ ] **Back up any world you care about.** The save format changed, and older builds can't read it after.
- [ ] Push or save anything on your PC that isn't on GitHub yet (`git status`).
- [ ] `git fetch`, then `git checkout main`
- [ ] Close the game, run `.\deploy.ps1`, start the game, and make a **new creative world**.

## 1. Does it load? (5 min)

- [ ] The world opens without errors.
- [ ] `/vt selfcheck`. **Write down every failure.** Some item names in the new `goods.json` are from memory:
      dry grass, reeds, saplings, compost and the powders are the likeliest to be wrong.

## 2. A town and its things (10 min)

Build a closed room with 2 beds, and put a chest outside with bread, berries and a fly agaric.

- [ ] `/vt town create Test`, then spawn 3 people: `/vt npc spawn Test`
- [ ] `/vt town info Test` shows 2 beds and 1 storage. Two people have a bed.
- [ ] Add a **second chest** with food. `/vt town scan Test` still says 1 storage: that one is yours.
- [ ] Look at it, `/vt town give Test`. Now it says 2.
- [ ] Kill someone who has a bed. `/vt town info Test`: they're gone, the third person has the bed, and the
      history says they died.

## 3. Eating (5 min)

- [ ] `/vt npc hungry Test`. They walk to a chest and eat. Nobody eats the fly agaric.
- [ ] They eat several berries but only a piece or two of bread.
- [ ] **Time away:** put plenty of food in the town's chests, at least 2 stacks of bread. Check
      `/vt town ledger Test`, then add 10 days to the clock with the game's `/time add` command. Wait a few
      seconds and check again: it should show about 10 fewer days of food, and nobody binges.
- [ ] The same with only a little food: it stops when 3 days' food is left.

## 4. Ledger and plan (10 min)

Add some logs, seeds, an axe and a hoe to the town's chests.

- [ ] `/vt town ledger Test`: counts match the chests, and food is split by kind.
- [ ] After a day or more, it shows what's going up or down.
- [ ] `/vt town plan Test`: does its first choice make sense to you?
- [ ] Take all the food out. The plan switches to food at once.
- [ ] Put it back, then set the date to late autumn. It should want much more food than in spring.
- [ ] Are the winter dates it gives about right for that place?

## 5. Going away and back (10 min)

- [ ] Fly 1,000 blocks off, add 5 days, and fly back. Beds and chests are all still listed.
- [ ] Save, quit and reload. Everything is as it was.

## 6. Things we couldn't settle without the game

Only if you feel like it. Each answers a ⚠ in the docs.

- [ ] **Doors:** shut a solid door on someone inside. Are they stuck? Do drifters get in?
- [ ] **Crude door:** does a room with one count as enclosed? We expect not.
- [ ] **Thatch:** does a thatch roof count as enclosed?
- [ ] Can a hay bed, a crude door, thatch and rammed earth be made with stone tools only?
- [ ] Put a townsperson near a boat. Anything interesting?

## 7. The planner hands out jobs (branch `0.1a-jobs`, about 15 min)

On by default. Everything below happens only with the setting on (`PlannerAssignsJobs`).

- [ ] **It's on by default.** An old `vintagetowns.json` without the line gets it on too. Start the game and open the world.
- [ ] `/vt town info Test`: each person has a line like `mood: steady (50)`. It may say `mood not known yet`
      until the town's next hourly check: wait a minute, or `/time add 2 hours`.
- [ ] **New people get the job the town lacks.** Spawn 2 more with `/vt npc spawn Test`. Within a game hour they
      become a gatherer and a woodcutter (Bram is already a pinned farmer). `/vt town info Test` shows it, and the
      town's history says `became a ...`. The server log has the same line.
- [ ] **Pinned means pinned.** `/vt npc job Test Bram auto` hands Bram back to the planner; the info line stops
      saying `pinned`. Pin him again with `/vt npc job Test Bram farmer`.
- [ ] **Once a season.** Pin the new woodcutter as a gatherer (`/vt npc job Test <name> gatherer`), then spawn a
      4th person. The 4th takes the missing farmer job. Nobody else changes: it's less than 27 days.
- [ ] **A death fills the gap at once.** Kill the woodcutter or gatherer who isn't pinned. Within a game hour
      someone moves to cover the job, with no 27-day wait. Everyone left shows a lower mood than before.
- [ ] **Grief fades.** `/time add 20 days` (keep food in the chests). Moods climb back toward where they were.
- [ ] Work speed and days off need a long low mood (a week or two hungry), so they're hard to see here. If you
      want to try: empty the chests, `/time add 10 days`, and look at the mood words in `/vt town info Test`.

## 8. Two projects and helping (about 15 min)

`/vt town plan Test` (or the menu's Plan button) now shows a **large** and a **small** project and who works on what.

- [ ] Set up a town of 5: pin them as 2 farmers, 2 gatherers and 1 woodcutter (`/vt npc job Test <name> <job>`), with
      plenty of food. Plan: two projects are listed, and every person has a line. The woodcutter is **not** put on
      food; he is on shelter or storage if either is a need, otherwise `own work`.
- [ ] Empty the food chests and `/time add 1 hours`. Food becomes an emergency (under 3 days): the plan's list now has
      everyone on food, the woodcutter as `gatherer, helping`. `/vt town info Test` shows `today: gatherer, for food
      (helping)` on him, and the town history says he helps. He should walk out and gather.
- [ ] Put food back in. After the next game day (`/time add 1 days`) he goes back to woodcutting.
- [ ] **Pinned people aren't pulled.** Empty the food chests again, and pin the woodcutter with
      `/vt npc job Test <name> woodcutter`. In the emergency he stays on his own work.
- [ ] Nobody stands idle for long. If someone does, send the plan text and `/vt town info`.

## 9. The pathfinder (0.1b, about 30 min)

All from the test menu (Ctrl+Shift+T), section **Walking**. Needs a town with one person (menu: Create town here, Spawn
person), standing near them. **Our pathfinder is OFF by default,** so nothing about normal play changes until you switch it on.

- [ ] **The course builds.** Stand on flat ground with a clear 35 blocks east and press `Build obstacle course`. You get a
      ledge, a tower with a ladder on its west face, a one-wide beam along the top, a second tower, a landing, and a small
      hut with an empty doorway. Place a door in the doorway (any wood door). The ladder may face the wrong way: if you
      can't climb it yourself, swap it for a ladder that points at the tower.
- [ ] **Flat walk.** Look at a block on the ground a few steps away and press `Walk person to looked-at`. A window of
      text isn't used here: the reply says how many steps and what moves; coloured boxes mark the path (blue ground,
      orange climbs, green doors, red drops). They walk and a chat line says when they arrive, with the time.
- [ ] **A step up.** Send them to the top of the ledge (x+3). They step up with no odd hopping.
- [ ] **The ladder.** Send them to the top of tower A. They walk to the ladder, climb it (they glide up; no climbing
      animation is expected yet) and step onto the tower. Then send them back to the ground: they climb down.
- [ ] **The beam.** From the top of tower A, send them to the top of tower B. They cross the one-wide beam and never step off.
- [ ] **Drops.** From tower B, send them to the ground east of the landing. They drop to the landing, then the ground, and
      the route is marked red where they drop. They shouldn't be hurt.
- [ ] **A door.** Send them into the hut, then out again. The door opens as they come near and closes after them.
- [ ] **No route.** Look at a block inside a sealed place (take the door out, or aim at a high roof they can't reach). The
      reply says `No route` with a reason and they stay put.
- [ ] **Stuck.** While they walk, wall them in with blocks. After a few seconds they replan; failing that they are moved
      to the nearest safe spot (never up onto something) and the server log says so (switch `Walk log on/off` on first).
- [ ] **Everyday work.** Press `Our pathfinder on/off` (it says ON) and leave a town of farmers, gatherers and a woodcutter to
      work for a game day: they should eat, work and sleep as before. Anything odd, switch it off again and tell me what happened.
- [ ] **The game's pathfinder is back** when you press the button again, with nothing else changed.

### 9b. Traffic (0.1b step 6)

Needs a town with 3 or more people near the obstacle course. Turn `Walk log on/off` on. Button: `Send everyone to looked-at`.

- [ ] **Ladder queue.** Look at the top of tower A and press `Send everyone to looked-at`. One person climbs at a time; the
      rest wait at the foot (the log says `waits its turn at the ladder`) and follow one by one. Nobody climbs on top of another.
- [ ] **Door queue.** Look at the floor inside the hut and press it. They go through the door one at a time, and it closes
      when the last one is through.
- [ ] **Step around.** Look at a block on flat ground and press it: they gather round without walking into one another
      (the log may say `steps round ... in the way`).
- [ ] **The beam.** Send everyone to the top of tower B. They cross the one-wide beam in a line; nobody falls off.
- [ ] **No deadlock.** However crowded, everyone ends up there within about half a minute, or the log says why not.

Not built yet: avoiding danger (waits for the danger rules), making way for carts and herds (none yet), and ladder
scaffolding (that comes with the builder).

## 10. 0.1c-1 so far (layout and grass, about 20 min)

**Land map and layout** (steps 2 to 4). Buttons are in the menu's `Layout` section. Coordinates are as the in-game map shows them.
- [ ] **Read the land here** in four places (flat, hill, shore, wood). The shares of slope, water, trees and ground match what you see.
- [ ] **Try layout here** shows coloured boxes: gold square, grey road, blue civic site, green, teal and orange lots. The civic site is on higher ground where there is some.
- [ ] **Water.** In pond country the plan crosses small shallow ponds (the summary says how much it fills) and stops at big water.
- [ ] **Create town here**, reload the world, then **Show town layout**: the boxes come back. **Hide layout** clears them.

**Grass cutting** (step 5). Needs a town with a gatherer, a gathering area marked over tall grass (grass at least medium height), and a chest.
- [ ] **No knife.** With no knife or scythe in town storage, a gatherer with nothing else to gather says it needs a knife and cuts nothing.
- [ ] **With a knife.** Put a knife (or scythe) in a town chest. The gatherer fetches it, cuts grass in the area (it drops to very short and grows back), and dry grass reaches the chest.
- [ ] **Berries first.** With ripe berries in the area, the gatherer picks those before grass; in a food emergency it ignores grass entirely.
- [ ] **A limit.** Once the chests hold 400 dry grass, no more is cut.

**Crafting** (step 6; menu section `Crafting`). Needs a town with a gatherer and a chest. Put what is needed in the chest first.
- [ ] **Self-check.** `Self-check` still passes and now includes `Crafting recipes: every product and ingredient exists`.
- [ ] **What can be made.** `What can be made` lists axe, knife, shovel, hoe, packed earth, rammed earth, hay, roofing, ridge, tip, bed and door, with what each takes.
- [ ] **A stone tool.** Put 1 flint and 1 stick in the chest. Type `knife` in the job field and press `Order craft`. A gatherer fetches them, works a moment, and a flint knife goes into the chest; the order is gone from `Show orders`.
- [ ] **Not enough.** Order a hoe with no flint in the chest. Nobody makes one; the gatherer carries on gathering, and once flint reaches the chest, the hoe is made.
- [ ] **A chain.** Put 8 dry grass and nothing else in the chest, order `roof`. Hay is made first, then roofing (4 pieces).
- [ ] **Earth.** Put 6 low-fertility soil in the chest (soil with no fertility) and order `packeddirt`, then `rammed`: 6 packed earth, then 6 rammed earth.
- [ ] **The door.** Put 2 placed logs, 3 sticks and an axe in the chest and order `door`: a crude door is made and the axe stays (a little worn).
- [ ] **The planner.** In a town with farmers but no hoe, and flint and sticks in the chest, a gatherer makes the hoe by itself within a day or so (the plan says `Make a hoe`).

- [ ] **Bags emptied for the night.** In the last hour before bedtime, workers carrying goods walk to a chest (log: `emptying its bag for the night`), put it all away and stop working; their tool stays in hand. Chests fill evenly rather than one by one.

- [ ] **Food targets.** `Town info` lists each food in store with `x of y days` and how long it stays fresh. A fast-spoiling food (berries) stops being gathered once it reaches its target; the gatherer log then says `food spot(s) left alone: the town already holds enough of that food`. Chests no longer fill with one food.

**Digger** (step 7). Needs a town with a chest and one person to be the digger.
- [ ] **Self-check** passes with the new `Digging marker block` line.
- [ ] **Marker.** The creative inventory has an orange `Digging marker`. Place two at opposite corners of a patch of plain soil (not near water), about 5 x 5, standing on the ground. Holding one shows the area as an orange outline.
- [ ] **No shovel.** Give someone the job `digger`. With no shovel in the chests, the log says they need a shovel, and `Town info` shows `digging: 5 x 5`.
- [ ] **A shovel.** Put 1 flint and 1 stick in a chest and order `shovel` (a gatherer makes it), or put a shovel in a chest. The digger takes it from storage.
- [ ] **Digging.** They dig the highest soil first, one layer at a time across the site, never the block they stand on. Soil appears in their bag, and goes to a chest when the bag is full.
- [ ] **Depth.** They stop three blocks below the ground at the markers, leaving an even pit; the log says nothing is left to dig.
- [ ] **Water.** Put a marker area next to water: they never dig a block beside or under water.
- [ ] **Cap.** Fill a chest with 400+ soil: they stop and say the town holds enough.
- [ ] **Night.** At bedtime they empty their bag and stop.

- [ ] **Zones.** Menu `Show all zones` outlines every work area near you with nothing in hand (forestry green, farm yellow, gathering purple, digging orange, unpaired markers red); `Hide all zones` clears them.

- [ ] **Mood buttons.** The menu section `Mood` sets one person (name in the person field) or the whole town to 10, 30, 50, 70 or 90 and holds it there; `Town info` shows the new mood word. At 10 they sometimes stay home and work slower; at 90 they work faster. `free` lets it drift again.

- [ ] **Always replant.** Fell a tree where the woodcutter's bag has no tree seeds: a sapling is still planted (log says `replanted`), also when tall grass has grown on the spot. With seeds in the bag, one is used up.
- [ ] **Clearing.** In a forestry area with no tree ready, the woodcutter goes after bushes, leftover logs and floating leaves (`going to clear ...`), clears them and picks up the drops; log line `cleared ...; picked up N item(s)`. Floating leaves are cleared from about 10 blocks away.
- [ ] **Healthy crowns stay.** Leaves of standing trees (within 4 blocks of a log or branch) are not cut.

- [ ] **Ladders.** With no ladder in storage the digger digs the area one deep only and leaves the ladder spots. Put ladders in a chest (or order `ladder` with 7 sticks in the chest): the digger takes some and digs deeper, hanging a ladder in each cell of the ladder columns along the edge facing the town (1 to 3 of them, spaced apart), so a ladder always runs from the surface to the pit floor. Nobody is left trapped; they climb out by the ladder.

- [ ] **Find people.** Menu `Find person (beacon)` with a name in the person field puts a tall coloured column over them that follows them, and the reply gives their map coordinates, distance, direction and activity. `Find everyone` shows a column in a different colour over each. `Clear beacons` removes them; they also go out after 3 minutes. Someone far away says they are not in loaded land.

**Road laying** (step 8). Needs a town with a planned layout (`Plan town layout here`), a digger with a digging area and a shovel, and a gatherer.
- [ ] **Town info** shows a `Road:` line: cells paved, to pave, left alone.
- [ ] **Soil to earth.** With soil (from the digger) in a chest, the gatherer orders packed earth by itself (log `Road: ... ordered N batches of packed earth`) and packed earth appears in a chest.
- [ ] **Laying.** The digger fetches packed earth (log `fetching packed earth for the road`), walks out from the square, and lays packed earth on the road strip (`laid road at ...`), 3 wide down the middle of each arm, nearest the square first.
- [ ] **Levelling.** On a slope the road is cut and filled to a gentle slope of at most one block per row: high cells are dug down (soil appears in the bag, then a chest), low cells are filled with packed earth, with no gaps or 2-block jumps. Cells too steep (over 3 blocks) are left alone and counted.
- [ ] **Left alone.** Cells with water or a tree on them are skipped and counted, not stuck on.
- [ ] **Walking.** People walk on the finished road, and keep to it when it is the shorter way.
- [ ] **Night.** The digger puts leftover packed earth back at bedtime.

- [ ] **Idle workers help.** A farmer with nothing to do in the fields (log: `has nothing to do as farmer, helps as ...`) goes and gathers, fells or lays road for a couple of minutes, then goes back to farming when a field needs them. A town with nothing to do anywhere leaves them waiting.

**Ground stacks** (step 9, first piece). Menu `Ground stacks (test aid)`.
- [ ] `Lay test stacks beside me` puts three stacks of 20 on the ground 2, 3 and 4 blocks east of you: sticks, oak planks, firewood. Each looks like the game's own pile, and the reply says what went where.
- [ ] Look at a pile: it is the game's own pile model and grows with the count; you can take from it by hand as normal.
- [ ] `Take the test stacks away` clears them.

## What to send back

The self-check failures, anything that didn't match, and what you thought of the plan's advice. That last one
decides whether the planner is ready to start handing out jobs.

**Building pile** (step 9). Menu `Building pile`. Needs a town with chests, and some of the longhouse parts (rammed earth, thatch roofing, hay, soil, packed earth) in them; put a few in a chest to test.
- [ ] Start pile beside me: a chest appears two blocks east and a row of flat cells beside it; the reply lists their coordinates
- [ ] What the pile holds and needs: lists the parts, what is to carry over, make and gather
- [ ] Wait: a gatherer walks to the chest holding a needed good, takes it and carries it to the pile; the activity text says so
- [ ] Goods that stack on the ground (sticks, planks, thatch) end up in a ground stack; everything else in the pile chest
- [ ] While someone is carrying, "on the way" shows the load and a second gatherer is not sent for the same goods
- [ ] The pile chest is not used for ordinary put-away (food, tools, soil never go into it)
- [ ] Remove the pile: goods drop on the ground and the chest goes

**Stake out** (step 11). Menu `Longhouse site`. Needs a planned town layout.
- [ ] Stake out the longhouse: a red-cloth stake at each of four corners on the civic site; the reply gives size, door side and coordinates
- [ ] The footprint is 7 by 13 and its long side faces the square
- [ ] Take the stakes up: all four go, and nothing else changes

**Builder: levelling and floor** (step 12, first part). Needs a staked site and soil or packed earth in the pile or chests.
- [ ] One person becomes builder (`Longhouse site` > `Where the stakes are` names them) and walks to the site
- [ ] High columns are cut, low ones filled, and the whole 7 by 13 ends as one level packed earth floor
- [ ] The four stakes stay at the corners, standing on the floor
- [ ] With no packed earth the builder fetches soil and packs it
- [ ] The count of columns to do falls; when done the builder goes back to their own job

**Builder: walls and doors** (step 12, second part). Needs the floor laid, and planks or soil in the pile or chests; for doors, a crude door or 4+ logs, 6+ sticks and an axe.
- [ ] Walls go up one layer at a time, built from outside; nobody ends up inside a wall
- [ ] With planks in store the walls are plank blocks (4 planks each); without, rammed earth
- [ ] The stakes stand one block outside the corners, out of the way
- [ ] Two doors, one in each long side, facing outwards, both open and close by hand
- [ ] Townspeople walk through the crude doors, opening and closing them, and the doors never fall off
- [ ] `Where the stakes are` shows walls up and doors hung

## Roof and beds (decision 415)

- [ ] Both short ends are filled with wall up to the peak
- [ ] The roof goes on a row at a time from outside, both slopes facing the right way, ridge last
- [ ] The builder gets thatch and beds from the pile, or makes them from hay or dry grass
- [ ] Eight beds, four a side, heads to the long walls, with a way through between the doors
- [ ] The stakes come up when the last bed is in

## Running without a player (decision 422)

- [ ] The log says how many chunk columns are held for the towns
- [ ] Teleport far away for a few game hours: on return, work has moved on and nobody has stopped or fallen
- [ ] No errors and no heavy slowdown while the towns are held


## Storage areas (decision 418)

- [ ] Two storage markers make a blue area; the storage window (menu) lists it with its stacks and the chests, and its buttons set what it holds
- [ ] Carried goods of that kind are stacked there, every other row, a stack topped up before a new one
- [ ] The builder and the pile haulers take from the stacks; an emptied stack leaves nothing behind
- [ ] The ledger counts what is in the stacks; goods that do not fit go to chests

## Surveyor's stick (decision 423)

- [ ] The stick is in the creative inventory; F picks the kind of area
- [ ] Two clicks make an area with no blocks left behind; its outline shows while the stick is held
- [ ] Sneak and click inside takes it away; the storage window's Remove does too
- [ ] A stick-made area is still there after reloading the world, and workers use it
- [ ] Manage mode shows every area; a click inside one opens its settings, and the buttons work

## Room check for beds (step 13)

- [ ] Town info counts the longhouse's 8 beds, and people without a bed are given them and sleep there
- [ ] Breaking a wall block drops the beds from the count (the log says where the air gets out); mending it brings them back

## The hut (step 15)

- [ ] With the longhouse finished, "Stake out a hut" puts stakes on a lot beside the road, door towards it
- [ ] Builders floor, wall, hang one door, roof and put in 4 beds; the stakes come up
- [ ] Town info counts 12 beds, and the longhouse's still count

## Paving the square (decision 424)

- [ ] After the road, diggers lay packed earth over the 25 by 25 square from the middle outward, levelling it
- [ ] With all earth down and stones and soil in store, stone path is made and laid over it
- [ ] Chests, stakes and ground stacks on the square are left alone

## Yards and door paths (decision 425)

- [ ] A path of packed earth runs from every door to the road or square, with steps of one block at most
- [ ] The ground next to each building is level with its floor, two blocks wide

## Raised foundations and retaining walls (decision 426)

- [ ] On a slope the floor and yard are filled up (up to 8 blocks), with a rammed earth wall holding the edge
- [ ] Where the ground stands high, it is cut back and faced with rammed earth
- [ ] The door path still reaches the raised building, and nobody is buried or stranded
- [ ] Where the way to the road is too short to step down, a ladder hangs at the yard's edge and people climb it both ways

## Chests into storage areas

- [ ] With nothing else to do, a townsperson carries matching goods from the chests to the area until it is full or the chests have none

## Trees on a building site

- [ ] With a tree on the staked area or its yard and an axe in storage, the builder fells it first, does not replant it, and the floor comes out whole

## Town cellar

- [ ] "Dig the town cellar" picks a free lot; with 2 ladders and a hay block in storage the diggers dig it
- [ ] The hay hatch is lifted when someone hands food in or out and put back after, and nobody falls in; `/vt stake <town> info` says sealed and cool
- [ ] A chest or basket in storage gets carried down into it, and food then goes there; its block info shows a low perish speed

## The town's own work areas

- [ ] Within half a minute a planned town has its own farm, digging and forestry areas (hold the surveyor's stick in manage mode to see them), clear of roads and lots
- [ ] Farmers, diggers and woodcutters work them; sneak-clicking one with the stick takes it away for good

## Food building

- [ ] With the cellar dug, "Stake out the food building" puts stakes round it; floor, walls, door and roof go up and the hatch stays
- [ ] When it is done a firewood storage area is inside, and townspeople still use the hatch from the middle of the room

## Chest tidying

- [ ] With the same item split over chests standing together, an idle townsperson merges it into one and the others are freed
- [ ] New deliveries go to the chest that already holds that item
- [ ] The town's areas sit close by the square, roads and lots, and woodcutters plant tree seeds from storage in rows in the forestry area

## Reed chests

- [ ] With storage nearly full (under 6 free slots) and cattails nearby, a gatherer cuts them, weaves a reed chest and sets it beside the others
- [ ] With a dug cellar and no container in it, the town makes one and it ends up in the cellar

## Carrying water

- [ ] With a wooden bucket in storage and natural water within 64 blocks, a farmer fills it and pours a source in the middle of a dry field; farmland round it gets moist
- [ ] "Fill the block I'm looking at with water" fills that block, and refuses one where water would run out

## Winter and far trees

- [ ] No crops are sown in winter; clearing a dead crop logs what killed it
- [ ] A woodcutter that cannot reach a tree moves on to trees away from it, not the next one in the same tangle
- [ ] With no bucket but 4 fired jugs in storage (in one chest or several), a farmer collects all four and pours the same way
- [ ] "Tidy the chests now" merges part stacks at once; a delivery also tidies the chests round it, once a day
- [ ] Each felled tree adds 2 seeds of its kind to the woodcutter's bag, until the town holds 16 of that kind

## Repairs, deeds and moving out

- [ ] Break a wall block of a finished building, then "Check buildings for damage now": the builder puts it back (also noticed by itself within half a minute), even with another building half built, and then goes back to that one
- [ ] Make a house deed (stick and dry grass) and right-click inside a closed hut: its beds and chests become the town's
- [ ] When a hut bed is free, someone sleeping in the longhouse moves to it

## Storage shed

- [ ] "Stake out the storage shed" puts it on a lot near the square and the builder puts it up
- [ ] When done it has firewood, sticks, stones and planks areas inside, and the town sets reed chests there when it has reeds

## Scouts and prospectors

- [ ] Set someone's job to scout (menu, "Set job (pin)") in the morning: they walk out about 100 blocks, come back, and "What the town knows of the land" lists what they saw
- [ ] A prospector does the same and lists ore and loose nuggets
- [ ] Both keep going when you are far away from the town

## Camping trips

- [ ] With plenty of food in storage (not winter), a scout takes about three days' food, walks far, sleeps where night finds them and comes back with finds; leftover food goes back to storage
- [ ] With little food, they make a day trip as before
- [ ] Restart the game while someone is away: they walk home

## Builder job

- [ ] "Set job (pin)" with job "builder": that person does the building and repairs, and gathers when there is nothing to build

## Every role filled

- [ ] With 7 or more unpinned people, the plan shows at least one of each job, scout and prospector included
- [ ] An explorer works around town when food is short, or the day they get back

## Hand every job back

- [ ] Pin a few jobs, then "Let the town decide everyone's job": nothing stays pinned and the chat lists each person's job, with every role filled

## Name tags

- [ ] Looking at a townsperson shows their name and job; changing the job changes the tag within a couple of seconds

- [ ] "Find everyone (beacons)": each column is the colour of that person's job, and the list names the colour

## Patchy square

- [ ] As the square is stoned, stone appears in small patches all over it

## Builder not buried

- [ ] While a floor is being laid, nobody gets stuck or jumps about ("got stuck" lines in the log should be rare for the builder)

## Doorways

- [ ] Several townspeople going through one door walk past each other without queuing

## Builder reach

- [ ] The builder places several blocks from one spot, without jumping about, and the roof goes on from the ground

## Stakes in the yard

- [ ] A corner stake in a low spot is raised as the yard is filled, leaving no pit

## Torches

- [ ] With dry grass and sticks in storage, torches are made, then set round the square, along the road, by doors and inside buildings in the afternoon
- [ ] After two days, burned-out torches are replaced

## Moving while away

- [ ] Go 200+ blocks from town for a few minutes and come back: people have moved about, and the log has few "got stuck" lines from that time

## Weeding

- [ ] Farmers with nothing else to do clear grass from empty tilled plots

## Used-up pits

- [ ] A dig area dug out to its floor: the markers come up; a large soil one is tilled and sown by farmers
- [ ] A small one gets storage areas inside and a hay cover laid from the edge inward, with the ladders left open
- [ ] The town marks a new digging area

## Traces and foraging

- [ ] A scout returns reporting traces where loose nuggets lie; the finds list says "not checked yet"
- [ ] The next prospector trip walks to it, and the record says ore confirmed or not
- [ ] Away with no food, a scout or prospector picks berries or mushrooms and eats

- [ ] "Send all explorers out now" in the menu makes a scout who just got back set out again

## Scaffolding

- [ ] With sticks in storage, scaffolding goes up along both long walls before the roof, and the builder walks up its steps
- [ ] The doors stay usable underneath
- [ ] After the roof it is taken down and the sticks go back to storage

## Signs

- [ ] Each finished building gets a readable sign beside its front door, facing away from it
Explorers head out without drifting back to town when a leg is blocked (decision 457).
Walk up to an explorer far from town: they are animated (decision 458).
Follow an explorer a long way out and stay behind them: the ground does not vanish (decision 459).
Reopen the game with an explorer out: they carry on the same way (decision 460).
The hay comes off the pit floor and a cover goes on at ground level (461). A fence with one gate goes up round each pit, and townspeople open the gate, pass and close it (462, 463). Needs logs, sticks and an axe.
A gatherer picks a ripe bush once and moves on (decision 464).
A digger with something the cellar will not take stores it elsewhere and does not loop at the hatch (decision 465).
Nobody stands at the cellar hatch delivering over and over (decision 466).
With the cellar nearly full, a new chest is woven and set down there (decision 467).
Stake a new building some way from the pile: the pile moves beside it within a few seconds with its goods. With nothing staked it collects nothing (decision 469).
The pile sits on the grass at the edge of the road near the site, leaving the paving and the walkway clear (decision 470).
Builders put up all the scaffolding without standing about (decision 471).
With the cellar full, builders finish the building, and the town does not say building is on hold (decision 473).
Signs hang on the wall beside each front door, readable, the old posts gone (decision 474).
The half-laid hay cover in the old dig pit gets finished (decision 477).
The small ladders in the pit's hay cover are gone, and the cover closes where they were (decision 478).
Each farm gets a fence with one gate, and farmers go through the gate (decision 480).
Work buildings go up after the storage shed: farmhouse, lumberyard, craft workshop, smithy, miners' hut (once there is a quarry), potter's workshop, guardhouse, each beside its work (decision 615).
The smithy has a roofed firing yard with the forge and anvil under it; builders reach its roof from the ground (decision 615).
The food building is longer than the cellar, with the cooking fire, oven and quern inside; the cellar hatch is still clear (decision 615).
Farmers sleep in the farmhouse, miners in the miners' hut, guards in the guardhouse (decision 615).
Each work building gets one chest of its own goods; the lumberyard stacks firewood and sticks (decision 615).
The farmhouse's yard holds the skeps and their flowers (decision 615).
With a craft workshop built, the crafter and tailor walk in to make things, and the tanning barrels stand inside (decision 616).
With the food building and craft workshop roofed, someone pours water into a hole in each floor, and the cook and tailor use it (decision 617).
A town with no flat lot picks one anyway: trees are felled and the ground cut level before the cellar is dug (decision 618).
Found a new town: its longhouse stands with its beds within a few seconds (decision 619).
A town on rocky ground still digs a cellar, with no pickaxe, and the stone goes into storage (decision 620).
Found a town beside a chest of your own: the town leaves it alone until you hand it over (decision 621).
A townsperson standing at a chest with a bag in it puts it on; with spare reeds the town weaves hand baskets (decision 622).
In the storage shed each chest holds one kind of goods; write "food" on a labelled chest and food goes there (decision 630).
The town window lists what each person likes to eat; a favourite in their food fills them a bit more (decision 625).
Town menu, Scouts' map: a drawn map with north up, coloured spots and the list beside it (decision 626).
Animal pens (decision 623): a deep old pit or a fenced yard; young animals arrive, stay put, are fed, give eggs and milk, and the extra are butchered. Hunters leave them alone.
Market stall (decision 624): right click the stall in the square; buy spare goods, sell what the town wants from your hand, for rusty gears.
Home cellars (decision 627): when nothing is being built, diggers dig a 3 by 3 cellar under each hut, then under work buildings; rock needs a pickaxe; the floor stays open only at the hatch.
Great cellar (decision 627): after every house and work building has a cellar, stairs go down from inside the longhouse to a room under the square, with doors on the way; unused goods are kept there.
Tiled roofs (decision 628): with a potter and clay, shingles are fired and thatch roofs turn to tile piece by piece.
Outcast camp (decision 629): most new towns have one 600 to 4500 blocks off (the server log says where); lean-tos, a fire, a basket and two outcasts.
Stone walls (decision 631): on ground with no soil and no planks, builders wall with cobblestone made from loose stones and clay.
Brick walls (decision 632): with a potter and the roofs off thatch, walls turn to brick a block at a time; watch for bricks, lime and mortar being made first.
Raised plots (decision 633): a town with no ground for a field plans small plots on the rock and diggers carry soil to them. Founding where there is hardly any soil is refused.
Bags (decision 634): with coats done and spare leather or flax, the town makes a backpack or a linen sack and somebody puts it on.
Tool racks (decision 635): racks go up on the end walls of the shed and longhouse and one in each work building, and each hangs its own tools. Check the tools show on the rack and the rack sits flat on the wall.
Well (decision 638): a roofed stone well goes up in the town square at once, free. Check the roof and stone ring look right, the water stays in, nobody walks into it, and farmers and the cook draw water there.
Couples (decision 640): people show a first and family name; after some game days two become a couple and share one. The town history and the people list say who.
Family houses (decision 641): a couple gets a hut, both move into it, and nobody else sleeps there. The people list says whether a couple has a house yet.
Children (decision 642): a child appears beside a parent, wears clothes, is smaller, walks and sleeps with the right animations, sleeps in the family hut, and never works.
Growing up (decision 643): a child of age becomes an adult with the same name, moves out to the longhouse and starts working; nobody is left with two bodies.
Stone walls without clay (decision 644): on rocky ground with no clay near home, the walls still go up in cobblestone from stored stones.
Founding on rocky or mountain ground (decision 645): the town moves to nearby ground with somewhere to farm and dig, and says how far and which way.\n
- [ ] A small child is seen playing; a half grown one picks crops, weeds, gathers or carries in the daytime and plays in the afternoon.
- [ ] Where people keep falling off a ledge two or more blocks high, ladders appear on it and the town history says so.
- [ ] Wells appear beside road junctions once the road there is paved, and do not block the road.
- [ ] The cook makes stews and soup as well as porridge; jam is put up where there is honey; a fruit or meat pie comes out of the oven.
- [ ] In a brand new world a town stands near spawn without any command; with ScatteredTowns set, more appear further out.
- [ ] Towns in a new world are at least 2,500 blocks apart and list each other; some far ones are already built, with people, roads and stocked chests.
- A cooking fire out of doors gets two posts and a beam over it, and stays lit in the rain.
- A big stew cooks through on one lot of firewood.
- Walk far from a town, sleep some days, walk back: chests, crops and trees show the days that passed.

## 0.2: ruins, found towns, leader and books

- The bookshelf in the longhouse looks right (back to the wall, textured) and opens a window of books.
- The leader's name tag says "leader"; right-click them with an empty hand: a window lists the books; taking one gives a written book, readable, with its author's name.
- `/towns` lists a town you have been to, with distance and direction.
- A graveyard has a fence with a gate and a sign on each grave.
- A ruin looks worn, not broken apart: gaps in roofs and walls, grass indoors in later years.
- A scattered town in a new world has its buildings, people with family names, a graveyard and a shelf of histories dated from its founding.
- Now and then one of them is a ruin, worn according to how long ago it fell.
- Where a town's leavers have camped: a fire, hay beds under the lean-tos, people sitting with their names (some "(rough)"), each saying a line when right-clicked.
- A camp: a storage vessel under a hay block a few steps from the fire, six turnip plots to one side. In autumn its people appear in a town with spare longhouse beds; in spring they are back.
- A library: a table in the middle and two more shelves; any of its shelves opens the town's books. A ruin in its second year has saplings in and around its buildings.
- [ ] Empty a watched town's stores for a few days: people say they are leaving (chat), walk out of town and are gone; the
      town history says why. With any food stored, nobody leaves.
- [ ] In autumn a camp is taken in only by a town with food for the whole winter and the newcomers; with less, they stay out.

## Talk (0.3)

- Right-click a townsperson with an empty hand: our window opens, not the game's dialogue, and they stand still.
- Ask each question: nothing said is untrue. A stranger is not offered the news.
- Once Known, "Anything I can do?" may name something for themselves. Bring it and press Give: they thank you, pay, and think better of you.
- The leader's window has a button for the town's books.
- Close the window: they go back to work.

## Joining (0.3)

- Once Liked, a townsperson's window offers "Could I join the town?". Ask, come back after seven in the evening, and talk to anyone: you are told the answer.
- Refused: a reason is given, and asking again within 5 days is turned down.
- As a member, "I would like a lot of land": pick a size, with or without a hut, then one of the places. Gears are taken, or goods held in the hand.
- The lot has a sign and corner torches. With a hut, the town builds one on it.
- Put a chest and a bed on your lot: townspeople leave both alone.
