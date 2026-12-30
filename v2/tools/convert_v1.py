"""Converts v1 pattern files to v2 recipes, as starting points for search.

    python convert_v1.py <v1 patterns folder> <output folder>

Kernels and growth functions are carried over exactly, starting states are chosen per pattern so that it lives.
Patterns that relied on v1's update order behave differently. Files with identical physics are written once.
"""
import json
import math
import sys
from pathlib import Path


def num(x):
    return float(f"{x:.6g}")


def with_defaults(old):
    """Older files lack some fields; v1 reads those as zero, slopes as one."""
    for channel in old["channels"]:
        for field in ("mu2", "sigma2", "weight2", "decay"):
            channel.setdefault(field, 0)
        for kernel in channel["kernels"]:
            for r in kernel["rings"]:
                for field, value in (("maxR", 0), ("center", 0), ("width", 0), ("weight", 0), ("innerSlope", 1), ("outerSlope", 1)):
                    r.setdefault(field, value)
    return old


def ring(r):
    out = {"r": num(r["center"]), "width": num(r["width"]), "weight": num(r["weight"])}
    for old, new in (("innerSlope", "innerSlope"), ("outerSlope", "outerSlope")):
        if r[old] not in (0, 1):  # v1 treats 0 as "unset"
            out[new] = num(r[old])
    out["cutoff"] = num(r["maxR"])
    return out


def patches(seed=1, count=12):
    return {"type": "patches", "seed": seed, "count": count, "radius": [14, 40]}


def noise_disc(old):
    """One wide disc of fine noise, much like v1's own start."""
    specs = [c["initialization"] for c in old["channels"]]
    radius = num(max(s["noiseRadius"] for s in specs) * old["size"])
    levels = [num(s["density"]) for s in specs]
    return {"type": "patches", "seed": 1, "count": 1, "radius": [radius, radius],
            "density": [min(levels), max(levels)], "grain": [1, 1]}


def solid_discs(old):
    """v1's filled disc in the middle of each channel, without the noise around it."""
    middle = old["size"] / 2
    return {"type": "spots", "spots": [
        {"x": middle, "y": middle, "radius": num(c["initialization"]["blobRadius"] * old["size"]), "values": {name: 1}}
        for name, c in zip("abc", old["channels"]) if c["initialization"]["blobRadius"] > 0]}


# Random patches suit most patterns. These die from them and were found to live from another start.
NOISE_DISC = {"caterpillars", "ch2-multiorbs1", "ch3-equal", "net", "orb-2", "orbs", "orbs-ch2", "tapes3", "worms-2", "worms-bugs"}
SOLID_DISCS = {"cell", "cell2", "competing2"}
OTHER_PATCHES = {"borg": patches(seed=3), "double-orb2": patches(seed=2, count=30)}
NO_LIVING_START = {"2color-orbs", "double-orb", "grow"}


def start(name, old):
    if name in NOISE_DISC:
        return noise_disc(old)
    if name in SOLID_DISCS:
        return solid_discs(old)
    return OTHER_PATCHES.get(name, patches())


def convert(name, old):
    channels = "abc"[: len(old["channels"])]
    n = len(channels)
    kernels, potentials, params, growth = {}, {}, {}, {}

    for s, source in enumerate(old["channels"]):
        for j, kernel in enumerate(source["kernels"]):
            rings = [ring(r) for r in kernel["rings"] if r["weight"] and r["width"] and r["maxR"]]
            if not rings or not kernel["weight"]:
                continue
            target = channels[(s - j) % n]  # v1: kernel j of channel s acts on channel s - j
            key = f"{target}_from_{channels[s]}"
            kernels[key] = {"rings": rings}
            potentials.setdefault(f"u_{target}", []).append(
                {"kernel": key, "from": channels[s], "weight": num(kernel["weight"])})

    for c, spec in zip(channels, old["channels"]):
        u = f"u_{c}" if f"u_{c}" in potentials else "0"
        params[f"mu_{c}"] = num(spec["mu"])
        params[f"sigma_{c}"] = num(spec["sigma"] / math.sqrt(2))  # v1: exp(-x^2), v2: exp(-x^2 / 2)
        formula = f"bump({u}, mu_{c}, sigma_{c})"
        if min(spec["mu2"], spec["sigma2"], spec["weight2"]) > 0.0001:
            params[f"mu2_{c}"] = num(spec["mu2"])
            params[f"sigma2_{c}"] = num(spec["sigma2"] / math.sqrt(2))
            params[f"peak2_{c}"] = num(spec["weight2"])
            formula = f"({formula} + peak2_{c}*bump({u}, mu2_{c}, sigma2_{c})) / (1 + peak2_{c})"
        if spec["decay"]:
            params[f"decay_{c}"] = num(spec["decay"])
            formula += f" - decay_{c}*{c}"
        growth[c] = formula

    notes = {"notes": "Dies in v2 from every start tried; kept as a parent for mutations."} if name in NO_LIVING_START else {}
    return {
        "schema": 1, "name": name, **notes, "world": {"size": [old["size"]] * 2, "dt": num(old["dt"])},
        "channels": list(channels), "kernels": kernels, "potentials": {k: potentials[k] for k in sorted(potentials)},
        "params": params, "growth": growth,
        "init": start(name, old),
    }


def main():
    source, target = Path(sys.argv[1]), Path(sys.argv[2])
    target.mkdir(parents=True, exist_ok=True)
    seen, written = {}, 0
    for file in sorted(source.glob("*.json")):
        recipe = convert(file.stem, with_defaults(json.loads(file.read_text(encoding="utf-8-sig"))))
        physics = json.dumps({k: v for k, v in recipe.items() if k not in ("name", "notes", "init")}, sort_keys=True)
        if physics in seen:
            print(f"{file.stem}: same as {seen[physics]}, skipped")
            continue
        seen[physics] = file.stem
        (target / file.name).write_text(json.dumps(recipe, indent=2) + "\n", encoding="utf-8")
        written += 1
    print(f"{written} recipes written to {target}")


if __name__ == "__main__":
    main()
