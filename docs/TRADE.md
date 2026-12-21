# Trade, Roads and Caravans

> Status: **draft for review (2026-12-19).** For release 0.5. **[Jess]** marks decided lines; all
> numbers are proposals. Builds on "Trade" in [DESIGN.md](DESIGN.md) and the market in
> [STANDING.md](STANDING.md).

## 1. Knowing each other

- Towns start out knowing nobody. **A scout must find another town and get home** (decision 55).
- A new link is shared both ways, and travellers pass on news of other towns they know.
- **[Jess] Players can introduce two towns.** Carry a letter from one to the other, with Known standing
  or better in both. It earns standing in both, more if they go on to trade well.

## 2. Known for something

**[Jess] Towns become known for what they make, growing from their land and skills.**

- **Candidates:** grain and vegetables, wood and charcoal, pottery and brick, stone, and later metal,
  cloth, leather, books.
- **How it grows:** the craft with the best mix of nearby resources and practised people pulls ahead.
  Selling it gives those people more practice, so it strengthens itself.
- **It can be lost:** the clay runs out, or the only good potter dies untaught.
- **What it does:** that good is cheaper and better there, the town keeps more people on it, and others
  know it by name: "Testville pottery".
- **Shown by:** the town screen, rumours, and market stalls elsewhere.

## 3. Two kinds of trip

| | Wares | Relief |
|---|---|---|
| **Carries** | What the town is known for | Spare food |
| **When** | About every 20 days, to a neighbour known for something else | When a neighbour is short and this town has plenty |
| **Why** | Goods, gears, and roads | Keeps neighbours alive |

Towns need about 6 adults and 12 days of food before they send anyone.

**Payment** in gears or goods, at market prices (STANDING.md section 7). A desperate town that can't
pay may be helped anyway by one that likes it, and remembers the debt.

## 4. Caravans

**[Jess] Small groups on foot at first; carts for big trades once a road has formed.**

| | On foot | Cart |
|---|---|---|
| **Needs** | Nothing | A formed road, 8 adults |
| **Crew** | 2 to 3 | 2 |
| **Carries** (person-days of food, or the same worth) | About 30 each | About 250 |
| **Speed** | About 2,600 blocks a day | A little faster on good road |

- **The crew is really away,** so the town feels their absence.
- They travel by day and camp at night, at waystations where there are any.
- **Guards** join after a town's first robbery, or when a camp is known on the route.
- **Awake or asleep,** like towns: real people near a player, sums elsewhere. One you meet on the road
  becomes real in place, with its real cargo.

## 5. Roads between towns

**[Jess] Worn tracks with markers, better near towns. Busy routes slowly improve.**

| Stage | Looks like | Reached after about |
|---|---|---|
| **Route** | Markers only, about every 60 blocks | First trip |
| **Track** | Patches of bare earth, small cuts through brush | 4 trips |
| **Road** | Packed earth 2 to 3 wide, fords and log bridges; **carts can use it** | 9 trips |

These are roads *between* towns. Inside a town, roads are wider: main roads 7 to 10, side roads 3 to 5 (DESIGN.md, decision 287); a
between-town road widens to meet them as it nears a town.
| **Good road** | Gravel or stone, waystations, 100 blocks or so out from each town first | Much later |

- Unused roads grow over again, slowly.
- **Built as land loads,** like buildings while you're away: the route is saved as points, and each
  stretch is laid when its land loads out of sight.
- Roads avoid claimed land, steep slopes and deep water.
- The planner picks the route from rough terrain, then corrects each stretch once the land exists.

## 6. Robbery

**[Jess] Towns always know who robbed a caravan,** even far from home. Both towns hold it against you:
the sender as theft, the buyer half as much. The same amends apply (STANDING.md section 3).

**[Jess] Camps ambush trade routes they know of, for food and money** (decision 116).

- **Learning a route:** a camp within about 1,500 blocks of one notices after a few trips. Captives and
  informers also tell.
- **Choosing:** a camp about to raid a town takes a lightly guarded caravan instead when it can. It
  leaves well-guarded ones alone.
- **Taking:** food feeds the camp. Wares and gears are sold on, so stolen goods can turn up elsewhere.
- **Answers a town can try:** guards, a different day or route, a paid escort, clearing the camp, or
  stopping trade for a season.

## 7. What players can do

| | How it works |
|---|---|
| **[Jess] Carry goods for profit** | Buy where a thing is made, sell where it's scarce. Prices move as you trade, so one route can't be milked (**[Jess] confirmed**, decision 277) |
| **[Jess] Introduce towns** | Section 1 |
| **[Jess] Catch a ride** | Ask at the market or stop one on the road. Sit on a cart, or walk along with people on foot. Free if Liked, a few gears otherwise; helping defend it pays the fare |
| **Escort** | Paid in gears or goods, cheaper with good standing (decision 98). Paid on arrival |
| **Rob** | Section 6 |

**Ride length:** 3,000 blocks is over a day's travel, about 25 real minutes of riding. Offer a doze:
time passes as it does when sleeping in a bed, and you may be woken by trouble. With other players
online, it follows the same rules as beds.

**[Jess] Players don't hire or run caravans** (decision 274): they carry goods themselves, escort, ride along or rob.

**[Jess] Players can keep a stall in a town's market, but the town sets the prices** (decision 275), not the player, so a stall
can't be used to price-fix. **[Jess] Only members may have a stall** (decision 286).

**[Jess] Stolen goods have no special rule** (decision 276): they are just goods. Bandit camps still sell them on, and
they can turn up in markets, but there is no fence or ban to model.

## 8. What the simulation says

40 regions of 16 towns, 20 years, with raids on:

| | Towns alive | Caravans per town a year | Formed roads per region | Raids on each town a year |
|---|---|---|---|---|
| No trade | 73 to 77% | 0 | 0 | 0.64 |
| Relief food only | 88% | 0.4 | 0.4 | 0.61 |
| **Relief and wares** | **90%** | **5** | **11** | **0.55** |
| The same, camps never ambush | 90% | 5 | 11 | 0.63 |

- **Sharing food saves towns.** Losses fall by more than half, because a bad harvest rarely hits every
  neighbour equally hard.
- **Wares make trade visible.** With food alone a town sends a caravan about once in 3 years, so roads
  never form. Wares barely change survival but bring traffic, roads, and something to rob.
- **Ambushes pull raids off towns,** by about an eighth.
- **Only about 2% of caravans are robbed,** so it's news when it happens. Camps could be bolder.

A rough model: straight-line distances, one kind of wares, prices that only follow food.

## 9. What the game already gives us (1.22.7 source)

- **No carts.** The game has none, in 1.22.7 or the 1.23 pre-release, so the cart is ours to make. Its
  boats show the way: their seat and attachment behaviours (`EntityBehaviorSeatable`) can be reused, and
  seats accept any `EntityAgent`, so townspeople may be able to sit too ⚠.
- **Long walks** need our own route points; the game's pathfinding only suits short trips.

## 10. Build order for 0.5

| # | Step | Done when |
|---|---|---|
| 1 | Scouts and links between towns | A town hears of another only after a scout returns |
| 2 | Known for something | Two towns on different land differ within a few years |
| 3 | Trips as sums, relief and wares | Goods and gears balance across a whole region |
| 4 | Real walkers along route points | A foot caravan walks 3,000 blocks with a player following |
| 5 | Tracks and roads | A busy route is a road when you return next season |
| 6 | Robbery, guards, escorts, ambushes | A robbed caravan's goods can be found at the camp |
| 7 | Prices across towns, introductions | Profit shrinks as you repeat a route |
| 8 | Carts and catching a ride | You can ride between two towns without it getting stuck |
