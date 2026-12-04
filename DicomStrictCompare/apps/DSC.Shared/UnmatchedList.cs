using DSC.Library.Matching;

namespace DSC.Shared;

/// <summary>
/// The Unmatched tab's lines (crcrewso, 2026-12-02: "by default unmatched 3d dose files, only the missing source files
/// should be shown"): each source dose with no target, named by the source's alias; with <c>withTargets</c>, each
/// target dose with no source too; then the keys more than one dose claimed. Both windows list these.
/// </summary>
public static class UnmatchedList
{
    public static IReadOnlyList<string> Lines(DoseMatchResult? match, bool withTargets, string? referenceAlias, string? evaluatedAlias)
    {
        if (match is null) return Array.Empty<string>();
        string source = string.IsNullOrWhiteSpace(referenceAlias) ? "Reference" : referenceAlias.Trim();
        string target = string.IsNullOrWhiteSpace(evaluatedAlias) ? "Evaluated" : evaluatedAlias.Trim();
        var lines = match.UnmatchedReference.Select(u => $"{source}: {u}").ToList();
        if (withTargets) lines.AddRange(match.UnmatchedEvaluated.Select(u => $"{target}: {u}"));
        lines.AddRange(match.AmbiguousKeys);
        return lines;
    }

    /// <summary>"3 target dose(s) with no source aren't listed", or null when there are none or they're listed.</summary>
    public static string? HiddenNote(DoseMatchResult? match, bool withTargets, string? evaluatedAlias) =>
        match is null || withTargets || match.UnmatchedEvaluated.Count == 0 ? null
            : $"{match.UnmatchedEvaluated.Count} {(string.IsNullOrWhiteSpace(evaluatedAlias) ? "evaluated" : evaluatedAlias.Trim())} dose(s) with no reference aren't listed";
}
