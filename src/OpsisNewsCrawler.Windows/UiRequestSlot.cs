namespace OpsisNewsCrawler.Windows;

/// <summary>One UI-thread-owned request generation. Each awaiting caller disposes its own
/// token source; cancellation detaches it first so a late completion cannot clear a successor.
/// Different slots remain independent (no process-wide cancellation or scheduling).</summary>
internal sealed class UiRequestSlot
{
    private CancellationTokenSource? current;
    public bool Busy => current is not null;

    public CancellationTokenSource Start()
    {
        Cancel();
        return current = new CancellationTokenSource();
    }

    public bool IsCurrent(CancellationTokenSource request) =>
        ReferenceEquals(current, request) && !request.IsCancellationRequested;

    public bool Complete(CancellationTokenSource request)
    {
        if (!ReferenceEquals(current, request)) return false;
        current = null;
        return true;
    }

    public bool Cancel()
    {
        var old = current;
        current = null;
        old?.Cancel();
        return old is not null;
    }
}
