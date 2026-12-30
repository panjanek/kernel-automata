"""Study 6: draws the charts from the tables of species.py and species_time.py into docs/img."""
from charts import COLORS, plt, save_chart
from lab import OUT, ROOT, table

NAMES = {"blue": COLORS[0], "red": COLORS[1], "green": COLORS[2]}
PANELS = [("only-green-and-red", "Two species: one wins"), ("three-in-a-circle", "Three in a circle: all stay"),
          ("unequal-start", "Unequal start: the balance returns"), ("unequal-start-no-winner", "Without winners it does not")]


def main():
    figure, axes = plt.subplots(1, 4, figsize=(12.5, 3), sharey=True)
    for axis, (name, title) in zip(axes, PANELS):
        rows = table(OUT / "species" / f"shares-{name}.csv")
        for s, color in NAMES.items():
            if max(r[s] for r in rows) == 0:
                continue
            axis.plot([r["time"] for r in rows], [100 * r[s] for r in rows], color=color, label=s)
        axis.set_title(title, fontsize=10)
        axis.set_ylim(0, 100)
        axis.set_xlabel("time")
    axes[0].set_ylabel("share of all matter, %")
    axes[1].legend(loc="upper right", ncols=3, fontsize=9, handlelength=1.2, columnspacing=1)
    figure.tight_layout()
    save_chart(figure, ROOT / "docs/img/study6-shares.png")


if __name__ == "__main__":
    main()
