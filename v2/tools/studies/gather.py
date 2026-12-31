"""Lets several copies of a creature meet in one world.

  python tools/studies/gather.py meet RECIPE COUNT SIZE TIME [seeds] [spread]     all of them reach the middle at the same time
  python tools/studies/gather.py meadow RECIPE COUNT SIZE DISTANCE [seeds]        creatures at rest, each turned in its own way

First one copy is run alone to learn its path. Then copies are turned at random and placed so that their paths end in the middle of a
world of SIZE units, up to SPREAD units beside it, without coming near each other before. Worlds with three dimensions work too. Every
world is saved as a recipe and run at KA_SCALE pixels per unit (default 2, 1 in a volume); gather.csv says how many creatures it has at
the start, at the meeting and at the end. Look at the pictures before you believe the numbers.
"""
import math, os, random, sys
from pathlib import Path

import numpy as np

from lab import OUT, ka, load, save, table, write_table
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from catalog import body

AXES = ("x", "y", "z")


def path_of(recipe, time, folder, scale):
    """Where a copy that starts in the middle is after every unit of time, as steps from its start."""
    size = recipe["world"]["size"]
    recipe = {**recipe, "init": {**recipe["init"], "places": [{**dict(zip(AXES, [s / 2 for s in size])), "angle": 0}]}}
    run(recipe, folder, scale, time)
    lives = {}
    for r in table(folder / "run/tracks.csv"): lives.setdefault(r["id"], []).append((r["step"] * recipe["world"]["dt"], [r[a] for a in AXES[:len(size)]]))
    times, places = zip(*max(lives.values(), key=len))
    places = np.stack([np.unwrap(axis, period=side) for axis, side in zip(np.array(places).T, size)], 1)  # without the jumps at the edges of the world
    return np.array([[np.interp(t, times, places[:, a]) for a in range(len(size))] for t in range(int(time) + 1)]) - places[0]


def run(recipe, folder, scale, time):
    file = save(recipe, folder / f"{recipe['name']}.json")
    steps = round(time / recipe["world"]["dt"])
    ka("run", file, *body(recipe), "--scale", scale, "--steps", steps, "--frames-every", max(1, steps // 12), "--out", folder / "run", "--force")


def turned(dimensions, rng):
    """A random turn: angle, axis and matrix."""
    angle = rng.uniform(0, 360)
    axis = np.array([rng.gauss(0, 1) for _ in range(3)]) if dimensions == 3 else np.array([0, 0, 1.0])
    axis /= np.linalg.norm(axis)
    x, y, z = axis
    cross = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    a = math.radians(angle)
    return angle, axis, (np.eye(3) + math.sin(a) * cross + (1 - math.cos(a)) * cross @ cross)[:dimensions, :dimensions]


def aimed(way, count, world, spread, apart, rng):
    """Places from which all come to the middle at the end of their way, and keep their distance until they are close to it."""
    world = np.array(world, float)
    speed = np.linalg.norm(way[-1] - way[len(way) // 2]) / (len(way) - 1 - len(way) // 2)
    early = max(1, len(way) - math.ceil(apart / max(speed, 0.1)))
    for _ in range(20000):
        places, ways = [], []
        for _ in range(count):
            angle, axis, turn = turned(len(world), rng)
            beside = np.array([rng.gauss(0, 1) for _ in world])
            beside *= spread * rng.random() / np.linalg.norm(beside)
            ways.append(world / 2 + beside + (way - way[-1]) @ turn.T)
            places.append(place(ways[-1][0] % world, angle, axis))
        between = [ways[i][:early] - ways[j][:early] for i in range(count) for j in range(i)]
        if all(np.linalg.norm(d - world * np.round(d / world), axis=1).min() > apart for d in between): return places
    raise SystemExit("no such arrangement was found; use a larger world, fewer creatures or a later meeting")


def scattered(count, world, apart, rng):
    world, spots = np.array(world, float), []
    for _ in range(100000):
        if len(spots) == count: break
        spot = np.array([rng.uniform(0, w) for w in world])
        if all(np.linalg.norm(d - world * np.round(d / world)) > apart for d in (spot - s for s in spots)): spots.append(spot)
    else: raise SystemExit("there is no room for so many")
    return [{**place(s, *turned(len(world), rng)[:2]), "mirror": rng.random() < 0.5} for s in spots]


def place(spot, angle, axis):
    result = {**dict(zip(AXES, [round(float(v), 1) for v in spot])), "angle": round(angle, 1)}
    return {**result, "axis": [round(float(v), 3) for v in axis]} if len(spot) == 3 else result


def alive(rows, step, size):
    """Creatures at a step; crumbs do not count."""
    step = min((r["step"] for r in rows), key=lambda s: abs(s - step))
    return sum(1 for r in rows if r["step"] == step and r["area"] > size / 4)


def main(kind, file, count, size, number, seeds="6", spread="12"):
    recipe, count, number = load(file), int(count), float(number)
    world = [int(size)] * len(recipe["world"]["size"])
    scale = float(os.environ.get("KA_SCALE", 1 if len(world) == 3 else 2))
    folder, dt, rows = OUT / "gather" / f"{kind}-{Path(file).stem}", recipe["world"]["dt"], []
    way = path_of(recipe, number, folder / "alone", scale) if kind == "meet" else None
    for seed in range(1, int(seeds) + 1):
        rng = random.Random(seed)
        places = aimed(way, count, world, float(spread), 0.9 * max(recipe["init"]["patch"]["size"]), rng) if kind == "meet" else scattered(count, world, number, rng)
        time = 1.5 * number if kind == "meet" else 60
        one = {**recipe, "name": f"{Path(file).stem}-{seed}", "world": {**recipe["world"], "size": world}, "init": {**recipe["init"], "places": places}}
        run(one, folder / str(seed), scale, time)
        seen = table(folder / str(seed) / "run/tracks.csv")
        full = max(r["area"] for r in seen if r["step"] == min(r["step"] for r in seen))
        rows.append({"seed": seed, "start": count, "meeting": alive(seen, (number if kind == "meet" else time / 2) / dt, full), "end": alive(seen, time / dt, full)})
        print(rows[-1], flush=True)
    write_table(folder / "gather.csv", rows)


if __name__ == "__main__":
    if len(sys.argv) < 6 or sys.argv[1] not in ("meet", "meadow"): raise SystemExit(__doc__)
    main(*sys.argv[1:])
