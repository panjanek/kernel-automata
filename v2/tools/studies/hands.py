"""Study 1c: left- and right-handed creatures in one world.

    python hands.py creature.json [more ...]

Puts eight copies and eight mirror images of a spinner in one world and counts the hands after 300 units of time.
Writes hands.csv: how many turn clockwise and anticlockwise, for each group and coupling.
"""
import sys
from lab import *

out = OUT / "hands"
KAPPA = [0, 0.5, 1, 2, 3, 4, 6, 8]


def study(job):
    path, kappa = job
    creature = load(path)
    r, _ = chiral(creature, kappa)
    r["world"]["size"] = [512, 512]
    r["init"]["noise"], r["init"]["seed"] = 0.2, 1
    r["init"]["places"] = [{"x": 64 + 128 * (i % 4), "y": 64 + 128 * (i // 4), "angle": 47 * i, "mirror": (i + i // 4) % 2 == 1} for i in range(16)]
    name = f"{creature['name']}-{kappa}"
    file = save(r, out / "recipes" / f"{name}.json")
    ka("run", file, "--steps", round(300 / r["world"]["dt"]), "--out", out / name, "--force")
    hands = {"right": [0, 0, 0], "left": [0, 0, 0]}  # became right, left, neither
    alive = [c for c in table(out / name / "creatures.csv") if c["ended_by"] == "alive"]
    for c in alive:
        first = c
        everyone = {x["id"]: x for x in table(out / name / "creatures.csv")}
        while first["parent"] in everyone:
            first = everyone[first["parent"]]
        track = next(t for t in table(out / name / "tracks.csv") if t["id"] == first["id"])
        i = min(range(16), key=lambda i: (track["x"] - r["init"]["places"][i]["x"]) ** 2 + (track["y"] - r["init"]["places"][i]["y"]) ** 2)
        group = "left" if r["init"]["places"][i]["mirror"] else "right"
        hands[group][0 if c["turning"] > 5 else 1 if c["turning"] < -5 else 2] += 1
    return {"creature": creature["name"], "kappa": kappa, "copies": "/".join(map(str, hands["right"])), "mirrored": "/".join(map(str, hands["left"])),
            "clockwise": hands["right"][0] + hands["left"][0], "anticlockwise": hands["right"][1] + hands["left"][1], "alive": len(alive)}


if __name__ == "__main__":
    rows = parallel(study, [(a, k) for a in sys.argv[1:] for k in KAPPA], 3)
    write_table(out / "hands.csv", rows)
    print("clockwise/anticlockwise/neither after 300 units of time")
    for r in rows:
        print(f"{r['creature']:16} kappa {r['kappa']:4}  copies {r['copies']:8} mirrored {r['mirrored']:8} alive {r['alive']}")
