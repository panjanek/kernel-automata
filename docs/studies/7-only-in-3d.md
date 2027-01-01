# Study 7: shapes that only exist in three dimensions

2026-12-31. *A tube can be knotted and a membrane can enclose a space only in three dimensions. Do living ones hold?*

**In short**

1. **Knots hold.** Living tubes tied into a trefoil, a figure-eight and a five-crossing knot stay tied, and so do linked
   rings and Borromean rings.
2. **They hold while they grow.** A trefoil that grew to almost twice its length was still a trefoil when it reached the
   edge of the world.
3. **Hollow balls hold,** 42 and 57 units wide, with a sealed space inside. They do not heal: a hole stays a hole.
4. **Small creatures are the opposite.** Most are hollow too, and they close a hole, but they have one size. Blown up, they
   die or go back to it.
5. **The corkscrew has no preferred hand and does not keep the one it has.** One added term that tells left from right
   fixes it.
6. **The pixel grid shapes what we see.** At normal resolution rings turn into squares and balls into boxes. What is tied
   to what does not depend on that; outlines and speeds of growth do.

![Six knots and links](../img/study7-knots.jpg)

## 1. Tubes, rings and knots

The rule is that of a flat creature, [glider-0514](../../recipes/found/glider-0514.json), carried into a volume. Two numbers
scale its growth formulas: `m` the centres, `s` the widths. A ring of tube, 26 units in radius, after 1000 steps:

![Rings in 30 settings](../img/study7-rings.jpg)

In the lower half, to the right, a ring stays a ring. To the left and further down it grows longer, has to fold, and ends
up like brain coral. It never touches itself, because tubes keep each other at a distance.

**Why some of them fold so regularly.** A ring that lies flat in the pixel grid grows into a neat cross in which all four quarters look alike.
To measure that, the world was compared with itself, mirrored and turned by a quarter: 1 means that it is the same, 0 that it has nothing in common.

| Start of the [folding ring](../../recipes/volume-shapes/folding-ring.json) (`m` 1, `s` 0.85) | Step 500 | 1000 | 1500 |
|---|---|---|---|
| Flat, undisturbed | 1.00 | 1.00 | |
| Flat, noise 0.2 | 0.84 | 0.55 | 0.29 |
| Tipped by 30° | about 0.1 | | |

Nothing in the rule can break a symmetry of the start, and the grid has the same one. Noise does break it, but slowly: it differs from pixel to pixel,
and the wide rings of the kernels average it away. Another seed, five times the noise and a world of another shape gave the same cross.
Turned within its plane by 20°, the ring still became a square along the grid first. So the regular shape is neither the only way to
fill a space nor caused by the walls of the world. It comes from a round start that lies along the grid. Tipped out of its plane the ring folds irregularly
from the beginning and fills all three directions; the recipe now starts like that.

Knots and links were drawn at `m` 1.2, `s` 0.7 and followed for 3000 steps. The middle line of the tube is found by
walking through the body. A knot is told by its *determinant* (1 for a plain ring, 3 for a trefoil, 5 for a figure-eight
and also for the five-crossing knot), a link by how often two rings go through each other.

| Start | Bodies | Determinant or links | Length after 1000 and 3000 steps |
|---|---|---|---|
| [Trefoil](../../recipes/volume-shapes/trefoil.json) | 1 | 3 | 470, 475 |
| [Figure-eight](../../recipes/volume-shapes/figure-eight.json) | 1 | 5 | 591, 610 |
| [Five crossings](../../recipes/volume-shapes/five-crossings.json) | 1 | 5 | 607, 614 |
| [Two linked rings](../../recipes/volume-shapes/linked-rings.json) | 2 | linked once | 133 and 133, 138 and 135 |
| [Borromean rings](../../recipes/volume-shapes/borromean-rings.json) | 3 | no two linked | 245 to 247, 248 to 251 |

At `m` 1.0 the tube grows. The [trefoil](../../recipes/volume-shapes/growing-trefoil.json) went from 405 to about 780 units
of length in 1500 steps and stayed a trefoil at every look, with four different disturbances and with half the time step. Two linked rings grew from 121 to 360 units each and stayed linked. The trefoil and the two rings were also run at
double resolution for 1000 steps, with the same knot and link. The trefoil then grew faster, to 809 units instead of 616.

**What does not hold**

- *Too close.* Borromean rings drawn with 18 units between the tubes broke into five pieces. With 25 units they hold.
- *Too thin.* At `m` 0.95, `s` 0.6 two linked rings were cut open within 500 steps, while a trefoil held.
- *Rings have no length of their own.* At `m` 1.3 they slowly grow (`s` 0.7), or shrink and break (`s` 0.6): rings of radius
  8 and 13 were in pieces after 3000 steps, one of 20 lost a tenth of its length in 6000.
- *Open ends* stay where they are (`m` 1.2), get shorter (1.3 with `s` 0.6), or grow and shed pieces (1.0).

## 2. Closed shells

**Membranes.** In the rule of [glider-0869](../../recipes/found/glider-0869.json) matter forms sheets with stripes, and a
[hollow ball](../../recipes/volume-shapes/hollow-ball.json) made of it holds:

![Hollow balls and their cross-sections](../img/study7-shells.jpg)

| Start | Width at the end | Cavity after 500 and 2000 steps |
|---|---|---|
| Radius 18 | 42 | 21,600 and 22,000 |
| Radius 26 | 57 | 66,500 and 67,000 |
| Radius 26, wider growth (`s` 1.4) | 59 | 75,000 and 92,800, bulges towards a box |
| Radius 18, hole of radius 6 or 12 | 42 | stays open |
| Radius 18, only one half | 42 | stays open |
| Radius 18, hole, wider growth | fills the world | the rim grows into sheets and tubes |

The ball of radius 18 gave the same with half the time step, and at double resolution (1000 steps, cavity 18,900). The balls
came out of a search: a hollow ball of radius 18 in 25 carried rules with 20 settings each. After 1000 steps 13 of the 500
worlds held one to three large bodies with a cavity. Eight of them belong to two rules, glider-0869 and glider-0514, which
also makes the tubes, and only these two were followed up. In the second a ball holds too, at `m` 1.2, `s` 1.

**Creatures.** Of the 34 saved creatures of volumes, 26 enclose an empty space of more than 5% of their volume. Seven of the
hollow ones were damaged and followed for 3000 steps:

| Start | Result in 7 creatures |
|---|---|
| Filled up | 5 become hollow again, 2 die |
| A hole in the wall | 7 close it within 900 steps |
| One half cut off | 7 grow back a whole body |
| Drawn from the average wall (control) | 7 live |
| The same, radius 2 larger | 3 live, back at their own size |
| Radius 4 larger | 2 live, back at their own size |
| Radius 8 or 12 larger | all die |

Two of the seven, the glider and the spinner, are hollow only about half of the time, damaged or not.

So there are two kinds of shells. A creature is a whole that repairs itself and has one size. A membrane is a material: it
can be made in any size and shape, and it does not know that it used to be closed.

## 3. The corkscrew

[spinner-0438](../../recipes/volume-found/spinner-0438.json) flies along a corkscrew. Its rule cannot tell left from right.

- *Both hands occur.* From 32 disturbed starts, 18 paths turned right, 10 left, 4 were not steady. The mirrored creature gave
  11 right, 18 left. Together, 36 paths kept the hand that this start favours and 21 did not, which may be chance.
- *The hand flips.* Six paths were followed for 1000 units of time. Five changed hands at least once, after 40 to 700 units,
  and the sixth fell into disorder after 160. Four of the six copies divided.
- *One term settles it.* `kappa*triple(near, middle, far)` is added to what the creature senses: the handedness of the
  directions towards matter at three distances. With `kappa` 100 all 12 paths are left-handed, with −100 all 12 are
  right-handed. With 30 or −30 it is a tendency (9 and 7 of 12). Four paths with 100 kept their hand for 1000 units, and none of
  them divided. Here the [recipe](../../recipes/volume-shapes/corkscrew.json).

This differs from flat creatures ([study 1](1-chirality.md)): there a coupling makes straight paths bend. Here the path is
already twisted, and the coupling chooses between two mirror images.

## 4. Is this new?

Knotted lines that keep their knot are known from excitable media, where the line is the core of a spiral wave:
[Maucher and Sutcliffe](https://arxiv.org/abs/1706.06283) followed all torus knots up to 11 crossings. For Lenia and its
relatives, [Chan](https://arxiv.org/abs/2005.03742) describes solitons in three dimensions, and tubes and membranes have been
[seen](https://pille.iwr.uni-heidelberg.de/~tda01/). Two short web searches found no knots, links or closed membranes there.
That is a hint, not proof.

## 5. Limits

- Every shape was drawn by hand. Whether knots form by themselves was not tested.
- One rule for tubes, one for membranes. Their finest ring is hardly wider than a pixel, hence squares and boxes. A
  ring at `m` 1.05 stays much rounder at double resolution.
- Knots were measured until the tube reached the edge of the world. Figure-eight and five crossings have the same
  determinant, so a change from one into the other would only show in the pictures.
- A fault was found on the way: in volumes with three or four channels and a height of 128 or 512, the first step after the
  start of the program was wrong. It is fixed, and everything here was measured afterwards, except for the corkscrew, which
  has two channels and was not affected.

## 6. Repeat it

```
ka run recipes/volume-shapes/trefoil.json --steps 3000
ka run recipes/volume-shapes/growing-trefoil.json --steps 2000 --states-every 10 --out runs/growing
ka render runs/growing --out growing.mp4 --turn 0:120
python tools/studies/knots.py knots          # also: growing, rings, lengths
python tools/studies/shells.py balls         # also: creatures
python tools/studies/corkscrew.py hands      # also: long
python tools/studies/volumes.py              # tests the measuring on known knots
```
