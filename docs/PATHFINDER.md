# Pathfinder

> Status: **plan, in progress (2026-12-21).** For build 0.1b "Climbs" (ROADMAP.md, decisions 250 and 309). **[Jess]** marks
> decided lines. The builder (BUILDER.md) can't be built until townspeople can climb and move safely, because current NPC
> pathing is messy.

## 1. What it is for

Townspeople walk to chests, beds, fields, trees and building sites. The game's own pathfinder is fine for short flat trips but
weak with ladders, doors and several floors, and it treats a closed door as a wall (TECHNICAL-FOUNDATIONS.md, OPEN-QUESTIONS.md).
The builder needs to climb scaffolding, work on a structure and come down again without getting stuck or hurt.

## 2. Approach

**[Jess] Our own pathfinder and walker** (decision 313). A* over our own view of the blocks, with the NPC driven step by step
along the route. We don't patch the game's pathfinder (no Harmony on its internals), so a game update doesn't break it.
The pathfinder logic lives in `Core` against a small interface (`IWalkWorld`: is this block solid, a ladder, a door, water),
so it can be tested with no game; the `Integration` layer reads the real blocks and moves the entity.

## 3. Moves

**[Jess] Everything below is a move the walker can plan and carry out** (decision 314):

| Move | Notes |
|---|---|
| **Ladders and scaffolding** | Climb up and down; right hand-over at the top and bottom; scaffolding is our own block |
| **Stairs, slabs and steps** | Up and down stairs, half blocks and one-block steps without hopping oddly |
| **Doors and gates** | Open and close on the way; never get shut in or out. `Block.Activate` works for non-players |
| **Drops, gaps and water** | Step down a few blocks safely, cross short gaps by plank, wade shallow water only as a last resort (a wet step costs 12, a dry one 1, so detours of about a dozen blocks per wet step are preferred), avoid deep water and lava |
| **Narrow walkways** | Follow a 1-wide path or beam without stepping off |
| **Edges and pits** | **[Jess] Never walk off edges or into pits** unless the move is a planned safe drop |

## 4. When an NPC is stuck

**[Jess] Retry, then reroute, then rescue** (decision 315):
1. Retry the move once.
2. Plan a new route around the problem (mark the failed step as blocked for a while).
3. If still stuck after a time, rescue: move them to the nearest safe walkable spot, **never onto a roof**, and log it.
Giving up the task is the last step, and it releases their reservations so the planner can choose something else.

## 5. Testing

**[Jess] All four** (decision 316), **and through the UI, not typed commands** (decision 317): each is a button in the test menu
(Ctrl+Shift+T) with its result in a window, and the matching `/vt` command stays underneath for scripts.
- **A walk test:** the "Walk here" button sends the chosen person to the block you are looking at; a window reports success,
  time and steps (`/vt npc walk <town> <name> <x y z>` does the same).
- **A test obstacle course:** a button that builds a course (stairs, ladder, door, drop, scaffold, gap, narrow walkway) at your
  feet to run people through.
- **Unit tests on a fake world:** `tools/CoreTests` runs the route-finding on small made-up block grids.
- **A debug view:** shows the planned path and where it failed (particles or markers), toggled by a button in the menu.

Per the build rule, it is tested as a whole in one in-game session once built (decision 311).

## 6. Routes and roads

**[Jess] Roads are strongly preferred** (decision 318): people take a road even if it is a long way round, when one is near, so
a town looks alive along its streets. Roads cost much less than open ground in the route search. Long trips are planned in
segments of loaded land and replanned as chunks load (the walker never plans through unloaded land).

**Tilled soil and other blocks a little under full height (15/16):** standing on one, the next full block up is just over a block higher and people get stuck trying (seen in play, farmers at the farm edge). Marked `Low` in the adapter. The planner allows that step only at a high cost (so it prefers any gentler way), and when a person stalls on it for a second the walker sets them onto the block (a hop), so tilled land is never a dead end.

## 7. Traffic

**[Jess] All four** (decision 319):
- **Step around people:** avoid walking through other townspeople, players and animals; wait or sidestep on narrow paths.
- **Queue at ladders and doors:** one at a time on a ladder or through a 1-wide door, the rest wait.
- **Avoid danger:** route around known monsters, fire, lava and unlit pits; stop and flee when a threat appears (DANGER.md).
- **Make way for carts and herds:** move to the side of a road for caravans and animals (the wide roads, decision 287).

## 8. Who uses it

**[Jess] All townspeople, all jobs** (decision 320). Every walking task (work, eating, sleeping, builders) goes through it, so
behaviour is consistent. The game's pathfinder is no longer used for townspeople.

## 9. How it looks

**[Jess] All four** (decision 321): natural speed and gait, with proper climbing and door animations; no corner cutting
(walk around corners and fences); a little sideways variation on wide roads so people don't all take the same line; and
smooth turns and stops, with no visible jitter at doors or standing stuck.

## 10. Choices made for the build

- **[Jess] Scaffolding uses the game's own ladders** (decision 322): the builder places the game's crude ladders (and planks)
  as scaffolding, free (`FreeScaffolding`) and removed afterwards. No new block is needed, so `Core` only has to know the
  game's ladder codes (`gameids.json`; crude, rope and wooden ladders).
- **[Jess] A setting falls back to the game's pathfinder** (decision 323), default off: owners can switch townspeople back
  to it if there are problems on their server.
- **[Jess] The game's own animations** (decision 324): reuse the villager's walk and the player's climb and use animations
  where the model allows; add new ones later (ART.md).
- **[Jess] The first proof in game** (decision 325): a person leaves a room through a closed door, walks to a chest, then
  back to bed.

## 11. Build order for 0.1b

| # | Step | Done when |
|---|---|---|
| 1 | **Core route-finding** on a fake world (`IWalkWorld`): walk, step up and down, drop, ladder, door, water; edge and pit safety; road costs. Unit tests in `tools/CoreTests` | Tests cover each move, narrow walkways and refusing edges and pits |
| 2 | **World adapter:** read real blocks (ladders, stairs, slabs, doors, gates, roads, water) using codes from `gameids.json`; self-check lines for them | `/vt selfcheck` passes for the new codes |
| 3 | **The walker:** drive the NPC along the route, with gait, climbing, opening and closing doors, no corner cutting | A person walks a flat route, climbs a ladder and uses stairs |
| 4 | **First proof:** through a closed door to a chest, and back to bed | The person gets out, fetches and returns, with the door closed behind them |
| 5 | **Stuck handling:** retry, reroute, rescue to the nearest safe spot, never onto a roof | A person boxed in by a pit is rescued and the log says so |
| 6 | **Traffic:** step around people, queue at ladders and doors, avoid danger, make way for carts and herds | Two people on a narrow walkway or ladder wait and pass without falling |
| 7 | **Scaffolding from the game's ladders:** place, climb, work, remove | A person builds a wall section from a ladder scaffold and comes down |
| 8 | **Switch all walking tasks** to the walker, roads preferred, with the fallback setting | The existing jobs (farmer, gatherer, woodcutter, eat, sleep) all run through it |
| 9 | **Test tools in the menu:** Walk here, the obstacle course, the path debug view, results in a window | Each button works from the test menu |
| 10 | **One in-game test session** of the whole build (TEST-CHECKLIST part 9) | The checklist passes, and anything odd is logged |

## 12. What is built so far (0.1b, built 2026-12-21, untested in game)

| Step | State |
|---|---|
| 1 Core route-finding (`Core/Walking`) | **Built and tested** (about 35 checks in `tools/CoreTests`) |
| 2 World adapter (`Integration/Walking/GameWalkWorld.cs`) | Built; reads blocks into cells, road blocks from `gameids.json` |
| 3 Walker (`TownWalkers.cs`) | Built: game's traverser for ground steps, our own climbing, doors opened ahead and closed behind |
| 4 First proof | Test menu: the hut with a door in the course |
| 5 Stuck handling | Built: retry, reroute (avoid the failing step), rescue to the nearest safe spot |
| 6 Traffic | **Built and tested** (queues at ladders and doors, stepping round, beam crossings; tilled-soil edge hops). Details: one person at a time on a ladder or through a door (the rest wait, up to 12 s); people in the way get 1.2 s, then a sidestep route (up to 3 per walk, never dropping off an edge), then the walker pushes on after 4 to 7 s. **Narrow ways (a beam, a one-wide corridor): townspeople do not block each other** (decision to follow: they may overlap for a moment; this stopped the head-on standoffs and loops seen in play; `TownspeoplePassOnNarrow` in `TownWalkers`). Players and animals still block, and the direction reservation and back-off below are kept in the code but switched off while this is on. Before that, narrow ways were reserved by direction like a ladder: people going the same way follow in, people going the other way wait at the entrance until it is clear (up to 12 s), so nobody meets head-on. **People ahead going the same way are a queue:** wait behind them (no backing off, no sidestep, no turning back). **Someone standing still on it** (arrived, or working) is asked to step aside to a wide spot off the route, and the blocked person waits; players and animals can't be asked, so people wait for them. As a backup, **if two walkers do meet there** there is no pushing past and no sidestep: after 1.5 s the lower id backs off to the nearest wide spot, waits 3.5 s and sets off again; the other waits (up to 20 s). Fairness: each give-way scores a point against that person until they next arrive, and the person with fewer points yields first (the id only breaks ties) **Not built:** avoiding danger (waits for DANGER.md) and making way for carts and herds (no carts or herds yet). Test button: Send everyone to looked-at |
| 7 Scaffolding from ladders | **Not built:** waits for the builder |
| 8 Switch all walking tasks | Built; tested in the menu and in everyday work (gathering, tilling); **on by default** (`OwnPathfinder` setting, menu toggle to fall back to the game's); `WalkTo` in `AiTaskTownBase` uses it when on |
| 9 Test tools | Built: walk, course, path marks, on/off, log (menu section Walking) |
| 10 In-game test | **Passed** (TEST-CHECKLIST part 9: course, ladder, beam, drops, doors, no route, stuck, toggle); everyday work confirmed in part 8 with gatherers and farmers on the new pathfinder |

Guesses that the test will confirm or fix: that the game's traverser accepts our waypoints, that moving a person up a ladder by
setting their position looks right, that the door toggle works for non-players, and how the block shapes are classified.

## 13. Still open

- How a path is scored in detail (turn costs, ladder cost, how much a road discounts), and the chunk-safe way to read blocks
  quickly. Both are for the code, with numbers tuned in the test session.
