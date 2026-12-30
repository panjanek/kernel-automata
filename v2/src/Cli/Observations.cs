using KernelAutomata.Core.Analysis;
using KernelAutomata.Core.Output;

namespace KernelAutomata.Cli;

/// <summary>
/// Measures states on worker threads, but follows creatures and writes the rows of metrics.csv in the order of time.
/// </summary>
public sealed class Observations(BackgroundWriter background, TextWriter csv, CreatureTracker? tracker, double dt)
{
    private const int MaximumWaiting = 64;

    private readonly Queue<(Task Ready, Action Use)> waiting = new();

    private readonly List<(Metrics Metrics, Population Population)> rows = [];

    public Metrics? Last { get; private set; }

    public Population? Population { get; private set; }

    public string? Behaviour => tracker == null ? null : Core.Analysis.Behaviour.Of(rows);

    public void Track(long step, Func<BlobMap> find)
    {
        var map = background.Run(find);
        waiting.Enqueue((map, () => tracker!.Add(step, map.GetAwaiter().GetResult())));
    }

    public void Measure(Func<Metrics> measure)
    {
        var metrics = background.Run(measure);
        waiting.Enqueue((metrics, () =>
        {
            Last = metrics.GetAwaiter().GetResult();
            Population = tracker == null ? null : Population.Of(tracker, dt);
            if (Population != null) rows.Add((Last, Population));
            csv.WriteLine(tracker == null ? Last.ToCsv() : $"{Last.ToCsv()},{Population!.ToCsv()}");
            csv.Flush();
        }));
    }

    /// <summary>Uses the results that are ready, or waits for all of them.</summary>
    public void Collect(bool all = false)
    {
        while (waiting.TryPeek(out var next) && (all || next.Ready.IsCompleted || waiting.Count > MaximumWaiting))
        {
            waiting.Dequeue();
            next.Use();
        }
    }
}
