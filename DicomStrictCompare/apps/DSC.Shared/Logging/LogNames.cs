using System.Text.RegularExpressions;

namespace DSC.Shared.Logging;

/// <summary>
/// Takes file and folder names, and anything quoted from inside a file, out of a line before it's logged: either can hold a
/// patient's name or number, and a log is made to be sent to someone. When in doubt it takes out too much, not too little.
/// </summary>
public static partial class LogNames
{
    /// <summary>A longer line is cut: taking names out of one takes much longer than its length.</summary>
    internal const int LongestLine = 4000;

    /// <summary>
    /// A folder called one of these keeps its name: DSC's own lines use the words, and lost them all to a folder called
    /// "reference" or "scans" (crane, 2026-12-30).
    /// </summary>
    private static readonly HashSet<string> OwnWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "reference", "evaluated", "test", "calculated", "measured", "dose", "doses", "plan", "plans", "scan", "scans", "profile", "profiles",
        "photon", "photons", "electron", "electrons", "file", "files", "folder", "folders", "beam", "beams", "result", "results",
    };

    /// <param name="names">Files or folders the line may name without a path or an extension, which nothing else would catch.</param>
    public static string Without(string text, params string?[] names) =>
        string.Join('\n', text.ReplaceLineEndings("\n").Split('\n').Select(line => Line(line.Length > LongestLine ? line[..LongestLine] + " …" : line, names)));

    private static string Line(string line, string?[] names)
    {
        // A stack trace names our own source files, by the path they were built at.
        if (StackFrame().Match(line) is { Success: true } frame) return $"{frame.Groups[1].Value} in {frame.Groups[2].Value}";
        foreach (string file in names.OfType<string>().Where(File.Exists).OrderByDescending(n => n.Length))
            line = Whole(file).Replace(line, "<file>" + Extension(file));
        line = QuotedPath().Replace(line, m => $"{m.Groups[1].Value}<path>{Extension(m.Groups[2].Value)}{m.Groups[1].Value}");
        line = BarePath().Replace(line, m => "<path>" + Extension(m.Value));
        foreach (string name in names.OfType<string>().Select(n => Path.GetFileName(n.TrimEnd('/', '\\'))).Where(n => n.Length > 1 && !OwnWords.Contains(n)).OrderByDescending(n => n.Length))
            line = Whole(name).Replace(line, "<name>" + Extension(name));
        line = FileName().Replace(line, m => "<file>." + m.Groups[1].Value.ToLowerInvariant());
        return Quote().Replace(line, m => Placeholder().IsMatch(m.Value) ? m.Value : "<text>");
    }

    private static Regex Whole(string name) => new($@"(?<![\w]){Regex.Escape(name)}(?![\w\\/])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The extension when it's one of ours, else nothing: the "1.2.840.1234" of a DICOM name isn't one.</summary>
    private static string Extension(string path) => FileName().Match(path.TrimEnd('.', ' ')) is { Success: true } m ? "." + m.Groups[1].Value.ToLowerInvariant() : "";

    private const string Start = @"(?:[A-Za-z]:[\\/]|\\\\|/(?=[^\s/]))";

    [GeneratedRegex(@"^(\s+at .*) in .*?([^\\/]+\.cs:line \d+)\s*$")] private static partial Regex StackFrame();
    /// <summary>To the last such quote on the line, since a name can hold an apostrophe.</summary>
    [GeneratedRegex(@"(['""])(" + Start + @".*)\1")] private static partial Regex QuotedPath();
    /// <summary>To the last closing quote on the line, or to its end: a name can hold an apostrophe, and a cut line lacks the end. A driver's name stays.</summary>
    [GeneratedRegex(@"(?<!\w)(?<!Unable to load (?:DLL|shared library) )(['""])(?:.*\1(?!\w)|.*$)")] private static partial Regex Quote();
    [GeneratedRegex(@"^(['""])<(path|file|name)>(\.\w+)?\1$")] private static partial Regex Placeholder();
    /// <summary>Without quotes nothing marks a path's end but ": ", so the rest of the line goes with it.</summary>
    [GeneratedRegex(@"(?<![\w<>%.:/\\])" + Start + @"(?:(?!: ).)*")] private static partial Regex BarePath();
    /// <summary>A bare file name can hold spaces, so everything back to the last ": ", quote or start goes with it.</summary>
    [GeneratedRegex(@"(?<=^|: |['""<>])(?:(?!: )[^'""<>])+\.(dcm|mcc|json|csv|png|svg|pdf|txt|nii|ima)\b", RegexOptions.IgnoreCase)] private static partial Regex FileName();
}
