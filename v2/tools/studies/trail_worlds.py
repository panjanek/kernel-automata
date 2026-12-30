"""Study 3b: whole worlds of worms, snakes and cells that sense where they have been.

    python trail_worlds.py

Four recipes that start from noise, three values of tau and seven strengths. Writes one sheet of last states per recipe.
"""
from lab import *
from trail import with_trail

out = OUT / "trail-worlds"
WORLDS = {"worms-2": 14, "snakes3": 14, "worms-bugs": 14, "mitosis": 25}  # with the size of a body in world units


def study(name):
    recipe = load(ROOT / "recipes" / "from-v1" / f"{name}.json")
    r = with_trail(recipe, size=WORLDS[name])
    r["world"]["size"] = [512, 512]
    file = save(r, out / "recipes" / f"{name}.json")
    return name, sweep(file, out / name, ("params.strength", [-2, -1, -0.5, 0, 0.5, 1, 2]), ("params.tau", [10, 50, 250]), round(500 / r["world"]["dt"]), "--watch", ",".join(recipe["channels"]), "--tile", 512)


if __name__ == "__main__":
    for name, rows in parallel(study, WORLDS, 2):
        for x in rows:
            print(f"{name:12} tau {x['params.tau']:4} strength {x['params.strength']:4}: {x['outcome']:7} {x['behaviour']:10} creatures {x['creatures']:3.0f} stretch {x['stretch']:.2f} occupied {x['occupied']:.2f} activity {x['activity']:.3f}")
