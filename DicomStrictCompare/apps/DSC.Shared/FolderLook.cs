namespace DSC.Shared;

/// <summary>
/// Looking for a folder off the window's thread: a network folder that has gone can take Windows 16 s to say so, and
/// the window froze for all of it (FX47).
/// </summary>
public static class FolderLook
{
    public const string Said = "Looking for the folders";

    /// <summary>How long a Browse dialog waits to find where to open; after that it opens where the system likes.</summary>
    public static readonly TimeSpan BrowseWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// What <paramref name="look"/> finds. <paramref name="busy"/> gets the look's cancel as it starts and null as it
    /// ends. Done is false when it was cancelled; the look itself is then left to finish alone.
    /// </summary>
    public static async Task<(bool Done, T? Found)> Async<T>(Func<T> look, Action<CancellationTokenSource?> busy)
    {
        using var cancel = new CancellationTokenSource();
        busy(cancel);
        try { return (true, await Task.Run(look).WaitAsync(cancel.Token)); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return (false, default); }
        finally { busy(null); }
    }

    /// <summary>
    /// The first of these looks that finds something, or null. They run together, so one at a server that has gone, still
    /// waiting after <paramref name="wait"/>, doesn't cost the ones after it.
    /// </summary>
    public static async Task<string?> FirstAsync(TimeSpan wait, params Func<string?>[] looks)
    {
        var running = looks.Select(l => Task.Run(l)).ToArray();
        await Task.WhenAny(Task.WhenAll(running), Task.Delay(wait));
        return running.Where(t => t.IsCompletedSuccessfully).Select(t => t.Result).FirstOrDefault(p => p is not null);
    }
}
