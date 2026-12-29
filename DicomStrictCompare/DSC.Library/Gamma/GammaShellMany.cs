using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DSC.Library.Results.DICOM;

namespace DSC.Library.Gamma
{
    public static partial class GammaShell
    {
        /// <summary>
        /// Several criteria on one pair. Those with the same distance, interpolation and cap look at the same points, so they
        /// share one search, which also stops where no point farther out could lower the gamma. Without
        /// <paramref name="values"/> only the counts and the maximum are kept, and nothing is stored per voxel.
        /// Each result is what <see cref="Compare(DoseMatrixOptimal, DoseMatrixOptimal, GammaOptions, CancellationToken)"/> gives alone.
        /// </summary>
        public static GammaResult[] CompareMany(DoseMatrixOptimal reference, DoseMatrixOptimal evaluation, IReadOnlyList<GammaOptions> options,
            CancellationToken cancellation = default, bool values = true)
        {
            var results = new GammaResult[options.Count];
            var (r, e) = (GammaGrid.FromDose(reference), GammaGrid.FromDose(evaluation));
            bool whole = r.Dimensions == 3 && e.Axes.All(a => a.Length > 1);
            foreach (var set in Enumerable.Range(0, options.Count).GroupBy(i => (options[i].DistanceToAgreementMm, options[i].InterpFraction, options[i].MaxGamma,
                         Alone: !whole || options[i].RandomSubset is not null || double.IsPositiveInfinity(options[i].MaxGamma) ? i : -1)))
            {
                int[] at = set.ToArray();
                if (set.Key.Alone >= 0)
                {
                    var one = Compare(reference, evaluation, options[at[0]], cancellation);
                    results[at[0]] = values ? one : one.WithoutValues();
                    continue;
                }
                var mine = at.Select(i => options[i]).ToArray();
                var some = Together(r, e, mine, null, values, cancellation);
                for (int k = 0; k < at.Length; k++)
                    results[at[k]] = values
                        ? new GammaResult(some.Gammas[k], (int[])r.Shape.Clone(), mine[k], some.Norm[k], some.Cutoff[k], some.Outside[k], some.Unreached[k])
                        : new GammaResult((int[])r.Shape.Clone(), mine[k], some.Norm[k], some.Cutoff[k], some.Outside[k], some.Unreached[k], some.Counts[k].Analyzed, some.Counts[k].Passed, some.Counts[k].Most);
            }
            return results;
        }

        /// <summary>One criterion at a few points of the reference, in their order; NaN is out of reach. The caller has checked the doses and set the normalization.</summary>
        internal static double[] At(DoseMatrixOptimal reference, DoseMatrixOptimal evaluation, GammaOptions options, int[] points, CancellationToken cancellation) =>
            Together(GammaGrid.FromDose(reference), GammaGrid.FromDose(evaluation), new[] { options }, points, true, cancellation).Gammas[0];

        private static (double[][] Gammas, double[] Norm, double[] Cutoff, int[] Outside, int[] Unreached, (int Analyzed, int Passed, double Most)[] Counts) Together(
            GammaGrid reference, GammaGrid evaluation, GammaOptions[] options, int[]? only, bool keep, CancellationToken cancellation)
        {
            foreach (var o in options) o.Validate();
            double[] dose = reference.Values;
            if (only is null) CheckFiniteDoses(dose, evaluation.Values, options.All(o => o.ExcludeNanReference));
            var (axes, values) = PrepareEvaluation(evaluation);
            int count = options.Length, n = dose.Length;
            double highest = options.All(o => o.GlobalNormalization is not null) ? 0 : NanMax(dose), distance = options[0].DistanceToAgreementMm, cap = options[0].MaxGamma;
            var norm = options.Select(o => o.GlobalNormalization ?? highest).ToArray();
            if (norm.Any(v => !(double.IsFinite(v) && v > 0)))
                throw new ArgumentException("The global normalization (by default the maximum reference dose) must be finite and positive");
            var cutoff = options.Select((o, c) => o.LowDoseThresholdPercent / 100 * norm[c]).ToArray();
            var fraction = options.Select(o => o.DoseDifferencePercent / 100).ToArray();
            var local = options.Select(o => o.LocalGamma).ToArray();
            var brief = options.Select(o => o.SkipOncePassed).ToArray();
            double lowest = cutoff.Min();
            if (only is null && Enumerable.Range(0, count).Any(c => local[c] && cutoff[c] <= 0) && dose.Any(v => v == 0))
                throw new ArgumentException(
                    "Local gamma is undefined where the reference dose is zero, and some evaluated reference points have zero dose. Raise the low-dose threshold above zero to exclude them.");

            var (nearest, farthest) = GridDistanceBounds(reference.Axes, axes);
            var schedule = SearchSchedule(nearest, Math.Min(distance * cap, farthest), distance, options[0]).ToArray();
            var shells = new Lazy<(double[] Z, double[] Y, double[] X, (int Count, double Radius)[] Groups)>[schedule.Length];
            for (int s = 0; s < shells.Length; s++)
            {
                var (d, step) = schedule[s];
                shells[s] = new(() =>
                {
                    var shell = ShellCoordinates.Calculate(d, 3, step);
                    var (order, groups) = ShellPatches.Of(shell);
                    double[] Ordered(int axis) => order.Select(p => shell[axis][p]).ToArray();
                    return (Ordered(0), Ordered(1), Ordered(2), groups.ToArray());
                });
            }

            var interpolator = new RegularGridInterpolator(axes, values, double.PositiveInfinity);
            var surroundings = new DoseSurroundings(axes, values);
            var gammas = new double[count][];
            for (int c = 0; c < count; c++) { gammas[c] = keep ? new double[only?.Length ?? n] : Array.Empty<double>(); }
            var counts = new (int Analyzed, int Passed, double Most)[count];
            for (int c = 0; c < count; c++) counts[c].Most = double.NaN;
            int plane = reference.Shape[1] * reference.Shape[2], ny = reference.Shape[1], nx = reference.Shape[2];
            double searchStep = distance / options[0].InterpFraction;
            var outside = new int[count]; var unreached = new int[count];
            double[] az = reference.Axes[0], ay = reference.Axes[1], ax = reference.Axes[2];

            void Find(int i, Span<double> found)
            {
                double here = dose[i];
                if (!(here >= lowest)) { for (int c = 0; c < count; c++) found[c] = double.NaN; return; }
                Span<double> centre = stackalloc double[3], point = stackalloc double[3], best = stackalloc double[count], scale = stackalloc double[count];
                Span<bool> open = stackalloc bool[count];
                centre[0] = az[i / plane]; centre[1] = ay[i / nx % ny]; centre[2] = ax[i % nx];
                int left = 0;
                bool far = OutsideBy(centre, axes) > searchStep;
                for (int c = 0; c < count; c++)
                {
                    open[c] = here >= cutoff[c];
                    if (!open[c]) { found[c] = double.NaN; continue; }
                    left++; best[c] = double.PositiveInfinity; scale[c] = local[c] ? here : norm[c];
                    if (far) Interlocked.Increment(ref outside[c]);
                }
                double lookedTo = double.PositiveInfinity, least = 0, steep = 0;
                for (int s = 0; s < schedule.Length && left > 0; s++)
                {
                    double d0 = schedule[s].Distance / distance, wanted = double.PositiveInfinity;
                    if (s > 0)
                    {
                        double most = 0;
                        for (int c = 0; c < count; c++) if (open[c]) most = Math.Max(most, Math.Min(best[c], cap));
                        // Looking round costs about as much as the first few shells, so only the points past them do.
                        if (s >= FirstBounded && !Unreached(open, best))
                        {
                            if (most < 0.8 * lookedTo) { lookedTo = most; (least, steep) = surroundings.Around(centre, most * distance, here); }
                            wanted = 0;
                            for (int c = 0; c < count; c++)
                            {
                                if (!open[c]) continue;
                                double q = least / scale[c] / fraction[c];
                                if (Math.Sqrt(q * q + d0 * d0) * (1 - 1e-9) >= Math.Min(best[c], cap)) { open[c] = false; left--; continue; }
                                wanted = Math.Max(wanted, Math.Sqrt(Math.Max(0, best[c] * best[c] - d0 * d0)) * fraction[c] * scale[c] * (1 + 1e-9));
                            }
                            if (left == 0) break;
                        }
                    }
                    var (sz, sy, sx, groups) = shells[s].Value;
                    double difference = double.PositiveInfinity;   // the least on this shell, in dose
                    for (int g = 0, p0 = 0; g < groups.Length; p0 += groups[g++].Count)
                        for (int p = p0; p < p0 + groups[g].Count; p++)
                        {
                            point[0] = centre[0] + sz[p]; point[1] = centre[1] + sy[p]; point[2] = centre[2] + sx[p];
                            double v = Math.Abs(interpolator.At(point) - here);
                            if (v < difference) difference = v;
                            if (p == p0 && !double.IsPositiveInfinity(wanted) && !double.IsPositiveInfinity(v)
                                && v - steep * (groups[g].Radius + 1e-9) > Math.Min(wanted, difference)) break;
                        }
                    for (int c = 0; c < count; c++)
                    {
                        if (!open[c]) continue;
                        double at = Math.Sqrt(Square(difference / scale[c] / fraction[c]) + Square(schedule[s].Distance / distance));
                        if (at < best[c]) best[c] = at;
                        bool more = best[c] > schedule[s].Distance / distance;
                        if (brief[c]) more &= best[c] >= 1;
                        if (!more) { open[c] = false; left--; }
                    }
                }
                for (int c = 0; c < count; c++)
                {
                    if (!(here >= cutoff[c])) continue;
                    if (double.IsPositiveInfinity(best[c])) { found[c] = double.NaN; Interlocked.Increment(ref unreached[c]); }
                    else found[c] = Math.Min(best[c], cap);
                }
            }
            var parallel = new ParallelOptions { MaxDegreeOfParallelism = options[0].DegreeOfParallelism ?? Comparing.CpuTopology.PhysicalCores, CancellationToken = cancellation };
            // A row at a time: neighbours in the grid are neighbours in memory.
            if (only is null) Parallel.For(0, n / nx, parallel, row =>
            {
                Span<double> found = stackalloc double[count];
                Span<(int Analyzed, int Passed, double Most)> mine = stackalloc (int, int, double)[count];
                for (int c = 0; c < count; c++) mine[c] = (0, 0, double.NaN);
                for (int i = row * nx; i < (row + 1) * nx; i++)
                {
                    Find(i, found);
                    for (int c = 0; c < count; c++)
                    {
                        double g = found[c];
                        if (keep) gammas[c][i] = g;
                        if (double.IsNaN(g)) continue;
                        mine[c].Analyzed++;
                        if (g <= 1) mine[c].Passed++;
                        if (!(g <= mine[c].Most)) mine[c].Most = g;
                    }
                }
                lock (counts) for (int c = 0; c < count; c++)
                {
                    if (mine[c].Analyzed == 0) continue;
                    var all = counts[c];
                    counts[c] = (all.Analyzed + mine[c].Analyzed, all.Passed + mine[c].Passed, mine[c].Most <= all.Most ? all.Most : mine[c].Most);
                }
            });
            else Parallel.For(0, only.Length, parallel, k =>
            {
                Span<double> found = stackalloc double[count];
                Find(only[k], found);
                for (int c = 0; c < count; c++) gammas[c][k] = found[c];
            });
            return (gammas, norm, cutoff, outside, unreached, counts);
        }

        private const int FirstBounded = 4;

        private static bool Unreached(ReadOnlySpan<bool> open, ReadOnlySpan<double> best)
        {
            for (int c = 0; c < open.Length; c++) if (open[c] && double.IsPositiveInfinity(best[c])) return true;
            return false;
        }

        private static double OutsideBy(ReadOnlySpan<double> at, double[][] axes)
        {
            double sum = 0;
            for (int d = 0; d < 3; d++) { double off = at[d] - Math.Clamp(at[d], axes[d][0], axes[d][^1]); sum += off * off; }
            return Math.Sqrt(sum);
        }
    }
}
