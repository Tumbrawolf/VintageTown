# Vintage Towns — Design

> Status: **design mostly set (176 decisions); first slice defined.**
> Engine facts (what's possible) live in [TECHNICAL-FOUNDATIONS.md](TECHNICAL-FOUNDATIONS.md).
> This file is about what the mod *is*. Every decision is logged at the bottom.
> Detail for 0.1: [PLANNER.md](PLANNER.md), [BUILDER.md](BUILDER.md), [TOWN-LIFE.md](TOWN-LIFE.md).
> Release order: [ROADMAP.md](ROADMAP.md). Towns while unloaded: [SIMULATION.md](SIMULATION.md).
> Standing, membership and markets (0.3): [STANDING.md](STANDING.md).
> Raids, storms, guards and camps (0.4): [DANGER.md](DANGER.md).
> Trade, roads and caravans (0.5): [TRADE.md](TRADE.md).
> Knowledge, mines and metal (0.6): [KNOWLEDGE.md](KNOWLEDGE.md).
> Leaders and politics (0.7): [LEADERS.md](LEADERS.md).
> Rivalry and war (0.8): [WAR.md](WAR.md).
> Traits, cults, adventurers, homes and crafts (0.9): [DEPTH.md](DEPTH.md).
> Morale, across all releases: [MORALE.md](MORALE.md).
> Animals and hunting, across releases: [ANIMALS.md](ANIMALS.md).
> Talking with townspeople: [TALK.md](TALK.md).
> Finding a town and the first visit: [FIRST-HOURS.md](FIRST-HOURS.md).
> Death and remembrance: [REMEMBRANCE.md](REMEMBRANCE.md). Several players: [SERVERS.md](SERVERS.md).
> Art and sound: [ART.md](ART.md). Engine questions: [OPEN-QUESTIONS.md](OPEN-QUESTIONS.md).
> What to try in game now: [TEST-CHECKLIST.md](TEST-CHECKLIST.md).

## The one-line idea

**Living NPC towns that work like real towns: survivor communities that grow, build,
trade, fight, and rise and fall in the world as if they were players.**

_(Draft wording; refine as the design firms up.)_

## What "as if they were players" means

- **They decide for themselves.** No player assigns jobs or zones. A town looks at what it
  needs (food, shelter, tools, space, safety) and its people choose what to do about it.
- **They play by the same rules.** They gather real resources, craft with real recipes,
  build with real blocks, and go through the same technology progression
  (stone → copper → bronze → iron → steel and machines).
- **They expand.** Towns claim land, put up new buildings, and grow in population.
- **They interact.** With players, with other towns, and with the world's dangers.

## Setting

Towns are **survivor communities**: people who endured the collapse and are rebuilding in
the rust world. Temporal storms, ruins and the dangers of the wilds are part of their daily
life and the stories they tell. Bandits are partly people who fell outside those communities.

## Towns

- **Origin:** placed at world generation, **scattered** across the world (a town every few
  thousand blocks), so explorers meet several and towns have neighbours.
- **Varied starts:** some begin as camps, others as established villages with copper or
  bronze, so the world feels like it has history.
- **Size varies by town:** most stay small; some grow large depending on land, resources
  and luck. A large town holds about 25 people by default.
- **Always living:** while no player is near, each town runs as an abstract simulation
  (population, stockpiles, buildings, tech). Changes become real blocks and NPCs when a
  player arrives.
- **Rise and fall:** towns can grow, prosper, decline, and be abandoned through storms,
  raids, hunger or rivals. The world keeps changing.
- **Character:** each town has a few traits that shape its priorities, relations, and how
  it treats outsiders and outcasts (see Town traits).
- **Not founded by players:** founding a town is a creative-mode testing tool only.
- **Gaining people:** births and families, outcasts and exiles joining, and rescued
  survivors (from ruins or after storms; players can bring them in).
- **Families:** NPCs form families only when the town has spare housing and food. Children
  take a few in-game years to grow up, inherit their parents' traits, and tend to learn
  their parents' craft.

- **Seasons drive the year:** spring planting, summer building, autumn harvest and
  cellaring, winter survival. A bad harvest can sink a town.

### Fallen towns
An abandoned town can:
- **Become ruins:** buildings stay and decay; players can explore and loot what's left.
- **Be resettled:** migrants or a new group move in and rebuild.
- **Be taken over by bandits:** it becomes a bandit camp.

## NPCs

- **Light identity:** each NPC has a name, a job, a few traits, and opinions of the player.
  Personal, without simulating whole lives.
- **Skills:** NPCs get better at jobs they practise (faster, better results, less waste),
  and players or skilled NPCs can teach others.
- **Migration is very rare:** only when a town is failing or has lost too many people.
- **Death is permanent.** The town has to replace the person.
- **The town remembers:** graves, mourning, lower morale. Deaths a player caused hurt that
  player's standing.
- **Skills die with them** unless they taught someone (or wrote it down; see Knowledge).

## Town traits

Starting set, as opposing pairs (a town leans one way or neither):

| Trait pair | Effect |
|---|---|
| **Peaceful / Militant** | Avoids conflict vs. strong guards and quicker to fight |
| **Mercantile / Self-sufficient** | Lives by trade vs. makes everything itself |
| **Welcoming / Insular** | Takes in outsiders and outcasts vs. distrusts them |
| **Devout / Practical** | Shrines, rituals and stability vs. tools and output |

**Cultish (special trait):** a town can come to worship the storm creatures. They spare it,
but **at a price**. Other towns are likely to distrust a cultish town.

**The price:** goods left out as offerings, and a slow decay of the town's land and its people's health.

## Technology and knowledge

A town advances (stone → copper → bronze → iron → steel and machines) when it has all of:
- **Resources:** it must find or trade for ore, clay, fuel and so on. A town with no copper
  nearby depends on trade.
- **Skilled people:** someone has to know the craft. Losing them can set the town back.
- **Buildings:** kilns, forges, bloomeries before the tech can be used.

Ways to speed it up or protect it:
- **Teaching and trade:** players or other towns can teach NPCs or trade tools and know-how.
- **Books and a library:** knowledge can be written down and stored, so it survives the
  death of the person who knew it.
- **Knowledge can be lost:** attacks and other events (a burned library, a killed smith)
  can cost a town what it knew.
- **Players and books:** players can read a town's books to learn crafts or lore. Books
  are items, so they can be **stolen or traded**, and a library needs protecting in raids
  and storms. (Players writing books for a town wasn't chosen.)

## The people cycle

People move between towns, outcast camps and bandits as circumstances change:

```
        exile / split / rebellion
  TOWN ───────────────────────────▶ OUTCASTS
   ▲                                  │   │
   │   join (town can feed them,      │   │ hard times
   │   player vouches, traits allow)  │   ▼
   └──────────────────────────────────┘ BANDITS
   ▲                                       │
   └──────── reformed / redeemed ──────────┘
```

- **Towns exile people** when they can't support them, for example short on food in winter.
  Exile can be forced, or people can leave voluntarily.
- **Leaders can be exiled** too, depending on how bad their mistakes were.
- **Outcasts** either try to join a town or turn to banditry, depending on the town and
  the outcasts themselves.
- **Outcasts who fall on hard times** may become bandits to survive.
- **Bandits can be reformed** back into a town's people (see Bandits and outcasts).

This ties the town lifecycle, rebellion, winter, bandits and migration into one system.

## Players and towns

A player can have any of three relationships with a town:

- **Neighbour / outsider:** trade with it, help it, or clash with it.
- **Member:** join the town and take part in its life.
- **Leader / strong influence:** steer the town without giving direct orders.

### Earning standing
Standing per player per town, earned through:
- **Trading:** fair trades and supplying what the town needs.
- **Gifts and favours:** requests from individual NPCs and giving them things they want.

### Membership
What a member gets:
- **A plot of land** set aside in the town for the player.
- **A home** built and maintained for them.
- **Shared resources:** town storage and services.
- **Protection:** guards defend them and their property near the town.

What's expected:
- **Give as well as take.** Taking too much from storage without giving back lowers
  standing; supplying goods raises it.
- **Duties:** members contribute work, goods or defense.
- **Taxes may apply to members**, depending on the town and server settings.
- **One town at a time:** joining a town means leaving your previous one.
- **Leaving, exile or inactivity:** the plot and home are held for a while (server setting),
  then the town reclaims them. Stored items go to town storage or are returned.

### How players learn what a town wants
- **Talking to NPCs:** requests, opinions, rumours.
- **Notice board:** needs, jobs, bounties and trade offers.
- **Town screen:** standing, town status and relations; fuller for members and leaders.
- **Signs in the world:** empty stores, damaged walls, hungry people, banners.

### Leadership
- **The town decides.** Townsfolk choose their leader based on standing and opinions.
  A better-liked player or NPC can replace the current one.
- **Leaders can change:** priorities (food, defense, expansion, trade) and taxes (a share of
  food, resources, or gears, the game's currency).
- **Overtaxing:** morale and opinions of the leader drop, and the town may pick someone
  else. If it keeps going, townsfolk may leave or rebel.

### Rebellion
When townsfolk rebel, any of these can happen, depending on how bad things are:
- **The leader is removed** and loses much of their standing.
- **The leader is exiled**, depending on the severity of their mistakes.
- **The town splits:** unhappy townsfolk leave as outcasts or found a new settlement.
- **Fighting in the town:** rebels and loyalists can actually fight, damaging the town.

### Towns near player land
A **server setting**. **Default: respect land claims and keep a buffer** around player
bases. Admins can loosen it.

## Between towns

### Trade
- **Caravans travel** between towns along roads.
- **Players can rob or escort** caravans, which affects their standing with towns.
- **Markets:** each town has a market or trader where players buy and sell.
- **Prices follow supply:** plentiful goods are cheap; scarce ones are expensive.

### Rivalry and war
- **War is rare, not the default.** Most rivalry is competition.
- **Cause:** tension over land and resources building up until it boils over.
- **Real fighting** when it happens: attacks, raids and seizing land.
- **Endings:** a peace treaty (tribute, land changing hands), or fighting to the end.
- Player leaders don't declare war directly (not chosen); war comes from the towns' own tensions.

Players in wars:
- **Members fight for their town** when asked.
- **Outsiders can take sides**, gaining standing with one town and losing it with the other.
- **Mercenaries:** towns at war can pay players to fight for them.
- **Brokering peace:** a player with standing in both towns can help negotiate a treaty.

### Migration
Very rare: see NPCs.

## Threats and defense

### Temporal storms
Storms hit towns, not just players:
- **Creatures attack** near the town, and guards fight them.
- **NPCs shelter** indoors; work stops and production drops.
- **Damage and losses:** poorly defended towns can lose buildings, people or stores.
- **Fear and morale:** repeated storms wear people down; very unstable areas may push
  people to leave.

### Bandits and outcasts
Our own NPC faction, with camps placed in the world:
- **Camps grow like towns** if left alone, getting stronger and raiding more.
- **Camps can be destroyed** by players or town guards.
- **Not all camps are bandits.** Some are **outcasts**, who may try to join a town or turn to
  banditry depending on the town and the outcasts. A weakened bandit camp can also be reformed.
- **Outcasts join a town when:** the town can feed and house them, a player with standing
  vouches for them, and the town's traits allow it (welcoming towns accept; insular ones refuse).
- Bandits raid towns and can take over fallen ones.

Players joining bandits:
- **Gain:** a share of raid and caravan loot, and a bandit camp as a base (living, storage,
  recruiting).
- **Cost:** hated by towns; guards may attack on sight.
- **Redemption:** a player can leave the bandits and slowly rebuild standing with towns.

### Other threats
- **Rival towns** can attack (rarely; see War).
- **Guards** protect the town and the area around it.
- **Fortification:** towns build walls and choke points as they grow.

## How towns build *(outline, proposed)*

A mix of hand-made designs and procedural generation, split by what each does best:

| Kind of structure | Approach | Why |
|---|---|---|
| **Landmark buildings** (smithy, meeting hall, temple, watchtower, gatehouse) | **Design library:** hand-made schematics | Need to look good and have a working layout; there are few of them |
| **Homes, sheds, barns, workshops** | **Assembled from modules:** library parts (rooms, wall sections, roofs, doors) put together procedurally | Variety without hand-making every building |
| **Walls, fences, palisades, gates** | **Procedural:** follow the town's edge and the terrain | Every town's shape and land are different |
| **Roads, paths, bridges** | **Procedural:** link buildings, gates and other towns | Depend entirely on the layout |
| **Fields, pens, orchards** | **Procedural:** shaped to fit open land | Depend on terrain and need |

Applied to all of them:
- **Materials follow the town:** the same design builds in whatever the town has and
  can make (logs → planks → stone → brick; thatch → tiles), matching its tech level and
  local resources.
- **Fitting the terrain:** foundations, stilts, steps and terracing instead of flattening.
- **Buildings change over time:** upgraded as the town advances (thatch roof → tile roof,
  palisade → stone wall).
- **Checked by the mod's own room check** (BUILDER.md): a finished building must be enclosed and usable.
- **Defense in the layout:** walls follow the edge, gates sit where roads enter, and choke
  points use the terrain (ridges, rivers, narrow passes).
- **Built block by block** by NPC builders when a player is near; built in one go when the
  chunk loads otherwise.

### Town layout *(decided 2026-12-17)*

Towns should look grown, not planned on a grid:
- **A reserved centre:** **[Jess] a 25 by 25 square** (decision 288), the town's open middle: the well, the market stalls, the
  fire and the meeting spot. **[Jess] The longhouse, town hall and castle move to their own space** (decision 289), the civic
  site, set beside the square and not in it (**[Jess] on higher ground nearby,** within a short walk of the square, decision 292, so the castle later has a natural
  place). This replaces the earlier "centre kept free for a hall".
- **Main roads:** from the centre, main roads leave in at least 2, preferably 3, roughly
  cardinal directions. They follow the land, bending around hills, water and big trees rather than
  running dead straight, and become the town's spine. **[Jess] Main roads are 7 to 10 blocks wide** (decision 287), room for
  caravans, carts and herds to pass each other.
- **Side paths:** branch off the main roads to reach buildings and work areas, also following
  the terrain. **[Jess] Back and side roads are 3 to 5 blocks wide, by what they're for** (decision 287): at the wide end where
  caravans or animals use them (to a field, pen, dig site or storehouse), at the narrow end for foot traffic to homes.
- **Buildings along roads:** each faces the road it stands on, set back by a varying distance,
  slightly offset and turned; spacing is uneven (a minimum gap, no fixed grid), giving clusters
  and open patches.
- **Growth outward:** new buildings fill along the roads from the centre outward; roads extend
  as the town grows. **[Jess] Roads are planned stretch by stretch, when the town needs them** (decision 296). **Main roads
  stay as straight as the land allows; side roads may curve and wind.**
- **[Jess] Lots along the roads** (decision 297): the town marks lots along a road first, so roads and buildings never overlap.
  **Every 2 or 3 buildings a back road opens up more lots behind the main road.** Houses prefer side roads, a preference
  and not a hard limit.
- **[Jess] A player buys a lot** (decision 298): the price scales with its size, the town offers several places to choose from,
  and the player picks one.
- **[Jess] Ruins are landmarks** (decision 299): the town leaves them be and builds around them, and earns gears when
  travellers visit them. **[Jess] Everything clearable is cleared** (decision 300): trees, rocks and rubble are removed, gullies filled or bridged, and the
  road goes where the plan wants it. Ruins and big water are left alone.
- **[Jess] Loose districts** (decision 293): workshops that make noise or smoke (kiln, forge, tannery) cluster downwind or at the
  edge; homes sit nearer the square; farms lie outside.
- **[Jess] Walls follow the edge, with a gate where each main road crosses** (decision 351). The town can grow past its walls,
  and builds a further wall layer when it has spread too far beyond them.
- **[Jess] Growth by stage and land** (decision 294): the stages (camp, hamlet, village, town; WAR.md) each allow a bigger
  footprint, and land, food and the planner limit it.
- **[Jess] Player claims:** where a claim sits in the way, the town offers a trade or a swap for another plot; if refused, it
  routes around (decision 295).
- **[Jess] The square** (decisions 302 and 303): stalls (the town's and members') line its edge, with the well and fire in the
  middle. It is the gathering place for the yearly leader gathering, feasts and the notice board. Roads open into it so
  caravans can load, unload and turn. A small shrine or monument stands in it, with remembrance markers (REMEMBRANCE.md).
- **[Jess] Services** (decision 304): wells in the square and at road junctions so nobody is far from water; lamps or torches at
  junctions and along main roads; fire pits in the square and at the longhouse as meeting points.
- **[Jess] A new camp has shelters and a fire first, and no roads yet** (decision 305): the square, main roads and lots are
  planned when the first longhouse is. **From then on, roads and lots are built ahead of buildings** (decision 306), so the
  street plan shows the town's future shape.
- **[Jess] Character shows in the layout** (decision 307): the leader's kind (a glory seeker builds a grand hall and wide road,
  a hard defender walls first, a steward keeps stores near the centre), the town's traits (a Devout town has a shrine near the
  square, an insular one is compact with a walled core, a mercantile one has a bigger market), and its land and trade (a
  pottery town has kilns by the clay and a potters' quarter, a forest town has timber yards).
- **[Jess] A declining town's ruins stay as landmarks** (decision 308); a later town can resettle the old layout or build new.
- **Job areas at the edges:** fields, forests and dig sites are placed where the land suits them
  (fields flat and near water, forestry where trees already are, dig sites where soil/clay/stone is
  exposed), with homes kept near enough to the work.
- **Terrain:** building sites prefer flat land; small differences are filled (free low-quality
  fill dirt, a server setting) or dug away; paths are laid as packed dirt, later stone.

## Main systems this needs

| System | What it does |
|---|---|
| **Town planner** | Turns needs into goals into jobs ("short on food → expand farms → clear land → need axes"). The heart of the mod |
| **Abstract simulation** | Runs every town cheaply while unloaded: population, stockpiles, buildings, tech, events |
| **Materialization** | Turns abstract progress into blocks and NPCs when chunks load. One of the hardest problems |
| **World generation** | Places starting towns (camps through villages) and bandit camps, and registers them |
| **Building system** | Design library, module assembly, procedural walls/roads/fields, material and terrain fitting |
| **NPC agents** | Real NPCs with jobs, needs, light identity, using the work adapters from TECHNICAL-FOUNDATIONS |
| **Standing and membership** | Per-player standing per town; joining; leadership, priorities and taxes |
| **Relations** | Town-to-town trade, rivalry, war, and memory of past conflict |
| **Events** | Storms, bandit raids and town attacks; detailed when loaded, abstract when not |
| **Combat and defense** | Guards, fortifications, raids and battles between towns |
| **Lifecycle** | Rise, decline, abandonment, ruins, resettlement, bandit takeover, migration |
| **People cycle** | Exile, outcasts, banditry, joining and reform; families and births |
| **Knowledge** | Skills held by people, books and libraries, tech progression, losing knowledge |
| **Communication** | NPC dialogue, notice boards, town screen |
| **Server config** | Town density, size caps, land behaviour near players, offline simulation, conflict |

## First playable slice

**One living town.** A single world-generated town whose NPCs gather, eat, sleep, and build
when a player is near. It proves the three core pieces together: NPC agents, the town
planner, and the building system.

- **Game version:** 1.22.7 (newest release as of 2026-12-16, .NET 10). Built to adapt to later versions (see [COMPATIBILITY.md](COMPATIBILITY.md)).
- **Size:** 5 people, one per job.
- **Jobs:** woodcutter, gatherer (who also fishes, decision 185), farmer, builder, digger.
- **Buildings:** a longhouse, then huts, from two hand-made designs. Module-built homes come after 1.0.
- **Full list and order:** PLANNER.md section 10, and the four test builds in ROADMAP.md.

**Progress:**
- [x] Living townspeople (2026-12-16): spawn dressed and animated, wander, eat from town
  storage when hungry, sleep in an assigned bed in an enclosed room at night. Town data
  saves with the world. Confirmed in-game.
- [x] Woodcutter (2026-12-16): takes an axe from storage, fells grown trees near town (not on
  claims, not touching placed logs, sparing resin trees), collects drops, replants with a
  collected seed, delivers to storage. Axe wears out. Assigned with `/vt npc job` for now.
  Verified on a test server except walking; in-game test pending.
- [x] Work areas (2026-12-17): one marker block per job; two markers of the same job at
  opposite corners (≤ 64 apart, within 96 of a town) make a rectangular area, bedrock to sky,
  for the nearest town. Forestry first: woodcutters cut only inside forestry areas; with none,
  only outside the town (past its radius). Markers are creative-only for now. The same
  mechanism is meant for farms, pastures, mines and so on; NPC towns can place their own later.
- [x] Farmer (2026-12-17): works a farm area (farm markers): harvests, plants with crop
  rotation (nutrient-based, avoids repeating), only crops forecast to ripen before frost, tills
  with a hoe, levels the field to the lower marker's ground level (digs bumps, fills dips and
  water with soil from storage), lays better soil from storage. Keeps seeds, stores produce.
  Not yet: pumpkins, rice.
- [x] Gatherer (2026-12-17): gathering area (gathering markers); picks ripe berries (bush
  stays), reeds (root stays), mushrooms, loose sticks/stones/flint, items on the ground; delivers.
- [x] Farmer watering + fertiliser (2026-12-17): waters dry crops with a watering can (refills at
  water within 24 blocks), fertilises low plots with the best fertiliser in storage.
- [x] Area outlines (2026-12-17): holding a marker outlines that job's areas (unpaired markers red).
- [x] Fixes (2026-12-19): eating by how filling food is, time away, deaths, owned beds and storage.
  Tested without the game; in-game test pending (TEST-CHECKLIST.md).
- [x] Ledger and advice-only planner (2026-12-19): `/vt town ledger` and `/vt town plan`. In-game test pending.
- [ ] The planner hands out jobs (next, once its advice has been checked in game)
- [ ] Builder: designs from a blueprint tool and shipped files; town picks sites and plans
  space for job areas, homes near work, paths; storage + simple crafting; scaffolding
- [ ] Digger: dig sites worked layer by layer (soil, clay, sand, gravel, stone), terraced, fenced
- [ ] Material processing: planks, cobble, thatch; clay forming and kiln firing (bricks, tiles)
- [ ] Water: well building where no natural water is near
- [ ] Town created by world generation instead of a command

Deliberately left out of the first slice: the abstract simulation while unloaded, other
towns, trade, bandits, events, standing and leadership. Each gets added on top once one
town works.

## Roles

### Version 1 (first slice)
Woodcutter, gatherer, farmer, builder, digger, and a hunter in towns of 6 or more (gatherers fish but don't hunt, decision 185).

### Future roles (not needed for version 1)

**Defense**
| Role | What they do |
|---|---|
| **Guard** | Protects the town. Gear level is capped |
| **Knight** | Higher skill and gear than guards. Patrols inside and outside town, e.g. trade paths and around the walls |

**Exploration**
| Role | What they do |
|---|---|
| **Scout** | Explores for other towns, camps and resources, and maps the area for the town. **Must return to town** to report what they found |
| **Prospector** | Searches for ore deposits; can mine what they find if the town has no miners. **Must return to town** to report where resources are |
| **Hunter** | Hunts game without emptying the land; brings meat, hides and bone |
| **Herder** | Keeps chickens, sheep, goats, pigs and bees; raises elk |
| **Miner** | Mines ore and stone underground. Prospectors mine only when a town has no miner |
| **Adventurer** | Seeks out ruins that scouts found. Prefers to travel in groups, better at combat. Can escort other roles outside town, for a cost |

**Crafting and production**
| Role | What they do |
|---|---|
| **Cook** | Dedicated cook for the town's food |
| **Blacksmith** | Makes anything metal |
| **Tinker** | Makes technology and machines |
| **Clothier** | Makes clothes and tans hides |
| **Architect** | Advanced builder; needed for chiselled detail on buildings |

**Town life**
| Role | What they do |
|---|---|
| **Librarian** | Manages the town's knowledge; copies important books for storage or sale |
| **Doctor** | Makes bandages and heals townsfolk; heals players for a cost |
| **Trader** | Travels between towns, or runs a shop in town |
| **Diplomat** | Travels to other towns as an envoy: calms tension and carries offers. Leaders run the town |

### How the roles connect to other systems
- **Scouts and prospectors** feed the **knowledge** system: the town only "knows" about a
  place once someone returns to report it. A scout killed on the way back means the town
  never learns what they found.
- **Adventurers** turn scouted ruins into loot and lost knowledge (books), and their escort
  service ties into protecting caravans.
- **Knights** patrolling trade paths are how towns protect **caravans** from bandits.
- **Guard gear caps** keep defense tied to the town's **tech level** and smithing.
- **Librarians** are how books get copied, so they protect against **losing knowledge**, and
  sell copies as **trade** goods.
- **Architects** give advanced towns visibly finer buildings (chiselled detail), so progress
  shows in the town itself.
- **Diplomats** give the town a voice in **relations**: treaties, trade agreements, ending wars.
- **Doctors** reduce **permanent deaths**, which protects skills and morale.
- **Traders** are the caravans and market stalls from the **trade** system.

## Ideas for later

Noted, not yet designed in detail or built.

- **Favourite foods.** Each townsperson has a favourite food or food type. Eating it fills them much more than usual, so a town
  is rewarded for making varied meals and not only the cheapest way of staying fed. (Noted 2026-12-31.)
- **More recipes.** The game has meat and vegetable stews, soups, pies, jams and more beyond porridge and bread. As the cook
  learns them, their makings are what people hold back from eating raw (decision 564).

## Decisions

| # | Decision | Why |
|---|---|---|
| 1 | NPC towns are autonomous: they grow, build, gather, craft and interact as if they were players | The user's core vision (2026-12-16) |
| 2 | Towns are placed at world generation, then grow from there | User choice (2026-12-16) |
| 3 | Players can be neighbours/outsiders, join a town, or gain enough standing to lead or influence one | User choice (2026-12-16) |
| 4 | Towns keep growing while unloaded, as an abstract simulation; changes appear when a player arrives | User choice (2026-12-16) |
| 5 | Towns trade with each other and can be rivals or come into conflict | User choice (2026-12-16) |
| 6 | Migration between towns is **very rare**: only when a town is failing or has lost too many people | User choice (2026-12-16) |
| 7 | Towns face events: temporal storms hitting towns, bandit raids | User choice (2026-12-16) |
| 8 | Guard NPCs protect the town and the area around it; towns build walls and choke points | User choice (2026-12-16) |
| 9 | Buildings come from a mix of a design library and procedural generation | User choice (2026-12-16) |
| 10 | Town size varies by town | User choice (2026-12-16) |
| 11 | Towns are scattered: one every few thousand blocks | User choice (2026-12-16) |
| 12 | NPCs have light identity: name, job, a few traits, opinions of the player | User choice (2026-12-16) |
| 13 | Towns start varied: some camps, some established villages with copper or bronze | User choice (2026-12-16) |
| 14 | Towns rise and fall: they can prosper, decline and be abandoned | User choice (2026-12-16) |
| 15 | Standing is earned through trading, and through gifts and favours | User choice (2026-12-16) |
| 16 | Bandits are our own NPC faction, partly outcasts and survivors of failed towns | User choice (2026-12-16) |
| 17 | How towns treat land near players is a server setting | User choice (2026-12-16) |
| 18 | Towns are survivor communities rebuilding in the rust world | User choice (2026-12-16) |
| 19 | Fallen towns become ruins, can be resettled, or can be taken over by bandits | User choice (2026-12-16) |
| 20 | Leaders can set priorities and collect taxes (food, resources, gears) | User choice (2026-12-16) |
| 21 | Rival towns can really fight, including attacks and seizing land | User choice (2026-12-16) |
| 22 | Land near players defaults to: respect claims and keep a buffer | User choice (2026-12-16) |
| 23 | The town chooses its leader; a better-liked player or NPC can replace them | User choice (2026-12-16) |
| 24 | War is rare. It comes from tension over land and resources, and ends in a treaty or a fight to the end | User choice (2026-12-16) |
| 25 | Storms bring creature attacks, sheltering, damage and losses, and lower morale | User choice (2026-12-16) |
| 26 | Members get a plot, a home, shared resources and protection; they're expected to give back, and may be taxed | User choice (2026-12-16) |
| 27 | Overtaxing causes unrest and replacement; if it continues, people leave or rebel | User choice (2026-12-16) |
| 28 | Bandit camps grow, can be destroyed or reformed, and players can join them; some camps are outcasts who can join a town | User choice (2026-12-16) |
| 29 | Trade: caravans travel, players can rob or escort them, towns have markets, prices follow supply | User choice (2026-12-16) |
| 30 | Seasons strongly drive town life; a bad harvest can sink a town | User choice (2026-12-16) |
| 31 | Each town has a few traits that shape its decisions | User choice (2026-12-16) |
| 32 | NPCs improve at jobs they practise and can be taught by players or skilled NPCs | User choice (2026-12-16) |
| 33 | A player belongs to one town at a time | User choice (2026-12-16) |
| 34 | Rebellion can remove or exile the leader, split the town, or cause fighting inside it | User choice (2026-12-16) |
| 35 | Towns exile people (forced or voluntary) when they can't support them, e.g. winter food shortage | User choice (2026-12-16) |
| 36 | Outcasts either join a town or turn to banditry; hard times push them toward banditry | User choice (2026-12-16) |
| 37 | Players in wars: members fight, outsiders take sides, mercenaries, brokering peace | User choice (2026-12-16) |
| 38 | Players can join bandits: share of loot, a camp base, hated by towns, can redeem | User choice (2026-12-16) |
| 39 | Outcasts join a town if it can feed them, a player vouches, and its traits allow it | User choice (2026-12-16) |
| 40 | *(Replaced by 95)* Players can found a town, but it's very difficult and must be far from other towns | User choice (2026-12-16) |
| 41 | Towns gain people through births and families, outcasts and exiles, and rescued survivors | User choice (2026-12-16) |
| 42 | NPC death is permanent and remembered; skills are lost unless taught or written down | User choice (2026-12-16) |
| 43 | Players learn about towns by talking to NPCs, notice boards, a town screen, and signs in the world | User choice (2026-12-16) |
| 44 | Tech needs resources, skilled people and buildings; teaching and trade speed it up | User choice (2026-12-16) |
| 45 | Books and libraries store knowledge; attacks and events can destroy it | User choice (2026-12-16) |
| 46 | A departed member's plot is held for a while, then reclaimed | User choice (2026-12-16) |
| 47 | Starting traits: Peaceful/Militant, Mercantile/Self-sufficient, Welcoming/Insular, Devout/Practical; cults as an idea | User choice (2026-12-16) |
| 48 | First playable slice: one living town | User choice (2026-12-16) |
| 49 | Cultish is a town trait: spared by storm creatures, at a price | User choice (2026-12-16) |
| 50 | *(Replaced by 95)* Founding needs settlers, a costly charter, split supplies, a protected journey, and a trial period; new towns are targeted early | User choice (2026-12-16) |
| 51 | Families need homes and food; children grow up over time, inherit traits, and learn their parents' craft | User choice (2026-12-16) |
| 52 | Players can read town books; books can be stolen or traded; libraries need protecting | User choice (2026-12-16) |
| 53 | *(Partly replaced by 61, 74 and 79)* First slice: current stable version, 3–5 NPCs, woodcutter/gatherer/farmer/builder, a hand-made design then a module-built hut | User choice (2026-12-16) |
| 54 | Future roles (not version 1): guard, knight, scout, prospector, adventurer, cook, blacksmith, tinker, clothier, architect, librarian, doctor, trader, diplomat | User's list (2026-12-16) |
| 55 | Scouts and prospectors must return to town before the town knows what they found | User's list (2026-12-16) |
| 56 | Build against the newest game version (1.22 line, .NET 10) | User choice (2026-12-16) |
| 57 | Keep the mod easy to adapt to newer game versions; follow the rules in COMPATIBILITY.md | User choice (2026-12-16) |
| 58 | Work areas are marked with two corner markers per job (forestry, farm, gathering, ...); woodcutters cut only in forestry areas, else only outside the town | User choice (2026-12-17) |
| 59 | Farmer tills, levels the field flat, lays better soil from storage, rotates crops, plants only what ripens before frost, keeps seeds and stores the rest | User choice (2026-12-17) |
| 60 | Water: towns start near rivers/lakes where possible; otherwise they build a well (a shaft with a water source) early on | User choice (2026-12-17) |
| 61 | Building designs: copied from what players build (blueprint tool) and shipped with the mod; module-assembled buildings come after 1.0 | User choice (2026-12-17) |
| 62 | The town chooses its own building sites, planning space for job areas (fields, forests, dig sites) with homes near the work, adapting to terrain and laying paths | User choice (2026-12-17) |
| 63 | Builders take materials from storage, craft simple ones themselves, and use scaffolding for high parts | User choice (2026-12-17) |
| 64 | Raw building materials (soil, clay, sand, gravel, stone) come from dig sites worked by a digger job, layer by layer | User choice (2026-12-17) |
| 65 | Dug-out sites are left terraced and safe; builders put a perimeter fence around them when they can | User choice (2026-12-17) |
| 66 | Towns process materials themselves in v1, including clay forming and kiln firing (bricks, tiles) | User choice (2026-12-17) |
| 67 | Town layout is organic: reserved centre (future hall/castle), main roads in 2-3 cardinal directions following the terrain, buildings along roads facing them with uneven spacing, job areas at the edges | User choice (2026-12-17) |
| 68 | Towns may fill under fields and foundations with free low-quality soil (server setting, on by default) | User choice (2026-12-17) |
| 69 | Towns can fail through outside pressure and bad leadership, not through bad planning | User choice (2026-12-19) |
| 70 | Going without food slows work, lowers morale, drives people away and can finally kill, slowly enough to respond | User choice (2026-12-19) |
| 71 | Each person has a main job and helps elsewhere when needed | User choice (2026-12-19) |
| 72 | 0.1 is the planner, builder with a longhouse and a hut, digger, roads and organic layout, world-generated town and simple families | User choice (2026-12-19) |
| 73 | 0.1 towns grow through simple families, and outcasts and survivors who join | User choice (2026-12-19) |
| 74 | Generated towns start with 5 people, one per job | User choice (2026-12-19) |
| 75 | Towns use player-built huts only if donated | User choice (2026-12-19) |
| 76 | Player-placed markers become admin and testing only once towns place their own areas | User choice (2026-12-19) |
| 77 | Children take 2 in-game years to grow up by default (server setting) | User choice (2026-12-19) |
| 78 | Players donate huts with a deed item | User choice (2026-12-19) |
| 79 | Towns go from starting shelters to a shared longhouse beside the centre, then huts as couples form; shelters are dismantled | User choice (2026-12-19) |
| 80 | First buildings have packed earth walls and thatch roofs; a hut takes about a day | User choice (2026-12-19) |
| 81 | Generated towns start with shelters, food and seeds, stone tools and a small planted field | User choice (2026-12-19) |
| 82 | Building is visible: staked outline, material pile, scaffolding, helpers hauling | User choice (2026-12-19) |
| 83 | In 0.1 players help by adding materials or better tools | User choice (2026-12-19) |
| 84 | In 0.1 towns repair damage and theft without blame, and record it | User choice (2026-12-19) |
| 85 | Starting shelters are tiny earth huts | User choice (2026-12-19) |
| 86 | The longhouse has a tended central firepit; firewood is a real winter need | User choice (2026-12-19) |
| 87 | Each town digs one terraced pit that grows over time | User choice (2026-12-19) |
| 88 | Roads are planned and built by the town, not worn in by walking | User choice (2026-12-19) |
| 89 | Townspeople cook simple food at the firepit in 0.1 | User choice (2026-12-19) |
| 90 | In 0.1 townspeople run indoors from danger and can still die | User choice (2026-12-19) |
| 91 | The mod uses its own room check, where any door counts as a wall | User choice (2026-12-19) |
| 92 | Doors never break when townspeople use them | User choice (2026-12-19) |
| 93 | 0.1 targets 1.22.7; move to 1.23 once it's stable | User choice (2026-12-19) |
| 94 | A cultish town pays with offerings of goods and slow decay of its land and health | User choice (2026-12-19) |
| 95 | Players don't found towns outside creative testing (replaces 40 and 50) | User choice (2026-12-19) |
| 96 | Wells, clay and kilns, and outcasts and survivors joining are part of 0.1 | User choice (2026-12-19) |
| 97 | A separate miner role is added later | User choice (2026-12-19) |
| 98 | Escorts and healing are paid in gears or goods, cheaper with good standing | User choice (2026-12-19) |
| 99 | 0.2 is many towns that keep living while players are away | User choice (2026-12-19) |
| 100 | A player's own town can fall while they're away, but a messenger warns them first | User choice (2026-12-19) |
| 101 | Established towns get their past by simulating years before the player arrives | User choice (2026-12-19) |
| 102 | A large town holds about 25 people by default (server setting) | User choice (2026-12-19) |
| 103 | A town grows only if its land could feed one more; how cautious it is varies by town and leader | User choice (2026-12-19) |
| 104 | People die of old age, with a lifespan of 20 to 100 in-game years rolled at birth, weighted towards shorter lives (half by 30, about 1 in 5 past 60) | User choice (2026-12-19) |
| 105 | A town's standing for a player is the average of its people's opinions | User choice (2026-12-19) |
| 106 | The town always knows who stole or did harm, seen or not (from 0.3, replacing 84's no blame) | User choice (2026-12-19) |
| 107 | Players ask to join, and the townspeople vote by their opinions | User choice (2026-12-19) |
| 108 | Standing is shown in words, not numbers | User choice (2026-12-19) |
| 109 | Raiders come for goods, and sometimes take captives to ransom or rescue | User choice (2026-12-19) |
| 110 | Raid frequency scales with a town's wealth and how near camps are, and is mostly infrequent | User choice (2026-12-19) |
| 111 | People are badly hurt first and die only if not helped in time | User choice (2026-12-19) |
| 112 | In small towns everyone able fights; full-time guards start at about 8 people | User choice (2026-12-19) |
| 113 | Storm creatures can break a town's doors, thatch and fences | User choice (2026-12-19) |
| 114 | Some raids are extra aggressive and target townsfolk, especially when raiders outnumber the town | User choice (2026-12-19) |
| 115 | Camps raid towns whenever their own food runs low | User choice (2026-12-19) |
| 116 | Camps also ambush trade routes they know of, for food and money (later, with trade) | User choice (2026-12-19) |
| 117 | Caravans go on foot in small groups at first, and by cart for big trades once a road has formed | User choice (2026-12-19) |
| 118 | Roads between towns are worn tracks with markers, better near towns; busy routes slowly improve | User choice (2026-12-19) |
| 119 | Towns always know who robbed a caravan, even in the wild | User choice (2026-12-19) |
| 120 | Towns become known for what they make, growing from their land and skills | User choice (2026-12-19) |
| 121 | Players can carry goods for profit, introduce towns to each other, and catch a ride with caravans | User choice (2026-12-19) |
| 122 | A lucky, undisturbed town takes about 3 in-game years from stone to iron | User choice (2026-12-19) |
| 123 | Towns can advance to steel and machines, such as windmills | User choice (2026-12-19) |
| 124 | Players teach a town by bringing a finished example to study, or a skilled person from another town | User choice (2026-12-19) |
| 125 | Books and lessons give players small craft bonuses, maps and clues, and stories and history | User choice (2026-12-19) |
| 126 | Mines are real, with shafts and props, and players can enter them | User choice (2026-12-19) |
| 127 | Towns choose their leader at a yearly gathering, or sooner in a crisis | User choice (2026-12-19) |
| 128 | Leader kinds: careful steward, glory seeker, hard defender, greedy | User choice (2026-12-19) |
| 129 | A player leader picks the order from projects the town proposes | User choice (2026-12-19) |
| 130 | When a player leader is away, a deputy they chose runs things their way; long absence costs support | User choice (2026-12-19) |
| 131 | Taxes are for town use, plus a small leader's share | User choice (2026-12-19) |
| 132 | War comes about once every 10 in-game years in a region of 16 towns | User choice (2026-12-19) |
| 133 | War is a season of raids and skirmishes, with perhaps one big battle | User choice (2026-12-19) |
| 134 | A completely defeated town may be annexed, emptied, burned, or (dark setting) have people enslaved or sacrificed | User choice (2026-12-19) |
| 135 | An annexed town is capped one stage below the winner and pays it a yearly tax | User choice (2026-12-19) |
| 136 | Town stages: camp to 5 people, hamlet to 10, village to 18, town to 25 | User choice (2026-12-19) |
| 137 | Close trading partners may send help or goods in a war | User choice (2026-12-19) |
| 138 | Only cultish towns sacrifice, and only captives; enslavement is a rare choice by ruthless towns, hated by others | User choice (2026-12-19) |
| 139 | Enslavement and sacrifice are a server setting, off by default | User choice (2026-12-19) |
| 140 | Towns can become cultish from fear, through a preacher, or from the start | User choice (2026-12-19) |
| 141 | Town traits change slowly, shaped by what happens to the town | User choice (2026-12-19) |
| 142 | Players can join, lead, hire or rescue adventuring parties, and sell them maps | User choice (2026-12-19) |
| 143 | Townspeople care how nice their homes are, and it affects their morale | User choice (2026-12-19) |
| 144 | A little under half of wars ending in complete defeat is right | User choice (2026-12-19) |
| 145 | Towns follow the game's own clock: if a server's time stops with nobody online, they stop too | User choice (2026-12-19) |
| 146 | Variety in food lifts morale a little; nobody gets sick without it | User choice (2026-12-19) |
| 147 | Each person has favourite and disliked foods | User choice (2026-12-19) |
| 148 | A townsperson eats about 500 satiety a day by default (server setting) | User choice (2026-12-19) |
| 149 | Very low morale means skipped work, quarrels and no helping outside one's own job, besides slower work and leaving | User choice (2026-12-19) |
| 150 | High morale means better work, more couples and newcomers, bravery, and joy you can see | User choice (2026-12-19) |
| 151 | Towns lift spirits with feasts, seasonal festivals, music and stories by the fire, and games | User choice (2026-12-19) |
| 152 | Each person has a natural mood, and takes things more or less hard | User choice (2026-12-19) |
| 153 | Towns keep chickens, sheep, goats, pigs and bees | User choice (2026-12-19) |
| 154 | First animals are caught nearby, traded for, or there from the start in some towns | User choice (2026-12-19) |
| 155 | A hunter role that avoids overhunting | User choice (2026-12-19) |
| 156 | Hunting arrives in 0.1; keeping animals comes later | User choice (2026-12-19) |
| 157 | Towns raise caught elk calves first, and breed elk once skilled (added by the mod) | User choice (2026-12-19) |
| 158 | Towns use mounts for carts and goods, for knights and messengers, and for scouts and traders | User choice (2026-12-19) |
| 159 | Clothiers use hides and flax, plus wool if a wool mod is installed | User choice (2026-12-19) |
| 160 | Townspeople make short remarks in passing, and have a conversation menu when you stop to talk | User choice (2026-12-19) |
| 161 | People remember gifts and favours, harm, what you last talked about, and shared events, and pass on rumours and tips | User choice (2026-12-19) |
| 162 | Players can overhear townspeople sharing real news with each other | User choice (2026-12-19) |
| 163 | People talk differently by temperament and mood, job and skill, age, and their town's traits | User choice (2026-12-19) |
| 164 | Players find towns by signs in the world, travellers and notes, and the game's own traders, who can mark one on the map | User choice (2026-12-19) |
| 165 | To a new player a town is useful but wary: trade and small jobs | User choice (2026-12-19) |
| 166 | Towns help a little with early survival: basics for sale, good things need standing | User choice (2026-12-19) |
| 167 | Townspeople's tone is bleak and weary | User choice (2026-12-19) |
| 168 | The dead are carried home and buried, with a short gathering | User choice (2026-12-19) |
| 169 | Grave markers give name and dates, how they died, and a line about who they were | User choice (2026-12-19) |
| 170 | Family keeps a dead person's things, then the town; one thing is buried with them | User choice (2026-12-19) |
| 171 | A fixed number of players can belong to one town, set by the server | User choice (2026-12-19) |
| 172 | Players can fight each other in wars only if the server allows player combat | User choice (2026-12-19) |
| 173 | Diplomats are envoys who travel and calm tensions; leaders run towns | User choice (2026-12-19) |
| 174 | The first job assignment sets main jobs only; helping comes after it has been seen working | User choice (2026-12-20) |
| 175 | Mood starts with food, beds and the memory of a death in town; other causes come with their features | User choice (2026-12-20) |
| 176 | "At most once a season" for main jobs means a quarter of the game's year | User choice (2026-12-20) |
| 177 | The planner works on more than one thing at a time: one large and one small project | User choice (2026-12-21) |
| 178 | A worker whose job can't help with the top project goes to the next need on the list their job can answer, or carries on with their own work | User choice (2026-12-21) |
| 179 | The planner pulls extra people onto a task only when it is urgent (from 80%, up to half the town; everyone in an emergency) | User choice (2026-12-21) |
| 180 | Town info, ledger and plan open in a scrollable window, and a test menu of buttons (Ctrl+Shift+T) runs the /vt commands | User choice (2026-12-21) |
| 181 | The planner handing out jobs is on by default | User choice (2026-12-20) |
| 182 | Farmers work the field in order of need, and in winter do farm-adjacent chores (fences, tools, baskets, compost) before helping the town | User choice (2026-12-21) |
| 183 | Farm skill improves with practice: yield, speed, crop knowledge, and better seed returns and crafting | User choice (2026-12-21) |
| 184 | A farm is limited by hoe, seeds and water, nearby danger, field size per person, and weather | User choice (2026-12-21) |
| 185 | Gatherers gather by town need, fish and trap near water but don't hunt, and improve in plant knowledge, speed and carrying, and finding things | User choice (2026-12-21) |
| 186 | Gatherers leave some of each patch, run indoors from danger, and never bring in poisonous things unless the town knows their use | User choice (2026-12-21) |
| 187 | Woodcutters fell, clear and replant, process wood, tap resin and collect bark, and supply the builder | User choice (2026-12-21) |
| 188 | Forestry is need-driven: they cut what the town needs, and the planner raises "plant more trees" when forests thin | User choice (2026-12-21) |
| 189 | Woodcutters improve in felling speed and axe care, tree knowledge, and safe felling; limited by axe, danger, valued trees, and distance and weight | User choice (2026-12-21) |
| 190 | Builders work in shifts; between projects they repair, prepare materials, dig and level, and help the town | User choice (2026-12-21) |
| 191 | Builders improve in speed, building types and site judgement; limited by materials, danger, and reach and scaffolding | User choice (2026-12-21) |
| 192 | The pathfinders must be updated to climb and build properly before the builder job, because current NPC pathing is messy | User choice (2026-12-21) |
| 193 | Diggers dig by town need but finish each layer cleanly and leave a safe terraced site | User choice (2026-12-21) |
| 194 | Spoil is stored and the excess sold; a bulk storage warehouse or open storage yard may be built later | User choice (2026-12-21) |
| 195 | Diggers improve in speed and tool care; limited by shovel or pick, water and caves, depth, and danger | User choice (2026-12-21) |
| 196 | Potters fill orders first, then make stock; they tend the kiln themselves, order firewood, and sometimes fail a firing | User choice (2026-12-21) |
| 197 | Traders can place orders with potters, and potters make surplus of some items to sell | User choice (2026-12-21) |
| 198 | Potters improve in forming speed, firing quality, and shapes and glazes; limited by clay, kiln and fuel, water and tools, and danger | User choice (2026-12-21) |
| 199 | Guards patrol, train and maintain defences when nothing threatens; they fight outside lone threats and hold the line when outnumbered | User choice (2026-12-21) |
| 200 | Guards improve in combat, awareness and leadership; limited by the gear cap, weapons from storage, fatigue and shifts, and never leaving their post | User choice (2026-12-21) |
| 201 | Hunters go on regular trips, and the planner can send them out urgently; they leave breeding stock, use everything, and trap as well as hunt | User choice (2026-12-21) |
| 202 | Hunters prefer to travel in groups with other hunters | User choice (2026-12-21) |
| 203 | Hunters improve in tracking, marksmanship, butchering and speed; limited by weapons and ammunition, danger, carrying, and spoilage | User choice (2026-12-21) |
| 204 | Herders feed and water, collect and milk, mend and move, and tend bees and breeding; the herd grows while there is room | User choice (2026-12-21) |
| 205 | Herders improve in animal handling, husbandry knowledge, speed and animal trust (animals don't avoid them); limited by pens and pasture, feed, danger, and disease and weather | User choice (2026-12-21) |
| 206 | Miners work steadily and the planner can redirect them to a scarce ore; mines start shallow, with shafts and supports, ventilation checks, and the digger's help | User choice (2026-12-21) |
| 207 | Diggers clear the upper layers first; a miner branches off only once deep enough below the surface | User choice (2026-12-21) |
| 208 | Miners improve in speed and tool care, reading rock, ore knowledge and bigger yields; limited by tools, known deposits, danger, depth and haul distance, and light | User choice (2026-12-21) |
| 209 | Miners build crude torch holders that only NPCs can use, to light mines | User choice (2026-12-21) |
| 210 | Cooks prepare meals, preserve food, keep the kitchen, plan the menu, and make extra food for sale or long storage | User choice (2026-12-21) |
| 211 | Cooked and mixed meals give better satiety and morale | User choice (2026-12-21) |
| 212 | Cooks improve in recipes, taste and quality, preserving, and speed and stretching food; limited by pots, fire and fuel, ingredients, town size, and never poisoning the town | User choice (2026-12-21) |
| 213 | Blacksmiths fill orders, smelt and cast, repair and recycle, make goods to sell, and keep surplus ore back for special orders and planner needs | User choice (2026-12-21) |
| 214 | What a smith can make comes from the town's knowledge, not the smith's own skill | User choice (2026-12-21) |
| 215 | Smiths improve in quality, smelting yield, speed and fuel use, and new metals and shapes; limited by forge and fuel, ore, and knowledge | User choice (2026-12-21) |
| 216 | Tinkers do odd repairs, make gadgets, look after machines, experiment, and research advancements for other jobs | User choice (2026-12-21) |
| 217 | Machines come from town knowledge and from the tinker's own discoveries | User choice (2026-12-21) |
| 218 | Inspiration (new events or items, talking with new people or travellers, rarely at random) speeds a tinker's research | User choice (2026-12-21) |
| 219 | Tinkers improve in repair and craft quality, machine knowledge, invention, and speed and economy; limited by workshop and parts, failed experiments, power and upkeep, and inspiration | User choice (2026-12-21) |
| 220 | Clothiers tan and cure hides, spin, weave and sew, clothe the town, and make leather goods and bandages | User choice (2026-12-21) |
| 221 | Clothing gives warmth in winter, morale, visible looks, and trade value | User choice (2026-12-21) |
| 222 | Clothiers improve in craft quality, tanning and cloth knowledge, speed and economy, and design and fashion; limited by hides, flax and wool, tanning supplies, and tools and workshop | User choice (2026-12-21) |
| 223 | Architects plan the town, design buildings, direct builders, and chisel detail | User choice (2026-12-21) |
| 224 | Each architect leans toward a distinct style, so towns look different from each other | User choice (2026-12-21) |
| 225 | Architects improve in design quality, planning and layout, chiselling and detail, and speed and economy; limited by town size and iron, knowledge, materials and builders, and land and law | User choice (2026-12-21) |
| 226 | Librarians keep the library, copy books, record the town's knowledge, and teach | User choice (2026-12-21) |
| 227 | Players can read, borrow, buy copies of and donate books, with standing deciding what a town shares | User choice (2026-12-21) |
| 228 | Librarians improve in copying, knowledge of books, teaching, and care and restoration; limited by the library building, paper and ink, fire and loss, and literacy | User choice (2026-12-21) |
| 229 | Doctors treat the injured and sick, make remedies, look after health, gather herbs, and turn poisonous and spoiled items into usable tinctures | User choice (2026-12-21) |
| 230 | Doctors heal players for a cost | User choice (2026-12-21) |
| 231 | Doctors improve in healing and survival, herb and remedy knowledge, diagnosis, and speed and economy; limited by supplies, a place to treat, danger, and knowledge | User choice (2026-12-21) |
| 232 | Traders run caravans, keep a shop or market stall, take and place orders, and carry news and offers | User choice (2026-12-21) |
| 233 | Traders buy essentials first, in the planner's order of need, then trade for profit with what is left | User choice (2026-12-21) |
| 234 | Traders improve in bargaining, judging goods and markets, travel and safety, and reputation and contacts; limited by goods to trade, road danger, carrying capacity, and standing and trust | User choice (2026-12-21) |
| 235 | Diplomats visit neighbours, calm tensions, carry offers, and speak for the town | User choice (2026-12-21) |
| 236 | Diplomats have some room to bargain within limits the leader sets; treaties and ceasefires stay with the leader | User choice (2026-12-21) |
| 237 | Diplomats improve in persuasion, reading people, travel and safety, and reputation and contacts; limited by standing and trust, road danger, knowing the neighbours, and the leader's priorities | User choice (2026-12-21) |
| 238 | Knights patrol outside, hunt threats, escort, and lead guards; a knight is a guard promoted by the leader | User choice (2026-12-21) |
| 239 | Knights improve in combat, tactics, horsemanship or speed, and leadership and reputation; limited by gear and upkeep, cost to the town, coming home, and risk of death | User choice (2026-12-21) |
| 240 | Scouts explore outward, watch and warn, mark the way, and follow rumours | User choice (2026-12-21) |
| 241 | A scout's finds reach the town when they return, and a big find can be sent back with a runner while they keep exploring | User choice (2026-12-21) |
| 242 | Scouts improve in navigation and range, stealth and awareness, mapping and noticing, and survival; limited by having to return, danger, supplies and time, and range and fog of war | User choice (2026-12-21) |
| 243 | Prospectors search for ore, survey and mark deposits, and test samples; scouts find places and prospectors find ore, as separate jobs | User choice (2026-12-21) |
| 244 | Prospectors improve in finding ore, judging richness, survival and travel, and speed; limited by having to return, tools, danger, and the town's knowledge | User choice (2026-12-21) |
| 245 | Adventurers explore ruins, escort for a cost, fight and clear, and tell stories; they travel in parties of their own choosing | User choice (2026-12-21) |
| 246 | Adventurers improve in combat, exploring ruins, survival, and lore and appraisal; limited by known ruins, gear and supplies, risk of death, and having to come home | User choice (2026-12-21) |
| 247 | Resin trees are marked (by admins, players or the town): never felled, tapped when the resin has regrown | User choice (2026-12-21) |
| 248 | Doctors turn poisonous finds and rotten food into usable tinctures | User choice (2026-12-21) |
| 249 | Miners branch off only 8 blocks or more below the surface; diggers clear the layers above first | User choice (2026-12-21) |
| 250 | The NPC pathfinder is reworked to climb ladders and scaffolding and descend again before the builder job is built | User choice (2026-12-21) |
| 251 | The game's own models are used for now; who makes new ones is decided once the mod is playable | User choice (2026-12-21) |
| 252 | Support the Cartwright's Caravan mod if its licence allows, otherwise build our own cart | User choice (2026-12-21) |
| 253 | A full longhouse is extended when there is room beside it, or a second is built when there isn't | User choice (2026-12-21) |
| 254 | A new town's starting chest has no cooking pot; the town makes its first one | User choice (2026-12-21) |
| 255 | The work day ends at 18:00; the evening until 20:00 is for delivering goods, cooking, eating and the fire | User choice (2026-12-21) |
| 256 | Children take 2 game years to grow up (re-confirms 77) | User choice (2026-12-21) |
| 257 | Generated towns are 1500 blocks apart by default, a server setting | User choice (2026-12-21) |
| 258 | A cultish town's price stays offerings of goods and slow decay of land and health (re-confirms 94) | User choice (2026-12-21) |
| 259 | The number of living towns a server simulates daily is a setting, default 300; the longest-unvisited towns beyond it update weekly | User choice (2026-12-21) |
| 260 | After a messenger warns a member, the town can't fall for 10 in-game days | User choice (2026-12-21) |
| 261 | Protection for a member who never returns ends after a server setting, default one in-game year | User choice (2026-12-21) |
| 262 | At most one household leaves a struggling town per day, a server setting | User choice (2026-12-21) |
| 263 | If villagers have recently starved, others are more likely to leave | User choice (2026-12-21) |
| 264 | Every person has a background trait (resolve) for how likely they are to tough it out | User choice (2026-12-21) |
| 265 | Families try to stick together in choices: they leave or stay as a household, led by their most resolute adult | User choice (2026-12-21) |
| 266 | The default number of players per town is 5 (a server setting) | User choice (2026-12-21) |
| 267 | Claimed towns, the 30-blocks-a-day damage limit, the griefer's mark, and repair at no cost are all on by default, each a server setting | User choice (2026-12-21) |
| 268 | An absent member keeps their town place for a server setting, default 54 in-game days of online time | User choice (2026-12-21) |
| 269 | The awake-town load target is set from the release 0.2 load test, not guessed | User choice (2026-12-21) |
| 270 | A player belongs to one town by default; the number of towns a player can belong to is a server setting | User choice (2026-12-21) |
| 271 | Member duties are optional; skipping them lowers standing only slowly and never costs a place | User choice (2026-12-21) |
| 272 | A player can lead a town only once it has 6 people; smaller towns settle things around the fire | User choice (2026-12-21) |
| 273 | Killing a former townsperson (outcast, bandit, exile) is judged by their record: a raider earns standing, a harmless outcast the town misses costs it | User choice (2026-12-21) |
| 274 | Players don't hire or run caravans | User choice (2026-12-21) |
| 275 | Players can keep a stall in a town's market, but the town sets the prices | User choice (2026-12-21) |
| 276 | Stolen goods have no special rule: they are just goods | User choice (2026-12-21) |
| 277 | Prices move as players trade, so one route can't be milked | User choice (2026-12-21) |
| 278 | Captives, enslaving and sacrifice are each a separate server setting, default off | User choice (2026-12-21) |
| 279 | Hunger raids, opportunity raids, brutal raids and raid size each have a server setting | User choice (2026-12-21) |
| 280 | Raid size can optionally scale with the number of players online (a server setting, off by default) | User choice (2026-12-21) |
| 281 | A player leader can't declare war; players influence a war by fighting, supplying, mending walls and brokering peace | User choice (2026-12-21) |
| 282 | If floating text above heads can't be drawn, passing remarks wait; talk stays in the conversation window | User choice (2026-12-21) |
| 283 | Players can post requests on the notice board, which appear once the town approves them | User choice (2026-12-21) |
| 284 | The mod adds handbook pages explaining towns, jobs, standing and settings | User choice (2026-12-21) |
| 285 | All text lives in lang files so it can be translated; English is written first | User choice (2026-12-21) |
| 286 | Only town members may keep a stall in the market | User choice (2026-12-21) |
| 287 | Inside a town, main roads are 7 to 10 blocks wide and back or side roads 3 to 5 wide by their purpose (wider where caravans or animals pass) | User choice (2026-12-21) |
| 288 | The town's centre is a 25 by 25 square: well, market stalls, fire and meeting spot | User choice (2026-12-21) |
| 289 | The longhouse, town hall and castle go on their own civic site beside the square, not in it | User choice (2026-12-21) |
| 290 | Main roads start as packed earth and are upgraded as the town grows and learns | User choice (2026-12-21) |
| 291 | Towns hug a nearby shore, terrace hillsides, and bridge streams; the edge grows from a fence to a wall | User choice (2026-12-21) |
| 292 | The civic site sits on higher ground within a short walk of the square | User choice (2026-12-21) |
| 293 | Towns have loose districts: smoky and noisy workshops cluster downwind or at the edge, homes nearer the square, farms outside | User choice (2026-12-21) |
| 294 | A town's footprint grows by stage and is limited by land, food and the planner | User choice (2026-12-21) |
| 295 | Where a player claim is in the way, the town offers a trade or swap, and routes around if refused | User choice (2026-12-21) |
| 296 | Roads are planned stretch by stretch as needed; main roads stay straight where the land allows, side roads may curve and wind | User choice (2026-12-21) |
| 297 | Lots are marked along roads; a back road opens more lots behind the main road every 2 or 3 buildings; houses prefer side roads without a hard limit | User choice (2026-12-21) |
| 298 | A player buys a lot whose price scales with its size; the town offers options and the player picks one | User choice (2026-12-21) |
| 299 | Ruins are landmarks, and a town earns gears when travellers visit them | User choice (2026-12-21) |
| 300 | The layout clears everything clearable (trees, rocks, rubble), fills or bridges gullies, and leaves ruins and big water alone | User choice (2026-12-21) |
| 301 | Joining a town only unlocks buying a lot; no lot is free, and the price scales with its size | User choice (2026-12-21) |
| 302 | The square has stalls around its edge, hosts gatherings and the notice board, opens to roads for caravans, and holds a shrine or monument | User choice (2026-12-21) |
| 303 | Roads open into the square so caravans can load, unload and turn | User choice (2026-12-21) |
| 304 | Wells stand in the square and at junctions, lamps along main roads, and fire pits in the square and at the longhouse | User choice (2026-12-21) |
| 305 | A new camp has shelters and a fire and no roads; the square, roads and lots are planned when the first longhouse is | User choice (2026-12-21) |
| 306 | From the first longhouse on, roads and lots are built ahead of buildings | User choice (2026-12-21) |
| 307 | A town's layout shows its leader's kind, traits, and local land and trade | User choice (2026-12-21) |
| 308 | A declining town's remains stay as ruins and landmarks; a later town can resettle the old layout or build new | User choice (2026-12-21) |
| 309 | The pathfinder rework is its own test build (0.1b), before raw materials and the builder | User choice (2026-12-21) |
| 310 | The longhouse and the basic layout (square, one main road, lots, land map) are built together as one step | User choice (2026-12-21) |
| 311 | Each release's build is tested as a whole, in one longer session, not step by step | User choice (2026-12-21) |
| 312 | World generation stays last in release 0.1, because a generated town has nobody to rescue it | User choice (2026-12-21) |
| 313 | The pathfinder is our own A* and walker, not a patch of the game's | User choice (2026-12-21) |
| 314 | NPCs must be able to climb ladders and scaffolding, use stairs and steps, open doors and gates, handle drops, gaps and water, follow narrow walkways, and never walk off edges or into pits | User choice (2026-12-21) |
| 315 | A stuck NPC retries, then reroutes, then is rescued to the nearest safe spot (never a roof) | User choice (2026-12-21) |
| 316 | The pathfinder is tested with a walk command, an obstacle course, unit tests on a fake world, and a debug view | User choice (2026-12-21) |
| 317 | Where possible, features are put in the UI (windows, menu buttons, handbook pages) instead of chat text and typed commands; commands stay underneath for scripts | User choice (2026-12-21) |
| 318 | Townspeople strongly prefer roads, even when it is a long way round | User choice (2026-12-21) |
| 319 | The walker steps around people, queues at ladders and doors, avoids danger, and makes way for carts and herds | User choice (2026-12-21) |
| 320 | All townspeople and all jobs use the new pathfinder | User choice (2026-12-21) |
| 321 | Movement looks natural: believable speed and gait, no corner cutting, small sideways variation, and no sliding or jitter | User choice (2026-12-21) |
| 322 | Scaffolding uses the game's own ladders, placed free and removed afterwards; no new block | User choice (2026-12-21) |
| 323 | A server setting, default off, switches townspeople back to the game's pathfinder | User choice (2026-12-21) |
| 324 | The pathfinder reuses the game's own animations for walking, climbing and doors | User choice (2026-12-21) |
| 325 | The first in-game proof is a person leaving a room through a closed door, fetching from a chest and returning to bed | User choice (2026-12-21) |
| 326 | Buildings go up layer by layer: floor, walls from the bottom, then roof | User choice (2026-12-21) |
| 327 | One head builder places blocks, with apprentices placing simple blocks slowly and others hauling | User choice (2026-12-21) |
| 328 | Build speed is a server setting (a multiplier on top of skill) | User choice (2026-12-21) |
| 329 | An interrupted build is secured first (roof and door on what exists), then resumed the next day | User choice (2026-12-21) |
| 330 | The planner picks the town's next craft step by need and land, weighted by the leader's priorities | User choice (2026-12-21) |
| 331 | A town's knowledge shows in a tech tree window, on the town screen, and on the library shelf | User choice (2026-12-21) |
| 332 | A written book slows the loss of a craft after its last holder goes | User choice (2026-12-21) |
| 333 | Anyone can slowly learn from those they work beside, and people go to the library to learn what books hold that they don't know | User choice (2026-12-21) |
| 334 | Players see a town's animals in a herd window and on signs at each pen | User choice (2026-12-21) |
| 335 | Town animals belong to the town; taking or killing them costs standing, and members may buy or trade from the herder | User choice (2026-12-21) |
| 336 | Each autumn the herder culls to what the winter feed allows, and brings animals in for storms and nights | User choice (2026-12-21) |
| 337 | If the herder is lost, the planner puts an apprentice on the herd straight away | User choice (2026-12-21) |
| 338 | Town traits show only in words, never as numbers or sliders | User choice (2026-12-21) |
| 339 | Home happiness shows in a person window and on a plaque by the door | User choice (2026-12-21) |
| 340 | The town warns of cult rumours on the notice board and players choose to help or ignore | User choice (2026-12-21) |
| 341 | Adventurers are flavour and danger (stories, goods, trade, sometimes death), with no quests | User choice (2026-12-21) |
| 342 | The town screen is one window with tabs (overview, people, plan, needs, knowledge, history, standing) | User choice (2026-12-21) |
| 343 | The town screen opens by using something in the world (the notice board or the town's fire), not by hotkey; a hotkey is for admin and debugging | User choice (2026-12-21) |
| 344 | Only urgent events (danger, deaths) get a short chat line; everything else stays in the UI | User choice (2026-12-21) |
| 345 | There is no guided tutorial; players learn by exploring, with the handbook available | User choice (2026-12-21) |
| 346 | The test menu stays as an admin and debug tool, hidden unless the player has the privilege | User choice (2026-12-21) |
| 347 | A new town has a forgiving first year: spare food, a mild first winter and no raids, then it stands alone | User choice (2026-12-21) |
| 348 | The starting kit is a list in the config that servers can edit; the default is a small kit | User choice (2026-12-21) |
| 349 | A lot is paid for in gears or equivalent goods, as the town needs | User choice (2026-12-21) |
| 350 | Difficulty is not a preset yet; the forgiving first year and the editable kit are the levers | Proposed (2026-12-21) |
| 351 | Walls follow the town's edge with a gate where each main road crosses; the town may grow past them and adds a new wall layer when it has spread too far | User choice (2026-12-21) |
| 352 | The work day moves to 18:00 in code with the evening cooking and fire step (0.1d), not before | User choice (2026-12-21) |
| 353 | Jess checks Cartwright's Caravan's licence; nothing is built on it until then | User choice (2026-12-21) |
| 354 | An openly cultish town uses the game's bells as its guards | User choice (2026-12-21) |
| 355 | An openly cultish town uses the game's locusts for digging and farming | User choice (2026-12-21) |
| 356 | A cult town's bells and locusts are harmless to players unless the town planner says otherwise or the player attacks them | User choice (2026-12-21) |
| 357 | A cult gets its bells and locusts from nearby lore ruins and by pulling them out of storms | User choice (2026-12-21) |
| 358 | Bells and locusts are tools of the town, not people: no population, food, sleep, mood or family | User choice (2026-12-21) |
| 359 | A town with a tinker can build or restore the game's mechanical helper as a worker (a tool, not a person) | User choice (2026-12-21) |
| 360 | The mod stays private until 1.0 | User choice (2026-12-21) |
| 361 | Cartwright's Caravan states no licence, so we build our own cart and treat its support as an optional extra with no copied code and no bundling (settles 252 and 353) | Checked (2026-12-21) |
| 362 | 0.1c builds the **layout first** (land map, square, main road, lots), then materials, then the builder | User choice (2026-12-22) |
| 363 | 0.1c is tested in **two halves**: **0.1c-1** layout plus materials (grass, digger, crafting, roads laid, materials stockpiled); **0.1c-2** the builder, the longhouse, the move, repairs and deeds | User choice (2026-12-22) |
| 364 | **Real materials from the start:** no free-materials hut stage; the first thing built uses real goods | User choice (2026-12-22) |
| 365 | The building-part item and recipe codes are checked with **self-check lines** (`/vt selfcheck`), so a wrong name shows in one run | User choice (2026-12-22) |
| 366 | The layout is seen with a **coloured overlay** (a menu button that shows lots, roads and the square, and clears again) **and roads are really laid** ahead of buildings (decision 306); stakes are for building sites, set by the builder | User choice (2026-12-22) |
| 367 | The **longhouse is built first**, with no hut stage before it; the hut follows in 0.1c-2 | User choice (2026-12-22) |
| 368 | A layout is planned **automatically for a new town, and by a menu button** (plan here, re-plan, or try elsewhere) | User choice (2026-12-22) |
| 369 | In 0.1c-1 **diggers and helpers lay the first road** in packed earth (soil dug, packed-earth blocks placed along the planned road), with no builder needed | User choice (2026-12-22) |
| 370 | The land map in 0.1c-1 records **slope and height, water and shore, trees and plants, and ground type** | User choice (2026-12-22) |
| 371 | 0.1c-1 is done when a town **plans a sensible layout on real land, its workers lay the road and they stockpile materials for the longhouse**, and the overlay looks right | User choice (2026-12-22) |
| 372 | Building-site stakes are **real stake blocks at the corners**, visible to everyone, removed when the building is done | User choice (2026-12-22) |
| 373 | Building parts (planks, thatch, doors, beds, packed earth) are made by **the builder when idle**; no crafter jobs in 0.1, and specialists (carpenter, thatcher) can be added later | User choice (2026-12-22) |
| 374 | The first longhouse design is **written by hand as data** (JSON with material roles) and adjusted by Jess after seeing it built | User choice (2026-12-22) |
| 375 | **Players can add their own designs** to the mod as data files; the town only builds a design that passes the mod's checks (how they are loaded is open) | User choice (2026-12-22) |
| 376 | **Three lot sizes:** small (about 8 by 10) for huts, medium (about 12 by 14) for houses and workshops, large (about 16 by 20) for farms and halls; a back road after every 2 or 3 buildings (297) | User choice (2026-12-22) |
| 377 | Designs are added **both ways**: as data files in a **designs folder**, and **built in the game and saved by a tool** (the blueprint tool of decision 61) | User choice (2026-12-22) |
| 378 | A design is built only if it has **a door and a bed** (and the room check passes) and **fits one of the three lot sizes**; a size limit and a safe-blocks list were not chosen; **custom lot sizes come later** | User choice (2026-12-22) |
| 379 | Building-site stakes are **markers the town owns**, the same kind as the farm and gathering markers (changes how 372's stakes are made: real blocks, but our marker, not a new block) | User choice (2026-12-22) |
| 380 | **Only admins add designs** to a server | User choice (2026-12-22) |
| 381 | **Stilt lots on shallow water (later, not 0.1c):** a lot on water up to 5 to 6 deep (decision 384) with a solid bed, built on log pillars to the bed and a deck at lot level, reached by a pier-style road or a ramp or ladder from shore; water deeper than 6 and moving rivers stay off-limits; costs more than a dry lot (by pillar count and depth); planned only when dry lots run short; 0.1c's layout keeps ignoring water | User choice (2026-12-22) |
| 382 | **Small shallow ponds are filled, not avoided (0.1c layout):** a pond up to 2 deep and 60 columns, away from the map's edge and unloaded land, is treated as ground in the plan; filling it with soil counts as levelling, and the plan says how much; the digger and builder do the filling later (settles decision 300 for ponds) | User choice (2026-12-22) |
| 383 | **Larger shallow water gets a pillared deck, not fill (0.1d, refines 381):** pillars at the corners, about every 4 blocks along the edges, and one in the middle of a big deck, the rest left hollow (the game has no structural support, so this only saves material); the planner picks fill or deck by which costs less, fill for small shallow ponds and a deck for larger or deeper water up to 6 deep; deeper than 6, or moving water, stays off-limits | User choice (2026-12-22) |
| 384 | **Decks work in deeper water, up to 5 to 6 deep** (revises the 3-deep limit of 381 and 383): pillars are longer there, so cost grows with depth and the planner prefers shallower water when it has the choice; deeper than 6 stays off-limits; the limit is a constant, to be a server setting later | User choice (2026-12-22) |
| 385 | **Who crafts depends on the material:** basic goods (stone tools, packed and rammed earth, hay, thatch roofing, crude doors, hay beds) can be made by **anyone** the planner or an order puts on it, working from town storage by recipe with no mini-game; **metal** goods need a blacksmith or smelter (not built yet); until the builder exists the gatherer, and anyone helping, does the basic crafting | User choice (2026-12-22) |
| 386 | **Putting goods away uses all the town's chests:** a stack goes to the chest with the most empty slots, so chests fill evenly; then a chest already holding the same thing; nearest breaks ties (a chest with no empty slot is only used to top up stacks; first version put like with like first and sent everything to the fullest chest). On arrival a worker puts away only what belongs in that chest, and everything that fits if nothing does | Bug report (2026-12-22): all products went to one chest |
| 387 | **Bags are emptied for the night:** in the last hour before bedtime (and at night) a gatherer, woodcutter or farmer takes what it carries to storage and does no new work; it keeps only its tool in hand (and a farmer's seeds), so each morning starts with an empty bag | User request (2026-12-22) |
| 388 | **Food targets per item, preferring food that keeps:** each food is stocked only up to a target in days of the town's need: food that does not spoil, or keeps very long, up to the season's wanted days; food that spoils is stocked for half its fresh life (at least one day). Gatherers leave a food alone once the chests hold its target, and when choosing what to gather they take the foods that keep best first (keeps 20+ days, then 6+, then the rest), nearest first within each. Shown per item in town info | User request (2026-12-22): 10 chests of blueberries |
| 389 | **The digger, first version (0.1c-1 step 7):** a new job `digger` and a new marker, `workmarker-digging` (orange); two markers mark a dig site. Soil only for now (clay, sand, gravel and stone come with the planner's asks). The site is dug **a layer at a time from the top down**, nearest block first, never under the digger's own feet; it goes down at most **3 blocks below the ground at the markers** and never digs soil beside or above water. The digger takes a **shovel from storage** (a gatherer makes one: order `shovel`; the planner also asks for one for a town with a digger), puts soil in its bag, takes full loads to storage, empties its bag for the night (387) and stops when the town holds **400 soil** | Step 7 |
| 390 | **Woodcutters keep their tree seeds** (up to 24) when they put their bag away, by day or night, so each morning they can still replant; bags were being emptied of seeds by decision 387 | Bug report (2026-12-22): fewer spare seeds |
| 391 | **Woodcutters always replant and clear the forestry area (2026-12-22):** (1) after felling, a sapling is planted even with no matching seed in the bag (a seed is used only if there is one), also where the spot holds something replaceable like tall grass, and never from a missing sapling block; (2) when no tree is ready, a woodcutter clears what is in the forestry area: bushes and shrubs, **floating leaves** (leaves with no log or branch within 4 blocks, such as a neighbouring crown left after felling) and logs with nothing under them. Bushes and logs first, then leaves, nearest first. Floating leaves come down **a whole hanging clump at a time** (every touching floating leaf), and leaves up to 6 blocks outside the area count (the first version took one leaf per visit, so little got cleared). Right after felling, any leaves around the tree that nothing holds up any more are taken down with it (found in the 2026-12-22 log: 130 left floating after one felling). Floating leaves are cleared from up to about **10 blocks** away, the rest from beside them; the drops are picked up like a felled tree's. The area is read at most once a minute | User request |
| 392 | **Clumps of trees are cut one at a time:** trunk legs now count as one tree only when they stand within **2 blocks** of each other (was 5) and their wood joins within **4 blocks** above the ground (was 8). A log of 2026-12-22 showed four trunks and 56 logs felled as one tree from a clump of maples. A tree with widely spread legs may now be cut in parts, each felled in turn, with floating leaves taken down each time | Test finding (2026-12-22) |
| 393 | **Shrubs are felled too:** in a forestry area (and 6 blocks around it) a leaf clump that starts within 3 blocks of the ground and has no log or branch within 2 blocks of any of its leaves, up to 7 blocks high, is a shrub (natural birch shrubs, for example) and is taken down by woodcutters as a whole clump, like floating leaves. Leaves within 2 blocks of wood belong to a tree and stay | User choice (2026-12-23): "Fell them" |
| 394 | **(Replaced by 395, 2026-12-23.) Diggers leave an exit stair:** a dig site keeps a one-wide stair of soil running in from the side that faces the town, along the middle of that side: the edge column is never dug, the next is dug one deep, the next two, and from the fourth on the full depth, so each step is one block and the pit can always be walked out of at every layer. A site narrower than 6 blocks along the stair goes only one deep. Stairs of soil were chosen over ladders because they need nothing crafted; ladders could be added later for deeper pits | User request (2026-12-23) |
| 395 | **Diggers hang ladders instead of leaving a stair:** along the edge of the dig area that faces the town the digger hangs ladders in the pit as it digs down, against the soil outside the area: one on a short edge, two on an edge of 6 or more, three on 10 or more, always at least two blocks apart, each reaching from the surface down to the current layer (a ladder is hung in each cell as it is dug). Ladders are **stick ladders**, which the town makes itself (7 sticks make 3; `ladder` in crafting); the digger takes up to 9 from storage and keeps them. With no ladders at hand the site goes only **one deep** (a pit that can be stepped out of) and the ladder spots are left undug, so nobody is trapped | User choice (2026-12-23): "i would rather ladders" |
| 396 | **Townspeople walk faster, each at their own pace:** base walking speed is multiplied by a town setting `WalkSpeedFactor` (default 1.25), and each person walks up to 15% faster or slower than that (`WalkSpeedVariety`, fixed per person from their id, so it never changes). Both are in the mod config file; set the variety to 0 for everyone alike | User request (2026-12-23) |
| 397 | **Finding townspeople:** the menu's `Find people` section (and `/vt find {town} {person or all}`) puts a tall coloured beacon column over a person (or everyone), following them for 3 minutes, and lists where they are in spawn-relative coordinates, how far and which way, and what they are doing. `Clear beacons` removes them. Shown only to the player who asked. Map waypoints were not added: they would need the game's map layer and would not follow a moving person | User request (2026-12-23) |
| 398 | **Road laying (0.1c-1 step 8):** the digger lays the town's road. The paved strip is **3 wide down the middle of each road arm** of the layout (the arm is 7 wide, grass verges either side), from the square outward; the square itself stays unpaved for now. A digger with packed earth in its bag takes the next cell, clears a plant over it and replaces the top soil block with packed earth; with none it fetches up to 32 from the chests; with none anywhere it digs soil instead. Cells that are wet, built on or have a tree on them are left alone and counted in town info. A cell is done when its top block is a road block, read from the world. **Packed earth is made automatically:** a gatherer orders batches of packed earth (6 soil make 6) whenever road is left to pave and the chests hold soil, a few batches at a time. Helpers laying road, levelling slopes and paving the square wait for later | Step 8 |
| 399 | **Road levelling:** the road is levelled as it is paved. Along each arm, row by row outward from the square, the road's height is each row's average ground, but never more than one block from the row before (so it is a gentle walkable slope); a row already paved keeps its height. A cell above that height is cut down (the soil it yields goes in the digger's bag and on to the chests); a cell below it is filled with packed earth up to it, one block per block raised; a level cell just has its top replaced. Cells needing more than 3 blocks of cut or fill, with rock in the way of a cut, wet or built on are left alone and counted. Packed earth orders now count the blocks needed, fills included | Step 8 |
| 400 | **Clearing the land for building:** roads (and, later, building lots) are cleared of what stands on them. The road layer clears tall grass, flowers, bushes, leaves and loose stones up to three blocks above each cell as it paves, by hand, with no tool. Cells with a tree trunk or a wall on them are still left alone and counted; felling trees on road and lot sites by woodcutters, and clearing lots, come with the building steps (0.1c-2) | User request (2026-12-23) |
| 401 | **Idle workers help out:** a worker whose own work has nothing to do (farmer with no field work, woodcutter with no tree or clutter, gatherer with nothing to gather, digger with nothing to dig) takes up other work for two minutes, then looks at their own work again. The other work, in order: answers to the town's most urgent needs (felling or gathering), road laying if road is left, gathering, felling. Work that is idle too is skipped; if everything is idle they wait a minute. Helping at another job runs at the helper pace (70%) as for the planner's duties; the planner's day plan is untouched and nothing is saved | User request (2026-12-23) |
| 402 | **The pile is worked out, not counted (step 9):** what a building's pile still needs = its parts list minus what the pile holds, minus what is already **on its way** (carried to it, or ordered to be crafted), then what the chests hold is **carried over**, and only what nobody has is **gathered**. Nothing is asked for twice, so a thing sitting in a stack, in a bag on its way, or in a crafting order is never requested again. Done in Core (`Stockpile.Plan`), tested | User request (2026-12-23) |
| 403 | **Builders make parts on site as they go (step 9 and builder):** if a part can be made from goods the pile holds (hay into beds and roofing, packed earth into rammed earth, sticks into ladders), the pile asks for the inputs instead of the finished part, and the builder crafts it at the pile. Chest goods already made (hay, beds) are carried over rather than remade. Metal goods are not made on site (decision 385) | User request (2026-12-23) |
| 404 | **Stacks and chest at the pile:** goods the game already stacks on the ground (sticks, planks, thatch, shingles, firewood, bricks, stone and the like) wait on site in **ground stacks** (the game's own ground storage, nothing changed in the game); everything else (blocks such as rammed earth, doors, beds, roofing blocks, tools) goes in the **pile chest**. Which is which is read from the game (a collectible has the ground-storable behaviour or it has not), not listed by us. If a stack can't be placed, the chest takes it. The first longhouse parts list is provisional (96 rammed earth, 56 roofing, 12 ridge, 2 tip, 2 doors, 6 beds) until the real design is built (decision 374) | User request (2026-12-23), corrected the same day: no changes to the game's items |
| 405 | **The pile in the game (step 9):** a town's pile is a **chest** (kept out of ordinary storage: the scanner skips it, nobody fetches from it or puts away into it) plus up to **6 ground-stack cells** in a row beside it, set up beside the civic site (just outside its west edge) or, for testing, beside the player. Goods the game stacks on the ground go to the cells (the cell already holding that good first), everything else to the chest; which is which is read from the game when the good is put down. **Gatherers do the hauling:** before crafting or gathering, a gatherer with a free bag slot takes the nearest load the plan says to carry over (at most 64) from an ordinary chest and walks it to the pile; goods meant for the pile are taken there even at night. A load is **claimed** when the person is sent for it (one load per person, 5 minutes) and counts as on its way until put down, so nobody is sent for it twice. Town info shows what the pile holds, what is to carry, make and gather, and what is on the way. Menu section Building pile. Provisional: the longhouse parts list stands in until the design exists; goods to gather or make are shown but not yet ordered (gatherers' own work and the builders will take those up). |
| 406 | **Walls follow the tools (step 9):** every saw is metal, so a town with no metal cannot make planks. The longhouse's walls are **rammed earth** (made from soil, kept in the pile chest) until the town holds a saw or any planks (in the pile or the chests), and **planks** (ground stacks) after that; the choice is made each time the pile is worked out. Sawing is a metal-tier recipe (one placed log into 12 planks, saw held not used up, as in the game), for oak, birch, pine, maple, acacia and walnut; the pile plan only counts on it while a saw is in the chests or a bag. The sawing itself is done by a builder or gatherer once there is a saw; nothing makes a saw yet (blacksmith work later). |
| 407 | **The pile asks for raw goods (step 9):** when the pile's plan lists raw goods nobody holds or is bringing, the jobs that supply them lift their usual caps (diggers dig soil past 400, gatherers cut dry grass past 400) and idle workers are sent to that work first: soil to digging, dry grass to gathering, logs to felling. Hauling from chests comes before all of these. The pile plan is worked out at most every 3 seconds per town, and at once when a load is claimed. |
| 408 | **Staking out (step 11):** the longhouse is **7 by 13** (Jess widened it from 5 after seeing the stakes; walls 3 high round that outline take 108, and the parts list has 84 roofing for a roof 14 long), in the middle of the civic site, long side and door facing the way the site faces. A **building stake** (the work-marker block with a red cloth, not a work area) stands at each corner; all four spots are checked before any is placed. For now a menu button stakes it; the builder will do it at the start of work. The size is provisional until the design is written and Jess has seen it. |
| 409 | **Builder, first part (step 12): levelling and floor.** While a staked site has work, **one person is appointed builder** (not a job the planner or player hands out): a person whose job is not pinned, a digger first; not while the town is short of food. The floor is **packed earth** at the rounded average ground height; columns are cut or filled by up to 3, plants and loose things cleared, corner stakes stood on the new floor; rock, water or a trunk leaves a column alone. The pile lists the floor's packed earth first. The builder takes packed earth from the pile, then the chests, and packs it from soil on the spot when there is none (403). With nothing to work with they help elsewhere (401). |
| 410 | **Builder, second part: walls and doors.** After the floor, walls 3 high round the outline go up **a whole layer at a time**, the builder standing **outside**; nothing is placed where a person or animal is. Two doors (crude), one in the middle of each long side, hung **last** so nobody is shut in. A plank wall block takes **4 planks** (the game's recipe, so 416 for the walls), used when the pile or a chest holds enough of one wood, else rammed earth (104 blocks), made on the spot as needed. A crude door is taken ready or made from 2 logs and 3 sticks with an axe. Stakes stand **one block outside** the corners, never where a wall goes. No scaffolding is needed at this height. The builder does not saw logs yet. |
| 411 | **Townspeople use crude doors.** They were walls to the pathfinder because a crude door can fall off when used (8 in 100). Townspeople now swing it without the game's roll for breaking, so it opens and shuts for them and never breaks (decision 92). A player using one is unchanged. |
| 412 | **The town keeps spare tools.** Gatherers keep 2 spare axes, shovels, hoes and knives lying in storage, on top of those in use, when there is flint and a stick for it and nothing more pressing to make. Idle people are only sent to woodcutting or digging when a tool is free for them. |
| 413 | **Bags for townspeople (later, after the longhouse).** Townspeople take one of the game's own bags from storage and wear it for its extra slots (hand basket 3, hunter's backpack 4, linen sack 5); no game item is changed. Gatherers and the builder get them first. Not built yet. |
| 414 | **Safe strolls, and stuck people show.** Idle townspeople no longer use the game's wander (it accepts drops of up to 4 blocks). They take short strolls on our own pathfinder that can always be walked back. Someone who can reach hardly anywhere shows as STUCK in the town window and the finder list. |
| 415 | **Builder, third part: roof and beds.** Gable ends of wall close both short ends (122 wall blocks in all). A thatch roof rises from each long wall to a ridge (78 slopes, 13 ridge, no overhang), laid a row at a time from outside. Then 8 hay beds (BUILDER.md's number), four a side, heads to the long walls, the middle clear between the doors, made up from inside. The builder makes thatch and beds itself, hay first. When all is up the stakes are taken up; the site is kept so damage is mended. |
| 416 | **Two builders.** A town of 6 or more puts two people on the building. Each takes a half (a long side and the end next to it; floor, roof and beds split down the middle) and helps with the other's when theirs is done. Walls rise a layer at a time within each half, not all round (changes 410). Both slopes go on before the ridge. As before, there are no builders while the town is short of food. |
| 417 | **Sorting in the storage building (later, not built yet).** One kind of goods per chest (food, seeds, building goods, tools' materials, fuel, clothing and so on), picked by the town; a player's label on a chest overrides it; a full kind takes the empty chest beside it; a general chest catches the rest. Stacking goods wait in ground stacks, food in storage vessels where there are any. **Tools hang on the game's tool racks** (6 sticks each, no metal), counted and used as town storage, by the door. Game items are not changed. Until there is a storage building, chests work as in decision 386. |
| 418 | **Storage areas (built 2026-12-26, untested; kinds so far: firewood, sticks, stones, planks; idle townspeople also carry matching goods from the chests to the areas).** The player marks an area with stakes, as for farm and gathering areas, and picks in the menu what it holds (firewood, sticks and other goods the game already stacks on the ground). Workers bring that item there first, topping up a stack before starting another; anyone takes from the stacks and they count in the town's totals; what doesn't fit goes to chests. Every other row is left clear to walk in. Later, a room in the storage building can be such an area and the town can lay areas out itself. |
| 419 | **Charcoal pits and firing pits (later, when those jobs come).** Townspeople can set up, light, watch and empty firewood pits for charcoal and pit kilns for firing pottery, using the game's own blocks and rules. They need dug and marked ground kept clear of anything that burns (the fire rule in PLANNER.md), a supply of firewood (storage areas, decision 418), and building and digging from the existing workers. Who does it follows JOBS.md (potters tend their own kiln, decision 196). |
| 420 | **Builders must be about.** Only townspeople who are loaded and active are appointed to build; if a builder disappears, someone else takes over. |
| 421 | **Markers may stand further out:** up to 320 blocks from the town's centre (was 96), set by `MarkerReach` in vintagetowns.json. Longer walks get a longer route search. Work in land that isn't loaded still waits. |
| 422 | **Towns run without a player.** Their land is kept loaded (round the centre, work areas, site, pile, storage, beds and the ways to them, up to 400 chunk columns each) and townspeople stay active. `KeepTownsLoaded` in vintagetowns.json turns it off. The asleep, numbers-only simulation (SIMULATION.md) is kept for later, when there are too many towns to hold. A dedicated server also needs `PassTimeWhenEmpty` on in serverconfig.json, or the game's time stops when nobody is online. |
| 423 | **Areas are marked with a surveyor's stick** (user choice, 2026-12-26): click two opposite corners, the tool mode picks the kind, sneak-click removes; no blocks are left in the world. Marker posts keep working. Creative inventory only for now. |
| 424 | **The town square is paved** (user choice, 2026-12-27): packed earth first, from the middle outward after the road, then stone path (4 stones and 1 soil a block) over it as stone builds up. The stone is a long job: 8 blocks a day (`SquareStonePerDay`), and none while a building or the cellar is being made (user choice, 2026-12-28). |
| 425 | **Level yards and door paths** (user choice, 2026-12-27): the ground two blocks round each building is brought to floor height (the outer block steps towards the land), and a path one block wide runs from each door to the road or square. Diggers lay them like the road, before the square. |
| 426 | **Raised foundations and retaining walls** (user choice, 2026-12-27): on steep ground a building, its yard and path are raised or cut up to 8 blocks; rammed earth walls hold any drop or rise of 2 or more beside the yard. Diggers are picked last as builders, so the ground work goes on. Trees on the footprint or yard are felled first, by the builder, and not replanted. Where a door path is too short to step down in, a ladder hangs at the yard's edge. |
| 427 | **One shared food building with a cellar** (user choice, 2026-12-28), not a cellar per house: for food preparation and storage, on a lot near the square, built after the longhouse and before most huts so it stands before the first winter. A sealed cellar (the game's limit is 7 by 7 by 7) with containers for food only; above it a firepit, a work area and a firewood store (kept out of the cellar). The cellar and its food storage come first, the cooking floor after. Vessels, crocks and curing and pickling barrels go in the same building as the town gets them. The hatch is a hay block (no metal needed), lifted by whoever uses the cellar and put back after; a solid trapdoor is used instead if one is in storage. |
| 428 | **The town plans its own work areas** (user choice, 2026-12-28): farm, digging and forestry, to a quota by population (12 columns of field a person in 9 by 9 plots, up to 6; a 10 by 10 digging area for every 12 people, up to 3; a 24 by 24 forestry area for every 10, up to 2). Areas a player marks do not count towards it. An area a player takes away with the stick is not planned there again. |
| 429 | **A storage shed for general goods** (user choice, 2026-12-28): a small walled and roofed building on a lot near the square, put up by the same builder as the huts, for tools and building materials (food goes to the cellar, decision 427). Chests and ground stacks stand inside, and the town sets its own storage areas there (firewood, sticks, stones, planks) so the player need not mark them. |
| 430 | **Chests are kept tidy** (user choice, 2026-12-28): a townsperson with nothing else to do stands at a chest and sorts every town chest within 6 blocks: part stacks are merged and each kind is gathered into the chest holding most of it. Cellar containers are sorted among themselves. The chests round a delivery are also sorted as it is made, once a day, and a menu button sorts them all (user choice, 2026-12-28). Deliveries prefer a chest that already holds the item (changes the order in decision 386). |
| 431 | **The town's areas sit against its plan** (user choice, 2026-12-28): within 16 blocks of the square, a road or a lot. Forestry no longer needs trees there already: woodcutters plant tree seeds from storage in the town's forestry area, 4 apart, each felled tree also gives the woodcutter 2 seeds of its kind (`SeedsPerTree`) until the town holds 16 of them, and they still fell wild trees outside the town while no area of the player's own is marked. |
| 432 | **The town makes reed chests** (user choice, 2026-12-28): under 6 free slots in its chests (up to 16 chests), or with an empty cellar, it cuts cattails or papyrus within 64 blocks, weaves a chest from 24 tops and sets it beside the others. Clay storage vessels stay for later. |
| 433 | **Townspeople move water** (user choice, 2026-12-28): a farmer fills a wooden bucket from storage at a natural source within 64 blocks, digs one block and pours a new source (as the game allows a player). Dry farm areas get a hole every 9 blocks; a player picks other blocks (for buildings, basins, ponds) with a menu button. Water is only poured where it cannot run off. Townspeople may instead carry four fired jugs (3 litres each) and pour one source, so water does not wait on planks (user choice, 2026-12-28). The town makes neither yet. |
| 434 | **Repairs and deeds** (user choice, 2026-12-28): every half minute, and from a menu button, and ahead of any new building (which is set aside and taken up again), finished town buildings are checked and missing walls, doors, roof and beds are put back by the builder; floors are left alone. A house deed (a stick and dry grass) hands the beds and containers of a closed player house to the nearest town; the town does not repair donated houses, having no design for them. |
| 435 | **The longhouse is overflow** (user choice, 2026-12-28): anyone who can have a bed elsewhere moves out of it. |
| 436 | **Scouts and prospectors** (user choice, 2026-12-28; first version of decisions 240 to 244): jobs a player gives. A trip goes 96 to 192 blocks along one of eight headings in turn and back; a scout notes reeds, berries, clay, peat, mushrooms, bees, resin, wild crops, flint and other towns, a prospector ore in the rock (to 30 blocks down) and loose nuggets. The town learns it when they return. They do not yet mine, fight, carry provisions or send runners. |
| 437 | **Exploring trips are camped** (user choice, 2026-12-28): with food to spare and outside winter, a scout or prospector packs up to three days of food, goes up to 800 blocks, sleeps where night finds them (a small knock to mood), eats from the pack, and turns back at half time, when the food only covers the way home, or when hurt. Without spare food it stays a day trip. |
| 438 | **Builder is a job a player can give** (user choice, 2026-12-28): whoever has it builds and mends before anyone borrowed, and gathers or covers when there is nothing to build. With nobody given it, the town borrows as before (409). Building still waits while food is short. |
| 439 | **Every role is filled** (user choice, 2026-12-28): the town gives each job to at least one person, in the order farmer, gatherer, woodcutter, builder, digger, prospector, scout when people are few, and moves someone from a doubled job to an empty one even within the season lock. Pinned jobs never move. A role with nothing to do drops to other work: builders and diggers help elsewhere, and explorers work around town when food is short, on the day they return and after 14:00. Trips of several days need 10 days of food in store. |
| 440 | **Name tags show the job** (user request, 2026-12-28): "Elsa (builder)", kept up to date. It is their own job, not what they are helping with that moment. Beacons use a colour for each job: farmer yellow, gatherer purple, woodcutter green, builder orange, digger brown, prospector red, scout blue. |
| 441 | **The square is stoned in patches** (user request, 2026-12-28): stone path goes down in small ragged clumps scattered over the whole square, not outward from the middle. It still fills completely in the end. Packed earth and roads are laid as before. |
| 442 | **Townspeople walk 60% faster** (user request, 2026-12-28): the walking speed setting goes from 1.25 to 2.0, and a settings file still holding the old default is raised with it. |
| 443 | **Townspeople pass each other in doorways** (user choice, 2026-12-28): no more taking turns at a door; on the doorway and the spot either side they may overlap for a moment, as on one-wide ways. Players and animals still block them, and ladders are still one at a time. |
| 444 | **Builders reach further** (user request, 2026-12-28): a wall, door, roof or bed piece is placed from anywhere within 4.5 blocks, so the builder no longer walks to and is set on an exact spot for each one, and needs no scaffolding at these heights. |
| 445 | **Stakes ride up with the ground** (user request, 2026-12-28): a building stake standing where the yard is levelled no longer blocks that column; it is lifted and set back on top of the new ground. |
| 446 | **The town puts up torches** (user choice, 2026-12-28): around the square, on alternate road verges every 8 blocks, beside each door and one inside each finished building. A gatherer carries them out between noon and 20:00 and replaces burned-out ones (the game gives a basic torch 48 hours). Made from 2 dry grass and a stick; townspeople light them without needing a fire. None while food is short. |
| 447 | **Townspeople move with no player near** (fix, 2026-12-28): the game runs movement only for creatures within a set range of players, so the mod runs it for townspeople outside that range. Without this a town left alone froze and its people were set elsewhere as stuck. |
| 448 | **Farmers weed empty plots** (user request, 2026-12-28): grass and flowers on a tilled plot with nothing sown are pulled, after all other farm work. Planting already cleared them. |
| 449 | **Used-up dig pits are put to use** (user choice, 2026-12-28). A pit is used up when nothing more can be dug down to the depth limit. Its digging markers come up (so the town picks a new place) and it becomes a field in the bottom when it is at least 7 by 7 and mostly soil, or else a store with four storage areas, a torch, and a flat hay cover level with the ground, open over the ladders. A town short of chest room takes a store first. |
| 450 | **Day trips go further** (user choice, 2026-12-28): a trip with no camping goes about 250 blocks out (264, eleven legs), further each full round of headings, instead of 96, which was barely outside town. |
| 451 | **Traces, then confirming; foraging on the road** (user choice, 2026-12-28): a scout notes loose ore nuggets as traces of that ore. A prospector goes to the nearest unchecked trace in reach of its food, looks under it, and reports ore confirmed or none found; with no trace to check they explore a heading as before. A scout or prospector who runs out of food away from town picks ripe berries and safe mushrooms close by. |
| 452 | **Send explorers out now** (user choice, 2026-12-28): menu buttons send one scout or prospector, or all of them, without waiting for morning, a rested day or a fed town. At night they leave on waking; late in the day a trip with no food to camp on turns back quickly. |
| 453 | **The town's food does not keep explorers in** (user choice, 2026-12-28): scouts and prospectors set out however little food the town holds, so they are never stuck at home. Food is still only packed when the town can spare it; with none they forage on the road. |
| 454 | **Builders reach the ridge from the ground** (bug seen in play, 2026-12-28): a roof piece may be laid from 5.5 blocks away and up to 8 above the builder, so the top row no longer needs scaffolding the town does not have. |
| 455 | **Roof scaffolding** (user request, 2026-12-28): before roofing, the builder puts up wooden scaffolding along both long walls, two steps and a walkway at wall height, and lays the upper rows from it. It is our own block (the game has none), costs 2 sticks each and gives them back when taken down after the roof is on. Doorways stay open below it. With no sticks, or no way up, the roof is laid from the ground as before. |
| 456 | **Signs out front** (user choice, 2026-12-28): the town puts the game's own sign outside the front door of each finished building, naming it (Longhouse, Food building, Storage shed, Hut). Free. Put up once, so a sign a player takes away stays away. |
| 457 | Explorers hold their line: no idle strolls (which head for town) while away, and a leg that cannot be walked is tried to either side, then skipped; they give up after six misses in a row instead of two. |
| 458 | A walking townsperson's gait is sent again every two seconds and restarted if it was dropped, so someone coming up on a far walker does not see them sliding. |
| 459 | Land the town stops holding is only taken off the game's keep-loaded list; the game unloads it itself. Forcing the unload removed chunks under the player without saving them. |
| 460 | An explorer's trip is saved with them (route, way walked, how far along, finds so far) and carries on after a restart instead of turning for home. |
| 461 | A pit's cover height comes from the ground round it, not only its digging markers, which can sit down in the hole. Covers already laid on a floor are taken back into storage. |
| 462 | Townspeople open and close fence gates by activating them, the way the game does for a player. |
| 463 | Every dug hole gets a rough-hewn fence two blocks out with one gate on the town side: logs, sticks and an axe, made when nothing is being built, gate first, laid by diggers. Roads are left open. |
| 464 | A berry bush is ripe only when its growth state says so. The harvest check used before answered for cuttings, so a townsperson with a knife picked the same bush endlessly. |
| 465 | A cellar store counts as having room only if a slot will take the goods, and a digger who could put nothing away waits before trying again. They had looped at the cellar, lifting and replacing its hay. |
| 466 | A store that takes nothing of a delivery is left alone for those goods for ten minutes, whoever is carrying them, and a store counts as having room only if a slot would really take some. A cellar spot refusing cranberries had farmers and diggers looping at the hatch. |
| 467 | The town makes another chest for the cellar whenever its chests are nearly full, up to the eight it is meant to hold. It only made one for an empty cellar. |
| 468 | Townspeople carry twice as much a trip (user choice): paving earth, cover and fences 64, a builder's earth 48, ladders 18, torches 16. |
| 469 | The building pile moves, goods and all, beside each newly staked site, and collects nothing when nothing is staked (user choice). It had fallen back to the longhouse's parts. |
| 470 | The building pile goes on the outer verge of the road, at the point nearest the site, so there is nearly always room (user request). Beside the site only when no road spot will do. |
| 471 | Scaffolding is worked from a spot there is a way to, and a block that cannot be done is set aside for two minutes. Both builders had picked the same unreachable spot every half minute. |
| 472 | The town status says when building is on hold for want of food, with the count, and the log notes each change. An idle builder's status had only shown the last other job it tried. |
| 473 | Reed chests and baskets are town storage in the hourly scan too. The scan dropped them just before the food count, so a cellar of baskets read as a shortage and stopped all building, while the status window, counting later, showed plenty. |
| 474 | Building signs hang on the wall beside the front door, with any grass in front cleared; signs already on posts move there. A post stands on the ground only where there is no wall. |
| 475 | Each builder claims a column of scaffolding, so two do not go for the same block and one find it done. |
| 476 | A craft order is worked by no more people than it has things left to make, and fence and gate orders count those still in bags. Six people had each made a pair of gates for one gate. |
| 477 | A pit cover that has been begun is finished before paving and fences, so a store is not left with a hole in its roof for days. |
| 478 | Ladders the diggers left under a pit store's cover are taken back to storage and the cover closes over them; a room two or more deep keeps one way down. |
| 479 | Cattails and papyrus are cut only for a chest the town wants, and what others are carrying counts. A patch in the gathering area was stripped bare for nothing, its stumps hidden under the water. |
| 480 | Farm areas are fenced too, one block out from the field, with a gate on the side facing town. They go up after paving, like the pit fences. |
| 481 | Reeds standing in water keep their roots when cut. The stump went back only if the whole space read empty, and in a pond it reads as water, so the plant was removed for good. |
| 482 | Dig pits have no depth limit (user choice): they go down until rock, water or a hollow stops them. Nobody digs more than one block below the lowest ladder, so there is always a way out, and a covered pit keeps the ladder that reaches lowest. |
| 483 | Pit fences are level along the top (user choice): every post is built up to two above the highest ground on the line, so at least two high everywhere. The gate stays one high, with room to walk through. Field fences stay one high. |
| 484 | Until there is a storage shed the town's new chests stand together in the square; once it is up they are carried in, goods and labels and all, wooden chests too (user choice). Only loose ones: a chest in a town building or any closed room, a player's house included, stays. The shed takes nine or ten, two deep down each side of a clear middle run, and starts with two, the rest coming as storage runs short. |
| 485 | The town upgrades its containers (user choice): reed chest, then storage vessel, then wooden chest, any kind within a tier, only ever upward, goods carried across. It makes a wooden chest itself once it holds planks (or logs and a saw) and nails; vessels have to be given to it until there is a potter. Loose vessels move into the shed with the chests. |
| 486 | One townsperson tidies chests at a time, and only when the game will let something move. A group where nothing moved is left alone for ten minutes. |
| 487 | Food first for the day holds only while there is food to fetch. With none to be had, or all of it surplus, the person hauls, crafts and sees to chests as usual. |
| 488 | Woodcutters and gatherers work the wild as well as marked areas (user choice), up to 80 blocks from the centre and outside the town itself; nothing needs marking. Marked forestry areas are felled first, felled trees are replanted where they stood, and new trees are planted only in forestry areas. Claimed land, resin trees and anything touching placed logs are left, and loose items are picked up only inside gathering areas. |
| 489 | Farming is limited to what the people need (user choice): sixteen plots a person growing at once (twelve at first, raised for a surplus on slower crops), across the town's fields and the player's. Past that no new ground is tilled or sown, and the town picks fields only for what the player's don't cover. |
| 490 | Fields are always repaired, past the planting limit too: holes filled and ground tilled, only sowing is held back (user choice). A dig pit made into a field is recorded, so it stays fenced, and a field or store area removed from an old pit is marked again: pits stay in use. |
| 491 | The surveyor's stick can mark an old dig pit as a pit field or a pit store, and sneaking in either mode makes the town forget it: the one way to take a pit out of use. |
| 492 | Fences round pits and fields are two high everywhere (user choice). Low ground along the line is made up with packed earth to the highest ground on it, and the gate's own column is left as it is, so there is a way through. |
| 493 | Where the bank under a fence line is three or more high, the way through is a crude door instead of a gate, with the bank and fence carried on over it (user choice). |
| 494 | Town-wide felling and gathering (decision 488) is taken out again: gatherers and woodcutters work as before it. Scouts instead record good sites for timber and gathering camps, to be built later (user choice). |
| 495 | Outside winter one gatherer and one woodcutter at a time go to a site a scout found and camp there: a lean-to of three hay blocks, a spare reed chest if the town has one, work round the site, sleep out, and home with a load (within 2.5 days). Guards and hunters later. |
| 496 | Ground is read as the top of whatever is heaped on it, so finished banks and walls are not sent to be filled again; and people laying keep a few blocks apart where there is room. |
| 497 | The ground each side of a fence door is cut or filled to the door's foot and cleared to two high, so the door can be walked through (user report). |
| 498 | Explorers and camp workers notice dangerous creatures at 24 blocks, step round them and mark them in the town's knowledge (not avoided on later trips; for hunters and guards to target, user choice). Townspeople run from more kinds, sooner, and a hurt explorer comes home. |
| 499 | At most three people lay paving, banks and fences at once. A townsperson standing in a one-block fill is set on top of it instead of stopping the work. |
| 500 | The town's windows are organised in tabs (user request): what is known (land, ores, camp sites, dangers), town info (town, people, history), ledger (food, goods, building), plan (needs, who does what), storage (areas, chests) and the menu (town, people, planning, testing). |
| 501 | Builders put up and take down scaffolding in batches (user report of walking back and forth): from one spot, everything within reach is done, each further block quicker, standing a few columns along so more is in reach. |
| 502 | A planned town stakes its own buildings (user choice): the longhouse, then the cellar, the food building once the cellar is dug, the storage shed, and huts while people have no home of their own. One site at a time, not while food is under 5 days, and not for 3 days after a player takes stakes up. The buttons still work. |
| 503 | A farm field that is an old dig pit gets one fence ring, the pit's, not a second one a block inside it (user report of a gate behind a gate); the extra pieces come down and go back to storage. |
| 504 | Newcomers arrive on their own (user request): about one and a half a year, at the end of a road by day, only with a free bed and food not short; one who is due waits for both. |
| 505 | Water is read from its own layer, so lake beds with plants in them are no longer walked or scouted (user report of a scout in deep water); someone already in deep water is moved to the nearest dry or shallow spot up to 32 blocks away. |
| 506 | What the town knows lists each kind under one heading, the kind with the nearest place first and its places nearest first (user request). |
| 507 | Each person gets a chest against the wall by their bed (user request): what they carry stays in it overnight and goes back in their bag in the morning, so there is no evening crowd at storage. It is theirs, not town storage. The town uses spare chests and weaves reed ones for it, after its own stores have room. |
| 508 | Nobody stops early for the evening if they have a bedside chest; the others stop half an hour before bed instead of an hour (user report of workers standing around). |
| 509 | Bedside chests may stand in the edge of the aisle, not only against a wall (user report: only the end bed got one), and one gatherer at a time cuts reeds for a wanted chest before other work. |
| 510 | An old pit that is neither used nor wanted for two days gets a lid of poor dirt level with the ground (user request); it is dug off again when stores run short or more field is needed, or a player re-marks it. A store with anything in it and a field with a crop stay open; in winter no field is wanted. |
| 511 | The town stakes no new house while one of its houses has nobody living in it (user request). The longhouse, being shared, does not count. |
| 512 | The hunter (user request): one in towns of six or more. Takes hares, wild birds, deer, goats, bighorn sheep and gazelle within 96 blocks, never the young, never on claimed land, and only where a male and a female remain. Wolves, bears, boar and moose are left alone until two can go together. Throws a flint spear (the hit is rolled; no spear is seen in flight), butchers the carcass, and roasts raw meat over sticks without a fire pit. No hunting with 45 days of food in store. |
| 513 | Marked wolves, hyenas and wild boar within 128 blocks are hunted by two together (user request): two hunters, or the hunter with a gatherer, woodcutter or farmer along. Neither closes in until they are side by side; hurt below 60% they break off and run. Three or more together are left alone, and bears, moose and monsters are not hunted. A mark with nothing there is cleared. |
| 514 | The hunter uses a crude bow and flint arrows where the town has them (range 20), else a spear (range 12), and hits at least three shots in four (user request). Wounded game is followed at a run, up to 200 blocks out, until four minutes pass without a hit. Three of the game's reed basket traps are set near hares and wild birds, baited with food the game says will tempt them; with no player near, the animals stand still, so a catch is rolled instead. |
| 515 | A potter (user request), one in towns of nine or more, keeps eight jugs and six storage vessels in stock from clay, sticks and dry grass. There is no kiln to be seen: the fuel is used up with the clay. |
| 516 | Diggers camp at clay the scouts have seen (user request) when the potter is short of it and no road work waits: surface clay only, dug from beside, so no pit is left to trap anyone. |
| 517 | Townspeople take a spare root each time they cut cattails or papyrus, up to 32 in store (user request): the game gives only one root per plant, so this is the town's own rule. |
| 518 | An old dig pit at least five a side can become a cattail bed (user request), one per town, once the town can carry water: farmers pour a source into each block of its floor inside a walkway, gatherers plant roots there, and the pit is a gathering area. |
| 519 | With two or more diggers, all but the first camp for clay even while road work waits (user request). |
| 520 | The town puts up a potter's workshop, after the storage shed, once it has a potter (user request). Pots are shaped there. |
| 521 | Pots are shaped raw and fired in the game's own pit kilns, at most two, dug beside the workshop (before it stands, near the middle of town) with solid ground round them and nothing that burns within three blocks, off lots and roads. The potter loads them with dry grass, sticks and firewood split from logs, lights them without a firestarter, and empties them. |
| 522 | The town plans everywhere, not only its houses (user request). Behind the lots, square to the main road, are rows of equal yards: fields on the longhouse's side, the potter's kiln yard and the dig pits on the other, woodland beyond. The town puts its own areas only in these yards, moving any not yet tilled or dug; the potter's workshop takes the lot nearest the kiln yard. |
| 523 | Streets go every way (user request): out of the square's other two sides, and forking off each arm of the main road as far out as there is room, with lots along them. A town already planned gets them round what stands, moving nothing. The yards of decision 522 keep off them. |
| 524 | The potter levels the ground for a kiln (user request): the three by three round it is cut down to the lowest of it, up to three blocks, so a slope no longer rules a spot out. |
| 525 | With no gathering area marked, gatherers work a ring 80 blocks round the town, nearest first, off the square, roads, buildings, fields, pits and stores; loose goods only up to 64 of a kind (user choice). What cannot be reached is left for a while, as in an area. |
| 526 | Seeds come three ways (user choice): wild crops are picked while under eight seeds of that kind are held; a gatherer camps at wild crops the scouts marked when the town is nearly out; and a newly founded town gets eight each of spelt, flax and turnip once it has a chest. |
| 527 | Flint turns up now and then in the diggers' work, and without flint tools are knapped from granite, andesite, basalt, chert, obsidian or peridotite (user choice). |
| 528 | A town with no chest lays sticks, stones and firewood in the square, and one with no cattails or papyrus near weaves a reed chest from sticks and dry grass (user choice). Later, as a long-term goal, scouts are to find cattails further off. |
| 529 | A new town starts with one reed chest holding its first seeds. Until the storage shed has a chest in it, whatever the game heaps on the ground (sticks, stones, firewood, planks, thatch, reed tops, bricks, resin and the like) is laid out in a patch of the square instead; food, seeds, tools, flint, dry grass and clay stay in chests (user choice). |
| 530 | A town made with the create command starts with five people, spawned where it was made (user choice); matches the planned world-generated camp. |
| 531 | Roads run down steep ground (user choice): the paving is cut and filled to a slope of a block a step, up to 8 blocks either way, through soil, sand, gravel and rock, and woodcutters fell the trees standing on it. Only a drop or rise past that stops a road. |
| 532 | A new town is put on the best ground within about 96 blocks of the person making it (user choice): flat, dry, soil, clear of other blocks. Its centre, square and first five people are there. |
| 533 | Woodcutters fell wild trees outside the planned town, out to 96 blocks; inside it only what stands on a building site, road, square or field (user choice). A new town favours open ground with trees within that reach. |
| 534 | Dev test: an unattended new-town run. `VINTAGETOWNS_DEVTEST=town` founds a town the way the create command does, on a throwaway server with no player, holds no land itself once it is founded, and logs what each person does, what is stored and what is built each minute. |
| 535 | A town keeps what it can use. Townspeople drop anything that is not food, a tool, or something recipes, building or sowing call for, and a full chest is cleared of plant litter, until a built storehouse has room to keep odds and ends for trade. Stores too full to take food make a new chest part of gathering food: one gatherer sees to it even when food comes first. |
| 536 | The unattended town test jumps over nights (21:00 to 5:15), as everyone is asleep; days run at the normal speed. |
| 537 | Sticks can be had with nothing in hand. While a town is short of them, gatherers break low branches (the game gives a stick for each) and pick up sticks lying round the town. One gatherer keeps after a chest while the stores are full, making nothing else meanwhile but the knife a woven chest needs. |
| 538 | A town short of food, sticks or room looks for supplies out to 256 blocks (SupplyReach in the config) and keeps that land loaded, going back to 80 half an hour after it is no longer short. The first axe, hoe, shovel and knife come before anything else is made: one gatherer's errand, whatever the day's work, and they fetch the sticks for it. |
| 539 | A town remembers what lies round it as notes on a flat map: for each chunk column, a spot and how much of each kind was seen. Land nobody has seen is loaded just long enough to note it. Far land is loaded again only for someone bound there or out on it, and the way to them. Short of food, sticks or room a town looks to 256 blocks; otherwise to 100 past its own edge. Anything further is for scouts, still to be built. |
| 540 | Later, not built yet: scouts write the same flat map notes for land past the town's search reach, so a town builds up a crude map of the country round it, which could be shown in a window. |
| 541 | While a building's floor, or walls it has no planks for, wait on earth and the town hasn't enough stored, the digger keeps digging and isn't pulled to help elsewhere unless the need is an emergency. |
| 542 | Townspeople walk round chests, baskets, storage vessels, trunks, crates, barrels and ground stacks, never over them. |
| 543 | A town orders ladders itself when its digging pit can go no deeper without them. |
| 544 | A town uses what the game lets stand in for the usual goods: tule thatch instead of hay for roofing (cut with a knife, so it grows back), brown sedge for dry grass, cattails or papyrus for torches, papyrus for bows and traps, any knappable rock for flint tools, and every wood the game makes fences, gates and planks of. A plant on a building's corner is cleared, not a reason to refuse the spot. Cob and mud brick walls are not used. |
| 545 | A plot that is too uneven as it lies can still be used when the rise is a mound of earth wholly inside it: the floor goes at the level of the ground round it and the builder takes the whole top off, up to 8 blocks. Only mounds a shovel can level: any rock in the part to be cut and the plot is passed over. It applies to layouts planned from now on. |
| 546 | While a building's roof or beds wait on grass, the idle builder and one gatherer cut dry grass and tule before other gathering, food apart. |
| 547 | A stall watcher: a complaint kept up by the same trade for four game hours, a refused building likewise, or a building that has not moved for a day is written in the town's history and the server log, and listed on a Stalled tab of the town window. |
| 548 | A town with no plot left for a hut, shed or workshop plans more: along the roads it has, and failing that along a new street off one of them. This also works for towns planned before. |
| 549 | When flat plots are short (fewer than eight, or a town has run out), plots on a slope are terraced: up to six blocks of rise, only soil cut, no more than sixty blocks filled. |
| 550 | Roads and streets carry on across water up to sixteen wide where there is dry road beyond. A log deck three wide is laid out from the bank a row at a time, once the town has logs, and nothing is staked on the far side until it is there. |
| 551 | While the town holds at least two days of food, its builder finishes a roof and beds even though building is otherwise on hold below five days, and cuts the grass for them instead of joining the food gathering. A builder out of grass goes and cuts a load whatever the food. Grass cut by others is taken to storage once there is enough for a few pieces. |
| 552 | Farmers sow by what a plot feeds: a crop giving under a fifth of the food of the best there are seeds for (flax, beside turnips) is not sown and does not count towards the plots the town needs. A gathering spot nobody can walk to is left for 45 minutes, not ten. |
| 553 | Each field keeps its last two rows in nine for other crops (flax), and the rest for food. Food is counted by food plots only (16 a person), other crops have their own quota (4 a person), and the town plans enough fields that the food ground alone feeds everyone (up to 8). Replaces the rule in 552 against sowing poor crops, which with carrot seeds about also kept rye, spelt and fennel out. |
| 554 | Flax fibre is kept in storage, though nothing is made from it yet, so the flax rows build up a stock for later. |
| 555 | A new town is given a granite quern, set down by its first chest, as it cannot make one before it has metal. Flour cannot be eaten, so grain is only ground when it is going to be baked. |
| 556 | The cook makes porridge: grain, and a vegetable and fruit when there are enough, in a clay pot on the town's own fire (the game's firepit and pot, so what comes out is the game's meal), with at most a serving a head in store as it goes off in days. In towns under eight the first farmer cooks. A new town starts with two fired pots; after that a potter makes them. |
| 557 | When the stores are full, a pot of porridge still goes in: the cook takes out a small stack of something that keeps and carries it until there is room. |
| 558 | Bread: a potter builds a clay oven of 70 clay once the town has a pot. With an oven, a quern, a jug and natural water the cook bakes in place of porridge, four loaves at a time: grinds at the quern, kneads at the water, heats the oven with six firewood and puts the dough in once the fire is down. Nothing is ground once there is a loaf a head. |
| 559 | Ripe wild crops are picked however many seeds are in store, as they are food; only young ones are left once there are seeds enough. |
| 560 | Food in a person's bag is eaten when they're hungry, and a day's worth goes to storage at once, whatever their work; the last two empty chest slots are kept for food; new towns get 32 turnip seeds; loose stone and flint are only stocked to 32; while there is under 3 days of food, wild food is gathered before anything else. |
| 561 | When none of the field yards behind the lots will do (water, trees or slope), fields go on any dry, clear ground close to the plan, level ground first, then ground with up to 3 blocks of rise; pits and woodland still keep to their yards. A town without fields cannot feed itself. |
| 562 | A new town's first chest holds a flint axe, hoe, shovel, knife and spear. When a tool is missing, its flint or knappable stone is gathered ahead of food, as its stick already was. Loose stones and sticks on a field are picked up. |
| 563 | For the long test, the log records where food came from and went (harvest, each kind of foraging, traps, butchering, pots, oven; eaten and stored), and once a game day what is in the fields, what food is held and where, how hungry people are and the temperature. |
| 564 | People eat what will spoil soonest: a cooked meal first, then ready food by how long it has left, and grain or raw meat only when nothing else is there or it has under a day left, as those can still be cooked. What is held back grows with the recipes the cook learns (stews, soups, pies and the rest). |
| 565 | A thing lying low on solid ground (a loose boulder, a skin of snow) is walked over by the pathfinder, not counted as a step a block high. |
| 566 | A new town's first container is a storage vessel (12 slots, and grain and vegetables keep better in it) rather than a reed chest: the reed chest's 8 slots could not hold the pots, tools and seeds, and what did not fit was lost. |
| 567 | A digging area falls back like a field does (decision 561): with no planned yard fit for it, it goes on dry, clear ground by the plan. Without one a town has no soil, so no floor is ever laid and nothing gets built. |
| 568 | Hunters take every animal one person can bring down: raccoons, foxes and mouflon join hares, chickens, deer, goats, bighorns and gazelles. The pair rule stays (a male and a female of each kind are left about), and dangers are still for two hunters or left alone. |
| 569 | Test aid for runs: hunters added by the run's give file are on trial. They do hunting work only, never help elsewhere, need no food, and the planner and the food figures do not count them, so a town with them differs only by what they bring in. They still take bait and arrows from storage. |
| 570 | While a town has under 5 days of food, its only farmer is not pulled off the fields for other urgent work. |
| 571 | Town traps cheat. Once a game day each baited trap has an even chance of being found holding a hare, with no animal needed nearby and whether or not a player is around. Traps are set anywhere suitable 24 to 72 blocks out and are baited again without looking for game. The hunter still has to take the trap and bait out and fetch the catch. |
| 572 | Hunters leave town for game. With none in sight they walk out in legs to a ground 128 to 224 blocks off, each hunter on a different side, turning further round when one has nothing, and take game up to 320 from the centre. Out there they hunt on until the bag is full or it is 15:00, then walk home. The town keeps the land they are on loaded. |
| 573 | Where a hunter reaches a ground with nothing to take, they try their luck once a day: 6 times in 10 they come by 2 to 8 raw meat in one go, otherwise nothing that day. The game often has no animals on land nobody has been near. It is carried home like any catch. |
| 574 | A new town arrives with food that keeps: 64 cured meat and 64 spelt grain, about a week for its five founders, so it can start building straight away instead of waiting days on gathering. |
| 575 | A town keeps only so much bulk material: 64 stone of all kinds, 48 flint, 64 sticks, 128 logs, 128 packed earth, 64 each of cattail tops, papyrus tops, dry grass and flax fibre, and 32 tree seeds. Past that nothing more is picked up, felling stops except where it is building, and the excess is cleared out of chests that are nearly full. A storehouse with room lifts all of it. |
| 576 | A crafter makes the town's tools, baskets, chests and, ahead of the builder, the staked building's doors, roofing, beds and wall blocks. Towns of seven or more give someone the job. While a crafter is at work gatherers leave the making to them; without one, gatherers and builders do it as before. With nothing to make the crafter helps elsewhere. |
| 577 | A miner, given in towns of eight or more, works the town's mine with a pick: a cutting one block wide that steps down to copper ore the town knows of, then runs level, with side tunnels once it is eight down. It is left when worked out, or at water, a hollow, loose ground overhead or anything built. Without a pick or ore the miner picks up loose copper from the land, which is what the first pick is made from. No timber props: a one-wide tunnel stays within what the game's rock holds by itself. |
| 578 | A smith, given in towns of ten or more, does the game's copper work: burns firewood to charcoal in the game's own charcoal pit (two piles of firewood below ground, the pit built on them like a firepit with dry grass and four firewood, sealed with soil and filled in again after), melts twenty nuggets in a crucible over it, casts in a fired mould and hafts the head with a stick. One copper pick first, then a hammer (to crush mined ore), axe, shovel and hoe. The potter shapes and fires the crucible and moulds. |
| 579 | A tailor, given in towns of twelve or more, clothes the town: twine and linen from the farm's flax, and leather from the hunters' hides, tanned with bark and a knife without the game's barrels. Coats of two leather or two linen and a twine are fitted to the person and show on them. In winter work goes a tenth slower for anyone without one. |
| 580 | Torches the town stands never burn out. They are the town's own block, burning as a torch in a holder does, with nothing re-lit on a timer, and break into an ordinary lit torch, so they cannot be farmed for endless ones. Removing the mod removes them from the world. |
| 581 | The town square is levelled once to the town's height, hollows filled with packed dirt and humps cut, since chests, fires and ovens wait there until there are buildings for them. Only natural ground: water and anything built is left. Storage nobody can find a way to is passed over for a few minutes. |
| 582 | A town's miners take one ore block in four and leave the rest in the ground for others, and each block taken gives three or four times its usual ore. Which blocks is settled by where they are. Ore standing in the tunnel itself has to come out to get past, and gives the usual amount. |
| 583 | Replaces how 582 picks the town's share: the town traces each copper vein the first time it meets it, every ore block joined to it, and takes a quarter of that count, rounded down. A vein of under four blocks is left whole. Ore dug to get the tunnel through counts toward the share, and once the share is had it still comes out but gives only the usual amount. |
| 584 | Miners no longer drive side tunnels at ore they cannot see. Off the bottom of the mine they drive blind tunnels of 3 to 8 blocks, any way, leaving rock between them, so plenty end in nothing. Ore is taken where it comes to light in a wall, and followed one block further back. Side tunnels start from a mine 4 deep instead of 8. |
| 585 | A town with a miner marks out a quarry near home, 10 by 10, or 20 by 20 from 16 people, on open level ground with rock close under the soil. Miners work it when there is no ore to get, a layer at a time, with a stair left along one side. Rock comes out as loose stones while the town has under 32, and as whole blocks after that, up to 128. Ore met there falls under 583, and what is past the share is left standing. It is fenced like any pit. |
| 586 | Prospectors find ore in the rock down to 80 blocks, and at each stop also take the reading a prospecting pick’s density search would give, noted with the rock there. Ore too deep for a straight cutting is mined by stairs winding down a small square. Ores the town cannot use yet are noted for later. No prospecting pick is needed: the town cannot make one. |
| 587 | Replaces 584: what was wanted was mines that look dug by people, not miners who cannot tell where ore is. Side tunnels head for ore again, and among them go up to four dead ends of 3 to 8 blocks that lead nowhere in particular. |
| 588 | Prospectors and miners look for ore all the way to the bottom of the world, passing over any 32 block cube the game lists as holding none. A miner takes ore within a straight cutting's reach anywhere the town knows of before winding down to anything deeper. Dead ends (587) break off at any depth, on the stairs as well as at the bottom, and deeper mines have more. With no player within 128 blocks the rock of a dead end is dug five times as fast. |
| 589 | Replaces the winding stair of 586: a straight cutting serves to 24 deep, and past that the town sinks a ladder shaft one block wide, with a short level at its foot. A rung is only dug with a ladder in hand, from the town's stick ladders, and every fifth has a torch niche beside it. Dead ends break off the shaft like anywhere else. |
| 590 | Someone who flees an animal or monster keeps their next walks, for ten minutes, 20 blocks clear of where it was, or as clear as where they are standing allows; with no way round they go by it. Without this they walked back into it and fled again without end. |
| 591 | Someone who starts a task and fails the same way eight times inside ten minutes, or cannot walk to the same place that often, is named once in the log and the town's history with where they are and what stopped them. |
| 592 | Someone who cannot walk home on two looks half a minute apart is got out: first by a stair dug through natural ground (rock only with a pick), then by one built from the earth and stone they carry, then set on the nearest ground open to the sky that leads home, and last sent to the town square, which is logged as a warning. Stuck again within a quarter of an hour, they are sent straight home. The search goes only level or up, never digs what someone built or beside water, and proves nothing where land is not loaded. |
| 593 | Everything dug out is kept, in place of leaving what the town had no use for. A town with a miner or digger sets aside a yard near home: loose stone and ore lie in ground stacks there, with room for crates beside them. Whole blocks (earth, gravel, sand, rock) are kept in the chests; none is set down in the world. |
| 594 | Once a town has a saw, a kind of dug block with 32 or more in the chests gets a crate (the game's recipe: sixteen planks of one wood), set in a spoil yard. A crate takes one kind; deliveries go to it first, and what is in the chests is carried into it. A yard with no crate place left gets another, up to four. |
| 595 | Which clay things the potter is to make, chosen by the player. To be built: bowls; crocks, filled and sealed with fat that hunters bring in the way they bring meat; watering cans for the farmers; the prospecting pick mould, a pick then being needed for deep readings; oil lamps in homes; falx blade and lamellae moulds, without waiting for guards; sling bullets. Metal: the ingot mould first, so ingots are cast before there is an anvil; the anvil mould only once the town has its other moulded tools, anvils being dear; work on the anvil, the saw among it, once one stands. Later, as upgrades: shingles, tiles, bricks, flowerpots and planters. Much later: the helve hammer. |
| 596 | Diggers dig clay near the town: while there is a potter and fewer than 96 clay in store, surface clay within 112 blocks, outside everything planned or built, is taken a block at a time, and only where it stands no lower than the ground round it, so no hole is more than a step deep. A scout's clay camp is for when there is none near. |
| 597 | Which metal things the town is to make, chosen by the player. On the anvil, once it stands: the saw first; nails and strips; knives and scythes; shears, chisels and wrenches; cleavers, tongs and crowbars; copper spearheads and arrowheads for the hunters; armour and shields, worn by explorers, hunters and later guards; lanterns; metal doors and padlocks. Padlocks must not shut the town's own founder out of its chests. Bronze once the town has found what it takes; iron and steel much later. |
| 598 | The potter also shapes bowls (one a person), crocks (6), watering cans (2) and clay lamps (6), and the moulds the smith casts from: ingot, prospecting pick, falx, armour plate and anvil. After the tools the smith casts a prospecting pick, then ingots (4 before an anvil, 10 after), then the anvil from nine ingots' worth of metal, then falx blades and armour plates. Bullets are left out: the game has the bullet mould switched off and only makes lead shot. |
| 599 | The new clay goods are used. A farmer fills a watering can at the town's water when there is none by the field. Hunters bring fat home with meat, traps included. The cook renders fat when under 8 pieces are rendered, and with 40 grain in store puts porridge up in the town's crocks, sealed with fat; crocks are eaten after food that would spoil. Each person takes a bowl of their own, which lifts their spirits a little. Gatherers stand a fat-filled clay lamp in each home. A prospector takes a prospecting pick if the town has one, and only reads for deep ores with it. |
| 600 | Once cast, the copper anvil is set down by the forge and worked by hand: an ingot and a piece of charcoal a time (two ingots for chain, plate and scales). In order: saw, a spear for each hunter, arrowheads where there are bows, knife, scythe, shears, chisel, wrench, cleaver, tongs, crowbar, nails, then helmet metal from a full stock of ingots. Heads are put on sticks as cast ones are. Lanterns are not made: they need beeswax and clear quartz. |
| 601 | Hunters, scouts and prospectors put on copper armour from the stores: lamellar (cast plates on pelts, hides oiled with rendered fat curing into them), then chain, plate or scale helmets. It cannot be shown on them; it takes a share off what attacks do (body a quarter, head and legs a tenth, plate and scale a third more). Metal doors (iron), shields and padlocks (bronze) wait for those metals. |
| 602 | Clay is taken as ore is: the town traces each deposit, takes a quarter of its blocks and leaves the rest in the ground, and each block it takes gives 3 or 4 times the clay. It holds at home and at outpost camps; with the near deposits used up, scouts' clay sites are wanted again. |
| 603 | Leather is tanned the game's way, in three of the game's barrels, in place of the knife-and-log shortcut: lime or borax water, scraping, weak tannin, strong tannin, about ten game days a batch. The tailor runs it. It needs planks (so a metal saw), a bucket or four jugs, lime from limestone, chalk, marble or shells (or borax), and oak or acacia logs. |
| 604 | Scouts look for everything the town can use that may not lie at home, and this holds for whatever is added later: for tanning they note oak and acacia, loose limestone, chalk and marble, seashells and borax (and tule, for thatch). When the town has hides but no bark or nothing to soak them in, a woodcutter or gatherer makes a camp trip to the nearest of those finds. |
| 605 | Buildings are not held up by where the goods are: when no chest or pile has what the building lacks, the builder takes it from whoever is carrying it (never their tools). A stop for tall grass cuts the whole patch round it, not one tuft. And a roof waiting on grass, with no knife the builder can get at, has one made first. |
| 606 | A new town starts with four storage vessels rather than one. The first holds its pots, tools, seeds and food as before, and the other three are empty, so soil and gathered goods have somewhere to go before the town can weave or fire more. Towns already founded are not given any. |
| 607 | A new town looks over the land 500 blocks round it once, as it is founded, and starts knowing where things are: what grows and lies there goes into its supply notes, and the nearest six places of each kind a scout would report (clay, reeds, resin, ore traces, what tanning takes, camp sites) into what it knows. Each column is loaded just long enough to note it, and the progress is saved. The distance is a setting; 0 turns it off. |
| 608 | Guards (decisions 112 and 199). A town of about eight keeps one, and one more for every six after. A guard takes up the best blade in storage (a spear is made if there is none), wears the town's armour, walks a round of the square, buildings, chests and pits, meets dangerous creatures that come into the town, and by day goes after dangers marked within 128 blocks. One guard takes a lone creature, two take three; a bear or moose counts as two. With more than they can take they keep clear. With two or more they take turns on watch at night; a lone guard sleeps and is woken by an intruder. With guards in the town, hunters leave marked dangers to them. |
| 609 | People are badly hurt first, and die only if not helped in time. At no health a townsperson goes down where they are, with two game hours; a creature still at them shortens it. One townsperson goes for each, once nothing dangerous is beside them or a guard is covering, carries them to their bed and bandages them (no bandage item is needed). A player can carry someone with an empty hand, or bandage them with a bandage or poultice. Once tended they stay abed three days, getting up to eat. |
| 610 | Danger is built last: storm damage, walls, camps, raids and the rest of DANGER.md wait until the other planned features are done. Guards and going down (608, 609) are already in. |
| 611 | Bronze and the other ores. Miners take tin, bismuth, zinc, gold, silver and lead as they do copper, going after what makes a bronze once the town has seen it, and camping for loose pieces of it when it lies too far to mine. The smith melts the three bronzes in the game's crucible, casts the tools and falx again in bronze and works bronze at the anvil; better tools in store are passed to whoever carries a lesser one. Shears go with the woodcutter for more sticks and seeds, a chisel lets a town replace a lost quern, and the anvil needs tongs, wooden ones at first. Wrenches and crowbars are no longer made. Iron, bronze armour and padlocks are not done. |
| 612 | Copper is kept while there is room, to be sold once towns trade: miners go on picking up loose copper past what the smith needs. They do not camp far off for copper they have plenty of. |
| 613 | The town keeps bees. Once a scout or the first survey has seen a wild hive, it picks level ground clear of the plan, by the most flowers. A farmer (or gatherer) takes an empty skep to the wild hive and brings it back holding a colony, which a player cannot do by hand but the town does as its shortcut. Empty skeps go beside it, flowers are dug up and planted until there are ten about, and the game's own bees fill the empty ones. A ripe skep is harvested only while another full one is left standing. Honeycomb is stored; nothing is made from it yet. |
| 614 | Lanterns and honey: porridge is honeyed by squeezing a comb a serving into the pot, which leaves the beeswax; 3 beeswax and flax make a candle; a candle, a copper plate, 8 nails and strips and 4 clear quartz make a lantern; the smith keeps nails and a plate for it, miners dig quartz while one is wanted, and each home gets one in a free corner besides its lamp |
| 615 | Work buildings (BUILDER.md section 2b). The food building also holds the kitchen. New: a farmhouse (4 beds, a bee and flower plot beside it), a miners' hut by the quarry (4 beds), a guardhouse (6 beds, weapons and armour), a craft workshop shared by crafters and tailors, a smithy with a covered firing yard, and a lumberyard with the charcoal pit. Each stands beside its work on a plot of its own size; every town builds all of them in a fixed order, filled job or not; towns already planned keep what they have and add these in free land | User request and choices (2027-01-01) | |
| 616 | | 616 | Once the craft workshop stands, crafters and the tailor do their making inside it, each at their own place down the middle of the room, and the three tanning barrels stand along its walls. A barrel already outdoors is carried in once it is empty and unsealed. With no workshop, or one that cannot be walked to, they work where they are. | |
| 617 | | 617 | The kitchen in the food building and the craft workshop each get a water source sunk into the floor. Once the roof is on, the farmer carries water to it in a bucket or four jugs, as to a field, and the cook kneads dough and the tailor fills barrels from it. A food building no bigger than its cellar has none. | |
| 618 | | 618 | A town prepares ground for its cellar. It takes a planned lot that will do as it lies; failing that, one to be levelled (up to 5 blocks uneven) and cleared of trees; failing that, free ground outside the planned lots that a road can be walked to. Every choice leaves room for the food building over it. Diggers fell the trees and take off the higher ground before digging. Water, rock or sand where the room goes, or somebody's building work, still rules a patch out. | |
| 619 | | 619 | A new town starts with its longhouse already standing. As soon as its land is loaded the ground is made ready and the house put up, at no cost; whatever cannot be placed stays staked for the builders. Towns founded before this are not changed. | |
| 620 | | 620 | A town with no patch of soil for its cellar cuts it into rock. It needs no pickaxe for this, so a town on rocky ground is not left without a cellar until it has metal. Soil is still preferred, and the stone dug out is kept. | |
| 621 | | 621 | A new town takes over none of the chests already standing round it, since one of them may be a chest nobody can walk to. It uses the ones it sets down itself; you can still hand it a chest or a house with the deed. Towns founded before this keep what they have. | |
| 622 | | 622 | **Bags** (decision 413 built): whoever stands at a chest with a better bag in it wears it, gatherers and builders first. The town weaves hand baskets from spare reeds, only after its chests are seen to; linen sacks and leather backpacks are to follow. | |
| 623 | | 623 | **Animal pens** (user choice): chickens, sheep, goats and pigs. Townspeople catch wild ones and lead them home; if none can be found, a daily chance brings a young one in, once the pen is ready for it. A breeding herd is kept, extras butchered, eggs and milk collected. Pens go in a used-up digger pit, dug larger with a stable and pens inside and at least 4 deep so nothing climbs out; with no pit, a planned yard. Built. My picks: a yard is claimed after 8 days where no pit is 4 deep and there is a farmer; the herd eats hay, then grain; eggs go to storage and milk is drunk by the hungriest, with nobody walking to the pen; 5 chickens and 3 each of sheep, goats and pigs at most. | |
| 624 | | 624 | **Trading** (user choice): players first, at a market stall in the square (later each job site may also trade, take requests and more). The town sells what it has above a reserve and buys what it is short of, for rusty gears, scarce goods costing more. Built. My picks: the stall stands near a corner of the square; a town starts with 10 gears; no food is sold under 10 days of food; selling takes a lot from the held stack. | |
| 625 | | 625 | **Favourite foods** (user choice): each townsperson likes a few particular ingredients. Each one in a food gives a small extra, and they add up when a dish holds several. Built: three each from what a town can come by, 15% more for each, and the cook puts liked extras in first. | |
| 626 | | 626 | **Scouts' map window** (user choice): a drawn grid round the town with coloured spots for what was seen, and a list beside it. Built: opened from the town menu or /vt town map. | |
| 627 | | 627 | **Cellars** (user choice): each house gets a small one (about 3 by 3, a chest each) when builders have nothing else to do; work buildings follow once every house has one. The longhouse gets a great cellar under the square, deeper, into the stone, under everything, reached by stairs 2 wide from a hallway with doors below the longhouse, taking as little bed space as can be. It shelters people and holds rare, little used and sentimental goods. Only the first food cellar is dug into rock without a pickaxe (decision 620). Built. My picks: the great room is 9 by 9 and 3 high, its floor 7 below the longhouse floor; the stairs take rows 6 and 7 of the longhouse, clear of the beds, open for two blocks; 8 containers, which the town fills with what it has no use for instead of dropping it; house cellars get 4 containers. | |
| 628 | | 628 | **Shingles, tiles and bricks** (user choice): roofs first, then walls; new buildings use them and old ones are upgraded slowly. Roofs built; walls not yet. My picks: the potter fires shingles, a crafter makes roof pieces, and thatch is swapped for tile one piece a minute with nobody climbing; new buildings go up in thatch and are swapped the same way. Brick walls need mortar, which the town cannot make yet. | |
| 629 | | 629 | **Camps, first version** (user choice): after the features above. Peaceful camps only, placed when a town is founded, 600 to 4500 blocks away, about 3 towns in 10 having none. No raids, and nobody moves from a camp into a town yet. Built: set up when the land is first loaded, two outcasts who only stand about, a basket of gathered goods; a scout or prospector who comes within 64 notes it on the map. | |
| 630 | | 630 | **Sorted storage shed** (decision 417 built, without tool racks yet): each chest in the shed takes one kind of goods (seeds, food, metal, building, fuel, cloth, clay, tools). A kind goes to its own chest first, then an empty one, then anywhere. A word of those on a labelled chest overrides the town's choice, and tidying moves strays home. | |
| 631 | **Stone walls** (user choice): where a town has no planks and no soil for rammed earth, builders make cobblestone the game's way (8 loose stones and 1 clay make 2) and wall with that. No pickaxe needed, so no starter one is given. | | |
| 632 | **Brick walls**: once the roofs are off thatch, and with a potter, plank, earth and cobble walls give way to brickwork, a block a minute. Raw bricks are shaped and kiln-fired by the potter; lime is ground at the quern from limestone, chalk, marble or shells, burnt to quicklime with firewood, and mixed with sand into mortar (the barrel steps are skipped, the quantities kept). Gatherers camp where scouts saw lime stone, shells or sand when there is none. | My pick on the skipped barrel steps. | |
| 633 | **Raised plots on rocky ground** (user choice): where there is no ground for a field, up to three 5x5 plots are planned on near-level rock, and diggers carry scattered patches of soil to them (no pit more than a step deep). Walls are then stone, and the road waits for the soil. A town is not founded where there are under 150 blocks of soil ground within 80. | | |
| 634 | **Better bags** (user choice): once everyone has a coat, a town with leather to spare makes leather backpacks (8 leather, 6 slots) and one with flax to spare linen sacks (twine and linen, 5 slots), one at a time, for whoever has the fewest slots. Old baskets go back to store. | | |
| 635 | **Tool racks** (user choice, completes 417): the town makes racks from 6 sticks and hangs them on end walls: two in the storage shed, two in the longhouse, one in each work building. A work building hangs its own tools, the shed whatever is in its chests, the longhouse what belongs to no building. Tools are taken from racks as from chests. | Which tools the longhouse takes is my pick. |
| 636 | **Stone tools replaced by metal** (user choice): a stone tool is thrown out when its holder takes up a metal one of the same kind, and stored stone spares go while a metal spare of the kind is in store. Copper counts, not only bronze. No flint spare is made beside a metal one. A stone tool with no metal to replace it is kept. | | |
| 637 | **Tool numbers follow the users** (user choice): the smith still makes one of each first, then cast pickaxes, hammers, axes, shovels and hoes, and forged knives and shears, up to the number of people who use that kind (their job, or holding one now if more). Saw, chisel, cleaver, tongs and scythe stay at one. | | |
| 638 | **Well in the square** (user choice, extends 304): every town puts a roofed stone well near the middle of its square, free, with water as if dug to it. It is where water is drawn for fields, kitchen and tanning. Wells at road junctions are not built. | | |
| 639 | **Server settings** (user choice): ModConfig/vintagetowns.json gains Founders, MaxTownPopulation, CentralWell, OutcastCamps, Families and ChildGrowsUpInYears. | Which settings is my pick. | |
| 640 | **Families** (user choice): couples pair up, share a family name and have a house reserved to them; children use the game's child model; they grow up in one game year, a season while testing, by setting (replaces the two years of decisions 77 and 256); they play, then help; newcomers still arrive. Any two adults may pair and every couple can have a child; everyone has a family name from the start; grown children move out; old age comes later. Plan in FAMILIES.md. | | |
| 641 | **Family houses**: a couple takes a hut nobody owns, or the town builds one for them; nobody else is given a bed in it, and the one left keeps it. A hut with lodgers is handed over only if they have beds to go to. Single people still move out of the longhouse into huts as before (decision 435). | My pick on the details. | |
| 642 | **Children** (docs/FAMILIES.md step 3): a couple with their own hut up, a bed free, 5 days of food stored and nobody going short has a child now and then (15% a day, a setting). The child uses the game's child model, eats half, sleeps at home, and does no work. The next waits until this one is half grown. | Numbers are my pick. | |
| 643 | **Growing up** (docs/FAMILIES.md step 5, built before childhood by user choice): at grown-up age a child becomes an adult with the same name and family, takes a job the town wants, a parent's craft if that is among them, and moves out once there is a bed to go to. | Moving out only when there is a bed is my pick. | |
| 644 | **Stone walls without clay:** a town with no clay stored and none to dig near home builds its cobblestone walls from stones alone, eight to two blocks. A server setting (`FreeMortar`, on) turns it off. | User's choice. | |
| 645 | **Founding on ground that will do:** a new town needs a longhouse site and six building lots, somewhere to farm and somewhere to dig. Where the place asked for will not do, the mod looks over land further out, nearest first, and founds the town at the first spot that has all of it (server setting `FoundingSearch`, 576 blocks, 0 turns it off). If none is found it falls back to the best spot near where asked. | User choice; the distance is my pick. | |
| 646 | **Snow is not ground:** when the town reads the land, snow layers, full snow blocks and snow-covered grass are looked through to what lies under them. Before, a snowfall turned good soil into ground with nowhere to farm or dig. | Found on seed 314159. | |
| 647 | **Rocky pits:** a planned pit is reused as a store, field or pen only if the town dug a fair amount out of it. A small pit on bare rock, where the low ground looked dug, is given up instead and not picked again. | Found on seed 424242. | |
| 648 | **Childhood:** small children play, running and skipping near home or on the square, to each other, with a game at the other end. From half way to grown they also help from 8 to 15: sticks, stones and wild food from within 40 blocks of the square taken to storage, and goods carried to the building pile or from chests into the storage areas, at a little over half an adult's speed and with no tools. | | |
| 649 | **Ledges:** falls of two blocks or more are counted by place. At the third, the town hangs ladders from its stores on the face they fell from, once per place; with too few ladders stored it orders some and waits for the next fall. | | |
| 650 | **Road hold-up:** a road cell stays the worker's while they walk to it. One that somebody else has done meanwhile, or that takes more earth than they carry, is passed over and is no longer reported as road that could not be laid. | Most of 52 such reports in a long test were on cells already paved. | |
| 651 | **Field chores:** half grown children also pick ripe crops and weed plots within reach of the square, during their working hours, before looking for things to gather. | | |
| 652 | **Junction wells:** where a side street meets a road, once the road there is paved, the town puts a further free well beside it, off the paving and clear of lots, one at a time and at least 24 blocks from any other well. Server setting `JunctionWells`, on. | | |
| 653 | **Stews, soup and jam:** the cook makes meat stew while there is raw meat, and otherwise porridge, vegetable stew and soup by turns. Soup wants a jug and water. With empty crocks, rendered fat, fruit and honeycomb, jam is cooked and put up. | Only vegetables the game accepts go in a stew or soup. | |
| 654 | **Pies:** once a day, with the oven hot, dough waiting and eight of one fruit (or raw meat) in store, the cook makes up a pie of the game's own kind and bakes it. A baked pie is eaten a slice at a time and counts as food in store. | | |
| 655 | **Towns in new worlds:** a new world gets a town near spawn, founded with nobody needed near. Server settings `SpawnTown` (on), `ScatteredTowns` (0, up to 12) and `ScatterDistance` (1500) add more, scattered round spawn; one whose land will not feed a town is tried further out, up to three times. A world already played in is left as it is. | Test runs found their own town and skip this. | |
| 656 | **Towns apart:** the towns of a new world stand at least `TownSpacing` blocks apart (2,500); the scattered ones spiral out from spawn, and the search never settles one nearer. Each town knows the name and place of every other, listed under Towns in what the town knows. | For trading later. The default world now has 8 scattered towns. | |
| 657 | **Built-up towns:** further from spawn, more of a new world's scattered towns start partly built (8 people, three buildings) or fully built (12 people, every building), with roads laid and chests stocked. Server settings `BuiltTownChance` (0.9, 0 for none) and `BuiltTownDistance` (8,000). The cellar and food building are left to the town. | The stages are rough; what each holds is to be defined later. | |
| 658 | **Put-out cooking fire:** a fire with wood on it that is not going to light itself again counts as stalled, so the cook relights it; after giving up on one they wait five minutes before putting another pot on. What is in an unfinished pot is taken out before the pot, or the game drops it. A fire, oven or quern still outdoors is brought into the kitchen whenever it stands empty, not only once. | Rain on an outdoor fire left a pot unfinished for good. | |
| 659 | | 659 | A cooking fire out of doors is covered: a fence post two high on each of two opposite sides and a log beam across them, the other two sides left open. It costs four logs from the stores, and comes down again when the fire is moved into the kitchen. | |
| 660 | | 660 | A pot is given firewood to suit its size: the game cooks ten seconds an item, so a five serving stew wants eight pieces, not four. Wood left on the fire from the last pot is topped up, and a relit fire gets all the pot still needs. The oven takes its full six and a kiln the game's own measure already; a forge put out with charcoal on it is lit again. | |
| 661 | | 661 | **[Jess]** A town sleeps when no player is near, beyond a distance set on the server; towns nearby run for real. | |
| 662 | | 662 | **[Jess]** A sleeping town follows every job step by step, with the same recipes and materials as when it is awake. Its goods are counted by their game codes with a running account, and the chests are made to match when it wakes. | |
| 663 | | 663 | A town with no player within a set distance (600 blocks, 0 for never) falls asleep after a minute: what people carry is put away, its stores, fields, trees and orders are noted and its land let go. It is lived through a day at a time, and when someone comes near the chests, crops and trees are made to match. A town still being founded or built up stays awake, and a building site waits. | |
| 664 | | 664 | Short drops and steps do no harm to townspeople, and nothing is gathered within 24 blocks of a beast seen in the last two days. | |
| 665 | | 665 | A sleeping town gathers and hunts: gatherers work the bushes, mushrooms, wild crops and loose stones noted as it fell asleep (10 spots a day each, food first, nothing growing in winter); hunters have the same daily chance of meat and trap catches as awake, and cook what the pot does not take. On waking what was taken is gone from the land. | |
| 666 | | 666 | A sleeping town digs and mines: the blocks its diggers and miners would take next are listed as it falls asleep (clay while short, the pits a layer at a time, the mine as laid out), and they work down the list with their shovels and picks, 50 and 40 blocks a day. The quarry follows the mine, until rock and stone are full. Deeper needs ladders, and torches are stood, from stores. Side tunnels are laid out as it falls asleep; no new mine is begun. | |
| 667 | | 667 | A sleeping town builds: what is still to go into the staked building (floor, walls, doors, roof, beds) is listed as it falls asleep, and each builder puts up 100 pieces a day with the materials in store, made by the awake recipes. Gatherers with a blade cut grass and tule for the thatch. No new building is staked asleep, and one with trees on it waits. | |
| 668 | A sleeping town digs its cellars: what is left of them (digging, ladders, hatch, containers, doors) is listed as it falls asleep, and the diggers do that before their pits, out of the same day's work and with the stores' materials. One with a tree on it waits; no new cellar is chosen asleep. |
| 669 | A sleeping town's trades go on: the potter shapes clay and fires its kilns, the smith burns charcoal, crushes ore, casts and works the anvil (12 shapings, 2 casts and 2 anvil pieces a person a day), the tailor makes coats and works the tanning barrels with their soaking times, and the beekeeper takes honey from every skep but one, 14 days apart. Nothing new is built for them asleep: no new kiln, forge, barrel or apiary. The daily figures and the 14 days are set by eye. |
| 670 | A sleeping town stakes its own buildings: once its builders have nothing left listed, its land is loaded for a while, what has been done is set out, and the next building is staked by the awake rules. Trees on a site are felled first. Not tried again for a week when there is nothing to stake. |
| 671 | A sleeping town's diggers pave, clear and bridge the road cells still wanted, after the cellar and before the pits. Walls, fences, ladders and covering over pits wait for the town to wake. |
| 672 | A sleeping town's scouts and prospectors go out every three days, as far as food for three takes them, and the land along the way is loaded a column at a time to note what is there. Dangers are not marked asleep. |
| 673 | While its town sleeps, couples have children, children grow up and newcomers join by the awake rules. Nobody leaves or dies asleep, but see 674. User choice (2027-01-02) |
| 674 | A town no player has joined can fall while asleep: when its food runs out people leave, it is abandoned, and its buildings stay as ruins. User choice (2027-01-02) |
| 675 | Simulated pasts are the design's version: about 20 years of days run before a town is first found, out of which come founders, deaths, failed towns and ruins. User choice (2027-01-02) |
| 676 | 0.2 takes in all of: comparing asleep with awake work, decline with ruins and resettling, many towns living at once with a load test, and simulated pasts. User choice (2027-01-02) |
| 677 | A town starts living day by day only once a player has first come near it. User choice (2027-01-02) |
| 678 | A fallen town is lived in again by itself: after a season or more, settlers may move into the ruins and repair them. User choice (2027-01-02) |
| 679 | Towns have graveyards with a named marker for each death. A town elects a leader who writes its history books year by year; not all of it is true, and some books have nothing to do with the town. Partly and fully built towns start with a bookshelf. To be expanded later. User choice (2027-01-02) |
| 680 | A fallen town looks worn and broken: roofs part gone, some walls missing, doors off, fields run wild, a little left in the chests. User choice (2027-01-02) |
| 681 | A town elects its leader every game year; the same person may win again. The leader writes that year's history book. User choice (2027-01-02) |
| 682 | A player cannot take a town's history books, but can get a copy to keep. User choice (2027-01-02) |
| 683 | When a sleeping town runs out of food, each person decides for themselves whether to leave, so families can split. This replaces the earlier rule that a household leaves together. User choice (2027-01-02) |
| 684 | The people who move into a ruined town are mostly strangers, now and then someone who lived there before. User choice (2027-01-02) |
| 685 | Some townspeople never leave: they stay and starve it out, so a town can still pull through with luck. When food is short it goes first to those who mean to stay, ties broken by age and job. User choice (2027-01-02) |
| 686 | About one townsperson in four never leaves. They can die of hunger in a sleeping town: the risk starts after about two weeks unfed, and the dead get a grave. User choice (2027-01-02) |
| 687 | Those who leave a hungry town join the nearest living town with a free bed and food, if one is close enough. Otherwise they are where bandit and traveller camps come from. User choice (2027-01-02) |
| 688 | Each person who leaves takes about three days of food, if there is any, and their own bed chest. User choice (2027-01-02) |
| 689 | A fallen town stands empty for at least a year or two before settlers move in, and not every ruin is ever resettled. User choice (2027-01-02) |
| 690 | Settlers bring a newly founded town's food and tools, on top of what is left in the chests. User choice (2027-01-02) |
| 691 | A ruin keeps getting worse each year it stands empty: more roof and wall falls, trees and grass take over. User choice (2027-01-02) |
| 692 | Until 0.4 adds danger, camps fed by people with no town to go to are harmless; some are marked as rough folk. User choice (2027-01-02) |
| 693 | A town's simulated past is longer further from spawn: 1 to 5 years near it, up to 20 far off. User choice (2027-01-02) |
| 694 | In those years towns can suffer hunger and hard winters, fires and storms, and sickness, and have newcomers, couples and children. User choice (2027-01-02) |
| 695 | How often a town found is already a ruin comes out of the simulation, tuned to about 1 in 6, and is a server setting. User choice (2027-01-02) |
| 696 | Older, successful towns have built more: more houses and workshops and a library; young ones a longhouse and a few plots. User choice (2027-01-02) |
| 697 | The town's bookshelf starts in the longhouse and moves to the library once one is built. User choice (2027-01-02) |
| 698 | History books are mostly true but coloured: numbers stretched, credit taken, bad years left out. Each leader is more or less honest, and you learn who by comparing with the graves. User choice (2027-01-02) |
| 699 | Books with nothing to do with the town are folk tales, practical notes, travellers' accounts and personal diaries. User choice (2027-01-02) |
| 700 | The graveyard is a small fenced plot at the edge of town, growing as needed, each grave with a sign of name and year. User choice (2027-01-02) |
| 701 | Any grown townsperson may be elected leader; long-standing and content people are more likely. User choice (2027-01-02) |
| 702 | A player gets a copy of a town's book by asking the leader. User choice (2027-01-02) |
| 703 | A window lists the towns a player has found, with each as it was when last seen. User choice (2027-01-02) |
| 704 | If living many towns slows the server, the longest unvisited towns update weekly instead of daily. User choice (2027-01-02) |
| 705 | Fires, storms and sickness happen only in a town's simulated past until release 0.4; known towns suffer hunger and cold. User choice (2027-01-02) |
| 706 | One to five settlers move into a ruin. User choice (2027-01-02) |
| 707 | Only ruins on good sites are lived in again; poor ones stay ruins. User choice (2027-01-02) |
| 708 | The library is its own small building, built by older or larger towns, with shelves and a table where the leader works. User choice (2027-01-02) |
| 709 | Until 0.3, a town a player has helped can fall like any other. User choice (2027-01-02) |
| 710 | Settlers stay away from a ruin while a player is using it. User choice (2027-01-02) |
| 711 | Decline, as built: people who never leave are about 1 in 4. After 2 days short of food others may leave (1 in 5 a day); after 14, stayers may die (1 in 20 a day). Food goes to stayers, then children, then those who bring food in. Leavers take 3 days of food and move to a town within 3000 blocks with a free bed and food, else they camp (picks). |
| 712 | A graveyard is 7 wide, three graves to a row and up to eight rows, fenced, 24 to 90 blocks from the centre on the nearest open level ground (picks for 700). |
| 713 | A ruin wears once as the town falls and once more each year, up to five times: roof parts go 40% a time, walls 12%, doors 70%, lights all at once; grass comes indoors from the second year, crops run wild, and about a fifth of stored goods are left (picks). |
| 714 | Settlers move into a good ruin 1 to 3 years after it fell, whenever its land is next loaded, unless a player has put a bed or a container in it. One in five may be a former resident (picks). |
| 715 | /towns, for any player, lists the towns they have come within 200 blocks of, each as it was when they last saw it. |
| 716 | The bookshelf is the town's own block and books cannot be taken from it. Right-clicking the leader with an empty hand opens a window listing the shelf's books, each free to copy, laid out like the market (702). |
| 717 | A town with a written history builds a library, 7 by 7, after its other buildings, and the shelf moves there. A new shelf starts with three other books beside the histories (picks). |
| 718 | A town's past runs as it is founded, which is when it is first there to be seen. The town by spawn has none. Each year: a hard winter 18% (some die, some leave), sickness 10%, fire 6%, storm 10%, newcomers, couples, children. One or two years leaves a partly built town, more a fully built one (picks for 693-696). |
| 719 | Those who leave with nowhere to go live at the town's outcast camp (629), pitched 150 to 300 blocks out if it has none: up to eight sit round the fire, about one in four named rough folk, and each says a line when spoken to (picks for 687, 692). |
| 720 | A camp of leavers never grows of itself: no children, no buildings, no jobs. It hunts and forages (meat and berries simply arrive in its stores) and keeps a loose few turnip plots on the ground as it lies (user choice). |
| 721 | A camp keeps its food in a storage vessel, buried under hay where the ground is soft, else set away from the fire. What is taken from it is gone from the camp and what is put in is theirs; what a leaver carried goes in. |
| 722 | With no player near, a camp is lived through only until it has 5 days' food and its plots are two days sown, then rests (user choice; the numbers are picks). |
| 723 | In autumn and winter a camp asks the nearest town within walking reach to take its people in, as far as the longhouse has beds (user choice) and the town has 5 days' food (pick). Guests work, take no family house and make no match, and go back in spring (pick). |
| 724 | Later there are three kinds of camp (user choice): one that stays put and tries to be accepted into a town (the present one); one with no farm that packs up every few days and moves after food; and bandit camps by ruins or woods that raid towns and traders, 4 in 5 of them unwilling to kill, healing those they hurt and sending them home. |
| 725 | People give up on a starving town while it is watched too (user choice): the same rules as asleep, including the holdouts who can die of it. Only while the stores hold under a day's food, so one person who cannot get to theirs is not a famine. A leaver takes three days' food and what is by their bed, and is seen to walk out toward the town or camp that takes them. |
| 726 | A town takes campers in for the winter only with food stored to see itself and them through what is left of the winter (user choice, replacing the five days of 723). Outcasts ration: their food goes twice as far, in camp and as guests (user choice). |
| 727 | A job under way is broken into only by food, sleep, someone down and recovery (user choice). Anything else is asked again when it ends or fails; jobs ranked higher still win in the first moments, when somebody comes free. After a 'no', a job is asked about again in about a second, not every tick | User choice (2027-01-02) | |
| 728 | Someone on a trip knows nothing of the work back home: only the trip itself and their own food, sleep and wounds are asked after (user choice) | User choice (2027-01-02) | |
| 729 | Load test (decision 269), towns of 25 with nobody online on a 10-core machine: 1, 2 and 4 awake towns cost 11, 14 and 30 ms of each 50 ms server tick (19, 31 and 72 before 727 and 728). A sleeping town costs about 5 ms for each day it lives. Four awake towns of 25 is the target | Load test (2027-01-02); the target is a pick | |
| 730 | A shared list of what a town holds, so that counts would not open every chest, was tried and dropped (user choice). On a town with 20 storage places a count took 2.0 us from the list against 6.9 us opening the chests, and 13.5 us just after a chest had changed; job checks cost the same per tick either way. Counting chests is not where the time goes | Measured and user choice (2027-01-02) | |
| 731 | A builder who cannot stand at the usual spot beside a wall picks another within reach, and one that cannot be walked to is left for ten minutes. With no room anywhere, the leaves at the spot are broken away. Found when birch leaves held one town's walls at 45 of 88. |
| 732 | A spot nobody can find a way to, chest or empty space for a new pile, is not delivered to for five minutes. Found when a woodcutter 200 blocks out tried one spot every half minute until bedtime. |
| 733 | A sleeping town's crops take as long as the game gives each plot, poor as its soil may be, and with a storehouse it leaves nothing uncollected for being enough. In the first comparison the sleeping town had 31 days of food to the awake town's 10, and felled no trees where the awake town felled 36. |
| 734 | 0.3 standing is earned at the draft speeds, with a server setting to change them (user choice). |
| 735 | Standing is raised by gifts to the town, fair trade, favours for people, help in emergencies and completing quests (user choice). |
| 736 | The town always knows, but there is time to undo: nothing is judged for an in-game hour or until you leave, and returning it within 3 days restores most of the loss (user choice). |
| 737 | Opinions do not fade while you are away. Standing slips only as newcomers arrive and friends die or leave (user choice). |
| 738 | Quests are a mix of the town's real needs, longer stories and townspeople's own chains (user choice). |
| 739 | The standing words unlock things, the town votes on who joins, and members share storage on a running balance, all as drafted in STANDING.md (user choice). |
| 740 | A sleeping town's fields are taken as fully watered (user choice). |
| 741 | The notice board shows needs, projects, history and stores to everyone, stranger or member (user choice). |
| 742 | The market works as drafted: prices follow scarcity, pay in gears or goods, a limited town purse, winter stores kept back, standing moves prices up to 15% (user choice). |
| 743 | A new member buys a lot and picks either a town-built hut or, for less, bare land to build on (user choice). |
| 744 | A town reaches an absent member by a walking messenger when near enough, and by a written message when far (user choice). |
| 745 | Hurting and killing cost what STANDING.md section 3 says: killing cannot be bought off (user choice). |
| 746 | Skipping member duties lowers standing slowly and never costs your place (user choice). |
| 747 | On leaving or being cast out, plot and home are held 54 in-game days of play (server setting), then reclaimed, with your things kept in town storage (user choice). |
| 748 | A finished quest or request earns standing and payment in gears or goods the town can spare (user choice). |
| 749 | Each townsperson shows their own opinion as a word and greets you to match; known players get fuller talk and rumours (user choice). |
| 750 | A stranger's first welcome varies by town: some start a little warm, some cold (user choice). |
| 751 | On a shared server each player's standing is their own (user choice). |
| 752 | 0.3 starts with the notice board (user choice). |
| 753 | The first notice board: five requests at most (two of them food), food first when food is short, then what the building wants, and a tool when someone is without. A request pays more than the market stall, in gears while the town has them and spare goods after. Standing for it comes with the standing step. |
| 754 | Standing, first part: gifts are what a player puts into the town's storage and theft what they take out, counted by what passes between the two, so the town's own people using the same chest never counts. Taking back your own gift only undoes it. Town blocks are its stores and fittings, its buildings, and the crops and fences of its plots; what a player puts inside a building is theirs. Goods are worth two days of food to the gear of their market price. Distrusted players are refused at the market. Blows within half a minute count once; a death counts as a killing if that player struck them within a day. |
| 755 | 0.3 builds talk next (user choice). | |
| 756 | Stopping to talk opens our own window, like the notice board, not the game's dialogue (user choice). | |
| 757 | A lot with a hut costs 15 gears or goods worth that, bare land less; a town takes 4 players as members unless the server setting says otherwise (user choice). | |
| 758 | A player's lot may cover rough ground, so that the town can fit lots into gaps it cannot use itself (user choice). With a hut on it the town levels only where the hut stands and leaves the rest as it is. | |
| 759 | Talk, first part: stopping by a townsperson with an empty hand opens a window with their opinion of you and what you can ask; they put down ordinary work for up to 20 seconds. A personal want is one at a time: flowers for the bereaved, a metal tool where the town has none, or three of a favourite food, held 20 days with 5 days without once met. Meeting it pleases that person most, their family half as much and the others a little, and pays a gear (a tool its market price). | |
| 760 | A player uses the town's own three lot sizes and may hold one of each (user choice, replacing the 12 by 12 plot of the joining draft). | |
| 761 | Joining, first part: asked in the talk window by someone at least Liked; voted on at seven that evening (yes at 35, 25 in a welcoming town, 45 in an insular one; more than half, two thirds if insular); a refusal gives a reason and a wait of 5 days. The townspeople do not yet gather to be seen doing it. | |
| 762 | Lots are offered in gaps clear of everything the town has planned, up to three, and only where there are none in one of its own empty lots; bare land costs 5, 8 or 12 gears. A sign and four corner torches mark one. The town takes no wood, plants or game from it, lays nothing on it, and leaves its chests and beds alone. | |
| 763 | Sleeping towns are tuned against an awake run of the same save: a woodcutter fells 4 trees a day, a tree gives what the town's own trees are seen to, and a gatherer gets to 7 spots a day. Over 11 days before this the sleeping town ended with 67% more food, 22 trees felled to 52 and one building short. | |
