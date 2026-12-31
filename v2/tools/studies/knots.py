"""Study 7: rings, knots and links of living tube.

    python tools/studies/knots.py recipes     writes the recipes in recipes/volume-shapes
    python tools/studies/knots.py knots       the shapes that should hold, 3000 steps each
    python tools/studies/knots.py growing     a trefoil and two linked rings where the tube grows, several seeds
    python tools/studies/knots.py rings       one ring in 30 settings of the rule, a map
    python tools/studies/knots.py lengths     rings of three sizes: do they keep their length?
Needs NumPy. KA_EXE and KA_OUT as in lab.py.
"""
import sys
from volumes import *

HOME = Path(__file__).resolve().parents[2] / "recipes" / "volume-shapes"
RULE = HOME / "folding-ring.json"  # m scales the centres of growth, s their widths


def oval(a, b, u, v, n=80):
    t, p = np.linspace(0, 2 * np.pi, n, endpoint=False), np.zeros((n, 3))
    p[:, u], p[:, v] = a * np.cos(t), b * np.sin(t)
    return p


def figure_eight(scale=12.5, n=200):
    t = np.linspace(0, 2 * np.pi, n, endpoint=False)
    return scale * np.stack([(2 + np.cos(2 * t)) * np.cos(3 * t), (2 + np.cos(2 * t)) * np.sin(3 * t), 1.15 * np.sin(4 * t)], 1)


LINKED = [ring(20, center=(-10, 0, 0)), ring(20, center=(10, 0, 0), normal="y")]
SHAPES = {  # name: curves, m, s, what it is
    "trefoil": ([torus_knot(2, 3, 30, 14)], 1.2, 0.7, "A tube tied into a trefoil knot. It stays a trefoil and hardly changes."),
    "figure-eight": ([figure_eight()], 1.2, 0.7, "A tube tied into a figure-eight knot that holds."),
    "five-crossings": ([torus_knot(2, 5, 34, 13, 240)], 1.2, 0.7, "A tube tied into the torus knot with five crossings."),
    "linked-rings": (LINKED, 1.2, 0.7, "Two rings of living tube that stay linked."),
    "borromean-rings": ([oval(50, 25, 0, 1), oval(50, 25, 1, 2), oval(50, 25, 2, 0)], 1.2, 0.7,
                        "Three rings. No two of them are linked, but all three together cannot come apart."),
    "growing-trefoil": ([torus_knot(2, 3, 27, 12)], 1.0, 0.7, "A trefoil whose tube keeps growing. It folds and fills the world, and it is still a trefoil."),
}


def tube(curves, size=128):
    """Matter around the curves: channel a in the middle, b a little wider."""
    d = np.minimum.reduce([distance_to(c, size) for c in curves])
    return np.stack([d < 3.3, d < 4.7, d < 0]).astype(np.float32)


def recipe_of(name, curves, m, s, notes=None, size=128, noise=0.2):
    recipe = start_with(load(RULE), tube(curves, size), size, noise=noise, name=name)
    recipe["params"].update(m=m, s=s)
    if notes:
        recipe["notes"] = notes + " Rule: glider-0514 carried into a volume. See docs/studies/7-only-in-3d.md."
    return recipe


def follow(recipe, steps, every, *more, tag=""):
    """Runs a recipe and returns what its tubes look like from time to time, until they reach the edge of the world."""
    name = recipe["name"] + tag
    path = save(recipe, OUT / "knots" / f"{name}.json")
    ka("run", path, "--steps", steps, "--states-every", every, "--metrics-every", every, "--out", OUT / "knots" / name, "--force", *more)
    found = []
    for step, state in state_of(OUT / "knots" / name, last=False):
        while state.shape[-1] > recipe["world"]["size"][0]:  # drawn sharper than one cell per unit
            state = (state[:, ::2] + state[:, 1::2]) / 2
            state = (state[:, :, ::2] + state[:, :, 1::2]) / 2
            state = (state[:, :, :, ::2] + state[:, :, :, 1::2]) / 2
        used = np.argwhere(state.sum(0) > 0.1)
        if len(used) and (used.min() <= 1 or used.max() >= state.shape[-1] - 2):
            break
        found.append({"name": name, "step": step, **describe(state)})
        print(found[-1], flush=True)
    return found


def flat(rows):
    return [{k: " ".join(map(str, v)) if isinstance(v, list) else v for k, v in r.items()} for r in rows]


if __name__ == "__main__":
    what = sys.argv[1] if len(sys.argv) > 1 else ""
    if what == "recipes":
        for name, (curves, m, s, notes) in SHAPES.items():
            print(save(recipe_of(name, curves, m, s, notes), HOME / f"{name}.json"))
    elif what == "knots":
        rows = []
        for name, (curves, m, s, _) in SHAPES.items():
            if name != "growing-trefoil":
                rows += follow(recipe_of(name, curves, m, s), 3000, 1000)
        write_table(OUT / "knots" / "knots.csv", flat(rows))
    elif what == "growing":
        rows = []
        for seed in (1, 2, 3, 4):
            rows += follow(recipe_of("growing-trefoil", *SHAPES["growing-trefoil"][:3]), 2000, 500, "--seed", seed, tag=f"-{seed}")
        rows += follow(recipe_of("growing-links", LINKED, 1.0, 0.7), 2000, 500)
        write_table(OUT / "knots" / "growing.csv", flat(rows))
    elif what == "rings":
        recipe = recipe_of("ring", [ring(26)], 1, 1)
        recipe["world"]["size"], recipe["init"]["places"] = [128, 128, 64], [{"x": 64, "y": 64, "z": 32}]
        path = save(recipe, OUT / "knots" / "ring.json")
        ka("sweep", path, "--x", "params.m=0.7,0.8,0.9,1.0,1.1,1.2", "--y", "params.s=0.6,0.7,0.85,1.0", "--steps", 1000, "--out", OUT / "knots" / "rings", "--force", "--tile", 200)
        for q in table(OUT / "knots" / "rings" / "sweep.csv"):
            print(q["params.m"], q["params.s"], q["outcome"], "bodies", q["blobs"], "tunnels", q["meshes"], "volume", q["area"])
    elif what == "lengths":
        rows = []
        for m, s in ((1.3, 0.6), (1.3, 0.7), (1.6, 0.7), (1.6, 0.85)):
            for radius in (8, 13, 20):
                rows += follow(recipe_of(f"ring-{m}-{s}-{radius}", [ring(radius)], m, s, size=64, noise=0.1), 6000, 1500)
        write_table(OUT / "knots" / "lengths.csv", flat(rows))
    else:
        print(__doc__)
