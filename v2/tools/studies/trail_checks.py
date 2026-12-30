"""Study 3c: the most striking effects of trails again, with more starts and a finer grid, and a direct test of memory.

    python trail_checks.py [folder with the creatures used in study 1]

The test of memory: a glider meets a slanted wall that consists of old trail only. Writes checks.csv and wall.csv.
"""
import math
import sys
import numpy as np
from lab import *
from trail import with_trail
from collide import motion, track

out = OUT / "trail-checks"
FOUND = ROOT / "recipes" / "found"
KNOWN = Path(sys.argv[1]) if len(sys.argv) > 1 else FOUND
CHECKS = {  # creature: tau, strengths
    "pulser-1433": (100, [0, -1, -3, -10]), "divider-0854": (100, [0, -3, -10]), "wobbler-0257": (100, [0, -3, -10]),
    "spinner-1031": (30, [0, -1, -3, 1]), "spinner-1442": (30, [0, -3, -10]), "divider-1666": (30, [0, -3, 0.3, 1, 3]), "divider-0818": (30, [0, -3, -10]),
}


def check(job):
    name, scale = job
    tau, strengths = CHECKS[name]
    r = with_trail(load(FOUND / f"{name}.json"), tau)
    r["init"]["noise"] = 0.3
    r["world"]["size"] = [512, 512] if scale == 1 else [256, 256]
    file = save(r, out / "recipes" / f"{name}.json")
    names = ",".join(r["channels"][:-1])
    seeds = [1, 2, 3, 4] if scale == 1 else [1, 2]
    rows = sweep(file, out / f"{name}-x{scale}", ("params.strength", strengths), ("init.seed", seeds), round(300 / r["world"]["dt"]), "--watch", names, "--scale", scale)
    return [{"creature": name, "scale": scale, "tau": tau, "strength": x["params.strength"], "seed": int(x["init.seed"]), **{k: x[k] for k in ("outcome", "creatures", "speed", "drift", "turning")}} for x in rows]


def wall(job):
    """Flies one creature against a wall of trail and returns the change of direction."""
    path, strength = job
    creature = load(path)
    name, n = creature["name"], len(creature["channels"])
    r = with_trail(creature, 1000, strength)
    dt = r["world"]["dt"]
    run = out / "wall" / f"{name}-{strength}"
    r["world"]["size"] = [256, 256]
    bar = np.zeros((n + 1, 120, 12))
    bar[n] = 1
    r["init"]["patches"] = {"wall": pack(bar)}
    alone = copy.deepcopy(creature)
    ka("run", save(alone, run.parent / f"{name}-{strength}-alone.json"), "--steps", round(20 / dt), "--out", run.parent / f"{name}-{strength}-alone", "--force")
    heading, speed = motion(track(run.parent / f"{name}-{strength}-alone")[5:], creature["world"]["size"][0], dt)
    every = max(1, round(1 / speed / dt))
    r["init"]["places"] = [{"x": 60, "y": 128, "angle": -heading}, {"x": 140, "y": 128, "angle": 30, "creature": "wall"}]
    ka("run", save(r, run.parent / f"{name}-{strength}.json"), "--steps", round(150 / speed / dt), "--out", run, "--force", "--track-every", every, "--watch", ",".join(creature["channels"]))
    t = track(run)
    whole = len(t) > 20 and t[-1]["step"] >= round(150 / speed / dt) * 0.98
    end = motion(t[-max(4, len(t) // 10):], 256, dt) if whole else ("", "")
    return {"creature": name, "strength": strength, "survives": whole, "speed_before": round(speed, 2), "direction_after": end[0] if end[0] == "" else round(end[0], 1), "speed_after": end[1] if end[1] == "" else round(end[1], 2),
            "x": round(t[-1]["x"]) if t else "", "y": round(t[-1]["y"]) if t else ""}


def turn_from(w, walls):
    """Change of direction that is due to the wall."""
    free = next(x for x in walls if x["creature"] == w["creature"] and x["strength"] == 0)
    return round((w["direction_after"] - free["direction_after"] + 180) % 360 - 180) if free["survives"] else "?"


if __name__ == "__main__":
    walls = parallel(wall, [(p, s) for p in [KNOWN / "hoppers.json", KNOWN / "orbs-ch2.json", FOUND / "glider-0369.json", FOUND / "glider-1480.json", FOUND / "glider-1726.json", FOUND / "glider-0734.json"] if p.exists() for s in (-10, -3, -1, 0, 1, 3, 10)], 3)
    write_table(out / "wall.csv", walls)
    print("direction after meeting a wall of trail, compared with strength 0 (-60: along the wall, -120: reflected; - dead or in pieces)")
    for name in dict.fromkeys(w["creature"] for w in walls):
        print(f"{name:14} " + "  ".join(f"{w['strength']}: {turn_from(w, walls) if w['survives'] else '-'}" for w in walls if w["creature"] == name))
    rows = [r for rows in parallel(check, [(n, s) for s in (1, 2) for n in CHECKS], 2) for r in rows]
    write_table(out / "checks.csv", rows)
    for name in CHECKS:
        for s in CHECKS[name][1]:
            print(f"{name:14} {s:5} ", " | ".join(f"{'fine ' if r['scale'] == 2 else ''}{r['outcome'][:4]} {r['creatures']:.0f} v{r['speed']:.1f} drift {r['drift']:.1f} turn {r['turning']:.0f}" for r in rows if r["creature"] == name and r["strength"] == s))
