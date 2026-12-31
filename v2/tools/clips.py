"""Makes the video clips: every shot is a recipe, how long to run it, and how to draw it.

  python tools/clips.py WORK OUT [--small] [shot ...]     all shots, or those whose name contains a word

Runs go to the folder WORK and are used again, finished clips to OUT, with a page index.html that shows them all. --small makes quick previews and a page of stills.
KA_EXE names the program and KA_FFMPEG ffmpeg.
"""
import json, os, subprocess, sys
from pathlib import Path

from catalog import body

ROOT = Path(__file__).resolve().parent.parent
KA = os.environ.get("KA_EXE", str(ROOT / "src/Cli/bin/Release/net10.0/ka.exe"))
FFMPEG = os.environ.get("KA_FFMPEG", "ffmpeg")

# name: recipe, pixels per unit, steps, steps between pictures, first step drawn, options of ka render
SHOTS = {
    # flat worlds
    "cells-become-a-landscape": ("from-v1/mitosis", 1, 2520, 6, 0,
        "--bars square --palette abyss --turn 0:0:25:50 --tilt 90:90:32:13 --bar-height 0.05:0.05:9:11 --zoom 2:1.3:2.3:3 --at 195,250:225,250:256,256:256,256"),
    "flock-agrees": ("tired/flock", 2, 9000, 25, 0, "--palette dusk --zoom 2:1.6:1"),
    "flock-from-the-ground": ("tired/flock", 1, 9440, 4, 8000, "--bars square --palette lava --turn 20:75 --tilt 26:15:12 --zoom 2.5:3.6"),
    "medusa": ("tired/medusa", 2, 1680, 4, 0, "--bars smooth --bar-size 1 --palette abyss --follow --turn 0:20:70 --tilt 89:50:20 --bar-height 0.5:9:11 --zoom 1.3:1.4:1.8"),
    "centipede": ("tired/centipede", 4, 1080, 3, 0, "--palette lava --follow --zoom 1.8:1.35"),
    "comets": ("tired/comets", 2, 7400, 4, 6000, "--palette gold --zoom 1.8:1.2"),
    "worms-as-canyons": ("from-v1/snakes", 1, 4000, 10, 400, "--bars round --palette aurora --turn 10:60 --tilt 40:14 --zoom 1.6:4"),
    "five-species": ("species/five-in-a-circle", 2, 6000, 16, 0, "--palette abyss --zoom 1.6:1.1"),
    "two-make-many": ("collisions/two-make-many", 2, 2520, 7, 0, "--palette aurora --zoom 3.4:2:1"),
    "satellites": ("colours/swirls-plus-0090", 4, 1440, 3, 0, "--palette abyss --follow --zoom 3.4:2.4"),
    "stingray": ("tired/stingray", 4, 1440, 3, 0, "--bars smooth --bar-size 1 --palette dusk --follow --turn 0:70 --tilt 70:28 --bar-height 14 --zoom 1.1:1.5"),
    "wreath": ("formulas/wreath", 4, 1440, 3, 0, "--bars smooth --bar-size 1 --palette aurora --follow --turn 0:90 --tilt 70:28 --bar-height 9 --zoom 2.2:3"),
    # volumes
    "snails-fly-past": ("tired/snail", 2, 1440, 4, 0, "--look solid --endless --palette abyss --turn 10:55 --tilt 12:25 --zoom 1.1:1.5"),
    "bells-multiply": ("tired/bells", 2, 1440, 4, 0, "--look solid --endless --palette dusk --turn 30:80 --tilt 20 --zoom 2:1.2:0.9"),
    "trefoil": ("volume-shapes/trefoil", 1, 720, 2, 0, "--look solid --palette gold --no-frame --turn 0:360 --tilt 10:35:10 --zoom 2:2.8:2 --samples 3"),
    "knot-grows": ("volume-shapes/growing-trefoil", 1, 1320, 4, 0, "--look solid --palette dusk --no-frame --turn 0:200 --tilt 20:30 --zoom 2.3:1.9 --samples 3"),
    "ring-folds": ("volume-shapes/folding-ring", 1, 1440, 4, 0, "--look solid --palette abyss --endless --fog 80 --turn -10:20:70 --tilt 5:20:25 --zoom 2.2:1.8:1.8 --samples 3"),
    "borromean-rings": ("volume-shapes/borromean-rings", 1, 720, 2, 0, "--look solid --palette lava --no-frame --turn 0:360 --tilt 15:40:15 --zoom 2:2.4:2 --samples 3"),
    "balls-condense": ("tired/balls", 2, 2160, 6, 0, "--look soft --palette lava --turn 20:110 --zoom 1.2:1.35"),
    "one-becomes-many": ("volume-found/divider-0535", 2, 600, 2, 0, "--look solid --palette aurora --no-frame --turn 30:120 --zoom 2.6:1.3:1.2"),
    "berries-in-layers": ("tired/berries", 2, 1080, 3, 0, "--look layers --palette botanic --follow --no-frame --turn 0:200 --tilt 30:15 --zoom 2.8:2.4:1.4"),
    "corkscrews": ("volume-shapes/corkscrew", 2, 1080, 2, 0, "--look solid --endless --palette lava --turn 20:60 --tilt 10:30 --zoom 1.2:1.5"),
    "brain": ("volume-found/worm-1203", 2, 720, 2, 0, "--look solid --palette dusk --follow --no-frame --turn 0:200 --tilt 25:10 --zoom 3.6"),
    "tubes": ("volume/tubes", 1, 2000, 5, 0, "--look solid --palette dusk --no-frame --turn 0:120 --tilt 30:10 --zoom 1.3:1.6"),
}


def main():
    words = sys.argv[1:]
    small = "--small" in words
    words = [w for w in words if w != "--small"]
    work, out, names = Path(words[0]), Path(words[1]), words[2:]
    out.mkdir(parents=True, exist_ok=True)
    unknown = [n for n in names if not any(n in s for s in SHOTS)]
    if unknown: raise SystemExit(f"no shot is called {', '.join(unknown)}")
    for name, (recipe, scale, steps, every, first, look) in SHOTS.items():
        if names and not any(n in name for n in names): continue
        run = work / f"{name}-{scale}-{steps}-{every}"
        if not (run / "states" / f"{steps:08}.npz").exists():
            ka("run", ROOT / "recipes" / f"{recipe}.json", *body(json.loads((ROOT / "recipes" / f"{recipe}.json").read_text(encoding="utf-8"))), "--scale", scale, "--steps", steps, "--states-every", every, "--out", run, "--force")
        size = ["--width", 640, "--height", 360, "--frames", 48, "--fps", 6] if small else ["--width", 1920, "--height", 1080, "--quality", 17]
        clip = out / f"{name}.mp4"
        ka("render", run, "--from", first, "--out", clip, "--force", *size, *look.split())
        if small:
            subprocess.run([FFMPEG, "-v", "error", "-y", "-i", str(clip), "-vf", "fps=6/8,scale=400:-1,tile=6x1", "-frames:v", "1", str(clip.with_suffix(".png"))], check=True)
        print(name, flush=True)
    overview(out)


def overview(out):
    """A page with all finished clips; they play while the mouse is over them."""
    clips = "".join(f'<figure><video src="{n}.mp4#t=2" muted loop controls preload="metadata"></video><figcaption><b>{n.replace("-", " ")}</b> {recipe}</figcaption></figure>\n'
                    for n, (recipe, *_) in SHOTS.items() if (out / f"{n}.mp4").exists())
    (out / "index.html").write_text(f"""<!DOCTYPE html>
<html lang="en"><meta charset="utf-8"><title>Kernel Automata: draft clips</title>
<style>
body {{ margin: 20px; background: #0c0f15; color: #dfe5ee; font: 15px "Segoe UI", system-ui, sans-serif; display: grid; grid-template-columns: repeat(auto-fill, minmax(420px, 1fr)); gap: 18px; }}
figure {{ margin: 0; }} video {{ width: 100%; aspect-ratio: 16/9; border-radius: 6px; background: #000; display: block; }}
figcaption {{ margin-top: 6px; color: #8d99ab; }} b {{ color: #dfe5ee; font-weight: 600; margin-right: 8px; }}
</style>
{clips}<script>
for (const v of document.querySelectorAll("video")) {{ v.onmouseenter = () => v.play(); v.onmouseleave = () => v.pause(); }}
</script></html>
""", encoding="utf-8", newline="\n")


def ka(*args):
    done = subprocess.run([KA, *map(str, args)], capture_output=True, text=True, encoding="utf-8")
    if done.returncode: raise SystemExit(f"ka {' '.join(map(str, args))}: {done.stderr.strip()[-600:]}")


if __name__ == "__main__":
    if len(sys.argv) < 3: raise SystemExit(__doc__)
    main()
