# Handover: planning chat to Code chat

> Written 2026-12-19, at the end of a long planning session. Read this first, then DESIGN.md, PLANNER.md and
> TEST-CHECKLIST.md. Delete this file once it's out of date.

## Where things stand

- **Branch:** `0.1a-planner` holds everything. `planning-docs` and `0.1a-fixes` are earlier steps, already
  included in it. `main` is still the first commit from 17 December.
- **Planned:** every release from 0.1 to 0.9, plus morale, animals, talk, first hours, remembrance, servers and
  art. 173 numbered decisions in DESIGN.md.
- **Written since `main`:**
  1. Fixes: eating by how filling food is, time away, deaths, owned beds and storage, partly loaded towns,
     poisonous mushrooms. Saved data went from schema 1 to 2.
  2. `/vt town ledger`, `/vt town plan` (advice only), `/vt town give`, `/vt town adopt`.
  3. `Core/Simulation` and `Core/Moods.cs`: tested, but **not used by the mod yet**.
- **Checked:** `tools/CoreTests` passes. `tools/TypeCheck/check.sh` finds no mistakes against the game's public
  1.22.7 source.
- **In-game test (2026-12-20):** built against the real 1.22.7 DLLs and run through TEST-CHECKLIST.md parts 1
  to 5 on a second PC (game at `%APPDATA%\Vintagestory`, repo at `D:\vs`). Self-check 40/40; saving and reloading
  through real protobuf works. Three bugs fixed: townspeople couldn't die, a meal before the time-away catch-up
  ate 2 extra days, and `/vt town plan` vanished from chat (a bare `>` breaks VTML). Jess judged the plan's advice
  fine; see PLANNER.md section 10.
- **Still not checked:** opening a world saved by an older build (migration 1 to 2 on a real save), and
  checklist part 6 (doors, crude door, thatch, stone tools, boats). Jess's unpushed design answers weren't on the
  second PC; if they exist, they're on the first one.

## Do this first

1. **Look for unpushed work on the PC before switching branches:** `git status`,
   `git log --oneline origin/main..HEAD`, `git stash list`, `git branch -a`. Jess answered some design questions
   in an earlier chat that never reached GitHub: the cult's price, how far apart founded towns must be, how long
   children take to grow, the miner, and paying for escorts. If notes turn up, show them to Jess. They may
   differ from decisions 77, 94, 95, 97 and 98, and Jess decides which wins.
2. Back up `%APPDATA%\VintagestoryData\Saves`. Older builds can't properly read worlds saved by this one.
3. `.\deploy.ps1` with the game closed. The game is expected at `A:\Vintagestory` (`VINTAGE_STORY`).
4. Work through TEST-CHECKLIST.md with Jess, one part at a time, reading the game's logs after each.

## Likeliest to go wrong

| Where | Why |
|---|---|
| `config/goods.json` | Some item codes were written from memory: `drygrass`, `cattailtops`, `papyrustops`, `sapling-*`, `compost`, `powder-*`. `/vt selfcheck` names the wrong ones |
| Old worlds loading | Migration 1 to 2 is tested on plain objects, not a real save |
| New saved fields | `TownData` 13 to 17, with dictionaries inside `LedgerDay`; never through real protobuf |
| `TownFood.CatchUp` | Runs when the clock jumps 24 hours or more, or after a day with no player within the simulation range |
| `TownBooks.SeasonAt` | Reads a year of temperatures once a day per town. Check it isn't slow, and that the winter dates look right |
| `EntityTownsperson.Die` | Should report a death exactly once |

## What to learn from the test

- Is the advice from `/vt town plan` sensible? That decides whether the next step can start.
- Real numbers to replace guesses in `SimConfig.cs` and `Adviser.cs`: how much a field plot yields, how fast
  people work, and satiety of common foods. `PlotsPerPerson = 35` comes only from the simulation.
- The door, thatch and crude-door questions in part 6 of the checklist.

## Next step after the test

**The planner hands out jobs** (PLANNER.md section 10, step 4), with mood, work speed and rallying from
`Core/Moods.cs` (MORALE.md section 6, step 1). `/vt npc job` becomes an override that pins a job.
`Adviser.JobChanges` already works out the changes; nothing applies them yet. Keep it behind a setting until it's
been seen working.

## Facts about the game worth knowing (1.22.7 source)

- The pathfinder treats a closed door as a wall, and nothing opens doors for creatures. `Block.Activate` works
  without a player. An open solid door still seals a room by default; a crude door never does.
- Crude doors can fall off when toggled. Decision 92 says never for townspeople, so avoid the game's own roll.
- `EntityBehaviorHarvestable.GenerateDrops` needs a player and would crash for a townsperson.
- Pit kilns use real fire and can spread it; firepits have no such code.
- The townsperson's base class already inherits the game's trader code.
- No carts exist in the game, and its sheep give no wool.
- 1.23 is in pre-release. Decision 93: stay on 1.22.7 until it's stable.

## Working with Jess

- **Check the docs before asking.** Nearly everything is decided. Only ask about real gaps or conflicts.
- When there are real gaps, Jess likes being prompted with a few choices at a time.
- Log each new decision in DESIGN.md with the next number, and update the plan it belongs to.
- In the docs, **[Jess]** marks a decided line. Everything else is a proposal that Jess has seen but not
  necessarily agreed to, including nearly all numbers.
- Say plainly what was tested and what wasn't.

## Still undecided

- Who makes the new models (ART.md).
- Whether to support the Cartwright's Caravan mod or build our own cart. Its licence hasn't been checked.
- Whether a longhouse can be extended, or a second one built (BUILDER.md).
