"""Study 6: do competing species live side by side? Three species that beat each other in a circle, and controls.

    python species.py [time] [seeds] [name of one world]     Results: KA_OUT/species/worlds.csv
"""
import copy, math, sys
from lab import OUT, load, save, sweep, write_table, ROOT

RECIPE = ROOT / "recipes/species/rock-paper-scissors.json"
CIRCLE = 2 * math.pi
GONE = 0  # a species is extinct when none of its matter is left: matter cannot come back


def with_tags(recipe, tags, name):
    """Species 1 beats every species whose tag lies up to half a circle ahead of its own."""
    r = copy.deepcopy(recipe)
    names = list(r["species"]) + ["yellow", "violet", "cyan", "orange"]
    r["name"], r["species"] = name, {names[i]: {"tag": round(t, 5)} for i, t in enumerate(tags)}
    return r


def variants(base):
    three = [CIRCLE * i / 3 for i in range(3)]
    yield with_tags(base, three, "three in a circle")
    names = list(base["species"])
    for i in range(3):
        r = with_tags(base, three, f"only {names[i]} and {names[(i + 1) % 3]}")
        r["init"]["species"] = [names[i], names[(i + 1) % 3]]
        yield r
    yield with_tags(base, [0, 1, 2], "three in a row")  # the first beats both others, the second beats the third
    r = with_tags(base, three, "no winner")  # they chase each other, but contact is decided by mass alone
    r["params"]["win"] = 0
    yield r
    r = with_tags(base, three, "no chase")  # contact decides, but they do not sense each other from afar
    r["params"]["chase"] = 0
    yield r
    yield with_tags(base, [CIRCLE * i / 5 for i in range(5)], "five in a circle")
    for change, off in (("", None), (", no winner", "win"), (", no chase", "chase")):  # does the balance come back?
        r = with_tags(base, three, "unequal start" + change)
        if off:
            r["params"][off] = 0
        r["init"]["species"] = [names[0]] * 8 + names[1:]
        yield r


def main(time=600, seeds=8, only=None):
    base = load(RECIPE)
    base["world"]["size"] = [256, 256]
    base["init"]["count"] = 60
    rows = []
    for r in variants(base):
        if only and only != r["name"]:
            continue
        r["init"].pop("seed", None)
        folder = OUT / "species" / f"{time}" / r["name"].replace(" ", "-").replace(",", "")
        worlds = sweep(save(r, folder / "recipe-given.json"), folder / "sweep", ("init.seed", range(1, seeds + 1)), None, round(time / r["world"]["dt"]))
        for w in worlds:
            shares = {s: w[f"mass_{s}"] / w["mass"] for s in dict.fromkeys(r["init"].get("species", r["species"]))}
            rows.append({"world": r["name"], "seed": int(w["init.seed"]), "alive": sum(v > GONE for v in shares.values()),
                         "smallest": round(min(shares.values()), 4), "largest": round(max(shares.values()), 4),
                         "first": max(shares, key=shares.get), "activity": w["activity"], "outcome": w["outcome"]})
        mine = [x for x in rows if x["world"] == r["name"]]
        print(f"{r['name']:24} alive {[x['alive'] for x in mine]}  smallest share {[x['smallest'] for x in mine]}  leader {sorted({x['first'] for x in mine})}"
              f"  activity {sum(x['activity'] for x in mine) / len(mine):.2f}", flush=True)
    write_table(OUT / "species" / f"worlds-{time}{'-' + only.replace(' ', '-').replace(',', '') if only else ''}.csv", rows)


if __name__ == "__main__":
    main(*map(int, sys.argv[1:3]), *sys.argv[3:])
