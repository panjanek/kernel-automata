"""Study 6: a harder test for saved creatures than the one in ka search: other disturbances and five times as long.

    python alone.py creature.json-or-folder [time] [seeds]     Results: KA_OUT/alone.csv
"""
import sys
from pathlib import Path
from lab import OUT, load, sweep, write_table


def main(source, time=1000, seeds=8):
    rows, source = [], Path(source)
    for file in sorted(source.glob("*.json")) if source.is_dir() else [source]:
        recipe = load(file)
        steps = round(int(time) / recipe["world"]["dt"])
        worlds = sweep(file, OUT / "alone" / file.stem, ("init.seed", range(101, 101 + int(seeds))), None, steps, "--set", "init.noise=0.3")
        row = {"creature": file.stem, "outcomes": " ".join(sorted({w["outcome"] for w in worlds})), "single": sum(w["blobs"] == 1 for w in worlds),
               "most": int(max(w["blobs"] for w in worlds)), **{f"{end}_{k}": round(f(w[k] for w in worlds), 4) for k in ("area", "speed", "turning", "activity") for end, f in (("min", min), ("max", max))}}
        row["with_all_species"] = sum(all(w[f"mass_{s}"] > 0 for s in recipe["species"]) for w in worlds) if "species" in recipe else ""
        rows.append(row)
        print(rows[-1], flush=True)
    write_table(OUT / "alone.csv", rows)


if __name__ == "__main__":
    main(*sys.argv[1:])
