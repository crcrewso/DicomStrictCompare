using System;
using System.Threading;
using System.Threading.Tasks;
using DSC.Library.Comparing;
using DSC.Library.Gamma;

namespace DSC.Library.Maps
{
    /// <summary>
    /// Where two doses disagree, voxel by voxel on the source (reference) grid, under one of the comparison's criteria
    /// and normalized as the comparison was: gamma capped at <see cref="GammaCap"/>, or the strict DTA test's pass (0) or
    /// fail (1), and the signed dose difference as a percent of the reference maximum (global) or of the source voxel
    /// (local). NaN marks points not evaluated (below the threshold, or outside the target grid). The source dose comes
    /// along as the underlay.
    /// </summary>
    public sealed class DifferenceMap
    {
        /// <summary>The highest gamma kept (crcrewso, 2026-11-18: "gamma capped at 3").</summary>
        public const double GammaCap = 3;

        public DoseMatrixOptimal Grid { get; }
        public float[] SourceDose { get; }
        public float[]? Gamma { get; }

        /// <summary>The strict DTA test at each voxel: 0 passed, 1 failed, NaN not evaluated; null for a gamma criterion.</summary>
        public float[]? DtaFailures { get; }
        public float[] PercentDifference { get; }

        /// <summary>The criterion the maps test; null when only the difference was asked for.</summary>
        public Criterion? Criterion { get; }

        /// <summary>The gamma options as run: the criterion's, uncapped to <see cref="GammaCap"/>.</summary>
        public GammaOptions? GammaOptions { get; }

        /// <summary>The dose the threshold and a global tolerance are fractions of, as in the comparison.</summary>
        public ReferenceMaximum Reference { get; }
        public double SourceMaximum { get; }
        public double ThresholdPercent { get; }

        /// <summary>True when <see cref="PercentDifference"/> is a percent of each source voxel, for a local criterion.</summary>
        public bool LocalPercent { get; }

        /// <summary>Points the criterion evaluated, and of those how many failed; the comparison's counts for the same pair.</summary>
        public int Evaluated { get; }
        public int Failed { get; }
        public int DifferenceEvaluated { get; }

        /// <summary>Whether the caller's own gamma (a graphics card's) made <see cref="Gamma"/>, rather than <see cref="GammaShell"/>.</summary>
        public bool GammaFromCaller { get; private init; }

        private DifferenceMap(DoseMatrixOptimal grid, float[] source, float[]? gamma, float[]? dta, float[] percent,
            Criterion? criterion, GammaOptions? options, ReferenceMaximum reference, double maximum, double cutoff,
            bool localPercent, int evaluated, int failed, int percentEvaluated)
        {
            Grid = grid; SourceDose = source; Gamma = gamma; DtaFailures = dta; PercentDifference = percent; Criterion = criterion;
            GammaOptions = options; Reference = reference; SourceMaximum = maximum; ThresholdPercent = cutoff; LocalPercent = localPercent;
            Evaluated = evaluated; Failed = failed; DifferenceEvaluated = percentEvaluated;
        }

        /// <summary>
        /// Global gamma maps against the source's volume maximum, with the cutoff a percent of it. Gamma runs with
        /// <paramref name="gamma"/>'s criteria but always to the cap and without stopping once a point passes, so each
        /// value is the point's gamma; null skips it.
        /// </summary>
        public static DifferenceMap Compute(DoseMatrixOptimal source, DoseMatrixOptimal target, GammaOptions? gamma,
            double thresholdPercent = 10, CancellationToken cancellation = default)
        {
            if (source is null) throw new ArgumentNullException(nameof(source));
            var criterion = gamma is null ? null : Criterion.ForGamma(gamma with { LowDoseThresholdPercent = thresholdPercent });
            return Compute(source, target, criterion, ReferenceMaximum.Global(source), thresholdPercent, cancellation);
        }

        /// <summary>
        /// The maps for one pair under <paramref name="criterion"/>, with <paramref name="reference"/> the maximum the
        /// comparison used (crcrewso, 2026-11-30: the viewer computes with the row's parameters). <see cref="Evaluated"/>
        /// and <see cref="Failed"/> are then the comparison's counts.
        /// </summary>
        /// <param name="fasterGamma">Tried first for a gamma criterion (<see cref="OpenClGamma"/>); <see cref="GammaShell"/> runs when it is null or returns null.</param>
        public static DifferenceMap Compute(DoseMatrixOptimal source, DoseMatrixOptimal target, Criterion criterion,
            ReferenceMaximum reference, CancellationToken cancellation = default, Func<GammaOptions, CancellationToken, GammaMapValues?>? fasterGamma = null)
        {
            if (criterion is null) throw new ArgumentNullException(nameof(criterion));
            return Compute(source, target, criterion, reference, criterion.Dta.Threshold * 100, cancellation, fasterGamma);
        }

        private static DifferenceMap Compute(DoseMatrixOptimal source, DoseMatrixOptimal target, Criterion? criterion,
            ReferenceMaximum reference, double thresholdPercent, CancellationToken cancellation,
            Func<GammaOptions, CancellationToken, GammaMapValues?>? fasterGamma = null)
        {
            if (source is null) throw new ArgumentNullException(nameof(source));
            if (target is null) throw new ArgumentNullException(nameof(target));
            if (reference is null) throw new ArgumentNullException(nameof(reference));
            int n = source.DoseValues.Length;
            double max = 0;
            foreach (double v in source.DoseValues) if (v > max) max = v;
            double norm = reference.Dose, cutoff = thresholdPercent / 100 * norm;
            bool local = criterion is { Global: false };

            var dose = new float[n];
            var percent = new float[n];
            int percentEvaluated = 0;
            int nx = source.DimensionX, ny = source.DimensionY;
            Parallel.For(0, source.DimensionZ, new ParallelOptions { CancellationToken = cancellation }, () => 0, (k, _, count) =>
            {
                double z = source.Z0 + k * source.ZRes;
                for (int j = 0; j < ny; j++)
                {
                    double y = source.Y0 + j * source.YRes;
                    for (int i = 0, at = (k * ny + j) * nx; i < nx; i++, at++)
                    {
                        double s = source.DoseValues[at];
                        dose[at] = (float)s;
                        double t = s >= cutoff && norm > 0 && (!local || s > 0) ? Sample(target, source.X0 + i * source.XRes, y, z) : double.NaN;
                        percent[at] = double.IsNaN(t) ? float.NaN : (float)(100 * (t - s) / (local ? s : norm));
                        if (!double.IsNaN(t)) count++;
                    }
                }
                return count;
            }, count => Interlocked.Add(ref percentEvaluated, count));

            float[]? gammaMap = null, dtaMap = null;
            int evaluated = 0, failed = 0;
            GammaOptions? used = null;
            bool faster = false;
            if (criterion?.Gamma is { } gamma)
            {
                // As BatchComparer: the Max setting's dose normalizes global gamma and the cutoff, unless one was set.
                used = gamma with { MaxGamma = GammaCap, SkipOncePassed = false, RandomSubset = null };
                if (reference.Used == MaximumKind.CaxMax && used.GlobalNormalization is null) used = used with { GlobalNormalization = norm };
                if (fasterGamma?.Invoke(used, cancellation) is { } quick)
                {
                    (gammaMap, evaluated, failed) = (quick.Gamma, quick.Analyzed, quick.Failed);
                    faster = true;
                }
                else
                {
                    var result = GammaShell.Compare(source, target, used, cancellation);
                    gammaMap = new float[n];
                    for (int i = 0; i < n; i++) gammaMap[i] = (float)result.Gamma[i];
                    evaluated = result.Analyzed;
                    failed = result.Analyzed - result.Passed;
                }
            }
            else if (criterion is not null) (dtaMap, evaluated, failed) = DtaMap(source, target, criterion, norm, cancellation);
            return new DifferenceMap(source, dose, gammaMap, dtaMap, percent, criterion, used, reference, max, thresholdPercent, local,
                evaluated, failed, percentEvaluated) { GammaFromCaller = faster };
        }

        /// <summary>
        /// The strict DTA test at every sample point the comparison uses (<see cref="ComparisonSetup"/>, the same rules as
        /// the comparers), counted there; then each source voxel shows its nearest sample. The sample grid is the source's
        /// when the two grids match.
        /// </summary>
        private static (float[] Map, int Compared, int Failed) DtaMap(DoseMatrixOptimal source, DoseMatrixOptimal target,
            Criterion criterion, double reference, CancellationToken cancellation)
        {
            var s = ComparisonSetup.For(source, target, criterion.Dta, criterion.Global, thresholdBox: false, reference);
            var n = s.Samples;
            var result = new byte[n.Count];
            double[] sv = source.DoseValues, tv = target.DoseValues;
            int compared = 0, failed = 0;
            Parallel.For(0, n.Z, new ParallelOptions { CancellationToken = cancellation }, () => (0, 0), (k, _, c) =>
            {
                for (int j = 0; j < n.Y; j++)
                    for (int i = 0; i < n.X; i++)
                    {
                        int r = PointRules.Evaluate(s, sv, tv, new Index3(i, j, k));
                        result[i + n.X * (j + (long)n.Y * k)] = (byte)r;
                        if (r > 0) { c.Item1++; if (r == 2) c.Item2++; }
                    }
                return c;
            }, c => { Interlocked.Add(ref compared, c.Item1); Interlocked.Add(ref failed, c.Item2); });

            var map = new float[source.DoseValues.Length];
            int nx = source.DimensionX, ny = source.DimensionY;
            for (int k = 0, at = 0; k < source.DimensionZ; k++)
            {
                int c = Nearest(source.Z0 + k * source.ZRes, s.RegionMin.Z, s.Step.Z, n.Z);
                for (int j = 0; j < ny; j++)
                {
                    int b = Nearest(source.Y0 + j * source.YRes, s.RegionMin.Y, s.Step.Y, n.Y);
                    for (int i = 0; i < nx; i++, at++)
                    {
                        int a = Nearest(source.X0 + i * source.XRes, s.RegionMin.X, s.Step.X, n.X);
                        byte r = a < 0 || b < 0 || c < 0 ? (byte)0 : result[a + n.X * (b + (long)n.Y * c)];
                        map[at] = r == 0 ? float.NaN : r - 1;
                    }
                }
            }
            return (map, compared, failed);

            static int Nearest(double v, double min, double step, int count)
            {
                if (count == 0 || step <= 0) return -1;
                int a = (int)Math.Round((v - min) / step);
                return a >= 0 && a < count ? a : -1;
            }
        }

        /// <summary>Trilinear dose at a patient point, NaN outside the grid (no rounding past the far edge).</summary>
        public static double Sample(DoseMatrixOptimal g, double x, double y, double z)
        {
            double fx = (x - g.X0) / g.XRes, fy = (y - g.Y0) / g.YRes, fz = (z - g.Z0) / g.ZRes;
            const double slack = 1e-9;
            if (fx < -slack || fy < -slack || fz < -slack || fx > g.DimensionX - 1 + slack || fy > g.DimensionY - 1 + slack || fz > g.DimensionZ - 1 + slack)
                return double.NaN;
            int i = Math.Clamp((int)Math.Floor(fx), 0, Math.Max(0, g.DimensionX - 2));
            int j = Math.Clamp((int)Math.Floor(fy), 0, Math.Max(0, g.DimensionY - 2));
            int k = Math.Clamp((int)Math.Floor(fz), 0, Math.Max(0, g.DimensionZ - 2));
            double tx = g.DimensionX > 1 ? Math.Clamp(fx - i, 0, 1) : 0, ty = g.DimensionY > 1 ? Math.Clamp(fy - j, 0, 1) : 0, tz = g.DimensionZ > 1 ? Math.Clamp(fz - k, 0, 1) : 0;
            int sx = g.DimensionX > 1 ? 1 : 0, sy = g.DimensionY > 1 ? g.DimensionX : 0, sz = g.DimensionZ > 1 ? g.DimensionX * g.DimensionY : 0;
            int at = i + g.DimensionX * (j + g.DimensionY * k);
            var v = g.DoseValues;
            double c00 = v[at] * (1 - tx) + v[at + sx] * tx;
            double c10 = v[at + sy] * (1 - tx) + v[at + sy + sx] * tx;
            double c01 = v[at + sz] * (1 - tx) + v[at + sz + sx] * tx;
            double c11 = v[at + sz + sy] * (1 - tx) + v[at + sz + sy + sx] * tx;
            return (c00 * (1 - ty) + c10 * ty) * (1 - tz) + (c01 * (1 - ty) + c11 * ty) * tz;
        }
    }
}
