# Kernel Automata

In Conway's [Game of Life](https://en.wikipedia.org/wiki/Conway%27s_Game_of_Life) a cell is alive or dead and counts its eight neighbours. Here
a cell holds any value from 0 to 1 and looks at smooth rings around it, in two or three dimensions. Out of such rules come creatures that crawl,
fly, divide and meet each other. This repository holds a program that runs these worlds on the GPU, searches for new creatures and films them,
and 292 recipes to start from. The rules are relatives of [SmoothLife](https://arxiv.org/abs/1111.1567) and
[Lenia](https://arxiv.org/abs/1812.05433).

![Title of the film: Claude Re-invents Smooth Life. Conway's Game of Life generalized to real numbers and 3D](v2/docs/img/film-title.jpg)

## The film

<!-- FILM LINK: when the film is online, replace the next line with
**[Watch "Claude Re-invents Smooth Life"](https://www.youtube.com/watch?v=...)** (3:49, 4K) -->
**"Claude Re-invents Smooth Life"** (3:49, 4K): *the link follows as soon as the film is online.*

The film shows 34 worlds, each calculated from one recipe in this repository. No creature in it is drawn or animated by hand: the
recipe gives the rule and the start, and the program does the rest. Version 2 of the program, the recipes and the film were made with Claude.
Music: "Push Thru" by The Grey Room / Golden Palms.

### The 34 takes and their recipes

<table>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/01-medusas.jpg" alt="Four creep together, wait and leave"><br><b>1</b> · 0:00<br><a href="v2/recipes/meetings/medusas.json">meetings/medusas</a><br>Four creep together, wait and leave</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/02-berries.jpg" alt="Small balls that grow and split"><br><b>2</b> · 0:22<br><a href="v2/recipes/tired/berries.json">tired/berries</a><br>Small balls that grow and split</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/03-beetles.jpg" alt="Four meet, two of them dissolve"><br><b>3</b> · 0:27<br><a href="v2/recipes/meetings/beetles.json">meetings/beetles</a><br>Four meet, two of them dissolve</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/04-dividers-that-stopped.jpg" alt="Eight that circle and never divide"><br><b>4</b> · 0:38<br><a href="v2/recipes/meetings/dividers-that-stopped.json">meetings/dividers-that-stopped</a><br>Eight that circle and never divide</td>
</tr>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/05-mitosis.jpg" alt="Cells with a nucleus divide"><br><b>5</b> · 0:43<br><a href="v2/recipes/from-v1/mitosis.json">from-v1/mitosis</a><br>Cells with a nucleus divide</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/06-hexagon-cells.jpg" alt="Cells push each other into hexagons"><br><b>6</b> · 0:49<br><a href="v2/recipes/found/divider-1325.json">found/divider-1325</a><br>Cells push each other into hexagons</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/07-ragged-cells.jpg" alt="Cells in a loose, ragged skin"><br><b>7</b> · 0:54<br><a href="v2/recipes/found/divider-0113.json">found/divider-0113</a><br>Cells in a loose, ragged skin</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/08-two-make-many.jpg" alt="Two gliders meet and become a hundred"><br><b>8</b> · 0:59<br><a href="v2/recipes/collisions/two-make-many.json">collisions/two-make-many</a><br>Two gliders meet and become a hundred</td>
</tr>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/09-five-species.jpg" alt="Five species beat each other in a circle"><br><b>9</b> · 1:05<br><a href="v2/recipes/species/five-in-a-circle.json">species/five-in-a-circle</a><br>Five species beat each other in a circle</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/10-centipedes.jpg" alt="Four run at each other, two more appear"><br><b>10</b> · 1:10<br><a href="v2/recipes/meetings/centipedes.json">meetings/centipedes</a><br>Four run at each other, two more appear</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/11-ladders.jpg" alt="They meet and break into shorter pieces"><br><b>11</b> · 1:21<br><a href="v2/recipes/meetings/ladders.json">meetings/ladders</a><br>They meet and break into shorter pieces</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/12-formation.jpg" alt="Nineteen gliders fly on as a flock"><br><b>12</b> · 1:26<br><a href="v2/recipes/collisions/formation.json">collisions/formation</a><br>Nineteen gliders fly on as a flock</td>
</tr>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/13-herd.jpg" alt="Rings and short chains travel together"><br><b>13</b> · 1:32<br><a href="v2/recipes/tired/herd.json">tired/herd</a><br>Rings and short chains travel together</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/14-snakes.jpg" alt="Stripes with thin bridges"><br><b>14</b> · 1:37<br><a href="v2/recipes/from-v1/snakes.json">from-v1/snakes</a><br>Stripes with thin bridges</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/15-holed-worms.jpg" alt="Thick worms with a row of holes"><br><b>15</b> · 1:42<br><a href="v2/recipes/from-v1/ch3-worms2.json">from-v1/ch3-worms2</a><br>Thick worms with a row of holes</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/16-glider-meets-spinner.jpg" alt="Six creatures keep passing each other"><br><b>16</b> · 1:48<br><a href="v2/recipes/meetings/gliders-and-spinners.json">meetings/gliders-and-spinners</a><br>Six creatures keep passing each other</td>
</tr>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/17-flowers.jpg" alt="They open and close in place"><br><b>17</b> · 1:59<br><a href="v2/recipes/meetings/flowers.json">meetings/flowers</a><br>They open and close in place</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/18-three-balls.jpg" alt="Three meet and pass each other"><br><b>18</b> · 2:04<br><a href="v2/recipes/meetings/three-balls.json">meetings/three-balls</a><br>Three meet and pass each other</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/19-molecule.jpg" alt="Its balls merge, split and change places"><br><b>19</b> · 2:09<br><a href="v2/recipes/tired/restless-molecule.json">tired/restless-molecule</a><br>Its balls merge, split and change places</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/20-folding-ring.jpg" alt="A living tube folds and never touches itself"><br><b>20</b> · 2:15<br><a href="v2/recipes/volume-shapes/folding-ring.json">volume-shapes/folding-ring</a><br>A living tube folds and never touches itself</td>
</tr>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/21-beehive.jpg" alt="Layers of knobs around a ball"><br><b>21</b> · 2:26<br><a href="v2/recipes/tired/beehive.json">tired/beehive</a><br>Layers of knobs around a ball</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/22-stingrays.jpg" alt="Three turn away without touching"><br><b>22</b> · 2:31<br><a href="v2/recipes/meetings/stingrays.json">meetings/stingrays</a><br>Three turn away without touching</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/23-divider-3d.jpg" alt="A cell buds, and the bud grows up"><br><b>23</b> · 2:39<br><a href="v2/recipes/volume/divider.json">volume/divider</a><br>A cell buds, and the bud grows up</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/24-two-mouths.jpg" alt="Two balls that open and close"><br><b>24</b> · 2:45<br><a href="v2/recipes/meetings/two-mouths.json">meetings/two-mouths</a><br>Two balls that open and close</td>
</tr>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/25-snail.jpg" alt="A ball turns around its own tail"><br><b>25</b> · 2:47<br><a href="v2/recipes/tired/snail.json">tired/snail</a><br>A ball turns around its own tail</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/26-brain.jpg" alt="A ball folded like a brain"><br><b>26</b> · 2:50<br><a href="v2/recipes/volume-found/worm-1203.json">volume-found/worm-1203</a><br>A ball folded like a brain</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/27-bells.jpg" alt="Bells that swim and divide"><br><b>27</b> · 2:53<br><a href="v2/recipes/tired/bells.json">tired/bells</a><br>Bells that swim and divide</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/28-crowns-multiply.jpg" alt="Crowns split until they fill the world"><br><b>28</b> · 2:58<br><a href="v2/recipes/meetings/crowns-multiply.json">meetings/crowns-multiply</a><br>Crowns split until they fill the world</td>
</tr>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/29-divider-0474.jpg" alt="A bundle of fingers that divides"><br><b>29</b> · 3:03<br><a href="v2/recipes/volume-found/divider-0474.json">volume-found/divider-0474</a><br>A bundle of fingers that divides</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/30-tubes.jpg" alt="Tubes bend, join and close into rings"><br><b>30</b> · 3:09<br><a href="v2/recipes/volume/tubes.json">volume/tubes</a><br>Tubes bend, join and close into rings</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/31-wreaths.jpg" alt="Twelve wreaths, each turned its own way"><br><b>31</b> · 3:20<br><a href="v2/recipes/meetings/wreaths.json">meetings/wreaths</a><br>Twelve wreaths, each turned its own way</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/32-wakes.jpg" alt="Worms avoid where they have been"><br><b>32</b> · 3:25<br><a href="v2/recipes/trails/worms-with-a-wake.json">trails/worms-with-a-wake</a><br>Worms avoid where they have been</td>
</tr>
<tr>
<td width="25%" valign="top"><img src="v2/docs/img/film/33-balls.jpg" alt="Balls condense out of smoke and agree on a direction"><br><b>33</b> · 3:30<br><a href="v2/recipes/tired/balls.json">tired/balls</a><br>Balls condense out of smoke and agree on a direction</td>
<td width="25%" valign="top"><img src="v2/docs/img/film/34-crowns.jpg" alt="Four meet, some stop for good"><br><b>34</b> · 3:36<br><a href="v2/recipes/meetings/crowns.json">meetings/crowns</a><br>Four meet, some stop for good</td>
<td></td>
<td></td>
</tr>
</table>

## Build it and replay a take

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), a GPU with OpenGL 4.5, and [ffmpeg](https://ffmpeg.org) on the
search path for videos. It was tested on Windows 11 with an Intel Arc 140T, a GPU built into a laptop processor.

```powershell
git clone https://github.com/panjanek/kernel-automata
cd kernel-automata/v2
dotnet build src/Cli -c Release
```

Check that your GPU calculates correctly (a few seconds):

```powershell
./src/Cli/bin/Release/net10.0/ka.exe selftest
```

Take 3, the beetles: simulate them, then draw a video with a camera of your own. On the laptop this took 16 and 37 seconds.

```powershell
./src/Cli/bin/Release/net10.0/ka.exe run recipes/meetings/beetles.json --steps 900 --states-every 2 --scale 2 --out runs/beetles
./src/Cli/bin/Release/net10.0/ka.exe render runs/beetles --out runs/beetles.mp4 --palette lava --bars smooth --tilt 90:60:25 --turn 0:40 --zoom 1:1:1.6
```

With [Python](https://www.python.org) 3.10 or newer, `film.py` draws a take as it is in the film, with the same camera and colours. Take 26,
`brain`, took 18 seconds. Most others take longer and need up to 5 GB of disk space while they are drawn.

```powershell
python tools/film.py takes runs/film brain
```

The video is then in `runs/film/takes`. The names of all takes are in [film.py](v2/tools/film.py). On another GPU tiny rounding
differences grow with time, so creatures of a crowd may end up in other places than in the film.

## Where to go next

| | |
|---|---|
| [Manual](v2/README.md) | All commands, how a recipe is written, how to search for creatures and film them |
| [Catalog](v2/docs/catalog.html) | 277 patterns with pictures, to search and filter. GitHub shows only its source: open `docs/catalog.html` from your copy in a browser |
| [Recipes](v2/recipes) | All recipes as JSON, with overviews of the creatures [found by search](v2/recipes/found/README.md), those [in volumes](v2/recipes/volume-found/README.md) and those of [tired matter](v2/recipes/tired/README.md) |
| [Looks](v2/docs/looks.md) | Palettes, materials and cameras side by side, and [what making the film taught](v2/docs/looks.md#the-film) |
| [Design](v2/docs/DESIGN.md) | Review of version 1, literature, algorithm, measurements and roadmap |

Eight studies, each with its results, also the negative ones:

1. [Rules that tell left from right](v2/docs/studies/1-chirality.md)
2. [Creatures that get a second colour](v2/docs/studies/2-colours.md)
3. [Creatures that sense where they have been](v2/docs/studies/3-trails.md)
4. [Other forms of growth and rings](v2/docs/studies/4-shapes.md)
5. [What happens when two meet](v2/docs/studies/5-collisions.md)
6. [Species that carry their rule with them](v2/docs/studies/6-species.md)
7. [Knots, shells and corkscrews: only in three dimensions](v2/docs/studies/7-only-in-3d.md)
8. [Changed formulas and tired matter](v2/docs/studies/8-three-ideas.md)

## Version 1

The project began as a Windows program in which everything is set in a graphical interface. It is still here: [about version 1](v1/README.md), with pictures of its patterns. A video of them:
[When Simple Rules Create Life-Like Complexity](https://www.youtube.com/watch?v=joX_ELfN2YQ).

It was inspired by:

- [Lenia - Artificial Life from Algorithms](https://www.youtube.com/watch?v=6kiBYjvyojQ), a video by Birdbrain
- [Neat AI does Smooth Life](https://www.youtube.com/watch?v=8wDSQxmAyTw), a video by Neat AI
- [Lenia](https://github.com/Chakazul/Lenia) by Chakazul
- [SmoothLife](https://github.com/duckythescientist/SmoothLife) by duckythescientist

## License

[Apache 2.0](LICENSE)
