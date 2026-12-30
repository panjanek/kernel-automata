# Study 4: growth and ring shapes

2026-12-30. *Do other shapes of growth and of rings give other creatures?*

So far every growth function was one symmetrical bump and every ring had a bell-shaped profile. Here 39 creatures got rules of
another shape, one change at a time. Shapes cross zero at the same places as the original where possible, so only the form
differs. Nothing was adjusted, except the growth centre when rings changed.

**In short**

1. **The exact form of the bump hardly matters.** Pointed, bell or box: most creatures live on and do the same.
2. **The balance between growing and dying decides about division.** When matter dies faster, no dividing cell divides any
   more. When it dies more slowly, or has a second place to grow, single creatures begin to divide.
3. **A slightly lopsided view is a compass.** When all kernels look a little further to one side, 7 of 10 creatures turn to
   one heading, however they start. Some fly towards that side, some away from it.
4. **"And" instead of a sum** is another world. Few creatures survive the move.
5. **Searching with adjustable shapes does not find more.**

![Six examples](../img/study4-examples.jpg)

## 1. What survives

35 of the 39 creatures passed the survival test with their own rule; the other four are left out.

![Survival for each shape](../img/study4-shapes.png)

The dashed line is the yardstick: the same rule, only written in another way (form 2 of the rings), passed 31 of 35 times.
The test itself loses about one in ten.

| Shape | What the number means |
|---|---|
| Form of the growth bump | 1 a sharp point with long tails, 2 the normal bump, 10 almost a box |
| Skewed growth bump | left flank this many times as wide, right one divided by it |
| Speed of dying | what lies below zero is multiplied by this |
| Second growth bump | same size, this many σ to the right of the first |
| Colours joined by "and" | each colour has its own bump, this many times as wide, and both must fit, as in SmoothLife |
| Form of the rings | as for the growth bump |
| Leaning rings | inner flank this many times as steep, outer one less by the same factor |
| Wind | all kernels look further to one side |

- **A second bump to the left (−4 σ) kills everything**, because thin matter then grows too: 30 of 35 fill their world.
- **Points are bad for rings and fine for growth.** 4 creatures survive pointed rings, 25 pointed growth. Probably because
  pointed rings have long tails and so reach much further.
- **Asymmetry costs more than form.** Skewed growth and leaning rings leave 3 to 14 of 35 as they were, against 17 to 29 for
  the form of the growth bump.

## 2. What switches division on and off

Pooled over the strengths tested. "Alive" counts creatures times strengths:

| Change | Dividing cells alive | still divide | Others alive | start to divide |
|---|---|---|---|---|
| none (yardstick) | 7 | 7 | 24 | 0 |
| dies faster (2, 4) | 10 | **0** | 31 | 2 |
| dies more slowly (0.5, 0.25) | 6 | 5 | 9 | **4** |
| second bump (4, 6, 10) | 3 | 3 | 30 | **8** |
| growth almost a box (5, 10) | 8 | 4 | 38 | 0 |
| rings almost a box (3, 10) | 13 | 10 | 27 | 0 |

A cell divides when it can grow beyond the size it can hold together. Faster dying trims it, and it becomes a
glider ([`divider-0818-death-4`](../../recipes/shapes/divider-0818-death-4.json)). Slower dying or a second bump lets it grow
([`glider-0514-second-4`](../../recipes/shapes/glider-0514-second-4.json)). That is my reading of the table; I did not
measure it separately.

The two exceptions that start to divide although they die faster are `glider-0514` and `glider-0869`: the two gliders
that multiply when they collide in [study 5](5-collisions.md). They live close to dividing, and almost any push does it.

This gives a handle for making things on purpose: one factor on the negative part of the growth function turns dividing cells
into gliders.

## 3. A compass

The wind changed little in the test above, because the test looks at speed and turning, not at the heading. So I started ten
creatures turned by 0°, 90°, 180° and 270° and measured where they were flying 100 to 200 units of time later. All kernels look
further to the right (0°). Agreement is 1 when all four end on one heading, and 0 when the headings cancel:

| Creature | Agreement without wind | with 0.1 | Heading at 0.1 | Speed without wind | with 0.1 |
|---|---|---|---|---|---|
| `hoppers` | 0.02 | **1.00** | 0° | 2.8 | 1.9 |
| `glider-1480` | 0.01 | **1.00** | 0° (one start lost) | 10.6 | 10.1 |
| `wobbler-1346` | 0.20 | **1.00** | 4° | 0.2 | 1.3 |
| `wobbler-0257` | 0.03 | **0.99** | 1° | 0.1 | 0.8 |
| `glider-1157` | 0.22 | **0.96** | 6° | 0.4 | 0.1 |
| `glider-1065` | 0.35 | **1.00** | 180° | 1.7 | 1.6 |
| `glider-1726` | 0.00 | **0.99** | 180° | 9.1 | 9.9 |
| `glider-0369` | 0.15 | 0.51 | three at 9°, one at 178° | 4.7 | 3.3 |
| `glider-0869` | 0.00 | 0.42 | | 3.9 | 3.9 |
| `glider-0514` | 0.00 | 0.03 | | 3.7 | 3.7 |

- It is steering, not drift: fast gliders turn around and keep their speed.
- The direction belongs to the creature. Two of them fly *away* from the side they look to. `glider-1157` even changes from
  0° to 180° between 0.1 and 0.3.
- Two cells that hardly move on their own begin to travel; `wobbler-1346` reaches a speed of 2.4 at 0.3.
- At 0.3 the hoppers and three of the gliders can no longer be followed as one creature.

[`hoppers-with-a-compass`](../../recipes/shapes/hoppers-with-a-compass.json) starts nine hoppers in nine directions; one is lost
on the way, the other eight end within 2° of each other. A wind that differs from place to place would be a way to lead creatures
along a path. That needs a small extension of the program.

## 4. New creatures

29 of the changed creatures were unlike all originals and unlike each other. Tested again from their saved state, 22 passed a
second time, and 17 of them are clearly different by the stricter count that allows for their own variation. They
are in [`recipes/shapes`](../../recipes/shapes): for example `glider-1157-skew-0_7`, which spins instead of flying, and
`spinner-1377-ring-10`, which wobbles instead of spinning.

## 5. Searching with shapes

Does a search find more when it may also bend the growth bump? `ka search` ran from the same seven creatures with 600
recipes, twice with the normal bump (centre and width) and twice with five numbers for each bump: centre, left width, right width,
form and speed of dying. They start at values that change nothing.

| Growth bump | Seed | Pass the survival test | New creatures | without looking at colours |
|---|---|---|---|---|
| normal | 1 | 278 | 11 | 10 |
| adjustable | 1 | 289 | 11 | 10 |
| normal | 2 | 283 | 15 | 12 |
| adjustable | 2 | 282 | 9 | 6 |

No gain: 26 with the normal bump, 20 with the adjustable one. Four runs are too few to call it worse, but enough to
leave shapes out of the standard search. The normal bump also found 12 dividing cells against 2, which I did not expect
from section 2 and cannot explain.

## Limits

- Every shape was put on a rule tuned for another shape. A dead creature says that this creature cannot move, not that the
  shape is hostile to life.
- One set of six repetitions for each combination. With about 10% lost by chance, differences of a few creatures mean
  nothing.
- *Not all of it is new.* A [systematic search across function families](https://direct.mit.edu/isal/proceedings/isal2026/38/108/138171)
  (Hong and Song, ALIFE 2026) also makes creatures move with kernels that weigh one side more. One of its creatures keeps
  the direction of the kernel to within about 2° in 9 of 9 trials. What I did not find there: creatures that already fly
  being turned around, creatures that fly away from the side they look to, and any result about division.

## Repeat it

`tools/studies/shapes.py` (sections 1, 2 and 4), `wind.py` (section 3) and `shaped_search.py` (section 5). One example:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe run recipes/shapes/glider-0514-second-4.json --steps 1500 --frames-every 30 --out runs/second-bump
```
