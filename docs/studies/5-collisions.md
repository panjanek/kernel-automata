# Study 5: collisions

2026-12-30. *What happens when creatures meet?*

**In short**

1. **Two make many.** Two gliders never divide when alone, but when two of them meet, they break up into new ones. A pair
   grows into about a hundred.
2. **Every species has its own way of meeting:** some always bounce, some always destroy each other, some fuse.
3. **Gliders can form a flock.** `ch3-slow-orbs` keep a fixed distance and fly on together.
4. **A crash can turn one creature into another** when two kinds live by the same rule.

![Six meetings](../img/study5-meetings.jpg)

## 1. Who does what

Thirteen travelling creatures. One copy flies left, another comes from the front, from the side (120°) or at a sharp angle
(60°), aimed at offsets of up to one body length, with three disturbed starts: 81 meetings each. What is left 60 units of
time later:

| Creature | Two | One | Nothing | More than two | |
|---|---|---|---|---|---|
| `glider-0514`, `glider-0869` | | | | **100%** | multiply |
| `glider-0369`, `-1065`, `-1726` | **100%** | | | | bounce |
| `ch3-slow-orbs` | **100%** | | | | pair up and fly on |
| `glider-1157` | **100%** | | | | pair up and stop |
| `hoppers` | 69% | 22% | 9% | | bounce or fuse |
| `hoppers2` | 57% | 38% | 5% | | bounce or fuse |
| `glider-1480` | 12% | 62% | 26% | | mostly fuse |
| `orbs-ch2` | | 40% | 60% | | destroy each other, or one is left |
| `glider-0734` | | 17% | **83%** | | destroy each other |
| `smoothlife` | 9% | 53% | | | fuse; in 38% a net grows and fills the world |

Bouncing needs no contact. The creatures sense each other from two to four body lengths away and turn aside, typically by
30 to 50°, `hoppers2` often by more than 90°. Nothing passes through anything.

## 2. Reproduction that takes two

`glider-0514` and its relative `glider-0869` were found as ordinary gliders. Alone they stay alone: 48 runs of 1200 units
each, half of them with every value disturbed by 20 to 30%, gave not a single division. Yet all 162 central meetings ended
with more than two creatures, mostly 8 to 16 after 60 units.

The two become a chain with several bodies, the chain breaks into gliders, and these meet again. From one pair, in a world of
512 × 512 ([`two-make-many`](../../recipes/collisions/two-make-many.json)):

| Time | 0 | 40 | 60 | 80 | 100 | 120 | 140 | 160 | 180 | 600 |
|---|---|---|---|---|---|---|---|---|---|---|
| `glider-0514` | 2 | 3 | 10 | 21 | 31 | 54 | 82 | 98 | 101 | 108 |
| `glider-0869` | 2 | 5 | 9 | 16 | 29 | 51 | 70 | 88 | 92 | 92 |

So the number doubles about every 25 units until the world is full. At double resolution 12 of 12 meetings multiplied as
well. When two copies start side by side instead, `spinner-0407`, `-1442`, `-1703` and `pulser-1327` sometimes do the same,
but less reliably: in 20 to 40% of the starts, and at double resolution in 6 of 24.

A division on contact makes a population that cannot start from one, only from two. I know of no description of that in the
papers listed in [DESIGN.md](../DESIGN.md#3-literature-what-is-known-and-what-looks-open), but I have not searched for this
effect in particular.

## 3. Pairs and flocks

Two `ch3-slow-orbs` settle at 2.48 body lengths from each other and stay so for the 700 units that I followed them, while
they travel on. Nineteen of them ([`formation`](../../recipes/collisions/formation.json)) stay together for 800 units: the
distance to the nearest neighbour remains 2.4 to 2.5 body lengths, while the shape of the flock keeps changing. When they
start closer or in more different directions, some are lost in the first 225 units.

Two `glider-1157` also lock, at 2.04 body lengths, but head to head: they come to rest and stay
([`stop-each-other`](../../recipes/collisions/stop-each-other.json)).

## 4. When two kinds meet

- **Glider and spinner** of [study 1](1-chirality.md), which share one rule at κ = 2.2. When a crash leaves one creature, it
  is a glider in 14 of 15 cases. Two spinners also leave a glider, in 16 of 17 cases. The spinner needs a careful start,
  the glider does not.
- **Left- and right-handed swirls** behave like two of the same hand: close ones fuse, those two body lengths apart ignore
  each other. When one is left of an unlike pair, it was right-handed 15 times and left-handed 5 times. That comes from how
  they were aimed: this rule does not tell left from right. Fusing can also change the hand.

## Limits

- Only creatures that share a rule can meet in one world. Different species with rules of their own need rules carried by
  matter (M5).
- "One is left" does not say whether they fused or one died. Often it looks like both.
- Outcomes near the border between two results depend on tiny differences. Read the percentages as roughly ±10.

## Repeat it

`tools/studies/collide.py` (the table), `meet.py` (paths after a meeting, neighbours). The best of it, as pictures:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe run recipes/collisions/two-make-many.json --steps 2500 --frames-every 50 --out runs/two-make-many
```
