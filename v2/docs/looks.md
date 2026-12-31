# Looks: palettes, materials and views

How the same states look with the options of `ka render`. What each option does is in the
[README](../README.md#pictures-and-videos).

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

Worlds of 256 or 512 pixels are best. In finer ones the bars become too thin to be seen; `--bar-size` joins them.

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
- **Steep walls of `smooth` show ripples** as wide as a pixel. A finer run should make them smaller; not tried yet.
- **Cut surfaces at the edge of a box** can be a feature: in `tubes` they show the rings inside.
