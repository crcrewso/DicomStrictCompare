using System;

namespace DSC.Library.Gamma
{
    /// <summary>
    /// The parameters of a gamma comparison, named as pymedphys names them so that a result here can
    /// be checked against one there.
    /// </summary>
    /// <param name="DoseDifferencePercent">The dose criterion, in percent of the normalization (global) or of the reference point (local).</param>
    /// <param name="DistanceToAgreementMm">The distance criterion, in the units of the grid axes (mm for RT Dose).</param>
    /// <param name="LowDoseThresholdPercent">Reference points below this percent of the normalization are not analyzed. Applied to the reference only.</param>
    /// <param name="InterpFraction">The distance criterion divided by this is the search step; 10 as recommended by Wendling et al. (2007).</param>
    /// <param name="MaxGamma">
    /// The largest gamma reported; the search stops once further shells could only give larger
    /// values. Must be greater than 1, so it never changes whether a point passes. Infinity, the
    /// default, searches until a value is found, which on a large 3D grid can be very slow for points
    /// that fail badly: pass 1.1 to 2 when only pass or fail is wanted.
    /// </param>
    /// <param name="LocalGamma">Normalize the dose difference to the reference point's own dose rather than the global normalization.</param>
    /// <param name="GlobalNormalization">The dose the percent inputs refer to; the maximum reference dose when null.</param>
    /// <param name="SkipOncePassed">Stop searching a point as soon as its gamma is below 1; its value is then an upper bound.</param>
    /// <param name="RandomSubset">Analyze only this many of the eligible reference points, chosen at random.</param>
    /// <param name="RandomSeed">The seed for <paramref name="RandomSubset"/>, so a subset can be repeated. The sequence is .NET's, not NumPy's.</param>
    /// <param name="ExcludeNanReference">Leave NaN reference points out of the analysis instead of refusing the grid.</param>
    /// <param name="DegreeOfParallelism">Threads for the per-point search; the processor count when null.</param>
    public sealed record GammaOptions(
        double DoseDifferencePercent,
        double DistanceToAgreementMm,
        double LowDoseThresholdPercent = 20,
        double InterpFraction = 10,
        double MaxGamma = double.PositiveInfinity,
        bool LocalGamma = false,
        double? GlobalNormalization = null,
        bool SkipOncePassed = false,
        int? RandomSubset = null,
        int? RandomSeed = null,
        bool ExcludeNanReference = false,
        int? DegreeOfParallelism = null)
    {
        public void Validate()
        {
            if (!(DoseDifferencePercent > 0)) throw new ArgumentOutOfRangeException(nameof(DoseDifferencePercent), "must be positive");
            if (!(DistanceToAgreementMm > 0)) throw new ArgumentOutOfRangeException(nameof(DistanceToAgreementMm), "must be positive");
            if (LowDoseThresholdPercent < 0) throw new ArgumentOutOfRangeException(nameof(LowDoseThresholdPercent));
            if (!(InterpFraction > 0)) throw new ArgumentOutOfRangeException(nameof(InterpFraction));
            if (double.IsNaN(MaxGamma) || MaxGamma <= 1)
                throw new ArgumentOutOfRangeException(nameof(MaxGamma),
                    "max gamma must be greater than 1: values above it are reported as max gamma, so a smaller cap would report failing points as passing");
            if (GlobalNormalization is { } g && !(double.IsFinite(g) && g > 0))
                throw new ArgumentOutOfRangeException(nameof(GlobalNormalization), "must be finite and positive");
            if (RandomSubset is { } n && n < 0) throw new ArgumentOutOfRangeException(nameof(RandomSubset));
            if (DegreeOfParallelism is { } p && p < 1) throw new ArgumentOutOfRangeException(nameof(DegreeOfParallelism));
        }

        public override string ToString() =>
            Comparing.CriterionText.Format(true, DoseDifferencePercent, DistanceToAgreementMm, LowDoseThresholdPercent, !LocalGamma)
            + $", step 1/{InterpFraction:0.#}"
            + (double.IsPositiveInfinity(MaxGamma) ? "" : $", max gamma {MaxGamma:0.##}")
            + (SkipOncePassed ? ", skip once passed" : "");
    }

    /// <summary>What a gamma comparison produced.</summary>
    public sealed class GammaResult
    {
        /// <summary>
        /// One gamma per reference point, in the reference grid's C order. NaN marks the points that
        /// were not analyzed (below the cutoff, outside the random subset, or NaN reference dose);
        /// every analyzed point has a finite value, capped at <see cref="GammaOptions.MaxGamma"/>.
        /// Empty after <see cref="WithoutValues"/>; see <see cref="HasValues"/>.
        /// </summary>
        public double[] Gamma { get; }

        /// <summary>Whether <see cref="Gamma"/> holds the values, rather than only the counts and maximum.</summary>
        public bool HasValues { get; }
        public int[] Shape { get; }
        public GammaOptions Options { get; }

        /// <summary>The dose the percent criteria were taken from.</summary>
        public double GlobalNormalization { get; }
        public double LowDoseThreshold { get; }

        /// <summary>Reference points at or above the cutoff that lie more than one search step outside the evaluation grid.</summary>
        public int OutsideEvaluationGrid { get; }

        /// <summary>
        /// Reference points at or above the cutoff whose search reached no evaluation point (at the edge of a phantom
        /// or grid). Not analyzed, so NaN, as in pymedphys (crcrewso, 2026-11-15).
        /// </summary>
        public int NotReached { get; }

        public int Analyzed { get; }
        public int Passed { get; }

        /// <summary>Percent of analyzed points with gamma at most 1.</summary>
        public double PassRate => Analyzed == 0 ? double.NaN : 100.0 * Passed / Analyzed;

        /// <summary>The largest gamma found, or NaN when nothing was analyzed.</summary>
        public double MaxGammaFound { get; }

        internal GammaResult(double[] gamma, int[] shape, GammaOptions options, double normalization,
            double lowerDoseCutoff, int outsideEvaluationGrid, int notReached = 0)
        {
            NotReached = notReached;
            Gamma = gamma;
            HasValues = true;
            Shape = shape;
            Options = options;
            GlobalNormalization = normalization;
            LowDoseThreshold = lowerDoseCutoff;
            OutsideEvaluationGrid = outsideEvaluationGrid;
            int analyzed = 0, passed = 0;
            double max = double.NaN;
            foreach (double g in gamma)
            {
                if (double.IsNaN(g)) continue;
                analyzed++;
                if (g <= 1) passed++;
                if (double.IsNaN(max) || g > max) max = g;
            }
            Analyzed = analyzed;
            Passed = passed;
            MaxGammaFound = max;
        }

        /// <summary>Counts alone, from a search that kept no values.</summary>
        internal GammaResult(int[] shape, GammaOptions options, double normalization, double lowerDoseCutoff, int outsideEvaluationGrid,
            int notReached, int analyzed, int passed, double maxGammaFound)
        {
            (Gamma, Shape, Options, GlobalNormalization, LowDoseThreshold) = (Array.Empty<double>(), shape, options, normalization, lowerDoseCutoff);
            (OutsideEvaluationGrid, NotReached, Analyzed, Passed, MaxGammaFound) = (outsideEvaluationGrid, notReached, analyzed, passed, maxGammaFound);
        }

        private GammaResult(GammaResult r)
        {
            Gamma = Array.Empty<double>();
            Shape = r.Shape;
            Options = r.Options;
            GlobalNormalization = r.GlobalNormalization;
            LowDoseThreshold = r.LowDoseThreshold;
            OutsideEvaluationGrid = r.OutsideEvaluationGrid;
            NotReached = r.NotReached;
            Analyzed = r.Analyzed;
            Passed = r.Passed;
            MaxGammaFound = r.MaxGammaFound;
        }

        /// <summary>The same result without the per-point values (one double per reference voxel), so it can be kept cheaply.</summary>
        public GammaResult WithoutValues() => HasValues ? new GammaResult(this) : this;

        public override string ToString() =>
            $"{Options}: {Passed} of {Analyzed} evaluated points pass ({PassRate:0.0}%), max gamma {MaxGammaFound:0.00}";
    }
}
