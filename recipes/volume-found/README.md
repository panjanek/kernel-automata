# Creatures with three dimensions found by `ka search --volume`

27 creatures from one unattended run of 51 minutes on 2026-12-30, on an Intel Arc 140T. This repeats it:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe search recipes/found recipes/from-v1 recipes/volume --volume --count 1248 --seed 2026
```

![The 27 creatures](../../docs/img/volume-search.jpg)

The run went through 1248 recipes: 580 rules of flat worlds carried over into a volume gave 6 of the creatures, and 668
changed copies of creatures that were known by then gave 21. Afterwards every file was tested again:

- *13 copies*, turned around different axes and with every value changed by up to 30%, the last one at double resolution. 21
  of the 27 did the same thing 13 times. The column shows how many copies did what the name says. None died.
- *Half the time step*, 5 copies: 24 of the 27 did the same thing every time. All gliders and spinners kept their way of moving.
- *1000 units of time*: the 13 that do not divide were all still active and in one piece.
- *Without the GPU*: all 27 also live in `tools/replay.py`, which needs only NumPy.

New means different from the creatures in `recipes/volume` and from each other, by the measure described in the
[manual](../../docs/manual.md#searching-for-creatures). Nobody has compared them with the literature yet.

| Creature | Channels | What it does | Same in 13 copies | Made from |
|---|---|---|---|---|
| [divider-0034](divider-0034.json) | 2 | doubles every 126 units of time | 12, one did not divide | wanderer |
| [divider-0056](divider-0056.json) | 2 | doubles every 7 units of time | 12, one fell apart; 4 of 5 with half the time step | divider-0818 |
| [divider-0345](divider-0345.json) | 2 | doubles every 10 units of time | 8, five fell apart | spinner-0065 ← pulser |
| [divider-0406](divider-0406.json) | 2 | doubles every 9 units of time | 13 | big-wanderer |
| [divider-0474](divider-0474.json) | 2 | doubles every 25 units of time; a bundle of fingers | 13 | wobbler-0201 ← raspberry |
| [divider-0522](divider-0522.json) | 2 | doubles every 8 units of time | 13 | multi-2ch |
| [divider-0535](divider-0535.json) | 2 | doubles every 14 units of time | 13 | divider-0420 |
| [divider-0619](divider-0619.json) | 2 | doubles every 48 units of time | 13 | raspberry |
| [divider-0785](divider-0785.json) | 2 | doubles every 200 units of time | 10, three did not divide | wobbler-0284 ← big-wanderer |
| [divider-0817](divider-0817.json) | 3 | doubles every 28 units of time; many small cells with a dent | 13 | glider-0869 |
| [divider-0862](divider-0862.json) | 2 | doubles every 48 units of time | 13 | wobbler-0733 ← big-wanderer |
| [divider-0874](divider-0874.json) | 2 | doubles every 52 units of time | 12, one fell apart; 4 of 5 with half the time step | big-divider |
| [divider-1070](divider-1070.json) | 3 | doubles every 25 units of time | 13 | glider-0514 |
| [divider-1112](divider-1112.json) | 2 | doubles every 14 units of time | 13 | divider-0619 ← raspberry |
| [glider-0154](glider-0154.json) | 2 | flies straight, 0.18 body lengths per unit of time, and beats: every 5 units of time it halves its volume for a moment | 13 | spinner-0065 ← pulser |
| [glider-0190](glider-0190.json) | 2 | flies straight, 0.29 body lengths per unit of time | 13 | divider-0034 ← wanderer |
| [pulser-0276](pulser-0276.json) | 2 | stays in place | 13 | glider-0154 ← … ← pulser |
| [pulser-0644](pulser-0644.json) | 2 | stays in place | 13 | pulser |
| [spinner-0065](spinner-0065.json) | 2 | flies in a circle, turns 35° per unit of time | 13 | pulser |
| [spinner-0231](spinner-0231.json) | 2 | flies in a circle, turns 12° per unit of time | 13 | glider-0190 ← … ← wanderer |
| [spinner-0438](spinner-0438.json) | 2 | flies along a corkscrew: 5.5 units of length per unit of time, 3.2 of them forwards | 12, one divided | spinner-0065 ← pulser |
| [spinner-1116](spinner-1116.json) | 2 | flies in a circle, turns 34° per unit of time | 13 | spinner-0231 ← … ← wanderer |
| [wobbler-0063](wobbler-0063.json) | 3 | a small ball of three channels, moves 0.02 body lengths per unit of time | 13 | ch3-worms2 |
| [wobbler-0201](wobbler-0201.json) | 2 | a raspberry, moves 0.06 body lengths per unit of time | 13 | raspberry |
| [wobbler-0284](wobbler-0284.json) | 2 | a large ball with dents, moves 0.04 body lengths per unit of time | 13 | big-wanderer |
| [wobbler-0733](wobbler-0733.json) | 2 | a raspberry, moves 0.03 body lengths per unit of time | 13; 3 of 5 with half the time step | big-wanderer |
| [worm-1203](worm-1203.json) | 2 | a folded ball like a brain, moves 0.04 body lengths per unit of time | 13 | raspberry |
