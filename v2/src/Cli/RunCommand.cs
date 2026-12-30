using System.Diagnostics;
using System.Reflection;
using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Expressions;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Cli;

/// <summary>ka run: simulates one recipe and records what happens.</summary>
public static class RunCommand
{
    public const string Help = $"""
        ka run <recipe.json> [options]

          --steps N           steps to simulate (default 5000)
          --scale S           pixels per world unit; larger is sharper, not a bigger world (default 1)
          --seed N            replaces init.seed
          --set path=value    replaces any recipe value, e.g. --set params.mu=0.2 (repeatable)
          --out DIR           output folder (default runs/<name>-<time>)
          --metrics-every N   steps between metric rows (default steps / 100)
          --track-every N     steps between looks at the creatures; 0 turns tracking off (default 1 unit of time)
          --frames-every N    steps between PNG frames (default: only the last state)
          --states-every N    steps between saved states (default: only the last state)
          --watch A,B         channels that make up the creatures (default all)
        {PaletteOption.Help}
          --force             replace an existing run in the output folder
        """;

    // states waiting for a worker thread are limited to about this much memory
    private const long PendingBytes = 1L << 30;

    // sheet.png shows the run at this many evenly spaced moments
    private const int SheetTiles = 8, SheetTileSize = 256;

    public static object Run(Arguments args, CancellationToken cancel)
    {
        string recipePath = args.Positional(0, "recipe file");
        long steps = args.Integer("steps", 1) ?? 5000;
        double scale = args.Number("scale") ?? 1;
        long? seed = args.Integer("seed", 0);
        string[] overrides = args.All("set");
        string? outPath = args.Text("out");
        long metricsEvery = args.Integer("metrics-every", 1) ?? Math.Max(1, steps / 100);
        long framesEvery = args.Integer("frames-every", 1) ?? steps;
        long statesEvery = args.Integer("states-every", 1) ?? steps;
        long? trackOption = args.Integer("track-every", 0);
        string[]? watch = args.Text("watch")?.Split(',');
        var palette = PaletteOption.Read(args);
        bool force = args.Flag("force");
        args.RejectUnknown(1);

        if (!File.Exists(recipePath))
            throw new UsageException($"recipe '{recipePath}' does not exist");
        if (seed != null)
            overrides = [.. overrides, $"init.seed={seed}"];

        var total = Stopwatch.StartNew();
        var recipe = RecipeFile.Load(recipePath, overrides);
        var model = new SimulationModel(recipe, scale);
        int[] watched = [.. (watch ?? recipe.Channels).Select(name => Array.IndexOf(recipe.Channels, name) is var c and >= 0 ? c
            : throw new UsageException(Suggestions.Unknown("channel", name, recipe.Channels)))];
        foreach (string warning in model.Warnings)
            Console.Error.WriteLine($"warning: {warning}");

        using var gpu = new GpuContext();
        using var engine = Engine.Create(gpu, model);
        var folder = new RunFolder(outPath ?? Path.Combine("runs", $"{recipe.Name}-{DateTime.Now:yyyyMMdd-HHmmss}"), force);
        folder.WriteSummary(new { command = "run", ok = false, recipe = recipe.Name, outcome = "running" }); // replaced at the end
        File.WriteAllText(folder.PathOf("recipe.json"), RecipeFile.ToJson(recipe));
        Console.Error.WriteLine($"{recipe.Name}: {model.Width} x {model.Height}, {recipe.Channels.Length} channels, {steps} steps on {gpu.Name}");

        int channels = recipe.Channels.Length, width = model.Width, height = model.Height;
        long stateBytes = (long)channels * width * height * sizeof(float);
        var background = new BackgroundWriter((int)Math.Clamp(PendingBytes / (2 * stateBytes), 2, 2 * Environment.ProcessorCount));
        double dt = recipe.World.Dt;
        long trackEvery = trackOption ?? Math.Max(1, (long)Math.Round(1 / dt));
        var tracker = trackEvery > 0 ? new CreatureTracker(width, height, scale, dt) : null;
        using var csv = new StreamWriter(folder.PathOf("metrics.csv"));
        csv.WriteLine(Metrics.CsvHeader(recipe.Channels) + (tracker != null ? "," + Population.CsvHeader : ""));
        var observations = new Observations(background, csv, tracker, dt);

        var tiles = new List<(long Step, Task<Image> Picture)>();
        var simulating = new Stopwatch();
        long step = 0;
        float[] state = engine.ReadState();
        Track();
        Measure(null);
        Save(framesEvery < steps, statesEvery < steps);
        while (step < steps && !cancel.IsCancellationRequested && observations.Last?.IsValid != false)
        {
            long next = new[] { NextMultiple(metricsEvery), NextMultiple(framesEvery), NextMultiple(statesEvery), NextMultiple(trackEvery), NextTile(), steps }.Min();
            bool measure = next % metricsEvery == 0 || next == steps;
            bool tile = next == NextTile();
            bool frame = next % framesEvery == 0 || next == steps, full = next % statesEvery == 0 || next == steps;
            float[]? previous = null;
            simulating.Start();
            if (measure)
            {
                engine.Step((int)(next - 1 - step)); // activity compares two consecutive steps
                simulating.Stop();
                previous = engine.ReadState();
                simulating.Start();
                step = next - 1;
            }
            engine.Step((int)(next - step));
            simulating.Stop();
            step = next;
            if (trackEvery > 0 && step % trackEvery == 0) Track();
            if (measure || frame || full || tile) state = engine.ReadState();
            if (measure) Measure(previous);
            if (tile) Tile();
            Save(frame, full);
            observations.Collect();
        }
        observations.Collect(all: true);

        var last = observations.Last!;
        bool interrupted = step < steps && last.IsValid;
        if (interrupted)
        {
            state = engine.ReadState();
            Save(step % framesEvery != 0, step % statesEvery != 0); // unless already saved above
        }
        background.Finish();
        if (tiles.Count > 0)
            Sheet.Compose([.. tiles.Select(t => ($"step {t.Step}", t.Picture.Result))]).Save(folder.PathOf("sheet.png"));
        if (tracker != null)
        {
            CreatureReport.WriteCreatures(folder.PathOf("creatures.csv"), tracker, dt);
            CreatureReport.WriteTracks(folder.PathOf("tracks.csv"), tracker, recipe.World.Size[0], recipe.World.Size[1]);
        }

        string? error = last.IsValid ? null : $"the state became invalid (not a number) at or before step {last.Step}";
        string outcome = interrupted ? "interrupted" : Outcome.Classify(last);
        var summary = new
        {
            command = "run",
            ok = error == null,
            error,
            recipe = recipe.Name,
            @out = folder.Root,
            outcome,
            steps = step,
            seed = recipe.Init.Seed,
            scale,
            watch,
            size = new[] { width, height },
            stepsPerSecond = Math.Round(step / simulating.Elapsed.TotalSeconds, 1),
            seconds = Math.Round(total.Elapsed.TotalSeconds, 2),
            last = last.IsValid ? new
            {
                mass = Round(last.Mass),
                activity = double.IsNaN(last.Activity) ? (double?)null : Round(last.Activity),
                occupied = Round(last.Occupied),
                blobs = last.Blobs,
                area = Round(last.Area),
                stretch = Round(last.Stretch),
                complexity = Round(last.Complexity),
            } : null,
            creatures = observations.Population is Population p ? new
            {
                count = p.Creatures,
                speed = Round(p.Speed),
                drift = Round(p.Drift),
                turning = Round(p.Turning),
                p.Divisions,
                p.Mergers,
                p.Deaths,
            } : null,
            warnings = model.Warnings,
            gpu = gpu.Name,
            driver = gpu.DriverVersion,
            version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        };
        folder.WriteSummary(summary);
        return error == null ? summary : throw new RunFailedException(error, summary);

        long NextMultiple(long every) => every == 0 ? steps : (step / every + 1) * every;

        long NextTile() => Math.Max(step + 1, steps * (tiles.Count + 1) / SheetTiles);

        void Tile()
        {
            var current = state;
            tiles.Add((step, background.Run(() => RunReader.Thumbnail(current, channels, width, height, SheetTileSize, palette))));
        }

        void Track()
        {
            if (tracker == null) return;
            byte[] matter = engine.ReadMatter(watched);
            observations.Track(step, () => BlobFinder.Find(matter, 0, width, height, scale));
        }

        void Measure(float[]? previous)
        {
            var (at, current) = (step, state);
            observations.Measure(() => Metrics.Measure(at, current, previous, channels, width, height, scale, dt, watched));
        }

        void Save(bool frame, bool full)
        {
            var current = state;
            if (frame)
            {
                string path = folder.Numbered("frames", step, "png");
                background.Run(() => palette.Paint(current, channels, width, height).Save(path));
            }
            if (full)
            {
                string path = folder.Numbered("states", step, "npz");
                background.Run(() => Npz.Write(path, current, channels, width, height));
            }
        }
    }

    private static double Round(double v) => double.Parse(v.ToString("G4"));
}

/// <summary>The run finished badly, but there is a summary to report.</summary>
public sealed class RunFailedException(string message, object summary) : Exception(message)
{
    public object Summary { get; } = summary;
}
