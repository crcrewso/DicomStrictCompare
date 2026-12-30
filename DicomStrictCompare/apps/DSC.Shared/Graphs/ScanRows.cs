using System.Globalization;
using System.Text.RegularExpressions;
using DSC.Library.Profiles;
using DSC.Library.Results.PTW;
using DSC.Plots;
using DSC.Shared.ViewModels;

namespace DSC.Shared.Graphs;

/// <summary>How a scan-to-dose pair came out.</summary>
public enum ScanOutcome { Passed, Failed, NotCompared }

/// <summary>
/// One row of the Doses vs scans tab: a <see cref="ProfilePairRow"/> of the library's batch, with the labels the tab's
/// table and filters show. <see cref="Row"/> is the row's number in the results CSV, so a row on screen, its plot file
/// and its CSV line share a number.
/// </summary>
public sealed class ScanPairRow
{
    public required int Row { get; init; }
    public required ProfilePairRow Pair { get; init; }
    /// <summary>"Raw Data\X06 OPEN 10X10.mcc scan 3": the file relative to the scans folder, and the scan's number in it.</summary>
    public required string Scan { get; init; }
    public required string Energy { get; init; }
    public required string Field { get; init; }
    public required string Curve { get; init; }
    public required string Depth { get; init; }
    public required string DoseFile { get; init; }
    public required string Plan { get; init; }
    public required string Beam { get; init; }
    /// <summary>The pass rate, "97.31", or blank when not compared.</summary>
    public required string PassRate { get; init; }
    public required string Points { get; init; }
    public required string MaxGamma { get; init; }
    public required ScanOutcome Outcome { get; init; }
    /// <summary>"pass", "fail", or "not compared: " and why.</summary>
    public required string OutcomeText { get; init; }
    /// <summary>"check" when the scan's data disagrees with its header (<see cref="ScanHeaderCheck"/>), "fixed" when a header
    /// fix was applied, "fixed, check" for both, else blank.</summary>
    public string HeaderFlag => (IsHeaderFixed, Pair.HeaderCheck.Agrees) switch
    {
        (true, true) => "fixed",
        (true, false) => "fixed, check",
        (false, false) => "check",
        _ => "",
    };
    public string? HeaderHover => CheckHover.ForScan(Pair.HeaderCheck, Pair.Scan.HeaderFixNote);
    public bool IsHeaderFixed => Pair.Scan.HeaderFix is not null;
    /// <summary>Left out of the table, the counts and the exports; listed only by Show, Ignored (UX26).</summary>
    public bool Ignored { get; init; }
    /// <summary>"outdated" when the scans folder holds a newer measurement of this scan, "copy" for a second copy, else blank
    /// (<see cref="RepeatedScans"/>).</summary>
    public string Repeat { get; init; } = "";
    /// <summary>"measured again 2019-08-11 09:30, 2019/PDDs.mcc scan 3", or null.</summary>
    public string? RepeatSaid { get; init; }
    public string? RepeatHover => CheckHover.ForRepeats(RepeatSaid);
    public IReadOnlyList<RowFlag> Flags => _flags ??= ScanRows.FlagsOf(!Pair.HeaderCheck.Agrees, Repeat.Length > 0);
    private IReadOnlyList<RowFlag>? _flags;
    /// <summary>The pair by region (D54, a preview): "pass", "fail: penumbra +2.60 mm", "not judged", or blank where the
    /// regions leave the pair alone. Beside the outcome, which it doesn't change.</summary>
    public string Regions => _regions ??= DSC.Library.Regions.RegionColumns.Summary(Pair.Result?.Regions(null, out _));
    private string? _regions;
    /// <summary>A depth dose's scan direction: "depth up", "surface down", or blank (UX7).</summary>
    public string Scanned => ScanRows.Scanned(Pair.Scan.Profile);
    /// <summary>The scan's detector, as its header names it (crcrewso, 2026-12-03: "'chamber' columns and filters").</summary>
    public string Chamber => ScanRows.ChamberOf(Pair.Scan.Profile);
    /// <summary>The dose's algorithm, read from its plan label and beam name; <see cref="ScanRows.NoAlgorithm"/> when they name none.</summary>
    public string Algorithm => Pair.Algorithm ?? ScanRows.NoAlgorithm;

    // Numbers to sort by, where the columns show text: as text, "100.00" sorts below "85.71" (crcrewso, 2026-11-30).
    public double? PassRateValue => Pair.Result is { } x && double.IsFinite(x.PassRate) ? x.PassRate : null;
    public int? AnalyzedValue => Pair.Result?.Analyzed;
    public double? MaxGammaValue => Pair.Result?.MaxGammaFound is { } g && double.IsFinite(g) ? g : null;
    public double? DepthValue => double.TryParse(Depth, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? d : null;

    // Energy as the filter lists order it (ScanRows.EnergyKey); the field as its text with every number zero-padded, so
    // 5 x 20 before 10 x 10 before 20 x 5 (crcrewso, 2026-12-02: "field size sorts as if there were leading zeros").
    public double EnergyOrder => ScanRows.EnergyKey(EnergyValue, IsElectron, IsFff);
    public string FieldOrder => ScanRows.NaturalKey(Field);

    // Sort keys for the filter lists.
    internal double EnergyValue { get; init; }
    internal bool IsElectron { get; init; }
    internal bool IsFff { get; init; }
    internal double FieldArea { get; init; }
}

/// <summary>
/// The Doses vs scans tab's work: the library's batch (<see cref="ProfileBatch"/>, the same one
/// <c>DSC.Profiles</c> runs, so the window and the command line give the same rows), its rows labelled and filtered, the
/// figure (<see cref="ProfilePlot"/>) and the export (<see cref="ProfileBatchReport"/>, <see cref="ProfilePlotExport"/>:
/// the files <c>DSC.Profiles</c> writes). Separate from the dose-versus-dose controls since 2026-11-17: a scan comparison
/// has its own doses folder, its own one-dimensional criterion and its own results.
/// </summary>
public static class ScanRows
{
    public const string AnyEnergy = PairCatalog.AnyEnergy;
    public const string AnyField = PairCatalog.AnyFieldSize;

    /// <summary>The text with every number zero-padded (<see cref="NaturalOrder"/>): "5 x 20 cm" before "10 x 10 cm".</summary>
    public static string NaturalKey(string? text) => NaturalOrder.Key(text);
    public const string AnyCurve = "Any curve";
    public const string AllPairs = "All pairs";
    public const string FailingPairs = "Failing";
    public const string NotComparedPairs = "Not compared";
    public const string HeaderDisagrees = "Header disagrees";
    public const string HeaderFixed = "Header fixed";
    /// <summary>The pairs left out with Ignore, listed so one can be brought back.</summary>
    public const string IgnoredOnly = "Ignored";
    /// <summary>The pairs of outdated and copied scans, also when Newest only leaves them out.</summary>
    public const string OutdatedPairs = "Outdated";

    internal static IReadOnlyList<RowFlag> FlagsOf(bool header, bool outdated) => (header, outdated) switch
    {
        (true, true) => new[] { RowFlag.Header, RowFlag.Outdated },
        (true, false) => new[] { RowFlag.Header },
        (false, true) => new[] { RowFlag.Outdated },
        _ => Array.Empty<RowFlag>(),
    };
    /// <summary>The energy a pair's plot is filed under: "6 MV FFF".</summary>
    public static string PlotSubfolder(ProfilePairRow pair) => ExportFolder.Safe(ScanCatalog.EnergyLabel(pair.Scan.Profile.Beam));

    public static IReadOnlyList<ProfileTest> Tests { get; } = new[] { ProfileTest.Gamma, ProfileTest.Strict };
    public static IReadOnlyList<ProfileReference> References { get; } = new[] { ProfileReference.Measured, ProfileReference.Calculated };
    public static IReadOnlyList<string> PlotFormats { get; } = new[] { "png", "svg" };
    public static IReadOnlyList<PlotSelection> PlotSelections { get; } = new[] { PlotSelection.Failing, PlotSelection.All, PlotSelection.None };
    public static IReadOnlyList<string> Shows { get; } = new[] { AllPairs, FailingPairs, NotComparedPairs, HeaderDisagrees, HeaderFixed, OutdatedPairs, IgnoredOnly };

    public const string ConventionNote =
        "How pairs are made: a scan pairs with a dose of the same field (energy, filter, field size and centre, EDW with its "
        + "direction from the header, else the scan's comment or slope, and SSD when the plan has one), the finest grid of each algorithm; the other matches are listed under Unpaired. The water surface comes from the plan, else the scan's SSD, checked against the dose. Depth doses are "
        + "normalized to their maximum, profiles at the central axis. The same comparison as DSC.Profiles.";

    /// <summary>The Settings tab's depth offsets (<see cref="DepthOffsets"/>), which every scans run and re-run takes.</summary>
    public static DepthOffsets Offsets { get; set; } = DepthOffsets.None;

    /// <summary>The criterion as the tab's controls describe it, with the Settings tab's depth offsets; the library's defaults for the rest.</summary>
    public static ProfileComparisonOptions Options(double dosePercent, double distanceMm, ProfileTest test, ProfileReference reference,
        bool local, double thresholdPercent, bool depthShift, double passRatePercent = 100, bool scaleBySession = false) =>
        new(dosePercent, distanceMm, test, reference, thresholdPercent, thresholdPercent, local,
            DepthShift: depthShift ? new DepthShiftSearch() : null, PassRatePercent: passRatePercent, ScaleBySession: scaleBySession,
            DepthOffsets: Offsets.IsNone ? null : Offsets);

    /// <summary>"3 pass every point, 1 fail somewhere", or at a pass rate below 100 "3 pass, 1 fail" (the criterion names the rate).</summary>
    internal static string Outcomes(int passed, int failed, ProfileComparisonOptions options) =>
        options.PassRatePercent < 100 ? $"{passed} pass, {failed} fail" : $"{passed} pass every point, {failed} fail somewhere";

    /// <summary>Why the criterion can't be compared at, or null.</summary>
    public static string? CriterionRefusal(ProfileComparisonOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        try { options.Validate(); }
        catch (ArgumentOutOfRangeException ex) { return $"Invalid criterion: {CriterionProblem(ex)}."; }
        return null;
    }

    /// <summary>Why the inputs can't run, or null: missing folders, a pattern that isn't a regular expression, an invalid criterion.</summary>
    public static string? Refusal(string dosesFolder, string scansFolder, string? planFilter, string? excludeFolders, ProfileComparisonOptions options)
    {
        if (!Directory.Exists(dosesFolder)) return "Choose a doses folder of RT Dose and RT Plan files.";
        if (!Directory.Exists(scansFolder)) return "Choose a scans folder of PTW mcc files.";
        foreach (var (name, pattern) in new[] { ("Plan label filter", planFilter), ("Skip folders", excludeFolders) })
        {
            if (string.IsNullOrWhiteSpace(pattern)) continue;
            try { _ = new Regex(pattern); }
            catch (ArgumentException ex) { return $"{name} isn't a regular expression: {ex.Message}"; }
        }
        return CriterionRefusal(options);
    }

    /// <summary>
    /// "Pass rate % must be above 0 and at most 100": the box's own name, not .NET's "(Parameter 'PassRatePercent')"
    /// (crcrewso, 2026-11-30, on the VW20 note).
    /// </summary>
    internal static string CriterionProblem(ArgumentOutOfRangeException ex)
    {
        string box = ex.ParamName switch
        {
            nameof(ProfileComparisonOptions.DosePercent) => "Dose difference %",
            nameof(ProfileComparisonOptions.DistanceMm) => "DTA mm",
            nameof(ProfileComparisonOptions.ProfileThresholdPercent) or nameof(ProfileComparisonOptions.DepthDoseThresholdPercent) => "Threshold %",
            nameof(ProfileComparisonOptions.PassRatePercent) => "Pass rate limit %",
            { } other => other,
            null => "A value",
        };
        string message = ex.ParamName is { } p ? ex.Message.Replace($" (Parameter '{p}')", "").Trim() : ex.Message.Trim();
        return message.Length == 0 || message == new ArgumentOutOfRangeException().Message ? $"{box} is out of range" : $"{box} {message}";
    }

    /// <summary>
    /// The scans folder's header fixes (<see cref="ScanHeaderFixes.DefaultPath"/>; none when the file isn't there), or
    /// null with a sentence saying why the file can't be used.
    /// </summary>
    public static (ScanHeaderFixes? Fixes, string? Problem) LoadFixes(string scansFolder)
    {
        string path = ScanHeaderFixes.DefaultPath(scansFolder);
        try { return (ScanHeaderFixes.Load(path), null); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        { return (null, $"The header fixes in {path} can't be read: {ex.Message}"); }
    }

    /// <summary>The scans folder's ignored pairs (none when the file isn't there), or null with a sentence saying why the file can't be used.</summary>
    public static (IgnoredPairs? Ignored, string? Problem) LoadIgnored(string scansFolder)
    {
        string path = IgnoredPairs.DefaultPath(scansFolder);
        try { return (IgnoredPairs.Load(path), null); }
        catch (Exception ex) when (ex is InvalidDataException or System.Text.Json.JsonException or IOException or UnauthorizedAccessException)
        { return (null, $"The ignored pairs in {path} can't be read: {ex.Message}"); }
    }

    /// <summary>Adds a pair to the scans folder's ignored pairs, or takes it off, starting from the file as it is now: the other
    /// scans tab, or another window, may have changed it. Null with the reason when it couldn't be saved.</summary>
    public static (IgnoredPairs? Ignored, string? Problem) ChangeIgnored(string scansFolder, IgnoredPair pair, bool ignore)
    {
        var (ignored, problem) = LoadIgnored(scansFolder);
        if (ignored is null) return (null, problem);
        string path = IgnoredPairs.DefaultPath(scansFolder);
        try
        {
            if (ignore) ignored.Add(pair);
            else ignored.Remove(pair);
            ignored.Save(path);
            return (ignored, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { return (null, $"Nothing changed: the ignored pairs couldn't be saved in {path}: {ex.Message}"); }
    }

    /// <summary>The summary's words for ignored pairs: "2 pair(s) ignored, see Unpaired; ".</summary>
    internal static string IgnoredSaid(int ignored) => ignored > 0 ? $"{ignored} pair(s) ignored, see Unpaired; " : "";

    /// <summary>The summary's words for repeats: "12 pair(s) with an outdated scan; " while they are listed, or how many were left out.</summary>
    internal static string OutdatedSaid(int listed, int leftOut) =>
        (leftOut > 0 ? $"{leftOut} pair(s) with an outdated scan left out, see Unpaired; " : "") + (listed > 0 ? $"{listed} pair(s) with an outdated scan; " : "");

    /// <summary>How many scans a run read from one file, paired or not: what "every scan in this file" covers.</summary>
    public static int ScansInFile(ProfileBatchResult result, string file)
    {
        ArgumentNullException.ThrowIfNull(result);
        return Math.Max(1, result.Rows.Select(r => r.Scan).Concat(result.Unmatched.Select(u => u.Scan))
            .Where(s => s.File == file).Select(s => s.Number).Distinct().Count());
    }

    /// <summary>
    /// Carries out the header-fix form's answer: saves the fix (a whole-file fix replaces the scan's own) or removes the
    /// scan's and its file's, in the form's fixes file. Returns the status line to show, or null for Cancel.
    /// </summary>
    public static (string? Said, bool Changed) Answer(ScanHeaderFixes fixes, HeaderFixViewModel form, HeaderFixOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(fixes);
        ArgumentNullException.ThrowIfNull(form);
        string scanName = $"{form.File} scan {form.Number}";
        try
        {
            switch (outcome)
            {
                case HeaderFixOutcome.Save when form.ToFix() is { } fix:
                    if (fix.Scan is null) fixes.Remove(fix.File, form.ScanNumber, form.Suffix);
                    fixes.Set(fix);
                    fixes.Save(form.FixesPath);
                    return ($"Header fix saved for {(fix.Scan is null ? $"every scan in {fix.File}" : scanName)}: {fix.Describe()}, in {form.FixesPath}.", true);
                case HeaderFixOutcome.Save:
                    return ($"The header fix wasn't saved: {form.Problem}", false);
                case HeaderFixOutcome.Remove:
                    // Only what the form is for: the file's fix with "Every scan in this file" ticked, else the scan's own. It
                    // used to clear both, so a scan's mirror removed took the file's energy and field fix with it (FX13).
                    bool removed = form.WholeFile ? fixes.Remove(form.File, null) : fixes.Remove(form.File, form.ScanNumber, form.Suffix);
                    if (!removed)
                        return (form.WholeFile ? $"{form.File} had no fix for every scan." : $"{scanName} had no fix of its own; its file's stays "
                            + "(tick \"Every scan in this file\" to remove that).", false);
                    fixes.Save(form.FixesPath);
                    return (form.WholeFile ? $"Header fix removed for every scan in {form.File}." : $"Header fix removed for {scanName}.", true);
                default:
                    return (null, false);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ($"The header fixes couldn't be saved in {form.FixesPath}: {ex.Message}", false);
        }
    }

    /// <summary>The scans a header fix touches (MP3): its scan, or every scan in its file when the fix, saved or removed, is
    /// for the whole file.</summary>
    public static Func<ScanRef, bool> FixedScans(string scansFolder, HeaderFixViewModel form, HeaderFixOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(form);
        string file = form.File.Replace('\\', '/');
        bool wholeFile = form.WholeFile;
        return s => Path.GetRelativePath(scansFolder, s.File).Replace('\\', '/') == file && (wholeFile || s.Number == form.Number);
    }

    /// <summary>
    /// After a fix, the scans it touched that now pair with nothing, and why, so a scan doesn't leave the table unsaid
    /// (crcrewso, 2026-12-02: "fixing a scan to diagonal removes the curve from the list"): " 1 scan is now under
    /// Unpaired: no dose pairs with it." Empty when none.
    /// </summary>
    public static string UnpairedAfterFix(ProfileBatchResult merged, Func<ScanRef, bool> affected)
    {
        ArgumentNullException.ThrowIfNull(merged);
        ArgumentNullException.ThrowIfNull(affected);
        var gone = merged.Unmatched.Where(u => affected(u.Scan)).ToArray();
        if (gone.Length == 0) return "";
        var reasons = gone.Select(u => u.Reason).Distinct().ToArray();
        return $" {gone.Length} scan{(gone.Length == 1 ? " is" : "s are")} now under Unpaired: {string.Join("; ", reasons.Take(2))}"
            + (reasons.Length > 2 ? "; …" : "") + ".";
    }

    /// <summary>Recalculates the scans a header fix touched, with the run's own inputs and the fixes as saved, and merges them
    /// into the run's result (MP3: crcrewso, 2026-12-01, "when fixing a header, that profile should be recalculated").</summary>
    public static ProfileBatchResult Recalculate(ProfileBatchResult whole, string doses, string scans, string? planFilter, string? exclude,
        ProfileComparisonOptions options, Func<ScanRef, bool> affected, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(whole);
        var (fixes, problem) = LoadFixes(scans);
        if (fixes is null) throw new InvalidOperationException(problem);
        var part = ProfileBatch.Run(scans, doses, new ProfileBatchOptions(options, planFilter, exclude, HeaderFixes: fixes, OnlyScans: affected),
            null, token);
        ReleaseGrids();
        return ProfileBatch.Merge(whole, part, affected);
    }

    /// <summary>The batch's rows, numbered from 1 as the results CSV numbers them; or <paramref name="leftOut"/>, its ignored or
    /// its outdated pairs, numbered among themselves.</summary>
    public static IReadOnlyList<ScanPairRow> Build(ProfileBatchResult result, string scansFolder, IReadOnlyList<ProfilePairRow>? leftOut = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        bool ignored = leftOut is not null && ReferenceEquals(leftOut, result.Ignored);
        var ci = CultureInfo.InvariantCulture;
        return (leftOut is not null ? leftOut.Select((pair, i) => (Row: i + 1, Pair: pair)) : ProfilePlotExport.Numbered(result)).Select(n =>
        {
            var (row, pair) = n;
            var profile = pair.Scan.Profile;
            var beam = profile.Beam;
            var setup = ScanDoseMatching.FromScan(profile).Setup;
            var x = pair.Result;
            var repeat = result.RepeatOf(pair.Scan);
            var outcome = x is null ? ScanOutcome.NotCompared : ProfileBatchReport.IsFailing(x) ? ScanOutcome.Failed : ScanOutcome.Passed;
            double cross = beam.FieldCrossplane?.Millimetres ?? setup?.CrossplaneMm ?? 0;
            double inplane = beam.FieldInplane?.Millimetres ?? setup?.InplaneMm ?? 0;
            return new ScanPairRow
            {
                Row = row,
                Pair = pair,
                Ignored = ignored,
                Repeat = repeat?.Word ?? "",
                RepeatSaid = repeat?.Say(pair.Scan, scansFolder),
                Scan = $"{Path.GetRelativePath(scansFolder, pair.Scan.File)} scan {pair.Scan.Number}",
                Energy = ScanCatalog.EnergyLabel(beam),
                Field = setup is not null ? ScanCatalog.FieldLabel(setup) : cross > 0 ? ScanCatalog.FieldSizeLabel(cross, inplane) : PairCatalog.Unknown,
                Curve = CurveName(profile.Scan.CurveType),
                Depth = profile.Scan.CurveType == CurveType.Pdd ? "" : profile.Scan.Depth is { } d ? d.Millimetres.ToString("0.#", ci) : "",
                DoseFile = Path.GetFileName(pair.Dose.Dose.SourcePath),
                Plan = pair.Dose.Plan?.RTPlanLabel ?? "",
                Beam = pair.Dose.Beam?.BeamName ?? "",
                PassRate = x is not null && double.IsFinite(x.PassRate) ? x.PassRate.ToString("0.00", ci) : "",
                Points = x is null ? "" : $"{x.Passed.ToString(ci)} / {x.Analyzed.ToString(ci)}",
                MaxGamma = x is not null && x.MaxGammaFound is { } g && double.IsFinite(g) ? g.ToString("0.00", ci) : "",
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

    /// <summary>"Depth dose", "Crossplane", "Inplane", or the curve type's own name.</summary>
    public static string CurveName(CurveType type) => type switch
    {
        CurveType.Pdd => "Depth dose",
        CurveType.Crossplane => "Crossplane",
        CurveType.Inplane => "Inplane",
        CurveType.PositiveDiagonal or CurveType.NegativeDiagonal => "Diagonal",
        _ => type.ToString()
    };

    /// <summary>The scans no dose paired with and the files that couldn't be read, one line each.</summary>
    public static IReadOnlyList<string> Unpaired(ProfileBatchResult result, string scansFolder)
    {
        ArgumentNullException.ThrowIfNull(result);
        var lines = result.Ignored
            .Select(r => $"{Path.GetRelativePath(scansFolder, r.Scan.File)} scan {r.Scan.Number}, {ProfilePlot.Describe(r.Scan.Profile.Scan)}, "
                + $"with {Path.GetFileName(r.Dose.Dose.SourcePath)}: {IgnoredPairs.Said(r.Result)}").ToList();
        lines.AddRange(result.Outdated.Select(r => $"{Path.GetRelativePath(scansFolder, r.Scan.File)} scan {r.Scan.Number}, {ProfilePlot.Describe(r.Scan.Profile.Scan)}, "
            + $"with {Path.GetFileName(r.Dose.Dose.SourcePath)}: left out: {result.RepeatOf(r.Scan)?.Word}, {result.RepeatOf(r.Scan)?.Say(r.Scan, scansFolder)}"));
        lines.AddRange(result.Unmatched
            .Select(u => $"{Path.GetRelativePath(scansFolder, u.Scan.File)} scan {u.Scan.Number}, {ProfilePlot.Describe(u.Scan.Profile.Scan)}: {u.Reason}"
                + (u.HeaderCheck.Summary is { } check ? "; check the header: " + check : "")));
        lines.AddRange(result.UnusedFixes.Select(u => UnusedFix(u)));
        lines.AddRange(result.UnreadableScans.Select(u => $"{u.Path}: unreadable scan: {u.Reason}"));
        lines.AddRange(result.UnreadableDoses.Select(u => $"{u.Path}: unreadable dose: {u.Reason}"));
        lines.AddRange(result.PassedOver.Select(u =>
            $"{Path.GetRelativePath(scansFolder, u.Scan.File)} scan {u.Scan.Number}, {ProfilePlot.Describe(u.Scan.Profile.Scan)}: dose not used: {Path.GetFileName(u.DosePath)}: {u.Reason}"));
        lines.AddRange(result.SkippedDoses.Select(u => $"{u.Path}: skipped dose: {u.Reason}"));
        return lines;
    }

    /// <summary>A header fix that named no scan, as Unpaired lists it.</summary>
    internal static string UnusedFix((string Fix, string Reason) u) => $"{u.Fix}: header fix not used: {u.Reason}";

    /// <summary>The summary's words for header fixes: "153 scan(s) with a fixed header; 2 header fix(es) not used, see Unpaired; ".</summary>
    internal static string FixesSaid(int scans, int unused) =>
        (scans > 0 ? $"{scans} scan(s) with a fixed header; " : "")
        + (unused > 0 ? $"{unused} header fix(es) not used, see Unpaired; " : "");

    /// <summary>A depth dose's scan direction in words (UX7: crcrewso, 2026-12-01, "flag if a pdd was scanned surface down vs
    /// depth up"); blank for a profile or a file that doesn't say.</summary>
    public static string Scanned(Profile profile) => profile.Conditions.Acquisition.DepthDirection switch
    {
        DepthScanDirection.DepthUp => "depth up",
        DepthScanDirection.SurfaceDown => "surface down",
        _ => ""
    };

    /// <summary>
    /// The detector a scan was measured with: its header's name ("PTW 60012 Diode E"), else its kind in words ("thimble
    /// chamber"), else "unknown". Diodes and arrays too: "chamber" is the tank users' word for the detector.
    /// </summary>
    public static string ChamberOf(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.Conditions.Detector.Label ?? NoChamber;
    }

    /// <summary>The Chamber filter's entry for scans whose header names no detector.</summary>
    public const string NoChamber = "unknown";

    /// <summary>The chambers, by name, unknown last.</summary>
    public static IReadOnlyList<string> Chambers(IEnumerable<string> chambers) =>
        chambers.Distinct().OrderBy(c => c == NoChamber).ThenBy(NaturalOrder.Key, StringComparer.OrdinalIgnoreCase).ToArray();

    public static IReadOnlyList<string> Chambers(IEnumerable<ScanPairRow> rows) => Chambers(rows.Select(r => r.Chamber));

    /// <summary>The figure's text when no pair is drawn: before a run, after one that paired nothing, or for a row not compared.</summary>
    public static string EmptyFigure(bool hasResult, bool hasRows) =>
        !hasResult ? "Run, then choose a pair" : !hasRows ? "No pairs: see Unpaired" : "No comparison for this row";

    /// <summary>The Algorithm filter's entry for doses whose names give no algorithm.</summary>
    public const string NoAlgorithm = "unknown";

    /// <summary>The algorithms the rows' doses are from, in order (MP2).</summary>
    public static IReadOnlyList<string> Algorithms(IEnumerable<ScanPairRow> rows) =>
        rows.Select(r => r.Algorithm).Distinct().OrderBy(a => a == NoAlgorithm).ThenBy(a => a, StringComparer.OrdinalIgnoreCase).ToArray();

    public static IReadOnlyList<string> Energies(IEnumerable<ScanPairRow> rows) =>
        new[] { AnyEnergy }.Concat(rows.OrderBy(r => r.EnergyOrder).Select(r => r.Energy).Distinct()).ToArray();

    /// <summary>
    /// An energy's place in a list or a sorted column (crcrewso, 2026-11-30: "as if they have leading zeros, and MV FFF
    /// follows MV"): by the number, then MV, MV FFF, MeV, so 6 MV, 6 MV FFF, 6 MeV, 9 MeV, 10 MV. Unknown sorts last.
    /// </summary>
    public static double EnergyKey(double energy, bool electron, bool fff) =>
        Math.Min(energy, 1e6) * 100 + (electron ? 10 : 0) + (fff ? 1 : 0);

    public static IReadOnlyList<string> Fields(IEnumerable<ScanPairRow> rows) =>
        new[] { AnyField }.Concat(rows.OrderBy(r => r.FieldArea).ThenBy(r => r.Field, StringComparer.Ordinal)
            .Select(r => r.Field).Distinct()).ToArray();

    public static IReadOnlyList<string> Curves(IEnumerable<ScanPairRow> rows) =>
        new[] { AnyCurve }.Concat(InCurveOrder(rows.Select(r => r.Curve))).ToArray();

    /// <summary>Depth dose, inplane, crossplane, then any other curve by name (crcrewso, 2026-11-30).</summary>
    public static IEnumerable<string> InCurveOrder(IEnumerable<string> curves) =>
        curves.Distinct().OrderBy(c => Array.IndexOf(CurveRank, c) is var i and >= 0 ? i : CurveRank.Length).ThenBy(c => c, StringComparer.Ordinal);

    private static readonly string[] CurveRank = { "Depth dose", "Inplane", "Crossplane" };

    /// <summary>The rows the filters keep; null or an "any" choice keeps everything on that axis, and a blank search every row.</summary>
    public static IReadOnlyList<ScanPairRow> Filter(IEnumerable<ScanPairRow> rows, string? energy, string? field, string? curve, string? show,
        string? find = null) =>
        Filter(rows, energy is null or AnyEnergy ? null : new HashSet<string> { energy }, field is null or AnyField ? null : new HashSet<string> { field },
            curve, show, find);

    /// <summary>The rows the filters keep, with several energies and field sizes allowed at once; a null set keeps every one.</summary>
    public static IReadOnlyList<ScanPairRow> Filter(IEnumerable<ScanPairRow> rows, IReadOnlySet<string>? energies, IReadOnlySet<string>? fields,
        string? curve, string? show, string? find, IReadOnlySet<string>? algorithms = null, IReadOnlySet<string>? chambers = null)
    {
        var words = Words(find);
        return rows.Where(r => (energies is null || energies.Contains(r.Energy))
                     && (algorithms is null || algorithms.Contains(r.Algorithm))
                     && (chambers is null || chambers.Contains(r.Chamber))
                     && (fields is null || fields.Contains(r.Field))
                     && (curve is null or AnyCurve || r.Curve == curve)
                     && (words.Length == 0 || Matches(r, words))
                     && show switch
                     {
                         FailingPairs => r.Outcome == ScanOutcome.Failed,
                         NotComparedPairs => r.Outcome == ScanOutcome.NotCompared,
                         HeaderDisagrees => !r.Pair.HeaderCheck.Agrees,
                         HeaderFixed => r.IsHeaderFixed,
                         OutdatedPairs => r.Repeat.Length > 0,
                         _ => true
                     }).ToArray();
    }

    /// <summary>
    /// The search box's words, each lower-cased with its spaces gone, so "10FFF 6x6" is two words and "6 x 6" one.
    /// A word in quotes keeps its spaces out too: "6 x 6" (quoted) is the word 6x6.
    /// </summary>
    public static string[] Words(string? find)
    {
        if (string.IsNullOrWhiteSpace(find)) return Array.Empty<string>();
        var words = new List<string>();
        foreach (Match m in Regex.Matches(find, "\"([^\"]*)\"|(\\S+)"))
        {
            string w = Squash(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
            if (w.Length > 0) words.Add(w);
        }
        return words.ToArray();
    }

    /// <summary>
    /// Whether a row contains every word somewhere in what it shows or names: the scan's file and folder, energy, field,
    /// curve, depth, dose file, plan, beam and outcome, compared lower-case with spaces removed. So "10FFF 6x6" keeps
    /// the 10FFF folder's 6X6 files, and "10mvfff 6x6cm" the same rows by their energy and field columns.
    /// </summary>
    public static bool Matches(ScanPairRow row, IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(row);
        string text = Squash(string.Join("|", row.Scan, row.Energy, row.Field, row.Curve, row.Depth + "mm", row.DoseFile, row.Plan, row.Beam,
            row.OutcomeText, row.HeaderFlag, row.Algorithm, row.Chamber));
        return words.All(w => Contains(text, w));
    }

    /// <summary>Whether text holds the word where no digit runs on from it, so 6x6 isn't found in 16x16 nor 50 in 150.</summary>
    internal static bool Contains(string text, string word)
    {
        for (int at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
        {
            int end = at + word.Length;
            bool before = at == 0 || !char.IsDigit(word[0]) || !char.IsDigit(text[at - 1]);
            bool after = end == text.Length || !char.IsDigit(word[^1]) || !char.IsDigit(text[end]);
            if (before && after) return true;
        }
        return false;
    }

    /// <summary>
    /// Lower-cased with spaces removed, except a space between two digits, which becomes a separator: "6 x 6 cm" is 6x6cm
    /// but "260616 14'16'17" stays two numbers (260616|14'16'17), so whole-number matching still finds 14'16'17.
    /// </summary>
    internal static string Squash(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (!char.IsWhiteSpace(s[i])) { sb.Append(char.ToLowerInvariant(s[i])); continue; }
            int next = i;
            while (next < s.Length && char.IsWhiteSpace(s[next])) next++;
            if (sb.Length > 0 && char.IsDigit(sb[^1]) && next < s.Length && char.IsDigit(s[next])) sb.Append('|');
            i = next - 1;
        }
        return sb.ToString();
    }

    /// <summary>The run in a line: pairs, how they came out, what didn't pair, how long it took.</summary>
    public static string Summary(ProfileBatchResult result, IReadOnlyList<ScanPairRow> rows, ProfileComparisonOptions options,
        ProfilePlotLabels? sides = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        int passed = rows.Count(r => r.Outcome == ScanOutcome.Passed), failed = rows.Count(r => r.Outcome == ScanOutcome.Failed);
        int none = rows.Count - passed - failed;
        int flagged = rows.Count(r => !r.Pair.HeaderCheck.Agrees);
        return $"{ProfilePlot.Criterion(options, sides)}: {rows.Count} pair(s) of {result.Scans} scan(s) in {result.ScanFiles} file(s) with {result.Doses} dose(s); "
             + $"{Outcomes(passed, failed, options)}, {none} not compared; {result.Unmatched.Count} scan(s) unpaired; "
             + (flagged > 0 ? $"{flagged} pair(s) whose scan disagrees with its header; " : "")
             + IgnoredSaid(result.Ignored.Count)
             + OutdatedSaid(rows.Count(r => r.Repeat.Length > 0), result.Outdated.Count)
             + FixesSaid(result.FixedScans, result.UnusedFixes.Count)
             + $"{result.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s";
    }

    /// <summary>What a selected row says beyond its columns: the verdict, where the phantom was put, the pairing's notes.</summary>
    public static string Details(ScanPairRow row, ProfilePlotLabels? sides = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        var pair = row.Pair;
        var parts = new List<string> { $"Row {row.Row}: {row.Scan} against {row.DoseFile} ({row.Plan} / {row.Beam})" };
        if (pair.HeaderCheck.Summary is { } check) parts.Add("CHECK THE SCAN'S HEADER: " + check);
        if (row.RepeatSaid is { } again) parts.Add($"{row.Repeat.ToUpperInvariant()} SCAN: " + again);
        if (row.Scanned.Length > 0) parts.Add("scanned " + row.Scanned + (row.Scanned == "surface down" ? ", not the usual depth up" : ""));
        if (pair.Result is { } x) parts.Add(ProfilePlot.Verdict(x, sides));
        if (pair.Frame is { } frame) parts.Add(frame.Describe());
        parts.AddRange(pair.PairingNotes);
        if (pair.Result is { } r) parts.AddRange(r.Notes);
        if (DSC.Library.Regions.RegionColumns.Notes(pair.Result?.Regions(null, out _)) is { } regions) parts.Add(regions);
        if (pair.Failure is { } f) parts.Add("not compared: " + f);
        return string.Join("; ", parts);
    }

    /// <summary>The figure's labels for a row.</summary>
    public static ProfilePlotLabels Labels(ScanPairRow row, string scansFolder, ProfilePlotLabels? sides = null) =>
        ProfilePlotExport.LabelsFor(row.Pair, scansFolder).With(sides);

    /// <summary>The file a row's plot is saved under: its row number, then the pair's name, as <c>DSC.Profiles --plots</c> names it.</summary>
    public static string PlotFileName(ScanPairRow row, string format) => ProfilePlotExport.FileName(row.Row, row.Pair, format);

    /// <summary>
    /// "4 rows chosen (17, 18, 19, 20), 2 drawn together: " for several chosen rows, counting those not compared, which
    /// aren't drawn (RL28 at ecc2061).
    /// </summary>
    public static string Chosen(IReadOnlyList<ScanPairRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        int drawn = rows.Count(r => r.Pair.Result is not null);
        return $"{rows.Count} rows chosen ({string.Join(", ", rows.Select(r => r.Row))}), {drawn} drawn together; ";
    }

    /// <summary>One row's plot name, or for several drawn together the first's with "+N" after its number: "0002+4 X06 ...".</summary>
    public static string PlotFileName(IReadOnlyList<ScanPairRow> rows, string format)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0) throw new ArgumentException("no rows", nameof(rows));
        string first = PlotFileName(rows[0], format);
        if (rows.Count == 1) return first;
        int space = first.IndexOf(' ');
        return first[..space] + "+" + (rows.Count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + first[space..];
    }

    /// <summary>
    /// Writes what <c>DSC.Profiles</c> writes for this run into a new folder named <paramref name="stem"/>: the results, unpaired
    /// and settings files, and the chosen plots in <c>plots/&lt;energy&gt;/</c>, named in the results' plot column. Returns a line
    /// saying what was written.
    /// </summary>
    public static string Export(string parent, string stem, string scansFolder, string dosesFolder, ProfileComparisonOptions options, string? planFilter,
        string? excludeFolders, ProfileBatchResult result, PlotSelection plots, string format, Action<string>? say = null, CancellationToken cancellationToken = default,
        string scansAlias = ProfileBatchReport.DefaultScansAlias, string dosesAlias = ProfileBatchReport.DefaultDosesAlias, string? log = null)
    {
        string folder = ExportFolder.New(parent, stem);
        IReadOnlyDictionary<int, string> plotFiles = new Dictionary<int, string>();
        IReadOnlyList<string> Files(bool plotsToCome) => ProfileBatchReport.Write(folder, stem, scansFolder, dosesFolder, options, NullIfBlank(planFilter),
            NullIfBlank(excludeFolders), result, curves: false, plotFiles, tool: "DicomStrictCompare", scansAlias: scansAlias, dosesAlias: dosesAlias, plotsToCome: plotsToCome);
        var written = Files(plots != PlotSelection.None).Concat(ExportFolder.WriteLog(folder, stem, log)).ToArray();
        string? problem = plots == PlotSelection.None ? null : PlotsLast.Run(
            () => plotFiles = ProfilePlotExport.Write(folder, stem, scansFolder, result, plots, format, say: say, cancellationToken: cancellationToken,
                plotFolder: "plots", subfolder: PlotSubfolder, sides: ProfilePlotLabels.Sides(scansAlias, dosesAlias)),
            () => Files(false));
        return $"Wrote {string.Join(", ", written.Select(Path.GetFileName))}" + (plotFiles.Count > 0 ? $" and {plotFiles.Count} plot(s)" : "") + $" in {folder}"
            + (problem is null ? "" : "; " + problem);
    }

    public static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>
    /// Hands the batch's freed dose grids back to the system. A batch reads every paired dose once, some in parallel, and
    /// the rows keep none of them; but without memory pressure the runtime keeps the freed heap, which the window then
    /// holds for as long as it is open (measured 2026-11-17: 10 GB after the TrueBeamA folders' 2,537 pairs). Once per run.
    /// </summary>
    public static void ReleaseGrids() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
}
