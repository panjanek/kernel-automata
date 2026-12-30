"""Study 3a: creatures that sense where they have been.

    python trail.py creature.json [more ...]

Adds a channel that follows the body slowly, trail' = (body - trail) / tau, and lets every channel sense it through a
small disc: strength s adds s * sigma * (trail nearby) to what the channel sees, so negative s repels. Measures what each
creature does for 6 values of tau and 8 of s. Writes trail.csv.
"""
import statistics as st
import sys
from lab import *

out = OUT / "trail"
TAU, STRENGTH = [1, 3, 10, 30, 100, 300], [-10, -3, -1, -0.3, 0, 0.3, 1, 3, 10]


def with_trail(creature, tau=30.0, strength=0.0, size=None, width=0.3, source=None):
    """source: channels that leave the trail (default all). size: body length, needed for recipes that start from noise."""
    r, names = copy.deepcopy(creature), creature["channels"]
    size = size or length_and_mix(creature)[0]
    r["channels"] = [*names, "trail"]
    r["kernels"]["nearby"] = {"rings": [{"r": 0, "width": round(max(1, width * size), 3)}]}
    r["potentials"]["past"] = [{"kernel": "nearby", "from": "trail"}]
    for name in names:
        new, count = re.subn(r"\bbump\(([^,]+),\s*(\w+)\s*,\s*(\w+)\s*\)", r"bump(\1 + strength*\3*past, \2, \3)", r["growth"][name])
        if not count:
            raise ValueError(f"cannot add a trail to '{r['growth'][name]}'")
        r["growth"][name] = new
    r["growth"]["trail"] = f"(min(1, {' + '.join(source or names)}) - trail) / tau"
    r["params"] |= {"tau": tau, "strength": strength}
    if "patch" in r["init"]:
        import numpy as np
        v = patch_values(creature)
        r["init"]["patch"] = pack(np.concatenate([v, 0 * v[:1]]), r["init"]["patch"].get("scale", 1))
    return r


def study(path):
    creature = load(path)
    r = with_trail(creature)
    r["init"]["noise"] = 0.2
    file = save(r, out / "recipes" / f"{creature['name']}.json")
    rows = sweep(file, out / creature["name"], ("params.tau", TAU), ("params.strength", STRENGTH), round(300 / r["world"]["dt"]), "--watch", ",".join(creature["channels"]))
    normal = [x for x in rows if x["params.strength"] == 0]
    base = {k: st.median(x[k] for x in normal) for k in ("speed", "drift", "turning", "creatures", "divisions")}
    return [{"creature": creature["name"], "tau": x["params.tau"], "strength": x["params.strength"], **{k: x[k] for k in ("outcome", "behaviour", "creatures", "divisions", "speed", "drift", "turning")},
             **{f"normal_{k}": round(v, 3) for k, v in base.items()}} for x in rows]


if __name__ == "__main__":
    rows = [r for rows in parallel(study, sys.argv[1:], 2) for r in rows]
    write_table(out / "trail.csv", rows)
    for name in dict.fromkeys(r["creature"] for r in rows):
        mine = [r for r in rows if r["creature"] == name]
        b = mine[0]
        print(f"\n{name}: speed {b['normal_speed']}, turning {b['normal_turning']}, creatures {b['normal_creatures']:.0f}   (rows tau, columns strength; speed/turning, x dead, nn* many)")
        print("       " + "".join(f"{s:>12}" for s in STRENGTH))
        for tau in TAU:
            print(f"{tau:6} " + "".join(f"{'x' if r['outcome'] != 'active' else ('%.0f* ' % r['creatures'] if r['creatures'] > 1 else '') + '%.1f/%.0f' % (r['speed'], r['turning']):>12}" for r in mine if r["tau"] == tau))
