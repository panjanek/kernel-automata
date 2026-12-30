"""Study 2b: do more colours give more creatures when the number of numbers is the same?

    python colours.py from-noise [recipes per group]
    python colours.py added creature.json [more ...]

from-noise: random rules of 36 numbers each, spread over 1, 2, 3 or 4 channels: 3 numbers for every ring (radius, width,
weight) and 3 for every channel (growth centre, growth width, decay). All draw from the same distributions.
added: the rule of a living creature gets 12 more numbers, either four more rings between the channels it has, or one
more channel with three rings: one to itself and one in each direction between it and an old channel. The new channel
starts as a copy of the old one. What the old channels see changes by the same amount in both cases.
"""
import sys
import numpy as np
from lab import *
from cut import potential_of, without_links

NUMBERS = 36


def ring(dice, weight):
    return {"r": round(dice.uniform(2, 18), 3), "width": round(dice.uniform(1.2, 4), 3), "weight": round(weight, 4)}


def side_weights(dice, count, most):
    """Signed weights whose sizes add up to at most `most`, so that a channel with many rings does not see more than one with few."""
    w = dice.uniform(-1, 1, count)
    return w / np.abs(w).sum() * dice.uniform(0, most) if count else w


def from_noise(colours, seed):
    dice = np.random.default_rng([colours, seed])
    names = "abcd"[:colours]
    rings = (NUMBERS - 3 * colours) // 3  # 11, 10, 9 or 8
    r = {"schema": 1, "name": f"c{colours}-{seed:05}", "channels": list(names), "world": {"size": [256, 256], "dt": 0.1},
         "kernels": {}, "potentials": {}, "params": {}, "growth": {}, "init": {"type": "patches", "seed": seed, "count": 5, "radius": [14, 40], "grain": [1, 5]}}
    for i, to in enumerate(names):
        others = names[i + 1:] + names[:i]
        # 1 colour: 11 rings; 2: 3 to itself, 2 to the other; 3: 1 + 1 + 1; 4: 1 to itself, 1 to the next
        sources = {1: to * 11, 2: to * 3 + others * 2, 3: to + others, 4: to + others[:1]}[colours]
        weights = [1, *side_weights(dice, len(sources) - 1, 1.5)]
        for source in dict.fromkeys(sources):
            r["kernels"][f"{to}_from_{source}"] = {"rings": [ring(dice, w) for s, w in zip(sources, weights) if s == source]}
        r["potentials"][f"u_{to}"] = [{"kernel": f"{to}_from_{s}", "from": s} for s in dict.fromkeys(sources)]
        mu = dice.uniform(0.05, 0.35)
        r["params"] |= {f"mu_{to}": round(mu, 5), f"sigma_{to}": round(mu * dice.uniform(0.08, 0.4), 5), f"decay_{to}": round(max(0, dice.uniform(-0.15, 0.15)), 4)}
        r["growth"][to] = f"bump(u_{to}, mu_{to}, sigma_{to}) - decay_{to}*{to}"
    assert sum(len(k["rings"]) for k in r["kernels"].values()) == rings
    return r


def added(creature, how, seed):
    dice = np.random.default_rng([how == "colour", seed])
    r, names = copy.deepcopy(creature), creature["channels"]
    r["name"] = f"{creature['name']}.{how}-{seed:04}"
    amount = dice.uniform(0.05, 0.6)  # total size of what is added to the potentials
    def link(to, source, rings, k):
        r["kernels"][f"added_{k}"] = {"rings": rings}
        r["potentials"].setdefault(potential_of(r, to) if to in names else f"u_{to}", []).append({"kernel": f"added_{k}", "from": source})
    if how == "rings":
        weights = side_weights(dice, 4, 1)
        weights *= amount / np.abs(weights).sum()
        for k, w in enumerate(weights):
            link(dice.choice(names), dice.choice(names), [ring(dice, w)], k)
        return r
    new, old, seen_by = "xyz"[len(names) - 1], dice.choice(names), dice.choice(names)
    v = patch_values(creature)
    r["init"]["patch"] = pack(np.concatenate([v, v[[names.index(old)]]]), r["init"]["patch"].get("scale", 1))
    r["channels"] = [*names, new]
    link(new, new, [ring(dice, dice.uniform(-1, 1))], 0)
    link(new, old, [ring(dice, 1)], 1)
    link(seen_by, new, [ring(dice, amount * dice.choice([-1, 1]))], 2)
    mu = dice.uniform(0.05, 0.35)
    r["params"] |= {"mu_new": round(mu, 5), "sigma_new": round(mu * dice.uniform(0.08, 0.4), 5), "decay_new": round(max(0, dice.uniform(-0.15, 0.15)), 4)}
    r["growth"][new] = f"bump(u_{new}, mu_new, sigma_new) - decay_new*{new}"
    return r


def bare(creature):
    """Without channels that hold next to nothing, so that what is left has as few colours as possible."""
    share = length_and_mix(creature)[1]
    return without_links(creature, set(), [c for c, s in zip(creature["channels"], share) if s > 0.005])


def show(groups, tried, alive, group_of, known=()):
    """How far the recipes of each group got, and how many different creatures they gave."""
    order = ["dead", "frozen", "filled", "no creature", "dies alone", "grows", "freezes", "unstable", "new"]
    rows = []
    for g in groups:
        mine, living = [t for t in tried if group_of(t["from"]) == g], [a for a in alive if group_of(a["from"]) == g]
        kinds = distinct(living, known=known)
        rows.append({"group": g, "recipes": len(mine), **{o: sum(t["result"] == o for t in mine) for o in order},
                     "recipes_with_survivors": len({a["from"] for a in living}), "distinct": len(kinds), "kinds": " ".join(sorted(k["kind"] for k in kinds))})
    return rows


def report(rows, path):
    write_table(path, rows)
    for r in rows:
        print(" | ".join(f"{k} {v}" for k, v in r.items()))


if __name__ == "__main__":
    if sys.argv[1] == "from-noise":
        count = int(sys.argv[2]) if len(sys.argv) > 2 else 1000
        out = OUT / f"from-noise-{count}"
        tried, alive = try_all([from_noise(c, s) for c in (1, 2, 3, 4) for s in range(count)], out)
        report(show([1, 2, 3, 4], tried, alive, lambda name: int(name[1])), out / "colours.csv")
    else:
        count, out = 100, OUT / "added"
        bases = [bare(load(a)) for a in sys.argv[2:]]
        for b in bases:
            b["name"] = b["name"].replace(".", "_")
        recipes = bases + [added(b, how, s) for b in bases for how in ("rings", "colour") for s in range(count)]
        tried, alive = try_all(recipes, out)
        start = {a["from"]: a for a in alive if "." not in a["from"]}
        rows = []
        for b in bases:
            n = b["name"]
            if n not in start:
                print(n, "does not live with its bare rule")
                continue
            for row in show([f"{n}.rings", f"{n}.colour"], tried, alive, lambda name: name.rsplit("-", 1)[0], [start[n]]):
                rows.append({"creature": n, "colours": len(b["channels"]), "added": row.pop("group").split(".")[1], **row})
        report(rows, out / "added.csv")
