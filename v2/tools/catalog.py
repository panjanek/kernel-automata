"""Makes the catalog of patterns: docs/catalog.html with a picture, a small gallery and measurements for every recipe.

  python tools/catalog.py draw WORK [name ...]    runs the recipes (all, or those whose path contains a name) and draws them
                                                  into the folder WORK; what is there already is not made again
  python tools/catalog.py page WORK [MOVING]      writes docs/catalog.html and docs/catalog/, where patterns that are not in
                                                  WORK stay as they are; with a folder MOVING also a copy there in which
                                                  every pattern moves, for which WORK has to hold all of them

KA_EXE names the program and KA_FFMPEG ffmpeg. The texts are in tools/catalog.json. Needs Pillow.
"""
import csv, html, json, math, os, shutil, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
KA = os.environ.get("KA_EXE", str(ROOT / "src/Cli/bin/Release/net10.0/ka.exe"))
PALETTE = "abyss"
MOMENTS = 6

# how long a run takes, in units of time, for what is not a single creature
LONG = {"tired/flock": 900, "tired/column": 700, "tired/comets": 700, "tired/herd": 900, "tired/balls": 250, "smoothlife": 300,
        "species/": 900, "flow/": 300, "volume/tubes": 200, "volume-shapes/": 60}


def recipes():
    return sorted(p.relative_to(ROOT / "recipes").with_suffix("").as_posix() for p in (ROOT / "recipes").rglob("*.json"))


def ka(*args):
    done = subprocess.run([KA, *map(str, args)], capture_output=True, text=True, encoding="utf-8")
    if done.returncode: raise RuntimeError(f"ka {' '.join(map(str, args))}: {done.stderr.strip()[-400:]}")
    return json.loads(done.stdout.strip().splitlines()[-1])


def body(recipe):
    """Options that keep tiredness and trails, which stay behind, from counting as a part of the creature."""
    names = [c if isinstance(c, str) else c["name"] for c in recipe["channels"]]
    return ["--watch", ",".join(names[:-1])] if names[-1] in ("t", "trail") else []


def close_up(folder, every, alone):
    """Step, size and elongation of the creature that was seen longest, or None where a crowd is worth more than one of it."""
    rows = list(csv.DictReader(open(folder / "run/tracks.csv", encoding="utf-8")))
    if not rows: return None
    lives = {}
    for r in rows: lives.setdefault(r["id"], []).append(r)
    life = max(lives.values(), key=lambda l: (len(l), sum(float(r["area"]) for r in l) / len(l)))
    # one creature is shown early, before it has divided; in other worlds what is left at the end, if that is not many
    row = life[min(len(life) - 1, 25)] if alone else life[-1]
    if len([r for r in rows if r["step"] == row["step"]]) > (3 if alone else 10): return None
    return int(row["step"]) // every * every, float(row["area"]), float(row["elongation"])


def draw(name, work):
    from PIL import Image
    folder = work / name.replace("/", "--")
    if (folder / "done").exists(): return
    folder.mkdir(parents=True, exist_ok=True)
    source = ROOT / "recipes" / f"{name}.json"
    recipe = json.loads(source.read_text(encoding="utf-8"))
    size, dt = recipe["world"]["size"], recipe["world"]["dt"]
    volume, alone = len(size) == 3, recipe["init"]["type"] == "creature"
    units = next((u for k, u in LONG.items() if name.startswith(k)), (90 if volume else 180) if alone else 400)
    steps = max(MOMENTS * 20, round(units / dt / 120) * 120)
    run = folder / "run"
    summary = ka("run", source, "--steps", steps, "--states-every", steps // 120, "--palette", PALETTE, "--out", run, "--force", *body(recipe))
    look = ["--palette", PALETTE, "--force"]

    # six moments of the whole world
    every, span = steps // 120, steps * dt
    pictures = []
    def one(step, path, *more):
        ka("render", run, "--from", step, "--to", step, *look, *more, "--out", folder / path)
        return Image.open(next((folder / path).glob("*.png"))).convert("RGB")
    for k in range(MOMENTS):
        step = round(k * 120 / (MOMENTS - 1)) * every
        pictures.append(one(step, f"moment{k}", "--width", 240, *(["--look", "solid"] if volume else [])))

    # a portrait, and the same in another material or as bars
    close = close_up(folder, every, alone)
    if summary["outcome"] == "dead": steps = every # what was there before
    if volume:
        view = ["--height", 480, "--width", 480]
        if close:
            across = 2 * (close[1] * 3 / 4 / math.pi) ** (1 / 3) * close[2] ** 0.5
            view += ["--follow", "--zoom", f"{min(5, max(1.1, 0.9 * size[0] / across)):.2f}", "--no-frame"]
        step = close[0] if close else steps
        main = one(step, "portrait", *view, "--look", "solid")
        others = [one(step, "other1", *view, "--look", "soft"), one(step, "other2", *view, "--look", "glass")]
    else:
        wide = min(size[0], max(40, 2.5 * 2 * (close[1] / math.pi) ** 0.5 * close[2] ** 0.5)) if close else size[0]
        zoom = size[0] / wide
        step = close[0] if close else steps
        follow = ["--follow"] if close else []
        main = one(step, "portrait", "--width", 480, "--height", 480, "--zoom", f"{zoom:.3f}", *follow)
        others = [one(step, "other1", "--width", 640, "--height", 480, "--bars", "square", "--tilt", 24, "--zoom", f"{max(zoom * 0.9, size[0] / 160):.3f}", "--bar-height", f"{min(10, max(3, wide / 9)):.1f}", *follow)]
    main.save(folder / "portrait.png")
    for k, p in enumerate(others): p.save(folder / f"other{k + 1}.png")
    for k, p in enumerate(pictures): p.save(folder / f"moment{k}.png")

    # the moving preview: the whole world, for volumes slowly turning
    ka("render", run, *look, "--width", 320, *(["--height", 320, "--look", "solid", "--turn", "20:80"] if volume else []), "--fps", 24, "--quality", 26, "--out", folder / "moving.mp4")
    (folder / "summary.json").write_text(json.dumps({**summary, "units": span, "channels": len(recipe["channels"]), "alone": alone}), encoding="utf-8")
    shutil.rmtree(run / "states")
    for part in folder.iterdir():
        if part.is_dir() and part != run: shutil.rmtree(part)
    (folder / "done").touch()


def draw_all(work, names):
    chosen = [r for r in recipes() if not names or any(n in r for n in names)]
    failed = []
    def attempt(name):
        try: draw(name, work)
        except Exception as e:
            failed.append(name)
            print(f"{name}: {e}", flush=True)
    with ThreadPoolExecutor(3) as pool: list(pool.map(attempt, chosen))
    print(f"{len(chosen) - len(failed)} of {len(chosen)} drawn")


def texts():
    """What the overviews in recipes/*/README.md say about each creature. In tools/catalog.json `look` comes before that, `text` replaces it, `does` replaces the measured label, `across` null leaves out the size, `best` is a suggestion."""
    found = {}
    for readme in (ROOT / "recipes").glob("*/README.md"):
        column = None
        for line in readme.read_text(encoding="utf-8").splitlines():
            cells = [c.strip() for c in line.strip().strip("|").split("|")]
            if not line.startswith("|"): column = None
            elif column is None: column = cells.index("What it does") if "What it does" in cells else len(cells) - 1
            elif cells[0].startswith("[") and cells[0].endswith(".json)"):
                text = cells[column]
                found[f"{readme.parent.name}/{cells[0][1:cells[0].index(']')]}"] = {"text": text[:1].upper() + text[1:].rstrip(".") + "."}
    for name, own in json.loads((ROOT / "tools/catalog.json").read_text(encoding="utf-8")).items():
        found[name] = {**found.get(name, {}), **own}
        if "look" in own: found[name]["text"] = f"{own['look']} {found[name].get('text', '')}".strip()
    return found


def does(summary):
    """In one or two words, from what the run measured."""
    c, last = summary["creatures"] or {}, summary["last"] or {}
    if summary["outcome"] == "dead": return "dies out"
    if summary["outcome"] == "frozen": return "rests"
    if summary["alone"] and (c.get("divisions") or 0) >= (1 if (c.get("count") or 0) >= 2 else 2): return "divides"
    if not c.get("count"): return "one piece"
    if not summary["alone"]: return {"net": "net", "worms": "worms", "gliders": "gliders", "dividing": "divides"}.get(summary["behaviour"], "crowd")
    across = size_of(summary)
    if abs(c["turning"] or 0) > 1 and (c["speed"] or 0) / across > 0.02: return "circles"
    if (c["drift"] or 0) / across > 0.012: return "flies"
    return "stays" if (last.get("activity") or 0) > 0.02 else "rests"


def size_of(summary):
    area = summary["last"]["area"]
    return 2 * (area * 3 / 4 / math.pi) ** (1 / 3) if len(summary["size"]) == 3 else 2 * (area / math.pi) ** 0.5


def page(work, moving):
    from PIL import Image
    docs = ROOT / "docs"
    pictures = docs / "catalog"
    (pictures / "small").mkdir(parents=True, exist_ok=True)
    known, rows = texts(), []
    unknown = sorted(set(known) - set(recipes()))
    if unknown: raise SystemExit(f"texts without a recipe: {unknown}")
    before = docs / "catalog.html"
    old = {r["name"]: r for r in json.loads(before.read_text(encoding="utf-8").split("const DATA = ", 1)[1].split(";\n", 1)[0])} if before.exists() else {}
    for name in recipes():
        folder, key = work / name.replace("/", "--"), name.replace("/", "--")
        if not (folder / "done").exists():
            if moving and name in old: raise SystemExit(f"{name} is not in {work}")
            if name in old: rows.append({**old[name], **{k: v for k, v in known.get(name, {}).items() if k in ("text", "best")}})
            continue
        summary = json.loads((folder / "summary.json").read_text(encoding="utf-8"))
        volume = len(summary["size"]) == 3
        load = lambda n: Image.open(folder / f"{n}.png").convert("RGB")
        load("portrait").resize((144, 144), Image.LANCZOS).save(pictures / "small" / f"{key}.webp", quality=74)
        others = [load(p.stem) for p in sorted(folder.glob("other*.png"))]
        # above the portrait and other views, below six moments
        top, views = (318 if volume else 409), [load("portrait"), *others]
        sheet = Image.new("RGB", (960, top + 162), (24, 26, 32))
        x = 0
        for v in views:
            w = round(v.width * top / v.height)
            sheet.paste(v.resize((w, top), Image.LANCZOS), (x, 0))
            x += w + 3
        for k in range(MOMENTS): sheet.paste(load(f"moment{k}").resize((158, 158), Image.LANCZOS), (round(k * 160.4), top + 3))
        sheet.save(pictures / f"{key}.webp", quality=60, method=6)
        c = summary["creatures"] or {}
        across = size_of(summary) if c.get("count") and summary["last"]["area"] else 0
        text = known.get(name, {})
        if across > min(summary["size"]) / 2 or "across" in text: across = 0 # a net is no creature, and a tube no ball
        rows.append(dict(name=name, key=key, dim=len(summary["size"]), does=text.get("does") or does(summary), channels=summary["channels"], text=text.get("text", ""), best=bool(text.get("best")),
                         across=round(across, 1) if across else None, speed=round((c.get("speed") or 0) / across, 2) if across else None,
                         count=c.get("count"), units=round(summary["units"])))
    for picture in pictures.rglob("*.webp"):
        if picture.stem not in {r["key"] for r in rows}: picture.unlink()
    template = (ROOT / "tools/catalog.html").read_text(encoding="utf-8")
    data = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).replace("},{", "},\n{").replace("</", "<\\/")
    def write(target, recipes_at, clips):
        target.write_text(template.replace("/*DATA*/[]", data).replace("/*RECIPES*/\"\"", json.dumps(recipes_at)).replace("/*CLIPS*/false", json.dumps(clips)), encoding="utf-8", newline="\n")
    write(docs / "catalog.html", "../recipes/", False)
    size = sum(f.stat().st_size for f in pictures.rglob("*.webp"))
    print(f"{len(rows)} patterns, {sum(not r['text'] for r in rows)} without text, pictures {size / 1e6:.1f} MB")
    if moving:
        moving.mkdir(parents=True, exist_ok=True)
        shutil.copytree(pictures, moving / "catalog", dirs_exist_ok=True)
        (moving / "clips").mkdir(exist_ok=True)
        for r in rows: shutil.copyfile(work / r["key"] / "moving.mp4", moving / "clips" / f"{r['key']}.mp4")
        write(moving / "catalog.html", (ROOT / "recipes").as_uri() + "/", True)


if __name__ == "__main__":
    if len(sys.argv) < 3 or sys.argv[1] not in ("draw", "page"): raise SystemExit(__doc__)
    mode, work = sys.argv[1], Path(sys.argv[2])
    if mode == "draw": draw_all(work, sys.argv[3:])
    else: page(work, Path(sys.argv[3]) if len(sys.argv) > 3 else None)
