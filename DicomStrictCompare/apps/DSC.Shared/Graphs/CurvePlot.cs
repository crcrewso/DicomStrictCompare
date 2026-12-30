using ScottPlot;

namespace DSC.Shared.Graphs;

/// <summary>The Graphs tab's figure, drawn once for the window and for the plots an export saves.</summary>
public static class CurvePlot
{
    public const int DefaultWidth = 1200, DefaultHeight = 800;

    /// <summary>
    /// One curve, or one per depth: the reference solid and the evaluated dashed over it, in another colour, as on the scans tabs
    /// (crane, 2026-12-29: in one colour, two that agree look like one). "All depths" keeps a colour per depth, the evaluated
    /// darker, so it reads as four pairs rather than eight lines. False when no curve has a point in both grids.
    /// </summary>
    public static bool Fill(Plot plot, IReadOnlyList<ProfileCurve> curves, string? reference, string? evaluated)
    {
        ArgumentNullException.ThrowIfNull(plot);
        ArgumentNullException.ThrowIfNull(curves);
        plot.Clear();
        var palette = new ScottPlot.Palettes.Category10();
        var sides = new List<(double[] Positions, double[] Values)>();
        for (int i = 0; i < curves.Count; i++)
        {
            var curve = curves[i];
            var (xs, source, target) = curve.Overlap();
            if (xs.Length == 0) continue;
            string tag = curve.Tag.Length > 0 ? curve.Tag + ": " : "";
            void Line(double[] values, string name, LinePattern pattern, Color colour)
            {
                var line = plot.Add.Scatter(xs, values);
                line.LegendText = tag + name;
                line.LineWidth = 2;
                line.MarkerSize = 0;
                line.LinePattern = pattern;
                line.Color = colour;
                sides.Add((xs, values));
            }
            Line(source, $"{reference ?? "Reference"} {curve.SourceName}", LinePattern.Solid, palette.GetColor(i));
            Line(target, $"{evaluated ?? "Evaluated"} {curve.TargetName}", LinePattern.Dashed, curves.Count == 1 ? palette.GetColor(1) : palette.GetColor(i).Darken(0.5));
        }
        var first = curves[0];
        plot.Title(curves.Count > 1 ? first.Title.Split(" at ")[0] + " at every depth" : first.Title);
        plot.XLabel(first.AxisLabel);
        plot.YLabel(first.ValueLabel);
        plot.Legend.IsVisible = DSC.Plots.ProfilePlot.LegendShown;   // UX25
        plot.Legend.Alignment = Alignment.UpperRight;
        plot.Axes.AutoScale();
        if (sides.Count == 0) return false;
        // The scans figures' opening view: a long electron depth dose doesn't squeeze the curve.
        var (left, right) = DSC.Plots.ProfilePlot.OpeningView(first.IsDepthDose, sides);
        plot.Axes.SetLimitsX(left, right);
        return true;
    }

    /// <summary>The same figure as a PNG, with lines of text in its upper right corner and the legend below it.</summary>
    public static bool SavePng(string path, IReadOnlyList<ProfileCurve> curves, string? reference, string? evaluated, IReadOnlyList<string> box)
    {
        using var plot = new Plot();
        if (!Fill(plot, curves, reference, evaluated)) return false;
        if (box.Count > 0)
        {
            var text = plot.Add.Annotation(string.Join("\n", box), Alignment.UpperRight);
            text.LabelBackgroundColor = Colors.White.WithAlpha(0.85);
            text.LabelBorderColor = Colors.Gray;
            text.LabelShadowColor = Colors.Transparent;
            text.LabelFontSize = 14;
        }
        if (DSC.Plots.ProfilePlot.LegendShown) plot.ShowLegend(Edge.Bottom);
        DSC.Plots.PlotSaver.Save(path, DefaultWidth, DefaultHeight, plot.Render);
        return true;
    }
}
