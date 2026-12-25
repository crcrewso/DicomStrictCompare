using System;
using DSC.Library.Units;

namespace DSC.Library.Profiles
{
    /// <summary>
    /// A calculated three dimensional dose for one beam, sitting in the same collection as the
    /// measurements it will be compared against.
    /// <para>
    /// A volume is not a set of profiles and cannot enumerate them: it yields one for any line asked
    /// of it. That sampling, which returns a <see cref="Profile"/> so measured and calculated are the
    /// same type and one code path compares them, is <see cref="DoseLineSampler"/>. The phantom geometry
    /// it rests on is in <see cref="PhantomFrame"/> (a prototype convention, 2026-11-17).
    /// </para>
    /// </summary>
    public sealed class DoseVolume
    {
        public BeamKey Beam { get; }

        /// <summary>
        /// The dose grid, <b>in gray</b> for an absolute volume (crcrewso, 2026-12-24). Named Grid rather than Dose because
        /// <c>volume.Dose.Dose</c> read badly.
        /// <para>
        /// <b>Scaled once, never per voxel.</b> The conversion from stored integers happens in a
        /// single traversal when the file is read, not on each access. HandWrittenComparer calls
        /// GetPointDose eight times per evaluated point - source, target and six DTA neighbours - so
        /// at 8,080,200 voxels that is about 65 million reads per comparison, and a multiply plus a
        /// bounds-checked decode on each would be real cost for no benefit. Scaling once is also what
        /// removes the double-scaling trap: a grid already in dose units has no stray factor left to
        /// apply by accident.
        /// </para>
        /// <para>
        /// Doubles rather than anything wider. The source carries at most about seven significant
        /// figures - the reference grids reach 2,904,474 of the 32-bit range - against a double's
        /// fifteen or sixteen, so there is no precision to be gained; C# has no binary128, and decimal
        /// is a decimal format with no hardware support and would not work with the existing engine.
        /// </para>
        /// <para>
        /// <b>Do not multiply by <c>DoseMatrixOptimal.Scaling</c>.</b> Measured 2026-11-08: the values
        /// are already scaled - the maximum of <c>RD.UnitTest.P1Ref.X-100A-10.0-1</c> reads 1.017791
        /// Gy against a stored integer maximum of 2,904,474 and a factor of 3.5042182425e-07 - and
        /// that property carries the factor without it being applied to anything. Applying it again
        /// would scale every dose by about three ten-millionths and nothing would complain.
        /// </para>
        /// </summary>
        public DoseMatrixOptimal Grid { get; }

        /// <summary>
        /// Whether this volume's values are absolute gray or a relative percentage. Required:
        /// there is no sensible default, and reading one as the other is silent.
        /// <see cref="ValueScale.ArbitraryUnits"/> is refused - a calculated dose always has units.
        /// </summary>
        public ValueScale Scale { get; }

        /// <summary>
        /// The monitor units of the delivery this dose was calculated for, where the source provides
        /// them - from an RT Plan's <c>BeamMeterset</c>.
        /// <para>
        /// <b>Recorded, never applied</b> (crcrewso, 2026-11-08): "MU should be a parameter of the
        /// DoseVolume, if it exists, but should not be used to change the dose." A dose from a plan is
        /// the dose that plan calculated; MU is metadata about the delivery that produced it.
        /// </para>
        /// <para>
        /// In particular the convention that 1 MU gives 1 cGy at the depth of maximum dose is a
        /// calibration a site adopts, not a property of the data, so nothing derives dose from MU or
        /// MU from dose. Measured, as an illustration: the 100 MU beam in
        /// <c>RD.UnitTest.P1Ref.X-100A-10.0-1</c> peaks at 101.7791 cGy, so this dataset sits at
        /// 1.018 cGy/MU rather than 1.000.
        /// </para>
        /// </summary>
        public double? MonitorUnits { get; }

        public MeasurementConditions Conditions { get; }
        public Provenance Source { get; }

        /// <summary>
        /// FrameOfReferenceUID (0020,0052): the coordinate system this grid's positions are in.
        /// <para>
        /// This is what makes an RT Dose to RT Dose comparison safe without any transform. Two grids
        /// sharing a frame of reference have coordinates that mean the same thing, so they can be
        /// compared where they overlap. Two grids in different frames cannot, however similar their
        /// numbers look. Measured: all 26 reference doses and all 9 plans share one frame.
        /// </para>
        /// </summary>
        public string? FrameOfReferenceUID { get; }

        /// <summary>
        /// How the phantom was positioned and where the gantry was, which is what fixes the mapping
        /// from a scan's axes onto this grid's coordinates. Null when the plan was not available to
        /// say.
        /// </summary>
        public ScanGeometry? Geometry { get; }

        /// <summary>
        /// Takes a grid whose values are <b>already in gray</b>. Private, so that every caller
        /// goes through a factory that names the unit it is handing over - the same principle as
        /// <see cref="Dose.FromCentigray"/>, and the thing that prevents a silent factor of a hundred.
        /// </summary>
        private DoseVolume(
            BeamKey beam,
            DoseMatrixOptimal grid,
            ValueScale scale,
            double? monitorUnits,
            MeasurementConditions? conditions,
            Provenance? source,
            string? frameOfReferenceUid,
            ScanGeometry? geometry)
        {
            Beam = beam ?? throw new ArgumentNullException(nameof(beam));
            Grid = grid ?? throw new ArgumentNullException(nameof(grid));
            if (!Enum.IsDefined(typeof(ValueScale), scale))
                throw new ArgumentOutOfRangeException(nameof(scale), "A dose volume must state its scale.");
            if (scale == ValueScale.ArbitraryUnits)
                throw new ArgumentOutOfRangeException(nameof(scale),
                    "A calculated dose is never in arbitrary units - that is what an uncalibrated detector produces. "
                    + "Use AbsoluteGray or RelativePercent.");
            Scale = scale;
            MonitorUnits = monitorUnits;
            Conditions = conditions ?? MeasurementConditions.Empty;
            Source = source ?? Provenance.Unknown;
            FrameOfReferenceUID = frameOfReferenceUid;
            Geometry = geometry;
        }

        /// <summary>
        /// For a grid whose values are in gray, as DICOM stores them, or for a relative one. There is no factory for a
        /// centigray grid because nothing reads one.
        /// </summary>
        public static DoseVolume FromGrayGrid(
            BeamKey beam,
            DoseMatrixOptimal grid,
            ValueScale scale = ValueScale.AbsoluteGray,
            double? monitorUnits = null,
            MeasurementConditions? conditions = null,
            Provenance? source = null,
            string? frameOfReferenceUid = null,
            ScanGeometry? geometry = null) =>
            new(beam, grid, scale, monitorUnits, conditions, source, frameOfReferenceUid, geometry);

        public bool IsAbsolute => Scale == ValueScale.AbsoluteGray;

        /// <summary>
        /// The maximum dose. The grid is already gray, so this reads it rather than converting.
        /// Null for a relative volume, whose maximum is a percentage and not a dose - see
        /// <see cref="MaximumRelativePercent"/>.
        /// </summary>
        public Dose? MaximumDose =>
            IsAbsolute ? Dose.FromGray(Grid.MaxPointDose.Dose) : null;

        /// <summary>The maximum value of a relative volume, as a percentage. Null for an absolute one.</summary>
        public double? MaximumRelativePercent =>
            IsAbsolute ? null : Grid.MaxPointDose.Dose;

        /// <summary>
        /// Whether this volume can be compared with another, for the RT Dose to RT Dose case.
        /// <para>
        /// Two conditions, and no transform. The scales must match, because converting between
        /// absolute and relative needs a normalization point only the user knows. And the frames of
        /// reference must match, because that is what makes two sets of coordinates mean the same
        /// thing - without it the grids might overlap numerically while describing different space.
        /// </para>
        /// <para>
        /// A frame of reference that is unknown on either side is treated as a mismatch. Comparing on
        /// the hope that two grids share a coordinate system is exactly the kind of assumption that
        /// produces a confident wrong answer.
        /// </para>
        /// </summary>
        public bool IsComparableWith(DoseVolume other)
        {
            if (other is null) return false;
            if (other.Scale != Scale) return false;
            return FrameOfReferenceUID is { Length: > 0 }
                   && string.Equals(FrameOfReferenceUID, other.FrameOfReferenceUID, StringComparison.Ordinal);
        }

        /// <summary>Why <see cref="IsComparableWith"/> said no, for a message a user can act on.</summary>
        public string DescribeIncomparability(DoseVolume other)
        {
            if (other is null) return "the other volume is null";
            if (IsComparableWith(other)) return "nothing";
            if (other.Scale != Scale)
                return $"this volume is {Scale} and the other is {other.Scale}";
            if (FrameOfReferenceUID is not { Length: > 0 })
                return "this volume has no FrameOfReferenceUID, so its coordinates cannot be known to "
                     + "mean the same as another's";
            if (other.FrameOfReferenceUID is not { Length: > 0 })
                return "the other volume has no FrameOfReferenceUID";
            return $"different frames of reference: {FrameOfReferenceUID} and {other.FrameOfReferenceUID}";
        }

        public override string ToString()
        {
            string mu = MonitorUnits.HasValue
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, ", {0:0.##} MU", MonitorUnits.Value)
                : string.Empty;
            return $"{Beam} dose ({Scale}{mu}, {Source})";
        }
    }
}
