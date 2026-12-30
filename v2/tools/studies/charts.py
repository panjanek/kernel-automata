"""One look for all charts of the studies. Needs matplotlib."""
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt

INK, QUIET, GRID, SURFACE = "#191919", "#666666", "#e6e6e6", "#ffffff"
COLORS = ["#257de0", "#f47230", "#00b894"]  # distinguishable with colour blindness; three at most

plt.rcParams.update({
    "font.family": "Segoe UI", "font.size": 10, "text.color": INK, "axes.labelcolor": QUIET, "axes.edgecolor": GRID,
    "xtick.color": QUIET, "ytick.color": QUIET, "axes.titlesize": 11, "axes.titlelocation": "left", "axes.titleweight": "semibold",
    "axes.spines.top": False, "axes.spines.right": False, "axes.spines.left": False, "axes.grid": True, "axes.grid.axis": "y",
    "grid.color": GRID, "grid.linewidth": 0.8, "axes.axisbelow": True, "xtick.major.size": 0, "ytick.major.size": 0,
    "lines.linewidth": 2, "lines.solid_capstyle": "round", "legend.frameon": False, "figure.facecolor": SURFACE, "axes.facecolor": SURFACE,
})


def dots(axis, x, y, color, label=None, line=True):
    axis.plot(x, y, color=color, marker="o", markersize=7, markeredgecolor=SURFACE, markeredgewidth=1.5, linestyle="-" if line else "none", label=label)


def save_chart(figure, path):
    path.parent.mkdir(parents=True, exist_ok=True)
    figure.savefig(path, dpi=130, bbox_inches="tight", facecolor=SURFACE)
    plt.close(figure)
