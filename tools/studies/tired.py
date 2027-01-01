"""Study 8: tired matter. A slow channel t follows the matter in the same place and holds its growth back.

    growth of a:  bump(u_a, mu_a, sigma_a) - drag_a*t        growth of t:  slow*(matter - t)

    python tools/studies/tired.py random 2d 1000 [first]     random rules, the same kernels and starts as in formulas.py
    python tools/studies/tired.py known 2d                   known creatures with 4 strengths and 3 speeds of getting tired
    python tools/studies/tired.py compare 2d archive.csv     their speeds, compared with archives of the same creatures untired
    python tools/studies/tired.py wake 2d <search>           resting creatures of a search, with rising strength
    python tools/studies/tired.py onset 2d <search> [half]   the same in finer steps for four of them; half: with half the time step
KA_EXE and KA_OUT as in lab.py.
"""
import random, sys, time
from collections import Counter
from formulas import pair
from formula_children import family
from lab import *

short = lambda x: float(f"{x:.4g}")
QUICK = ["--trials", 1]  # alone for a while, then one copy as it is and one disturbed; what matters is tested fully later


def tire(recipe, drags, slow):
    """Adds t, which gets close to the amount of matter in 1/slow units of time, and lets it hold growth back."""
    r = copy.deepcopy(recipe)
    channels = r["channels"]
    r["channels"] = [*channels, "t"]
    r["params"]["slow"] = slow
    for c, drag in zip(channels, drags):
        r["params"][f"drag_{c}"] = drag
        r["growth"][c] += f" - drag_{c}*t"
    matter = channels[0] if len(channels) == 1 else f"min({' + '.join(channels)}, 1)"
    r["growth"]["t"] = f"slow*({matter} - t)"
    if "patch" in r["init"]:  # the creature starts rested
        import base64, zlib
        patch = r["init"]["patch"]
        raw = zlib.decompress(base64.b64decode(patch["data"]), -15)
        packer = zlib.compressobj(9, zlib.DEFLATED, -15)
        raw += bytes(len(raw) // len(channels))
        patch["data"] = base64.b64encode(packer.compress(raw) + packer.flush()).decode()
    return r


def random_rule(number, volume):
    d = random.Random(f"tired/{number}")
    fixed = pair(number, volume)[0]
    r = tire(fixed, [short(d.uniform(0.1, 2)) for _ in fixed["channels"]], short(0.01 * 40 ** d.random()))  # 0.01 to 0.4
    r["name"] = f"tired-{number:04}"
    return r


def report(name, recipes, folder, *more):
    start = time.time()
    helpers = {tuple(c for c in r["channels"] if c == "t") for r in recipes}
    if helpers == {("t",)}:  # tiredness is not part of the creature; recipes with the same channels go together
        both = [report(f"{name}, {n} channels", group, Path(folder) / f"{n}", "--watch", ",".join(group[0]["channels"][:-1]), *more)
                for n in (1, 2, 3) if (group := [r for r in recipes if len(r["channels"]) == n + 1])] if "--watch" not in more else None
        if both:
            return [q for b in both for q in b[0]], [q for b in both for q in b[1]]
    results, creatures = try_all(recipes, folder, *more, *QUICK)
    print(name, len(recipes), f"recipes in {time.time() - start:.0f} s, {len(creatures)} kept;", dict(Counter(q["result"] for q in results).most_common()),
          "kinds", dict(Counter(c["kind"] for c in creatures).most_common()), flush=True)
    return results, creatures


if __name__ == "__main__":
    what, volume = sys.argv[1], sys.argv[2] == "3d"
    if what == "random":
        count, first = int(sys.argv[3]), int(sys.argv[4]) if len(sys.argv) > 4 else 1
        report("tired", [random_rule(n, volume) for n in range(first, first + count)], OUT / "tired" / f"random-{sys.argv[2]}-{first}-{count}")
    if what == "known":
        recipes = []
        for parent in family(volume):
            for drag in (0, 0.3, 1.0, 2.0) if volume else (0.1, 0.3, 1.0, 2.0):
                for slow in (0.05, 0.25) if volume else (0.01, 0.05, 0.25):
                    if drag == 0 and slow > 0.05:
                        continue
                    r = tire(parent, [drag] * len(parent["channels"]), slow)
                    r["name"] = f"{parent['name']}-d{drag}-s{slow}"
                    recipes.append(r)
        report("known", recipes, OUT / "tired" / f"known-{sys.argv[2]}")
    if what == "compare":  # speeds with and without tiredness, for parents that live in the same test
        import re, statistics
        result = OUT / "tired" / f"known-{sys.argv[2]}"
        rested = {q["from"]: q["speed"] for archive in sys.argv[3:] for q in table(archive)}
        rested |= {k[:-len("-d0-s0.05")]: v for k, v in rested.items() if k.endswith("-d0-s0.05")}
        for channels in ("2", "3"):
            if not (result / channels).exists():
                continue
            pairs = {}
            for q in table(result / channels / "result" / "archive.csv"):
                parent, drag, slow = re.fullmatch(r"(.*)-d([\d.]+)-s([\d.]+)", q["from"]).groups()
                if float(drag) and parent in rested:
                    pairs.setdefault((float(drag), float(slow)), []).append((q["speed"], rested[parent], q["kind"]))
            for key, some in [("all", [p for v in pairs.values() for p in v]), *sorted(pairs.items())]:
                faster, slower = sum(a > 1.2 * b + 0.005 for a, b, _ in some), sum(a < b / 1.2 - 0.005 for a, b, _ in some)
                print(f"{channels} channels", key, len(some), "faster", faster, "slower", slower, "gliders", sum(k == "glider" for *_, k in some),
                      "median speed", *(round(statistics.median(p[i] for p in some), 3) for i in (0, 1)))
    if what == "onset":  # finer steps for creatures that rest completely
        from scaffold import resting
        drags = [round(0.05 * i, 2) for i in range(17)]
        parents = [r for r in resting(sys.argv[3]) if r["name"] in ("pulser-0060", "pulser-0343", "pulser-0474", "pulser-0321")]
        recipes = []
        for parent in parents:
            for drag in drags:
                r = tire(parent, [drag] * len(parent["channels"]), 0.1)
                r["name"] = f"{parent['name']}-d{drag}-s0.1"
                if "half" in sys.argv:
                    r["world"]["dt"] /= 2
                recipes.append(r)
        _, kept = report("onset", recipes, OUT / "tired" / f"onset-{'half-' * ('half' in sys.argv)}{sys.argv[2]}")
        speeds = {q["from"]: q["speed"] for q in kept}
        for parent in parents:
            print(parent["name"], *(f"{d}:{speeds.get(f'{parent['name']}-d{d}-s0.1', float('nan')):.4f}" for d in drags))
    if what == "wake":
        from scaffold import resting
        recipes = []
        for parent in resting(sys.argv[3]):
            for slow in (0.02, 0.1):
                for drag in (0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.7, 1, 1.4, 2):
                    r = tire(parent, [drag] * len(parent["channels"]), slow)
                    r["name"] = f"{parent['name']}-d{drag}-s{slow}"
                    recipes.append(r)
        _, kept = report("wake", recipes, OUT / "tired" / f"wake-{sys.argv[2]}")
        speeds = {q["from"]: q["speed"] for q in kept}
        for slow in (0.02, 0.1):
            for parent in resting(sys.argv[3]):
                print(slow, parent["name"], *(f"{speeds.get(f'{parent['name']}-d{d}-s{slow}', float('nan')):6.3f}" for d in (0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.7, 1, 1.4, 2)))
