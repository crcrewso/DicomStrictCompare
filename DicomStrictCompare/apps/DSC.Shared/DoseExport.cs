using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using DSC.Library;
using DSC.Library.Matching;
using DSC.Library.Profiles;
using DSC.Library.Resampling;
using DSC.Library.Results.DICOM;
using DSC.Plots;
using DSC.Shared.Graphs;

namespace DSC.Shared;

/// <summary>What an export wrote: its own folder, the CSV files, how many plots, and why a pair has none.</summary>
public sealed record DoseExportResult(string Folder, IReadOnlyList<string> Files, int Plots, IReadOnlyList<(string Reason, int Pairs)> NotDrawn)
{
    public override string ToString() =>
        $"Wrote {string.Join(" and ", Files.Select(Path.GetFileName))}" + (Plots > 0 ? $" and {Plots} plot(s)" : "") + $" in {Folder}"
        + string.Concat(NotDrawn.Select(n => $"; no plot for {n.Pairs} pair(s): {n.Reason}"));
}

/// <summary>
/// Doses vs doses' export (UX34). Each export has a folder of its own, so two never mix and hundreds of plots stay in order
/// (crcrewso, 2026-12-29: "we will need some form of output organization by default"):
/// <code>
/// E15V15-vs-E18V18-20261229-154700Z/
///   E15V15-vs-E18V18-20261229-154700Z.csv
///   E15V15-vs-E18V18-20261229-154700Z-unpaired.csv
///   plots/{plan}/{beam}.png
/// </code>
/// A plot is the pair's depth dose, as 0.x saved: the Graphs tab's figure, with each side's metrics and the pass rates.
/// Only the planes beside the beam axis are read from each dose, so the plots are quick over a network too.
/// </summary>
public static class DoseExport
{
    public static DoseExportResult Write(ComparisonSession session, string parent, PlotSelection plots = PlotSelection.All,
        Action<string>? say = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        string stem = CsvReport.Stem(session), folder = Path.Combine(parent, stem);
        // The same run exported again keeps the first export as it was.
        for (int n = 2; Directory.Exists(folder); n++) folder = Path.Combine(parent, $"{stem}-{n}");
        Directory.CreateDirectory(folder);
        var (names, reasons) = plots == PlotSelection.None
            ? (new Dictionary<(string, string), string>(), Array.Empty<(string, int)>())
            : Draw(session, folder, plots, say, cancellation);
        var files = CsvReport.Write(session, folder, stem, names);
        return new DoseExportResult(folder, files, names.Count, reasons);
    }

    private static (Dictionary<(string, string), string> Names, IReadOnlyList<(string, int)> NotDrawn) Draw(
        ComparisonSession session, string folder, PlotSelection which, Action<string>? say, CancellationToken cancellation)
    {
        var pairs = session.Match.Pairs.GroupBy(p => (p.Source.Dose.SourcePath, p.Target.Dose.SourcePath)).ToDictionary(g => g.Key, g => g.First());
        var jobs = new List<(MatchedDosePair Pair, IReadOnlyList<ResultRow> Rows, string Name)>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rows in session.Rows.GroupBy(r => (r.SourcePath ?? "", r.TargetPath ?? "")))
        {
            if (!pairs.TryGetValue(rows.Key, out var pair)) continue;
            // Failing: a point failed, or nothing could be evaluated, under any criterion.
            if (which == PlotSelection.Failing && rows.All(r => r is { Succeeded: true, Failed: 0, Compared: > 0 })) continue;
            string plan = PlanFolder(rows.First()), beam = Safe(pair.Source.Beam?.BeamName ?? Path.GetFileNameWithoutExtension(pair.Source.Dose.SourcePath));
            string name = Path.Combine("plots", plan, beam + ".png");
            for (int n = 2; !taken.Add(name); n++) name = Path.Combine("plots", plan, $"{beam} ({n}).png");
            jobs.Add((pair, rows.ToArray(), name));
        }

        var names = new ConcurrentDictionary<(string, string), string>();
        var reasons = new ConcurrentBag<string>();
        int done = 0;
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4), CancellationToken = cancellation }, job =>
        {
            string? why;
            try { why = DrawOne(session, job.Pair, job.Rows, Path.Combine(folder, job.Name)); }
            catch (Exception ex) when (ex is not OperationCanceledException) { why = ex.Message; }
            if (why is null) names[(job.Pair.Source.Dose.SourcePath, job.Pair.Target.Dose.SourcePath)] = job.Name; else reasons.Add(why);
            int n = Interlocked.Increment(ref done);
            if (n % 20 == 0 || n == jobs.Count) say?.Invoke($"Drawing plots: {n} of {jobs.Count}");
        });
        return (new Dictionary<(string, string), string>(names), reasons.GroupBy(r => r).Select(g => (g.Key, g.Count())).OrderByDescending(g => g.Item2).ToArray());
    }

    /// <summary>One pair's depth dose; the reason when it has none.</summary>
    private static string? DrawOne(ComparisonSession session, MatchedDosePair pair, IReadOnlyList<ResultRow> rows, string path)
    {
        if (pair.Source.Beam is { IsArc: true }) return "an arc has no single depth dose";
        var rented = new List<double[]>();
        try
        {
            var loaded = LoadAxis(pair, n => { var a = ArrayPool<double>.Shared.Rent(n); rented.Add(a); return a; });
            if (loaded.Frame is null) return loaded.Refusal ?? "the beam axis can't be placed";
            var curve = BeamLines.DepthDose(loaded);
            var row = rows[0];
            curve = curve with { Title = $"{row.ReferencePlan ?? "no plan"} / {pair.Source.Beam?.BeamName}: depth dose along the beam axis" };
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var (request, box) = (session.Request, new List<string>());
            var (depth, reference, evaluated) = curve.Overlap();
            if (depth.Length > 1) box.AddRange(Metrics(request, depth, reference, evaluated));
            box.AddRange(rows.Select(r => $"{r.Criterion.Label}: " + (r.PassRatePercent is { } p ? string.Create(CultureInfo.InvariantCulture, $"{p:0.00}% pass") : r.Failure ?? "no points evaluated")));
            return CurvePlot.SavePng(path, new[] { curve }, request.ReferenceAlias, request.EvaluatedAlias, box) ? null : "the beam axis is outside a dose grid";
        }
        finally { foreach (var a in rented) ArrayPool<double>.Shared.Return(a); }
    }

    /// <summary>
    /// The pair with only the planes either side of the beam axis read: all a depth dose, and the surface found from a dose, need.
    /// </summary>
    public static LoadedPair LoadAxis(MatchedDosePair pair, Func<int, double[]>? rent = null)
    {
        double? axisZ = pair.Source.Beam?.IsocenterPosition is { Count: >= 3 } iso ? iso[2] : null;
        return BeamLines.Load(pair, file =>
        {
            using var part = DoseGridReader.Open(file, rent);
            var g = part.Grid;
            axisZ ??= (g.Z0 + g.ZMax) / 2;
            int plane = (int)Math.Clamp(Math.Floor((axisZ.Value - g.Z0) / g.ZRes), 0, Math.Max(0, g.DimensionZ - 1));
            part.ReadRows(Math.Max(0, plane - 1), Math.Min(g.DimensionZ - 1, plane + 2), 0, g.DimensionY - 1);
            return g;
        });
    }

    private static IEnumerable<string> Metrics(ComparisonRequest request, double[] depth, double[] reference, double[] evaluated)
    {
        DepthDoseMetrics r, e;
        try { r = DepthDoseMetrics.Of(depth, reference); e = DepthDoseMetrics.Of(depth, evaluated); }
        catch (InvalidOperationException) { yield break; }   // no dose on the axis
        static string N(double? v, string format) => v?.ToString(format, CultureInfo.InvariantCulture) ?? "-";
        yield return $"{request.ReferenceAlias} / {request.EvaluatedAlias}";
        yield return $"dmax {N(r.DmaxMm, "0.0")} / {N(e.DmaxMm, "0.0")} mm";
        yield return $"R80 {N(r.R80Mm, "0.0")} / {N(e.R80Mm, "0.0")} mm";
        yield return $"R50 {N(r.R50Mm, "0.0")} / {N(e.R50Mm, "0.0")} mm";
        yield return "";
    }

    private static string PlanFolder(ResultRow row) => (row.ReferencePlan, row.EvaluatedPlan) switch
    {
        (null or "", null or "") => "no plan",
        var (a, b) when a == b || string.IsNullOrEmpty(b) => Safe(a!),
        var (a, b) => Safe($"{(string.IsNullOrEmpty(a) ? "no plan" : a)} vs {b}"),
    };

    /// <summary>A name every system accepts: Windows' forbidden characters replaced, also when written on Linux for it.</summary>
    public static string Safe(string name)
    {
        string s = new(name.Trim().Select(c => c < ' ' || "\\/:*?\"<>|".Contains(c) ? '_' : c).ToArray());
        s = (s.Length > 80 ? s[..80] : s).TrimEnd('.', ' ');
        return s.Length == 0 ? "unnamed" : s;
    }
}
