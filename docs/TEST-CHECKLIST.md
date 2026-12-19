# Test Checklist: 0.1a

> For branch `0.1a-planner`, which includes the fixes. About 45 minutes; parts 1 to 3 take 20 and matter most.
> Note anything odd, even small. If something breaks, `server-main.log` is the most useful thing to send.

## Before you start

- [ ] **Back up any world you care about.** The save format changed, and older builds can't read it after.
- [ ] Push or save anything on your PC that isn't on GitHub yet (`git status`).
- [ ] `git fetch`, then `git checkout 0.1a-planner`
- [ ] Close the game, run `.\deploy.ps1`, start the game, and make a **new creative world**.

## 1. Does it load? (5 min)

- [ ] The world opens without errors.
- [ ] `/vt selfcheck`. **Write down every failure.** Some item names in the new `goods.json` are from memory:
      dry grass, reeds, saplings, compost and the powders are the likeliest to be wrong.

## 2. A town and its things (10 min)

Build a closed room with 2 beds, and put a chest outside with bread, berries and a fly agaric.

- [ ] `/vt town create Test`, then spawn 3 people: `/vt npc spawn Test`
- [ ] `/vt town info Test` shows 2 beds and 1 storage. Two people have a bed.
- [ ] Add a **second chest** with food. `/vt town scan Test` still says 1 storage: that one is yours.
- [ ] Look at it, `/vt town give Test`. Now it says 2.
- [ ] Kill someone who has a bed. `/vt town info Test`: they're gone, the third person has the bed, and the
      history says they died.

## 3. Eating (5 min)

- [ ] `/vt npc hungry Test`. They walk to a chest and eat. Nobody eats the fly agaric.
- [ ] They eat several berries but only a piece or two of bread.
- [ ] **Time away:** put plenty of food in the town's chests, at least 2 stacks of bread. Check
      `/vt town ledger Test`, then add 10 days to the clock with the game's `/time add` command. Wait a few
      seconds and check again: it should show about 10 fewer days of food, and nobody binges.
- [ ] The same with only a little food: it stops when 3 days' food is left.

## 4. Ledger and plan (10 min)

Add some logs, seeds, an axe and a hoe to the town's chests.

- [ ] `/vt town ledger Test`: counts match the chests, and food is split by kind.
- [ ] After a day or more, it shows what's going up or down.
- [ ] `/vt town plan Test`: does its first choice make sense to you?
- [ ] Take all the food out. The plan switches to food at once.
- [ ] Put it back, then set the date to late autumn. It should want much more food than in spring.
- [ ] Are the winter dates it gives about right for that place?

## 5. Going away and back (10 min)

- [ ] Fly 1,000 blocks off, add 5 days, and fly back. Beds and chests are all still listed.
- [ ] Save, quit and reload. Everything is as it was.

## 6. Things we couldn't settle without the game

Only if you feel like it. Each answers a ⚠ in the docs.

- [ ] **Doors:** shut a solid door on someone inside. Are they stuck? Do drifters get in?
- [ ] **Crude door:** does a room with one count as enclosed? We expect not.
- [ ] **Thatch:** does a thatch roof count as enclosed?
- [ ] Can a hay bed, a crude door, thatch and rammed earth be made with stone tools only?
- [ ] Put a townsperson near a boat. Anything interesting?

## What to send back

The self-check failures, anything that didn't match, and what you thought of the plan's advice. That last one
decides whether the planner is ready to start handing out jobs.
