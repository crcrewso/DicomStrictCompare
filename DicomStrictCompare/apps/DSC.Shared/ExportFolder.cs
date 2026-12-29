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

    /// <summary>A new folder of that name; "-2" and so on when there is one, which stays as it was.</summary>
    public static string New(string parent, string name)
    {
        string folder = Path.Combine(parent, name);
        for (int n = 2; Directory.Exists(folder); n++) folder = Path.Combine(parent, $"{name}-{n}");
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>A name every system accepts: Windows' forbidden characters replaced, also when written on Linux for it.</summary>
    public static string Safe(string name, int longest = 80)
    {
        string s = new(name.Trim().Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '_' : c).ToArray());
        s = (s.Length > longest ? s[..longest] : s).TrimEnd('.', ' ');
        return s.Length == 0 ? "unnamed" : s;
    }

    /// <summary>A folder's own name, for a side that has no alias.</summary>
    public static string NameOf(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder.Trim()));

    private static string Side(string name) => Safe(name, 40).Replace(' ', '_');
}
