using System.Globalization;
using DSC.Library;
using DSC.Library.Matching;
using DSC.Library.Profiles;
using DSC.Library.Resampling;
using DSC.Library.Results.DICOM;

namespace DSC.Shared.Graphs;

public enum CurveKind
{
    /// <summary>Along the beam axis, into the phantom.</summary>
    DepthDose,
    /// <summary>Across the beam along patient x, at a depth.</summary>
    Crossplane,
    /// <summary>Across the beam along patient z, at a depth.</summary>
    Inplane,
    /// <summary>A cylinder about the patient's long axis, unwrapped: a picture, not a curve (<see cref="SectionFigure"/>).</summary>
    Cylinder,
    /// <summary>The three planes through the isocentre and two at 45°: pictures too.</summary>
    Planes
}

/// <summary>One curve of a matched pair, both sides sampled at the same positions. NaN where a grid has no value.</summary>
public sealed record ProfileCurve(
    string Title,
    string AxisLabel,
    string ValueLabel,
    double[] Positions,
    double[] Source,
    double[] Target,
    string SourceName,
    string TargetName,
    string Tag = "",
    bool IsDepthDose = false)
{
    /// <summary>Points where both grids have a value, for a plotting library that cannot take NaN.</summary>
    public (double[] Positions, double[] Source, double[] Target) Overlap()
    {
        var keep = Enumerable.Range(0, Positions.Length)
            .Where(i => !double.IsNaN(Source[i]) && !double.IsNaN(Target[i])).ToArray();
        return (keep.Select(i => Positions[i]).ToArray(),
                keep.Select(i => Source[i]).ToArray(),
                keep.Select(i => Target[i]).ToArray());
    }
}

/// <summary>One dose grid in memory, with the beam axis its curves run along and the y depth is measured from.</summary>
public sealed class LoadedDose
{
    public required RTDoseWithPlan Dose { get; init; }
    public required DoseMatrixOptimal Grid { get; init; }
    public required double AxisX { get; init; }
    /// <summary>Depth 0: the water surface from <see cref="Frame"/>, else the isocentre plane, else the grid's edge.</summary>
    public required double SurfaceY { get; init; }
    public required double AxisZ { get; init; }
    /// <summary>The Doses vs scans frame, or null when it can't be placed (<see cref="FrameNote"/> says why).</summary>
    public PhantomFrame? Frame { get; init; }
    /// <summary>Where the axis and depth 0 came from, for the status line.</summary>
    public required string FrameNote { get; init; }
    /// <summary>Why <see cref="Frame"/> is null.</summary>
    public string? Refusal { get; init; }
}

/// <summary>A matched pair with both grids in memory, taken through the source's axis and surface.</summary>
public sealed class LoadedPair
{
    public required MatchedDosePair Pair { get; init; }
    public required DoseMatrixOptimal Source { get; init; }
    public required DoseMatrixOptimal Target { get; init; }
    public required double AxisX { get; init; }
    public required double SurfaceY { get; init; }
    public required double AxisZ { get; init; }
    public PhantomFrame? Frame { get; init; }
    public required string FrameNote { get; init; }
    /// <summary>Why <see cref="Frame"/> is null.</summary>
    public string? Refusal { get; init; }

    /// <summary>The evaluated dose along a line, scaled for MU when the pair was matched so, as the comparison scales it.</summary>
    internal double[] TargetAlong(GridAxis axis, double a, double b, double[] positions)
    {
        var values = GridLines.Along(Target, axis, a, b, positions);
        if (Pair.DoseScale != 1) for (int i = 0; i < values.Length; i++) values[i] *= Pair.DoseScale;
        return values;
    }

    internal string TargetName => Path.GetFileName(Pair.Target.Dose.SourcePath)
        + (Pair.DoseScale != 1 ? string.Create(CultureInfo.InvariantCulture, $" (\u00D7 {Pair.DoseScale:0.0000} for MU)") : "");
}

/// <summary>
/// Which line out of a dose grid is which curve, in the frame Doses vs scans uses (<see cref="PhantomFrame"/>, release
/// to-do UX2.3): head first supine at gantry and couch 0, so the beam travels along +y; x is crossplane and z inplane
/// at collimator 0; the axis is the plan's isocentre x and z; depth is from the water surface, placed from the plan's
/// surface entry point or SSD, else the dose. Where the frame can't be placed (no plan, an arc, another angle or
/// position), depth is from the isocentre plane as before 2026-12-01, or the grid's edge with no plan, and
/// <see cref="LoadedPair.FrameNote"/> says so.
/// <para>
/// Both sides are sampled at the same positions: the nodes of the coarser grid along the axis,
/// restricted to where both grids have values - the same choice the comparison engine makes.
/// </para>
/// </summary>
public static class BeamLines
{
    public const string ConventionNote =
        "The geometry, as on the Doses vs scans tab: head first supine at gantry and couch 0, so the beam runs straight down; "
        + "crossplane is left to right and inplane head to foot, through the plan's isocentre; depth is from the water surface "
        + "(the plan's surface entry point or SSD, else the dose). Where that can't be placed, depth is from the "
        + "isocentre plane, and the line above says so. Both sides are sampled at the coarser grid's nodes where the "
        + "grids overlap. Values are Gy as stored, the evaluated scaled to the reference's MU when paired without it.";

    /// <summary>The depths crcrewso asked the dose-to-dose plots to show (2026-11-09): dmax, then 50, 100 and 200 mm.</summary>
    public static readonly IReadOnlyList<(string Label, double? Mm)> FixedDepths = new (string, double?)[]
    {
        ("dmax", null), ("50 mm", 50), ("100 mm", 100), ("200 mm", 200)
    };

    /// <summary>A setting's depths with their labels: dmax (null) first when it's on, then each in mm.</summary>
    public static IReadOnlyList<(string Label, double? Mm)> DepthList(DepthSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var list = new List<(string Label, double? Mm)>();
        if (settings.IncludeDmax) list.Add(("dmax", null));
        // Depths in mm, as field sizes (crcrewso, 2026-12-04: "By default depths and Field sizes should be mm").
        list.AddRange(settings.DepthsMm.Select(d => (FormattableString.Invariant($"{d:0.#} mm"), (double?)d)));
        return list;
    }

    public static LoadedPair Load(MatchedDosePair pair, Func<string, DoseMatrixOptimal> loader)
    {
        ArgumentNullException.ThrowIfNull(pair);
        ArgumentNullException.ThrowIfNull(loader);
        var source = LoadDose(pair.Source, loader);
        var target = loader(pair.Target.Dose.SourcePath);
        return new LoadedPair
        {
            Pair = pair, Source = source.Grid, Target = target,
            AxisX = source.AxisX, SurfaceY = source.SurfaceY, AxisZ = source.AxisZ, Frame = source.Frame, FrameNote = source.FrameNote, Refusal = source.Refusal
        };
    }

    public static LoadedDose LoadDose(RTDoseWithPlan dose, Func<string, DoseMatrixOptimal> loader)
    {
        ArgumentNullException.ThrowIfNull(dose);
        ArgumentNullException.ThrowIfNull(loader);
        var grid = loader(dose.Dose.SourcePath);
        var beam = dose.Beam;
        var (frame, refusal) = PhantomFrame.For(beam, beam is null ? null : dose.Plan?.SetupFor(beam), grid, measuredSsd: null);
        if (frame is not null)
        {
            // With no surface entry point or SSD in the plan and no scan, the surface comes from the dose: its first voxel
            // in water, up to a voxel below the true surface. An isocentre plane within that voxel is an SSD = SAD setup,
            // and the plane is exact (the reference plans: isocentre y -100.0, first wet voxel -99.0).
            double isoY = beam!.IsocenterPosition[1];
            if (frame.SurfaceFrom == SurfaceSource.Dose && frame.SurfaceYMm - isoY is >= -0.01 and var gap && gap <= frame.SurfaceToleranceMm)
                return new LoadedDose
                {
                    Dose = dose, Grid = grid, AxisX = frame.AxisXMm, SurfaceY = isoY, AxisZ = frame.AxisZMm, Frame = frame,
                    FrameNote = FormattableString.Invariant(
                        $"depth from the water surface: the isocentre plane, y {isoY:0.0} mm, which the dose's first voxel in water ({frame.SurfaceYMm:0.0} mm) agrees with (SSD = SAD)")
                };
            return new LoadedDose
            {
                Dose = dose, Grid = grid, AxisX = frame.AxisXMm, SurfaceY = frame.SurfaceYMm, AxisZ = frame.AxisZMm, Frame = frame,
                FrameNote = "depth from the water surface: " + frame.Describe()
            };
        }

        // The frame can't be placed: the reading before 2026-12-01, the isocentre plane, so nothing drawn then is lost.
        var iso = beam?.IsocenterPosition;
        bool fromPlan = iso is { Count: >= 3 };
        return new LoadedDose
        {
            Dose = dose, Grid = grid, Refusal = refusal,
            AxisX = fromPlan ? iso![0] : (grid.X0 + grid.XMax) / 2,
            SurfaceY = fromPlan ? iso![1] : grid.Y0,
            AxisZ = fromPlan ? iso![2] : (grid.Z0 + grid.ZMax) / 2,
            FrameNote = fromPlan
                ? FormattableString.Invariant($"depth from the isocentre plane, y {iso![1]:0.#} mm ({refusal})")
                : "no plan: the grid centre stands in for the axis, and depth is from the grid's edge"
        };
    }

    /// <summary>
    /// Every fixed depth on one plot (crcrewso, 2026-11-09: "All depths for Inplane or Crossplane in a
    /// single plot should also be an option"): one curve per depth, tagged with its label, sharing
    /// the axis and value labels of the first.
    /// </summary>
    public static IReadOnlyList<ProfileCurve> ProfilesAtAllDepths(LoadedPair lp, CurveKind kind) =>
        ProfilesAtAllDepths(lp, kind, FixedDepths);

    /// <summary>The same at a chosen list of depths (F7: depths are a setting); a null depth is dmax.</summary>
    public static IReadOnlyList<ProfileCurve> ProfilesAtAllDepths(LoadedPair lp, CurveKind kind, IReadOnlyList<(string Label, double? Mm)> depths)
    {
        if (kind == CurveKind.DepthDose) return new[] { DepthDose(lp) };
        double dmax = DepthOfMaximum(lp);
        return depths.Select(d =>
        {
            double depth = d.Mm ?? dmax;
            string tag = d.Mm is null ? $"dmax {dmax.ToString("0.#", CultureInfo.InvariantCulture)} mm" : d.Label;
            return ProfileAt(lp, kind, depth) with { Tag = tag };
        }).ToArray();
    }

    /// <summary>
    /// The depth of maximum dose along the source's axis, from its own nodes. The grid's dmax, not
    /// a fitted one: on a 5 mm grid it is the nearest node, which is what the plot can show anyway.
    /// </summary>
    public static double DepthOfMaximum(LoadedPair lp)
    {
        var ys = GridLines.Nodes(lp.Source, GridAxis.Y);
        var values = GridLines.Along(lp.Source, GridAxis.Y, lp.AxisX, lp.AxisZ, ys);
        int best = 0;
        for (int i = 1; i < values.Length; i++) if (values[i] > values[best]) best = i;
        return ys[best] - lp.SurfaceY;
    }

    // A scan over a dose is no longer drawn here: since 2026-11-17 the Graphs tab compares it through the library
    // (ScanComparison, ProfileComparison), which places the water surface from the plan instead of at the isocentre plane.

    /// <summary>
    /// The sampling positions along an axis: the coarser grid's nodes, within the overlap of both.
    /// </summary>
    public static double[] Lattice(LoadedPair lp, GridAxis axis)
    {
        var coarser = GridLines.Resolution(lp.Source, axis) >= GridLines.Resolution(lp.Target, axis) ? lp.Source : lp.Target;
        double lo = Math.Max(GridLines.Min(lp.Source, axis), GridLines.Min(lp.Target, axis)) - 1e-6;
        double hi = Math.Min(GridLines.Max(lp.Source, axis), GridLines.Max(lp.Target, axis)) + 1e-6;
        return GridLines.Nodes(coarser, axis).Where(p => p >= lo && p <= hi).ToArray();
    }

    /// <summary>Depths available for a profile: the y lattice below depth 0 (<see cref="LoadedPair.SurfaceY"/>), ascending.</summary>
    public static double[] Depths(LoadedPair lp) => Lattice(lp, GridAxis.Y).Select(y => y - lp.SurfaceY).ToArray();

    public static ProfileCurve DepthDose(LoadedPair lp)
    {
        var ys = Lattice(lp, GridAxis.Y);
        return new ProfileCurve(
            $"{Name(lp)}: depth dose along the beam axis",
            lp.Frame is not null ? "Depth below the water surface (mm)" : "Depth below the isocentre plane (mm)",
            "Dose (Gy)",
            ys.Select(y => y - lp.SurfaceY).ToArray(),
            GridLines.Along(lp.Source, GridAxis.Y, lp.AxisX, lp.AxisZ, ys),
            lp.TargetAlong(GridAxis.Y, lp.AxisX, lp.AxisZ, ys),
            Path.GetFileName(lp.Pair.Source.Dose.SourcePath),
            lp.TargetName,
            IsDepthDose: true);
    }

    public static ProfileCurve ProfileAt(LoadedPair lp, CurveKind kind, double depthMm)
    {
        if (kind == CurveKind.DepthDose) return DepthDose(lp);

        double y = lp.SurfaceY + depthMm;
        string depth = depthMm.ToString("0.#", CultureInfo.InvariantCulture);
        if (kind == CurveKind.Crossplane)
        {
            var xs = Lattice(lp, GridAxis.X);
            return new ProfileCurve(
                $"{Name(lp)}: crossplane profile at {depth} mm depth",
                "Crossplane position (mm)",
                "Dose (Gy)",
                xs.Select(x => x - lp.AxisX).ToArray(),
                GridLines.Along(lp.Source, GridAxis.X, y, lp.AxisZ, xs),
                lp.TargetAlong(GridAxis.X, y, lp.AxisZ, xs),
                Path.GetFileName(lp.Pair.Source.Dose.SourcePath),
                lp.TargetName);
        }

        var zs = Lattice(lp, GridAxis.Z);
        return new ProfileCurve(
            $"{Name(lp)}: inplane profile at {depth} mm depth",
            "Inplane position (mm)",
            "Dose (Gy)",
            zs.Select(z => z - lp.AxisZ).ToArray(),
            GridLines.Along(lp.Source, GridAxis.Z, lp.AxisX, y, zs),
            lp.TargetAlong(GridAxis.Z, lp.AxisX, y, zs),
            Path.GetFileName(lp.Pair.Source.Dose.SourcePath),
            lp.TargetName);
    }

    private static string Name(LoadedPair lp) =>
        lp.Pair.Source.Beam?.BeamName is { Length: > 0 } n ? n : lp.Pair.Key.ToString();
}
