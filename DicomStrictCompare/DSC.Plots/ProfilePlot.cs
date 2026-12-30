using System.Globalization;
using DSC.Library.Profiles;
using ScottPlot;
using SkiaSharp;
using DSC.Library.Comparing;

namespace DSC.Plots;

/// <summary>Where a plot's two curves came from, for its title and legend. The comparison carries everything else.</summary>
/// <param name="Title">The figure's title: the beam and the curve, for example "6 MV 10 x 10 cm: crossplane at 100 mm".</param>
/// <param name="MeasuredName">The scan, for example "X06 OPEN 10X10.mcc scan 3".</param>
/// <param name="CalculatedName">The dose, for example "RD.QAtpsPTW.6x 10x10.dcm".</param>
/// <param name="MeasuredSide">What the measured side is called in the legend and text: "measured", or the reference set's alias for scans vs scans.</param>
/// <param name="CalculatedSide">The same for the calculated side: "calculated", or the evaluated set's alias.</param>
/// <param name="Outside">What the left-out points are, after their count: "scan point(s) outside the dose grid".</param>
public sealed record ProfilePlotLabels(string Title, string MeasuredName, string CalculatedName,
    string MeasuredSide = "measured", string CalculatedSide = "calculated", string Outside = "scan point(s) outside the dose grid")
{
    /// <summary>The sides' names alone, for text and to hand to <see cref="With"/>: the default aliases read as the plain words.</summary>
    public static ProfilePlotLabels Sides(string scansAlias, string dosesAlias) => new("", "", "",
        scansAlias == ProfileBatchReport.DefaultScansAlias ? "measured" : scansAlias, dosesAlias == ProfileBatchReport.DefaultDosesAlias ? "calculated" : dosesAlias);

    /// <summary>These labels with the names of <paramref name="sides"/>; unchanged for null.</summary>
    public ProfilePlotLabels With(ProfilePlotLabels? sides) =>
        sides is null ? this : this with { MeasuredSide = sides.MeasuredSide, CalculatedSide = sides.CalculatedSide };
}

/// <summary>
/// The figure of one <see cref="ProfileComparisonResult"/>, two plots sharing the scan axis.
/// <para>
/// <b>Above</b>, the measured and calculated curves as compared: normalized the same way, in % of the central axis or
/// of the maximum, the calculation read at the measured positions (after any depth shift), with the cutoff below which
/// reference points aren't tested. A box gives the metrics of both sides.
/// </para>
/// <para>
/// <b>Below</b>, what each tested reference point scored. For gamma, gamma itself, with the pass line at 1. For the
/// strict rule, the dose difference (evaluated minus reference, in % of the reference maximum, or of the point's own
/// dose when local) with the dose-difference criterion shaded, each point marked by whether it passed; a point outside the
/// band can still pass on distance. Untested points (below the threshold, out of reach) aren't drawn.
/// </para>
/// <para>
/// One drawing for every caller: a front end passes its plot control's <see cref="IMultiplot"/> to
/// <see cref="Fill"/>, a tool calls <see cref="Save(ProfileComparisonResult, ProfilePlotLabels, string, int, int)"/>,
/// so what is on screen and what is exported are the same figure.
/// </para>
/// </summary>
public static class ProfilePlot
{
    public const int DefaultWidth = 1200;
    public const int DefaultHeight = 900;

    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
    private static readonly ScottPlot.Palettes.Category10 Palette = new();
    private static Color MeasuredColour => Palette.GetColor(0);
    private static Color CalculatedColour => Palette.GetColor(1);
    private static Color PassColour => Palette.GetColor(2);
    private static Color FailColour => Palette.GetColor(3);

    /// <summary>
    /// Whether a figure this tall (layout units) has room for the curves' legend below them; both windows ask (UX15 C7).
    /// Under it the legend left the curves a sliver: 40 px at 1267 x 833 (RL20; FX11). The row's details name
    /// both sides. 450, not 300: at 1267 x 833 a Beside figure kept its legend and the metrics box still didn't fit (RL25).
    /// </summary>
    public static bool RoomForLegend(double height) => height <= 0 || height >= LegendMinimumHeight;

    /// <summary>
    /// Whether a figure this tall (layout units) is too short for its ordinary titles: two lines of criterion left the
    /// points a flat line (crane, 2026-12-29). Its text is then smaller, its halves equal, and the points' title gives the
    /// result alone; the window's lines below the table give the criterion.
    /// </summary>
    public static bool IsShort(double height, bool sideBySide = false) => height > 0 && height < (sideBySide ? 200 : 372);

    /// <summary>
    /// The legend of file names and colours, shown or hidden for every profile figure, drawn or saved (crcrewso,
    /// 2026-12-21, UX25: "file name and colour legend for profile plots should be an option"). The colours stay either way.
    /// </summary>
    public static bool LegendShown
    {
        get => _legendShown;
        set { if (_legendShown == value) return; _legendShown = value; LegendShownChanged?.Invoke(); }
    }
    private static bool _legendShown = true;

    /// <summary>Raised when <see cref="LegendShown"/> changes, so a window draws its figures again.</summary>
    public static event Action? LegendShownChanged;
    public const double LegendMinimumHeight = 450;

    /// <summary>Draws the comparison into a multiplot, making it two plots (curves above, points below) if it isn't.</summary>
    /// <param name="sideBySide">Curves on the left and points on the right, for a window whose table is above (UX6).</param>
    /// <param name="legend">The curves' legend panel; false for a figure too short to give it room (FX11), whose window
    /// names both sides elsewhere. The colours stay: measured blue, calculated orange.</param>
    /// <param name="isShort">The figure for a short window: <see cref="IsShort"/>.</param>
    public static void Fill(IMultiplot multiplot, ProfileComparisonResult result, ProfilePlotLabels labels, bool sideBySide = false,
        bool legend = true, bool isShort = false)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(labels);
        var (curves, points) = TwoPlots(multiplot, sideBySide, isShort);

        double[] xs = Positions(result.Measured);
        ZeroLine(curves);
        ZeroLine(points);
        DrawCurves(curves, result, labels, legend);
        DrawPoints(points, result, labels, legend);
        if (sideBySide) curves.XLabel(AxisLabel(result.Measured.Scan));   // side by side, each plot has its own axis
        // Side by side, or a long verdict stacked, breaks after the criterion: in one line it ran off both edges of a
        // medium Avalonia window (FX11).
        string verdict = Verdict(result, labels);
        int colon = verdict.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0 && isShort) points.Title(verdict[(colon + 2)..], ShortTitle);
        else if (colon > 0 && (sideBySide || verdict.Length > 80)) points.Title(verdict[..(colon + 1)] + "\n" + verdict[(colon + 2)..]);

        // The same span on both, so a point lines up with the curve above it.
        var (left, right) = DefaultX(result);
        curves.Axes.SetLimitsX(left, right);
        points.Axes.SetLimitsX(left, right);
    }

    /// <summary>
    /// Several pairs in one figure, as the Graphs tab draws several depths (crcrewso, 2026-12-02: "multiple profiles in the
    /// dose vs scan selection should be selectable with ctrl click so we can generate the same multi view as we can in
    /// dose v dose"). Each pair has one colour: measured solid with its points, calculated dashed. Below, each pair's
    /// tested points in its colour, a failing point larger and crossed. One pair is <see cref="Fill"/>'s figure.
    /// </summary>
    public static void FillMany(IMultiplot multiplot, IReadOnlyList<(ProfileComparisonResult Result, ProfilePlotLabels Labels)> pairs,
        bool sideBySide = false, bool legend = true, bool isShort = false)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        if (pairs.Count == 0) { Empty(multiplot, "Choose a pair", sideBySide); return; }
        if (pairs.Count == 1) { Fill(multiplot, pairs[0].Result, pairs[0].Labels, sideBySide, legend, isShort); return; }
        var (curves, points) = TwoPlots(multiplot, sideBySide, isShort);
        ZeroLine(curves);
        ZeroLine(points);
        var palette = new ScottPlot.Palettes.Category10();

        // The beam the pairs share, if they share one, titles the figure; each pair is then named by its curve alone.
        var beams = pairs.Select(p => p.Labels.Title.Split(": ", 2)[0]).Distinct().ToArray();
        string Curve(ProfilePlotLabels l) => beams.Length == 1 && l.Title.Contains(": ", StringComparison.Ordinal) ? l.Title.Split(": ", 2)[1] : l.Title;
        // One scan against two doses would read the same twice (RL28): those entries name the dose too.
        var repeated = pairs.GroupBy(p => Curve(p.Labels)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        string Tag(ProfilePlotLabels l) => repeated.Contains(Curve(l)) ? $"{Curve(l)} ({l.CalculatedName})" : Curve(l);
        var first = pairs[0];
        bool gamma = first.Result.Options.Test == ProfileTest.Gamma;
        double left = double.PositiveInfinity, right = double.NegativeInfinity;
        for (int i = 0; i < pairs.Count; i++)
        {
            var (r, labels) = pairs[i];
            var colour = palette.GetColor(i);
            string tag = Tag(labels);
            var m = curves.Add.Scatter(Positions(r.Measured), Percent(r.Measured));
            m.LegendText = tag;   // one entry per pair; the title says which line is which side
            m.Color = colour;
            m.LineWidth = 1;
            m.MarkerSize = 3;
            var c = curves.Add.ScatterLine(Positions(r.Calculated), Percent(r.Calculated));
            c.Color = colour;
            c.LineWidth = 2;
            c.LinePattern = LinePattern.Dashed;

            double[] y = r.Options.Test == ProfileTest.Gamma ? r.PointValues : Differences(r);
            var passX = new List<double>(); var passY = new List<double>(); var failX = new List<double>(); var failY = new List<double>();
            for (int k = 0; k < r.PointPositionsMm.Length; k++)
            {
                double v = r.PointValues[k];
                if (!double.IsFinite(v) || !double.IsFinite(y[k])) continue;
                bool pass = r.Options.Test == ProfileTest.Gamma ? v <= 1 : v == 0;
                (pass ? passX : failX).Add(r.PointPositionsMm[k]);
                (pass ? passY : failY).Add(y[k]);
            }
            if (passX.Count > 0) { var sp = points.Add.ScatterPoints(passX.ToArray(), passY.ToArray(), colour); sp.MarkerSize = 3; }
            if (failX.Count > 0)
            {
                var sf = points.Add.ScatterPoints(failX.ToArray(), failY.ToArray(), colour);
                sf.MarkerSize = 7;
                sf.MarkerShape = MarkerShape.Cross;
            }
            var (l, rr) = DefaultX(r);
            left = Math.Min(left, l);
            right = Math.Max(right, rr);
        }

        if (gamma) points.Add.HorizontalLine(1, 1, Colors.Gray, LinePattern.Dashed);
        else points.Add.VerticalSpan(-first.Result.Options.DosePercent, first.Result.Options.DosePercent, Colors.Gray.WithAlpha(0.2));
        int passing = pairs.Count(p => p.Result.Passes);
        string key = $"{first.Labels.MeasuredSide} solid, {first.Labels.CalculatedSide} dashed";
        curves.Title(beams.Length == 1 ? $"{beams[0]}: {pairs.Count} pairs ({key})" : $"{pairs.Count} pairs ({key})");
        // Inplane and crossplane together run along no one axis (RL28).
        bool oneCurve = pairs.Select(p => p.Result.Measured.Scan.CurveType).Distinct().Count() == 1;
        string axis = oneCurve ? AxisLabel(first.Result.Measured.Scan) : "Position along the scan (mm)";
        curves.XLabel(sideBySide ? axis : "");
        curves.YLabel("Dose (% of each curve's normalization point)");
        string verdict = $"{Criterion(first.Result.Options, first.Labels)}: {passing} of {pairs.Count} pairs pass (crossed: failing points)";
        int colon = verdict.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0 && isShort) points.Title(verdict[(colon + 2)..], ShortTitle);
        else points.Title(colon > 0 && (sideBySide || verdict.Length > 80) ? verdict[..(colon + 1)] + "\n" + verdict[(colon + 2)..] : verdict);
        points.XLabel(axis);
        points.YLabel(gamma ? "Gamma" : first.Result.Options.Local ? "Eval. - ref. (% of point)" : "Eval. - ref. (% of max)");
        points.Legend.IsVisible = false;

        RemoveLegendPanels(curves);
        if (!LegendShown) curves.Legend.IsVisible = false;   // UX25: hidden by choice, in either size
        else if (legend)
        {
            curves.ShowLegend(Edge.Bottom);
            curves.Legend.Orientation = Orientation.Horizontal;
            curves.Legend.TightHorizontalWrapping = true;
            curves.Legend.FontSize = 11;
            curves.Legend.Padding = new PixelPadding(4, 4, 2, 2);
            curves.Legend.Margin = new PixelPadding(2);
        }
        else
        {
            // Too short for the panel, the legend goes inside, small: with several colours it's the only key, and this
            // figure has no metrics box to cover (RL28 at a medium Avalonia window).
            curves.Legend.IsVisible = true;
            curves.Legend.FontSize = 9;
            curves.Legend.Alignment = Alignment.LowerCenter;
            curves.Legend.Orientation = Orientation.Horizontal;
            curves.Legend.TightHorizontalWrapping = true;
            curves.Legend.Padding = new PixelPadding(3, 3, 1, 1);
        }
        curves.Axes.SetLimitsX(left, right);
        points.Axes.SetLimitsX(left, right);
        curves.Axes.AutoScaleY();
        points.Axes.AutoScaleY();
        if (gamma) points.Axes.SetLimitsY(0, Math.Max(1.5, pairs.SelectMany(p => p.Result.PointValues).Where(double.IsFinite).DefaultIfEmpty(0).Max() * 1.1));
    }

    /// <summary>Several pairs' figure, saved as <see cref="Save(IMultiplot, string, int, int)"/> saves one.</summary>
    public static void SaveMany(IReadOnlyList<(ProfileComparisonResult Result, ProfilePlotLabels Labels)> pairs, string path,
        int width = DefaultWidth, int height = DefaultHeight)
    {
        var multiplot = new Multiplot();
        FillMany(multiplot, pairs);
        Save(multiplot, path, width, height);
    }

    /// <summary>The axis, position 0, a little heavier than the grid and under the data (crcrewso, 2026-12-07: "the 0
    /// vertical should be slightly bolder").</summary>
    private static void ZeroLine(Plot plot) => plot.Add.VerticalLine(0, 1.5f, Colors.Gray.WithAlpha(0.8), LinePattern.Solid);

    /// <summary>The whole scan along the position axis, out to the next <see cref="RoundingMm"/> each side; a depth dose
    /// from <see cref="DepthDoseStartMm"/>, 1 cm above the surface, or further up if the scan starts higher.</summary>
    private static (double Left, double Right) FullX(ProfileComparisonResult r)
    {
        double[] xs = Positions(r.Measured);
        double left = RoundDown(xs[0]), right = RoundUp(xs[^1]);
        return (r.Measured.Scan.CurveType == CurveType.Pdd ? Math.Min(DepthDoseStartMm, left) : left, right);
    }

    /// <summary>Every edge of a view is a multiple of this (crcrewso, 2026-12-07: "the edges of scans should always be
    /// rounded to nice numbers").</summary>
    public const double RoundingMm = 5;
    private static double RoundUp(double mm) => Math.Ceiling(Math.Round(mm / RoundingMm, 9)) * RoundingMm;
    private static double RoundDown(double mm) => Math.Floor(Math.Round(mm / RoundingMm, 9)) * RoundingMm;

    /// <summary>Where a depth dose's view starts, in mm of depth (crcrewso, 2026-12-07: "start -10 ... for consistency").</summary>
    public const double DepthDoseStartMm = -10;

    /// <summary>A depth dose's view ends this far past where it falls below <see cref="DepthDoseTailPercent"/> of its maximum.</summary>
    public const double PastTailMm = 20; // crcrewso, 2026-12-07: "2 cm instead of 5"
    /// <summary>Above an electron beam's bremsstrahlung tail, so the view ends just past the fall-off (crcrewso, 2026-12-07:
    /// "5% + 2 cm as default for all scans"; a 12 MeV tail sits near 2%).</summary>
    public const double DepthDoseTailPercent = 5;
    public const double ProfileTailPercent = 5;

    /// <summary>A transverse profile's view reaches this far past its outermost <see cref="ProfileTailPercent"/> point,
    /// rounded up to <see cref="RoundingMm"/>.</summary>
    public const double ProfilePastTailMm = 20;

    /// <summary>
    /// The view a figure opens at, and Reset zoom's (crcrewso, 2026-12-07: electron scans "can be really really long").
    /// A depth dose from <see cref="DepthDoseStartMm"/> to <see cref="PastTailMm"/> past the depth where it, measured or
    /// calculated, whichever is deeper, first falls below <see cref="DepthDoseTailPercent"/> of its maximum, rounded up to the next
    /// <see cref="RoundingMm"/> ("round the depth dose the same way"). A transverse profile
    /// symmetric about the axis, out to the farther of its outermost 5% points (either curve, either side) plus
    /// <see cref="ProfilePastTailMm"/>, rounded up to the next <see cref="RoundingMm"/>: an off-axis 2 x 2 cm field
    /// from 2 to 4 cm opens at -65 to 65 mm. Where a curve never falls that low, the scan's end, rounded out, stands in. The
    /// wheel still zooms out to the whole scan.
    /// </summary>
    internal static (double Left, double Right) DefaultX(ProfileComparisonResult r)
    {
        var (left, right) = FullX(r);
        if (r.Measured.Scan.CurveType != CurveType.Pdd) return ProfileView(r, left, right);
        double? measured = TailDepth(r.Measured), calculated = r.Calculated is null ? null : TailDepth(r.Calculated);
        if (measured is null || (r.Calculated is not null && calculated is null)) return (left, right);
        double tail = Math.Max(measured.Value, calculated ?? double.NegativeInfinity);
        double end = RoundUp(tail + PastTailMm);
        return (left, Math.Min(right, end));
    }

    private static (double Left, double Right) ProfileView(ProfileComparisonResult r, double fullLeft, double fullRight)
    {
        double reach = new[] { r.Measured, r.Calculated }.Where(p => p is not null && p.Points.Count > 0)
            .Select(p => OutermostAbove(p!)).DefaultIfEmpty(Math.Max(Math.Abs(fullLeft), Math.Abs(fullRight))).Max();
        double half = RoundUp(reach + ProfilePastTailMm);
        // Never wider than the scan reaches on its farther side, so the view is never mostly empty.
        half = Math.Min(half, Math.Max(Math.Abs(fullLeft), Math.Abs(fullRight)));
        return (-half, half);
    }

    /// <summary>The farthest distance from the axis at which the curve is still at least <see cref="ProfileTailPercent"/> of its
    /// maximum, either side; a side that never falls that low counts to its last point.</summary>
    internal static double OutermostAbove(Profile p) =>
        OutermostAbove(p.Points.Select(x => x.Position.Millimetres).ToArray(), p.Points.Select(x => x.Value).ToArray());

    internal static double OutermostAbove(double[] positions, double[] values)
    {
        double max = values.Where(double.IsFinite).DefaultIfEmpty(0).Max();
        double floor = max * ProfileTailPercent / 100;
        var above = positions.Where((x, i) => double.IsFinite(values[i]) && values[i] >= floor).ToArray();
        return above.Length == 0 ? 0 : Math.Max(Math.Abs(above.Min()), Math.Abs(above.Max()));
    }

    /// <summary>The first depth past the maximum where the curve is below <see cref="DepthDoseTailPercent"/> of it; null if it never is.</summary>
    internal static double? TailDepth(Profile p) =>
        TailDepth(p.Points.Select(x => x.Position.Millimetres).ToArray(), p.Points.Select(x => x.Value).ToArray());

    internal static double? TailDepth(double[] positions, double[] values)
    {
        var pts = positions.Select((x, i) => (X: x, V: values[i])).Where(q => double.IsFinite(q.X) && double.IsFinite(q.V))
            .OrderBy(q => q.X).ToArray();
        if (pts.Length == 0) return null;
        int peak = 0;
        for (int i = 1; i < pts.Length; i++) if (pts[i].V > pts[peak].V) peak = i;
        double floor = pts[peak].V * DepthDoseTailPercent / 100;
        for (int i = peak + 1; i < pts.Length; i++) if (pts[i].V < floor) return pts[i].X;
        return null;
    }

    /// <summary>
    /// The same opening view as <see cref="DefaultX(ProfileComparisonResult)"/> for curves given as positions and values:
    /// the Graphs tab's dose lines (crcrewso, 2026-12-07: restore the electron graphs "now that we have ... default zoom
    /// settings"). A depth dose from <see cref="DepthDoseStartMm"/> to <see cref="PastTailMm"/> past the deepest
    /// curve's <see cref="DepthDoseTailPercent"/> point; a profile symmetric to <see cref="ProfilePastTailMm"/> past the
    /// outermost <see cref="ProfileTailPercent"/> point; every edge on <see cref="RoundingMm"/>, never wider than the data.
    /// </summary>
    public static (double Left, double Right) OpeningView(bool depthDose, IReadOnlyList<(double[] Positions, double[] Values)> curves)
    {
        ArgumentNullException.ThrowIfNull(curves);
        var xs = curves.SelectMany(c => c.Positions).Where(double.IsFinite).ToArray();
        if (xs.Length == 0) return (depthDose ? DepthDoseStartMm : -RoundingMm, RoundingMm);
        double left = RoundDown(xs.Min()), right = RoundUp(xs.Max());
        if (depthDose)
        {
            left = Math.Min(DepthDoseStartMm, left);
            var tails = curves.Select(c => TailDepth(c.Positions, c.Values)).ToArray();
            if (tails.Any(t => t is null)) return (left, right);
            return (left, Math.Min(right, RoundUp(tails.Max(t => t!.Value) + PastTailMm)));
        }
        double reach = curves.Select(c => OutermostAbove(c.Positions, c.Values)).DefaultIfEmpty(0).Max();
        double half = Math.Min(RoundUp(reach + ProfilePastTailMm), Math.Max(Math.Abs(left), Math.Abs(right)));
        return (-half, half);
    }

    private static (double Left, double Right) DefaultX(IReadOnlyList<ProfileComparisonResult> results)
    {
        var each = results.Select(DefaultX).ToArray();
        return (each.Min(e => e.Left), each.Max(e => e.Right));
    }

    /// <summary>
    /// Zooms the position axis of both plots about <paramref name="x"/> (mm) by <paramref name="factor"/>, below 1 to
    /// zoom in, never wider than the whole scan; then fits each plot's other axis to the data in view (crcrewso,
    /// 2026-11-30: the wheel's zoom on both axes "is useless"). For a window's mouse wheel, after <see cref="Fill"/>.
    /// </summary>
    public static void ZoomX(IMultiplot multiplot, ProfileComparisonResult result, double x, double factor) =>
        ZoomX(multiplot, new[] { result ?? throw new ArgumentNullException(nameof(result)) }, x, factor);

    /// <summary>The same for a figure of several pairs drawn together (<see cref="FillMany"/>): Doses vs scans (UX15 P5).</summary>
    public static void ZoomX(IMultiplot multiplot, IReadOnlyList<ProfileComparisonResult> results, double x, double factor)
    {
        ArgumentNullException.ThrowIfNull(multiplot);
        ArgumentNullException.ThrowIfNull(results);
        if (results.Count == 0 || multiplot.Count() < 2 || !(factor > 0)) return;
        var limits = multiplot.GetPlot(0).Axes.GetLimits();
        // The whole scan, widened to the opening view where that reaches further (a symmetric view of a lopsided scan).
        var (fullLeft, fullRight) = FullX(results);
        var (openLeft, openRight) = DefaultX(results);
        (fullLeft, fullRight) = (Math.Min(fullLeft, openLeft), Math.Max(fullRight, openRight));
        double left = x - (x - limits.Left) * factor, right = x + (limits.Right - x) * factor;
        if (right - left >= fullRight - fullLeft) (left, right) = (fullLeft, fullRight);
        else if (left < fullLeft) (left, right) = (fullLeft, fullLeft + (right - left));
        else if (right > fullRight) (left, right) = (fullRight - (right - left), fullRight);
        SetView(multiplot, results, left, right);
    }

    /// <summary>Back to the view <see cref="Fill"/> drew: the whole scan, or a depth dose to just past its tail (<see cref="DefaultX(ProfileComparisonResult)"/>).</summary>
    public static void ResetZoom(IMultiplot multiplot, ProfileComparisonResult result) =>
        ResetZoom(multiplot, new[] { result ?? throw new ArgumentNullException(nameof(result)) });

    public static void ResetZoom(IMultiplot multiplot, IReadOnlyList<ProfileComparisonResult> results)
    {
        ArgumentNullException.ThrowIfNull(multiplot);
        ArgumentNullException.ThrowIfNull(results);
        if (results.Count == 0 || multiplot.Count() < 2) return;
        var (left, right) = DefaultX(results);
        SetView(multiplot, results, left, right);
    }

    private static (double Left, double Right) FullX(IReadOnlyList<ProfileComparisonResult> results)
    {
        var each = results.Select(FullX).ToArray();
        return (each.Min(e => e.Left), each.Max(e => e.Right));
    }

    /// <summary>Both plots from <paramref name="left"/> to <paramref name="right"/>, each one's height fitted to what's in view.</summary>
    private static void SetView(IMultiplot multiplot, IReadOnlyList<ProfileComparisonResult> results, double left, double right)
    {
        var r = results[0];
        var (curves, points) = (multiplot.GetPlot(0), multiplot.GetPlot(1));
        curves.Axes.SetLimitsX(left, right);
        points.Axes.SetLimitsX(left, right);
        bool In(double x) => x >= left && x <= right;

        var shown = results.SelectMany(x => x.Measured.Points.Concat(x.Calculated.Points)).Where(p => In(p.Position.Millimetres)).Select(p => 100 * p.Value).ToArray();
        if (shown.Length > 0) curves.Axes.SetLimitsY(Padded(shown.Min(), shown.Max()).Low, Padded(shown.Min(), shown.Max()).High);

        bool gamma = r.Options.Test == ProfileTest.Gamma;
        var tested = results.SelectMany(x =>
        {
            double[] y = gamma ? x.PointValues : Differences(x);
            return Enumerable.Range(0, x.PointPositionsMm.Length).Where(i => In(x.PointPositionsMm[i]) && double.IsFinite(y[i])).Select(i => y[i]);
        }).ToArray();
        if (gamma) points.Axes.SetLimitsY(0, Math.Max(1.5, tested.DefaultIfEmpty(0).Max() * 1.1));
        else
        {
            // The tolerance band stays in view, so a point's place against it can be read.
            double t = r.Options.DosePercent;
            var (low, high) = Padded(Math.Min(-t, tested.DefaultIfEmpty(0).Min()), Math.Max(t, tested.DefaultIfEmpty(0).Max()));
            points.Axes.SetLimitsY(low, high);
        }

        static (double Low, double High) Padded(double min, double max)
        {
            double pad = Math.Max(0.5, 0.05 * (max - min));
            return (min - pad, max + pad);
        }
    }

    /// <summary>
    /// Breaks each plot's title into the lines a window this wide shows whole; a title was cut at both sides (crane,
    /// 2026-12-29). Called again as the width changes: it starts from the whole title each time.
    /// </summary>
    /// <param name="width">The figure's width, in layout units.</param>
    public static void FitTitles(IMultiplot multiplot, double width, bool sideBySide = false)
    {
        ArgumentNullException.ThrowIfNull(multiplot);
        if (width <= 0 || multiplot.Count() < 2) return;
        using var paint = Paint.NewDisposablePaint();
        for (int i = 0; i < 2; i++)
        {
            var title = multiplot.GetPlot(i).Axes.Title.Label;
            string text = title.Text.Replace('\n', ' ');
            if (text.Length == 0) continue;
            // Centred over the data, which starts right of the axis: about 80 units less than the plot, and 10 to spare.
            double room = (sideBySide ? width * (i == 0 ? 3 : 2) / 5 : width) - 90;
            title.Text = Lines(text, s => { title.Text = s; return title.Measure(paint).Width <= room; });
        }
    }

    /// <summary>The text whole if it fits, else broken after its first colon if both parts fit, else at the last space that does.</summary>
    internal static string Lines(string text, Func<string, bool> fits)
    {
        if (fits(text)) return text;
        int colon = text.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0 && fits(text[..(colon + 1)]) && fits(text[(colon + 2)..])) return text[..(colon + 1)] + "\n" + text[(colon + 2)..];
        var lines = new List<string>();
        string line = "";
        foreach (string word in text.Split(' '))
        {
            string longer = line.Length == 0 ? word : line + " " + word;
            if (line.Length == 0 || fits(longer)) { line = longer; continue; }
            lines.Add(line);
            line = word;
        }
        lines.Add(line);
        return string.Join("\n", lines);
    }

    /// <summary>Clears a multiplot to the same two plots with a message instead of curves.</summary>
    public static void Empty(IMultiplot multiplot, string message, bool sideBySide = false)
    {
        var (curves, points) = TwoPlots(multiplot, sideBySide);
        RemoveLegendPanels(curves);
        curves.Title(message);
        curves.XLabel("");
        curves.YLabel("");
        curves.Legend.IsVisible = false;
        points.Title("");
        points.XLabel("");
        points.YLabel("");
        points.Legend.IsVisible = false;
    }

    /// <summary>Saves the comparison's figure; the format is the extension's, .png or .svg.</summary>
    public static void Save(ProfileComparisonResult result, ProfilePlotLabels labels, string path,
        int width = DefaultWidth, int height = DefaultHeight)
    {
        var multiplot = new Multiplot();
        Fill(multiplot, result, labels);
        Save(multiplot, path, width, height);
    }

    /// <summary>Saves a multiplot already drawn, such as the one a window shows; .png or .svg by the extension.</summary>
    public static void Save(IMultiplot multiplot, string path, int width = DefaultWidth, int height = DefaultHeight)
    {
        ArgumentNullException.ThrowIfNull(multiplot);
        if (width < 100 || height < 100) throw new ArgumentOutOfRangeException(nameof(width), "a plot needs at least 100 x 100 pixels");
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".png":
                multiplot.SavePng(path, width, height);
                break;
            case ".svg":
                // ScottPlot's multiplot saves only raster images; its renderer draws onto any Skia canvas, an SVG one included.
                using (var stream = File.Create(path))
                using (var canvas = SKSvgCanvas.Create(new SKRect(0, 0, width, height), stream))
                    multiplot.Render(canvas, new PixelRect(0, width, height, 0));
                break;
            default:
                throw new ArgumentException($"'{Path.GetExtension(path)}' isn't a plot format: use .png or .svg", nameof(path));
        }
    }

    /// <summary>The verdict in one line: "Gamma 1%/1 mm, measured reference: 97.31% of 412 points pass (mean 0.34, max 1.83)".</summary>
    public static string Verdict(ProfileComparisonResult r, ProfilePlotLabels? labels = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        string pass = r.Analyzed == 0 ? "no points evaluated" : F($"{r.PassRate:0.00}% of {r.Analyzed} points pass");
        string gamma = r.MeanGamma is { } mean && r.MaxGammaFound is { } max ? F($" (mean {mean:0.00}, max {max:0.00})") : "";
        return $"{Criterion(r.Options, labels)}: {pass}{gamma}";
    }

    /// <summary>The criterion in words: "Gamma 1%/1 mm/10%, global, measured reference", "Strict 1%/0 mm/10%, local, calculated
    /// reference", with the depth-dose threshold when it differs and ", pass rate 95%" when a pair passes on less than every point.</summary>
    public static string Criterion(ProfileComparisonOptions o, ProfilePlotLabels? labels = null)
    {
        ArgumentNullException.ThrowIfNull(o);
        string criterion = CriterionText.Format(o.Test == ProfileTest.Gamma, o.DosePercent, o.DistanceMm, o.ProfileThresholdPercent, !o.Local)
            + (o.DepthDoseThresholdPercent != o.ProfileThresholdPercent ? F($" (depth doses {o.DepthDoseThresholdPercent:0.###}%)") : "");
        string reference = o.Reference == ProfileReference.Measured ? labels?.MeasuredSide ?? "measured" : labels?.CalculatedSide ?? "calculated";
        string passRate = o.PassRatePercent < 100 ? F($", pass rate limit {o.PassRatePercent:0.##}%") : "";
        // Scans vs scans' reference set under its default name: the word says it once.
        return criterion + (string.Equals(reference, "reference", StringComparison.OrdinalIgnoreCase) ? "" : $", {reference} reference") + passRate;
    }

    /// <summary>The metrics box: normalization, constancy and FauxPID metrics for a profile, depth-dose metrics for a PDD.</summary>
    public static IReadOnlyList<string> Summary(ProfileComparisonResult r, ProfilePlotLabels? labels = null)
    {
        ArgumentNullException.ThrowIfNull(r);
        string ms = labels?.MeasuredSide ?? "measured", cs = labels?.CalculatedSide ?? "calculated";
        var lines = new List<string>
        {
            r.NormalizationNote ?? (r.Normalization == NormalizationType.CentralAxis ? "normalized at the central axis" : "normalized to the maximum")
        };
        if (ProfileMetricChoice.Current.Detector) lines.Add(DetectorLine(r));
        if (r.MeasuredDepthDose is not null || r.CalculatedDepthDose is not null)
        {
            var m = r.MeasuredDepthDose;
            var c = r.CalculatedDepthDose;
            lines.Add($"{ms} / {cs}:");
            lines.Add($"  dmax {Pair(m?.DmaxMm, c?.DmaxMm, "0.0")} mm");
            lines.Add($"  PDD(10 cm) {Pair(m?.D100Percent, c?.D100Percent, "0.00")}%");
            lines.Add($"  PDD(20 cm) {Pair(m?.D200Percent, c?.D200Percent, "0.00")}%");
            if (m?.R50Mm is not null || c?.R50Mm is not null) lines.Add($"  R50 {Pair(m?.R50Mm, c?.R50Mm, "0.0")} mm");
        }
        if (r.MeasuredMetrics is not null || r.CalculatedMetrics is not null)
        {
            // The metrics chosen on the Settings tab (ProfileMetricChoice), in its order, about the axis it chose (PM2).
            var choice = ProfileMetricChoice.Current;
            var m = r.MeasuredMetricsFor(choice);
            var c = r.CalculatedMetricsFor(choice);
            lines.Add(choice.AboutSessionCentre && r.MeasuredCentreMm is { } at
                ? FormattableString.Invariant($"{ms} / {cs} (about the session centre, {at:+0.00;-0.00} mm):") : $"{ms} / {cs}:");
            foreach (var info in choice.ShownInfo)
            {
                // Only a wedged profile has a wedge angle; an open one gets no line for it.
                if (info.Metric == ProfileMetric.WedgeAngle && choice.Value(m, info.Metric) is null && choice.Value(c, info.Metric) is null) continue;
                string Side(double? v) => v is { } d ? ProfileMetricChoice.Format(info.Metric, d) : "-";
                lines.Add($"  {info.Short} {Side(choice.Value(m, info.Metric))} / {Side(choice.Value(c, info.Metric))}{(info.Unit.Length == 0 ? "" : info.Unit == "°" ? info.Unit : " " + info.Unit)}");
            }
        }
        if (r.ConstancyPercent is { } constancy) lines.Add(F($"constancy {constancy:0.000}%"));
        if (r.DepthShiftMm is { } shift) lines.Add(F($"depth shift: {ms} {shift:+0.0;-0.0;0.0} mm deeper"));
        if (r.PointsOutsideGrid > 0) lines.Add($"{r.PointsOutsideGrid} {labels?.Outside ?? "scan point(s) outside the dose grid"}, left out");
        return lines;
    }

    /// <summary>"detector PTW 60012 Diode E", or both when two scans' differ. A dose has none.</summary>
    private static string DetectorLine(ProfileComparisonResult r)
    {
        string? m = r.Measured.Conditions.Detector.Label, c = r.Calculated.Conditions.Detector.Label;
        return "detector " + (c is null || c == m ? m ?? "not recorded" : $"{m ?? "not recorded"} / {c}");
    }

    /// <summary>
    /// A short figure's box (no room for the legend): three lines, the ones that matter for the curve, the first saying
    /// which side is which. A profile keeps its first chosen field size or width, flatness (a wedged one its wedge angle) and symmetry; a photon depth dose dmax, D100 and D200; an
    /// electron one dmax, R50 and D100. Above at 1900 x 1250 px on a 150% monitor left the curves plot about 70 px, and five
    /// lines at font 9 didn't fit (RL38 at 485549f). The export and a larger figure keep every line.
    /// </summary>
    public static IReadOnlyList<string> ShortSummary(IReadOnlyList<string> lines, ProfileComparisonResult r, ProfilePlotLabels labels)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(labels);
        bool pdd = r.MeasuredDepthDose is not null || r.CalculatedDepthDose is not null;
        bool electron = r.Measured.Beam.Modality == Modality.Electron;
        bool wedged = lines.Any(l => l.TrimStart().StartsWith("wedge angle", StringComparison.Ordinal));
        string[] keep = !pdd ? new[] { "field ", wedged ? "wedge angle" : "flatness", "symmetry" }
            : electron ? new[] { "dmax", "R50", "PDD(10 cm)" } : new[] { "dmax", "PDD(10 cm)", "PDD(20 cm)" };
        var values = keep.Select(k => lines.Select(l => l.TrimStart()).FirstOrDefault(l => l.StartsWith(k, StringComparison.Ordinal)))
            .Where(l => l is not null).Select(l => l!).ToList();
        if (values.Count > 0) values[0] += $" ({labels.MeasuredSide} / {labels.CalculatedSide})";
        if (ProfileMetricChoice.Current.Detector) values.Add(DetectorLine(r));   // asked for, so it's here too
        return values;
    }

    /// <summary>
    /// The usual labels for a scan against a dose: the title is the scan's beam and curve ("6 MV 10 x 10 cm, wedge 15 IN:
    /// crossplane at 100 mm"), the measured side the scan's name, the calculated side the dose file with its plan and beam.
    /// </summary>
    public static ProfilePlotLabels LabelsFor(Profile scan, string scanName, DSC.Library.Results.DICOM.RTDoseWithPlan dose)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(dose);
        string beam = ScanDoseMatching.FromScan(scan).Setup?.ToString() ?? scan.Beam.ToString();
        string plan = string.Join(" / ", new[] { dose.Plan?.RTPlanLabel, dose.Beam?.BeamName }.Where(s => s is { Length: > 0 }));
        string file = Path.GetFileName(dose.Dose.SourcePath);
        // Eclipse's own names (RD.<patient>.<plan>.<beam>.dcm) already say the plan and beam (FX11: a shorter legend).
        bool named = dose.Plan?.RTPlanLabel is { Length: > 0 } l && dose.Beam?.BeamName is { Length: > 0 } b
            && file.Contains(l, StringComparison.Ordinal) && file.Contains(b, StringComparison.Ordinal);
        string calculated = file + (plan.Length > 0 && !named ? $" ({plan})" : "");
        return new ProfilePlotLabels($"{beam}: {Describe(scan.Scan)}", scanName, calculated);
    }

    /// <summary>
    /// A file name for one scan against one dose: "X06 OPEN 10X10 s3 crossplane 100mm - RD.QAtpsPTW.6x 10x10.png". Both
    /// stems are clipped to 60 characters so the whole stays inside Windows' path limit.
    /// </summary>
    public static string FileName(string scanFile, string scanNumber, ScanKey scan, string dosePath, string extension)
    {
        ArgumentNullException.ThrowIfNull(scan);
        string curve = scan.CurveType switch { CurveType.Pdd => "pdd", CurveType.Crossplane => "crossplane", CurveType.Inplane => "inplane", _ => "scan" };
        string depth = scan.CurveType != CurveType.Pdd && scan.Depth is { } d ? " " + d.Millimetres.ToString("0.#", Ci) + "mm" : "";
        string name = $"{Clip(Path.GetFileNameWithoutExtension(scanFile))} s{scanNumber} {curve}{depth} - {Clip(Path.GetFileNameWithoutExtension(dosePath))}.{extension.TrimStart('.')}";
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;

        static string Clip(string s) => s.Length <= 60 ? s : s[..60].TrimEnd();
    }

    /// <summary>A scan in words: "depth dose", "crossplane at 100 mm", "inplane at 50 mm, 30 mm off axis crossplane".</summary>
    public static string Describe(ScanKey scan)
    {
        ArgumentNullException.ThrowIfNull(scan);
        string what = scan.CurveType switch
        {
            CurveType.Pdd => "depth dose",
            CurveType.Crossplane => "crossplane",
            CurveType.Inplane => "inplane",
            CurveType.PositiveDiagonal or CurveType.NegativeDiagonal => "diagonal",
            _ => scan.CurveType.ToString().ToLowerInvariant()
        };
        if (scan.CurveType != CurveType.Pdd && scan.Depth is { } depth) what += F($" at {depth.Millimetres:0.#} mm");
        var off = new List<string>();
        if (scan.OffAxisCrossplane is { } x && Math.Abs(x.Millimetres) > 0.05) off.Add(F($"{x.Millimetres:0.#} mm off axis crossplane"));
        if (scan.OffAxisInplane is { } z && Math.Abs(z.Millimetres) > 0.05) off.Add(F($"{z.Millimetres:0.#} mm off axis inplane"));
        return off.Count > 0 ? $"{what}, {string.Join(", ", off)}" : what;
    }

    /// <summary>The axis a scan runs along, as a label.</summary>
    public static string AxisLabel(ScanKey scan) => scan.CurveType switch
    {
        CurveType.Pdd => "Depth below the water surface (mm)",
        CurveType.Crossplane => "Crossplane position (mm)",
        CurveType.Inplane => "Inplane position (mm)",
        _ => "Position along the scan (mm)"
    };

    private static void DrawCurves(Plot plot, ProfileComparisonResult r, ProfilePlotLabels labels, bool legend = true)
    {
        double[] mx = Positions(r.Measured), my = Percent(r.Measured);
        double[] cx = Positions(r.Calculated), cy = Percent(r.Calculated);

        // D54 (a preview): the regions the reference curve is sorted into, drawn first so the curves lie over them.
        var regions = r.Regions(null, out _);
        ShadeRegions(plot, r);

        var measured = plot.Add.Scatter(mx, my);
        measured.LegendText = labels.MeasuredSide + ": " + labels.MeasuredName;
        measured.Color = MeasuredColour;
        measured.LineWidth = 1;
        measured.MarkerSize = 3;

        var calculated = plot.Add.ScatterLine(cx, cy);
        calculated.LegendText = labels.CalculatedSide + ": " + labels.CalculatedName + (r.DepthShiftMm is { } s && s != 0 ? F($" (read {-s:+0.0;-0.0} mm deeper)") : "");
        calculated.Color = CalculatedColour;
        calculated.LineWidth = 2;

        bool pdd = r.Measured.Scan.CurveType == CurveType.Pdd;
        double cutoff = pdd ? r.Options.DepthDoseThresholdPercent : r.Options.ProfileThresholdPercent;
        if (cutoff > 0)
        {
            var reference = r.Options.Reference == ProfileReference.Measured ? my : cy;
            var line = plot.Add.HorizontalLine(reference.Max() * cutoff / 100, 1, Colors.Gray, LinePattern.Dotted);
            line.LegendText = F($"threshold {cutoff:0.#}% of reference max");
        }

        // A short figure (no room for the legend) gets the box without its normalization and "measured / calculated:"
        // lines, which the axis title and the row's details give, at font 9: Above at 1267 x 833 cut it (RL32).
        var lines = Summary(r, labels);
        if (!legend) lines = ShortSummary(lines, r, labels);
        // The pair by region, where there is room: a short figure's three lines stay as they are.
        else lines = lines.Concat(DSC.Library.Regions.RegionColumns.BoxLines(regions)).ToList();
        var box = new FittingBox { LabelText = string.Join("\n", lines), Alignment = pdd ? Alignment.UpperRight : Alignment.LowerCenter };
        plot.PlottableList.Add(box);
        box.LabelFontSize = legend ? 10 : 8;   // 4-5 lines in a medium window's curves plot (RL25)
        box.LabelBackgroundColor = Colors.White.WithAlpha(0.85);
        box.LabelBorderColor = Colors.Gray;
        box.LabelShadowColor = Colors.Transparent;

        plot.Title(labels.Title);
        plot.XLabel("");   // the plot below carries the axis label
        // Short enough not to be clipped in a medium window (RL25); the metrics box says how it's normalized.
        plot.YLabel(r.Normalization switch
        {
            NormalizationType.CentralAxis => "Dose (% of CAX)",
            NormalizationType.SessionDepthDose => "Dose (% of PDD max)",   // the session's PDD, not this curve's maximum
            _ => "Dose (% of max)"
        });
        // The legend goes below the plot, outside the data: inside, its file names overlapped the metrics box on a narrow
        // plot (crcrewso, 2026-12-01: "the legend and the metrics overlapped").
        RemoveLegendPanels(plot);
        // UX25: hidden by choice, the panel goes but the metrics box stays whole (only a short figure shortens it).
        if (!legend || !LegendShown) { plot.Legend.IsVisible = false; plot.Axes.AutoScaleY(); return; }
        plot.ShowLegend(Edge.Bottom);
        // Side by side and wrapped, so the panel is a line or two, not one per item: stacked, it left a 40 px plot in a
        // medium Avalonia window (RL20, FX11).
        plot.Legend.Orientation = Orientation.Horizontal;
        plot.Legend.TightHorizontalWrapping = true;
        plot.Legend.FontSize = 11;
        plot.Legend.Padding = new PixelPadding(4, 4, 2, 2);
        plot.Legend.Margin = new PixelPadding(2);
        plot.Axes.AutoScaleY();
    }

    /// <summary>
    /// The reference curve's regions behind the curves (D54, a preview): each penumbra as a band, the low-dose tail as a
    /// fainter one, and a dotted line at each end of the central part, so the shoulder is what lies between a line and a
    /// band. A depth dose gets one dotted line at its depth of maximum, where the build-up ends. Nothing is drawn for a
    /// pair the regions leave alone.
    /// </summary>
    private static void ShadeRegions(Plot plot, ProfileComparisonResult r)
    {
        var reference = r.Options.Reference == ProfileReference.Measured ? r.Measured : r.Calculated;
        if (reference.Beam.Modality == Modality.Electron || reference.Scan.CurveType == CurveType.Unknown) return;
        try
        {
            var line = ProfileLine.From(reference);
            var boundary = Colors.Gray.WithAlpha(0.6);
            if (reference.Scan.CurveType == CurveType.Pdd)
            {
                plot.Add.VerticalLine(DSC.Library.Regions.CurveRegions.OfDepthDose(line).DmaxMm, 1, boundary, LinePattern.Dotted);
                return;
            }
            var map = DSC.Library.Regions.CurveRegions.OfProfile(line, DSC.Library.Regions.RegionPreset.Default);
            double first = line.Positions[0], last = line.Positions[^1];
            foreach (var side in new[] { map.Left, map.Right }.Where(s => s.EdgeReached))
            {
                double a = Math.Clamp(Math.Min(side.PenumbraStart, side.PenumbraEnd), first, last), b = Math.Clamp(Math.Max(side.PenumbraStart, side.PenumbraEnd), first, last);
                if (b > a) plot.Add.HorizontalSpan(a, b, PenumbraShade);
                double t0 = Math.Clamp(Math.Min(side.PenumbraEnd, side.TailEnd), first, last), t1 = Math.Clamp(Math.Max(side.PenumbraEnd, side.TailEnd), first, last);
                if (t1 > t0) plot.Add.HorizontalSpan(t0, t1, TailShade);
                if (side.Inner != map.Centre) plot.Add.VerticalLine(side.Inner, 1, boundary, LinePattern.Dotted);   // none in a field too small for one
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { }   // a curve the rules can't sort
    }

    private static Color PenumbraShade => Palette.GetColor(1).WithAlpha(0.16);
    private static Color TailShade => Colors.Gray.WithAlpha(0.08);

    private static void DrawPoints(Plot plot, ProfileComparisonResult r, ProfilePlotLabels labels, bool legend = true)
    {
        bool gamma = r.Options.Test == ProfileTest.Gamma;
        var passX = new List<double>();
        var passY = new List<double>();
        var failX = new List<double>();
        var failY = new List<double>();

        double[] y = gamma ? r.PointValues : Differences(r);
        for (int i = 0; i < r.PointPositionsMm.Length; i++)
        {
            double v = r.PointValues[i];
            if (!double.IsFinite(v) || !double.IsFinite(y[i])) continue;
            bool pass = gamma ? v <= 1 : v == 0;
            (pass ? passX : failX).Add(r.PointPositionsMm[i]);
            (pass ? passY : failY).Add(y[i]);
        }

        if (gamma)
            plot.Add.HorizontalLine(1, 1, Colors.Gray, LinePattern.Dashed).LegendText = "gamma = 1";
        else
        {
            // ScottPlot names a span by the axis it runs along: a vertical span covers a range of y.
            var band = plot.Add.VerticalSpan(-r.Options.DosePercent, r.Options.DosePercent, Colors.Gray.WithAlpha(0.2));
            band.LegendText = F($"±{r.Options.DosePercent:0.###}% dose difference");
        }
        if (passX.Count > 0)
        {
            var s = plot.Add.ScatterPoints(passX.ToArray(), passY.ToArray(), PassColour);
            s.LegendText = F($"pass ({passX.Count})");
            s.MarkerSize = 4;
        }
        if (failX.Count > 0)
        {
            var s = plot.Add.ScatterPoints(failX.ToArray(), failY.ToArray(), FailColour);
            s.LegendText = F($"fail ({failX.Count})");
            s.MarkerSize = 5;
        }

        plot.Title(Verdict(r, labels));
        plot.XLabel(AxisLabel(r.Measured.Scan));
        plot.YLabel(gamma ? "Gamma" : r.Options.Local ? "Eval. - ref. (% of point)" : "Eval. - ref. (% of max)");
        // A short figure's points plot is too small for its legend box, which covered most of it (RL25); the title
        // gives the counts.
        plot.Legend.IsVisible = legend && LegendShown;   // UX25
        plot.Legend.FontSize = 10;
        plot.Legend.Alignment = Alignment.UpperRight;
        plot.Axes.AutoScaleY();
        if (gamma)
        {
            // Gamma starts at 0, and the pass line should be in view even when every point is far below it.
            double top = Math.Max(1.5, passY.Concat(failY).DefaultIfEmpty(0).Max() * 1.1);
            plot.Axes.SetLimitsY(0, top);
        }
    }

    /// <summary>
    /// Evaluated minus reference at each tested point, in % of the reference maximum (or of the point, when local). The
    /// measured and calculated curves of a result share their positions, and the reference's are the tested ones.
    /// </summary>
    private static double[] Differences(ProfileComparisonResult r)
    {
        bool refIsMeasured = r.Options.Reference == ProfileReference.Measured;
        var reference = (refIsMeasured ? r.Measured : r.Calculated).Points.ToDictionary(p => p.Position.Millimetres, p => p.Value);
        var evaluated = (refIsMeasured ? r.Calculated : r.Measured).Points.ToDictionary(p => p.Position.Millimetres, p => p.Value);
        double max = reference.Values.Max();
        var d = new double[r.PointPositionsMm.Length];
        for (int i = 0; i < d.Length; i++)
        {
            double x = r.PointPositionsMm[i];
            d[i] = reference.TryGetValue(x, out double rv) && evaluated.TryGetValue(x, out double ev)
                ? 100 * (ev - rv) / (r.Options.Local ? rv : max)
                : double.NaN;
        }
        return d;
    }

    /// <summary>A plot is reused from row to row, so the legend panel the last row added below it goes first.</summary>
    private static void RemoveLegendPanels(Plot plot)
    {
        foreach (var panel in plot.Axes.GetPanels().Where(p => p.GetType().Name == "LegendPanel").ToArray())
            plot.Axes.Remove(panel);
    }

    private static (Plot Curves, Plot Points) TwoPlots(IMultiplot multiplot, bool sideBySide = false, bool isShort = false)
    {
        ArgumentNullException.ThrowIfNull(multiplot);
        bool added = false;
        while (multiplot.Count() < 2) { multiplot.AddPlot(); added = true; }
        while (multiplot.Count() > 2) multiplot.RemovePlot(multiplot.GetPlot(multiplot.Count() - 1));
        var curves = multiplot.GetPlot(0);
        var points = multiplot.GetPlot(1);

        // Three fifths for the curves, two for the points: the lower plot still has room when a window is small. Side by
        // side, the same split across.
        var layout = new ScottPlot.MultiplotLayouts.CustomGrid();
        layout.Set(curves, sideBySide ? new GridCell(0, 0, 1, 5, 1, 3) : isShort ? new GridCell(0, 0, 2, 1) : new GridCell(0, 0, 5, 1, 3, 1));
        layout.Set(points, sideBySide ? new GridCell(0, 3, 1, 5, 1, 2) : isShort ? new GridCell(1, 0, 2, 1) : new GridCell(3, 0, 5, 1, 2, 1));
        multiplot.Layout = layout;
        if (added) multiplot.SharedAxes.ShareX(new[] { curves, points });

        curves.Clear();
        points.Clear();
        Style(curves, isShort);
        Style(points, isShort);
        return (curves, points);
    }

    private const float ShortTitle = 12;

    /// <summary>Text a size smaller than ScottPlot's defaults, so a figure still reads in a window a third of a screen high.</summary>
    private static void Style(Plot plot, bool isShort = false)
    {
        plot.Axes.Title.Label.FontSize = isShort ? ShortTitle : 15;
        plot.Axes.Left.Label.FontSize = isShort ? 11 : 13;
        plot.Axes.Bottom.Label.FontSize = isShort ? 11 : 13;
        plot.Axes.Left.TickLabelStyle.FontSize = 11;
        plot.Axes.Bottom.TickLabelStyle.FontSize = 11;
        plot.Legend.FontSize = 11;
    }

    private static double[] Positions(Profile p) => p.Points.Select(x => x.Position.Millimetres).ToArray();

    private static double[] Percent(Profile p) => p.Points.Select(x => 100 * x.Value).ToArray();

    private static string Pair(double? measured, double? calculated, string format) =>
        $"{N(measured, format)} / {N(calculated, format)}";

    private static string N(double? v, string format) => v is { } d && double.IsFinite(d) ? d.ToString(format, Ci) : "-";

    private static string F(FormattableString s) => s.ToString(Ci);
}
