"""Study 1b: do cells rotate inside when they do not travel in circles?

    python rotation.py [creature.json ...]

Follows the content of every creature and finds the angle by which it turns from one unit of time to the next.
Writes rotation.csv: degrees per unit of time, positive is clockwise, for a coupling of -K, 0 and +K.
"""
import statistics as st, sys
import numpy as np
from lab import *

out = OUT / "rotation"
ANGLES, RADII = 180, np.arange(2, 26, 1.0)


def polar(state, x, y):
    """The surroundings of a creature: one row per distance, one column per direction."""
    a = np.arange(ANGLES) * 2 * np.pi / ANGLES
    px, py = x + np.outer(RADII, np.cos(a)), y + np.outer(RADII, np.sin(a))
    n = state.shape[-1]
    ix, iy = np.floor(px).astype(int), np.floor(py).astype(int)
    fx, fy = px - ix, py - iy
    at = lambda i, j: state[:, (iy + j) % n, (ix + i) % n]
    v = (at(0, 0) * (1 - fx) + at(1, 0) * fx) * (1 - fy) + (at(0, 1) * (1 - fx) + at(1, 1) * fx) * fy
    v = v * np.sqrt(RADII)[:, None]
    return np.fft.rfft(v - v.mean(-1, keepdims=True))


def turned(before, after, limit=60):
    """Angle in degrees that fits best, and how well it fits (1 is perfect)."""
    fit = np.fft.irfft((np.conj(before) * after).sum((0, 1)), ANGLES)
    norm = np.sqrt(np.fft.irfft((abs(before) ** 2).sum((0, 1)), ANGLES)[0] * np.fft.irfft((abs(after) ** 2).sum((0, 1)), ANGLES)[0])
    steps = np.arange(-limit * ANGLES // 360, limit * ANGLES // 360 + 1)
    best = steps[np.argmax(fit[steps])]
    return best * 360 / ANGLES, fit[best] / max(norm, 1e-9)


def rotation(recipe, kappa, seeds=(1, 2), time=120):
    angles = []
    for seed in seeds:
        run = out / f"{recipe.stem}-{kappa}-{seed}"
        dt = load(recipe)["world"]["dt"]
        every = round(1 / dt)
        ka("run", recipe, "--set", f"params.kappa={kappa}", "--seed", seed, "--steps", time * every, "--states-every", every, "--out", run, "--force")
        tracks = {}
        for r in table(run / "tracks.csv"):
            tracks.setdefault(int(r["step"]), {})[r["id"]] = (r["x"], r["y"])
        files = {int(f.stem): f for f in (run / "states").glob("*.npz")}
        last = {}
        for step in sorted(tracks):
            if step not in files or step < 30 * every:
                continue
            state = np.load(files[step])["state"].astype(np.float32)
            now = {i: polar(state, *p) for i, p in tracks[step].items()}
            for i in now.keys() & last.keys():
                angle, fit = turned(last[i], now[i])
                if fit > 0.7:
                    angles.append(angle)
            last = now
        for f in files.values():
            f.unlink()
    return (float(np.mean(angles)), float(np.std(angles) / len(angles) ** 0.5), len(angles)) if len(angles) > 20 else (None, None, len(angles))


def study(path):
    creature = load(path)
    recipe, form = chiral(creature)
    recipe["init"]["noise"] = 0.2
    file = save(recipe, out / "recipes" / f"{creature['name']}.json")
    result = {"creature": creature["name"], "form": form}
    for k in (-4, 0, 4):
        result[f"k{k}"], result[f"error{k}"], result[f"looks{k}"] = rotation(file, k)
    return result


if __name__ == "__main__":
    rows = parallel(study, [Path(a) for a in sys.argv[1:]] or sorted((ROOT / "recipes/found").glob("divider*.json")), 3)
    write_table(out / "rotation.csv", rows)
    for r in rows:
        print(f"{r['creature']:18}{r['form']:9}" + "   ".join(f"kappa {k:2}: " + ("too few" if r[f'k{k}'] is None else f"{r[f'k{k}']:6.2f} ± {r[f'error{k}']:.2f} ({r[f'looks{k}']})") for k in (-4, 0, 4)))
