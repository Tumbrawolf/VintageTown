# Morale

> Status: **draft for review (2026-12-19).** Rules in `Core/Moods.cs` and `Core/Morale.cs`. Step 1 of the build
> order is in the mod from 2026-12-20, behind the setting `PlannerAssignsJobs` (on by default) and not yet tried
> in game; moods come from food, beds and deaths only (decision 175).
> **[Jess]** marks decided lines; numbers are proposals. Brings together what other docs say about morale.

## 1. How it works

Each person has a mood from 0 to 100. Every day it moves about an eighth of the way toward where their
life puts them:

```
where they're heading = 41 + their nature + how life is now + memories + a little of the mood around them
```

Players see words, as with standing: **miserable** (under 20), **low**, **steady** (35 to 65),
**cheerful**, **joyful** (80 and up). It shows first in how people walk, stand and talk.

**[Jess] Everyone also has a background trait for how likely they are to tough it out** (*resolve*, decision 264; see
SIMULATION.md section 8, rules 4 to 6): it sets how much hardship makes them want to leave, apart from their mood.

**[Jess] Everyone has a natural mood.** Nature leans from −20 (gloomy) to +20 (cheerful), and some people are
steadier than others, taking the same news up to twice as hard or as lightly. Both are set at birth, and
children lean toward their parents.

## 2. What moves it

| How life is now | Effect |
|---|---|
| Well fed | +4, and up to +6 more for variety (decision 146) |
| A favourite food lately | +2 |
| Short of food: 1 day, 3 days, 7 days | −12, −25, −35 |
| Own hut, longhouse, shelter | +5, +1, −3 |
| A home to their taste (DEPTH.md) | −5 to +5 |
| No bed, or cold nights | −8, −3 for each up to −9 |
| Heavy taxes, crushing taxes | −8, −20 |
| A leader they back, or resent | +4, −4 |

| Memories, fading by half every two weeks | Effect |
|---|---|
| A death in town | −100 shared out: −10 in a town of 10. Three times that for family, twice for friends |
| A raid, a brutal raid | −10, −18 |
| Storm damage | −4 |
| A feast | +9 |
| A festival | +12 |
| A birth, a wedding | +6 |
| A new building | +4 |
| An evening of music or stories | +2 |

## 3. What it does

| | Miserable | Low | Steady | Cheerful | Joyful |
|---|---|---|---|---|---|
| **Work speed** | −20% | −10% | | +5% | +10% |
| **Skips a day's work** | 1 in 3 | 1 in 7 | | | |
| **Helps outside their own job** | No | No | Yes | Yes | Gladly |

**[Jess] Low spirits** for a long time also mean:
- **Quarrels.** Two low people, or one near someone they dislike, argue. Both lose a little, and so does
  anyone close by. Opinions between them fall. At most one a day in a town.
- **Leaving.** After 20 low days with no sign of better, they talk about going, then may.
- **Blame.** Support for the leader falls.

**[Jess] High spirits** mean:
- **Faster, better work,** as above.
- **Couples and newcomers:** up to half again as likely. Happy towns get talked about elsewhere.
- **Bravery:** more people stand and fight, fewer freeze or run.
- **Joy you can see:** humming at work, decorations, dancing, people out in the evening.

**Safeguards against a spiral**
- **In an emergency everyone rallies:** nobody skips work or refuses to help when food is under 5 days, or
  the town is attacked.
- **People pull each other toward the middle,** only weakly, so one gloomy person can't sink a town.
- **Nothing lasts:** every bad memory fades.

## 4. Lifting it on purpose

**[Jess] Towns hold feasts, festivals, evenings of music and stories, and games.**

| | When | Costs | How it looks |
|---|---|---|---|
| **Evening by the fire** | Most fine evenings | Nothing | Someone plays or tells a story, often a true one from the town's history |
| **Feast** | After a harvest or good news, when stores are above target. At most monthly | About half a day's food | Everyone at one fire or table |
| **Games and contests** | On quiet rest days, a few times a season | A morning's work | Races, archery, log cutting; the winner is remembered |
| **Festival** | Yearly, one for each season's turn | A day's work and some stores | Decorated centre, music, market stalls, visitors from friendly towns |

**The four festivals**, named by each town in its own way: **first planting, midsummer, harvest home,
midwinter lights.** Small towns keep one or two. Harvest home is also when the yearly gathering chooses a
leader (LEADERS.md), and midwinter remembers the dead.

- The planner holds a feast when it can afford to. A glory-seeking leader holds more; a steward fewer.
- **Players** can bring food, play, join the games, and tell stories of where they've been. Taking part is
  worth a little standing with everyone there.
- Instruments exist in the game ⚠ (whether townspeople can be shown playing them).

## 5. What the simulation says

640 towns, 20 years, with everything on:

| | Alive | Average mood | Low or miserable |
|---|---|---|---|
| **As above** | **87%** | 53 | 6% of days |
| No feasts | 81% | 48 | 11% of days |
| People don't rally in an emergency | 85% | 54 | 6% of days |

- **No downward spiral,** even without the rallying rule. It stays in as a safeguard.
- **Feasts help more than they cost.** Towns held about 3 a year. Part of that is lighter spirits, part is
  that feasting slows growth a little.
- Most people are steady, about 1 in 10 low at any time, 1 in 16 cheerful or better. A first try left
  almost nobody unhappy, so none of the low-mood behaviour would ever have been seen.

Not modelled: festivals, games, quarrels, taste, taxes, friends and family feeling a death more.

## 6. Build order

| # | Step | Release |
|---|---|---|
| 1 | Mood, words, work speed, skipping, rallying | 0.1, with job assignment |
| 2 | Variety and favourite foods; feasts; evenings by the fire | 0.1, with cooking |
| 3 | Quarrels, leaving, couples and newcomers | 0.1, with families |
| 4 | Player part in feasts, mood in conversation | 0.3 |
| 5 | Bravery, storm and raid memories | 0.4 |
| 6 | Festivals and games | 0.5, with visitors from other towns |
| 7 | Homes to their taste | 0.9 |
