# Vintage Towns

A Vintage Story mod about living NPC towns. Design in progress; first playable slice underway.

- [Design](docs/DESIGN.md): what the mod is, every decision, and links to the plan for each part
- [Technical foundations](docs/TECHNICAL-FOUNDATIONS.md): what the engine allows
- [Compatibility rules](docs/COMPATIBILITY.md): keeping the mod easy to update for new game versions
- [Roadmap](docs/ROADMAP.md): what comes in each release
- [Open questions](docs/OPEN-QUESTIONS.md): engine details to verify
- [Art and sound](docs/ART.md): what each release needs
- [Test checklist](docs/TEST-CHECKLIST.md): what to try in game now
- [Handover](docs/HANDOVER.md): where things stand and what to do next

## Requirements

- Vintage Story **1.22.7** or newer
- **.NET 10 SDK**
- Environment variable **`VINTAGE_STORY`** pointing at the game folder (here: `A:\Vintagestory`).
  Restart your editor/terminal after setting it.

## Project layout

```
VintageTowns/                 the mod project
  Core/                       town logic and data; never calls the game directly
    Data/                     saved data (versioned, protobuf)
    Persistence/Migrations.cs upgrades old saved data
    TownRegistry.cs           all towns in the world; bed assignment
    Needs.cs                  hunger and sleep times (timestamp-based, works while unloaded)
    Jobs.cs                   job codes
    Moods.cs                  how people's spirits work (not used by the mod yet)
    Reservations.cs           short claims on work targets so people don't collide
    WorkAreas.cs              pairs corner markers into work areas
    Farming.cs                crop rotation, soil quality order, frost check
    Planning/                 the ledger, seasons, and the planner that advises (changes nothing yet)
    Simulation/               town planner and day-by-day simulation of sleeping towns (not used by the mod yet)
  Integration/                everything that talks to the game
    Entities/                 the townsperson entity class
    Ai/                       town AI tasks (eat, sleep, woodcutter, farmer, gatherer)
    GameIds.cs                named block/item code groups (from JSON)
    SelfCheck.cs              startup checks of our assumptions about the game
    TownScanner.cs            tracks which beds and storage belong to a town and can be used
    TreeFinder.cs             finds trees a woodcutter may fell
    FieldPlanner.cs           picks the next field job (harvest, water, fertilise, plant, till, level, soil)
    GatherFinder.cs           finds things to gather in gathering areas
    AreaHighlighter.cs        outlines areas while a player holds a marker
    TownBooks.cs              counts stores and reads the season for the planner
    TownFood.cs               what townspeople eat, and catching up after time away
    TownStorage.cs            taking from and putting into town storage
    MarkerService.cs          links work-area marker blocks to towns
    Blocks/                   the work-area marker block
    NpcSpawner.cs             creates and spawns townspeople
    TownsSaveStore.cs         save/load in the world save
    Commands.cs               /vt admin and debug commands
    TownWindow.cs             scrollable window for /vt town info, ledger and plan (server sends text, client draws it)
    TownMenu.cs               test menu of buttons for the /vt commands (Ctrl+Shift+T or .vtmenu)
    DevTest.cs                automated smoke test (only with VINTAGETOWNS_DEVTEST=1)
  assets/vintagetowns/
    config/gameids.json       block/item code patterns; fix names here after game updates
    config/goods.json         how the ledger sorts goods
    config/names.json         townsperson names
    entities/townsperson.json the townsperson entity (built on the game's villager)
    blocktypes/workmarker.json work-area markers (one variant per job)
    lang/en.json
  VintageTownsModSystem.cs    entry point
tools/CoreTests/              tests for town logic that need no game (dotnet run)
tools/TypeCheck/check.sh      checks the mod against the game's public source, without the game
tools/TownSim/                runs the town planner and simulation without the game
CakeBuild/                    packaging (builds the release zip)
docs/                         design and technical docs
```

## Build

```powershell
dotnet build VintageTowns\VintageTowns.csproj
```

## Test in the game

Build and install into the game's Mods folder (close the game first; it locks the DLL):

```powershell
.\deploy.ps1
```

This replaces only `%APPDATA%\VintagestoryData\Mods\vintagetowns`. Then start the game normally
and use a test world. Use `-ModsFolder <path>` (or set `VINTAGE_STORY_MODS`) for another Mods folder.

Alternative without installing: the **Client**/**Server** launch profiles (Visual Studio, Rider,
VS Code) load the mod straight from the build folder. Don't use both at once, or the mod loads twice.

## Check without the game

```bash
dotnet run --project tools/CoreTests      # town logic
tools/TypeCheck/check.sh                  # names and types against the game's 1.22.7 source (Git Bash on Windows)
cd tools/TownSim && dotnet run -c Release -- 640 morale
```

The simulation takes a number of towns and a topic: `all`, `tune`, `leaving`, `century`, `raids`, `trade`, `tech`,
`leaders`, `war`, `character`, `morale`, `hunting`, `graves` or `stories`. Results are written up in the docs.

## Package a release

```powershell
.\build.ps1
```

Produces `Releases\vintagetowns_<version>.zip`, ready to drop into a `Mods` folder.

## Commands (admin)

| Command | What it does |
|---|---|
| `/vt selfcheck` | Rechecks the mod's assumptions about the game and lists results |
| `/vt town create <name>` | Creates a test town centered on your position and scans it |
| `/vt town list` | Lists towns |
| `/vt town info <name>` | Beds, storage, and each townsperson's hunger, bed and position |
| `/vt town scan <name>` | Rechecks the town's own beds and storage (also happens every in-game hour) |
| `/vt town ledger <name>` | What the town has in store, how long the food lasts, and how it's changing |
| `/vt town plan <name>` | What the town would do next and why. Advice only: nothing is changed |
| `/vt town give <name>` | Gives the town the bed or storage container you're looking at |
| `/vt town adopt <name>` | Gives the town every enclosed bed and storage container around it |
| `/vt town remove <name>` | Removes a town |
| `/vt npc spawn <town> [male\|female]` | Adds a new townsperson at your position |
| `/vt npc job <town> <person> <job>` | Gives someone a job: `woodcutter`, `farmer`, `gatherer`, or `none` |
| `/vt npc hungry <town>` | Debug: makes everyone in the town hungry |
| `/vt debug ai` | Toggles logging of AI decisions to the server log |

## Trying the first townspeople

1. Build a small enclosed room (no gaps) with a bed inside, and put a chest with some food
   (berries, bread…) nearby.
2. Stand in the middle and run `/vt town create Testville`. It reports the beds and storage it found.
   A bed only counts if its room is fully enclosed. Everything found now belongs to the town;
   beds and chests you add later are yours until you use `/vt town give` or `/vt town adopt`.
3. Run `/vt npc spawn Testville` a couple of times.
4. Watch: they wander and idle. `/vt npc hungry Testville` sends them to the chest to eat.
   At night (20:00–06:00) they walk to their bed and sleep.
5. `/vt town info Testville` shows their state; `/vt debug ai` logs their decisions.

## Trying the woodcutter

1. Make a town near some trees (`/vt town create`) with a storage chest, and put an axe in the chest.
2. `/vt npc job <town> <person> woodcutter`.
3. Mark where they may cut: from the creative inventory, place two **Forestry markers** at opposite
   corners of an area (at most 64 blocks apart, within 96 blocks of the town). Chat confirms the area's size;
   `/vt town info` lists areas and any marker still missing its partner. Without a forestry area, woodcutters
   only cut outside the town itself (more than 24 blocks from its center, up to 40).
4. The woodcutter fetches the axe, walks to the nearest grown tree it may cut,
   chops it down, collects logs, sticks and seeds, replants it if a matching seed dropped, and brings
   everything to storage. Works 06:00–20:00; eating and sleeping come first.
5. `/vt town info <town>` shows what they're holding, carrying and doing.

They leave alone: trees on claimed land and anything touching placed (player) logs. Trees with
resin are left for resin harvest, except inside forestry areas, where everything is cut. Felling takes the whole tree: every log and branch joined to the
trunk (big trees with several trunk legs come down as one), plus its leaves; where crowns of
neighbouring trees overlap, each leaf goes with the nearest wood. Goods that don't fit in their bag (16 slots) stay on the ground; the woodcutter comes back for
them (for up to 15 minutes) and delivers full loads until the pile is gone. Giant trees (an old kapok
is ~18,000 blocks) come down whole.

What counts as one tree: all wood (logs, branch leaves) joined to the trunk. Trunk legs standing
within 5 blocks of each other whose wood joins within 8 blocks of the ground are one tree (giant
trees with buttress legs); trees whose branches only touch higher up are split, each branch going to
the trunk it grows from. Known limits:
- Two trees so close that their trunks fuse near the ground count as one and come down together.
- If a tree reaches into unloaded land or past the search limits, it's left alone rather than cut in part.
- A tree touching placed logs is left alone, but other building blocks (planks, stone, ladders,
  torches) against a tree don't stop it from being cut.

## Trying the farmer

1. Place two **Farm markers** (creative inventory, yellow flag) at opposite corners of the field,
   standing on the ground. The field's level is the block under the lower marker.
2. Put a hoe, seeds (and optionally soil) in town storage.
3. `/vt npc job <town> <person> farmer`.

The farmer works the most urgent job first:
1. **Harvest** ripe crops (and clear dead ones); produce goes to storage, seeds stay in its bag.
2. **Plant** empty farmland. Crop rotation: the crop that feeds on the nutrient the plot has most
   of, avoiding what grew there last. Only crops that the temperature forecast says will ripen
   before frost damages them (with a 25% margin). Pumpkins and rice are skipped.
3. **Till** soil into farmland (needs a hoe; the hoe wears).
4. **Level** the field: dig away soil, gravel or sand above the field level.
5. **Fill** dips and water at field level with soil from storage.
6. **Lay better soil**: if storage has soil better than a plot's, it replaces it (before planting).

Also, ahead of planting and tilling:
- **Water** dry plots that have a crop (moisture below 35%), with a watering can from storage,
  refilled at the nearest water within 24 blocks of the field.
- **Fertilise** a growing crop short of the nutrient it needs, or an empty plot short of all of
  them (below 30), using what's in storage that gives most of that nutrient (compost, bone meal,
  potash, saltpeter).

Stone, wood, buildings, chests and the markers themselves are worked around.

## Trying the gatherer

1. Place two **Gathering markers** (purple flag) at opposite corners of an area.
2. `/vt npc job <town> <person> gatherer`.

The gatherer picks, nearest first: ripe berries (the bush stays), reeds and cattails (the root
stays and regrows), mushrooms, loose sticks, stones and flint, and any item lying on the ground in
the area. It brings full loads, or the last one, to storage.

## Seeing areas

Hold any work marker: that job's areas near you show as coloured outlines (green forestry,
yellow farm, purple gathering), and markers still missing their partner show in red.

## Automated test (developers)

Setting `VINTAGETOWNS_DEVTEST=1` makes the server run every test scenario side by side in a
cleared patch at the world spawn (eating, sleep animation, the farm, gathering, a big oak next to
an oak, two touching acacias, a giant kapok), each with its own small town. Workers are placed
next to their work because nothing walks without a player nearby. After about 3 minutes it logs a
`RESULT PASS/FAIL` line per check and shuts down. Run it against a throwaway data folder
(`--dataPath`) so it never touches a real world.

`tools/townrun.ps1` runs the new-town test below for hours and keeps the world, logs and
checkpoints in `testruns/`; running it again carries the same town on.

`VINTAGETOWNS_DEVTEST=town` instead founds one new town at spawn and leaves it alone with nobody
near, logging `[VintageTowns Soak]` lines each minute for `VINTAGETOWNS_DEVTEST_MINUTES` (default 90).
The server needs `PassTimeWhenEmpty` on, or time stands still:

```
VintagestoryServer.exe --dataPath <empty folder> --addModPath VintageTowns/bin/Release/Mods
    --addOrigin VintageTowns/assets --withconfig="{ PassTimeWhenEmpty: true, Ip: '127.0.0.1', Port: 42999 }"
```
