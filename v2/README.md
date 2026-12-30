# Kernel Automata v2

A command-line lab for continuous cellular automata (SmoothLife, Lenia and relatives): describe a world in a JSON
recipe, run it fast on the GPU, get metrics, states and frames as files. Background, measurements and roadmap are in
[docs/DESIGN.md](docs/DESIGN.md).

## Getting started

Needs the .NET 10 SDK and a GPU with OpenGL 4.5. From this folder:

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
| `ka bench` | Measure speed for common sizes, or for one recipe with `--recipe` |
| `ka selftest` | Compare the GPU with a slow CPU reference; run it first on a new machine or driver |

Any recipe value can be replaced: `--set params.kappa=-3 --set kernels.direction.rings.0.r=14`. Each command prints one
line of JSON to stdout and messages for people to stderr. Exit codes: 0 success, 1 failure, 2 wrong usage or recipe.

## Output of a run

| File | Content |
|---|---|
| `recipe.json` | The recipe with all overrides and defaults filled in; running it again repeats the run |
| `run.json` | Seed, scale, timing, GPU, warnings and outcome: `active`, `frozen`, `filled`, `dead`, `invalid` or `interrupted` |
| `metrics.csv` | Mass, activity (share of the mass changing per unit of time), occupied area, blob count, size and shape, complexity |
| `frames/*.png` | One colour per channel, added up |
| `states/*.npz` | Half-precision array (channel, y, x): `numpy.load(path)["state"]` |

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
not a bigger world. Width and height in pixels must be powers of two from 64 to 4096. The world wraps around.

**Kernels** are one of:

- `rings`, each with `r`, `width` and optionally `weight` (its total, default 1), `innerSlope` and `outerSlope` (above 1:
  steeper, below 1: flatter) and `cutoff`;
- `profile`, a formula of the distance `r`, with a `cutoff`. It is scaled so that its absolute values add up to 1.

Two options make a kernel depend on direction:

- `"angular": 1` gives a vector pointing towards matter. Use it through `dot`, `cross` or `length`. Creatures still
  behave the same in every direction, and `cross` tells left from right.
- `"skew": { "angle": 0, "amount": 0.5 }` looks further in one fixed direction (0 right, 90 down), like a wind.

**Growth formulas** know `+ - * / ^`, channels, potentials, params and these functions:

| Function | Meaning |
|---|---|
| `bump(x, mu, sigma)` | Lenia growth: 1 at `mu`, falling to -1; `2*gauss(x, mu, sigma) - 1` |
| `skewbump(x, mu, sigmaLeft, sigmaRight)` | The same with different widths on each side |
| `plateau(x, low, high, softness)` | SmoothLife growth: 1 between `low` and `high`, -1 outside |
| `gauss(x, mu, sigma)`, `sigmoid(x, center, width)`, `step(edge, x)` | Shapes from 0 to 1 |
| `dot(v, w)`, `cross(v, w)`, `length(v)` | From vectors to numbers |
| `min max clamp mix abs exp sqrt pow sin cos tanh` | As usual; `mix(a, b, t)` goes from `a` to `b` |

**Starts** (`init`): `noise` everywhere, random `patches` of noise, or uniform `spots` at given places. A start depends
only on the recipe and its `seed`, not on the scale.

## Repeating results

The same recipe gives bit-identical results on the same GPU and driver. Elsewhere, tiny rounding differences grow until
individual creatures end up in different places, so expect the same kinds of patterns but not the same picture.

## Recipes

- `recipes/chiral-hoppers.json`: gliders that all circle the same way.
- `recipes/smoothlife.json`: SmoothLife gliders that turn into a net.
- `recipes/from-v1/`: 63 patterns converted from v1 by `tools/convert_v1.py`, as starting points for search.

## Roadmap

| Milestone | Content | Done when |
|---|---|---|
| **M1 Engine and `run`** (done) | FFT engine on the GPU, recipe format, `ka run`, `ka bench`, `ka selftest`, metrics, states and frames | The self-test passes and 1024² with 2 channels is at least 25 times faster than v1 (reached: about 30 times) |
| **M2 Observation** (in progress) | Tracking single creatures: speed, turning, division, death. Contact sheets, `ka render` for pictures and videos, `ka sweep` for two-parameter maps | The metrics file alone tells hoppers, dividing cells and worms apart |
| **M3 Search** | Many small worlds per batch, random and mutated recipes, an isolation test that checks whether a creature survives alone, an archive that collects variety, `ka search` and `ka isolate` | An unattended run yields 20 or more distinct verified creatures |
| **M4 Research** | The studies below, each with a short written result, including negative ones | All five studies are written up |

Studies in M4, in this order:

1. **Chirality:** how the coupling strength relates to speed and turning, left- and right-handed creatures in one world,
   chiral snakes and dividing cells.
2. **Do more colours give more complex patterns?** Compare 1 to 4 channels at an equal number of parameters, then cut
   the links between the channels of each creature found: if it survives, it never needed the extra colour.
3. **Slow channels:** one channel changes more slowly and acts as a trail or memory.
4. **Growth and ring shapes:** skewed bumps, plateaus, two peaks, functions of two potentials.
5. **Collisions:** fire creatures at each other and tabulate what happens.

Later milestones (new physics, gallery and videos) are in [docs/DESIGN.md](docs/DESIGN.md#8-roadmap).

## Development

`src/Core` holds the engine, `src/Cli` the commands, `src/Tests` the tests:

```powershell
dotnet test src/KernelAutomata.slnx -c Release
```

`prototype` is the throwaway code behind the measurements in the design document.
