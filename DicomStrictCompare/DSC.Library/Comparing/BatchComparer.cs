using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using DSC.Library.Gamma;
using DSC.Library.Matching;
using DSC.Library.Profiles;

namespace DSC.Library.Comparing
{
    /// <summary>
    /// The result of comparing one pair, kept as an object.
    /// <para>
    /// Retained rather than rendered, because crcrewso wants an interface that can swap between and
    /// compare multiple comparisons (backlog D15) and that is only possible if a comparison's result
    /// survives being computed. It carries what it was given as well as what it found, so it can be
    /// re-rendered, re-tabulated or re-sorted without being recomputed - and so a number in a report
    /// can be traced back to the two files that produced it.
    /// </para>
    /// </summary>
    public sealed record ComparisonOutcome
    {
        public DoseMatchKey Key { get; }
        public string SourcePath { get; }
        public string TargetPath { get; }

        /// <summary>The parameters used, so the result can say what question it answered.</summary>
        public Dta Dta { get; }

        /// <summary>Whether the dose-difference criterion was a fraction of the global reference dose or of the reference dose at each point (local).</summary>
        public bool Global { get; }

        /// <summary>
        /// The counts. For a gamma comparison, <c>TotalCompared</c> is the number of reference points
        /// analyzed and <c>TotalFailed</c> those with gamma above 1, so a gamma row reads like a DTA row.
        /// </summary>
        public SingleComparison? Comparison { get; }

        /// <summary>
        /// The gamma result when the comparison was a gamma one; null for the strict engine. Its per-point values are
        /// dropped unless <see cref="BatchComparer.KeepGammaValues"/> is set.
        /// </summary>
        public GammaResult? Gamma { get; }

        /// <summary>Why this pair produced no comparison, when it did not. Null on success.</summary>
        public string? Failure { get; }

        public TimeSpan Elapsed { get; }

        /// <summary>Which comparer produced this (<see cref="DoseComparer.Description"/>), so a number can be traced to its engine.</summary>
        public string Comparer { get; }

        /// <summary>The maximum the threshold and global tolerance were fractions of, and why; null for failures.</summary>
        public ReferenceMaximum? Maximum { get; }

        /// <summary>Each dose's field edges against its own plan's jaws (Checks.JawEdgeCheck); null for failures.</summary>
        public Checks.JawEdgeResult? SourceEdges { get; init; }
        public Checks.JawEdgeResult? TargetEdges { get; init; }

        /// <summary>The two edge checks as one line: "agree", the disagreements, or why not checked.</summary>
        public string EdgeCheck => Succeeded ? Checks.JawEdgeCheck.Describe(SourceEdges, TargetEdges) : "";

        /// <summary>The fraction of the target's voxels read from disk, with <see cref="BatchComparer.PartialTargetReads"/>; null for a full read.</summary>
        public double? TargetFractionRead { get; init; }

        /// <summary>
        /// The two grids were byte identical (same geometry, every dose the same bits), so no engine ran: every criterion
        /// passes with every voxel counted as compared (crcrewso, 2026-11-29).
        /// </summary>
        public bool Identical { get; init; }

        /// <summary>Which of <see cref="BatchComparer.CompareMany"/>'s criteria this row answers; 0 for a single-criterion batch.</summary>
        public int CriterionIndex { get; init; }
        /// <summary>
        /// How many pairs shared this key: 1, or the pairings of an ambiguous key, of which this is the worst at this
        /// criterion (highest % failed, then most failed; a failure is worst of all).
        /// </summary>
        public int Candidates { get; init; } = 1;

        /// <summary>What the evaluated dose was multiplied by before comparing: 1, or the MU ratio (DM3).</summary>
        public double DoseScale { get; init; } = 1;

        /// <summary>Monitor units of each side where the plans supplied them. Applied only through <see cref="DoseScale"/>.</summary>
        public double? ReferenceMonitorUnits { get; }
        public double? EvaluatedMonitorUnits { get; }

        internal ComparisonOutcome(
            DoseMatchKey key,
            string sourcePath,
            string targetPath,
            Dta dta,
            bool global,
            SingleComparison? comparison,
            string? failure,
            TimeSpan elapsed,
            double? sourceMonitorUnits,
            double? targetMonitorUnits,
            GammaResult? gamma = null,
            string comparer = "",
            ReferenceMaximum? maximum = null)
        {
            Comparer = comparer;
            Maximum = maximum;
            Key = key;
            SourcePath = sourcePath;
            TargetPath = targetPath;
            Dta = dta;
            Global = global;
            Comparison = comparison;
            Gamma = gamma;
            Failure = failure;
            Elapsed = elapsed;
            ReferenceMonitorUnits = sourceMonitorUnits;
            EvaluatedMonitorUnits = targetMonitorUnits;
        }

        public bool IsGamma => Gamma is not null || Dta.Algorithm == Dta.ComparisonTest.gamma;

        public bool Succeeded => Comparison is not null;

        /// <summary>Percent of evaluated points that failed, or null when the comparison did not run.</summary>
        public double? PercentFailed =>
            Comparison is { TotalCompared: > 0 } c ? 100.0 * c.TotalFailed / c.TotalCompared : null;

        public override string ToString() => Succeeded
            ? $"{Key}: {PercentFailed:0.00}% failed of {Comparison!.TotalCompared:N0} ({Elapsed.TotalSeconds:0.0}s)"
            : $"{Key}: {Failure}";
    }

    /// <summary>Which beams a criterion compares, by the source plan's RadiationType (crcrewso, 2026-11-15).</summary>
    public enum BeamsCompared { Both, Photon, Electron }

    /// <summary>
    /// One criterion for <see cref="BatchComparer.CompareMany"/>: the strict DTA rules, or gamma when
    /// <see cref="Gamma"/> is set. A pair whose source has no plan, so no known RadiationType, is compared only by
    /// <see cref="BeamsCompared.Both"/> criteria.
    /// </summary>
    public sealed record Criterion(Dta Dta, bool Global, GammaOptions? Gamma = null, BeamsCompared AppliesTo = BeamsCompared.Both)
    {
        public static Criterion ForGamma(GammaOptions options, BeamsCompared appliesTo = BeamsCompared.Both) =>
            new(BatchComparer.DtaFor(options), !options.LocalGamma, options, appliesTo);

        public bool AppliesToBeam(Results.DICOM.RTPlanBeam? beam) => AppliesTo == BeamsCompared.Both
            || string.Equals(beam?.RadiationType, AppliesTo.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The outcome of a whole batch.</summary>
    public sealed class BatchComparisonResult
    {
        public IReadOnlyList<ComparisonOutcome> Outcomes { get; }
        public TimeSpan Elapsed { get; }
        public int DegreeOfParallelism { get; }

        /// <summary>The read queue the batch ran with, after the memory cap (<see cref="BatchComparer.QueueThatFits"/>); null without one.</summary>
        public BatchComparer.ReadQueue? Queue { get; }

        /// <summary>Readers the read queue ran with; null without a queue.</summary>
        public int? Readers => Queue?.Readers;

        internal BatchComparisonResult(
            IReadOnlyList<ComparisonOutcome> outcomes, TimeSpan elapsed, int degreeOfParallelism, BatchComparer.ReadQueue? queue = null)
        {
            Outcomes = outcomes;
            Elapsed = elapsed;
            DegreeOfParallelism = degreeOfParallelism;
            Queue = queue;
        }

        public IEnumerable<ComparisonOutcome> Succeeded => Outcomes.Where(o => o.Succeeded);
        public IEnumerable<ComparisonOutcome> Failed => Outcomes.Where(o => !o.Succeeded);

        public override string ToString() =>
            $"{Succeeded.Count()} of {Outcomes.Count} compared in {Elapsed.TotalSeconds:0.0}s "
            + $"at parallelism {DegreeOfParallelism}"
            + (Queue is { } q ? $", {q.Readers} reader(s), {q.PairsHeld} pair(s) held" : "");
    }

    /// <summary>
    /// Runs a batch of matched pairs, one pair per task.
    /// <para>
    /// This is the parallelism <c>decisions/2026-10-02-comparison-rules.md</c> item 7 asked for:
    /// <i>"Parallelization should be handled by batching comparisons, not by trying to expedite a
    /// single file comparison."</i> Measured 2026-11-08, a single comparison runs at about 1.1M
    /// points per second with a 2 mm DTA and takes some 2.6 seconds on an 8.08M-voxel grid - so a
    /// batch of twenty-six is minutes of work that the decision already permits spreading across
    /// cores, and nothing was doing so.
    /// </para>
    /// <para>
    /// <b>Memory is the limit, not cores.</b> Each comparison holds two grids, 61 MB each as doubles
    /// for the reference files, so eight in flight is about a gigabyte. The default degree of
    /// parallelism is therefore conservative and the grids are loaded inside the task and released
    /// when it ends, rather than all being read up front.
    /// </para>
    /// <para>Diagram: design/data-flow.md, section 2.</para>
    /// </summary>
    public sealed class BatchComparer
    {
        private readonly Func<string, DoseMatrixOptimal> _load;
        private readonly PooledLoader? _pooledLoad;
        private readonly DoseComparer _mathematics;

        /// <summary>A loader that takes its voxel array from a pool, such as <see cref="Results.DICOM.DoseGridReader.ReadRented"/>.</summary>
        public delegate DoseMatrixOptimal PooledLoader(string path, Func<int, double[]> rent);

        /// <param name="load">
        /// Loads a grid from a path. Injected so a caller can choose its reader - this library's own
        /// or EvilDICOM - and so tests can supply small grids.
        /// </param>
        /// <param name="mathematics">The comparison engine, usually from <see cref="DoseComparers.Create"/>. Defaults to
        /// <see cref="HandWrittenComparer"/>, so no one's numbers change unless they choose another.</param>
        public BatchComparer(Func<string, DoseMatrixOptimal> load, DoseComparer? mathematics = null)
        {
            _load = load ?? throw new ArgumentNullException(nameof(load));
            _mathematics = mathematics ?? new HandWrittenComparer();
        }

        /// <summary>
        /// Loads through a pool: each pair's grids go back to a <see cref="GridPool"/> once it is compared, and later
        /// pairs reuse them rather than allocating (WC2: the GC reclaims large grids too lazily for many pairs at once).
        /// </summary>
        public BatchComparer(PooledLoader load, DoseComparer? mathematics = null)
            : this(path => (load ?? throw new ArgumentNullException(nameof(load)))(path, n => new double[n]), mathematics)
        {
            _pooledLoad = load;
        }

        /// <summary>The last batch's pool, when loading through one; for diagnostics.</summary>
        public GridPool? Pool { get; private set; }

        /// <summary>
        /// Read only the target voxels the pair's criteria and the edge check use (<see cref="OpenTarget"/>), when
        /// none of its criteria is gamma, which checks and flips the whole evaluation grid. Off by default; the counts
        /// are the same either way.
        /// </summary>
        public bool PartialTargetReads { get; init; }

        /// <summary>
        /// Compare each pair's two grids byte for byte as it is read, and skip the engines for an identical pair: its
        /// criteria pass with every voxel compared and none failed. On by default; off runs every engine, as before
        /// 2026-11-29. With <see cref="PartialTargetReads"/>, a target that matches wherever it was read is read whole
        /// and checked again, so only pairs that look identical pay for the full read.
        /// </summary>
        public bool SkipIdenticalPairs { get; init; } = true;

        /// <summary>Same geometry (<see cref="GridAlignment"/> comes first) and the same doses, bit for bit: what <see cref="SkipIdenticalPairs"/> tests.</summary>
        public static bool AreIdentical(DoseMatrixOptimal source, DoseMatrixOptimal target) =>
            source.CompareDimensions(target)
            && MemoryMarshal.AsBytes(source.DoseValues.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(target.DoseValues.AsSpan()));

        /// <summary>
        /// Whether a partly read target equals the source on every row read (rows are read whole along x, and an unread
        /// voxel holds <see cref="Results.DICOM.DoseGridReader.PartialDoseGrid.Unread"/>). False when nothing was read.
        /// </summary>
        internal static bool ReadRowsMatch(DoseMatrixOptimal source, DoseMatrixOptimal target)
        {
            if (!source.CompareDimensions(target)) return false;
            int nx = target.DimensionX, rows = target.DimensionY * target.DimensionZ;
            var s = source.DoseValues.AsSpan();
            var t = target.DoseValues.AsSpan();
            bool any = false;
            for (int r = 0; r < rows; r++)
            {
                int i = r * nx;
                if (t[i] == Results.DICOM.DoseGridReader.PartialDoseGrid.Unread) continue;
                if (!MemoryMarshal.AsBytes(s.Slice(i, nx)).SequenceEqual(MemoryMarshal.AsBytes(t.Slice(i, nx)))) return false;
                any = true;
            }
            return any;
        }

        /// <summary>
        /// Opens a target and reads the rows that matter, the lowest useful region (crcrewso, 2026-11-15): every
        /// criterion's reads, from its threshold box and the source (<see cref="Gpu.GpuTables.Reads"/>), and the rows
        /// <see cref="Checks.JawEdgeCheck"/> reads for the target's beam. Should a criterion
        /// ever read past a grid's edge, the target is read whole.
        /// </summary>
        public static DSC.Library.Results.DICOM.DoseGridReader.PartialDoseGrid OpenTarget(string path, DoseMatrixOptimal source,
            IEnumerable<ComparisonRun> runs, Results.DICOM.RTPlanBeam? targetBeam, Func<int, double[]>? rent = null)
        {
            var partial = Results.DICOM.DoseGridReader.Open(path, rent);
            try
            {
                partial.AlignTo(source);
                var g = partial.Grid;
                int z0 = int.MaxValue, z1 = int.MinValue, y0 = int.MaxValue, y1 = int.MinValue;
                bool whole = false;
                foreach (var run in runs)
                {
                    var setup = ComparisonSetup.For(source, g, run.Dta, run.Global, true, run.ReferenceMaximum);
                    if (Gpu.GpuTables.Reads(setup) is not { } r) continue;
                    if (r.TLo.X < 0 || r.TLo.Y < 0 || r.TLo.Z < 0 || r.THi.X > g.DimensionX - 1 || r.THi.Y > g.DimensionY - 1 || r.THi.Z > g.DimensionZ - 1)
                        whole = true;
                    z0 = Math.Min(z0, r.TLo.Z); z1 = Math.Max(z1, r.THi.Z);
                    y0 = Math.Min(y0, r.TLo.Y); y1 = Math.Max(y1, r.THi.Y);
                }
                if (whole) partial.ReadAll();
                else if (z0 <= z1) partial.ReadRows(z0, z1, y0, y1);
                if (Checks.JawEdgeCheck.DepthRows(g, targetBeam, partial.ReadPlane) is { } rows)
                    partial.ReadRows(0, g.DimensionZ - 1, rows.Y0, rows.Y1);
                return partial;
            }
            catch { partial.Dispose(); throw; }
        }

        /// <summary>
        /// Four is the default rather than the core count, because the
        /// constraint here is memory and not cores: at 61 MB per grid and two grids per comparison,
        /// a sixteen-core machine would try to hold about two gigabytes of dose.
        /// </summary>
        public static int DefaultDegreeOfParallelism => Math.Min(4, CpuTopology.PhysicalCores);

        /// <summary>
        /// How many pairs to run at once when none is set: as many as half the free memory holds, the largest pair's
        /// two grids at 8 bytes a voxel (from the headers), up to the thread budget (by default the physical core count, SMT siblings ignored). Comparers that already use the cores
        /// within a pair (multi-thread, GPU) get at most 2, so one pair loads while another compares. With a gamma
        /// criterion a pair counts gamma's working memory too, and with a read queue the workers leave room for one
        /// reader and the held pairs.
        /// <para>
        /// Measured 2026-11-14 to 15: a fixed 4 ran a 31 GB machine out of memory on 1 mm grids, and with the box a
        /// single pair needs little beyond its two grids.
        /// </para>
        /// </summary>
        public static int PairsAtOnce(IReadOnlyCollection<MatchedDosePair> pairs, DoseComparer comparer, long? availableBytes = null, int? threads = null,
            bool gamma = false, ReadQueue? queue = null)
        {
            int cores = Math.Max(1, threads ?? CpuTopology.PhysicalCores);
            if (pairs.Count == 0) return 1;
            int? fit = PairsThatFit(pairs, availableBytes, gamma);
            // A read queue needs at least one reader and its held pairs beside the workers (QueueThatFits).
            int reserve = queue is not null && fit >= 3 ? 1 + Math.Max(1, queue.PairsHeld) : 0;
            int byMemory = fit is int f ? f - reserve : cores;
            int cap = comparer is HandWrittenComparer or SingleThreadComparer ? cores : Math.Min(2, cores);
            return Math.Max(1, Math.Min(Math.Min(byMemory, cap), pairs.Count));
        }

        /// <summary>
        /// What gamma allocates per reference voxel beyond the pair's grids: the working gamma (8 bytes), the analyzed
        /// indices (up to 4) and flags (1). Not counted: a 1D or 2D evaluation's perpendicular distances (8) and a
        /// copy of an evaluation grid whose axis descends, which Eclipse's 3D doses don't need.
        /// </summary>
        public const int GammaBytesPerVoxel = 13;

        /// <summary>A loaded pair's bytes: both grids in doubles, plus gamma's working memory when there's a gamma criterion.</summary>
        public static long PairBytes(MatchedDosePair pair, bool gamma)
        {
            long source = pair.Source.Dose.DeclaredVoxelCount ?? 0, target = pair.Target.Dose.DeclaredVoxelCount ?? 0;
            return (source + target) * sizeof(double) + (gamma ? source * GammaBytesPerVoxel : 0);
        }

        /// <summary>
        /// How many loaded pairs half the free memory holds, at the largest pair (<see cref="PairBytes"/>, from the
        /// headers); null when the headers don't say.
        /// </summary>
        public static int? PairsThatFit(IReadOnlyCollection<MatchedDosePair> pairs, long? availableBytes = null, bool gamma = false)
        {
            if (pairs.Count == 0) return null;
            long largest = pairs.Max(p => PairBytes(p, gamma));
            long budget = (availableBytes ?? FreeMemory.Bytes()) / 2;
            return largest > 0 ? (int)Math.Clamp(budget / largest, 1, int.MaxValue) : null;
        }

        /// <summary>
        /// The read queue that fits beside the workers: readers, held pairs and workers each hold a loaded pair, so
        /// together they stay within <see cref="PairsThatFit"/>. One reader and the held pairs come first, then more
        /// readers, up to what was asked. Null when fewer than two pairs fit beside the workers: each worker then reads
        /// its own pair. As asked when the headers don't say.
        /// </summary>
        public static ReadQueue? QueueThatFits(IReadOnlyCollection<MatchedDosePair> pairs, ReadQueue queue, int workers,
            long? availableBytes = null, bool gamma = false)
        {
            var asked = new ReadQueue(Math.Max(1, queue.Readers), Math.Max(1, queue.PairsHeld));
            if (PairsThatFit(pairs, availableBytes, gamma) is not int fit) return asked;
            int room = fit - workers;
            if (room < 2) return null;
            int held = Math.Min(asked.PairsHeld, room - 1);
            return new ReadQueue(Math.Clamp(room - held, 1, asked.Readers), held);
        }

        /// <summary>One criterion over the batch; see <see cref="CompareMany"/>.</summary>
        public BatchComparisonResult Compare(
            IEnumerable<MatchedDosePair> pairs,
            Dta dta,
            bool global = true,
            int? degreeOfParallelism = null,
            CancellationToken cancellation = default,
            MaximumKind maximum = MaximumKind.GlobalMax)
        {
            if (dta is null) throw new ArgumentNullException(nameof(dta));
            return CompareMany(pairs, new[] { new Criterion(dta, global) }, degreeOfParallelism, cancellation, maximum);
        }

        /// <summary>
        /// The same batch with the gamma index (<see cref="GammaShell"/>) in place of the strict engine.
        /// <para>
        /// Each pair's gamma already runs its reference points in parallel, so the pairs run with the
        /// given degree and each gamma gets the remaining cores; the default is still memory-led. The
        /// outcome's counts are reference points analyzed and points with gamma above 1, so the row
        /// reads like a DTA row; the outcome keeps the <see cref="GammaResult"/>, without its values unless
        /// <see cref="KeepGammaValues"/> is set.
        /// </para>
        /// </summary>
        public BatchComparisonResult CompareGamma(
            IEnumerable<MatchedDosePair> pairs,
            GammaOptions options,
            int? degreeOfParallelism = null,
            CancellationToken cancellation = default,
            MaximumKind maximum = MaximumKind.GlobalMax)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            return CompareMany(pairs, new[] { Criterion.ForGamma(options) }, degreeOfParallelism, cancellation, maximum);
        }

        /// <summary>
        /// Every criterion over the batch, <b>loading each pair once</b>: its grids, Max and edge checks serve all
        /// the criteria, the DTA ones go to the comparer together (<see cref="DoseComparer.CompareAll"/>, one GPU
        /// upload per pair), and the gamma ones run on the same grids. A criterion that does not apply to a pair's
        /// beam (<see cref="Criterion.AppliesTo"/>) produces no row for it. Outcomes are ordered by key, then
        /// criterion. <see cref="ComparisonOutcome.Elapsed"/> is the pair's whole time, shared by its rows.
        /// </summary>
        public BatchComparisonResult CompareMany(
            IEnumerable<MatchedDosePair> pairs,
            IReadOnlyList<Criterion> criteria,
            int? degreeOfParallelism = null,
            CancellationToken cancellation = default,
            MaximumKind maximum = MaximumKind.GlobalMax)
        {
            if (pairs is null) throw new ArgumentNullException(nameof(pairs));
            if (criteria is null) throw new ArgumentNullException(nameof(criteria));
            foreach (var c in criteria) c.Gamma?.Validate();

            // Pairs that share a reference stand together, so it's read once and kept only while they last (FX36).
            var work = pairs.GroupBy(p => p.Source.Dose.SourcePath, StringComparer.Ordinal).SelectMany(g => g).ToArray();
            bool anyDta = criteria.Any(c => c.Gamma is null), anyGamma = !criteria.All(c => c.Gamma is null);
            int threadBudget = Math.Max(1, Threads ?? CpuTopology.PhysicalCores);
            long free = FreeMemory.Bytes();
            int parallelism = Math.Max(1, degreeOfParallelism
                ?? PairsAtOnce(work, anyDta ? _mathematics : new HandWrittenComparer(), free, threadBudget, anyGamma, Queue));
            var queueUsed = Queue is null ? null : QueueThatFits(work, Queue, parallelism, free, anyGamma);
            int perGamma = Math.Max(1, threadBudget / parallelism);
            var outcomes = new ConcurrentBag<ComparisonOutcome>();
            var batch = Stopwatch.StartNew();
            // Room for every pair that can be loaded at once: workers, held pairs and readers.
            long largestPair = work.Length == 0 ? 0 : work.Max(p => PairBytes(p, gamma: false));
            var pool = Pool = _pooledLoad is null ? null
                : new GridPool(largestPair * (parallelism + (queueUsed is { } shape ? shape.PairsHeld + shape.Readers : 0)));

            var references = new SharedReferences(work, pool);

            // Dedicated threads rather than the pool, so a worker can be pinned. A comparer that runs on one thread
            // gets one worker per core; pinned only if CpuTopology.PinByDefault says so (by default the OS places them).
            var cores = CpuTopology.Cores;
            bool pin = CpuTopology.PinByDefault && _mathematics is HandWrittenComparer or SingleThreadComparer
                       && parallelism > 1 && parallelism <= cores.Count;
            var threads = new List<Thread>();
            Exception? error = null;
            // Cancelled by the caller, or by an unexpected error in any thread, so no reader waits on a queue nobody empties.
            using var abort = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            var token = abort.Token;
            void Start(string name, Action body) => threads.Add(new Thread(() =>
            {
                try { body(); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception ex) { Interlocked.CompareExchange(ref error, ex, null); abort.Cancel(); }
            }) { IsBackground = true, Name = name });
            // An ambiguous key's pairings are held until the last is compared, then only the worst per criterion is kept.
            var candidates = work.GroupBy(p => p.Key).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g.Count());
            var held = new Dictionary<DoseMatchKey, List<ComparisonOutcome[]>>();
            void Keep(IEnumerable<ComparisonOutcome> rows)
            {
                var pair = rows.ToArray();
                if (pair.Length > 0 && candidates.TryGetValue(pair[0].Key, out int n))
                {
                    lock (held)
                    {
                        if (!held.TryGetValue(pair[0].Key, out var group)) held[pair[0].Key] = group = new();
                        group.Add(pair);
                        if (group.Count < n) return;
                        pair = WorstOf(group, n);
                    }
                }
                foreach (var o in pair) outcomes.Add(o);
                if (pair.Length > 0) PairDone?.Invoke(pair);
            }

            void Finish(Loaded loaded)
            {
                try { Keep(Evaluate(loaded, criteria, perGamma, token)); }
                finally
                {
                    // Nothing in a pair's outcomes refers to its grids, so they can be reused.
                    references.Done(loaded.Pair);
                    pool?.Return(loaded.Target?.DoseValues);
                }
            }

            int next = -1;
            if (queueUsed is null)
            {
                // Each worker reads a pair, then compares it.
                for (int w = 0; w < parallelism; w++)
                {
                    int worker = w;
                    Start($"DSC pair {w}", () =>
                    {
                        if (pin) CpuTopology.PinCurrentThread(cores[worker]);
                        for (int i; (i = Interlocked.Increment(ref next)) < work.Length && !token.IsCancellationRequested;)
                            Finish(Load(work[i], criteria, maximum, references, pool, token));
                    });
                }
            }
            else
            {
                // Readers fill a bounded queue of loaded pairs; workers compare them (the read queue, 2026-11-15).
                var queue = Channel.CreateBounded<Loaded>(new BoundedChannelOptions(queueUsed.PairsHeld) { FullMode = BoundedChannelFullMode.Wait });
                int readersLeft = queueUsed.Readers;
                for (int r = 0; r < queueUsed.Readers; r++)
                    Start($"DSC reader {r}", () =>
                    {
                        try
                        {
                            for (int i; (i = Interlocked.Increment(ref next)) < work.Length && !token.IsCancellationRequested;)
                                queue.Writer.WriteAsync(Load(work[i], criteria, maximum, references, pool, token), token).AsTask().GetAwaiter().GetResult();
                        }
                        finally { if (Interlocked.Decrement(ref readersLeft) == 0) queue.Writer.TryComplete(); }
                    });
                for (int w = 0; w < parallelism; w++)
                {
                    int worker = w;
                    Start($"DSC pair {w}", () =>
                    {
                        if (pin) CpuTopology.PinCurrentThread(cores[worker]);
                        while (queue.Reader.WaitToReadAsync(token).AsTask().GetAwaiter().GetResult())
                            while (queue.Reader.TryRead(out var loaded))
                                Finish(loaded);
                    });
                }
            }
            foreach (var t in threads) t.Start();
            foreach (var t in threads) t.Join();
            cancellation.ThrowIfCancellationRequested();
            if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();

            batch.Stop();
            // A stable order, so two runs of the same batch produce the same report.
            var ordered = outcomes
                .OrderBy(o => o.Key.ToString(), StringComparer.Ordinal)
                .ThenBy(o => o.CriterionIndex)
                .ToArray();
            return new BatchComparisonResult(ordered, batch.Elapsed, parallelism, queueUsed);
        }

        /// <summary>
        /// The worst of an ambiguous key's pairings at each criterion (crcrewso, 2026-11-16: "both comparisons should be
        /// made and the worst should be kept"): a failure first, then the highest % failed, then the most failed points;
        /// file paths break a remaining tie so the choice is the same every run.
        /// </summary>
        internal static ComparisonOutcome[] WorstOf(IEnumerable<ComparisonOutcome[]> pairings, int candidates) =>
            pairings.SelectMany(p => p)
                .GroupBy(o => o.CriterionIndex)
                .Select(g => g
                    .OrderByDescending(o => o.Failure is not null)
                    .ThenByDescending(o => o.PercentFailed ?? double.NegativeInfinity)
                    .ThenByDescending(o => o.Comparison?.TotalFailed ?? 0)
                    .ThenBy(o => o.SourcePath, StringComparer.Ordinal)
                    .ThenBy(o => o.TargetPath, StringComparer.Ordinal)
                    .First() with { Candidates = candidates })
                .OrderBy(o => o.CriterionIndex)
                .ToArray();

        /// <summary>
        /// Reading ahead: <see cref="Readers"/> threads read pairs into a queue that holds up to <see cref="PairsHeld"/>
        /// loaded pairs, while the workers compare. Up to Readers + PairsHeld + workers pairs are in memory at once,
        /// so a batch trims them to fit (<see cref="QueueThatFits"/>).
        /// </summary>
        public sealed record ReadQueue(int Readers, int PairsHeld);

        /// <summary>Read ahead with a queue; null (the default) has each worker read its own pair, then compare it.</summary>
        public ReadQueue? Queue { get; init; }

        /// <summary>
        /// Keep each gamma result's per-point values (one double per reference voxel) on its outcome. Off by default,
        /// since outcomes last the session and the GUIs read only the counts and maximum.
        /// </summary>
        public bool KeepGammaValues { get; init; }

        /// <summary>
        /// A graphics card for the gamma criteria. The counts are <see cref="GammaShell"/>'s, which still does the pairs the
        /// card can't take, and every pair after a failure of the card. Null (the default) uses the CPU alone; the caller disposes it.
        /// </summary>
        public OpenClGamma? GammaCard { get; init; }
        /// <summary>Why <see cref="GammaCard"/> stopped being used partway, for the caller to say; null when it didn't.</summary>
        public string? GammaCardFailure => _cardFailure;
        private volatile string? _cardFailure;

        /// <summary>The card's results, or null for the CPU to do the pair.</summary>
        private GammaResult[]? OnTheCard(DoseMatrixOptimal source, DoseMatrixOptimal target, GammaOptions[] options, CancellationToken cancellation)
        {
            if (GammaCard is null || _cardFailure is not null) return null;
            string pair = Interlocked.Increment(ref _cardPairs).ToString();   // names the doses, so criteria at several distances send them once
            try
            {
                var shape = new[] { source.DimensionZ, source.DimensionY, source.DimensionX };
                return GammaCard.ComputeMany(source, pair + "a", target, pair + "b", options, false, cancellation)?.Select((o, k) =>
                    new GammaResult(shape, options[k], o.Normalization, o.Cutoff, o.Outside, o.NotReached, o.Analyzed, o.Analyzed - o.Failed, o.Most)).ToArray();
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { _cardFailure = ex.Message; return null; }
            finally { GammaCard.Drop(pair + "a", pair + "b"); }   // no later pair asks for them
        }
        private long _cardPairs;

        /// <summary>
        /// The CPU thread budget: the most pairs at once for the single-thread engines, and the threads each gamma
        /// gets. Null for <see cref="CpuTopology.PhysicalCores"/>; front ends pass <see cref="ComparerSettings.Threads"/>.
        /// </summary>
        public int? Threads { get; init; }

        /// <summary>
        /// Called with each pair's outcomes as soon as it is compared, so a front end can show rows during a run (D30).
        /// It runs on a worker thread, in completion order; the result's own order is unchanged. Keep it quick.
        /// </summary>
        public Action<IReadOnlyList<ComparisonOutcome>>? PairDone { get; init; }

        /// <summary>The <see cref="Dta"/> that describes a gamma comparison's parameters in the library's older terms.</summary>
        public static Dta DtaFor(GammaOptions options) => new(
            useMM: true,
            threshold: options.LowDoseThresholdPercent / 100.0,
            tolerance: options.DoseDifferencePercent / 100.0,
            distance: options.DistanceToAgreementMm,
            relative: !options.LocalGamma,
            gamma: true);

        /// <summary>A pair read and ready to compare, or why it couldn't be read.</summary>
        private sealed record Loaded(MatchedDosePair Pair, int[] Applicable, DoseMatrixOptimal? Source, DoseMatrixOptimal? Target,
            ReferenceMaximum? Reference, ComparisonRun[] Runs, int[] Dta, double? FractionRead, TimeSpan Elapsed, string? Failure,
            bool Identical = false);

        private Loaded Load(MatchedDosePair pair, IReadOnlyList<Criterion> criteria, MaximumKind maximum, SharedReferences references, GridPool? pool, CancellationToken cancellation)
        {
            int[] applicable = Enumerable.Range(0, criteria.Count).Where(n => criteria[n].AppliesToBeam(pair.Source.Beam)).ToArray();
            int[] dta = applicable.Where(n => criteria[n].Gamma is null).ToArray();
            if (applicable.Length == 0) return new Loaded(pair, applicable, null, null, null, Array.Empty<ComparisonRun>(), dta, null, TimeSpan.Zero, null);
            var timer = Stopwatch.StartNew();
            try
            {
                cancellation.ThrowIfCancellationRequested();
                Func<string, DoseMatrixOptimal> load = pool is null ? _load : path => _pooledLoad!(path, pool.Rent);
                var source = references.Get(pair, load);
                var reference = ReferenceMaximum.For(source, pair.Source.Beam, maximum);
                var runs = dta.Select(n => new ComparisonRun(criteria[n].Dta, criteria[n].Global, reference.Dose)).ToArray();

                cancellation.ThrowIfCancellationRequested();
                DoseMatrixOptimal target;
                double? fractionRead = null;
                if (PartialTargetReads && dta.Length == applicable.Length)
                {
                    using var partial = OpenTarget(pair.Target.Dose.SourcePath, source, runs, pair.Target.Beam, pool is null ? null : pool.Rent);
                    target = partial.Grid;
                    // Identical wherever it was read: read the rest, so the whole volume can be compared below.
                    if (SkipIdenticalPairs && pair.DoseScale == 1 && ReadRowsMatch(source, target)) partial.ReadAll();
                    fractionRead = partial.FractionRead;
                }
                else target = GridAlignment.Align(source, load(pair.Target.Dose.SourcePath));
                // DM3: the evaluated dose times reference MU / evaluated MU, before the threshold and every criterion.
                if (pair.DoseScale != 1) target = target.ScaledInPlace(pair.DoseScale);
                // On the reader thread, before the pair is queued: a few ms against seconds of comparison.
                bool identical = SkipIdenticalPairs && pair.DoseScale == 1 && AreIdentical(source, target);
                return new Loaded(pair, applicable, source, target, reference, runs, dta, fractionRead, timer.Elapsed, null, identical);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                return new Loaded(pair, applicable, null, null, null, Array.Empty<ComparisonRun>(), dta, null, timer.Elapsed, $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        private IEnumerable<ComparisonOutcome> Evaluate(Loaded loaded, IReadOnlyList<Criterion> criteria, int perGamma, CancellationToken cancellation)
        {
            var (pair, applicable) = (loaded.Pair, loaded.Applicable);
            if (applicable.Length == 0) return Array.Empty<ComparisonOutcome>();
            string gammaBy = "GammaShell";
            string EngineOf(Criterion c) => c.Gamma is null ? _mathematics.Description : gammaBy;
            IEnumerable<ComparisonOutcome> Failed(string failure, TimeSpan elapsed) => applicable.Select(n => new ComparisonOutcome(
                pair.Key, pair.Source.Dose.SourcePath, pair.Target.Dose.SourcePath,
                criteria[n].Dta, criteria[n].Global, null, failure, elapsed,
                pair.Source.MonitorUnits, pair.Target.MonitorUnits, comparer: EngineOf(criteria[n]))
            { CriterionIndex = n, DoseScale = pair.DoseScale }).ToArray();
            if (loaded.Failure is not null) return Failed(loaded.Failure, loaded.Elapsed);

            var timer = Stopwatch.StartNew();
            try
            {
                var (source, target, reference) = (loaded.Source!, loaded.Target!, loaded.Reference!);
                var sourceEdges = Checks.JawEdgeCheck.For(source, pair.Source.Beam);
                var targetEdges = Checks.JawEdgeCheck.For(target, pair.Target.Beam);

                // The DTA criteria together, so a GPU comparer uploads the pair once. The token goes into the engine,
                // which checks it as it runs, so a cancel stops a comparison under way.
                var counts = new Dictionary<int, SingleComparison>();
                var gammas = new Dictionary<int, GammaResult>();
                if (loaded.Identical)
                {
                    // Every voxel was compared, byte for byte, and none differs.
                    foreach (int n in applicable)
                        counts[n] = new SingleComparison(criteria[n].Dta, source.DoseValues.Length, source.DoseValues.Length, 0);
                }
                else if (loaded.Dta.Length > 0)
                {
                    var results = _mathematics.CompareAll(source, target, loaded.Runs, cancellation);
                    for (int r = 0; r < loaded.Dta.Length; r++) counts[loaded.Dta[r]] = results[r];
                }

                // Global gamma divides by the global normalization and local by each reference voxel; the lower dose
                // cutoff is a percentage of the normalization in both. The Max setting supplies it, as it does the
                // DTA threshold, unless a caller set one. Global Max leaves pymedphys' default, the reference maximum.
                int[] some = applicable.Where(n => criteria[n].Gamma is not null && !loaded.Identical).ToArray();
                if (some.Length > 0)
                {
                    var runs = some.Select(n =>
                    {
                        var options = criteria[n].Gamma!;
                        var run = options with { DegreeOfParallelism = options.DegreeOfParallelism ?? perGamma };
                        return reference.Used == MaximumKind.CaxMax && options.GlobalNormalization is null ? run with { GlobalNormalization = reference.Dose } : run;
                    }).ToArray();
                    var found = KeepGammaValues ? null : OnTheCard(source, target, runs, cancellation);
                    if (found is not null) gammaBy = GammaCard!.DeviceName;
                    found ??= GammaShell.CompareMany(source, target, runs, cancellation, KeepGammaValues);
                    for (int k = 0; k < some.Length; k++)
                    {
                        gammas[some[k]] = found[k];
                        counts[some[k]] = new SingleComparison(criteria[some[k]].Dta, source.DoseValues.Length, found[k].Analyzed, found[k].Analyzed - found[k].Passed);
                    }
                }

                // The pair's whole time: reading it and every criterion, shared by its rows.
                var elapsed = loaded.Elapsed + timer.Elapsed;
                return applicable.Select(n => new ComparisonOutcome(
                    pair.Key, pair.Source.Dose.SourcePath, pair.Target.Dose.SourcePath,
                    criteria[n].Dta, criteria[n].Global, counts[n], null, elapsed,
                    pair.Source.MonitorUnits, pair.Target.MonitorUnits, gammas.GetValueOrDefault(n), EngineOf(criteria[n]), reference)
                {
                    CriterionIndex = n,
                    SourceEdges = sourceEdges,
                    TargetEdges = targetEdges,
                    TargetFractionRead = loaded.FractionRead,
                    Identical = loaded.Identical,
                    DoseScale = pair.DoseScale,
                }).ToArray();
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // A cancel is not a failed pair: let it out, so the batch ends and the caller sees
                // OperationCanceledException rather than a report full of "cancelled" rows.
                throw;
            }
            catch (Exception ex)
            {
                // One bad pair must not lose the rest of the batch; the failure is carried in each of its
                // rows so it appears in the report rather than vanishing.
                return Failed($"{ex.GetType().Name}: {ex.Message}", loaded.Elapsed + timer.Elapsed);
            }
        }
    }
}
