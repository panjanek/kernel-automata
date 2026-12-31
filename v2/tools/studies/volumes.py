"""Study 7: shapes that only exist in three dimensions. Drawing them, and measuring what becomes of them.

Used by shells.py and knots.py. Everything happens in the middle of a cubic world, so nothing here looks across its edges.
Needs NumPy.
"""
import base64, zlib
from lab import *
import numpy as np


# --- drawing ---------------------------------------------------------------------------------------------------------

def distance_to(points, size, reach=24):
    """The distance from every cell to a closed curve through these points (rows of x, y, z around the middle), up to reach."""
    best = np.full((size, size, size), np.float32(reach) ** 2)
    for a, b in zip(points + (size - 1) / 2, np.roll(points, -1, 0) + (size - 1) / 2):
        low = np.maximum(np.floor(np.minimum(a, b) - reach), 0).astype(int)
        high = np.minimum(np.ceil(np.maximum(a, b) + reach) + 1, size).astype(int)
        x, y, z = (np.arange(l, h, dtype=np.float32) for l, h in zip(low, high))
        dx, dy, dz = x[None, None, :] - np.float32(a[0]), y[None, :, None] - np.float32(a[1]), z[:, None, None] - np.float32(a[2])
        way = (b - a).astype(np.float32)
        t = np.clip((dx * way[0] + dy * way[1] + dz * way[2]) / max(way @ way, 1e-9), 0, 1)
        box = best[low[2]:high[2], low[1]:high[1], low[0]:high[0]]
        np.minimum(box, (dx - t * way[0]) ** 2 + (dy - t * way[1]) ** 2 + (dz - t * way[2]) ** 2, out=box)
    return np.sqrt(best)


def ring(radius, n=48, center=(0, 0, 0), normal="z"):
    t = np.linspace(0, 2 * np.pi, n, endpoint=False)
    flat = {"z": (np.cos(t), np.sin(t), 0 * t), "y": (np.cos(t), 0 * t, np.sin(t)), "x": (0 * t, np.cos(t), np.sin(t))}[normal]
    return radius * np.stack(flat, 1) + np.array(center)


def torus_knot(p, q, radius, width, n=160):
    """Winds p times around the axis and q times around the ring; (2, 3) is the trefoil."""
    t = np.linspace(0, 2 * np.pi, n, endpoint=False)
    r = radius + width * np.cos(q * t)
    return np.stack([r * np.cos(p * t), r * np.sin(p * t), width * np.sin(q * t)], 1)


def pack3(values, scale=1):
    """A patch for a recipe from channels x depth x height x width, without the empty rim."""
    used = np.argwhere(values.max(0) > 0)
    low, high = used.min(0), used.max(0) + 1
    cut = values[:, low[0]:high[0], low[1]:high[1], low[2]:high[2]]
    packer = zlib.compressobj(9, zlib.DEFLATED, -15)
    data = packer.compress((np.clip(cut, 0, 1) * 255 + 0.5).astype(np.uint8).tobytes()) + packer.flush()
    return {"size": list(cut.shape[:0:-1]), "scale": scale, "data": base64.b64encode(data).decode()}


def values3(creature):
    patch, n = creature["init"]["patch"], len(creature["channels"])
    raw = zlib.decompress(base64.b64decode(patch["data"]), -15)
    return np.frombuffer(raw, np.uint8).reshape(n, *patch["size"][::-1]) / 255


def start_with(recipe, values, size, noise=0.0, seed=1, name=None):
    """The recipe with these values in the middle of an empty world."""
    r = copy.deepcopy(recipe)
    r["world"]["size"] = [size] * 3
    r["init"] = {"type": "creature", "seed": seed, "noise": noise, "patch": pack3(values), "places": [{"x": size // 2, "y": size // 2, "z": size // 2}]}
    r["name"] = name or r["name"]
    return r


# --- measuring -------------------------------------------------------------------------------------------------------

def state_of(run, last=True):
    files = sorted((Path(run) / "states").glob("*.npz"))
    read = lambda f: np.load(f)["state"].astype(np.float32)
    return read(files[-1]) if last else [(int(f.stem), read(f)) for f in files]


def grow(cells, corners=False):
    """The cells and their neighbours."""
    out = cells.copy()
    for axis in range(3):
        base = out if corners else cells
        out = out | np.roll(base, 1, axis) | np.roll(base, -1, axis)
    return out


def filled(solid):
    """With all cavities, that is everything the outside does not reach. Shapes must not touch the edges."""
    empty = np.pad(~solid, 1, constant_values=True)
    outside = np.zeros_like(empty)
    outside[0] = True
    while True:
        more = grow(outside) & empty
        if more.sum() == outside.sum():
            return ~outside[1:-1, 1:-1, 1:-1]
        outside = more


def parts(cells, smallest=1):
    """Connected bodies, the largest first, each as an array of positions (z, y, x)."""
    left = {tuple(c) for c in np.argwhere(cells)}
    found = []
    steps = [(a, b, c) for a in (-1, 0, 1) for b in (-1, 0, 1) for c in (-1, 0, 1) if (a, b, c) != (0, 0, 0)]
    while left:
        todo = [left.pop()]
        body = []
        while todo:
            z, y, x = todo.pop()
            body.append((z, y, x))
            for a, b, c in steps:
                n = (z + a, y + b, x + c)
                if n in left:
                    left.remove(n)
                    todo.append(n)
        if len(body) >= smallest:
            found.append(np.array(body))
    return sorted(found, key=len, reverse=True)


def loops(body, shape, step=2):
    """
    The middle line of a body that is a closed tube, as points in order, or None when it is anything else. Walks through the
    body from one end; where the front of the walk is in two pieces, these are the two arms of the ring.
    """
    solid = np.zeros(shape, bool)
    solid[tuple(body.T)] = True
    front = np.zeros(shape, bool)
    front[tuple(body[np.argmin(body[:, 2])])] = True
    done, layers = front.copy(), []
    while front.any():
        layer = front
        for _ in range(step - 1):
            layer = grow(layer | done, True) & solid & ~(done & ~layer)
        done |= layer
        layers.append(parts(layer))
        front = grow(done, True) & solid & ~done
    nodes = [(i, p) for i, l in enumerate(layers) for p in l]
    links = {n: set() for n in range(len(nodes))}
    sets = [{tuple(c) for c in p} for _, p in nodes]
    for a in range(len(nodes)):
        reach = None
        for b in range(a + 1, len(nodes)):
            if nodes[b][0] != nodes[a][0] + 1:
                continue
            if reach is None:
                box = np.zeros(shape, bool)
                box[tuple(nodes[a][1].T)] = True
                reach = grow(box, True)
            if reach[tuple(nodes[b][1].T)].any():
                links[a].add(b)
                links[b].add(a)
    while ends := [n for n in links if len(links[n]) == 1]:  # side branches
        for n in ends:
            for m in links.pop(n):
                if m in links:
                    links[m].discard(n)
    links = {n: l for n, l in links.items() if l}
    if len(links) < 4 or any(len(l) != 2 for l in links.values()):
        return None
    order, before = [next(iter(links))], None
    while True:
        following = [n for n in links[order[-1]] if n != before]
        before = order[-1]
        if following[0] == order[0] or len(order) > len(links):
            break
        order.append(following[0])
    line = np.array([nodes[n][1].mean(0)[::-1] for n in order])  # x, y, z
    for _ in range(3):
        line = (np.roll(line, 1, 0) + 2 * line + np.roll(line, -1, 0)) / 4
    return line


def length(line):
    return float(np.linalg.norm(line - np.roll(line, -1, 0), axis=1).sum())


def crossings(p, q, same):
    """Where two closed lines cross when seen from a slanting direction: places along p and q, sign, and whether p is above."""
    turn = np.linalg.qr(np.array([[0.36, 0.48, 0.8], [0.61, -0.79, 0.11], [0.7, 0.2, -0.5]]))[0]
    p, q = p @ turn, q @ turn
    found = []
    for i in range(len(p)):
        a, u = p[i], p[(i + 1) % len(p)] - p[i]
        for j in range(i + 2 if same else 0, len(q)):
            if same and (j + 1) % len(q) == i:
                continue
            b, v = q[j], q[(j + 1) % len(q)] - q[j]
            down = u[0] * v[1] - u[1] * v[0]
            if abs(down) < 1e-12:
                continue
            s = ((b[0] - a[0]) * v[1] - (b[1] - a[1]) * v[0]) / down
            t = ((b[0] - a[0]) * u[1] - (b[1] - a[1]) * u[0]) / down
            if 0 <= s < 1 and 0 <= t < 1:
                above = a[2] + s * u[2] > b[2] + t * v[2]
                found.append((i + s, j + t, (1 if down > 0 else -1) * (1 if above else -1), above))
    return found


def linking(p, q):
    """How often two closed lines are linked: 0 when they can be pulled apart, for simple links."""
    return abs(round(sum(c[2] for c in crossings(p, q, False)) / 2))


def determinant(line):
    """An invariant of knots: 1 for a plain ring, 3 for a trefoil, 5 for a figure eight."""
    found = crossings(line, line, True)
    if len(found) < 3:
        return 1
    unders = sorted((j if above else i, i if above else j) for i, j, _, above in found)  # place below, place above
    n = len(unders)
    below = np.array([u[0] for u in unders])
    arc = lambda place: int(np.searchsorted(below, place)) % n  # arcs end where the line goes below
    m = np.zeros((n, n))
    for k, (under, over) in enumerate(unders):
        m[k, arc(over)] += 2
        m[k, k] -= 1
        m[k, (k + 1) % n] -= 1
    return round(abs(np.linalg.det(m[1:, 1:])))


def describe(state, threshold=0.1, smallest=60):
    """Bodies of a state; for closed tubes also their length and knot, for pairs of them how often they are linked."""
    solid = state.sum(0) > threshold
    if not solid.any():
        return {"bodies": 0, "volume": 0, "rings": 0, "lengths": [], "knots": [], "links": []}
    places = np.argwhere(solid)
    solid = filled(np.pad(solid[tuple(slice(l, h + 1) for l, h in zip(places.min(0), places.max(0)))], 2))
    bodies = parts(solid, smallest)
    lines = [loops(b, solid.shape) for b in bodies[:8]]
    rings = [l for l in lines if l is not None]
    return {
        "bodies": len(bodies), "volume": int(solid.sum()), "rings": len(rings), "lengths": [round(length(l)) for l in rings],
        "knots": [determinant(l) for l in rings], "links": [linking(a, b) for i, a in enumerate(rings) for b in rings[i + 1:]],
    }


if __name__ == "__main__":  # does the measuring work?
    def tube(points, size=96, radius=5):
        return (distance_to(points, size) < radius)[None].astype(np.float32)
    trefoil = describe(tube(torus_knot(2, 3, 24, 11)))
    hopf = describe(np.maximum(tube(ring(20, center=(-10, 0, 0))), tube(ring(20, center=(10, 0, 0), normal="y"))))
    apart = describe(np.maximum(tube(ring(16, center=(-24, 0, 0)), 112), tube(ring(16, center=(24, 0, 0), normal="y"), 112)))
    plain, five = describe(tube(ring(24))), describe(tube(torus_knot(2, 5, 27, 11, 240), 112, 4))
    for name, d in (("ring", plain), ("trefoil", trefoil), ("5_1 knot", five), ("Hopf link", hopf), ("two rings apart", apart)):
        print(f"{name:16}", d)
    assert (plain["knots"], trefoil["knots"], five["knots"], hopf["links"], apart["links"]) == ([1], [3], [5], [1], [0])
