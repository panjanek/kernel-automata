# Kernel Automata, version 1

The first program of this repository, with a graphical interface for Windows. Its successor and the film are on the [front page](../README.md).

Exploring artificial life emerging from <a href="https://medium.com/@davidstanojevic43/smoothlife-a-simple-mathematical-overview-478876a6d1ab" target="_blank">continous cellular automata</a>, extension of <a href="https://en.wikipedia.org/wiki/Conway%27s_Game_of_Life" target="_blank">Conway's "Game of Life</a>. <br/>
<br/>
Some patterns generated with this tool: https://www.youtube.com/watch?v=joX_ELfN2YQ

## Inspired by:
* https://www.youtube.com/watch?v=6kiBYjvyojQ
* https://www.youtube.com/watch?v=8wDSQxmAyTw
* https://github.com/Chakazul/Lenia
* https://github.com/duckythescientist/SmoothLife

## Features
* Convolutions and growth implemented with GPU compute shaders. Optimized algorithm using FFT (Cooley)
* One, two or three species (1, 4 or 9 convolution kernels)
* Configurable kernel rings (up to 5)
* Configurable growth function (one or two bell-curve spikes)
* <strong>Everything</strong> configurable in GUI
* Pan & Zoom
* Save/Load configuration as JSON

## GUI

| <p align="center"><img height="1019" height="1019" src="captures/fullsize.png" /><br/>field</p> | <p align="center"><img src="captures/screen.png" height="904"/><br/>controls</p> |
|---|---|

## Observed patterns

| <p align="center"><img src="captures/betterorb.gif" /><br/>orbs</p> | <p align="center"><img src="captures/double-orb.gif" /><br/>double orb</p> | <p align="center"><img src="captures/cells.gif" /><br/>mitosis</p> |
|---|---|---|
| <p align="center"><img src="captures/hoppers2.gif" /><br/>hoppers</p> | <p align="center"><img src="captures/orb-tail.gif" width="224" height="201" /><br/>snakes</p> | <p align="center"><img src="captures/swirl-hoppers.gif" /><br/>swirls</p> |
| <p align="center"><img src="captures/tapes.gif" /><br/>tapeworms</p> | <p align="center"><img src="captures/big-cell.gif" /><br/>cell</p> | <p align="center"><img src="captures/throbe.gif" /><br/>throbes</p> |
| <p align="center"><img src="captures/displace.gif" /><br/>displace</p> | <p align="center"><img src="captures/lattice.gif" /><br/>growth</p> | <p align="center"><img src="captures/net.gif" /><br/>net</p> |
| <p align="center"><img src="captures/3ch-bigcell.gif" /><br/>cell 3c</p> | <p align="center"><img src="captures/3ch-competing.gif" /><br/>plasma 3c</p> | <p align="center"><img src="captures/3ch-tissue.gif" /><br/>tissue 3c</p> |
