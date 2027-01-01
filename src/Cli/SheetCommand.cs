using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>ka sheet: puts saved states of one or many runs on one page.</summary>
public static class SheetCommand
{
    public const string Help = $"""
        ka sheet <folder> [<folder> ...] --out FILE.png [options]

          One run: all its saved states. Several runs, or a folder that contains runs: the last state of each.

          --tile N            largest width and height of a picture in pixels (default 256)
          --columns N         pictures per row
        {PaletteOption.Help}
        {VolumeOptions.Help}
          --force             replace an existing file
        """;

    public static object Run(Arguments args)
    {
        string[] folders = args.Positionals("run folder");
        string path = args.Text("out") ?? throw new UsageException("--out FILE.png is needed");
        int tile = (int)(args.Integer("tile", 16) ?? 256);
        int? columns = (int?)args.Integer("columns", 1);
        var palette = PaletteOption.Read(args);
        var volume = VolumeOptions.Read(args);
        bool force = args.Flag("force");
        args.RejectUnknown(folders.Length);
        OutputFile.Check(path, ".png", force);

        var runs = folders.SelectMany(RunsIn).Select(f => new RunReader(f)).ToArray();
        var pictures = (runs.Length == 1
            ? runs[0].States.Select(s => (Label: $"step {s.Step}", Run: runs[0], s.Path))
            : runs.Where(r => r.States.Count > 0).Select(r => (Label: $"{r.Name} ({r.Outcome})", Run: r, r.States[^1].Path))).ToArray();
        if (pictures.Length == 0)
            throw new UsageException("there are no saved states to show");

        using var gpu = runs.Any(r => !r.Model.Grid.IsFlat) ? new GpuContext() : null;
        using var painter = new Pictures(gpu, palette, volume);
        (string, Image) Draw((string Label, RunReader Run, string Path) p) => (p.Label, painter.Thumbnail(p.Run.Model, p.Run.Read(p.Path), tile));
        var tiles = gpu != null ? pictures.Select(Draw).ToArray()
            : pictures.AsParallel().AsOrdered().WithDegreeOfParallelism(OutputFile.Workers).Select(Draw).ToArray();
        var page = Sheet.Compose(tiles, columns);
        page.Save(path);
        return new { command = "sheet", ok = true, @out = path, pictures = tiles.Length, size = new[] { page.Width, page.Height } };
    }

    private static IEnumerable<string> RunsIn(string folder)
    {
        if (RunReader.IsRun(folder)) return [folder];
        if (!Directory.Exists(folder)) throw new UsageException($"folder '{folder}' does not exist");
        return Directory.GetDirectories(folder).Where(RunReader.IsRun).Order();
    }
}
