# Study 1: chirality

2026-12-30. *What happens to creatures when a rule tells left from right?*

Every channel gets an extra term κ · cross(A, B), where A and B are the directions towards two kinds of matter. The rule
stays the same when the world is turned, but not in a mirror. κ sets the strength, its sign the hand.

**In short**

1. **Turning does not grow smoothly with κ, it jumps.** Two different creatures live by the same rule.
2. **Almost every creature can be made to turn**, also those with one colour only.
3. **Spinners have a hand of their own.** Both hands share a world until κ passes a limit; then all turn the same way.
4. **A very weak coupling can stop cells from dividing.** This was the surprise.
5. **Worms and snakes do not care.** They curl no more than without the coupling.

![Six worlds](../img/study1-effects.jpg)

## 1. A jump, and two creatures for one rule

One hopper alone, κ from −10 to 10, four disturbed starts each:

![Turning and speed against the coupling](../img/study1-jump.png)

Up to κ ≈ 2.8 it is a glider on a curve that gets tighter with κ (radius over 100 at κ = 0.5, 26 at 2.5). Then it becomes a
spinner: twice as fast, 15% larger, turning by 42° per unit of time however strong the coupling. On the way back the
spinner lives on down to κ ≈ 1.5; at κ = 1 it dies or turns into the glider. In between both exist, and only the start
decides. [`glider-or-spinner`](../../recipes/chiral/glider-or-spinner.json) shows them side by side. Negative κ gives
mirror images. The jump is there at double resolution too.

## 2. Which creatures respond

29 creatures (23 finds of M3 and 6 older ones), κ up to ±16, two starts each:

- 25 turn, and +κ and −κ give mirror images. `glider-0734` does not. Of the three slow wobblers one shows no effect; the
  other two move too little and too irregularly to tell.
- Creatures with one colour respond as well. For them A is the direction to nearby matter and B the direction to matter
  further away. `glider-0369` flies straight at κ = 0, turns by 14° at 0.5 and by 45° from 1 on: a jump again.
- `orbs-ch2` and `glider-0514` turn very little. Creatures that are almost symmetric give the coupling nothing to work with.
- 12 of 29 survive even κ = ±16, the others die somewhere between 1 and 16. `hoppers2` and `spinner-0471` do it the other way round: they die at weak coupling and live
  at strong.

## 3. Both hands in one world

Spinners choose a hand even without coupling; the start decides. Eight copies and eight mirror images in one world, after
300 units of time, as clockwise : anticlockwise:

| κ | 0 | 1 | 2 | 3 | 4 | 6 | 8 |
|---|---|---|---|---|---|---|---|
| `swirls` | 8 : 8 | 8 : 8 | 8 : 8 | 8 : 8 | 10 : 6 | **16 : 0** | 16 : 0 |
| `spinner-0647` | 8 : 8 | 8 : 8 | 8 : 8 | 8 : 8 | 8 : 8 | **16 : 0** | 16 : 0 |
| `spinner-0885` | 8 : 8 | 8 : 8 | **12 : 0** | 13 : 0 | 16 : 0 | 14 : 0 | 15 : 0 |

The wrong-handed ones are not killed, they turn round (a few of `spinner-0885` die on the way). Before that they only spin
more slowly: a swirl against the coupling goes from 60° to 47° per unit of time, then changes its hand.

## 4. A little chirality stops division

Creatures after 500 units of time, from a single one, in six disturbed starts (four below κ = 0.25):

| κ | 0 | 0.05 | 0.1 | 0.15 | 0.25 | 1 | 4 |
|---|---|---|---|---|---|---|---|
| `divider-1666` | 13–16 | 14–15 | 1, 1, 1, 11 | **1** | **1** | 1 | 1 |
| `divider-0818` | 3–14 | 2–13 | 2–16 | 1–3 | **1** | 1 | 1 |
| `divider-1042` | 14–15 | | | | | | 8–13 |
| `divider-0976` | | | | | | 21–23 | **1** |

At κ = 0.25 the coupling bends the path of `divider-1666` only slightly, yet no cell divided in any of the starts, nor at
double resolution. The other eight dividing cells were tried at κ = ±4 only, and all of them still divide. In the six
that could be measured, the content does not rotate noticeably (less than about 2° per unit of time).

I do not know the reason. The two sensitive cells travel while they live, and a turning cell is lopsided (`stretch` 1.35
instead of 1.15), so perhaps division needs a symmetric moment that the coupling prevents. That is a guess.

## 5. Nothing for worms and snakes

`worms-2` and `snakes3` in full worlds, κ = ±2 and ±6, both kinds of coupling: the same nets of worms as before, or
nothing at all when the coupling is strong. Worms roll up into a spiral now and then, but they do that without the coupling
too, and I see no preferred direction. I did not measure curvature, so a
weak effect could have been missed.

## Limits

- "Turns" means the median over two to four starts. The flips and jumps lie between the values tried.
- κ is not comparable between creatures: the same number is a strong push for one and a weak one for another.
- I found no description of these effects in the papers listed in [DESIGN.md](../DESIGN.md#3-literature-what-is-known-and-what-looks-open),
  which is not proof that there is none.

## Repeat it

`tools/studies/chirality.py` (which creatures respond), `hands.py` (both hands), `rotation.py` (turning inside cells), and
for the jump, with both creatures in every world:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe sweep recipes/chiral/glider-or-spinner.json --x params.kappa=0:6:13 --steps 4000 --out runs/jump
```
