"""Plays saved creatures on the CPU, independently of ka and of any GPU.

    python replay.py creature.json [more.json ...] [--time 100] [--processes 2]

Checks that a creature file can be understood and replayed from its description alone. Needs only NumPy. Supports what
"ka search" writes: rings, angular and skewed kernels, and growth formulas made of bump, cross, dot, length and arithmetic.
"""
import argparse, base64, json, re, zlib
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np


def kernel_components(spec, size):
    """Weight of the matter at every offset; two components (x and y) for angular kernels."""
    axis = (np.arange(size) + size // 2) % size - size // 2
    dy, dx = np.meshgrid(axis, axis, indexing="ij")
    r = np.hypot(dx, dy)
    total = np.zeros((size, size))
    for ring in spec["rings"]:
        inner, outer = ring.get("innerSlope", 1), ring.get("outerSlope", 1)
        cutoff = ring.get("cutoff") or ring["r"] + 4 * ring["width"] / np.sqrt(outer)
        z = (r - ring["r"]) / ring["width"]
        shape = np.where(r <= cutoff, np.exp(-0.5 * z * z * np.where(z < 0, inner, outer)), 0)
        total += shape / shape.sum() * ring.get("weight", 1)
    towards = np.arctan2(-dy, -dx)  # from a cell to the matter it looks at
    if spec.get("angular"):
        total[0, 0] = 0
        return [total * np.cos(spec["angular"] * towards), total * np.sin(spec["angular"] * towards)]
    if spec.get("skew"):
        total *= np.where(r > 0, 1 + spec["skew"]["amount"] * np.cos(towards - np.radians(spec["skew"]["angle"])), 1)
    return [total]


def formula(text, known):
    """Shared files must not be able to run code, so only arithmetic with known names is let through."""
    tokens = re.compile(r"\s*(?:(?P<name>[A-Za-z_]\w*)|\d+\.?\d*(?:[eE][+-]?\d+)?(?![\w.])|[-+*/^(),])\s*")
    at = 0
    while at < len(text):
        token = tokens.match(text, at)
        if not token or token["name"] and token["name"] not in known:
            raise SystemExit(f"cannot use the growth formula '{text}' (at '{text[at:at + 12]}')")
        at = token.end()
    return compile(text.replace("^", "**"), "growth", "eval")


def start(recipe, size):
    patch, channels = recipe["init"]["patch"], len(recipe["channels"])
    w, h = patch["size"]
    values = np.frombuffer(zlib.decompress(base64.b64decode(patch["data"]), -15), np.uint8).reshape(channels, h, w) / 255
    state = np.zeros((channels, size, size), np.float32)
    top, left = size // 2 - h // 2, size // 2 - w // 2
    state[:, top:top + h, left:left + w] = values
    return state


def play(path, time):
    recipe = json.loads(Path(path).read_text(encoding="utf-8"))
    size, dt, names = recipe["world"]["size"][0], recipe["world"]["dt"], recipe["channels"]
    spectra = {}  # potential -> component -> channel -> spectrum
    for name, terms in recipe["potentials"].items():
        for term in terms:
            for c, component in enumerate(kernel_components(recipe["kernels"][term["kernel"]], size)):
                into = spectra.setdefault(name, {}).setdefault(c, {})
                into[term["from"]] = into.get(term["from"], 0) + np.fft.rfft2(component * term.get("weight", 1)).astype(np.complex64)
    functions = {
        "bump": lambda x, mu, sigma: 2 * np.exp(-((x - mu) ** 2) / (2 * sigma * sigma)) - 1,
        "cross": lambda v, w: v[0] * w[1] - v[1] * w[0], "dot": lambda v, w: v[0] * w[0] + v[1] * w[1],
        "length": lambda v: np.hypot(*v), "__builtins__": {},
    }
    known = {*functions, *names, *recipe["potentials"], *recipe.get("params", {})} - {"__builtins__"}
    growth = [formula(recipe["growth"][n], known) for n in names]
    state = start(recipe, size)
    area = lambda: int((state.sum(0) > 0.1).sum())
    areas, centers = [area()], []
    for step in range(1, round(time / dt) + 1):
        seen = {n: np.fft.rfft2(state[c]) for c, n in enumerate(names)}
        values = {**functions, **recipe.get("params", {}), **dict(zip(names, state))}
        for name, components in spectra.items():
            parts = [np.fft.irfft2(sum(k * seen[n] for n, k in components[c].items()), (size, size)) for c in sorted(components)]
            values[name] = parts if len(parts) > 1 else parts[0]
        before = state
        state = np.stack([np.clip(state[c] + dt * eval(growth[c], values), 0, 1) for c in range(len(names))]).astype(np.float32)
        if step % round(1 / dt) == 0:
            areas.append(area())
            mass = state.sum(0) ** 2  # position on a ring: the angle of the mean
            wave = np.exp(2j * np.pi * np.arange(size) / size)
            centers.append([np.angle((mass.sum(axis) * wave).sum()) * size / (2 * np.pi) for axis in (0, 1)])
    moves = np.diff(np.array(centers), axis=0)
    moves -= size * np.round(moves / size)
    speed = float(np.median(np.hypot(*moves[len(moves) // 2:].T)))
    activity = float(np.abs(state - before).sum() / dt / max(state.sum(), 1e-9))
    return Path(path).stem, areas[0], areas[len(areas) // 2], areas[-1], round(speed, 3), round(activity, 3)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("files", nargs="+")
    parser.add_argument("--time", type=float, default=100, help="units of time (default 100)")
    parser.add_argument("--processes", type=int, default=2)
    args = parser.parse_args()
    print(f"{'creature':24}{'area':>8}{'half way':>10}{'end':>8}{'speed':>8}{'activity':>10}")
    alive = 0
    with ProcessPoolExecutor(args.processes) as pool:
        for name, *values in pool.map(play, args.files, [args.time] * len(args.files)):
            alive += values[2] > 0
            print(f"{name:24}{values[0]:8}{values[1]:10}{values[2]:8}{values[3]:8}{values[4]:10}{'' if values[2] else '  died'}")
    print(f"{alive} of {len(args.files)} alive after {args.time:g} units of time")
