# Study 6: matter that moves, and species that compete

2026-12-30. *Can several species share one world for good, when none of them can make matter out of nothing?*

**In short**

1. **Three can, if each beats the next in a circle.** All three were alive in 8 of 8 worlds after 2000 units of time, each
   with 29 to 38% of the matter, and still fighting.
2. **Two cannot.** The stronger one takes 91 to 99%, and the world comes to rest.
3. **The balance repairs itself.** From a start with about 80% for one species, all three return to about a third each.
   When nobody wins, or nobody chases, this does not happen.
4. **They live inside each other.** The creatures of this world are rings and chains made of all three species, which chase
   each other around inside. Cut out, such a creature lives on alone, but not for ever: 20 of 24 still had all three species
   after 500 units, 5 of 8 after 1000.
5. **Matter that is never made mostly comes to rest.** It keeps moving when one kind is drawn to another that does not
   return the interest.

![Four worlds after 300 units of time](../img/study6-worlds.jpg)

## 1. The rules

In studies 1 to 5 matter appeared and vanished by a growth formula. Here it only moves. Every pixel hands matter to its
neighbours, more of it towards places that attract it ([how](../DESIGN.md#matter-that-moves-m5)). In 2000 steps the total
changes by less than 0.001%, which is rounding.

Matter also carries its rule along. In the world of this study
([`rock-paper-scissors`](../../recipes/species/rock-paper-scissors.json)) all species like the same density around them, and
they differ in a single number, a tag. The three tags lie on a circle, 120° apart. Two things depend on it:

- *Chase:* matter is drawn to the species it beats and driven away from the one that beats it. It senses them up to about 20
  units away.
- *Win:* where two species meet in a pixel, one takes all the matter there, by chance. The stronger one has better odds. That is why
  borders look like confetti and not like a blend of two colours: every pixel belongs to exactly one species.

Green beats red, red beats blue, blue beats green.

## 2. Who stays

256 × 256 units, 60 patches of random matter, 8 random starts each. Shares after 300 units of time:

| World | Species left | Smallest share | Largest share | At the end |
|---|---|---|---|---|
| **Three in a circle** | 3 | **29–32%** | 35–38% | busy |
| Two of them (each of the three pairs) | 2 | 1–9% | 91–99% | at rest |
| Three in a row | 3 | 0.02–0.9% | 90–99% | at rest |
| Five in a circle | 5 | 14–17% | 22–29% | busy |
| Three in a circle, nobody wins | 3 | 27–31% | 37–40% | some movement |
| Three in a circle, nobody chases | 3 | 17–28% | 42–66% | some movement |

In a busy world, the species changes within one unit of time in pixels that hold about a quarter of the matter, by moving
or by winning. At rest it is a tenth of a percent.

- *Pairs.* The loser is not wiped out. What is left of it sits in creatures that the winner cannot reach, because
  everything has come to rest.
- *Three in a row* shows that three is not enough: green beats both others, red beats blue, and green takes nearly all.
- *Longer.* After 2000 units the three in a circle still hold between 29% and 38% each, in all 8 worlds. Where nobody wins,
  the smallest share has drifted down to between 17 and 29%.
- *Sharper.* At double resolution with half the time step, all three are alive after 300 units with 32 to 35% each (one
  start). The pictures differ in detail, because chance falls differently, and more of the matter is in motion.
- *Larger.* 512 × 512 units with 240 patches gave the same shares, and about 100 creatures that split 189 times and fused
  166 times in 300 units.

## 3. What keeps the balance

Three equal species could also stay together because nothing happens, or by luck. So the next worlds start unequal: 8 of
10 patches are green.

![Shares of the species over time](../img/study6-shares.png)

| Rule | Smallest share after 300 units, 8 starts | |
|---|---|---|
| chase and win | 27–32% | balance is back in all 8 |
| nobody wins | 4–11%; after 2000 units 1–10% | green leads in all 8 |
| nobody chases | 0.4–27% | green leads in all 8 |

So it takes both. Winning makes the difference, and chasing brings the species together often enough.

The reason is probably the circle. When there is much green, its prey red gets rare. Then blue, which red used to hold down,
spreads and eats green. The first 100 units of the third chart show just this order. The effect is known from ecology and
from games on grids as cyclic dominance, or rock-paper-scissors. The players here are soft bodies made of a fixed amount of
matter.

## 4. Creatures of several species

In a world with three species few creatures have one colour. Most are rings of all three, in which each
species runs into the next one and flees from the third. At four times the resolution, the colours wind into a spiral:

![One creature of three species](../img/study6-wheel.jpg)

[`wheel`](../../recipes/species/wheel.json) is one of them, cut out. It passes the survival test, which was extended for this:
a creature must also keep all its species.

- *It turns, and the order decides which way.* In 12 disturbed copies the colours ran around at up to 33° per unit of time on
  average. If green, red and blue follow each other clockwise, the ring turns clockwise, otherwise anticlockwise. That fits
  86 to 96% of the time. The order flips now and then (2 to 12 times in 60 units), and the direction flips with it.
- *It is mortal.* The rule keeps the balance only while all three are there. In a body of about 150 square units chance
  removes one sooner or later. The other two then settle their contest, and the ring comes to rest:

| Units of time alone | 125 | 250 | 500 | 1000 |
|---|---|---|---|---|
| Creatures that still have all three species | 24 of 24 | 22 of 24 | 20 of 24 | 5 of 8 |

The world as a whole does not have this problem in 2000 units. Its creatures keep meeting, fusing and splitting, which
probably returns a lost species to them.

## 5. Hunters and prey

What does matter do that never appears or vanishes, without species? Mostly nothing. Of 129 random rules with one kind of
matter, 125 came to rest, and none gave a creature that keeps moving. Attraction between equals is mutual, so matter finds
a comfortable shape and stays there.

It takes two channels with one-sided attraction: hunters are drawn to prey, and prey flees. Then the pair travels. From two
such recipes and random ones, `ka search --flow` found 13 creatures among 192 recipes:

![Six of the creatures](../img/study6-hunters.jpg)

- Most are pairs, a small hunter (green) pushing its prey (red) along. The fastest,
  [`glider-0054`](../../recipes/flow/glider-0054.json), covers 0.8 units per unit of time.
- [`glider-0187`](../../recipes/flow/glider-0187.json) descends from a random rule with three channels.
- [`divider-0155`](../../recipes/flow/divider-0155.json) splits into two pairs, once. Then each has half the matter, and that
  is the end of it: without growth nothing can multiply for ever.
- *A harder test:* eight new disturbed starts each, five times as long as in the search. All creatures in
  [`recipes/flow`](../../recipes/flow) passed it 8 of 8 times. `pulser-0004` did not: it fell into pieces in 7 of 8, so it is
  not included.

## 6. What this does not show

- *Is it new?* Species with rules carried by matter come from Flow-Lenia, and its authors describe long contests with
  takeovers and extinctions. I found no lasting circle of species, and no creatures made of species that eat each other, in
  the papers listed in [DESIGN.md](../DESIGN.md#3-literature-what-is-known-and-what-looks-open), nor with one web search. I
  have read parts of them only in summary.
- *What is known:* [spirals in rock-paper-scissors games](https://arxiv.org/abs/1407.0621) on grids, and, in physics,
  [droplets](https://arxiv.org/abs/2511.23425) and [bands](https://arxiv.org/abs/2306.07904) that move because the attraction
  between two kinds of conserved matter is one-sided. If anything here is new, it is the combination: lasting bodies with
  a spiral of competing species inside.
- *One rule.* The circle was tested with one set of numbers. `chase` was varied from 40 to 250 and the number of patches
  from 30 to 110, with one start each: all three species stayed alive in all 9 worlds.
- *Species do not change.* The tags are given, nothing mutates. Whether such a circle would arise by itself is open.

## Repeat it

`tools/studies/species.py` (sections 2 and 3), `species_time.py` and `species_charts.py` (the charts), `wheels.py` (section 4)
and `alone.py` (lifetimes and the harder test). To watch it:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe run recipes/species/rock-paper-scissors.json --steps 3000 --states-every 5 --out runs/species
```
```powershell
./src/Cli/bin/Release/net10.0/ka.exe render runs/species --out runs/species.mp4 --width 1024
```
