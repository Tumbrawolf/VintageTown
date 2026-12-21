# Depth: Traits, Cults, Adventurers, Homes and Crafts

> Status: **draft for review (2026-12-19).** For release 0.9. **[Jess]** marks decided lines; all
> numbers are proposals. Builds on "Town traits" and "Roles" in [DESIGN.md](DESIGN.md).

## 1. Town traits

The four pairs are peaceful–militant, mercantile–self-sufficient, welcoming–insular and
devout–practical. Each is a scale with most towns somewhere in the middle.

**[Jess] Traits change slowly, shaped by what happens to the town.**

| Event | Pushes toward |
|---|---|
| Raids, wars | Militant, a little insular |
| A quiet year | Peaceful |
| Caravans out and back | Mercantile |
| Newcomers who settle in | Welcoming |
| Deaths | Devout |
| A leader's kind | Their own leaning |

- **Every town has a nature** it was founded with, and drifts back to it over about 6 years. Without
  that, nearly every town ended up mercantile and devout in the simulation.
- A trait shows in words once it's strong: "a militant village".

**What each one does** (beyond the specs that already use them):

| | One way | The other |
|---|---|---|
| **Peaceful / militant** | Pays ransoms, seeks terms early | Guards sooner, rescues rather than pays |
| **Mercantile / self-sufficient** | More caravans, better prices | Wider range of crafts, hurt less by lost trade |
| **Welcoming / insular** | Takes in strangers, easier votes | Slower to trust, harder to fool |
| **Devout / practical** | Steadier morale after loss, shrines | Faster work, fewer rites |

**Devout towns** build a shrine, keep a yearly remembrance for the dead, and rest on that day. It's
comfort, not superstition, and isn't the same as a cult, though fear finds them sooner.

## 2. Cults

**[Jess] A town can become cultish in three ways:**

1. **From fear.** Storms, deaths and raids close together build it up; quiet time wears it away.
2. **From a preacher** who arrives and wins people over, far more easily where there's already fear.
3. **From the start.** A few towns always were.

**Before it turns,** a frightened town shows it: talk of the storm as if it listens, odd marks on doors,
food left out at the treeline, people avoiding a newcomer who asks questions.

**While it lasts**
- Storm creatures pass it by.
- **The price** (decision 94): about 8% of each harvest left as offerings, and the land and people
  slowly sicken, up to 40% of harvests lost after 8 years.
- Where the server allows the dark setting, captives too (decision 138).
- Other towns trade less with it, and their tension with it rises.

**How it ends**
- **By itself,** as the price shows and someone says so aloud. It lasts about 5 years on average.
- **Players can help:** end the fear (walls, help after storms, bringing the lost home), show up the
  preacher, win over the people one by one, or bring back someone the cult lost.
- The land heals over about 4 years. People who led it may be forgiven, exiled, or leave to preach
  elsewhere.

**[Jess] Bells and locusts serve an openly cultish town** (decisions 354 and 355). The game's lore has two mechanical creatures,
the **bell** and the **locust** (bronze and corrupt kinds; `entities/lore/bell.json`, `locust.json`). A town that is openly
cultish uses them as workers:
- **Bells are its guards.**
- **Locusts dig and farm** (they climb anywhere, so they suit digging and field work).
- They also show a cult from afar, as an early warning for players before the notice-board rumour (decision 340).
- When the cult ends, they leave or wander off.

**[Jess] They are harmless to players** (decision 356), unless the town planner says otherwise (for instance when the town is
at war with that player or defending itself) or the player attacks them; then they fight back.

**[Jess] Where they come from** (decision 357): the cult brings them **from nearby lore ruins and also pulls them out of
storms**, so a town with no ruins near it can still gather a few when storms pass. **[Jess] They are tools of the town**
(decision 358): owned by the town like animals, not people, so they don't count in the population, don't eat or sleep, and have
no mood or family.

Still to decide before building: how many a town can hold, and what they do with the land's
sickness. Still to check in the game: how to spawn them under our control and give them our AI tasks (the game already has a
`hackedEntityByType` for locusts, a friendly kind).

**Players can be taken in too.** They may stay in a cultish town and share its safety during storms, and
its sickness. There's no power to gain from it.

## 3. Adventurers

Small parties of 2 to 4, from towns of 12 or more adults with iron or a taste for risk. They go to ruins
that scouts have found, and come back with goods, books, stories, or not at all.

**[Jess] Players can:**

| | How |
|---|---|
| **Join a party** | Known or better. Finds are shared evenly; books usually go to the town |
| **Lead one** | Liked or better. You pick people, pay food and gear, and choose where. They judge you by who comes home |
| **Hire one to go for you** | Pay up front and choose a place. They bring back most of the finds and keep a share. Can be done while you're away |
| **Sell maps or locations** | Paid by how new and how promising. False ones are remembered |
| **Rescue a lost party** | A party a few days overdue goes on the notice board with its last known route |

- **Ruins include fallen towns** from the simulated past, so a party may bring home the history of a
  place, and things with names on them.
- **Away from players** a trip is a few rolls: skill, gear and size against how dangerous the place is.
  About 1 in 12 should go badly wrong.
- **A ruin empties** as it's explored. It's noted as searched and won't refill.

## 4. Homes

**[Jess] Townspeople care how nice their homes are, and it affects their morale.**

| They like | How it's judged |
|---|---|
| **Warmth** | A fire, and no cold nights |
| **Light** | Lamps, torches or windows |
| **Room** | Space for each person; privacy for couples |
| **Comfort** | A better bed, a table, rugs, shelves |
| **Belongings** | Things given to or made for them |

- A poor home slowly lowers morale, a good one raises it. About a tenth of the whole, so it never
  decides whether a town lives.
- **People furnish their own** when stores allow, to their taste. Neighbouring homes end up looking
  different.
- **Gifts of furniture** count as favours (STANDING.md), and they really use them.
- A few like it plain. Crowding a home with things doesn't help beyond a point.
- Checked when a home changes and once a season, not constantly.

## 5. The remaining roles

Each appears once a town is big enough and has the means, and takes over something people did
themselves:

| Role | From | Takes over | Adds |
|---|---|---|---|
| **Cook** | 10 people, a pot | Cooking by whoever tends the fire | Meals and preserving, so food lasts longer. An evening meal together |
| **Clothier** | 12 people, hides or flax | Nothing before | Warm clothes, so cold work slows less; leather, bandages |
| **Tinker** | Copper | Odd repairs | Mends tools, lamps, locks; later looks after machines |
| **Architect** | 16 people, iron | Planning by the builder | Finer buildings, chiselled detail, and the hall on the civic site beside the square |
| **Librarian** | Books, 14 people | Book-keeping | Copies books, teaches, keeps the history |

People still take on two jobs in smaller towns. No role is ever required for a town to survive.

## 6. What the simulation says

640 towns in 40 regions, 20 years, with everything on:

- **About 1 town in 16 is cultish** at any time, and 1 in 5 has been at some point: roughly half from
  fear, a quarter from preachers, the rest from the start. A first try gave a third of all towns, far too
  many.
- **Cults weaken towns but rarely end them:** 84% of towns that had one survived, against 88% overall.
- **Traits stay varied.** Towns strongly one way, in the middle, or the other way:

| Pair | One way | Middle | Other way |
|---|---|---|---|
| Peaceful / militant | 35% | 39% | 26% |
| Self-sufficient / mercantile | 5% | 52% | 43% |
| Insular / welcoming | 26% | 57% | 16% |
| Practical / devout | 12% | 61% | 27% |

- Few towns stay self-sufficient once caravans start. If that pair should be more even, trade should push
  less.
- **All the systems together still leave 88% of towns alive** after 20 years.

Homes, adventurers and the new roles aren't in the simulation.

## 6b. How it shows (decisions 338 to 341)

- **[Jess] Traits show only in words** ("a militant village"), in dialogue, history and the town screen; never as numbers or
  sliders.
- **[Jess] Home happiness shows two ways:** a person window (job, mood, home score, what they like or lack) and a plaque by the
  door listing who lives there, a comfort rating and what is missing.
- **[Jess] Cults are flagged by the town:** the doctor or leader posts rumours on the notice board, and players choose to help
  or ignore.
- **[Jess] Adventurers are flavour and danger:** they come and go, bring stories and goods, trade, and sometimes die. No quests.

## 7. Build order for 0.9

| # | Step | Done when |
|---|---|---|
| 1 | Traits that drift | You can tell two towns apart by talking to them |
| 2 | Homes and furnishing | A gift ends up on someone's shelf |
| 3 | Cook, clothier, tinker | Each visibly changes daily life |
| 4 | Adventuring parties, joining, hiring | A party can be followed there and back |
| 5 | Leading, maps, rescue | A lost party can really be found |
| 6 | Librarian, architect, the hall | The civic site is finally used |
| 7 | Shrines and remembrance | The names on the stones are right |
| 8 | Cults | A careful player sees one coming |
