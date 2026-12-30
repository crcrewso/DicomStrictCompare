using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DSC.Library.Units;

namespace DSC.Library.Profiles
{
    /// <summary>The settings of a batch of scan-to-scan comparisons.</summary>
    /// <param name="Comparison">The criterion every pair is compared at; <see cref="ProfileReference.Measured"/> makes A the reference.</param>
    /// <param name="ExcludeFolderPattern">As <see cref="ProfileBatchOptions.ExcludeFolderPattern"/>, applied in both folders.</param>
    /// <param name="FixesA">Header fixes for set A's scans (<see cref="ScanHeaderFixes"/>); null for none.</param>
    /// <param name="FixesB">The same for set B.</param>
    public sealed record ScanSetOptions(
        ProfileComparisonOptions Comparison,
        string? ExcludeFolderPattern = null,
        ScanHeaderFixes? FixesA = null,
        ScanHeaderFixes? FixesB = null);

    /// <summary>
    /// One scan of set A compared with one of set B. <see cref="Candidates"/> is how many B scans share A's beam and curve:
    /// more than one means the pairing is ambiguous, and each is its own row. <see cref="Failure"/> says why there's no
    /// <see cref="Result"/>.
    /// </summary>
    public sealed record ScanSetPairRow(ScanRef A, ScanRef B, int Candidates, ProfileComparisonResult? Result, string? Failure)
    {
        public ScanHeaderCheckResult HeaderCheckA { get; init; } = ScanHeaderCheckResult.NotChecked;
        public ScanHeaderCheckResult HeaderCheckB { get; init; } = ScanHeaderCheckResult.NotChecked;
    }

    /// <summary>What a scan-to-scan batch found.</summary>
    public sealed record ScanSetResult
    {
        public required IReadOnlyList<ScanSetPairRow> Rows { get; init; }
        /// <summary>Pairs compared but left out of <see cref="Rows"/> (<see cref="IgnoredPairs.Split(ScanSetResult, string, string)"/>).</summary>
        public IReadOnlyList<ScanSetPairRow> Ignored { get; init; } = Array.Empty<ScanSetPairRow>();
        /// <summary>Pairs with an outdated scan, left out of <see cref="Rows"/> by <see cref="RepeatedScans.NewestOnly(ScanSetResult)"/>.</summary>
        public IReadOnlyList<ScanSetPairRow> Outdated { get; init; } = Array.Empty<ScanSetPairRow>();
        /// <summary>Each set's scans measured again later (<see cref="RepeatedScans.Find"/>).</summary>
        public IReadOnlyDictionary<(string File, string Number), RepeatedScan> RepeatsA { get; init; } =
            new Dictionary<(string File, string Number), RepeatedScan>();
        public IReadOnlyDictionary<(string File, string Number), RepeatedScan> RepeatsB { get; init; } =
            new Dictionary<(string File, string Number), RepeatedScan>();
        /// <summary>A scan's newer measurement in its own set, or null when it is the newest.</summary>
        public RepeatedScan? RepeatOfA(ScanRef scan) => RepeatsA.GetValueOrDefault(RepeatedScans.KeyOf(scan));
        public RepeatedScan? RepeatOfB(ScanRef scan) => RepeatsB.GetValueOrDefault(RepeatedScans.KeyOf(scan));
        /// <summary>A scans no B scan pairs with, and B scans no A scan pairs with.</summary>
        public required IReadOnlyList<UnmatchedScan> UnmatchedA { get; init; }
        public required IReadOnlyList<UnmatchedScan> UnmatchedB { get; init; }
        public required IReadOnlyList<(string Path, string Reason)> UnreadableA { get; init; }
        public required IReadOnlyList<(string Path, string Reason)> UnreadableB { get; init; }
        public required int ScansA { get; init; }
        public required int ScansB { get; init; }
        public required int FilesA { get; init; }
        public required int FilesB { get; init; }
        public required TimeSpan Elapsed { get; init; }
        /// <summary>Each set's header fixes that named no scan, and why (<see cref="ScanHeaderFixes.Unused"/>).</summary>
        public IReadOnlyList<(string Fix, string Reason)> UnusedFixesA { get; init; } = Array.Empty<(string, string)>();
        public IReadOnlyList<(string Fix, string Reason)> UnusedFixesB { get; init; } = Array.Empty<(string, string)>();
        /// <summary>How many of each set's scans, paired or not, had a header fix applied.</summary>
        public int FixedScansA => ProfileBatch.CountFixed(Rows.Concat(Ignored).Concat(Outdated).Select(r => r.A).Concat(UnmatchedA.Select(u => u.Scan)));
        public int FixedScansB => ProfileBatch.CountFixed(Rows.Concat(Ignored).Concat(Outdated).Select(r => r.B).Concat(UnmatchedB.Select(u => u.Scan)));
    }

    /// <summary>
    /// Compares the water-tank scans of one folder (A) with those of another (B), crcrewso 2026-11-30: a baseline against a
    /// later measurement, or one detector or tank against another. A scan pairs with every scan of the other set whose
    /// beam (<see cref="BeamKey"/>: modality, energy, filter, field, SSD, wedge) and curve (<see cref="ScanKey"/>: type,
    /// depth, off-axis position, angle) are equal; both keys are quantised, so files that spell a number differently
    /// still pair. A profile along a wedge also needs the same IN or OUT. A file that leaves out its wedge angle or an
    /// off-axis position means the same as one that writes 0 (FX26). Each pair is compared by <see cref="ProfileComparison.Compare(Profile, Profile, ProfileComparisonOptions)"/>.
    /// Rows come back sorted by A's file and scan number, then B's, so a run's output is stable.
    /// </summary>
    public static class ScanSetBatch
    {
        public static ScanSetResult Run(string folderA, string folderB, ScanSetOptions options,
            Action<string>? progress = null, CancellationToken cancellationToken = default)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            if (!Directory.Exists(folderA)) throw new DirectoryNotFoundException(folderA);
            if (!Directory.Exists(folderB)) throw new DirectoryNotFoundException(folderB);
            options.Comparison.Validate();
            var clock = Stopwatch.StartNew();

            var (a, filesA, unreadableA) = ProfileBatch.ReadScans(folderA, options.ExcludeFolderPattern, progress, options.FixesA,
                options.Comparison.DepthOffsets, offsetProfiles: false);
            cancellationToken.ThrowIfCancellationRequested();
            var (b, filesB, unreadableB) = ProfileBatch.ReadScans(folderB, options.ExcludeFolderPattern, progress, options.FixesB,
                options.Comparison.DepthOffsets, offsetProfiles: false);
            progress?.Invoke($"A: {a.Count} scans in {filesA} files; B: {b.Count} scans in {filesB} files; pairing");

            var (pairs, unmatchedA, unmatchedB) = Pair(a, b);
            // PM2: each set's session centres, so each side is measured about its own tank setup.
            var (centresA, centresB) = (ProfileBatch.SessionCentres(a), ProfileBatch.SessionCentres(b));
            var (fallsA, fallsB) = (WedgeAngle.SessionFalls(a), WedgeAngle.SessionFalls(b));   // PM4
            progress?.Invoke($"{pairs.Count} pairs; {unmatchedA.Count} reference and {unmatchedB.Count} evaluated scans unpaired");

            var checks = new ConcurrentDictionary<ScanRef, ScanHeaderCheckResult>(ReferenceEqualityComparer.Instance);
            ScanHeaderCheckResult Check(ScanRef s) => checks.GetOrAdd(s, x => ScanHeaderCheck.Check(x.Profile));
            var rows = new ConcurrentBag<ScanSetPairRow>();
            int done = 0;
            Parallel.ForEach(pairs, new ParallelOptions { CancellationToken = cancellationToken }, pair =>
            {
                ProfileComparisonResult? result = null;
                string? failure = null;
                try
                {
                    result = ProfileComparison.Compare(pair.A.Profile, pair.B.Profile, options.Comparison, fallsA.GetValueOrDefault(pair.A), fallsB.GetValueOrDefault(pair.B));
                    result = ProfileComparison.Centred(result, centresA.GetValueOrDefault(pair.A).CentreMm, centresB.GetValueOrDefault(pair.B).CentreMm);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException) { failure = ex.Message; }
                rows.Add(new ScanSetPairRow(pair.A, pair.B, pair.Candidates, result, failure) { HeaderCheckA = Check(pair.A), HeaderCheckB = Check(pair.B) });
                int n = Interlocked.Increment(ref done);
                if (n % 50 == 0 || n == pairs.Count) progress?.Invoke($"{n} of {pairs.Count} pairs compared");
            });

            return new ScanSetResult
            {
                Rows = rows.OrderBy(r => r.A.File, NaturalOrder.Comparer).ThenBy(r => r.A.Number, NaturalOrder.Comparer)
                    .ThenBy(r => r.B.File, NaturalOrder.Comparer).ThenBy(r => r.B.Number, NaturalOrder.Comparer).ToArray(),
                UnmatchedA = unmatchedA.Select(u => u with { HeaderCheck = Check(u.Scan) }).ToArray(),
                UnmatchedB = unmatchedB.Select(u => u with { HeaderCheck = Check(u.Scan) }).ToArray(),
                UnreadableA = unreadableA,
                UnreadableB = unreadableB,
                ScansA = a.Count,
                ScansB = b.Count,
                FilesA = filesA,
                FilesB = filesB,
                Elapsed = clock.Elapsed,
                RepeatsA = RepeatedScans.Find(a),
                RepeatsB = RepeatedScans.Find(b),
                UnusedFixesA = options.FixesA?.Unused(folderA, a) ?? Array.Empty<(string, string)>(),
                UnusedFixesB = options.FixesB?.Unused(folderB, b) ?? Array.Empty<(string, string)>(),
            };
        }

        /// <summary>The rows left when others are taken out: a reference scan's candidates count only its pairs still here.</summary>
        internal static IReadOnlyList<ScanSetPairRow> Recount(IEnumerable<ScanSetPairRow> left, IEnumerable<ScanSetPairRow> takenOut)
        {
            var fewer = takenOut.GroupBy(r => r.A, ReferenceEqualityComparer.Instance).ToDictionary(g => g.Key!, g => g.Count(), ReferenceEqualityComparer.Instance);
            return left.Select(r => fewer.TryGetValue(r.A, out int n) ? r with { Candidates = r.Candidates - n } : r).ToArray();
        }

        /// <summary>
        /// Every A scan with every B scan of the same beam and curve, how many B scans each A scan had, and the scans of
        /// either set that nothing pairs with, each with the reason.
        /// </summary>
        public static (IReadOnlyList<(ScanRef A, ScanRef B, int Candidates)> Pairs, IReadOnlyList<UnmatchedScan> UnmatchedA,
            IReadOnlyList<UnmatchedScan> UnmatchedB) Pair(IReadOnlyList<ScanRef> a, IReadOnlyList<ScanRef> b)
        {
            if (a is null) throw new ArgumentNullException(nameof(a));
            if (b is null) throw new ArgumentNullException(nameof(b));
            var keys = new Dictionary<ScanRef, PairKey>(ReferenceEqualityComparer.Instance);
            foreach (var s in a.Concat(b)) keys[s] = PairKey.Of(s.Profile);
            var byKey = b.ToLookup(s => keys[s]);
            var keysB = b.Select(s => keys[s]).ToHashSet();
            var keysA = a.Select(s => keys[s]).ToHashSet();
            var pairs = new List<(ScanRef, ScanRef, int)>();
            var unmatchedA = new List<UnmatchedScan>();
            foreach (var s in a)
            {
                var candidates = byKey[keys[s]].ToArray();
                if (candidates.Length == 0)
                    unmatchedA.Add(new UnmatchedScan(s, Why(s, keysB, "evaluated")));
                foreach (var c in candidates) pairs.Add((s, c, candidates.Length));
            }
            var unmatchedB = b.Where(s => !keysA.Contains(keys[s]))
                .Select(s => new UnmatchedScan(s, Why(s, keysA, "reference"))).ToArray();
            return (pairs, unmatchedA, unmatchedB);

            string Why(ScanRef s, HashSet<PairKey> others, string other)
            {
                var key = keys[s];
                string why = others.Any(o => o.Beam == key.Beam && o.Scan == key.Scan)
                    ? $"the {other} set measured this curve only with the wedge {(key.WedgeDirection == "IN" ? "OUT" : key.WedgeDirection == "OUT" ? "IN" : "IN or OUT, which this scan doesn't say")}"
                    : others.Any(o => o.Beam == key.Beam)
                    ? $"the {other} set measured this beam but not this curve ({s.Profile.Scan})"
                    : $"the {other} set has no scan of this beam ({s.Profile.Beam})" + Nearest(key.Beam, others.Select(o => o.Beam).Distinct(), other);
                return why + (s.ReadNotes is { } note ? "; " + note : "");
            }
        }

        /// <summary>
        /// What two scans must share to pair: the beam and the curve, with a wedge angle or off-axis position the file
        /// leaves out read as 0, and the wedge's IN or OUT for a profile along it. A depth dose, or a profile across the
        /// wedge, is the same either way.
        /// </summary>
        internal sealed record PairKey(BeamKey Beam, ScanKey Scan, string? WedgeDirection)
        {
            public static PairKey Of(Profile p)
            {
                var (b, s) = (p.Beam, p.Scan);
                double wedge = b.Modality == Modality.Photon ? b.WedgeAngleDegrees ?? 0 : 0;
                var beam = new BeamKey(b.Modality, b.Energy, b.IsFff, b.FieldInplane, b.FieldCrossplane, b.Ssd, b.GantryAngleDegrees,
                    b.CollimatorAngleDegrees, wedge);
                var zero = Distance.FromMillimetres(0);
                var scan = new ScanKey(s.CurveType, s.Depth, s.OffAxisInplane ?? zero, s.OffAxisCrossplane ?? zero, s.ScanAngleDegrees)
                    { DepthOffsetMm = s.DepthOffsetMm };
                return new PairKey(beam, scan, wedge > 0 && WedgeAngle.RunsAlong(s.CurveType, b.CollimatorAngleDegrees)
                    ? ScanDoseMatching.FromScan(p).Setup?.WedgeDirection : null);
            }
        }

        /// <summary>
        /// What sets this beam apart from the other set's nearest one, for a reason that says why nothing paired: "; the reference
        /// set has it at SSD 1000 mm, not 950 mm". Nearest is the fewest differences, of the beams with the same modality,
        /// energy and filter; blank when there's none.
        /// </summary>
        private static string Nearest(BeamKey beam, IEnumerable<BeamKey> others, string other)
        {
            var best = others.Where(o => o.Modality == beam.Modality && o.Energy == beam.Energy && o.IsFff == beam.IsFff)
                .Select(o => Differences(beam, o)).Where(d => d.Count > 0).OrderBy(d => d.Count).FirstOrDefault();
            return best is null ? "" : $"; the {other} set has it {string.Join(" and ", best)}";
        }

        private static List<string> Differences(BeamKey mine, BeamKey theirs)
        {
            var d = new List<string>();
            void Add<T>(string name, T? a, T? b, Func<T, string> say) where T : struct
            {
                if (!Nullable.Equals(a, b)) d.Add($"{(b is { } t ? say(t) : "no " + name)}, not {(a is { } m ? say(m) : "none")}");
            }
            string Mm(Distance x) => FormattableString.Invariant($"{x.Millimetres:0.#} mm");
            string Deg(double x) => FormattableString.Invariant($"{x:0.#}°");
            Add("field crossplane", mine.FieldCrossplane, theirs.FieldCrossplane, x => "crossplane field " + Mm(x));
            Add("field inplane", mine.FieldInplane, theirs.FieldInplane, x => "inplane field " + Mm(x));
            Add("SSD", mine.Ssd, theirs.Ssd, x => "at SSD " + Mm(x));
            Add("gantry angle", mine.GantryAngleDegrees, theirs.GantryAngleDegrees, x => "at gantry " + Deg(x));
            Add("collimator angle", mine.CollimatorAngleDegrees, theirs.CollimatorAngleDegrees, x => "at collimator " + Deg(x));
            Add("wedge", mine.WedgeAngleDegrees, theirs.WedgeAngleDegrees, x => x > 0 ? "with wedge " + Deg(x) : "open");
            return d;
        }
    }
}
