# Testing 0.2 in game

Use a **new world** in creative mode, so you can fly and skip time. The mod is installed.

The log is `%APPDATA%\VintagestoryData\Logs\server-main.log`. It gives positions as absolute numbers; the in-game map
counts from spawn, which in a default world is 512000, 512000. So 512300, 511800 on the map reads as 300, -200.

## 1. Towns placed in the world

1. Make the new world and wait a minute or two.
2. Search the log for `founded at`. Each line is a town, with what it was started as.
3. Fly to one that was started built up.

**Expect:** buildings, people with family names, a fenced graveyard with a sign on each grave, and a longhouse or
library with a bookshelf.

## 2. Books and the leader

1. Right-click the bookshelf.
2. Find the person whose name tag says "leader". Right-click them with an empty hand.

**Expect:** the shelf opens a window of books. The leader offers a list, and taking one gives you a readable book with
its author's name. A library, where there is one, has a table and three shelves.

## 3. The towns window

1. Type `/towns`.

**Expect:** the towns you have been to, each with distance and direction.

## 4. Ruins

About one scattered town in six is a ruin, and only some worlds have one near.

1. Search the log for `a ruin, worn`.
2. Fly there.

**Expect:** gaps in roofs and walls, grass indoors and saplings in the older ones. It should look worn, not blown apart.

## 5. People leaving a starving town

1. Pick a town. Take all the food out of its chests, vessels and cellar into your own inventory.
2. Skip a day at a time with `/time add 1 day`, and stay nearby for a few minutes after each.

**Expect:** after two or three days someone leaves. Chat says so, and they walk out of town and are gone. About one in
four never leaves. The town history (`/vt town info <name>`, History tab) says why.

If you leave even one day's food in the stores, nobody should leave.

## 6. Outcast camps

1. Follow someone who leaves with no other town near: their camp is 150 to 300 blocks off, the way they walked.
2. Or search the log for `outcast camp` and fly to one of the far ones.

**Expect:** a fire, lean-tos with hay beds, people sitting with their names (some marked "(rough)"), a storage vessel
under a hay block, and six turnip plots. Right-click a camper and they say a line.

## 7. Camps in winter

1. Give a town near a camp plenty of food: more than a winter's worth for everyone.
2. Make sure its longhouse has a spare bed.
3. Skip forward to autumn with `/time add 1 month`, as often as needed.

**Expect:** the campers appear in the town. In spring they are back at the camp. A town without a winter's food takes
nobody.

## What to report

For anything odd: which step, what you saw, and roughly when. The log from that session has the rest.
