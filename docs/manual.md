# Manual

A command-line lab for continuous cellular automata (SmoothLife, Lenia and relatives): describe a world in a JSON
recipe, run it fast on the GPU, get metrics, states and frames as files. Background, measurements and roadmap are in
[docs/DESIGN.md](DESIGN.md).

## Getting started

Needs the .NET 10 SDK and a GPU with OpenGL 4.5. From the root of the repository:

```powershell
dotnet build src/Cli -c Release
```
```powershell
./src/Cli/bin/Release/net10.0/ka.exe selftest
```
```powershell
./src/Cli/bin/Release/net10.0/ka.exe run recipes/chiral-hoppers.json --steps 3000 --frames-every 500 --out runs/first
```

| Command | Purpose |
|---|---|
| `ka run <recipe>` | Simulate one recipe. `ka help` lists all options |
| `ka sweep <recipe>` | Try many values of one or two parameters and draw the map |
| `ka search <recipes>` | Try thousands of recipes unattended and collect different creatures that survive alone |
| `ka isolate <run>` | Cut out one creature, test whether it lives alone, save it as a small recipe |
| `ka render <run>` | Turn the saved states of a run into a video or pictures |
| `ka sheet <run>...` | Put many moments of one run, or the last states of many runs, on one page |
| `ka bench` | Measure speed for common sizes, or for one recipe with `--recipe` |
| `ka selftest` | Compare the GPU with a slow CPU reference; run it first on a new machine or driver |

Any recipe value can be replaced: `--set params.kappa=-3 --set kernels.direction.rings.0.r=14`. Each command prints one
line of JSON to stdout and messages for people to stderr. Exit codes: 0 success, 1 failure, 2 wrong usage or recipe.

Two examples, a video and a parameter map:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe run recipes/from-v1/mitosis.json --steps 2400 --states-every 20 --out runs/mitosis
```
```powershell
./src/Cli/bin/Release/net10.0/ka.exe render runs/mitosis --out runs/mitosis.mp4 --palette ember --width 720
```
```powershell
./src/Cli/bin/Release/net10.0/ka.exe sweep recipes/chiral-hoppers.json --x params.kappa=-6:6:9 --y params.mu=0.17:0.23:5 --out runs/map
```

Videos need [ffmpeg](https://ffmpeg.org): on the search path, in the variable `KA_FFMPEG`, or given with `--ffmpeg`.
Rendering never simulates, so the same run can be drawn again in other ways. How to choose colours, materials and camera
paths is in [Pictures and videos](#pictures-and-videos).

## Output of a run

| File | Content |
|---|---|
| `recipe.json` | The recipe with all overrides and defaults filled in; running it again repeats the run |
| `run.json` | Seed, scale, timing, GPU, warnings and outcome: `active`, `frozen`, `filled`, `dead`, `invalid` or `interrupted` |
| `metrics.csv` | The world over time: mass, activity (share of the mass changing per unit of time), occupied area, complexity, and shape, motion and events of its creatures |
| `creatures.csv` | One row per creature: parent, how it was born and ended, shape, speed, drift, turning |
| `tracks.csv` | Where every creature was, and its shape, at each look |
| `sheet.png` | Eight moments of the run on one page |
| `frames/*.png` | One colour per channel, added up |
| `states/*.npz` | Half-precision array (channel, y, x), in a volume (channel, z, y, x): `numpy.load(path)["state"]` |

`ka sweep` writes `sheet.png` (the map), `sweep.csv` (one row per world), `recipe.json` and `run.json`.

## Creatures

A creature is a connected piece of matter with what it encloses, such as a cell and its nucleus. It is followed from one
look to the next (`--track-every`, by default once per unit of time). When one channel fills the world like a tissue,
`--watch body` counts only the channels that matter. All lengths are in world units, times in units of `dt * steps`,
angles in degrees; positive turning is clockwise on the picture.

| Column | Meaning |
|---|---|
| `speed`, `drift` | Length of the path per unit of time, and the straight distance per unit of time. Circling and wobbling creatures have speed but little drift |
| `turning` | Steady change of direction per unit of time |
| `stretch` | 1 for a disc, more for longer shapes, also when they curl: about a third of length / width. Thin hairs on a thicker body do not count |
| `holes`, `meshes` | Enclosed empty areas, and those much wider than the strands around them |
| `divisions`, `mergers`, `deaths` | Events since the start. They count once they have lasted 10 units of time |

`run.json` and `sweep.csv` sum this up in one word, `behaviour`, judged over the second half of a run:

| Behaviour | Rule |
|---|---|
| `net` | `stretch` above 5 and at least 3 `meshes` |
| `worms` | `stretch` above 5, or above 2 without many divisions |
| `dividing` | More than one division per two creatures |
| `gliders` | Move, and either get somewhere or turn steadily |
| `restless`, `resting`, `none` | Move without getting anywhere, stay in place, nothing left |

The word is a rough guide for sorting many worlds, so look at the sheet before believing it. In mixed worlds the larger
creatures decide.

## Searching for creatures

```powershell
./src/Cli/bin/Release/net10.0/ka.exe search recipes/found recipes/from-v1 --random 1,2,3 --count 2000 --out runs/search
```

Expect the first finds after a few minutes. Random recipes mostly freeze or die: in a run with 409 of them none gave a new
creature, so give the search something to start from. Half of the new recipes are changed copies of creatures found so
far, the others are changed copies of the given recipes or random ones (`--random` sets their numbers of channels). Without recipes, everything starts from random. The creatures
of the given recipes are learned first, so that they are not reported as finds. A `creatures` folder of an earlier search
can be given to continue from there. The same `--seed` repeats a search exactly.

With `--formulas 0.7`, seven of ten new recipes also get a changed formula of growth: another shape of the bump, or a
second condition that adds to it, damps, limits or switches it. Changes add up over generations. In equal tests it gave
about as many finds as changing numbers alone, but more unusual shapes ([study 8](studies/8-three-ideas.md)).

A creature is kept when it passes two tests:

1. **It lives alone.** It is cut out, settles alone for 100 units of time in an empty world and is cut out again. Then this
   creature must survive 200 more units in six copies: one as it is, five turned and with every value changed at random by
   up to 30%. The last copy lives at double resolution, because some shapes only exist on a coarse grid. All copies must
   do the same thing: stay one creature of the same size, or divide into creatures of its size. Growing without end,
   falling apart, freezing and dying all fail.
2. **It is different.** Speed, straightness, turning, stretch, holes, size, activity, division rate and the mix of channels
   give a distance between two creatures. A new one must be at least 1 away from all others (`--distance`), and further
   away than its own copies are from each other. Bigger, mirrored or recoloured versions do not count.

| File | Content |
|---|---|
| `creatures/*.json` | One recipe per find, with the creature inside. `ka run` plays it, and it can be shared as it is |
| `sheet.png` | A close-up of every find |
| `archive.csv` | Traits of all known and new creatures, and the nearest other one |
| `run.json` | The settings, and how many recipes ended in which way |
| `experiments.csv` | How far every recipe got: `dead`, `frozen`, `filled`, `no creature`, `too large`, `dies alone`, `grows`, `freezes`, `unstable`, `known` or `new` |

The names begin with what the creature does: `divider`, `worm` (stretched), `pulser` (stays in place), `spinner` (turns
steadily), `glider` (gets somewhere) or `wobbler` (moves without getting anywhere).

`ka isolate runs/first` does the same test with a creature of one run and writes `creature.json`. `ka isolate creature.json`
repeats it, for example to check a shared creature on another computer.

`ka search folder --as-given --distance 0` puts recipes made elsewhere, for example by a script, through the same tests
without changing them, and keeps every survivor. The studies in `tools/studies` work this way. With `--trials 1` the test
is a quick look, 4 to 5 times faster: one copy as it is and one disturbed. `--watch a,b` leaves out channels that are not
part of the body, such as a trail. Recipes that differ in their formulas of growth run side by side like those that differ
only in numbers.

`tools/replay.py creature.json` plays a creature with nothing but Python and NumPy. It is slow and independent of the GPU
engine, so what lives in both does not depend on either.

## How a world works

Every channel holds a value from 0 to 1 per cell. In each step:

1. **Potentials** are computed: weighted sums of channels seen through **kernels**.
2. A **growth** formula per channel turns potentials, channels and parameters into a rate of change.
3. `new = clamp(old + dt * growth, 0, 1)`, for all channels at the same moment.

Potentials cost time; kernels do not. Any number of kernels, of any size, can be added up in one potential for free.

```json
{
  "schema": 1,
  "name": "example",
  "world": { "size": [512, 512], "dt": 0.1 },
  "channels": ["body", "core"],
  "kernels": {
    "near": { "rings": [ { "r": 10, "width": 4 }, { "r": 24, "width": 7, "weight": -0.36 } ] },
    "direction": { "rings": [ { "r": 12, "width": 4 } ], "angular": 1 }
  },
  "potentials": {
    "u": [ { "kernel": "near", "from": "body" }, { "kernel": "near", "from": "core", "weight": 0.3 } ],
    "to_body": [ { "kernel": "direction", "from": "body" } ],
    "to_core": [ { "kernel": "direction", "from": "core" } ]
  },
  "params": { "mu": 0.2, "sigma": 0.03, "kappa": 3 },
  "growth": {
    "body": "bump(u + kappa*cross(to_body, to_core), mu, sigma)",
    "core": "bump(u, 0.1, 0.02) - 0.1*core"
  },
  "init": { "type": "patches", "seed": 1, "count": 12, "radius": [14, 40] }
}
```

**World.** Lengths are in world units. `--scale 2` calculates the same world with 2 pixels per unit: a sharper picture,
not a bigger world. Width and height in pixels must be powers of two from 64 to 4096. The world wraps around. A third
size makes it a [volume](#worlds-with-three-dimensions).

**Kernels** are one of:

- `rings`, each with `r`, `width` and optionally `weight` (its total, default 1), `innerSlope` and `outerSlope` (above 1:
  steeper, below 1: flatter) and `cutoff`;
- `profile`, a formula of the distance `r`, with a `cutoff`. It is scaled so that its absolute values add up to 1.

Two options make a kernel depend on direction:

- `"angular": 1` gives a vector pointing towards matter. Use it through `dot`, `cross` or `length`. Creatures still
  behave the same in every direction, and `cross` tells left from right.
- `"skew": { "angle": 0, "amount": 0.5 }` looks further in one fixed direction (0 right, 90 down). Even 0.1
  makes many creatures fly on one heading.

**Growth formulas** know `+ - * / ^`, channels, potentials, params and these functions:

| Function | Meaning |
|---|---|
| `bump(x, mu, sigma)` | Lenia growth: 1 at `mu`, falling to -1; `2*gauss(x, mu, sigma) - 1` |
| `skewbump(x, mu, sigmaLeft, sigmaRight)` | The same with different widths on each side |
| `plateau(x, low, high, softness)` | SmoothLife growth: 1 between `low` and `high`, -1 outside |
| `gauss(x, mu, sigma)`, `sigmoid(x, center, width)`, `step(edge, x)` | Shapes from 0 to 1 |
| `dot(v, w)`, `cross(v, w)`, `length(v)` | From vectors to numbers |
| `min max clamp mix abs exp sqrt pow sin cos tanh` | As usual; `mix(a, b, t)` goes from `a` to `b` |

**Starts** (`init`): `noise` everywhere, random `patches` of noise, uniform `spots` at given places, or a saved `creature`,
also several copies of it: `"places": [ { "x": 100, "y": 128, "angle": 45, "mirror": true }, … ]`. Other creatures of the
same rule go into `"patches": { "name": … }`, and a place asks for one with `"creature": "name"`. A start depends only on the recipe and
its `seed`, not on the scale.

## Matter that moves

Usually matter grows and vanishes. With `flow` it moves instead, and its amount stays the same.

```json
"channels": ["body"],
"kernels": { "ring": { "rings": [ { "r": 6, "width": 2.5 } ] }, "here": { "rings": [ { "r": 0, "width": 1.5 } ] } },
"potentials": { "u": [ { "kernel": "ring", "from": "body" } ], "dense": [ { "kernel": "here", "from": "body" } ] },
"params": { "mu": 0.25, "sigma": 0.12 },
"flow": { "spread": 0.3, "attraction": { "body": "10*gauss(u, mu, sigma) - 2*dense^2" } }
```

- `attraction` has a formula for every channel that flows. Matter moves up its slope: if attraction rises by 1 per unit of
  length, matter moves at a speed of 1.
- `spread` is how fast matter disperses by itself (a diffusion constant). It must be above 0.
- A formula sees flowing channels only through kernels. To keep matter from piling up, subtract a term like
  `2*dense^2`, where `dense` looks through a small kernel. Values above 1 are normal; `--bright` sets the brightest value.
- Flowing channels need no `growth`. With one, both happen: `"growth": { "body": "0.1*food*body" }`.
- If `ka run` reports `flickering`, matter jumps back and forth in every step. Use a smaller `dt`.

Matter can also carry its rule with it. Then several kinds live in one world and compete for the same matter:

```json
"species": { "green": { "mu": 0.2, "tag": 1 }, "red": { "mu": 0.3, "tag": -1 } },
"signals": { "scent": "body*tag" }
```

- `species` gives each kind its own values for some params. Matter takes them along wherever it goes.
- `signals` are formulas of channels and params that kernels can look at like channels. This is how matter tells its own
  kind from others.
- When different kinds meet in a cell, chance decides which of them takes all the matter there. A kind with more matter wins
  more often, and so does one with more `"strength"`, an optional formula in `flow`. Strength is a growth rate: where two kinds
  are mixed, the share p of one changes by about (difference in strength) · p · (1 - p) per unit of time. At `--scale 1` strong
  kinds spread faster than at `--scale 4`: 1.4 times as fast for a difference of 1, twice as fast for 4.
- `init` hands out species in turn, or as listed in `"species": ["green", "red"]`. Spots and places can name their own.
- Pictures and metrics show every species as a channel of its own, so the first one is green in the default palette. Saved
  states hold the channels, then the carried params.
- A creature saved by `ka isolate` can consist of several species. It passes only if it keeps all of them.

`ka search --flow` makes random recipes with moving matter. Most rules with one kind of matter come to rest. What moves needs
one-sided attraction: A is drawn to B, and B does not care or flees.

## Worlds with three dimensions

A third number in `world.size` turns the world into a volume, and rings become shells:

```json
"world": { "size": [64, 64, 64], "dt": 0.1 }
```

`run`, `sweep`, `sheet`, `render` and `isolate` work as for flat worlds; `recipes/volume` has examples. `search` needs
`--volume` to look for creatures there (see below), and `flow` and `species` do not know volumes yet.

- Every side has 64 to 512 pixels, a power of two. A step in 64³ takes about as long as in a flat world of 512². In 128³
  it takes 7 times and in 256³ 60 times as long, so explore in 64³ and draw with `--scale 2`.
- A flat recipe does not simply live on in a volume, because a shell has more room far from its centre than a ring. Growth
  centres have to be found again: `ka sweep` with small worlds shows quickly where matter neither dies nor fills everything.
- x points right, y down and z away from the viewer. Spots and places have a `z` as well. A place is turned by `angle` around
  its `axis`, for example `"angle": 90, "axis": [1, 0, 0]`.
- Vectors of `"angular": 1` have three components. `cross(v, w)` is a vector here. What tells left from right is
  `triple(u, v, w)`, because in a volume that takes three directions.
- The metrics count volume as `area`. `stretch` is 1 for a ball and 2 for a rod
  about 4 times as long as thick, `holes` are cavities without a way out, and `meshes` are tunnels:
  1 for a torus. Positive `turning` with a `drift` means a path like a right-handed screw. `tracks.csv` has a column `z`.

To search for creatures with three dimensions:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe search recipes/found recipes/volume --volume --count 500 --out runs/volume-search
```

It works like a flat search, with the same tests, in worlds of 64³. Flat recipes are carried over: shells instead of rings, small
enough for the world, and chance looks for growth centres and widths that fit. That needs growth like `bump(u, mu, sigma)` with
params, and kernels without directions. Expect about 25 recipes per minute, and a find every two minutes. Creatures that need
more room than 64³ are left out as `too large`.

How volumes are drawn is described in [Pictures and videos](#pictures-and-videos).

## Pictures and videos

[docs/looks.md](looks.md) shows all palettes, materials and views side by side.

**Colours.** `--palette NAME` gives every channel a colour of its own: `neon` (default), `ember`, `ocean`, `mono`, and `paper`
on light ground. In the others a channel runs through several colours from faint to strong matter: `lava`, `aurora`, `abyss`,
`dusk`, `gold`, and on light ground `botanic` and `blueprint`. Own colours are given as background, then one per channel, with
`>` between the colours of a ramp: `--colors "#000,#305>#f60>#fec,#0cf"`.

**Camera.** All of these work in `ka render`. Values joined by colons belong to evenly spaced moments of a video. Two values
are joined by an even change, more by a smooth curve that stands still between equal values.

| Option | Meaning |
|---|---|
| `--turn 30`, `--tilt 25` | Where the camera stands, in degrees to the left and above. `--turn 0:360` walks once around |
| `--zoom 1:1:3` | Enlarges the middle: here the camera waits for the first half, then comes closer |
| `--at X,Y` or `X,Y,Z` | What the camera looks at, in world units; several places joined by colons make a path |
| `--follow` | Looks at the creature that was seen longest |
| `--eye X,Y,H` or `X,Y,Z` | The camera itself flies through these places, instead of circling around `--at`, and looks where it flies. In a landscape H is its height above the plane; in a volume it needs `--endless`. With `--at` as well it looks at that place, which may move too. `--turn` and `--tilt` turn its head further, by 0 if not given |
| `--crop X,Y,W,H` | Only a part of the world; in a volume `X,Y,Z,W,H,D` |
| `--width`, `--height` | Size of the picture. A flat world is cut to this shape |
| `--frames 240` | Spreads the saved states over so many pictures. One state is enough for a walk around it |
| `--blend 2` | Every picture is the mean of so many saved states in a row. Calms matter that flickers from step to step, see below. With `--follow` the mean moves along with the creature, which stays sharp |
| `--between` | With `--frames`: also draws the moments between two saved states, as a mix of both. For slow motion, or for more pictures than there are steps |
| `--fog 60` | Hides what is further than so many world units from what the camera looks at: one creature instead of rows of copies. With `--eye`: from the camera. May change, as in `170:90`. Landscapes and `--endless` |
| `--blur 1` | Depth blur: width of a point at the horizon in percent of the picture's height. Needs `--samples 4`. Landscapes and `--endless` |
| `--shutter 0.5` | Motion blur of the camera: how much of the time between two pictures its shutter is open. For fast flights over landscapes. Needs `--samples 4` |

**Flat worlds as landscapes.** `--bars square`, `round` or `smooth` turns every pixel into a bar as high as its value. The
world repeats up to the horizon, as it does in the simulation. With `--tilt 90` one looks straight down and sees the flat
picture, so a video can begin flat and end near the ground:

```powershell
./src/Cli/bin/Release/net10.0/ka.exe render runs/mitosis --out runs/landscape.mp4 --bars square --palette abyss --tilt 90:90:30:9 --turn 0:0:25:50 --zoom 1:1.3:2.5:4 --bar-height 0.05:0.05:9:12
```

`--bar-height` is the height of a full pixel in world units (default 10), `--bar-size` the width of a bar. `--lines 16` draws a
faint grid on the plane, with a line every 16 units; it appears as the camera leaves the view from above.

**Low flights.** `tools/flight.py` looks for a way between moving creatures and prints the options for it. This one dives from 90 units
to 6 and goes on just above the ground:

```powershell
python tools/flight.py runs/mitosis --speed 150 --height 90:40:6:6 --tilt 90:40:5:5
```

With `--chase 62` instead of `--speed` the camera stays 62 units behind the creature that goes furthest. Here it also rises above the
trail at the end:

```powershell
python tools/flight.py runs/beetles --chase 62 --height 24:24:24:50:125 --tilt 14:14:14:33:66
```

**Volumes** are lit by a lamp at the upper left.

| Option | Meaning |
|---|---|
| `--look NAME` | `soft` (default): bodies one can look into. `solid`: closed surfaces like clay, the clearest for shapes. `glass`: clear bodies with reflections. `glow`: matter shines by itself. `beads`: a ball for every pixel. `dots`: specks of light. `layers`: thin plates |
| `--endless` | Repeats the world in all directions instead of drawing a box. Best for single creatures: they become a flock |
| `--density 1` | Larger makes `soft` bodies more solid, smaller shows the inside like an X-ray picture |
| `--grain 1` | Size of beads, distance of dots and layers, in world units |
| `--samples 2` | 2 x 2 rays per pixel, for smoother edges |
| `--wires 0.4` | Draws the edges of the box as grey wires, in percent of the picture's height, instead of faint lines |
| `--no-frame` | Leaves out the edges of the box |
| `--slice 32` | The layer at this depth, drawn like a flat world, also as bars |

```powershell
./src/Cli/bin/Release/net10.0/ka.exe render runs/volume --out runs/volume.mp4 --turn 0:360 --frames 240 --look solid --palette dusk
```

`run`, `sweep`, `sheet` and `isolate` know the colours and the options for volumes too, except `--slice`.

**Creatures with a tail.** Tiredness and trails stay behind a creature. To let `--follow` look at its body, leave their channel
out when the run is made: `ka run recipes/tired/stingray.json --watch a,b`.

**When a video shakes.** Usually the world is not shown often enough: save a state for every picture, with little time between them
(`--states-every 1` or 2, from `--states-from` on). Some matter really flips between two states from one step to the next, however small
the steps are; `--blend 2` shows its mean. A smaller step, `ka run --set world.dt=0.05` with twice the steps, is the third remedy, but it
can change the creature: [looks.md](looks.md#why-some-clips-shook) lists examples.

**One glider without copies.** `--follow --no-frame` moves the box along with the creature, so that it is never cut in half.

**The film.** `tools/film.py` holds the 34 takes of the film and joins them on the bars of the music.
`tools/short.py` cuts [upright shorts](looks.md#upright-for-phones) out of them.
`tools/covers.py` makes the [thumbnails and covers](looks.md#thumbnails-and-covers).

**The clips.** `tools/clips.py` holds a list of finished shots, each a recipe with its length, camera and colours, and draws them:

```powershell
python tools/clips.py runs/clips runs/videos --small medusa
```

`--small` makes a quick preview and a strip of six stills; without it the clip has 1920 x 1080 pixels.

## Repeating results

The same recipe gives bit-identical results on the same GPU and driver. Elsewhere, tiny rounding differences grow until
individual creatures end up in different places, so expect the same kinds of patterns but not the same picture. A saved
creature is the safest thing to share: it starts alone, and it has already survived being disturbed.

## Recipes

**[docs/catalog.html](catalog.html) shows all of them** as pictures with a short description: open it from a copy of this
repository in a browser. One can search and filter, look at every pattern from near and at six moments, and tick favourites.
`tools/catalog.py` draws it; the texts are in `tools/catalog.json` and in the overviews below.

- `recipes/chiral-hoppers.json`: gliders that all circle the same way.
- `recipes/colours/`: creatures that changed when they got a second colour, from [study 2](studies/2-colours.md).
- `recipes/chiral/`: what a rule that tells left from right does to creatures, from [study 1](studies/1-chirality.md).
- `recipes/trails/`: creatures that sense where they have been, from [study 3](studies/3-trails.md).
- `recipes/shapes/`: creatures that live by other forms of growth and rings, from [study 4](studies/4-shapes.md).
- `recipes/collisions/`: pairs that multiply, stop, fuse or vanish, and a flock, from [study 5](studies/5-collisions.md).
- `recipes/meetings/`: several copies of one creature that meet or live side by side, from [study 8](studies/8-three-ideas.md#6-when-several-meet),
  and `gliders-and-spinners`, a pair of study 5 in four places. They are not in the catalog.
- `recipes/species/`: species that compete for the same matter, and `recipes/flow/`: creatures of matter that is never made or
  lost, from [study 6](studies/6-species.md).
- `recipes/volume/`: the first creatures of worlds with three dimensions, among them two cells that divide, and `tubes`, a
  world of tubes that close into rings ([results](DESIGN.md#8-roadmap)).
- `recipes/volume-found/`: 27 creatures with three dimensions found by `ka search --volume`, with
  [an overview](../recipes/volume-found/README.md). Among them the first that fly straight, in circles and along a corkscrew.
- `recipes/volume-shapes/`: knots, linked rings and hollow balls of living matter, and a corkscrew that keeps its hand, from
  [study 7](studies/7-only-in-3d.md).
- `recipes/tired/`: creatures of matter that gets tired, and crowds that agree on a direction (`flock`, `column`, `comets`,
  `herd` and, in three dimensions, `balls`), with [an overview](../recipes/tired/README.md), from
  [study 8](studies/8-three-ideas.md).
- `recipes/formulas/`: seven creatures with other formulas of growth, also from study 8.
- `recipes/smoothlife.json`: SmoothLife gliders that turn into a net.
- `recipes/from-v1/`: 63 patterns converted from v1 by `tools/convert_v1.py`, as starting points for search.
- `recipes/found/`: 35 creatures found by `ka search`, with [an overview](../recipes/found/README.md). Each file holds the
  recipe and the creature, so `ka run` shows it at once.

## Roadmap

| Milestone | Content | Done when |
|---|---|---|
| **M1 Engine and `run`** (done) | FFT engine on the GPU, recipe format, `ka run`, `ka bench`, `ka selftest`, metrics, states and frames | The self-test passes and 1024² with 2 channels is at least 25 times faster than v1 (reached: about 30 times) |
| **M2 Observation** (done) | Tracking single creatures: speed, turning, division, death. Contact sheets, `ka render` for pictures and videos, `ka sweep` for two-parameter maps | The metrics file alone tells hoppers, dividing cells and worms apart (reached: on seeds not used for tuning, every living test world got the label that fits its picture) |
| **M3 Search** (done) | Many small worlds per batch, random and mutated recipes, an isolation test that checks whether a creature survives alone, an archive that collects variety, `ka search` and `ka isolate` | An unattended run yields 20 or more distinct verified creatures (reached: 36 in 15 minutes, 35 of them confirmed by further tests) |
| **M4 Research** (done) | The studies below, each with a short written result, including negative ones | All five studies are written up (reached) |
| **M5 New physics** (done) | Matter that moves and keeps its amount, rules carried by matter, several species in one world | A stable world with two or more competing species (reached: [study 6](studies/6-species.md)) |
| **M6 Smooth life in 3D** (done) | The engine, lit pictures and videos, creatures cut out and tested in volumes, a search among volumes, shapes that only exist in 3D | A creature survives alone, turned and disturbed (reached: five). Then 10 different ones from a search (reached: 27 in 51 minutes), and a written study (reached: [study 7](studies/7-only-in-3d.md)) |

Studies, each with its results:

1. **[Chirality](studies/1-chirality.md):** rules that tell left from right.
2. **[Do more colours matter?](studies/2-colours.md)** A second one does, a third one did not.
3. **[Slow channels](studies/3-trails.md):** a channel that remembers where a creature has been.
4. **[Growth and ring shapes](studies/4-shapes.md):** what switches division on and off, and a compass.
5. **[Collisions](studies/5-collisions.md):** what creatures do when they meet. Some multiply.
6. **[Species](studies/6-species.md):** matter that moves, and three species that keep each other alive.
7. **[Only in 3D](studies/7-only-in-3d.md):** living knots stay tied, hollow balls hold, a corkscrew changes hands.
8. **[Three ideas](studies/8-three-ideas.md):** matter that gets tired starts to fly, and crowds of it form flocks.

The steps of M6 and the milestone M7 (gallery and videos, in progress) are in [docs/DESIGN.md](DESIGN.md#8-roadmap).

## Development

`src/Core` holds the engine, `src/Cli` the commands, `src/Tests` the tests:

```powershell
dotnet test src/KernelAutomata.slnx -c Release
```

`tools/prototype` is the throwaway code behind the measurements in the design document.
