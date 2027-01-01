# Failed test towns, by world seed

Each town that failed in testing, so the failure can be replayed and the fix tried on the same ground:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\townrun.ps1 -Name replay1 -Hours 0.5 -Seed 1011291803
```

A town is marked fixed only once its own seed passes. A replay gives the same land; what people do on it can still differ run to run.

| Seed | What failed | Seen | State |
|---|---|---|---|
| 1011291803 | No ground near town would take a cellar, even with preparing it (decision 618). Replayed: of the patches turned down, rock where the room goes 1679, no soil there 155, too uneven 32, other 22 | 2027-01-01 | Fixed (decision 620): diggers cut the whole cellar into the rock with no pickaxe |
| 26775993 | The cellar stalled at the ladder step: the ladders were in a chest the town had taken over and nobody could walk to (first put down to diggers switching to gathering) | 2027-01-01 | Fixed. Replayed: the ladder step stalled again, this time because spare tools took the sticks before there were seven; fixed, and the ladder is made and fitted |
| 980298863 | The instant-build test switch left 4 wall blocks of a family hut unplaced | 2027-01-01 | Open, cause unknown |
| 1568940970 | No cellar ground (before decision 618) | 2027-01-01 | Not retried |
| 1036035789 | No cellar ground (before decision 618) | 2027-01-01 | Not retried |
| 1772898349 | No cellar ground (before decision 618) | 2027-01-01 | Not retried |
| 1699404680 | No cellar ground (before decision 618) | 2027-01-01 | Not retried |
| 90210777 | At founding a storage vessel was set down where a person stood, leaving two briefly stuck | 2027-01-01 | Fixed; replayed six times, nobody stuck at founding |
| 424242 | Cellar chosen on a mound 88 blocks out that nobody could walk to; the digger retried it 94 times and the food building never came | 2027-01-01 | Fixed; replayed on `long2`: the diggers reach the mound and dig it |
| 424242 | Rocky ground: the storage shed is never walled. The small digging spot planned at -15, 58 is dropped without a log line and planned again every five minutes, then is no longer fit; no soil for rammed earth, no clay for cobblestone | 2027-01-01 | Open; replaying on `pit1` |
| 215600372 | No cellar ground (before decision 618) | 2027-01-01 | Not retried |
| 314159 (start climate icy) | Founded in steep rocky mountains: nowhere to dig and nowhere for a field, even with the small pit fallback, so no soil for walls | 2027-01-01 | Open: needs a choice (another wall material, digging scattered soil, or refusing such ground) |

## Long test towns

Running side by side since 2027-01-01 to compare: `longterm` (founded earlier, seed not logged then), `long2` seed 424242, `long3` seed 90210777.

`long2` lost its only digging pit on day 3 to the planner throwing away a far pit (fixed in 723ef69), and that land has no second one, so its shed cannot get walls. A fresh town on the same seed (`rough1`) keeps its pit, digs and builds walls.
