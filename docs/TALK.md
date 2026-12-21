# Talking with Townspeople

> Status: **draft for review (2026-12-19).** Mostly release 0.3, growing with each release after.
> **[Jess]** marks decided lines; numbers are proposals. ⚠ = check in game.

## 1. Two kinds of talk

**[Jess] Short remarks in passing, and a menu when you stop to talk.**

| | Remarks | Conversation |
|---|---|---|
| **When** | You walk past, work nearby, or something happens | You stop and interact |
| **Looks like** | A line above their head, with a murmur of voice | The game's dialogue window |
| **For** | Life, mood, hints | Requests, news, opinions, joining, trade |
| **Costs you** | Nothing | Nothing; the person pauses work for a moment |

- **[Jess] If text above heads can't be drawn, remarks wait** (decision 282): only the conversation window is used until it
  works. Talk is never moved into chat.
- **Everything said is true.** Lines are drawn from the town's real state: stores, projects, weather, history,
  who died and who's in love. If someone says the granary's low, it is.
- **Remarks are often the first warning** of hunger, unrest, a raid or a cult, before the notice board says so.

## 2. What they talk about

**In passing:** what they're doing, the weather and season, food, tiredness, the project under way, whoever
just passed by, recent events, you.

**In conversation:**

| Topic | Opens at |
|---|---|
| How are you? | Anyone who isn't Hated |
| What's the town working on? | Stranger |
| Anything I can do? (real needs, then personal wants) | Stranger, then Known |
| What's the news? (rumours and tips) | Known |
| Tell me about someone, or about this place | Known |
| What do you think of the leader? | Liked |
| Teach me · Come with me · Let me join | As STANDING.md and KNOWLEDGE.md say |

## 3. What they remember

**[Jess] Gifts and favours, harm you did, what you talked about last, things you went through together, and
rumours and tips.**

| Memory | Kept | Sounds like |
|---|---|---|
| **A gift or favour** | A year; the biggest for life | Using it, wearing it, mentioning it |
| **Harm** | Until made right; a killing for life | Coldness first, then saying why |
| **Last talk** | One season | "Did you ever find that ore?" |
| **Shared events:** a raid, a feast, a journey, a death | For life | "You were there when the roof went. Not many are left who were" |
| **Rumours and tips** | Until told or out of date | See below |

- Each person keeps up to 12 memories of each player; small old ones go first.
- The town always knows of harm (decision 106), but only those hurt, and their family, talk about it at
  length.
- A grown child remembers what you did for their parents.

**Rumours and tips** are real and useful: ore a prospector missed, a ruin, a camp's size, a town short of
tools, who's looking for a partner, a caravan that hasn't come back. Each is told once per player, mostly by
people who like you. Some are old or half wrong, and the speaker says so: "this was last winter, mind".

## 4. Who they are

**[Jess] People sound different by temperament and mood, job and skill, age, and their town's traits.**

| | Changes |
|---|---|
| **Temperament, mood** | Length, warmth, what they notice. Low people are short with you |
| **Job and skill** | What they notice and know. A farmer reads the sky; a master talks about the craft |
| **Age** | Children ask questions and repeat what they've heard. Elders tell of the early years |
| **Town's traits** | Insular towns give less away; devout ones mention the dead; merchants talk prices |

Lines are tagged with these, and each person leans toward lines that fit. Two or three habits of speech are
given to each person for good: a pet saying, a favourite subject, a way of greeting.

**[Jess] Tone: bleak and weary.** These are people who've outlasted something, in a world that isn't finished
falling apart.

- Short, tired, honest. They expect the worst and plan for it. Humour is there, but dark and rare.
- **Not hopeless.** They keep mending the roof. What they care about shows in what they do, more than in what
  they say.
- **Mood still moves it.** Joyful people in a bleak world sing under their breath and are a little embarrassed
  about it. That's worth more for being rare. Children haven't learned to be weary yet.
- Never bleak *at* the player as a joke, and never making light of real despair.

## 5. Talking with each other

**[Jess] Players can overhear townspeople sharing real news.**

- Two people near each other at rest may talk: 2 to 4 short lines, about something true.
- **Where:** by the fire in the evening most of all, at the market, on the way to work.
- They don't hush when you come near, unless you're Distrusted or it's about you.
- It isn't how news travels: as decided, the town simply knows. It's for players to listen to.

## 6. Keeping it fresh

The budget that matters is how many lines are *true at once*, not how many are written.

- **At most one remark every 2 minutes** near a player, and one per person every 10. Silence is fine.
- **Pick from what fits, least recently heard first.** Heard lines are remembered per player.
- **Never the same line twice within 2 hours** of play if there's any other.

| Lines true at once | Picked at random: heard again within 2 hours | Avoiding recent ones |
|---|---|---|
| 30 | 78% | 80% |
| 60 | 53% | 12% |
| 120 | 32% | 0% |
| 200 | 20% | 0% |

- **Target: 120 lines fitting at any moment,** which needs perhaps 600 written for 0.3, many with slots for
  names, goods and places.
- **Big events quiet the small talk.** The day after a death, nobody mentions the weather.
- Better a short list of good lines than many flat ones. New releases add lines for what they bring.

## 7. How lines are written

In JSON, so anyone can add or translate them, and other mods can too:

```json
{
  "id": "food-low-farmer",
  "say": ["Store's thin. It was thin last year, too.", "Count the turnips again. It won't help, but count them."],
  "when": { "foodDaysBelow": 10, "job": "farmer" },
  "mood": ["steady", "low"],
  "weight": 3
}
```

- **Slots** such as `{town}`, `{project}`, `{lostPerson}` are filled from real data. A line whose slot has
  nothing to fill it isn't offered.
- Text goes through the game's language files, so translations work as usual.
- The self-check reports lines with unknown conditions or slots.
- No text is generated while playing: everything people say was written by someone.

## 8. What the game already gives us (1.22.7 source)

- **Voices:** villagers have talk sounds by kind, including greeting, complaint, laugh, goodbye and idle
  (`EntityTalkUtil`), so a remark can sound right for its mood.
- **Text above heads:** the game draws chat messages over entities (`EntityShapeRenderer`) ⚠ (whether it can
  be used for townspeople as it is).
- **Dialogue window:** components, conditions, jumps and triggers, loaded from JSON. Its conditions use stored
  variables, so we set those from the town before it opens. The same dialogue must exist on client and server.

## 9. Build order

| # | Step | Release | Done when |
|---|---|---|---|
| 1 | Line picker and conditions, tested without the game | 0.3 | Section 6's figures hold |
| 2 | Remarks: work, food, weather, projects | 0.1, a few dozen lines | You can tell how a town is doing by walking through it |
| 3 | Conversation window: greeting, work, requests | 0.3 | Every request is real |
| 4 | Memories | 0.3 | Someone thanks you for last season's gift |
| 5 | Rumours and tips | 0.3, more in 0.5 and 0.6 | A tip leads to a real thing |
| 6 | Overhearing | 0.3 | Two people discuss something you can check |
| 7 | Habits, elders, children | 0.3 | You know who's talking with your eyes shut |
| 8 | Lines for raids, trade, crafts, politics, war, cults | Each release | |
