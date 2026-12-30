using System.Globalization;
using System.Text;

namespace DSC.Library.Profiles
{
    /// <summary>
    /// Writes a <see cref="ProfileBatch"/> run as CSV: <c>&lt;stem&gt;-results.csv</c>, one row per scan and dose;
    /// <c>&lt;stem&gt;-unpaired.csv</c>, the scans no dose paired with and the files that couldn't be read;
    /// <c>&lt;stem&gt;-settings.txt</c>, what was run; and with curves, <c>&lt;stem&gt;-curves.csv</c>, every compared curve
    /// point by point. A row's image, when plots were drawn, is named in its <c>plot</c> column.
    /// <para>
    /// Moved here from <c>tools/DSC.Profiles</c> (2026-11-17) so the windows' Doses vs scans tab writes the same
    /// files as the command line.
    /// </para>
    /// </summary>
    public static class ProfileBatchReport
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public const string DefaultScansAlias = "Measured", DefaultDosesAlias = "Calculated";

        /// <summary>Writes the files and returns their paths.</summary>
        /// <param name="tool">What ran the batch, for the settings file ("DSC.Profiles", or a window's name).</param>
        /// <param name="scansAlias">What the scans are called in the results; "Measured" unless given.</param>
        /// <param name="dosesAlias">What the doses are called; "Calculated" unless given.</param>
        /// <param name="plots">Each results row's image, relative to <paramref name="folder"/>, by row number from 1.</param>
        public static IReadOnlyList<string> Write(string folder, string stem, string scans, string doses, ProfileComparisonOptions options,
            string? plans, string? exclude, ProfileBatchResult result, bool curves, IReadOnlyDictionary<int, string> plots, string tool = "DSC.Profiles",
            ProfileMetricChoice? metrics = null, string scansAlias = DefaultScansAlias, string dosesAlias = DefaultDosesAlias, bool plotsToCome = false)
        {
            metrics ??= ProfileMetricChoice.Current;
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(plots);
            Directory.CreateDirectory(folder);
            var written = new List<string>();
            string results = Path.Combine(folder, stem + "-results.csv");
            WriteResults(results, scans, result, plots, metrics, scansAlias, dosesAlias);
            written.Add(results);
            string unpaired = Path.Combine(folder, stem + "-unpaired.csv");
            WriteUnpaired(unpaired, scans, result);
            written.Add(unpaired);
            if (curves)
            {
                string curvesPath = Path.Combine(folder, stem + "-curves.csv");
                WriteCurves(curvesPath, result);
                written.Add(curvesPath);
            }
            string settings = Path.Combine(folder, stem + "-settings.txt");
            File.WriteAllLines(settings, new[]
            {
                $"{tool} {BuildInfo.Full}, run {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z",
                $"scans ({scansAlias}): {scans}",
                $"doses ({dosesAlias}): {doses}",
                $"criterion: {options}",
                $"profile metrics: {metrics}",
                $"plan label filter: {plans ?? "(none)"}; scan folders excluded: {exclude ?? "(none)"}",
                $"header fixes: {HeaderFixesLine(result)}",
                $"ignored pairs: {(result.Ignored.Count == 0 ? "none" : $"{result.Ignored.Count}, listed in {Path.GetFileName(unpaired)}")}",
                $"repeated scans: {RepeatsLine(result, Path.GetFileName(unpaired))}",
                $"{result.Scans} scans in {result.ScanFiles} files; {result.Doses} doses; {result.Rows.Count} pairs; {result.Unmatched.Count} scans unpaired"
                    + (result.SkippedDoses.Count > 0 ? $"; {result.SkippedDoses.Count} electron doses with a custom cutout skipped" : "")
                    + (result.PassedOver.Count > 0 ? $"; {result.PassedOver.Count} matching doses not used (a finer grid of the same algorithm was)" : ""),
                $"{result.Threads} thread(s), {result.Elapsed.TotalSeconds.ToString("0.0", Ci)} s",
                $"plots: {(plotsToCome ? "still being drawn when this was written; a finished export says how many" : plots.Count == 0 ? "none" : $"{plots.Count} in {plots.Values.First().Split(Path.DirectorySeparatorChar)[0]}")}",
            });
            written.Add(settings);
            return written;
        }

        /// <summary>
        /// Whether a compared pair fails: fewer of its points pass than the options' pass rate (every point by default), or
        /// none could be analyzed. The pairs <c>--plots-failing</c> draws.
        /// </summary>
        public static bool IsFailing(ProfileComparisonResult result)
        {
            ArgumentNullException.ThrowIfNull(result);
            return !result.Passes;
        }

        /// <summary>"3 scan(s) fixed, from ...\dsc-header-fixes.json; 1 fix(es) named no scan", or "none".</summary>
        private static string HeaderFixesLine(ProfileBatchResult result)
        {
            if (result.FixedScans == 0 && result.UnusedFixes.Count == 0) return "none";
            return $"{result.FixedScans} scan(s) fixed" + (result.HeaderFixesPath is { } p ? $", from {p}" : "")
                + (result.UnusedFixes.Count > 0 ? $"; {result.UnusedFixes.Count} fix(es) named no scan: "
                    + string.Join("; ", result.UnusedFixes.Select(u => $"{u.Fix} ({u.Reason})")) : "");
        }

        private static string RepeatsLine(ProfileBatchResult result, string unpaired) => result.Repeats.Count == 0 ? "none"
            : $"{result.Repeats.Count} outdated or copied scan(s), " + (result.Outdated.Count == 0 ? "marked in the results' repeat column"
                : $"the newest used: {result.Outdated.Count} pair(s) left out, listed in {unpaired}");

        private static readonly string[] ResultColumns =
        {
            "row", "doses_alias", "scans_alias", "scan_file", "scan_folder", "scan_number", "curve", "pdd_direction", "depth_mm", "offaxis_crossplane_mm", "offaxis_inplane_mm",
            "beam", "detector", "dose_file", "plan_label", "beam_name", "algorithm", "grid_mm", "surface", "pairing_notes",
            "header_fix", "header_check", "repeat", "header_field_mm", "scan_field_mm", "scan_asymmetry_percent",
            "normalization", "session_dmax_mm", "session_factor", "points", "outside_grid", "evaluated", "passed", "pass_rate_percent", "mean_gamma", "max_gamma",
            "depth_shift_mm", "constancy_percent",
            "dmax_measured_mm", "dmax_calculated_mm", "pdd_10cm_measured", "pdd_10cm_calculated", "pdd_20cm_measured", "pdd_20cm_calculated",
            "r50_measured_mm", "r50_calculated_mm", "notes", "error", "plot"
        };

        /// <summary>Where the region columns go (D54): after the depth-dose metrics, before the notes.</summary>
        private const string BeforeRegions = "notes";

        /// <summary>The chosen profile metrics' columns, measured then calculated, as <c>field_size_measured_mm</c>.</summary>
        private static IEnumerable<string> MetricColumns(ProfileMetricChoice metrics) =>
            // PM2: when measured metrics are about the session centre, the centre used comes first, so the export says so.
            (metrics.AboutSessionCentre ? new[] { "metrics_centre_measured_mm" } : Array.Empty<string>())
            .Concat(metrics.ShownInfo.SelectMany(m =>
                new[] { "measured", "calculated" }.Select(side => $"{m.Column}_{side}" + (m.Unit switch { "mm" => "_mm", "°" => "_deg", _ => "" }))));

        /// <summary>The export's precision: as before for the four it always had, four places for the unitless ratios.</summary>
        private static string MetricFormat(ProfileMetric m) => m switch
        {
            ProfileMetric.FieldSize or ProfileMetric.FieldWidth or ProfileMetric.CaxOffset or ProfileMetric.WedgeAngle => "0.00",
            ProfileMetric.FlatnessCaxVariance or ProfileMetric.FlatnessCaxRatio => "0.0000",
            _ => "0.000",
        };

        private static void WriteResults(string path, string scans, ProfileBatchResult result, IReadOnlyDictionary<int, string> plots,
            ProfileMetricChoice metrics, string scansAlias, string dosesAlias)
        {
            var sb = new StringBuilder();
            int dmaxAt = Array.IndexOf(ResultColumns, "dmax_measured_mm"), notesAt = Array.IndexOf(ResultColumns, BeforeRegions);
            sb.AppendLine(string.Join(",", ResultColumns.Take(dmaxAt).Concat(MetricColumns(metrics))
                .Concat(ResultColumns.Skip(dmaxAt).Take(notesAt - dmaxAt)).Concat(Regions.RegionColumns.Snake).Concat(ResultColumns.Skip(notesAt))));
            int row = 0;
            foreach (var r in result.Rows)
            {
                row++;
                var s = r.Scan.Profile.Scan;
                var x = r.Result;
                var g = r.Dose.Dose;
                // With " x ": Excel reads 5/5/5 as a date.
                string grid = g.PixelSpacing.Count >= 2 && g.GridFrameOffsetVector.Count >= 2
                    ? $"{N(g.PixelSpacing[1])} x {N(g.PixelSpacing[0])} x {N(Math.Abs(g.GridFrameOffsetVector[1] - g.GridFrameOffsetVector[0]))}"
                    : "";
                var fields = new List<string?>
                {
                    row.ToString(Ci),
                    dosesAlias, scansAlias,
                    Path.GetRelativePath(scans, r.Scan.File),
                    r.Scan.RelativeFolder,
                    r.Scan.Number,
                    s.CurveType.ToString(),
                    r.Scan.Profile.Conditions.Acquisition.DepthDirection switch
                    {
                        DepthScanDirection.DepthUp => "depth up",
                        DepthScanDirection.SurfaceDown => "surface down",
                        _ => ""
                    },
                    N(s.Depth?.Millimetres),
                    N(s.OffAxisCrossplane?.Millimetres),
                    N(s.OffAxisInplane?.Millimetres),
                    ScanDoseMatching.FromScan(r.Scan.Profile).Setup?.ToString(),
                    r.Scan.Profile.Conditions.Detector.Name,
                    Path.GetFileName(g.SourcePath),
                    r.Dose.Plan?.RTPlanLabel,
                    r.Dose.Beam?.BeamName,
                    r.Algorithm,
                    grid,
                    r.Frame?.Describe(),
                    string.Join("; ", r.PairingNotes),
                    r.Scan.HeaderFix is { } fix ? fix.Describe() + (string.IsNullOrWhiteSpace(fix.Note) ? "" : "; " + fix.Note) : "",
                    r.HeaderCheck.Summary,
                    result.RepeatOf(r.Scan) is { } repeat ? $"{repeat.Word}: {repeat.Say(r.Scan, scans)}" : "",
                    N(r.HeaderCheck.HeaderFieldMm, "0.#"), N(r.HeaderCheck.MeasuredFieldMm, "0.0"), N(r.HeaderCheck.AsymmetryPercent, "0.00"),
                    x?.Normalization.ToString(),
                    N(x?.SessionDmaxMm, "0.00"), N(x?.SessionFactor, "G6"),
                    x?.Measured.Points.Count.ToString(Ci),
                    x?.PointsOutsideGrid.ToString(Ci),
                    x?.Analyzed.ToString(Ci),
                    x?.Passed.ToString(Ci),
                    N(x?.PassRate, "0.00"),
                    N(x?.MeanGamma, "0.0000"),
                    N(x?.MaxGammaFound, "0.0000"),
                    N(x?.DepthShiftMm, "0.00"),
                    N(x?.ConstancyPercent, "0.000"),
                };
                if (metrics.AboutSessionCentre) fields.Add(N(x?.MeasuredCentreMm, "0.00"));
                foreach (var m in metrics.Shown)
                    fields.AddRange(new[] { N(metrics.Value(x?.MeasuredMetricsFor(metrics), m), MetricFormat(m)), N(metrics.Value(x?.CalculatedMetricsFor(metrics), m), MetricFormat(m)) });
                fields.AddRange(new[]
                {
                    N(x?.MeasuredDepthDose?.DmaxMm, "0.0"), N(x?.CalculatedDepthDose?.DmaxMm, "0.0"),
                    N(x?.MeasuredDepthDose?.D100Percent, "0.00"), N(x?.CalculatedDepthDose?.D100Percent, "0.00"),
                    N(x?.MeasuredDepthDose?.D200Percent, "0.00"), N(x?.CalculatedDepthDose?.D200Percent, "0.00"),
                    N(x?.MeasuredDepthDose?.R50Mm, "0.0"), N(x?.CalculatedDepthDose?.R50Mm, "0.0"),
                });
                string? notJudged = null;
                fields.AddRange(Regions.RegionColumns.Cells(x?.Regions(null, out notJudged), notJudged));
                fields.AddRange(new[]
                {
                    x is null ? "" : string.Join("; ", x.Notes),
                    r.Failure,
                    plots.TryGetValue(row, out string? plot) ? plot : ""
                });
                sb.AppendLine(string.Join(",", fields.Select(Csv)));
            }
            CsvFile.Write(path, sb.ToString());
        }

        private static void WriteUnpaired(string path, string scans, ProfileBatchResult result)
        {
            var sb = new StringBuilder();
            sb.AppendLine("scan_file,scan_number,curve,depth_mm,beam,reason,header_check");
            foreach (var u in result.Unmatched)
                sb.AppendLine(string.Join(",", new[]
                {
                    Path.GetRelativePath(scans, u.Scan.File), u.Scan.Number, u.Scan.Profile.Scan.CurveType.ToString(),
                    N(u.Scan.Profile.Scan.Depth?.Millimetres), ScanDoseMatching.FromScan(u.Scan.Profile).Setup?.ToString(), u.Reason,
                    u.HeaderCheck.Summary
                }.Select(Csv)));
            foreach (var r in result.Ignored)
                sb.AppendLine(string.Join(",", new[]
                {
                    Path.GetRelativePath(scans, r.Scan.File), r.Scan.Number, r.Scan.Profile.Scan.CurveType.ToString(),
                    N(r.Scan.Profile.Scan.Depth?.Millimetres), ScanDoseMatching.FromScan(r.Scan.Profile).Setup?.ToString(),
                    $"pair with {Path.GetFileName(r.Dose.Dose.SourcePath)} {IgnoredPairs.Said(r.Result)}", r.HeaderCheck.Summary
                }.Select(Csv)));
            foreach (var r in result.Outdated)
                sb.AppendLine(string.Join(",", new[]
                {
                    Path.GetRelativePath(scans, r.Scan.File), r.Scan.Number, r.Scan.Profile.Scan.CurveType.ToString(),
                    N(r.Scan.Profile.Scan.Depth?.Millimetres), ScanDoseMatching.FromScan(r.Scan.Profile).Setup?.ToString(),
                    $"pair with {Path.GetFileName(r.Dose.Dose.SourcePath)} left out: {result.RepeatOf(r.Scan)?.Word}, {result.RepeatOf(r.Scan)?.Say(r.Scan, scans)}",
                    r.HeaderCheck.Summary
                }.Select(Csv)));
            foreach (var (fix, reason) in result.UnusedFixes)
                sb.AppendLine(string.Join(",", new[] { fix, "", "", "", "", "header fix not used: " + reason, "" }.Select(Csv)));
            foreach (var (p, reason) in result.UnreadableScans)
                sb.AppendLine(string.Join(",", new[] { p, "", "", "", "", "unreadable: " + reason, "" }.Select(Csv)));
            foreach (var (p, reason) in result.UnreadableDoses)
                sb.AppendLine(string.Join(",", new[] { p, "", "", "", "", "unreadable dose: " + reason, "" }.Select(Csv)));
            foreach (var (scan, dose, reason) in result.PassedOver)
                sb.AppendLine(string.Join(",", new[]
                {
                    Path.GetRelativePath(scans, scan.File), scan.Number, scan.Profile.Scan.CurveType.ToString(),
                    N(scan.Profile.Scan.Depth?.Millimetres), ScanDoseMatching.FromScan(scan.Profile).Setup?.ToString(),
                    $"dose not used: {Path.GetFileName(dose)}: {reason}", ""
                }.Select(Csv)));
            foreach (var (p, reason) in result.SkippedDoses)
                sb.AppendLine(string.Join(",", new[] { p, "", "", "", "", "skipped dose: " + reason, "" }.Select(Csv)));
            File.WriteAllText(path, sb.ToString(), CsvFile.Encoding);
        }

        private static void WriteCurves(string path, ProfileBatchResult result)
        {
            using var w = new StreamWriter(path, false, CsvFile.Encoding);
            w.WriteLine("row,position_mm,measured_percent,calculated_percent,point_value");
            int row = 0;
            foreach (var r in result.Rows)
            {
                row++;
                if (r.Result is not { } x) continue;
                var values = new Dictionary<double, double>();
                for (int i = 0; i < x.PointPositionsMm.Length; i++) values[x.PointPositionsMm[i]] = x.PointValues[i];
                var calc = x.Calculated.Points.ToDictionary(p => p.Position.Millimetres, p => p.Value);
                foreach (var p in x.Measured.Points)
                {
                    double pos = p.Position.Millimetres;
                    w.WriteLine(string.Join(",", row.ToString(Ci), N(pos, "0.###"), N(100 * p.Value, "0.####"),
                        N(calc.TryGetValue(pos, out double c) ? 100 * c : null, "0.####"),
                        N(values.TryGetValue(pos, out double v) && double.IsFinite(v) ? v : null, "0.####")));
                }
            }
        }

        private static string N(double? v, string format = "0.##") => v is { } d && double.IsFinite(d) ? d.ToString(format, Ci) : "";

        private static string Csv(string? s)
        {
            s ??= "";
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}
