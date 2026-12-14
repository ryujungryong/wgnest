using Microsoft.UI.Dispatching;

namespace Wgnest.App.Threading;

public sealed class WinUiDispatcher : IUiDispatcher
{
    private readonly DispatcherQueue _dispatcherQueue;

    public WinUiDispatcher(DispatcherQueue dispatcherQueue)
    {
        _dispatcherQueue = dispatcherQueue;
    }

    public bool Post(Action action)
        => _dispatcherQueue.TryEnqueue(
            DispatcherQueuePriority.Normal,
            () => action());
}
