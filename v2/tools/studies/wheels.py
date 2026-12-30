"""Study 6: do the species inside one creature run around in a circle, and which way?

    python wheels.py creature.json [seeds] [time]     Results: KA_OUT/wheels/<name>.csv
"""
import sys
from pathlib import Path
import numpy as np
from lab import OUT, ka, load, write_table
from species_time import kinds


def turning(folder, recipe, every):
    """Degrees per unit of time by which the colours run around the middle of the creature, and how steadily; + is clockwise.
    Also: how often the direction fits the order of the colours, and how often that order changes."""
    names, angles = list(recipe["species"]), []
    for path in sorted((folder / "states").glob("*.npz")):
        kind, mass = kinds(path, recipe["species"])
        h, w = mass.shape
        y, x = np.mgrid[:h, :w]
        # the creature may cross the edge of the world, so positions are averaged as angles
        def middle(m):
            wave = lambda p, n: np.angle((m * np.exp(2j * np.pi * p / n)).sum()) * n / (2 * np.pi)
            return np.array([wave(x, w), wave(y, h)])
        centre = middle(np.where(mass > 0.1, mass, 0))
        turn = []
        for s in range(len(names)):
            m = np.where((kind == s) & (mass > 0.1), mass, 0)
            d = (middle(m) - centre + [w / 2, h / 2]) % [w, h] - [w / 2, h / 2] if m.sum() > 0 else [np.nan, np.nan]
            turn.append(np.arctan2(d[1], d[0]))
        angles.append(turn)
    steps = np.angle(np.exp(1j * np.diff(np.array(angles), axis=0)))
    speed = float(np.degrees(np.nanmean(steps)) / every)
    # species 1 beats 2, 2 beats 3 and 3 beats 1: if they lie in this order clockwise, each should run clockwise into the next
    angles = np.array(angles)
    order = np.sign(sum(np.sin(angles[:-1, (s + 1) % len(names)] - angles[:-1, s]) for s in range(len(names))))
    known = ~np.isnan(order)
    follows = np.sign(np.nanmean(steps, axis=1))[known] == order[known]
    return speed, float(np.nanmean(np.sign(steps) == np.sign(speed))), float(follows.mean()), int((np.diff(order[known]) != 0).sum())


def main(file, seeds=12, time=100):
    recipe = load(file)
    dt, rows = recipe["world"]["dt"], []
    every = max(1, round(0.5 / dt))
    for seed in range(1, int(seeds) + 1):
        folder = OUT / "wheels" / recipe["name"] / f"{seed}"
        result = ka("run", file, "--seed", seed, "--set", "init.noise=0.3", "--steps", round(int(time) / dt), "--states-every", every, "--out", folder, "--force")
        speed, steady, follows, reversals = turning(folder, recipe, every * dt)
        rows.append({"seed": seed, "turning": round(speed, 2), "steady": round(steady, 3), "as_ordered": round(follows, 3), "reorderings": reversals, "blobs": result["last"]["blobs"], "speed": result["creatures"]["speed"]})
        print(rows[-1], flush=True)
    write_table(OUT / "wheels" / f"{recipe['name']}.csv", rows)


if __name__ == "__main__":
    main(*sys.argv[1:])
