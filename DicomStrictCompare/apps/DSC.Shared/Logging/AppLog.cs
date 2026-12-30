using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using DSC.Library;
using DSC.Library.Comparing;

namespace DSC.Shared.Logging;

/// <summary>
/// The log file (crcrewso, 2026-12-29: "Add the log file"): one per launch in the user's own folder, the last 20 kept, so a
/// run that failed or a window that closed by itself leaves something to send. Each line is written at once, so a crash
/// keeps it. File and folder names, and text quoted from a file, are left out (<see cref="LogNames"/>). Logging never stops DSC: a log that can't be
/// written says why in <see cref="Problem"/>, and the rest goes on.
/// </summary>
public sealed class AppLog : IDisposable
{
    /// <summary>Stops a loop of errors from filling the disk.</summary>
    public const int MostCharacters = 5_000_000;

    private readonly object _gate = new();
    private StreamWriter? _writer;
    private long _written;

    private AppLog(string? path, StreamWriter? writer, string? problem) => (FilePath, _writer, Problem) = (path, writer, problem);

    /// <summary>A log that keeps nothing, for tests and for a window given none.</summary>
    public static AppLog None { get; } = new(null, null, null);

    /// <summary>%LOCALAPPDATA%\DicomStrictCompare\logs on Windows, ~/.local/share/DicomStrictCompare/logs on Linux.</summary>
    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "DicomStrictCompare", "logs");

    public string? FilePath { get; }
    public string? Folder => Path.GetDirectoryName(FilePath);

    /// <summary>Why nothing is being logged, or null.</summary>
    public string? Problem { get; private set; }

    public static AppLog Open(string folder, int keep = 20)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string stem = $"DSC-{DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}Z-{Environment.ProcessId}", path = Path.Combine(folder, stem + ".log");
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(folder, $"{stem}-{n}.log");
            // Shared, so it can be opened, copied or sent while DSC runs.
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            var log = new AppLog(path, new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true }, null);
            foreach (string line in About()) log.Raw(line);
            log.Raw("File and folder names, and text quoted from a file, are left out.");
            RemoveOld(folder, keep, path);
            return log;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new AppLog(null, null, ex.Message);
        }
    }

    /// <summary>The build and the computer, for the top of the file and of each export's copy. No computer or user name.</summary>
    internal static IReadOnlyList<string> About() => new[]
    {
        BuildInfo.VersionText().ReplaceLineEndings(", "),
        $"{RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}, language {CultureInfo.CurrentCulture.Name}",
        string.Create(CultureInfo.InvariantCulture, $"{CpuTopology.PhysicalCores} full-speed core(s) of {Environment.ProcessorCount} thread(s), {FreeMemory.Bytes() / 1e9:0.0} GB of memory free"),
    };

    /// <summary>Only files named as ours, never the one being written.</summary>
    private static void RemoveOld(string folder, int keep, string current)
    {
        foreach (var old in new DirectoryInfo(folder).GetFiles("DSC-*.log").Where(f => f.FullName != Path.GetFullPath(current)).OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name, StringComparer.Ordinal).Skip(keep - 1))
            try { old.Delete(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A line with the time, its names and quoted text taken out.</summary>
    /// <param name="names">Files or folders it may name bare (<see cref="LogNames.Without"/>).</param>
    public void Write(string text, params string?[] names) => Raw(Stamp(LogNames.Without(text, names)));

    /// <summary>What failed, with the whole exception: its kind, message, causes and where in the program.</summary>
    public void Failed(string what, Exception ex, params string?[] names) => Write($"{what} failed: {ex}", names);

    /// <summary>Starts a run's own lines, which go to this file too.</summary>
    public RunLog Start(string kind, IEnumerable<string> settings, params string?[] folders) => new(this, kind, settings, folders);

    internal static string Stamp(string text) => $"{DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)}  {text.Replace("\n", "\n    ")}";

    internal void Raw(string line)
    {
        lock (_gate)
        {
            if (_writer is null) return;
            try
            {
                _writer.WriteLine(line);
                if ((_written += line.Length) <= MostCharacters) return;
                _writer.WriteLine("This log is full; nothing more is written to it.");
                Problem = "this launch's log is full";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException) { Problem = ex.Message; }
            Stop();
        }
    }

    private void Stop()
    {
        try { _writer?.Dispose(); } catch (IOException) { }
        _writer = null;
    }

    /// <summary>A normal close. A log that doesn't end with it is from a DSC that crashed or was stopped.</summary>
    public void Dispose()
    {
        Raw(Stamp("Closed."));
        lock (_gate) Stop();
    }
}
