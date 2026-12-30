"""Shared parts of the M4 studies: running ka, reading its tables, changing recipes.

The studies are plain scripts around ka.exe. Results go to the folder in KA_OUT (default runs/studies). Needs NumPy.
"""
import copy, csv, json, os, re, subprocess
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
KA = Path(os.environ.get("KA_EXE", ROOT / "src/Cli/bin/Release/net10.0/ka.exe"))
OUT = Path(os.environ.get("KA_OUT", ROOT / "runs/studies"))


def ka(*args):
    """Runs one command and returns its summary."""
    p = subprocess.run([str(KA), *map(str, args)], capture_output=True, text=True, encoding="utf-8")
    line = p.stdout.strip().splitlines()
    result = json.loads(line[-1]) if line else {"ok": False, "error": p.stderr[-300:]}
    if not result.get("ok"):
        raise RuntimeError(f"ka {args[0]} {args[1]}: {result.get('error')}")
    return result


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def save(recipe, path):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(recipe, indent=1), encoding="utf-8")
    return path


def table(path):
    """A CSV file of ka as a list of rows, with numbers where possible."""
    def value(v):
        try:
            return float(v)
        except ValueError:
            return v
    with open(path, encoding="utf-8") as f:
        return [{k: value(v) for k, v in row.items()} for row in csv.DictReader(f)]


def write_table(path, rows):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    with open(path, "w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, list(rows[0]))
        w.writeheader()
        w.writerows(rows)


def sweep(recipe, out, x, y=None, steps=2000, *more):
    """x and y are (path, values). Returns the rows of sweep.csv."""
    axis = lambda a: f"{a[0]}={','.join(str(v) for v in a[1])}"
    args = ["sweep", recipe, "--x", axis(x), "--steps", steps, "--out", out, "--force", *more]
    args += ["--y", axis(y)] if y else []
    # finished sweeps are not repeated, so an interrupted study can go on
    done, note = Path(out) / "sweep.csv", Path(out) / "asked.txt"
    asked = " ".join(map(str, args)) + "\n" + Path(recipe).read_text(encoding="utf-8")
    if not (done.exists() and (os.environ.get("KA_TRUST") or note.exists() and note.read_text(encoding="utf-8") == asked)):
        ka(*args)
    note.write_text(asked, encoding="utf-8")
    return table(done)


def isolate(recipe, out, seeds=range(1, 6), steps=1500, *more):
    """The first creature of a recipe that survives alone, as a path to its file, or None."""
    for seed in seeds:
        run = Path(out) / f"run-{seed}"
        try:
            ka("run", recipe, "--steps", steps, "--seed", seed, "--out", run, "--force", *more)
            result = ka("isolate", run, "--out", Path(out) / "alone", "--force")
        except RuntimeError:
            continue
        if result["passed"]:
            return Path(out) / "alone" / "creature.json"
    return None


def parallel(function, items, threads=3):
    with ThreadPoolExecutor(threads) as pool:
        return list(pool.map(function, items))


def length_and_mix(creature):
    """Body length (root of the area) of a saved creature and the share of each channel in its mass."""
    import base64, zlib
    import numpy as np
    patch, n = creature["init"]["patch"], len(creature["channels"])
    w, h = patch["size"]
    v = np.frombuffer(zlib.decompress(base64.b64decode(patch["data"]), -15), np.uint8).reshape(n, h, w) / 255
    return float((v.sum(0) > 0.1).sum() ** 0.5 / patch.get("scale", 1)), v.sum((1, 2)) / v.sum()


def chiral(creature, kappa=0.0, form=None, size=None):
    """
    Adds kappa * cross(A, B) to what every channel sees. A and B are the directions towards matter:
    "channels": towards the two heaviest channels; "radii": towards all matter nearby and further away, for creatures
that live in one channel only. The distances follow the size of the creature; recipes that start from noise need the
    size, and are coupled through their first two channels.
    """
    r = copy.deepcopy(creature)
    if "kappa" in r.get("params", {}):  # it has one already
        r["params"]["kappa"] = kappa
        return r, "own"
    if size:
        import numpy as np
        mix = np.linspace(1, 0.5, len(creature["channels"]))
    else:
        size, mix = length_and_mix(creature)
    order = mix.argsort()[::-1]
    form = form or ("channels" if len(mix) > 1 and mix[order[1]] > 0.05 else "radii")
    names = r["channels"]
    def ring(radius):
        return {"rings": [{"r": round(radius * size, 3), "width": round(max(1.5, 0.2 * size), 3)}], "angular": 1}
    if form == "channels":
        r["kernels"]["chiral"] = ring(0.6)
        r["potentials"]["chiral_a"] = [{"kernel": "chiral", "from": names[order[0]]}]
        r["potentials"]["chiral_b"] = [{"kernel": "chiral", "from": names[order[1]]}]
    else:
        r["kernels"]["chiral_near"], r["kernels"]["chiral_far"] = ring(0.4), ring(0.9)
        r["potentials"]["chiral_a"] = [{"kernel": "chiral_near", "from": n} for n in names]
        r["potentials"]["chiral_b"] = [{"kernel": "chiral_far", "from": n} for n in names]
    r.setdefault("params", {})["kappa"] = kappa
    for name, text in r["growth"].items():
        new, count = re.subn(r"\b(bump|plateau)\(\s*(\w+)\s*,", r"\1(\2 + kappa*cross(chiral_a, chiral_b),", text)
        if not count:
            raise ValueError(f"cannot add a coupling to '{text}'")
        r["growth"][name] = new
    return r, form
