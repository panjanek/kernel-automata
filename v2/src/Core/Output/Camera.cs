namespace KernelAutomata.Core.Output;

/// <summary>
/// Where a volume is seen from. Without turn and tilt x points to the right, y down and z away from the viewer, so a layer
/// looks like a flat world.
/// </summary>
/// <param name="Turn">Degrees the camera has gone around the vertical axis, to the left.</param>
/// <param name="Tilt">Degrees the camera is above the middle of the scene, up to 90.</param>
/// <param name="Zoom">1: the whole box fits into the picture from every direction.</param>
public sealed record Camera(double Turn = 30, double Tilt = 25, double Zoom = 1);

/// <summary>How matter in a volume becomes visible.</summary>
/// <param name="Density">1: bodies with a visible inside. Larger: solid surfaces. Smaller: like an X-ray picture.</param>
/// <param name="Frame">Draws the edges of the box.</param>
public sealed record VolumeLook(double Density = 1, bool Frame = true);

/// <summary>A part of a volume in pixels of the state; may reach across the edges of the world.</summary>
public sealed record Box(double Left, double Top, double Front, double Width, double Height, double Depth);
