using OpsisNewsCrawler.Plugin.Abstractions;

namespace OpsisNewsCrawler.Windows;

/// <summary>One bounded, single-reader pump; no optional runtime assembly dependency.
/// Slow subscribers never block the ticker UI. Full queues discard the oldest item.</summary>
internal sealed class CrawlerEventDispatch : IDisposable
{
    private readonly object gate = new();
    private readonly Queue<SuiteEvent> queue = new();
    private readonly SemaphoreSlim ready = new(0);
    private readonly CancellationTokenSource stop = new();
    private readonly Task pump;
    private readonly int capacity;
    private bool disposed;

    internal CrawlerEventDispatch(Action<SuiteEvent> publish, int capacity = 128)
    {
        ArgumentNullException.ThrowIfNull(publish);
        if (capacity is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity = capacity;
        pump = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    await ready.WaitAsync(stop.Token).ConfigureAwait(false);
                    SuiteEvent item;
                    lock (gate)
                    {
                        if (disposed) return;
                        item = queue.Dequeue();
                    }
                    try { publish(item); }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine("Crawler event observer error: " + ex);
                    }
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        });
    }

    internal bool TryPublish(SuiteEvent message)
    {
        lock (gate)
        {
            if (disposed) return false;
            bool full = queue.Count == capacity;
            if (full) queue.Dequeue();
            queue.Enqueue(message);
            if (!full) ready.Release();
            return true;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            queue.Clear();
        }
        stop.Cancel();
        _ = pump.ContinueWith(task =>
        {
            if (task.IsFaulted) System.Diagnostics.Debug.WriteLine(task.Exception);
            ready.Dispose();
            stop.Dispose();
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        // Never block the host UI waiting for a subscriber.
    }
}
