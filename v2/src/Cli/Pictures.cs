using System.Globalization;
using KernelAutomata.Core;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>How volumes are drawn. Turn and tilt may change from the first to the last picture of a video.</summary>
internal sealed record VolumeOptions((double From, double To) Turn, (double From, double To) Tilt, double Zoom, VolumeLook Look)
{
    public const string Help = """
        for worlds with three dimensions:
          --turn D            degrees the camera stands to the left (default 30); in a video FROM:TO, e.g. 0:360
          --tilt D            degrees the camera stands above the scene (default 25); in a video FROM:TO
          --density V         1 shows the inside of creatures (default), more is solid, less is like an X-ray picture
          --no-frame          leaves out the edges of the box
        """;

    public const string Flag = "no-frame";

    public static readonly VolumeOptions Default = new((30, 30), (25, 25), 1, new VolumeLook());

    /// <param name="zoomable">Only where --zoom does not mean something else.</param>
    public static VolumeOptions Read(Arguments args, bool zoomable = false) => new(
        Range(args, "turn", Default.Turn), Range(args, "tilt", Default.Tilt), zoomable ? args.Number("zoom") ?? 1 : 1,
        new VolumeLook(args.Number("density") ?? 1, !args.Flag(Flag)));

    /// <param name="share">0 for the first picture of a video, 1 for the last.</param>
    public Camera CameraAt(double share) => new(Turn.From + (Turn.To - Turn.From) * share, Tilt.From + (Tilt.To - Tilt.From) * share, Zoom);

    private static (double, double) Range(Arguments args, string name, (double, double) otherwise)
    {
        if (args.Text(name) is not string text) return otherwise;
        double[] ends = [.. text.Split(':').Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : double.NaN)];
        return ends.Length is 1 or 2 && !ends.Any(double.IsNaN) ? (ends[0], ends[^1]) : throw new UsageException($"--{name} must be DEGREES or FROM:TO, got '{text}'");
    }
}

/// <summary>
/// Draws states of flat worlds and volumes. Volumes are drawn on the GPU, so only the thread that owns it may ask for them.
/// </summary>
internal sealed class Pictures(GpuContext? gpu, Palette palette, VolumeOptions volume) : IDisposable
{
    public const string ZoomHelp = "--zoom N            width of the close-ups in world units (default 128)";

    private const int VolumeSize = 720;

    private VolumePainter? painter;

    /// <summary>A small picture of the whole world.</summary>
    public Image Thumbnail(SimulationModel model, float[] state, int limit)
    {
        if (!model.Grid.IsFlat) return Volume(model, state, limit, limit);
        var view = View.Thumbnail(model.Width, model.Height, limit);
        return Flat(model, state, view);
    }

    /// <summary>The whole world: a pixel for every cell of a flat one, a view in a usual size of a volume.</summary>
    public Image Whole(SimulationModel model, float[] state) => model.Grid.IsFlat
        ? palette.Paint(model.Show(state), model.Shown.Length, model.Width, model.Height) : Volume(model, state, VolumeSize, VolumeSize);

    /// <summary>A close-up of the creature in the last state of a world.</summary>
    public Image Portrait(BatchResult result, double units, int pixels)
    {
        var (model, grid) = (result.Model, result.Model.Grid);
        var creature = result.Tracker.Alive.Where(c => c.Established && !c.Last.Spans).MaxBy(c => c.Last.Area);
        double Middle(Func<Core.Analysis.Sighting, double> place, int size) => creature == null ? size / 2.0 : place(creature.Last) * model.Scale;
        double x = Middle(s => s.X, grid.Width), y = Middle(s => s.Y, grid.Height), size = Math.Min(units * model.Scale, Math.Min(grid.Width, grid.Height));
        if (grid.IsFlat) return Flat(model, result.State, new View(x - size / 2, y - size / 2, size, size, pixels, pixels));
        double z = Middle(s => s.Z, grid.Depth);
        size = Math.Min(size, grid.Depth);
        return Volume(model, result.State, pixels, pixels, new Box(x - size / 2, y - size / 2, z - size / 2, size, size, size));
    }

    private Image Flat(SimulationModel model, float[] state, View view) => Flat((model.Show(state), model.Shown.Length), model.Grid, view);

    /// <param name="layer">[channel][y][x] as shown; of a volume one layer.</param>
    public Image Flat((float[] Values, int Channels) layer, Grid grid, View view) =>
        palette.Paint(view.Apply(layer.Values, layer.Channels, grid.Width, grid.Height), layer.Channels, view.OutputWidth, view.OutputHeight);

    public Image Volume(SimulationModel model, float[] state, int width, int height, Box? part = null)
    {
        Load(model, state);
        return Again(volume.CameraAt(0), width, height, part);
    }

    public void Load(SimulationModel model, float[] state) => (painter ??= new VolumePainter(gpu ?? throw new InvalidOperationException("volumes need the GPU")))
        .Load(model.Show(state), model.Shown.Length, model.Grid);

    /// <summary>The state loaded last, seen by another camera.</summary>
    public Image Again(Camera camera, int width, int height, Box? part) => painter!.Draw(palette, camera, volume.Look, width, height, part);

    public void Dispose() => painter?.Dispose();
}
