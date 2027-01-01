using System.Diagnostics;
using KernelAutomata.Core;
using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Output;
using KernelAutomata.Core.Recipes;
using KernelAutomata.Core.Search;

namespace KernelAutomata.Cli;

/// <summary>ka isolate: cuts out one creature and finds out whether it can live alone.</summary>
public static class IsolateCommand
{
    public const string Help = $"""
        ka isolate <run folder or creature.json> [options]

          Takes a creature from the last state of a run, lets it settle alone in an empty world, then repeats this with
          turned and disturbed copies. If it survives every time, creature.json holds the recipe and the creature.
          With a creature.json, only the repetitions are done, for example on another computer.

          --at X,Y            the creature nearest to this place, in a volume X,Y,Z (default: up to 4 different ones, the first survivor wins)
          --watch A,B         channels that make up the creatures (default: as in the run)
          --trials N          repetitions (default 6)
          --out DIR           output folder (default runs/<name>-alone-<time>)
          {Pictures.ZoomHelp}
        {PaletteOption.Help}
        {VolumeOptions.Help}
          --force             replace an existing result in the output folder
        """;

    private const int Candidates = 4, TileSize = 256;

    public static object Run(Arguments args, CancellationToken cancel)
    {
        string source = args.Positional(0, "run folder or creature.json");
        double[]? at = args.Text("at")?.Split(',').Select(t => double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out double v) ? v
            : throw new UsageException($"--at must be X,Y or X,Y,Z in world units, got '{t}'")).ToArray();
        string[]? watch = args.Text("watch")?.Split(',');
        int trials = (int)(args.Integer("trials", 1) ?? 6);
        string? outPath = args.Text("out");
        double zoom = args.Number("zoom") ?? 128;
        var palette = PaletteOption.Read(args);
        var volume = VolumeOptions.Read(args);
        bool force = args.Flag("force");
        args.RejectUnknown(1);

        var total = Stopwatch.StartNew();
        bool isRun = Directory.Exists(source);
        if (!isRun && !File.Exists(source)) throw new UsageException($"'{source}' does not exist");
        var run = isRun ? new RunReader(source) : null;
        var recipe = RecipeFile.Load(run?.RecipePath ?? source);
        var saved = recipe.Init as CreatureInit;
        if (!isRun && saved == null) throw new UsageException($"'{source}' does not start with a saved creature; use 'ka run' first and isolate one from the run");
        if (saved != null && !isRun && at != null) throw new UsageException("--at works with a run folder only");
        if (at != null && at.Length != recipe.World.Size.Length) throw new UsageException($"--at must be {(recipe.World.IsVolume ? "X,Y,Z" : "X,Y")} in world units here");
        watch ??= run?.Watch;
        int[]? watched = StartOptions.Channels(watch, recipe);

        using var gpu = new GpuContext();
        using var pictures = new Pictures(gpu, palette, volume);
        var test = new SurvivalTest(new Batch(gpu, OutputFile.Workers), trials);
        var ready = new List<(Recipe Recipe, Patch Patch, Verdict Settled)>();
        var failures = new List<string>();
        if (run == null)
            ready.Add((recipe, Patch.Of(recipe)!, Verdict.Survives));
        else
        {
            if (run.States.Count == 0) throw new UsageException($"{source} has no saved states");
            var model = new SimulationModel(recipe, run.Scale);
            float[] state = run.Read(run.States[^1].Path);
            var found = at != null ? [KernelAutomata.Core.Search.Candidates.At(model, state, watched, at[0], at[1], at.ElementAtOrDefault(2))]
                : KernelAutomata.Core.Search.Candidates.Pick(model, state, watched, Candidates).Cast<Patch?>().ToList();
            var patches = found.OfType<Patch>().ToArray();
            if (patches.Length == 0) failures.Add("there is no creature that fits into half of the world");
            var alone = patches.Select(p => (Patch: p, Recipe: SurvivalTest.Alone(recipe, p))).Where(a => a.Recipe != null).ToArray();
            var settled = test.Settle([.. alone.Select(a => a.Recipe!)], watched, cancel);
            for (int i = 0; i < settled.Length; i++)
                if (settled[i].Patch is { } patch) ready.Add((recipe, patch, settled[i].Verdict));
                else failures.Add($"alone it {Say(settled[i].Verdict)}");
        }

        var tested = test.Repeat(ready, watched, cancel);
        cancel.ThrowIfCancellationRequested();
        var best = tested.FirstOrDefault(t => t.Passed) ?? tested.FirstOrDefault();
        failures.AddRange(tested.Where(t => !t.Passed).Select(t => $"repetitions: {string.Join(", ", t.Trials.Select(Say))}"));

        var folder = RunFolder.Create(outPath, recipe.Name + "-alone", force, source);
        bool passed = best?.Passed == true;
        if (best != null)
        {
            string name = passed && run != null && !recipe.Name.Contains(best.Traits!.Kind) ? $"{recipe.Name}-{best.Traits.Kind}" : recipe.Name;
            best.Recipe.Name = name;
            if (passed) File.WriteAllText(folder.PathOf("creature.json"), RecipeFile.ToJson(best.Recipe));
            Sheet.Compose([.. best.States.Select((s, i) => ($"{(i == 0 ? "as saved" : test.IsSharp(i) ? "sharp copy" : $"copy {i}")}: {Say(best.Trials[i])}", pictures.Portrait(s, zoom, TileSize)))])
                .Save(folder.PathOf("sheet.png"));
        }
        var summary = new
        {
            command = "isolate",
            ok = true,
            recipe = recipe.Name,
            @out = folder.Root,
            passed,
            creature = passed ? best!.Recipe.Name : null,
            kind = passed ? best!.Traits!.Kind : null,
            trials = best?.Trials.Select(Say),
            traits = best?.Traits,
            failures,
            seconds = Math.Round(total.Elapsed.TotalSeconds, 2),
            gpu = gpu.Name,
            driver = gpu.DriverVersion,
        };
        folder.WriteSummary(summary);
        return summary;
    }

    public static string Say(Verdict verdict) => verdict switch
    {
        Verdict.FallsApart => "falls apart",
        Verdict.LosesSpecies => "loses a species",
        _ => verdict.ToString().ToLowerInvariant(),
    };
}
