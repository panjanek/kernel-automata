"""Study 6: shares of the species over time, and how fast matter changes hands.

    python species_time.py [time]     Results: KA_OUT/species/shares-*.csv
"""
import sys
import numpy as np
from lab import OUT, ka, load, save, table, write_table
from species import RECIPE, variants


def kinds(path, species):
    """The species of every cell and its matter, from a saved state."""
    state = np.load(path)["state"].astype(float)
    tags = [v["tag"] for v in species.values()]
    return np.abs(state[1][..., None] - tags).argmin(-1), state[0]


def turnover(folder, recipe):
    """Share of all matter that lies in cells which change their species, per unit of time."""
    states = sorted((folder / "states").glob("*.npz"))
    changed = []
    for a, b in zip(states, states[1:]):
        if int(b.stem) - int(a.stem) == 1:
            (kind, _), (new, mass) = kinds(a, recipe["species"]), kinds(b, recipe["species"])
            changed.append(mass[kind != new].sum() / mass.sum())
    return np.mean(changed) / recipe["world"]["dt"]


def main(time=600):
    base = load(RECIPE)
    base["world"]["size"], base["init"]["count"] = [256, 256], 60
    for r in variants(base):
        name = r["name"].replace(" ", "-").replace(",", "")
        steps, folder = round(time / r["world"]["dt"]), OUT / "species" / "time" / name
        file = save(r, folder / "given.json")
        ka("run", file, "--steps", steps, "--metrics-every", steps // 100, "--track-every", 0, "--states-every", steps - 1, "--out", folder / "run", "--force")
        rows = [{"time": round(row["step"] * r["world"]["dt"], 3), **{s: round(row[f"mass_{s}"] / row["mass"], 4) for s in r["species"]}} for row in table(folder / "run" / "metrics.csv")]
        write_table(OUT / "species" / f"shares-{name}.csv", rows)
        print(f"{name:24}", {s: rows[-1][s] for s in r["species"]}, f"changing hands per unit of time: {turnover(folder / 'run', r):.3f}", flush=True)


if __name__ == "__main__":
    main(*map(int, sys.argv[1:]))
