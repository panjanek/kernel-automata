"""Finds a way for a camera that flies low between creatures, while they move.

  python tools/flight.py RUN --speed V [options]      prints --eye, --turn and --tilt for ka render
  python tools/flight.py RUN --chase V [options]      the same for a camera that runs so far behind a creature

RUN is the folder of a run in a flat world, drawn as a landscape (--bars) with evenly spaced states for the whole video. The world is
looked at at --looks moments. From one to the next the camera goes straight on or turns a little; of all ways the search takes
the one that sees most, creatures to its left and right rather than far away, and keeps its distance from matter. On this way it
then turns its head towards what is worth a look.

  --speed V       world units it flies during the whole video; V1:V2:.. for evenly spaced moments
  --height V      above the plane, or several values for evenly spaced moments: 150:60:6:6 dives (default 6)
  --tilt V        degrees it looks down, one or several values (default 4)
  --head V        most degrees it turns its head away from where it flies (default 35)
  --sight V       so far it sees creatures well when it flies low (default 60); more for large ones
  --room V        distance to matter that it keeps where it flies lower than --clear (default 7)
  --clear V       above this height nothing is in the way (default 14)
  --turn V        most degrees it turns from one look to the next (default 15), none while it looks almost straight down
  --start X,Y     where it begins; --heading D where it looks then, 0 is up in the flat picture (default: wherever it is best)
  --end X,Y       where it should come out
  --looks N       default 28; --places N: how many it prints, default 20

  --chase V       world units behind the creature that goes furthest, on the way that it took, and looks at it; --height and --tilt as above
  --side V        so far to the right of that way (default 0); --creature N: another one, by its number in tracks.csv
Needs NumPy.
"""
import argparse, csv, json, sys
from pathlib import Path

import numpy as np

CELL = 2  # world units
SIDE = 33  # degrees it sees to both sides
LIGHT = np.arctan2(0.55, -0.45)  # the lamp of the landscapes shines this way; whoever looks along sees the bright sides
HEADINGS = 48


def matter(run, looks):
    """How full every cell of the world is, [look][y][x], and the size of the world."""
    recipe = json.loads((run / "recipe.json").read_text(encoding="utf-8"))
    size = recipe["world"]["size"]
    files = sorted((run / "states").glob("*.npz"))
    layers = []
    for k in np.linspace(0, len(files) - 1, looks).round().astype(int):
        with np.load(files[k]) as f: state = f[f.files[0]]
        state = state[:1] if recipe.get("species") else state
        full = 1 - np.prod(1 - np.clip(state.astype(np.float32), 0, 1), 0)
        n = full.shape[1] * CELL // size[0]
        layers.append(full.reshape(full.shape[0] // n, n, full.shape[1] // n, n).max((1, 3)))
    return np.stack(layers), size


def around(values, kernel):
    """Sums a periodic layer with these weights; kernel[y][x] belongs to a place that far away."""
    return np.fft.irfft2(np.fft.rfft2(values) * np.conj(np.fft.rfft2(kernel)), values.shape)


def offsets(shape):
    y, x = (np.fft.fftfreq(n, 1 / n) * CELL for n in shape)
    return np.meshgrid(y, x, indexing="ij")


def moments(text, count):
    values = [float(v) for v in str(text).split(":")]
    return np.interp(np.linspace(0, 1, count), np.linspace(0, 1, len(values)), values)


def worth(layers, heights, tilts, room, clear, sight):
    """[look][heading][y][x]: what a camera sees there on its way, less what it bumps into, and what it sees with its head turned there."""
    dy, dx = offsets(layers.shape[1:])
    far = np.hypot(dx, dy)
    near = np.clip(1.5 - far / room, 0, 1)  # full within half the distance
    passing, facing = np.empty((2, len(layers), HEADINGS, *layers.shape[1:]), np.float32)
    middle = heights / np.tan(np.radians(np.clip(tilts, 1, 89)))  # so far ahead lies the middle of the picture
    for h in range(HEADINGS):
        a = 2 * np.pi * h / HEADINGS
        along, across = dx * np.sin(a) - dy * np.cos(a), dx * np.cos(a) + dy * np.sin(a)
        angle = np.degrees(np.arctan2(np.abs(across), along))
        # near things fill more of the picture; best a little beside the way
        seen = np.where((angle < SIDE) & (far < 2.5 * sight), np.exp(-(far / sight) ** 2) / (far + 0.2 * sight), 0)
        beside, ahead = seen * (0.6 + angle / SIDE), seen * np.exp(-(angle / 18) ** 2)
        for k, layer in enumerate(layers):
            if tilts[k] > 15:  # it looks at a part of the plane
                wide = 0.3 * np.hypot(middle[k], heights[k])
                part = np.exp(-((along - middle[k]) / wide) ** 2 - (across / (1.5 * wide)) ** 2)
                passing[k, h] = facing[k, h] = around(layer, part * (beside.sum() / part.sum()))
            else: passing[k, h], facing[k, h] = (around(layer, v * (1 + 0.3 * np.cos(a - LIGHT))) for v in (beside, ahead))
    passing, facing = (np.sqrt(np.maximum(v, 0) / v.max()) for v in (passing, facing))  # two creatures are not twice as good as one
    passing -= 3 * np.clip(0.4 - passing, 0, 1)  # an empty picture is worse than a full one is good
    for k, layer in enumerate(layers):
        low = np.clip((clear - heights[k]) / 4, 0, 1)
        if low > 0: passing[k] -= low * 6 * np.clip(around((layer > 0.06).astype(np.float32), near), 0, 4)[None]
    return passing, facing


def looks_at(facing, way, headings, most, tilts):
    """Degrees by which the head is turned at every look: towards what is worth it, but slowly."""
    turns = np.arange(-most, most + 1, 2.5)
    cost = 0.02 * (turns[:, None] - turns[None]) ** 2 / 25
    rows = []
    for k, ((x, y), heading) in enumerate(zip(way, headings)):
        at = facing[k, :, int(y // CELL) % facing.shape[2], int(x // CELL) % facing.shape[3]]
        value = np.interp((heading + turns) % 360, np.arange(HEADINGS + 1) * 360 / HEADINGS, np.append(at, at[0]))
        rows.append(value - (20 if tilts[k] > 60 else 0.1) * (turns / max(most, 1)) ** 2)
    best, came = rows[0], []
    for row in rows[1:]:
        reach = best[None] - cost
        came.append(reach.argmax(1))
        best = reach.max(1) + row
    path = [int(best.argmax())]
    for c in reversed(came): path.append(int(c[path[-1]]))
    return turns[path[::-1]]


def fly(value, steps, turns, start=None, heading=None, end=None):
    """The best way with at most so many degrees of turning before every look: (x, y) in cells, not wrapped at the edges, and headings."""
    looks, _, high, wide = value.shape
    best = value[0].copy()
    if start is not None:
        dy, dx = offsets((high, wide))
        off = np.hypot((dx - start[0] + wide * CELL / 2) % (wide * CELL) - wide * CELL / 2, (dy - start[1] + high * CELL / 2) % (high * CELL) - high * CELL / 2)
        best -= 50 * (off > 1.5 * CELL)
    if heading is not None:
        off = np.abs((np.arange(HEADINGS) * 360 / HEADINGS - heading + 180) % 360 - 180)
        best -= 50 * (off > 180 / HEADINGS + 1e-6)[:, None, None]
    came = np.zeros((looks, *best.shape), np.int8)
    ys, xs = np.mgrid[:high, :wide]
    def moved(h, k):  # whole cells; what is lost by rounding comes back at the next look
        a, d0, d1 = 2 * np.pi * h / HEADINGS, steps[:k].sum() / CELL, steps[:k + 1].sum() / CELL
        return round(np.sin(a) * d1) - round(np.sin(a) * d0), -(round(np.cos(a) * d1) - round(np.cos(a) * d0))
    for k in range(1, looks):
        most = round(turns[k] / (360 / HEADINGS))
        new = np.full(best.shape, -np.inf, np.float32)
        for h in range(HEADINGS):
            sx, sy = moved(h, k - 1)
            for change in range(-most, most + 1):
                before = np.roll(best[(h - change) % HEADINGS], (sy, sx), (0, 1)) - 0.05 * (change / max(most, 1)) ** 2
                better = before > new[h]
                new[h][better] = before[better]
                came[k, h][better] = change
        best = new + value[k]
    if end is not None:
        dy, dx = offsets((high, wide))
        off = np.hypot((dx - end[0] + wide * CELL / 2) % (wide * CELL) - wide * CELL / 2, (dy - end[1] + high * CELL / 2) % (high * CELL) - high * CELL / 2)
        best -= 0.05 * off
    h, y, x = np.unravel_index(best.argmax(), best.shape)
    score = float(best[h, y, x])
    way = [(x, y, h)]
    for k in range(looks - 1, 0, -1):
        x0, y0, h0 = way[-1]
        sx, sy = moved(h0, k - 1)
        way.append((x0 - sx, y0 - sy, (h0 - came[k, h0, y0 % high, x0 % wide]) % HEADINGS))
    headings = np.array([h for _, _, h in way[::-1]]) * 2 * np.pi / HEADINGS
    # the same way without the rounding to whole cells, which would shake a slow camera
    legs = steps[:, None] / CELL * np.stack([np.sin(headings[1:]), -np.cos(headings[1:])], 1)
    return np.array(way[-1][:2]) + np.concatenate([np.zeros((1, 2)), legs.cumsum(0)]), np.degrees(headings), score


def smooth(way, width):
    """Rounds the corners of a way; its ends go straight on."""
    if width <= 0: return way
    n = int(3 * width) + 1
    long = np.concatenate([way[0] + (way[1] - way[0]) * np.arange(-n, 0)[:, None], way, way[-1] + (way[-1] - way[-2]) * np.arange(1, n + 1)[:, None]])
    weights = np.exp(-0.5 * (np.arange(-n, n + 1) / width) ** 2)
    return np.stack([np.convolve(long[:, a], weights / weights.sum(), "valid") for a in range(2)], 1)


def written(eyes, heads, args):
    print("--eye " + ":".join(f"{x:.1f},{y:.1f},{h:.3g}" for (x, y), h in zip(eyes, moments(args.height, args.places))),
          "--turn " + ":".join(f"{t:.0f}" for t in heads), f"--tilt {args.tilt}")


def chase(run, size, behind, side, wanted):
    """The way of a camera behind a creature, at 80 moments, and the degrees by which it turns its head to see it."""
    steps = sorted(int(f.stem) for f in (run / "states").glob("*.npz"))
    moments, lives = np.linspace(steps[0], steps[-1], 80), {}
    with open(run / "tracks.csv", encoding="utf-8") as file:
        for row in csv.DictReader(file): lives.setdefault(int(row["id"]), []).append((int(row["step"]), float(row["x"]), float(row["y"])))
    ways = {}
    for number, life in lives.items():
        life = np.array(life)
        if life[0, 0] > steps[0] or life[-1, 0] < steps[-1] - 20: continue  # seen only for a part of the time
        ways[number] = smooth(np.stack([np.interp(moments, life[:, 0], np.unwrap(life[:, k + 1], period=size[k])) for k in (0, 1)], 1), 5)
    if not ways: raise SystemExit("no creature is there all the time")
    if wanted is not None and wanted not in ways: raise SystemExit(f"creature {wanted} is not there all the time, only {', '.join(map(str, ways))}")
    number = wanted if wanted is not None else max(ways, key=lambda n: np.hypot(*(ways[n][-1] - ways[n][0])))
    way = ways[number]
    pace = np.hypot(*np.diff(way, axis=0).T).mean()
    late = min(round(behind / pace), len(way) - 1)
    ahead = (way[4] - way[0]) / np.hypot(*(way[4] - way[0]))
    eyes = np.concatenate([way[0] - ahead * pace * np.arange(late, 0, -1)[:, None], way])[:len(way)]  # it came straight on before
    flown = np.unwrap(np.arctan2(np.gradient(eyes[:, 0]), -np.gradient(eyes[:, 1])))
    eyes = eyes + side * np.stack([np.cos(flown), np.sin(flown)], 1)
    print(f"behind creature {number}, others: {', '.join(str(n) for n in ways if n != number)}", file=sys.stderr)
    return eyes, way


def heads(eyes, targets, places):
    """Eyes at evenly spaced moments, and the degrees between the direction in which --eye looks by itself and the target."""
    at = lambda values, k: np.stack([np.interp(k, range(len(values)), values[:, a]) for a in (0, 1)], -1)
    last = len(eyes) - 1
    k, half = np.linspace(0, last, places), last / (places - 1) / 2
    angle = lambda v: np.degrees(np.arctan2(v[:, 0], -v[:, 1]))
    flown = angle(at(eyes, np.minimum(k + half, last)) - at(eyes, np.maximum(k - half, 0)))
    return at(eyes, k), (angle(at(targets, k) - at(eyes, k)) - flown + 180) % 360 - 180


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("run", type=Path)
    for name, default in dict(speed=None, height="6", tilt="4", head=35, sight=60, room=7, clear=14, turn=15, start=None, heading=None, end=None, looks=28, places=20).items():
        parser.add_argument("--" + name, default=default, type=type(default) if isinstance(default, int) else str)
    parser.add_argument("--chase", type=float)
    parser.add_argument("--side", type=float, default=0)
    parser.add_argument("--creature", type=int)
    args = parser.parse_args()
    if (args.speed is None) == (args.chase is None): parser.error("needs either --speed or --chase")
    if args.chase is not None:
        size = json.loads((args.run / "recipe.json").read_text(encoding="utf-8"))["world"]["size"]
        eyes, head = heads(*chase(args.run, size, args.chase, args.side, args.creature), args.places)
        written(eyes, head, args)
        return
    place = lambda text: None if text is None else tuple(float(v) for v in text.split(","))
    layers, size = matter(args.run, args.looks)
    heights, tilts, pace = moments(args.height, args.looks), moments(args.tilt, args.looks), moments(args.speed, args.looks - 1)
    steps = pace / (args.looks - 1)  # an even speed of V covers V units
    passing, facing = worth(layers, heights, tilts, args.room, args.clear, args.sight)
    turns = np.where(tilts > 65, 0, args.turn)  # seen from straight above, the whole picture would turn
    way, headings, score = fly(passing, steps, turns, place(args.start), None if args.heading is None else float(args.heading), place(args.end))
    way = smooth((way + 0.5) * CELL, 1.2)
    head = looks_at(facing, way, headings, args.head, tilts)
    head = smooth(np.stack([head, head], 1), 1.5)[:, 0]
    way -= np.floor(way[0] / size) * size
    closest, met = [], []  # what the camera comes close to, and how much it sees
    for k, (x, y) in enumerate(way):
        dy, dx = offsets(layers.shape[1:])
        there = np.roll(layers[k] > 0.06, (-int(y // CELL), -int(x // CELL)), (0, 1))
        closest.append(float(np.hypot(dx, dy)[there].min()) if there.any() else np.inf)
        met.append(facing[k, round((headings[k] + head[k]) / 360 * HEADINGS) % HEADINGS, int(y // CELL) % passing.shape[2], int(x // CELL) % passing.shape[3]])
    at = lambda values: np.interp(np.linspace(0, args.looks - 1, args.places), range(args.looks), values)
    written(np.stack([at(way[:, 0]), at(way[:, 1])], 1), at(head), args)
    print(f"score {score / args.looks:.2f}\nnearest {' '.join(f'{c:3.0f}' for c in closest)}\nsees %  {' '.join(f'{100 * m:3.0f}' for m in met)}", file=sys.stderr)


if __name__ == "__main__": main()
