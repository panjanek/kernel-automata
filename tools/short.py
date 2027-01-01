"""Cuts upright shorts (1080 x 1920) out of the finished takes of the film, on the beats of a faster song.

  python tools/short.py sheet WORK VERSION SHEET.png        three small pictures of every shot
  python tools/short.py cut WORK MUSIC VERSION OUT.mp4       the short; VERSION is one of VERSIONS below

WORK is the folder of film.py with the takes in 3840x2160x60. KA_FFMPEG names ffmpeg. KA_SHORT_FPS=30 halves the pictures.
Finished shots are kept in WORK/shots and not made again, so that a change of one shot takes seconds.
"""
import hashlib, json, os, subprocess, sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

FFMPEG = os.environ.get("KA_FFMPEG", "ffmpeg")
FPS = int(os.environ.get("KA_SHORT_FPS", 60))
TAKE_W, TAKE_H, TAKE_FPS = 3840, 2160, 60
W, H = 1080, 1920
FONT = os.environ.get("KA_SHORT_FONT", "C:/Windows/Fonts/seguibl.ttf")

# "PTSD" by Next Route has 130 beats a minute. Its first beat comes after 0.04 s. Bar 16 begins the intense part; bars 27 and 35 are pauses,
# each with a drop after it. The short starts two beats before bar 16 and lasts 22 bars, so that it can begin again without a seam.
BEAT, FIRST_BEAT = 60 / 130, 0.04
START_BEAT, BEATS = 15 * 4 + 2, 88
QUIETER = -8  # dB; the song is about -6 LUFS, the platforms play -14
DROPS = (50, 82)  # beats of the short


def shot(beats, take, t, speed=1, x=0.5, y=0.5, z=(1, 1.08), **more):
    """A part of a take, from its second t on. x, y: the middle of the window in the take; z: 1 shows its full height, more is nearer, less goes on with the
    colour of the edge (only for creatures on a plain ground). Two values are the start and the end of a movement.
    more: punch=V how much nearer the first picture is, calm=1 no beats, dark=V darker"""
    return dict(beats=beats, take=take, t=t, speed=speed, x=x, y=y, z=z, **more)


def title(start, end, *rows, **more):
    """Rows of text: the text, its size, the beat on which it comes, and more space above it if wanted."""
    return dict(start=start, end=end, rows=rows, **more)


# The same place and size for round creatures, so that they seem to turn into each other.
def flat_rounds(beats, names, **more):
    places = {"medusas": (3, .492, .48, 1), "wreaths": (.9, .506, .5, 1), "flowers": (.5, .495, .5, 1.02), "crowns": (8.5, .508, .49, 1.06), "holed-worms": (5.2, .49, .51, 1.25),
              "spinner": (.05, .523, .52, 1.06), "beetles": (9.4, .511, .595, 1.26), "dividers": (.5, .425, .6, 1.24), "stingrays": (2.3, .469, .465, 1.4)}
    takes = {"spinner": "glider-meets-spinner", "dividers": "dividers-that-stopped"}
    return [shot(beats, takes.get(n, n), places[n][0], x=places[n][1], y=places[n][2], z=(places[n][3], places[n][3] * 1.05), **more) for n in names]


def balls(beats, names, speed=2, size=1, other=False, **more):
    places = {"snail": (.9, .54, .46, 1.06), "molecule": (3, .5, .51, 1), "berries": (2.6, .485, .505, .9), "beehive": (3.6, .5, .495, .88), "brain": (1.2, .51, .505, .84),
              "three-balls": (5.9, .497, .503, 1), "two-mouths": (2.55, .489, .45, 1.06), "divider-3d": (.6, .506, .49, 1.28)}
    if other: places = {n: ({"snail": 2, "molecule": .6, "berries": .4, "beehive": .5, "brain": .15, "three-balls": 5.5, "two-mouths": 2.1, "divider-3d": .1}[n], *p[1:]) for n, p in places.items()}  # other moments
    return [shot(beats, n, places[n][0], speed=speed if n not in ("three-balls", "two-mouths") else 1, x=places[n][1], y=places[n][2], z=(places[n][3] * size, places[n][3] * size * 1.06), **more) for n in names]


VERSIONS = {
    # everything: flat worlds, landscapes, volumes
    "mix": dict(shots=[
        shot(2, "brain", 1.0, x=.51, y=.505, z=(1.5, .84), punch=0),
        shot(2, "berries", 2.0, 2, y=.40, x=.485, z=(.84, .88)), shot(2, "beehive", 2.6, 2, y=.39, z=(.84, .88)), shot(2, "snail", .5, 2, x=.53, y=.37, z=(.98, 1.02)),
        shot(2, "hexagon-cells", .6, 2, x=(.30, .36)), shot(2, "beetles", 7.0, 1, x=(.5, .54)), shot(2, "divider-3d", 2.0, 2, x=.5, z=(1.05, 1)), shot(2, "five-species", .5, 2, x=(.6, .5)),
        shot(2, "centipedes", .2, 2, x=.5, z=(1.05, 1.15)), shot(2, "bells", .1, 2, x=(.42, .5)), shot(2, "ragged-cells", 3.9, 1, x=(.4, .5)), shot(2, "snakes", 1.0, 2, x=(.35, .5)),
        shot(2, "two-make-many", 2.9, 2, x=.5, z=(1.3, 1)),
        *flat_rounds(1, ["medusas", "wreaths", "crowns", "flowers", "holed-worms", "spinner", "dividers", "beetles"]),
        shot(2, "tubes", 3.4, 2, x=(.46, .54), z=(1.05, 1.15)), shot(2, "crowns-multiply", 3.5, 2, x=.5), shot(2, "formation", 1.0, 2, x=(.56, .5)), shot(2, "divider-0474", 2.5, 2, x=(.42, .40), z=(1, 1.05)),
        shot(2, "wakes", 1.0, 2, x=(.4, .5)),
        shot(2, "mitosis", 3.2, 2, x=(.5, .45)),
        shot(4, "folding-ring", 8.4, 1, x=(.5, .55), z=(1.1, 1), calm=1, dark=.12),
        shot(2, "three-balls", 5.35, 1, x=.5, z=(.95, 1.05)),
        *balls(1, ["beehive", "snail", "molecule", "berries", "two-mouths", "brain"]),
        shot(2, "bells", 2.9, 2, x=(.5, .58)), shot(2, "hexagon-cells", 3.8, 2, x=(.5, .44)), shot(2, "ladders", .2, 2, x=(.42, .5), z=(1.1, 1)), shot(2, "balls", 1.0, 2, x=.5, z=(1.25, 1)),
        *flat_rounds(.5, ["wreaths", "medusas", "stingrays", "crowns"]),
        shot(2, "crowns-multiply", 4.5, 1, x=.55), shot(2, "herd", 4.4, 1, x=(.5, .45)), shot(2, "two-make-many", 3.8, 2, x=.5, z=(1, 1.15)),
        shot(2, "tubes", 7.6, 2, x=(.55, .48), z=(1.05, 1.15)), shot(2, "stingrays", 1.3, 2, x=(.44, .47), y=.47, z=(1.1, 1.25)),
        shot(4, "divider-3d", 2.6, 1, x=.5, z=(1, 1.1), calm=1),
        shot(2, "balls", 3.9, 2, x=.5, z=(1, 1.3)), shot(2, "beetles", 8.6, 2, x=.51, y=.55, z=(1.12, 1.2)),
        shot(2, "brain", 1.0 - 2 * BEAT, x=.51, y=.505, z=(.84, 1.5), punch=0),
    ], texts=[title(2, 7.6, ("artificial", 200, 2), ("life", 200, 3, -18), ("by Claude", 108, 4, 26), top=300)]),

    # only creatures with three dimensions, longer shots
    "3d": dict(shots=[
        shot(2, "three-balls", 5.45, 1, x=.498, y=.503, z=(1.15, 1.05), punch=0),
        shot(3, "berries", .5, 2, x=.485, y=.40, z=(.84, .92)), shot(3, "molecule", 1.0, 2, y=.39, z=(.94, 1)),
        shot(4, "divider-3d", 1.3, 2, x=.5, z=(1.08, 1)), shot(4, "bells", .05, 2, x=(.42, .55)),
        shot(2, "beehive", .5, 2, z=(.9, 1)), shot(2, "brain", .2, 2, x=.51, z=(.9, 1)), shot(2, "two-mouths", 1.9, 1, x=(.56, .5), y=.48, z=(1, 1.1)), shot(2, "snail", 1.15, 2, x=.53, y=.47, z=(1.05, 1.15)),
        shot(4, "tubes", 2.4, 2, x=(.47, .53), z=(1.02, 1.14)), shot(4, "divider-0474", 2.0, 2, x=(.42, .38), z=(1, 1.05)),
        *balls(1, ["berries", "beehive", "snail", "molecule", "brain", "three-balls", "divider-3d", "two-mouths"]),
        shot(4, "balls", .5, 2, x=.5, z=(1.3, 1)), shot(2, "molecule", 4.2, 2, z=(1, 1.2)),
        shot(4, "folding-ring", 8.4, 1, x=(.5, .55), z=(1.1, 1), calm=1, dark=.12),
        shot(2, "balls", 3.9, 2, x=.5, z=(1, 1.3)), shot(2, "bells", 2.6, 2, x=(.5, .58)),
        shot(2, "divider-3d", .2, 2, x=.506, y=.49, z=(1.28, 1.1)), shot(2, "snail", .05, 2, x=.54, y=.47, z=(1.3, 1.05)), shot(4, "tubes", 7.0, 2, x=(.55, .48), z=(1.05, 1.15)),
        *balls(1, ["brain", "snail", "berries", "two-mouths", "beehive", "molecule"], other=True),
        shot(2, "divider-0474", 4.3, 1, x=(.5, .46), z=(1, 1.08)), shot(4, "berries", 3.0, 1, x=.485, z=(.88, 1.15)), shot(4, "bells", 3.9, 1, x=(.5, .45)),
        shot(4, "two-mouths", 1.1, 1, x=(.5, .5), z=(1, 1.1), calm=1),
        shot(2, "three-balls", 4.2, 1, x=(.52, .5), z=(1, 1.1)), shot(2, "beehive", 3.8, 2, z=(.9, 1.1)),
        shot(2, "three-balls", 5.45 - 2 * BEAT, x=.498, y=.503, z=(1, 1.15), punch=0),
    ], texts=[title(2, 7.6, ("artificial", 200, 2), ("life", 420, 3, -50), ("by Claude", 108, 4, 20), top=260)]),

    # a story with few words: flat, then hills, then bodies
    "story": dict(shots=[
        shot(2, "berries", 3.9, 2, x=.485, y=.505, z=(1.5, .9), punch=0),
        shot(3, "brain", .1, 2, x=.51, y=.39, z=(.84, .9)), shot(3, "beehive", 2.2, 2, y=.39, z=(.84, .9)),
        *flat_rounds(2, ["medusas", "crowns"]), shot(2, "holed-worms", .4, 2, x=(.4, .5)), shot(2, "two-make-many", 2.9, 2, x=.5, z=(1.3, 1)),
        *flat_rounds(1, ["dividers", "flowers", "spinner", "holed-worms"]), shot(2, "medusas", 7.5, 2, x=.5, z=(1, 1.12)), shot(2, "snakes", 3.8, 2, x=.5),
        shot(4, "snakes", .2, 2, x=(.3, .5)), shot(2, "hexagon-cells", .6, 2, x=(.30, .36)), shot(2, "ragged-cells", 3.9, 1, x=(.4, .5)), shot(2, "five-species", .5, 2, x=(.6, .5)),
        shot(2, "wakes", .8, 2, x=(.4, .5)), shot(2, "beetles", 7.0, 2, x=(.5, .54)), shot(2, "crowns-multiply", 3.5, 2, x=.5), shot(2, "centipedes", 1.2, 1, x=.5, z=(1, 1.1)),
        shot(2, "formation", 1.0, 2, x=(.56, .5)), shot(2, "herd", 3.0, 2, x=(.5, .45)),
        shot(4, "folding-ring", 8.4, 1, x=(.5, .55), z=(1.1, 1), calm=1, dark=.3),
        shot(4, "divider-3d", 1.5, 2, x=.5, z=(1.08, 1)), shot(2, "three-balls", 5.2, 1, x=.5, z=(.95, 1.1)),
        *balls(1, ["molecule", "snail", "beehive", "brain"]), shot(2, "bells", .1, 2, x=(.42, .5)), shot(2, "tubes", 3.4, 2, x=(.46, .54), z=(1.05, 1.15)), shot(2, "divider-0474", 2.5, 2, x=(.42, .40), z=(1, 1.05)),
        shot(2, "two-mouths", 2.0, 1, x=(.55, .49), y=.47, z=(1, 1.15)), *balls(1, ["berries", "molecule", "snail", "three-balls"], other=True), shot(2, "balls", 1.0, 2, x=.5, z=(1.25, 1)), shot(2, "bells", 2.9, 2, x=(.5, .58)),
        shot(2, "molecule", 4.4, 1, z=(1, 1.15)),
        shot(4, "tubes", 7.4, 1, x=(.54, .49), z=(1.05, 1.1), calm=1, dark=.3),
        shot(2, "balls", 3.9, 2, x=.5, z=(1, 1.3)), shot(2, "brain", 1.15, 2, x=.51, z=(.84, 1.05)),
        shot(2, "berries", 3.9 - 2 * BEAT, 1, x=.485, y=.505, z=(.9, 1.5), punch=0),
    ], texts=[title(2, 7.6, ("artificial", 200, 2), ("life", 200, 3, -18), ("by Claude", 108, 4, 26), top=300),
              title(8, 11.7, ("it starts flat", 140, 8), top=1270), title(24, 27.7, ("then it grows", 140, 24), top=1270),
              title(46.5, 49.8, ("nobody", 180, 46.5), ("animated this", 134, 47.5, 10), top=740), title(50, 53.7, ("it’s all math", 140, 50), top=1270),
              title(78.5, 81.8, ("34 worlds", 180, 78.5), ("in the full film", 112, 79.5, 10), top=750)]),
}


def smooth(u): return u * u * (3 - 2 * u)
def between(v, u): return v[0] + (v[1] - v[0]) * u if isinstance(v, (tuple, list)) else v
def picture(beat): return round(beat * BEAT * FPS)


def window(s, start, k, count):
    """The part of the take that picture k of a shot shows: left, top, right, bottom in pixels of the take."""
    u = k / max(1, count - 1)
    x, y, z = between(s["x"], smooth(u)), between(s["y"], smooth(u)), between(s["z"], 1 - (1 - u) ** 2)
    since = k / FPS
    z *= 1 + s.get("punch", 0.1) * np.exp(-since / 0.09)  # every shot jumps in a little
    shake = 0
    if not s.get("calm"):
        beat = (start + since / BEAT) % 1 * BEAT
        if since > 0.1: z *= 1 + 0.03 * np.exp(-beat / 0.1)
        if start in DROPS:
            z *= 1 + 0.35 * np.exp(-since / 0.12)
            shake = 0.012 * np.exp(-since / 0.16)
    h = TAKE_H / z
    w = h * W / H
    cx = min(max(x * TAKE_W, w / 2), TAKE_W - w / 2) + shake * h * np.sin(since * 75)
    cy = y * TAKE_H + shake * h * np.cos(since * 61)
    if z >= 1: cy = min(max(cy, h / 2), TAKE_H - h / 2)
    return cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2


def words(texts, second):
    """The lines that are seen at this second: picture with opacity, middle, size, strength."""
    for t in texts:
        y = t["top"]
        for text, size, begin, *space in t["rows"]:
            y += sum(space)
            age, left = second - begin * BEAT, t["end"] * BEAT - second
            y += size * 0.5
            if age >= 0 and left > 0:
                grow = 1 + 0.45 * np.exp(-age / 0.045) - 0.06 * np.exp(-age / 0.16) + 0.02 * np.exp(-(second / BEAT % 1) * BEAT / 0.1)
                out = min(1, left / 0.12)
                yield text, size, (W / 2, y), grow * (1 + 0.25 * (1 - out)), min(1, age / 0.05 + 0.3) * out
            y += size * 0.5


def line(text, size, kept={}):
    if (text, size) not in kept:
        font = ImageFont.truetype(FONT, size)
        a, b, c, d = font.getbbox(text, anchor="mm")
        room = 70
        mask = Image.new("L", (c - a + 2 * room, d - b + 2 * room), 0)
        ImageDraw.Draw(mask).text((room - a, room - b), text, font=font, fill=255, anchor="mm")
        near = mask.filter(ImageFilter.MaxFilter(7)).filter(ImageFilter.GaussianBlur(5))
        wide = mask.filter(ImageFilter.GaussianBlur(26))
        shade = np.clip(np.asarray(near) / 255 * 0.75 + np.asarray(wide) / 255 * 0.7, 0, 0.9)
        light = np.asarray(mask) / 255
        # white letters over their own shadow
        opacity = light + shade * (1 - light)
        colour = np.where(opacity > 0, light / np.maximum(opacity, 1e-6), 0)
        kept[text, size] = (Image.fromarray((colour * 255).astype(np.uint8)), Image.fromarray((opacity * 255).astype(np.uint8)), (a + c) / 2)
    return kept[text, size]


def write(im, texts, second):
    for text, size, (x, y), grow, strength in words(texts, second):
        colour, opacity, dx = line(text, size)
        new = (round(colour.width * grow), round(colour.height * grow))
        c, o = colour.resize(new, Image.BICUBIC), opacity.resize(new, Image.BICUBIC).point(lambda v: round(v * strength))
        im.paste(Image.merge("RGB", (c, c, c)), (round(x + dx * grow - new[0] / 2), round(y - new[1] / 2)), o)


def pictures(work, s, start, texts, wanted=None):
    """Draws the pictures of a shot, or only some of them."""
    first, count = picture(start), picture(start + s["beats"]) - picture(start)
    boxes = [window(s, start, k, count) for k in range(count)]
    x0, x1 = max(0, int(min(b[0] for b in boxes)) - 4) // 2 * 2, min(TAKE_W, int(max(b[2] for b in boxes)) + 6) // 2 * 2
    step = s["speed"] * TAKE_FPS // FPS
    numbers = range(count) if wanted is None else wanted
    length = count * step
    source = subprocess.Popen([FFMPEG, "-v", "error", "-ss", f"{max(0, s['t']):.4f}", "-i", str(work / "takes" / f"{s['take']}.mp4"), "-frames:v", str(length), "-vf",
        f"crop={x1 - x0}:{TAKE_H}:{x0}:0,scale=in_color_matrix=bt709:in_range=tv", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"], stdout=subprocess.PIPE)
    size, data = (x1 - x0) * TAKE_H * 3, None
    for n in range(length):
        new = source.stdout.read(size)
        if len(new) != size: raise SystemExit(f"{s['take']} ends after {n} of {length} pictures from {s['t']:.2f} s on")
        k, rest = divmod(n, step)
        if rest or k not in numbers: continue
        image = np.frombuffer(new, np.uint8).reshape(TAKE_H, x1 - x0, 3)
        a, b, c, d = boxes[k]
        above, below = max(0, int(np.ceil(-b)) + 4), max(0, int(np.ceil(d - TAKE_H)) + 4)
        if b < 0 or d > TAKE_H: image = np.pad(image, ((above, below), (0, 0), (0, 0)), mode="edge")
        else: above = 0
        box = (max(0, a - x0), b + above, min(x1 - x0, c - x0), d + above)
        im = Image.fromarray(image).resize((W, H), Image.LANCZOS, box=box)
        second = (first + k) / FPS
        flash = 0.75 * np.exp(-k / FPS / 0.07) if start in DROPS else 0
        dark = s.get("dark", 0)
        if flash > 0.01 or dark: im = im.point([round(min(255, (v * (1 - dark)) + (255 - v) * flash)) for v in range(256)] * 3)
        write(im, texts, second)
        yield im
    source.stdout.close()
    source.wait()


def make(job):
    work, s, start, texts = job
    near = [t for t in texts if t["start"] < start + s["beats"] and t["end"] > start]
    key = hashlib.sha1((json.dumps([s, start, near, FPS, FONT]) + Path(__file__).read_text(encoding="utf-8").split("def smooth")[1].split("def make")[0]).encode()).hexdigest()[:16]
    clip = work / "shots" / f"{key}.mkv"
    if not clip.exists():
        part = clip.with_name(f"unfinished-{key}.mkv")
        coder = subprocess.Popen([FFMPEG, "-v", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}", "-r", str(FPS), "-i", "-", "-c:v", "libx264rgb", "-qp", "0", "-preset", "ultrafast", str(part)], stdin=subprocess.PIPE)
        for im in pictures(work, s, start, near): coder.stdin.write(im.tobytes())
        coder.stdin.close()
        if coder.wait(): raise SystemExit(f"{s['take']} could not be saved")
        part.replace(clip)
    return clip


def jobs(work, version):
    v, start, result = VERSIONS[version], 0, []
    for s in v["shots"]:
        result.append((work, s, start, v["texts"]))
        start += s["beats"]
    if start != BEATS: raise SystemExit(f"{version} has {start} beats instead of {BEATS}")
    return result


def cut(work, music, version, out):
    (work / "shots").mkdir(exist_ok=True)
    with ProcessPoolExecutor(5) as pool: clips = list(pool.map(make, jobs(work, version)))
    names = work / "shots" / f"{version}.txt"
    names.write_text("".join(f"file '{c.name}'\n" for c in clips), encoding="utf-8")
    length = BEATS * BEAT
    done = subprocess.run([FFMPEG, "-v", "error", "-y", "-f", "concat", "-i", str(names), "-i", str(music), "-filter_complex",
        f"[0:v]setpts=N/({FPS}*TB),scale=out_color_matrix=bt709:out_range=tv,format=yuv420p[v];[1:a]atrim={FIRST_BEAT + START_BEAT * BEAT}:{FIRST_BEAT + START_BEAT * BEAT + length},asetpts=PTS-STARTPTS,volume={QUIETER}dB,afade=t=in:d=0.005,afade=t=out:st={length - 0.005}:d=0.005[a]",
        "-map", "[v]", "-map", "[a]", "-r", str(FPS), "-frames:v", str(picture(BEATS)), "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709", "-c:v", "libx264", "-preset", "medium", "-crf", "17", "-maxrate", "24M", "-bufsize", "24M",
        "-c:a", "aac", "-b:a", "256k", "-movflags", "+faststart", str(out)])
    if done.returncode: raise SystemExit("the short could not be joined")


def small(job):
    work, s, start, texts = job
    count = picture(start + s["beats"]) - picture(start)
    return [im.resize((135, 240), Image.LANCZOS) for im in pictures(work, s, start, texts, {count // 6, count // 2, count - 2})]


def sheet(work, version, out):
    all_jobs, across = jobs(work, version), 4
    with ProcessPoolExecutor(6) as pool: rows = list(pool.map(small, all_jobs))
    page = Image.new("RGB", (across * 417, -(-len(rows) // across) * 246), "#444")
    for i, (row, (_, s, start, _)) in enumerate(zip(rows, all_jobs)):
        x, y = i % across * 417, i // across * 246
        for j, im in enumerate(row): page.paste(im, (x + j * 136, y))
        ImageDraw.Draw(page).text((x + 3, y + 226), f"{start:g} {s['take']}", fill="yellow", stroke_width=2, stroke_fill="black")
    page.save(out)


if __name__ == "__main__":
    match sys.argv[1:]:
        case ["sheet", work, version, out]: sheet(Path(work), version, out)
        case ["cut", work, music, version, out]: cut(Path(work), music, version, out)
        case _: raise SystemExit(__doc__)
