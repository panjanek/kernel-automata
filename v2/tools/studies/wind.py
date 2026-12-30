"""Study 4c: which way do creatures fly when all kernels look further to one side?

    python wind.py creature.json [more ...]

Starts each creature turned by 0, 90, 180 and 270 degrees, without wind and with two strengths, and measures the
direction between time 100 and 200. 0 degrees is the side the kernels look to. Agreement is 1 when all starts end in the
same direction and 0 when the directions cancel. Writes wind.csv.
"""
import math, sys
from lab import *
from shapes import changed

out = OUT / "wind"
ANGLES = [0, 90, 180, 270]


def fly(job):
    path, wind, angle = job
    creature = load(path)
    r = changed(creature, "wind", wind) if wind else creature
    r["init"]["places"] = [{"x": 128, "y": 128, "angle": angle}]
    r["init"]["noise"] = 0.02
    name = f"{creature['name'].split('.')[0]}-{wind}-{angle}"
    run = out / "runs" / name
    ka("run", save(r, out / "recipes" / f"{name}.json"), "--steps", round(200 / r["world"]["dt"]), "--out", run, "--force")
    tracks = {}
    size, end = r["world"]["size"], 200 / r["world"]["dt"]
    for row in table(run / "tracks.csv"):
        if row["step"] >= end / 2:
            tracks.setdefault(row["id"], []).append(row)
    if len(tracks) != 1:
        return None
    x = y = 0
    way = next(iter(tracks.values()))
    if way[-1]["step"] < 0.95 * end:
        return None
    for a, b in zip(way, way[1:]):
        x += (b["x"] - a["x"] + size[0] / 2) % size[0] - size[0] / 2
        y += (b["y"] - a["y"] + size[1] / 2) % size[1] - size[1] / 2
    return x / 100, y / 100


if __name__ == "__main__":
    jobs = [(p, w, a) for p in sys.argv[1:] for w in (0, 0.1, 0.3) for a in ANGLES]
    ways, rows = dict(zip(jobs, parallel(fly, jobs))), []
    for p in sys.argv[1:]:
        for w in (0, 0.1, 0.3):
            v = [ways[p, w, a] for a in ANGLES if ways[p, w, a] and math.hypot(*ways[p, w, a]) > 0.05]
            u = [(x / math.hypot(x, y), y / math.hypot(x, y)) for x, y in v]
            mx, my = (sum(c[i] for c in u) / len(u) for i in (0, 1)) if u else (0, 0)
            rows.append({"creature": Path(p).stem, "wind": w, "followed": len(v), "agreement": round(math.hypot(mx, my), 2),
                         "directions": " ".join(str(round(math.degrees(math.atan2(y, x)))) for x, y in v), "speed": round(sum(math.hypot(*c) for c in v) / max(1, len(v)), 2)})
    write_table(out / "wind.csv", rows)
    for r in rows:
        print(f"{r['creature']:16} wind {r['wind']:<4} followed {r['followed']}  agreement {r['agreement']:<5} directions {r['directions']:24} speed {r['speed']}")
