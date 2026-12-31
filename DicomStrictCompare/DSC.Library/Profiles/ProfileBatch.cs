using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DSC.Library.Comparing;
using DSC.Library.Mapping.PTW;
using DSC.Library.Matching;
using DSC.Library.Results;
using DSC.Library.Results.DICOM;
using DSC.Library.Results.PTW;
using DSC.Library.Units;

namespace DSC.Library.Profiles
{
    /// <summary>The settings of a batch of scan-to-dose comparisons.</summary>
    /// <param name="Comparison">The criterion every pair is compared at.</param>
    /// <param name="PlanLabelPattern">A regular expression on the plan label; doses whose plan doesn't match are left out. Null for all.</param>
    /// <param name="ExcludeFolderPattern">A regular expression on each scan folder's name, relative to the scans folder; a
    /// file under a matching folder is skipped. For example <c>^zz</c> leaves out folders kept for reference.</param>
    /// <param name="Threads">Doses loaded at once; by default the physical cores, fewer when half the free memory won't
    /// hold that many of the largest grid.</param>
    /// <param name="HeaderFixes">People's corrections to scan headers (<see cref="ScanHeaderFixes"/>), applied as each
    /// scan is read; null for none.</param>
    public sealed record ProfileBatchOptions(
        ProfileComparisonOptions Comparison,
        string? PlanLabelPattern = null,
        string? ExcludeFolderPattern = null,
        int? Threads = null,
        ScanHeaderFixes? HeaderFixes = null,
        Func<ScanRef, bool>? OnlyScans = null);

    /// <summary>One water-tank scan: its file, its number within the file and its profile as measured.</summary>
    public sealed record ScanRef(string File, string RelativeFolder, int ScanNumber, Profile Profile)
    {
        /// <summary>"a", "b", ... when a merged file uses one <see cref="ScanNumber"/> for several scans; else blank.</summary>
        public string Suffix { get; init; } = "";
        /// <summary>The scan's name in its file, "3" or "1b": what tables, exports, header fixes and plot names say.</summary>
        public string Number => ScanNumber.ToString(CultureInfo.InvariantCulture) + Suffix;
        /// <summary>The header fix applied to <see cref="Profile"/>, if any; <see cref="OriginalBeam"/> is then the file's own.</summary>
        public ScanHeaderFix? HeaderFix { get; init; }
        /// <summary>"depth offset -1.65 mm (cylindrical chamber, photons)" when <see cref="DepthOffsets"/> moved it; null otherwise.</summary>
        public string? DepthOffsetNote { get; init; }
        /// <summary>The header fix's note and the depth offset's, "; "-joined, or null.</summary>
        public string? ReadNotes => (HeaderFixNote, DepthOffsetNote) switch
        {
            (null, null) => null,
            ({ } f, null) => f,
            (null, { } d) => d,
            ({ } f, { } d) => f + "; " + d,
        };
        public BeamKey? OriginalBeam { get; init; }
        /// <summary>The file's own curve, when a fix changed its direction or depth; null otherwise.</summary>
        public ScanKey? OriginalScan { get; init; }
        /// <summary>The file's own headers, when a fix is applied; null otherwise.</summary>
        public IReadOnlyDictionary<string, string>? OriginalHeaders { get; init; }

        /// <summary>"header fixed by hand: wedge 15 OUT (the file says open 10 x 10 cm); why", or null.</summary>
        public string? HeaderFixNote => HeaderFix is { } f
            ? $"header fixed by hand: {f.Describe()} (the file says {OriginalBeam}"
              + (OriginalScan is { } o && o.CurveType != Profile.Scan.CurveType ? $", {ScanHeaderFix.CurveWords(o.CurveType)}" : "")
              + FileSaid(f) + ")"
              + (string.IsNullOrWhiteSpace(f.Note) ? "" : $"; {f.Note}")
            : null;

        /// <summary>The file's own field centre, SSD and depth, those the fix sets: ", SSD 950 mm, depth 200 mm".</summary>
        private string FileSaid(ScanHeaderFix f)
        {
            string Centre(string axis) => $", field centre {axis} {FieldCentre(OriginalHeaders, axis)?.ToString("0.##", CultureInfo.InvariantCulture) ?? "?"} mm";
            static string Mm(Distance? d) => d is { } v ? v.Millimetres.ToString("0.##", CultureInfo.InvariantCulture) + " mm" : "not given";
            return (f.FieldCentreCrossplaneMm is null ? "" : Centre("crossplane"))
                + (f.FieldCentreInplaneMm is null ? "" : Centre("inplane"))
                + (f.SsdMm is null ? "" : $", SSD {Mm(OriginalBeam?.Ssd)}")
                + (f.DepthMm is null || Profile.Scan.CurveType == CurveType.Pdd ? "" : $", depth {Mm((OriginalScan ?? Profile.Scan).Depth)}");
        }

        /// <summary>The field's centre along "inplane" or "crossplane" in a file's headers, in mm: 0 when they don't say, as
        /// pairing reads it (<see cref="ScanDoseMatching.FromScan"/>); null for no headers.</summary>
        public static double? FieldCentre(IReadOnlyDictionary<string, string>? headers, string axis) => headers is null ? null
            : headers.TryGetValue("COLL_OFFSET_" + axis.ToUpperInvariant(), out string? text)
              && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
    }

    /// <summary>One scan compared with one dose. <see cref="Failure"/> says why there's no <see cref="Result"/>.</summary>
    public sealed record ProfilePairRow(
        ScanRef Scan,
        RTDoseWithPlan Dose,
        string? Algorithm,
        BeamSetup Plan,
        IReadOnlyList<string> PairingNotes,
        PhantomFrame? Frame,
        ProfileComparisonResult? Result,
        string? Failure)
    {
        /// <summary>The scan checked against its own header (<see cref="ScanHeaderCheck"/>); a flag, never a change to the result.</summary>
        public ScanHeaderCheckResult HeaderCheck { get; init; } = ScanHeaderCheckResult.NotChecked;

        /// <summary>What the pair needs to be compared again at another criterion (<see cref="ProfileBatch.Rescore"/>);
        /// null for a row made elsewhere.</summary>
        internal PairInputs? Inputs { get; init; }

        /// <summary>The dose voxels kept for this pair (<see cref="DoseLineReading"/>); null when the dose couldn't be read.</summary>
        public DoseLineReading? Reading => Inputs?.Reading;
    }

    /// <summary>
    /// A pair's inputs that don't depend on the criterion: its pairing notes, its session's scale and centre, the header
    /// check, and the dose voxels it reads, or why the dose couldn't be read.
    /// </summary>
    internal sealed record PairInputs(
        IReadOnlyList<string> CandidateNotes,
        SessionScale? Session,
        string? SessionWhy,
        double? CentreMm,
        ScanHeaderCheckResult ScanCheck,
        DoseLineReading? Reading,
        string? ReadFailure,
        DepthDoseFall? Fall = null);

    /// <summary>A scan that no dose pairs with, and the reason.</summary>
    public sealed record UnmatchedScan(ScanRef Scan, string Reason)
    {
        /// <summary>The scan checked against its own header: a wrong header is often why nothing pairs.</summary>
        public ScanHeaderCheckResult HeaderCheck { get; init; } = ScanHeaderCheckResult.NotChecked;
    }

    /// <summary>What a batch found.</summary>
    public sealed record ProfileBatchResult
    {
        public required IReadOnlyList<ProfilePairRow> Rows { get; init; }
        /// <summary>Pairs compared but left out of <see cref="Rows"/> (<see cref="IgnoredPairs.Split(ProfileBatchResult, string)"/>).</summary>
        public IReadOnlyList<ProfilePairRow> Ignored { get; init; } = Array.Empty<ProfilePairRow>();
        /// <summary>Pairs of outdated scans, left out of <see cref="Rows"/> by <see cref="RepeatedScans.NewestOnly(ProfileBatchResult)"/>.</summary>
        public IReadOnlyList<ProfilePairRow> Outdated { get; init; } = Array.Empty<ProfilePairRow>();
        /// <summary>The scans measured again later (<see cref="RepeatedScans.Find"/>), among every scan of the folder.</summary>
        public IReadOnlyDictionary<(string File, string Number), RepeatedScan> Repeats { get; init; } =
            new Dictionary<(string File, string Number), RepeatedScan>();
        /// <summary>The scan's newer measurement, or null when it is the newest.</summary>
        public RepeatedScan? RepeatOf(ScanRef scan) => Repeats.GetValueOrDefault(RepeatedScans.KeyOf(scan));
        public required IReadOnlyList<UnmatchedScan> Unmatched { get; init; }
        public required IReadOnlyList<(string Path, string Reason)> UnreadableScans { get; init; }
        public required IReadOnlyList<(string Path, string Reason)> UnreadableDoses { get; init; }
        /// <summary>Matching doses a scan didn't pair with because a finer grid of the same algorithm did (MP1).</summary>
        public IReadOnlyList<(ScanRef Scan, string DosePath, string Reason)> PassedOver { get; init; } = Array.Empty<(ScanRef, string, string)>();
        /// <summary>Doses left out of pairing on purpose: electron fields with a custom cutout (FX1).</summary>
        public IReadOnlyList<(string Path, string Reason)> SkippedDoses { get; init; } = Array.Empty<(string, string)>();
        public required int ScanFiles { get; init; }
        public required int Scans { get; init; }
        public required int Doses { get; init; }
        public required int Threads { get; init; }
        public required TimeSpan Elapsed { get; init; }
        /// <summary>The header fixes file the run used, or null.</summary>
        public string? HeaderFixesPath { get; init; }
        /// <summary>The header fixes that named no scan, and why (<see cref="ScanHeaderFixes.Unused"/>).</summary>
        public IReadOnlyList<(string Fix, string Reason)> UnusedFixes { get; init; } = Array.Empty<(string, string)>();
        /// <summary>How many scans, paired or not, had a header fix applied.</summary>
        public int FixedScans => ProfileBatch.CountFixed(Rows.Concat(Ignored).Concat(Outdated).Select(r => r.Scan).Concat(Unmatched.Select(u => u.Scan)));
    }

    /// <summary>
    /// Compares every water-tank scan under one folder with every calculated dose under another that pairs with it
    /// (<see cref="ScanDoseMatching"/>). Doses are read headers only to pair; each paired dose's grid is then loaded once,
    /// streamed (<see cref="DoseGridReader"/>), every scan paired with it is compared, and the grid is let go.
    /// Rows come back sorted by scan file, scan number and dose path, so a run's output is stable.
    /// </summary>
    public static class ProfileBatch
    {
        public static ProfileBatchResult Run(string scansFolder, string dosesFolder, ProfileBatchOptions options,
            Action<string>? progress = null, CancellationToken cancellationToken = default)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            if (!Directory.Exists(scansFolder)) throw new DirectoryNotFoundException(scansFolder);
            if (!Directory.Exists(dosesFolder)) throw new DirectoryNotFoundException(dosesFolder);
            options.Comparison.Validate();
            var clock = Stopwatch.StartNew();

            var (scans, scanFiles, readProblems) = ReadScans(scansFolder, options.ExcludeFolderPattern, progress, options.HeaderFixes,
                options.Comparison.DepthOffsets);
            var unreadableScans = readProblems.ToList();   // and any scan that can't be paired below (FX22)
            // MP7: each session's curves share its PDD's dmax; from every scan, so a partial run (below) scales as the whole
            // one does. Found whether asked for or not, so a rescore can turn it on.
            var sessions = SessionScales(scans);
            // PM2: each session's field centre, from every scan too; the metrics are taken about it as well as about the CAX.
            var centres = SessionCentres(scans);
            // PM4: each wedged profile's session depth dose, for wedges outside the EDW table.
            var falls = WedgeAngle.SessionFalls(scans);
            var repeats = RepeatedScans.Find(scans);   // from every scan, before a partial run chooses some
            var unusedFixes = options.HeaderFixes?.Unused(scansFolder, scans) ?? Array.Empty<(string, string)>();
            // Only some scans, as a header fix recalculates them (MP3); Merge puts them back into the whole run's result.
            if (options.OnlyScans is { } only) scans = scans.Where(only).ToArray();
            progress?.Invoke($"{scans.Count} scans in {scanFiles} files; reading dose headers");

            var folder = RTFolderReader.Read(dosesFolder, recursive: true, headersOnly: true);
            var labelFilter = options.PlanLabelPattern is { Length: > 0 } pattern ? new Regex(pattern, RegexOptions.IgnoreCase) : null;
            var doses = folder.Doses.Where(d => d.Beam is not null
                && (labelFilter is null || labelFilter.IsMatch(d.Plan?.RTPlanLabel ?? ""))).ToArray();
            progress?.Invoke($"{doses.Length} doses with a plan beam{(labelFilter is null ? "" : " and a matching plan label")}");
            var skipped = doses
                .Select(d => (d.Dose.SourcePath, Why: ScanDoseMatching.FromPlan(d.Beam!).Why))
                .Where(s => s.Why?.StartsWith(ScanDoseMatching.CustomCutoutReason, StringComparison.Ordinal) == true)
                .Select(s => (s.SourcePath, s.Why!)).ToArray();
            if (skipped.Length > 0) progress?.Invoke($"{skipped.Length} electron dose(s) with a custom cutout skipped");

            // Pair, then group by dose so each grid is loaded once.
            var pairs = new List<(ScanRef Scan, ScanDoseCandidate Candidate)>();
            var unmatched = new List<UnmatchedScan>();
            var passedOver = new List<(ScanRef, string, string)>();
            var checks = new Dictionary<ScanRef, ScanHeaderCheckResult>(ReferenceEqualityComparer.Instance);
            foreach (var scan in scans)
            {
              // FX22: one scan that can't be checked or paired is listed and passed by; it doesn't stop the folder.
              try
              {
                var check = checks[scan] = ScanHeaderCheck.Check(scan.Profile);
                if (scan.Profile.Scan.CurveType == CurveType.Unknown)
                {
                    unmatched.Add(new UnmatchedScan(scan, scan.Profile.Scan.ScanAngleDegrees is { } a && Math.Abs(a) > 0.01
                        ? $"a scan angle of {a:0.#}° isn't compared; only 0 and ±45° (MP6)"
                        : "the file doesn't say what kind of curve this is") { HeaderCheck = check });
                    continue;
                }
                var (candidates, reason) = ScanDoseMatching.Match(scan.Profile, doses);
                if (candidates.Count == 0)
                    unmatched.Add(new UnmatchedScan(scan, (reason ?? "no dose pairs with it") + (scan.ReadNotes is { } n ? "; " + n : "")) { HeaderCheck = check });
                var (chosen, passed) = ScanDoseMatching.ChooseFinest(candidates, d => AlgorithmTokens.Default.Of(d));
                foreach (var c in chosen) pairs.Add((scan, c));
                foreach (var (c, why) in passed) passedOver.Add((scan, c.Dose.Dose.SourcePath, why));
              }
              catch (Exception ex) when (IsScanProblem(ex))
              {
                checks.Remove(scan);
                unreadableScans.Add(($"{scan.File} scan {scan.Number}", "couldn't be paired: " + ex.Message));
              }
            }
            var byDose = pairs.GroupBy(p => p.Candidate.Dose.Dose.SourcePath, StringComparer.Ordinal).ToArray();
            progress?.Invoke($"{pairs.Count} scan-dose pairs over {byDose.Length} doses; {unmatched.Count} scans unpaired");

            if (options.Comparison.ScaleBySession)
                progress?.Invoke($"{pairs.Count(p => sessions.TryGetValue(p.Scan, out var s) && s.Scale is not null)} of {pairs.Count} scan-dose pairs scaled by their session's PDD");

            int threads = Threads(options.Threads, byDose.Select(g => g.First().Candidate.Dose.Dose));
            var rows = new ConcurrentBag<ProfilePairRow>();
            int done = 0;
            Parallel.ForEach(byDose, new ParallelOptions { MaxDegreeOfParallelism = threads, CancellationToken = cancellationToken }, group =>
            {
                var dose = group.First().Candidate.Dose;
                string? algorithm = AlgorithmTokens.Default.Of(dose);
                DoseMatrixOptimal? grid = null;
                string? loadFailure = null;
                try { grid = DoseGridReader.Read(dose.Dose.SourcePath); }
                catch (Exception ex) when (ex is IOException or DicomFormatException or InvalidOperationException or OutOfMemoryException)
                { loadFailure = "the dose couldn't be read: " + ex.Message; }

                // The central-axis column is the same for every pair of this dose that shares a frame.
                var axisBlocks = new Dictionary<PhantomFrame, IReadOnlyList<DoseLineReading.Block>>();
                double reach = Math.Max(DoseLineReading.DefaultDepthReachMm, options.Comparison.DepthShift?.RangeMm ?? 0);
                foreach (var (scan, candidate) in group)
                {
                  // FX22: a pair that can't be compared gets a row saying why; the other pairs go on.
                  try
                  {
                    var (scale, why) = sessions.TryGetValue(scan, out var s) ? s : (null, null);
                    var inputs = new PairInputs(candidate.Notes, scale, why, centres.GetValueOrDefault(scan).CentreMm, checks[scan], null, null,
                        falls.GetValueOrDefault(scan));
                    if (grid is null)
                    {
                        rows.Add(Score(scan, dose, algorithm, candidate.Plan, null, inputs with { ReadFailure = loadFailure }, options.Comparison));
                        continue;
                    }
                    var (frame, refusal) = PhantomFrame.For(dose.Beam, dose.Plan?.SetupFor(dose.Beam!), grid, scan.Profile.Beam.Ssd);
                    if (frame is null)
                    {
                        rows.Add(Score(scan, dose, algorithm, candidate.Plan, null, inputs with { ReadFailure = refusal }, options.Comparison));
                        continue;
                    }
                    if (!axisBlocks.TryGetValue(frame, out var axis)) axisBlocks[frame] = axis = DoseLineReading.AxisBlocks(grid, frame);
                    var reading = DoseLineReading.For(grid, frame, scan.Profile.Scan, reach, axis);
                    // Compared through the kept voxels, as a rescore will be, so the two give the same numbers.
                    rows.Add(Score(scan, dose, algorithm, candidate.Plan, frame, inputs with { Reading = reading }, options.Comparison));
                  }
                  catch (Exception ex) when (IsScanProblem(ex))
                  {
                    rows.Add(new ProfilePairRow(scan, dose, algorithm, candidate.Plan, candidate.Notes, null, null,
                        "couldn't be compared: " + ex.Message));
                  }
                }
                int n = Interlocked.Increment(ref done);
                if (n % 10 == 0 || n == byDose.Length) progress?.Invoke($"{n} of {byDose.Length} doses compared");
            });

            return new ProfileBatchResult
            {
                Rows = rows.OrderBy(r => r.Scan.File, NaturalOrder.Comparer).ThenBy(r => r.Scan.Number, NaturalOrder.Comparer)
                    .ThenBy(r => r.Dose.Dose.SourcePath, StringComparer.Ordinal).ToArray(),
                Unmatched = unmatched,
                UnreadableScans = unreadableScans,
                UnreadableDoses = folder.Unreadable,
                SkippedDoses = skipped,
                PassedOver = passedOver,
                ScanFiles = scanFiles,
                Scans = scans.Count,
                Doses = doses.Length,
                Threads = threads,
                Elapsed = clock.Elapsed,
                HeaderFixesPath = options.HeaderFixes is { Fixes.Count: > 0 } f ? f.SourcePath : null,
                Repeats = repeats,
                UnusedFixes = unusedFixes,
            };
        }

        /// <summary>One pair compared at <paramref name="options"/> from its <paramref name="inputs"/>: by a run, and again by
        /// <see cref="Rescore"/>.</summary>
        private static ProfilePairRow Score(ScanRef scan, RTDoseWithPlan dose, string? algorithm, BeamSetup plan, PhantomFrame? frame,
            PairInputs inputs, ProfileComparisonOptions options)
        {
            IReadOnlyList<string> notes = inputs.CandidateNotes;
            SessionScale? session = null;
            if (options.ScaleBySession)
            {
                session = inputs.Session;
                if (inputs.SessionWhy is { } why) notes = notes.Append(why).ToArray();
            }
            ProfilePairRow row;
            if (frame is null || inputs.Reading is not { } reading)
                row = new ProfilePairRow(scan, dose, algorithm, plan, notes, frame, null, inputs.ReadFailure);
            else
            {
                try
                {
                    var result = ProfileComparison.Compare(scan.Profile, reading, frame, options, dose.Dose.SourcePath, session: session, fall: inputs.Fall);
                    // The dose has no alignment to take out: its side stays on the nominal axis.
                    result = ProfileComparison.Centred(result, inputs.CentreMm, 0);
                    row = new ProfilePairRow(scan, dose, algorithm, plan, notes, frame, result, null);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
                {
                    row = new ProfilePairRow(scan, dose, algorithm, plan, notes, frame, null, ex.Message);
                }
            }
            return row with
            {
                HeaderCheck = WithMirrorCheck(inputs.ScanCheck, row),
                PairingNotes = scan.ReadNotes is { } readNotes ? row.PairingNotes.Prepend(readNotes).ToArray() : row.PairingNotes,
                Inputs = inputs,
            };
        }

        /// <summary>
        /// Whether <see cref="Rescore"/> can compare <paramref name="result"/> at <paramref name="options"/>: every row was
        /// made by a run, and no depth-shift search reaches further than the voxels kept.
        /// </summary>
        public static bool CanRescore(ProfileBatchResult result, ProfileComparisonOptions options)
        {
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(options);
            double range = options.DepthShift?.RangeMm ?? 0;
            return result.Rows.All(r => r.Inputs is { } i && (i.Reading is null || range <= i.Reading.DepthReachMm + 1e-9));
        }

        /// <summary>
        /// <paramref name="result"/>'s pairs compared again at <paramref name="options"/>, from the dose voxels each kept,
        /// without reading a file (crcrewso, 2026-12-07). The same numbers a new run at <paramref name="options"/> gives;
        /// the unpaired scans and the rest are the run's.
        /// </summary>
        public static ProfileBatchResult Rescore(ProfileBatchResult result, ProfileComparisonOptions options, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(result);
            ArgumentNullException.ThrowIfNull(options);
            options.Validate();
            if (!CanRescore(result, options))
                throw new InvalidOperationException("These rows can't be rescored at this criterion; run again.");
            var clock = Stopwatch.StartNew();
            var rows = new ProfilePairRow[result.Rows.Count];
            Parallel.For(0, rows.Length, CpuTopology.Loop(cancellationToken), i =>
            {
                var r = result.Rows[i];
                rows[i] = Score(r.Scan, r.Dose, r.Algorithm, r.Plan, r.Frame, r.Inputs!, options);
            });
            return result with { Rows = rows, Elapsed = clock.Elapsed };
        }

        /// <summary>
        /// MP7 (crcrewso, 2026-12-04): scans grouped by session (<see cref="SessionOf"/>)
        /// and beam, each group scaled by its PDD on the axis. A group with no such PDD, or more than one, isn't scaled,
        /// and says why; its curves are normalized each on its own as before. A PDD from another day still scales, with a note
        /// (crcrewso, 2026-12-24: "we can't fix everyone's data problems but we can make suggestions").
        /// </summary>
        public static Dictionary<ScanRef, (SessionScale? Scale, string? Why)> SessionScales(IEnumerable<ScanRef> scans)
        {
            var result = new Dictionary<ScanRef, (SessionScale?, string?)>(ReferenceEqualityComparer.Instance);
            foreach (var group in scans.GroupBy(sc => (SessionOf(sc), sc.Profile.Beam)))
            {
                var pdds = group.Where(sc => IsAxisPdd(sc.Profile)).ToArray();
                SessionScale? scale = null;
                string? why;
                if (pdds.Length == 1)
                {
                    var pdd = pdds[0];
                    scale = ProfileComparison.SessionFrom(pdd.Profile, $"{Path.GetFileName(pdd.File)} scan {pdd.Number}");
                    why = scale is null ? "not scaled by the session: its PDD has no positive reading" : null;
                }
                else why = pdds.Length == 0
                    ? "not scaled by the session: no PDD on the axis of the same beam and detector in the same file"
                    : $"not scaled by the session: {pdds.Length} PDDs on the axis of the same beam and detector in the same file";
                foreach (var sc in group) result[sc] = (scale, why ?? AnotherDay(sc, pdds[0]));
            }
            return result;
        }

        /// <summary>
        /// PM2 (crcrewso, 2026-12-04: "if we do it off the measured center all shifts must be the same for the datasets"):
        /// one field centre per measuring session (<see cref="SessionOf"/>) and axis, the median of its crossplane, or its
        /// inplane, profiles' FWHM midpoints in the scan's own millimetres. Every profile of the session is measured about
        /// it, so the tank's alignment is taken out once and a field off the others' centre still shows its CAX offset.
        /// Depth doses and diagonals get none.
        /// </summary>
        public static Dictionary<ScanRef, (double? CentreMm, string? Why)> SessionCentres(IEnumerable<ScanRef> scans)
        {
            var result = new Dictionary<ScanRef, (double?, string?)>(ReferenceEqualityComparer.Instance);
            foreach (var group in scans.GroupBy(sc => (SessionOf(sc), sc.Profile.Scan.CurveType)))
            {
                if (group.Key.CurveType is not (CurveType.Crossplane or CurveType.Inplane))
                {
                    foreach (var sc in group) result[sc] = (null, "no session centre: not a crossplane or inplane profile");
                    continue;
                }
                var centres = new List<double>();
                foreach (var sc in group)
                {
                    try
                    {
                        // A scan that ends inside its field has no centre: its end isn't an edge (FX72).
                        var line = ProfileLine.From(sc.Profile);
                        if (ProfileMetrics.EdgesReached(line) is (true, true)) centres.Add(ProfileMetrics.CaxOffset(line));
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { }
                }
                (double?, string?) value = centres.Count == 0
                    ? (null, "no session centre: no profile of the session has a field edge on each side")
                    : (Median(centres), null);
                foreach (var sc in group) result[sc] = value;
            }
            return result;
        }

        private static double Median(List<double> values)
        {
            values.Sort();
            int n = values.Count;
            return n % 2 == 1 ? values[n / 2] : (values[n / 2 - 1] + values[n / 2]) / 2;
        }

        /// <summary>
        /// A note when a scan's session PDD was measured on another day. 12 h apart, not the calendar day, so a session that
        /// runs past midnight says nothing.
        /// </summary>
        private static string? AnotherDay(ScanRef scan, ScanRef pdd) =>
            scan.Profile.Conditions.MeasuredAt is { } at && pdd.Profile.Conditions.MeasuredAt is { } pddAt && (at - pddAt).Duration() > TimeSpan.FromHours(12)
                ? FormattableString.Invariant(
                    $"the session's PDD is from another day ({pddAt:yyyy-MM-dd}, this scan {at:yyyy-MM-dd}): if the level looks off, check that their readings share one scale")
                : null;

        /// <summary>
        /// A scan's session: its file and detector. PTW files hold one day's scans, or a processed set someone put together
        /// (crcrewso, 2026-12-24), so the file is the set. Scans of one day in separate files often don't share a scale.
        /// </summary>
        public static string SessionOf(ScanRef scan)
        {
            var c = scan.Profile.Conditions;
            return $"{scan.File}|{c.Detector.Name}|{c.Detector.SerialNumber}";
        }

        internal static bool IsAxisPdd(Profile p) =>
            p.Scan.CurveType == CurveType.Pdd
            && Math.Abs(p.Scan.OffAxisCrossplane?.Millimetres ?? 0) < 0.5 && Math.Abs(p.Scan.OffAxisInplane?.Millimetres ?? 0) < 0.5;

        /// <summary>The scan's header check, plus <see cref="ScanHeaderCheck.MirrorCheck"/>'s flag for this pair.</summary>
        private static ScanHeaderCheckResult WithMirrorCheck(ScanHeaderCheckResult check, ProfilePairRow row) =>
            row.Result is { } result && ScanHeaderCheck.MirrorCheck(result.Measured, result.Calculated, row.Plan.WedgeAngleDegrees) is { } mirror
                ? check with { Disagreements = check.Disagreements.Append(mirror).ToArray() }
                : check;

        /// <summary>
        /// A whole run's result with some scans recalculated (MP3: a saved header fix): the rows, unpaired scans and passed-over
        /// doses of the <paramref name="affected"/> scans come from <paramref name="part"/>, everything else from
        /// <paramref name="whole"/>.
        /// </summary>
        public static ProfileBatchResult Merge(ProfileBatchResult whole, ProfileBatchResult part, Func<ScanRef, bool> affected)
        {
            if (whole is null) throw new ArgumentNullException(nameof(whole));
            if (part is null) throw new ArgumentNullException(nameof(part));
            if (affected is null) throw new ArgumentNullException(nameof(affected));
            return new ProfileBatchResult
            {
                Rows = whole.Rows.Where(r => !affected(r.Scan)).Concat(part.Rows)
                    .OrderBy(r => r.Scan.File, NaturalOrder.Comparer).ThenBy(r => r.Scan.Number, NaturalOrder.Comparer)
                    .ThenBy(r => r.Dose.Dose.SourcePath, StringComparer.Ordinal).ToArray(),
                Unmatched = whole.Unmatched.Where(u => !affected(u.Scan)).Concat(part.Unmatched).ToArray(),
                PassedOver = whole.PassedOver.Where(p => !affected(p.Scan)).Concat(part.PassedOver).ToArray(),
                UnreadableScans = whole.UnreadableScans,
                UnreadableDoses = whole.UnreadableDoses,
                SkippedDoses = whole.SkippedDoses,
                ScanFiles = whole.ScanFiles,
                Scans = whole.Scans,
                Doses = whole.Doses,
                Threads = part.Threads,
                Elapsed = part.Elapsed,
                HeaderFixesPath = part.HeaderFixesPath ?? whole.HeaderFixesPath,
                Repeats = part.Repeats,           // this and the next are found from every scan, before the part's own are chosen
                UnusedFixes = part.UnusedFixes,
            };
        }

        /// <summary>The different scans among these with a header fix.</summary>
        internal static int CountFixed(IEnumerable<ScanRef> scans) =>
            scans.Where(s => s.HeaderFix is not null).Select(s => (s.File, s.Number)).Distinct().Count();

        /// <summary>
        /// Every scan of every PTW mcc file under a folder, mapped, with any header fix applied, then any depth offset
        /// (to depth doses alone when <paramref name="offsetProfiles"/> is false); files that can't be read,
        /// and folders that may not be opened, are listed.
        /// </summary>
        public static (IReadOnlyList<ScanRef> Scans, int Files, IReadOnlyList<(string Path, string Reason)> Unreadable) ReadScans(
            string folder, string? excludeFolderPattern = null, Action<string>? progress = null, ScanHeaderFixes? fixes = null,
            DepthOffsets? offsets = null, bool offsetProfiles = true)
        {
            var exclude = excludeFolderPattern is { Length: > 0 } p ? new Regex(p, RegexOptions.IgnoreCase) : null;
            var mapper = new MCCMeasurementMapper();
            var scans = new List<ScanRef>();
            var unreadable = new List<(string, string)>();
            int files = 0;
            bool Excluded(string relative) =>
                exclude is not null && relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(exclude.IsMatch);
            var closed = new List<(string Path, string Reason)>();
            var found = FolderFiles.Find(folder, "*.mcc", recursive: true, closed);
            unreadable.AddRange(closed.Where(c => !Excluded(Path.GetRelativePath(folder, c.Path))));
            foreach (string file in found.OrderBy(f => f, NaturalOrder.Comparer))
            {
                string relative = Path.GetRelativePath(folder, Path.GetDirectoryName(file)!);
                if (Excluded(relative)) continue;
                MCCResult result;
                try { result = MCCParser.ParseFile(file); files++; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException || IsScanProblem(ex))
                { unreadable.Add((file, ex.Message)); continue; }
                var suffixes = Suffixes(result.Scans.Select(s => s.ScanNumber).ToArray());
                foreach (var (scan, suffix) in result.Scans.Zip(suffixes))
                {
                    try
                    {
                        var profile = mapper.MapScan(scan, result);
                        var fix = fixes?.For(ScanHeaderFixes.KeyOf(folder, file), scan.ScanNumber, suffix);
                        var read = fix is null
                            ? new ScanRef(file, relative, scan.ScanNumber, profile)
                            : ScanHeaderFixes.Fixed(file, relative, scan.ScanNumber, profile, fix);
                        if (offsets is { IsNone: false } && offsets.Apply(read.Profile, offsetProfiles) is (var moved, { } note))
                            read = read with { Profile = moved, DepthOffsetNote = note };
                        scans.Add(read with { Suffix = suffix });
                    }
                    catch (Exception ex) when (IsScanProblem(ex))
                    { unreadable.Add(($"{file} scan {scan.ScanNumber}{suffix}", ex.Message)); }
                }
            }
            return (scans, files, unreadable);
        }

        /// <summary>
        /// Each scan's <see cref="ScanRef.Suffix"/>: blank for a number used once, "a", "b", ... "z", "aa" in file order for one
        /// used again (crcrewso, 2026-12-30, of merged files). The first gets one too, so "scan 1" never means a guess.
        /// </summary>
        internal static string[] Suffixes(IReadOnlyList<int> numbers)
        {
            var uses = numbers.CountBy(n => n).ToDictionary();
            var seen = new Dictionary<int, int>();
            return numbers.Select(n =>
            {
                if (uses[n] == 1) return "";
                int i = seen[n] = seen.GetValueOrDefault(n) + 1;
                string letters = "";
                for (; i > 0; i = (i - 1) / 26) letters = (char)('a' + (i - 1) % 26) + letters;
                return letters;
            }).ToArray();
        }

        /// <summary>
        /// What one bad scan, or one bad scan-dose pair, can throw: caught and reported for that scan alone, so the rest of
        /// the folder is still read and compared (FX22). Not cancellation, not running out of memory.
        /// </summary>
        internal static bool IsScanProblem(Exception ex) =>
            ex is ArgumentException or InvalidOperationException or NotSupportedException or IndexOutOfRangeException
                or ArithmeticException or FormatException or MCCFormatException;

        /// <summary>The physical cores, or the caller's count, capped so the largest grid times the count fits half the free memory.</summary>
        private static int Threads(int? requested, IEnumerable<RTDoseResult> doses)
        {
            int cores = requested is > 0 ? requested.Value : CpuTopology.Threads;
            long largest = doses.Select(d => (long)(d.DeclaredVoxelCount ?? 0) * sizeof(double)).DefaultIfEmpty(1).Max();   // headers only: the declared count
            long budget = FreeMemory.Bytes() / 2;
            int fits = (int)Math.Max(1, Math.Min(int.MaxValue, budget / Math.Max(1, largest)));
            return Math.Max(1, Math.Min(cores, fits));
        }
    }
}
