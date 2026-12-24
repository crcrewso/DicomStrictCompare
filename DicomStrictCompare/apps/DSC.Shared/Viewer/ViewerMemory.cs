using System.Globalization;
using DSC.Library;
using DSC.Library.Comparing;
using DSC.Library.Gamma;
using DSC.Library.Results.DICOM;

namespace DSC.Shared.Viewer;

/// <summary>
/// What the viewer keeps between pairs, so another criterion or an earlier pair comes back quickly (crcrewso, 2026-12-24):
/// the doses it read, up to <see cref="Limit"/> bytes, the one used longest ago dropped first; the same doses on the
/// graphics card, with a limit of their own (<see cref="OpenClGamma"/>); and the finished maps on disk, with the same limit
/// again, deleted when DSC closes (<see cref="MapFolders"/>). A dose is known by its path, size, date and scale, so a file that changed is read again.
/// </summary>
public sealed class ViewerMemory : IDisposable
{
    private sealed record Kept(DoseMatrixOptimal Dose, long Bytes) { public long Used; }
    private sealed record Done(ViewerMaps Maps, long Bytes) { public long Used; }

    private readonly object _gate = new();
    private readonly Dictionary<string, Kept> _doses = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Done> _finished = new(StringComparer.Ordinal);
    private readonly bool _useCard;
    private readonly MapFolders _folders;
    private Task<OpenClGamma?>? _card;
    private readonly System.Diagnostics.Stopwatch _starting = new();
    private string _noCard = "";
    private long _clock;
    private bool _disposed;

    public long Limit { get; }

    /// <summary>How long the graphics card may take to start, counted from the first look, before maps go to the CPU until it is ready.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Doses read from disk so far.</summary>
    public int Reads { get; private set; }
    public int KeptDoses { get { lock (_gate) return _doses.Count; } }

    /// <summary>What computed the last gamma, for the status line: the card's name, or the CPU and why.</summary>
    public string GammaBy { get; private set; } = "";

    public ViewerMemory(long limit = OpenClGamma.DefaultLimit, bool useCard = true, string? mapRoot = null)
    {
        Limit = limit;
        _useCard = useCard;
        _folders = new MapFolders(mapRoot);
    }

    /// <summary>A path for the next pair's maps, in this session's own folder.</summary>
    public string NewFolder() => _folders.New();

    /// <summary>Looks for a graphics card in the background: the first look takes about a second, while the doses are read.</summary>
    public void FindCard()
    {
        lock (_gate) if (_useCard && !_disposed && _card is null) { _starting.Start(); _card = Task.Run(() => { var c = OpenClGamma.TryCreate(out string reason, Limit); if (c is null) _noCard = reason; return c; }); }
    }

    /// <summary>A dose and the key that names it, kept from before or read now.</summary>
    public (DoseMatrixOptimal Dose, string Key) Read(string path, double scale = 1)
    {
        string key = KeyOf(path) + "|" + scale.ToString("R", CultureInfo.InvariantCulture);
        lock (_gate) if (_doses.TryGetValue(key, out var kept)) { kept.Used = ++_clock; return (kept.Dose, key); }
        var dose = DoseGridReader.Read(path);
        if (scale != 1) dose = dose.ScaledInPlace(scale);
        long bytes = dose.DoseValues.LongLength * sizeof(double);
        lock (_gate)
        {
            Reads++;
            if (bytes > Limit || _disposed) return (dose, key);
            foreach (var (old, k) in _doses.OrderBy(d => d.Value.Used).ToArray())
            {
                if (_doses.Values.Sum(d => d.Bytes) + bytes <= Limit) break;
                _doses.Remove(old);
            }
            _doses[key] = new Kept(dose, bytes) { Used = ++_clock };
        }
        return (dose, key);
    }

    /// <summary>The card's gamma, or null for the CPU to do it: no card, a pair the card can't take, or a card that failed, which isn't asked again.</summary>
    public GammaMapValues? Gamma(DoseMatrixOptimal source, string sourceKey, DoseMatrixOptimal target, string targetKey,
        GammaOptions options, CancellationToken cancellation)
    {
        FindCard();
        var starting = _card;
        // A driver that has never seen the program can take many seconds to prepare it. This map doesn't wait for that; the next one finds it ready.
        if (starting is not null && !starting.Wait((int)Math.Max(0, (Patience - _starting.Elapsed).TotalMilliseconds), cancellation)) { GammaBy = "the CPU (the graphics card is still starting)"; return null; }
        var card = starting?.Result;
        if (card is null) { GammaBy = "the CPU" + (_noCard.Length > 0 ? $" ({_noCard.TrimEnd('.')})" : ""); return null; }
        try
        {
            var gamma = card.Compute(source, sourceKey, target, targetKey, options, cancellation);
            GammaBy = gamma is null ? "the CPU (not a pair for the graphics card)" : card.DeviceName;
            return gamma;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            lock (_gate) { _noCard = "the graphics card failed: " + ex.Message; _card = Task.FromResult<OpenClGamma?>(null); }
            card.Dispose();
            GammaBy = $"the CPU ({_noCard.TrimEnd('.')})";
            return null;
        }
    }

    /// <summary>The maps already written for these inputs, while their files are still there.</summary>
    public ViewerMaps? Finished(string inputs)
    {
        lock (_gate)
        {
            if (!_finished.TryGetValue(inputs, out var done)) return null;
            var maps = done.Maps;
            done.Used = ++_clock;
            if (File.Exists(Path.Combine(maps.Folder, DifferenceViewer.InfoFile)) && maps.Volumes.All(v => File.Exists(Path.Combine(maps.Folder, v)))) return maps;
            _finished.Remove(inputs);
            return null;
        }
    }

    /// <summary>
    /// Remembers finished maps, and deletes those looked at longest ago once this session's take more than <see cref="Limit"/>.
    /// The last two always stay: the page may still be reading the earlier one.
    /// </summary>
    public void Finish(string inputs, ViewerMaps maps)
    {
        long bytes = maps.Volumes.Sum(v => new FileInfo(Path.Combine(maps.Folder, v)).Length);
        lock (_gate)
        {
            if (_disposed) return;
            _finished[inputs] = new Done(maps, bytes) { Used = ++_clock };
            var mine = _finished.Where(f => _folders.Owns(f.Value.Maps.Folder)).OrderBy(f => f.Value.Used).ToArray();
            long total = mine.Sum(f => f.Value.Bytes);
            foreach (var (old, done) in mine.SkipLast(2))
            {
                if (total <= Limit) break;
                if (!_folders.Delete(done.Maps.Folder)) continue;
                _finished.Remove(old);
                total -= done.Bytes;
            }
        }
    }

    /// <summary>Everything the maps depend on: both doses, the plan the frame and maximum came from, and the criterion.</summary>
    public static string Inputs(string sourceKey, string targetKey, string? planPath, Criterion c, MaximumKind maximum) =>
        string.Join("\n", sourceKey, targetKey, planPath is null || !File.Exists(planPath) ? "no plan" : KeyOf(planPath), maximum, c.Global, c.Gamma is not null,
            string.Create(CultureInfo.InvariantCulture, $"{c.Dta.Tolerance:R} {c.Dta.UseMM} {c.Dta.Distance:R} {c.Dta.Threshold:R}"),
            c.Gamma is { } g ? string.Create(CultureInfo.InvariantCulture, $"{g.DoseDifferencePercent:R} {g.DistanceToAgreementMm:R} {g.LowDoseThresholdPercent:R} {g.InterpFraction:R} {g.GlobalNormalization:R}") : "");

    private static string KeyOf(string path)
    {
        var f = new FileInfo(path);
        return string.Create(CultureInfo.InvariantCulture, $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}");
    }

    public void Dispose()
    {
        Task<OpenClGamma?>? card;
        lock (_gate) { _disposed = true; _doses.Clear(); _finished.Clear(); card = _card; _card = null; }
        _folders.Dispose();
        card?.ContinueWith(t => t.Result?.Dispose(), TaskContinuationOptions.OnlyOnRanToCompletion);
    }
}
