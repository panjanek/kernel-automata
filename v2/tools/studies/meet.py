"""Study 5b: where creatures go after they met, and what they do with a neighbour.

    python meet.py after creature.json [more ...]       needs the results of collide.py
    python meet.py neighbours creature.json [more ...]

after: repeats central collisions of travelling creatures one by one and follows both of them. Are they thrown off their
way, and do they stay together? Writes after.csv.
neighbours: puts a second copy next to each creature, at 5 distances and 8 angles, for 200 units of time. Writes
neighbours.csv.
"""
import math
import sys
from collections import Counter
from lab import *
from collide import AFTER, OFFSETS, motion, outcome

out = OUT / "collisions"


def turned(a, b):
    return abs((a - b + 180) % 360 - 180)


def after(job):
    """One collision of two, followed from the beginning."""
    path, meet, offset = job
    name = load(path)["name"]
    base = out / name / "recipes" / f"{meet}.json"
    r = load(base)
    size, s, dt = length_and_mix(r)[0], r["world"]["size"][0], r["world"]["dt"]
    r["init"]["places"][1]["y"] = round(s / 2 + offset * size, 2)
    r["init"]["seed"] = 1
    steps = int(table(out / name / str(meet) / "sweep.csv")[0]["step"])
    run = out / name / "after" / f"{meet}_{offset}"
    ka("run", save(r, run.parent / f"{run.name}.json"), "--steps", steps, "--out", run, "--force")
    tracks = {}
    for t in table(run / "tracks.csv"):
        tracks.setdefault(t["id"], []).append(t)
    last = max(t[-1]["step"] for t in tracks.values()) if tracks else 0
    row = {"creature": name, "meet": meet, "offset": offset, "first_two_left": sum(tracks.get(i, [{"step": -1}])[-1]["step"] == last for i in (1, 2)), "nearest": "", "end_distance": "", "deflected_1": "", "deflected_2": ""}
    if row["first_two_left"] < 2:
        return row
    a, b = tracks[1], tracks[2]
    gap = lambda p, q: math.hypot(*(((p[k] - q[k] + s / 2) % s - s / 2) for k in "xy")) / size
    gaps = [gap(p, q) for p, q in zip(a, b)]
    tenth = max(3, round(10 / dt / (a[1]["step"] - a[0]["step"])))
    row |= {"nearest": round(min(gaps), 2), "end_distance": round(gaps[-1], 2)}
    for i, t in ((1, a), (2, b)):
        row[f"deflected_{i}"] = round(turned(motion(t[:tenth], s, dt)[0], motion(t[-tenth:], s, dt)[0]), 1)
    return row


def neighbours(path):
    creature = load(path)
    r, size = copy.deepcopy(creature), length_and_mix(creature)[0]
    s = 256 if size * 8 < 256 else 512
    r["world"]["size"] = [s, s]
    r["init"]["noise"], r["init"]["seed"] = 0.1, 1
    distances = [1, 1.25, 1.5, 2, 2.5]
    r["init"]["places"] = [{"x": s / 2, "y": s / 2, "angle": 0}, {"x": s / 2, "y": s / 2, "angle": 0}]
    file = save(r, out / "neighbours" / "recipes" / f"{creature['name']}.json")
    xs = [round(s / 2 + d * size, 2) for d in distances]
    rows = sweep(file, out / "neighbours" / creature["name"], ("init.places.1.x", xs), ("init.places.1.angle", [17 + 45 * i for i in range(8)]), round(200 / r["world"]["dt"]))
    return [{"creature": creature["name"], "distance": distances[xs.index(x["init.places.1.x"])], "angle": x["init.places.1.angle"], "result": outcome(x), "creatures": int(x["creatures"]), "speed": x["speed"], "turning": x["turning"]} for x in rows]


if __name__ == "__main__":
    if sys.argv[1] == "after":
        rows = parallel(after, [(p, m, o) for p in sys.argv[2:] for m in (180, 120, 60) for o in OFFSETS if abs(o) <= 1], 3)
        write_table(out / "after.csv", rows)
        for name in dict.fromkeys(r["creature"] for r in rows):
            for m in (180, 120, 60):
                mine = [r for r in rows if r["creature"] == name and r["meet"] == m]
                print(f"{name:14} {m:4} " + " ".join(f"{r['nearest']}>{r['end_distance']}:{r['deflected_1']:.0f}/{r['deflected_2']:.0f}" if r["first_two_left"] == 2 else "-" for r in mine))
    else:
        rows = [r for rows in parallel(neighbours, sys.argv[2:], 2) for r in rows]
        write_table(out / "neighbours.csv", rows)
        for name in dict.fromkeys(r["creature"] for r in rows):
            mine = [r for r in rows if r["creature"] == name]
            print(f"{name:14}", dict(Counter(r["result"] for r in mine)), "most", max(r["creatures"] for r in mine), " by distance:",
                  " ".join(f"{d}:{''.join({'nothing': '0', 'one': '1', 'two': '2', 'more': '+', 'growth': '#'}[r['result']] for r in mine if r['distance'] == d)}" for d in (1, 1.25, 1.5, 2, 2.5)))
