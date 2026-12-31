"""Study 7: which hand do corkscrew paths have, and do they keep it?

    python tools/studies/corkscrew.py recipe    writes recipes/volume-shapes/corkscrew.json
    python tools/studies/corkscrew.py hands     32 disturbed starts, as it is and mirrored, and 12 starts for each kappa
    python tools/studies/corkscrew.py long      followed for 1000 units of time, with and without kappa
A positive number is a right-handed path. Needs NumPy. KA_EXE and KA_OUT as in lab.py.
"""
import sys
from lab import *
import numpy as np

HOME = Path(__file__).resolve().parents[2] / "recipes"
PLACE = {"x": 32, "y": 32, "z": 32, "angle": 50, "axis": [1, 2, 3]}


def recipe(kappa=0.0):
    """spinner-0438 with a term that tells a world from its mirror image: the handedness of three directions towards matter."""
    r = load(HOME / "volume-found" / "spinner-0438.json")
    for name, radius in (("near", 7), ("middle", 13), ("far", 20)):
        r["kernels"]["to_" + name] = {"rings": [{"r": radius, "width": 2.5}], "angular": 1}
        r["potentials"][name] = [{"kernel": "to_" + name, "from": c} for c in r["channels"]]
    r["params"]["kappa"] = kappa
    r["growth"] = {c: re.sub(r"bump\((\w+),", r"bump(\1 + kappa*triple(near, middle, far),", g) for c, g in r["growth"].items()}
    r["init"].update(noise=0.3, places=[dict(PLACE)])
    r["name"] = "corkscrew"
    r["notes"] = ("spinner-0438 flies along a corkscrew. A term that tells left from right keeps the path left-handed; "
                  "with params.kappa = -100 it is right-handed, with 0 it can be either and changes now and then. See docs/studies/7-only-in-3d.md.")
    return r


def hands(out):
    """Turning and speed forwards per world of a sweep; the sign of the turning is the hand."""
    return [(float(q["turning"]), float(q["drift"]), float(q["divisions"])) for q in table(out / "sweep.csv") if q["speed"]]


def count(rows):
    steady = [t for t, d, n in rows if abs(t) > 28 and n == 0]
    return f"right {sum(t > 0 for t in steady):2}  left {sum(t < 0 for t in steady):2}  not steady {len(rows) - len(steady):2}"


def forward(run, width=40, size=64):
    """Speed forwards in windows of time, with the sign of the hand."""
    paths = {}
    for q in table(run / "tracks.csv"):
        paths.setdefault(q["id"], []).append([float(q[k]) for k in ("step", "x", "y", "z")])
    path = np.array(max(paths.values(), key=len))
    dt = load(run / "recipe.json")["world"]["dt"] * (path[1, 0] - path[0, 0])
    v = np.diff(path[:, 1:], axis=0)
    v = (v - size * np.round(v / size)) / dt
    n = int(round(width / dt))
    result = []
    for w in (v[i:i + n] for i in range(0, len(v) - n + 1, n)):
        mean = w.mean(0)
        result.append(round(float(np.linalg.norm(mean) * np.sign(mean @ np.cross(w[:-1], w[1:]).sum(0))), 1))
    return len(paths), result


if __name__ == "__main__":
    what = sys.argv[1] if len(sys.argv) > 1 else ""
    if what == "recipe":
        print(save(recipe(100.0), HOME / "volume-shapes" / "corkscrew.json"))
    elif what == "hands":
        for mirror in (False, True):
            r = load(HOME / "volume-found" / "spinner-0438.json")
            r["init"].update(noise=0.3, places=[dict(PLACE, mirror=mirror)])
            path, out = save(r, OUT / "corkscrew" / f"plain-{mirror}.json"), OUT / "corkscrew" / f"plain-{mirror}"
            ka("sweep", path, "--x", "init.seed=1:32:32", "--steps", 3000, "--out", out, "--force")
            print("mirrored " if mirror else "as it is ", count(hands(out)), flush=True)
        path = save(recipe(), OUT / "corkscrew" / "kappa.json")
        for kappa in (-100, -30, 30, 100):
            out = OUT / "corkscrew" / f"kappa{kappa}"
            ka("sweep", path, "--set", f"params.kappa={kappa}", "--x", "init.seed=1:12:12", "--steps", 2000, "--out", out, "--force")
            print(f"kappa {kappa:5}", count(hands(out)), flush=True)
    elif what == "long":
        for kappa, seeds in ((0, range(1, 7)), (100, range(1, 5))):
            for seed in seeds:
                path, out = save(recipe(), OUT / "corkscrew" / "kappa.json"), OUT / "corkscrew" / f"long{kappa}-{seed}"
                ka("run", path, "--set", f"params.kappa={kappa}", "--seed", seed, "--steps", 10000, "--out", out, "--force")
                print("kappa", kappa, "seed", seed, "creatures", *forward(out), flush=True)
    else:
        print(__doc__)
