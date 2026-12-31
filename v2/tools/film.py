"""Makes the film: 40 takes, cut to the bars of the music.

  python tools/film.py preview WORK SHEET.png [take ...]    a few small pictures of every take
  python tools/film.py takes WORK [take ...]                every take in full size (WORK/takes), and other ways to draw it (WORK/alternatives)
  python tools/film.py cut WORK MUSIC OUT.mp4               joins the takes and the music
  python tools/film.py screenplay                           when which pattern is seen

Finished takes are not made again. KA_EXE names the program and KA_FFMPEG ffmpeg. KA_FILM is the size and rate of the film, for example
3840x2160x60; use a WORK folder of its own for each. A take is a run that saves a state for every
picture, up to 5 GB, which are deleted when it is drawn.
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
ALONE = "--follow --no-frame --samples 2"

# name: recipe, bars of music, pixels per unit, time in the world at the start, time per picture at 30 pictures a second, options
# options may hold dt=V (another time step), track=N (steps between looks at the creature, for those that run in
# circles), blend=N (every picture is the mean of N states), keep=1 (never shorten the time step) and fade=S (seconds of
# the cross-fade before it)
TAKES = {
    # quiet beginning
    "medusa": ("tired/medusa", 4, 4, 20, 0.2, f"{RELIEF} --palette abyss --follow --turn 0:0:25:70 --tilt 90:90:45:18 --bar-height 0.3:0.3:9:11 --zoom 1.2:1.3:1.5:1.9"),
    "arch": ("found/glider-0514", 2, 4, 40, 0.1, f"{RELIEF} --palette aurora --follow --turn -20:40 --tilt 45:22 --bar-height 9 --zoom 2.8:3.4"),
    "flower": ("formulas/flower", 2, 4, 60, 0.3, f"{RELIEF} --palette gold --follow --turn 0:50 --tilt 65:30 --bar-height 9 --zoom 3:3.6"),
    # drums: single creatures on the move
    "beetle": ("tired/beetle", 2, 4, 40, 0.2, "--palette lava --follow --zoom 2.4:3"),
    "glider-meets-spinner": ("collisions/glider-meets-spinner", 2, 4, 34, 0.2, "--palette neon --at 138,99:154,147 --zoom 1.3:1.65"),
    "divider-that-stopped": ("chiral/divider-that-stopped", 2, 4, 40, 0.1, "track=2 --palette dusk --follow --zoom 1.9"),
    "satellites": ("colours/swirls-plus-0090", 2, 4, 40, 0.1, "--palette abyss --follow --zoom 3.4:2.8"),
    # all instruments: crowds
    "mitosis": ("from-v1/mitosis", 2, 2, 60, 0.5, "fade=0.2 --bars square --bar-size 1 --palette dusk --turn 0:40 --tilt 60:16 --bar-height 9 --zoom 2.2:3.2"),
    "ragged-cells": ("found/divider-0113", 2, 4, 40, 0.3, "--palette neon --at 158,146:135,128 --zoom 2:1.25"),
    "hexagon-cells": ("found/divider-1325", 2, 4, 60, 0.3, f"{RELIEF} --palette aurora --turn 10:50 --tilt 50:22 --bar-height 9 --zoom 1.8:2.4"),
    "two-make-many": ("collisions/two-make-many", 2, 2, 40, 0.9, "blend=9 --palette lava --zoom 3.4:2:1.1"),
    "clock": ("tired/clock", 2, 4, 50, 0.3, "--palette gold --at 104,96:112,96 --zoom 2.2:1.5"),
    "herd": ("tired/herd", 2, 2, 200, 0.6, "--bars round --bar-size 1 --samples 2 --palette neon --turn 20:50 --tilt 35:16 --bar-height 8 --zoom 2.4:3.4"),
    "formation": ("collisions/formation", 2, 2, 200, 0.5, "--bars smooth --lines 32 --samples 2 --palette abyss --turn 0:15 --tilt 60:38 --bar-height 12 --zoom 1.1:1.3 --at 395,240:420,240"),
    "five-species": ("species/five-in-a-circle", 2, 2, 60, 1.2, "blend=4 --palette neon --zoom 2:1.3"),
    "centipede": ("tired/centipede", 2, 4, 40, 0.1, "dt=0.05 blend=4 --palette lava --follow --zoom 1.9:1.6"),
    "ladder": ("tired/ladder", 2, 4, 40, 0.1, f"{RELIEF} --palette abyss --follow --turn 10:60 --tilt 40:20 --bar-height 9 --zoom 1.6:2"),
    "snakes": ("from-v1/snakes", 2, 2, 60, 0.5, "--bars round --bar-size 1 --samples 2 --palette aurora --turn 10:40 --tilt 34:16 --bar-height 9 --zoom 2.2:3.2"),
    "holed-worms": ("from-v1/ch3-worms2", 2, 2, 100, 0.6, "--palette dusk --zoom 2:1.4"),
    # the quiet middle: three dimensions
    "ball": ("volume-found/glider-0154", 2, 2, 20, 0.1, f"fade=1 --look solid --palette abyss {ALONE} --turn 25:95 --tilt 22:15 --zoom 2.6:3"),
    "molecule": ("tired/molecule", 3, 2, 30, 0.1, f"fade=1 --look solid --palette lava {ALONE} --turn 0:90 --tilt 20:10 --zoom 2.6:3"),
    "hooded-ball": ("tired/hooded-ball", 3, 2, 30, 0.1, f"fade=1 --look soft --palette dusk {ALONE} --turn 0:90 --tilt 15:25 --zoom 3.2:3.8"),
    "berries": ("tired/berries", 3, 2, 20, 0.1, f"fade=1 blend=3 keep=1 --look solid --palette neon {ALONE} --turn 0:110 --tilt 25:10 --zoom 3:3.4"),
    "folding-ring": ("volume-shapes/folding-ring", 3, 1, 20, 0.5, "fade=1 --look solid --palette abyss --no-frame --samples 2 --turn -10:20:60 --tilt 8:20:25 --zoom 2.2:1.4:1.25"),
    "beehive": ("tired/beehive", 2, 2, 30, 0.1, f"fade=1 --look solid --palette gold {ALONE} --turn 0:70 --tilt 20:35 --zoom 2.4:2.8"),
    # all instruments again
    "stingray": ("tired/stingray", 2, 4, 40, 0.1, f"fade=0.2 {RELIEF} --palette dusk --follow --turn 0:50 --tilt 50:24 --bar-height 13 --zoom 1.2:1.6"),
    "divider-3d": ("volume/divider", 2, 2, 97, 0.2, "--look solid --palette lava --endless --fog 45 --samples 2 --at 24,40.2,15.7 --turn 0:60 --tilt 20:25 --zoom 2.4:1.6"),
    "open-mouth": ("volume-found/spinner-0438", 1, 2, 30, 0.1, f"--look solid --palette aurora {ALONE} --turn 0:60 --tilt 10:30 --zoom 2.6"),
    "snail": ("tired/snail", 1, 2, 30, 0.1, f"--look solid --palette abyss {ALONE} --turn 10:60 --tilt 12:25 --zoom 2.4"),
    "brain": ("volume-found/worm-1203", 1, 2, 20, 0.1, f"blend=2 --look solid --palette dusk {ALONE} --turn 0:60 --tilt 25:10 --zoom 3.4"),
    "bowls": ("tired/bowls", 1, 2, 60, 0.2, "--look solid --palette aurora --endless --samples 2 --turn 0:30 --tilt 20:30 --zoom 1.3:1.5"),
    "bells": ("tired/bells", 2, 2, 24, 0.3, "blend=3 --look solid --endless --palette dusk --turn 30:70 --tilt 20 --zoom 2:1.2:0.9"),
    "two-crowns": ("tired/two-crowns", 2, 4, 40, 0.2, f"{RELIEF} --palette lava --follow --turn 0:50 --tilt 45:22 --bar-height 11 --zoom 1.3:1.6"),
    "divider-0474": ("volume-found/divider-0474", 2, 2, 2, 0.2, "--look glass --palette abyss --endless --fog 45 --samples 2 --turn 0:60 --tilt 20:25 --zoom 2.4:2"),
    "frill": ("tired/frill", 2, 4, 40, 0.2, f"{RELIEF} --palette aurora --follow --turn 0:50 --tilt 50:22 --bar-height 11 --zoom 1.3:1.7"),
    "tubes": ("volume/tubes", 2, 4, 60, 0.6, "--look soft --palette dusk --no-frame --samples 2 --turn 0:60 --tilt 30:12 --zoom 1.3:1.6"),
    "wreath": ("formulas/wreath", 2, 4, 40, 0.1, f"{RELIEF} --palette gold --follow --turn 0:60 --tilt 60:28 --bar-height 9 --zoom 2.2:2.8"),
    "wakes": ("trails/worms-with-a-wake", 2, 1, 200, 1, "--bars smooth --lines 32 --samples 2 --palette neon --turn 0:40 --tilt 55:22 --bar-height 9 --zoom 1.5:2.2"),
    "balls": ("tired/balls", 2, 2, 12, 0.3, "dt=0.05 --look solid --palette lava --endless --fog 60 --samples 2 --turn 10:50 --tilt 15:25 --zoom 1.7:1.35"),
    # the last chord: back to the flat picture
    "crown": ("tired/crown", 4, 4, 40, 0.1, f"{RELIEF} --palette abyss --follow --turn 60:20:0:0 --tilt 18:40:90:90 --bar-height 11:9:0.3:0.3 --zoom 1.7:1.4:1.2:1"),
}
FADE = 0.4  # seconds

# Clips of their own with other worlds than the film shows, as in TAKES.
EXTRAS = {
    "hooded-ball-fine": ("tired/hooded-ball", 2, 4, 30, 0.1, f"--look solid --palette dusk {ALONE} --turn 20:80 --tilt 20:25 --zoom 3.2:3.6"),
    "one-bell": ("tired/bells", 2, 2, 4, 0.1, "--look solid --palette dusk --endless --fog 40 --follow --samples 2 --turn 30:80 --tilt 20 --zoom 2.8:2.2"),
}

# The same worlds drawn in another way, as clips of their own. name: take, options of ka render
ALTERNATIVES = {
    "medusa-in-fog": ("medusa", f"{RELIEF} --palette abyss --follow --turn 0:0:25:70 --tilt 90:90:45:18 --bar-height 0.3:0.3:9:11 --zoom 1.2:1.3:1.5:1.9 --fog 150"),
    "medusa-depth-blur": ("medusa", "--bars smooth --lines 16 --palette dusk --follow --turn 0:70 --tilt 35:14 --bar-height 11 --zoom 1.5:2 --blur 1.5 --samples 4"),
    "stingray-flat": ("stingray", "--palette dusk --follow --zoom 1:1.15"),
    "frill-flat": ("frill", "--palette aurora --follow --zoom 1.3:1.6"),
    "wreath-flat": ("wreath", "--palette gold --follow --zoom 2.6:3"),
    "centipede-landscape": ("centipede", f"blend=4 {RELIEF} --palette lava --follow --turn 20:60 --tilt 40:22 --bar-height 9 --zoom 1.8:2.2"),
    "holed-worms-landscape": ("holed-worms", "--bars smooth --lines 32 --samples 2 --palette dusk --turn 0:40 --tilt 55:20 --bar-height 8 --zoom 2:3"),
    "herd-on-white": ("herd", "--bars round --bar-size 1 --samples 2 --palette botanic --turn 20:50 --tilt 35:16 --bar-height 8 --zoom 2.4:3.4"),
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
    """Runs the world of a take and saves the states that its pictures need, or a few of them."""
    recipe, _, scale, start, pace, _ = ({**TAKES, **EXTRAS})[name]
    own, _ = options(name)
    file = ROOT / "recipes" / f"{recipe}.json"
    content = json.loads(file.read_text(encoding="utf-8"))
    dt, blend = float(own.get("dt", content["world"]["dt"])), int(own.get("blend", 1))
    pace *= 30 / FPS
    stride = max(1, round(pace / dt))  # steps between pictures
    if FPS > 30 and "keep" not in own:  # shorter steps for more pictures; the creatures stay the same, except those with keep=1
        stride = max(1, math.ceil(pace / dt - 1e-6))
        dt = round(pace / stride, 6)
    per = max(1, stride // blend)  # steps between states; slow takes use a state for more than one picture
    shown = stride * pictures if pace >= dt else round(pace / dt * pictures)  # steps in the take
    first, steps = round(start / dt), round(start / dt) + shown
    if few: per, scale, blend = shown // few, min(scale, few_scale(content)), 1
    run = work / "runs" / f"{name}-{scale}-{dt}-{first}-{per}-{steps}"
    if not (run / "states" / f"{steps:08}.npz").exists():
        ka("run", file, *body(content), "--scale", scale, "--steps", steps, "--states-every", per, "--states-from", first, "--set", f"world.dt={dt}", *(["--track-every", own["track"]] if "track" in own else []), "--out", run, "--force")
    return run, blend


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
        run, _ = simulate(name, work, pictures)
        for clip, look, quality in wanted:
            own, look = split(look)
            unfinished = clip.with_name("unfinished-" + clip.name)
            ka("render", run, "--frames", pictures, "--blend", own.get("blend", 1), "--out", unfinished, "--force", "--fps", FPS, "--width", WIDTH, "--height", HEIGHT, "--quality", quality, *look)
            unfinished.replace(clip)
            print(clip.stem, flush=True)
        shutil.rmtree(run / "states")  # up to 5 GB
    with ThreadPoolExecutor(2) as pool: jobs = {name: pool.submit(one, name) for name in names}
    failed = [f"{name}: {job.exception()}" for name, job in jobs.items() if job.exception()]
    if failed: raise SystemExit("\n".join(failed))


def cut(work, music, out):
    import numpy as np
    timing, shape = plan(), (HEIGHT, WIDTH, 3)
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
            left = total - position
            if left <= 2.5 * FPS:  # the end fades to black
                data = (np.frombuffer(data, np.uint8) * (max(left - 1, 0) / (2.5 * FPS))).astype(np.uint8).tobytes()
            film.stdin.write(data)
            position += 1
        if source.stdout.read(1): raise SystemExit(f"{name} has more pictures than {length}")
        source.wait()
        kept = coming
    film.stdin.close()
    if film.wait() or position != total: raise SystemExit(f"the film failed after {position} of {total} pictures")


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


def chosen(names):
    unknown = [n for n in names if n not in TAKES and n not in EXTRAS]
    if unknown: raise SystemExit(f"no take is called {', '.join(unknown)}")
    return names or list(TAKES)


if __name__ == "__main__":
    match sys.argv[1:]:
        case ["preview", work, sheet, *names]: preview(Path(work), sheet, chosen(names))
        case ["screenplay"]: screenplay()
        case ["takes", work, *names]: full(Path(work), chosen(names) if names else [*TAKES, *EXTRAS])
        case ["cut", work, music, out]: cut(Path(work), Path(music), Path(out))
        case _: raise SystemExit(__doc__)
