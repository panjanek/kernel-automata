# Study 2: do more colours matter?

2026-12-30. *Do more colours give more complex creatures, or just more numbers to play with?*

**In short**

1. **A second colour matters.** With the same number of extra numbers in the rule, it gives about three times as many
   different creatures as more rings do.
2. **A third colour does not**, at least not here: 7 different creatures against 10 from more rings.
3. **Colours are often decoration.** Of 31 creatures with matter in several colours, 7 live just as well with one fewer:
   all of them gliders and spinners that need only one.
4. **Random rules cannot answer the question.** 4000 of them gave one creature.

## 1. The same creature, 12 more numbers

The fair comparison starts from something that lives. Eight creatures got 12 more numbers in their rule, drawn at random, 100
times in two ways:

- **four more rings** between the colours they have (3 numbers each), or
- **one more colour** with a growth bump of its own and three rings: to itself, from and to an old colour. It starts as a
  copy of the old one.

What the old colours see changes by the same amount in both cases. Every result went through the survival test (alone, turned,
disturbed, at double resolution). Then I counted how many are clearly different from the original and from each other,
**without looking at colours**: speed, turning, shape, size, activity, division.

![Different creatures from more rings and from one more colour](../img/study2-added.png)

| Start | Added | Survive, of 400 | Different |
|---|---|---|---|
| one colour | four rings | 253 | 8 |
| one colour | a second colour | 153 | **23** |
| two colours | four rings | 145 | 10 |
| two colours | a third colour | 162 | 7 |

More rings are harmless: more creatures survive, but nearly all of them remain what they were. A second colour kills more
often and changes more. The result holds when "different" is defined more loosely or more strictly (0.75 to 2 times the
usual distance: 2.1 to 3 times as many), and in any order of counting (23 to 26 against 7 to 8).

Some of them, all in [`recipes/colours`](../../recipes/colours) (13 that also differ between the starting creatures, each
tested twice):

![Creatures that gained a second colour](../img/study2-second-colour.jpg)

`swirls-plus-0003` and `swirls-plus-0090` carry satellites around a core, which I have not seen in one colour.

## 2. Taking colours away

The other direction: 38 creatures that were found with two or three channels. I cut the links between their channels, or removed one
channel, and tested whether something still does the same. To be fair to the rest, the growth centre was also moved by
what the lost channel had contributed, and every channel was tried alone with 32 combinations of growth centre and width
(1922 tests in total). Four dividing cells failed the test even when unchanged, so 34 remain:

| Matter in | Does the same with | Creatures |
|---|---|---|
| 1 colour | 1 | `glider-0369`, `glider-1065`, `spinner-0647` |
| 2 colours | **1** | `hoppers`, `hoppers2`, `orbs-ch2`, `glider-0734`, `glider-0869`, `spinner-0885`, `spinner-1703` |
| 2 colours | 2 | 20 others |
| 3 colours | 3 | `ch3-slow-orbs`, `glider-1157`, `divider-1325`, `pulser-1327` |

- The hoppers, my example of a two-coloured creature so far, need one colour. The second one follows the first and does
  little.
- No dividing cell, pulser or wobbler could do without its colours.
- The smallest share can be the one that matters: `divider-0818`, `-0976` and `-1666` have only 2 to 13% of their matter
  in the first colour. Without it they live on, but as gliders that do not divide.
- One colour can divide as well: four of the 87 single-colour survivors do.

"Needs" is a statement about small changes. A longer search might find a rule with fewer colours for some of the others.

## 3. Random rules

1000 random rules each for 1, 2, 3 and 4 colours, all with 36 numbers and the same distributions:

| Colours | Dead | Frozen | Fills the world | Active, but failed the test | Creatures |
|---|---|---|---|---|---|
| 1 | 17% | 71% | 0% | 12% | 1 |
| 2 | 3% | 77% | 2% | 19% | 0 |
| 3 | 1% | 78% | 6% | 15% | 0 |
| 4 | 0% | 83% | 7% | 11% | 0 |

More colours keep more rules from dying, but what they give is frozen patterns and full worlds, not individuals. This is the
"more activity, not more individuals" of the [first experiments](../DESIGN.md), now with an equal number of numbers.

## What to do with it

Search with two colours. Go to three for looks, or for a purpose, such as the trail of [study 3](3-trails.md) or
two species, but not in the hope of more kinds of life.

## Limits

- Four starting creatures per group. `glider-1065` gained nothing from a second colour (2 against 2).
- The third colour was tried on two-coloured creatures that were already the result of a search.
- "Different" is measured by behaviour and outline. A creature that only looks different does not count.

## Repeat it

`tools/studies/cut.py` (section 2) and `colours.py` (sections 1 and 3). Look at one of the new ones:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe run recipes/colours/swirls-plus-0090.json --steps 1000 --frames-every 20 --out runs/satellites
```
