using System.Globalization;
using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>How volumes are drawn, shared by all commands that draw. Turn and tilt may change during a video.</summary>
internal sealed record VolumeOptions(Keyframes Turn, Keyframes Tilt, VolumeLook Look)
{
    public const string Help = """
        for worlds with three dimensions:
          --turn D            degrees the camera stands to the left (default 30)
          --tilt D            degrees the camera stands above the scene (default 25)
          --look NAME         soft (default): bodies one can look into; solid, glass, glow; beads: a ball for every pixel;
                              dots: specks of light; layers: thin plates
          --density V         1 shows the inside of soft creatures (default), more is solid, less like an X-ray picture
          --grain V           size of beads, distance of dots and layers in world units (default 1)
          --endless           repeats the world in all directions instead of drawing a box
          --fog V             with --endless: hides what is further than V world units from the middle of the scene
          --blur V            with --endless: depth blur, see --bars
          --samples N         N x N rays per pixel; smoother edges, slower (default 1, or 2 for solid, beads and layers)
          --wires V           draws the edges of the box as grey wires so thick, in percent of the picture's height, e.g. 0.4
          --no-frame          leaves out the edges of the box
        """;

    private const string NoFrame = "no-frame", Endless = "endless";

    public static readonly string[] Flags = [NoFrame, Endless];

    public static readonly VolumeOptions Default = new(new(30), new(25), new VolumeLook());

    /// <param name="scale">Pixels of the state per world unit, if it is known already.</param>
    public static VolumeOptions Read(Arguments args, double scale = 1, double tilt = 25, double turn = 30)
    {
        var material = Name(args, "look", Material.Soft);
        int samples = Samples(args) ?? (material is Material.Solid or Material.Beads or Material.Layers ? 2 : 1);
        return new(Frames(args, "turn") ?? new(turn), Frames(args, "tilt") ?? new(tilt),
            new VolumeLook(args.Number("density") ?? 1, !args.Flag(NoFrame), material, args.Flag(Endless), (args.Number("grain") ?? 1) * scale, samples,
                (args.Number("fog") ?? 0) * scale, args.Number("blur") ?? 0, args.Number("wires") ?? 0));
    }

    public Camera CameraAt(double share) => new(Turn.At(share), Tilt.At(share));

    public static int? Samples(Arguments args) => args.Integer("samples", 1) is not long n ? null : n <= 8 ? (int)n : throw new UsageException("--samples must be 1 to 8");

    /// <summary>One of the names of an enumeration, written in small letters.</summary>
    public static T Name<T>(Arguments args, string option, T otherwise) where T : struct, Enum
    {
        if (args.Text(option) is not string text) return otherwise;
        return Enum.GetNames<T>().Any(n => n.Equals(text, StringComparison.OrdinalIgnoreCase)) ? Enum.Parse<T>(text, ignoreCase: true)
            : throw new UsageException(Suggestions.Unknown(option, text, Enum.GetNames<T>().Select(n => n.ToLowerInvariant())));
    }

    /// <summary>One number, or several for evenly spaced moments of a video: 0:360 or 1:1:3.</summary>
    /// <param name="above">Smallest value that is not allowed.</param>
    public static Keyframes? Frames(Arguments args, string name, double above = double.NegativeInfinity)
    {
        if (args.Text(name) is not string text) return null;
        double[] values = [.. text.Split(':').Select(Number)];
        return values.All(v => v > above) ? new(values) // also false for what is not a number
            : throw new UsageException($"--{name} must be a number{(double.IsFinite(above) ? $" above {above}" : "")}, or several for evenly spaced moments like 1:2:1, got '{text}'");
    }

    internal static double Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : double.NaN;
}
