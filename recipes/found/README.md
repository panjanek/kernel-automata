# Creatures found by `ka search`

35 creatures from one unattended run of 15 minutes on 2026-12-30, on an Intel Arc 140T. This repeats it:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe search recipes/chiral-hoppers.json recipes/from-v1 recipes/smoothlife.json --random 1,2,3 --count 1728 --seed 1
```

The run tried 1728 recipes and found 36 creatures. Afterwards each one was tested again: with another disturbance, at double resolution, with half the
time step, for 1000 units of time, and on the CPU with `tools/replay.py`. `wobbler-1417` froze after a new disturbance
and was left out. `glider-1480` dies when the time step is halved, so it belongs to its `dt` of 0.1.

New means different from the creatures of the recipes in this repository, by the measure described in the
[manual](../../docs/manual.md#searching-for-creatures). Nobody has compared them with the literature yet. All of them descend
from v1 patterns or from `chiral-hoppers`; the 409 random recipes of the run gave none.

| Creature | Channels | What it does | Made from |
|---|---|---|---|
| [divider-0113](divider-0113.json) | 2 | doubles every 29 units of time | mitosis2 |
| [divider-0420](divider-0420.json) | 2 | doubles every 126 units of time | multi-2chb |
| [divider-0787](divider-0787.json) | 2 | doubles every 21 units of time | divider-0420 ← … ← multi-2ch |
| [divider-0818](divider-0818.json) | 2 | doubles every 200 units of time | multi-2ch |
| [divider-0854](divider-0854.json) | 2 | doubles every 29 units of time | multi-2chbbb |
| [divider-0938](divider-0938.json) | 3 | doubles every 14 units of time | multi-3ch |
| [divider-0976](divider-0976.json) | 2 | doubles every 15 units of time | multi-2chbb |
| [divider-1042](divider-1042.json) | 2 | doubles every 39 units of time | multi-2chbbb |
| [divider-1196](divider-1196.json) | 2 | doubles every 45 units of time | divider-0420 ← … ← multi-2ch |
| [divider-1283](divider-1283.json) | 2 | doubles every 29 units of time | divider-1196 ← … ← multi-2ch |
| [divider-1325](divider-1325.json) | 3 | doubles every 18 units of time | divider-0938 ← … ← multi-3ch |
| [divider-1666](divider-1666.json) | 2 | doubles every 84 units of time | divider-0818 ← … ← multi-2ch |
| [glider-0369](glider-0369.json) | 2 | moves 0.25 body lengths per unit of time | swirls |
| [glider-0514](glider-0514.json) | 3 | moves 0.16 body lengths per unit of time | 3ch-competing |
| [glider-0734](glider-0734.json) | 2 | moves 0.29 body lengths per unit of time | double-orb2 |
| [glider-0869](glider-0869.json) | 3 | moves 0.16 body lengths per unit of time | glider-0514 ← … ← 3ch-competing |
| [glider-1065](glider-1065.json) | 3 | moves 0.18 body lengths per unit of time | 3ch-bigcell-grow |
| [glider-1157](glider-1157.json) | 3 | moves 0.02 body lengths per unit of time | hoppers2-test3ch |
| [glider-1480](glider-1480.json) | 2 | moves 0.45 body lengths per unit of time | orbs-ch2 |
| [glider-1726](glider-1726.json) | 2 | moves 0.26 body lengths per unit of time | spinner-1031 ← … ← multi-2ch |
| [pulser-1327](pulser-1327.json) | 3 | stays in place | glider-1157 ← … ← hoppers2-test3ch |
| [pulser-1433](pulser-1433.json) | 3 | stays in place | ch3-slow-orbs |
| [spinner-0407](spinner-0407.json) | 2 | turns 13° per unit of time | mitosis2 |
| [spinner-0471](spinner-0471.json) | 2 | turns 74° per unit of time | chiral-hoppers |
| [spinner-0647](spinner-0647.json) | 2 | turns 121° per unit of time | glider-0369 ← … ← swirls |
| [spinner-0885](spinner-0885.json) | 2 | turns 102° per unit of time | hoppers |
| [spinner-1031](spinner-1031.json) | 2 | turns 10° per unit of time | divider-0818 ← … ← multi-2ch |
| [spinner-1377](spinner-1377.json) | 2 | turns 168° per unit of time | divider-1283 ← … ← multi-2ch |
| [spinner-1442](spinner-1442.json) | 3 | turns 32° per unit of time | glider-0869 ← … ← 3ch-competing |
| [spinner-1579](spinner-1579.json) | 3 | turns 13° per unit of time | pulser-1327 ← … ← hoppers2-test3ch |
| [spinner-1669](spinner-1669.json) | 2 | turns 126° per unit of time | divider-0787 ← … ← multi-2ch |
| [spinner-1703](spinner-1703.json) | 3 | turns 31° per unit of time | spinner-1442 ← … ← 3ch-competing |
| [wobbler-0257](wobbler-0257.json) | 2 | moves 0.03 body lengths per unit of time, erratically | multi-2chbbb |
| [wobbler-1346](wobbler-1346.json) | 2 | moves 0.03 body lengths per unit of time, erratically | divider-0787 ← … ← multi-2ch |
| [wobbler-1566](wobbler-1566.json) | 2 | moves 0.06 body lengths per unit of time, erratically | divider-1283 ← … ← multi-2ch |
