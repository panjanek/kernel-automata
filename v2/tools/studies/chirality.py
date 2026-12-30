"""Study 1: which creatures can be made to turn left or right?

    python chirality.py [creature.json ...]

Adds a chiral coupling to every creature and follows it alone for a range of strengths, both signs, two disturbed starts.
Writes chirality.csv: the strongest coupling it survives, and how much it turns there.
"""
import statistics as st, sys
from pathlib import Path
from lab import *

KAPPA = [0.5, 1, 2, 4, 8, 16]
out = OUT / "chirality"


def study(path):
    creature = load(path)
    recipe, form = chiral(creature)
    recipe["init"]["noise"] = 0.2
    name = creature["name"]
    file = save(recipe, out / "recipes" / f"{name}.json")
    values = [-k for k in reversed(KAPPA)] + [0] + KAPPA
    rows = sweep(file, out / name, ("params.kappa", values), ("init.seed", [1, 2]), round(200 / recipe["world"]["dt"]))
    def at(k):
        return [r for r in rows if r["params.kappa"] == k]
    divides = name.startswith(("divider", "mitosis", "multi"))
    lives = lambda r: r["outcome"] == "active" and (divides or r["creatures"] == 1)
    turn = lambda k: st.median(r["turning"] for r in at(k) if lives(r)) if any(map(lives, at(k))) else None
    alive = [k for k in KAPPA if all(map(lives, at(k) + at(-k)))]
    result = {"creature": name, "form": form, "channels": len(creature["channels"]), "turning_0": turn(0),
              "survives_up_to": max((k for i, k in enumerate(KAPPA) if alive[:i + 1] == KAPPA[:i + 1]), default=0)}
    for k in KAPPA:
        result[f"+{k}"], result[f"-{k}"] = turn(k), turn(-k)
    return result


if __name__ == "__main__":
    files = [Path(a) for a in sys.argv[1:]] or sorted((ROOT / "recipes/found").glob("*.json"))
    rows = parallel(study, files, 2)
    write_table(out / "chirality.csv", rows)
    for r in rows:
        print(f"{r['creature']:26}{r['form']:9} up to {r['survives_up_to']:4} | " + "  ".join(
            f"{k}: " + "/".join("  dies" if r[s + str(k)] is None else f"{r[s + str(k)]:6.1f}" for s in "+-") for k in KAPPA))
