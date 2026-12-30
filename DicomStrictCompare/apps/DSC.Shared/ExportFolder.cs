using System.Globalization;

namespace DSC.Shared;

/// <summary>
/// The folder each export makes for itself inside the one the user picks, in every tab, so exports never mix
/// (crcrewso, 2026-12-29: "we will need some form of output organization by default"; UX34, UX35).
/// </summary>
public static class ExportFolder
{
    /// <summary>"E15V15-vs-E18V18-20261229-154700Z": the two sides and when they were compared, for the folder and its files.</summary>
    public static string Stem(string sideA, string sideB, DateTime atUtc) =>
        $"{Side(sideA)}-vs-{Side(sideB)}-{atUtc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}Z";

    /// <summary>
    /// "STBjaw-06f10x10-E15V15-vs-E18V18-Gamma-3pct-2mm-10pct-global": a viewer page's pair and criterion, for the PDF printed
    /// from it (crcrewso, 2026-12-29); the page adds what it shows and the time. No sides for doses chosen by hand. No "%"
    /// anywhere: on Windows the browser drops the text between two of them, distance included (crane, 2026-12-29).
    /// </summary>
    public static string PrintName(string title, string? sideA, string? sideB, DtaSpec c) => string.Join("-", new[]
    {
        string.Join("-", title.Split(" / ").Select(Side)),
        sideA is null || sideB is null ? null : $"{Side(sideA)}-vs-{Side(sideB)}",
        string.Create(CultureInfo.InvariantCulture, $"{(c.Gamma ? "Gamma" : "Strict")}-{c.DoseDifferencePercent:0.###}%-{c.DistanceMm:0.###}mm-{c.ThresholdPercent:0.###}%-{(c.Global ? "global" : "local")}"),
    }.Where(p => p is not null)).Replace("%", "pct");

    /// <summary>A new folder of that name; "-2" and so on when there is one, which stays as it was.</summary>
    public static string New(string parent, string name)
    {
        string folder = Path.Combine(parent, name);
        for (int n = 2; Directory.Exists(folder); n++) folder = Path.Combine(parent, $"{name}-{n}");
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>The run's log beside its results, <c>&lt;stem&gt;-log.txt</c> (FX43); nothing for a run that kept none.</summary>
    public static IReadOnlyList<string> WriteLog(string folder, string stem, string? log)
    {
        if (log is null) return Array.Empty<string>();
        string path = Path.Combine(folder, stem + "-log.txt");
        File.WriteAllText(path, log);
        return new[] { path };
    }

    /// <summary>What a cancelled export says, in every tab.</summary>
    public const string Cancelled = "Export cancelled: the result files are saved, and the plots drawn before it stopped.";

    /// <summary>A name every system accepts: Windows' forbidden characters replaced, also when written on Linux for it.</summary>
    public static string Safe(string name, int longest = 80)
    {
        string s = new(name.Trim().Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '_' : c).ToArray());
        s = (s.Length > longest ? s[..longest] : s).TrimEnd('.', ' ');
        return s.Length == 0 ? "unnamed" : s;
    }

    private static string Side(string name) => Safe(name, 40).Replace(' ', '_');
}
