"""Study 8: whether a crowd of tired creatures agrees on a direction.

    python tools/studies/flock.py once|seeds|sharp|finelong|sparse|density|meet|large|rested <steps> recipe.json ...
    python tools/studies/flock.py map|size|zones|starts|twist|volume|balls <steps>   the smallest rule that flocks
    python tools/studies/flock.py recipes <folder>             writes the crowds of recipes/tired
Order over time: 1 all fly the same way, 0 no agreement.
KA_EXE and KA_OUT as in lab.py; COUNTS=40,80 and SIDE=512 choose the crowds of `density`. Needs NumPy.
"""
import sys
from lab import *
import numpy as np


def velocities(run, size, window=10.0, places=False):
    """[(time, [velocity of every creature])], each velocity over `window` units of time, for creatures seen all along.
    With places, their positions come first."""
    rows = table(Path(run) / "tracks.csv")
    if not rows:
        return []
    names = rows[0].keys()
    step, who = ("step" if "step" in names else "time"), ("id" if "id" in names else "creature")
    dt = load(Path(run) / "recipe.json")["world"]["dt"]
    tracks = {}
    for r in rows:
        tracks.setdefault(r[who], []).append((r[step] * dt, *(r[a] for a in "xyz"[:len(size)])))
    result = {}
    for t in tracks.values():
        t = np.array(t)
        at = {round(a, 3): i for i, a in enumerate(t[:, 0])}
        for time, i in at.items():
            j = at.get(round(time + window, 3))
            if j is None or round(time / window, 3) % 1:
                continue
            steps = np.diff(t[i:j + 1, 1:], axis=0)
            steps -= np.round(steps / size) * size
            result.setdefault(time, []).append(np.concatenate([t[i, 1:], steps.sum(0) / window]) if places else steps.sum(0) / window)
    return sorted((k, np.array(v)) for k, v in result.items() if len(v) >= 5)


def order(v):
    """Length of the mean velocity / mean speed, and the mean speed."""
    speed = np.linalg.norm(v, axis=1).mean()
    return np.linalg.norm(v.mean(0)) / max(speed, 1e-9), speed


def reach(rows, size, bins=np.arange(0, 725, 15)):
    """The distance at which the headings of two creatures agree only half as well as those of neighbours."""
    n = len(size)
    x, v = rows[:, :n], rows[:, n:] / np.linalg.norm(rows[:, n:], axis=1, keepdims=True)
    apart = x[:, None] - x[None]
    apart = np.linalg.norm(apart - np.round(apart / size) * size, axis=2)
    pairs = np.triu_indices(len(x), 1)
    which = np.digitize(apart[pairs], bins)
    agree = (v @ v.T)[pairs]
    curve = [(bins[k] - 7.5, agree[which == k].mean()) for k in range(1, len(bins)) if (which == k).sum() > 20 and bins[k] <= min(size) / 2]
    start = max(c for _, c in curve[:3])
    return next((float(d) for d, c in curve if d > 30 and c < start / 2), None), float(start)


def heading(v):
    """Direction of the mean velocity in degrees; 0 right, 90 down."""
    m = v.mean(0)
    return float(np.degrees(np.arctan2(m[1], m[0])))


def smallest(name, r=10, width=3.5, mu=0.07, sigma=0.016, drag=1.4, slow=0.035, sides=(256, 256), seed=1):
    """The smallest rule that flocks: one kind of matter, one ring (in a volume one shell) and tiredness."""
    patches = {"radius": [14, 40], "count": round(5 * sides[0] * sides[1] / 256 ** 2)} if len(sides) == 2 else {"radius": [6, 13], "count": round(6 * sides[0] ** 3 / 64 ** 3)}
    return {"schema": 1, "name": name, "world": {"size": list(sides), "dt": 0.1}, "channels": ["a", "t"],
            "kernels": {"ring": {"rings": [{"r": r, "width": width}]}}, "potentials": {"u": [{"kernel": "ring", "from": "a"}]},
            "params": {"mu": mu, "sigma": sigma, "drag": drag, "slow": slow},
            "growth": {"a": "bump(u, mu, sigma) - drag*t", "t": "slow*(a - t)"},
            "init": {"type": "patches", "seed": seed, "grain": [1, 5], **patches}}


def twisted(name, kappa, **more):
    """The smallest rule with a term that tells left from right: which side the tired matter is on, seen from the creature (study 1)."""
    r = smallest(name, **more)
    r["kernels"]["direction"] = {"rings": [{"r": 12, "width": 4}], "angular": 1}
    r["potentials"] |= {"to_a": [{"kernel": "direction", "from": "a"}], "to_t": [{"kernel": "direction", "from": "t"}]}
    r["params"]["kappa"] = kappa
    r["growth"]["a"] = "bump(u + kappa*cross(to_a, to_t), mu, sigma) - drag*t"
    return r


def turning(v):
    """How fast the common heading turns during the second half, in degrees per unit of time (positive: clockwise), and the mean order."""
    v = v[len(v) // 2:]
    if len(v) < 3:
        return float("nan"), float("nan")
    headings = np.unwrap([np.radians(heading(u)) for _, u in v])
    return float(np.degrees(np.polyfit([t for t, _ in v], headings, 1)[0])), float(np.mean([order(u)[0] for _, u in v]))


def follow(name, recipe, steps, *more):
    """Runs a recipe and prints the order over time."""
    out = OUT / "flock" / name
    file = save(recipe, OUT / "flock" / f"{name}.json")
    if not (out / "tracks.csv").exists():
        ka("run", file, "--steps", steps, "--watch", ",".join(c for c in recipe["channels"] if c != "t"), "--out", out, "--force", *more)
    v = velocities(out, np.array(recipe["world"]["size"], float))
    chosen = v[::max(1, len(v) // 7)]
    if v:
        print(f"{name:26}", " ".join(f"{t:4.0f}:{order(u)[0]:.2f}" for t, u in chosen), f"| n {len(v[-1][1])} speed {order(v[-1][1])[1]:.3f} heading {heading(v[-1][1]):4.0f}", flush=True)
    else:
        print(f"{name:26} no crowd", flush=True)
    return v


def meetings(recipe):
    """
    Two fliers meet at 8 angles and 8 offsets, 16 pairs to a world of 1024². They start two and a half body lengths from the middle and
    are followed for 100 units of way. Returns (angle before, angle after) for every pair of which both are left, how many
    creatures were left of the others, the speed and the body length.
    """
    name, cell, dt = recipe["name"], 256, recipe["world"]["dt"]
    place = lambda x, y, angle: {"x": round(float(x), 2), "y": round(float(y), 2), "angle": round(float(angle) % 360, 2)}
    unit = lambda a: np.array([np.cos(np.radians(a)), np.sin(np.radians(a))])
    way = lambda t, i, j: (t[j, 1:3] - t[i, 1:3]) / max(np.linalg.norm(t[j, 1:3] - t[i, 1:3]), 1e-9)
    between = lambda a, b: float(np.degrees(np.arccos(np.clip(a @ b, -1, 1))))

    def run(places, steps, every, part):
        r = copy.deepcopy(recipe)
        r["world"]["size"], r["init"]["places"] = [1024, 1024], places
        out = OUT / "flock" / f"{name}-meeting-{part}"
        file = save(r, out.parent / f"{out.name}.json")
        if not (out / "tracks.csv").exists():
            ka("run", file, "--steps", steps, "--track-every", every, "--watch", ",".join(c for c in recipe["channels"] if c != "t"), "--out", out, "--force")
        tracks = {}
        for q in table(out / "tracks.csv"):
            tracks.setdefault(q["id"], []).append((q["step"] * dt, q["x"], q["y"], q["area"]))
        return [np.array(v) for v in tracks.values()]

    # which way does it fly at angle 0, how fast is it and how big?
    alone = [max(run([place(512, 512, a)], round(40 / dt), round(1 / dt), f"alone{a}"), key=len) for a in (0, 90)]
    fly = [(t[-1, 1:3] - t[-21, 1:3]) / 20 for t in alone]
    zero, quarter = (float(np.degrees(np.arctan2(v[1], v[0]))) for v in fly)
    sense = 1 if (quarter - zero) % 360 < 180 else -1
    speed, body = float(np.linalg.norm(fly[0])), 2 * float(np.sqrt(np.median(alone[0][:, 3]) / np.pi))
    distance = max(40, 2.5 * body)
    every = max(1, round(3 / speed / dt))  # about 3 units of way
    steps = round((distance + 100) / speed / dt / every) * every
    pairs = [(a, o * body) for a in (20, 45, 70, 95, 120, 145, 170, 180) for o in (-1.5, -1.05, -0.65, -0.2, 0.2, 0.65, 1.05, 1.5)]
    result, left = [], []
    for part in range(0, len(pairs), 16):
        places, corners = [], []
        for n, (angle, offset) in enumerate(pairs[part:part + 16]):
            corner = np.array([n % 4, n // 4]) * cell
            corners.append(corner)
            for side in (-1, 1):  # both aim at the middle of their cell, `offset` beside each other
                h = side * angle / 2 + 37 * n
                d = unit(h)
                x = corner + cell / 2 - d * distance + side * offset / 2 * np.array([-d[1], d[0]])
                places.append(place(*x, (h - zero) * sense))
        tracks = run(places, steps, every, part // 16)
        for (angle, offset), corner in zip(pairs[part:part + 16], corners):
            here = [t for t in tracks if len(t) > 5 and np.all(np.abs((t[len(t) // 2, 1:3] - corner - cell / 2 + 512) % 1024 - 512) < 128)]
            ends = [t for t in here if t[-1, 0] >= (steps - 3 * every) * dt and len(t) > 12]
            early = [t for t in here if t[0, 0] < 3 * every * dt]
            if len(ends) != 2 or len(early) != 2:
                left.append(len(ends))
                continue
            result.append((angle, offset / body, between(way(early[0], 0, 4), way(early[1], 0, 4)), between(way(ends[0], -9, -1), way(ends[1], -9, -1))))
    return result, left, speed, body


def recipes(folder):
    """Writes the crowds of recipes/tired."""
    from tired import random_rule
    folder = Path(folder)
    flock = smallest("flock", sides=(512, 512))
    flock["notes"] = ("The smallest rule that flocks: one kind of matter, one ring, and tiredness t. Creatures start with random headings; "
                      "after about 400 units of time all fly the same way. With drag 0.4 or less they rest.")
    balls = smallest("balls", r=5.5, width=2, mu=0.045, sigma=0.0104, sides=(64, 64, 64), seed=4)
    balls["notes"] = "The same in three dimensions. Smoke fills the volume, balls condense out of it, and then they agree on a direction."
    crowds = [flock, balls]
    for number, name, notes in ((1139, "comets", "Rings that fly with a tail of tired matter, and agree on a direction."),
                                (1206, "column", "A dense crowd that marches in one direction after 400 units of time."),
                                (1160, "herd", "Rings and short chains that travel together."),
                                (1121, "beads", "Long chains of cells that push each other around.")):
        r = random_rule(number, False)
        r["world"]["size"] = [512, 512]
        r["init"]["count"] *= 4
        r.update(name=name, notes=notes)
        crowds.append(r)
    for r in crowds:
        save({"schema": 1, "name": r["name"], "notes": r["notes"], **{k: v for k, v in r.items() if k not in ("schema", "name", "notes")}}, folder / f"{r['name']}.json")


if __name__ == "__main__":
    if sys.argv[1] == "recipes":
        recipes(sys.argv[2])
        sys.exit()
    what, steps = sys.argv[1], int(sys.argv[2])
    if what == "map":  # strength and speed of getting tired
        for slow in (0.01, 0.035, 0.1, 0.3):
            for drag in (0, 0.2, 0.4, 0.7, 1, 1.4, 2):
                follow(f"map-d{drag}-s{slow}", smallest("map", drag=drag, slow=slow), steps)
    if what == "size":  # does agreement last over larger distances?
        for side in (256, 512, 1024):
            follow(f"size-{side}", smallest("size", sides=(side, side)), steps)
    if what == "zones":  # how the zones of one direction grow, in the runs of `size`
        for side in (512, 1024):
            rows = velocities(OUT / "flock" / f"size-{side}", np.array([side, side], float), places=True)
            print(side, *(f"{t:.0f}:{reach(r, np.array([side, side], float))[0]}" for t, r in rows if t in (30, 50, 70, 100, 150, 200, 300, 400, 500, 600, 800, 1000, 1180)))
    if what == "twist":  # a crowd whose rule tells left from right
        for kappa in (0, 1, 3, 10, 30, 60, 120, 240, -30, -60, -120, -240):
            v = follow(f"twist-{kappa}", twisted("twist", kappa), steps)
            print("    turns by {:.2f} degrees per unit of time, order {:.2f}".format(*turning(v)), flush=True)
    if what == "starts":  # which directions do crowds choose, in a square and in a longer box?
        for sides in ((256, 256), (256, 512)):
            for seed in range(1, 13):
                follow(f"starts-{sides[1]}-{seed}", smallest("starts", seed=seed, sides=sides), steps)
    if what == "balls":  # in volumes: other starts, no tiredness, half the time step, a finer grid, eight times the space
        ball = lambda name, **more: smallest(name, **{"r": 5.5, "width": 2, "mu": 0.045, "sigma": 0.0104, "sides": (64, 64, 64), **more})
        for seed in (2, 3, 4):
            follow(f"balls-seed{seed}", ball("balls", seed=seed), steps)
        follow("balls-rested", ball("balls", drag=0), steps)
        half = ball("balls")
        half["world"]["dt"] = 0.05
        follow("balls-halfdt", half, 2 * steps)
        follow("balls-large", ball("balls", sides=(128, 128, 128)), steps)
        follow("balls-fine", ball("balls"), steps, "--scale", 2)
    if what == "volume":  # the same with a shell, which weighs matter differently: which growth centre?
        for mu in (0.02, 0.03, 0.045, 0.06, 0.08, 0.11):
            follow(f"volume-mu{mu}", smallest("volume", r=5.5, width=2, mu=mu, sigma=round(0.23 * mu, 4), sides=(64, 64, 64)), steps)
    for f in sys.argv[3:]:
        recipe = load(f)
        name, dt = recipe["name"], recipe["world"]["dt"]
        if what == "once":
            follow(name, recipe, steps)
        if what == "seeds":  # does the start or the grid choose the direction?
            for seed in range(1, 9):
                r = copy.deepcopy(recipe)
                r["init"]["seed"] = seed
                follow(f"{name}-seed{seed}", r, steps)
        if what == "sharp":  # the same start with pixels half as large, and with half the time step
            follow(f"{name}-fine", recipe, steps, "--scale", 2)
            r = copy.deepcopy(recipe)
            r["world"]["dt"] = dt / 2
            follow(f"{name}-halfdt", r, 2 * steps)
        if what == "finelong":  # do the pixels choose the direction? twice as fine, from several starts
            for seed in (11, 12, 13):
                r = copy.deepcopy(recipe)
                r["init"]["seed"] = seed
                follow(f"{name}-finelong{seed}", r, steps, "--scale", 2)
        if what == "sparse":  # one creature many times, at random places with random headings and space between them
            for count in (12, 30):
                rng = np.random.default_rng(count)
                r, side = copy.deepcopy(recipe), 512
                r["world"]["size"] = [side, side]
                places = []
                while len(places) < count:
                    x, y = rng.uniform(0, side, 2)
                    if all(np.hypot(*((np.array([x, y]) - q + side / 2) % side - side / 2)) > 60 for q in places):
                        places.append(np.array([x, y]))
                r["init"]["places"] = [{"x": round(float(x), 1), "y": round(float(y), 1), "angle": round(float(rng.uniform(0, 360)), 1)} for x, y in places]
                follow(f"{name}-sparse{count}", r, steps)
        if what == "meet":  # do two fliers leave a meeting more aligned than they came?
            from collections import Counter
            pairs, left, speed, body = meetings(recipe)
            print(f"{name}: speed {speed:.2f}, body {body:.0f}, {len(pairs)} pairs of which both are left; of the others are left {dict(Counter(left))}")
            for angle in sorted({p[0] for p in pairs}):
                some = [p for p in pairs if p[0] == angle]
                print(f"   came at {np.mean([p[2] for p in some]):4.0f}, left at", " ".join(f"{p[1]:+.1f}:{p[3]:.0f}" for p in some))
            for text, some in (("all", pairs), ("45 to 145", [p for p in pairs if 45 <= p[0] <= 145])):
                if some:
                    cos = lambda k: np.mean([np.cos(np.radians(p[k])) for p in some])
                    print(f"   {text}: {len(some)} pairs, mean cosine before {cos(2):.2f}, after {cos(3):.2f}", flush=True)
        if what == "density":  # how close must they be? copies of one flier with random headings, more and more in the same space
            side = int(os.environ.get("SIDE", 256))
            for count in map(int, os.environ.get("COUNTS", "10,20,40,60,80,100,120").split(",")):
                for seed in (1, 2, 3):
                    rng = np.random.default_rng(1000 * seed + count)
                    # random places that push each other apart until they are spread evenly
                    x = rng.uniform(0, side, (count, 2))
                    for _ in range(300):
                        d = x[:, None] - x[None]
                        d -= np.round(d / side) * side
                        far = np.linalg.norm(d, axis=2) + np.eye(count) * 1e9
                        want = 0.9 * side / count ** 0.5
                        x = (x + 0.25 * (d / far[..., None] * np.clip(want - far, 0, None)[..., None]).sum(1)) % side
                    r = copy.deepcopy(recipe)
                    r["world"]["size"] = [side, side]
                    r["init"]["places"] = [{"x": round(float(a), 1), "y": round(float(b), 1), "angle": round(float(rng.uniform(0, 360)), 1)} for a, b in x]
                    follow(f"{name}-density{count}-{seed}" + f"-in{side}" * (side != 256), r, steps)
        if what == "large":  # four times the area
            r = copy.deepcopy(recipe)
            r["world"]["size"] = [2 * s for s in r["world"]["size"]]
            r["init"]["count"] *= 2 ** len(r["world"]["size"])
            follow(f"{name}-large", r, steps)
        if what == "rested":  # without tiredness
            r = copy.deepcopy(recipe)
            for p in r["params"]:
                if p.startswith("drag_"):
                    r["params"][p] = 0
            follow(f"{name}-rested", r, steps)
