using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core;

/// <param name="Metrics">At the end, except for the shape of a typical creature, which is taken over the second half of the run.</param>
/// <param name="Population">What the creatures did during the second half of the run.</param>
public sealed record BatchResult(SimulationModel Model, float[] State, Metrics Metrics, Population Population);

/// <summary>Runs many different worlds side by side, as many at once as fit on the GPU.</summary>
public sealed class Batch(GpuContext gpu, int threads)
{
    private const long MaximumWorkBytes = 256L << 20;
    private const int MaximumWorlds = 64, WaitingSamples = 3;

    /// <summary>Steps between checks for cancellation.</summary>
    private const long StepsPerLook = 50;

    /// <summary>
    /// Returns results in no particular order, with the index of their model. Every world gives the same result as
    /// when it runs alone. Stops early, without the unfinished worlds, when cancelled.
    /// </summary>
    /// <param name="watched">Channels that make up the creatures. Default: all.</param>
    public IEnumerable<(int Index, BatchResult Result)> Run(
        IReadOnlyList<SimulationModel> models, long steps, IReadOnlyList<int>? watched = null, CancellationToken cancel = default)
    {
        // worlds can share an engine when their shaders are the same
        var groups = models.Select((Model, Index) => (Model, Index))
            .GroupBy(m => (m.Model.Structure.Signature, m.Model.Width, m.Model.Height, m.Model.Scale));
        foreach (var group in groups)
        {
            var (structure, width, height) = (group.First().Model.Structure, group.Key.Width, group.Key.Height);
            long workBytes = (long)width * height * Math.Max(structure.Channels + 1, structure.Potentials + 1) / 2 * 8;
            int worlds = (int)Math.Clamp(MaximumWorkBytes / workBytes, 1, MaximumWorlds);
            foreach (var chunk in group.Chunk(worlds))
            {
                if (cancel.IsCancellationRequested) yield break;
                var results = RunTogether([.. chunk.Select(c => c.Model)], steps, watched, cancel);
                for (int i = 0; i < results.Length; i++)
                    yield return (chunk[i].Index, results[i]);
            }
        }
    }

    private BatchResult[] RunTogether(SimulationModel[] models, long steps, IReadOnlyList<int>? watched, CancellationToken cancel)
    {
        var first = models[0];
        int width = first.Width, height = first.Height, channels = first.Structure.Channels;
        watched ??= [.. Enumerable.Range(0, channels)];
        using var engine = new Engine(gpu, first.Structure, width, height, models.Length);
        for (int w = 0; w < models.Length; w++) engine.Load(w, models[w]);

        var trackers = models.Select(m => new CreatureTracker(width, height, m.Scale, m.Recipe.World.Dt)).ToArray();
        var shapes = models.Select(_ => new List<Shape>()).ToArray();
        long every = Math.Max(1, (long)Math.Round(1 / models.Max(m => m.Recipe.World.Dt))), step = 0;
        var limit = new ParallelOptions { MaxDegreeOfParallelism = threads };
        var samples = new Queue<Task>();
        var latest = Task.CompletedTask;
        while (step < steps / 2 && !cancel.IsCancellationRequested)
            Advance(Math.Min(Math.Max(every, StepsPerLook), steps / 2 - step));
        while (step < steps - 1)
        {
            if (cancel.IsCancellationRequested) return [];
            Advance(Math.Min(every, steps - 1 - step));
            Track(step, engine.ReadMatter(watched));
        }

        var before = Enumerable.Range(0, models.Length).Select(engine.ReadState).ToArray();
        Advance(1);
        var after = Enumerable.Range(0, models.Length).Select(engine.ReadState).ToArray();
        latest.GetAwaiter().GetResult();

        var results = new BatchResult[models.Length];
        Parallel.For(0, models.Length, limit, w =>
        {
            double dt = models[w].Recipe.World.Dt;
            var last = Metrics.Measure(steps, after[w], before[w], channels, width, height, models[w].Scale, dt, watched);
            if (last.Blobs > 0 && shapes[w].Count > 0)
            {
                var shape = Shape.OverTime(shapes[w]);
                last = last with { Area = shape.Area, Elongation = shape.Elongation, Stretch = shape.Stretch, Holes = shape.Holes, Meshes = shape.Meshes };
            }
            results[w] = new BatchResult(models[w], after[w], last, Population.Of(trackers[w], dt));
        });
        return results;

        void Advance(long count)
        {
            engine.Step((int)count);
            step += count;
        }

        // the GPU goes on while creatures are followed, but samples of one world must stay in order
        void Track(long at, byte[] matter)
        {
            if (samples.Count >= WaitingSamples) samples.Dequeue().GetAwaiter().GetResult();
            var previous = latest;
            latest = Task.Run(() =>
            {
                previous.GetAwaiter().GetResult();
                Parallel.For(0, models.Length, limit, w =>
                {
                    var map = BlobFinder.Find(matter, w * width * height, width, height, models[w].Scale);
                    trackers[w].Add(at, map);
                    shapes[w].Add(Shape.Typical(map.Blobs, models[w].Scale));
                });
            });
            samples.Enqueue(latest);
        }
    }
}
