"""Makes the film: 34 takes, cut to the bars of the music.

  python tools/film.py preview WORK SHEET.png [take ...]    a few small pictures of every take
  python tools/film.py takes WORK [take ...]                every take in full size (WORK/takes), and other ways to draw it (WORK/alternatives)
  python tools/film.py cut WORK MUSIC OUT.mp4               joins the takes, the title, the end card and the music
  python tools/film.py title WORK OUT.png                   the title alone, over the first take
  python tools/film.py credits WORK OUT.png                 the end card alone, over the last take
  python tools/film.py screenplay                           when which pattern is seen

Finished takes are not made again. KA_EXE names the program and KA_FFMPEG ffmpeg. KA_FILM is the size and rate of the film, for example
3840x2160x60; use a WORK folder of its own for each. A take is a run that saves a state for every picture, up to 5 GB, which are
deleted when it is drawn.
"""
import json, math, os, shutil, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from catalog import body

ROOT = Path(__file__).resolve().parent.parent
KA = os.environ.get("KA_EXE", str(ROOT / "src/Cli/bin/Release/net10.0/ka.exe"))
FFMPEG = os.environ.get("KA_FFMPEG", "ffmpeg")
WIDTH, HEIGHT, FPS = map(int, os.environ.get("KA_FILM", "1920x1080x30").split("x"))

# "Push Thru" has 89 beats a minute, four to a bar, and its first bar starts after 0.474 s. Two parts are played twice, at places
# where the bars before and after the jump sound most alike: after bar 25 follows bar 17 again, after bar 57 bar 49.
BAR, FIRST_BAR = 4 * 60 / 89, 0.474
JUMPS = [(25, 17), (57, 49)]
MUSIC_END = 185.6
QUIETER = -5  # dB; compressed, its loudest moments would be above the limit
BARS = 64 + sum(a - b for a, b in JUMPS)  # then a last chord fades away
END = FIRST_BAR + BARS * BAR + MUSIC_END - (FIRST_BAR + 64 * BAR)

RELIEF = "--bars smooth --lines 16 --samples 2"
FAST = "--bars smooth --lines 16 --samples 4 --shutter 0.5"  # the same for flights, in which near things would jump from picture to picture
ALONE = "--follow --no-frame --samples 2"

# name: recipe, bars of music, pixels per unit, time in the world at the start, time per picture at 30 pictures a second, options
# options may hold dt=V (another time step), track=N (steps between looks at the creature, for those that run in
# circles), blend=N (every picture is the mean of N states), between=1 (pictures between two states, where a shorter time step would change
# the creature) and fade=S (seconds of the cross-fade before it)
TAKES = {
    # the title, then a slow beginning
    "medusas": ("meetings/medusas", 8, 4, 20, 0.2, f"{RELIEF} --palette abyss --at 117,81:128,99:142,115:160,135:186,164:204,210:207,243:206,257:206,269:207,280:205,290:203,298:200,305 --turn 0:0:0:12:35:60:80 --tilt 90:90:90:64:44:26:11 --bar-height 0.3:0.3:0.3:7:11:11:11 --zoom 2.4:2.4:2.3:1.55:0.95:0.55:0.32"),
    # drums: single creatures on the move
    "berries": ("tired/berries", 2, 2, 20, 0.06, f"fade=1 blend=7 between=1 --look solid --colors #000000,#ff6fa8,#ff5233,#4d73ff {ALONE} --turn 0:110 --tilt 25:10 --zoom 3:3.4"),
    "beetles": ("meetings/beetles", 4, 4, 24, 0.2, f"{FAST} --palette lava --bar-height 14 --eye 379.1,150.1,24:373.5,155.0,24:368.0,159.9,24:362.4,164.8,24:356.9,169.7,24:351.3,174.5,24:345.7,179.4,24:340.2,184.3,24:334.6,189.2,26.2:328.1,194.9,28.7:321.2,200.9,34.2:314.4,206.6,42.6:307.7,212.3,51.6:301.2,217.9,64.2:295.4,223.3,76.8:290.6,228.1,89.5:286.7,231.7,102:282.9,233.6,112:277.6,234.4,119:270.7,234.9,125 --turn 0:0:0:0:0:0:0:-0:-0:2:4:9:13:16:17:16:2:-27:-50:-62 --tilt 14:14:14:14:18:33:50:61:66"),
    "dividers-that-stopped": ("meetings/dividers-that-stopped", 2, 4, 40, 0.1, f"{RELIEF} --palette dusk --at 295,207:266,219:252,240:256,262 --turn 0:0:20:45 --tilt 90:86:54:40 --bar-height 0.3:1:9:11 --zoom 3.95:3.4:1.7:0.95"),
    # all instruments: crowds
    "mitosis": ("from-v1/mitosis", 2, 2, 60, 0.5, "fade=0.2 --bars square --bar-size 1 --palette dusk --at 248,284:236,262 --turn 45:80 --tilt 40:30 --bar-height 9 --zoom 3.2:1.4"),
    "hexagon-cells": ("found/divider-1325", 2, 4, 60, 0.3, f"{RELIEF} --palette aurora --at 128,128:131,128:142,128:165,128:210,128 --turn 80:78:76:74:73 --tilt 30:36:36:33:30 --bar-height 9:9:9:10:11 --zoom 1.6:1.5:1.6:1.8:2.1"),
    "ragged-cells": ("found/divider-0113", 2, 4, 64, 0.3, f"{FAST} --palette neon --at 45,196:355,122 --turn 60 --tilt 30 --bar-height 11 --zoom 2.1"),
    "two-make-many": ("collisions/two-make-many", 2, 2, 40, 0.9, "blend=9 --palette lava --at 223,284:240,270:256,256 --zoom 3.4:2:1.1"),
    "five-species": ("species/five-in-a-circle", 2, 2, 60, 0.6, "blend=2 --bars square --bar-size 1 --palette neon --at 330,200:372,180 --turn 65 --tilt 30 --bar-height 11 --zoom 3.4"),
    "centipedes": ("meetings/centipedes", 4, 2, 2, 0.1, f"blend=2 {FAST} --palette lava --bar-height 14:14:16:20:26:30:30:30:30 --eye 155.3,495.0,170:157.7,495.0,156:163.7,494.9,142:174.9,494.6,119:191.0,494.9,95.3:211.9,495.4,73.4:236.1,490.5,52.1:259.0,476.4,37.7:276.9,454.8,26.8:294.8,435.4,19.9:316.2,426.0,16.1:337.7,429.1,13.8:354.2,441.5,13.3:365.2,459.1,13:376.6,476.0,13:392.2,489.1,13:410.4,499.3,13:429.0,508.9,13:446.0,520.7,13:460.8,535.3,13 --turn 0:0:0:1:3:6:11:15:16:14:13:12:10:7:2:-3:-9:-10:-6:-1 --tilt 90:78:45:22:9:5:5:5:5:5"),
    "ladders": ("meetings/ladders", 2, 4, 8, 0.1, f"{RELIEF} --palette abyss --at 165,196:212,240:250,256 --turn 10:50 --tilt 58:40 --bar-height 9 --zoom 2.8:1.9:1"),
    "formation": ("collisions/formation", 2, 2, 200, 0.5, "--bars smooth --lines 32 --samples 2 --palette abyss --turn 50:30 --tilt 40:35 --bar-height 12 --zoom 1.1:1.6 --at 395,240:420,240"),
    "herd": ("tired/herd", 2, 2, 200, 0.6, "--bars round --bar-size 1 --samples 2 --palette botanic --turn 30:60 --tilt 35:14 --bar-height 8 --zoom 2.4:3.4"),
    "snakes": ("from-v1/snakes", 2, 2, 60, 0.5, "--bars round --bar-size 1 --samples 2 --palette aurora --turn 60:75:90 --tilt 14:40:90 --bar-height 9:9:1 --zoom 3.2:2.4:1.8"),
    "holed-worms": ("from-v1/ch3-worms2", 2, 4, 100, 0.6, "--palette dusk --at 256,256:290,275:312,300:317,301 --zoom 1.8:1.6:2.2:4.6"),
    # the quiet middle: at rest, and three dimensions
    "glider-meets-spinner": ("meetings/gliders-and-spinners", 4, 4, 34, 0.2, f"{FAST} --palette neon --bar-height 9:9:9:9:10:12:14:14:14:14 --eye 129.0,128.5,52:129.0,124.8,62.5:128.9,115.5,71.9:127.1,98.8,70.8:118.6,77.5,68.5:98.1,57.4,61.2:65.7,43.3,55.1:28.7,35.6,51.9:-8.8,38.1,48.3:-44.8,45.1,44.1:-78.1,45.2,37.3:-107.3,35.9,27.8:-131.3,23.9,20.8:-147.3,11.0,15.6:-155.7,-3.4,12.9:-157.6,-18.7,11.3:-155.8,-34.0,11:-153.1,-49.2,11:-152.6,-64.7,11:-153.2,-80.3,11 --turn 0:0:0:2:4:6:6:5:2:-1:-2:-2:-3:-7:-13:-16:-17:-16:-16:-18 --tilt 90:72:48:38:36:32:20:9:7:7:7"),
    "flowers": ("meetings/flowers", 2, 4, 60, 0.3, f"{RELIEF} --palette gold --at 238,267:247,262:256,250 --turn 0:20:45 --tilt 88:46:11 --bar-height 5:9:9 --zoom 5.4:2:0.5"),
    "three-balls": ("meetings/three-balls", 2, 2, 5, 0.1, "fade=1 --look solid --palette abyss --no-frame --samples 2 --at 64,64,64:70,68,66:80,75,70:100,82,76:113,84,82 --turn 10:60 --tilt 20 --zoom 2.4:2.2:2.2:3.4:7.2"),
    "molecule": ("tired/restless-molecule", 2, 2, 10, 0.6, f"fade=1 blend=30 between=1 --look solid --palette lava {ALONE} --turn 0:90 --tilt 20:10 --zoom 2.9:3.1"),
    "folding-ring": ("volume-shapes/folding-ring", 4, 1, 28, 0.3, "fade=1 --look solid --palette abyss --samples 2 --endless --fog 170:170:130:90:90 --eye 91.25,75.84,154.66:87.62,78.83,154.28:83.90,81.82,153.62:80.11,84.79,152.57:76.25,87.73,151.04:72.37,90.58,148.97:68.53,93.31,146.32:64.80,95.86,143.09:61.27,98.18,139.29:58.00,100.23,134.98:55.07,101.97,130.27:52.52,103.41,125.28:50.36,104.58,120.24:48.50,105.54,115.38:46.83,106.39,110.95:45.11,107.19,107.15:43.10,107.95,104.12:40.56,108.62,101.92:37.33,109.12,100.53:33.35,109.39,99.92:28.67,109.44,100.08:23.43,109.38,100.99:17.83,109.36,102.67:12.09,109.53,105.11:6.45,110.02,108.26:1.18,110.86,112.03:-3.48,112.04,116.31:-7.26,113.50,121.03:-9.97,115.15,126.08:-11.49,116.98,131.32:-11.82,118.96,136.50:-11.02,121.15,141.30:-9.28,123.58,145.31:-6.78,126.24,148.20:-3.75,129.08,149.77:-0.36,131.95,150.02:3.22,134.69,149.18:6.90,137.14,147.59:10.63,139.22,145.61:14.41,140.93,143.50 --at 81.14,69.26,116.52:78.53,71.44,116.04:75.97,73.46,115.32:73.45,75.34,114.28:70.94,77.11,112.84:68.42,78.84,110.93:65.85,80.62,108.48:63.15,82.51,105.41:60.24,84.61,101.68:57.02,86.96,97.26:53.33,89.63,92.26:48.98,92.63,86.93:43.74,95.96,81.75:37.41,99.52,77.43:29.99,103.13,74.81:21.79,106.46,74.66:13.47,109.09,77.28:5.79,110.76,82.26:-0.81,111.48,88.71:-6.36,111.58,95.72:-11.18,111.50,102.80:-15.51,111.67,109.84:-19.40,112.40,116.98:-22.71,113.84,124.37:-25.12,116.01,132.08:-26.25,118.82,140.03:-25.74,122.16,147.97:-23.28,125.94,155.51:-18.77,130.11,162.12:-12.36,134.65,167.19:-4.44,139.48,170.04:4.30,144.35,170.05:12.97,148.78,166.97:20.68,152.21,161.28:26.95,154.35,154.10:31.93,155.32,146.71:36.13,155.48,139.98:40.05,155.14,134.28:43.98,154.55,129.69:48.02,153.84,126.07"),
    "beehive": ("tired/beehive", 2, 2, 30, 0.1, f"fade=1 --look solid --palette gold {ALONE} --turn 0:70 --tilt 20:35 --zoom 2.4:2.7"),
    # all instruments again
    "stingrays": ("meetings/stingrays", 3, 4, 8, 0.1, f"fade=0.2 {RELIEF} --palette dusk --at 140,195:166,208:182,214:200,214:225,220:245,235:256,250:260,255:262,255 --turn 0:10:30:45 --tilt 62:50:26:11 --bar-height 13 --zoom 2.2:1.5:0.8:0.42"),
    "divider-3d": ("volume/divider", 2, 2, 97, 0.2, "--look solid --palette lava --endless --fog 45 --samples 2 --at 24,40.2,15.7 --turn 0:60 --tilt 20:25 --zoom 2.4:1.6"),
    "two-mouths": ("meetings/two-mouths", 1, 2, 6, 0.1, "--look solid --palette aurora --endless --fog 62 --samples 2 --at 56,64,66:48,69,68:46,80,48:45,90,33 --turn 0:50 --tilt 10:25 --zoom 2.5:2.3:3:5.6"),
    "snail": ("tired/snail", 1, 2, 30, 0.1, f"--look solid --palette abyss {ALONE} --turn 10:60 --tilt 12:25 --zoom 2.4"),
    "brain": ("volume-found/worm-1203", 1, 2, 20, 0.1, f"blend=2 --look solid --palette dusk {ALONE} --turn 0:60 --tilt 25:10 --zoom 3.4"),
    "bells": ("tired/bells", 2, 2, 24, 0.3, "blend=3 --look solid --endless --palette dusk --at 59,43,54:50,45,60:32,32,32 --turn 30:70 --tilt 20 --zoom 3.9:1.5:0.9"),
    "crowns-multiply": ("meetings/crowns-multiply", 2, 4, 20, 0.2, f"{FAST} --palette lava --bar-height 20:20:20:20:18:14:11:11:11:11 --eye 190,118,46:191,121,36:194,125,31:198,130,37:200,138,62:196,150,115:185,172,200:172,198,300:163,218,400:160,228,470 --at 285,140:290,142:298,143:306,146:306,158:290,182:262,212:240,236:228,248:224,252"),
    "divider-0474": ("volume-found/divider-0474", 2, 2, 2, 0.2, "--look glass --palette abyss --endless --fog 45 --samples 2 --turn 0:60 --tilt 20:25 --zoom 2.4:2"),
    "tubes": ("volume/tubes", 4, 4, 60, 0.6, "--look soft --palette dusk --wires 0.5 --samples 2 --turn -20:40:110 --tilt 34:16:24 --zoom 1.05:1.14:1.08"),
    "wreaths": ("meetings/wreaths", 2, 4, 40, 0.1, f"{RELIEF} --palette gold --at 232,276:240,268:256,256 --turn 0:50 --tilt 76:38 --bar-height 9 --zoom 4.2:2.4:0.9"),
    "wakes": ("trails/worms-with-a-wake", 2, 1, 200, 1, "--bars smooth --lines 32 --samples 2 --palette neon --turn 50:70:90 --tilt 38:24:11 --bar-height 9 --zoom 2.2:1:0.5"),
    "balls": ("tired/balls", 2, 2, 12, 0.3, "dt=0.05 --look solid --palette lava --endless --fog 60 --samples 2 --turn 10:50 --tilt 15:25 --zoom 1.7:1.35"),
    # the last chord: back to the flat picture
    "crowns": ("meetings/crowns", 4, 4, 10, 0.1, f"fade=1 {RELIEF} --palette abyss --at 300,250:320,235:340,222:350,204:363,209:384,219:404,228:422,237:440,246:457,254:474,263:492,271:509,279 --turn 60:35:10:0:0 --tilt 34:50:80:90:90 --bar-height 11:9:1:0.3:0.3 --zoom 0.6:1.2:2.1:2.2:2.2"),
}
FADE = 0.4  # seconds

# Clips of their own with other worlds than the film shows, as in TAKES.
EXTRAS = {
    "hooded-ball-fine": ("tired/hooded-ball", 2, 4, 30, 0.1, f"--look solid --palette dusk {ALONE} --turn 20:80 --tilt 20:25 --zoom 3.2:3.6"),
    "one-bell": ("tired/bells", 2, 2, 4, 0.1, "--look solid --palette dusk --endless --fog 40 --follow --samples 2 --turn 30:80 --tilt 20 --zoom 2.8:2.2"),
}

# The same worlds drawn in another way, as clips of their own. name: take, options of ka render
ALTERNATIVES = {
    "holed-worms-landscape": ("holed-worms", "--bars smooth --lines 32 --samples 2 --palette dusk --turn 0:40 --tilt 55:20 --bar-height 8 --zoom 2:3"),
    "mitosis-flat": ("mitosis", "--palette dusk --zoom 2.4:1.4"),
    "bells-in-fog": ("bells", "blend=3 --look solid --endless --fog 55 --follow --palette dusk --turn 30:70 --tilt 20 --zoom 1.8:1.4 --samples 2"),
    "snails-depth-blur": ("snail", "--look solid --endless --follow --palette abyss --turn 10:60 --tilt 12:25 --zoom 1.4 --blur 2 --samples 4"),
    "berries-in-layers": ("berries", f"blend=3 --look layers --palette botanic {ALONE} --turn 0:110 --tilt 25:10 --zoom 3:3.4"),
    "berries-on-white": ("berries", f"blend=3 --look solid --palette botanic {ALONE} --turn 0:110 --tilt 25:10 --zoom 3:3.4"),
    "molecule-glass": ("molecule", "--look glass --palette lava --follow --no-frame --samples 2 --turn 0:90 --tilt 20:10 --zoom 2.6:3"),
    "tubes-solid": ("tubes", "--look solid --palette dusk --no-frame --samples 2 --turn 0:60 --tilt 30:12 --zoom 1.3:1.6"),
    "balls-in-a-box": ("balls", "--look solid --palette lava --no-frame --samples 2 --turn 20:80 --zoom 1.2:1.3"),
    "divider-0474-solid": ("divider-0474", "--look solid --palette abyss --endless --fog 45 --samples 2 --turn 0:60 --tilt 20:25 --zoom 2.4:2"),
}


def plan():
    """name -> (first picture of the take, first picture that is all its own, pictures, pictures of the fade before it)"""
    result, bar, names = {}, 0, list(TAKES)
    fades = [round(float(options(n)[0].get("fade", FADE)) * FPS / 2) * 2 for n in names] + [0]
    starts = []
    for name in names:
        starts.append(0 if bar == 0 else round((FIRST_BAR + bar * BAR) * FPS))
        bar += TAKES[name][1]
    starts.append(round(END * FPS))
    if bar != BARS + 4: raise SystemExit(f"the takes fill {bar} bars instead of {BARS + 4}")
    for i, name in enumerate(names):
        first = starts[i] - (fades[i] // 2 if i else 0)
        result[name] = (first, starts[i], starts[i + 1] + fades[i + 1] // 2 - first, fades[i] if i else 0)
    return result


def options(name): return split(({**TAKES, **EXTRAS})[name][5])


def split(text):
    words = text.split()
    own = dict(w.split("=") for w in words if "=" in w and not w.startswith("-"))
    return own, [w for w in words if w.startswith("-") or "=" not in w]


def simulate(name, work, pictures, few=None):
    """Runs the world of a take and saves the states that its pictures need, or a few of them. Returns the run, and whether pictures lie between its states."""
    recipe, _, scale, start, pace, _ = ({**TAKES, **EXTRAS})[name]
    own, _ = options(name)
    file = ROOT / "recipes" / f"{recipe}.json"
    content = json.loads(file.read_text(encoding="utf-8"))
    dt, blend = float(own.get("dt", content["world"]["dt"])), int(own.get("blend", 1))
    # At every rate the film shows the same runs, step by step, because the cameras are aimed at them: with shorter steps some creatures take
    # another course. Where a picture falls between two states, both are mixed.
    between = "between" in own
    apart = pace / dt if between else max(1, round(pace / dt))  # steps between pictures at 30 a second
    per = 1 if between else max(1, apart // blend)  # steps between states
    apart *= 30 / FPS
    if not between and apart % per:
        if blend == 1 and apart == int(apart): per = int(apart)
        else: between, per = True, 1 if blend == 1 else per
    shown = round(apart * (pictures - 1)) + (blend - 1) * per if between else int(apart) * pictures  # the last mean needs its states too
    first, steps = round(start / dt), round(start / dt) + shown
    if few: per, scale, blend = shown // few, min(scale, few_scale(content)), 1
    look = int(own.get("track", round(1 / dt)))  # the camera knows the creature's place until the last look at it
    run = work / "runs" / f"{name}-{scale}-{dt}-{first}-{per}-{steps}"
    if not (run / "states" / f"{steps:08}.npz").exists():
        ka("run", file, *body(content), "--scale", scale, "--steps", math.ceil(steps / look) * look, "--states-every", per, "--states-from", first, "--set", f"world.dt={dt}", *(["--track-every", own["track"]] if "track" in own else []), "--out", run, "--force")
        for state in (run / "states").glob("*.npz"):
            if int(state.stem) > steps: state.unlink()
    return run, between


def full(work, names):
    """Draws takes and their alternatives in full size. Two at a time: while one draws, the other can simulate or encode."""
    timing = plan()
    (work / "takes").mkdir(parents=True, exist_ok=True)
    (work / "alternatives").mkdir(exist_ok=True)
    def one(name):
        pictures = timing[name][2] if name in TAKES else round(EXTRAS[name][1] * BAR * FPS)
        wanted = [(work / "takes" / f"{name}.mp4", TAKES[name][5], 10) if name in TAKES else (work / "alternatives" / f"{name}.mp4", EXTRAS[name][5], 17)] + [(work / "alternatives" / f"{n}.mp4", look, 17) for n, (take, look) in ALTERNATIVES.items() if take == name]
        wanted = [w for w in wanted if not w[0].exists()]
        if not wanted: return
        run, between = simulate(name, work, pictures)
        for clip, look, quality in wanted:
            own, look = split(look)
            unfinished = clip.with_name("unfinished-" + clip.name)
            ka("render", run, "--frames", pictures, "--blend", own.get("blend", 1), *(["--between"] if between else []), "--out", unfinished, "--force", "--fps", FPS, "--width", WIDTH, "--height", HEIGHT, "--quality", quality, *look)
            unfinished.replace(clip)
            print(clip.stem, flush=True)
        shutil.rmtree(run / "states")  # up to 5 GB
    with ThreadPoolExecutor(2) as pool: jobs = {name: pool.submit(one, name) for name in names}
    failed = [f"{name}: {job.exception()}" for name, job in jobs.items() if job.exception()]
    if failed: raise SystemExit("\n".join(failed))


def cut(work, music, out):
    import numpy as np
    timing = plan()
    texts = [np.asarray(page()).astype(np.float32) for page in (title, credits)]
    total = round(END * FPS)
    # the parts of the music overlap a little where they are joined, just before the beat
    parts, start, joint, early = [], 0, 0.03, 0.02
    for end, back in JUMPS:
        parts.append((start, FIRST_BAR + end * BAR - early + joint / 2))
        start = FIRST_BAR + back * BAR - early - joint / 2
    parts.append((start, 1000))
    sound = "".join(f"[1:a]atrim={max(a, 0)}:{b},asetpts=PTS-STARTPTS[p{i}];" for i, (a, b) in enumerate(parts))
    last = "p0"
    for i in range(1, len(parts)):
        sound += f"[{last}][p{i}]acrossfade=d={joint}:c1=qsin:c2=qsin[m{i}];"
        last = f"m{i}"
    film = subprocess.Popen([FFMPEG, "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{WIDTH}x{HEIGHT}", "-r", str(FPS), "-i", "-", "-i", str(music),
        "-filter_complex", f"[0:v]scale=out_color_matrix=bt709:out_range=tv[v];{sound}[{last}]volume={QUIETER}dB,apad[a]", "-map", "[v]", "-map", "[a]", "-frames:v", str(total), "-shortest",
        "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-c:v", "libx264", "-preset", "slow", "-crf", "17", "-pix_fmt", "yuv420p",
        "-c:a", "aac", "-b:a", "256k", "-movflags", "+faststart", str(out)], stdin=subprocess.PIPE)
    kept, position = [], 0  # the pictures of the take before that overlap with this one
    names = list(timing)
    for i, name in enumerate(names):
        first, _, length, fade = timing[name]
        assert first == position, name
        after = timing[names[i + 1]][3] if i + 1 < len(names) else 0
        source = subprocess.Popen([FFMPEG, "-v", "error", "-i", str(work / "takes" / f"{name}.mp4"), "-f", "rawvideo", "-vf", "scale=in_color_matrix=bt709:in_range=tv", "-pix_fmt", "rgb24", "-"], stdout=subprocess.PIPE)
        coming = []
        for n in range(length):
            data = source.stdout.read(WIDTH * HEIGHT * 3)
            if len(data) != WIDTH * HEIGHT * 3: raise SystemExit(f"{name} has only {n} pictures of {length}")
            if n >= length - after: coming.append(data); continue
            if n < fade:
                share = (n + 1) / (fade + 1)
                share = share * share * (3 - 2 * share)
                old, new = (np.frombuffer(d, np.uint8).astype(np.float32) for d in (kept[n], data))
                data = (old + (new - old) * share + 0.5).astype(np.uint8).tobytes()
            for text, moment in zip(texts, (opening, ending)): data = with_text(data, text, *moment(position / FPS))
            film.stdin.write(data)
            position += 1
        if source.stdout.read(1): raise SystemExit(f"{name} has more pictures than {length}")
        source.wait()
        kept = coming
    film.stdin.close()
    if film.wait() or position != total: raise SystemExit(f"the film failed after {position} of {total} pictures")


# The title stands over the first take, which is faint until the text fades. Times in seconds.
TITLE = ("Claude Re-invents Smooth Life", "Conway’s Game of Life generalized to real numbers and 3D")
TITLE_FONTS = os.environ.get("KA_FONTS", "C:/Windows/Fonts/seguisb.ttf;C:/Windows/Fonts/segoeui.ttf").split(";")  # of the first and the second line
FAINT = 0.17
# The end card in the same way; seconds before the end, the later moment first.
CREDITS = ("github.com/panjanek/kernel-automata", f"All {len(TAKES)} recipes of this film and the program that runs them", "Music: “Push Thru” by The Grey Room / Golden Palms")
DIMMED, CARD_IN, GONE = (5.6, 7.2), (5.2, 6.4), (0.1, 1.3)
PICTURE_IN, TEXT_IN, TEXT_OUT, BRIGHT = (0, 1), (0.6, 1.8), (FIRST_BAR + 2 * BAR - 1, FIRST_BAR + 2 * BAR), (FIRST_BAR + 2 * BAR, FIRST_BAR + 3 * BAR)


def lines(*rows):
    """Centred lines of text on a transparent picture: text, font, height of the font, place from the top, opacity."""
    from PIL import Image, ImageDraw, ImageFont
    fine = 3  # drawn larger, for smooth edges
    page = Image.new("RGBA", (WIDTH * fine, HEIGHT * fine), (255, 255, 255, 0))
    draw = ImageDraw.Draw(page)
    for text, font, size, y, light in rows:
        draw.text((page.width / 2, y * page.height), text, font=ImageFont.truetype(font, round(size * page.height)), fill=(255, 255, 255, light), anchor="ms")
    return page.resize((WIDTH, HEIGHT), Image.LANCZOS)


def title(): return lines((TITLE[0], TITLE_FONTS[0], 0.108, 0.485, 255), (TITLE[1], TITLE_FONTS[1], 0.048, 0.59, 235))


def credits(): return lines((CREDITS[0], TITLE_FONTS[0], 0.07, 0.48, 255), (CREDITS[1], TITLE_FONTS[1], 0.04, 0.56, 235), (CREDITS[2], TITLE_FONTS[1], 0.034, 0.68, 200))


def part(second, start, end):
    """0 before the start, 1 after the end, and a smooth way between them."""
    t = min(1, max(0, (second - start) / (end - start)))
    return t * t * (3 - 2 * t)


def opening(second):
    """How bright the picture and how strong the title is, so many seconds after the start."""
    return FAINT * part(second, *PICTURE_IN) + (1 - FAINT) * part(second, *BRIGHT), part(second, *TEXT_IN) - part(second, *TEXT_OUT)


def ending(second):
    """The same for the end card. The last picture is black."""
    left = END - second - 1 / FPS
    gone = 1 - part(left, *GONE)
    return (1 - (1 - FAINT) * (1 - part(left, *DIMMED))) * (1 - gone), (1 - part(left, *CARD_IN)) * (1 - gone)


def with_text(data, text, light, strength):
    import numpy as np
    if light == 1 and strength == 0: return data
    share = text[..., 3:] / 255 * strength
    return (np.frombuffer(data, np.uint8).reshape(HEIGHT, WIDTH, 3) * light * (1 - share) + text[..., :3] * share + 0.5).astype(np.uint8).tobytes()


def few_scale(content): return 1 if len(content["world"]["size"]) == 3 else 2


def preview(work, sheet, names, count=5):
    from PIL import Image, ImageDraw
    timing = plan()
    def one(name):
        run, _ = simulate(name, work, timing[name][2], few=count)
        out = work / "preview" / name
        shutil.rmtree(out, ignore_errors=True)
        look = [w for w in options(name)[1]]
        ka("render", run, "--frames", count, "--out", out, "--width", 480, "--height", 270, *look)
        return [Image.open(p).convert("RGB") for p in sorted(out.glob("*.png"))]
    with ThreadPoolExecutor(4) as pool: rows = list(pool.map(one, names))
    page = Image.new("RGB", (count * 384, len(names) * 216))
    for y, row in enumerate(rows):
        for x, picture in enumerate(row): page.paste(picture.resize((382, 214), Image.LANCZOS), (x * 384, y * 216))
        ImageDraw.Draw(page).text((6, y * 216 + 4), names[y], fill="white")
    page.save(sheet)


def ka(*args):
    done = subprocess.run([KA, *map(str, args)], capture_output=True, text=True, encoding="utf-8")
    if done.returncode: raise SystemExit(f"ka {' '.join(map(str, args))}: {done.stderr.strip()[-600:]}")


def screenplay():
    clock = lambda pictures: f"{int(pictures / FPS // 60)}:{pictures / FPS % 60:04.1f}"
    for number, (name, (_, start, length, _)) in enumerate(plan().items(), 1):
        print(f"| {number} | {clock(start)} | {TAKES[name][1]} | `{TAKES[name][0]}` |")


def text_page(work, out, take, page, second, moment):
    """One picture of a take with its text, this many seconds after the start of the take."""
    import numpy as np
    from PIL import Image
    data = subprocess.run([FFMPEG, "-v", "error", "-ss", str(second), "-i", str(work / "takes" / f"{take}.mp4"), "-frames:v", "1", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"], capture_output=True, check=True).stdout
    Image.frombytes("RGB", (WIDTH, HEIGHT), with_text(data, np.asarray(page()).astype(np.float32), *moment)).save(out)


def chosen(names):
    unknown = [n for n in names if n not in TAKES and n not in EXTRAS]
    if unknown: raise SystemExit(f"no take is called {', '.join(unknown)}")
    return names or list(TAKES)


if __name__ == "__main__":
    match sys.argv[1:]:
        case ["preview", work, sheet, *names]: preview(Path(work), sheet, chosen(names))
        case ["title", work, out]: text_page(Path(work), out, list(TAKES)[0], title, 3.5, opening(3.5))
        case ["credits", work, out]: text_page(Path(work), out, list(TAKES)[-1], credits, END - 3 - plan()[list(TAKES)[-1]][0] / FPS, ending(END - 3))
        case ["screenplay"]: screenplay()
        case ["takes", work, *names]: full(Path(work), chosen(names) if names else [*TAKES, *EXTRAS])
        case ["cut", work, music, out]: cut(Path(work), Path(music), Path(out))
        case _: raise SystemExit(__doc__)
