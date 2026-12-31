using KernelAutomata.Core;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>
/// Draws states of flat worlds and volumes. Volumes and bars are drawn on the GPU, so only the thread that owns it may ask
/// for them.
/// </summary>
internal sealed class Pictures(GpuContext? gpu, Palette palette, VolumeOptions volume) : IDisposable
{
    public const string ZoomHelp = "--zoom N            width of the close-ups in world units (default 128)";

    private const int VolumeSize = 720;

    private VolumePainter? painter;
    private BarPainter? bars;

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

    private Image Volume(SimulationModel model, float[] state, int width, int height, Box? part = null)
    {
        Load(model, state);
        return Again(volume.CameraAt(0), width, height, part);
    }

    public void Load(SimulationModel model, float[] state) => LoadShown(model, model.Show(state));

    /// <param name="shown">See <see cref="SimulationModel.Show"/>.</param>
    public void LoadShown(SimulationModel model, float[] shown) => (painter ??= new VolumePainter(Gpu)).Load(shown, model.Shown.Length, model.Grid);

    /// <summary>The state loaded last, seen by another camera.</summary>
    public Image Again(Camera camera, int width, int height, Box? part, VolumeLook? look = null) => painter!.Draw(palette, camera, look ?? volume.Look, width, height, part);

    /// <param name="merged">So many cells in a row become one bar.</param>
    public void LoadBars((float[] Values, int Channels) layer, Grid grid, int merged, BarShape shape)
    {
        var view = new View(0, 0, grid.Width, grid.Height, grid.Width / merged, grid.Height / merged);
        (bars ??= new BarPainter(Gpu)).Load(view.Apply(layer.Values, layer.Channels, grid.Width, grid.Height), layer.Channels, view.OutputWidth, view.OutputHeight, palette, shape);
    }

    /// <summary>The world loaded last by <see cref="LoadBars"/>. All lengths are in bars.</summary>
    public Image Bars(Camera camera, BarLook look, double wide, int width, int height, (Camera, Camera)? shutter) => bars!.Draw(camera, look, wide, width, height, shutter);

    private GpuContext Gpu => gpu ?? throw new InvalidOperationException("this picture needs the GPU");

    public void Dispose()
    {
        painter?.Dispose();
        bars?.Dispose();
    }
}
