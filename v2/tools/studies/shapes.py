"""Study 4: other shapes of growth and of rings.

    python shapes.py creature.json [more ...]

Rewrites the rule of every creature with another shape and tests whether it still lives. Shapes cross zero at the same
places as the original where that is possible, so only the form differs. When the rings change, the growth centre moves by
what the creature sees more or less on average. Nothing else is adjusted.

peak    form of the growth bump: 1 a tent, 2 the original, 10 almost a box
skew    left flank wider (above 1) or narrower than the right one
death   what lies below zero is multiplied by this, so matter goes faster or slower than it comes
second  a second bump of the same size, this many sigmas away
joint   colours joined by "and" instead of a sum: each has a bump of its own, this many times as wide as the original
ring    form of the rings, as for peak; 2 is a control and must change nothing
lean    rings steeper inside (above 1) or outside
wind    all kernels look further to the right than to the left
"""
import sys
import numpy as np
from lab import *
from cut import param_of, seen

out = OUT / "shapes"
SHAPES = {"peak": [1, 1.5, 3, 5, 10], "skew": [0.5, 0.7, 1.4, 2], "death": [0.25, 0.5, 2, 4], "second": [-4, 4, 6, 10], "joint": [1, 2, 4],
          "ring": [1, 2, 3, 10], "lean": [0.5, 0.7, 1.4, 2], "wind": [0.03, 0.1, 0.3, 1]}
BUMP = re.compile(r"\bbump\(\s*([^,()]+?)\s*,\s*(\w+)\s*,\s*(\w+)\s*\)")
FORM = "exp(-0.693147*pow(abs({z})/1.17741, {p}))"


def growth_shape(shape, v):
    def new(match):
        x, mu, sigma = match.groups()
        g = f"bump({x}, {mu}, {sigma})"
        return {"peak": f"(2*{FORM.format(z=f'({x} - {mu})/{sigma}', p=v)} - 1)",
                "skew": f"skewbump({x}, {mu}, {sigma}*{v}, {sigma}/{v})",
                "death": f"{'min' if v > 1 else 'max'}({g}, {v}*{g})",
                "second": f"max({g}, bump({x}, {mu} + {v}*{sigma}, {sigma}))"}[shape]
    return new


def changed(creature, shape, v):
    """The creature under a rule of another shape, or None when the shape has no meaning for it."""
    r = copy.deepcopy(creature)
    r["name"] = f"{creature['name']}.{shape}-{v}"
    if shape in ("peak", "skew", "death", "second"):
        for c, text in r["growth"].items():
            r["growth"][c], count = BUMP.subn(growth_shape(shape, v), text)
            assert count, text
    elif shape == "joint":
        if len(r["channels"]) < 2:
            return None
        average, names = seen(creature)[0], r["channels"]
        for i, c in enumerate(names):
            u, mu, sigma = BUMP.search(r["growth"][c]).groups()
            others = [t for t in r["potentials"][u] if t["from"] != c]
            if not others:
                continue
            r["potentials"][u] = [t for t in r["potentials"][u] if t["from"] == c]
            r["potentials"][f"{u}_other"] = others
            given = sum(average[i, j] for j in range(len(names)) if j != i)
            r["params"][f"given_{c}"] = float(given)
            r["growth"][c] = BUMP.sub(f"(2*gauss({u}, {mu} - given_{c}, {v}*{sigma})*gauss({u}_other, given_{c}, {v}*{sigma}) - 1)", r["growth"][c])
            if not r["potentials"][u]:
                return None
    elif shape == "lean":
        for k in r["kernels"].values():
            for ring in k["rings"]:
                ring["innerSlope"], ring["outerSlope"] = ring.get("innerSlope", 1) * v * v, ring.get("outerSlope", 1) / v / v
    elif shape == "wind":
        for k in r["kernels"].values():
            k["skew"] = {"angle": 0, "amount": v}
    elif shape == "ring":
        kernels = {}
        for name, k in r["kernels"].items():
            for i, ring in enumerate(k["rings"]):
                z = f"(r - {ring['r']})/{ring['width']}*mix({ring.get('innerSlope', 1) ** 0.5:.5g}, {ring.get('outerSlope', 1) ** 0.5:.5g}, step({ring['r']}, r))"
                kernels[f"{name}_{i}"] = {"profile": FORM.format(z=z, p=v), "cutoff": min(ring.get("cutoff", 99), ring["r"] + 4 * ring["width"])}
        for u, terms in r["potentials"].items():
            r["potentials"][u] = [{"kernel": f"{t['kernel']}_{i}", "from": t["from"], "weight": t.get("weight", 1) * ring.get("weight", 1)}
                                  for t in terms for i, ring in enumerate(r["kernels"][t["kernel"]]["rings"])]
        r["kernels"] = kernels
    if shape in ("ring", "lean"):
        before, after = seen(creature)[0], seen(creature, v)[0] if shape == "ring" else seen(r)[0]
        for i, c in enumerate(r["channels"]):
            r["params"][param_of(r, c, 1)] += float((after - before)[i].sum())
    return r


if __name__ == "__main__":
    creatures = [load(a) for a in sys.argv[1:]]
    for c in creatures:
        c["name"] = c["name"].replace(".", "_")
    variants = [changed(c, s, v) for s, values in SHAPES.items() for v in values for c in creatures]
    tried, alive = try_all(creatures + [v for v in variants if v], out)
    start = {a["from"]: a for a in alive if "." not in a["from"]}
    print(len(start), "of", len(creatures), "live unchanged:", len(tried), "tests")
    rows, all_new = [], []
    for shape, values in SHAPES.items():
        for v in values:
            mine = [a for a in alive if a["from"].endswith(f".{shape}-{v}") and a["from"].split(".")[0] in start]
            count = sum(t["from"].endswith(f".{shape}-{v}") and t["from"].split(".")[0] in start for t in tried)
            living = {}
            for a in mine:
                living.setdefault(a["from"].split(".")[0], a)
            other = [a for n, a in living.items() if difference(a, start[n]) >= 1]
            new = distinct(mine, known=list(start.values()))
            all_new += new
            rows.append({"shape": shape, "value": v, "tried": count, "live": len(living), "behave_differently": len(other), "new": len(new), "names": " ".join(a["name"] for a in new)})
    write_table(out / "shapes.csv", rows)
    for r in rows:
        print(f"{r['shape']:7} {r['value']:5}  {r['live']:3} of {r['tried']:3} live, {r['behave_differently']:3} behave differently, {r['new']:3} unlike all originals   {r['names']}")
    kept = distinct(all_new, known=list(start.values()))
    print(len(kept), "new ones differ from each other:", " ".join(f"{k['name']}({k['from']})" for k in kept))
