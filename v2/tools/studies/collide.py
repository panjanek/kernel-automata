"""Study 5: what happens when creatures meet.

    python collide.py creature.json [more ...]

One copy of a creature flies to the left, another comes towards it from the front, from the side or at a sharp angle,
aimed at 17 offsets from a central hit, each with three disturbed starts. Writes collisions.csv.
"""
import math
import sys
from collections import Counter
from lab import *

out = OUT / "collisions"
MEET = [180, 120, 60]  # angle between the two directions of flight
OFFSETS = [round(-2 + 0.25 * i, 2) for i in range(17)]  # sideways distance of the two paths, in body lengths
AFTER = 60  # units of time after the moment they should meet


def track(run, creature=1):
    return [x for x in table(Path(run) / "tracks.csv") if x["id"] == creature]


def motion(rows, size, dt):
    """Direction (degrees, clockwise on screen) and speed along a part of a track."""
    unwrap = lambda d: (d + size / 2) % size - size / 2
    dx = sum(unwrap(b["x"] - a["x"]) for a, b in zip(rows, rows[1:]))
    dy = sum(unwrap(b["y"] - a["y"]) for a, b in zip(rows, rows[1:]))
    return math.degrees(math.atan2(dy, dx)), math.hypot(dx, dy) / ((rows[-1]["step"] - rows[0]["step"]) * dt)


def scene(creature, meet, heading, speed):
    """Both on their way to the middle; only init.places.1.y is missing for the offset."""
    r, size = copy.deepcopy(creature), length_and_mix(creature)[0]
    s = 256 if 10 * size + 40 < 256 else 512
    away, angle, dt = 2.5 * size + 10, 180 - meet, r["world"]["dt"]
    r["world"]["size"] = [s, s]
    r["init"]["noise"] = 0.1
    r["init"]["places"] = [
        {"x": round(s / 2 - away * math.cos(math.radians(angle)), 2), "y": round(s / 2 - away * math.sin(math.radians(angle)), 2), "angle": round(angle - heading, 2)},
        {"x": round(s / 2 + away, 2), "y": s / 2, "angle": round(180 - heading, 2)}]
    return r, size, round((away / speed + AFTER) / dt)


def outcome(x):
    """In one word, from the last state of a world that started with two."""
    n = x["creatures"]
    return ("nothing" if x["outcome"] == "dead" or n == 0 else "growth" if x["occupied"] > 0.3 or x["outcome"] == "filled"
            else "one" if n == 1 else "two" if n == 2 else "more")


def study(job):
    path, meet = job
    creature = load(path)
    name = creature["name"]
    r = copy.deepcopy(creature)
    dt, s = r["world"]["dt"], r["world"]["size"][0]
    alone = out / name / f"alone-{meet}"
    ka("run", save(r, out / name / "recipes" / f"alone-{meet}.json"), "--steps", round(30 / dt), "--out", alone, "--force")
    heading, speed = motion(track(alone)[8:], s, dt)
    r, size, steps = scene(creature, meet, heading, speed)
    s = r["world"]["size"][0]
    places = [round(s / 2 + o * size, 2) for o in OFFSETS]
    file = save(r, out / name / "recipes" / f"{meet}.json")
    rows = sweep(file, out / name / str(meet), ("init.places.1.y", places), ("init.seed", [1, 2, 3]), steps)
    return [{"creature": name, "speed": round(speed, 2), "size": round(size, 1), "meet": meet, "offset": OFFSETS[places.index(x["init.places.1.y"])], "seed": int(x["init.seed"]),
             "result": outcome(x), "creatures": int(x["creatures"]), "area": x["area"], "end_speed": x["speed"], "end_turning": x["turning"], "occupied": x["occupied"]} for x in rows]


if __name__ == "__main__":
    rows = [r for rows in parallel(study, [(p, m) for p in sys.argv[1:] for m in MEET], 3) for r in rows]
    write_table(out / "collisions.csv", rows)
    letter = {"nothing": "0", "one": "1", "two": "2", "more": "+", "growth": "#"}
    print("left in the end, by offset from -2 to 2 body lengths, three starts each: 0 nothing, 1 one, 2 two, + more, # growth")
    for name in dict.fromkeys(r["creature"] for r in rows):
        for m in MEET:
            mine = [r for r in rows if r["creature"] == name and r["meet"] == m]
            cells = ["".join(letter[r["result"]] for r in mine if r["offset"] == o) for o in OFFSETS]
            print(f"{name:16} {m:4}  {' '.join(cells)}   {dict(Counter(r['result'] for r in mine))}")
