# Families and children

The plan for the first families (PLANNER.md section 7), with Jess's later choices. Steps 1, 2, 3 and 5 are built; childhood (step 4) is not.

## Decided
- **Couples.** Any two adults who aren't related can pair up over time. A child comes only to a couple, and every couple can have
  one; a same-sex couple takes one in.
- **Family names.** Everyone has one from the start, founders and newcomers too. A couple takes one of the two, and their children
  carry it.
- **A house of their own.** A hut is reserved to the family. Nobody else is given a bed in it.
- **Growing up** takes one game year. It is set to a season (0.25) while testing, by the server setting `ChildGrowsUpInYears`.
- **Childhood:** small children play and keep near home; older ones do light work near town.
- **Newcomers still arrive** alongside births.
- **Grown children move out:** to the longhouse until they pair, then to their own hut.
- **Old age and death** come later, not with this build.
- A child comes when the family has its house, a free bed and stored food, and nobody has gone hungry lately. One small child per
  couple at a time.
- Hunger never kills a child. The family leaves instead.
- Settings: `Families` (on), `ChildGrowsUpInYears`, `MaxTownPopulation` (0 = no limit).

## Steps, in build order
| # | Step | Done when |
|---|---|---|
| 1 | **Couples and names:** pairing, a family name on the name tag and in the town window | Two founders become a couple after a while |
| 2 | **Family house:** a couple asks for a hut; it is theirs; they move out of the longhouse | The pair sleeps in their own hut, and nobody else does |
| 3 | **Birth and the child:** the game's child model, named, with a bed; eats half as much | A child appears in a well-fed town and sleeps at home |
| 4 | **Childhood:** play near home, then gathering and hauling from halfway | A child is seen playing, later carrying |
| 5 | **Growing up:** swaps to an adult, keeps the name, takes the job the town most lacks, leaning to a parent's | The child goes to work |

## How each part works
- **Age** is counted from the birth date, so it stays right while the town is unloaded.
- **The child** is its own creature type using the game's `villager-child` model, which has the same animations as the adults. At
  grown-up age it is replaced by an adult with the same name, family and bed.
- **A hut** has 4 beds: the couple and two children. A third waits until one has left.
- **Children** are never sent far, never guard or fight, are left out of the job planner until halfway, and run indoors from danger.
- **Checks for loops and crowding:** a couple asks for one hut only once; a hut that stands empty because its family left goes to
  the next couple before another is built.

## Later
Old age and death, inherited traits, friendships, families leaving or staying together in hard choices (decision 265).
