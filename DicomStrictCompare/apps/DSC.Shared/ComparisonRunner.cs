using System.Collections.Concurrent;
using System.Diagnostics;
using DSC.Library;
using DSC.Library.Checks;
using DSC.Library.Comparing;
using DSC.Library.Gamma;
using DSC.Library.Matching;
using DSC.Library.Results.DICOM;

namespace DSC.Shared;

/// <summary>
/// One comparison criterion as a user states it: percentages and millimetres, not fractions.
/// <see cref="ToDta"/> converts to the library's <see cref="Dta"/>, whose constructor takes fractions.
/// <para>
/// <see cref="Gamma"/> selects the gamma index (<see cref="DSC.Library.Gamma.GammaShell"/>, the pymedphys
/// port) in place of the strict engine: the same four numbers read as dose criterion, distance
/// criterion, lower dose cutoff, and global or local normalization (crcrewso, 2026-11-09: "wire it in").
/// </para>
/// </summary>
/// <para>
/// <see cref="AppliesTo"/> limits the criterion to photon or electron beams, by the source plan's RadiationType
/// (crcrewso, 2026-11-15). A pair with no source plan is compared only by <c>Both</c> criteria.
/// </para>
public sealed record DtaSpec(double DoseDifferencePercent, double DistanceMm, double ThresholdPercent, bool Global, bool Gamma = false,
    BeamsCompared AppliesTo = BeamsCompared.Both)
{
    public Dta ToDta() => new(useMM: true,
        threshold: ThresholdPercent / 100.0,
        tolerance: DoseDifferencePercent / 100.0,
        distance: DistanceMm,
        relative: Global,
        gamma: Gamma);

    /// <summary>
    /// The gamma parameters for this criterion. Max gamma 1.1 and stop-once-passed, because the row
    /// reports pass or fail: both leave every pass/fail decision as it is and spare the long search
    /// for points that fail badly. The full gamma, uncapped, is a call to <c>GammaShell</c> directly.
    /// </summary>
    public GammaOptions ToGammaOptions() => new(
        DoseDifferencePercent: DoseDifferencePercent,
        DistanceToAgreementMm: DistanceMm,
        LowDoseThresholdPercent: ThresholdPercent,
        LocalGamma: !Global,
        MaxGamma: 1.1,
        SkipOncePassed: true);

    /// <summary>The library's criterion: <see cref="BatchComparer.CompareMany"/> runs a list of these on each pair once loaded.</summary>
    public Criterion ToCriterion() => Gamma
        ? Criterion.ForGamma(ToGammaOptions(), AppliesTo)
        : new Criterion(ToDta(), Global, null, AppliesTo);

    public string Label =>
        CriterionText.Format(Gamma, DoseDifferencePercent, DistanceMm, ThresholdPercent, Global)
        + (AppliesTo == BeamsCompared.Both ? "" : $" ({AppliesTo.ToString().ToLowerInvariant()}s)");

    /// <summary>The test, as the export's Test column says it: <c>strict</c> (TG-218's composite test) or <c>gamma</c>.</summary>
    public string Test => Gamma ? "gamma" : "strict";

    /// <summary>
    /// The windows' starting criteria (crcrewso, 2026-11-18): 0.1%/0 mm, for photon beams only since 2026-12-24; 3%/2 mm
    /// local, for electron beams only since then; and 3%/2 mm global gamma for both.
    /// </summary>
    public static IReadOnlyList<DtaSpec> Defaults { get; } = new[]
    {
        new DtaSpec(0.1, 0.0, 10.0, Global: true, AppliesTo: BeamsCompared.Photon),
        new DtaSpec(3.0, 2.0, 10.0, Global: false, AppliesTo: BeamsCompared.Electron),
        new DtaSpec(3.0, 2.0, 10.0, Global: true, Gamma: true),
    };

    /// <summary>The gamma criterion a window adds on <c>--gamma</c>: 3%/3 mm/10%, global.</summary>
    public static DtaSpec DefaultGamma { get; } = new(3.0, 3.0, 10.0, Global: true, Gamma: true);

    public override string ToString() => Label;
}

/// <summary>What a run needs. Immutable once built so a result can say exactly what it answered.</summary>
public sealed record ComparisonRequest(
    string ReferenceFolder,
    string EvaluatedFolder,
    string ReferenceAlias,
    string EvaluatedAlias,
    IReadOnlyList<DtaSpec> Dtas,
    DoseMatchStrategy Strategy = DoseMatchStrategy.PlanUidAndBeamName,
    int? DegreeOfParallelism = null,
    MaximumKind Maximum = MaximumKind.GlobalMax,
    ComparerSettings? Comparer = null,
    bool PartialTargetReads = false,
    BatchComparer.ReadQueue? Queue = null,
    string? ReferenceAlgorithm = null,
    string? EvaluatedAlgorithm = null,
    AlgorithmTokens? Algorithms = null,
    bool SkipIdenticalPairs = true,
    BeamMatchSettings? BeamMatch = null,
    NameAliases? MachineNames = null,
    NameAliases? EnergyNames = null);

/// <summary>A result as a grid row: one matched pair under one criterion, flattened for display and CSV.</summary>
public sealed record ResultRow(
    string Key,
    string SourceFile,
    string TargetFile,
    DtaSpec Criterion,
    long TotalVoxels,
    long Compared,
    long Failed,
    double? PercentFailed,
    double? ReferenceMonitorUnits,
    double? EvaluatedMonitorUnits,
    double ElapsedSeconds,
    string? Failure,
    double? MaxGamma = null,
    string? MaximumUsed = null,
    double? MaximumDose = null,
    string EdgeCheck = "",
    int Candidates = 1,
    HeaderCheckResult? Checks = null,
    bool Identical = false,
    string? SourcePath = null,
    string? TargetPath = null,
    ReferenceMaximum? Maximum = null,
    string? ReferencePlan = null,
    string? EvaluatedPlan = null,
    double DoseScale = 1)
{
    /// <summary>Passed points as a percentage of evaluated points (the Pass % column); null when nothing was evaluated.</summary>
    public double? PassRatePercent => PercentFailed is { } p ? 100 - p : null;

    /// <summary>What the Checks column says first for a pair whose grids were byte identical.</summary>
    public const string IdenticalText = "identical, byte for byte";

    /// <summary>The pair's grids compared (part of <see cref="Checks"/>); null when not known.</summary>
    public GridMismatch? Grid => Checks?.Grid;

    /// <summary>How the two grids differ, in words; empty when not known.</summary>
    public string GridText => Grid?.Description ?? "";

    /// <summary>A spacing ratio of <see cref="GridMismatch.SignificantRatio"/> or more.</summary>
    public bool GridFlagged => Grid?.Significant == true;

    /// <summary>
    /// The header checks in words: "agree", or the findings, flags first; led by "identical, byte for byte" when the
    /// grids were (<see cref="Identical"/>); empty when not known.
    /// </summary>
    public string ChecksText => !Identical ? Checks?.Summary ?? ""
        : Checks is { Findings.Count: > 0 } c ? IdenticalText + "; " + c.Summary : IdenticalText;

    /// <summary>What the two folders are called, for hover text.</summary>
    public string ReferenceName { get; init; } = "";
    public string EvaluatedName { get; init; } = "";

    /// <summary>The Checks and Edge check cells' hover text; null when there is nothing to explain.</summary>
    public string? ChecksHover => CheckHover.ForRow(Checks, ReferenceName, EvaluatedName, Identical);
    public string? EdgeCheckHover => CheckHover.ForEdges(EdgeCheck);

    /// <summary>A header check flagged this pair: the row is highlighted.</summary>
    public bool Flagged => Checks?.Flagged == true;
    /// <summary>What kinds of flag, for the row's colours.</summary>
    public IReadOnlyList<RowFlag> Flags => _flags ??= RowFlag.Of(Checks);
    private IReadOnlyList<RowFlag>? _flags;

    /// <summary>
    /// The Checks column: the per-field findings, and the plan-level ones (grid, heterogeneity correction) only by name,
    /// "plan: grid", since the session's plan list says them once per plan pair (crcrewso, 2026-11-30, D46). A flag is
    /// marked with ⚠ where it is, so it doesn't rest on colour alone. <see cref="ChecksText"/> keeps everything, for the CSV.
    /// </summary>
    public string ChecksDisplay
    {
        get
        {
            if (Checks is null) return Identical ? IdenticalText : "";
            var perField = Checks.Findings.Where(f => !f.IsPlanLevel).ToList();
            var plan = Checks.Findings.Where(f => f.IsPlanLevel).ToList();
            var parts = new List<string>();
            if (Identical) parts.Add(IdenticalText);
            parts.AddRange(perField.Select(f => f.Text));
            if (plan.Count > 0)
                parts.Add("plan: " + (plan.Any(f => f.Level == CheckLevel.Flag) ? "\u26A0 " : "") + string.Join(", ", plan.Select(f => f.Check).Distinct()));
            string text = parts.Count == 0 ? "agree" : string.Join("; ", parts);
            return perField.Any(f => f.Level == CheckLevel.Flag) ? "\u26A0 " + text : text;
        }
    }

    public bool Succeeded => Failure is null;

    /// <summary>"worst of N" when the key was ambiguous and this is the worst of its N pairings; empty otherwise.</summary>
    public string WorstOf => Candidates > 1 ? $"worst of {Candidates}" : "";

    /// <summary>For a gamma row, the pass rate the way gamma users quote it; null for a DTA row.</summary>
    public double? GammaPassRate => Criterion.Gamma && Compared > 0 ? 100.0 * (Compared - Failed) / Compared : null;

    /// <param name="keyText">The Key column's text when the match key is no name (beam parameters); else the key.</param>
    internal static ResultRow From(ComparisonOutcome o, DtaSpec spec, HeaderCheckResult? checks = null,
        string? sourcePlan = null, string? targetPlan = null, string? keyText = null) => new(
        keyText ?? o.Key.ToString(),
        Path.GetFileName(o.SourcePath),
        Path.GetFileName(o.TargetPath),
        spec,
        o.Comparison?.TotalCount ?? 0,
        o.Comparison?.TotalCompared ?? 0,
        o.Comparison?.TotalFailed ?? 0,
        o.PercentFailed,
        o.ReferenceMonitorUnits,
        o.EvaluatedMonitorUnits,
        o.Elapsed.TotalSeconds,
        o.Failure,
        o.Gamma is { Analyzed: > 0 } g ? g.MaxGammaFound : null,
        o.Maximum?.Note,
        o.Maximum?.Dose,
        o.EdgeCheck,
        o.Candidates,
        checks,
        o.Identical,
        o.SourcePath,
        o.TargetPath,
        o.Maximum,
        sourcePlan,
        targetPlan,
        o.DoseScale);
}

/// <summary>The doses left out before pairing because every criterion applies to <paramref name="Only"/> (DC4).</summary>
public sealed record ModalityLeftOut(BeamsCompared Only, int Reference, int Evaluated)
{
    public int Total => Reference + Evaluated;
    private string Other => Only == BeamsCompared.Photon ? "electron" : "photon";
    public override string ToString() =>
        $"{Total} {Other} dose(s) left out ({Reference} reference, {Evaluated} evaluated): every criterion applies to {Only.ToString().ToLowerInvariant()} beams only";
}

/// <summary>What a run would do (<see cref="ComparisonRunner.Preview"/>): its pairs, and its rows per criterion.</summary>
public sealed record MatchPreview(ComparisonRequest Request, DoseMatchResult Match, IReadOnlyList<int> RowsPerCriterion, int FlaggedPairs, TimeSpan Elapsed,
    ModalityLeftOut? LeftOutByModality = null)
{
    /// <summary>The rows a run would give: a pair under each criterion that applies to its beam.</summary>
    public int Rows => RowsPerCriterion.Sum();

    public IEnumerable<UnmatchedDose> Unmatched => Match.UnmatchedReference.Concat(Match.UnmatchedEvaluated);

    public string Summary =>
        $"Matched, not compared: {Match.Pairs.Count} pair(s) by {ViewModels.MatchModes.Label(Match.Strategy)} would give {Rows} result row(s) at {Request.Dtas.Count} criteria"
        + (Request.Dtas.Count > 1 ? $" ({string.Join(", ", Request.Dtas.Select((d, i) => $"{d.Label}: {RowsPerCriterion[i]}"))})" : "")
        + $"; {Match.UnmatchedReference.Count} reference and {Match.UnmatchedEvaluated.Count} evaluated doses unpaired"
        // Up to: a pair that turns out byte identical isn't flagged, and only a run reads the grids to know.
        + (FlaggedPairs > 0 ? $"; up to {FlaggedPairs} pair(s) flagged by header checks" : "")
        + (LeftOutByModality is { Total: > 0 } l ? $"; {l}" : "")
        + $"; {Elapsed.TotalSeconds:0.0} s";
}

/// <summary>Everything a run produced, retained (backlog D15) rather than rendered and thrown away.</summary>
public sealed class ComparisonSession
{
    public required ComparisonRequest Request { get; init; }
    public required RTFolderContents Source { get; init; }
    public required RTFolderContents Target { get; init; }
    public required DoseMatchResult Match { get; init; }
    public required IReadOnlyList<ComparisonOutcome> Outcomes { get; init; }
    public required IReadOnlyList<ResultRow> Rows { get; init; }
    public required TimeSpan Elapsed { get; init; }
    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Doses left out before pairing because every criterion applies to one modality (DC4); null when none was.</summary>
    public ModalityLeftOut? LeftOutByModality { get; init; }

    /// <summary>Why some gamma ran on the processor though the graphics-card engine was chosen; null when none did.</summary>
    public string? GammaNote { get; init; }

    public IEnumerable<UnmatchedDose> Unmatched => Match.UnmatchedReference.Concat(Match.UnmatchedEvaluated);

    public string Summary =>
        $"{Match.Pairs.Count} pair(s) by {ViewModels.MatchModes.Label(Match.Strategy)}, {Request.Dtas.Count} criteria, "
        + $"{Rows.Count(r => r.Succeeded)} of {Rows.Count} comparisons succeeded in {Elapsed.TotalSeconds:0.0} s; "
        + (GammaNote is { } note ? note + "; " : "")
        + $"{Match.UnmatchedReference.Count} reference and {Match.UnmatchedEvaluated.Count} evaluated doses unpaired"
        + (IdenticalPairs > 0 ? $"; {IdenticalPairs} pair(s) identical, byte for byte" : "")
        + (FlaggedPairs > 0 ? $"; {FlaggedPairs} pair(s) flagged by header checks ({FlaggedBreakdown})" : "")
        + (PlanFindings.Count > 0 ? $"; {PlanFindings.Count} plan pair(s) differ at plan level (Plans tab)" : "")
        + (LeftOutByModality is { Total: > 0 } l ? $"; {l}" : "");

    /// <summary>
    /// One line per plan pair whose plan-level checks found something (crcrewso, 2026-11-30, D46): each difference once,
    /// with how many of the plan pair's field pairs show it and how many of those were byte identical. Flags first.
    /// "OpenField06xAAA vs OpenField06xAAA: ⚠ grid 1 x 1 x 1 mm vs 2.5 x 2.5 x 3 mm (18 of 18 pairs)".
    /// </summary>
    public IReadOnlyList<PlanFindingLine> PlanFindings => PlanFindingsOf(OnePerPair);

    /// <summary><see cref="PlanFindings"/> for any rows, one per field pair.</summary>
    public static IReadOnlyList<PlanFindingLine> PlanFindingsOf(IEnumerable<ResultRow> onePerPair) => onePerPair.Where(r => r.Checks is not null)
        .GroupBy(r => (Source: r.ReferencePlan ?? "plan unknown", Target: r.EvaluatedPlan ?? "plan unknown"))
        .Select(g =>
        {
            int pairs = g.Count();
            var found = g.SelectMany(r => r.Checks!.Findings.Where(f => f.IsPlanLevel).Select(f => (Row: r, Finding: f)))
                .GroupBy(x => x.Finding.Text)
                .Select(fg => (Flag: fg.Any(x => x.Finding.Level == CheckLevel.Flag),
                    Hover: fg.OrderByDescending(x => x.Finding.Level).First() is var x0 ? CheckHover.For(x0.Finding, x0.Row.ReferenceName, x0.Row.EvaluatedName, fg.All(x => x.Row.Identical)) : "",
                    Text: (fg.Any(x => x.Finding.Level == CheckLevel.Flag) ? "\u26A0 " : "") + fg.Key
                        + $" ({fg.Count()} of {pairs} pairs" + (fg.Count(x => x.Row.Identical) is var same and > 0 ? $", {same} identical" : "") + ")"))
                .OrderByDescending(x => x.Flag).ThenBy(x => x.Text, StringComparer.Ordinal).ToList();
            string name = g.Key.Source == g.Key.Target ? g.Key.Source : $"{g.Key.Source} vs {g.Key.Target}";
            return (Flag: found.Any(x => x.Flag), Line: found.Count == 0 ? null : $"{name}: {string.Join("; ", found.Select(x => x.Text))}",
                Hover: $"{name} (reference vs evaluated)" + string.Concat(found.Select(x => Environment.NewLine + Environment.NewLine + x.Hover)));
        })
        .Where(x => x.Line is not null)
        .OrderByDescending(x => x.Flag).ThenBy(x => x.Line, StringComparer.Ordinal)
        .Select(x => new PlanFindingLine(x.Line!, x.Hover)).ToList();

    /// <summary>Pairs whose grids were byte identical, so no engine ran.</summary>
    public int IdenticalPairs => OnePerPair.Count(r => r.Identical);

    private IEnumerable<ResultRow> OnePerPair => Rows.GroupBy(r => (r.SourceFile, r.TargetFile)).Select(g => g.First());

    /// <summary>Pairs (not rows) that a header check flagged.</summary>
    public int FlaggedPairs => OnePerPair.Count(r => r.Flagged);

    /// <summary>Flagged pairs by check, most first: "grid 75, heterogeneity correction 50".</summary>
    public string FlaggedBreakdown => string.Join(", ", OnePerPair.Where(r => r.Flagged)
        .SelectMany(r => r.Checks!.FlaggedChecks).GroupBy(c => c).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => $"{g.Key} {g.Count()}"));
}

/// <summary>
/// The whole workflow DSCcore's <c>DscDataHandler.Run</c> performs, on DSC.Library types only:
/// read plans-first, match, compare each criterion over the matched pairs in parallel, keep the results.
/// </summary>
public static class ComparisonRunner
{
    /// <summary>
    /// The grid loader every window uses: <see cref="DoseGridReader"/>, which streams the voxels and is
    /// checked against EvilDICOM voxel for voxel (memory measured 2026-11-14).
    /// </summary>
    public static DoseMatrixOptimal LoadGrid(string path) => DoseGridReader.Read(path);

    /// <summary>Names in the log what a folder held that couldn't be read, files and closed folders alike; the first 20.</summary>
    private static void ReportUnread(RTFolderContents contents, IProgress<string>? progress)
    {
        const int most = 20;
        foreach (var (path, reason) in contents.Unreadable.Take(most)) progress?.Report($"Not read: {path}: {reason}");
        if (contents.Unreadable.Count > most) progress?.Report($"Not read: {contents.Unreadable.Count - most} more");
    }

    /// <summary>Both folders read headers only, and their doses paired: the run's first steps, and all of a preview. When
    /// every criterion applies to one modality, the other's doses are left out before pairing (DC4).</summary>
    private static (RTFolderContents Source, RTFolderContents Target, DoseMatchResult Match, ModalityLeftOut? LeftOut) ReadAndMatch(
        ComparisonRequest request, IProgress<string>? progress, CancellationToken cancellation)
    {
        // Subfolders included (crcrewso, 2026-11-08: "all guis should scan subfolders"). A TPS export is
        // usually one folder per plan or per patient, and the matching is by UID, so where a file
        // sits does not matter to it.
        progress?.Report($"Reading reference folder {request.ReferenceFolder} and its subfolders");
        var source = RTFolderReader.Read(request.ReferenceFolder, recursive: true, headersOnly: true);
        progress?.Report(source.ToString());
        ReportUnread(source, progress);
        cancellation.ThrowIfCancellationRequested();

        progress?.Report($"Reading evaluated folder {request.EvaluatedFolder} and its subfolders");
        var target = RTFolderReader.Read(request.EvaluatedFolder, recursive: true, headersOnly: true);
        progress?.Report(target.ToString());
        ReportUnread(target, progress);
        cancellation.ThrowIfCancellationRequested();

        // AAA pairs with AAA: each dose's algorithm from its names, else its folder's (crcrewso, 2026-11-16).
        var rules = new PairingRules(request.Strategy) { Algorithms = request.Algorithms ?? AlgorithmTokens.Default, BeamMatch = request.BeamMatch, MachineNames = request.MachineNames, EnergyNames = request.EnergyNames };
        // DC4 (crcrewso, 2026-12-07: "if only photon or only electron criteria are selected, no non-electron dose files
        // should load"): no criterion would compare the other modality's doses, so they aren't paired, checked, listed
        // as unpaired or offered in Graphs, and no grid of theirs is read. A dose whose plan doesn't say is kept.
        IReadOnlyList<RTDoseWithPlan> sourceDoses = source.Doses, targetDoses = target.Doses;
        ModalityLeftOut? leftOut = null;
        if (OnlyModality(request.Dtas) is { } only)
        {
            bool Other(RTDoseWithPlan d) => d.Beam?.RadiationType is { Length: > 0 } rt
                && !string.Equals(rt, only.ToString(), StringComparison.OrdinalIgnoreCase);
            leftOut = new ModalityLeftOut(only, source.Doses.Count(Other), target.Doses.Count(Other));
            sourceDoses = source.Doses.Where(d => !Other(d)).ToArray();
            targetDoses = target.Doses.Where(d => !Other(d)).ToArray();
            if (leftOut.Total > 0) progress?.Report(leftOut.ToString());
        }
        var match = DoseMatcher.Match(sourceDoses, targetDoses, rules, request.ReferenceAlgorithm, request.EvaluatedAlgorithm);
        progress?.Report(match.ToString().Replace($"{request.Strategy}:", $"Matched by {ViewModels.MatchModes.Label(request.Strategy)}:", StringComparison.Ordinal));
        return (source, target, match, leftOut);
    }

    /// <summary>The one modality every criterion applies to, or null when any compares both or they differ.</summary>
    public static BeamsCompared? OnlyModality(IReadOnlyList<DtaSpec> dtas)
    {
        ArgumentNullException.ThrowIfNull(dtas);
        var kinds = dtas.Select(d => d.AppliesTo).Distinct().ToArray();
        return kinds.Length == 1 && kinds[0] != BeamsCompared.Both ? kinds[0] : null;
    }

    /// <summary>
    /// What a run would do, without comparing anything (crcrewso, 2026-11-30: "a match button ... how many results will
    /// be run"): both folders read headers only and paired exactly as <see cref="Run"/> pairs them, and the rows that
    /// would give, one per pair for each criterion that applies to its beam. Seconds, where a run can take hours.
    /// </summary>
    public static MatchPreview Preview(ComparisonRequest request, IProgress<string>? progress = null, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var clock = Stopwatch.StartNew();
        var (source, target, match, leftOut) = ReadAndMatch(request, progress, cancellation);
        var criteria = request.Dtas.Select(d => d.ToCriterion()).ToArray();
        var perCriterion = criteria.Select(c => match.Pairs.Count(p => c.AppliesToBeam(p.Source.Beam))).ToArray();
        var headers = source.Doses.Concat(target.Doses).GroupBy(d => d.Dose.SourcePath).ToDictionary(g => g.Key, g => g.First());
        int flagged = match.Pairs.Count(p => headers.TryGetValue(p.Source.Dose.SourcePath, out var s) && headers.TryGetValue(p.Target.Dose.SourcePath, out var t)
            && HeaderChecks.For(s, t) is { Flagged: true });
        return new MatchPreview(request, match, perCriterion, flagged, clock.Elapsed, leftOut);
    }

    /// <summary>EvilDICOM's loader, kept for the tests and for anyone who wants to compare the two.</summary>
    public static DoseMatrixOptimal LoadWithEvilDicom(string path) =>
        new(new EvilDICOM.RT.RTDose(EvilDICOM.Core.DICOMObject.Read(path)));

    /// <param name="rowsSoFar">Each pair's rows as soon as it is compared, in completion order (D30); the session's
    /// rows are the final, ordered set.</param>
    public static ComparisonSession Run(
        ComparisonRequest request,
        IProgress<string>? progress = null,
        CancellationToken cancellation = default,
        IProgress<IReadOnlyList<ResultRow>>? rowsSoFar = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Dtas.Count == 0) throw new ArgumentException("At least one criterion is required.", nameof(request));

        var started = DateTimeOffset.UtcNow;
        var clock = Stopwatch.StartNew();

        var (source, target, match, leftOut) = ReadAndMatch(request, progress, cancellation);

        // The engine from settings (HandWritten unless chosen); a GPU one is released when the run ends.
        var engine = DoseComparers.Create(request.Comparer ?? new ComparerSettings());
        using var release = engine as IDisposable;
        // An OpenCL engine's run does its gamma on the card too; without a usable card the CPU does it, with the same counts.
        string noCard = "";
        bool cardWanted = request.Comparer?.Kind == ComparerKind.OpenCl && request.Dtas.Any(d => d.Gamma);
        using var gammaCard = cardWanted ? OpenClGamma.TryCreate(out noCard, keepArrays: true) : null;
        progress?.Report("Engine: " + EngineChoice.Line(request.Comparer?.Kind ?? ComparerKind.HandWritten, engine));
        // Each pair's header checks, from the headers and plans already read; once per pair, shared by its criteria.
        var headers = source.Doses.Concat(target.Doses).GroupBy(d => d.Dose.SourcePath).ToDictionary(g => g.Key, g => g.First());
        // A byte-identical pair's findings are all notes: nothing in its headers changed the dose (crcrewso, 2026-11-30).
        // Once per pair, so every row of the pair shares the one result.
        var checks = new ConcurrentDictionary<(string, string, bool), HeaderCheckResult?>();
        HeaderCheckResult? ChecksFor(ComparisonOutcome o) => checks.GetOrAdd((o.SourcePath, o.TargetPath, o.Identical), k =>
        {
            if (!headers.TryGetValue(k.Item1, out var s) || !headers.TryGetValue(k.Item2, out var t)) return null;
            var result = HeaderChecks.For(s, t);
            return k.Item3 ? result.AsNotes() : result;
        });
        string? PlanOf(string path) => headers.TryGetValue(path, out var d) ? d.Plan?.RTPlanLabel : null;
        // Paired by beam parameters, a row is named by its beams, not by its fingerprint: "plan / beam", and the target's
        // names after "=" when they differ.
        string? Named(string path) => headers.TryGetValue(path, out var d) ? $"{d.Plan?.RTPlanLabel} / {d.Beam?.BeamName}" : null;
        string? KeyText(ComparisonOutcome o)
        {
            if (o.Key.Strategy != DoseMatchStrategy.BeamParameters) return null;
            string s = Named(o.SourcePath) ?? "?", t = Named(o.TargetPath) ?? "?";
            return (s == t ? s : $"{s} = {t}") + (o.Key.Algorithm is { } a ? $" [{a}]" : "") + (o.Key.MatchNote is { } n ? $" ({n})" : "");
        }
        ResultRow Row(ComparisonOutcome o) => ResultRow.From(o, request.Dtas[o.CriterionIndex], ChecksFor(o), PlanOf(o.SourcePath), PlanOf(o.TargetPath), KeyText(o))
            with { ReferenceName = request.ReferenceAlias, EvaluatedName = request.EvaluatedAlias };

        var comparer = new BatchComparer(DoseGridReader.ReadRented, engine)
        {
            PartialTargetReads = request.PartialTargetReads, Queue = request.Queue, Threads = request.Comparer?.Threads,
            SkipIdenticalPairs = request.SkipIdenticalPairs, GammaCard = gammaCard,
            PairDone = rowsSoFar is null ? null : done => rowsSoFar.Report(done.Select(Row).ToArray()),
        };
        if (request.PartialTargetReads || request.Queue is not null)
            progress?.Report($"Reading: {(request.PartialTargetReads ? "targets only where used" : "whole targets")}"
                + (request.Queue is { } q ? $", {q.Readers} reader(s), {q.PairsHeld} pair(s) held" : ""));

        // Each pair is loaded once for every criterion (and uploaded once, on a GPU).
        cancellation.ThrowIfCancellationRequested();
        progress?.Report($"Comparing {match.Pairs.Count} pair(s) at {request.Dtas.Count} criteria: {string.Join("; ", request.Dtas.Select(d => d.Label))}");
        var batch = comparer.CompareMany(match.Pairs, request.Dtas.Select(d => d.ToCriterion()).ToArray(),
            request.DegreeOfParallelism, cancellation, request.Maximum);
        // Rows criterion by criterion, as before, each in key order.
        var outcomes = batch.Outcomes.OrderBy(o => o.CriterionIndex).ToList();
        var rows = outcomes.Select(Row).ToList();
        progress?.Report(batch.ToString());
        string? gammaNote = null;
        if (cardWanted)
        {
            // Per pair, since a pair's gamma criteria run together.
            var byGamma = outcomes.Where(o => o.Gamma is not null).DistinctBy(o => (o.SourcePath, o.TargetPath)).ToList();
            int onCard = byGamma.Count(o => gammaCard is not null && o.Comparer == gammaCard.DeviceName), onProcessor = byGamma.Count - onCard;
            gammaNote = GammaOnProcessor(gammaCard is null ? noCard : null, comparer.GammaCardFailure, onProcessor);
            progress?.Report($"Gamma: {onCard} pair(s) on {gammaCard?.DeviceName ?? "the graphics card"}, {onProcessor} on the processor");
        }
        if (outcomes.Where(o => o.TargetFractionRead is not null).Select(o => o.TargetFractionRead!.Value).DefaultIfEmpty(-1).Average() is var f and >= 0)
            progress?.Report($"Targets read: {f:P1} of their voxels on average");

        clock.Stop();
        return new ComparisonSession
        {
            Request = request,
            Source = source,
            Target = target,
            Match = match,
            Outcomes = outcomes,
            Rows = rows,
            Elapsed = clock.Elapsed,
            StartedAt = started,
            LeftOutByModality = leftOut,
            GammaNote = gammaNote,
        };
    }

    /// <summary>
    /// What to say when the graphics-card engine's gamma ran on the processor (crane, 2026-12-29: a run could lose the card without
    /// saying so); null when none did.
    /// </summary>
    public static string? GammaOnProcessor(string? noCard, string? failure, int pairs) => pairs == 0 ? null
        : noCard is not null ? $"gamma ran on the processor, with the same counts: {noCard.TrimEnd('.')}"
        : failure is not null ? $"the graphics card failed, so {pairs} pair(s)' gamma ran on the processor, with the same counts: {failure.TrimEnd('.')}"
        : $"{pairs} pair(s)' gamma ran on the processor, with the same counts: the graphics card couldn't take them";

    /// <summary>The same run, off the calling thread, for a UI that must stay responsive.</summary>
    public static Task<ComparisonSession> RunAsync(
        ComparisonRequest request,
        IProgress<string>? progress = null,
        CancellationToken cancellation = default,
        IProgress<IReadOnlyList<ResultRow>>? rowsSoFar = null) =>
        Task.Run(() => Run(request, progress, cancellation, rowsSoFar), cancellation);
}
