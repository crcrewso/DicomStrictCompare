using System.Globalization;
using System.Text;
using DSC.Library.Comparing;

namespace DSC.Shared;

/// <summary>
/// The spreadsheet. CSV, as DSCcore wrote, because every spreadsheet program opens it and it diffs;
/// a native .xlsx writer is a later choice. Invariant culture throughout, so a
/// file written on a machine with a comma decimal separator still parses.
/// </summary>
public static class CsvReport
{
    public static readonly string[] ResultColumns =
    {
        "ReferenceAlias", "EvaluatedAlias", "Key", "ReferenceFile", "EvaluatedFile",
        "DoseDifferencePercent", "DtaMm", "ThresholdPercent", "Scope", "Test", "AppliesTo", "GlobalReferenceDoseUsed", "GlobalReferenceDose", "EdgeCheck",
        "Checks", "ChecksFlagged", "Identical", "Grid", "GridSpacingRatio", "GridFlagged",
        "TotalVoxels", "Evaluated", "Failed", "PassRatePercent", "MaxGamma",
        "ReferenceMU", "EvaluatedMU", "DoseScale", "ElapsedSeconds", "Error", "Candidates", "ReferencePlan", "EvaluatedPlan",
        // Which build wrote the row, version and commit, so a row copied elsewhere keeps it (release to-do PK7).
        "Plot", "DscVersion",
    };

    public static readonly string[] UnmatchedColumns = { "Side", "File", "Reason" };

    /// <param name="plots">Each pair's plot, by its two paths, relative to the CSV; null when none were drawn.</param>
    public static string ResultsText(ComparisonSession session, IReadOnlyDictionary<(string, string), string>? plots = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Join(ResultColumns));
        foreach (var r in session.Rows)
        {
            sb.AppendLine(Join(
                session.Request.ReferenceAlias, session.Request.EvaluatedAlias, r.Key, r.SourceFile, r.TargetFile,
                F(r.Criterion.DoseDifferencePercent), F(r.Criterion.DistanceMm), F(r.Criterion.ThresholdPercent),
                r.Criterion.Global ? "global" : "local",
                r.Criterion.Test,
                r.Criterion.AppliesTo.ToString(),
                r.MaximumUsed ?? "",
                r.MaximumDose is { } m ? m.ToString("G9", CultureInfo.InvariantCulture) : "",
                r.EdgeCheck,
                r.ChecksText,
                r.Checks is null ? "" : r.Flagged ? "yes" : "no",
                r.Succeeded ? r.Identical ? "yes" : "no" : "",
                r.GridText,
                r.Grid is { } grid ? grid.SpacingRatio.ToString("0.###", CultureInfo.InvariantCulture) : "",
                r.Grid is null ? "" : r.GridFlagged ? "yes" : "no",
                r.TotalVoxels.ToString(CultureInfo.InvariantCulture),
                r.Compared.ToString(CultureInfo.InvariantCulture),
                r.Failed.ToString(CultureInfo.InvariantCulture),
                r.PassRatePercent is { } p ? p.ToString("0.0000", CultureInfo.InvariantCulture) : "",
                r.MaxGamma is { } g ? g.ToString("0.000", CultureInfo.InvariantCulture) : "",
                r.ReferenceMonitorUnits is { } s ? F(s) : "",
                r.EvaluatedMonitorUnits is { } t ? F(t) : "",
                r.DoseScale.ToString("0.######", CultureInfo.InvariantCulture),
                r.ElapsedSeconds.ToString("0.000", CultureInfo.InvariantCulture),
                r.Failure ?? "",
                r.Candidates.ToString(CultureInfo.InvariantCulture),
                r.ReferencePlan ?? "",
                r.EvaluatedPlan ?? "",
                plots?.GetValueOrDefault((r.SourcePath ?? "", r.TargetPath ?? "")) ?? "",
                DSC.Library.BuildInfo.Full));
        }
        return sb.ToString();
    }

    public static string UnmatchedText(ComparisonSession session)
    {
        var sb = new StringBuilder();
        sb.AppendLine(Join(UnmatchedColumns));
        foreach (var u in session.Match.UnmatchedReference)
            sb.AppendLine(Join("reference", Path.GetFileName(u.Dose.Dose.SourcePath), u.Reason));
        foreach (var u in session.Match.UnmatchedEvaluated)
            sb.AppendLine(Join("evaluated", Path.GetFileName(u.Dose.Dose.SourcePath), u.Reason));
        foreach (var a in session.Match.AmbiguousKeys)
            sb.AppendLine(Join("ambiguous", "", a));
        return sb.ToString();
    }

    /// <summary>
    /// Writes <c>&lt;stem&gt;.csv</c> and, when anything went unpaired, <c>&lt;stem&gt;-unpaired.csv</c>
    /// beside it. Returns the paths written.
    /// </summary>
    public static IReadOnlyList<string> Write(ComparisonSession session, string directory, string? stem = null,
        IReadOnlyDictionary<(string, string), string>? plots = null)
    {
        Directory.CreateDirectory(directory);
        stem ??= Stem(session);

        var written = new List<string>();
        string results = Path.Combine(directory, stem + ".csv");
        File.WriteAllText(results, ResultsText(session, plots), DSC.Library.CsvFile.Encoding);
        written.Add(results);

        if (session.Unmatched.Any() || session.Match.AmbiguousKeys.Count > 0)
        {
            string unmatched = Path.Combine(directory, stem + "-unpaired.csv");
            File.WriteAllText(unmatched, UnmatchedText(session), DSC.Library.CsvFile.Encoding);
            written.Add(unmatched);
        }
        return written;
    }

    /// <summary>"E15V15-vs-E18V18-20261229-154700Z": the two aliases and when the run started.</summary>
    public static string Stem(ComparisonSession session) =>
        $"{Safe(session.Request.ReferenceAlias)}-vs-{Safe(session.Request.EvaluatedAlias)}-{session.StartedAt:yyyyMMdd-HHmmss}Z";

    private static string F(double d) => d.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Safe(string s)
    {
        var bad = Path.GetInvalidFileNameChars();
        var chars = s.Trim().Select(c => bad.Contains(c) || c == ' ' ? '_' : c).ToArray();
        return chars.Length == 0 ? "unnamed" : new string(chars);
    }

    private static string Join(params string[] fields) => string.Join(",", fields.Select(Quote));

    private static string Quote(string s) =>
        s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
