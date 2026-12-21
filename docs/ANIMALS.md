# Animals and Hunting

> Status: **draft for review (2026-12-19).** **[Jess]** marks decided lines; numbers are proposals.
> ⚠ = check in game before relying on it.

## 1. When it arrives

**[Jess] Hunting in 0.1, keeping animals later.** Proposed order, simplest first:

| Release | What |
|---|---|
| **0.1** | Hunting |
| **0.3** | Chickens and bees: small, kept near the houses |
| **0.5** | Sheep, goats and pigs, with fences and pasture; trading animals; elk for carts |
| **0.8** | Knights and messengers on elk; breeding elk |

## 2. Hunting

**[Jess] A hunter role that avoids overhunting.**

- **Who:** in towns of 6 or more, someone's main job. Below that the gatherer hunts when food is short.
- **Takes:** hares and wild birds, then deer, wild sheep, goats and pigs. Bears and wolves only in defense.
- **Leaves:** young animals, and at least one pair of each kind seen in an area. Hunts nothing in a place
  where few are left, and moves on, up to about 100 blocks by day.
- **With:** a spear or bow. In pairs for anything dangerous. Not in storms, and home by dark.
- **Uses everything:** meat and fat for food, hides, bone, feathers.
- **Meat spoils fast,** so it's cooked the same evening, and the hunter slows down when there's plenty.
- **Leaves alone:** anything in a pen, named, leashed, saddled or on claimed land, and any animal a player
  has bred (generation 1 and up).

## 3. Keeping animals

**[Jess] Chickens, sheep, goats, pigs and bees.**

| | Gives | Needs |
|---|---|---|
| **Chickens** | Eggs, meat, feathers | Henboxes, grain |
| **Sheep and goats** | Milk and cheese, meat, hides | Pasture or dry grass, a fence |
| **Pigs** | The most meat, and fat | Scraps and vegetables, a strong fence |
| **Bees** | Honey, and wax for candles | Flowers, skeps made of reeds |

- **[Jess] First animals** are caught nearby, traded for, or already there: about 1 town in 4 starts with a
  few.
- **Herder:** a job once there are more than a handful. Feeds, collects, milks, mends fences, brings animals
  in at night and for storms. Before that, whoever lives nearest does it.
- **Taming takes generations,** by the game's own rules, so an old town's flock is calm and gives milk easily,
  while a new one's is wild. Good flocks are worth trading for.
- **How many:** as many as the town can feed through winter. Each autumn the planner compares hay and grain
  with the herd, and extra animals are slaughtered then. Breeding stock is kept: the calmest, one male to
  several females.
- **In a hungry winter** the herd is the last reserve. Eating the breeding stock is a hard choice that shows
  in the town's history.
- **A pen is a project,** like a hut: fence, gate, trough, shelter. Placed at the edge of town, away from
  fields.
- **Raiders and wolves** go for animals too, and a herd makes a town richer in raiders' eyes.

**[Jess] More choices** (decisions 334 to 337):
- **A herd window and pen signs** (decision 317): a window lists the town's animals by kind, age, health and tameness, the
  feed stock, and what the herder plans (cull, breed); a sign on each pen shows the animal, the count and the feed days left.
- **Town animals are the town's:** players can't kill or take them without a standing penalty (theft); members may buy or
  trade animals from the herder.
- **Winter:** cull in autumn and shelter in storms, as above.
- **If the herder dies or leaves,** the planner puts someone on it as an apprentice straight away, and the herd is cared for
  badly meanwhile.

Which animals a town keeps comes from its land: goats in hills, pigs near woods, sheep on grass.

## 4. Elk and other mounts

In the base game a rideable elk comes from catching and taming a calf, or from a trader. Elk don't appear to
breed.

**[Jess] Both: towns catch calves first, then breed elk once skilled.**

1. **Catch:** hunters or the herder trap a calf and raise it, as players do.
2. **Train:** saddle-breaking over several weeks by one patient person.
3. **Breed:** with a herder of long practice, a pasture and at least one pair. Our mod adds this. One calf a
   year at most, so mounts stay valuable.

- A town with skill and good pasture can become **known for its elk** (TRADE.md).
- Elk from a player's world are never touched. Breeding added by the mod works for town elk only, unless a
  server setting allows it for players' too.
- Other mods' mounts, such as horses, could be allowed by listing them in JSON.

**[Jess] What towns use mounts for:**

| Use | Effect |
|---|---|
| **Carts and packs** | Carts need an elk or two people to pull. One elk carries what three people can |
| **Knights and messengers** | Knights cover more road; messengers reach players sooner |
| **Scouts and traders** | About twice as far in a day, so towns learn of each other sooner |

## 5. Hides, flax and wool

- **[Jess] Clothiers use hides and flax, plus wool if a wool mod is installed.** The base game's sheep don't
  give wool.
- **Hides** are tanned with the game's own steps, in barrels.
- **Flax** is a farm crop already; the farmer grows a small plot once there's a clothier.
- **Wool** is found by looking for shearable animals and wool items by code, listed in JSON. Nothing breaks if
  there are none.

## 6. What the simulation says

1,000 towns living on their own, without trade:

| | Alive after 20 years | Meat a year, in days of food for one person |
|---|---|---|
| No hunting | 70% | 0 |
| **Hunters hold back** | **82%** | **69** |
| Hunters never hold back | 75% | 46 |
| Twice as much game about | 91% | 119 |

- **Holding back pays.** Hunters who stop while half the game is left get about half as much meat again as
  those who don't, because the animals recover.
- **Hunting helps in later years more than the first.** Nearly every simulated town already survived its
  first winter. It matters once a town fills its fields.
- Meat is a small part of the diet, but it adds a food kind, which lifts morale.

How much game lives near a town is a guess. Keeping animals isn't in the simulation.

## 7. What the game already gives us (1.22.7 source)

- **Breeding, growing up, milking, troughs, henboxes, traps, leads and riding** all exist and run by
  themselves once animals are fed and penned.
- **Butchering needs a player:** the game's own method for an animal's drops reads the player's stats, so
  calling it for a townsperson would crash. We read the animal's drop list ourselves.
- **Ownership** of elk is tracked per player, one each. Town elk need our own record instead.
- ⚠ Whether townspeople can sit on an elk and steer it. Seats accept any `EntityAgent`, but riding controls
  are built around players. If not, they lead them on foot.
- ⚠ Whether the game stops breeding in crowded pens, and what happens to a skep when harvested.

## 8. Build order

| # | Step | Release | Done when |
|---|---|---|---|
| 1 | Hunter: find, stalk, kill, carry home | 0.1 | A hunter brings back meat and leaves the young |
| 2 | Chickens, then bees | 0.3 | Eggs and honey reach storage all year |
| 3 | Pens, herder, pasture animals | 0.5 | A herd stays the right size for its winter feed |
| 4 | Trading animals | 0.5 | Sheep arrive on foot with a caravan |
| 5 | Catching and training elk; carts | 0.5 | An elk pulls a cart between two towns |
| 6 | Tanning, flax, wool if present | 0.9 | Works with and without a wool mod |
| 7 | Riding and breeding elk | 0.8 | A knight patrols on elkback |
