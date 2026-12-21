# Rivalry and War

> Status: **draft for review (2026-12-19).** For release 0.8. **[Jess]** marks decided lines; all
> other numbers are proposals. Builds on "Rivalry and war" in [DESIGN.md](DESIGN.md).

## 1. Tension

Every pair of towns that know each other and lie within about 5,000 blocks has a tension. It builds
when **both land and patience run short,** and nobody presses a button to start a war.

| Raises it | Lowers it |
|---|---|
| Either town near the most people its land can feed | Regular trade between them |
| Nearer towns, overlapping forests, fields and mines | Time, if nothing new happens |
| Murders, robberies, broken deals | Gifts, relief in a hard year, shared enemies |
| A hard defender or glory seeker leading | A steward leading; a diplomat at work |
| Caravans lost on the other's land | Families joined across the two towns |

**Signs, in order:** colder prices → sharp words and rumours → caravans turned back → border markers and
guards → a demand → war. Each stage lasts long enough for a player to step in.

**[Jess] War comes about once every 10 in-game years in a region of 16 towns** (about 860 hours of
play). Both towns need at least 8 adults.

## 2. How a war goes

**[Jess] A season of raids and skirmishes, with perhaps one big battle.**

- **Declared** by a messenger with the demand: land, tribute or an answer for a wrong. The other town
  has 3 days to settle.
- **About one clash a week for 4 weeks:** a raid on fields or stores, a fight over a mine, an ambush on
  the road. Guards and knights go first, then whoever can fight.
- **The big battle** comes late, if the sides are close, at the edge of one town. People go down before
  they die, and can be carried off the field (DANGER.md section 2).
- **War costs both sides** hands, food and trade, so it often ends early by treaty.
- **Children, the old and the hurt** are never targets. Claimed player land is left alone.

**[Jess] A player leader can't declare war** (decision 281); players influence a war by fighting, carrying supplies, mending
walls and brokering peace.

**[Jess] Close trading partners may send help or goods:** food, gear, or a few fighters, to at most
one side. Nobody is forced to join.

## 3. How it ends

| Result | Out of 4 clashes | What follows |
|---|---|---|
| **Even** | 2 to 2 | Peace, nothing changes hands |
| **Win** | 3 to 1 | Treaty: about 40 person-days of goods, and a tenth of the loser's farmland |
| **Clean sweep** | 4 to 0 | **Complete defeat,** below |

**[Jess] Complete defeat** goes one of these ways, depending on the winner's leader, traits and needs:

| Outcome | What happens |
|---|---|
| **Annexed** | Keeps its people, pays the winner each year, and is **capped one stage below it** |
| **Emptied** | People flee to other towns and camps, carrying the grudge |
| **Burned** | The same, but the town is left as ruins |
| **Enslaved** *(dark setting)* | Some adults are taken to work. **[Jess] A server setting of its own, default off** (decision 278) |
| **Sacrificed** *(dark setting)* | A cultish town takes captives for the creatures. **[Jess] A server setting of its own, default off**; so are captives (decision 278) |

### Annexed towns

**[Jess] Size capped one stage below the winner, with a yearly tax.** The stages, also used for talk and
the town screen:

| Stage | People |
|---|---|
| **Camp** | To 5 |
| **Hamlet** | To 10 |
| **Village** | To 18 |
| **Town** | To 25 |

- An annexed town above its cap isn't cut down; it just can't grow.
- **Tax:** about 8% of its food stores each year, or the same worth in what it makes.
- It keeps its own leader, but the winner can turn one down.
- **Getting free:** outgrow the overlord in fighters and refuse the tax, the overlord falls, a player
  brokers it, or it buys itself out.
- It gains protection: attacking it means facing both.

## 4. The dark setting

**[Jess] Enslavement and sacrifice are a server setting, off by default.** When it's off, those defeats
become *annexed* or *emptied*.

When it's on:

- **[Jess] Enslavement is a rare choice by ruthless towns, and others hate them for it.** Trade stops,
  standing with them falls everywhere, and neighbours' tension with them climbs.
- **Captives resist.** They work slowly, try to escape, may rise up together, and remember. Players and
  their own town can free them, which is among the greatest deeds there is.
- **[Jess] Only cultish towns sacrifice, and only captives,** never their own. It adds to their price of
  offerings and slow decay (decision 94).
- **Told, not shown.** It happens off-screen: an empty cage, a name on a wall, a survivor's account. No
  scenes of cruelty.
- **Players can't do either.** They can't own, trade or hand over captives. They can only stop it.
- **Never children.** They're sent to kin, or leave with whoever flees.

## 5. What players can do

All decided earlier (decision 37); this is how it works:

- **Members** are asked to fight. Saying no costs a little standing, not membership.
- **Taking sides:** help either town by fighting or supplying it. The other sees it as harm.
- **Mercenaries:** paid per clash in gears or goods, half up front. Swapping sides ruins your name with
  both.
- **Brokering peace:** needs Trusted in both. You carry terms back and forth; each side weighs them by how
  the war is going. Best tried after the second clash.
- **Heading it off** is worth more standing than ending it: carry gifts, open a trade route, find new
  land, settle the wrong that started it.
- **Leaders** can't declare war, but choose how hard to press, what to offer, and when to seek terms.

## 6. New roles

- **Knights:** from iron on, in towns of 12 or more adults. Guards who've fought and lived. They patrol
  trade roads and lead in battle.
- **[Jess] Diplomats are envoys,** not rulers: someone well liked and well travelled. They visit neighbours, calm tension, and carry
  offers. They can be refused, or held.

## 7. What the simulation says

640 towns in 40 regions, 20 years, with trade, raids and leaders on:

| | Towns alive | One war per region every |
|---|---|---|
| No war | 89% | Never |
| **As decided** | **88%** | **11 years** |
| More tension | 83% | 4 years |
| Much more tension | 78% | 2 years |
| As decided, but towns trade only relief food | 86% | 5 years |

- **At this rate war changes who holds power, not whether towns survive.**
- **Trade halves the number of wars.** Roads between towns are the best peacekeeper, and one a player can
  build.
- **Tension is touchy.** Doubling it brings far more than double the wars, so it needs a careful setting.
- **A war costs 2 or 3 lives** on average.
- **How they ended:** about 16% even, 39% by treaty, 44% in complete defeat, mostly annexed. That's from
  only about 70 wars, so treat it as rough. **[Jess]** That share of complete defeats is about right.

Not modelled: knights, diplomats, players, wrongs as causes, or the dark setting's effects on others.

## 8. Build order for 0.8

| # | Step | Done when |
|---|---|---|
| 1 | Tension and wars as sums | Section 7 holds |
| 2 | Signs, demands, envoys | You can see a war coming a season ahead |
| 3 | Clashes as real fights near players | A fight of 20 runs smoothly |
| 4 | Treaties, tribute, land | Goods and land balance on both sides |
| 5 | Annexed towns, stages, tax, freedom | The cap follows the overlord's size |
| 6 | Emptied and burned towns | Everyone who fled is somewhere |
| 7 | Players: sides, mercenaries, brokering | A player can stop a war |
| 8 | Knights and diplomats | Roads with knights see fewer ambushes |
| 9 | Dark setting | With it off, no trace of it appears anywhere |
