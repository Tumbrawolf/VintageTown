# Prompt: bring back the woodcutter fixes from the `first-line` branch

Paste everything below the line into the other chat.

---

There's work in this repo that never reached `main`. On 2026-12-18 another chat committed a whole line of
work as one commit, `a8562c5` ("Towns that build, work, walk and talk"). It grew from the first commit
(`cb0a227`), apart from the line that is now `main`. On 2026-12-21 `main` was moved to the GitHub line and
that commit was left out. It now sits on a **local branch, `first-line`** (not pushed). It's about 22,000
lines over about 160 files.

**Don't merge `first-line` into `main`.** The two lines have different designs and different decision
numbers: `first-line`'s DESIGN.md has its own decisions 1 to 147, which clash with main's. Read its files
with `git show first-line:<path>`, and port the pieces asked for here into main's own structure. Use main's
walker (`Core/Walking`), `JobToday`, `pace`, `WindingDown`, `Deliverable` and `DepositWhereItBelongs`. Keep
the tree-seed keeping you just added (decision 390). Give anything ported a new decision number in main's
DESIGN.md.

## Now: the woodcutter fixes (the user reports too few seeds and floating leaves)

`first-line`'s woodcutter has these fixes; main's doesn't. Compare with
`git diff main first-line -- VintageTowns/Integration/Ai/AiTaskTownWoodcutter.cs VintageTowns/Integration/TreeFinder.cs`.

1. **Always replant** (the user asked for this on 2026-12-17: "even if out of seeds let them replant").
   `Replant`:
   - plant a `sapling-{wood}-free` even with no matching `treeseed-{wood}` in the bag, and use a seed only
     when there is one;
   - also plant where the spot holds something replaceable (`Replaceable >= 6000`, such as tall grass), not
     only air;
   - check for a null sapling block before using it.

   Together with decision 390, this fixes "lack of extra seeds".
2. **Clear the forestry area when no tree is ready** (first-line decision 122). A `Step.Clear`: when
   `FindTreeFor` returns nothing, at most every 20 s, find the nearest clutter in the forestry columns.
   Then walk to it, clear it, and pick up the drops like a felled tree's. The clutter covers:
   - bushes and shrubs;
   - **floating leaves**: leaf clumps left by a neighbouring crown after felling. `TreeFinder.KeepOwnLeaves`
     leaves those standing by design, so they hang in the air;
   - leftover logs.

   It needs two files from `first-line`:
   - `Integration/Clutter.cs`, with `Kind`, `Nearest`, `Clear`, `Describe`, `KeyOf`, `ForestryColumns`,
     `FloatingLeaves` and `LeftoverLogs`. `MaxLeaves` is 40 and `MaxLogs` is 12, so whole trees are never
     taken for clutter.
   - `Integration/Bushes.cs`, with `IsLeaves`, `IsBush` and `Clump`.

   Mark clutter it can't reach as unreachable for a while, as trees are. In `first-line` the builder also
   tidied clutter off town land when idle (`Clutter.TownColumns`, `Walkways`). Main has no builder yet, so
   leave that out but note it for 0.1c-2.
3. **Trees it can't reach don't hide the rest** (`TreeFinder.FindTreeFor`). Drop the unreachable trees
   *before* `Take(25)`, not inside the loop. Otherwise a lake of unreachable trees nearby means it never
   looks at the reachable ones further away. When every tree is unreachable, the reason should be: "the
   trees can't be reached (it'll try them again in a few minutes)".
4. **No path to a tree or clutter: hop there.** This applies within 48 blocks, behind the
   `TeleportWhenStuck` setting, and never to an underground spot. Use `FreeSpotNear`. Main's walker may
   already handle being stuck. If so, check that the woodcutter doesn't just give up on a tree across water
   or up a cliff, and skip this point.
5. **`SafeBreak`** (`Integration/SafeBreaking.cs`): `BreakBlock` wrapped in a try/catch. When it throws (the
   game's chiselled blocks do when no player breaks them), it removes the block with `SetBlock(0)` and a
   neighbour update, and warns at most once a minute. In `first-line`, every NPC block break used it.
   Consider using it for main's woodcutter, farmer, gatherer and digger breaks.

**About "multiple trees going at once":** the felling code (`GetTree(..., trimToThisTree: true)`, breaking
top-down) is the same in both lines, so merging didn't change this. By design, every log of the same kind
joined to the trunk goes with it, so trees whose trunks or branches touch fall as one. If the user sends a
case with coordinates or a time, read the `felling took N ms for M blocks` line. If it's really two separate
trees, look at how `GetTree` collects joined logs (it shouldn't follow a neighbour's trunk down to the
ground).

**Tests:** add a dev or core test for each of the following:
- replanting with no seed in the bag;
- a floating leaf clump and a bush in the forestry area being cleared;
- reachable trees found beyond unreachable ones.

Then update TEST-CHECKLIST.md with in-game checks for the same, build, and test as main's process says.

## Later: what else is on `first-line` (for the roadmap, not now)

When main's roadmap reaches one of these, read `first-line`'s version first. It's working, tested code,
around 130 dev-test checks, that can be ported or used as a reference.

- **Builder (0.1c-2):**
  - `Integration/Ai/AiTaskTownBuilder.cs`, `Integration/Building/BuildPlan.cs`, `Designs.cs`,
    `TownPlanner.cs` and `Crafting.cs`;
  - 13 designs in `assets/vintagetowns/config/designs/`: tiny hut, hut, house, barn, inn, smithy, kiln, well,
    workshop, storehouse, plaza, bloomery, charcoal yard;
  - `buildrecipes.json`, and the scaffold block and shape;
  - `Core/LandMap.cs` (lots: building, road and margin ownership so plans don't overlap).

  Lessons it learned:
  - fill foundations only up to floor level;
  - keep roads out of footprints;
  - a loop-breaker for two plans that undo each other;
  - dig and fill from the rim, up to 10 deep;
  - reach 7 blocks across and 5 up and down.
- **Rescue:**
  - `Integration/Ai/Stranding.cs`: people stuck in holes or caves get out on their own.
  - Lesson: only count natural rock or soil overhead or around as "stuck"; never rescue someone out of an
    upper room; follow ladders; land only on natural ground, never a roof.
- **Doors:** `Integration/DoorKeeper.cs` holds doors open while people pass and shuts them after.
- **Jobs:**
  - miner and prospector: `AiTaskTownMiner.cs`, `AiTaskTownProspector.cs`, `MinePlanner.cs`,
    `Prospecting.cs`;
  - digger pits: `DigPlanner.cs`;
  - smith and ironworks (bloomery, charcoal): `AiTaskTownSmith.cs`, `AiTaskTownIronworks.cs`, `Smithing.cs`,
    `Ironworks.cs`, `smithing.json`;
  - potter: `AiTaskTownPotter.cs`, `Blocks/TownKiln.cs`;
  - innkeeper: `AiTaskTownInnkeeper.cs`;
  - guard: `AiTaskTownGuard.cs`, `TownDefence.cs`.
- **Town life:**
  - families and children: `Families.cs`, `AiTaskTownChild.cs`, `townchild.json`;
  - newcomers and growth: `TownGrowth.cs`, `AiTaskTownArrive.cs`, `Core/JobChooser.cs`;
  - storm shelter: `AiTaskTownShelter.cs`;
  - founding with a charter: `TownFounder.cs`, `Items/ItemTownCharter.cs`;
  - town signs: `TownSigns.cs`;
  - simulation while away: `TownSimulator.cs`.
- **Players:**
  - standing and membership: `Core/Standing.cs`, `TownPlayers.cs`;
  - notice board with orders: `Blocks/BlockNoticeBoard.cs`, `Client/GuiDialogNoticeBoard.cs`,
    `Net/BoardPackets.cs`;
  - parcels and blueprints: `Items/ItemParcel.cs`, `Items/ItemBlueprint.cs`, `Building/BlueprintCopy.cs`;
  - a conversation window, opened by right-clicking a townsperson: `TownTalk.cs`, `Client/GuiDialogTalk.cs`,
    `Net/TalkPackets.cs`;
  - a town overview window with tabs: `TownWindow.cs`, `Client/GuiDialogTown.cs`.

  These need names that don't clash with main's `TownWindow.cs`.
- **Walking:** main has its own path-finder. `first-line`'s (`Ai/TownPathfinder.cs`, `Ai/TownWalker.cs`) is
  only a reference, for example for its tests in `DevTestPaths.cs`: corner, door 10/10, stairs, a 5-block
  drop, road over farmland, a pond, a ladder tower, a long path.
- **Docs:** `first-line`'s `docs/DESIGN.md`, `README.md` and `docs/IN-GAME-TESTING.md` explain each of the
  above.

Don't push `first-line` or delete it unless the user says so.
