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
public sealed record DoseExportResult(string Folder, IReadOnlyList<string> Files, int Plots, IReadOnlyList<(string Reason, int Pairs)> NotDrawn, string? Problem = null)
{
    public override string ToString() =>
        $"Wrote {string.Join(" and ", Files.Select(Path.GetFileName))}" + (Plots > 0 ? $" and {Plots} plot(s)" : "") + $" in {Folder}"
        + string.Concat(NotDrawn.Select(n => $"; no plot for {n.Pairs} pair(s): {n.Reason}")) + (Problem is null ? "" : "; " + Problem);
}

/// <summary>
/// The curves an export draws for each pair: its depth dose, and inplane and crossplane profiles at these depths, one image
/// per direction with every depth on it, as the Graphs tab's "All depths" (crcrewso, 2026-12-29). No depths for no profiles.
/// An arc has none of these: it gets an unwrapped cylinder and planes (<see cref="SectionFigure"/>), unless <paramref name="Arcs"/> is off.
/// </summary>
public sealed record DosePlots(bool DepthDose, DepthSettings? Profiles, bool Arcs = true)
{
    public static DosePlots DepthDoseOnly { get; } = new(true, null);
}

/// <summary>
/// Doses vs doses' export (UX34). Each export has a folder of its own, so two never mix and hundreds of plots stay in order
/// (crcrewso, 2026-12-29: "we will need some form of output organization by default"):
/// <code>
/// E15V15-vs-E18V18-20261229-154700Z/
///   E15V15-vs-E18V18-20261229-154700Z.csv
///   E15V15-vs-E18V18-20261229-154700Z-unpaired.csv
///   E15V15-vs-E18V18-20261229-154700Z-log.txt
///   plots/{plan}/{beam}.png, and {beam} crossplane.png and {beam} inplane.png when asked for;
///   for an arc, {beam} cylinder.png and {beam} planes.png
/// </code>
/// The plots are the Graphs tab's figures, with the pass rates, and each side's metrics on the depth dose, as 0.x saved.
/// Only the parts of each dose the curves cross are read, so the plots are quick over a network too; an arc's doses are read whole.
/// </summary>
public static class DoseExport
{
    public static DoseExportResult Write(ComparisonSession session, string parent, PlotSelection plots = PlotSelection.All,
        Action<string>? say = null, CancellationToken cancellation = default, DosePlots? curves = null, string? log = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        string stem = CsvReport.Stem(session), folder = ExportFolder.New(parent, stem);
        var files = CsvReport.Write(session, folder, stem).Concat(ExportFolder.WriteLog(folder, stem, log)).ToArray();
        if (plots == PlotSelection.None) return new DoseExportResult(folder, files, 0, Array.Empty<(string, int)>());
        var names = new ConcurrentDictionary<(string, string), string[]>();
        IReadOnlyList<(string, int)> reasons = Array.Empty<(string, int)>();
        string? problem = PlotsLast.Run(() => reasons = Draw(session, folder, plots, curves ?? DosePlots.DepthDoseOnly, say, cancellation, names),
            () => CsvReport.Write(session, folder, stem, names.ToDictionary(n => n.Key, n => string.Join("; ", n.Value))));
        return new DoseExportResult(folder, files, names.Values.Sum(n => n.Length), reasons, problem);
    }

    /// <summary>Draws the plots, each named in <paramref name="names"/> as it is; why any pair has none.</summary>
    private static IReadOnlyList<(string, int)> Draw(
        ComparisonSession session, string folder, PlotSelection which, DosePlots curves, Action<string>? say, CancellationToken cancellation,
        ConcurrentDictionary<(string, string), string[]> names)
    {
        var pairs = session.Match.Pairs.GroupBy(p => (p.Source.Dose.SourcePath, p.Target.Dose.SourcePath)).ToDictionary(g => g.Key, g => g.First());
        var jobs = new List<(MatchedDosePair Pair, IReadOnlyList<ResultRow> Rows, string Name)>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rows in session.Rows.GroupBy(r => (r.SourcePath ?? "", r.TargetPath ?? "")))
        {
            if (!pairs.TryGetValue(rows.Key, out var pair)) continue;
            // Failing: a point failed, or nothing could be evaluated, under any criterion.
            if (which == PlotSelection.Failing && rows.All(r => r is { Succeeded: true, Failed: 0, Compared: > 0 })) continue;
            string plan = PlanFolder(rows.First()), beam = ExportFolder.Safe(pair.Source.Beam?.BeamName ?? Path.GetFileNameWithoutExtension(pair.Source.Dose.SourcePath));
            // Without the extension: a profile's image adds its direction.
            string name = Path.Combine("plots", plan, beam);
            for (int n = 2; !taken.Add(name); n++) name = Path.Combine("plots", plan, $"{beam} ({n})");
            jobs.Add((pair, rows.ToArray(), name));
        }

        var reasons = new ConcurrentBag<string>();
        // Each plot holds its pair's two grids, whole in size though only the rows it needs are read.
        long largest = jobs.Select(j => 8L * ((j.Pair.Source.Dose.DeclaredVoxelCount ?? 0) + (long)(j.Pair.Target.Dose.DeclaredVoxelCount ?? 0))).DefaultIfEmpty(0).Max();
        PlotSaver.Run(jobs, job =>
        {
            var drawn = new List<string>();
            try { foreach (string why in DrawOne(session, job.Pair, job.Rows, folder, job.Name, curves, drawn)) reasons.Add(why); }
            finally { if (drawn.Count > 0) names[(job.Pair.Source.Dose.SourcePath, job.Pair.Target.Dose.SourcePath)] = drawn.ToArray(); }
        }, (_, ex) => reasons.Add(ex.Message), say, cancellation, PlotSaver.Threads(largest));
        return reasons.GroupBy(r => r).Select(g => (g.Key, g.Count())).OrderByDescending(g => g.Item2).ToArray();
    }

    /// <summary>One pair's images, each named in <paramref name="drawn"/> once written; the reasons for any it doesn't have.</summary>
    private static IEnumerable<string> DrawOne(ComparisonSession session, MatchedDosePair pair, IReadOnlyList<ResultRow> rows,
        string folder, string name, DosePlots curves, List<string> drawn)
    {
        bool arc = pair.Source.Beam is { IsArc: true };
        if (arc && !curves.Arcs) return new[] { "an arc, whose plots weren't chosen" };
        if (!arc && !curves.DepthDose && curves.Profiles is null) return new[] { "not an arc, and only arcs' plots were chosen" };
        var rented = new List<double[]>();
        double[] Rent(int n) { var a = ArrayPool<double>.Shared.Rent(n); rented.Add(a); return a; }
        try
        {
            if (arc) return DrawArc(session, pair, rows, folder, name, Rent, drawn);
            var loaded = LoadFor(pair, curves.Profiles, Rent);
            if (loaded.Frame is null) return new[] { loaded.Refusal ?? "the beam axis can't be placed" };
            var (request, row, missing) = (session.Request, rows[0], new List<string>());
            string beam = $"{row.ReferencePlan ?? "no plan"} / {pair.Source.Beam?.BeamName}";
            string[] rates = rows.Select(r => $"{r.Criterion.Label}: " + (r.PassRatePercent is { } p ? string.Create(CultureInfo.InvariantCulture, $"{p:0.00}% pass") : r.Failure ?? "no points evaluated")).ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, name))!);
            void Save(string file, IReadOnlyList<ProfileCurve> figure, IEnumerable<string> box, string otherwise)
            {
                if (CurvePlot.SavePng(Path.Combine(folder, file), figure, request.ReferenceAlias, request.EvaluatedAlias, box.Concat(rates).ToArray())) drawn.Add(file);
                else missing.Add(otherwise);
            }
            if (curves.DepthDose)
            {
                var curve = BeamLines.DepthDose(loaded) with { Title = beam + ": depth dose along the beam axis" };
                var (depth, reference, evaluated) = curve.Overlap();
                Save(name + ".png", new[] { curve }, depth.Length > 1 ? Metrics(request, depth, reference, evaluated) : Array.Empty<string>(), "the beam axis is outside a dose grid");
            }
            if (curves.Profiles is { } depths)
                foreach (var kind in new[] { CurveKind.Crossplane, CurveKind.Inplane })
                {
                    string direction = kind == CurveKind.Crossplane ? "crossplane" : "inplane";
                    var all = BeamLines.ProfilesAtAllDepths(loaded, kind, BeamLines.DepthList(depths));
                    var inside = all.Where(c => c.Overlap().Positions.Length > 0).ToArray();
                    if (inside.Length == 0) { missing.Add($"no {direction} depth is inside both dose grids"); continue; }
                    string[] outside = all.Except(inside).Select(c => $"{c.Tag}: outside a dose grid").ToArray();
                    inside[0] = inside[0] with { Title = $"{beam}: {direction} profile" + (inside.Length == 1 ? $" at {inside[0].Tag}" : "") };
                    Save($"{name} {direction}.png", inside, outside, $"no {direction} depth is inside both dose grids");
                }
            return missing;
        }
        finally { foreach (var a in rented) ArrayPool<double>.Shared.Return(a); }
    }

    /// <summary>An arc's two images: the unwrapped cylinder, and the planes through the isocentre.</summary>
    private static IEnumerable<string> DrawArc(ComparisonSession session, MatchedDosePair pair, IReadOnlyList<ResultRow> rows,
        string folder, string name, Func<int, double[]> rent, List<string> drawn)
    {
        var (reference, evaluated) = (DoseGridReader.ReadRented(pair.Source.Dose.SourcePath, rent), DoseGridReader.ReadRented(pair.Target.Dose.SourcePath, rent));
        string beam = $"{rows[0].ReferencePlan ?? "no plan"} / {pair.Source.Beam?.BeamName}";
        foreach (bool cylinder in new[] { true, false })
        {
            var (figure, refusal) = SectionFigure.For(pair, reference, evaluated, SectionScale.From(rows), cylinder, beam);
            if (figure is null) return new[] { refusal! };
            string file = $"{name} {(cylinder ? "cylinder" : "planes")}.png";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, file))!);
            figure.SavePng(Path.Combine(folder, file), session.Request.ReferenceAlias, session.Request.EvaluatedAlias);
            drawn.Add(file);
        }
        return Array.Empty<string>();
    }

    /// <summary>
    /// The pair with only the planes either side of the beam axis read: all a depth dose, and the surface found from a dose, need.
    /// </summary>
    public static LoadedPair LoadAxis(MatchedDosePair pair, Func<int, double[]>? rent = null) => LoadFor(pair, null, rent);

    /// <summary>As <see cref="LoadAxis"/>, with the rows either side of each profile depth too, once the axis gives the surface and dmax.</summary>
    public static LoadedPair LoadFor(MatchedDosePair pair, DepthSettings? profiles, Func<int, double[]>? rent = null)
    {
        double? axisZ = pair.Source.Beam?.IsocenterPosition is { Count: >= 3 } iso ? iso[2] : null;
        var parts = new List<DoseGridReader.PartialDoseGrid>();
        try
        {
            var loaded = BeamLines.Load(pair, file =>
            {
                var part = DoseGridReader.Open(file, rent);
                parts.Add(part);
                var g = part.Grid;
                axisZ ??= (g.Z0 + g.ZMax) / 2;
                int plane = (int)Math.Clamp(Math.Floor((axisZ.Value - g.Z0) / g.ZRes), 0, Math.Max(0, g.DimensionZ - 1));
                part.ReadRows(Math.Max(0, plane - 1), Math.Min(g.DimensionZ - 1, plane + 2), 0, g.DimensionY - 1);
                return g;
            });
            if (profiles is not null && loaded.Frame is not null)
                foreach (var (_, mm) in BeamLines.DepthList(profiles))
                    foreach (var part in parts)
                    {
                        var g = part.Grid;
                        int row = (int)Math.Clamp(Math.Floor((loaded.SurfaceY + (mm ?? BeamLines.DepthOfMaximum(loaded)) - g.Y0) / g.YRes), 0, Math.Max(0, g.DimensionY - 1));
                        part.ReadRows(0, g.DimensionZ - 1, row - 1, row + 2);
                    }
            return loaded;
        }
        finally { foreach (var part in parts) part.Dispose(); }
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
        var (a, b) when a == b || string.IsNullOrEmpty(b) => ExportFolder.Safe(a!),
        var (a, b) => ExportFolder.Safe($"{(string.IsNullOrEmpty(a) ? "no plan" : a)} vs {b}"),
    };
}
