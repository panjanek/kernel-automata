namespace KernelAutomata.Core.Output;

/// <summary>
/// Runs measuring and file writing on worker threads while the GPU continues. Holds back the simulation when
/// too many states are waiting, so memory use stays bounded. The first failure is rethrown to the caller.
/// </summary>
public sealed class BackgroundWriter(int maximumPending)
{
    private readonly SemaphoreSlim free = new(maximumPending);
    private readonly List<Task> tasks = [];

    public Task<T> Run<T>(Func<T> work)
    {
        free.Wait();
        var task = Task.Run(() =>
        {
            try { return work(); }
            finally { free.Release(); }
        });
        tasks.RemoveAll(t => t.IsCompletedSuccessfully);
        if (tasks.Find(t => t.IsFaulted) is Task failed)
            failed.GetAwaiter().GetResult();
        tasks.Add(task);
        return task;
    }

    public void Run(Action work) => Run(() => { work(); return true; });

    public void Finish() => Task.WhenAll(tasks).GetAwaiter().GetResult();
}
