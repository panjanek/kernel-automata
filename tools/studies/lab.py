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
    v = patch_values(creature)
    return float((v.sum(0) > 0.1).sum() ** 0.5 / creature["init"]["patch"].get("scale", 1)), v.sum((1, 2)) / v.sum()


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


def patch_values(creature):
    """What the saved creature looks like: channels x height x width, from 0 to 1."""
    import base64, zlib
    import numpy as np
    patch, n = creature["init"]["patch"], len(creature["channels"])
    w, h = patch["size"]
    return np.frombuffer(zlib.decompress(base64.b64decode(patch["data"]), -15), np.uint8).reshape(n, h, w) / 255


def pack(values, scale=1):
    """The opposite of patch_values."""
    import zlib, base64
    import numpy as np
    packer = zlib.compressobj(9, zlib.DEFLATED, -15)
    data = packer.compress((np.clip(values, 0, 1) * 255 + 0.5).astype(np.uint8).tobytes()) + packer.flush()
    return {"size": [values.shape[2], values.shape[1]], "scale": scale, "data": base64.b64encode(data).decode()}


def try_all(recipes, out, *more):
    """
    Tests many recipes as they are (ka search --as-given). Returns one row for each of them, with its result, and the
    traits of everything that survived alone: several rows for one recipe are possible.
    """
    import shutil
    out = Path(out)
    given = out / "given"
    if not (out / "result" / "archive.csv").exists() or len(list(given.glob("*.json"))) != len(recipes):
        shutil.rmtree(given, ignore_errors=True)
        for r in recipes:
            save(r, given / f"{r['name']}.json")
        ka("search", given, "--as-given", "--distance", 0, "--out", out / "result", "--force", *more)
    survivors = table(out / "result" / "archive.csv")
    for s in survivors:
        s["file"] = str(out / "result" / "creatures" / f"{s['name']}.json")
    return table(out / "result" / "experiments.csv"), survivors


def difference(a, b):
    """How different two creatures are without looking at their colours: Traits.DistanceTo in Core/Search, minus the mix."""
    from math import log2, sqrt
    parts = [log2((a["speed"] + 0.02) / (b["speed"] + 0.02)), (a["straightness"] - b["straightness"]) / 0.5,
             log2((a["turning"] + 10) / (b["turning"] + 10)), log2(a["stretch"] / b["stretch"]) / 0.6,
             (min(a["holes"], 4) - min(b["holes"], 4)) / 1.5, log2(a["size"] / b["size"]) / 0.7,
             log2((a["activity"] + 0.1) / (b["activity"] + 0.1)) / 1.5, (min(a["doublings"], 1) - min(b["doublings"], 1)) / 0.7]
    return sqrt(sum(p * p for p in parts))


def distinct(creatures, apart=1.0, known=()):
    """Keeps creatures that differ from all kept before, and by more than their own repetitions differ from each other."""
    kept = []
    for c in creatures:
        if all(difference(c, k) >= max(apart, c["spread"]) for k in [*known, *kept]):
            kept.append(c)
    return kept
