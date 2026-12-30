using System.Diagnostics;
using KernelAutomata.Core;
using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Cli;

/// <summary>ka sweep: runs a recipe with many values of one or two parameters and draws the map.</summary>
public static class SweepCommand
{
    public const string Help = $"""
        ka sweep <recipe.json> --x path=from:to:count [--y path=from:to:count] [options]

          Writes sheet.png, a map of the last states, and sweep.csv with one row per world. Shapes, speed, turning,
          divisions, mergers and deaths are observed during the second half of the run. Lists work too: --x params.mu=0.1,0.15,0.3

          --steps N           steps to simulate (default 2000)
          --scale S, --seed N, --set path=value, --watch A,B, --out DIR
                              as in ka run; --set world.size=[256,256] makes sweeps faster
          --tile N            largest width and height of a picture in pixels (default 160)
        {PaletteOption.Help}
          --force             replace an existing sweep in the output folder
        """;

    private const int MaximumWorlds = 2000;

    public static object Run(Arguments args, CancellationToken cancel)
    {
        string recipePath = args.Positional(0, "recipe file");
        var x = SweepAxis.Parse("x", args.Text("x") ?? throw new UsageException("--x path=from:to:count is needed"));
        var y = args.Text("y") is string text ? SweepAxis.Parse("y", text) : null;
        long steps = args.Integer("steps", 2) ?? 2000;
        int tile = (int)(args.Integer("tile", 16) ?? 160);
        var palette = PaletteOption.Read(args);
        var start = StartOptions.Read(args, recipePath);
        string? outPath = args.Text("out");
        bool force = args.Flag("force");
        args.RejectUnknown(1);

        var total = Stopwatch.StartNew();
        string[] rows = y?.Values ?? [""];
        if (rows.Length * x.Values.Length > MaximumWorlds)
            throw new UsageException($"{rows.Length * x.Values.Length} worlds are too many for one sweep; the limit is {MaximumWorlds}");
        var recipe = start.Load();
        var models = rows.SelectMany(vy => x.Values.Select(vx =>
            new SimulationModel(start.Load(y == null ? [$"{x.Path}={vx}"] : [$"{x.Path}={vx}", $"{y.Path}={vy}"]), start.Scale))).ToArray();
        if (models.Any(m => m.Width != models[0].Width || m.Height != models[0].Height))
            throw new UsageException("the size of the world cannot change within a sweep");
        foreach (string warning in models.SelectMany(m => m.Warnings).Distinct())
            Console.Error.WriteLine($"warning: {warning}");
        int[]? watched = start.Watched(recipe);

        using var gpu = new GpuContext();
        var folder = RunFolder.Create(outPath, $"{recipe.Name}-sweep", force);
        folder.WriteSummary(new { command = "sweep", ok = false, recipe = recipe.Name, outcome = "running" }); // replaced at the end
        File.WriteAllText(folder.PathOf("recipe.json"), RecipeFile.ToJson(recipe));
        Console.Error.WriteLine($"{recipe.Name}: {models.Length} worlds of {models[0].Width} x {models[0].Height}, {steps} steps on {gpu.Name}");

        var results = new BatchResult?[models.Length];
        var tiles = new Image?[models.Length];
        int done = 0;
        foreach (var (index, result) in new Batch(gpu, OutputFile.Workers).Run(models, steps, watched, cancel))
        {
            tiles[index] = RunReader.Thumbnail(result.State, recipe.Channels.Length, result.Model.Width, result.Model.Height, tile, palette);
            results[index] = result with { State = [] }; // states of all worlds may not fit into memory
            if (++done % 16 == 0 || done == models.Length) Console.Error.WriteLine($"{done} of {models.Length} worlds");
        }

        WriteTable(folder.PathOf("sweep.csv"), recipe, x, y, results);
        if (done > 0)
        {
            var empty = tiles.First(t => t != null)!;
            Sheet.Grid([.. tiles.Select(t => t ?? new Image(empty.Width, empty.Height, new Color(0.3f, 0.3f, 0.3f)))],
                $"across: {x.Path}{(y == null ? "" : $"   down: {y.Path}")}", x.Values, rows).Save(folder.PathOf("sheet.png"));
        }
        var summary = new
        {
            command = "sweep",
            ok = true,
            recipe = recipe.Name,
            @out = folder.Root,
            outcome = done < models.Length ? "interrupted" : "done",
            worlds = done,
            steps,
            x,
            y,
            outcomes = results.OfType<BatchResult>().GroupBy(r => Outcome.Classify(r.Metrics)).ToDictionary(g => g.Key, g => g.Count()),
            behaviours = results.OfType<BatchResult>().GroupBy(Behaviour.Of).ToDictionary(g => g.Key, g => g.Count()),
            seconds = Math.Round(total.Elapsed.TotalSeconds, 2),
            gpu = gpu.Name,
            driver = gpu.DriverVersion,
        };
        folder.WriteSummary(summary);
        return summary;
    }

    private static void WriteTable(string path, Recipe recipe, SweepAxis x, SweepAxis? y, BatchResult?[] results)
    {
        using var csv = new StreamWriter(path);
        csv.WriteLine($"{Quote(x.Path)},{(y == null ? "" : Quote(y.Path) + ",")}outcome,behaviour,{Metrics.CsvHeader(recipe.Channels)},{Population.CsvHeader}");
        for (int i = 0; i < results.Length; i++)
            if (results[i] is BatchResult r)
                csv.WriteLine($"{Quote(x.Values[i % x.Values.Length])},{(y == null ? "" : Quote(y.Values[i / x.Values.Length]) + ",")}"
                    + $"{Outcome.Classify(r.Metrics)},{Behaviour.Of(r)},{r.Metrics.ToCsv()},{r.Population.ToCsv()}");
    }

    private static string Quote(string text) => text.IndexOfAny([',', '"']) < 0 ? text : $"\"{text.Replace("\"", "\"\"")}\"";
}
