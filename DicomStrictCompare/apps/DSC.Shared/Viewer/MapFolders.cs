namespace DSC.Shared.Viewer;

/// <summary>
/// Where the viewer's maps are written: a folder of this session's own in the temporary folder, deleted when DSC closes
/// (crcrewso, 2026-12-24). A lock file beside it is held open while the session lives, so the first map of a later session
/// can delete what a crashed one left, and never what another DSC still running is showing.
/// </summary>
public sealed class MapFolders : IDisposable
{
    private readonly object _gate = new();
    private readonly string _root;
    private FileStream? _lock;
    private string? _session;
    private int _count;
    private bool _disposed;

    public MapFolders(string? root = null) => _root = root ?? Path.Combine(Path.GetTempPath(), "DSC-viewer");

    /// <summary>A path for one pair's maps, not yet created. The first call also clears up after sessions that crashed.</summary>
    public string New()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_session is null)
            {
                Directory.CreateDirectory(_root);
                DeleteAbandoned();
                string session = Path.Combine(_root, "session-" + Guid.NewGuid().ToString("N"));
                _lock = new FileStream(session + ".lock", FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                Directory.CreateDirectory(session);
                _session = session;
            }
            return Path.Combine(_session, "maps-" + ++_count);
        }
    }

    /// <summary>Deletes one pair's maps, if they are this session's: a folder a caller chose is never touched.</summary>
    public bool Delete(string folder)
    {
        lock (_gate) return Owns(folder) && TryDelete(folder);
    }

    public bool Owns(string folder) => _session is { } s && string.Equals(Path.GetDirectoryName(Path.GetFullPath(folder)), Path.GetFullPath(s), StringComparison.Ordinal);

    private void DeleteAbandoned()
    {
        foreach (string file in Directory.GetFiles(_root, "session-*.lock"))
        {
            try
            {
                // Opens only when no session holds it. The lock goes last, and stays if the folder can't be deleted yet.
                using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    if (!TryDelete(Path.ChangeExtension(file, null))) continue;
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_session is null) return;
            bool gone = TryDelete(_session);
            _lock?.Dispose();
            // What couldn't be deleted keeps its lock file, so the next session tries again.
            if (gone) try { File.Delete(_session + ".lock"); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
