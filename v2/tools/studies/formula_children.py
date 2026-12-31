"""Study 8: children of known creatures whose formula of growth was edited, against children with changed numbers only.

    python tools/studies/formula_children.py 2d 20       20 children of each side for every creature in recipes/found
    python tools/studies/formula_children.py 3d 10       the same for recipes/volume and recipes/volume-found
Both children of a pair have the same changed numbers and start as their parent. KA_EXE and KA_OUT as in lab.py.
"""
import random, sys, time
from collections import Counter, defaultdict
from math import exp
from lab import *

HOME = Path(__file__).resolve().parents[2] / "recipes"
CALL = re.compile(r"bump\((\w+), (\w+), (\w+)\)")
short = lambda x: float(f"{x:.5g}")


def with_numbers(parent, dice, share=0.3, amount=0.25):
    """The way ka search changes numbers: some of them, each by up to a quarter."""
    r = copy.deepcopy(parent)
    factor = lambda: exp(amount * dice.uniform(-1, 1)) if dice.random() < share else 1
    limit = r["world"]["size"][0] / 2 - 1
    for kernel in r["kernels"].values():
        for ring in kernel["rings"]:
            wider = factor()
            ring["r"] = short(ring["r"] * wider)
            if ring.get("cutoff"):
                ring["cutoff"] = short(min(limit, ring["cutoff"] * wider))
            ring["width"] = short(max(1, ring["width"] * factor()))
            ring["weight"] = short(ring.get("weight", 1) * factor())
    for terms in r["potentials"].values():
        for t in terms:
            t["weight"] = short(t.get("weight", 1) * factor())
    r["params"] = {k: short(v * factor()) for k, v in r["params"].items()}
    return r


EDITS = ["uneven", "flat", "add", "damp", "switch", "either", "both", "own", "product", "target"]


def edit(recipe, dice, kind, number):
    """Changes the formula of one channel. All new numbers are params, so that a search can go on from here."""
    r = copy.deepcopy(recipe)
    channels, params = r["channels"], r["params"]
    c = dice.choice(channels)
    found = CALL.search(r["growth"][c])
    u, mu, sigma = found.groups()
    others = [o for o in channels if o != c]
    o = dice.choice(others) if others else c
    ou, omu, osigma = CALL.search(recipe["growth"][o]).groups()

    def new(name, value):
        key = f"{name}{number}"
        params[key] = short(value)
        return key

    def gate():
        what = dice.choice(["near", "above", "above", "own", "other"])
        if what == "near": return f"gauss({ou}, {omu}, {new('gw', params[osigma] * dice.uniform(1, 4))})"
        if what == "above":
            v, center, width = dice.choice([(u, mu, sigma), (ou, omu, osigma)])
            return f"sigmoid({v}, {new('gc', params[center] * dice.uniform(0.6, 1.8))}, {new('gw', params[width] * dice.uniform(0.3, 2))})"
        return c if what == "own" else o

    g = r["growth"][c]
    first = found.group(0)
    if kind == "uneven": g = g.replace(first, f"skewbump({u}, {mu}, {new('left', params[sigma] * dice.uniform(0.4, 2))}, {new('right', params[sigma] * dice.uniform(0.4, 2))})", 1)
    if kind == "flat":
        half = params[sigma] * 1.177  # where a bump crosses zero
        g = g.replace(first, f"plateau({u}, {new('low', params[mu] - half * dice.uniform(0.7, 1.4))}, {new('high', params[mu] + half * dice.uniform(0.7, 1.4))}, {new('soft', params[sigma] * dice.uniform(0.05, 0.35))})", 1)
    if kind == "add": g = f"{g} + {new('k', dice.choice([-1, 1]) * dice.uniform(0.05, 0.7))}*{gate()}"
    if kind == "damp": g = f"({g})*(1 - {new('k', dice.uniform(0.2, 0.95))}*{gate()})"
    if kind == "switch": g = f"mix({g}, bump({ou}, {new('m', params[omu] * dice.uniform(0.6, 1.6))}, {new('s', params[osigma] * dice.uniform(0.6, 2))}), {gate()})"
    if kind in ("either", "both"):
        other = f"bump({ou}, {new('m', params[omu] * dice.uniform(0.6, 1.6))}, {new('s', params[osigma] * dice.uniform(1, 4))})"
        g = f"{'max' if kind == 'either' else 'min'}({g}, {other})"
    if kind == "own": g = g.replace(first, f"bump({u} + {new('k', params[mu] * dice.uniform(-1, 1))}*{dice.choice([c, o])}, {mu}, {sigma})", 1)
    if kind == "product": g = g.replace(first, f"bump({u}*(1 + {new('k', dice.uniform(-3, 3))}*{ou}), {mu}, {sigma})", 1)
    if kind == "target": g = f"mix({g}, 2*(gauss({u}, {mu}, {sigma}) - {c}), {new('k', dice.uniform(0.1, 0.9))})"
    r["growth"][c] = g
    return r


def family(volume):
    folders = [HOME / "volume", HOME / "volume-found"] if volume else [HOME / "found"]
    found = [load(f) for folder in folders for f in sorted(folder.glob("*.json"))]
    return [r for r in found if r["init"]["type"] == "creature" and all(CALL.fullmatch(g) for g in r["growth"].values())]


def children(parents, count, first=0):
    """Pairs of children: numbers only, and the same numbers with an edited formula."""
    plain, edited = [], []
    for parent in parents:
        for n in range(first, first + count):
            dice = random.Random(f"{parent['name']}/{n}")
            a = with_numbers(parent, dice)
            kind = EDITS[n % len(EDITS)]
            b = edit(a, dice, kind, 1)
            if dice.random() < 0.3:  # sometimes two edits; the second one needs a bump that is still there
                try:
                    b = edit(b, dice, dice.choice(EDITS), 2)
                except AttributeError:
                    pass
            a["name"], b["name"] = f"{parent['name']}-n{n:03}", f"{parent['name']}-f{n:03}-{kind}"
            for r in (a, b):
                r["notes"] = f"Child of {parent['name']}."
            plain.append(a)
            edited.append(b)
    return plain, edited


if __name__ == "__main__":
    volume, count, first = sys.argv[1] == "3d", int(sys.argv[2]), int(sys.argv[3]) if len(sys.argv) > 3 else 0
    side = sys.argv[4] if len(sys.argv) > 4 else "both"
    parents = family(volume)
    plain, edited = children(parents, count, first)
    where = OUT / "children" / f"{sys.argv[1]}-{first}-{count}"
    for name, recipes in (("parents", parents), ("numbers", plain), ("formula", edited)):
        if side not in ("both", name):
            continue
        start = time.time()
        results, creatures = try_all(recipes, where / name, "--trials", 1)  # one copy as it is and one disturbed
        print(name, len(recipes), f"recipes in {time.time() - start:.0f} s, {len(creatures)} survivors;", dict(Counter(r["result"] for r in results).most_common()), flush=True)
