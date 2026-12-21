# Art and Sound

> Status: **draft (2026-12-19).** What each release needs to look and sound right, and where it could come
> from. Nothing here blocks code: every item has a stand-in. **[Jess] Use the game's own models for now** (decision 251); who makes new ones is decided once the mod is playable.

**Sizes:** S = an evening · M = a few evenings · L = a project of its own. Rough guesses for someone who knows
the game's model tool.

## 1. What we can use as it is

**Animations already on the townsperson** (from the game's villager), many unused so far:

| We have | Good for |
|---|---|
| Walk, run, lie, die, hurt, idle, look around | Everyday life |
| Sit on floor, edge, chair, at a table | Evenings, meals, meetings |
| Hold, drink from and sit with a mug | Feasts, the fireside |
| Hoe | Farming; a stand-in for digging |
| Hit | Felling, mining and smithing, as a stand-in |
| Spear attack | Hunting, defense |
| Hold with both hands | Hauling |
| Hold a torch | Night watch |
| Spindle, pipe, juggling, hurdy-gurdy | Clothier, elders, games and music |

**Also from the game:** villager and trader clothes, talking sounds by mood, all animals and elk, blocks for
every building planned, signs, lanterns, tools, weapons, fire and smoke.

## 2. What has to be made

| Release | Needed | Size | Stand-in until then |
|---|---|---|---|
| **0.1** | Material pile | S | A basket or stacked blocks |
| | Stakes and string for a building outline | S | Sticks or fence posts |
| | Grave marker, wooden | S | A sign |
| | Mod icon | S | Plain text |
| | **Children** | M to L | A townsperson at 60 to 75% size |
| **0.3** | Notice board | S | A sign on a post |
| | Deed | S | A parchment |
| | Market stall | M | Table and cloth blocks |
| | Town screen look | M | The game's own windows |
| **0.4** | Carrying a hurt person | M | Both hands held, person shown lying |
| | Bandaged or weak pose | S | Sit on floor |
| | Cage for captives | S | Fence blocks |
| **0.5** | **Cart, with wheels that turn** | L | Walkers with packs; or support a cart mod |
| | Elk harness | M | None shown |
| | Road markers | S | Stacked stones |
| **0.6** | Mining and smithing motions | M | Hit |
| | Stone grave markers | S | Wooden ones |
| **0.7** | Monuments, 3 or 4 | M each | Built from blocks |
| **0.8** | Banners for each town | M | Coloured cloth |
| | Riding pose for townspeople ⚠ | M | Leading the elk on foot |
| **0.9** | Shrine, cult marks, offerings | M | Built from blocks |
| | Festival decorations | M | Lanterns and flowers |

**Most worth doing well:** children, the cart, and the grave marker. Players will look at those up close.

### Children
Shrinking an adult looks wrong near the face and hands, and clothes may not line up ⚠. Try it first, since it
costs nothing. A proper child model needs its own head and proportions, and clothes to fit, which is why it's
the largest item in 0.1. Children can wear plain built-in clothes to avoid that.

### Cart
Another mod already adds carts (Cartwright's Caravan). Options: make our own; use theirs when it's installed;
or ask its author. Check its licence before using anything from it.

**[Jess] Support Cartwright's Caravan if its licence allows** (decision 252); build our own cart if it doesn't.

**Checked 2026-12-21 (decision 361):** the mod's page states **no licence** and links no source, so we treat it as all rights reserved.
**Our own cart is the default.** Cartwright's support is an optional extra only: detect it if installed and let our caravans
use its carts, **copying none of its code, assets or patches and never bundling it.** It is listed for game 1.22.0 to 1.22.6
and patches base-game and other mods' data, so check it on 1.22.7 before relying on it. Contacting the author is Jess's call.

## 3. Sound

| Release | Needed | Could come from |
|---|---|---|
| **0.1** | Work: chopping, digging, building, hoeing | The game's own |
| | Murmur of talk, by mood | The game's villager voices |
| | Children's voices | The same, pitched up ⚠ |
| **0.3** | Evening by the fire: humming, a tune | The game's instruments |
| | Gathering, burial: low voices | New, S |
| **0.4** | Alarm: a horn or bell | New, S |
| **0.5** | Cart wheels | New, S |
| **0.8** | Distant fighting | The game's own, mixed |

Keep it sparse, to suit the tone: wind, work, a cough, now and then a tune.

## 4. Words

Writing is art too, and the largest job by far: about 600 lines for 0.3 (TALK.md), plus names, grave lines,
notices and letters. Names need a check so none look silly on a headstone.

## 5. How to make them

- The game's own **VS Model Creator**, or Blockbench with its Vintage Story plugin.
- Build on the villager's skeleton, so clothes and animations keep working.
- Put everything under `assets/vintagetowns/`, and never copy the game's files into it unless there's no
  other way (COMPATIBILITY.md).
- Note where each file came from and its licence as it's added.
