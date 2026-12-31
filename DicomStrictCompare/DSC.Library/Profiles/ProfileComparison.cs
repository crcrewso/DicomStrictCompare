using System;
using System.Collections.Generic;
using System.Linq;
using DSC.Library.Gamma;
using DSC.Library.Units;
using DSC.Library.Comparing;
using DSC.Library.Resampling;

namespace DSC.Library.Profiles
{
    /// <summary>The point test of a profile comparison.</summary>
    public enum ProfileTest
    {
        /// <summary>Gamma, by <see cref="GammaShell"/> (the pymedphys port) in one dimension.</summary>
        Gamma,
        /// <summary>
        /// <c>HandWrittenComparer</c>'s rules along the scan: a point passes when the dose difference is within the
        /// tolerance, or else when the evaluated dose lies between the reference's doses at plus and minus the distance.
        /// A distance of 0 makes it a dose difference alone.
        /// </summary>
        Strict
    }

    /// <summary>Which curve is the reference: the one whose points are tested, and whose maximum the threshold and a
    /// global tolerance are fractions of.</summary>
    public enum ProfileReference
    {
        /// <summary>The measurement is the reference, the usual choice for a measurement against a calculation.</summary>
        Measured,
        /// <summary>The calculation is the reference.</summary>
        Calculated
    }

    /// <summary>
    /// A search for the depth offset between a measured and a calculated depth dose: the calculation is read at
    /// depth + s for each s from -<see cref="RangeMm"/> to +<see cref="RangeMm"/> in <see cref="StepMm"/> steps, and
    /// the s with the smallest mean squared difference over measured depths <see cref="FitFromMm"/> to
    /// <see cref="FitToMm"/> is kept (crcrewso, 2026-12-02: "the smallest mean square of the 5 mm to 50 mm range"; it
    /// was beyond the maximum to the scan's end), counting only points at or above <see cref="FitAbovePercent"/> of the
    /// measured maximum (crcrewso, 2026-12-07: "only consider points above 85% of dmax"; 0 gives the earlier fit). Opt-in,
    /// because a shift hides a setup error as readily as it corrects a detector's effective point of measurement.
    /// </summary>
    public sealed record DepthShiftSearch(double RangeMm = 3, double StepMm = 0.1, double FitFromMm = 5, double FitToMm = 50,
        double FitAbovePercent = 85)
    {
        public void Validate()
        {
            if (!(RangeMm >= 0) || !double.IsFinite(RangeMm)) throw new ArgumentOutOfRangeException(nameof(RangeMm));
            if (!(StepMm > 0) || !double.IsFinite(StepMm)) throw new ArgumentOutOfRangeException(nameof(StepMm));
            if (!(FitFromMm >= 0) || !(FitToMm > FitFromMm) || !double.IsFinite(FitToMm)) throw new ArgumentOutOfRangeException(nameof(FitToMm));
            if (!(FitAbovePercent >= 0 && FitAbovePercent < 100)) throw new ArgumentOutOfRangeException(nameof(FitAbovePercent));
        }
    }

    /// <summary>The settings of a profile comparison. Percentages are of the reference curve's maximum after normalization.</summary>
    /// <param name="DosePercent">The dose criterion, in %.</param>
    /// <param name="DistanceMm">The distance criterion, in mm. For <see cref="ProfileTest.Strict"/>, 0 means dose difference only.</param>
    /// <param name="Test">Gamma or the strict rule.</param>
    /// <param name="Reference">Which side is the reference.</param>
    /// <param name="ProfileThresholdPercent">Reference points of a transverse profile below this % of the reference maximum aren't tested.</param>
    /// <param name="DepthDoseThresholdPercent">The same for a depth dose.</param>
    /// <param name="Local">Dose differences in % of the reference point's own dose, not of the maximum.</param>
    /// <param name="MaxGamma">Gamma's search stops past this value (pymedphys' max_gamma); must be above 1.</param>
    /// <param name="InterpFraction">Gamma's search step is the distance over this (pymedphys' interp_fraction).</param>
    /// <param name="DepthShift">The depth-dose shift search, or null for none.</param>
    /// <param name="CentralAxisFallbackFraction">A profile is normalized at its central axis unless either side's value
    /// there is below this fraction of its maximum (the field is off the axis), when both are normalized to their maximum.
    /// 0.8 follows design/withdrawn/comparison-studies.md, F10.</param>
    /// <param name="ConstancyRegionFraction">The central fraction of the reference field over which constancy is averaged.</param>
    /// <param name="PassRatePercent">A comparison passes when at least this % of its tested points pass; 100, every point,
    /// by default. The windows use 95 (crcrewso, 2026-11-30).</param>
    /// <param name="ScaleBySession">Doses vs scans: scale each measuring session's curves by its PDD at dmax, not each
    /// curve on its own (MP7, <see cref="ProfileBatch.SessionScales"/>).</param>
    /// <param name="DepthOffsets">Fixed depth offsets by detector type and modality, applied as scans are read
    /// (<see cref="Profiles.DepthOffsets"/>); null for none.</param>
    public sealed record ProfileComparisonOptions(
        double DosePercent,
        double DistanceMm,
        ProfileTest Test = ProfileTest.Gamma,
        ProfileReference Reference = ProfileReference.Measured,
        double ProfileThresholdPercent = 10,
        double DepthDoseThresholdPercent = 10,
        bool Local = false,
        double MaxGamma = double.PositiveInfinity,
        double InterpFraction = 10,
        DepthShiftSearch? DepthShift = null,
        double CentralAxisFallbackFraction = 0.8,
        double ConstancyRegionFraction = 0.8,
        double PassRatePercent = 100,
        bool ScaleBySession = false,
        DepthOffsets? DepthOffsets = null)
    {
        public void Validate()
        {
            if (!(DosePercent > 0) || !double.IsFinite(DosePercent)) throw new ArgumentOutOfRangeException(nameof(DosePercent), "must be positive");
            if (!(DistanceMm >= 0) || !double.IsFinite(DistanceMm)) throw new ArgumentOutOfRangeException(nameof(DistanceMm), "must be 0 or more");
            if (Test == ProfileTest.Gamma && !(DistanceMm > 0)) throw new ArgumentOutOfRangeException(nameof(DistanceMm), "must be above 0 for gamma");
            if (!(MaxGamma > 1)) throw new ArgumentOutOfRangeException(nameof(MaxGamma), "must be above 1");
            if (!(ProfileThresholdPercent >= 0 && ProfileThresholdPercent < 100)) throw new ArgumentOutOfRangeException(nameof(ProfileThresholdPercent), "must be 0 or more and below 100");
            if (!(DepthDoseThresholdPercent >= 0 && DepthDoseThresholdPercent < 100)) throw new ArgumentOutOfRangeException(nameof(DepthDoseThresholdPercent), "must be 0 or more and below 100");
            if (!(CentralAxisFallbackFraction >= 0 && CentralAxisFallbackFraction < 1)) throw new ArgumentOutOfRangeException(nameof(CentralAxisFallbackFraction));
            if (!(ConstancyRegionFraction > 0 && ConstancyRegionFraction <= 1)) throw new ArgumentOutOfRangeException(nameof(ConstancyRegionFraction));
            if (!(PassRatePercent > 0 && PassRatePercent <= 100)) throw new ArgumentOutOfRangeException(nameof(PassRatePercent), "must be above 0 and at most 100");
            DepthShift?.Validate();
            DepthOffsets?.Validate();
        }

        /// <summary>The criterion as text: "Gamma 2%/2 mm/10%, global, measured reference".</summary>
        public override string ToString() =>
            CriterionText.Format(Test == ProfileTest.Gamma, DosePercent, DistanceMm, ProfileThresholdPercent, !Local)
            + (DepthDoseThresholdPercent != ProfileThresholdPercent ? FormattableString.Invariant($" (depth doses {DepthDoseThresholdPercent:0.###}%)") : "")
            + FormattableString.Invariant($", {Reference.ToString().ToLowerInvariant()} reference")
            + (DepthShift is { } s ? FormattableString.Invariant($", depth shift search ±{s.RangeMm:0.##} mm by {s.StepMm:0.###}, fitted {s.FitFromMm:0.#}-{s.FitToMm:0.#} mm above {s.FitAbovePercent:0.#}% of dmax") : "")
            + (PassRatePercent < 100 ? FormattableString.Invariant($", pass rate {PassRatePercent:0.##}%") : "")
            + (ScaleBySession ? ", scaled by each session's PDD" : "")
            + (DepthOffsets is { IsNone: false } o ? $", depth offsets: {o.Describe()}" : "");
    }

    /// <summary>
    /// One measuring session's depth dose at dmax (MP7, crcrewso 2026-12-04): every curve of the session is scaled by it,
    /// not normalized on its own. <paramref name="ScanReading"/> is the PDD's reading at <paramref name="DmaxDepthMm"/>,
    /// from a parabola through its points within 5 mm of the highest; <paramref name="Source"/> names that PDD.
    /// </summary>
    /// <param name="Pdd">The session's PDD as measured, for the depth shift: with <see cref="ProfileComparisonOptions.DepthShift"/>
    /// on, its shift against the dose applies to every curve of the session.</param>
    public sealed record SessionScale(double DmaxDepthMm, double ScanReading, string Source, Profile? Pdd = null);

    /// <summary>What one profile comparison found. Curves are normalized; positions are the scan's own.</summary>
    public sealed class ProfileComparisonResult
    {
        public required ProfileComparisonOptions Options { get; init; }

        /// <summary>The measured curve as compared: the scan's points inside the dose grid, normalized.</summary>
        public required Profile Measured { get; init; }

        /// <summary>The calculation at the measured positions (after any depth shift), normalized.</summary>
        public required Profile Calculated { get; init; }

        /// <summary>The normalization both sides got, and why when it isn't the usual one.</summary>
        public required NormalizationType Normalization { get; init; }
        public string? NormalizationNote { get; init; }

        /// <summary>
        /// With a <see cref="SessionScale"/>: the session's dmax in mm, and the calculation's dose there per unit of the
        /// scan's reading (Gy per reading unit). Null when the curve was normalized on its own.
        /// </summary>
        public double? SessionDmaxMm { get; init; }
        public double? SessionFactor { get; init; }

        /// <summary>Scan positions with no dose (outside the grid), left out.</summary>
        public required int PointsOutsideGrid { get; init; }

        /// <summary>A depth dose: the deepest position the dose grid reaches, in the scan's positions. Null for a profile, and between two scans.</summary>
        public double? DoseEndMm { get; init; }

        /// <summary>The tested reference positions and each one's value: gamma, or for the strict rule 0 for a pass and 1
        /// for a failure. NaN where the point wasn't tested (below the cutoff, or out of reach).</summary>
        public required double[] PointPositionsMm { get; init; }
        public required double[] PointValues { get; init; }

        public required int Analyzed { get; init; }
        public required int Passed { get; init; }
        public double PassRate => Analyzed == 0 ? double.NaN : 100.0 * Passed / Analyzed;

        /// <summary>At least <see cref="ProfileComparisonOptions.PassRatePercent"/> of the tested points pass; never with none tested.</summary>
        public bool Passes => Analyzed > 0 && Passed * 100.0 >= Options.PassRatePercent * Analyzed;

        /// <summary>The gamma result, for <see cref="ProfileTest.Gamma"/>.</summary>
        public GammaResult? Gamma { get; init; }
        public double? MeanGamma { get; init; }
        public double? MaxGammaFound { get; init; }

        /// <summary>The depth offset found by <see cref="ProfileComparisonOptions.DepthShift"/>: how far the measured
        /// depth dose sits deeper than the calculated one, in mm (negative: shallower). Null when not searched.</summary>
        public double? DepthShiftMm { get; init; }

        /// <summary>Mean |evaluated - reference| / reference in %, over the central part of the reference field
        /// (<see cref="ProfileComparisonOptions.ConstancyRegionFraction"/>); transverse profiles only.</summary>
        public double? ConstancyPercent { get; init; }

        /// <summary>FauxPID's profile metrics of each side (transverse profiles), from <see cref="ProfileMetrics"/>.</summary>
        public ProfileMetricsReport? MeasuredMetrics { get; init; }
        public ProfileMetricsReport? CalculatedMetrics { get; init; }

        /// <summary>
        /// PM2: the same metrics about each side's measuring session's field centre (<see cref="ProfileBatch.SessionCentres"/>),
        /// so tank alignment isn't read as the machine's. Null when not taken; a calculated dose keeps its nominal axis.
        /// </summary>
        public ProfileMetricsReport? MeasuredMetricsCentred { get; internal set; }
        public ProfileMetricsReport? CalculatedMetricsCentred { get; internal set; }

        /// <summary>The session centre each side's centred metrics were taken about, in mm; null when not taken.</summary>
        public double? MeasuredCentreMm { get; internal set; }
        public double? CalculatedCentreMm { get; internal set; }

        /// <summary>The metrics <paramref name="choice"/> asks for: about the nominal CAX, or the session centre where taken.</summary>
        public ProfileMetricsReport? MeasuredMetricsFor(ProfileMetricChoice choice) =>
            choice.AboutSessionCentre && MeasuredMetricsCentred is not null ? MeasuredMetricsCentred : MeasuredMetrics;
        public ProfileMetricsReport? CalculatedMetricsFor(ProfileMetricChoice choice) =>
            choice.AboutSessionCentre && CalculatedMetricsCentred is not null ? CalculatedMetricsCentred : CalculatedMetrics;

        /// <summary>Depth-dose metrics of each side (depth doses).</summary>
        public DepthDoseMetrics? MeasuredDepthDose { get; init; }
        public DepthDoseMetrics? CalculatedDepthDose { get; init; }

        /// <summary>Anything a reader of the number should know: metrics that couldn't be taken, fallbacks.</summary>
        public required IReadOnlyList<string> Notes { get; init; }

        /// <summary>
        /// This pair by region (D54): the two curves as compared, the reference side's points judged, under
        /// <paramref name="preset"/> (<see cref="Regions.RegionPreset.Default"/> when null). Null, with the reason, for
        /// what the regions leave alone. It adds to the pass rate above and changes none of it.
        /// </summary>
        public Regions.RegionReport? Regions(Regions.RegionPreset? preset, out string? notJudged) =>
            DSC.Library.Regions.RegionJudge.Of(Measured, Calculated, Options.Reference, preset ?? DSC.Library.Regions.RegionPreset.Default, out notJudged, DoseEndMm,
                MeasuredReach, CalculatedReach);

        /// <summary>
        /// How far each side goes before the two are cut to where both have points, so a note can say which one ended.
        /// Null for a depth dose.
        /// </summary>
        public Regions.CurveReach? MeasuredReach { get; init; }
        public Regions.CurveReach? CalculatedReach { get; init; }

        public override string ToString() => FormattableString.Invariant(
            $"{Measured.Scan}: {PassRate:0.00}% of {Analyzed} passed ({Options})");
    }

    /// <summary>
    /// Compares a measured profile with a calculated dose along the same line.
    /// <para>
    /// <b>Steps.</b> The dose is sampled at the scan's positions (<see cref="DoseLineSampler"/>); positions outside the
    /// grid are dropped from both sides. Both curves are normalized: a depth dose to its maximum, a transverse profile at
    /// its central axis, or to its maximum when the field is off the axis. A depth dose may then be shifted
    /// (<see cref="DepthShiftSearch"/>). The reference side's points are tested, by gamma or by the strict rule, and the
    /// constancy and metrics are taken.
    /// </para>
    /// <para>
    /// <b>The evaluated side.</b> When the measurement is the reference, the calculation is read at the grid's own nodes
    /// along the line, evenly spaced and exact, which is what <see cref="GammaShell"/> requires of its evaluation grid. When
    /// the calculation is the reference, the measurement is put on an even grid at its finest step by linear
    /// interpolation, the same interpolation the gamma search would make between its points.
    /// </para>
    /// </summary>
    public static class ProfileComparison
    {
        public static ProfileComparisonResult Compare(Profile measured, IDoseGrid grid, PhantomFrame frame,
            ProfileComparisonOptions options, string dosePath = "", SessionScale? session = null,
            DepthDoseFall? fall = null)
        {
            if (measured is null) throw new ArgumentNullException(nameof(measured));
            if (grid is null) throw new ArgumentNullException(nameof(grid));
            if (frame is null) throw new ArgumentNullException(nameof(frame));
            if (options is null) throw new ArgumentNullException(nameof(options));
            options.Validate();
            if (measured.Normalization != NormalizationType.AsMeasured)
                throw new ArgumentException("Pass the measured profile as measured; the comparison normalizes it.", nameof(measured));

            var notes = new List<string>();
            bool pdd = measured.Scan.CurveType == CurveType.Pdd;

            // A session's depth shift (MP7 with DepthShift on): its PDD's shift against this dose holds for every curve of
            // the session, so a profile reads the dose that much deeper too. A depth dose finds its own below.
            double sessionShift = 0;
            if (!pdd && session?.Pdd is { } sessionPdd && options.DepthShift is { } sessionSearch)
                sessionShift = FindDepthShift(sessionPdd, grid, frame, sessionSearch, options.DepthDoseThresholdPercent, new List<string>());
            if (sessionShift != 0)
            {
                var down = frame.Geometry.DirectionFor(CurveType.Pdd);
                frame = frame with
                {
                    AxisXMm = frame.AxisXMm + down.X * sessionShift,
                    SurfaceYMm = frame.SurfaceYMm + down.Y * sessionShift,
                    AxisZMm = frame.AxisZMm + down.Z * sessionShift,
                };
                notes.Add(FormattableString.Invariant($"the session's depth shift: the dose read {sessionShift:+0.0;-0.0;0} mm from the profile's depth"));
            }

            // 1. The scan's points that have a dose; the rest are counted and left out.
            var sampled = DoseLineSampler.Sample(grid, frame, measured, dosePath);
            var inside = new HashSet<double>(sampled.Calculated.Points.Select(p => p.Position.Millimetres));
            var measuredInside = With(measured, measured.Points.Where(p => inside.Contains(p.Position.Millimetres)));
            if (measuredInside.Points.Count < 3)
                throw new InvalidOperationException($"Only {measuredInside.Points.Count} of {measured.Points.Count} scan points lie inside the dose grid.");

            // 2. A depth-dose shift, by reading the calculation deeper or shallower.
            double shift = 0;
            if (pdd && options.DepthShift is { } search)
                shift = FindDepthShift(measuredInside, grid, frame, search, options.DepthDoseThresholdPercent, notes);
            var calculatedRaw = shift == 0 ? sampled.Calculated : Shifted(sampled.Calculated, grid, frame, shift, dosePath, notes);
            if (calculatedRaw.Points.Count != measuredInside.Points.Count)
            {
                var keep = new HashSet<double>(calculatedRaw.Points.Select(p => p.Position.Millimetres));
                measuredInside = With(measuredInside, measuredInside.Points.Where(p => keep.Contains(p.Position.Millimetres)));
            }

            // 3. Normalization, the same rule on both sides: the session's depth dose at dmax when there is one (MP7),
            // else each curve on its own.
            NormalizationType normalization;
            string? normNote;
            Profile m, c;
            double calcDivisor;
            double? sessionDose = session is null ? null : CentralAxisBlock(grid, frame, session.DmaxDepthMm + (pdd ? shift : 0));
            if (session is not null && sessionDose is > 0 && session.ScanReading > 0)
            {
                normalization = NormalizationType.SessionDepthDose;
                calcDivisor = sessionDose.Value;
                normNote = FormattableString.Invariant(
                    $"scaled by the session's depth dose at dmax {session.DmaxDepthMm:0.0} mm ({session.Source}): scan reading {session.ScanReading:G5} a.u., dose {calcDivisor:G5} Gy (3 × 3)");
                m = measuredInside.Normalize(normalization, session.ScanReading);
                c = calculatedRaw.Normalize(normalization, calcDivisor);
            }
            else
            {
                if (session is not null) notes.Add("not scaled by the session: the dose has no 3 × 3 block at its dmax");
                (normalization, normNote) = ChooseNormalization(measuredInside, calculatedRaw, pdd, options.CentralAxisFallbackFraction);
                m = measuredInside.Normalize(normalization);
                c = calculatedRaw.Normalize(normalization);
                calcDivisor = Divisor(calculatedRaw, normalization);
            }
            if (normNote is not null) notes.Add(normNote);

            // 4. The point test.
            bool refIsMeasured = options.Reference == ProfileReference.Measured;
            var reference = refIsMeasured ? m : c;
            var evaluated = refIsMeasured ? c : m;
            double cutoff = pdd ? options.DepthDoseThresholdPercent : options.ProfileThresholdPercent;
            double[] refPos = reference.Points.Select(p => p.Position.Millimetres).ToArray();
            double[] refVal = reference.Points.Select(p => p.Value).ToArray();

            // The evaluated curve as a function: the calculation read straight off the grid, or the measurement interpolated.
            Func<double, double?> evalAt = refIsMeasured
                ? p => DoseLineSampler.ValueAt(grid, frame, measured.Scan, p + shift) is { } v ? v / calcDivisor : null
                : p => InRange(m, p) ? ValueIn(m, p) : null;
            Func<double, double?> refAt = refIsMeasured
                ? p => InRange(m, p) ? ValueIn(m, p) : null
                : p => DoseLineSampler.ValueAt(grid, frame, measured.Scan, p + shift) is { } v ? v / calcDivisor : null;

            double[] pointValues;
            int analyzed, passed;
            GammaResult? gamma = null;
            double? meanGamma = null, maxGamma = null;
            if (options.Test == ProfileTest.Gamma)
            {
                var (evalPos, evalVal) = EvenEvaluation(refIsMeasured, grid, frame, measured.Scan, shift, calcDivisor, m,
                    refPos[0] - 2 * options.DistanceMm, refPos[^1] + 2 * options.DistanceMm);
                var gammaOptions = new GammaOptions(options.DosePercent, options.DistanceMm, cutoff, options.InterpFraction,
                    options.MaxGamma, options.Local, DegreeOfParallelism: 1);
                gamma = GammaShell.Compute(new GammaGrid(new[] { refPos }, refVal), new GammaGrid(new[] { evalPos }, evalVal), gammaOptions);
                pointValues = gamma.Gamma;
                analyzed = gamma.Analyzed;
                passed = gamma.Passed;
                var finite = pointValues.Where(double.IsFinite).ToArray();
                meanGamma = finite.Length > 0 ? finite.Average() : null;
                maxGamma = finite.Length > 0 ? finite.Max() : null;
                if (gamma.NotReached > 0) notes.Add($"{gamma.NotReached} reference point(s) out of the evaluated curve's reach, not evaluated");
            }
            else
            {
                (pointValues, analyzed, passed) = Strict(refPos, refVal, evalAt, refAt, options, cutoff);
            }

            // 5. Constancy and metrics.
            double? constancy = null;
            ProfileMetricsReport? mm = null, cm = null;
            DepthDoseMetrics? md = null, cd = null;
            if (pdd)
            {
                md = Try(() => DepthDoseMetrics.Of(m), "measured depth-dose metrics", notes);
                cd = Try(() => DepthDoseMetrics.Of(c), "calculated depth-dose metrics", notes);
            }
            else
            {
                constancy = Constancy(reference, evaluated, options.ConstancyRegionFraction, notes);
                mm = Metrics(m, "measured", notes);
                cm = Metrics(c, "calculated", notes);
                var wedge = WedgeAngle.For(measured, fall);
                (mm, cm) = WithWedgeAngles(mm, m, wedge, cm, c, wedge, notes);
            }

            return new ProfileComparisonResult
            {
                Options = options,
                Measured = m,
                Calculated = c,
                Normalization = normalization,
                NormalizationNote = normNote,
                SessionDmaxMm = normalization == NormalizationType.SessionDepthDose ? session!.DmaxDepthMm : null,
                SessionFactor = normalization == NormalizationType.SessionDepthDose ? calcDivisor / session!.ScanReading : null,
                PointsOutsideGrid = sampled.PointsOutsideGrid,
                DoseEndMm = pdd && DoseLineSampler.AtNodes(grid, frame, measured.Scan, 0, double.MaxValue).Positions is { Length: > 0 } nodes ? nodes[^1] - shift : null,
                PointPositionsMm = refPos,
                PointValues = pointValues,
                Analyzed = analyzed,
                Passed = passed,
                Gamma = gamma,
                MeanGamma = meanGamma,
                MaxGammaFound = maxGamma,
                DepthShiftMm = pdd && options.DepthShift is not null ? -shift : sessionShift != 0 ? -sessionShift : null,
                ConstancyPercent = constancy,
                MeasuredMetrics = mm,
                CalculatedMetrics = cm,
                MeasuredDepthDose = md,
                CalculatedDepthDose = cd,
                MeasuredReach = pdd ? null : DSC.Library.Regions.CurveReach.Of(measured),
                CalculatedReach = pdd ? null : DSC.Library.Regions.CurveReach.OfDose(measured, m),
                Notes = notes
            };
        }

        /// <summary>
        /// Compares two scans of the same curve (crcrewso, 2026-11-30: Scans vs scans). <paramref name="a"/> takes the
        /// result's <see cref="ProfileComparisonResult.Measured"/> place and <paramref name="b"/> its
        /// <see cref="ProfileComparisonResult.Calculated"/> place, so the figure, the metrics and the report read as for a
        /// dose with the sides renamed; <see cref="ProfileReference.Measured"/> makes A the reference.
        /// <para>
        /// The steps are the dose comparison's, with B read by linear interpolation instead of from a grid: a depth dose may
        /// be shifted first (B read deeper or shallower); only where the two curves overlap is compared; both are normalized
        /// by the same rule; gamma's evaluated side is put on an even grid at its own finest step.
        /// </para>
        /// </summary>
        public static ProfileComparisonResult Compare(Profile a, Profile b, ProfileComparisonOptions options,
            DepthDoseFall? fallA = null, DepthDoseFall? fallB = null)
        {
            if (a is null) throw new ArgumentNullException(nameof(a));
            if (b is null) throw new ArgumentNullException(nameof(b));
            if (options is null) throw new ArgumentNullException(nameof(options));
            options.Validate();
            if (a.Normalization != NormalizationType.AsMeasured || b.Normalization != NormalizationType.AsMeasured)
                throw new ArgumentException("Pass both scans as measured; the comparison normalizes them.");
            if (a.Scan.CurveType != b.Scan.CurveType)
                throw new ArgumentException($"A {a.Scan.CurveType} scan can't be compared with a {b.Scan.CurveType} scan.");
            if (a.Points.Count < 3 || b.Points.Count < 3) throw new InvalidOperationException("Each scan needs at least 3 points.");

            var notes = new List<string>();
            bool pdd = a.Scan.CurveType == CurveType.Pdd;

            // 1. A depth-dose shift: B read at depth + s fits A best.
            double shift = 0;
            if (pdd && options.DepthShift is { } search)
                shift = FindDepthShift(a, d => InRange(b, d) ? ValueIn(b, d) : null, search, options.DepthDoseThresholdPercent, notes);
            var bShifted = shift == 0 ? b : With(b, b.Points.Select(p => p with { Position = Distance.FromMillimetres(p.Position.Millimetres - shift) }));

            // 2. Only where both curves have points.
            var aIn = With(a, a.Points.Where(p => InRange(bShifted, p.Position.Millimetres)));
            var bIn = With(bShifted, bShifted.Points.Where(p => InRange(a, p.Position.Millimetres)));
            if (aIn.Points.Count < 3 || bIn.Points.Count < 3)
                throw new InvalidOperationException($"The scans overlap at only {Math.Min(aIn.Points.Count, bIn.Points.Count)} point(s).");

            // 3. Normalization, the same rule on both sides.
            bool refIsA = options.Reference == ProfileReference.Measured;
            var (nameA, nameB) = refIsA ? ("reference", "evaluated") : ("evaluated", "reference");
            var (normalization, normNote) = ChooseNormalization(aIn, bIn, pdd, options.CentralAxisFallbackFraction, nameA, nameB);
            if (normNote is not null) notes.Add(normNote);
            var m = aIn.Normalize(normalization);
            var c = bIn.Normalize(normalization);

            // 4. The point test.
            var reference = refIsA ? m : c;
            var evaluated = refIsA ? c : m;
            int outside = refIsA ? a.Points.Count - aIn.Points.Count : b.Points.Count - bIn.Points.Count;
            double cutoff = pdd ? options.DepthDoseThresholdPercent : options.ProfileThresholdPercent;
            double[] refPos = reference.Points.Select(p => p.Position.Millimetres).ToArray();
            double[] refVal = reference.Points.Select(p => p.Value).ToArray();
            Func<double, double?> evalAt = x => InRange(evaluated, x) ? ValueIn(evaluated, x) : null;
            Func<double, double?> refAt = x => InRange(reference, x) ? ValueIn(reference, x) : null;

            double[] pointValues;
            int analyzed, passed;
            GammaResult? gamma = null;
            double? meanGamma = null, maxGamma = null;
            if (options.Test == ProfileTest.Gamma)
            {
                var (evalPos, evalVal) = Even(evaluated);
                var gammaOptions = new GammaOptions(options.DosePercent, options.DistanceMm, cutoff, options.InterpFraction,
                    options.MaxGamma, options.Local, DegreeOfParallelism: 1);
                gamma = GammaShell.Compute(new GammaGrid(new[] { refPos }, refVal), new GammaGrid(new[] { evalPos }, evalVal), gammaOptions);
                pointValues = gamma.Gamma;
                analyzed = gamma.Analyzed;
                passed = gamma.Passed;
                var finite = pointValues.Where(double.IsFinite).ToArray();
                meanGamma = finite.Length > 0 ? finite.Average() : null;
                maxGamma = finite.Length > 0 ? finite.Max() : null;
                if (gamma.NotReached > 0) notes.Add($"{gamma.NotReached} reference point(s) out of the other scan's reach, not evaluated");
            }
            else
            {
                (pointValues, analyzed, passed) = Strict(refPos, refVal, evalAt, refAt, options, cutoff);
            }

            // 5. Constancy and metrics.
            double? constancy = null;
            ProfileMetricsReport? ma = null, mb = null;
            DepthDoseMetrics? da = null, db = null;
            if (pdd)
            {
                da = Try(() => DepthDoseMetrics.Of(m), nameA + " depth-dose metrics", notes);
                db = Try(() => DepthDoseMetrics.Of(c), nameB + " depth-dose metrics", notes);
            }
            else
            {
                constancy = Constancy(reference, evaluated, options.ConstancyRegionFraction, notes);
                ma = Metrics(m, nameA, notes);
                mb = Metrics(c, nameB, notes);
                (ma, mb) = WithWedgeAngles(ma, m, WedgeAngle.For(a, fallA), mb, c, WedgeAngle.For(b, fallB), notes);
            }

            return new ProfileComparisonResult
            {
                Options = options,
                Measured = m,
                Calculated = c,
                Normalization = normalization,
                NormalizationNote = normNote,
                PointsOutsideGrid = outside,
                PointPositionsMm = refPos,
                PointValues = pointValues,
                Analyzed = analyzed,
                Passed = passed,
                Gamma = gamma,
                MeanGamma = meanGamma,
                MaxGammaFound = maxGamma,
                DepthShiftMm = pdd && options.DepthShift is not null ? -shift : null,
                ConstancyPercent = constancy,
                MeasuredMetrics = ma,
                CalculatedMetrics = mb,
                MeasuredDepthDose = da,
                CalculatedDepthDose = db,
                MeasuredReach = pdd ? null : DSC.Library.Regions.CurveReach.Of(a),
                CalculatedReach = pdd ? null : DSC.Library.Regions.CurveReach.Of(b),
                Notes = notes
            };
        }

        /// <summary>
        /// Central axis for a transverse profile, unless either side's central-axis value is missing or below
        /// <paramref name="fallback"/> of its maximum, when both go to their maximum; a depth dose always to its maximum.
        /// </summary>
        /// <summary>
        /// A session's depth dose at dmax, from its PDD (MP7): the depth and reading at the top of a parabola fitted to the
        /// points within 5 mm of the highest, or the highest point itself when the fit doesn't peak inside that window.
        /// Null when the curve isn't a depth dose or has no positive reading.
        /// </summary>
        public static SessionScale? SessionFrom(Profile pdd, string source)
        {
            if (pdd is null) throw new ArgumentNullException(nameof(pdd));
            if (pdd.Scan.CurveType != CurveType.Pdd || pdd.Points.Count < 3) return null;
            var pts = pdd.Points.Select(p => (D: p.Position.Millimetres, V: p.Value)).ToArray();
            var top = pts.OrderByDescending(p => p.V).First();
            if (!(top.V > 0)) return null;
            var near = pts.Where(p => Math.Abs(p.D - top.D) <= 5).ToArray();
            if (near.Length >= 3 && FitParabola(near.Select(p => p.D - top.D).ToArray(), near.Select(p => p.V).ToArray()) is var (a, b, c0) && a < 0)
            {
                double at = -b / (2 * a);
                if (at >= near.Min(p => p.D) - top.D && at <= near.Max(p => p.D) - top.D)
                    return new SessionScale(top.D + at, c0 + b * at + a * at * at, source, pdd);
            }
            return new SessionScale(top.D, top.V, source, pdd);
        }

        /// <summary>Least squares v = a x² + b x + c; NaNs when the points don't fix it.</summary>
        private static (double A, double B, double C) FitParabola(double[] x, double[] v)
        {
            double s0 = x.Length, s1 = 0, s2 = 0, s3 = 0, s4 = 0, t0 = 0, t1 = 0, t2 = 0;
            for (int i = 0; i < x.Length; i++)
            {
                double xi = x[i], x2 = xi * xi;
                s1 += xi; s2 += x2; s3 += x2 * xi; s4 += x2 * x2;
                t0 += v[i]; t1 += xi * v[i]; t2 += x2 * v[i];
            }
            // [s4 s3 s2; s3 s2 s1; s2 s1 s0] [a b c] = [t2 t1 t0], by Cramer's rule.
            double Det(double a1, double a2, double a3, double b1, double b2, double b3, double c1, double c2, double c3) =>
                a1 * (b2 * c3 - b3 * c2) - a2 * (b1 * c3 - b3 * c1) + a3 * (b1 * c2 - b2 * c1);
            double d = Det(s4, s3, s2, s3, s2, s1, s2, s1, s0);
            if (Math.Abs(d) < 1e-12) return (double.NaN, double.NaN, double.NaN);
            return (Det(t2, s3, s2, t1, s2, s1, t0, s1, s0) / d, Det(s4, t2, s2, s3, t1, s1, s2, t0, s0) / d, Det(s4, s3, t2, s3, s2, t1, s2, s1, t0) / d);
        }

        /// <summary>
        /// The dose on the central axis at a depth, averaged over a 3 x 3 block across the beam one voxel apart, as the
        /// global reference dose's central-axis maximum is; read by interpolation, so between voxel planes too. In the
        /// grid's own units; null when the block falls outside the grid.
        /// </summary>
        public static double? CentralAxisBlock(IDoseGrid grid, PhantomFrame frame, double depthMm)
        {
            if (grid is null) throw new ArgumentNullException(nameof(grid));
            if (frame is null) throw new ArgumentNullException(nameof(frame));
            // The axis point at the exact depth (a profile's ScanKey would round the depth), then a voxel either way across.
            var axis = DoseLineSampler.PointFor(frame, new ScanKey(CurveType.Pdd), depthMm);
            var cross = frame.Geometry.DirectionFor(CurveType.Crossplane);
            var inplane = frame.Geometry.DirectionFor(CurveType.Inplane);
            double sx = Math.Abs(grid.XRes), sz = Math.Abs(grid.ZRes);
            double sum = 0;
            foreach (double i in new[] { -sz, 0, sz })
                foreach (double c in new[] { -sx, 0, sx })
                {
                    double x = axis.X + cross.X * c + inplane.X * i, y = axis.Y + cross.Y * c + inplane.Y * i, z = axis.Z + cross.Z * c + inplane.Z * i;
                    if (!GridLines.Contains(grid, x, y, z)) return null;
                    sum += grid.ValueAt(x, y, z);
                }
            return sum / 9;
        }

        internal static (NormalizationType Type, string? Note) ChooseNormalization(Profile measured, Profile calculated, bool pdd, double fallback,
            string measuredName = "measured", string calculatedName = "calculated")
        {
            if (pdd) return (NormalizationType.Maximum, null);
            foreach (var (side, p) in new[] { (measuredName, measured), (calculatedName, calculated) })
            {
                if (!InRange(p, 0)) return (NormalizationType.Maximum, $"normalized to the maximum: the {side} curve doesn't reach the central axis");
                double cax = p.ValueAt(Distance.Zero);
                if (cax < fallback * p.MaximumValue)
                    return (NormalizationType.Maximum, FormattableString.Invariant(
                        $"normalized to the maximum: the {side} central-axis value is {100 * cax / p.MaximumValue:0.#}% of its maximum, below {100 * fallback:0}%"));
            }
            return (NormalizationType.CentralAxis, null);
        }

        private static double Divisor(Profile p, NormalizationType type) =>
            type == NormalizationType.CentralAxis ? p.ValueAt(Distance.Zero) : p.MaximumValue;

        /// <summary>
        /// The strict rule along the line, at each reference point at or above the cutoff: pass when |e - r| is within
        /// the tolerance (of the reference maximum, or of r when local); else, with a distance, pass when e lies between
        /// the reference's lowest and highest value at r's position plus and minus the distance (those inside the curve).
        /// HandWrittenComparer's order, in one dimension.
        /// </summary>
        internal static (double[] Values, int Analyzed, int Passed) Strict(double[] refPos, double[] refVal,
            Func<double, double?> evalAt, Func<double, double?> refAt, ProfileComparisonOptions o, double thresholdPercent)
        {
            double max = refVal.Max();
            var values = new double[refPos.Length];
            int analyzed = 0, passed = 0;
            for (int i = 0; i < refPos.Length; i++)
            {
                values[i] = double.NaN;
                double r = refVal[i];
                if (r < max * thresholdPercent / 100) continue;
                if (evalAt(refPos[i]) is not { } e) continue;
                analyzed++;
                double allowed = (o.Local ? r : max) * o.DosePercent / 100;
                bool ok = Math.Abs(e - r) <= allowed;
                if (!ok && o.DistanceMm > 0)
                {
                    double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
                    int n = 0;
                    foreach (double d in new[] { -o.DistanceMm, o.DistanceMm })
                        if (refAt(refPos[i] + d) is { } v) { n++; lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
                    ok = n > 0 && e >= lo && e <= hi;
                }
                if (ok) passed++;
                values[i] = ok ? 0 : 1;
            }
            return (values, analyzed, passed);
        }

        /// <summary>
        /// The depth offset that best fits: the calculation read at depth + s, each curve to its own maximum, compared at
        /// the measured depths from <see cref="DepthShiftSearch.FitFromMm"/> to <see cref="DepthShiftSearch.FitToMm"/>
        /// where the measurement is above the cutoff and at or above <see cref="DepthShiftSearch.FitAbovePercent"/> of its
        /// maximum, by mean squared difference. Ties go to the smaller |s|. Returns s.
        /// </summary>
        internal static double FindDepthShift(Profile measured, IDoseGrid grid, PhantomFrame frame, DepthShiftSearch search,
            double thresholdPercent, List<string> notes) =>
            FindDepthShift(measured, d => DoseLineSampler.ValueAt(grid, frame, measured.Scan, d), search, thresholdPercent, notes);

        /// <summary>As above, with the other curve read by <paramref name="other"/> at a depth: a dose, or a second scan.</summary>
        internal static double FindDepthShift(Profile measured, Func<double, double?> other, DepthShiftSearch search,
            double thresholdPercent, List<string> notes)
        {
            double[] depth = measured.Points.Select(p => p.Position.Millimetres).ToArray();
            double[] mv = measured.Points.Select(p => p.Value).ToArray();
            double mMax = mv.Max();
            int steps = (int)Math.Round(search.RangeMm / search.StepMm);
            double best = 0, bestScore = double.PositiveInfinity;
            for (int k = -steps; k <= steps; k++)
            {
                double s = k * search.StepMm;
                var c = depth.Select(d => other(d + s)).ToArray();
                double cMax = c.Where(v => v.HasValue).Select(v => v!.Value).DefaultIfEmpty(0).Max();
                if (!(cMax > 0)) continue;
                double sum = 0;
                int n = 0;
                for (int i = 0; i < depth.Length; i++)
                {
                    if (depth[i] < search.FitFromMm || depth[i] > search.FitToMm || c[i] is not { } cv) continue;
                    double mn = mv[i] / mMax;
                    if (mn * 100 < thresholdPercent || mn * 100 < search.FitAbovePercent) continue;
                    double diff = mn - cv / cMax;
                    sum += diff * diff;
                    n++;
                }
                if (n < 5) continue;
                double score = sum / n;
                if (score < bestScore - 1e-15 || (Math.Abs(score - bestScore) <= 1e-15 && Math.Abs(s) < Math.Abs(best)))
                {
                    bestScore = score;
                    best = s;
                }
            }
            if (double.IsPositiveInfinity(bestScore))
                notes.Add(FormattableString.Invariant($"depth shift: too few points from {search.FitFromMm:0.#} to {search.FitToMm:0.#} mm above {search.FitAbovePercent:0.#}% of dmax to fit; no shift applied"));
            return best;
        }

        private static Profile Shifted(Profile calculated, IDoseGrid grid, PhantomFrame frame, double shift,
            string dosePath, List<string> notes)
        {
            var points = new List<ProfilePoint>();
            foreach (var p in calculated.Points)
                if (DoseLineSampler.ValueAt(grid, frame, calculated.Scan, p.Position.Millimetres + shift) is { } v)
                    points.Add(new ProfilePoint(p.Position, v, null));
            int lost = calculated.Points.Count - points.Count;
            if (lost > 0) notes.Add($"depth shift: {lost} point(s) moved outside the grid and were left out");
            return new Profile(calculated.Beam, calculated.Scan, points, calculated.Conditions,
                calculated.Source with { Reader = calculated.Source.Reader + FormattableString.Invariant($" (read {shift:+0.0##;-0.0##} mm deeper)") },
                NormalizationType.AsMeasured, calculated.Correction, null, calculated.ValueScale);
        }

        /// <summary>The evaluated side on an even grid: the calculation at the grid's nodes, or the measurement interpolated
        /// at its own finest step.</summary>
        private static (double[] Positions, double[] Values) EvenEvaluation(bool calculationIsEvaluated, IDoseGrid grid,
            PhantomFrame frame, ScanKey scan, double shift, double calcDivisor, Profile measuredNormalized,
            double fromMm, double toMm)
        {
            if (calculationIsEvaluated)
            {
                var (pos, val) = DoseLineSampler.AtNodes(grid, frame, scan, fromMm + shift, toMm + shift);
                return (pos.Select(p => p - shift).ToArray(), val.Select(v => v / calcDivisor).ToArray());
            }
            return Even(measuredNormalized);
        }

        /// <summary>
        /// A curve on an even grid, by linear interpolation: what gamma needs of its evaluated side. The step puts every
        /// measured point on a node (<see cref="EvenStep"/>), so gamma's own interpolation follows the curve exactly and
        /// cuts no corners at a steep penumbra (release to-do FX6).
        /// </summary>
        private static (double[] Positions, double[] Values) Even(Profile curve)
        {
            double[] mp = curve.Points.Select(p => p.Position.Millimetres).ToArray();
            double step = EvenStep(mp);
            int n = (int)Math.Floor((mp[^1] - mp[0]) / step + 1e-6) + 1;
            var positions = Enumerable.Range(0, n).Select(i => mp[0] + i * step).ToArray();
            // The last node on the last point, not a rounding error short of it, where gamma would find it outside the grid.
            if (Math.Abs(positions[^1] - mp[^1]) < 1e-6) positions[^1] = mp[^1];
            return (positions, positions.Select(p => curve.ValueAt(Distance.FromMillimetres(Math.Min(p, mp[^1])))).ToArray());
        }

        /// <summary>The finest step's largest divisor (step / k, k up to 100, not under 0.01 mm) on which every point lies;
        /// failing that, 0.01 mm or the finest step if smaller, where the corners cut are far below any criterion.</summary>
        internal static double EvenStep(IReadOnlyList<double> positionsMm)
        {
            double finest = Enumerable.Range(1, positionsMm.Count - 1).Select(i => positionsMm[i] - positionsMm[i - 1]).Where(d => d > 1e-9).Min();
            for (int k = 1; k <= 100 && finest / k >= 0.01 - 1e-12; k++)
            {
                double step = finest / k;
                if (positionsMm.All(p => { double q = (p - positionsMm[0]) / step; return Math.Abs(q - Math.Round(q)) < 1e-6; }))
                    return step;
            }
            return Math.Min(finest, 0.01);
        }

        /// <summary>Mean |evaluated - reference| / reference in %, at the reference points within the central
        /// <paramref name="fraction"/> of the reference field (between its 50% edges, about their midpoint).</summary>
        internal static double? Constancy(Profile reference, Profile evaluated, double fraction, List<string> notes)
        {
            try
            {
                var line = ProfileLine.From(reference);
                var (left, right) = ProfileMetrics.FieldEdges(line, 0);
                double centre = (left + right) / 2, half = (right - left) / 2 * fraction;
                var terms = new List<double>();
                foreach (var p in reference.Points)
                {
                    double x = p.Position.Millimetres;
                    if (x < centre - half - 1e-9 || x > centre + half + 1e-9 || !(p.Value > 0) || !InRange(evaluated, x)) continue;
                    terms.Add(Math.Abs(ValueIn(evaluated, x) - p.Value) / p.Value);
                }
                if (terms.Count == 0) { notes.Add("constancy: no reference points in the central field"); return null; }
                return 100 * terms.Average();
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                notes.Add("constancy: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// FauxPID's nine metrics as <see cref="ProfileMetrics.All(Profile, double, IecBanding)"/> takes them (in the nominal
        /// plane, axis at 0), but each on its own: a metric the curve can't support is NaN and named in the notes, rather than
        /// losing the rest. A half-beam field, for example, has a field size and offset but no flatness about its axis.
        /// Where the curve ends inside the field, whatever needs both edges is left out too (FX72); flatness by variance and
        /// CAX ratio and the CAX point symmetry, taken about the axis, then cover their share of what there is.
        /// </summary>
        /// <param name="centreMm">The axis the metrics are taken about, in the scan's own (measured) millimetres: 0, the
        /// nominal CAX, or a session's field centre (PM2); divided by the magnification with the positions.</param>
        internal static ProfileMetricsReport? Metrics(Profile p, string side, List<string> notes, double centreMm = 0)
        {
            ProfileLine line;
            double magnification;
            try
            {
                magnification = ProfileLine.MagnificationOf(p);
                line = ProfileLine.From(p).ProjectedToNominal(magnification);
            }
            catch (ArgumentException ex) { notes.Add($"{side} profile metrics: {ex.Message}"); return null; }
            var failed = new List<string>();
            static double Quiet(Func<double> f)
            {
                try { return f(); }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { return double.NaN; }
            }
            double M(string name, Func<double> f)
            {
                try { return f(); }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { failed.Add(name); return double.NaN; }
            }
            double cax = centreMm / magnification;
            bool whole = true;
            try { whole = ProfileMetrics.EdgesReached(line, cax) is (true, true); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException) { }   // no edges at all: each metric says so below
            var cut = new List<string>();
            double E(string name, Func<double> f)
            {
                if (whole) return M(name, f);
                cut.Add(name);
                return double.NaN;
            }
            var report = new ProfileMetricsReport(
                E("field size", () => ProfileMetrics.FieldSize(line, cax)),
                E("CAX offset", () => ProfileMetrics.CaxOffset(line, cax)),
                M("flatness by variance", () => ProfileMetrics.FlatnessByVariance(line, cax)),
                E("IEC flatness", () => ProfileMetrics.FlatnessByRatioIec(line, cax)),
                E("CAX variance", () => ProfileMetrics.FlatnessByCaxVariance(line, cax)),
                M("CAX ratio", () => ProfileMetrics.FlatnessByCaxRatio(line, cax)),
                M("CAX point symmetry", () => ProfileMetrics.SymmetryByCaxPointDifference(line, cax)),
                E("IEC point symmetry", () => ProfileMetrics.SymmetryByPointRatioIec(line, cax)),
                E("area symmetry", () => ProfileMetrics.SymmetryByArea(line, cax)),
                magnification,
                FieldWidthMm: E("field width", () => ProfileMetrics.FieldWidth(line, cax)),
                // The half-field banding is the other reading of the same two IEC metrics: no note of its own when it fails.
                FlatnessByRatioIecHalfFieldPercent: whole ? Quiet(() => ProfileMetrics.FlatnessByRatioIec(line, cax, IecBanding.HalfField)) : double.NaN,
                SymmetryByPointRatioIecHalfFieldPercent: whole ? Quiet(() => ProfileMetrics.SymmetryByPointRatioIec(line, cax, IecBanding.HalfField)) : double.NaN,
                SymmetryByAreaIntegratedPercent: E("integrated area symmetry", () => ProfileMetrics.SymmetryByAreaIntegrated(line, cax)));
            if (failed.Count > 0) notes.Add($"{side} profile metrics not taken: {string.Join(", ", failed)}");
            if (cut.Count > 0) notes.Add($"{side} profile metrics not taken, as the compared part ends before a field edge: {string.Join(", ", cut)}");
            return report;
        }

        /// <summary>
        /// PM4: both sides' reports with their wedge angles, each read from its normalized curve (a slope of ln(dose), which
        /// no scaling changes), and one note saying how, beside the header's angle. Unchanged for an open field.
        /// </summary>
        private static (ProfileMetricsReport? A, ProfileMetricsReport? B) WithWedgeAngles(ProfileMetricsReport? a, Profile curveA, WedgeAngle.Reading? readA,
            ProfileMetricsReport? b, Profile curveB, WedgeAngle.Reading? readB, List<string> notes)
        {
            if (readA?.Problem is { } why) notes.Add($"wedge angle not taken: {why}");
            double? angleA = readA?.Of(curveA), angleB = readB?.Of(curveB);
            if (angleA is not null || angleB is not null)
            {
                var (first, second) = (readA ?? readB!, readB ?? readA!);
                string headers = first.HeaderDegrees == second.HeaderDegrees ? FormattableString.Invariant($"the header says {first.HeaderDegrees:0.#}°")
                    : FormattableString.Invariant($"the headers say {first.HeaderDegrees:0.#}° and {second.HeaderDegrees:0.#}°");
                notes.Add($"wedge angle at 10 cm deep {(angleA is null ? readB : readA)!.How}; {headers}");
            }
            return (a is null ? null : a with { WedgeAngleDegrees = angleA ?? double.NaN }, b is null ? null : b with { WedgeAngleDegrees = angleB ?? double.NaN });
        }

        /// <summary>
        /// PM2: <paramref name="result"/>, a batch's own fresh result, with its metrics also taken about each side's session
        /// centre, in mm (null: that side not centred). Transverse profiles only; anything else comes back unchanged.
        /// </summary>
        public static ProfileComparisonResult Centred(ProfileComparisonResult result, double? measuredCentreMm, double? calculatedCentreMm)
        {
            ArgumentNullException.ThrowIfNull(result);
            if (result.MeasuredMetrics is null && result.CalculatedMetrics is null) return result;
            // A metric the curve can't support is already named in the notes for the nominal axis; here it is just NaN.
            var notes = new List<string>();
            var mm = measuredCentreMm is { } a ? Metrics(result.Measured, "measured (session centre)", notes, a) : null;
            var cm = calculatedCentreMm is { } b ? Metrics(result.Calculated, "calculated (session centre)", notes, b) : null;
            // The wedge angle is a slope, the same about either centre.
            result.MeasuredMetricsCentred = mm is null ? null : mm with { WedgeAngleDegrees = result.MeasuredMetrics?.WedgeAngleDegrees ?? double.NaN };
            result.CalculatedMetricsCentred = cm is null ? null : cm with { WedgeAngleDegrees = result.CalculatedMetrics?.WedgeAngleDegrees ?? double.NaN };
            result.MeasuredCentreMm = mm is null ? null : measuredCentreMm;
            result.CalculatedCentreMm = cm is null ? null : calculatedCentreMm;
            return result;
        }

        private static T? Try<T>(Func<T> f, string what, List<string> notes) where T : class
        {
            try { return f(); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
            {
                notes.Add($"{what}: {ex.Message}");
                return null;
            }
        }

        /// <summary>The value at x, which <see cref="InRange"/> allows a hair past either end, clamped onto the curve.</summary>
        private static double ValueIn(Profile p, double x) => p.ValueAt(Distance.FromMillimetres(
            Math.Clamp(x, p.PositionRange.Min.Millimetres, p.PositionRange.Max.Millimetres)));

        private static bool InRange(Profile p, double x) =>
            x >= p.PositionRange.Min.Millimetres - 1e-9 && x <= p.PositionRange.Max.Millimetres + 1e-9;

        private static Profile With(Profile p, IEnumerable<ProfilePoint> points) =>
            new(p.Beam, p.Scan, points, p.Conditions, p.Source, p.Normalization, p.Correction, p.CorrectionDescription, p.ValueScale);
    }
}
