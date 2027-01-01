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
| 424242 | Rocky ground: the storage shed is never walled, with no clay near home and no soil | 2027-01-01 | New towns now found 223 blocks away on good ground, and walls need no clay. A replay showed the small digging spot really is dug out (32 of 36 columns) and rightly becomes a store; that ground has nowhere else to dig |
| 215600372 | No cellar ground (before decision 618) | 2027-01-01 | Not retried |
| 314159 (start climate icy) | Founded in steep rocky mountains: nowhere to dig and nowhere for a field, so no soil for walls | 2027-01-01 | Fixed: snow-covered grass and snow blocks were read as ground that is not soil. Replayed: two fields and a digging area planned |

## Long test towns

Running side by side since 2027-01-01 to compare: `longterm` (founded earlier, seed not logged then), `long2` seed 424242, `long3` seed 90210777.

`long2` lost its only digging pit on day 3 to the planner throwing away a far pit (fixed in 723ef69), and that land has no second one, so its shed cannot get walls. A fresh town on the same seed (`rough1`) keeps its pit, digs and builds walls.
| 90210777 | Two townspeople were hurt to death at one spot, gathering beside a black bear: each time they fled mid-climb a short drop hurt them, and they walked back | 2027-01-01 | Fix made (decision 664); replayed 90 minutes from an earlier save: all five alive and no drop damage |
