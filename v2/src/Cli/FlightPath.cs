using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>The way of a camera that flies through a world itself, given with --eye, and looks where it flies.</summary>
/// <param name="volume">A volume is flown through in all directions. Over a flat world the third number is the height, and the view is level.</param>
/// <param name="target">What it looks at instead, given with --at: places in a volume, or on the ground of a flat world.</param>
public sealed class FlightPath(Keyframes[] axes, bool volume, Keyframes[]? target = null)
{
    public const string Option = "eye";

    public static FlightPath? Read(Arguments args, bool volume)
    {
        if (FollowPath.ReadPlaces(args, 3, Option, volume ? "X,Y,Z" : "X,Y,HEIGHT") is not { } axes) return null;
        foreach (string other in new[] { "zoom", "crop", "blur" })
            if (args.Text(other) != null) throw new UsageException($"--{Option} does not work with --{other}");
        if (args.Flag(FollowPath.Flag)) throw new UsageException($"--{Option} does not work with --{FollowPath.Flag}");
        return new(axes, volume, FollowPath.ReadPlaces(args, volume ? 3 : 2));
    }

    /// <param name="share">0 at the start of the video, 1 at its end.</param>
    /// <returns>In world units. The camera never dives below what was given.</returns>
    public Place At(double share) => new(axes[0].Passing(share), axes[1].Passing(share), volume ? axes[2].Passing(share) : axes[2].At(share));

    /// <summary>
    /// Where it flies to, in degrees as <see cref="Camera"/> has them. A bend is seen from half a leg before to half a leg after
    /// this moment, so that the view turns evenly. With something to look at, the direction to it: two smooth curves, one for
    /// the camera and one for its target, are the only way to turn the head freely that never trembles.
    /// </summary>
    public (double Turn, double Tilt) Direction(double share)
    {
        if (target != null)
        {
            var (eye, to) = (At(share), target.Select(a => a.Passing(share)).ToArray());
            var (x, y) = (to[0] - eye.X, to[1] - eye.Y);
            return volume ? (Degrees(x, to[2] - eye.Z), Degrees(y, Math.Sqrt(x * x + (to[2] - eye.Z) * (to[2] - eye.Z)))) : (Degrees(x, -y), Degrees(eye.Z, Math.Sqrt(x * x + y * y)));
        }
        double half = 0.5 / Math.Max(axes[0].Count - 1, 1);
        var way = axes.Select(a => a.Passing(share + half) - a.Passing(share - half)).ToArray();
        return volume ? (Degrees(way[0], way[2]), Degrees(way[1], Math.Sqrt(way[0] * way[0] + way[2] * way[2]))) : (Degrees(way[0], -way[1]), 0);

        static double Degrees(double across, double along) => Math.Atan2(across, along) * 180 / Math.PI;
    }
}
