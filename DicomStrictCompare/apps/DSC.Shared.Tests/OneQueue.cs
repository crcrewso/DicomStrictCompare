using System.Collections.Concurrent;

namespace DSC.Shared.Tests;

/// <summary>
/// Runs a view model's test with one queue, as the window has. Without it, a progress message still on its way can
/// overwrite the status set after it.
/// </summary>
internal static class OneQueue
{
    public static void Run(Func<Task> test)
    {
        var before = SynchronizationContext.Current;
        var queue = new Queue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var running = test();
            running.ContinueWith(_ => queue.Finish(), TaskScheduler.Default);
            queue.RunUntilFinished();
            running.GetAwaiter().GetResult();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    private sealed class Queue : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _posts = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            try { _posts.Add((d, state)); }
            catch (InvalidOperationException) { }   // the test has finished
        }

        public void Finish() => _posts.CompleteAdding();

        public void RunUntilFinished()
        {
            foreach (var (callback, state) in _posts.GetConsumingEnumerable()) callback(state);
        }
    }
}
