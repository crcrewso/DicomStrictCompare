using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using DSC.Library.Profiles;
using DSC.Plots;

namespace DSC.Shared.Graphs;

/// <summary>
/// One row of the Scans vs scans tab: a <see cref="ScanSetPairRow"/> of the library's batch, with the labels the tab's
/// table and filters show. <see cref="Row"/> is the row's number in the results CSV and its plot's file name.
/// </summary>
public sealed class ScanSetRow
{
    public required int Row { get; init; }
    public required ScanSetPairRow Pair { get; init; }
    /// <summary>Each scan's file relative to its set's folder, and its number in the file.</summary>
    public required string ScanA { get; init; }
    public required string ScanB { get; init; }
    public required string Energy { get; init; }
    public required string Field { get; init; }
    public required string Curve { get; init; }
    public required string Depth { get; init; }
    /// <summary>Each depth dose's scan direction (UX7): one word when both agree, "reference …, evaluated …" when they don't.</summary>
    public string Scanned
    {
        get
        {
            string a = ScanRows.Scanned(Pair.A.Profile), b = ScanRows.Scanned(Pair.B.Profile);
            return a == b ? a : $"reference {(a.Length > 0 ? a : "not recorded")}, evaluated {(b.Length > 0 ? b : "not recorded")}";
        }
    }
    /// <summary>Each scan's detector (<see cref="ScanRows.ChamberOf"/>): one name when both agree, "A's / B's" when they don't.</summary>
    public string Chamber => ChamberA == ChamberB ? ChamberA : $"{ChamberA} / {ChamberB}";
    public string ChamberA => ScanRows.ChamberOf(Pair.A.Profile);
    public string ChamberB => ScanRows.ChamberOf(Pair.B.Profile);
    /// <summary>"1 of 2" when set B measured A's curve more than once, else blank.</summary>
    public required string Ambiguous { get; init; }
    public required string PassRate { get; init; }
    public required string Points { get; init; }
    public required string MaxGamma { get; init; }
    public required string Constancy { get; init; }
    public required ScanOutcome Outcome { get; init; }
    public required string OutcomeText { get; init; }
    public string? HeaderHover => CheckHover.ForScans(Pair.HeaderCheckA, Pair.HeaderCheckB, Pair.A.HeaderFixNote, Pair.B.HeaderFixNote);
    /// <summary>Which scans had a header fix applied, then which disagree with their own header (<see cref="ScanHeaderCheck"/>):
    /// "fixed reference", "check both", "fixed both, check evaluated", or blank.</summary>
    public string HeaderFlag => string.Join(", ", new[]
    {
        Which("fixed", Pair.A.HeaderFix is not null, Pair.B.HeaderFix is not null),
        Which("check", !Pair.HeaderCheckA.Agrees, !Pair.HeaderCheckB.Agrees),
    }.Where(s => s.Length > 0));
    public bool IsHeaderFixed => Pair.A.HeaderFix is not null || Pair.B.HeaderFix is not null;
    /// <summary>Left out of the table, the counts and the exports; listed only by Show, Ignored (UX26).</summary>
    public bool Ignored { get; init; }
    /// <summary>Which scans their own set holds a newer measurement or a second copy of: "outdated reference", "copy both", or blank.</summary>
    public string Repeat => string.Join(", ", new[]
    {
        Which("outdated", RepeatA is { IsCopy: false }, RepeatB is { IsCopy: false }), Which("copy", RepeatA is { IsCopy: true }, RepeatB is { IsCopy: true }),
    }.Where(s => s.Length > 0));
    public RepeatedScan? RepeatA { get; init; }
    public RepeatedScan? RepeatB { get; init; }
    /// <summary>"Reference: measured again ...", and the same for the evaluated scan; null for the newest.</summary>
    public string? RepeatSaidA { get; init; }
    public string? RepeatSaidB { get; init; }
    public string? RepeatHover => CheckHover.ForRepeats(RepeatSaidA, RepeatSaidB);
    public IReadOnlyList<RowFlag> Flags => _flags ??= ScanRows.FlagsOf(HeaderDisagrees, Repeat.Length > 0);
    private IReadOnlyList<RowFlag>? _flags;
    public bool HeaderDisagrees => !Pair.HeaderCheckA.Agrees || !Pair.HeaderCheckB.Agrees;

    private static string Which(string word, bool a, bool b) => (a, b) switch
    {
        (true, true) => word + " both",
        (true, false) => word + " reference",
        (false, true) => word + " evaluated",
        _ => "",
    };

    // Numbers to sort by, where the columns show text: as text, "100.00" sorts below "85.71" (crcrewso, 2026-11-30).
    public double? PassRateValue => Pair.Result is { } x && double.IsFinite(x.PassRate) ? x.PassRate : null;
    public int? AnalyzedValue => Pair.Result?.Analyzed;
    public double? MaxGammaValue => Pair.Result?.MaxGammaFound is { } g && double.IsFinite(g) ? g : null;
    public double? DepthValue => double.TryParse(Depth, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : null;
    public double? ConstancyValue => Pair.Result?.ConstancyPercent;
    /// <summary>The pair by region (D54, a preview), as on Doses vs scans: the reference set's points judged.</summary>
    public string Regions => _regions ??= DSC.Library.Regions.RegionColumns.Summary(Pair.Result?.Regions(null, out _));
    private string? _regions;
    // Energy and field as the filter lists order them (ScanRows.EnergyKey), a 3 x 3 field before a 10 x 10.
    public double EnergyOrder => ScanRows.EnergyKey(EnergyValue, IsElectron, IsFff);
    public string FieldOrder => ScanRows.NaturalKey(Field);   // as if zero-padded (crcrewso, 2026-12-02)

    internal double EnergyValue { get; init; }
    internal bool IsElectron { get; init; }
    internal bool IsFff { get; init; }
    internal double FieldArea { get; init; }
}

/// <summary>
/// The Scans vs scans tab's work (crcrewso, 2026-11-30): the library's batch
/// (<see cref="ScanSetBatch"/>), its rows labelled and filtered as the Doses vs scans tab's are, the figure
/// (<see cref="ProfilePlot"/>, with the sides named by the sets' aliases) and the export.
/// </summary>
public static class ScanSetRows
{
    /// <summary>The sets' names unless changed: set A is the reference, B the evaluated.</summary>
    public const string DefaultAliasA = "Reference", DefaultAliasB = "Evaluated";

    /// <summary>The energy a pair's plot is filed under: "6 MV FFF".</summary>
    public static string PlotSubfolder(ScanSetRow row) => ExportFolder.Safe(row.Energy);
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    public static IReadOnlyList<string> Shows { get; } = new[] { ScanRows.AllPairs, ScanRows.FailingPairs, ScanRows.NotComparedPairs, ScanRows.HeaderDisagrees, ScanRows.HeaderFixed, ScanRows.OutdatedPairs, ScanRows.IgnoredOnly };

    public const string ConventionNote =
        "How pairs are made: a reference scan pairs with every evaluated scan of the same beam (modality, energy, filter, field, SSD, wedge) "
        + "and the same curve (depth dose or profile, depth, off-axis position); only where the two scans overlap is compared. Depth doses are "
        + "normalized to their maximum, profiles at the central axis. For the other way round, swap the two folders.";

    /// <summary>The batch's rows, numbered from 1 as the results CSV numbers them; or <paramref name="leftOut"/>, its
    /// ignored or its outdated pairs, numbered among themselves.</summary>
    public static IReadOnlyList<ScanSetRow> Build(ScanSetResult result, string folderA, string folderB, IReadOnlyList<ScanSetPairRow>? leftOut = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        bool ignored = leftOut is not null && ReferenceEquals(leftOut, result.Ignored);
        return (leftOut ?? result.Rows).Select((pair, i) =>
        {
            var profile = pair.A.Profile;
            var beam = profile.Beam;
            var setup = ScanDoseMatching.FromScan(profile).Setup;
            var x = pair.Result;
            var (repeatA, repeatB) = (result.RepeatOfA(pair.A), result.RepeatOfB(pair.B));
            var outcome = x is null ? ScanOutcome.NotCompared : ProfileBatchReport.IsFailing(x) ? ScanOutcome.Failed : ScanOutcome.Passed;
            double cross = beam.FieldCrossplane?.Millimetres ?? setup?.CrossplaneMm ?? 0;
            double inplane = beam.FieldInplane?.Millimetres ?? setup?.InplaneMm ?? 0;
            return new ScanSetRow
            {
                Row = i + 1,
                Pair = pair,
                Ignored = ignored,
                RepeatA = repeatA,
                RepeatB = repeatB,
                RepeatSaidA = repeatA is null ? null : "Reference: " + repeatA.Say(pair.A, folderA),
                RepeatSaidB = repeatB is null ? null : "Evaluated: " + repeatB.Say(pair.B, folderB),
                ScanA = Name(folderA, pair.A),
                ScanB = Name(folderB, pair.B),
                Energy = ScanCatalog.EnergyLabel(beam),
                Field = setup is not null ? ScanCatalog.FieldLabel(setup) : cross > 0 ? ScanCatalog.FieldSizeLabel(cross, inplane) : PairCatalog.Unknown,
                Curve = ScanRows.CurveName(profile.Scan.CurveType),
                Depth = profile.Scan.CurveType == CurveType.Pdd ? "" : profile.Scan.Depth is { } d ? d.Millimetres.ToString("0.#", Ci) : "",
                Ambiguous = pair.Candidates > 1 && leftOut is null ? $"{1 + result.Rows.Take(i).Count(r => ReferenceEquals(r.A, pair.A))} of {pair.Candidates}" : "",
                PassRate = x is not null && double.IsFinite(x.PassRate) ? x.PassRate.ToString("0.00", Ci) : "",
                Points = x is null ? "" : $"{x.Passed.ToString(Ci)} / {x.Analyzed.ToString(Ci)}",
                MaxGamma = x is not null && x.MaxGammaFound is { } g && double.IsFinite(g) ? g.ToString("0.00", Ci) : "",
                Constancy = x?.ConstancyPercent is { } c ? c.ToString("0.000", Ci) : "",
                Outcome = outcome,
                OutcomeText = outcome switch
                {
                    ScanOutcome.Passed => "pass",
                    ScanOutcome.Failed => "fail",
                    _ => "not compared: " + (pair.Failure ?? "no result"),
                },
                EnergyValue = beam.Energy ?? double.MaxValue,
                IsElectron = beam.Modality == Modality.Electron,
                IsFff = beam.IsFff == true,
                FieldArea = cross * inplane,
            };
        }).ToArray();
    }

    private static string Name(string folder, ScanRef scan) => $"{Path.GetRelativePath(folder, scan.File)} scan {scan.Number}";

    public static IReadOnlyList<string> Energies(IEnumerable<ScanSetRow> rows) =>
        rows.OrderBy(r => r.EnergyOrder).Select(r => r.Energy).Distinct().ToArray();

    public static IReadOnlyList<string> Fields(IEnumerable<ScanSetRow> rows) =>
        rows.OrderBy(r => r.FieldArea).ThenBy(r => r.Field, StringComparer.Ordinal).Select(r => r.Field).Distinct().ToArray();

    /// <summary>Every chamber either set used.</summary>
    public static IReadOnlyList<string> Chambers(IEnumerable<ScanSetRow> rows) => ScanRows.Chambers(rows.SelectMany(r => new[] { r.ChamberA, r.ChamberB }));

    public static IReadOnlyList<string> Curves(IEnumerable<ScanSetRow> rows) =>
        new[] { ScanRows.AnyCurve }.Concat(ScanRows.InCurveOrder(rows.Select(r => r.Curve))).ToArray();

    /// <summary>The rows the filters keep, as <see cref="ScanRows.Filter(IEnumerable{ScanPairRow}, IReadOnlySet{string}?, IReadOnlySet{string}?, string?, string?, string?)"/>.</summary>
    public static IReadOnlyList<ScanSetRow> Filter(IEnumerable<ScanSetRow> rows, IReadOnlySet<string>? energies, IReadOnlySet<string>? fields,
        string? curve, string? show, string? find, IReadOnlySet<string>? chambers = null)
    {
        var words = ScanRows.Words(find);
        // A pair stays while both its chambers are ticked: unticking one takes away every pair it measured.
        return rows.Where(r => (energies is null || energies.Contains(r.Energy))
                     && (chambers is null || (chambers.Contains(r.ChamberA) && chambers.Contains(r.ChamberB)))
                     && (fields is null || fields.Contains(r.Field))
                     && (curve is null or ScanRows.AnyCurve || r.Curve == curve)
                     && (words.Length == 0 || Matches(r, words))
                     && show switch
                     {
                         ScanRows.FailingPairs => r.Outcome == ScanOutcome.Failed,
                         ScanRows.NotComparedPairs => r.Outcome == ScanOutcome.NotCompared,
                         ScanRows.HeaderDisagrees => r.HeaderDisagrees,
                         ScanRows.HeaderFixed => r.IsHeaderFixed,
                         ScanRows.OutdatedPairs => r.Repeat.Length > 0,
                         _ => true
                     }).ToArray();
    }

    /// <summary>Whether a row contains every search word in what it shows: both scans, energy, field, curve, depth and outcome.</summary>
    public static bool Matches(ScanSetRow row, IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(row);
        string text = ScanRows.Squash(string.Join("|", row.ScanA, row.ScanB, row.Energy, row.Field, row.Curve, row.Depth + "mm",
            row.OutcomeText, row.HeaderFlag, row.ChamberA, row.ChamberB));
        return words.All(w => ScanRows.Contains(text, w));
    }

    /// <summary>The scans nothing paired with, and the files that couldn't be read, one line each, named by set.</summary>
    public static IReadOnlyList<string> Unpaired(ScanSetResult result, string folderA, string folderB, string aliasA, string aliasB)
    {
        ArgumentNullException.ThrowIfNull(result);
        IEnumerable<string> Lines(IReadOnlyList<UnmatchedScan> unmatched, string folder, string alias) => unmatched.Select(u =>
            $"{alias}: {Name(folder, u.Scan)}, {ProfilePlot.Describe(u.Scan.Profile.Scan)}: {u.Reason}"
            + (u.HeaderCheck.Summary is { } check ? "; check the header: " + check : ""));
        return result.Ignored.Select(r => $"{aliasA}: {Name(folderA, r.A)}, {ProfilePlot.Describe(r.A.Profile.Scan)}, with {aliasB}: {Name(folderB, r.B)}: "
                + IgnoredPairs.Said(r.Result))
            .Concat(result.Outdated.Select(r => $"{aliasA}: {Name(folderA, r.A)}, {ProfilePlot.Describe(r.A.Profile.Scan)}, with {aliasB}: {Name(folderB, r.B)}: left out: "
                + string.Join("; ", new[] { Again(result.RepeatOfA(r.A), r.A, folderA, aliasA), Again(result.RepeatOfB(r.B), r.B, folderB, aliasB) }.OfType<string>())))
            .Concat(Lines(result.UnmatchedA, folderA, aliasA)).Concat(Lines(result.UnmatchedB, folderB, aliasB))
            .Concat(result.UnusedFixesA.Select(u => $"{aliasA}: {ScanRows.UnusedFix(u)}"))
            .Concat(result.UnusedFixesB.Select(u => $"{aliasB}: {ScanRows.UnusedFix(u)}"))
            .Concat(result.UnreadableA.Select(u => $"{aliasA}: {u.Path}: unreadable: {u.Reason}"))
            .Concat(result.UnreadableB.Select(u => $"{aliasB}: {u.Path}: unreadable: {u.Reason}")).ToArray();
    }

    private static string? Again(RepeatedScan? repeat, ScanRef scan, string folder, string alias) =>
        repeat is null ? null : $"{alias} {repeat.Word}, {repeat.Say(scan, folder)}";

    /// <summary>How many scans one set's file holds, from the batch's rows and unpaired scans; at least 1.</summary>
    public static int ScansInFile(ScanSetResult result, string file, bool setA)
    {
        ArgumentNullException.ThrowIfNull(result);
        var scans = setA
            ? result.Rows.Select(r => r.A).Concat(result.UnmatchedA.Select(u => u.Scan))
            : result.Rows.Select(r => r.B).Concat(result.UnmatchedB.Select(u => u.Scan));
        return Math.Max(1, scans.Where(s => s.File == file).Select(s => s.Number).Distinct().Count());
    }

    /// <summary>The run in a line: pairs, how they came out, what didn't pair, how long it took.</summary>
    public static string Summary(ScanSetResult result, IReadOnlyList<ScanSetRow> rows, ProfileComparisonOptions options, ProfilePlotLabels sides)
    {
        ArgumentNullException.ThrowIfNull(result);
        int passed = rows.Count(r => r.Outcome == ScanOutcome.Passed), failed = rows.Count(r => r.Outcome == ScanOutcome.Failed);
        int none = rows.Count - passed - failed, flagged = rows.Count(r => r.HeaderDisagrees);
        return $"{ProfilePlot.Criterion(options, sides)}: {rows.Count} pair(s) of {result.ScansA} {sides.MeasuredSide} and {result.ScansB} "
             + $"{sides.CalculatedSide} scan(s); {ScanRows.Outcomes(passed, failed, options)}, {none} not compared; "
             + $"{result.UnmatchedA.Count} {sides.MeasuredSide} and {result.UnmatchedB.Count} {sides.CalculatedSide} scan(s) unpaired; "
             + (flagged > 0 ? $"{flagged} pair(s) with a scan that disagrees with its header; " : "")
             + ScanRows.IgnoredSaid(result.Ignored.Count)
             + ScanRows.OutdatedSaid(rows.Count(r => r.Repeat.Length > 0), result.Outdated.Count)
             + ScanRows.FixesSaid(result.FixedScansA + result.FixedScansB, result.UnusedFixesA.Count + result.UnusedFixesB.Count)
             + $"{result.Elapsed.TotalSeconds.ToString("0.0", Ci)} s";
    }

    /// <summary>The figure's labels: the beam and curve as title, each side named by its set's alias and its scan.</summary>
    public static ProfilePlotLabels Labels(ScanSetRow row, string aliasA, string aliasB)
    {
        ArgumentNullException.ThrowIfNull(row);
        var profile = row.Pair.A.Profile;
        string beam = ScanDoseMatching.FromScan(profile).Setup?.ToString() ?? profile.Beam.ToString();
        return new ProfilePlotLabels($"{beam}: {ProfilePlot.Describe(profile.Scan)}", row.ScanA, row.ScanB, aliasA, aliasB,
            "reference point(s) outside the other scan");
    }

    /// <summary>The sides' names alone, for the summary and criterion text.</summary>
    public static ProfilePlotLabels Sides(string aliasA, string aliasB) => new("", "", "",
        aliasA == DefaultAliasA ? "reference" : aliasA, aliasB == DefaultAliasB ? "evaluated" : aliasB);

    /// <summary>What a selected row says beyond its columns: the verdict, the header checks, the comparison's notes.</summary>
    public static string Details(ScanSetRow row, string aliasA, string aliasB)
    {
        ArgumentNullException.ThrowIfNull(row);
        var pair = row.Pair;
        var parts = new List<string> { $"Row {row.Row}: {aliasA} {row.ScanA} against {aliasB} {row.ScanB}" };
        if (pair.HeaderCheckA.Summary is { } a) parts.Add($"CHECK THE HEADER ({aliasA}): " + a);
        if (pair.HeaderCheckB.Summary is { } b) parts.Add($"CHECK THE HEADER ({aliasB}): " + b);
        foreach (string? again in new[] { row.RepeatSaidA, row.RepeatSaidB }) if (again is not null) parts.Add("OUTDATED OR COPIED SCAN, " + again);
        if (pair.A.ReadNotes is { } fa) parts.Add($"{aliasA}: {fa}");
        if (pair.B.ReadNotes is { } fb) parts.Add($"{aliasB}: {fb}");
        if (pair.Candidates > 1) parts.Add($"{aliasB} measured this curve {pair.Candidates} times; each is its own row");
        string sa = ScanRows.Scanned(pair.A.Profile), sb = ScanRows.Scanned(pair.B.Profile);
        if (sa != sb) parts.Add($"SCANNED DIFFERENTLY: {aliasA} {(sa.Length > 0 ? sa : "not recorded")}, {aliasB} {(sb.Length > 0 ? sb : "not recorded")}");
        else if (sa == "surface down") parts.Add("both scanned surface down, not the usual depth up");
        else if (sa.Length > 0) parts.Add("both scanned " + sa);   // FX10: as Doses vs scans says it (RL21)
        if (pair.Result is { } x) { parts.Add(ProfilePlot.Verdict(x, Sides(aliasA, aliasB))); parts.AddRange(x.Notes); }
        if (DSC.Library.Regions.RegionColumns.Notes(pair.Result?.Regions(null, out _)) is { } regions) parts.Add(regions);
        if (pair.Failure is { } f) parts.Add("not compared: " + f);
        return string.Join("; ", parts);
    }

    /// <summary>"0007 X06 OPEN 10X10 s3 crossplane 100mm.png": the row's number, then A's scan; clipped to stay inside Windows' path limit.</summary>
    public static string PlotFileName(ScanSetRow row, string format)
    {
        ArgumentNullException.ThrowIfNull(row);
        var scan = row.Pair.A.Profile.Scan;
        string curve = scan.CurveType switch { CurveType.Pdd => "pdd", CurveType.Crossplane => "crossplane", CurveType.Inplane => "inplane",
            CurveType.PositiveDiagonal or CurveType.NegativeDiagonal => "diagonal", _ => "scan" };
        string depth = row.Depth.Length > 0 ? $" {row.Depth}mm" : "";
        string stem = Path.GetFileNameWithoutExtension(row.Pair.A.File);
        if (stem.Length > 60) stem = stem[..60];
        string name = $"{row.Row:0000} {stem} s{row.Pair.A.Number} {curve}{depth}.{format.TrimStart('.')}";
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    /// <summary>
    /// Saves the figure of each row that has one into <paramref name="folder"/>, filed by energy, several at once. Each is given to
    /// <paramref name="saved"/>, named from the folder; returned is why any couldn't be written, in the rows' order.
    /// </summary>
    public static IReadOnlyList<string> SavePlots(string folder, IEnumerable<ScanSetRow> rows, string aliasA, string aliasB, string format,
        Action<ScanSetRow, string> saved, Action<string>? say = null, CancellationToken cancellation = default)
    {
        var failed = new List<(int Row, string Why)>();
        PlotSaver.Run(rows.Where(r => r.Pair.Result is not null).ToArray(), row =>
        {
            string sub = PlotSubfolder(row), name = Path.Combine(sub, PlotFileName(row, format));
            Directory.CreateDirectory(Path.Combine(folder, sub));
            ProfilePlot.Save(row.Pair.Result!, Labels(row, aliasA, aliasB), Path.Combine(folder, name));
            saved(row, name);
        }, (row, ex) => failed.Add((row.Row, $"row {row.Row}'s plot couldn't be written: {ex.Message}")), say, cancellation);
        return failed.OrderBy(f => f.Row).Select(f => f.Why).ToArray();
    }

    /// <summary>
    /// Writes the run into a new folder named <paramref name="stem"/>: <c>&lt;stem&gt;-results.csv</c> (a row per pair: the
    /// criterion's counts, constancy, depth shift, and each side's metrics with B minus A), <c>&lt;stem&gt;-unpaired.csv</c>, and
    /// the chosen plots in <c>plots/&lt;energy&gt;/</c>. Returns a line saying what was written.
    /// </summary>
    public static string Export(string parent, string stem, IReadOnlyList<ScanSetRow> rows, ScanSetResult result, string folderA, string folderB,
        string aliasA, string aliasB, ProfileComparisonOptions options, PlotSelection plots, string format, Action<string>? say = null, string? log = null,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(result);
        string folder = ExportFolder.New(parent, stem);
        var plotFiles = new ConcurrentDictionary<int, string>();
        string results = Path.Combine(folder, stem + "-results.csv");
        var choice = ProfileMetricChoice.Current;
        string[] metricNames = choice.ShownInfo.Select(m => m.SetName).Concat(new[] { "dmax mm", "PDD(10 cm) %", "PDD(20 cm) %", "R50 mm", "R80 mm" }).ToArray();
        var header = new List<string> { "Row", $"{aliasA} folder", $"{aliasA} scan", $"{aliasB} folder", $"{aliasB} scan", "Candidates", "Energy", "Field",
            "Curve", "Depth mm", $"{aliasA} scanned", $"{aliasB} scanned", $"{aliasA} detector", $"{aliasB} detector", "Criterion", "Evaluated", "Passed", "Pass rate %", "Mean gamma", "Max gamma", "Constancy %", "Depth shift mm",
            "Normalization" };
        // PM2: each side's session centre, when the metrics are about it.
        if (choice.AboutSessionCentre) header.AddRange(new[] { $"{aliasA} metrics centre mm", $"{aliasB} metrics centre mm" });
        foreach (string m in metricNames) header.AddRange(new[] { $"{aliasA} {m}", $"{aliasB} {m}", $"{aliasB} - {aliasA} {m}" });
        header.AddRange(DSC.Library.Regions.RegionColumns.Words);   // D54: the pair by region, the reference set's points judged
        header.AddRange(new[] { $"{aliasA} header fix", $"{aliasB} header fix", $"{aliasA} header check", $"{aliasB} header check", $"{aliasA} repeat", $"{aliasB} repeat", "Error", "Notes", "Plot", "DSC version" });
        var sides = Sides(aliasA, aliasB);
        // Everything but the plot's name, which is known only once it is drawn.
        var lines = new List<(int Row, string Before, string After)>();
        foreach (var row in rows)
        {
            var p = row.Pair;
            var x = p.Result;
            var cells = new List<string>
            {
                row.Row.ToString(Ci), folderA, row.ScanA, folderB, row.ScanB, p.Candidates.ToString(Ci), row.Energy, row.Field, row.Curve, row.Depth,
                ScanRows.Scanned(p.A.Profile), ScanRows.Scanned(p.B.Profile), row.ChamberA, row.ChamberB,
                ProfilePlot.Criterion(options, sides), x?.Analyzed.ToString(Ci) ?? "", x?.Passed.ToString(Ci) ?? "", row.PassRate,
                N(x?.MeanGamma, "0.000"), N(x?.MaxGammaFound, "0.000"), row.Constancy, N(x?.DepthShiftMm, "0.0"),
                x is null ? "" : x.NormalizationNote ?? x.Normalization.ToString(),
            };
            if (choice.AboutSessionCentre) cells.AddRange(new[] { N(x?.MeasuredCentreMm, "0.00"), N(x?.CalculatedCentreMm, "0.00") });
            foreach (var (a, b) in Metrics(x, choice))
                cells.AddRange(new[] { N(a, "0.000"), N(b, "0.000"), N(a is { } va && b is { } vb ? vb - va : null, "0.000") });
            string? notJudged = null;
            cells.AddRange(DSC.Library.Regions.RegionColumns.Cells(x?.Regions(null, out notJudged), notJudged));
            cells.AddRange(new[] { p.A.HeaderFixNote ?? "", p.B.HeaderFixNote ?? "", p.HeaderCheckA.Summary ?? "agrees", p.HeaderCheckB.Summary ?? "agrees",
                Cell(row.RepeatA, p.A, folderA), Cell(row.RepeatB, p.B, folderB), p.Failure ?? "",
                x is null ? "" : string.Join("; ", x.Notes) });
            lines.Add((row.Row, string.Join(",", cells.Select(Quote)), Quote(DSC.Library.BuildInfo.Full)));
        }
        void WriteResults() => DSC.Library.CsvFile.Write(results, string.Concat(lines
            .Select(l => $"{l.Before},{Quote(plotFiles.GetValueOrDefault(l.Row, ""))},{l.After}{Environment.NewLine}")
            .Prepend(string.Join(",", header.Select(Quote)) + Environment.NewLine)));
        WriteResults();

        string unpaired = Path.Combine(folder, stem + "-unpaired.csv");
        File.WriteAllLines(unpaired, new[] { "Line" }.Concat(Unpaired(result, folderA, folderB, aliasA, aliasB).Select(Quote)), DSC.Library.CsvFile.Encoding);
        var logs = ExportFolder.WriteLog(folder, stem, log);
        IReadOnlyList<string> undrawn = Array.Empty<string>();
        void Draw() => undrawn = SavePlots(Path.Combine(folder, "plots"),
            rows.Where(r => plots == PlotSelection.All || r.Outcome == ScanOutcome.Failed), aliasA, aliasB, format,
            (row, name) => plotFiles[row.Row] = Path.Combine("plots", name), say, cancellation);
        string? problem = plots == PlotSelection.None ? null : PlotsLast.Run(Draw, WriteResults);
        if (undrawn.Count > 0) problem = undrawn[0] + (undrawn.Count > 1 ? $", and {undrawn.Count - 1} more" : "") + (problem is null ? "" : "; " + problem);
        return "Wrote " + string.Join(", ", new[] { results, unpaired }.Concat(logs).Select(Path.GetFileName)) + (plotFiles.Count > 0 ? $" and {plotFiles.Count} plot(s)" : "")
            + $" in {folder}" + (problem is null ? "" : "; " + problem);

        static string Cell(RepeatedScan? repeat, ScanRef scan, string of) => repeat is null ? "" : $"{repeat.Word}: {repeat.Say(scan, of)}";
        static string N(double? v, string format) => v is { } d && double.IsFinite(d) ? d.ToString(format, Ci) : "";
    }

    /// <summary>Each metric of the export, A's then B's: the chosen profile metrics, then the depth-dose metrics.</summary>
    private static IEnumerable<(double? A, double? B)> Metrics(ProfileComparisonResult? x, ProfileMetricChoice choice)
    {
        foreach (var m in choice.Shown) yield return (choice.Value(x?.MeasuredMetricsFor(choice), m), choice.Value(x?.CalculatedMetricsFor(choice), m));
        var da = x?.MeasuredDepthDose;
        var db = x?.CalculatedDepthDose;
        yield return (da?.DmaxMm, db?.DmaxMm);
        yield return (da?.D100Percent, db?.D100Percent);
        yield return (da?.D200Percent, db?.D200Percent);
        yield return (da?.R50Mm, db?.R50Mm);
        yield return (da?.R80Mm, db?.R80Mm);
    }

    private static string Quote(string s) => s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
