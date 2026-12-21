# Several Players

> Status: **draft for review (2026-12-19).** **[Jess]** marks decided lines; numbers are proposals. Applies to
> every release; most matters from 0.3.

## 1. Sharing a town

- **[Jess] A fixed number of players can belong to one town, set by the server.** **[Jess] Default: 5.**
  When it's full, the townspeople say so before you ask. Anyone can still visit, trade and help.
- **Standing is yours alone.** What another player does doesn't change how people see you, with one exception:
  bringing someone along and vouching for them.
- **One player leader at a time,** chosen at the gathering as always. Others can stand against them, and
  townspeople vote; **players don't vote**, though what they say for someone counts by how well they're liked.
- **Requests are shared:** first to finish one gets the thanks. Personal favours belong to whoever was asked.
- **Members' plots** are side by side but private. Members can't use each other's chests unless allowed.
- **Absent members** keep their place for 54 in-game days of online time, as decided for leaving (STANDING.md), then
  it opens to others. They keep their standing. **[Jess] A server setting, default 54** (decision 268).

## 2. Protecting a town from players

Towns defend themselves mainly by knowing who did what (decision 106). For servers that need more, **[Jess] all four
settings below default to on** (decision 267), and each can be turned off:

| Setting | Default | What it does |
|---|---|---|
| **Claimed towns** | **On** | Outsiders can't break a town's blocks or open its chests, using the game's own land claims |
| **Damage limit** | **30 blocks a day** for each player | Past it, blocks don't break and guards come |
| **Griefer's mark** | On | Killing or wrecking in one town is known in every town that trades with it |
| **Repair at no cost** | **On** | Damage by players is mended without using the town's stores |

- **Towns respect claims.** They never build on, dig, farm, cut or graze on land a player has claimed, and route
  roads around it.
- **Claims can't choke a town.** A player can't claim land inside a town's reach without being a member. New
  towns aren't placed near existing claims.

## 3. Players on opposite sides

**[Jess] Players can fight each other only if the server allows player combat.**

- When it doesn't, players in a war fight townspeople, carry supplies, mend walls and make peace, but can't
  hurt each other.
- When it does, hurting an enemy town's player in wartime costs no standing at home.
- **A war between two player-led towns** needs the usual tension. A player leader can't declare one (decided
  earlier), so two players can't use towns to settle a grudge.
- **Nobody loses a home while offline** without a messenger having reached them first (decision 100).

## 4. Time and load

- **Time** follows the server's clock (decision 145). On a server that never stops, towns live on overnight.
- **Duties count only days you were online.**
- **How many towns live** grows with how far players spread: about 80 around one player, more if they scatter.
  The limit (300) protects the server, and the least visited slow down first.
- **Awake towns** are the heavier cost. If several are awake at once, people farthest from any player act less
  often. **[Jess] Measure first:** no target is fixed; run the load test (release 0.2) and set it from the numbers (decision 269).
  The earlier guess was 4 awake towns of 25 without noticeable slowdown.
- **Admins** get commands to look at, pause, move or remove a town, and to clear a player's marks.

## 4b. Difficulty and starting kit (decisions 347 to 350)

- **[Jess] A forgiving first year:** a new town gets spare food, a mild first winter and no raids for a year, then it stands alone.
- **[Jess] The starting kit is a list in the config** that servers can edit; the default is a small kit (seeds, a few tools,
  food for a season).
- **[Jess] Lots cost gears or equivalent goods,** as the town needs (decision 349). The base price is a number to tune in play.

## 5. Build order

| # | Step | Release |
|---|---|---|
| 1 | Towns avoid claims; admin commands | 0.1 |
| 2 | Load test with several awake towns | 0.2 |
| 3 | Member limit, shared requests, protection settings | 0.3 |
| 4 | Player combat in raids and wars | 0.4, 0.8 |
| 5 | Player leaders standing against each other | 0.7 |
