namespace KernelAutomata.Core.Output;

/// <summary>A place in pixels of the state. In a flat world z is 0.</summary>
public readonly record struct Place(double X, double Y, double Z = 0);

/// <summary>
/// Where a world is seen from. In a volume, without turn and tilt, x points to the right, y down and z away from the viewer,
/// so a layer looks like a flat world. A flat world drawn as bars looks like its flat picture from straight above (tilt 90).
/// </summary>
/// <param name="Turn">Degrees the camera has gone around the vertical axis, to the left.</param>
/// <param name="Tilt">Degrees the camera is above the middle of the scene, up to 90.</param>
/// <param name="Zoom">1: the whole box fits into the picture from every direction.</param>
/// <param name="At">What it looks at; by default the middle of the world. A volume in a box shows the box around it.</param>
/// <param name="Eye">
/// Where the camera itself is, for a flight between creatures; then At and Zoom do not matter, and it may look upwards. Over a
/// flat world z is its height above the plane. In a volume it needs endless copies.
/// </param>
public sealed record Camera(double Turn = 30, double Tilt = 25, double Zoom = 1, Place? At = null, Place? Eye = null);

/// <summary>What matter in a volume is made of.</summary>
public enum Material
{
    /// <summary>Bodies one can look into.</summary>
    Soft,

    /// <summary>Closed surfaces, like clay.</summary>
    Solid,

    /// <summary>Clear bodies with reflections on their skins.</summary>
    Glass,

    /// <summary>Matter that shines by itself, without lamp or shadows.</summary>
    Glow,

    /// <summary>A ball for every cell, larger where there is more matter.</summary>
    Beads,

    /// <summary>Specks of light at random places, brighter where there is more matter.</summary>
    Dots,

    /// <summary>Thin horizontal plates with gaps between them.</summary>
    Layers,
}

/// <summary>How matter in a volume becomes visible.</summary>
/// <param name="Density">1: bodies with a visible inside. Larger: solid surfaces. Smaller: like an X-ray picture.</param>
/// <param name="Frame">Draws the edges of the box.</param>
/// <param name="Endless">Repeats the box in all directions, as the world does, until it fades into the background.</param>
/// <param name="Grain">Size of beads, distance of dots and layers, in pixels of the state.</param>
/// <param name="Samples">Rays per pixel and direction; 2 means four rays.</param>
/// <param name="Fog">Among endless copies: so far from the middle of the scene, in pixels of the state, everything has vanished. 0: no fog.</param>
/// <param name="Blur">Among endless copies: see <see cref="BarLook"/>.</param>
/// <param name="Wires">Draws the edges of the box as grey wires so thick, in percent of the picture's height. 0: as faint lines.</param>
public sealed record VolumeLook(double Density = 1, bool Frame = true, Material Material = Material.Soft, bool Endless = false, double Grain = 1, int Samples = 1,
    double Fog = 0, double Blur = 0, double Wires = 0);

public enum BarShape { Square, Round, Smooth }

/// <summary>How a flat world becomes a landscape: matter stands on the plane as high as its value.</summary>
/// <param name="Height">Height of a full cell, in pixels of the state.</param>
/// <param name="Samples">Rays per pixel and direction.</param>
/// <param name="Lines">Distance of the lines of a faint grid on the plane, in pixels of the state; it fades in as the camera leaves the view from above. 0: none.</param>
/// <param name="Fog">So far from what the camera looks at everything has vanished, in pixels of the state. 0: only the horizon is hazy.</param>
/// <param name="Blur">Width of a point at the horizon in percent of the picture's height; what the camera looks at stays sharp. 0: everything is sharp.</param>
public sealed record BarLook(BarShape Shape = BarShape.Square, double Height = 10, int Samples = 3, double Lines = 0, double Fog = 0, double Blur = 0);

/// <summary>A part of a volume in pixels of the state; may reach across the edges of the world.</summary>
public sealed record Box(double Left, double Top, double Front, double Width, double Height, double Depth);
