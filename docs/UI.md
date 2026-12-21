# The player's screens

> Status: **plan (2026-12-21).** **[Jess]** marks decided lines. Rule behind all of it: **where possible, put things in the UI
> and not in chat text or typed commands** (decision 317). The `/vt` commands stay underneath for scripts and the console.

## 1. The town screen

- **[Jess] One window with tabs** (decision 342): Overview, People, Plan, Needs, Knowledge, History, Standing. It already has
  scrollable text (`TownWindow.cs`); tabs and real controls come on top.
- **[Jess] Opened in the world, not by a hotkey** (decision 343): you open it by using something that belongs to the town,
  such as the notice board or the town's fire. A hotkey is for admin and debugging only (today's Ctrl+Shift+T test menu).
- Players see words, never numbers (STANDING.md); admins can see the numbers.

## 2. Notices

**[Jess] Only urgent things go in chat** (decision 344): danger and deaths get a short chat line. Everything else stays in the
UI (the town screen's History tab and the notice board).

## 3. First time

**[Jess] Nothing guided** (decision 345): players learn by exploring. The handbook pages (decision 284) are there if they
look. No tutorial, no pop-ups.

## 4. The test menu

**[Jess] Kept for admins** (decision 346): the test menu stays as an admin and debug tool, hidden unless the player has the
privilege, with its buttons for the checks, time and the pathfinder tests.

## 5. Other windows already decided

Tech tree (KNOWLEDGE.md), herd window and pen signs (ANIMALS.md), person window and home plaque (DEPTH.md), notice board
(FIRST-HOURS.md), handbook (decision 284), trade stalls (TRADE.md).

## 6. Still open

- Which in-world object opens the town screen in a camp with no notice board yet (the fire?), whether maps carry markers for
  towns and ruins, and how a window looks on small screens or other GUI scales.
