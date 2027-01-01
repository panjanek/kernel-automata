"""Thumbnails of the film, upright covers of the short and the title picture of the readme.

  python tools/covers.py sources WORK [NAME ...]        runs the creatures and draws them large, about ten minutes: molecule, divider, medusa, worms, brain, beehive
  python tools/covers.py thumbnail WORK NAME OUT.png     NAME is one of THUMBNAILS below; the film has 2d-3d
  python tools/covers.py cover WORK NAME OUT.jpg          NAME is one of COVERS below; the short has 2d-3d
  python tools/covers.py readme WORK OUT.jpg

WORK is the folder of film.py. The readme picture and some covers are cut from its takes in 3840x2160x60, the others need the sources.
KA_EXE names the program, KA_FFMPEG ffmpeg. KA_SCALE=3 draws a thumbnail in 3840 x 2160 instead of 1280 x 720.
"""
import os, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
KA = os.environ.get("KA_EXE", str(ROOT / "src/Cli/bin/Release/net10.0/ka.exe"))
FFMPEG = os.environ.get("KA_FFMPEG", "ffmpeg")
FONTS = "C:/Windows/Fonts/"
HEAVY, BOLD, PLAIN = "seguibl.ttf", "seguisb.ttf", "segoeui.ttf"
WHITE, YELLOW = "#ffffff", "#ffe04a"
WORK = Path(".")

# Recipe, how it is run, how it is drawn, colours. A volume is drawn on black and on dark green: the difference shows where the creature is.
SOURCES = {
    "molecule": ("tired/restless-molecule", "--watch a,b --scale 2 --steps 600 --states-every 1 --states-from 100", "--frames 4 --blend 30 --turn 0:90 --tilt 20:10 --zoom 4.2",
                 "#5a0a2e>#f02d3c>#ff9a5c,#7a1050>#ff423a>#ffae6a,#2c1a00>#a86a00>#ffd04a"),
    "brain": ("volume-found/worm-1203", "--scale 2 --steps 240 --states-every 5 --states-from 200", "--frames 3 --blend 2 --turn 0:60 --tilt 25:10 --zoom 4",
              "#4a1c5e>#c93b63>#ff8d52>#ffd894,#0a2a5a>#14a0b0>#9ff5dc"),
    "beehive": ("tired/beehive", "--watch a,b --scale 2 --steps 360 --states-every 20 --states-from 300", "--frames 3 --turn 0:90 --tilt 20:40 --zoom 3.5",
                "#5a0a2e>#f02d5c>#ff9a7c,#7a1050>#ff427a>#ffae9a,#2c1a00>#a86a00>#ffd04a"),
    "divider": ("chiral/divider-that-stopped", "--scale 8 --steps 160 --states-every 20 --states-from 100", "--frames 4 --palette dusk --follow --zoom 2.9", None),
    "medusa": ("tired/medusa", "--watch a,b --scale 8 --steps 300 --states-every 20 --states-from 200", "--frames 3 --palette abyss --follow --zoom 2.1", None),
    "worms": ("from-v1/ch3-worms2", "--scale 4 --steps 1600 --states-every 100 --states-from 1000",
              "--frames 4 --colors #120b1e,#0a3a5a>#14a0b0>#a8ffe4,#5a1230>#e0507a>#ffbccb,#2a2466>#6f6bea>#c4bbff --at 256,256 --zoom 1.5", None),
}


def sources(names):
    def ka(*words): subprocess.run([KA, *map(str, words)], check=True, stdout=subprocess.DEVNULL)
    for name in names or SOURCES:
        recipe, run, look, colours = SOURCES[name]
        ka("run", ROOT / f"recipes/{recipe}.json", *run.split(), "--out", WORK / "runs" / name, "--force")
        for ground in ("000", "050") if colours else ("",):
            solid = ["--look", "solid", "--follow", "--no-frame", "--samples", 2, "--colors", f"#{ground},{colours}"] if colours else []
            ka("render", WORK / "runs" / name, "--out", drawn(name, ground), "--force", "--width", 2160, "--height", 2160, *solid, *look.split())
        print(name, flush=True)


def drawn(name, ground=""): return WORK / "drawn" / (f"{name}-{ground}" if ground else name)


# Pictures are arrays from 0 to 1; layers also have their opacity, and their colours are already multiplied by it.

def colour(text): return np.array([int(text[i:i + 2], 16) for i in (1, 3, 5)], np.float32) / 255
def load(path): return np.asarray(Image.open(path).convert("RGB")).astype(np.float32) / 255
def image(a): return Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8))
def screen(a, b): return 1 - (1 - a) * (1 - b)
def blur(a, r): return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255


def cutout(name, i=0, gamma=1):
    """A volume creature without its ground. gamma below 1 brightens its dark parts and keeps the colours."""
    black, green = (load(drawn(name, ground) / f"{i:08}.png") for ground in ("000", "050"))
    a = black[..., 1] - green[..., 1]
    a = np.clip(1 + a / np.percentile(-a, 99.5), 0, 1)
    a = np.clip((a - 0.12) / 0.8, 0, 1)[..., None]  # without the soft light around it
    c = np.clip(black * a / np.maximum(a, 1e-4), 0, 1)
    return np.dstack([c * np.maximum(c.max(2, keepdims=True), 1e-3) ** (gamma - 1) * a, a])


def glow(w, h, x, y, r, inner, outer):
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    t = (1 - np.clip(np.hypot(xx - x, yy - y) / r, 0, 1)[..., None]) ** 1.6
    return colour(outer) * (1 - t) + colour(inner) * t


def placed(w, h, layer, x, y, size):
    size = int(size)
    small = np.dstack([np.asarray(Image.fromarray(layer[..., c]).resize((size, size), Image.LANCZOS)) for c in range(4)])
    x0, y0 = int(x - size / 2), int(y - size / 2)
    xa, ya, xb, yb = max(x0, 0), max(y0, 0), min(x0 + size, w), min(y0 + size, h)
    page = np.zeros((h, w, 4), np.float32)
    page[ya:yb, xa:xb] = np.clip(small[ya - y0:yb - y0, xa - x0:xb - x0], 0, 1)
    return page


def flat(w, h, name, i, angle, x, y, size, ground=None):
    """A flat creature. Turning its world changes nothing in its rule."""
    im = Image.open(drawn(name) / f"{i:08}.png").convert("RGB")
    ground = ground or im.getpixel((3, 3))
    im = im.resize((size, size), Image.LANCZOS).rotate(angle, Image.BICUBIC, fillcolor=ground)
    page = Image.new("RGB", (w, h), ground)
    page.paste(im, (round(x - size / 2), round(y - size / 2)))
    return np.asarray(page).astype(np.float32) / 255


def conway(w, h, cells, cell, x, y):
    """A state of Conway's Game of Life."""
    im = Image.new("RGB", (w, h), "#0a1526")
    d = ImageDraw.Draw(im)
    for a in np.arange(x % cell, w, cell): d.line([(a, 0), (a, h)], fill="#22405f", width=max(1, round(cell / 40)))
    for a in np.arange(y % cell, h, cell): d.line([(0, a), (w, a)], fill="#22405f", width=max(1, round(cell / 40)))
    gap = cell * 0.06
    for r, c in cells: d.rectangle([x + c * cell + gap, y + r * cell + gap, x + (c + 1) * cell - gap, y + (r + 1) * cell - gap], fill="#8ff0d2")
    return np.asarray(im).astype(np.float32) / 255


def words(img, rows, s, strength=1):
    """Heavy letters with a dark, soft edge. rows: text, size, x, y, anchor, colour, in units of s pixels."""
    h, w = img.shape[:2]
    page, tint = Image.new("L", (w, h), 0), Image.new("RGB", (w, h), "white")
    for text, size, x, y, anchor, c in rows:
        m = Image.new("L", (w, h), 0)
        ImageDraw.Draw(m).text((x * s, y * s), text, font=ImageFont.truetype(FONTS + HEAVY, round(size * s)), fill=255, anchor=anchor)
        tint.paste(Image.new("RGB", (w, h), c), mask=m.point(lambda v: 255 if v else 0))
        page = Image.fromarray(np.maximum(np.asarray(page), np.asarray(m)))
    edge = np.asarray(page.filter(ImageFilter.MaxFilter(2 * round(2 * s) + 1)).filter(ImageFilter.GaussianBlur(2.2 * s))) / 255
    wide = np.asarray(page.filter(ImageFilter.GaussianBlur(16 * s))) / 255
    shadow = np.clip(np.clip(edge * 0.85 + wide * 0.75, 0, 0.94).astype(np.float32) * strength, 0, 1)[..., None]
    light = (np.asarray(page).astype(np.float32) / 255)[..., None]
    return img * (1 - shadow) * (1 - light) + np.asarray(tint).astype(np.float32) / 255 * light


def still(take, second, box):
    """A part of a picture of a take: box is left, top, right, bottom in its pixels. Beyond the upper and lower edge their colour goes on."""
    raw = subprocess.run([FFMPEG, "-v", "error", "-ss", str(second), "-i", str(WORK / "takes" / f"{take}.mp4"), "-frames:v", "1", "-vf", "scale=in_color_matrix=bt709:in_range=tv", "-f", "rawvideo", "-pix_fmt", "rgb24", "-"],
                         stdout=subprocess.PIPE, check=True).stdout
    a = np.frombuffer(raw, np.uint8).reshape(2160, 3840, 3)
    x0, y0, x1, y1 = box
    up, down = max(0, int(-y0) + 4), max(0, int(y1 - 2160) + 4)
    return Image.fromarray(np.pad(a, ((up, down), (0, 0), (0, 0)), mode="edge")), (x0, y0 + up, x1, y1 + up)


def window(take, second, x, y, zoom, w, h):
    """An upright part of a take as in short.py: x, y is its middle, zoom 1 the full height."""
    high = 2160 / zoom
    wide = high * w / h
    im, box = still(take, second, (x * 3840 - wide / 2, y * 2160 - high / 2, x * 3840 + wide / 2, y * 2160 + high / 2))
    return np.asarray(im.resize((w, h), Image.LANCZOS, box=box)).astype(np.float32) / 255


def vivid(a, gamma, saturation):
    a = a * np.maximum(a.max(2, keepdims=True), 1e-3) ** (gamma - 1)
    grey = a.mean(2, keepdims=True)
    return np.clip(grey + (a - grey) * saturation, 0, 1)


# ---- Thumbnails: a flat world on the left, a volume on the right, and a slanted line between them. Lengths are in pixels of 1280 x 720.

def lit_flat(name, i, angle, x, y, size, light, amount):
    def draw(w, h, s): return screen(flat(w, h, name, i, angle, x * s, y * s, round(size * s)), glow(w, h, light[1] * s, light[2] * s, 620 * s, light[0], "#000000") * amount)
    return draw


def glider(w, h, s): return screen(conway(w, h, [(0, 1), (1, 2), (2, 0), (2, 1), (2, 2)], 112 * s, 92 * s, 232 * s), glow(w, h, 260 * s, 400 * s, 560 * s, "#1f5a8a", "#000000") * 0.35)
def worms(w, h, s): return flat(w, h, "worms", 3, 0, 300 * s, 420 * s, round(1000 * s)) * 0.72


DIVIDER = lit_flat("divider", 3, -90, 325, 400, 850, ("#2a5a8a", 290, 400), 0.45)
MEDUSA = lit_flat("medusa", 1, 0, 270, 400, 700, ("#0a3a6a", 290, 400), 0.35)
RED = (930, 330, 760, "#8a1f2e", "#16040c")


def two(a, b, size=92, size2=None, y=108, x2=1246, y2=606):
    """The left words above, the right words below: there the slanted line leaves most room. The lower right corner stays free for the length of the film."""
    return [(a, size, 34, y, "ls", WHITE), (b, size2 or size, x2, y2, "rs", WHITE)]


THUMBNAILS = {  # left side, light behind the creature, creature with picture and brightness, its place, words
    "smooth-life-reinvented": (DIVIDER, RED, ("molecule", 0, 1), (905, 318, 760), two("SMOOTH LIFE", "REINVENTED")),
    "2d-3d": (lit_flat("divider", 3, -90, 325, 440, 750, ("#2a5a8a", 290, 450), 0.45), (930, 300, 800, "#5c1222", "#0d0207"), ("molecule", 0, 0.8), (905, 345, 800),
              [("2D", 210, 30, 178, "ls", WHITE), ("3D", 210, 952, 690, "rs", WHITE)]),
    "game-of-life-in-3d": (MEDUSA, (930, 330, 760, "#123f7a", "#040a1c"), ("brain", 2, 1), (900, 330, 760), two("GAME OF LIFE", "IN 3D", 90, 136, x2=952, y2=684)),
    "this-is-math": (worms, RED, ("beehive", 2, 1), (905, 340, 690), two("THIS IS", "MATH", 136, 136, y=128, x2=962, y2=684)),
    "1970-2027": (glider, RED, ("molecule", 0, 1), (905, 318, 760), two("1970", "2027", 156, y=140, x2=952, y2=684)),
    "game-of-life-reinvented": (glider, RED, ("molecule", 0, 1), (905, 318, 760), two("GAME OF LIFE", "REINVENTED", 88)),
}


def thumbnail(name, s):
    left, light, (creature, i, gamma), at, text = THUMBNAILS[name]
    w, h = round(1280 * s), round(720 * s)
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    away = (x - (0.575 - 0.15 * y / h) * w) / np.hypot(1, 0.15 * 1280 / 720) / s  # from the line, to the right
    share = np.clip(0.5 - away * s, 0, 1)[..., None]
    img = left(w, h, s) * share + glow(w, h, *(k * s for k in light[:3]), *light[3:]) * (1 - share)
    shine = np.exp(-np.abs(away) / 9) * 0.55 + np.exp(-(away / 2.6) ** 4)
    img = img + (1 - img) * np.clip(shine, 0, 1)[..., None]
    # the creature stands in front of the line and throws a shadow to the left
    c = placed(w, h, cutout(creature, i, gamma), *(k * s for k in at))
    shadow = np.roll(blur(c[..., 3], 22 * s), (round(14 * s), round(-16 * s)), (0, 1))
    on_left = 1 / (1 + np.exp(np.clip(away / 7, -30, 30)))
    img = img * (1 - 0.75 * shadow * (0.15 + 0.85 * on_left))[..., None]
    if gamma < 1: img = screen(img, (blur(c[..., 3], 26 * s) * (1 - on_left) * 0.55)[..., None] * colour("#c23a3a"))
    img = words(img * (1 - c[..., 3:]) + c[..., :3], text, s)
    if name == "2d-3d":  # a dark crease behind the 3 of 3D looked like a stain: soften it
        m = np.clip((1 - np.hypot((x / s - 1055) / 58.3, (y / s - 530) / 61.7)) / 0.45, 0, 1)
        m = (m * m * (3 - 2 * m))[..., None]
        img = img * (1 - m) + np.asarray(image(img).filter(ImageFilter.GaussianBlur(6.67 * s))).astype(np.float32) / 255 * m
    return img


# ---- Covers, 1080 x 1920. Instagram shows only the middle 1080 x 1440 in its grid, so all words are there.

W, H = 1080, 1920


def standing(img, creature, x, y, size, halo):
    c = placed(W, H, cutout(*creature), x, y, size)
    img = img * (1 - 0.55 * np.roll(blur(c[..., 3], 40), (30, 0), (0, 1))[..., None])
    img = screen(img, blur(c[..., 3], halo[1])[..., None] * colour(halo[0]) * halo[2])
    return img * (1 - c[..., 3:]) + c[..., :3]


def upright(img, *rows, strength=1): return words(img, [(text, size / 1.9, x / 1.9, y / 1.9, anchor, c) for text, size, x, y, anchor, c in rows], 1.9, strength)


def cover_artificial_life():
    img = standing(glow(W, H, 540, 1150, 1150, "#7a1f6a", "#12041c"), ("brain", 2, 0.8), 540, 1190, 1330, ("#ff5ac0", 30, 0.35))
    return upright(img, ("artificial", 222, 540, 470, "ms", WHITE), ("life", 380, 540, 770, "ms", WHITE), ("by Claude", 112, 540, 915, "ms", WHITE))


def cover_2d_3d():
    y, x = np.mgrid[0:H, 0:W].astype(np.float32)
    away = (y - (1000 - 170 * x / W)) / np.hypot(1, 170 / W)
    above = screen(flat(W, H, "divider", 3, -90, 610, 440, 1000), glow(W, H, 600, 430, 900, "#2a5a8a", "#000000") * 0.45)
    share = np.clip(0.5 - away, 0, 1)[..., None]
    img = above * share + glow(W, H, 540, 1330, 1000, "#6a1526", "#0f0208") * (1 - share)
    shine = np.exp(-np.abs(away) / 14) * 0.55 + np.exp(-(away / 4) ** 4)
    img = img + (1 - img) * np.clip(shine, 0, 1)[..., None]
    img = standing(img, ("molecule", 0, 0.8), 560, 1330, 1130, ("#c23a3a", 36, 0.4))
    return upright(img, ("2D", 330, 70, 510, "ls", WHITE), ("3D", 330, 1000, 1590, "rs", WHITE))


def cover_is_it_alive(): return upright(vivid(window("three-balls", 6.1, 0.497, 0.385, 1, W, H), 0.9, 1.1), ("IS IT", 250, 540, 500, "ms", WHITE), ("ALIVE?", 250, 540, 735, "ms", YELLOW))


def cover_nobody_animated_this():
    img = vivid(window("berries", 4.6, 0.485, 0.36, 0.95, W, H), 0.78, 1.2)
    return upright(img, ("nobody", 250, 540, 470, "ms", WHITE), ("animated", 196, 540, 655, "ms", WHITE), ("this", 196, 540, 830, "ms", WHITE))


def cover_this_is_math():
    img = standing(glow(W, H, 540, 1180, 1150, "#0f5a6a", "#02121a"), ("beehive", 2, 0.85), 540, 1210, 1280, ("#3ad0e0", 30, 0.3))
    return upright(img, ("this is", 230, 540, 480, "ms", WHITE), ("math", 330, 540, 760, "ms", YELLOW))


def cover_many_worlds():
    tiles = [("medusas", 3, 0.492, 0.48, 1), ("berries", 4.6, 0.485, 0.505, 1), ("three-balls", 6.1, 0.497, 0.503, 1), ("wreaths", 0.9, 0.506, 0.5, 1.05),
             ("brain", 1.5, 0.51, 0.505, 1), ("holed-worms", 5.3, 0.49, 0.51, 1.3), ("snail", 1.2, 0.54, 0.46, 1.1), ("beetles", 9.5, 0.511, 0.595, 1.35)]
    w, h, gap = 540, 480, 5
    with ThreadPoolExecutor(4) as pool: parts = list(pool.map(lambda t: vivid(window(*t[:4], t[4] * 1.5, w - gap, h - gap), 0.88, 1.1), tiles))
    img = np.full((H, W, 3), 0.02, np.float32)
    for i, part in enumerate(parts): img[i // 2 * h:i // 2 * h + h - gap, i % 2 * (w + gap):i % 2 * (w + gap) + w - gap] = part
    img = img * (1 - 0.72 * np.exp(-((np.arange(H, dtype=np.float32)[:, None, None] - 990) / 300) ** 4))
    return upright(img, ("artificial", 222, 540, 930, "ms", WHITE), ("life", 300, 540, 1165, "ms", WHITE), strength=1.1)


COVERS = {"artificial-life": cover_artificial_life, "2d-3d": cover_2d_3d, "is-it-alive": cover_is_it_alive, "nobody-animated-this": cover_nobody_animated_this,
          "this-is-math": cover_this_is_math, "many-worlds": cover_many_worlds}


# ---- The title picture of the readme: a moment of the beehive, nearer and brighter than in the film, and the title of the film as a subtitle.

def readme():
    w, h, high = 2560, 1440, 2160 / 1.16
    im, box = still("beehive", 5.5, (1920 - high * 8 / 9, 284, 1920 + high * 8 / 9, 284 + high))
    a = np.asarray(im.resize((w, h), Image.LANCZOS, box=box)).astype(np.float32) / 255
    share = np.clip((a.max(2, keepdims=True) - 0.1) / 0.18, 0, 1)
    share = share * share * (3 - 2 * share)  # the dark ground stays as it is
    a = vivid(a, 0.68, 1.28) * share + a * (1 - share)
    m = Image.new("L", (w, h), 0)
    for text, font, size, y, light in (("Claude Re-invents Smooth Life", BOLD, 0.082, 0.87, 255), ("Conway’s Game of Life generalized to real numbers and 3D", PLAIN, 0.042, 0.949, 240)):
        ImageDraw.Draw(m).text((w / 2, y * h), text, font=ImageFont.truetype(FONTS + font, round(size * h)), fill=light, anchor="mm")
    edge, wide = m.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(8)), m.filter(ImageFilter.GaussianBlur(28))
    shadow = np.clip(np.asarray(edge) / 255 * 0.8 + np.asarray(wide) / 255 * 0.6, 0, 0.9)[..., None]
    light = np.asarray(m)[..., None] / 255
    return image(a * (1 - shadow) * (1 - light) + light).resize((1280, 720), Image.LANCZOS)


if __name__ == "__main__":
    if len(sys.argv) > 2: WORK = Path(sys.argv[2])
    match sys.argv[1:]:
        case ["sources", _, *names]: sources(names)
        case ["thumbnail", _, name, out] if name in THUMBNAILS: image(thumbnail(name, float(os.environ.get("KA_SCALE", 1)))).save(out)
        case ["cover", _, name, out] if name in COVERS: image(COVERS[name]()).save(out, quality=95, subsampling=0)
        case ["readme", _, out]: readme().save(out, quality=92, subsampling=0)
        case _: raise SystemExit(__doc__)
