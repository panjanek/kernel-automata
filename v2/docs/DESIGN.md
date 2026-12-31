# Kernel Automata v2: review, design and roadmap

Status: M1, M2 and M3 are built (see [the README](../README.md) for how they work today); the rest is planned. Written 2026-12-30.
Numbers marked *measured* come from the prototype in `v2/prototype`, run on this
machine (Intel Arc 140T integrated GPU, Core Ultra 7 265H, 64 GB). Compatibility with v1 is not a goal.

## 1. Summary

- **The FFT was the right choice in v1; its implementation was the bottleneck.** A redesigned engine needs 2 GPU
  dispatches per step instead of 40 to 400. *Measured:* 9.0 → 0.14 ms/step at 512² and 31 → 0.96 ms/step at
  1024², both with 2 channels.
- **Speed changes what the project can be.** Batching small worlds tests about 10 recipes per second (*measured*, 2
  channels, 1600 steps each, metrics included). The tool should therefore be a search instrument with a renderer
  attached, not a simulator with a frame dump.
- **Asymmetry works, in a form I did not find in the literature.** A chiral coupling between two channels makes
  gliders turn left or right on command, without giving the world a preferred direction.
- **A JSON recipe alone will not let others reproduce a video.** The dynamics are chaotic; recipes reproduce the
  species, not the picture. Saved "specimens" solve this.

## 2. Review of v1

### Worth keeping as ideas

- Signed, multi-ring kernels. Classic Lenia kernels are positive and normalised to 1. v1 normalises each ring and lets
  ring weights be negative, which gives a richer space.
- Inner and outer ring slopes, two-peak growth, per-channel decay, full cross-channel kernel matrix.
- The pattern library. All 64 recipes run on the new engine; four die out within 2000 steps, most of the rest are lively
  ([contact sheet](img/v1-recipes-on-new-engine.jpg)). They are good parents for a search.

### Performance problems

| Problem | Where | Cost |
|---|---|---|
| One dispatch and barrier per radix-2 stage, plus one for bit reversal | `ConvolutionProgram.cs:47-74` | 20 full-grid passes per 2D FFT at 512² |
| Field transformed again for every kernel | `GpuChannel.cs:66-77` | C² forward FFTs where C are enough |
| One inverse FFT per kernel, summed afterwards in real space | `growth.comp` | C² inverse FFTs where C are enough |
| `rgba32f` textures holding one complex value | `TextureUtil.cs:23` | half the memory traffic is wasted |
| Real fields stored as complex | everywhere | another factor of 2 |

With 3 channels at 512² this adds up to 18 FFTs and 360 FFT dispatches per step.

### Correctness problems

- **Stale cross-channel reads.** `Simulation.Step` convolves and grows one channel at a time (`Simulation.cs:73-96`),
  so channel 0 sees the other channels as they were one step earlier, while the last channel sees current values.
  Channel order changes the physics: after 1000 steps `double-orb` is alive in v1's own
  shaders and dead under a synchronous update.
  v2 updates all channels synchronously.
- **Identical noise in every channel.** Each channel is seeded with `new Random(1)` (`InitializationRecipe.cs:53`),
  so channels start perfectly correlated, and each recipe has only ever been seen from one starting state.
- **Pixels as units.** Kernel radii are in pixels and the starting blob is a fraction of the grid, so raising `size`
  gives a bigger world, not a sharper picture.
- **Growth width differs from the literature by √2.** v1 uses `exp(-x²/σ²)`, Lenia uses `exp(-x²/2σ²)`. Divide v1's σ
  by √2 when comparing with papers. v2 uses the Lenia convention.
- The engine needs a WPF window to get a GPU context, so it cannot run headless.

## 3. Literature: what is known and what looks open

| Work | Relevance |
|---|---|
| [Lenia and Expanded Universe](https://arxiv.org/abs/2005.03742) (2020) | Multi-kernel, multi-channel. Self-replication, emission and growth by ingestion are already documented |
| [Flow-Lenia](https://arxiv.org/abs/2212.07906) (2022), [evolutionary dynamics](https://arxiv.org/abs/2506.08569) (2025) | Mass conservation; rules carried by the matter itself, so several species share a world |
| [MaCE](https://arxiv.org/abs/2507.12306) (2025) | Simpler mass-conserving rule on a 3×3 neighbourhood; reports solitons in about 83% of 100 random runs |
| [Step size is consequential](https://arxiv.org/abs/2205.12728) (2022) | The same rule gives different creatures at different `dt` |
| [Lenia parameter space](https://arxiv.org/abs/2601.01932) (2026) | Solitons cluster at the boundary between two dynamical classes: a hint on where to search |
| [Continuous Game of Life](https://arxiv.org/abs/2607.27402) (2026) | Already reports cells that divide, glide, turn or die, plus snakes, chains and foam |
| [Collision-based logic](https://arxiv.org/abs/2609.01348) (2026) | Reusable criteria for classifying collisions (merge, annihilate, explode, survive) |
| [Leniabreeder](https://arxiv.org/abs/2406.04235) (2024) | Quality-diversity search with mass, velocity and angular-velocity descriptors |
| [Sensorimotor agency](https://arxiv.org/abs/2402.10236) (2024) | Tests whether something is a robust individual. Reports about 16× more movers from guided than from random search at equal budget |
| [ASAL](https://arxiv.org/abs/2412.17799) (2024) | Scores simulations with a vision-language model |
| [Search across function families](https://direct.mit.edu/isal/proceedings/isal2026/38/108/138171) (Hong and Song, ALIFE 2026) | 28 kernels × 16 growth functions × 4 geometries, plus formulas written by a language model. 50 moving creatures, found mostly with kernels that weigh one side more |

The last paper overlaps [study 4](studies/4-shapes.md): other ring and growth functions, and kernels with a preferred side
that set the heading. It reports nothing on the subjects of studies 1, 2, 3, 5 and 6: turning, further colours, trails,
collisions and competing species. Its formulas may use two fields and operations called `curl` and `compete`, and one of
its kernels is a spiral, so the program its authors published may contain more. I have not read that program.

**Consequence for "new" patterns.** Crawlers, snakes and dividing cells exist in the literature, so finding them again
is not new by itself. Better targets are mechanisms (chirality, memory trails, predator–prey between species) and
behaviours (a cell that divides only after feeding, a snake that turns when it meets another).

## 4. Algorithm

### Model

> Everything linear happens in Fourier space. Everything nonlinear is a per-pixel formula.

1. Transform the C channels.
2. Build P *potentials*, each any weighted sum of any kernels over any channels. This is a complex multiply-add per
   frequency, so **extra kernels are nearly free**.
3. Inverse-transform the P potentials.
4. Per pixel: `new state = formula(potentials, state)`.

One engine then covers v1 (P = C), Lenia (one potential per kernel), SmoothLife (two potentials into a joint function)
and the chiral rule below. **Cost depends on C and P, not on the number, radius or shape of kernels.**

### Implementation, as tested in the prototype

- Each 1D FFT runs inside one workgroup in shared memory (radix 8/4), not one dispatch per stage.
- Two real fields are packed into one complex transform, so 1 and 2 channels cost about the same, as do 3 and 4.
- Dispatch 1, columns: forward FFT, kernel mixing, inverse FFT. Dispatch 2, rows: inverse FFT, growth formula, forward
  FFT for the next step.
- Many worlds with different parameters and kernels run in the same dispatch.

*Measured*, ms per step (v1 = its exact dispatch sequence, headless, without display):

| Grid | Channels | v1 | v2 prototype | Speed-up | v2 steps/s |
|---|---|---|---|---|---|
| 512² | 1 | 3.10 | 0.151 | 20× | 6600 |
| 512² | 2 | 9.02 | 0.136 | 66× | 7400 |
| 512² | 3 | 20.1 | 0.566 | 36× | 1770 |
| 1024² | 1 | 7.90 | 0.790 | 10× | 1270 |
| 1024² | 2 | 31.1 | 0.964 | 32× | 1040 |
| 1024² | 3 | 69.1 | 2.22 | 31× | 450 |
| 2048² | 1 | 34.4 | 3.70 | 9× | 270 |
| 2048² | 2 | not run | 3.90 | | 256 |
| 2048² | 3 | not run | 15.2 | | 66 |
| 4096² | 2 | not run | 32.5 | | 31 |

The convolution agrees with a direct sum to about 1e-5. At 2048² with 3 or more channels the columns no longer fit
OpenGL's 32 KB of shared memory, so a slower split path is used; that is the first optimisation target if needed.

### Matter that moves (M5)

In worlds with `flow`, matter is moved and never made or lost. Each pixel gives matter to its 8 neighbours, by formulas a
recipe can choose:

- *Attraction* is a formula of the potentials. The rate of hopping to a neighbour is `spread · share · h(d)`, where d is the
  difference in attraction divided by `spread`, `h(d) = d / (1 - exp(-d))`, and the share is 2/3 for direct and 1/6 for
  diagonal neighbours. This is a standard scheme for drift with diffusion. A slope of 1 gives a speed of 1, and matter at
  rest settles into the exact equilibrium.
- *Several moves per step* keep the number of hops per move below 0.12, so `--scale` and `dt` do not change the physics. The
  attraction is calculated once per step.
- *Formulas see moving matter only through kernels.* When the crowding term read the pixel itself, neighbouring pixels
  took turns being full and empty.
- *Species* are values that matter carries along in extra planes of the state. Each pixel sends its matter off by its own
  rule. When several kinds arrive in one pixel, one takes all of it, drawn with a chance proportional to
  mass · exp(strength). The dice depend only on the seed, the step and the pixel, so runs repeat exactly.

Differences from Flow-Lenia: hopping instead of moving squares, a crowding term that looks through a kernel, formulas for
attraction and strength, and signals, by which matter recognises its own kind. A world of 256² with two channels takes about 0.3 ms per
step in a batch of 16 without species. With species every pixel must judge all its neighbours, which takes several times as long.

### Platform

**Recommendation: C# on .NET 10, OpenGL 4.5 compute, hidden window.** You know the stack, it is what the measurements
used, and it runs on any vendor's GPU on Windows and Linux (not macOS). .NET 8 support ended in November 2026, so
.NET 10 is the version to start on.

- *CUDA, JAX, PyTorch:* most published Lenia code targets NVIDIA; this machine has none.
- *VkFFT:* excellent, but a native dependency, and the hand-written version is already at two dispatches.
- *Rust with wgpu:* a reasonable alternative, but no speed reason to switch languages.

## 5. What the experiments say

**Resolution is a free quality knob.** `hoppers` and `swirls` behave the same at 512², 1024² and 2048² when kernel
radii scale with the grid: blob counts within one, speeds per unit length within 3%. `mitosis2` matches roughly
(34 to 37 blobs, mass within 18%), with a higher speed at the lowest resolution. `worms-bugs` did not give a stable blob count, so check
large connected structures case by case. Search small, render large. `dt` is not such a knob; it is part of the species.

**More colours: more activity, not yet more individuals.** Random search, 1600 steps at 256²:

| Channels | Recipes | Dead | Still active at the end | Classified as movers |
|---|---|---|---|---|
| 1 | 192 | 40% | 7% | 2.6% |
| 2 | 192 | 16% | 22% | 5.2% |
| 3 | 128 | 9% | 28% | 2.3% |

The step from 1 to 2 channels is clear. The step from 2 to 3 is within noise, and so are all the mover counts. The
extra colour mostly adds busy, space-filling textures ([images](img/search-random.jpg)). Section 8 proposes a proper test.

**Known-good parents help.** Mutating v1's 2-channel recipes by up to ±25% left 33% active, against 22% for random
sampling, and [the results](img/search-mutated-v1.jpg) contain many more clean, isolated creatures.

**My simple classifier is not good enough.** Many "movers" from random search are crowded textures. v2 needs the
isolation test in section 7.

**Chiral coupling works.** Each channel gets a vector potential (a kernel multiplied by direction), and the cross
product of the two vectors, times κ, is added to the growth input. The rule stays the same under rotation but not under
mirroring:

| Recipe | κ | Movers | Mean turn, degrees per 1000 steps | Turning the same way |
|---|---|---|---|---|
| hoppers | 0 | 14 | −14 | 71% |
| hoppers | +3 / −3 | 14 / 14 | +2497 / −1422 | 100% / 100% |
| hoppers | +8 / −8 | 18 / 21 | +3673 / −3761 | 100% / 100% |
| hoppers2 | +3 / −3 | 19 / 21 | +8611 / −8602 | 100% / 100% |

([Images](img/chiral-coupling.jpg).) `hoppers2` dies at κ = ±1, and `swirls`, which already spins both ways, is only partly biased even at κ = ±8. I found
no mention of this in the papers above or in one targeted search. That is not proof it is new. It costs more: 6
potentials instead of 2, *measured* 1.22 against 0.20 ms/step at 512², both with general (non-symmetric) kernels.

**Reproducibility.** Re-running gives bit-identical results on this GPU. Changing the starting state by one part in a
million gives an unrelated picture within 500 steps. Another GPU's rounding will have the same effect.

## 6. Changes I suggest to your concept

1. **Several commands instead of one.** Search, simulation and rendering have different speeds and reasons to re-run.
2. **Save states, render later.** Then palettes, crops and zooms do not need a new simulation.
3. **Numbers first, pictures second.** I can filter thousands of metric rows but look at only a few dozen images. Every
   run writes metrics, and every search writes contact sheets.
4. **Formulas in the recipe.** Growth functions are text compiled into the shader, so new shapes need no new build.
   Parameters stay data, so a batch can vary them without recompiling.
5. **Physical units.** Radii are in world units and `--scale` sets pixels per unit.
6. **Specimens as well as recipes.** A specimen is a recipe plus a small saved patch containing one creature. It is
   what others need to replay a specific animal.
7. **Fixed-direction skewed kernels are supported but not the main route.** They cost the same, but they fix a
   direction in the world: many creatures turn to one heading ([study 4](studies/4-shapes.md)). Vector potentials give
   asymmetry that each creature orients for itself.

## 7. The command-line application

Working name `ka`. Available today: everything below. The README and `ka help` have the
exact options; this section is the original sketch.

| Command | Purpose |
|---|---|
| `ka run recipe.json --steps 20000 --scale 2 --seed 7 --out runs/x` | One simulation: metrics, optional states and frames |
| `ka render runs/x --palette ember --crop … --video out.mp4` | Frames or video from saved states (ffmpeg) |
| `ka sweep recipe.json --x growth.0.mu=0.1:0.3:12 --y dt=0.05:0.2:8` | Two-parameter map as one contact sheet |
| `ka search spec.json --count 5000` | Random, mutation or archive-based search |
| `ka isolate runs/x --blob 3` | Cut out one creature, test it alone, save a specimen |
| `ka sheet`, `ka bench`, `ka selftest` | Contact sheets, timing, FFT check against direct convolution |

Any recipe value can be overridden with `--set path=value`. Each command prints one JSON summary line to stdout and
returns a non-zero exit code on failure.

### Recipe sketch

```json
{
  "schema": 1,
  "name": "chiral-hopper",
  "world": { "size": [512, 512], "dt": 0.1 },
  "channels": ["body", "core"],
  "kernels": {
    "near": { "rings": [ { "r": 6, "width": 2, "weight": 1 },
                         { "r": 13, "width": 3, "weight": -0.8, "innerSlope": 1, "outerSlope": 2 } ] },
    "dir":  { "rings": [ { "r": 12, "width": 4, "weight": 1 } ], "angular": 1 }
  },
  "potentials": {
    "u":  [ { "kernel": "near", "from": "body" }, { "kernel": "near", "from": "core", "weight": -0.4 } ],
    "v":  [ { "kernel": "near", "from": "core" } ],
    "Du": [ { "kernel": "dir", "from": "body" } ],
    "Dv": [ { "kernel": "dir", "from": "core" } ]
  },
  "params": { "mu": 0.15, "sigma": 0.03, "kappa": 3, "decay": 0.02 },
  "growth": {
    "body": "bump(u + kappa*cross(Du, Dv), mu, sigma) - decay*body",
    "core": "bump(v, 0.2, 0.04)"
  },
  "init": { "seed": 7, "type": "patches", "count": 5, "radius": [14, 40] }
}
```

`"angular": 1` marks a vector-valued kernel. Built-in functions would include `bump`, `skewbump` (different left and
right widths), `plateau`, `sigmoid`, `dot`, `cross` and `length`.

### Output folder

```
runs/x/
  recipe.json      fully resolved, with all defaults and overrides
  run.json         engine version, GPU, seed, timings, final classification
  metrics.csv      one row per sample
  creatures.csv    one row per creature: birth, end, parent, speed, turning rate, size
  tracks.csv       where every creature was, and its shape
  states/          compressed snapshots
  frames/          PNG, optional
  sheet.png        time strip for quick viewing
```

Metrics: mass per channel, activity, occupied area, blob count and size, speed, turning rate, elongation, division and
death events, and compressed size as a rough complexity measure. Channel overlap was planned here too but is not built:
the [colour study](studies/2-colours.md) cut the links between channels instead.

### Search pipeline

1. Sample or mutate recipes; run 32–64 worlds per batch at 256².
2. Drop dead, frozen and space-filling results.
3. **Isolation test:** copy one blob into an empty world, in several rotated and slightly perturbed versions. It must
   survive as one individual, or divide into individuals. This is adapted from the agency tests in the literature.
4. Measure descriptors: speed, turning rate, size, elongation, division rate, channel composition.
5. Keep a creature when it is far enough from all others in descriptor space, so the archive collects variety rather
   than near-copies. (Planned as a grid, MAP-Elites. A minimum distance was simpler and has no cell borders, where two
   almost equal creatures would count twice.)
6. Contact sheet for you and me to review, then a high-resolution re-run of the favourites.

**First result (M3).** One unattended run of 15 minutes tried 1728 recipes, two per second, and found 36 creatures that
differ from the 22 known ones: 12 dividers, 10 spinners, 8 gliders, 4 wobblers and 2 pulsers. What it showed:

- *Changing what works beats starting from nothing.* 30 finds came from changed creatures, 6 from changed recipes, none
  from 409 random recipes; 280 of those froze. Up to four generations lie between a find and its v1 ancestor.
- *The distance is a convention.* With a limit 25% higher, 23 of the 36 remain; with 50%, 16. Some finds are clearly
  relatives of each other.
- *The survival test needed a finer grid.* In an earlier run, 2 of the first 35 finds froze at double resolution: their
  motion was an effect of the pixels. The last repetition therefore runs at double resolution.
- *Shape measures are fooled by thin membranes.* A cell whose membrane had a gap counted as a worm, and so as new. Hairs
  on a thicker body are now ignored.
- *New means new to this repository.* The finds have not been compared with the literature (see Rediscovery in section 10).

## 8. Roadmap

| Milestone | Content | Done when |
|---|---|---|
| **M1 Engine and `run`** (done) | Engine, recipe format, metrics, frames | Self-test passes; 1024² with 2 channels is at least 25× faster than v1 (reached: 32×) |
| **M2 Observation** (done) | Creature tracking, contact sheets, `render`, `sweep`, behaviour labels | A metrics file alone tells hoppers, dividing cells and worms apart (reached) |
| **M3 Search** (done) | Batching, isolation test, archive, `isolate` | An unattended run yields 20 or more distinct verified specimens (reached: 36 in 15 minutes, 35 confirmed by further tests) |
| **M4 Research** (done) | The studies below | Each has a short written result, including negative ones (reached) |
| **M5 New physics** (done) | Mass conservation, rules carried by matter: [study 6](studies/6-species.md) | A stable world with two or more competing species (reached: three species, 8 of 8 worlds, 2000 units of time) |
| **M6 Smooth life in 3D** (done) | Building and exploring it, in the steps below | Each step has its own goal (all reached) |
| **M7 Gallery and video** (in progress) | [Colours, materials, landscapes and camera paths](looks.md) (done), [catalog of all patterns](catalog.html) (done), draft clips with `tools/clips.py` (done), [six drafts of the film](looks.md#the-film) with `tools/film.py` (done), the final video in 4K with 60 pictures a second (done) | The video is finished, and someone else replays a specimen from the repository |

**Studies in M4** and what they gave:

1. **[Chirality](studies/1-chirality.md).** Turning jumps instead of growing with κ, and two creatures live by one rule.
   Almost every creature can be made to turn. A weak coupling stops some cells from dividing. Worms do not react.
2. **[Do more colours matter?](studies/2-colours.md)** With an equal number of parameters, a second colour gives about
   three times as many different creatures as more rings. A third one does not. 7 of 31 creatures with several colours
   live as well with one fewer.
3. **[Slow channels](studies/3-trails.md).** A trail steers creatures, a resting cell learns to crawl, and hoppers turn
   away from where something has been. No snakes came of it.
4. **[Growth and ring shapes](studies/4-shapes.md).** The exact form hardly matters, the balance between growing and dying
   decides about division, and kernels that look a little to one side give creatures a common heading.
5. **[Collisions](studies/5-collisions.md).** Every species has its own way of meeting. Two gliders that never divide
   alone multiply when they meet.
6. **[Species](studies/6-species.md)** belongs to M5: three species keep each other alive.
7. **[Only in 3D](studies/7-only-in-3d.md)** belongs to M6: living knots stay tied, hollow balls hold.
8. **[Three ideas](studies/8-three-ideas.md)** from the table below: tired matter makes creatures fly and crowds agree on a
   direction, in flat worlds and in volumes. Other formulas give more unusual shapes, a preferred side gains nothing.

**Ideas for later searches**, partly from the paper by Hong and Song (section 3). The first map is one start in each of 20
worlds of 256² with a ring of radius 6, made to see that the engine can do it, not to judge the idea:

| Idea | What it takes | First map |
|---|---|---|
| *Vary the formula, not only its numbers* (done). In the paper, 1000 random formulas filled 136 niches, against 291 for 125 000 trials with fixed forms | `ka search --formulas 0.7` | As many finds as with numbers alone, somewhat more unusual ones: [study 8](studies/8-three-ideas.md) |
| *Tired matter* (done). A second, slow channel holds growth back, as in nerve cells. This kind of growth function was the most frequent one in the paper's archive | Only a recipe: `"a": "bump(u, mu, sigma) - drag*tired"`, `"tired": "slow*(a - tired)"` | 11 active, 2 at rest, 7 dead. Resting creatures start to fly, and crowds of them form flocks: study 8 |
| *Curvature.* The growth centre shifts with how sharply the density bends. This is the paper's main find; it gives concentric rings | Only a recipe: a kernel of a narrow minus a wide blob, `"bump(u, mu + shift*cos(fold*curve), sigma)"` | 1 active, 13 at rest, 6 dead |
| *Growth towards a target* instead of adding and cutting off at 0 and 1 (Asymptotic Lenia, 2021) | Only a recipe: `"gauss(u, mu, sigma) - a"` | 17 at rest, 3 dead |
| *A preferred side as scaffolding* (done). Lopsided kernels make movers easy to find. Take the preference away step by step and see who still moves | A search that follows a creature while `skew` goes to 0 | No gain: the same tries without the preference give as many movers. Study 8 |
| *Species that mutate.* Does a circle of species arise by itself? | Tags that change a little when matter changes hands | |

**Steps for M6**, a large milestone. Each step is useful alone, and the first two decide whether the rest is worth it:

| Step | Content | Done when |
|---|---|---|
| **M6a Engine** (done) | FFT along three axes, spherical shells instead of rings, recipes with a third dimension | The self-test agrees with direct convolution in 3D; speed is measured at 64³, 128³ and 256³ (reached, see below) |
| **M6b Seeing it** (done) | Slices, and a lit volume seen from a moving camera; sheets and videos from saved states | One saved state gives a picture in which the shape of a creature is clear (reached) |
| **M6c First life** (done) | Carry 2D recipes over. The same radii weigh distances differently in a volume, so growth centres must be found again with sweeps. Tracking, cutting out and the survival test in 3D | One 3D creature survives alone, turned and disturbed (reached: five do in every copy, see below) |
| **M6d Search** (done) | `ka search` for volumes | An unattended run yields 10 or more distinct verified creatures (reached: 27 in 51 minutes, 21 of them steady in every further copy, see below) |
| **M6e Only in 3D** (done) | Closed shells, tubes, knots and links, corkscrew paths | A short written result, including negative ones (reached: [study 7](studies/7-only-in-3d.md)) |

**Speed of M6a**, `ka bench --volume`, two channels, in ms per step. While this was measured another program kept half of the
processor busy, which slows this GPU because the two share power and memory: flat worlds took 2.5 times longer than in
section 4. The last column divides by the same factor.

| World | Cells | Measured | Per cell, compared with 1024² | Expected on an idle machine |
|---|---|---|---|---|
| 64³ | 0.26 million | 0.9 | 1.5 | 0.4 |
| 128³ | 2.1 million | 6.2 | 1.3 | 2.5 |
| 256³ | 16.8 million | 55 | 1.4 | 22 |

A volume is stored like a flat world of height × depth rows, so growth formulas and row transforms are the same code. Only the
middle of a step differs: lines along y, lines along z with the kernels mixed in, lines along y back. The third axis costs
about 40% more per cell. The time goes into reading and writing memory, not into calculation.

A 3D search therefore tests tens of recipes per minute, not hundreds (24 in M6d). The most expensive part is the copy at double
resolution, which has eight times as many cells; a search should make it last, and only for creatures that passed everything
else. Chirality needs a new idea as well: in 2D two
directions are enough to tell left from right (their cross product is a number), in 3D it takes three (their triple product,
`triple(u, v, w)` in formulas). Lenia has been taken to 3D before ([Chan 2020](https://arxiv.org/abs/2005.03742)), so 3D
alone is not new. That paper found stable creatures hard to find and mostly standing still; a few moved, pulsated or turned,
which it calls rare. It says nothing about chirality or about creatures that divide in 3D.

**First life (M6c).** The rules of 19 flat creatures from `recipes/found` were carried over: the same rings as shells, shrunk
to fit into 64³. For each, 32 worlds with other growth centres and widths ran for 80 units of time (608 worlds, a few
minutes). Twelve creatures that moved or stood alone were cut out:

![A dividing cell, a creature like a raspberry, and tubes that close into rings](img/volume-first-life.jpg)

- *8 of the 12 passed the survival test*: six copies turned around different axes, with every value disturbed by up to 30%,
  the last one at double resolution. Repeating the test with the finished recipe files confirmed five of the seven I kept (two
  were too much alike): a
  [cell that buds and divides](../recipes/volume/divider.json), a [larger one](../recipes/volume/big-divider.json), a
  [ball that pulsates](../recipes/volume/pulser.json), a [large wanderer](../recipes/volume/big-wanderer.json) and a
  [raspberry](../recipes/volume/raspberry.json). The other two, a [wanderer](../recipes/volume/wanderer.json) and a
  [bumpy ball](../recipes/volume/bumpy-ball.json), always survive, but a few copies divided, so they are neither one thing
  nor the other.
- *Where to look:* growth centres 0.4 to 0.8 times those of the flat world, and widths 0.3 to 0.6 times. Wider ones fill the
  world with tubes and sheets. With narrow widths, higher centres often kill everything.
- *Half the time step* was tried for four of them. The small divider still divides every time. The bumpy ball divides in 4 of 5
  copies instead of 3 of 21, so its steadiness partly comes from the size of the steps. The wanderer divided in 1 of 5 and the
  pulsating ball in 1 of 9.
- *What is missing:* nothing flies straight and nothing turns steadily. The best movers cover 0.1 body lengths per unit of time
  and get about 40% of their path away from the start. Whether that is a property of 3D or of these few rules is a question
  for M6d.
- *All of them are cells:* a dense body in a thin skin of the other channel. They all descend from flat creatures
  with two channels, which may be the reason.

**The search (M6d).** `ka search --volume` takes creatures of volumes and rules of flat worlds. A flat rule is carried over by
chance: its shells shrink to fit into 64³, all growth centres are multiplied by one number between 0.35 and 1, and all widths by
another one, 0.4 to 1 times as large. A run with the eight recipes of M6c and 97 flat rules tried 1248 recipes in 51 minutes and
kept [27 creatures](../recipes/volume-found/README.md):

![The 27 creatures](img/volume-search.jpg)

- *Steady:* every file was tested again with 13 copies. 21 creatures did the same thing 13 times. In the other six, one to five
  copies did something else: they divided although the rest did not, or the other way round, or fell apart. None died. With half the time step, 24 of 27 behaved the same in all of
  5 copies. All 27 also live in the independent player `tools/replay.py`, and the 13 that do not divide were still in one piece
  after 1000 units of time.
- *Things do fly straight in 3D.* M6c found no steady movers and left open whether that is a property of 3D. It is not. Two
  creatures fly straight, three in circles, and one along a corkscrew. All six kept their way of moving at half the time step:

![Paths of three creatures](img/volume-paths.png)

- *The corkscrew* ([spinner-0438](../recipes/volume-found/spinner-0438.json)) covers 5.5 units of length per unit of time, 3.2 of
  them along a steady axis. One turn takes 6.9 units of time, with a radius of 5 and a pitch of 22 units of length; the body is
  about 25 wide. It flies as a left-handed or a right-handed screw, depending
  on the disturbance at the start, as it must be for a rule that cannot tell left from right. Mirrored, disturbed, at double
  resolution and with half the time step, both speeds stayed within 10%. One of 13 copies divided. This path has no
  counterpart in flat worlds.
- *The six movers are related.* All descend from two creatures of M6c, and channel b makes up 97% of their matter or more.
  Three of them, among them the straight [glider-0190](../recipes/volume-found/glider-0190.json), have lost channel a altogether,
  so they are creatures with one channel, like those of Lenia in 3D. The creatures that stay in place have a membrane of
  channel a. Perhaps it holds them there; nobody has tested that.
- *Where the finds came from:* 580 carried flat rules gave 6 creatures, 668 changed copies of known creatures gave 21. The six
  sat at growth centres 0.5 to 0.9 times those of the flat rule. Three of the 27 have three channels.
- *What fails:* 27% of the recipes die or freeze at once, 13% grow without end, 13% die when they are alone, 11% are unsteady,
  and 15% are too much like a creature that is known.
- *Speed:* finding the bodies held the search back at first, not the GPU. It now takes a third of the time and gives
  the same numbers. The copy at double resolution is made only for creatures that passed everything else.

**Only in 3D (M6e).** [Study 7](studies/7-only-in-3d.md) in short: tubes tied into knots stay tied, also while they grow;
hollow balls of membrane hold but do not heal; the corkscrew changes hands now and then unless a term fixes its hand.

**A wrong first step, found in M6e.** A ring that lived in a world of 64³ died in one of 128³. The first step after the start
of the program was wrong there, by up to a seventh of the full range, and every later step was right. The cause is Intel's
driver (32.0.101.9028): when a pass that needs more private memory than any before it runs for the first time, it spoils the
pass that is still running. Now every shader waits until the queue is empty before it runs for the first time.

- *Affected:* volumes with 3 or 4 channels and a height of 128 or 512, if they came first in a process. Flat worlds of six
  sizes with 1 to 6 channels were tried one by one, each in a new process, and all were right.
- *Why the self-test missed it:* it always began with a small world, and only the first world of a process can go wrong. It
  now begins with a case that failed 3 of 3 times before the change.
- *Earlier results:* the three finds of M6d with three channels were tested again in 13 copies each, and all lived.

## 9. First implementation steps (M1, done)

1. Create `v2/src` with a core library, a CLI project and a test project, on .NET 10.
2. Move the prototype's `Engine.cs` over: split FFT code generation from the pipeline, add device-limit checks.
3. Port the correctness test (FFT against direct convolution, all channel and kernel types) as `ka selftest`. Add a
   mirror-symmetry test and a repeatability test.
4. Define the recipe format with strict validation: unknown fields and unstable values are errors.
5. Build kernels in world units with `--scale`, including ring slopes, angular kernels and skew.
6. Compile growth formulas into the shader, reporting errors against the recipe line.
7. Implement `ka run` with metrics, snapshots and PNG frames written on background threads.
8. Write a one-off script converting the v1 recipes into search parents. They only need to be good starting points, not
   to reproduce v1.

## 10. Risks

- **Chasing noise.** Easily fooled metrics waste search time. The isolation test comes before any large search.
- **Rediscovery.** Check each "new" creature against section 3 before calling it new.
- **Long runs on a laptop GPU.** Searches must save progress and resume.
- **Measured on one GPU.** Performance and shared-memory limits elsewhere are untested.
