"""The full test for creatures that passed a quick look: 12 copies (turned, disturbed, the last at double resolution) and 4 with half the time step.

    python tools/studies/verify.py creature.json ...        writes those that pass both to KA_OUT/verified
KA_EXE and KA_OUT as in lab.py.
"""
import sys
from lab import *


def verify(path, copies=12, more_copies=4):
    recipe = load(path)
    watch = ["--watch", ",".join(c for c in recipe["channels"] if c != "t")] if "t" in recipe["channels"] else []
    results, half = [], copy.deepcopy(recipe)
    half["world"]["dt"] /= 2
    for name, trials, r in (("full", copies, recipe), ("half", more_copies, half)):
        out = OUT / "verify" / Path(path).stem / name
        file = save(r, out.parent / f"{name}.json")
        try:
            r = ka("isolate", file, "--trials", trials, *watch, "--out", out, "--force")
        except Exception as e:  # ka answers a failed test with an exit code
            r = {"passed": False, "trials": [str(e)[-100:]]}
        results.append((r.get("passed"), r.get("trials"), r.get("traits") or r.get("kind")))
        if not r.get("passed"):
            break
    return len(results) == 2 and all(p for p, _, _ in results), results


if __name__ == "__main__":
    from collections import Counter
    for f in sys.argv[1:]:
        passed, results = verify(f)
        print("PASSED" if passed else "failed", Path(f).stem, *(dict(Counter(t or [])) for _, t, _ in results), str(results[-1][2])[:200] if passed else "", flush=True)
        if passed:
            save(load(f), OUT / "verified" / f"{Path(f).stem}.json")
