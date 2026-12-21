# Compatibility Rules

Vintage Towns targets the newest game version (1.22 line, .NET 10) and must stay easy to
update when the game changes. These rules apply to all code. When a rule has to be broken,
note why in the code and in the "Known fragile spots" list below.

## 1. Keep game-facing code in one place

- All direct calls into the game's API go through our own **integration layer**
  (`VintageTowns/Integration/`): work adapters, world queries, entity spawning, room lookups.
- Town logic, planning and simulation (`VintageTowns/Core/`) never call the game directly. They talk
  to our own interfaces, and they keep working as long as the integration layer is fixed up.
- When a game update breaks something, the fix should be in the integration layer only.

## 2. Prefer public API; patch as a last resort

Order of preference:
1. **Public API** (documented classes, events, interfaces).
2. **Saved attribute data** to read block entity state (have it write its attributes, read
   the keys), instead of private fields. This is the same data the game saves to disk, so
   it changes less often.
3. **Reflection**, wrapped in a helper that checks the member exists and fails soft.
4. **Harmony patches**, only when there's no other way.

Every Harmony patch and reflection use:
- lives in `VintageTowns/Integration/Patches/` (or a clearly named helper),
- checks its target exists at startup,
- **fails soft**: logs a warning and turns off that one feature instead of crashing,
- is listed under "Known fragile spots" below.

## 3. Data, not hard-coded values

- **Block and item codes** (`log-grown-*`, crop stages, ripe variants) live in JSON
  config/assets, matched with wildcards, not written into C#.
- **Jobs, building designs, traits, herd policies** are defined in JSON assets, so many
  changes after a game update need no recompiling.
- Other mods' blocks can be supported by adding JSON, not code.

## 4. Startup self-check

On server start, the mod checks every assumption it makes about the game:
- configured block/item codes exist,
- reflected members and patch targets exist,
- required behaviors and classes are registered.

Each failure logs a clear warning naming the feature affected; the rest of the mod keeps
running. `/vt selfcheck` reruns it and prints the results, so testing a new game version
starts with one command.

**Implemented:** `Integration/SelfCheck.cs`. Block/item code groups come from
`assets/vintagetowns/config/gameids.json`, each checked automatically. New checks (reflection
targets, patch targets) register with `SelfCheck.Add(feature, name, check)`, and code asks
`SelfCheck.IsAvailable(feature)` before using a feature.

## 5. Our own saved data is versioned

- Every saved structure (towns, NPCs, standing, knowledge) carries a **schema version**.
- Loading old data runs **migrations** step by step to the current version.
- Never remove or renumber saved fields; add new ones and migrate.
- Network packets use explicit, never-reused field numbers.

## 6. Version declaration

- `modinfo.json` declares the **minimum** game version we need (e.g. `"game": "1.22.0"`).
- No upper bound, so the mod isn't blocked from loading on a newer game version for no
  reason. Breakage is caught by the self-check instead.

## 6b. Releases

**[Jess] Private until 1.0** (decision 360): the mod stays private while it grows and is published only at the finish. Until
then builds go to the testers by `deploy.ps1` and the GitHub repository. Publishing needs the 1.0 work: balance, performance,
settings, translations and the compatibility check.

## 7. Testing new game versions

- Try each new **pre-release** early, on a copy of a test world: build, run `/vt selfcheck`,
  then a short smoke test (town loads, NPCs work, a building gets built).
- Record what broke and how it was fixed in the changelog, to spot patterns.
- Keep a test world with a known town state for repeatable checks.

## 8. Build setup

- Compile against the installed game's DLLs, found through the `VINTAGE_STORY`
  environment variable, never copies checked into the repo.
- Reference only the game assemblies we need, with `Private=false` so they're never
  bundled into our mod.

## Known fragile spots

Every place we break rules 1–3 goes here: what it touches, why there was no better option,
and what to check after a game update.

| Where | Touches | Why | Check after update |
|---|---|---|---|
| `Integration/Entities/EntityTownsperson.cs` | Subclasses the game's `EntityVillager` | Gives townspeople the villager's body, clothing, personality animations and voice for free | Townspeople spawn, look dressed, and animate; `/vt selfcheck` passes; hitting one doesn't log an exception and they die at 0 health (`EntityVillager.OnHurt` assumes the activity behaviour, so `EntityTownsperson` skips it when that's missing) |
| `assets/vintagetowns/entities/townsperson.json` (client section) | Copied from `survival/entities/humanoid/villager.json` (1.22.7), paths pointed at `game:` | Entity files can't inherit from another entity | Diff against the new villager.json; check animations play |
| `townsperson.json` attributes | `game:villageraccessories-{gender}` outfit config, `game:config/dialogue/villager` | Reuses vanilla clothing and dialogue | Self-check "Villager outfit config"; NPCs aren't naked |
| `Integration/NpcSpawner.cs` | `Entity.AlwaysActive` (dev test only) | Lets AI run on a test server with no players | Dev test shows state "Active" |
| AI tasks | `AiTaskBase` constructor `(EntityAgent, JsonObject, JsonObject)` and `pathTraverser.NavigateTo_Async` | Core of vanilla AI in 1.22 | Build errors on update point here |

| `Integration/TreeFinder.cs` | `ItemAxe.FindTree` (leaves only) and the `treeFellingGroupCode` block attribute (wood) | The tree's wood is found by our own search over connected logs/branchy leaves of the same felling group; the game's search supplies leaves | Self-check "Axe tree logic"; dev test reports 0 floating wood after felling a big tree |
| `Integration/Ai/AiTaskTownWoodcutter.cs` | Codes `game:sapling-{wood}-free`, `game:treeseed-{wood}`, sounds `game:sounds/block/chop1-3`, `game:sounds/effect/treefell`; animation `hit` | Replanting and feedback | Self-check "Sapling and tree seed codes"; replanting works |
| `Integration/Entities/EntityTownsperson.cs` | `RightHandItemSlot` of the dressed humanoid (villager inventory) holds the axe | Shows the tool in hand and saves it with the entity | `/vt town info` shows "holding Axe" after a reload |

| `Integration/Ai/AnimationUtil.cs` | Villager animation manager renames animations by personality ("sleep" runs as "balanced-lie") | `StopAnimation("sleep")` doesn't stop it, so we record what a start produced and stop that | Townspeople get up after sleeping and stop the chop animation; dev test logs "Anim after tracked stop: []" |
| `Integration/TreeFinder.cs` (felling) | `IBlockAccessor.BreakBlock` and leaves' `testForDecay` event | Breaking blocks the normal way lets loose leaves decay and drops items like the axe does | No floating leaves after felling |

| `Integration/Blocks/BlockWorkMarker.cs` | `Block.DoPlaceBlock` / `OnBlockRemoved` overrides; textures `game:block/wood/debarked/oak`, `game:block/cloth/linen/green` | Markers report placement/removal; look built from vanilla textures | Self-check "Forestry marker block"; marker renders with a green flag |

| `Integration/FieldPlanner.cs`, `Ai/AiTaskTownFarmer.cs` | `BlockEntityFarmland` (`HasRipeCrop`, `GetCrop`, `Nutrients`, `TryPlant`, `OnCreatedFromSoil`), `BlockCrop.CropProps`, codes `farmland-dry-{fertility}`, `crop-{type}-1`, `seeds-{type}`, `soil-{fertility}-*`, `GetClimateAt(..., ForSuppliedDate_TemperatureOnly, ...)` | Same steps as the game's hoe and seed planting; forecast for frost | Self-check "Farmland, crops, seeds and hoes"; farm dev test |

| `Integration/GatherFinder.cs`, `Ai/AiTaskTownGatherer.cs` | `IHarvestable` on the berry bush behaviour (`SetHarvested(null, ...)`), codes `tallplant-*-normal-*` / `-harvested-`, `mushroom-*`, `loosestick-*`, `loosestones-*`, `looseflints-*` | Harvesting the way a player does, without a player | Self-check "Berry bushes can be harvested"; gather checks in the dev test |
| `Ai/AiTaskTownFarmer.cs` (water, fertilise) | `BlockWateringCan.Get/SetRemainingWateringSeconds`, `CapacitySeconds`; `BlockEntitySoilNutrition.WaterFarmland`, `Nutrients`; item attribute `fertilizerProps {n,p,k}` | The game's own watering and fertiliser numbers | Self-check "Watering cans and fertiliser"; farm checks in the dev test |
| `Integration/AreaHighlighter.cs` | `IWorldAccessor.HighlightBlocks` (server to client), highlight slots 4710-4733 | Outlines without client code | Holding a marker shows outlines |

| `Integration/TownFood.cs` | `GetNutritionProperties` (satiety, health); `BlockContainer` | What's edible and how filling it is; meals in pots and bowls are skipped | Townspeople eat bread and berries, not poisonous mushrooms |
| `VintageTownsModSystem.cs` (waking towns) | `GlobalConstants.DefaultSimulationRange` | Same range at which the game lets creatures move | Come back after a few days: stores are lower, nobody binges |

**Already adapted:** 1.22 marks `Entity.ServerPos` obsolete; the code uses `Entity.Pos`.
