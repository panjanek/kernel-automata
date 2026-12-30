using System.Diagnostics;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;
using KernelAutomata.Core.Recipes;

namespace KernelAutomata.Cli;

/// <summary>ka bench: measures simulation speed for common sizes.</summary>
public static class BenchCommand
{
    public const string Help = """
        ka bench [options]

          --sizes A,B,...     world sizes in pixels (default 512,1024,2048)
          --channels A,B,...  channel counts (default 1,2,3)
          --worlds N          independent worlds per batch (default 1)
          --volume            worlds with three dimensions (default sizes 64,128,256)
          --recipe FILE       measure this recipe at its own size instead
        """;

    private const double SecondsPerRound = 0.15;
    private const int Rounds = 5;

    public static object Run(Arguments args)
    {
        bool volume = args.Flag("volume");
        int[] sizes = List(args.Text("sizes") ?? (volume ? "64,128,256" : "512,1024,2048")), channelCounts = List(args.Text("channels") ?? "1,2,3");
        int worlds = (int)(args.Integer("worlds", 1) ?? 1);
        string? recipePath = args.Text("recipe");
        args.RejectUnknown(0);

        var recipes = recipePath != null ? [RecipeFile.Load(recipePath)]
            : sizes.SelectMany(s => channelCounts.Select(c => Standard(volume ? [s, s, s] : [s, s], c))).ToArray();
        using var gpu = new GpuContext();
        Console.Error.WriteLine($"{gpu.Name}, {gpu.DriverVersion}");
        var results = recipes.Select(r => Measure(gpu, r, worlds)).ToArray();
        return new { command = "bench", ok = true, gpu = gpu.Name, results };
    }

    private static object Measure(GpuContext gpu, Recipe recipe, int worlds)
    {
        var model = new SimulationModel(recipe);
        using var engine = new Engine(gpu, model.Structure, model.Grid, worlds);
        for (int w = 0; w < worlds; w++) engine.Load(w, model);
        int warmUp = model.Grid.Cells > 1 << 22 ? 5 : 20;
        engine.Step(warmUp); // shader compilation and warm-up

        var clock = Stopwatch.StartNew();
        engine.Step(warmUp);
        int steps = Math.Max(1, (int)(warmUp * SecondsPerRound / clock.Elapsed.TotalSeconds));
        var rounds = Enumerable.Range(0, Rounds).Select(_ =>
        {
            clock.Restart();
            engine.Step(steps);
            return clock.Elapsed.TotalMilliseconds / steps;
        }).Order().ToArray();
        double ms = rounds[Rounds / 2]; // the median ignores a round disturbed by other programs
        int channels = recipe.Channels.Length;
        Console.Error.WriteLine($"{model.Grid,15}  {channels} channels, {model.Structure.Potentials} potentials, {worlds} worlds: {ms,8:0.000} ms/step {1000 / ms,8:0} steps/s");
        return new { size = recipe.World.Size, channels, potentials = model.Structure.Potentials, worlds, msPerStep = Math.Round(ms, 4) };
    }

    private static Recipe Standard(int[] size, int channels)
    {
        string Join(Func<int, string> item) => string.Join(", ", Enumerable.Range(0, channels).Select(item));
        return RecipeFile.Parse($$"""
            {
              "schema": 1, "name": "bench", "world": { "size": [{{string.Join(", ", size)}}], "dt": 0.1 },
              "channels": [{{Join(i => $"\"c{i}\"")}}],
              "kernels": { "k": { "rings": [ { "r": 8, "width": 3 } ] } },
              "potentials": { {{Join(p => $"\"u{p}\": [{Join(c => $$"""{ "kernel": "k", "from": "c{{c}}" }""")}]")}} },
              "growth": { {{Join(i => $"\"c{i}\": \"bump(u{i}, 0.15, 0.03)\"")}} },
              "init": { "type": "noise" }
            }
            """);
    }

    private static int[] List(string text) => text.Split(',')
        .Select(t => int.TryParse(t, out int v) && v > 0 ? v : throw new UsageException($"'{t}' is not a positive whole number")).ToArray();
}
