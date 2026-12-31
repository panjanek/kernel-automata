using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Gpu;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core;

/// <param name="State">As in the engine, see <see cref="SimulationModel.Show"/>.</param>
/// <param name="Metrics">At the end, except for the shape of a typical creature, which is taken over the time observed.</param>
/// <param name="Population">What the creatures did during the time observed.</param>
/// <param name="Tracker">Every creature seen while the world was observed.</param>
public sealed record BatchResult(SimulationModel Model, float[] State, Metrics Metrics, Population Population, CreatureTracker Tracker);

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
    /// <param name="skip">Share of the run that passes before creatures are observed.</param>
    public IEnumerable<(int Index, BatchResult Result)> Run(
        IReadOnlyList<SimulationModel> models, long steps, IReadOnlyList<int>? watched = null, CancellationToken cancel = default, double skip = 0.5)
    {
        // worlds can share an engine when they differ only in numbers and in their formulas of growth
        var groups = models.Select((Model, Index) => (Model, Index)).OrderBy(m => m.Model.Structure.Signature, StringComparer.Ordinal)
            .GroupBy(m => (m.Model.Structure.Layout, m.Model.Grid, m.Model.Scale));
        foreach (var group in groups)
        {
            var structure = group.First().Model.Structure;
            long workBytes = (long)group.Key.Grid.Cells * (Math.Max(structure.Inputs + 1, structure.Potentials + 1) / 2 * 8 + (structure.Flow == null ? 0 : ((structure.Carried > 0 ? 9 : 3) * structure.Channels + structure.Carried + 1) * 4));
            int worlds = (int)Math.Clamp(MaximumWorkBytes / workBytes, 1, MaximumWorlds);
            foreach (var chunk in group.Chunk(worlds))
            {
                if (cancel.IsCancellationRequested) yield break;
                var results = RunTogether([.. chunk.Select(c => c.Model)], steps, (long)(steps * skip), watched, cancel);
                for (int i = 0; i < results.Length; i++)
                    yield return (chunk[i].Index, results[i]);
            }
        }
    }

    /// <summary>The same for a length of simulated time, which takes a different number of steps when time steps differ. In order.</summary>
    /// <returns>Null for worlds that were not finished before the cancellation.</returns>
    public BatchResult?[] RunFor(IReadOnlyList<SimulationModel> models, double time, IReadOnlyList<int>? watched, CancellationToken cancel, double skip)
    {
        var results = new BatchResult?[models.Count];
        foreach (var group in Enumerable.Range(0, models.Count).GroupBy(i => (long)Math.Round(time / models[i].Recipe.World.Dt)))
        {
            int[] indices = [.. group];
            foreach (var (index, result) in Run([.. indices.Select(i => models[i])], group.Key, watched, cancel, skip))
                results[indices[index]] = result;
        }
        return results;
    }

    private BatchResult[] RunTogether(SimulationModel[] models, long steps, long unobserved, IReadOnlyList<int>? watched, CancellationToken cancel)
    {
        var first = models[0];
        var grid = first.Grid;
        watched ??= [.. Enumerable.Range(0, first.Structure.Channels)];
        using var engine = new Engine(gpu, ModelStructure.Together([.. models.Select(m => m.Structure)]), first.Grid, models.Length);
        for (int w = 0; w < models.Length; w++) engine.Load(w, models[w]);

        var trackers = models.Select(m => new CreatureTracker(grid, m.Scale, m.Recipe.World.Dt)).ToArray();
        var shapes = models.Select(_ => new List<Shape>()).ToArray();
        long every = Math.Max(1, (long)Math.Round(1 / models.Max(m => m.Recipe.World.Dt))), step = 0;
        var limit = new ParallelOptions { MaxDegreeOfParallelism = threads };
        var samples = new Queue<Task>();
        var latest = Task.CompletedTask;
        float[][]? earlier = null;
        while (step < unobserved && !cancel.IsCancellationRequested)
            Advance(Math.Min(Math.Max(every, StepsPerLook), unobserved - step));
        while (step < steps - 1)
        {
            if (cancel.IsCancellationRequested) return [];
            Advance(Math.Min(every, steps - 1 - step));
            Track(step, engine.ReadMatter(watched));
            if (Metrics.CanFlicker(first) && step < steps - 2 && step + every >= steps - 1)
            {
                Advance(steps - 2 - step);
                earlier = [.. Enumerable.Range(0, models.Length).Select(engine.ReadState)];
            }
        }

        var before = Enumerable.Range(0, models.Length).Select(engine.ReadState).ToArray();
        Advance(1);
        var after = Enumerable.Range(0, models.Length).Select(engine.ReadState).ToArray();
        latest.GetAwaiter().GetResult();

        var results = new BatchResult[models.Length];
        Parallel.For(0, models.Length, limit, w =>
        {
            double dt = models[w].Recipe.World.Dt;
            var last = Metrics.Measure(steps, models[w], after[w], before[w], watched, earlier?[w]);
            if (last.Blobs > 0 && shapes[w].Count > 0)
            {
                var shape = Shape.OverTime(shapes[w]);
                last = last with { Area = shape.Area, Elongation = shape.Elongation, Stretch = shape.Stretch, Holes = shape.Holes, Meshes = shape.Meshes };
            }
            results[w] = new BatchResult(models[w], after[w], last, Population.Of(trackers[w], dt), trackers[w]);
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
                    var map = BlobFinder.Find(matter, w * grid.Cells, grid, models[w].Scale);
                    trackers[w].Add(at, map);
                    shapes[w].Add(Shape.Typical(map.Blobs, grid.PixelsPerUnit(models[w].Scale)));
                });
            });
            samples.Enqueue(latest);
        }
    }
}
