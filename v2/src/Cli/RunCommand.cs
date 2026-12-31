using System.Diagnostics;
using System.Reflection;
using KernelAutomata.Core.Analysis;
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
          --states-from N     first of these steps (default 0)
          --watch A,B         channels that make up the creatures (default all)
        {PaletteOption.Help}
        {VolumeOptions.Help}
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
        var start = StartOptions.Read(args, recipePath);
        string? outPath = args.Text("out");
        long metricsEvery = args.Integer("metrics-every", 1) ?? Math.Max(1, steps / 100);
        long framesEvery = args.Integer("frames-every", 1) ?? steps;
        long statesEvery = args.Integer("states-every", 1) ?? steps;
        long statesFrom = args.Integer("states-from", 0) ?? 0;
        long? trackOption = args.Integer("track-every", 0);
        var palette = PaletteOption.Read(args);
        var volume = VolumeOptions.Read(args);
        bool force = args.Flag("force");
        args.RejectUnknown(1);

        var total = Stopwatch.StartNew();
        var recipe = start.Load();
        double scale = start.Scale;
        var model = new SimulationModel(recipe, scale);
        int[] watched = start.Watched(recipe) ?? [.. Enumerable.Range(0, recipe.Channels.Length)];
        foreach (string warning in model.Warnings)
            Console.Error.WriteLine($"warning: {warning}");

        using var gpu = new GpuContext();
        using var engine = Engine.Create(gpu, model);
        using var pictures = new Pictures(gpu, palette, volume);
        var folder = RunFolder.Create(outPath, recipe.Name, force);
        folder.WriteSummary(new { command = "run", ok = false, recipe = recipe.Name, outcome = "running" }); // replaced at the end
        File.WriteAllText(folder.PathOf("recipe.json"), RecipeFile.ToJson(recipe));
        Console.Error.WriteLine($"{recipe.Name}: {model.Grid}, {recipe.Channels.Length} channels, {steps} steps on {gpu.Name}");

        int planes = model.Structure.Planes;
        var grid = model.Grid;
        long stateBytes = (long)planes * grid.Cells * sizeof(float);
        var background = new BackgroundWriter((int)Math.Clamp(PendingBytes / (2 * stateBytes), 2, 2 * Environment.ProcessorCount));
        double dt = recipe.World.Dt;
        long trackEvery = trackOption ?? Math.Max(1, (long)Math.Round(1 / dt));
        var tracker = trackEvery > 0 ? new CreatureTracker(grid, scale, dt) : null;
        using var csv = new StreamWriter(folder.PathOf("metrics.csv"));
        csv.WriteLine(Metrics.CsvHeader(model.Shown.Select(s => s.Name)) + (tracker != null ? "," + Population.CsvHeader : ""));
        var observations = new Observations(background, csv, tracker, dt);

        var tiles = new List<(long Step, Task<Image> Picture)>();
        var simulating = new Stopwatch();
        long step = 0;
        float[] state = engine.ReadState();
        Track();
        Measure(null);
        Save(framesEvery < steps, statesEvery < steps && statesFrom == 0);
        while (step < steps && !cancel.IsCancellationRequested && observations.Last?.IsValid != false)
        {
            long next = new[] { NextMultiple(metricsEvery), NextMultiple(framesEvery), NextState(), NextMultiple(trackEvery), NextTile(), steps }.Min();
            bool measure = next % metricsEvery == 0 || next == steps;
            bool tile = next == NextTile();
            bool frame = next % framesEvery == 0 || next == steps, full = IsState(next) || next == steps;
            float[]? previous = null, earlier = null;
            simulating.Start();
            if (measure)
            {
                if (Metrics.CanFlicker(model) && next - 2 >= step)
                {
                    engine.Step((int)(next - 2 - step));
                    simulating.Stop();
                    earlier = engine.ReadState();
                    simulating.Start();
                    step = next - 2;
                }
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
            if (measure) Measure(previous, earlier);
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
            Save(step % framesEvery != 0, !IsState(step)); // unless already saved above
        }
        background.Finish();
        if (tiles.Count > 0)
            Sheet.Compose([.. tiles.Select(t => ($"step {t.Step}", t.Picture.Result))]).Save(folder.PathOf("sheet.png"));
        if (tracker != null)
        {
            CreatureReport.WriteCreatures(folder.PathOf("creatures.csv"), tracker, dt);
            CreatureReport.WriteTracks(folder.PathOf("tracks.csv"), tracker, recipe.World.Size);
        }

        string? error = last.IsValid ? null : $"the state became invalid (not a number) at or before step {last.Step}";
        string outcome = interrupted ? "interrupted" : Outcome.Classify(last);
        string[] warnings = [.. model.Warnings, .. outcome == Outcome.Flickers ? ["matter flickers from step to step, so this is not what the rule does; use a smaller world.dt"] : Array.Empty<string>()];
        foreach (string warning in warnings.Skip(model.Warnings.Count()))
            Console.Error.WriteLine($"warning: {warning}");
        var summary = new
        {
            command = "run",
            ok = error == null,
            error,
            recipe = recipe.Name,
            @out = folder.Root,
            outcome,
            behaviour = observations.Behaviour,
            steps = step,
            seed = recipe.Init.Seed,
            scale,
            watch = start.Watch,
            size = grid.IsFlat ? new[] { grid.Width, grid.Height } : [grid.Width, grid.Height, grid.Depth],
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
                meshes = last.Meshes,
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
            warnings,
            gpu = gpu.Name,
            driver = gpu.DriverVersion,
            version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        };
        folder.WriteSummary(summary);
        return error == null ? summary : throw new RunFailedException(error, summary);

        long NextMultiple(long every) => every == 0 ? steps : (step / every + 1) * every;

        bool IsState(long at) => at >= statesFrom && (at - statesFrom) % statesEvery == 0;

        long NextState() => step < statesFrom ? statesFrom : statesFrom + ((step - statesFrom) / statesEvery + 1) * statesEvery;

        long NextTile() => Math.Max(step + 1, steps * (tiles.Count + 1) / SheetTiles);

        void Tile()
        {
            var current = state;
            tiles.Add((step, grid.IsFlat ? background.Run(() => pictures.Thumbnail(model, current, SheetTileSize)) : Task.FromResult(pictures.Thumbnail(model, current, SheetTileSize))));
        }

        void Track()
        {
            if (tracker == null) return;
            byte[] matter = engine.ReadMatter(watched);
            observations.Track(step, () => BlobFinder.Find(matter, 0, grid, scale));
        }

        void Measure(float[]? previous, float[]? earlier = null)
        {
            var (at, current) = (step, state);
            observations.Measure(() => Metrics.Measure(at, model, current, previous, watched, earlier));
        }

        void Save(bool frame, bool full)
        {
            var current = state;
            if (frame)
            {
                string path = folder.Numbered("frames", step, "png");
                var picture = grid.IsFlat ? null : pictures.Whole(model, current);
                background.Run(() => (picture ?? pictures.Whole(model, current)).Save(path));
            }
            if (full)
            {
                string path = folder.Numbered("states", step, "npz");
                background.Run(() => Npz.Write(path, current, planes, grid));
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
