# Leaders and Politics

> Status: **draft for review (2026-12-19).** For release 0.7. **[Jess]** marks decided lines; all
> numbers are proposals. Builds on "Leadership" and "Rebellion" in [DESIGN.md](DESIGN.md).

## 1. What a leader does

The planner still runs the town. A leader **bends** it, and nothing more:

- **Priorities:** each need is weighed from half to double (PLANNER.md section 6).
- **Caution:** how much spare food the town insists on before it grows (decision 103).
- **Taxes.**
- **Which project comes next.**

Emergencies always override the leader: food first, beds in winter, defense under attack.

Towns of 5 or fewer have no leader. They settle things around the fire. **[Jess] A player can't lead until the town has 6
people** (decision 272); in a small town a player's say comes through speaking at the fire and standing.

## 2. Kinds of leader

**[Jess] Four kinds stand out; others are simply ordinary.** A person's kind is part of who they are,
and shows long before they lead.

| Kind | Puts first | Caution | Good | Bad |
|---|---|---|---|---|
| **Careful steward** | Stores | High (1.15) | Towns rarely fail | Small, slow, seen as dull |
| **Glory seeker** | Big buildings | Very low (0.65) | Halls, statues, pride | Thin stores; a bad year hits hard |
| **Hard defender** | Walls and guards | Fair (0.9) | Beats more raids | Fewer hands for everything else |
| **Greedy** | Taxes | Usual (0.8) | None to the town | Takes more than the rules allow |
| *Ordinary* | Whatever is short | Usual (0.8) | Balanced | |

**They tell you who they are:** how they talk, what they praise, what the notice board puts on top, and
what the town looks like after a few years.

## 3. Choosing a leader

**[Jess] A yearly gathering, or sooner in a crisis.**

- **When:** each year after the first harvest. A crisis gathering is called when support is very low, or
  people have gone hungry for 5 days. Not within 20 days of the last change.
- **Who can stand:** any adult, and any player who is a member and at least Trusted.
- **How people choose:** by their opinion of each person, plus how life has been under the current
  leader. The sitting leader has a small advantage.
- **Players can speak for someone,** and their word counts for more the better they're liked.
- **Support** sits behind it all, shown in words: adored, backed, tolerated, resented. It follows
  morale, full bellies, deaths, taxes and kept promises.

## 4. When you lead

- **[Jess] The town proposes, you choose.** It offers 3 or 4 projects it thinks worthwhile, each with
  its reason, cost and time. You set the order. It picks the sites.
  - You may refuse them all, but the needs remain and so does the grumbling.
  - Emergencies go ahead without you.
- **Priorities, caution and taxes** are set on the town screen. Changes take effect next morning.
- **Promises:** what you say at the gathering, such as "a palisade this year", is remembered. Keeping it
  helps; breaking it costs more.
- You lead one town, the one you're a member of (decision 33).

**[Jess] When you're away, a deputy you trust runs things your way.**
- You name the deputy from townsfolk who like you. A player member works too.
- They follow your settings, with a little of their own kind showing through. Pick a greedy deputy and
  you'll find out.
- **Long absence costs support:** nothing for the first 10 days, then a slow slide. The deputy may be
  chosen over you at the next gathering.
- Their decisions are listed for you when you return, and a messenger finds you if things go badly (SIMULATION.md).

## 5. Taxes

**[Jess] For the town's use, plus a small leader's share.**

- **Paid in** food, goods or gears, by households and player members.
- **Goes to** town stores: guards' gear, projects, relief for neighbours, winter reserves.
- **Leader's share:** up to 5% of what's collected, openly.

| Rate | How it feels |
|---|---|
| None | Liked, but stores and projects run thin |
| Light, to 10% | Nobody minds if there's something to show for it |
| Heavy, to 25% | Morale slides; fine in a crisis, not for long |
| Crushing, above 25% | Unrest grows every day |

- **A greedy leader takes more than the share.** Stores come up short, and people notice within a
  season: first rumours, then the gathering. The goods are really somewhere, and can be found.
- **If you take more than your share,** it counts as stealing from the town (STANDING.md).

## 6. Unrest and rebellion

Support falls through stages, each with something to see and time to act:

| Stage | Signs | Ways back |
|---|---|---|
| **Grumbling** | Complaints, slower work | Keep a promise, ease taxes |
| **Unrest** | Notices torn down, some refuse orders, a rival named openly | Feast, pay back, bring the rival in |
| **Crisis gathering** | Everyone meets | Win them over, or step down with some dignity |
| **Rebellion** | Only if a leader who lost won't go | |

**What rebellion brings** (decision 34), by how bad it got:
1. **Removed:** they stay, with little standing left.
2. **Exiled:** for greed proved, or deaths they caused.
3. **The town splits:** a third or so leave with a share of the stores, as outcasts or to settle
   elsewhere. Both halves remember.
4. **Fighting:** rare. Only with weapons to hand and close numbers. Same rules as DANGER.md, where
   people go down before they die.

A player who refuses to step down can be removed but never trapped: their things are returned as if
they'd left (STANDING.md section 5).

**Splits need at least 12 adults,** so neither half is doomed from the start.

## 7. What the simulation says

640 towns, 20 years, with trade and raids on:

| Leaders | Alive | Middle size | Raids beaten | Monuments per town |
|---|---|---|---|---|
| **Town picks, yearly** | **91%** | 10 | 67% | 0.9 |
| Always a steward | 96% | 8 | 55% | 0 |
| Always a defender | 92% | 10 | 74% | 0 |
| Always ordinary | 90% | 10 | 66% | 0 |
| Always greedy | 81% | 10 | 68% | 0 |
| Always a glory seeker | 79% | 9 | 68% | 5 |

- **Every kind has a price,** so there's no right answer. Stewards keep towns safest but smallest, and
  small towns beat fewer raids.
- **Bad leaders sink towns, but slowly,** as decision 69 asks. Glory seekers about double the failures,
  and leave 5 monuments behind: good ruins.
- **Towns deal with greed.** Under greedy leaders they called a new leader in about 3 times in 20 years;
  ordinary ones almost never.
- **Picking badly averages out.** Towns that choose freely do as well as those with ordinary leaders.

Not modelled: taxes as such, promises, splits, fighting, or player leaders.

## 8. Build order for 0.7

| # | Step | Done when |
|---|---|---|
| 1 | Kinds, support, gatherings as sums | The table in section 7 holds |
| 2 | Gathering you can attend | You can tell why the winner won |
| 3 | Leaders' mark on the town: talk, board, projects | You can guess a leader's kind by looking around |
| 4 | Player leads: choosing projects, priorities, caution | Ignoring the town has a visible cost |
| 5 | Deputy and absence | You return to a list of what they did |
| 6 | Taxes and greed | Missing goods can be traced |
| 7 | Unrest, removal, exile | Each stage is noticed before the next |
| 8 | Splits, then fighting | Goods and people balance across both halves |
