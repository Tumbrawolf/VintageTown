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
| **Drops, gaps and water** | Step down a few blocks safely, cross short gaps by plank, wade shallow water, avoid deep water and lava |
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

## 10. Still open

- A setting to fall back to the game's pathfinder (not chosen), how a path is scored in detail, and animation assets for
  climbing and doors (ART.md; stand-ins first, decision 251).
