using DSC.Library.Matching;

namespace DSC.Shared;

/// <summary>
/// The Unmatched tab's lines (crcrewso, 2026-12-02: "by default unmatched 3d dose files, only the missing source files
/// should be shown"): each source dose with no target, named by the source's alias; with <c>withTargets</c>, each
/// target dose with no source too; then the keys more than one dose claimed. Both windows list these.
/// </summary>
public static class UnmatchedList
{
    public static IReadOnlyList<string> Lines(DoseMatchResult? match, bool withTargets, string? sourceAlias, string? targetAlias)
    {
        if (match is null) return Array.Empty<string>();
        string source = string.IsNullOrWhiteSpace(sourceAlias) ? "Reference" : sourceAlias.Trim();
        string target = string.IsNullOrWhiteSpace(targetAlias) ? "Evaluated" : targetAlias.Trim();
        var lines = match.UnmatchedSource.Select(u => $"{source}: {u}").ToList();
        if (withTargets) lines.AddRange(match.UnmatchedTarget.Select(u => $"{target}: {u}"));
        lines.AddRange(match.AmbiguousKeys);
        return lines;
    }

    /// <summary>"3 target dose(s) with no source aren't listed", or null when there are none or they're listed.</summary>
    public static string? HiddenNote(DoseMatchResult? match, bool withTargets, string? targetAlias) =>
        match is null || withTargets || match.UnmatchedTarget.Count == 0 ? null
            : $"{match.UnmatchedTarget.Count} {(string.IsNullOrWhiteSpace(targetAlias) ? "evaluated" : targetAlias.Trim())} dose(s) with no reference aren't listed";
}
