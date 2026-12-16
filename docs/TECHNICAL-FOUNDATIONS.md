# Technical Foundations

What Vintage Story's engine and modding API make possible for NPCs.
This file is **design-neutral**: it records what we can build on, not what the mod is.
Game design lives in [DESIGN.md](DESIGN.md). Items marked ⚠ need checking in-game or in
the source; see [OPEN-QUESTIONS.md](OPEN-QUESTIONS.md).

## NPC control

- **JSON layer:** entity files list behaviors; `taskai` runs AI tasks with priority,
  slots (0–7, one active task per slot), cooldowns, animations and emotion-state conditions.
- **C# layer:** custom AI tasks (`AiTaskBase`, registered with `AiTaskRegistry`),
  custom behaviors and entity classes, and starting/stopping tasks at runtime through the
  task manager.
- **Pathfinding:** built-in A* plus path traversers. Fine for short trips; weak over
  long distances, ladders, doors and multiple floors. Expect to add our own route planning.
- **Humanoids:** vanilla trader code shows inventories, outfits and dialogue. Newer
  versions have a JSON dialogue system and an activity system for scheduled behavior ⚠.
- **Harmony patching** is available for vanilla code with no hook.
- **No built-in high-level AI** (behavior trees, planners). Build our own if needed.

## Rooms and interior spaces

- **`RoomRegistry.GetRoomForPosition(pos)`** returns a room with: bounding box, a mask of
  blocks inside the room, exit count, skylight counts, cooling-wall counts, small-room flag,
  and whether any chunk was unloaded.
- **Fully dynamic:** worked out from the current blocks when queried, cached per chunk,
  and cleared when blocks change. Player-built and world-generated spaces are treated alike.
- **No change event:** listen for block place/break and re-query.
- **Size limit:** larger than 14×14×14 inside is not a room ⚠ (patchable; other mods do).
- **Not provided:** item tracking per room, connected rooms. Both can be built: scan the
  room's blocks and block entities, find item entities in its bounds, and link rooms through
  doors/openings into a graph.

## Chunk loading and offline simulation

- Chunks load around players and unload after players leave; unloaded chunks cost nothing
  and run nothing.
- **`ChunkLoadOptions.KeepLoaded`** keeps a column loaded until `UnloadChunkColumn()`.
- ⚠ Entities likely stop their AI when no player is within simulation range, even in a
  loaded chunk.
- **Catch-up simulation** is how vanilla handles absence (crops, firepits): store the last
  update time, then apply elapsed time on load. The cheapest way for NPCs to "keep working".
- Idle loaded chunks are fairly cheap in RAM ⚠; the cost comes from tick listeners, random
  ticks and entity AI.

## What NPCs can detect

Everything comes from the world as code reads it: block codes and variants, block entity
data, entity attributes.

| Area | Readable data |
|---|---|
| Trees | Saplings (block entity) → full tree at once; `log-grown-*` vs `log-placed-*` (confirmed 1.22.7) |
| Resin | `log-resin-*` vs `log-resinharvested-*` (pine, acacia); harvested logs turn back after 168 in-game hours |
| Bees | `skep-{material}-{empty\|populated}-{side}`; block entity state, nearby flower count |
| Crops | `crop-{type}-{stage}`; farmland moisture and nutrients |
| Berries | 1.22: `fruitingbush-*`; ripeness is not in the block code ⚠ |
| Animals | Species, gender, age, generation, pregnancy, breeding progress, health, milking time |
| Feed and eggs | Trough and henbox block entities |
| Storage | Container inventories, ground storage, dropped item entities |

- **Hidden data:** many block entity fields are private. Reading their saved attribute
  tree is more update-proof than reflection.
- **Boundaries:** land claims exist and can be checked per position. NPCs aren't players,
  so claims don't stop them automatically. Zones, ownership tags and reservations are ours to build.

## How NPCs can interact

1. **Entity-based APIs called directly:** tool use, axe felling ⚠, tool wear, lighting
   things, breaking blocks with a null player (drops still spawn ⚠).
2. **Machines that run on their own:** fill the inventory and let them work (firepit,
   cooking pot, kilns, bloomery, forge, troughs). Barrel sealing and the quern need a hook ⚠.
3. **Player mini-games** (smithing, knapping, clay forming) and butchering: skip the
   mini-game, use the recipe, keep the real inputs, tools, heat and time.

- **Avoid fake players:** many systems assume a real connected player.
- **Adapter pattern:** one handler per block type behind a shared interface, plus a generic
  inventory fallback, so other mods' blocks can be supported.
- **Looks:** humanoids render held items; animations, particles and sounds sell the work.

## Performance rules

- Scan small areas a little per tick; keep lists of known targets.
- Update on block events rather than rescanning.
- Use time for timed resources (resin regrowth, crop stages) instead of polling.
- Spread NPCs across ticks; run high-level logic every few seconds, not every tick.

## References

- Source: `vsapi`, `vsessentialsmod`, `vssurvivalmod` (anegostudios on GitHub)
- [API docs](https://apidocs.vintagestory.at/)
- [Modding wiki](https://wiki.vintagestory.at/Modding:Entity_Behaviors)
- Mods with related ideas, worth studying for technique: Settlement (Heartwood),
  VS Village, NDL Villagers, Room Tools, Configurable Room Size
