# Looks: palettes, materials and views

How the same states look with the options of `ka render`. What each option does is in the
[manual](manual.md#pictures-and-videos).

## Palettes

![Eight palettes on four scenes](img/m7-palettes.jpg)

`neon` gives every channel one colour. The other seven let a channel run through several colours from faint to strong matter.
In flat pictures that separates skins from cores; on bars it paints the height, and on solid bodies it colours the shade.
`ember`, `ocean`, `mono` and `paper` have one colour per channel too and are not shown.

- Best on bars: `lava`, `abyss`, `gold`.
- Best on solid bodies: `dusk`, `abyss`, `aurora`.
- For print and light pages: `botanic`, `blueprint`.

## Flat worlds as landscapes

![Bars in different worlds](img/m7-bars.jpg)

Every pixel is a bar as high as its value, up to the horizon. The world wraps around, so nothing is made up: what one sees in the
distance is the same world again. Square bars show the pixels best, round ones are softer from near, and `smooth` looks
like melted wax. Tired matter becomes a low trail behind its creatures.

Worlds of 256 or 512 pixels are best for square and round bars. In finer ones they become too thin to be seen; `--bar-size` joins them.
`smooth` is the other way round: the finer the run, the crisper the shape (`ka run --scale 4` for a world of 256 units). It is a surface of cubic
splines through values that were smoothed a little, because joints between cells show up as ripples and grooves on steep walls.

![Above: the walls before, and now with a grid. Below: one glider with its copies, and with fog](img/m7-surface.jpg)

`--lines 16` makes the plane visible as a plane and shows the shape of a body where its lines climb over it. `--fog` leaves a single creature
in the light.

## Materials of volumes

![Seven materials](img/m7-materials.jpg)

`solid` shows shapes best and is the choice for most videos. `soft` keeps thin trails that `solid` leaves out. `glass` shows what is
inside, `layers` shows it as sections. `beads` is honest about the pixels. `glow` and `dots` are for mood, and hide the shape.
The last picture of each row is `solid` with `botanic`.

## One box or many

![One box, and the same world repeated](img/m7-box-or-repeated.jpg)

For a single glider the repeated world is clearly better: a small thing in a cage becomes a flock in a wide space. It also
removes the cut surfaces where a body leaves the box. For crowded worlds it is a matter of taste: one is inside, but no longer
sees how large the world is. Copies right in front of the camera are faded out.

All copies move in the same way. With `--follow` they all seem to stand still, so for a flight it is better to let the camera
rest or turn slowly.

If only one small creature is in the box, its copies stand in rows, and that looks like wallpaper. Two ways out: `--follow
--no-frame` without `--endless` shows this one only, and `--endless --fog` lets its neighbours fade.

## Draft clips

![One picture of each of the 24 clips](img/m7-clips.jpg)

`tools/clips.py` holds the recipe, length, camera and colours of each. What making them taught:

- **A single flat creature gains most from relief.** `--bars smooth --bar-size 1` with a camera that starts above and comes down
  turns `wreath`, `medusa` and `stingray` into bodies. Crowds look good both ways: from above one sees them agree, from the ground
  one stands among them.
- **Begin flat, end near the ground**, but not too near: below a tilt of about 12 degrees the first row hides the rest.
- **Something should change in every clip.** Dividing cells, a growing knot or a folding ring need no moving camera; a
  creature that stays the same needs a slow turn.
- **Repeated worlds show their grid** when only one creature is in the box, because all copies stand in rows. A camera that does not look
  along an axis hides it a little.
- **Cut surfaces at the edge of a box** can be a feature: in `tubes` they show the rings inside.

## The film

`tools/film.py` holds a title, 34 takes, one for each picked pattern, and an end card, and cuts them to the bars of the music: most last two bars
(5.4 seconds), meetings that need time three or four, fast ones one. `python tools/film.py screenplay` prints which pattern is seen when. What making it taught:

- **Look at stills from the real run.** A finer run takes another course after some time: a camera that was aimed at a creature in a coarse
  preview found an empty place. Followed creatures are safe.
- **Slowing a take down also shortens what one sees of the world's time.** The glider and the spinner no longer met until the take began later.
- **Thin skins need fine runs.** The hood of `hooded-ball` is a closed shell with 256 cells to a side, and shreds with 128, although the creature
  is the same. `--look soft` shows it well with 128 too.
- **Several individuals instead of copies.** A single creature in a small world is surrounded by copies that all move alike. The worlds in
  `recipes/meetings/` are larger and hold several, each turned in its own way, so the camera can go far away.
- **Begin close, end far.** A path of `--at` keeps the camera on one creature at first; then it moves to the place where they meet, while
  `--zoom` opens the view. For landscapes with a view of a few creatures `--tilt` should not end
  below about 35 degrees, or the nearest one hides the rest. From far away it can.
- **The edge of a saved start shows in the trail.** A creature is saved as a round piece of its world. `stingrays` therefore starts with a trail
  that fades towards that edge.
- **A cut is calm when something stays where it is.** About twenty takes end on a shape with which the next one begins: a ring on a ring, a ball on a
  ball, or the same angle of view over the ground. What has to agree is the place, the size and the angle; colours may differ. A flat picture at
  `--zoom 1` shows the whole width of the world, so a wide one only 0.56 of its height, while a landscape shows the whole height.
- **The ground needs an end.** With `--tilt` near 11 the horizon stands in the upper third, and a crowd reads as a world instead of a pattern.
- **Something that stays the same can be made restless.** `molecule` only breathes. With twice the drag on its second channel its balls merge, split and
  change places: `restless-molecule`. Small changes of the other numbers made it larger, or killed it.
- **A mean over one whole pulse hides the pulse.** At this speed the molecule pulsed three times a second and changed its colour each time. `--blend 30`
  covers one pulse (3 units of time): the balls stay sharp, and only the slow change of shape is left.
- **Pictures between two steps.** `berries` change with a shorter time step, so in slow motion their pictures used to be shown twice. `ka render --between`
  mixes the two nearest states instead.
- **Show the box when it is cut.** Without a frame `tubes` look broken off. `--wires 0.5` draws the edges of the simulated cube.
- **A body that crosses the edge of the box needs `--endless`**, or it is cut flat. Some fog hides its copies.
- **A ring needs to be tipped.** `folding-ring` used to grow into a neat cross, because it lay flat in the pixel grid
  ([why](studies/7-only-in-3d.md#1-tubes-rings-and-knots)). Turned by 30 degrees out of its plane it folds irregularly.
- **A mean of two species is not a third one.** `--blend` and `--between` used to average the states before they were coloured. In
  `five-in-a-circle` the mean of green and blue counted as red, so 8.5 % of the matter was shown as a species that had not been
  there. Now every state is coloured first.

### Flying between creatures

With `--at` the camera circles around a place on the ground. With `--eye` it is the camera that has a path, so it can fly low between
bodies and look at them from the side.

- **Plan the way with the run at hand.** Creatures move while the camera flies, and what was a gap may be a wall two seconds later.
  `tools/flight.py` knows where matter is at every moment, keeps its distance and avoids views with nothing in them. `centipedes`
  and `glider-meets-spinner` fly this way.
- **Low flights need tall bodies.** Seen from the side creatures are pancakes with the usual `--bar-height 9`. `centipedes`
  grow to 30 while the camera comes down, so nobody sees it happen. For the glider and the spinner 14 is the limit: higher walls hide the red
  core.
- **Look to where the light goes.** The lamp shines to the lower right of the flat picture. Whoever flies that way sees lit walls;
  the other way everything is dark.
- **No turning while one looks straight down.** Then a change of heading spins the whole picture.
- **Fast flights need an open shutter.** What passes 15 units away jumps by a twentieth of the picture's width from one image to the next. `--shutter 0.5` smears
  them as a film camera does, and leaves the distance sharp.
- **A straight flight is calmer than a curve.** For crowds that fill the ground, `ragged-cells` and `five-species`, two values of `--at` with the same
  `--turn`, `--tilt` and `--zoom` do better than any path.
- **Very thin layers are transparent.** Trails fade but never quite end, and their last trace used to be darker than the bare plane, so a faint disc surrounded
  every centipede. Now layers below 2 % of the full height let the plane through.
- **Run after somebody.** `beetles` are followed from behind, 62 units away and 24 above the ground (`flight.py --chase`), into the meeting with
  the others. At the end the camera climbs, because only from above one sees whose trails cross. While it climbs it has to look
  down more and more, or the beetle leaves the picture.
- **From outside to inside in one shot.** `folding-ring` begins as a ring that is seen whole, then the camera flies through its opening, and by then the
  tubes have grown into a tangle on all sides. For this the fog has to change on the way: `--fog 170:170:130:90:90` hides the neighbours of the
  ring, but not the ring, as long as the camera is far away.
- **In a volume do not fly straight up or down.** There a direction has no left and right, and a small bend of the path became a jump of
  11 degrees from one picture to the next.
- **Two smooth curves instead of corrections.** The first flight through the ring trembled, two or three times a second. The tubes were not the cause: with one
  frozen state it trembled just as much, and with a fixed camera not at all. The camera flew along a smooth curve, but its view was given
  with `--turn` and `--tilt`, as whole degrees to be added to the direction of flight, which itself turns all the time. Between two given
  moments the two did not match. Now `--at` gives a second curve, of what the camera looks at (here 40 units ahead), and
  the trembling went from 3.1 pixels to 0.5. Stills do not show it, so measure the motion of the finished pictures.
- **Up from the ground.** `crowns-multiply` is a dive in reverse: the camera begins just above the edge of a crown that tears apart, stays in front
  of the gap so that both halves remain in view, and climbs until another crown, which divides at that very moment, lies straight below. A flat picture
  of the run with coordinates shows who will be where. The way through the gap was duller: nothing but trail for more than a second.
- **Shadows must not depend on the camera.** Among endless copies only one copy used to throw shadows as soon as there was fog, and which
  one changed while the camera flew: light and shade would have jumped. Now all copies do when the camera flies, but only as far as a third of the world, or
  hardly any light would be left in a tangle.
- **What did not work**: inside a flower there is no room for a camera, and the inside of a tube looks like a swollen, grooved pipe.

Title and end card are drawn over the first and the last take while the film is cut. `KA_FONTS` holds two font files, separated by a semicolon.
`python tools/film.py title WORK OUT.png` and `credits WORK OUT.png` show them.

### In 4K with 60 pictures a second

`KA_FILM=3840x2160x60` makes `tools/film.py` draw the same film in this format, and the final film was made with it. Cameras are given in world
units, so every pattern keeps its size in the picture.

- **Simulating finer is not needed, except for thin skins.** The runs have 4 pixels per unit in flat worlds and 2 in volumes, and the
  surfaces between the pixels are smooth curves. A flower from a run with 8 pixels per unit looks a little crisper at its thinnest walls only.
  Finer volumes are 8 times as much work, and creatures that multiply take another course in them.
- **What 4K adds** against an enlarged 1080p picture, in pixels that differ visibly: `centipede` (flat) 0.0 %, `ball` 0.1 %, `flower` 0.4 %,
  `bells` 1.6 %, `herd` (round bars) 10 %.
- **60 pictures a second need no other runs.** Shorter steps would give more pictures, but some creatures then take another course (`berries` do), and the
  cameras are aimed at the runs as they are. So `tools/film.py` shows the same steps of the same runs at every rate, and mixes the
  two neighbours where a picture falls between two states.
- **Time**: the 34 takes took two hours, simulations included, with three at a time; in a short test that was three times as fast as one after another.
  Flights with an open shutter are the slowest, about two seconds a picture. The cut took 25 minutes, and the film has 876 MB.

### Upright, for phones

`tools/short.py` cuts shorts of 40 seconds, 1080 x 1920 with 60 pictures a second, out of the finished 4K takes. Nothing is drawn anew: an upright
window of a 4K picture is 1215 x 2160, so only the close-ups are enlarged, by less than a half. There are three versions: `mix`, `3d`, and `story`
with a few words in it.

```powershell
python tools/short.py sheet WORK mix sheet.png
python tools/short.py cut WORK MUSIC mix short.mp4
```

- **Every cut is on a beat**, or halfway in one quick run. The song has 130 beats a minute. Most shots last two beats (0.9 seconds), and the two pauses of the song each get one calm
  shot, with a flash and a jump of the camera on the drop after them.
- **Round creatures in the same place and size** seem to turn into each other, even with one cut a beat. Their centres were read off a grid.
- **The end is the beginning.** The last shot ends one picture before the first one starts, with the same window, and 88 beats are 22 whole bars. So the
  short repeats without a seam.
- **Phones cover the edges** with buttons and captions: all words stay within about 900 x 1400 pixels in the middle.

### Thumbnails and covers

`tools/covers.py` makes the thumbnails of the film, the upright covers of the short and the title picture of the readme. `sources` first runs six
recipes finer than usual and draws the creatures large. The volume creatures are drawn twice, on black and on dark green. Where the two pictures
differ there is no creature, and so it can be cut out and placed in front of anything.

```powershell
python tools/covers.py sources WORK
python tools/covers.py thumbnail WORK 2d-3d thumbnail.png
python tools/covers.py cover WORK 2d-3d cover.jpg
```

## Why some clips shook

`berries`, `centipede` and a few others looked as if pictures were missing. In a steady motion the change from one picture to the next is
almost the same as the change after it. So for every pattern of the film the two changes were compared: 1 means a steady motion, 0 that
they have nothing in common, and below 0 matter goes back and forth. Three different causes came out.

| Cause | Where | Remedy |
|---|---|---|
| Too much time between two pictures | All fast creatures, e.g. `berries` with 0.3 units of time per picture | A picture every 0.1 to 0.2 units of time |
| The step is too large, and matter overshoots | `balls`: -0.38 with dt 0.1, 0.99 with 0.05. `berries`: 0.43, 0.80 and 0.96 with 0.1, 0.05 and 0.025. `bells`: 0.53, 0.83, 0.94 | A smaller `world.dt`, if the creature stays the same |
| Matter flips from step to step with every dt | `centipede`: -0.78, -0.77, -0.77. `five-in-a-circle`: about 0 with all three | `--blend 2` or 4: the mean of neighbouring states |

A smaller step is the clean solution, but it is a slightly different rule. `balls`, `centipede` and `five-in-a-circle` look the same with it.
`bells` multiply sooner. **`berries` have their berries only with dt 0.1**: with steps half as long the balls grow together into folds, and the
creature multiplies early. So its recipe stays as it is, and its pictures are means of seven states, with `--between` for the moments that
have no state of their own. That gives 0.48 instead of 0.28 for the pictures of a slow take, and the balls stay sharp.

`berries` also has a skin of its first channel around the balls, thinner than a cell, which `solid` draws as torn green shreds. A run with
twice as many cells to a side makes the skins larger, not whole. What helped was a colour close to that of the balls:
`--colors "#000000,#ff6fa8,#ff5233,#4d73ff"`. The shreds no longer catch the eye, and in a mean of seven states most of them
vanish, because they are at another place in every state.
