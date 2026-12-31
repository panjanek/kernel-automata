"""Study 8: random formulas of growth against one fixed formula with random numbers.

    python tools/studies/formulas.py 2d 1000        1000 recipes for each side, in worlds of 256 x 256
    python tools/studies/formulas.py 3d 300         the same in worlds of 64 x 64 x 64
    python tools/studies/formulas.py 2d 300 1001 fixed --trials 1     only one side, from number 1001 on, options for ka search
Both sides use the same kernels and the same starts. Needs NumPy. KA_EXE and KA_OUT as in lab.py.
"""
import random, sys, time
from collections import Counter
from lab import *
import numpy as np


# --- formulas --------------------------------------------------------------------------------------------------------

class Formula:
    """
    A random formula for the growth of one channel. It is built from three kinds of pieces:
    growth (-1 to 1), fields (what a cell senses) and gates (0 to 1).
    """
    def __init__(self, dice, own, others, fields, prefix, depth=2):
        self.dice, self.own, self.others, self.fields, self.prefix = dice, own, others, fields, prefix
        self.params = {}
        self.text = self.growth(depth)

    def number(self, low, high):
        name = f"{self.prefix}{len(self.params) + 1}"
        self.params[name] = float(f"{self.dice.uniform(low, high):.4g}")
        return name

    def center(self):
        return self.number(0.05, 0.35)

    def width(self, center):
        name = self.number(0, 1)
        self.params[name] = float(f"{self.params[center] * self.dice.uniform(0.08, 0.4):.4g}")
        return name

    def field(self, simple=False):
        d, f = self.dice, self.fields
        one = d.choice(f)
        kinds = ["one"] * 3 if simple else ["one", "one", "sum", "difference", "product", "larger", "smaller", "distance", "ratio", "own"]
        kind = d.choice(kinds)
        two = d.choice([x for x in f if x != one] or f)
        if kind == "one": return one
        if kind == "sum": return f"{one} + {self.number(0.1, 0.8)}*{two}"
        if kind == "difference": return f"{one} - {self.number(0.1, 0.8)}*{two}"
        if kind == "product": return f"{self.number(1, 5)}*{one}*{two}"
        if kind == "larger": return f"max({one}, {two})"
        if kind == "smaller": return f"min({one}, {two})"
        if kind == "distance": return f"abs({one} - {two})"
        if kind == "ratio": return f"{one}*{two}/({self.number(0.05, 0.3)} + {two})"
        return f"{one} + {self.number(-0.3, 0.3)}*{self.own}"

    def gate(self, depth):
        d = self.dice
        kind = d.choice(["sigmoid", "sigmoid", "gauss", "own", "other"] + (["not", "both"] if depth > 0 else []))
        if kind == "sigmoid":
            c = self.center()
            return f"sigmoid({self.field(True)}, {c}, {self.width(c)})"
        if kind == "gauss":
            c = self.center()
            return f"gauss({self.field(True)}, {c}, {self.width(c)})"
        if kind == "not": return f"(1 - {self.gate(depth - 1)})"
        if kind == "both": return f"{self.gate(depth - 1)}*{self.gate(depth - 1)}"
        return self.own if kind == "own" or not self.others else d.choice(self.others)

    def growth(self, depth):
        d = self.dice
        leaves = ["bump", "bump", "bump", "skewbump", "plateau", "sigmoid", "target", "tanh"]
        kind = d.choice(leaves + (["min", "max", "mix", "minus", "plus", "times"] * 2 if depth > 0 else []))
        if kind in ("bump", "skewbump", "sigmoid", "target", "tanh"):
            c = self.center()
            x = self.field()
        if kind == "bump": return f"bump({x}, {c}, {self.width(c)})"
        if kind == "skewbump": return f"skewbump({x}, {c}, {self.width(c)}, {self.width(c)})"
        if kind == "sigmoid": return f"(2*sigmoid({x}, {c}, {self.width(c)}) - 1)"
        if kind == "target": return f"(gauss({x}, {c}, {self.width(c)}) - {self.own})"
        if kind == "tanh": return f"tanh({self.number(3, 30)}*({x} - {c}))"
        if kind == "plateau":
            low = self.number(0.05, 0.3)
            high = self.number(0, 1)
            self.params[high] = float(f"{self.params[low] * d.uniform(1.2, 2.5):.4g}")
            return f"plateau({self.field()}, {low}, {high}, {self.number(0.003, 0.03)})"
        if kind in ("min", "max"): return f"{kind}({self.growth(depth - 1)}, {self.growth(depth - 1)})"
        if kind == "mix": return f"mix({self.growth(depth - 1)}, {self.growth(depth - 1)}, {self.gate(depth - 1)})"
        if kind == "minus": return f"({self.growth(depth - 1)} - {self.number(0.05, 1)}*{self.gate(depth - 1)})"
        if kind == "plus": return f"({self.growth(depth - 1)} + {self.number(0.05, 1)}*{self.gate(depth - 1)})"
        return f"{self.growth(depth - 1)}*{self.gate(depth - 1)}"


def gauss(x, m, s): return np.exp(-(x - m) ** 2 / (2 * s * s))
def sigmoid(x, c, w): return 1 / (1 + np.exp(-np.clip((x - c) / w, -60, 60)))


WORDS = {"bump": lambda x, m, s: 2 * gauss(x, m, s) - 1, "gauss": gauss, "sigmoid": sigmoid, "max": np.maximum, "min": np.minimum, "abs": np.abs,
         "tanh": np.tanh, "mix": lambda a, b, t: a + (b - a) * t, "skewbump": lambda x, m, l, r: 2 * gauss(x, m, np.where(x < m, l, r)) - 1,
         "plateau": lambda x, l, h, s: 2 * sigmoid(x, l, s) * (1 - sigmoid(x, h, s)) - 1}


def value(text, params, senses):
    return np.broadcast_to(eval(text, {"__builtins__": {}}, {**WORDS, **params, **senses}), (4000,)).astype(float)


def useful(formula, dice):
    """Nothing comes from nothing, matter can grow somewhere, and what is sensed matters."""
    rng = np.random.default_rng(dice.randrange(1 << 30))
    names = [formula.own, *formula.others]
    senses = {f: rng.uniform(-0.1, 0.6, 4000) for f in formula.fields} | {c: rng.uniform(0, 1, 4000) for c in names}
    nothing = value(formula.text, formula.params, {k: np.zeros(4000) for k in senses})[0]
    g = value(formula.text, formula.params, senses)
    still = value(formula.text, formula.params, {k: v if k in names else np.full(4000, 0.2) for k, v in senses.items()})
    return nothing < -0.02 and 0.02 < (g > 0).mean() < 0.6 and g.std() > 1.05 * still.std()


# --- recipes ---------------------------------------------------------------------------------------------------------

def pair(number, volume):
    """Two recipes with the same kernels and the same start: fixed form and random formula."""
    d = random.Random(number)
    channels = "ab" if number % 4 else "a"  # three of four have two channels
    short = lambda x: float(f"{x:.4g}")
    far, wide = (9, 3) if volume else (18, 4)
    kernels, fields = {}, {}
    for to in channels:
        for source in channels:
            for k in range(1 if len(channels) > 1 else 2):  # one channel senses through two kernels, near and far
                name = f"{to}_from_{source}" + ("" if k == 0 else "_too")
                kernels[name] = {"rings": [{"r": short(d.uniform(2, far)), "width": short(d.uniform(1.2, wide)), "weight": 1 if i == 0 else short(d.uniform(-1, 1))}
                                           for i in range(d.randint(1, 3))]}
                fields.setdefault(to, []).append((name, source))
    size = [64] * 3 if volume else [256, 256]
    init = ({"type": "patches", "seed": number, "count": 6, "radius": [6, 13], "grain": [1, 4]} if volume
            else {"type": "patches", "seed": number, "count": 5, "radius": [14, 40], "grain": [1, 5]})
    base = {"schema": 1, "world": {"size": size, "dt": 0.1}, "channels": list(channels), "kernels": kernels, "init": init}
    fixed, free = copy.deepcopy(base), copy.deepcopy(base)
    fixed.update(name=f"fixed-{number:04}", potentials={}, params={}, growth={})
    free.update(name=f"free-{number:04}", potentials={}, params={}, growth={})
    for c in channels:
        # the fixed form of ka search: a bump of the weighted sum, half of the time with decay
        fixed["potentials"][f"u_{c}"] = [{"kernel": k, "from": s, "weight": 1 if i == 0 else 0 if d.random() < 0.25 else short(d.uniform(-0.8, 0.8))}
                                         for i, (k, s) in enumerate(sorted(fields[c], key=lambda f: f[1] != c))]
        mu = d.uniform(0.05, 0.35)
        fixed["params"].update({f"mu_{c}": short(mu), f"sigma_{c}": short(mu * d.uniform(0.08, 0.4)), f"decay_{c}": 0 if d.random() < 0.5 else short(d.uniform(0, 0.15))})
        fixed["growth"][c] = f"bump(u_{c}, mu_{c}, sigma_{c}) - decay_{c}*{c}"
        for k, s in fields[c]:
            free["potentials"][k.replace("_from_", "_sees_")] = [{"kernel": k, "from": s}]
        names = [k.replace("_from_", "_sees_") for k, _ in fields[c]]
        for _ in range(500):
            f = Formula(d, c, [o for o in channels if o != c], names, f"p{c}")
            if useful(f, d):
                break
        free["growth"][c] = f.text
        free["params"].update(f.params)
    return fixed, free


def judge(recipes, folder, volume, *more):
    start = time.time()
    results, creatures = try_all(recipes, folder, "--distance", 1, *more)
    tally = Counter(r["result"] for r in results)
    print(f"{Path(folder).name}: {len(recipes)} recipes in {time.time() - start:.0f} s, {len(creatures)} different creatures; ", dict(tally.most_common()), flush=True)
    print("   kinds:", dict(Counter(c["kind"] for c in creatures).most_common()), flush=True)
    return results, creatures


if __name__ == "__main__":
    volume, count = sys.argv[1] == "3d", int(sys.argv[2])
    first = int(sys.argv[3]) if len(sys.argv) > 3 else 1
    pairs = [pair(n, volume) for n in range(first, first + count)]
    where = OUT / "formulas" / f"{sys.argv[1]}-{first}-{count}"
    for side in (0, 1):
        if len(sys.argv) > 4 and sys.argv[4] != ("fixed", "free")[side]:
            continue
        judge([p[side] for p in pairs], where / ("fixed", "free")[side], volume, *sys.argv[5:])
