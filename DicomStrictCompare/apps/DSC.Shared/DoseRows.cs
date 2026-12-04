using DSC.Library.Profiles;
using DSC.Shared.Graphs;

namespace DSC.Shared;

/// <summary>
/// The Doses vs doses Results filters: plan, criterion, what to show, and words to find (crcrewso, 2026-12-03: "filtering
/// dropdowns to the dose v dose"). The same idea as the scans tabs' filters (<see cref="ScanRows"/>).
/// </summary>
public static class DoseRows
{
    public const string AllRows = "All rows";
    public const string WithFailures = "With failures";
    public const string NoFailures = "No failures";
    public const string Errors = "Errors";
    public static IReadOnlyList<string> Shows { get; } = new[] { AllRows, WithFailures, NoFailures, Errors };

    /// <summary>A row whose source dose has no readable plan.</summary>
    public const string UnknownPlan = "plan unknown";

    public static string PlanOf(ResultRow row) => row.ReferencePlan ?? UnknownPlan;

    /// <summary>The source plans, in natural order (numbers within names as numbers).</summary>
    public static IReadOnlyList<string> Plans(IEnumerable<ResultRow> rows) =>
        rows.Select(PlanOf).Distinct(StringComparer.Ordinal).OrderBy(NaturalOrder.Key, StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>The criteria, in the order the run used them.</summary>
    public static IReadOnlyList<string> Criteria(IEnumerable<ResultRow> rows) =>
        rows.Select(r => r.Criterion.Label).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>Whether a row passes every filter; a null set keeps every plan or criterion.</summary>
    public static bool Keeps(ResultRow row, IReadOnlySet<string>? plans, IReadOnlySet<string>? criteria, string? show,
        IReadOnlyList<string> words, bool onlyFlagged = false)
    {
        ArgumentNullException.ThrowIfNull(row);
        return (!onlyFlagged || row.Flagged)
            && (plans is null || plans.Contains(PlanOf(row)))
            && (criteria is null || criteria.Contains(row.Criterion.Label))
            && show switch
            {
                WithFailures => row.Failure is null && row.Failed > 0,
                NoFailures => row.Failure is null && row.Failed == 0,
                Errors => row.Failure is not null,
                _ => true,
            }
            && (words.Count == 0 || Matches(row, words));
    }

    /// <summary>Every word in the row's key, files, plans, criterion or failure, as the scans tabs' Find reads them.</summary>
    public static bool Matches(ResultRow row, IReadOnlyList<string> words)
    {
        string text = ScanRows.Squash(string.Join("|", row.Key, row.SourceFile, row.TargetFile, row.ReferencePlan, row.EvaluatedPlan,
            row.Criterion.Label, row.Failure));
        return words.All(w => ScanRows.Contains(text, w));
    }
}
