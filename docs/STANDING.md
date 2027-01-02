# Standing, Membership and Markets

> Status: **draft for review (2026-12-19).** For release 0.3. **[Jess]** marks decided lines; all
> numbers are proposals. Builds on "Players and towns" in [DESIGN.md](DESIGN.md).

## 1. Opinions and standing

**[Jess] A town's standing for a player is everyone's opinions combined.** Each adult holds an opinion
of each player they know of, from −100 to 100. Standing is the average.

Nothing else is stored, and useful things follow:
- Win over one person and you have a friend inside a wary town.
- When a friend dies or leaves, your standing drops. Newcomers start neutral and water it down.
- A grown child starts with half their parents' average opinion.
- In a town of 5, each person is a fifth of your standing. In a town of 25, you need many friends.

**Starting opinion:** 0. Welcoming towns +10, insular towns −15.

**[Jess] Players see words, never numbers.** The same words drive greetings and the town screen.

| Word | Average | What it opens |
|---|---|---|
| **Hated** | under −60 | Guards attack on sight (0.4); nobody talks |
| **Distrusted** | −60 to −20 | Market closed to you; asked to leave |
| **Wary** | −20 to −5 | Market only, at worse prices |
| **Stranger** | −5 to 10 | Market, notice board |
| **Known** | 10 to 30 | Personal requests, fuller talk, rumours |
| **Liked** | 30 to 55 | Better prices, vouching for outcasts, may ask to join |
| **Trusted** | 55 to 80 | Lessons in a craft (0.6), cheaper escorts and healing |
| **Honoured** | over 80 | Greeted by name, gifts in return, strong voice in choosing leaders (0.7) |

Each person also shows their own word, so you can tell who likes you.

## 2. Gaining standing

Worth is measured in **person-days**: what feeds one person for a day. Other goods convert through
market prices, so a stack of logs matters in a town short of wood.

| Deed | Who | Gain | Limit per day |
|---|---|---|---|
| **Fair trade** | Everyone | 0.5 × √(worth × need) | 2 |
| **Gift to the town** | Everyone | 1 × √(worth × need) | 4 |
| **Help in an emergency** | Everyone | As a gift, with need at its highest | 8 |
| **Favour for a person** | Them | +8 to 20 | One per person every 3 days |
| | Everyone else | +1 to 2 | |
| **Donating a hut** | Everyone | +10, once per hut | |

- **Need** runs from 0.5 (plenty) to 3 (desperate), straight from the town's ledger.
- **The square root stops buying your way in.** 100 times the goods gives 10 times the gain, and the
  daily limit still applies.
- **It slows near the top.** Each gain shrinks as opinion rises, so Honoured takes real time.

**[Jess] These are the speeds by default, with a server setting to make them faster or slower** (2027-01-02).
**[Jess] What raises standing:** gifts to the town, fair trade, favours for people, help in emergencies and completing
quests (2027-01-02).

**[Jess] Board, market, home and messengers** (2027-01-02): the notice board shows everything (needs, projects,
history and stores) to everyone; the market is as in section 7; you buy a lot and choose either a town-built hut or bare
land to build on, at a lower price; a messenger walks to you when you are near enough, and far away you get a written
message.

**[Jess] Harm, duties, leaving and rewards** (2027-01-02): harm and killing cost what section 3 says; skipping duties
lowers standing slowly; a home is held for the grace period then reclaimed with nothing of yours lost; a finished quest
or request earns standing and payment from what the town can spare.

**[Jess] Talk, first sight and several players** (2027-01-02): each townsperson shows their own word and greets you to
match; a stranger's welcome varies by town; on a shared server each player is judged alone.

**[Jess] The notice board is built first**, ahead of the order in section 9, once 0.2's comparison is done.

**[Jess] Quests are a mix of three kinds** (2027-01-02): the town's real needs from the notice board, longer stories
(finding a lost person, scouting a ruin), and townspeople's own chains that follow their life and family.

**[Jess] The standing words unlock what the table above says, the vote to join works as in section 4, and members share
storage on a running balance** (2027-01-02).

**[Jess: feels about right] How long to reach 40, about the point where a vote would pass** (an in-game day is 48 real minutes,
visiting daily):

| Play style | In-game days | Roughly |
|---|---|---|
| Generous: food, trade and favours | 9 | 7 hours |
| Steady: trade or small gifts, plus favours | 21 | 17 hours |
| Trade only | 35 | 28 hours |
| Any of these in an insular town | 12, 27, 45 | about 30% longer |

## 3. Losing standing

**[Jess] The town always knows** who did it, seen or not. From 0.3 this replaces 0.1's repairs
without blame (decision 84).

| Deed | Loss for everyone | Extra |
|---|---|---|
| Stealing | 3 × √worth, up to 30 a day | |
| Breaking town blocks | 1 each, up to 30 a day | |
| Hitting someone | 10 | 20 more from them |
| **Killing someone** | 40 | Family never forgives beyond Wary |
| Missing a member's duty | 10 | |
| Not answering a messenger | None | Being away isn't a crime |

- **[Jess] Time to undo** (2027-01-02).
- **Accidents:** nothing is judged until you leave town or an in-game hour passes. Put it back and
  nothing happened.
- **Making amends:** returning or replacing what was taken within 3 days restores three quarters.
- **Killing can't be bought off.** No gift lifts you above Wary for a full season afterwards.

**[Jess] Opinions do not fade while you are away** (2027-01-02). Standing still slips as a town changes: newcomers
start neutral, and those who liked you die or leave.

## 4. Joining

**[Jess] You ask, and the townspeople decide.**

1. Ask anyone, or use the notice board. You need to be Liked and under the member limit for towns. **[Jess] A player
   can belong to one town by default; the number of towns is a server setting** (decision 270), with leadership and duties
   in one only.
2. The town gathers that evening, around the longhouse fire. You can attend.
3. **Each adult votes by their own opinion:** yes at 35 or more. Welcoming towns 25, insular 45.
4. **More than half** must say yes; two thirds in an insular town.
5. **If refused,** people tell you why, for example "Marta hasn't forgiven the broken fence". Ask again
   after 5 days.

A yes starts a project for your home, the same hut the town builds for couples, on one of the town's lots. **[Jess]** Lots come in the town's three sizes (8 × 10, 12 × 14 and 16 × 20) and a player may
hold one of each (decision 760). With a hut: 10, 15 and 25 gears (the middle figure decided, the others proposed). **[Jess] You buy the lot**
(decisions 298 and 301): joining only unlocks buying one; nothing is free. The price scales with its size and is paid in gears or
goods, the town offers a few places, and you pick one. **[Jess]** With a hut on it the lot is 15 gears, or goods worth that; a town takes 4 players as
members, which a server can change (decision 757). **[Jess]** A lot may cover rough ground, so lots fit into gaps the
town cannot use itself; for a hut the town levels only the ground under it (decision 758).

## 5. Membership

**Shared storage:** open, never locked. The town keeps a running balance of what you give and take.
- A day's food for yourself is always free while you're there.
- Balance below −10 person-days: a friendly word. Below −20: treated as taking without giving, and
  opinions fall daily until it's made up.
- The town screen shows your balance in words: giving, even, owing, deep in debt.

**[Jess] Duties are optional** (decision 271). The three below are the ways to give back, one a season if you choose; skipping
them lowers standing only slowly and changes what the town offers you, and never costs you your place.

**Duties, one per season, your choice:**
- **Goods:** 20 person-days' worth
- **Work:** 3 jobs from the notice board
- **Defense:** answer the alarm or stand watch (from 0.4)

Only days you're online count, so a holiday isn't punished.

**Your plot:** build what you like. The town never takes from it or builds on it, and won't use your
chests. It repairs your home, not your own additions.

**Leaving or being cast out:** plot and home are held for 54 in-game days online (server setting), then
reclaimed. Your items are returned through town storage (decision 46).

**Cast out when** standing drops below Wary: one warning, 5 days to mend it, then a vote.

**Killing a former townsperson [Jess: judged by their record]** (decision 273): an outcast, bandit or exile the town once knew.
A bandit who raided the town earns standing (a service); a harmless outcast the town still misses costs it. The record
is what they did, not that they left.

## 6. Finding out what a town wants

**Every request is real.** Requests come from the planner's own unmet needs, so helping truly helps.

| Source | Shows |
|---|---|
| **Notice board** | Top 3 to 5 needs with rewards, jobs, trade offers, recent history |
| **People** | Personal wants, complaints, rumours about other towns |
| **Town screen** | Standing word, people and their opinions, stores in words, projects, history |
| **The town itself** | Thin people, empty shelves, unmended walls |

- The board is a block beside the centre; using it opens the town screen.
- Strangers see the board. Known players see projects and history. Members see stores and balances.
- **Personal wants** fit the person: a toy for their child, a better axe, flowers for a grave.

**Messengers** (SIMULATION.md section 5) begin here, for members only.

## 7. Market

- **One stall** beside the centre, run by whoever is free until traders arrive in 0.5.
- **Price = base price × scarcity,** from 0.5 (plenty) to 3 (desperate). Base prices are in JSON.
- **Pay in gears or goods.** The town has its own limited purse of gears, so it can run out and offer
  goods instead.
- **The town keeps what it needs.** It won't sell food below its winter target or its last spare axe.
- **Standing changes prices** by up to 15% either way. Sell price is always below buy price, so goods
  can't be cycled for profit.

## 8. What the game already gives us (1.22.7 source)

- **Dialogue:** townspeople already have the game's `EntityBehaviorConversable`. Its
  `OnControllerCreated` hook lets us answer dialogue triggers from code. Text stays in JSON.
- **Storage:** inventories raise events on opening and closing, so what a player takes can be
  compared before and after.
- **Trading:** the villager class our townspeople build on already inherits the game's trader code
  (`EntityTradingHumanoid`), including its trade window. Try that first. Its stock refreshes on a
  timer from a fixed list, so we'd need to fill it from the town's ledger instead. If that fights
  us, build a small window of our own.

## 9. Build order for 0.3

| # | Step | Done when |
|---|---|---|
| 1 | Opinions, deeds and fading in `Core/`, tested without the game | The times in section 2 hold |
| 2 | Noticing theft, damage, harm and gifts | Taking one loaf and returning it costs nothing |
| 3 | Notice board, town screen, requests from the planner | Filling a request changes what the town does next |
| 4 | Talk: greetings, opinions, personal wants | You can tell who likes you without the screen |
| 5 | Market | An hour of trading can't make gears from nothing |
| 6 | Asking to join, the vote, home and plot | Refusals name a real reason |
| 7 | Shared storage, duties, leaving | Nothing is ever lost when leaving |
| 8 | Messengers | A falling town reaches its member first |
