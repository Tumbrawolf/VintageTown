# Open Questions: engine checks

Things described from memory or partial docs that need verifying in-game or in the source
before the design relies on them. Design questions live in [DESIGN.md](DESIGN.md).

- [x] **Game version:** 1.22.7 (.NET 10).
- [x] **Entity simulation range:** confirmed on 1.22.7: with no player nearby, entities in a loaded chunk stay `Inactive` and their AI doesn't run. Setting `Entity.AlwaysActive = true` **before** spawning makes them `Active` (AI runs). Setting it after spawning has no effect. Catch-up simulation stays the plan for normal play.
- [x] **Movement:** with a player nearby, townspeople walk, path to chests and beds, eat and sleep (confirmed in-game 2026-12-16). On a test server with no players, nothing moves even when `Active`, so automated tests can't cover walking.
- [x] **Room detection in play:** a bed counts only while its room is enclosed; breaking a wall drops it, repairing restores it (confirmed in-game). Town data survives save and reload.
- [ ] **`KeepLoaded` chunks:** memory and CPU cost of a pinned 3×3 area on a dedicated server.
- [ ] **Doors in room detection:** closed door = wall? open door = exit?
- [ ] **Room size limit (14³):** confirm the current value and how other mods patch it.
- [x] **Exact block codes (1.22.7, from the game's asset files; checked by the self-check):** `log-grown-*`, `log-placed-*`, `log-resin-{wood}-ud` / `log-resinharvested-{wood}-ud` (pine, acacia; regrows after 168 in-game hours), `crop-{type}-{stage}`, `sapling-*`, `farmland-*`, `skep-{material}-{empty|populated}-{side}`.
- [ ] **Berry ripeness:** 1.22 berry bushes are `fruitingbush-{wild|grown}-{type}-{cover}` with no ripe variant in the code; ripeness must live in the block entity. Find where.
- [ ] **Skep harvesting:** what happens to the skep in vanilla?
- [ ] **Breeding and crowding:** does vanilla stop breeding when animals are crowded?
- [ ] **Axe felling from an NPC:** does calling the axe's "block broken with" method with a non-player entity fell the whole tree?
- [ ] **Breaking blocks with no player:** right drops for ores, crops and logs?
- [ ] **Quern and barrel sealing:** what's the cleanest hook for an NPC?
- [ ] **Animal butchering:** reading the harvest drop table without a player.
- [ ] **Dialogue and activity systems:** both exist in 1.22.7 (`assets/survival/config/dialogue` and `config/activitycollections`). Still to check: how open they are to mods.
- [x] **Chunk borders:** an entity spawned just across a chunk border into an unloaded chunk disappears from `GetEntityById` (it's unloaded with its chunk). Town areas must be loaded as a whole.
- [ ] **Console commands on a test server:** stdin commands didn't run when the server was started with redirected input during automated testing; check in-game or find the right way to script them.
