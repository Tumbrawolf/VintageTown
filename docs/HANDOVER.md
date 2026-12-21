# Handover

> Last updated 2026-12-21, at the end of the first in-game test and the start of job assignment. Read this first,
> then DESIGN.md, PLANNER.md and TEST-CHECKLIST.md. Delete this file once it's out of date.

## Where things stand

- **Branches** (all on GitHub, `origin`; as of 2026-12-21 `main` holds everything, and the older branches are included in it):
  - `0.1a-jobs` is the **newest** and holds everything. **Start here.** It adds the planner handing out jobs.
  - `0.1a-planner` is the same minus job assignment. It's the version that was tested in game (parts 1 to 5).
  - `0.1a-fixes` and `planning-docs` are earlier steps, already included in both. `main` is still the first
    commit from 17 December.
- **Planned:** every release from 0.1 to 0.9, plus morale, animals, talk, first hours, remembrance, servers and
  art. 176 numbered decisions in DESIGN.md.
- **Tested in game (2026-12-20, branch `0.1a-planner`, TEST-CHECKLIST parts 1 to 5):** the mod builds against the
  real 1.22.7 DLLs, self-check passes 40/40, towns, beds, storage, eating, time away, the ledger, the plan, going
  away and back, and save and reload all work. Jess judged the plan's advice fine.
  Bugs found and fixed: townspeople couldn't die (the game's `EntityVillager.OnHurt` crashed on them), a meal
  before the time-away catch-up ate 2 extra days, and `/vt town plan` vanished from chat (a bare `>` breaks the
  game's chat markup, VTML; never put `<` or `>` in chat text).
- **Written but NOT tried in game: the planner handing out jobs** (branch `0.1a-jobs`, TEST-CHECKLIST part 7).
  It's behind the setting `PlannerAssignsJobs`, **on by default** (set it to false to turn it off). Core tests cover the rules (86 pass); nothing
  has run it in the game. See "Job assignment" below.
- **Still not checked:** opening a world saved by an *older* build (migration 1 to 2 on a real save), the new
  saved person and town fields through a real save, and TEST-CHECKLIST part 6 (doors, crude door, thatch, stone
  tools, boats). Jess said part 6 can wait.

## Windows and the test menu (tried in game 2026-12-21, works)

- `/vt town info`, `ledger` and `plan` open in a scrollable window (`Integration/TownWindow.cs`). The server sends the
  text over the mod channel `vintagetowns`; the client draws it as rich text, so `<`, `>` and `&` are escaped there.
  The console still gets plain text. Chat is no longer the place for long answers.
- **Ctrl+Shift+T** or the client command `.vtmenu` opens a test menu (`Integration/TownMenu.cs`): Town, Person and Job
  fields and buttons for the `/vt` commands. Each button just sends the command as the player, so new commands only
  need a line in the `Sections` table there.

## Two projects and helping (written 2026-12-21, NOT tried in game)

See PLANNER.md "Two projects and helping" and TEST-CHECKLIST part 8. `Core/Planning/Helping.cs` holds the rules (tests
in `tools/CoreTests`); `TownPlanner.HandOutDuties` applies them; `AiTaskTownBase.JobToday` is what the work tasks read.
New saved fields: person 18 to 20 (`DutyJob`, `DutyDay`, `DutyNeed`), town 20 to 22 (`SmallPlanNeed`, `DutyDay`,
`DutyEmergency`). Next: builder and crafting jobs, so shelter, tools and storage get more than supply work.

## Job assignment

Decisions 174 to 176: main jobs only (helping comes later); mood comes from food, beds and the memory of a death
for now; "at most once a season" means 27 days, a quarter of a 108-day year.

With `PlannerAssignsJobs` true (the default), for each loaded town, about once per game hour:
- `TownPlanner.Run` (new, `Integration/`) brings moods up to today and applies `Adviser.JobChanges`. People with
  no job, or doubled up, take the jobs the town lacks. It writes a history line and a server-log line.
- **Pinned jobs:** `/vt npc job Test Bram farmer` now pins (the planner never moves them); `... Bram auto`
  hands the job back. `NpcData.JobPinned`, `JobSetDay`.
- **Once a season:** `Adviser.CanChangeJob`. Empty jobs are never held back, and a death since a job was set frees
  it to fill the gap (`TownData.LastLossDay`). Pinned and recently changed people claim their slots first.
- **Mood:** `Core/Morale.cs` on top of `Core/Moods.cs`. Daily; food (days short), bed or not, and a death
  memory (-100 shared out, halving every 14 days). A new person's nature and steadiness are rolled the first time.
  Work speed follows mood (the AI tasks multiply their work timers by `pace`); a low mood can mean a day off;
  nobody skips work when food is under 5 days (`TownData.Rallying`). `/vt town info` shows the mood line.
- **Saved data:** person fields 10 to 17 (and the new `MoodMemory`), town fields 18 and 19. All start at zero,
  because protobuf doesn't write a zero. Keep it that way for new fields.
- **To try it:** TEST-CHECKLIST part 7. It's on by default; to turn it off add `"PlannerAssignsJobs": false,` to
  `%APPDATA%\VintagestoryData\ModConfig\vintagetowns.json` with the game closed.
- **Next after it's seen working:** make it default on, then helping (PLANNER.md section 4), then MORALE.md
  step 2 (variety, favourite foods, feasts, evenings by the fire). Nothing in the planner yet knows about firewood,
  materials, or what players give versus what the town makes.

## Do this first (on a new PC)

1. **Look for unpushed work on that PC before switching branches:** `git status`,
   `git log --oneline origin/main..HEAD`, `git stash list`, `git branch -a`. Jess answered some design questions in
   an earlier chat that never reached GitHub: the cult's price, how far apart founded towns must be, how long
   children take to grow, the miner, and paying for escorts. They **weren't on the PC used for the 2026-12-20
   test**, so they're probably on the first PC. If notes turn up, show them to Jess. They may differ from
   decisions 77, 94, 95, 97 and 98, and Jess decides which wins.
2. Install the .NET 10 **SDK** (the runtime alone isn't enough) and Git for Windows. Clone
   `https://github.com/Tumbrawolf/VintageTown` and check out `0.1a-jobs`. The first push needs a GitHub sign-in in
   a normal terminal (Git opens a browser window); a tool that can't show that window will fail with
   "terminal prompts disabled".
3. Back up `%APPDATA%\VintagestoryData\Saves`. Older builds can't properly read worlds saved by this one.
4. Set `VINTAGE_STORY` to the game folder (1.22.7). On the first PC it's expected at `A:\Vintagestory`; on the
   second it was `%APPDATA%\Vintagestory`, set per command:
   `$env:VINTAGE_STORY = "$env:APPDATA\Vintagestory"; .\deploy.ps1`. Close the game first: it locks the DLL.
5. Work through TEST-CHECKLIST.md with Jess, one part at a time, reading the game's logs after each. After a test
   run, the useful logs are `%APPDATA%\VintagestoryData\Logs\client-chat.log` (what Jess saw), `server-main.log`
   (errors, with stack traces) and `client-debug.log`.

## Practical notes

- **[Jess] Where possible, put things in the UI, not chat text or typed commands** (decision 317). Long answers go in the
  scrollable window, test actions are buttons in the test menu (`Integration/TownMenu.cs`), and explanations belong in
  handbook pages. Keep the `/vt` command underneath for scripts and the console.

- `tools/CoreTests` (`dotnet run` in that folder) runs the rules without the game; run it before every commit.
  Files use CRLF line endings; keep them.
- Commit messages from PowerShell: write them to a file as UTF-8 **without a BOM** and use `git commit -F`, or use
  Git Bash with a heredoc. Piping a here-string to `-F -` failed, and `Set-Content` adds a BOM.
- To read the game's own source for a question (what does `EntityVillager.OnHurt` do?), the pinned commits are
  listed in `tools/TypeCheck/check.sh`; raw files can be fetched from `github.com/anegostudios`.
- The game's `/time add 10 days` and `/time setmonth apr` are the quickest ways to test seasons and time away.
  A jump of 24 hours or more triggers the town's time-away catch-up.

## Likeliest to go wrong

| Where | Why |
|---|---|
| Part 7, everything | The planner, moods and pinned jobs have never run in the game |
| Saved fields | `NpcData` 10 to 17 and `TownData` 18 and 19 are new; `TownData` 13 to 17 did survive a real save and reload |
| Old worlds loading | Migration 1 to 2 is tested on plain objects, not a real save (a new world logs "Migrated ... 1 to 2" on nothing; harmless) |
| `config/goods.json` | Fine on 1.22.7: every item code matched. Recheck after a game update with `/vt selfcheck` |
| `TownBooks.SeasonAt` | Worked, and winter dates looked right at the spawn. Reads a year of temperatures once a day per town |
| Time away with little food | It stops at a 3-day reserve, so people come back hungry and eat that reserve. By design; Jess may want it changed |

## What the test showed (for tuning)

- 10 days away with plenty of food used about 9.6 days of food (whole pieces only).
- A full meal after `/vt npc hungry` is about a day's food (500 satiety). Berries are worth 60 to 90 each.
- The plan in late autumn: food wants about 52 days (winter, 42 days left). In April the Food line disappears
  (nothing short). In winter it still suggests a farmer and gathering, and calls food "secure" for growth at 15
  days; Jess accepted both as they are.
- Still to measure: how much a field plot yields, how fast people work. `PlotsPerPerson = 35` comes only from
  the simulation.

## Facts about the game worth knowing (1.22.7 source)

- The pathfinder treats a closed door as a wall, and nothing opens doors for creatures. `Block.Activate` works
  without a player. An open solid door still seals a room by default; a crude door never does.
- Crude doors can fall off when toggled. Decision 92 says never for townspeople, so avoid the game's own roll.
- `EntityBehaviorHarvestable.GenerateDrops` needs a player and would crash for a townsperson.
- The game's `EntityVillager` assumes the activity behaviour exists. `EntityTownsperson` overrides `OnHurt` to skip
  it. Anything else inherited from the villager that assumes it is a risk; see COMPATIBILITY.md.
- Chat text is VTML: a bare `<` or `>` silently drops the whole message.
- Pit kilns use real fire and can spread it; firepits have no such code.
- The townsperson's base class already inherits the game's trader code.
- No carts exist in the game, and its sheep give no wool.
- 1.23 is in pre-release. Decision 93: stay on 1.22.7 until it's stable.

## Working with Jess

- **Check the docs before asking.** Nearly everything is decided. Only ask about real gaps or conflicts.
- When there are real gaps, Jess likes being prompted with a few choices at a time.
- Log each new decision in DESIGN.md with the next number (next is 177), and update the plan it belongs to.
- In the docs, **[Jess]** marks a decided line. Everything else is a proposal that Jess has seen but not
  necessarily agreed to, including nearly all numbers.
- Commit each checked fix as you go, one commit per fix. Ask before pushing.
- Say plainly what was tested and what wasn't.

## Still undecided

- Decided 2026-12-21 (decisions 251 to 254): game's own models for now; support Cartwright's Caravan if its licence
  allows (**checked: no licence stated, so own cart by default and optional support with no copied code**, decision 361); a longhouse is extended or a second built, by site; no pot in a new town's starting chest.
- The answers lost on the first PC were re-confirmed 2026-12-21 (decisions 256 to 258). Work now stops at 18:00 in the
  design (decision 255), but the code still works until 20:00: **to change** (`bedtimeHour` in the work tasks' config,
  and a new evening step for cooking and the fire). **[Jess] The code change waits for the evening cooking and fire step** (0.1d, decision 352). Town spacing 1500 is a setting that does not exist in this version
  yet (`TownSpacing`), to add with world generation.
