"""Study 4b: does a search find more creatures when it may also change the form of the growth bump?

    python shaped_search.py creature.json [more ...]

Runs ka search twice from the same creatures with the same seeds and the same number of recipes. In the second run every
growth bump has five numbers instead of two: centre, width on the left, width on the right, form (2 is the normal bump) and
the speed of dying. They start at values that change nothing. Writes shaped.csv.
"""
import sys
from lab import *
from shapes import BUMP

out = OUT / "shaped-search"
COUNT, SEEDS = 600, [1, 2]


def bendable(creature):
    r = copy.deepcopy(creature)
    for c, text in r["growth"].items():
        x, mu, sigma = BUMP.search(text).groups()
        width = r["params"].pop(sigma)
        r["params"] |= {f"left_{c}": width, f"right_{c}": width, f"form_{c}": 2, f"dying_{c}": 1}
        g = f"(2*exp(-0.693147*pow(abs({x} - {mu})/(1.17741*mix(left_{c}, right_{c}, step({mu}, {x}))), form_{c})) - 1)"
        r["growth"][c] = BUMP.sub(f"(max({g}, 0) + dying_{c}*min({g}, 0))", text)
    return r


def search(job):
    kind, seed = job
    folder = out / f"{kind}-{seed}"
    if not (folder / "archive.csv").exists() or load(folder / "run.json").get("outcome") != "done":
        ka("search", out / "given" / kind, "--count", COUNT, "--seed", seed, "--out", folder, "--force")
    found = [a for a in table(folder / "archive.csv") if a["given"] == "False"]
    known = [a for a in table(folder / "archive.csv") if a["given"] == "True"]
    results = table(folder / "experiments.csv")
    return {"rule": kind, "seed": seed, "recipes": len(results), "passed": sum(r["result"] in ("new", "known") for r in results), "found": len(found),
            "distinct_without_colours": len(distinct(found, known=known)), "kinds": " ".join(sorted(a["kind"] for a in found))}


if __name__ == "__main__":
    for path in sys.argv[1:]:
        c = load(path)
        save(c, out / "given" / "plain" / f"{c['name']}.json")
        save(bendable(c), out / "given" / "bendable" / f"{c['name']}.json")
    rows = parallel(search, [(k, s) for s in SEEDS for k in ("plain", "bendable")], 1)
    write_table(out / "shaped.csv", rows)
    for r in rows:
        print(" | ".join(f"{k} {v}" for k, v in r.items()))
