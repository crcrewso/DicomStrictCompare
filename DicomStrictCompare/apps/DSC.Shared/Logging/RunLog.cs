using System.Text.RegularExpressions;

namespace DSC.Shared.Logging;

/// <summary>One run's lines, in the log file as they come and kept for the copy an export takes.</summary>
public sealed partial class RunLog
{
    /// <summary>The most kinds of error listed at once.</summary>
    private const int MostErrors = 50;

    private readonly AppLog _log;
    private readonly string?[] _folders;
    private readonly List<string> _lines = new();

    internal RunLog(AppLog log, string kind, IEnumerable<string> settings, string?[] folders)
    {
        (_log, _folders) = (log, folders);
        Say($"{kind}: started");
        foreach (string line in settings) Say("  " + line);
    }

    public void Say(string text) => Add(LogNames.Without(text, _folders));

    /// <summary>A run's progress, without the counts as it goes ("120 of 2537 doses compared").</summary>
    public void Progress(string text) { if (!Count().IsMatch(text)) Say(text); }

    public void Failed(string what, Exception ex) => Say($"{what} failed: {ex}");

    /// <summary>What went wrong with single pairs or files: each kind of error once, with how many had it.</summary>
    /// <param name="what">"pair(s) not compared", say.</param>
    public void Errors(string what, IEnumerable<(string? Error, string? FileA, string? FileB)> each)
    {
        var kinds = each.Where(p => p.Error is not null).Select(p => LogNames.Without(p.Error!, _folders.Append(p.FileA).Append(p.FileB).ToArray()))
            .GroupBy(e => e).OrderByDescending(g => g.Count()).ToArray();
        foreach (var kind in kinds.Take(MostErrors)) Add($"{kind.Count()} {what}: {kind.Key}");
        if (kinds.Length > MostErrors) Add($"{kinds.Length - MostErrors} more kind(s) of error");
    }

    /// <summary>The build, the computer and this run, for the results' folder.</summary>
    public string Text
    {
        get { lock (_lines) return string.Join(Environment.NewLine, AppLog.About().Concat(_lines)) + Environment.NewLine; }
    }

    private void Add(string scrubbed)
    {
        string line = AppLog.Stamp(scrubbed);
        lock (_lines) _lines.Add(line);
        _log.Raw(line);
    }

    [GeneratedRegex(@"^\d+ of \d+ \w+ (compared|drawn)$|^\d+ plot\(s\) written$|^Drawing plots: ")] private static partial Regex Count();
}
