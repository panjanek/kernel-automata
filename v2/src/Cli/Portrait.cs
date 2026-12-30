using KernelAutomata.Core;
using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>A close-up of the creature in the last state of a world.</summary>
internal static class Portrait
{
    public const string Help = "--zoom N            width of the close-ups in world units (default 128)";

    public static Image Of(BatchResult result, double units, int pixels, Palette palette)
    {
        var model = result.Model;
        int channels = model.Shown.Length, width = model.Width, height = model.Height;
        var creature = result.Tracker.Alive.Where(c => c.Established && !c.Last.Spans).MaxBy(c => c.Last.Area);
        var (x, y) = creature == null ? (width / 2.0, height / 2.0) : (creature.Last.X * model.Scale, creature.Last.Y * model.Scale);
        double size = Math.Min(units * model.Scale, Math.Min(width, height));
        var view = new View(x - size / 2, y - size / 2, size, size, pixels, pixels);
        return palette.Paint(view.Apply(model.Show(result.State), channels, width, height), channels, pixels, pixels);
    }
}
