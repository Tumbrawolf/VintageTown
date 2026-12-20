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

*(next)*

## Woodcutter

*(to come)*
