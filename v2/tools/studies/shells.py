"""Study 7: do closed shells live? Takes saved creatures and starts them whole, filled up, pierced, and blown up.

    python tools/studies/shells.py creatures  saved creatures: whole, filled up, pierced, cut in half, blown up
    python tools/studies/shells.py balls      large hollow balls, whole and pierced, in recipes/volume-shapes/hollow-ball.json
    python tools/studies/shells.py recipes    writes that recipe again, and its bulging relative
Needs NumPy. KA_EXE and KA_OUT as in lab.py.
"""
import sys
from volumes import *

HOME = Path(__file__).resolve().parents[2] / "recipes"
CREATURES = ["volume/pulser", "volume/divider", "volume/bumpy-ball", "volume-found/divider-0056", "volume-found/glider-0190",
             "volume-found/spinner-0438", "volume-found/wobbler-0063", "volume-found/wobbler-0284"]
STEPS, SIZE = 3000, 64


def centered(creature):
    """The creature in the middle of an empty world: channels x 64 x 64 x 64, and the distance of every cell from its middle."""
    v = values3(creature)
    whole = np.zeros((len(v), SIZE, SIZE, SIZE), np.float32)
    corner = [(SIZE - n) // 2 for n in v.shape[1:]]
    whole[(slice(None), *(slice(c, c + n) for c, n in zip(corner, v.shape[1:])))] = v
    solid = filled(np.pad(whole.sum(0) > 0.1, 1))[1:-1, 1:-1, 1:-1]
    middle = np.argwhere(solid).mean(0)
    z, y, x = np.meshgrid(*(np.arange(SIZE) - m for m in middle), indexing="ij")
    return whole, np.sqrt(x * x + y * y + z * z), solid, (z, y, x)


def cavity(state, smallest=30):
    """Bodies, their volume with cavities, and the cells in cavities that the outside does not reach."""
    solid = state.sum(0) > 0.1
    if not solid.any():
        return 0, 0, 0
    full = filled(np.pad(solid, 1))[1:-1, 1:-1, 1:-1]
    return len(parts(full, smallest)), int(full.sum()), int((full & ~solid).sum())


def starts(creature):
    whole, distance, solid, (z, y, x) = centered(creature)
    n = len(whole)
    main = int(whole.sum((1, 2, 3)).argmax())  # the channel the wall is made of
    ring = distance.round().astype(int)
    counts = np.maximum(np.bincount(ring.ravel()), 1)
    mean = np.stack([np.bincount(ring.ravel(), whole[c].ravel()) / counts for c in range(n)])
    wall = int(np.average(np.arange(len(mean[main])), weights=mean[main] * counts))
    yield "as it is", whole
    full = whole.copy()
    full[main][(distance < wall)] = 1
    yield "filled up", full
    for name, wide in (("small hole", 0.35), ("half cut off", 1.0)):
        cut = whole.copy()
        gone = (x > 0) & (np.hypot(y, z) < wide * wall) if wide < 1 else x > 0
        cut[:, gone] = 0
        yield name, cut
    for more in (0, 2, 4, 8, 12):  # +0 is the control: does drawing the average alone already kill it?
        yield f"radius +{more}", np.stack([np.interp(distance - more, np.arange(mean.shape[1]), mean[c]) * (distance < 31) for c in range(n)]).astype(np.float32)


def ball(radius, m, s, name, hole=0, size=128, notes=None):
    """A hollow ball, 5 to 7 units thick, in the rule of glider-0869; pierced from one side when hole > 0."""
    axis = np.arange(size) - (size - 1) / 2
    z, y, x = np.meshgrid(axis, axis, axis, indexing="ij")
    off = abs(np.sqrt(x * x + y * y + z * z) - radius)
    values = np.stack([off < 2.5, off < 3.5, off < 0]).astype(np.float32)
    values[:, (x > 0) & (np.hypot(y, z) < hole)] = 0
    recipe = start_with(load(HOME / "volume-shapes" / "hollow-ball.json"), values, size, noise=0.2, name=name)
    recipe["params"].update(m=m, s=s)
    if notes:
        recipe["notes"] = notes + " Rule: glider-0869 carried into a volume. See docs/studies/7-only-in-3d.md."
    return recipe


def balls():
    rows = []
    for radius, m, s, hole in ((18, 1.2, 1, 0), (26, 1.2, 1, 0), (26, 1.2, 1.4, 0), (18, 1.2, 1, 6), (18, 1.2, 1, 12), (18, 1.2, 1.4, 12)):
        name = f"ball-{radius}-{s}-{hole}"
        path = save(ball(radius, m, s, name, hole), OUT / "shells" / f"{name}.json")
        ka("run", path, "--steps", 2000, "--states-every", 500, "--metrics-every", 500, "--out", OUT / "shells" / name, "--force")
        for step, state in state_of(OUT / "shells" / name, last=False):
            used = np.argwhere(state.sum(0) > 0.1)
            bodies, volume, inside = cavity(state)
            rows.append({"radius": radius, "m": m, "s": s, "hole": hole, "step": step, "bodies": bodies, "volume": volume, "cavity": inside,
                         "width": int((used.max(0) - used.min(0)).max()) + 1 if len(used) else 0})
            print(rows[-1], flush=True)
    write_table(OUT / "shells" / "balls.csv", rows)


if __name__ == "__main__" and sys.argv[1:] == ["balls"]:
    balls()
elif __name__ == "__main__" and sys.argv[1:] == ["recipes"]:
    print(save(ball(26, 1.2, 1, "hollow-ball", notes="A living membrane in the shape of a hollow ball, striped, at rest."), HOME / "volume-shapes" / "hollow-ball.json"))
    print(save(ball(26, 1.2, 1.4, "bulging-ball", notes="A hollow ball whose membrane keeps growing. It bulges towards a box, because it feels the pixel grid."), HOME / "volume-shapes" / "bulging-ball.json"))
elif __name__ == "__main__" and sys.argv[1:] == ["creatures"]:
    rows = []
    for name in CREATURES:
        creature = load(HOME / f"{name}.json")
        short = name.split("/")[1]
        def one(item):
            kind, values = item
            recipe = start_with(creature, values, SIZE, noise=0.1, name=f"{short}-{kind.replace(' ', '-').replace('+', 'plus')}")
            path = save(recipe, OUT / "shells" / f"{recipe['name']}.json")
            out = OUT / "shells" / recipe["name"]
            result = ka("run", path, "--steps", STEPS, "--states-every", STEPS // 10, "--metrics-every", 100, "--out", out, "--force")
            states = state_of(out, last=False)
            shown = [cavity(s) for _, s in states]
            return {"creature": short, "start": kind, "outcome": result["outcome"], "bodies": shown[-1][0], "volume": shown[-1][1],
                    "cavity": shown[-1][2], "cavity at start": shown[0][2], "closed": sum(c[2] > 30 for c in shown[3:]) / len(shown[3:])}
        rows += [one(i) for i in starts(creature)]
        for r in rows[-9:]:
            print(f"{r['creature']:14} {r['start']:13} {r['outcome']:7} bodies {r['bodies']:2}  volume {r['volume']:6}  cavity {r['cavity at start']:5} -> {r['cavity']:5}  hollow {r['closed']:.0%} of the time", flush=True)
    write_table(OUT / "shells" / "table.csv", rows)
