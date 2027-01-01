"""Study 8: lopsided kernels as scaffolding. They make creatures move; the lopsidedness is then taken away step by step.

    python tools/studies/scaffold.py find 2d 1000 [first]    random rules with lopsided kernels, the same as in formulas.py
    python tools/studies/scaffold.py climb 2d <search> pushed     resting creatures: pushed, then the push is taken away
    python tools/studies/scaffold.py climb 2d <search> straight   the same number of tries without any push
    python tools/studies/scaffold.py climb 2d <search> only       the push is taken away and no number changes
KA_EXE and KA_OUT as in lab.py.
"""
import random, sys, time
from formulas import pair
from formula_children import family, with_numbers
from lab import *
from tired import report

short = lambda x: float(f"{x:.4g}")
LEVELS = [0.4, 0.25, 0.15, 0.07, 0, 0]
MOVING = 0.05  # body lengths per unit of time; study 5 and the search call a creature a glider from here on


def lean(recipe, amount, angle=0):
    """All kernels weigh the side of one direction more: by the factor 1 + amount*cos(angle to it)."""
    r = copy.deepcopy(recipe)
    for k in r["kernels"].values():
        k.pop("skew", None)
        if amount > 0:
            k["skew"] = {"angle": angle, "amount": short(amount)}
    return r


def random_rule(number, volume):
    d = random.Random(f"lean/{number}")
    r = pair(number, volume)[0]
    for k in r["kernels"].values():
        if d.random() < 0.7:
            k["skew"] = {"angle": d.choice([0, 0, 180]), "amount": short(d.uniform(0.2, 0.9))}
    r["name"] = f"lean-{number:04}"
    return r


def climb(starts, folder, pushed, children=6, seed=0):
    """
    Six generations. In each, every line is tested as it is and as copies with changed numbers, and the fastest that lives
    goes on. With `pushed` the kernels are lopsided at first and the lopsidedness goes to zero; without it they are
    straight all the time. Same number of tries, same selection: the difference is what the scaffolding is worth.
    """
    alive = {r["name"]: r for r in starts}
    history = {n: [] for n in alive}
    for step, level in enumerate(LEVELS):
        recipes = []
        for name, r in alive.items():
            for n in range(children):
                d = random.Random(f"{name}/{step}/{n}" + (f"/{seed}" if seed else ""))
                child = lean(r if n == 0 else with_numbers(r, d, 0.3, 0.15), level if pushed else 0)
                child["name"] = f"{name}--{n}"
                recipes.append(child)
        if not recipes:
            break
        _, kept = report(f"{'pushed' if pushed else 'straight'} step {step}, lean {level if pushed else 0}", recipes, folder / f"step{step}")
        best = {}
        for k in kept:
            name = k["from"].split("--")[0]
            if k["kind"] != "divider" and (name not in best or k["speed"] > best[name]["speed"]):
                best[name] = k
        for name in list(alive):
            history[name].append(best[name]["speed"] if name in best else None)
            if name in best:
                alive[name] = load(best[name]["file"])
            else:
                del alive[name]
        print(f"   {len(alive)} of {len(starts)} alive, {sum(history[n][-1] >= MOVING for n in alive)} move,",
              "speeds", sorted((round(history[n][-1], 2) for n in alive), reverse=True)[:14], flush=True)
    write_table(folder / "history.csv", [{"name": n, **{f"step{i}": (h[i] if i < len(h) else None) for i in range(len(LEVELS))}} for n, h in history.items()])
    return alive, history


def resting(folder):
    """Creatures of a search that live alone and stay where they are."""
    return [load(Path(folder) / "creatures" / f"{q['name']}.json") for q in table(Path(folder) / "archive.csv")
            if q["given"] == "False" and (q["kind"] == "pulser" and q["speed"] < 0.01 or "-d0-" in q["from"] and q["speed"] < 0.02)]


if __name__ == "__main__":
    what, dims = sys.argv[1], sys.argv[2]
    if what == "find":
        count, first = int(sys.argv[3]), int(sys.argv[4]) if len(sys.argv) > 4 else 1
        report("lean", [random_rule(n, dims == "3d") for n in range(first, first + count)], OUT / "scaffold" / f"find-{dims}-{first}-{count}")
    if what == "climb":  # scaffold.py climb 2d <folder of a search> pushed|straight
        starts = resting(sys.argv[3])
        print(len(starts), "resting creatures", flush=True)
        seed = int(sys.argv[5]) if len(sys.argv) > 5 else 0
        # "only" takes the push away without changing any number
        climb(starts, OUT / "scaffold" / f"climb-{dims}-{sys.argv[4]}-{seed}", sys.argv[4] != "straight", 1 if sys.argv[4] == "only" else 6, seed)
