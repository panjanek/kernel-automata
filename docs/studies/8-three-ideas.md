# Study 8: other formulas, tired matter, a push that is taken away

2026-12-31. *Three ideas from the list for later searches, tried in flat worlds and in volumes. One of them made crowds that
agree on a direction.*

**In short**

1. **Tired matter makes things move.** A slow helper channel that holds growth back where matter has been for a while turns
   resting creatures into fliers. In volumes 79 of 125 known creatures became faster and none slower.
2. **Crowds of tired creatures form flocks.** Nothing in the rule mentions a direction, yet after a few hundred units of time
   all fly the same way: 639 of them in a flat world of 512², 1741 balls in a volume. Every meeting of two aligns them a little.
3. **Changing formulas is as good as changing numbers, not better.** The number of finds is the same. The shapes are
   somewhat more unusual.
4. **Pushing first and then taking the push away gains nothing.** The same number of tries without a push gives as many movers.
5. **Tired matter and changed formulas together work best:** centipedes, combs, stingrays and clocks, and in volumes bells
   that swim and multiply, balls in a net of beads and clusters like molecules.

![Creatures of tired matter](../img/study8-tired-creatures.jpg)

## 1. Tired matter

A channel `t` follows the matter in the same place and holds its growth back:

```
"a": "bump(u, mu, sigma) - drag*t"
"t": "slow*(a - t)"
```

`drag` is how strongly tiredness acts, `1/slow` is how many units of time it takes to get tired or rested. The channel is
not part of the creature: `--watch a` leaves it out of every measurement. [Study 3](3-trails.md) had found one resting cell
that learns to crawl in this way. Here the question is how general that is.

**From nothing.** 900 random rules with the same rings, numbers and starts, with and without tiredness, quick test:

| | Frozen | Creatures kept | |
|---|---|---|---|
| Without | 590 | 2 | |
| With | 95 | 8 | 6 of them passed the full test |

In volumes 200 random rules gave nothing.

**Known creatures** got a tiredness of several strengths and speeds:

| World | Channels | Alive | Faster | Slower | Median speed, before and after |
|---|---|---|---|---|---|
| Flat | 2 | 160 | 36 | 2 | 0.15, 0.25 |
| Flat | 3 | 93 | 21 | 4 | 0.16, 0.16 |
| Volume | 2 and 3 | 125 | 79 | 0 | 0.06, 0.12 |

Speeds are body lengths per unit of time; *faster* and *slower* mean by more than a fifth. The stronger and the quicker the tiredness, the more
of them fly: with `drag` 2 and `slow` 0.25 all nine flat ones with two channels were faster, and in volumes 10 of 12, at five times
the median speed.

**Resting creatures** start to move at a certain strength. Below it they do not move at all; above it the speed rises steadily:

![Speed against tiredness, and order over time](../img/study8-tired.png)

This is known from reaction-diffusion systems as a *drift bifurcation*: a spot with a slow inhibitor becomes unstable against
its own shift, because behind it is always more inhibitor than in front.

## 2. Flocks

A world of random patches with this rule fills up with creatures. Each flies where chance sent it. Then they agree:

![A flock forms, flat and in a volume](../img/study8-flocks.jpg)

*Order* is the length of the mean velocity divided by the mean speed: 1 when all fly the same way, about 0.1 for 160 random
headings.

| Test | Result |
|---|---|
| 60 random rules with an active world | 26 moving crowds of 40 or more: 10 reach an order above 0.8, 4 reach 0.5 to 0.8, 12 stay below |
| Without tiredness | nothing moves |
| The smallest rule, 12 starts, 256² | 12 of 12 end at 0.97 or more |
| Twice as long, 256 × 512, 12 starts | 11 of 12 at 0.94 or more after 790 units, one at 0.49 |
| 512², 639 creatures | 0.99 |
| 1024², 2527 creatures | 0.51 after 510 units, 0.84 after 1190 |
| Half the time step, two other rules | 0.88 (still rising) and 0.99 |
| Pixels half as large, one of these rules, three starts | 0.98, 0.64, 0.98 |
| Few fliers with space between them | much slower, see below |

**The smallest rule** has one kind of matter, one ring and tiredness: [flock](../../recipes/tired/flock.json). A map of 28 settings:

| `slow` | `drag` up to 0.4 | 0.7 | 1 | 1.4 | 2 |
|---|---|---|---|---|---|
| 0.01 | rest | 0.46 | 0.61 | 0.71 | 0.89 |
| 0.035 | rest | 0.92 | 0.89 | 0.99 | 0.97 |
| 0.1 | rest | 0.86 | 1.00 | 0.99 | 0.99 |
| 0.3 | rest | 0.48 | 0.99 | 1.00 | 0.99 |

(Order after 430 units of time, one start each. *Rest* means slower than 0.02 units per unit of time.) So flocks are not a matter of fine tuning: wherever the creatures move
quickly enough, they agree.

**How.** Zones with one heading form and grow. In the world of 1024² they were about 50 units wide after 50 units of time,
100 after 200 and 140 after 500, roughly with the square root of time. Then one direction takes over.

Behind it are the meetings of two. 64 pairs of the same flier were sent at each other, at eight angles and eight offsets:

![Angles before and after a meeting](../img/study8-meetings.png)

| Flier | Tired | Mean cosine before and after, pairs that came at 45 to 145° |
|---|---|---|
| [creeper-0144](../../recipes/tired/creeper-0144.json) | yes | −0.08, 0.83 |
| [comet-1666](../../recipes/tired/comet-1666.json) | yes | −0.07, 0.63 |
| [small-comet](../../recipes/tired/small-comet.json) | yes | −0.07, 0.54 |
| [dart](../../recipes/tired/dart.json) | yes | −0.09, 0.02 |
| `glider-0369` | no | −0.12, 0.45 |
| `glider-1726` | no | −0.11, 0.45 |
| `glider-1065` | no | −0.05, 0.32 |
| `glider-1157` | no | −0.28, 0.11 |

(1 is parallel, 0 a right angle.) So a meeting aligns most fliers, and in this small sample three of the four tired ones more than any of the untired. It is
not a property of tired matter alone. What tired matter certainly adds is that whole crowds move: without it the same rule rests.

**How dense?** Copies of `small-comet` with random headings, three starts each:

| World | Fliers | Order after 350 units | Later |
|---|---|---|---|
| 512² | 40 | 0.0 to 0.2 | 0.41, 0.56, 0.70 after 2450 units |
| 512² | 80 | 0.1 to 0.3 | |
| 512² | 160 | 0.57, 0.64, 0.76, rising | |
| 256² | 40 | 0.88, 0.92, 0.98 | |
| 256² | 60 | 0.93, 0.95, 0.95 | |
| 256², untired `glider-1065` | 40 | 0.2 to 0.4 | 0.19, 0.29, 0.56 after 1470 units |

So the crowd does not have to be packed. In a thin one, where fliers meet rarely, it only takes much longer. The untired gliders at the same
density find no common direction, although they had four times as long. They fly at half the speed and prefer right angles, which may be
part of the reason.

**Which direction** is chance, but in a packed crowd the box takes part: 8 of 12 crowds in the square ended within 6° of an
axis, and 10 of 12 in the longer box within 11°. By chance it would be 2 and 3. A crowd in rows has to fit into its world.
Loose crowds of `small-comet` choose any direction.

**In volumes** the same rule with a shell gives [balls](../../recipes/tired/balls.json). First there is only smoke. Balls
condense out of it, sometimes after 25 units of time, sometimes after hundreds, and then agree:

| Test, 64³ | Balls | Order at the end |
|---|---|---|
| Three starts | 217 to 220 | 0.94 (still rising), 1.00, 1.00 |
| A fourth start | | still smoke after 1200 units |
| Half the time step | 215 | 0.97 |
| Pixels half as large | 218 | 0.99 (balls after 800 units, smoke before) |
| Without tiredness | 225 | at rest |
| 128³ | 1741 | 0.97 |

**A twist.** Study 1 made creatures circle by a term that tells left from right. A flock resists it: up to strength 10 it
flies straight, at 30 and 60 it turns by 0.4 to 1.1° per unit of time and loses order, at 120 there is no agreement left.

**Is it new?** The parts are known elsewhere. [Soft particles that change their shape](https://arxiv.org/abs/1208.1110) align
when they collide, [turning away](https://arxiv.org/abs/2401.17153) from each other can be enough for a flock, and packed
[active crystals](https://arxiv.org/abs/2012.05568) and [drifting spots](https://arxiv.org/abs/2306.06421) have been
described. Several short searches found neither tiredness nor flocks for Lenia and its relatives. That is a hint, not
proof.

## 3. Other formulas

`--formulas 0.7` lets `ka search` change a growth formula in 70% of its new recipes: another form of the curve, a target
instead of growth, a second curve, the product with another potential, a limit by another channel and so on, ten kinds of
changes in all.

| Test | Numbers only | Formulas too |
|---|---|---|
| 1000 recipes from nothing | 2 creatures | 7 |
| 680 children of known creatures: alive | 381 | 300 |
| … different from all others | 54 | 73 |
| … very different (farther than 1.5) | 15 | 32 |
| A search with 960 recipes: finds | 81 | 84 |
| … very different | 25 | 31 |
| The same in volumes, 192 recipes: finds | 18 | 21 |
| … very different | 6 | 6 |

The first look favours formulas. A search that builds on its own finds makes up for it, so in the end the
gain is small. The paper of Hong and Song found a much larger one, but it counted niches of behaviour in another system. Seven creatures
with changed formulas passed the full test: [rotor](../../recipes/formulas/rotor.json),
[flower](../../recipes/formulas/flower.json), [star](../../recipes/formulas/star.json),
[wreath](../../recipes/formulas/wreath.json), [tumbler](../../recipes/formulas/tumbler.json),
[creeping ring](../../recipes/formulas/creeping-ring.json) and [target](../../recipes/formulas/target.json).

![Creatures with changed formulas](../img/study8-formulas.jpg)

## 4. A push that is taken away

`skew` makes a kernel lopsided, which gives everything a preferred side ([study 4](4-shapes.md)).

- *From nothing,* lopsided rules gave 2 creatures in 400. Most worlds become drifting crystals whose cells cannot live alone.
- *Climbing.* Resting creatures were pushed with a lopsidedness of 0.4, which was then lowered in five steps to 0. At every step six
  copies per line were tried, five of them changed, and the fastest survivor went on. A second climb did the same without ever pushing.

| Lines that move at the end | With a push | Without |
|---|---|---|
| Flat, 12 lines, three different dice | 5, 4, 5 | 6, 8, 5 |
| Volume, 4 lines | 4 | 4 |

- *Only taking it away,* with no other change: of 5 creatures that survived to the end none flew on.

The movement does not outlive the push. What makes creatures move is the selection for speed, and it needs no push.

## 5. Tired matter with other formulas

Searches that began with tired creatures and also changed formulas:

| Search | Recipes | Finds | Full test: passed of those chosen by eye |
|---|---|---|---|
| Flat, from 30 tired creatures | 960 | 84 | 11 of 20 |
| Flat, from the best of them | 1824 | 71 | 16 of 26 |
| Volume, from 16 tired creatures | 336 | 32 | 11 of 15 |
| Volume, from the best of them | 768 | 50 | 10 of 20 |

The second search of each kind asked for a larger distance between finds (1.3). Examples are
[centipede](../../recipes/tired/centipede.json), [comb](../../recipes/tired/comb.json),
[stingray](../../recipes/tired/stingray.json) and [crown](../../recipes/tired/crown.json), which sheds drops from its rim as
it crawls. In volumes [bells](../../recipes/tired/bells.json) swim and divide.

![Creatures of tired matter in volumes](../img/study8-volumes.jpg)

## 6. When several meet

Three to five copies of one creature were aimed at the middle of an empty world of 512 units (`tools/studies/gather.py`), in 4 to 12 worlds for
each creature. Most turn before their bodies touch, because the rules reach further than the body. What follows depends on the creature:

![Seven meetings, time runs to the right](../img/study8-gather.jpg)

| Creature | Worlds | What happens |
|---|---|---|
| [medusas](../../recipes/meetings/medusas.json) | 4 | All four stop in front of each other, wait for a while and leave in other directions |
| [stingrays](../../recipes/meetings/stingrays.json) | 7 | All three turn away and live on |
| [frills](../../recipes/meetings/frills.json) | 7 | The same, slowly |
| [beetles](../../recipes/meetings/beetles.json) | 6 | Of four, all live on in 2 worlds, one dissolves in 3, two in 1 |
| [crowns](../../recipes/meetings/crowns.json) | 7 | One to three of the four stop and stay as wheels until the end of the run; the others fly off |
| [ladders](../../recipes/meetings/ladders.json) | 7 | Most break into shorter pieces, which go on alone |
| [centipedes](../../recipes/meetings/centipedes.json) | 12 | **New ones appear in the empty gap between them**, before any two have touched. Four became 5 or 6, five in a smaller world 7 to 14 |
| [crowns-multiply](../../recipes/meetings/crowns-multiply.json) | 6 | They divide on their own; three became 7 to 9 |

One centipede alone did not do this in any of its runs. So centipedes multiply when there are several, as the pairs of
[study 5](5-collisions.md) do, but without contact. In the resolution of the film (4 pixels per unit) the five of the smaller world became 29.

In volumes, three [balls](../../recipes/meetings/three-balls.json) and two [open mouths](../../recipes/meetings/two-mouths.json) were tried in 6
worlds each, for 15 to 22 units of time. All of them lived on.

## 7. Limits

- *Full test* means 12 copies, turned and disturbed, one of them at double resolution, and 4 with half the time step. The numbers
  in the tables come from a quick test: one creature alone, one copy, one disturbed copy. About two in five of the finds chosen for the full
  test failed it.
- The order is measured on creatures that were seen for 10 units of time without a break. Dividing or merging ones are missing.
- The map, the twist and the large worlds are one start each. The four tired and four untired fliers of the pair test were
  picked by hand, and each pair met once.
- Some movements need their time step: `pulser-0060`, one of the resting creatures, falls apart at half of it. The two in
  the figure do not.
- Speeds in body lengths favour small creatures.

## 8. Repeat it

```
ka run recipes/tired/flock.json --steps 6000 --states-every 15 --out runs/flock
ka render runs/flock --out flock.mp4
ka search recipes/tired --watch a,b --formulas 0.7        # needs recipes with the same channels
python tools/studies/flock.py map 5000       # also: size, zones, starts, twist, volume, balls
python tools/studies/flock.py meet 0 recipes/tired/small-comet.json      # also: density
python tools/studies/gather.py meet recipes/tired/beetle.json 4 512 64   # section 6
python tools/studies/tired.py random 2d 300  # also: known, compare, wake, onset
python tools/studies/formulas.py 2d 300      # and formula_children.py
python tools/studies/scaffold.py find 2d 100 # also: climb
python tools/studies/verify.py creature.json # the full test
```
