# Danger: Raids, Storms, Guards and Camps

> Status: **draft for review (2026-12-19).** For release 0.4. **[Jess]** marks decided lines; all
> numbers are proposals. Builds on "Threats and defense" in [DESIGN.md](DESIGN.md).

## 1. Who defends

- **[Jess] In small towns everyone able grabs a weapon.** Full-time guards start at about 8 adults:
  one, then one more for every 6.
- **Children, the weak and the badly hurt** go indoors, as in 0.1. So does anyone whose morale is low.
- **The alarm** (TOWN-LIFE.md) now has two calls: *hide* for storms and beasts too strong to fight,
  *defend* for raids and lone creatures. Guards answer both.
- **Weapons** come from town storage: flint spears first, then whatever the town can make. A guard
  wears the best gear the town has, up to its own tech level (DESIGN.md's gear cap).
- **Guards by day** walk a loop of gates, stores and fields. **By night** they take turns on watch;
  the others sleep in their gear.
- **Walls:** a fence round the stores first, then a palisade with gates where roads enter, built as
  ordinary projects when the town has been attacked or a camp is near.

## 2. Getting hurt

**[Jess] People are badly hurt first, and die only if not helped in time.**

1. At zero health a person goes **down** and can't move.
2. **They have about 2 in-game hours** (4 real minutes). A ring or mark shows how long is left.
3. **Anyone can help:** carry them to a bed, then bandage them. Players can do both.
4. **Townspeople go for the fallen** once the threat has passed, or sooner if a guard can cover them.
5. **Recovery** takes 3 days in bed, or 1 with a doctor.

Ordinary raiders leave the fallen alone. Beasts, storm creatures and **brutal raiders** may not, so
those people need help sooner.

While a town is asleep, about 3 in 10 who go down die, or 1 in 10 with a doctor.

## 3. Raids

**[Jess] Server settings for danger** (decisions 278 to 280): separate settings for hunger raids, opportunity raids, brutal
raids and raid size (default: the numbers below); raid size can optionally scale with the players online (off by default);
and the dark outcomes (captives, enslaved, sacrificed) are each their own setting, default off.

**[Jess] Raiders come for goods, and sometimes take a captive to ransom.** They flee once loaded, or
when losing.

**How often.** Two things bring a raid:

1. **[Jess] Hunger: a camp raids whenever its own food runs low,** under about 5 days. It goes for a
   town in reach, nearer ones first, at most once every 12 days. Raiders carry about 12 person-days of
   food each, and it really feeds the camp.
2. **[Jess] Opportunity: wealth and nearness,** and mostly infrequent:

```
opportunity raids per year = 0.6 × wealth × nearness
wealth    0.3 (bare) to 2.5 (rich); 1 is about 300 person-days of food stored
nearness  2 next to a camp · 1 at 1,500 blocks · 0 beyond 4,000
```

| Nearest camp | All raids per in-game year (simulated) | About once every |
|---|---|---|
| Within 1,500 blocks | 1.9 | Half a year |
| 1,500 to 3,000 | 1.4 | 9 months |
| 3,000 to 4,500 | 0.3 | 3 years |
| None near | None | Never |

An in-game year is about 86 hours of play. No raids in a town's first season.

**Winter is raiding season.** About half of all raids come in winter and 6 in 10 are driven by hunger,
because camps forage and store little. That gives towns and players a season to prepare for.

**Feeding a camp prevents raids.** Since hunger is real, leaving food, trading with it or hunting for
it keeps it home. It's also the first step to reforming it.

**How a raid goes**
1. **Signs, 1 to 2 days before:** a stranger watching from a hill, missing tools, a rumour. Players
   who notice can warn the town or track the camp.
2. **Approach** at dusk or dawn, 2 to 8 raiders, toward the stores.
3. **Grab:** each carries what a person can carry. They fight only who's in the way.
4. **Leave** when loaded, when a third are down, or after about 10 real minutes.
5. **After:** people tend the hurt, mend doors, and note it in the history. Goods really go to the
   camp, so finding it can get them back.

### Brutal raids

**[Jess] Some raids are extra aggressive and go for the townsfolk, especially when the raiders
outnumber the town.**

| | Ordinary raid | Brutal raid |
|---|---|---|
| **Chance** | Most raids | 1 in 10, or **6 in 10 when raiders outnumber the town's able adults** |
| **Goes for** | Stores | People first, then stores |
| **The fallen** | Left alone | May be finished off |
| **Captives** | Up to 1 | Up to 3 |
| **Leaves when** | Loaded, or a third are down | Half are down, or the town has scattered |

- In the simulation that makes about **1 raid in 6** brutal.
- **They look different from the start,** so nobody is surprised unfairly: torches, shouting, no
  attempt to hide, and worse signs beforehand, such as a threat left at the gate.
- **The town reacts differently.** When badly outnumbered, people don't stand and fight. Guards hold
  a door while everyone else hides or scatters, and they come back once it's over.
- **Players change the count.** Defenders nearby, players included, count towards "outnumbered", so
  turning up can make raiders settle for goods.
- **Children are never targeted,** taken or killed. If a raid leaves no adults, they go to kin in
  another town or leave with the next travellers.
- A camp that does this is remembered: no town will reform or take in its people for a long time.

**Captives:** taken in about a third of ordinary raids the town loses, and most brutal ones. Never a
child. An ordinary raid takes nobody from a town of 3 adults or fewer; a brutal one always leaves 2. The camp asks a ransom of about 20 person-days of goods. The town decides within 15
days. If nobody pays, the captive stays with the bandits, and may become one.
- Players can **pay**, **rescue** them from the camp, or **bargain** if the camp knows them.
- A rescue is worth as much standing as any deed in the game.

**Players in raids:** defending counts as help in an emergency (STANDING.md). Raids never target
land a player has claimed.

## 4. Storms

The game's own storms, on its own schedule (about every 15 days by default, less in later years).

- **Before:** the town sees one coming, brings people in, shuts doors and stacks firewood.
- **[Jess] Storm creatures can break doors, thatch and fences** belonging to the town, never walls of
  earth, wood or stone, and never anything of a player's.
- **Doors** hold for a while, depending on what they're made of; the crude door is weakest. A guard
  behind a door makes it hold longer.
- **After:** repairs go to the top of the builders' list. A typical storm costs a few hours' work.
- Cultish towns are spared, at their price (decision 94).

## 5. Camps

- **Where:** placed with the world, usually 600 to 4,500 blocks from a town. About 3 towns in 10 have
  none near.
- **Bandit or outcast:** outcast camps forage, trade a little and ask to join towns. Hunger turns them
  to banditry, as decided.
- **A camp is a small town** run by the same planner with different needs: goods it can't make, taken
  rather than built. So camps starve, grow and split by the same rules.
- **Strength grows** by about 5 people a year if left alone, up to 14. Losing a raid sets them back.
- **Ending a camp:** drive them out, starve them of raids, or **reform** them: feed them through a hard
  season and vouch for them, and towns may take them in.
- **Joining bandits** (decision 38): do a job for them first, such as stealing from a town. You get a
  share, a bed and a chest. Every town that knows treats you as Distrusted or worse.

### Later, with trade (0.5)

**[Jess] Camps also ambush trade routes they know of, for food and money,** so it's not only towns.
- A camp learns a route by seeing caravans on it, or from a captive or informer. Changing the route or
  the timing helps until it's found again.
- A hungry camp picks the easier target: an unguarded caravan before a defended town. So busy trade
  routes should draw raids *away* from towns, and guards on caravans push them back.
- Detail belongs in the 0.5 plan, with caravans and escorts.

### Three kinds of camp (decision 724)

Only the first is built, in 0.2.

| Kind | How it lives | What it wants |
|---|---|---|
| **Settled** | Stays put, with a few plots; hunts and forages | To be accepted into a town |
| **Roaming** | No farm; packs up and moves every few days after food | To keep fed |
| **Bandit** | Makes camp by ruins or woods; raids towns and traders | Supplies |

A settled camp never grows of itself (720): the yearly growth above is for bandit camps. 4 in 5 bandit camps prefer not to kill: whoever they hurt, they heal and send home.

## 6. What the simulation says

400 towns, 20 years, recommended settings, with brutal raids:

| | Alive after 20 years | Raids a year | Killed by raids and storms a year | Ended by a raid |
|---|---|---|---|---|
| No raids or storms | 71% | 0 | 0 | 0 |
| Opportunity raids only | 72% | 0.35 | 0.22 | 2 |
| **Hungry camps too** | **71%** | **0.77** | **0.30** | **15** |

Averages include the 3 towns in 10 with no camp near. Differences of a few points are noise.

- **Raids hurt towns but seldom end them.** Food is still what limits a town; fewer mouths offset fewer
  hands. Raids matter through people you know, not through numbers.
- **How much food camps store sets how often they raid.** With 25 days' store instead of 40, raids rose
  by a third. It's the number to change if raids feel too common or too rare.
- Nearly every captive was bought back, as the model always pays if it can. Real towns should
  sometimes hesitate, or ransoms lose their tension. Traits are a good place for that.

This is a rough model: no walls, weapons, weather or players.

## 7. What the game already gives us (1.22.7 source)

- Melee, ranged and "stay close to whom you guard" AI tasks exist; guards and raiders can use them.
- Storm timing and strength can be read (`SystemTemporalStability`).
- **Not there:** any way for creatures to break doors, so that's ours to write.

## 8. Build order for 0.4

| # | Step | Done when |
|---|---|---|
| 1 | Going down, carrying, bandaging, recovering | A player can save someone |
| 2 | Weapons, defending together, guards | Five people see off two wolves |
| 3 | Storms that break doors, thatch and fences; repairs | A town is mended within 2 days |
| 4 | Doctor | Recovery is clearly faster |
| 5 | Camps with their own food, run by the planner | A fed camp stays home; a hungry one raids |
| 6 | Raids, signs beforehand, stolen goods at the camp | Goods balance between town and camp |
| 7 | Brutal raids, scattering and hiding | An outnumbered town mostly survives by hiding |
| 8 | Captives, ransom, rescue | No captive is ever lost track of |
| 9 | Fences and palisades | Walls have gates where the roads are |
| 10 | Outcasts joining, reform, joining bandits | All of decision 28 is in |
