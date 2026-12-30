# Study 3: slow channels as memory

2026-12-30. *What changes when a creature senses where it has been?*

Every creature gets one more channel that follows its body slowly, `trail' = (body - trail) / tau`, and fades when it has
left. All channels sense the trail nearby through a small disc, with a strength in units of the growth width σ: below 0 it
repels, above 0 it attracts. This needs nothing new in the program, only a line in the recipe.

**In short**

1. **A trail steers.** Repelled creatures fly straighter, attracted ones fly in circles, in proportion to the strength.
2. **It is a memory.** Hoppers slide along a wall that consists of old trail only, or turn back from it.
3. **A resting cell can learn to crawl** when its own trail pushes it.
4. **A trail can switch division off**, repelling or attracting.
5. **Worms and snakes gain nothing.**

![Six examples](../img/study3-trails.jpg)

## 1. The trail sets the curve

![Turning against the strength of the trail](../img/study3-turning.png)

Three creatures, `tau` 30, three disturbed starts each. `spinner-1442` can be tuned from 40° down to 5° per unit of time,
`spinner-1031` from 65° to almost straight. `divider-1666` divides when the trail is off or weakly repelling (gap in the
line); with an attracting trail from 0.25 on it stays single and circles. The results for `spinner-1031` and
`divider-1666` at strength 1 are the same at double resolution.

The reason is simple geometry: a creature that leans to one side leaves its trail on the inner side of its curve. If the
trail attracts, it pulls the creature further in; if it repels, it pushes it out.

## 2. A wall made of the past

A creature flies against a bar of trail (`tau` 1000, so it hardly fades) that leans by 30°. There is nothing else in its
way. Change of direction in degrees, compared with a flight without effect of the trail; −60 is along the wall:

| Strength | −10 | −3 | −1 | 0 | 1 | 3 | 10 |
|---|---|---|---|---|---|---|---|
| `hoppers` | −56 | −47 | −40 | 0 | 116 | 170 | dies |
| `glider-0369` | −48 | −57 | −130 | 0 | 112 | −106 | −56 |

Repelled, they slide along the wall ([`wall-of-the-past`](../../recipes/trails/wall-of-the-past.json)); attracted, they
turn back. Fast gliders (`glider-0734`, `glider-1480`, `orbs-ch2`) die at a wall of strength −3 or −10; at ±1 they mostly
fly through with little change. For `glider-1726` the test failed: it was not followed as one creature. Each number is a
single flight, so read them as directions, not as exact angles.

## 3. Learning to crawl

`pulser-1433` rests: its speed is 0.0 in 6 of 6 starts. With `tau` 100 and strength −10 it moves away from its own trail,
always in a straight line, at 0.7 units of length per unit of time: 5 of 6 starts, of which the sixth, at double
resolution, died ([`crawler`](../../recipes/trails/crawler.json)). At strength −3 it crawls on the normal grid (4 of 4) but not on the fine one (0 of 2), so there
the pixels helped. The slow offspring of `divider-0854` speed up from 0.3 to 1.0 in the same way.

This works like droplets that swim away from what they have used up. It is a cheap recipe for crawlers: take anything that
rests and let it dislike its past.

## 4. Division

`divider-0818` gave 2 to 9 creatures in 300 units without a trail and stayed single in 6 of 6 starts with a repelling one
(−3 and −10). `divider-1666` stops with an attracting trail of 0.3 or more. These are two of the cells that also
stopped with a little chirality in [study 1](1-chirality.md): their division is easily disturbed, by anything that
bends or pushes them.

## 5. How much trail can be borne

38 creatures, one start each; how many still live after 300 units:

| Strength | `tau` 1 | 3 | 10 | 30 | 100 | 300 |
|---|---|---|---|---|---|---|
| −10 | 1 | 5 | 18 | 24 | 31 | 35 |
| −3 | 24 | 27 | 30 | 33 | 36 | 36 |
| −1 | 32 | 37 | 35 | 34 | 36 | 38 |
| 1 | 34 | 38 | 37 | 36 | 37 | 37 |
| 3 | 36 | 33 | 34 | 33 | 35 | 36 |
| 10 | 23 | 24 | 29 | 30 | 35 | 36 |

The slower the trail, the more it can be ignored, because a moving creature leaves it behind before it has built up. Strong
attraction often holds creatures in place.

## 6. Nothing for worms

`worms-2`, `worms-bugs`, `snakes3` and `mitosis` from noise, `tau` 10 to 250, strength −10 to 10:

- Repelling trails of −2 or stronger kill nearly everything that has to grow from noise. At −1 to −0.5 the worms keep more
  distance, and about half of the starts die.
- Attracting trails of 2 or more freeze worms into a dense labyrinth and join dividing cells into nets.
- For a moment I took spirals of worms for an effect of the trail. The control runs without trail have them too.

I had hoped for snakes that follow or avoid their own path. They do not come from adding a trail to these recipes.

## Repeat it

`tools/studies/trail.py` (the map for every creature), `trail_worlds.py` (worms), `trail_checks.py` (more starts, finer
grid, the wall). One example, as pictures:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe run recipes/trails/wall-of-the-past.json --steps 900 --frames-every 20 --watch a,b --out runs/wall
```
