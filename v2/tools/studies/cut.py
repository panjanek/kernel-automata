"""Study 2a: does a creature of several colours need them?

    python cut.py creature.json [more ...]

Cuts the links between the channels of each creature, or takes one channel away, and tests whether something still lives:
as it is, with the growth centre moved by what the lost links gave on average, and, for every channel alone, with 32
combinations of growth centre and width. Writes cut.csv.
"""
import sys
import numpy as np
from lab import *

out = OUT / "cut"
MU, SIGMA = np.linspace(0.2, 1.0, 8), [0.6, 1, 1.7, 2.8]


def seen(creature, form=2):
    """
    seen[to][from]: potential made by one channel for another, where the seeing channel has matter, on average and at most.
    form: exponent of the rings, 2 is a normal one, see shapes.py.
    """
    v, n = patch_values(creature), len(creature["channels"])
    size = 256
    while size < 2 * max(v.shape[1:]):
        size *= 2
    field = np.zeros((n, size, size))
    field[:, :v.shape[1], :v.shape[2]] = v
    spectrum = np.fft.rfft2(field)
    y, x = np.meshgrid(np.fft.fftfreq(size, 1 / size), np.fft.fftfreq(size, 1 / size), indexing="ij")
    r = np.hypot(x, y)
    average, most = np.zeros((n, n)), np.zeros((n, n))
    for to, name in enumerate(creature["channels"]):
        for term in creature["potentials"][potential_of(creature, name)]:
            kernel = np.zeros((size, size))
            for ring in creature["kernels"][term["kernel"]]["rings"]:
                z = (r - ring["r"]) / ring["width"]
                z = np.abs(z) * np.sqrt(np.where(z < 0, ring.get("innerSlope", 1), ring.get("outerSlope", 1)))
                k = np.exp(-np.log(2) * (z / 1.17741) ** form)
                k[r > ring.get("cutoff", ring["r"] + 4 * ring["width"])] = 0
                kernel += k / k.sum() * ring.get("weight", 1)
            source = creature["channels"].index(term["from"])
            u = np.fft.irfft2(spectrum[source] * np.fft.rfft2(kernel), (size, size)) * term.get("weight", 1)
            weight = field[to].sum()
            average[to, source] += (u * field[to]).sum() / weight if weight > 0 else 0
            most[to, source] += u[field[to] > 0.1].max(initial=0)
    return average, most


def potential_of(recipe, channel):
    return re.search(r"bump\(\s*(\w+)", recipe["growth"][channel]).group(1)


def param_of(recipe, channel, place):
    return re.search(r"bump\(\s*\w+\s*,\s*(\w+)\s*,\s*(\w+)", recipe["growth"][channel]).group(place)


def without_links(recipe, lost, keep):
    """Keeps some channels and drops the links in lost, given as (to, from)."""
    r = copy.deepcopy(recipe)
    v = patch_values(recipe)[[r["channels"].index(c) for c in keep]]
    r["channels"] = keep
    r["growth"] = {c: r["growth"][c] for c in keep}
    r["potentials"] = {potential_of(r, c): [t for t in r["potentials"][potential_of(r, c)] if t["from"] in keep and (c, t["from"]) not in lost] for c in keep}
    used = {t["kernel"] for p in r["potentials"].values() for t in p}
    r["kernels"] = {k: x for k, x in r["kernels"].items() if k in used}
    text = " ".join(r["growth"].values())
    r["params"] = {k: x for k, x in r["params"].items() if re.search(rf"\b{k}\b", text)}
    r["init"]["patch"] = pack(v, r["init"]["patch"].get("scale", 1))
    return r


def variants(creature):
    names, base = creature["channels"], creature["name"]
    average, most = seen(creature)
    def named(r, name):
        r["name"] = f"{base}.{name}"
        return r
    def moved(r, lost):
        for to in r["channels"]:
            gone = sum(average[names.index(to), names.index(f)] for f in names if (to, f) in lost or f not in r["channels"])
            r["params"][param_of(r, to, 1)] -= gone
        return r
    yield named(copy.deepcopy(creature), "whole")
    links = {(a, b) for a in names for b in names if a != b}
    yield named(without_links(creature, links, names), "unlinked")
    yield named(moved(without_links(creature, links, names), links), "unlinked-moved")
    for c in names:
        rest = [n for n in names if n != c]
        yield named(without_links(creature, set(), rest), f"without_{c}")
        yield named(moved(without_links(creature, set(), rest), set()), f"without_{c}-moved")
    for c in names:
        i = names.index(c)
        alone = without_links(creature, set(), [c])
        if most[i, i] <= 0.01 or not alone["potentials"][potential_of(alone, c)]:
            continue
        for a, m in enumerate(MU):
            for b, s in enumerate(SIGMA):
                r = copy.deepcopy(alone)
                r["params"][param_of(r, c, 1)] = float(m * most[i, i])
                r["params"][param_of(r, c, 2)] *= s
                yield named(r, f"only_{c}-{a}{b}")


if __name__ == "__main__":
    creatures = [load(a) for a in sys.argv[1:]]
    recipes = [v for c in creatures for v in variants(c)]
    print(len(recipes), "variants of", len(creatures), "creatures")
    tried, alive = try_all(recipes, out)
    by_name = {}
    for a in alive:
        by_name.setdefault(a["from"], []).append(a)
    rows = []
    for c in creatures:
        n, share = c["name"], length_and_mix(c)[1]
        whole = by_name.get(f"{n}.whole", [None])[0]
        def said(name):
            found = by_name.get(f"{n}.{name}", [])
            return "" if not found else f"{found[0]['kind']} {difference(whole, found[0]):.1f}" if whole else found[0]["kind"]
        single = [a for k, v in by_name.items() if k.startswith(f"{n}.only_") for a in v]
        near = min((difference(whole, a) for a in single), default=99) if whole else 99
        rows.append({"creature": n, "colours": "/".join(f"{s:.2f}" for s in share), "whole": said("whole"), "unlinked": said("unlinked"), "unlinked_moved": said("unlinked-moved"),
                     **{f"without_{i}{m}": said(f"without_{ch}{t}") for i, ch in enumerate(c["channels"]) for t, m in (("", ""), ("-moved", "_moved"))},
                     "single_alive": len(single), "single_kinds": " ".join(sorted({a["kind"] for a in single})), "single_nearest": round(near, 2)})
    keys = list(dict.fromkeys(k for r in rows for k in r))
    write_table(out / "cut.csv", [{k: r.get(k, "") for k in keys} for r in rows])
    for r in rows:
        print(" | ".join(f"{k}: {v}" for k, v in r.items() if v != ""))

    # the smallest number of colours with which something still does the same (same kind, closer than 1, colours ignored)
    print("\nneeds:")
    tally = {}
    for c in creatures:
        n, share = c["name"], length_and_mix(c)[1]
        whole = by_name.get(f"{n}.whole", [None])[0]
        if not whole:
            print(f"  {n}: the whole creature did not pass the test again")
            continue
        best = {len(c["channels"]): ("whole", 0)}
        for k, found in by_name.items():
            if k.startswith(n + ".") and not k.endswith(".whole"):
                for a in found:
                    d = difference(whole, a)
                    used = sum(float(m) > 0.005 for m in str(a["mix"]).split("/"))
                    if d < 1 and a["kind"] == whole["kind"] and (used not in best or d < best[used][1]):
                        best[used] = (k.split(".")[1], d)
        least = min(best)
        have = int((share > 0.005).sum())
        tally[(have, least)] = tally.get((have, least), 0) + 1
        print(f"  {n}: {len(share)} channels, matter in {have}, does the same with {least} ({best[least][0]}, {best[least][1]:.2f})")
    print("matter in, enough -> creatures:", dict(sorted(tally.items())))
