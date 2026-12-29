# Jobs in detail

How each job works day to day, what it needs, what it's limited by and how it links to other systems. One job at a
time, as Jess answers questions (2026-12-21). What each job is in short is in [DESIGN.md](DESIGN.md); who does what
and when is in [PLANNER.md](PLANNER.md). Marked **[Jess]** are Jess's answers; the rest is what the game already does.

Order of going through them: the three working jobs (farmer, gatherer, woodcutter), then builder, digger and potter,
then guard, hunter, herder and miner, then the crafting and town-life roles.

## Farmer

**Routine [Jess]: work through the field in order of need,** as now: harvest ripe crops first, then water, fertilise,
plant, till, level and lay better soil (`FieldPlanner`). Walks to storage when the bag is full or seeds run out.

**Winter [Jess]: farm-adjacent chores.** With nothing to grow they mend fences, make and repair hoes and baskets, turn
compost and clear the field, and help the town (helping, PLANNER.md section 4) once there is nothing left to do.

**Skill [Jess]: improves with practice in four ways:**
- **Yield:** experienced farmers get a bit more from each harvest; beginners lose some.
- **Speed:** work timers shorten with practice.
- **Crop knowledge:** harder crops and better rotations unlock, tied to the town's knowledge system (KNOWLEDGE.md).
- **Better seed returns and crafting:** they get more seed back from a harvest and can craft farm goods (baskets, tools).

**Limits [Jess]:**
- **No hoe, seeds or water:** they ask the planner for tools or seeds (Needs: tools, seeds) and wait.
- **Danger nearby:** they run indoors when wolves or storm monsters come, and go back after (DANGER.md).
- **Field size by land and people:** a farmer tends only so many plots (`Adviser.PlotsPerPerson`, 35 blocks per person
  for a year); more land needs more farmers.
- **Weather:** rain waters crops for free, frost kills tender crops (plants only what ripens before frost, decision
  59), and drought means more watering.

**Not built yet:** winter chores, the four skills, and indoor running. The routine, tools, seeds, field size and
frost checks are built.

## Gatherer

**Routine [Jess]: gather by town need.** The planner's list steers them: food first when food is short, then tool
materials (sticks, stone, flint), then seeds, then anything useful (`Helping.RoleJobs`: food, seeds and tool needs).
Today they take whatever is nearest in the gathering area (ripe berries, reeds, mushrooms, loose sticks, stone and
flint, items lying about) and bring full loads to storage; choosing by need is not built.

**Fishing yes, hunting no [Jess].** Gatherers fish and trap near water but leave hunting to the hunter job.

**Skill [Jess]: improves with practice in three ways:**
- **Plant knowledge:** learns which berries, mushrooms and herbs are safe or valuable; beginners avoid the risky ones
  and miss rarer finds.
- **Speed and carrying:** faster picking and bigger loads.
- **Finding things:** a wider search area, and spots rare plants, herbs and ore outcrops.

**Limits [Jess]:**
- **Don't strip the land:** leave some of each patch so it regrows, and stop on a patch that is nearly bare.
- **Danger nearby:** run indoors when wolves or storm monsters come (DANGER.md).
- **Poison and safety:** never eat or bring in poisonous things such as fly agaric, unless the town knows how to use them.

**Not built yet:** choosing by need, fishing, the three skills, leaving some of each patch, and running indoors.

## Woodcutter

**Routine [Jess]: all four.**
- **Fell, clear and replant:** fell trees, trim branches and stumps, replant a sapling for each tree, carry the logs in.
  Built today, apart from trimming.
- **Process wood:** split logs into firewood, saw planks if a saw exists, sort logs by kind in storage.
- **Tap resin and collect bark:** resin from pine and acacia (regrows after 168 in-game hours), and bark for tanning
  or thatch. **[Jess] Mark dedicated resin trees to tap.** A resin marker or tag on a
  tree. Admins, players and the town can mark a tree; a marked tree is never felled and is tapped when its resin has regrown (168 in-game hours).
- **Supply the builder:** fetch the specific logs and planks the active building project is short of (the planner's
  shelter and storage needs, PLANNER.md section 3).

**Forest [Jess]: need-driven.** They cut as much as the town needs. The planner raises "plant more trees" as a need
when forests thin (a new need; not in `Adviser.Needs` yet).

**Skill [Jess]: improves with practice in three ways:**
- **Felling speed and axe care:** fells faster and wears the axe less.
- **Tree knowledge:** which trees give which wood, which are worth resin, and where fruit trees are (and spares them).
- **Safe felling:** beginners sometimes drop a tree badly (logs lost, a chance of damage); experts fell cleanly.

**Limits [Jess]:**
- **No axe:** asks the planner for one; with none, makes a stone one from gathered materials (PLANNER.md section 3).
- **Danger nearby:** runs indoors from wolves or storm monsters; forests are riskier than fields.
- **Spare what's valued:** fruit trees, resin trees, trees near buildings, and trees claimed by players or other towns.
- **Distance and weight:** only works within reach of town and carries limited loads, so a far forest needs a cart or a
  closer forestry area.

**Not built yet:** trimming, processing, resin and bark, supplying the builder, the planting need, the three skills,
fruit-tree sparing beyond today's claims and placed-log rules, distance and weight limits, and running indoors.

## Builder

What gets built, where and how is in [BUILDER.md](BUILDER.md). This is how the builder works day to day.

**Routine [Jess]: build in work shifts.** A set number of hours a day on the project, and the rest of the day fetching
materials and tidying the site, so a hut takes about 1.5 to 2 days (BUILDER.md).

**With nothing to build [Jess]:** repair (broken walls, roofs, doors, roads and fences), prepare materials (stone,
clay bricks, planks and thatch ahead of the next project), dig and level building sites and clear rubble (shared with
the digger), and help the town through the helping system.

**Skill [Jess]: improves with practice in three ways:**
- **Speed:** faster block placing and less wasted material.
- **Building types:** beginners build huts; practice and knowledge unlock longhouses, workshops and finer detail
  (architects later).
- **Site judgement:** better at choosing flat, safe sites and fitting buildings to the land.

**Limits [Jess]:**
- **Missing materials:** stops and raises a materials need (logs, planks, stone, clay) until supplied.
- **Danger nearby:** stops and runs indoors when wolves or storm monsters come.
- **Reach and scaffolding:** builds from scaffolding for high walls and places only within arm's reach.
- **[Jess] The pathfinders must be updated** so people can climb and build properly; current NPC pathing is messy.
  Needed: climbing ladders and scaffolding, standing on the structure being built, getting down again, and not
  walling themselves in or leaving a roof they can't descend from.

**Not chosen:** no weather or night rule for building was picked, and several builders on one project was not picked as
the routine (the planner's helping can still put more hands on it).

**Not built yet:** all of it. There is no builder job yet; shelter, tools and storage in the planner are answered only
by supply work until it exists.

## Digger

**Routine [Jess]: both.** Dig by what the town needs (the planner asks for clay, sand, gravel or stone, and the digger
picks the matching spot or layer), but always finish a layer cleanly and leave a safe, terraced, fenced site, worked
layer by layer (soil, clay, sand, gravel, stone) with stairs or ramps to climb out (`DigPlanner`).

**Spoil [Jess]: store it, and sell the excess.** Soil and rubble the town doesn't need goes into storage, and what
piles up beyond use is sold through trade (TRADE.md). A town may later need a **bulk storage warehouse**, or an
**open storage site** (a yard for soil, stone and gravel) built for it; the planner's storage need would raise that.

**Skill [Jess]: speed and tool care.** Digs faster and wears shovels and picks less. (Reading the ground and safe
digging were not chosen.)

**Limits [Jess]:**
- **No shovel or pick:** asks the planner for one; makes a stone one if none (PLANNER.md section 3).
- **Water and caves:** stops before breaking into water, lava, caves or other people's builds, and fences the site.
- **Depth limit:** digs only to a set depth (today `MaxDigDepth` 6 blocks), and refills pits left open.
- **Danger nearby:** climbs out and runs indoors from wolves or storm monsters.

**Built first version (decision 389, 0.1c-1 step 7):** soil only, in hand-marked dig areas (digging markers), layer by layer, no depth limit since decision 482 (down to rock, water or a hollow, never more than one below the lowest ladder), shovel from storage, stops at water and at 400 soil in store. The "dig sites, terracing and fences" described here were never built.

**Not built yet:** the planner choosing a layer by need, selling spoil, the warehouse or open yard, tool care, and
running indoors. Dig sites, terracing and fences exist in `DigPlanner`.

## Potter

**Routine [Jess]: both.** Fills orders first (a cooking pot, storage vessels, bricks for a building), then makes stock
of common pots while the kiln is going, in batches fired when there is a full load. What the potter forms from clay is
in `config/buildrecipes.json`.

**Kiln and fuel [Jess]:**
- **Tends it themselves:** loads the kiln, lights it, watches the burn and unloads it.
- **Orders firewood:** raises a firewood need with the planner and waits for woodcutters to supply it (woodcutters
  split firewood, see Woodcutter).
- **Fails sometimes:** a bad firing cracks some pieces, more often for beginners.
- **Orders from traders, and surplus to sell:** traders can place orders, and the potter makes a surplus of some items to
  sell (TRADE.md).
- Fire safety (thatch kept well away from pit kilns) is a standing rule from PLANNER.md, not a choice here.

**Skill [Jess]: improves with practice in three ways:**
- **Forming speed:** faster, with less clay wasted.
- **Firing quality:** fewer cracked pieces and better heat control.
- **More shapes and glazes:** finer pottery, tiles and glazed pieces that sell for more.

**Limits [Jess]:**
- **Clay supply:** needs clay from diggers; stops and raises a clay need when it runs low.
- **Kiln and fuel:** needs a built kiln and firewood; without them the town asks for a kiln.
- **Water and tools:** needs water (a well or river nearby) and basic tools.
- **Danger nearby:** stops and goes indoors from wolves or storm monsters.

**Not built yet:** the job itself (the kiln block exists), orders and surplus, firewood and clay needs in the planner,
failed firings, the three skills, and running indoors.

## Guard

When guards appear (about 8 adults), their weapons, and their day and night loops are in [DANGER.md](DANGER.md).

**Routine [Jess]:** patrol (the loop of gates, stores and fields by day; turns on watch at night), train (practise at a
yard to improve combat skill and morale, within the gear cap) and maintain defences (repair walls, gates, doors and
lamps, and keep weapons and armour in order). Helping the town was not chosen for guards.

**Threats [Jess]: depends on numbers.** Fight outside against lone creatures; hold the line (a gate or door) and shelter
people when outnumbered (DANGER.md).

**Skill [Jess]: improves with practice in three ways:**
- **Combat:** hits harder and takes less damage, up to the gear cap.
- **Awareness:** spots threats from further away, and tells storm creatures from wolves from raiders.
- **Leadership:** experienced guards steady others, so nearby townspeople panic less.

**Limits [Jess]:**
- **Gear cap by town tech:** weapon and armour quality is capped by the town's tech level and smithing (DESIGN.md).
- **Weapons from storage:** starts with flint spears; the planner supplies better gear.
- **Fatigue and shifts:** guards need sleep and rest, so a town needs enough of them to rotate.
- **Won't leave their post:** never abandons the town to chase a threat far away, or leaves a gate unattended.

**Not built yet:** the guard job itself (training, repair, shifts, the three skills, the gear cap).

## Hunter

A dedicated hunter appears in towns of 6 or more; below that gatherers fish but don't hunt (decision 185).

**Routine [Jess]: both.** Regular hunting trips, a loop every day or two that keeps storage filling steadily, and the
planner can send them out urgently when food is short, or hides and bone are needed.

**Land and animals [Jess]:**
- **Leave breeding stock:** never hunt the last pair of an animal near the town, and leave the young alone.
- **Use everything:** bring back meat, hides, bone and fat.
- **Trap as well as hunt:** sets and checks traps.
- **[Jess] Hunters prefer to travel in groups with other hunters,** so with two or more hunters they go out together
  (safer and carries more). A lone hunter in a small town goes alone, and carefully. Group hunting is also how big or
  dangerous game gets taken.
- Not chosen: limiting hunting to a marked area.

**Skill [Jess]: improves with practice in four ways:**
- **Tracking:** finds game faster and knows where animals gather by season.
- **Marksmanship:** hits at longer range with less waste.
- **Butchering:** more meat, hide and bone from each animal.
- **Speed:** faster over the whole hunt.

**Limits [Jess]:**
- **Weapons and ammunition:** needs a spear or bow and arrows from storage, and asks the planner to make more.
- **Danger:** won't hunt where dangerous animals or storm creatures are, and returns before night.
- **Carrying:** only so much at once, so big game needs a second trip or help.
- **Spoilage:** meat spoils, so it goes straight to storage and the town salts or smokes the surplus.

**Not built yet:** the hunter job and all of the above.

## Herder

Feeding, milking, fences, catching calves and breeding are in [ANIMALS.md](ANIMALS.md). A herder is a job once there are
more than a handful of animals.

**Routine [Jess]: all four.**
- **Feed and water:** fill troughs and feed from storage or the pasture, more in winter.
- **Collect and milk:** eggs and wool, milking cows and goats, and take produce to storage.
- **Mend and move:** mend fences, move animals between pens and pasture, and clean pens.
- **Tend bees and breeding:** look after skeps, and arrange breeding and raising calves when conditions allow.

**Herd size [Jess]: grow while there's room.** Breed whenever there's pasture and food; the planner raises a pen need
when it's full. (This replaces ANIMALS.md's "match winter feed" culling as the rule; winter feed still limits growth.)

**Skill [Jess]: improves with practice in four ways:**
- **Animal handling:** animals stay calmer, produce more and are easier to move; unlocks breeding.
- **Husbandry knowledge:** diets, disease signs and breeding pairs; fewer losses over winter.
- **Speed:** faster rounds and less wasted feed.
- **Animal trust:** animals don't avoid them, so they can be approached, milked and led without fleeing.

**Limits [Jess]:**
- **Pens, fences and pasture:** needs built pens and fenced pasture; animals crowd or wander without them.
- **Feed supply:** needs hay and grain from the farm; a shortfall raises a need.
- **Danger:** brings animals in and runs indoors from wolves and storm creatures; wolves hunt the herd.
- **Disease and weather:** cold, heat and disease can cost animals; winter shelter helps.

**Not built yet:** the herder job and all of the above.

## Miner

A separate miner role comes later (decision 97). Prospectors mine only when a town has no miner.

**Routine [Jess]: both.** Steady work keeping stocks of stone and common ores up, but the planner can redirect them to
a scarce ore. They haul it out and store it sorted.

**Mine design [Jess]:**
- **Shafts and tunnels with supports:** planned shafts and side tunnels, with roofs propped and the way lit.
- **Surface and shallow first:** open pits and outcrops first; underground only as the town learns how.
- **Ventilation and water:** watches for gas, flooding and cave-ins, and backs out when unsafe.
- **Works with the digger:** the digger moves spoil and makes access ramps; the miner does the ore itself.
- **[Jess] Minimum height below the surface:** diggers must clear the upper layers first, and the miner may branch off
  into tunnels only once the shaft is deep enough. The digger's depth limit (today 6 blocks) is the starting point;
  **Confirmed [Jess]: 8 blocks.** Diggers clear the upper 8 layers first; the miner branches off below that. (The digger's
  own depth limit today is 6, so it rises to at least 8 where a mine is planned.)

**Skill [Jess]: improves with practice in four ways:**
- **Mining speed and tool care:** faster, with less pick wear.
- **Reading rock:** spots veins, avoids cave-ins and unstable ground, wastes little effort on poor rock.
- **Ore knowledge:** which ores are worth working and how rich a deposit is, tied to prospector reports (KNOWLEDGE.md).
- **Bigger yields:** more ore from each deposit.

**Limits [Jess]:**
- **Pick and tools:** needs a pick and light from storage; asks the planner for more.
- **Known deposits:** mines only where a prospector, or the town's knowledge, has reported ore.
- **Danger underground:** cave-ins, gas, flooding and monsters in the dark; stops and leaves when unsafe.
- **Depth and haul distance:** digs only to a set depth and carries limited loads, so deep mines need a closer store or a cart.
- **[Jess] Lighting:** miners build **crude torch holders that only NPCs can use**, so mines are lit without using
  the player's own torches or blocks. (A new block: usable by townspeople, not by players.)

**Not built yet:** the miner job and all of the above.

## Cook

Until the cook role exists, whoever tends the fire cooks simple food at the firepit in the evening (TOWN-LIFE.md section 4,
decision 89). The dedicated cook is planned for release 0.9 (ROADMAP.md).

**Routine [Jess]: all five.**
- **Prepare meals:** cook for the whole town through the day (porridge, stews, roasts, bread) and set food out at
  mealtimes.
- **Preserve food:** salt, smoke and dry meat and fish, make cheese, pickle or dry vegetables, so winter food keeps.
- **Keep the kitchen:** tend the firepit or hearth, keep firewood and water stocked, clean and mend pots.
- **Plan the menu:** mix foods for variety and favourites, and hold feasts when stores allow (MORALE.md step 2).
- **Make extra food for sale or long storage:** surplus goes to trade (TRADE.md) or into long-keeping stores.

**Meals [Jess]: yes, better satiety and morale.** Cooked and mixed meals fill more and lift mood; a varied table counts
for more than raw food. (Today's satiety counts cooked food as the food item's own value; the bonus is new.)

**Skill [Jess]: improves with practice in four ways:**
- **Recipes:** learns more of them, also from books or travelling traders (KNOWLEDGE.md).
- **Taste and quality:** better meals, so more morale and satiety from the same food.
- **Preserving and spoilage:** less waste, and food keeps longer.
- **Speed and stretching food:** cooks faster and gets more meals from the same ingredients.

**Limits [Jess]:**
- **Pots, fire and fuel:** needs a cooking pot (the potter makes it), a firepit or hearth, firewood and water.
- **Ingredients:** works only with food in storage, and raises a food need when low. Never uses seed grain.
- **Town size:** appears only once there are enough mouths to feed; in a small town people share the fire.
- **[Jess] Avoid poisoning the town:** never cooks poisonous food (fly agaric); a skill of knowing the safe ones. (Fire
  risk near thatch is the standing rule from TOWN-LIFE.md.)

**Not built yet:** the cook job. Simple firepit cooking is planned for 0.1d.

## Blacksmith

Makes anything metal. Planned for release 0.6, "Knowledge and metal" (ROADMAP.md). A town's guard gear cap follows its smithing.

**Routine [Jess]: all four, plus a reserve.**
- **Fill orders:** tools, weapons, nails, hinges and building metal, in the order of the planner's needs.
- **Smelt and cast:** runs the bloomery or furnace, smelts ore into ingots and alloys, and casts simple pieces.
- **Repair and recycle:** mends worn tools and gear, and melts down broken metal for reuse.
- **Make goods to sell:** surplus metalwork, and orders from traders and players (TRADE.md).
- **[Jess] Keep some surplus ore for special orders or planner needs:** a reserve is held back, not all smelted or
  sold, so an urgent tool or a special order can be answered at once.

**Tech [Jess]: town knowledge unlocks it.** Copper first, then bronze, iron and steel as the town learns each
(KNOWLEDGE.md), and the guard gear cap rises with them. The smith's own skill does not gate what can be made.

**Skill [Jess]: improves with practice in four ways:**
- **Smithing quality:** better tools and weapons: more durable, sharper, a higher gear tier.
- **Smelting yield:** more metal from the same ore.
- **Speed and fuel use:** faster, using less charcoal or coal.
- **New metals and shapes:** alloys and new items, with practice and knowledge.

**Limits [Jess]:**
- **Forge, anvil and fuel:** needs a forge, anvil, tools, and charcoal or coal; asks the planner for the building and fuel.
- **Ore and ingots:** needs ore from miners; stops and raises a need when low.
- **Knowledge:** can't make what the town hasn't learned, and a killed smith can lose that knowledge (DESIGN.md).
- Not chosen: fire and heat danger as a limit (the standing fire rule near thatch still holds).

**Not built yet:** the blacksmith job and all of the above.

## Tinker

Makes technology and machines. Starts with copper and odd repairs (DEPTH.md); planned for release 0.9.

**[Jess] Mechanical helpers** (decision 359): a town with a tinker can build or restore the game's mechanical helper
(`entities/lore/mechhelper.json`) to work for it. Like the cult's bells and locusts, it is a tool of the town, not a person.

**Routine [Jess]: all four, plus research.**
- **Odd repairs:** tools, lamps, locks and small mechanisms around town, taken as they come up.
- **Make gadgets:** useful devices (locks, lamps, simple tools, clockwork) from copper and parts.
- **Look after machines:** builds and maintains mills, pumps, presses and lifts once the town has the knowledge.
- **Experiment:** tries new designs, with some failures along the way.
- **[Jess] Research advancements for other jobs:** the tinker works out better methods and tools for farmers, smiths,
  builders and the rest, which then become town knowledge (KNOWLEDGE.md).

**Inventions [Jess]: both.** Knowledge unlocks known machines, and the tinker's experiments can discover new ones,
which then become knowledge.

**Skill [Jess]: improves with practice in four ways:**
- **Repair and craft quality:** better, longer-lasting repairs and finer gadgets.
- **Machine knowledge:** builds and maintains more complex machines with fewer faults.
- **Invention:** a higher chance that an experiment succeeds and teaches the town something.
- **Speed and economy:** faster work using fewer materials.

**Limits [Jess]:**
- **Workshop and parts:** needs a workshop, tools and metal parts from the smith.
- **Failed experiments:** can waste materials or cause small accidents.
- **Power and upkeep:** machines need power (water, wind, people) and regular upkeep, or they break.
- **[Jess] Inspiration:** new events or items, and talking with new people or travellers, give ideas that speed up work
  (an inspired tinker researches faster for a while). Inspiration can also strike at random, rarely. Without it
  research is slow.
- Not chosen: losing a tinker losing knowledge as a limit (the general knowledge-loss rule in DESIGN.md still holds).

**Not built yet:** the tinker job and all of the above.

## Clothier

Makes clothes and tans hides. Arrives at about 12 people with hides or flax (DEPTH.md); planned for release 0.9. Uses hides
and flax, plus wool if a wool mod is installed (ANIMALS.md).

**Routine [Jess]: all four.**
- **Tan and cure hides:** scrapes, soaks and tans hides into leather, using bark, water and time.
- **Spin, weave and sew:** turns flax (and wool where there is some) into thread and cloth, and sews clothes.
- **Clothe the town:** makes warm clothes for everyone in the order the planner needs, and replaces worn ones.
- **Make goods and bandages:** leather goods, bandages and cloth for building and trade.

**What clothing does [Jess]: all four.**
- **Warmth in winter:** cold work slows less (DEPTH.md); unclothed people suffer more in a hard winter.
- **Morale:** good clothing lifts mood; ragged clothes or none lower it a little (MORALE.md).
- **Looks:** townspeople visibly wear what the clothier makes, so a town's wealth shows in what people wear (ART.md).
- **Trade value:** fine cloth and leather goods sell well to traders and players (TRADE.md).

**Skill [Jess]: improves with practice in four ways:**
- **Craft quality:** warmer, tougher, better-looking clothes that last longer.
- **Tanning and cloth knowledge:** finer leather, cloth and dyes.
- **Speed and economy:** faster work using less hide and flax.
- **Design and fashion:** distinct styles, so each town looks a little different.

**Limits [Jess]:**
- **Hides, flax and wool:** hides from hunters and herders, flax from a farmer's plot; raises a need when short.
- **Tanning supplies:** bark (woodcutters), water, and a tanning rack or pit.
- **Tools and workshop:** a loom or spinning tools, needles, and a workshop space.
- Not chosen: a town-size limit (the roughly-12-people arrival in DEPTH.md still sets when the role starts).

**Not built yet:** the clothier job and all of the above.

## Architect

An advanced builder, needed for chiselled detail. Arrives at about 16 people, with iron, and takes planning over from the
builder: finer buildings, chiselled detail, and the hall at the centre (DEPTH.md). Planned for release 0.9.

**Routine [Jess]: all four.**
- **Plan the town:** takes over layout planning from the builder: sites, roads, plots, and where the next buildings go.
- **Design buildings:** draws up finer buildings and the hall, choosing materials and details for each.
- **Direct builders:** oversees builds, marks out sites and checks the work, while builders do the labour.
- **Chisel detail:** does the fine stone and wood detailing themselves (chiselled blocks, trim, carvings).

**Look [Jess]: distinct town style.** Each architect leans toward a style (materials, roofs, layout), so towns look
different from each other.

**Skill [Jess]: improves with practice in four ways:**
- **Design quality:** finer, more efficient and more beautiful buildings.
- **Planning and layout:** better use of land, roads and defence, and growth that doesn't box the town in.
- **Chiselling and detail:** more intricate chiselled work and decoration.
- **Speed and economy:** faster planning with less wasted material.

**Limits [Jess]:**
- **Town size and iron:** appears only at about 16 people and with iron tools (DEPTH.md).
- **Knowledge:** can design only what the town has learned; books and travel add new styles.
- **Materials and builders:** needs materials in storage and skilled builders to carry out the plans.
- **Land and law:** must fit plots, other towns' claims and players' builds; won't build on claimed land.

**Not built yet:** the architect job and all of the above. There is no town layout code yet (planner steps 7 and 9), so the architect's
planning waits for that, and for the pathfinder work in the builder's note.

## Librarian

Manages the town's knowledge and copies important books for storage or sale (DESIGN.md, KNOWLEDGE.md). Planned for
release 0.6, "Knowledge and metal" (ROADMAP.md); arrives with the architect and the hall in the 0.9 depth order (DEPTH.md).

**Routine [Jess]: all four.**
- **Keep the library:** shelves, sorts and catalogues books, and keeps them safe from fire, damp and theft.
- **Copy books:** important books, for storage, as a backup against loss, or for sale to traders and players.
- **Record the town's knowledge:** writes down what scouts, prospectors and craftspeople learn, so it isn't lost when
  someone dies.
- **Teach:** lessons that pass skills and knowledge to townspeople and children (KNOWLEDGE.md).

**Players [Jess]: lend, copy and sell.** Players can read, borrow, buy copies and donate books, and standing with the
town decides what it shares (STANDING.md).

**Skill [Jess]: improves with practice in four ways:**
- **Copying speed and quality:** faster copies with fewer errors and better-looking books.
- **Knowledge of books:** finds the right book faster and knows what each is worth.
- **Teaching:** lessons pass more knowledge, faster.
- **Care and restoration:** restores damaged or old books and keeps the collection in good order.

**Limits [Jess]:**
- **Library building:** needs a library with shelves, desks and safe storage; the planner raises a need for one.
- **Paper, ink and tools:** parchment or paper, ink and quills; asks for more when low.
- **Fire and loss:** a burned library loses its books and knowledge (DESIGN.md); copies are the defence.
- **Literacy:** only those who can read benefit, so teaching matters.

**Not built yet:** the librarian job and all of the above.

## Doctor

Makes bandages and heals townsfolk. Recovery takes 3 days in bed, or 1 with a doctor; of those who go down while the town
sleeps, about 3 in 10 die, or 1 in 10 with a doctor (DANGER.md). Planned for release 0.4.

**Routine [Jess]: all five.**
- **Treat the injured and sick:** tends the fallen after attacks, bandages wounds, and speeds recovery.
- **Make remedies:** bandages, salves and tinctures from herbs, cloth and honey.
- **Look after health:** checks on the hungry, cold and elderly, spots illness early, and keeps the sick away from others.
- **Gather herbs:** collects medicinal plants and mushrooms, or asks gatherers to, and keeps a stock.
- **[Jess] Convert poisonous items and rotten food into usable tinctures:** turns what would otherwise be poisonous or
  spoiled (fly agaric, rotten food) into medicine, which is also how the town safely uses poisonous finds (see
  Gatherer: poison and safety, and Cook). **Confirmed [Jess]: rotten food.**

**Players [Jess]: yes, for a cost.** Heals players for a price (DESIGN.md); standing with the town can lower it
(STANDING.md).

**Skill [Jess]: improves with practice in four ways:**
- **Healing and survival:** faster recovery and fewer deaths among the badly hurt.
- **Herb and remedy knowledge:** which herbs treat what, and stronger remedies.
- **Diagnosis:** spots illness and injury quickly, so treatment starts sooner.
- **Speed and economy:** treats more people, using fewer bandages and herbs.

**Limits [Jess]:**
- **Supplies:** bandages, herbs and clean water; raises a need when short.
- **A place to treat:** a sick house or beds with room to work.
- **Danger:** waits for a threat to pass before going for the fallen, unless a guard covers them (DANGER.md).
- **Knowledge:** only treats what the town has learned; losing a doctor can lose that knowledge.

**Not built yet:** the doctor job and all of the above. Today resting indoors while fed slowly restores health, and there is
no doctor (TOWN-LIFE.md).

## Trader

Travels between towns, or runs a shop in town (DESIGN.md). The caravans, markets and price rules are in
[TRADE.md](TRADE.md). This is the person doing the job.

**Routine [Jess]: all four.**
- **Run caravans:** travels between towns along trade paths with goods and returns with others, buying low and selling high.
- **Keep a shop or market stall:** stays in town and sells to townspeople and players, with prices from supply and demand.
- **Take and place orders:** takes orders from crafters (potters, smiths) and places them for goods the town lacks.
- **Carry news and offers:** brings word of other towns, prices and rumours back, which feeds knowledge and tinker
  inspiration.

**What to buy and sell [Jess]: both.** Essentials first, in the planner's order of need, then profit with what is left.

**Skill [Jess]: improves with practice in four ways:**
- **Bargaining:** buys cheaper and sells dearer.
- **Judging goods and markets:** knows what things are worth and where they sell best; avoids bad deals.
- **Travel and safety:** safer routes, fewer losses to bandits, faster trips.
- **Reputation and contacts:** known in other towns, so trade is easier and standing grows.

**Limits [Jess]:**
- **Goods to trade:** only what the town has to spare; never sells essentials the town needs.
- **Danger on the road:** bandits and storms; needs escorts or knights on dangerous routes, and players can rob or escort
  a caravan (DESIGN.md).
- **Carrying capacity:** loads are limited by what they carry; a cart or pack animal helps.
- **Standing and trust:** towns trade freely only if standing is good; war closes routes (STANDING.md, WAR.md).

**Not built yet:** the trader job and all of the above.

## Diplomat

An envoy, not a ruler: someone well liked and well travelled who visits neighbours, calms tension and carries offers.
Leaders run the town (WAR.md, LEADERS.md). Planned for release 0.4 or later (WAR.md step 8).

**Routine [Jess]: all four.**
- **Visit neighbours:** travels to nearby towns on a round, meeting their leaders and learning how they feel about us.
- **Calm tensions:** eases rising tension, settles disputes, and can end or avoid a war through talks.
- **Carry offers:** takes treaty, trade and alliance offers to other towns and brings back replies.
- **Speak for the town:** receives visitors and players on the town's behalf, and relays what players ask of the leader.

**Authority [Jess]: some room to bargain.** Can settle small matters (gifts, small trades) within limits the leader
sets; treaties and ceasefires stay with the leader.

**Skill [Jess]: improves with practice in four ways:**
- **Persuasion:** calms tensions and wins better terms.
- **Reading people:** knows what other towns want and fear, and spots a lie or a trap.
- **Travel and safety:** safer, faster journeys, with fewer ambushes.
- **Reputation and contacts:** liked and known across towns, so doors open and offers are taken seriously.

**Limits [Jess]:**
- **Standing and trust:** other towns listen only if standing allows; an enemy may refuse an envoy or harm them.
- **Danger on the road:** bandits and storms; envoys may travel with an escort.
- **Knowing the neighbours:** can visit only towns the town has found and mapped (KNOWLEDGE.md).
- **Leader's priorities:** works within what the leader and the town's traits allow; an Insular town sends fewer envoys.

**Not built yet:** the diplomat job and all of the above.

## Knight

Higher skill and gear than a guard; patrols inside and outside town, for example the trade paths and around the walls
(DESIGN.md). Roads with knights see fewer ambushes (WAR.md step 8).

**Routine [Jess]: all four.**
- **Patrol outside:** walks the trade paths and the land around the walls.
- **Hunt threats:** goes after bandits, camps and dangerous creatures that threaten the town or its roads.
- **Escort:** caravans, traders and diplomats on dangerous routes.
- **Lead guards:** trains and steadies guards, and commands the town's defenders in a fight.

**Becoming one [Jess]: promoted guards.** A guard with enough combat skill and good gear is named a knight by the leader.

**Skill [Jess]: improves with practice in four ways:**
- **Combat:** hits harder and takes less damage, within the town's gear tier.
- **Tactics:** better in groups, holds chokepoints, picks fights well.
- **Horsemanship or speed:** covers ground faster on patrol (a mount, if the game allows).
- **Leadership and reputation:** steadies others, and a known knight deters raiders.

**Limits [Jess]:**
- **Gear and upkeep:** better arms and armour from the smith, and repairs; the gear cap follows the town's tech.
- **Cost to the town:** a knight eats, needs shifts and rest, and draws on the town's wealth, so a town has only a few.
- **Must come home:** returns to town on schedule, never leaves it undefended, and doesn't wander far.
- **Risk of death:** a knight killed in the field is a loss to skill, morale and standing.

**Not built yet:** the knight job and all of the above.

## Scout

Explores for other towns, camps and resources, and maps the area for the town. **Must return to town** to report what
they found; a scout killed on the way back means the town never learns it (DESIGN.md, KNOWLEDGE.md).

**Routine [Jess]: all four.**
- **Explore outward:** walks out in a direction, mapping terrain, water, ruins, other towns and camps, then returns to report.
- **Watch and warn:** keeps watch from high ground, spots raiders and storms early, and warns the town (DANGER.md).
- **Mark the way:** marks routes and landmarks for caravans, and finds safe sites for new fields, forests and dig sites.
- **Follow rumours:** checks rumours from traders and travellers and reports what is true.

**Reporting [Jess]: return, plus a runner.** Findings reach the town when the scout gets home, but a big find can be sent
back with a runner while the scout keeps exploring. A runner who is lost loses that find; the scout's own knowledge is
lost if they die before reporting.

**Skill [Jess]: improves with practice in four ways:**
- **Navigation and range:** travels further without getting lost and returns reliably.
- **Stealth and awareness:** spots danger first and avoids fights.
- **Mapping and noticing:** records more detail, and notices ruins, ore, water and trade routes.
- **Survival:** lives off the land longer, with less food and fewer losses on a trip.

**Limits [Jess]:**
- **Must return:** has to get home to report; discoveries are lost if they die.
- **Danger:** bandits, creatures and storms; a lone scout is at risk, and goes with an escort on risky trips.
- **Supplies and time:** carries limited food and gear, and trips last a limited number of days.
- **Range and fog of war:** reaches only so far at first, and wider as the town learns more.

**Not built yet:** the scout job and all of the above.

## Prospector

Searches for ore deposits. Can mine what they find if the town has no miner (decision 97). **Must return to town** to
report where resources are (DESIGN.md, KNOWLEDGE.md).

**Routine [Jess]: three.**
- **Search for ore:** walks the hills and rock faces, finding outcrops and testing ground for ore, then returns to report where.
- **Survey and mark:** marks deposit sites and rates how rich they are, so miners and the planner know where to dig.
- **Test samples:** takes ore and rock samples back to the smith or tinker to learn what they are and how good they are.
- Not chosen: mining small finds themselves. The design still lets a prospector mine when the town has no miner at all.

**With the scout [Jess]: separate jobs.** Scouts find places; prospectors find ore. A prospector goes where scouts have
mapped, and reports separately.

**Skill [Jess]: improves with practice in four ways:**
- **Finding ore:** spots outcrops and signs of ore, and knows which rock types hide which metals.
- **Judging richness:** rates a deposit accurately (how much, how pure, how deep).
- **Survival and travel:** longer, safer trips, with fewer losses to hunger and danger.
- **Speed:** searches an area faster.

**Limits [Jess]:**
- **Must return:** has to get home to report; the find is lost if they die.
- **Tools:** needs a pick, pan or test tools and knowledge of what to look for.
- **Danger:** bandits, creatures and cave-ins; goes with an escort on risky trips.
- **Town's knowledge:** can recognise only the ores the town has learned; new metals need new knowledge.

**Not built yet:** the prospector job and all of the above.

## Adventurer

Seeks out ruins that scouts found. Prefers to travel in groups, is better at combat, and can escort other roles outside
town for a cost (DESIGN.md). Turns scouted ruins into loot and lost knowledge (books).

**Routine [Jess]: all four.**
- **Explore ruins:** goes to ruins scouts found, clears dangers, and brings back loot and lost knowledge such as books.
- **Escort for a cost:** escorts other roles (scouts, prospectors, traders) outside town for a fee.
- **Fight and clear:** takes on bandit camps and dangerous creatures beyond the walls, with a party.
- **Tell stories:** brings back tales, maps and rumours, which feed knowledge, morale and the notice board.

**Parties [Jess]: in parties, by their own choice.** Groups of two or more decide for themselves from the known sites;
the town gets what they bring back. (Not planner-assigned, unlike the hunter's urgent trips.)

**Skill [Jess]: improves with practice in four ways:**
- **Combat:** better in a fight, and better in a group than a guard of equal gear.
- **Exploring ruins:** spots traps, secret rooms and valuables, and avoids ruins' dangers.
- **Survival:** longer trips with fewer losses to hunger, cold and injury.
- **Lore and appraisal:** knows what finds are worth, and can read old books and signs.

**Limits [Jess]:**
- **Known ruins:** goes only to ruins scouts found; with none known there is nothing to do.
- **Gear and supplies:** needs arms, armour, food and light from the town, and takes a share of what they find.
- **Risk of death:** many don't return; losing one costs the town skill, gear and morale.
- **Must come home:** returns to share the finds; loot and knowledge found are lost if they die.

**Not built yet:** the adventurer job and all of the above.

## Still open

- Answered 2026-12-21: resin trees are marked, the doctor converts rotten food, mines branch off at 8 blocks, and the
  pathfinder is reworked before the builder (decisions 247 to 250).
- Several jobs name needs the planner doesn't have yet: plant more trees, firewood, clay, ore, paper and ink, hides and
  flax, and pens. Each needs a line in `Adviser.Needs` and in `Helping.RoleJobs` when its job is built.
