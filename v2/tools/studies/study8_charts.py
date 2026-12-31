"""Draws the pictures of study 8 from the results of tired.py onset (also with half), flock.py map and flock.py meet.

    python tools/studies/study8_charts.py docs/img
KA_OUT as in lab.py. Needs NumPy, Matplotlib and Pillow.
"""
import sys
from charts import *
from lab import *
from flock import meetings, np, order, velocities


def onset(axis):
    for name, color, place in (("pulser-0343", COLORS[0], (0.83, 0.0738)), ("pulser-0474", COLORS[1], (0.68, 0.0215))):
        for run in ("onset-2d", "onset-half-2d"):
            kept = [q for n in (2, 3) for q in table(OUT / "tired" / run / str(n) / "result" / "archive.csv") if q["from"].startswith(name)]
            speeds = {float(q["from"].rsplit("-d", 1)[1].split("-")[0]): q["speed"] for q in kept}
            steps = [round(0.05 * i, 2) for i in range(round(max(speeds) / 0.05) + 1)]
            values = [speeds.get(d, float("nan")) for d in steps]  # a gap where it died
            if run == "onset-2d":
                dots(axis, steps, values, color)
            else:
                axis.plot(steps, values, linestyle="none", marker="o", markersize=8, markerfacecolor="none", markeredgecolor=color, markeredgewidth=1.2)
        axis.annotate(name, place, color=INK, fontsize=9)
    axis.annotate("open circles: half the time step", (0, 0.066), color=QUIET, fontsize=9)
    axis.set(title="Resting creatures start to creep", xlabel="Strength of tiredness", ylabel="Speed (body lengths per unit of time)", xlim=(-0.02, 0.95), ylim=(-0.002, 0.082))


def agreement(axis):
    for drag, color, place in ((1.4, COLORS[0], (75, 0.78)), (0.7, COLORS[1], (318, 0.62)), (0.4, COLORS[2], (400, 0.24))):
        v = velocities(OUT / "flock" / f"map-d{drag}-s0.035", np.array([256.0, 256.0]))
        time, values = [t for t, _ in v], [order(u)[0] for _, u in v]
        axis.plot(time, values, color=color)
        axis.annotate(f"strength {drag}", place, color=INK, fontsize=9, ha="right" if drag == 1.4 else "left")
    axis.set(title="A crowd of 160 agrees on a direction", xlabel="Units of time", ylabel="Order (1: all fly the same way)", xlim=(0, 500), ylim=(0, 1.03))


def angles(axis, recipe, color, title):
    """One dot for each pair: the angle between them before and after they met."""
    pairs, *_ = meetings(load(ROOT / "recipes" / recipe))
    axis.plot([0, 180], [0, 180], color=QUIET, linewidth=1)
    dots(axis, [p[2] for p in pairs], [p[3] for p in pairs], color, line=False)
    axis.set(title=title, xlabel="Angle before the meeting", xlim=(-5, 185), ylim=(-5, 185), xticks=(0, 45, 90, 135, 180), yticks=(0, 45, 90, 135, 180))


if __name__ == "__main__":
    figure, axes = plt.subplots(1, 2, figsize=(10.5, 3.9))
    onset(axes[0])
    agreement(axes[1])
    figure.tight_layout(w_pad=3)
    save_chart(figure, Path(sys.argv[1]) / "study8-tired.png")
    figure, axes = plt.subplots(1, 3, figsize=(11, 3.9), sharey=True)
    angles(axes[0], "tired/creeper-0144.json", COLORS[0], "creeper-0144, tired")
    angles(axes[1], "tired/small-comet.json", COLORS[0], "small-comet, tired")
    angles(axes[2], "found/glider-0369.json", COLORS[1], "glider-0369, not tired")
    axes[0].set_ylabel("Angle after it")
    axes[0].annotate("no change", (128, 143), color=QUIET, fontsize=9, rotation=43, ha="center", va="center")
    figure.tight_layout(w_pad=2)
    save_chart(figure, Path(sys.argv[1]) / "study8-meetings.png")
